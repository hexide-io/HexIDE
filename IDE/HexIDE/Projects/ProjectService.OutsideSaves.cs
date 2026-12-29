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
    /// nothing would land outside. A project's own file is judged against its group's folder, and what has neither a project's
    /// folder nor a group's against its own.
    /// </summary>
    /// <param name="isReplaced">Which links the save replaces by a file (<see cref="ReplacedLinks"/>). Null where only whether one leads off this computer
    /// matters, since one that does is never among them.</param>
    private List<Outside> OutsideTargets(object document, string path,
        IReadOnlyList<Destination> destinations, Func<string, string, bool>? isReplaced, out string projectFile)
    {
        projectFile = "";
        if (document is ProjectDefinition { Offers.WritesProjectFile: false })
            return [];
        if (document is ProjectDefinition listed && GroupFileFor(destinations, listed) is { } groupFile)
            return GroupOutsideTargets(path, groupFile, isReplaced, out projectFile);
        if (document is ProjectDefinition or ProjectGroupDefinition || ProjectFileFor(MemberProject(document), destinations) is not { } file)
        {
            // A lone project's own file, a group's, and a member of a project with no file yet: they're where the developer opened or picked them, so nothing but
            // their own folder judges them. One that is a link out of it is somewhere else (#8756). One opened from a share is still saved there, and one that has
            // become a link to another computer isn't, or Windows would offer that the signed-in account's credentials (#6024). The answer is kept for the file.
            projectFile = LocalPath.FullPath(path);
            return LedOutOf(Path.GetDirectoryName(projectFile), document, path, isReplaced);
        }
        projectFile = Path.GetFullPath(file);
        return LedOutOf(Path.GetDirectoryName(projectFile), document, path, isReplaced);
    }

    /// <summary>A file outside the folder a save is judged by, which it would write, or copy into the folder.</summary>
    /// <param name="Target">Where it is, with every link followed.</param>
    /// <param name="Leaves">Whether that's outside this computer's own drives and the share the project was opened from.</param>
    /// <param name="Link">The link to it that the save replaces by a file with what it holds, or null where it's written itself.</param>
    private readonly record struct Outside(string Target, bool Leaves, string? Link = null);

    private List<Outside> LedOutOf(string? folder, object document, string path, Func<string, string, bool>? isReplaced)
    {
        // A carried file's editor always follows a link.
        if (document is RelatedDocumentDefinition)
            isReplaced = null;
        var targets = new List<Outside>();
        if (folder is not null)
            foreach (var candidate in FilesOf(document, path))
                if (candidate == path || CompanionCounts(candidate, folder))
                    targets.AddRange(OutsideOf(folder, folder, candidate, isReplaced));
        return targets;
    }

    // What a write to path has to do with files outside folder, and whether that's off this computer and the share that from is on. A link the save replaces isn't
    // followed, so the file it leads to isn't written. But what that holds comes into the folder, where others may get to read it: a project from somewhere else can
    // have a link to anything of the user's. So that counts as well, as what it is.
    private static List<Outside> OutsideOf(string folder, string from, string path, Func<string, string, bool>? isReplaced)
    {
        var target = ConfinedPath.Landing(folder, path);
        if (isReplaced is not null && Path.GetDirectoryName(LocalPath.FullPath(path)) is { } own)
        {
            var outside = HostFilePath.Comparer.Equals(own, folder) ? null : ConfinedPath.Landing(folder, own);
            // Asked only where it makes a difference, since it looks at every open file.
            if ((target ?? outside) is not null && isReplaced(path, from))
            {
                var both = new List<Outside>();
                if (outside is not null)
                    both.Add(new(Path.Join(outside, Path.GetFileName(path)), ConfinedPath.LeavesLocal(from, own)));
                if (target is not null)
                    both.Add(new(target, ConfinedPath.LeavesLocal(from, path), path));
                return both;
            }
        }
        return target is null ? [] : [new(target, ConfinedPath.LeavesLocal(from, path))];
    }

    // Whether what's judged is judged against a project group's folder, for the words that say so.
    private bool IsJudgedByGroup(object document, IReadOnlyList<Destination> destinations) =>
        document is ProjectGroupDefinition || document is ProjectDefinition project && GroupFileFor(destinations, project) is not null;

    // Where a picked path is, outside the folder it's judged against by later saves, with an existing companion. A link there is replaced and not followed, so only
    // the links of its folder count (#8756).
    private List<string> PickedOutside(Destination destination, IReadOnlyList<Destination> destinations, out string projectFile)
    {
        OutsideTargets(destination.Document, destination.Path, destinations, isReplaced: null, out projectFile);
        var targets = new List<string>();
        if (Path.GetDirectoryName(projectFile) is { } folder)
            foreach (var path in FilesOf(destination.Document, destination.Path))
                if ((path == destination.Path || CompanionCounts(path, folder)) && Path.GetDirectoryName(LocalPath.FullPath(path)) is { } own
                    && ConfinedPath.Landing(folder, own) is { } outside)
                    targets.Add(Path.Join(outside, Path.GetFileName(path)));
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
    /// </summary>
    /// <remarks>
    /// Whether the file leads outside this computer's own drives is judged from its own folder, so a project opened from a
    /// share keeps it, as it would with no group; one that became a link to another computer still leads outside.
    /// </remarks>
    private static List<Outside> GroupOutsideTargets(string path, string file, Func<string, string, bool>? isReplaced, out string groupFile)
    {
        groupFile = Path.GetFullPath(file);
        if (Path.GetDirectoryName(groupFile) is not { } folder)
            return [];
        var own = Path.GetDirectoryName(LocalPath.FullPath(path)) ?? folder;
        return OutsideOf(folder, own, path, isReplaced);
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
        !destination.Chosen && OutsideTargets(destination.Document, destination.Path, destinations, isReplaced: null, out _)
            .Any(target => target.Leaves);

    // A companion counts only when it's there. That is asked only of one that stays on this computer or the project's
    // share, since asking it through a link to another computer would contact that computer (#5998). One that leads
    // elsewhere counts, so the save refuses its member.
    private static bool CompanionCounts(string companion, string folder) =>
        !LocalPath.IsLocalOrOn(LocalPath.FullPath(companion), LocalPath.ShareOf(LocalPath.FullPath(folder))) || File.Exists(companion);

    // What a destination would write outside its folder with no consent yet. A path picked in this save is the picker's
    // choice, and is never in it.
    private List<Outside> Unapproved(Destination destination, IReadOnlyList<Destination> destinations, Func<string, string, bool> isReplaced, out string projectFile)
    {
        if (destination.Chosen)
        {
            projectFile = "";
            return [];
        }
        var targets = OutsideTargets(destination.Document, destination.Path, destinations, isReplaced, out projectFile);
        var file = projectFile;
        targets.RemoveAll(target => target.Link is { } link ? mayCopy.Contains((link, target.Target)) : outsideSaves.Allows(file, target.Target));
        return targets;
    }

    // What the developer said Yes to: a link that gives way to a copy of the file it leads to. For this session, and not in the profile. Consent to write that file
    // is another matter, and covers no copy.
    private readonly HashSet<(string Link, string Target)> mayCopy = [];

    private void Grant(string projectFile, Outside target)
    {
        if (target.Link is { } link) mayCopy.Add((link, target.Target));
        else outsideSaves.Grant(projectFile, target.Target);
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
                foreach (var target in PickedOutside(destination, destinations, out var file))
                    outsideSaves.Grant(file, target);

        RefuseNotLocal(destinations, interactive);
        var asking = new List<(Destination Destination, string ProjectFile, List<Outside> Targets)>();
        var isReplaced = ReplacedLinks(destinations);
        foreach (var destination in destinations)
            if (!DeclinedOutside(destination.Document)
                && Unapproved(destination, destinations, isReplaced, out var file) is { Count: > 0 } targets && MemberDirty(destination.Document))
                asking.Add((destination, file, targets));
        if (asking.Count == 0)
            return;

        if (!interactive)
            throw RefusalToAsk([.. asking.SelectMany(entry => entry.Targets)],
                OutsideOf(asking.Select(entry => IsJudgedByGroup(entry.Destination.Document, destinations))));

        // Two questions, since one Yes writes a file outside and the other copies one in. A member that needs both is saved after both.
        foreach (var copies in new[] { false, true })
        {
            var these = asking.Where(entry => entry.Targets.Exists(target => target.Link is not null == copies)).ToList();
            if (these.Count == 0)
                continue;
            if (await AskOutside([.. these.Select(entry => entry.ProjectFile).Distinct(HostFilePath.Comparer)],
                    [.. these.SelectMany(entry => entry.Targets).Where(target => target.Link is not null == copies)], copies))
                foreach (var (_, projectFile, targets) in these)
                    foreach (var target in targets.Where(target => target.Link is not null == copies))
                        Grant(projectFile, target);
            else
            {
                foreach (var entry in these)
                    declinedOutside.Add(entry.Destination.Document);
                asking.RemoveAll(these.Contains);
                SayNotSaved(these);
            }
        }

        void SayNotSaved(List<(Destination Destination, string ProjectFile, List<Outside> Targets)> declined)
        {
            // A project's own file is outside its group's folder, and a member outside its project's: each is said as it is.
            foreach (var (key, kind) in new[] { ("Str.StatusBar.SaveOutside.NotSaved", false), ("Str.StatusBar.SaveOutside.GroupNotSaved", true) })
            {
                var names = string.Join(", ", declined.Where(entry => IsJudgedByGroup(entry.Destination.Document, destinations) == kind)
                    .Select(entry => Shown(Path.GetFileName(entry.Destination.Path))));
                if (names.Length == 0)
                    continue;
                Log.Information("ProjectService: not writing {Files} outside {Folder}, as the developer declined", names,
                    kind ? "the project group's folder" : "the project's folder");
                eventBus.Publish(new StatusMessageEvent(string.Format(localization.GetString(key), names)));
            }
        }
    }

    // An automation caller is never asked. What it's told isn't localised.
    private static OutsideSaveRefusal RefusalToAsk(IReadOnlyList<Outside> targets, string folder)
    {
        var said = new List<string>();
        var written = targets.Where(target => target.Link is null).Select(target => target.Target).Distinct(HostFilePath.Comparer).ToList();
        if (written.Count > 0)
            said.Add($"{string.Join(", ", written)} would be written outside {folder}. That needs the developer's consent, given once in the IDE");
        foreach (var (target, _, link) in targets.Where(target => target.Link is not null).Distinct())
            said.Add($"{Path.GetFileName(link)} is a link to {target}, which something else that's open has too, so the save would copy what that file holds into "
                + $"{folder}. That needs the developer's consent, given in the IDE");
        return new($"Cannot save: {string.Join(", and ", said)}, so nothing was written.");
    }

    // In an automation caller's refusal, which isn't localised: the folder each file would be written outside.
    private static string OutsideOf(IEnumerable<bool> judgedByGroup)
    {
        var groups = judgedByGroup.Distinct().ToList();
        return groups.Count > 1 ? "the folder of the project or project group that lists it"
            : groups[0] ? "the project group's folder" : "the project's folder";
    }

    // The question itself, naming the project files, their folders and the files outside, and whether the answer was Yes.
    private async Task<bool> AskOutside(IReadOnlyList<string> projects, IReadOnlyList<Outside> targets, bool copies)
    {
        var files = targets.Select(target => target.Target).Distinct(HostFilePath.Comparer).ToList();
        const int listed = 10;
        // Each name as it reads on one line: a newline or a right-to-left override in a file name could fake a line or
        // reverse what follows it (hexide-sign's review).
        var shown = string.Join("\n", files.Take(listed).Select(file => "  • " + Shown(file)));
        if (files.Count > listed)
            shown += "\n  " + string.Format(localization.GetString("Str.Dialog.SaveOutside.More"), files.Count - listed);
        var answer = await windowManager.MessageBox(
            string.Format(localization.GetString(copies ? "Str.Dialog.SaveOutside.CopyPrompt" : "Str.Dialog.SaveOutside.Prompt"),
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
        if (Unapproved(destinations[0], destinations, ReplacedLinks(destinations), out var projectFile) is not { Count: > 0 } targets)
            return true;
        if (!interactive)
            throw RefusalToAsk(targets, OutsideOf([IsJudgedByGroup(document, destinations)]));
        foreach (var asked in targets.GroupBy(target => target.Link is not null))
            if (!await AskOutside([projectFile], [.. asked], copies: asked.Key))
                return Declined();
        foreach (var target in targets)
            Grant(projectFile, target);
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
        return Unapproved(destinations[0], destinations, ReplacedLinks(destinations), out _) is { Count: > 0 } ? RefuseOne(document, name, notLocal: false) : true;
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
        var byGroup = IsJudgedByGroup(document, []);
        Log.Information("ProjectService: not writing {File} outside {Folder} without consent", name, OutsideOf([byGroup]));
        eventBus.Publish(new StatusMessageEvent(string.Format(localization.GetString(byGroup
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
    private void DropUnapprovedOutside(List<Destination> destinations, Dictionary<string, Noted> leads)
    {
        var unapproved = destinations.Where(destination =>
            NotLocal(destination, destinations) || Unapproved(destination, destinations, (path, _) => leads[path].IsShared, out _).Count > 0).ToList();
        destinations.RemoveAll(unapproved.Contains);
    }

    // Where each file about to be written leads, by its path. It's noted before that is judged, so a link that changes in between is judged as it is by then, or
    // found by the last look. Set only while files are written, as agreed is.
    private Dictionary<string, Noted>? leadsTo;

    /// <summary>Where a path led when that was judged, and the file to write for it.</summary>
    /// <param name="IsShared">It's a link to a file that another open file is or leads to, so it's replaced and not followed.</param>
    private sealed record Noted(ConfinedPath.Lead To, string? Share, string File, bool IsShared)
    {
        /// <summary>Whether there's anything at <paramref name="path"/>. A link to another computer is, and isn't followed to find out.</summary>
        public bool IsThere(string path) => To.Leaves || System.IO.File.Exists(path);
    }

    // A link is followed only for a file that a project already has, when it's saved where it is: there HexIDE has read the file behind it. At any other name, one
    // picked in Save As above all, the save puts a file of its own in the link's place, since that name is what was asked for and nobody named the file behind it.
    //
    // Nor is one followed to a file that something else open is, or leads to as well. Each has its own text, and written to one file the later would replace the
    // earlier. So the link becomes a file, and both are kept.
    private Noted LeadOf(string path, string? folder, bool follow, Lazy<ILookup<string, string>> open)
    {
        var share = LocalPath.ShareOf(folder ?? Path.GetDirectoryName(LocalPath.FullPath(path)));
        var to = ConfinedPath.Behind(path, share);
        // The same path again isn't another file: that's one which several projects have, and a save asks about their copies.
        var shared = follow && to.File != path && open.Value[LocalPath.ExpandedIfLocal(to.File, share)].Any(other => !IsItsOwnFile(other, path));
        return new(to, share, follow && !shared ? to.File : path, shared);
    }

    // Which paths, each judged from a folder, are links that the save replaces, by what's open now. A file about to be written goes by what was noted.
    private Func<string, string, bool> ReplacedLinks(IReadOnlyList<Destination> destinations)
    {
        var open = OpenFiles(destinations);
        return (path, folder) => (leadsTo?.GetValueOrDefault(path) ?? LeadOf(path, folder, follow: true, open)).IsShared;
    }

    // What the projects and the group have open, and what this save writes, by the file that each is or leads to. Found once for all of a save's files, and only
    // where one of them is a link.
    private Lazy<ILookup<string, string>> OpenFiles(IReadOnlyList<Destination> destinations) => new(() =>
    {
        var files = projectManager.LoadedProjects.SelectMany(project => project.Forms.Concat<object>(project.Modules).Concat(project.RelatedDocuments)
                .SelectMany(member => (member is RelatedDocumentDefinition carried ? carried.AbsolutePath : OwnPath(member)) is { } own ? FilesOf(member, own) : [])
                .Append(project.AbsolutePath))
            .Append(projectManager.CurrentGroup?.AbsolutePath)
            .Concat(destinations.SelectMany(destination => FilesOf(destination.Document, destination.Path)));
        return files.OfType<string>().Select(path => (Path: path, File: FileOf(path))).Where(open => open.File is not null)
            .ToLookup(open => open.File!, open => open.Path, HostFilePath.OneFile);

        static string? FileOf(string path)
        {
            var full = LocalPath.FullPath(path);
            var share = LocalPath.ShareOf(Path.GetDirectoryName(full));
            return LocalPath.Follow(full, share) is { Stays: true } real ? LocalPath.ExpandedIfLocal(real.Path, share) : null;
        }
    });

    private Dictionary<string, Noted> LeadsOf(IReadOnlyList<Destination> destinations)
    {
        var leads = new Dictionary<string, Noted>(StringComparer.Ordinal);
        var open = OpenFiles(destinations);
        foreach (var destination in destinations)
        {
            var own = destination.Document switch
            {
                ProjectDefinition project => project.AbsolutePath,
                ProjectGroupDefinition group => group.AbsolutePath,
                var member => MemberPath(member)
            };
            var staysThere = !destination.Chosen && IsItsOwnFile(own, destination.Path);
            var folder = staysThere && destination.Document is FormDefinition or ModuleDefinition or RelatedDocumentDefinition
                && ProjectFileFor(MemberProject(destination.Document), destinations) is { } file ? Path.GetDirectoryName(LocalPath.FullPath(file)) : null;
            foreach (var path in FilesOf(destination.Document, destination.Path))
                leads[path] = LeadOf(path, folder, follow: staysThere, open);
        }
        return leads;
    }

    // A document's own file, and a designer's companion, whether it's there or not.
    private string[] FilesOf(object document, string path) =>
        (document is FormDefinition || document is ModuleDefinition module && DesignerPartOf(module) is not null)
        && CompanionPathOf(MemberProject(document), path) is { } companion ? [path, companion] : [path];

    /// <summary>
    /// The file to write for <paramref name="path"/>, which can be the one a link there leads to (#8756), and the last look at whether it still leads there. That
    /// was judged, and perhaps asked about, so a link that has changed since is a file that changed meanwhile (#8945).
    /// </summary>
    /// <returns><c>IsThere</c> is whether there's anything at <paramref name="path"/>. A link to another computer is, and isn't followed to find out.</returns>
    private (string File, Func<bool> IsThere, Action StillLeadsThere) Behind(string path)
    {
        var noted = leadsTo?.GetValueOrDefault(path) ?? LeadOf(path, null, follow: false, OpenFiles([]));
        return (noted.File, () => noted.IsThere(path), () =>
        {
            if (!IsStillReplaced(path) && ConfinedPath.Behind(path, noted.Share) != noted.To)
                throw agreed is null ? RefusalOf(path) : new ChangedMeanwhile(path);
        });
    }

    // Whether path is a link that gets a file of its own, and still a link on this computer. Replacing it loses nothing that a file holds, so it doesn't matter what
    // that one holds by now, or whether another of this save's files took the place of a link on the way.
    private bool IsStillReplaced(string path) =>
        leadsTo?.GetValueOrDefault(path) is { IsShared: true } noted && ConfinedPath.Behind(path, noted.Share) is { Leaves: false } now && now.File != path;
}
