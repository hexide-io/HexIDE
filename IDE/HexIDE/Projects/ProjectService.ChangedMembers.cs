using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Utils;
using Serilog;

namespace HexIDE.Projects;

public partial class ProjectService
{
    private readonly Func<IProjectRunnerService>? runner;

    /// <summary>
    /// Where a form or module about to be written changed on disk since HexIDE last read or wrote it, asks once for all of
    /// them whether to reload them, write over them, or cancel the save (#8538). The file watcher asks the same, but not
    /// while a program runs, with watching off, or in the moment before it has noticed, and a save then wrote over the change.
    /// One with nothing unsaved is left as it is on disk.
    /// </summary>
    /// <remarks>
    /// A file copied elsewhere, as Make's sources are, or picked in this save, is no member's own. One that several loaded
    /// projects hold has a question of its own (<see cref="ResolveSharedSaves"/>).
    /// <para>An answer of Keep holds for the bytes that were on disk when it was asked, and for this save. Without that, two files
    /// that share an entry in the baseline store were asked about in turn for ever: on Linux, names that differ only in case.</para>
    /// </remarks>
    /// <param name="destinations">What the save is about to write.</param>
    /// <param name="interactive">False for an automation caller, which is never asked.</param>
    /// <param name="kept">The hash of each file's bytes that this save's Keep answers were about, by path.</param>
    /// <exception cref="OperationCanceledException">Cancel, or Reload, which writes nothing either.</exception>
    /// <exception cref="OutsideSaveRefusal">An automation caller's save would write over one.</exception>
    private async Task ResolveChangedMembers(List<Destination> destinations, bool interactive, Dictionary<string, string> kept)
    {
        while (true)
        {
            var changed = destinations.Where(destination => HoldsAnotherVersion(destination, destinations, kept)).ToList();
            if (!interactive && changed.Count > 0)
                throw new OutsideSaveRefusal($"Cannot save: {string.Join(", ", changed.Select(member => Path.GetFileName(member.Path)))} "
                    + "changed on disk since HexIDE last read or wrote it, so nothing was written.");
            foreach (var clean in changed.Where(member => !MemberDirty(member.Document)).ToArray())
            {
                Log.Information("{Path} changed outside HexIDE, and HexIDE has nothing to write there, so it's left as it is", clean.Path);
                destinations.Remove(clean);
                changed.Remove(clean);
            }
            if (changed.Count == 0)
                return;

            var renders = changed.ToDictionary(member => member.Document, Rendered, ReferenceEqualityComparer.Instance);
            // Asked again, so an earlier Reload that still waits for the program to stop no longer counts.
            foreach (var member in changed)
                toReload.Remove(member.Document);
            var conflict = new FileConflictViewModel { CanCancel = true };
            foreach (var member in changed)
                conflict.Add(Path.GetFileName(member.Path));
            // What's there now is what is asked about, so the watcher doesn't ask about it as well. With any answer but
            // Keep, the next save has to ask again.
            var files = changed.SelectMany(member => ChangedFilesOf(member, kept))
                .Select(path => (Path: path, Known: baselineStore.TryGet(path)!, Now: RegularFile.ReadAllBytes(path))).ToList();
            foreach (var file in files)
                baselineStore.Record(file.Path, file.Now);
            var keep = false;
            try
            {
                keep = await windowManager.ShowDialog(conflict) && !conflict.ReloadChosen;
            }
            finally
            {
                if (!keep)
                    foreach (var file in files)
                        baselineStore.Record(file.Path, file.Known);
            }
            if (keep)
            {
                foreach (var file in files)
                    kept[file.Path] = FileHasher.Hash(file.Now);
                continue;   // It can have changed again meanwhile, and that's another question.
            }
            if (conflict.ReloadChosen)
            {
                foreach (var (member, given) in renders)
                    toReload[member] = given;
                await ReloadOnceStopped();
            }
            throw new OperationCanceledException();
        }
    }

    // Asked only where HexIDE knows what it last read or wrote, and never where the file already holds what would be written.
    // One that leads outside this computer's own drives is refused just after, and isn't read (#5983, #5998).
    private bool HoldsAnotherVersion(Destination destination, List<Destination> destinations, Dictionary<string, string> kept)
    {
        if (destination.Document is not (FormDefinition or ModuleDefinition) || destination.Chosen
            || !IsItsOwnFile(MemberPath(destination.Document), destination.Path) || NotLocal(destination, destinations)
            || SharedCopies(destination.Path).Count > 1 || !ChangedFilesOf(destination, kept).Any())
            return false;
        var (text, companion) = Rendered(destination);
        return !Holds(destination.Path, Vb6TextFile.EncodeDocument(MemberName(destination.Document), text, EncodingOf(destination.Document)))
            || companion is { Length: > 0 } && CompanionPathOf(MemberProject(destination.Document), destination.Path) is { } path
                && !Holds(path, companion);

        static bool Holds(string path, byte[] bytes) =>
            File.Exists(path) && RegularFile.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
    }

    /// <summary>
    /// A member's file and its companion, those that hold other bytes than HexIDE last read or wrote, or than this save's Keep
    /// was about. One it can't read, it doesn't count.
    /// </summary>
    private IEnumerable<string> ChangedFilesOf(Destination member, Dictionary<string, string> kept)
    {
        var designer = member.Document is FormDefinition || member.Document is ModuleDefinition module && DesignerPartOf(module) is not null;
        var companion = designer ? CompanionPathOf(MemberProject(member.Document), member.Path) : null;
        return new[] { member.Path, companion }.OfType<string>().Where(path =>
        {
            try
            {
                return baselineStore.TryGet(path) is { } known && File.Exists(path)
                    && (kept.TryGetValue(path, out var asked) ? asked : known.Hash) != FileHasher.Hash(RegularFile.ReadAllBytes(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        });
    }

    private RenderedFile Rendered(Destination member) => member.Document is FormDefinition form
        ? RenderForm(form, member.Path) : RenderModule((ModuleDefinition)member.Document, member.Path);

    private static Vb6TextEncoding EncodingOf(object member) =>
        member is FormDefinition form ? form.TextEncoding : ((ModuleDefinition)member).TextEncoding;

    // Members to take from disk, each as it was given up. A picture set since then is an edit too, so the companion counts.
    private readonly Dictionary<object, RenderedFile> toReload = new(ReferenceEqualityComparer.Instance);

    // Those whose reload is under way. The watcher waits for the program to stop as well, and must leave both alone.
    private readonly HashSet<object> reloading = new(ReferenceEqualityComparer.Instance);

    public bool IsToBeReloaded(object member) => toReload.ContainsKey(member) || reloading.Contains(member);

    // Code under a running program doesn't change without the reset question, so a reload waits for the program to stop. A
    // member edited after its answer, or saved, or whose project has closed, is then left: its next save asks again.
    private async Task ReloadOnceStopped()
    {
        if (runner?.Invoke() is { IsRunning: true } program)
        {
            program.PropertyChanged -= ReloadNowStopped;   // asked twice in one run, it's still one reload
            program.PropertyChanged += ReloadNowStopped;
            return;
        }

        var chosen = toReload.ToArray();
        reloading.UnionWith(toReload.Keys);
        toReload.Clear();
        try
        {
            await ReloadAsGivenUp(chosen);
        }
        finally
        {
            reloading.ExceptWith(chosen.Select(pair => pair.Key));
        }
    }

    private async Task ReloadAsGivenUp(KeyValuePair<object, RenderedFile>[] chosen)
    {
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());
        foreach (var (member, given) in chosen)
            if (MemberPath(member) is { } path && projectManager.LoadedProjects.Contains(MemberProject(member))
                && MemberDirty(member) && Rendered(new Destination(member, path)) is var now && now.Text == given.Text
                && now.Companion.AsSpan().SequenceEqual(given.Companion))
            {
                var problems = new DeserializeErrorSink(localization);
                if (await ReloadMember(member, problems))
                {
                    reloading.Remove(member);   // a box about another may stay open for long, and this one can change again
                    eventBus.Publish(new StatusMessageEvent(string.Format(localization.GetString("Str.StatusBar.FileReloaded"), MemberName(member))));
                }
                // The version that was chosen, or a part of it, can't be read as what it is. Nothing was written over it.
                if (problems.Errors.Count > 0)
                    await windowManager.MessageBox(path + "\n\n" + string.Join("\n", problems.Errors.Take(10)), icon: MessageBoxIcon.Warning);
            }
    }

    private void ReloadNowStopped(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not IProjectRunnerService { IsRunning: false } program)
            return;
        program.PropertyChanged -= ReloadNowStopped;
        Dispatcher.UIThread.Post(() => ReloadOnceStopped().ListenErrors());
    }

    /// <summary>Takes a member's file as it is on disk, with whatever shows it, and says nothing. Whether it did.</summary>
    private async Task<bool> ReloadMember(object member, DeserializeErrorSink problems)
    {
        var taken = false;
        var form = member as FormDefinition;
        var module = member as ModuleDefinition;
        // Unannounced replacements refresh the views without using a status bar.
        await new FileReloader(this, eventBus, null!, localization, headerRefresher).ReplaceAsync(
            WatchedFileTarget.For(MemberPath(member)!, form, module, documents?.OpenDocuments ?? []),
            async () => taken = form is not null ? await ReloadFormFromDisk(form, problems) : await ReloadModuleFromDisk(module!, problems),
            announce: false);
        return taken;
    }
}
