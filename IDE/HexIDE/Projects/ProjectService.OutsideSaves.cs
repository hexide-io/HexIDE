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
    /// Members the developer declined to write outside their project's folder in the save under way, and those the save
    /// refused because they lead outside this computer's own drives. A close or reload that follows the save must not take
    /// them as saved: their edits would go with the unload.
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
    /// link: the member's file, and a designer file's existing companion. Each says whether it leads outside this
    /// computer's own drives and the share the project was opened from (<see cref="ConfinedPath.LeavesLocal"/>). Empty when
    /// nothing would land outside, and for anything that isn't a member or belongs to a project with no file yet.
    /// </summary>
    private List<(string Target, bool Leaves)> OutsideTargets(object document, string path,
        IReadOnlyList<Destination> destinations, out string projectFile)
    {
        projectFile = "";
        var targets = new List<(string Target, bool Leaves)>();
        if (document is ProjectDefinition listed)
            return GroupOutsideTargets(listed, path, destinations, out projectFile);
        if (document is not (FormDefinition or ModuleDefinition or RelatedDocumentDefinition))
            return targets;
        var project = MemberProject(document);
        if (ProjectFileFor(project, destinations) is not { } file || Path.GetDirectoryName(Path.GetFullPath(file)) is not { } folder)
            return targets;
        projectFile = Path.GetFullPath(file);
        var designer = document is FormDefinition || document is ModuleDefinition module && DesignerPartOf(module) is not null;
        var companion = designer ? CompanionPathOf(project, path) : null;
        foreach (var candidate in companion is null ? [path] : new[] { path, companion })
            if (ConfinedPath.Landing(folder, candidate) is { } target && (candidate == path || CompanionCounts(candidate, folder)))
                targets.Add((target, ConfinedPath.LeavesLocal(folder, candidate)));
        return targets;
    }

    /// <summary>
    /// The group file that last listed each project file, by full path, kept for this session. A group with one project left
    /// is no group at all (<c>ProjectManager.UnloadProject</c>), but the project's file is still where that group file put it,
    /// so it is still judged against that group's folder (#5983, hexide-sign's review). Kept by path, so a project reopened
    /// in place keeps it.
    /// </summary>
    private readonly Dictionary<string, string> listedBy = new(HostFilePath.Comparer);

    /// <summary>Records that <paramref name="groupFile"/> lists the project file at <paramref name="projectFile"/>.</summary>
    private void Listed(string projectFile, string groupFile) =>
        listedBy[Path.GetFullPath(projectFile)] = Path.GetFullPath(groupFile);

    // The project's path is expanded, as Listed and GroupFileFor expand it: kept as written, a short name would be a key the
    // save never looks up, and it would ask nothing. A restore has already asked whether that file exists, so expanding it
    // touches nothing new. Nothing has judged the group's path, so that one is made full by its text.
    public void RecoveredListing(string projectFile, string groupFile) =>
        listedBy.TryAdd(Path.GetFullPath(projectFile), LocalPath.FullPath(groupFile));

    /// <summary>The group file a project's own file is judged against: where this save writes the group, or else where the
    /// group was opened from, or else, with no group file now, the one that last listed it. Null when none ever has.</summary>
    private string? GroupFileFor(IReadOnlyList<Destination> destinations, ProjectDefinition project)
    {
        foreach (var destination in destinations)
            if (destination.Document is ProjectGroupDefinition)
                return destination.Path;
        if (projectManager.CurrentGroup?.AbsolutePath is { } current)
            return current;
        return project.AbsolutePath is { } own && listedBy.TryGetValue(Path.GetFullPath(own), out var last) ? last : null;
    }

    /// <summary>
    /// Where writing a project's own file at <paramref name="path"/> would land outside its group file's folder (#5983),
    /// followed through any link, as <see cref="OutsideTargets"/> judges a member against its project's folder. A group
    /// file from a download can list a project anywhere, as <c>Project=..\..\elsewhere\P.vbp</c>, and a save of the group,
    /// or of that project, rewrites it. The answer is kept for the group file, which <paramref name="groupFile"/> names.
    /// Empty with no group file, and for a project whose file isn't written.
    /// </summary>
    /// <remarks>
    /// Whether the file leads outside this computer's own drives is judged from its own folder, so a project opened from a
    /// share keeps it, as it would with no group; one that became a link to another computer still leads outside.
    /// </remarks>
    private List<(string Target, bool Leaves)> GroupOutsideTargets(ProjectDefinition project, string path,
        IReadOnlyList<Destination> destinations, out string groupFile)
    {
        groupFile = "";
        if (!project.Offers.WritesProjectFile || GroupFileFor(destinations, project) is not { } file
            || Path.GetDirectoryName(Path.GetFullPath(file)) is not { } folder)
            return [];
        groupFile = Path.GetFullPath(file);
        var own = Path.GetDirectoryName(LocalPath.FullPath(path)) ?? folder;
        return ConfinedPath.Landing(folder, path) is { } target ? [(target, ConfinedPath.LeavesLocal(own, path))] : [];
    }

    /// <summary>Whether writing <paramref name="document"/>, on its own, to <paramref name="path"/> would leave this computer;
    /// for tests.</summary>
    internal bool LeavesThisComputer(object document, string path)
    {
        var destination = new Destination(document, path);
        return NotLocal(destination, [destination]);
    }

    // Whether saving this destination would write outside this computer's own drives and its project's share. A path
    // picked in this save's own picker is the developer's choice, as it is for the question.
    private bool NotLocal(Destination destination, IReadOnlyList<Destination> destinations) =>
        !destination.Chosen && (OwnFileLeaves(destination) || PickedFileLeaves(destination, destinations)
            || OutsideTargets(destination.Document, destination.Path, destinations, out _).Any(target => target.Leaves));

    /// <summary>
    /// Whether a project's or group's own file leads outside this computer's own drives, judged from its own folder, so one
    /// opened from a share keeps it (#6024). A group save judges a project's file against the group's folder too
    /// (<see cref="GroupOutsideTargets"/>), but with no group nothing did, and a lone project whose <c>.vbp</c> became a link
    /// to <c>\\host\share\P.vbp</c> was read through it before it was written: the check for a change made outside HexIDE
    /// and the project file tab's both followed the link, and Windows connected to that computer, offering it the signed-in
    /// account's credentials. Nothing past the step that leaves is touched to find out.
    /// </summary>
    private static bool OwnFileLeaves(Destination destination) =>
        destination.Document switch
        {
            ProjectDefinition project => project.Offers.WritesProjectFile,
            ProjectGroupDefinition => true,
            _ => false,
        }
        && Path.GetDirectoryName(LocalPath.FullPath(destination.Path)) is { } own
        && ConfinedPath.LeavesLocal(own, destination.Path);

    // A member of a project with no file yet has no project folder to be judged against. Add File gives it the path it was
    // opened from, so it's judged from its own folder, and its companion with it: a folder on the way can have become a link to
    // another computer since. One added from a share is still saved there.
    private bool PickedFileLeaves(Destination destination, IReadOnlyList<Destination> destinations)
    {
        if (destination.Document is not (FormDefinition or ModuleDefinition or RelatedDocumentDefinition))
            return false;
        var project = MemberProject(destination.Document);
        if (ProjectFileFor(project, destinations) is not null
            || Path.GetDirectoryName(LocalPath.FullPath(destination.Path)) is not { } own)
            return false;
        var designer = destination.Document is FormDefinition
            || destination.Document is ModuleDefinition module && DesignerPartOf(module) is not null;
        return ConfinedPath.LeavesLocal(own, destination.Path)
            || designer && CompanionPathOf(project, destination.Path) is { } companion && ConfinedPath.LeavesLocal(own, companion);
    }

    // A companion counts only when it's there. That is asked only of one that stays on this computer or the project's
    // share, since asking it through a link to another computer would contact that computer (#5998). One that leads
    // elsewhere counts, so the save refuses its member.
    private static bool CompanionCounts(string companion, string folder) =>
        !LocalPath.IsLocalOrOn(LocalPath.FullPath(companion), LocalPath.ShareOf(LocalPath.FullPath(folder))) || File.Exists(companion);

    // What a destination would write outside its folder with no consent yet. A path picked in this save is the picker's
    // choice, and is never in it.
    private List<string> Unapproved(Destination destination, IReadOnlyList<Destination> destinations, out string projectFile)
    {
        if (destination.Chosen)
        {
            projectFile = "";
            return [];
        }
        var targets = OutsideTargets(destination.Document, destination.Path, destinations, out projectFile)
            .Select(target => target.Target).ToList();
        var file = projectFile;
        targets.RemoveAll(target => outsideSaves.Allows(file, target));
        return targets;
    }

    /// <summary>
    /// Refuses, before any question, each edited member whose save would write outside this computer's own drives: its file
    /// or its companion leads to another computer, other than the share its project was opened from, or to a device or
    /// namespace path (#5998). A file a project names is never read from there (<see cref="ProjectPathReach"/>), and it is
    /// never written there either. Asking first wouldn't make that safe: the question would name an address the developer
    /// has no reason to recognise, and a Yes would send the write, and for another computer the signed-in account's
    /// credentials, there. So no consent lets it through, one kept in the profile included, and it is refused before any
    /// consent is read. The member stays unsaved, and the status bar says so.
    /// </summary>
    /// <exception cref="OutsideSaveRefusal">
    /// An automation caller's save would write one. It is refused before anything is written, naming the files.
    /// </exception>
    private void RefuseNotLocal(List<Destination> destinations, bool interactive)
    {
        // NotLocal first: it is false for anything but a member, which MemberDirty can't be asked about.
        var refused = destinations.Where(destination => NotLocal(destination, destinations) && MemberDirty(destination.Document)).ToList();
        if (refused.Count == 0)
            return;
        var names = string.Join(", ", refused.Select(destination => Shown(Path.GetFileName(destination.Path))));
        if (!interactive)
            throw new OutsideSaveRefusal(
                $"Cannot save: {names} would be written outside this computer's own drives, which a save never does, so "
                + "nothing was written.");
        foreach (var destination in refused)
            declinedOutside.Add(destination.Document);
        Log.Warning("ProjectService: not writing {Files}, as each leads outside this computer's own drives", names);
        eventBus.Publish(new StatusMessageEvent(string.Format(localization.GetString("Str.StatusBar.SaveOutside.NotLocal"), names)));
    }

    /// <summary>
    /// Asks before a save writes a member outside its project's folder (#5920), naming the files. A Yes is kept in the
    /// profile for this project file and these files; a No leaves those members unwritten this time, and the status bar
    /// says so. A member that hasn't changed isn't asked about, as nothing in it needs writing, and isn't written either.
    /// A path picked in this save's own picker is the developer's choice, and a person's pick is kept as consent. A member
    /// that would be written outside this computer's own drives is refused first, and never asked about
    /// (<see cref="RefuseNotLocal"/>).
    /// </summary>
    /// <exception cref="OutsideSaveRefusal">
    /// An automation caller would need asking. It is never asked, and nothing it does is kept as consent, so the save is
    /// refused before anything is written, naming the files.
    /// </exception>
    private async Task AskOutsideFolderSaves(List<Destination> destinations, bool interactive)
    {
        if (interactive)
            foreach (var destination in destinations.Where(destination => destination.Chosen))
                foreach (var (target, _) in OutsideTargets(destination.Document, destination.Path, destinations, out var file))
                    outsideSaves.Grant(file, target);

        RefuseNotLocal(destinations, interactive);
        var asking = new List<(Destination Destination, string ProjectFile, List<string> Targets)>();
        foreach (var destination in destinations)
            if (!DeclinedOutside(destination.Document)
                && Unapproved(destination, destinations, out var file) is { Count: > 0 } targets && MemberDirty(destination.Document))
                asking.Add((destination, file, targets));
        if (asking.Count == 0)
            return;

        var files = asking.SelectMany(entry => entry.Targets).Distinct(HostFilePath.Comparer).ToList();
        if (!interactive)
            throw new OutsideSaveRefusal(
                $"Cannot save: {string.Join(", ", files)} would be written outside "
                + OutsideOf(asking.Select(entry => entry.Destination.Document))
                + ". That needs the developer's consent, given once in the IDE, so nothing was written.");

        var projects = asking.Select(entry => entry.ProjectFile).Distinct(HostFilePath.Comparer).ToList();
        if (await AskToWriteOutside(projects, files))
        {
            foreach (var (_, projectFile, targets) in asking)
                foreach (var target in targets)
                    outsideSaves.Grant(projectFile, target);
            return;
        }

        foreach (var entry in asking)
            declinedOutside.Add(entry.Destination.Document);
        // A project's own file is outside its group's folder, and a member outside its project's: each is said as it is.
        foreach (var (key, kind) in new[] { ("Str.StatusBar.SaveOutside.NotSaved", false), ("Str.StatusBar.SaveOutside.GroupNotSaved", true) })
        {
            var names = string.Join(", ", asking.Where(entry => entry.Destination.Document is ProjectDefinition == kind)
                .Select(entry => Shown(Path.GetFileName(entry.Destination.Path))));
            if (names.Length == 0)
                continue;
            Log.Information("ProjectService: not writing {Files} outside {Folder}, as the developer declined", names,
                kind ? "the project group's folder" : "the project's folder");
            eventBus.Publish(new StatusMessageEvent(string.Format(localization.GetString(key), names)));
        }
    }

    // In an automation caller's refusal, which isn't localised: the folder each file would be written outside.
    private static string OutsideOf(IEnumerable<object> documents)
    {
        var projects = documents.Select(document => document is ProjectDefinition).Distinct().ToList();
        return projects.Count > 1 ? "the folder of the project or project group that lists it"
            : projects[0] ? "the project group's folder" : "the project's folder";
    }

    // The question itself, naming the project files, their folders and the files outside, and whether the answer was Yes.
    private async Task<bool> AskToWriteOutside(IReadOnlyList<string> projects, IReadOnlyList<string> files)
    {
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
            layout: MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt);
        return answer == MessageBoxResult.Yes;
    }

    /// <summary>
    /// Whether a carried file may be written at <paramref name="path"/>, judged as a member's save is (#6002). A carried
    /// file's editor writes it itself, so it asks here first.
    /// <list type="bullet">
    /// <item>Inside its project's folder, or with consent kept for it, it may.</item>
    /// <item>Outside this computer's own drives it may not, whatever consent says, and nothing is asked (#5998).</item>
    /// <item>Otherwise the developer is asked, as for a member: a Yes is kept in the profile, and a No isn't.</item>
    /// </list>
    /// A refusal or a No is said in the status bar, and the file stays unsaved.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// An automation caller would need asking, or the file leads outside this computer's own drives. It is never asked,
    /// and nothing is written.
    /// </exception>
    public Task<bool> MayWriteCarriedFile(RelatedDocumentDefinition document, string path, bool interactive = true) =>
        MayWriteAlone(document, path, interactive);

    /// <summary>
    /// Whether the project file tab may write a project's own file at <paramref name="path"/>: by the rules a group save
    /// follows for it (#5983), applied as <see cref="MayWriteCarriedFile"/> applies a member's. With no group file, or the
    /// file in the group's folder, it may.
    /// </summary>
    internal Task<bool> MayWriteProjectFile(ProjectDefinition project, string path) => MayWriteAlone(project, path, interactive: true);

    // One file written by its own command, not by a save of its project or group.
    private async Task<bool> MayWriteAlone(object document, string path, bool interactive)
    {
        List<Destination> destinations = [new(document, path)];
        var name = Shown(Path.GetFileName(path));
        if (NotLocal(destinations[0], destinations))
        {
            if (!interactive)
                throw new OutsideSaveRefusal(
                    $"Cannot save: {name} would be written outside this computer's own drives, which a save never does, so "
                    + "nothing was written.");
            return RefusedNotLocal();
        }
        if (Unapproved(destinations[0], destinations, out var projectFile) is not { Count: > 0 } targets)
            return true;
        if (!interactive)
            throw new OutsideSaveRefusal(
                $"Cannot save: {string.Join(", ", targets)} would be written outside {OutsideOf([document])}. That needs the "
                + "developer's consent, given once in the IDE, so nothing was written.");
        if (!await AskToWriteOutside([projectFile], targets))
            return Declined();
        foreach (var target in targets)
            outsideSaves.Grant(projectFile, target);
        // The question was awaited, so where the write would land is judged again, as DropUnapprovedOutside does for
        // members: a link changed while the question was open can't take the write off this computer, or anywhere the Yes
        // didn't cover.
        return StillMayWrite(document, path);

        bool RefusedNotLocal() => RefuseOne(document, name, notLocal: true);
        bool Declined() => RefuseOne(document, name, notLocal: false);
    }

    /// <summary>
    /// Whether a file written by its own command may still be written where it lands now, judged again with no question.
    /// For a write that follows awaited steps after <see cref="MayWriteAlone"/>: a link changed meanwhile can't take it off
    /// this computer, or anywhere consent doesn't cover. When it may not, the status bar says why.
    /// </summary>
    private bool StillMayWrite(object document, string path)
    {
        List<Destination> destinations = [new(document, path)];
        var name = Shown(Path.GetFileName(path));
        if (NotLocal(destinations[0], destinations))
            return RefuseOne(document, name, notLocal: true);
        return Unapproved(destinations[0], destinations, out _) is { Count: > 0 } ? RefuseOne(document, name, notLocal: false) : true;
    }

    // Says why one file wasn't written, and answers false.
    private bool RefuseOne(object document, string name, bool notLocal)
    {
        if (notLocal)
        {
            Log.Warning("ProjectService: not writing {File}, as it leads outside this computer's own drives", name);
            eventBus.Publish(new StatusMessageEvent(string.Format(localization.GetString("Str.StatusBar.SaveOutside.NotLocal"), name)));
            return false;
        }
        Log.Information("ProjectService: not writing {File} outside {Folder} without consent", name, OutsideOf([document]));
        eventBus.Publish(new StatusMessageEvent(string.Format(localization.GetString(document is ProjectDefinition
            ? "Str.StatusBar.SaveOutside.GroupNotSaved" : "Str.StatusBar.SaveOutside.NotSaved"), name)));
        return false;
    }

    private static string Shown(string name) => HexIDE.IDE.CodeTrust.Shown(name, most: 260);

    /// <summary>
    /// Drops every member that would write outside its project's folder with no consent, asked about or not (#5920), and
    /// every one that would write outside this computer's own drives, whatever consent says (#5998). Run after the last question, with
    /// nothing awaited between it and the writes, so a declined member, or one a later picker let a reload change, can't be
    /// written.
    /// </summary>
    private void DropUnapprovedOutside(List<Destination> destinations)
    {
        var unapproved = destinations.Where(destination =>
            NotLocal(destination, destinations) || Unapproved(destination, destinations, out _).Count > 0).ToList();
        destinations.RemoveAll(unapproved.Contains);
    }
}
