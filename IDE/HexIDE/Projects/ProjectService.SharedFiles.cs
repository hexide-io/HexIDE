using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Projects;

public partial class ProjectService
{
    // A path's watcher baseline follows the latest write. A project's copy must keep its own earlier
    // disk and render baselines after No to the update question (#2756).
    private sealed record CopyBaseline(string Render, string? CompanionRender, string? Disk, string? CompanionDisk);
    private readonly ConditionalWeakTable<object, CopyBaseline> copyBaselines = new();

    private static string? MemberPath(object member) => member switch
    {
        FormDefinition form => form.AbsolutePath,
        ModuleDefinition module => module.AbsolutePath,
        _ => null,
    };

    private static ProjectDefinition MemberProject(object member) => member switch
    {
        FormDefinition form => form.Owner,
        ModuleDefinition module => module.Owner,
        RelatedDocumentDefinition document => document.Owner,
        _ => throw new ArgumentException("Expected a form, module or carried file.", nameof(member)),
    };

    /// <summary>Every loaded copy of a member file, using normalized host paths rather than .vbp spellings.</summary>
    private List<object> SharedCopies(string path) => projectManager.LoadedProjects
        .SelectMany(project => project.Forms.Cast<object>().Concat(project.Modules))
        // Compared as IsItsOwnFile compares: by text, expanding short names only where the walk keeps a path on this
        // computer. HostFilePath.Equals makes both full with GetFullPath, which expands a short name through any link on
        // the way: a member folder that became a link to a share after load contacted that host on save, from the very
        // check that refuses it (RefuseNotLocal, through MemberDirty and IsDirty) (#6906).
        .Where(member => MemberPath(member) is { } memberPath && IsItsOwnFile(memberPath, path))
        .ToList();

    // A project's own file too, which a group save judges against the group file's folder (#5983). Every answer comes from
    // what HexIDE holds and last wrote, so asking it reads nothing on disk. A group keeps no baseline, and its save always
    // writes it, so a group counts as changed: refused for leading off this computer, it is named (#6024).
    private bool MemberDirty(object member) => member switch
    {
        FormDefinition form => IsDirty(form),
        ProjectDefinition project => IsDirty(project),
        ProjectGroupDefinition => true,
        _ => IsDirty((ModuleDefinition)member),
    };

    internal bool ActivateOtherSharedCode(object member, IDocumentDockService dock)
    {
        if (MemberPath(member) is not { } path) return false;
        var copies = SharedCopies(path).Where(copy => !ReferenceEquals(copy, member)).ToList();
        var open = dock.OpenDocuments.OfType<CodeEditorViewModel>()
            .FirstOrDefault(editor => copies.Contains((object?)editor.ModuleDefinition ?? editor.FormDefinition!));
        if (open is null) return false;
        ShowAlreadyOpen().ListenErrors();
        return true;

        async Task ShowAlreadyOpen()
        {
            await windowManager.MessageBox(localization.GetString("Str.Dialog.SharedFile.AlreadyOpen"));
            dock.TryActivate<CodeEditorViewModel>(editor => ReferenceEquals(editor, open));
        }
    }

    internal async Task SaveSharedCodeOnClose(CodeEditorViewModel editor)
    {
        var member = (object?)editor.ModuleDefinition ?? editor.FormDefinition;
        if (member is null || MemberPath(member) is not { } path || SharedCopies(path).Count < 2) return;
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());
        if (!MemberDirty(member)
            || await SharedQuestion("Str.Dialog.SharedFile.SaveOnClose", MemberName(member),
                MemberProject(member).Name) != MessageBoxResult.Yes)
            return;
        if (member is FormDefinition form) await SaveForm(form, false);
        else await SaveModule((ModuleDefinition)member, false);
    }

    private void RememberCopy(object member, string path, string rendered, byte[]? companion)
    {
        var companionPath = CompanionPathOf(MemberProject(member), path);
        copyBaselines.AddOrUpdate(member, new CopyBaseline(FileHasher.Hash(rendered),
            companion is { Length: > 0 } ? FileHasher.Hash(companion) : null,
            baselineStore.TryGet(path)?.Hash,
            companionPath is null ? null : baselineStore.TryGet(companionPath)?.Hash));
    }

    /// <inheritdoc/>
    public (string? File, string? Companion)? VersionReadFrom(object member) =>
        copyBaselines.TryGetValue(member, out var baseline) ? (baseline.Disk, baseline.CompanionDisk) : null;

    private bool CopyMatches(object member, string rendered, byte[]? companion) =>
        copyBaselines.TryGetValue(member, out var baseline)
        && baseline.Render == FileHasher.Hash(rendered)
        && baseline.CompanionRender == (companion is { Length: > 0 } ? FileHasher.Hash(companion) : null);

    // A path that leads to another computer than its project's, a linked companion's (#5946), is read as absent rather than
    // contacting its host.
    private static string? DiskHash(string path, string? ownerFolder) =>
        CompanionReachable(path, ownerFolder) && File.Exists(path) ? FileHasher.Hash(RegularFile.ReadAllBytes(path)) : null;

    private bool CopyDiskChanged(object member, string path, Dictionary<string, string?> kept)
    {
        copyBaselines.TryGetValue(member, out var baseline);
        return CopyOnDisk(member, path).Any(file => (kept.TryGetValue(file.Path, out var asked) ? asked
            : baseline is null ? "unknown" : file.Path == path ? baseline.Disk : baseline.CompanionDisk) != file.Now);
    }

    // A shared file and its companion as they are on disk now: the hash of what each holds, and null for one that isn't there.
    private List<(string Path, string? Now)> CopyOnDisk(object member, string path)
    {
        var folder = ChosenFilesDirectory(MemberProject(member));
        return [.. new[] { path, CompanionPathOf(MemberProject(member), path) }.OfType<string>().Select(file =>
        {
            try { return (file, DiskHash(file, folder)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (file, Unreadable); }
        })];
    }

    private Task<MessageBoxResult> SharedQuestion(string key, params object[] values) => windowManager.MessageBox(
        string.Format(localization.GetString(key), values), buttons: MessageBoxButtons.YesNo,
        icon: MessageBoxIcon.Warning, layout: MessageBoxLayout.SecondButtonDefault);

    private sealed class SharedFileSaveRefusal(string message) : InvalidOperationException(message);

    // Says whether anything was asked.
    private async Task<bool> ResolveSharedSaves(List<Destination> destinations, bool interactive, Dictionary<string, string?> kept)
    {
        var asked = false;
        foreach (var group in destinations.Where(d => d.Document is FormDefinition or ModuleDefinition)
                     // By text, expanding short names only where the walk keeps the path on this computer or on the share the
                     // project's own folder is on, never a share the path names itself. GetFullPath expanded a short name
                     // through a member folder that had become a link to a share since load, and contacted that host (#6906).
                     .GroupBy(d => LocalPath.Comparable(d.Path, LocalPath.ShareOf(ChosenFilesDirectory(MemberProject(d.Document)))),
                         HostFilePath.Comparer).ToArray())
        {
            var candidates = group.ToList();
            if (candidates.Count < 2 && !SharedCopies(group.Key).Any(member => !ReferenceEquals(member, candidates[0].Document)))
                continue;
            if (candidates.Count > 1)
            {
                var changed = candidates.Where(d => MemberDirty(d.Document)).ToList();
                Destination? chosen = changed.Count == 1 ? changed[0] : null;
                if (changed.Count > 1)
                {
                    if (!interactive)
                        throw new SharedFileSaveRefusal($"Cannot save shared file '{group.Key}': multiple modified copies need a choice and consent.");
                    var vm = new SaveChangesViewModel();
                    foreach (var destination in changed)
                    {
                        var label = $"{Path.GetFileName(destination.Path)} ({MemberProject(destination.Document).Name})";
                        var row = destination.Document is FormDefinition form
                            ? new ChangedFileViewModel(form, label)
                            : new ChangedFileViewModel((ModuleDefinition)destination.Document, label);
                        vm.ChangedFiles.Add(row);
                        vm.SelectedFiles.Add(row);
                    }
                    asked = true;
                    while (true)
                    {
                        await windowManager.MessageBox(
                            string.Format(localization.GetString("Str.Dialog.SharedFile.MultipleModified"), group.Key),
                            icon: MessageBoxIcon.Warning);
                        if (!await windowManager.ShowDialog(vm) || !vm.SaveChanges || vm.SelectedFiles.Count == 0)
                            break;
                        if (vm.SelectedFiles.Count != 1)
                            continue;
                        var row = vm.SelectedFiles[0];
                        chosen = changed.Single(d => ReferenceEquals(d.Document, (object?)row.Form ?? row.Module));
                        break;
                    }
                }
                destinations.RemoveAll(d => candidates.Contains(d) && d != chosen);
                if (chosen is null)
                    continue;
                candidates = [chosen.Value];
            }
            foreach (var destination in candidates)
            {
                if (!interactive)
                    throw new SharedFileSaveRefusal($"Cannot save shared file '{destination.Path}': updating other projects' copies requires consent.");
                if (!CopyDiskChanged(destination.Document, destination.Path, kept))
                    continue;
                var now = CopyOnDisk(destination.Document, destination.Path);
                asked = true;
                    // Expanded only where the walk keeps it on this computer or its project's share: the copy can lead through a
                    // folder that has since become a link to another computer, which GetFullPath would follow to expand a short
                    // name, and only to show the path (#6908).
                if (await SharedQuestion("Str.Dialog.SharedFile.DiskChanged", HexIDE.IO.LocalPath.ExpandedIfLocal(
                            HexIDE.IO.LocalPath.FullPath(destination.Path),
                            HexIDE.IO.LocalPath.ShareOf(ChosenFilesDirectory(MemberProject(destination.Document)))),
                        MemberProject(destination.Document).Name) != MessageBoxResult.Yes)
                    destinations.Remove(destination);
                else
                    foreach (var file in now)
                        kept[file.Path] = file.Now;
            }
        }
        return asked;
    }

    private async Task UpdateSharedCopies(Destination written)
    {
        var copies = SharedCopies(written.Path).Where(member => !ReferenceEquals(member, written.Document)).ToList();
        if (copies.Count == 0
            || await SharedQuestion("Str.Dialog.SharedFile.Update", MemberName(written.Document),
                MemberProject(written.Document).Name) != MessageBoxResult.Yes)
            return;

        // Flush once more after the save's awaits before asking whether another copy's edits may go.
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());
        foreach (var member in copies)
        {
            if (MemberDirty(member)
                && await SharedQuestion("Str.Dialog.SharedFile.DiscardChanges", MemberName(written.Document),
                    MemberProject(member).Name) != MessageBoxResult.Yes)
                continue;
            await ReloadMember(member, new DeserializeErrorSink(localization));
        }
        await SettleNames([.. copies.OfType<ModuleDefinition>()]);
    }
}
