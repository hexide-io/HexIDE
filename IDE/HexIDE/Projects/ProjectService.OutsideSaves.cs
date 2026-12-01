using HexIDE.Events;
using HexIDE.IO;
using HexIDE.Runtime.ProjectElements;
using Serilog;

namespace HexIDE.Projects;

// A save that would write a member outside its project's folder asks first (#5920). VB6 writes members wherever the project
// file says, and a project from a download can name a member at ..\..\anything, so a save would silently rewrite a file the
// developer never chose. The answer is kept in the profile (OutsideSaveConsent), never beside the project.
public partial class ProjectService
{
    /// <summary>
    /// Members the developer declined to write outside their project's folder in the save under way. A close or reload that
    /// follows the save must not take them as saved: their edits would go with the unload.
    /// </summary>
    private readonly HashSet<object> declinedOutside = new(ReferenceEqualityComparer.Instance);

    private sealed class OutsideSaveRefusal(string message) : InvalidOperationException(message);

    private bool DeclinedOutside(object member) =>
        declinedOutside.Contains(member) || member is FormDefinition { OwningModule: { } module } && declinedOutside.Contains(module);

    /// <summary>The project file a member's save is judged against: where this save writes it, or else where it was opened
    /// from. Null for a project with no file yet, whose members are each placed by a picker.</summary>
    private static string? ProjectFileFor(ProjectDefinition project, IReadOnlyList<Destination> destinations)
    {
        foreach (var destination in destinations)
            if (ReferenceEquals(destination.Document, project))
                return destination.Path;
        return project.AbsolutePath;
    }

    /// <summary>
    /// Where writing a member at <paramref name="path"/> would land outside its project's folder, each followed through any
    /// link: the member's file, and a designer file's existing companion. Empty when nothing would, and for anything that
    /// isn't a member or belongs to a project with no file yet.
    /// </summary>
    private List<string> OutsideTargets(object document, string path, IReadOnlyList<Destination> destinations, out string projectFile)
    {
        projectFile = "";
        var targets = new List<string>();
        if (document is not (FormDefinition or ModuleDefinition))
            return targets;
        var project = MemberProject(document);
        if (ProjectFileFor(project, destinations) is not { } file || Path.GetDirectoryName(Path.GetFullPath(file)) is not { } folder)
            return targets;
        projectFile = Path.GetFullPath(file);
        var designer = document is FormDefinition || document is ModuleDefinition module && DesignerPartOf(module) is not null;
        var companion = designer ? CompanionPathOf(project, path) : null;
        foreach (var candidate in companion is null ? [path] : new[] { path, companion })
            if (ConfinedPath.Landing(folder, candidate) is { } target && (candidate == path || CompanionCounts(candidate, folder)))
                targets.Add(target);
        return targets;
    }

    // A companion counts only when it's there. That is asked only of one that stays on this computer or the project's
    // share, since asking it through a link to another computer would contact that computer (#5998). One that leads
    // there counts, so the question names it.
    private static bool CompanionCounts(string companion, string folder) =>
        !LocalPath.IsLocalOrOn(Path.GetFullPath(companion), LocalPath.ShareOf(Path.GetFullPath(folder))) || File.Exists(companion);

    // What a destination would write outside its folder with no consent yet. A path picked in this save is the picker's
    // choice, and is never in it.
    private List<string> Unapproved(Destination destination, IReadOnlyList<Destination> destinations, out string projectFile)
    {
        if (destination.Chosen)
        {
            projectFile = "";
            return [];
        }
        var targets = OutsideTargets(destination.Document, destination.Path, destinations, out projectFile);
        var file = projectFile;
        targets.RemoveAll(target => outsideSaves.Allows(file, target));
        return targets;
    }

    /// <summary>
    /// Asks before a save writes a member outside its project's folder (#5920), naming the files. A Yes is kept in the
    /// profile for this project file and these files; a No leaves those members unwritten this time, and the status bar
    /// says so. A member that hasn't changed isn't asked about, as nothing in it needs writing, and isn't written either.
    /// A path picked in this save's own picker is the developer's choice, and a person's pick is kept as consent.
    /// </summary>
    /// <exception cref="OutsideSaveRefusal">
    /// An automation caller would need asking. It is never asked, and nothing it does is kept as consent, so the save is
    /// refused before anything is written, naming the files.
    /// </exception>
    private async Task AskOutsideFolderSaves(List<Destination> destinations, bool interactive)
    {
        if (interactive)
            foreach (var destination in destinations.Where(destination => destination.Chosen))
                foreach (var target in OutsideTargets(destination.Document, destination.Path, destinations, out var file))
                    outsideSaves.Grant(file, target);

        var asking = new List<(Destination Destination, string ProjectFile, List<string> Targets)>();
        foreach (var destination in destinations)
            if (Unapproved(destination, destinations, out var file) is { Count: > 0 } targets && MemberDirty(destination.Document))
                asking.Add((destination, file, targets));
        if (asking.Count == 0)
            return;

        var files = asking.SelectMany(entry => entry.Targets).Distinct(HostFilePath.Comparer).ToList();
        if (!interactive)
            throw new OutsideSaveRefusal(
                $"Cannot save: {string.Join(", ", files)} would be written outside the project's folder. That needs the "
                + "developer's consent, given once in the IDE, so nothing was written.");

        var projects = asking.Select(entry => entry.ProjectFile).Distinct(HostFilePath.Comparer).ToList();
        const int listed = 10;
        // Each name as it reads on one line: a newline or a right-to-left override in a file name could fake a line or
        // reverse what follows it (hexide-sign's review).
        var shown = string.Join("\n", files.Take(listed).Select(file => "  • " + Shown(file)));
        if (files.Count > listed)
            shown += "\n  " + string.Format(localization.GetString("Str.Dialog.SaveOutside.More"), files.Count - listed);
        var answer = await windowManager.MessageBox(
            string.Format(localization.GetString("Str.Dialog.SaveOutside.Prompt"),
                string.Join(", ", projects.Select(project => Shown(Path.GetFileName(project)))),
                string.Join(", ", projects.Select(project => Shown(Path.GetDirectoryName(project) ?? ""))), shown),
            HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            layout: MessageBoxLayout.SecondButtonDefault);
        if (answer == MessageBoxResult.Yes)
        {
            foreach (var (_, projectFile, targets) in asking)
                foreach (var target in targets)
                    outsideSaves.Grant(projectFile, target);
            return;
        }

        foreach (var entry in asking)
            declinedOutside.Add(entry.Destination.Document);
        var names = string.Join(", ", asking.Select(entry => Shown(Path.GetFileName(entry.Destination.Path))));
        Log.Information("ProjectService: not writing {Files} outside the project's folder, as the developer declined", names);
        eventBus.Publish(new StatusMessageEvent(string.Format(localization.GetString("Str.StatusBar.SaveOutside.NotSaved"), names)));
    }

    private static string Shown(string name) => HexIDE.IDE.CodeTrust.Shown(name, most: 260);

    /// <summary>
    /// Drops every member that would write outside its project's folder with no consent, asked about or not (#5920). Run
    /// after the last question, with nothing awaited between it and the writes, so a declined member, or one a later picker
    /// let a reload change, can't be written.
    /// </summary>
    private void DropUnapprovedOutside(List<Destination> destinations)
    {
        var unapproved = destinations.Where(destination => Unapproved(destination, destinations, out _).Count > 0).ToList();
        destinations.RemoveAll(unapproved.Contains);
    }
}
