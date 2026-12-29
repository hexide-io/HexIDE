using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Runtime.ProjectElements;
using Serilog;

namespace HexIDE.Projects;

// A group's own file changed by another program, such as git, since HexIDE read or wrote it (#8848). A save wrote HexIDE's list of
// projects over it without a word. It's treated as a project's own file is.
public partial class ProjectService
{
    private void RememberGroup(ProjectGroupDefinition group, string path, byte[] bytes)
    {
        baselineStore.Record(path, bytes);
        if (AsItIs(group, path) is { } rendered)
            renderBaselines[path] = FileHasher.Hash(rendered);
    }

    // What a save would write now. Null for a group that its format can't write, such as one with a project of another kind.
    private string? AsItIs(ProjectGroupDefinition group, string path)
    {
        try { return RenderGroup(group, path, pathOf: null); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            Log.Information(e, "{Path} can't be written as it is", path);
            return null;
        }
    }

    // Whether HexIDE has something of its own to write there: another project, one fewer, another startup project, or a project whose
    // place is new.
    private bool IsDirty(ProjectGroupDefinition group, IReadOnlyList<Destination> destinations) =>
        group.AbsolutePath is not { } path
        || projectManager.LoadedProjects.Any(project => project.AbsolutePath is null)
        || destinations.Any(destination => destination.Chosen && destination.Document is ProjectDefinition)
        || AsItIs(group, path) is not { } rendered || !BaselineMatches(path, rendered);

    /// <summary>
    /// For the group's file, what <see cref="ResolveOutsideChanges"/> does for a project's: left as it is where HexIDE has nothing of
    /// its own to write there, and otherwise the user is asked whether to reload it, overwrite it, or cancel the save.
    /// </summary>
    /// <exception cref="OperationCanceledException">Cancel, or Reload, which opens the group again and saves nothing.</exception>
    /// <returns>Whether anything was asked.</returns>
    private async Task<bool> ResolveOutsideGroupChange(ProjectGroupDefinition group, Destination destination, List<Destination> destinations,
        Answers kept)
    {
        var path = destination.Path;
        if (destination.Chosen || !IsItsOwnFile(group.AbsolutePath, path) || NotLocal(destination, destinations) || !File.Exists(path)
            || !ChangedOutside(path, kept))
            return false;
        if (!IsDirty(group, destinations))
        {
            Log.Information("{Path} changed outside HexIDE, and HexIDE has nothing to write there, so it's left as it is", path);
            leftOnDisk.Add(path);
            destinations.Remove(destination);
            return false;
        }
        var now = OnDisk(path);
        if (await ChooseProjectFileReload(path, kept.Saved))
        {
            await ReopenGroupFromDisk(path);
            throw new OperationCanceledException();
        }
        kept[path] = now;
        return true;
    }

    // As File > Open does with another group, what's unsaved in the projects asked about first. A file that lists no project any more
    // leaves the open group as it is.
    private async Task ReopenGroupFromDisk(string path)
    {
        var (text, _, encoding, _) = await ReadSourceAsync(path);
        try
        {
            Look(text);
            // Before anything is asked or closed: git can have written the group's file first, and its projects or their modules are still to come.
            var group = projectManager.CurrentGroup;
            await OnceItsFilesAreThere<string>(() => MayStillRead(path) && ReferenceEquals(projectManager.CurrentGroup, group),
                async () => (path, await StillToComeInGroup(path, encoding)), BusySinceNow());
            if (!ReferenceEquals(projectManager.CurrentGroup, group))
                throw new OperationCanceledException();
            using (projectManager.BeginReload(inPlace: true))
            {
                // Once more, since what's unsaved has been asked about in between, and nobody waits for a merge to be finished.
                await UnloadAllProjects(closingIde: false, () => Look(MayStillRead(path)
                    ? Vb6TextFile.Decode(RegularFile.ReadAllBytes(path), encoding) : ""));
                await OpenProject(path);
            }
        }
        catch (UnreadableProjectFileException unreadable)
        {
            await SayUnreadable(unreadable);
            throw new OperationCanceledException(unreadable.Message, unreadable);
        }

        async Task<List<(string File, string Folder)>> StillToComeInGroup(string group, Vb6TextEncoding read)
        {
            var folder = Path.GetDirectoryName(LocalPath.FullPath(group))!;
            var named = GroupType(group)!.Type.Format!.ReadGroup(Vb6TextFile.Decode(RegularFile.ReadAllBytes(group), read)).ProjectRelativePaths;
            var toCome = new List<(string, string)>();
            foreach (var written in named)
            {
                var file = LocalPath.FullPath(Path.Combine(folder, ToLocalRelativePath(written)));
                if (!MayOpenFromGroup(written, file, folder))
                    continue;
                if (!ProjectPathReach.Exists(file, folder))
                    toCome.Add((file, folder));
                else if (contributed.Find(file)?.Type.Format is { } format)
                    try { toCome.AddRange(StillToCome(projectManager.LoadedProjects.FirstOrDefault(open => IsItsOwnFile(open.AbsolutePath, file)), file, await ReadAheadAsync(format, file))); }
                    catch (UnreadableProjectFileException) { }   // It says so as it's opened.
            }
            return toCome;
        }

        void Look(string now)
        {
            if (GroupType(path)?.Type.Format is { } format && format.ReadGroup(now).ProjectRelativePaths.Count == 0)
                throw new UnreadableProjectFileException(path, null);
        }
    }
}
