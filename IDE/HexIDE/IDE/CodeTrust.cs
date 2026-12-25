using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Shared;

namespace HexIDE.IDE;

/// <summary>Where a file of code came from, when that isn't this computer (#1121).</summary>
public enum CodeOrigin
{
    /// <summary>The operating system marks the file as downloaded; see <see cref="DownloadMark"/>.</summary>
    Downloaded,

    /// <summary>The project was read from an Office document, whose macros Office itself would not run unasked.</summary>
    OfficeDocument,

    /// <summary>
    /// The project names it, but HexIDE didn't open it, for naming another computer, a device or a file stream (#5920). HexIDE
    /// never runs it, but a program that reads the project's file itself could, so a build with one waits on it, and so does
    /// what a language server may be told about (#7484). <see cref="UntrustedFile.Path"/> is where the path its file wrote leads.
    /// </summary>
    Refused,

    /// <summary>
    /// Its path leads off this computer, as when a member's folder became a link to a share after the project loaded, so its
    /// mark wasn't read: reading it would contact that host (#6906, #6914). It is asked about as marked code is.
    /// </summary>
    OffThisComputer,
}

/// <summary>What the code-trust question comes before (#7413).</summary>
public enum CodeUse
{
    /// <summary>A run of the code: F5, a debug session, or a build whose program is then started.</summary>
    Run,

    /// <summary>A build that may run the code, such as Make with VB6.</summary>
    Build,
}

/// <summary>A file whose code came from outside this computer.</summary>
public sealed record UntrustedFile(string Path, CodeOrigin Origin)
{
    /// <summary>
    /// For a refused path, the text its file wrote, which the question shows; <see cref="Path"/> is where that leads, which an
    /// answer is kept against (#7484).
    /// </summary>
    public string? Written { get; init; }
}

/// <summary>What a question about code from outside this computer lists.</summary>
/// <param name="Files">Each file and where it came from, one to a line, as text safe to show.</param>
/// <param name="RemovesMark">Whether a Yes also takes the download mark off any of them.</param>
internal sealed record CodeTrustQuestion(string Files, bool RemovesMark);

/// <summary>
/// Asks before running code that came from outside this computer: a file the operating system marks as downloaded, or a
/// project read from an Office document (#1121). HexIDE's interpreter runs code with the developer's own rights and none
/// of Office's macro security, so a workbook or a project someone sent must not run unasked.
/// </summary>
/// <remarks>
/// <para>
/// Opening a project never runs its code: no <c>Form_Load</c>, no <c>Sub Main</c>, no <c>UserControl_Initialize</c>, and
/// nothing like Office's <c>Workbook_Open</c> or <c>AutoOpen</c>. This is the question every route that starts the code
/// asks first.
/// </para>
/// <para>
/// A file's mark is read when HexIDE reads the file (<see cref="Observe"/>), and again before a run. A mark seen once
/// stands for the session. Until its code is allowed to run, a save writes the mark it saw onto the new file, which would
/// otherwise carry none (<see cref="MarkToKeep(string)"/>), so an edit can't make downloaded code local (#7511). Code crash
/// recovery puts back from a backup taken while it was to keep its mark is downloaded code again, by its file or, with no
/// file of its own, by the member it was put back into (<see cref="Recovered"/>), so a crash can't make it local either (#7619).
/// </para>
/// <para>
/// A Yes holds for those files for the rest of the session, in every project that includes them, and is remembered past
/// it in the files themselves: the mark is removed from each file the question listed as downloaded, as Windows' Unblock
/// does, where HexIDE read that mark itself and the file still holds what HexIDE last read or wrote. A No leaves every
/// mark. A file whose mark appears later is asked about on its own.
/// </para>
/// </remarks>
public sealed class CodeTrust
{
    private readonly IWindowManager windows;
    private readonly ILocalizationService localization;
    private readonly Func<string, bool>? isDownloaded;
    private readonly IFileBaselineStore? baselines;
    private readonly Evidence evidence;
    // Each mark HexIDE read itself, as its platform keeps it, for a save to write again and a Yes to remove (#7511). A file
    // taken as marked without being read (ProjectPathReach) has none here, and nothing here touches it.
    private readonly Dictionary<string, byte[]> readMarks = new(HostFilePath.Comparer);
    // The files a language server was answered No about this session, so they aren't asked about again. It holds nothing back
    // by itself: what isn't told waits either way.
    private readonly HashSet<string> notTold = new(HostFilePath.Comparer);
    // A file's mark is recorded from the loader's read callback, which can run off the UI thread.
    private readonly Lock gate = new();

    /// <param name="windows">Where the question is shown.</param>
    /// <param name="localization">Its words.</param>
    /// <param name="isDownloaded">Whether a file is marked, for a test; the platform's mark (<see cref="DownloadMark"/>)
    /// otherwise.</param>
    /// <param name="baselines">What HexIDE last read or wrote of each file. A Yes removes a mark only from a file that still
    /// holds it, so none without them.</param>
    public CodeTrust(IWindowManager windows, ILocalizationService localization, Func<string, bool>? isDownloaded = null,
        IFileBaselineStore? baselines = null)
    {
        this.windows = windows;
        this.localization = localization;
        this.isDownloaded = isDownloaded;
        this.baselines = baselines;
        evidence = new Evidence(() => HoldsMore?.Invoke());
    }

    /// <summary>
    /// What holds a project's code back, and what lets it go: the one place either is written, so nothing can hold a project
    /// without <see cref="HoldsMore"/> saying so (#7906). Every member is called under <see cref="gate"/>.
    /// </summary>
    /// <remarks>
    /// A language server may be told about a project until something here holds it. Two ways of holding one were added after
    /// the gate that asks, each right by itself, and the gate went on giving the answer it had kept.
    /// </remarks>
    private sealed class Evidence(Action holdsMore)
    {
        private readonly HashSet<string> marked = new(HostFilePath.Comparer);
        private readonly HashSet<string> approved = new(HostFilePath.Comparer);
        // What a language server may be told about this session (#7484). Kept apart from what may run: a Yes to a server is
        // consent to a reader, never to running code, while a Yes to running clears the server question too.
        private readonly HashSet<string> told = new(HostFilePath.Comparer);
        // Code crash recovery put back from a backup taken while it was to keep a mark, as a member with no file of its own
        // (#7619). Nothing names it by a path, so it is kept against the member itself, by reference and weakly, under the
        // key it is asked about by. A member is only ever added to or removed from a project, never swapped for another
        // object holding the same code, so the record can't be left behind while the code goes on.
        private readonly ConditionalWeakTable<object, string> recovered = new();

        /// <summary>Counts every change, so an answer worked out before one can be told from the current one.</summary>
        public int Version { get; private set; }

        public bool IsMarked(string path) => marked.Contains(path);

        public bool IsApproved(string path) => approved.Contains(path);

        public bool IsTold(string path) => told.Contains(path);

        /// <summary>The key a member put back by crash recovery is asked about by, while it has no file of its own; else null.</summary>
        public string? RecoveredKey(object member) => recovered.TryGetValue(member, out var key) ? key : null;

        /// <summary>Takes a file as one from outside this computer.</summary>
        public void Mark(string path)
        {
            if (marked.Add(path))
                Hold();
        }

        /// <summary>Takes a member with no file of its own as code from outside this computer.</summary>
        public void Recover(object member, string key)
        {
            recovered.AddOrUpdate(member, key);
            Hold();
        }

        /// <summary>Lets a file's code run, which lets a language server be told about it too.</summary>
        public void Approve(string path)
        {
            if (approved.Add(path))
                Version++;
        }

        /// <summary>Lets a language server be told about a file.</summary>
        public void Tell(string path)
        {
            if (told.Add(path))
                Version++;
        }

        /// <summary>A recovered member has a file of its own now, which stands for it.</summary>
        public void Settle(object member)
        {
            if (recovered.Remove(member))
                Version++;
        }

        private void Hold()
        {
            Version++;
            holdsMore();
        }
    }

    /// <summary>
    /// Raised when something came to hold code back, which can hold a project a language server was already told about (#7906).
    /// It is raised under this class's lock, on whichever thread found it, so a handler only notes it.
    /// </summary>
    internal event Action? HoldsMore;

    /// <summary>Changes whenever what is held, allowed or told changes, for a reader that keeps an answer.</summary>
    internal int EvidenceVersion
    {
        get { lock (gate) return evidence.Version; }
    }

    /// <summary>Reads a file's mark as its platform keeps it: <see cref="DownloadMark.Read"/>, or a test's own.</summary>
    internal Func<string, byte[]?> ReadMark { get; init; } = DownloadMark.Read;

    /// <summary>
    /// Writes a mark onto a file, false where its volume can't hold one: <see cref="DownloadMark.Write"/>, or a test's own.
    /// </summary>
    internal Func<string, byte[], bool> WriteMark { get; init; } = DownloadMark.Write;

    /// <summary>Removes a file's mark, true once it carries none: <see cref="DownloadMark.Remove"/>, or a test's own.</summary>
    internal Func<string, bool> RemoveMark { get; init; } = DownloadMark.Remove;

    /// <summary>The files being asked about while the question is up, for automation to report; null otherwise.</summary>
    public IReadOnlyList<UntrustedFile>? Asking { get; private set; }

    /// <summary>Raised once a question this asked is closed, whatever the answer: to run code, or to tell a language server.</summary>
    public event Action? Answered;

    /// <summary>Records the mark of a file HexIDE has just read.</summary>
    public void Observe(string path) => IsMarked(path);

    /// <summary>
    /// Records that a file's code was saved under a new name. A Save As writes a new file, which carries no mark, so the
    /// mark, and any Yes given, follows the code there for the rest of the session.
    /// </summary>
    public void Moved(string from, string to)
    {
        if (HostFilePath.Comparer.Equals(Full(from), Full(to)))
            return;
        // Judged by the walk before its mark is read (#6906): a member's folder that became a link to a share after load led
        // there, and asking whether the old file exists contacted that host. One that leaves, unless to the share the new
        // name is on, is taken as marked without being read, as Unapproved takes it.
        if (!ProjectPathReach.MayRead(Full(from), Path.GetDirectoryName(Full(to))) || IsMarked(from))
            lock (gate)
                evidence.Mark(Full(to));
        lock (gate)
        {
            if (evidence.IsApproved(Full(from)))
                evidence.Approve(Full(to));
            if (evidence.IsTold(Full(from)))
                evidence.Tell(Full(to));
            if (readMarks.TryGetValue(Full(from), out var mark))
                readMarks[Full(to)] = mark;
        }
    }

    /// <summary>
    /// The mark a save of <paramref name="from"/>'s code is to write onto the new file, whether to the same name or another
    /// (#7511): the one HexIDE read, for as long as it is still recorded, or <see cref="DownloadMark.Fallback"/> for one
    /// taken as marked without being read, until its code is allowed to run. Null for a file nothing marks, and for one
    /// whose mark a Yes removed.
    /// </summary>
    /// <remarks>
    /// A Yes drops the record only once it has removed the mark. One it left, because the file had changed on disk, the
    /// removal failed, or it is an Office document's, goes on being written, so a later save can't drop a mark the Yes
    /// didn't remove, and the next session asks.
    /// </remarks>
    internal byte[]? MarkToKeep(string from)
    {
        var full = Full(from);
        lock (gate)
        {
            if (readMarks.TryGetValue(full, out var mark))
                return mark;
            return evidence.IsApproved(full) || !evidence.IsMarked(full) ? null : DownloadMark.Fallback;
        }
    }

    /// <summary>The files of <paramref name="project"/>'s code that came from outside this computer and haven't been allowed to run.</summary>
    /// <param name="project">The project.</param>
    /// <param name="hexIdeRuns">True when HexIDE's own engine runs the code, which is only the code HexIDE loaded. Anything
    /// else, such as VB6, reads the project's file itself, so what its kept lines name is asked about too
    /// (<see cref="ProjectCodeFiles.KeptBy"/>).</param>
    public IReadOnlyList<UntrustedFile> Unapproved(ProjectDefinition project, bool hexIdeRuns = false)
    {
        var found = new List<UntrustedFile>();
        // The paths in the list, and no others: a file that's fine in one place mustn't hide the same one refused in another.
        var listed = new HashSet<string>(HostFilePath.Comparer);
        void Add(UntrustedFile file)
        {
            if (listed.Add(file.Path))
                found.Add(file);
        }

        if (project.AbsolutePath is { } own && IsOfficeDocument(own))
            Add(new UntrustedFile(Full(own), CodeOrigin.OfficeDocument));
        // Judged by the walk before anything reads it (#6906). A member's folder that became a link to a share after load
        // led there: even asking whether the file exists, to read its mark, contacted that host. Such a file is taken as
        // marked without being read, since evidence that can't be read is not taken as its absence. A project opened from
        // a share still reads its members' marks there. The paths are already made full (Full), so they compare as text.
        var folder = project.AbsolutePath is { } projectFile ? Path.GetDirectoryName(Full(projectFile)) : null;
        foreach (var path in CodeFiles(project))
        {
            if (listed.Contains(path))
                continue;
            // Said as what it is, not as marked (#6914). A mark read before the path led away doesn't change that: a Yes
            // removes the mark only from a file listed as downloaded, and going to remove this one would contact the host.
            if (!ProjectPathReach.MayRead(path, folder))
                Add(new UntrustedFile(path, CodeOrigin.OffThisComputer));
            else if (IsMarked(path))
                Add(new UntrustedFile(path, CodeOrigin.Downloaded));
        }
        if (!hexIdeRuns)
            foreach (var file in Kept(project, folder))
                Add(file);
        // Code put back from a backup with no file of its own, listed by the file it had, or its name (#7619). Nothing is read.
        foreach (var member in project.Forms.Cast<object>().Concat(project.Modules))
            if (RecoveredKey(member) is { } key)
                Add(new UntrustedFile(key, CodeOrigin.Downloaded));
        lock (gate)
            return found.Where(file => !evidence.IsApproved(file.Path)).ToList();
    }

    // What the project's kept lines name, where that came from outside this computer. HexIDE loaded none of them, so each is
    // judged here as a load judges a member, before anything asks about it. One it wouldn't open is said to be that.
    private IEnumerable<UntrustedFile> Kept(ProjectDefinition project, string? folder)
    {
        foreach (var line in ProjectCodeFiles.KeptBy(project))
        {
            if (!MayAsk(line.Written, line.Where, folder))
                yield return new UntrustedFile(line.Where, CodeOrigin.Refused) { Written = line.Written };
            else if (IsMarked(line.Where))
                yield return new UntrustedFile(Full(line.Where), CodeOrigin.Downloaded);
        }
    }

    private static bool MayAsk(string written, string where, string? folder)
    {
        try
        {
            return ProjectPathReach.Of(written) == ProjectPathReach.Refusal.None
                && ProjectPathReach.MayRead(HexIDE.IO.LocalPath.FullPath(where), folder);
        }
        catch (ArgumentException)
        {
            return false; // text no path can be, such as one holding a NUL
        }
    }

    /// <summary>
    /// Records that crash recovery put <paramref name="member"/>'s code back from a backup taken while that code was to keep
    /// a download mark, as a member with no file of its own (#7619). Until a Yes allows it, it is asked about as downloaded
    /// code, and a save writes <see cref="DownloadMark.Fallback"/> onto the file it gets (<see cref="MarkToKeep(object)"/>).
    /// </summary>
    /// <param name="member">The form or module the code was put back into.</param>
    /// <param name="path">The file it had when the backup was taken, which the question names; null when it had none.</param>
    /// <param name="name">What it is asked about by when it had no file: the name a language server knows it by.</param>
    internal void Recovered(object member, string? path, string name)
    {
        var key = path is null ? name : Full(path);
        lock (gate)
            evidence.Recover(member, key);
    }

    /// <summary>
    /// Records that crash recovery put code from a backup taken while it was to keep a download mark over the file at
    /// <paramref name="path"/>, which no longer carries one (#7619). The file is taken as marked without being read, so a save
    /// writes <see cref="DownloadMark.Fallback"/> onto it, until its code is allowed to run.
    /// </summary>
    internal void RecoveredOver(string path)
    {
        var full = Full(path);
        lock (gate)
            if (!evidence.IsApproved(full))
                evidence.Mark(full);
    }

    /// <summary>
    /// The mark a save of <paramref name="member"/>'s code is to write onto the file it gets, when crash recovery put that
    /// code back with no file of its own (<see cref="Recovered"/>): <see cref="DownloadMark.Fallback"/> until a Yes allows it,
    /// and null for any other member.
    /// </summary>
    internal byte[]? MarkToKeep(object member)
    {
        lock (gate)
            return evidence.RecoveredKey(member) is { } key && !evidence.IsApproved(key) ? DownloadMark.Fallback : null;
    }

    /// <summary>
    /// Records that <paramref name="member"/>'s code, put back by crash recovery with no file of its own, was saved at
    /// <paramref name="to"/>. The file then stands for the code, as <see cref="Moved(string, string)"/> has a renamed file
    /// stand for it: taken as marked, or allowed, or told about, as the code was.
    /// </summary>
    internal void Moved(object member, string to)
    {
        var full = Full(to);
        lock (gate)
        {
            if (evidence.RecoveredKey(member) is not { } key)
                return;
            evidence.Settle(member);
            if (evidence.IsApproved(key))
                evidence.Approve(full);
            else
                evidence.Mark(full);
            if (evidence.IsTold(key))
                evidence.Tell(full);
        }
    }

    // The key a member put back by crash recovery is asked about by, while it still has no file of its own; null otherwise.
    private string? RecoveredKey(object member)
    {
        lock (gate)
            return evidence.RecoveredKey(member);
    }

    /// <summary>A single file to be run, such as a debug launch file, if it came from outside this computer and hasn't been allowed.</summary>
    public UntrustedFile? Unapproved(string path)
    {
        var full = Full(path);
        if (!IsMarked(full))
            return null;
        lock (gate)
            return evidence.IsApproved(full) ? null : new UntrustedFile(full, CodeOrigin.Downloaded);
    }

    /// <summary>Why a build that would ask while another question is open made nothing, for its outcome (#7715).</summary>
    internal const string AlreadyAsking = "another security prompt about code from outside this computer is already open and waits "
        + "for the person, so this build wasn't asked about and nothing was written";

    /// <summary>
    /// Asks whether <paramref name="name"/>'s <paramref name="files"/> may run, and answers true when they may. No is the
    /// default button. False without asking while another question is up, so a second start doesn't stack a second box.
    /// </summary>
    /// <param name="name">The project's or launch file's name.</param>
    /// <param name="files">The files the question lists.</param>
    /// <param name="use">What it comes before, which its words say (#7413). A Yes grants the same either way, that the code may
    /// run for the session, so the build's question says that too.</param>
    public Task<bool> AskAsync(string name, IReadOnlyList<UntrustedFile> files, CodeUse use = CodeUse.Run) =>
        AskAsync(files, async question =>
        {
            var removes = question.RemovesMark ? localization.GetString("Str.CodeTrust.RemovesMark") + "\n\n" : "";
            // HexIDE's own sentence comes first, and the name only after it, quoted on a line of its own: a project names
            // itself, so a name must never be able to read as the question's opening (#1121 review).
            var answer = await windows.MessageBox(
                string.Format(localization.GetString(use == CodeUse.Build ? "Str.CodeTrust.BuildPrompt" : "Str.CodeTrust.Prompt"),
                    Shown(name, MostOfAName), question.Files, removes),
                localization.GetString("Str.CodeTrust.Caption"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                layout: MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt);
            if (answer == MessageBoxResult.Yes)
                return true;
            Serilog.Log.Information(use == CodeUse.Build
                ? "Not built: building {Name}, whose code came from outside this computer, was declined"
                : "Not run: running {Name}, whose code came from outside this computer, was declined", name);
            return false;
        });

    /// <summary>
    /// The same question, shown by <paramref name="ask"/>: for a dialog that asks about something else as well, so the person
    /// answers once (#1209). What a Yes does is the same, whichever dialog took it.
    /// </summary>
    /// <param name="files">The files the question lists.</param>
    /// <param name="ask">Shows what it is given, as a security prompt that defaults to No, and answers true for a Yes only.</param>
    internal async Task<bool> AskAsync(IReadOnlyList<UntrustedFile> files, Func<CodeTrustQuestion, Task<bool>> ask)
    {
        if (Asking is not null)
            return false;
        Asking = files;
        try
        {
            // What the question names is what it lists; a Yes removes the mark from no file it didn't name (#7511). So the list
            // is never cut short. It comes last, after its count, so however long it is, what a Yes does is read first.
            var named = files;
            var list = Counted(named.Count) + string.Join("\n", named.Select(Listed));
            var unmarking = named.Where(file => file.Origin == CodeOrigin.Downloaded && MayUnmark(file.Path)).ToList();
            if (!await ask(new CodeTrustQuestion(list, unmarking.Count > 0)))
                return false;
            lock (gate)
                foreach (var file in files)
                    evidence.Approve(file.Path);
            Unmark(unmarking);
            return true;
        }
        finally
        {
            Asking = null;
            Answered?.Invoke();
        }
    }

    /// <summary>
    /// What a language server not HexIDE's own waits on before it is told about <paramref name="project"/>, and what a
    /// provider's prepare-on-open step will wait on too (#7484, #6907, #6448): its code from outside this computer that
    /// hasn't been allowed to run, the members its load refused, and the projects its group's file refused. Each is left out
    /// once a language server may be told about it. Empty when the project may be told about.
    /// </summary>
    /// <remarks>
    /// Read as <see cref="Unapproved(ProjectDefinition)"/> reads, with no more: a refused member is listed as the project's file
    /// wrote it, and nothing here touches it.
    /// </remarks>
    public IReadOnlyList<UntrustedFile> ReachEvidence(ProjectDefinition project, ProjectGroupDefinition? group = null)
    {
        var found = new List<UntrustedFile>(Unapproved(project));
        // Kept against where each leads, never the text alone: two projects writing the same relative path name two places.
        found.AddRange(project.RefusedMembers.Select(refused => new UntrustedFile(refused.Where, CodeOrigin.Refused)
            { Written = refused.Written }));
        // Added again whatever was allowed to run: that allowed the project's files, not the places it names elsewhere.
        found.AddRange(Kept(project, project.AbsolutePath is { } own ? Path.GetDirectoryName(Full(own)) : null)
            .Where(file => file.Origin == CodeOrigin.Refused));
        if (group is not null)
            found.AddRange(group.RefusedProjects.Select(refused => new UntrustedFile(refused.Where, CodeOrigin.Refused)
                { Written = refused.Written }));
        lock (gate)
            return found.Where(file => !evidence.IsTold(file.Path)).DistinctBy(file => file.Path, HostFilePath.Comparer).ToList();
    }

    /// <summary>Whether every one of <paramref name="files"/> was answered No this session, so it isn't asked again.</summary>
    public bool NotTold(IReadOnlyList<UntrustedFile> files)
    {
        lock (gate)
            return files.Count > 0 && files.All(file => notTold.Contains(file.Path));
    }

    /// <summary>
    /// Asks whether the language server <paramref name="serverName"/> may start for <paramref name="projectName"/>, while
    /// <paramref name="files"/> wait on the answer (#7484). True for Yes, false for No, and null without asking while another
    /// question is up. Either answer holds for the session and no longer. A Yes lets language servers be told about the
    /// project; it never lets its code run, which <see cref="AskAsync"/> still asks about.
    /// </summary>
    public async Task<bool?> AskBeforeTellingAsync(string serverName, string projectName, IReadOnlyList<UntrustedFile> files)
    {
        if (Asking is not null)
            return null;
        Asking = files;
        try
        {
            var lines = files.Take(MostListed).Select(Listed).ToList();
            if (files.Count > MostListed)
                lines.Add("  • …");
            // HexIDE's own words come first, and the names only after them, quoted, as AskAsync's do.
            var answer = await windows.MessageBox(string.Format(localization.GetString("Str.CodeTrust.ReaderPrompt"),
                    Shown(serverName, MostOfAName), Shown(projectName, MostOfAName), Counted(files.Count) + string.Join("\n", lines)),
                localization.GetString("Str.CodeTrust.Caption"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                layout: MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt);
            var yes = answer == MessageBoxResult.Yes;
            lock (gate)
                foreach (var file in files)
                    if (yes)
                        evidence.Tell(file.Path);
                    else
                        notTold.Add(file.Path);
            Serilog.Log.Information("A language server for {Name}, which holds files from outside this computer or names them, was {Answer}",
                projectName, yes ? "allowed" : "declined");
            return yes;
        }
        finally
        {
            Asking = null;
            Answered?.Invoke();
        }
    }

    private string Counted(int files) => string.Format(localization.GetString("Str.CodeTrust.FileCount"), files) + "\n";

    /// <summary>The most files the language-server question lists; more are shown as an ellipsis.</summary>
    internal const int MostListed = 10;

    private string Listed(UntrustedFile file) => "  • " + (file.Origin switch
    {
        CodeOrigin.Refused => string.Format(localization.GetString("Str.ContributedProject.MemberRefused"), ShownPath(file.Written ?? file.Path)),
        CodeOrigin.OfficeDocument => string.Format(localization.GetString("Str.CodeTrust.Office"), Shown(Path.GetFileName(file.Path))),
        CodeOrigin.OffThisComputer => string.Format(localization.GetString("Str.CodeTrust.OffThisComputer"), Shown(Path.GetFileName(file.Path))),
        _ => string.Format(localization.GetString("Str.CodeTrust.Downloaded"), Shown(Path.GetFileName(file.Path))),
    });

    private bool IsMarked(string path)
    {
        var full = Full(path);
        lock (gate)
            if (evidence.IsMarked(full))
                return true;
        // Read outside the lock: it touches the disk. The mark itself is kept, for a save to write again (#7511).
        var mark = isDownloaded is { } given ? given(full) ? ReadMark(full) ?? DownloadMark.Fallback : null : ReadMark(full);
        if (mark is null)
            return false;
        lock (gate)
        {
            evidence.Mark(full);
            readMarks.TryAdd(full, mark);
        }
        return true;
    }

    // Whether a Yes may remove path's mark (#7511): HexIDE read that mark itself, so asking about the file touches no host the
    // walk refused, and the file still holds the bytes HexIDE last read or wrote, so the Yes was about the code in it. A file
    // HexIDE holds no bytes for, such as a debug launch file, keeps its mark, as does one that can't be read.
    //
    // Judged by the walk now, too: its folder can have become a link to another computer since HexIDE read it, and this is asked
    // before the question is shown. A file on the share its project was opened from is still read there.
    private bool MayUnmark(string path)
    {
        lock (gate)
            if (!readMarks.ContainsKey(path))
                return false;
        if (!ProjectPathReach.MayRead(path, Path.GetDirectoryName(path)))
            return false;
        if (baselines?.TryGet(path) is null)
            return false;
        try
        {
            return baselines.Matches(path, HexIDE.IO.RegularFile.ReadAllBytes(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Removes the marks a Yes named, checking each file again, since it may have changed while the question was up. One that
    // can't be removed is asked about again next session.
    private void Unmark(IReadOnlyList<UntrustedFile> files)
    {
        foreach (var file in files)
        {
            if (!MayUnmark(file.Path))
                continue;
            if (RemoveMark(file.Path))
            {
                lock (gate)
                    readMarks.Remove(file.Path);
                Serilog.Log.Information("Removed the download mark from {Path}: its code was allowed to run", file.Path);
            }
            else
                Serilog.Log.Warning("The download mark on {Path} could not be removed, so it is asked about next session", file.Path);
        }
    }

    // The files whose code runs: the project's own and its members'. A file it only carries, such as a text file, is never run.
    // HexIDE.Standalone judges the same list (#7015).
    private static IEnumerable<string> CodeFiles(ProjectDefinition project) => ProjectCodeFiles.Of(project);

    // By text, expanded only where the walk keeps a path local: an add-in names the companions moved here, and expanding a
    // short name in one would go through a link on the way to a network host (#6120).
    private static string Full(string path) => HexIDE.IO.LocalPath.Comparable(path);

    // Office documents that can hold a VBA project, or name one: Word, Excel, PowerPoint, Access and Visio.
    private static readonly HashSet<string> OfficeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".doc", ".docm", ".dot", ".dotm",
        ".xls", ".xlsm", ".xlsb", ".xla", ".xlam", ".xlt", ".xltm",
        ".ppt", ".pptm", ".pot", ".potm", ".ppa", ".ppam", ".pps", ".ppsm",
        ".mdb", ".mde", ".accdb", ".accde",
        ".vsd", ".vsdm", ".vss", ".vssm", ".vst", ".vstm",
    };

    internal static bool IsOfficeDocument(string path) => OfficeExtensions.Contains(Path.GetExtension(path));

    /// <summary>The most of a project's or launch file's name the question shows.</summary>
    internal const int MostOfAName = 60;

    /// <summary>
    /// A path read from a file, cleaned as <see cref="Shown"/> cleans a name. The computer it names is shown whole: its name says
    /// whose it is at its end, so one cut short can read as somebody else's. What follows it loses its middle when it's long, and
    /// keeps its end, which names the file or folder.
    /// </summary>
    internal static string ShownPath(string path)
    {
        var line = Shown(path, int.MaxValue);
        var start = ThroughTheComputer(line);
        if (line.Length - start <= 2 * MostOfAPathsEnd + 1)
            return line;
        var end = line[^MostOfAPathsEnd..];
        return line[..start] + HiddenText.Cut(line[start..], MostOfAPathsEnd) + "…" + (char.IsLowSurrogate(end[0]) ? end[1..] : end);
    }

    /// <summary>The most a question shows of each end of what follows a path's computer. A share's name fits in it: Windows
    /// allows one 80 characters.</summary>
    internal const int MostOfAPathsEnd = 100;

    // The most a computer's name can be, with room to spare: DNS allows 253 characters, and WebDAV's "@SSL@port" can follow. A
    // longer one is nobody's, and is cut as the rest of a path is, so a file can't fill the question with it.
    private const int MostOfAComputersName = 300;

    // How much of a path's text runs to the end of its computer's name: \\host, or a device form such as \\?\UNC\host, with either
    // slash; 0 for a path that names none. Read from the text because these are Windows' paths wherever HexIDE runs, and .NET finds
    // no root in one off Windows.
    private static int ThroughTheComputer(string path)
    {
        if (path.Length < 2 || path[0] is not ('\\' or '/') || path[1] is not ('\\' or '/' or '?'))
            return 0;
        for (var at = 0; at < path.Length;)
        {
            while (at < path.Length && path[at] is '\\' or '/')
                at++;
            var length = path.AsSpan(at).IndexOfAny('\\', '/');
            var end = length < 0 ? path.Length : at + length;
            var name = path[at..end];
            if (!ComesBeforeAComputer(name))
                return name.Length <= MostOfAComputersName ? end : 0;
            at = end;
        }
        return 0;
    }

    // The parts of Windows' device forms that lead to a computer's name, such as \\?\GLOBALROOT\Device\Mup\host. A computer that has
    // one of these names only has more of its path shown whole.
    private static bool ComesBeforeAComputer(string part) =>
        part.StartsWith(';') || part.ToUpperInvariant() is "?" or "??" or "." or "UNC" or "GLOBAL" or "GLOBALROOT" or "DEVICE" or "MUP"
            or "LANMANREDIRECTOR" or "WEBDAVREDIRECTOR";

    /// <summary>
    /// A name read from a file, fit to show on one line: a newline or other control character reads as a space, so a name
    /// can't start a line of its own; formatting characters, which can reverse or hide part of a name, are dropped; and a
    /// long name is cut, with an ellipsis.
    /// </summary>
    internal static string Shown(string text, int most = 80)
    {
        var shown = new StringBuilder();
        foreach (var (rune, hidden) in HiddenText.Read(text))
        {
            if (Rune.IsControl(rune) || Rune.IsWhiteSpace(rune))
            {
                if (shown.Length > 0 && shown[^1] != ' ')
                    shown.Append(' ');
            }
            else if (!hidden)
                shown.Append(rune.ToString());
        }
        var line = shown.ToString().TrimEnd();
        return line.Length <= most ? line : HiddenText.Cut(line, most - 1) + "…";
    }

    /// <summary>
    /// <paramref name="text"/> with nothing left out, whatever its length. A project or launch file can come from anywhere, so
    /// a character that would start a line, reorder the text or not show at all is written as its code, such as [U+202E].
    /// </summary>
    internal static string Whole(string text)
    {
        var shown = new StringBuilder(text.Length);
        var index = 0;
        foreach (var (rune, hidden) in HiddenText.Read(text))
        {
            // Half a surrogate pair is read as U+FFFD, so its own code comes from the text.
            var code = rune == Rune.ReplacementChar ? text[index] : rune.Value;
            index += rune.Utf16SequenceLength;
            if (code == ' ' || !hidden && code == rune.Value && IsPlain(Rune.GetUnicodeCategory(rune)))
                shown.Append(rune.ToString());
            else
                shown.Append("[U+").Append(code.ToString("X4", CultureInfo.InvariantCulture)).Append(']');
        }
        return shown.ToString();

        static bool IsPlain(UnicodeCategory category) => category is not (UnicodeCategory.Control or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.SpaceSeparator
            or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned);
    }
}
