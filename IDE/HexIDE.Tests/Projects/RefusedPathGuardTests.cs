using System.Collections.Generic;
using System.IO;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using HexIDE.Addins;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Recovery;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// #6120's invariant as a whole (#7658): once a path is refused, because it names another computer, a device or a file
/// stream (#5920), no route reads from where it points. Opening it, asking whether it exists, reading its attributes or
/// its download mark can each contact a host and offer it the user's credentials (#6115, #6120). Each route has tests of
/// its own; this class loads refused paths of every kind through each route, drives what the route does next, and checks
/// that none of the reads it can see named a refused path or a path under one.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is seen</b> is what goes through the seams a test can hook: <see cref="LocalPath.Attributes"/>, which every walk
/// and link check reads through; <see cref="ProjectPathReach.FileExists"/>; the project service's own
/// <see cref="ProjectService.FileExists"/>; crash recovery's <see cref="RecoveryOffers.FileExists"/>; an add-in project's
/// <see cref="ContributedProjects.ReadFile"/>; and code trust's <see cref="CodeTrust.ReadMark"/>. A refused path is never
/// handed to the real read: the recorder answers for it, so a regression fails here at once rather than waiting out a
/// connection to 192.0.2.1, which is reserved for documentation (RFC 5737) and never answers.
/// </para>
/// <para>
/// <b>What isn't seen:</b> a direct <see cref="File.Exists(string)"/>, <see cref="FileInfo"/> or file open on a refused
/// path that goes through none of those seams. A walk that expands a short name reads attributes only for a path holding
/// <c>~</c>, so the test's own folder holds one: a refused device or stream inside it is then read by such a walk, and seen.
/// Off Windows a device and a stream are ordinary names, so only another computer is refused there.
/// </para>
/// <para>
/// <b>Not driven:</b> an add-in form's companion that leads through a link off this computer (ContributedProjects records
/// it as refused). Its kind is a link, which needs #6906's stand-in, a link to <c>C:\</c> whose <c>C:\PROGRA~1</c> the walk
/// can't read, and that stand-in is read once by the walk itself to refuse it; <c>ContributedFormTests</c> covers it.
/// </para>
/// <para>
/// Each route also reads an ordinary local member through the same seams, and the test checks that it did. Without that,
/// "nothing named a refused path" would also pass for a route that never ran.
/// </para>
/// </remarks>
public sealed class RefusedPathGuardTests : IDisposable
{
    private const string Host = "192.0.2.1";
    private static readonly DateTime LongAgo = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    // With a "~", so a walk that expands short names reads a path inside it (#7653's near-miss); see the remarks.
    private readonly string directory = Path.Join(Path.GetTempPath(), "hexide-refused~guard-" + Guid.NewGuid().ToString("N"));
    private readonly Recorder reads = new();

    public RefusedPathGuardTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        reads.Dispose();
        try { Directory.Delete(directory, true); } catch (IOException) { }
    }

    /// <summary>
    /// The paths a file can name a refused place with, one of each kind, by the name a member or project takes and its
    /// extension. Another computer in four spellings everywhere; a device and a file stream on Windows only, where they are
    /// refused (elsewhere they are ordinary names). The device is NUL, which can't block if a regression does open it.
    /// </summary>
    private static IEnumerable<(string Name, string Path)> Refused(string extension)
    {
        yield return ("Unc", @$"\\{Host}\hexide\Unc{extension}");
        yield return ("Slashes", $"//{Host}/hexide/Slashes{extension}");
        yield return ("Long", @$"\\?\UNC\{Host}\hexide\Long{extension}");
        yield return ("Dotted", @$"\\.\UNC\{Host}\hexide\Dotted{extension}");
        if (!OperatingSystem.IsWindows())
            yield break;
        yield return ("Device", "NUL" + extension);
        yield return ("Hidden", $"Hidden{extension}:secret");
    }

    // Whether a refused path names another computer, the only kind a link can lead to.
    private static bool OnAnotherComputer(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal);

    // Whether a host path, as an add-in lists it or a backup records it, names another computer on this platform. A
    // project file's spellings are Windows' wherever it is read, but off Windows a host path's backslash is part of a
    // file's name, so only the slashed spelling names another computer there.
    private static bool NamesAnotherComputerHere(string path) =>
        OperatingSystem.IsWindows() ? OnAnotherComputer(path) : path.StartsWith("//", StringComparison.Ordinal);

    // Whether a backup could record a document there. A backup records loaded members' paths, and one whose folder has since
    // become a link to another computer is the case (#6908). Off Windows no host path reaches another computer by its
    // text: the walk reads "//host/share" as the local "/host/share", as the system does, so nothing is contacted.
    private static bool BackedUpOnAnotherComputer(string path) => OperatingSystem.IsWindows() && OnAnotherComputer(path);

    // The paths an add-in may list for a refused member: its own full paths, so a device or a stream is in the folder.
    private static List<string> ListedByAnAddin(string folder) => [.. Refused(".bas")
        .Where(m => OperatingSystem.IsWindows() || NamesAnotherComputerHere(m.Path))
        .Select(m => OnAnotherComputer(m.Path) ? m.Path : Path.Join(folder, m.Path))];

    /// <summary>
    /// Whether a path names where a refused path points, or a path under it, judged by its text alone: making it full would
    /// itself be a read. Every spelling of the documentation host is the host, and so is its share or anything on it, since
    /// asking about any of them is the same contact.
    /// </summary>
    internal static bool Forbidden(string path)
    {
        var text = path.Replace('/', '\\');
        foreach (var prefix in new[] { @"\\?\UNC\", @"\\.\UNC\" })
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                text = @"\\" + text[prefix.Length..];
        var host = @"\\" + Host;
        if (text.StartsWith(host, StringComparison.OrdinalIgnoreCase) && (text.Length == host.Length || text[host.Length] == '\\'))
            return true;
        return text.Split('\\').Any(name => name.EndsWith(":secret", StringComparison.OrdinalIgnoreCase)
            || Path.GetFileNameWithoutExtension(name).Equals("NUL", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(@"\\192.0.2.1\hexide\Unc.bas", true)]
    [InlineData("//192.0.2.1/hexide", true)]
    [InlineData(@"\\?\UNC\192.0.2.1\hexide\Long.cls", true)]
    [InlineData(@"\\.\UNC\192.0.2.1", true)]
    [InlineData(@"\\192.0.2.10\hexide\Other.bas", false)]
    [InlineData(@"C:\p\NUL.cls", true)]
    [InlineData(@"C:\p\Hidden.bas:secret", true)]
    [InlineData(@"C:\p\NUL.bas\Below.bas", true)]
    [InlineData(@"C:\p\Hidden.bas:secret\Below.bas", true)]
    [InlineData(@"C:\p\Local.bas", false)]
    [InlineData(@"C:\p\Nullable.bas", false)]
    public void The_guard_tells_a_refused_place_by_its_text(string path, bool forbidden)
    {
        Forbidden(path).Should().Be(forbidden);
    }

    /// <summary>
    /// Records every read the hookable seams see, answering for a refused path itself so that nothing reaches it. Restores the
    /// static seams it replaced when disposed.
    /// </summary>
    private sealed class Recorder : IDisposable
    {
        private readonly Func<string, FileAttributes> attributes = LocalPath.Attributes;
        private readonly Func<string, bool> exists = ProjectPathReach.FileExists;
        private readonly Func<string, bool> offerExists = RecoveryOffers.FileExists;
        private readonly List<(string Seam, string Path)> seen = [];
        private readonly Lock gate = new();

        public Recorder()
        {
            LocalPath.Attributes = path => See("attributes", path) ? throw new IOException("a refused path, never read") : attributes(path);
            ProjectPathReach.FileExists = path => !See("exists", path) && exists(path);
            RecoveryOffers.FileExists = path => !See("offer exists", path) && offerExists(path);
        }

        public void Dispose()
        {
            LocalPath.Attributes = attributes;
            ProjectPathReach.FileExists = exists;
            RecoveryOffers.FileExists = offerExists;
        }

        /// <summary>For <see cref="ProjectService.FileExists"/>.</summary>
        public bool ServiceExists(string path) => !See("service exists", path) && File.Exists(path);

        /// <summary>For <see cref="ContributedProjects.ReadFile"/>.</summary>
        public Task<byte[]> ReadFile(string path) => See("add-in read", path)
            ? Task.FromException<byte[]>(new IOException("a refused path, never read"))
            : File.ReadAllBytesAsync(path);

        /// <summary>For <see cref="CodeTrust.ReadMark"/>: no file here carries a mark.</summary>
        public byte[]? ReadMark(string path)
        {
            See("mark", path);
            return null;
        }

        // Records the read, and says whether it named a refused path.
        private bool See(string seam, string path)
        {
            var forbidden = Forbidden(path);
            // Where a refused read came from, so a failure names the route.
            var from = forbidden ? " from " + string.Join(" < ", new System.Diagnostics.StackTrace().GetFrames()
                .Select(frame => frame.GetMethod())
                .Where(method => method?.DeclaringType?.Namespace?.StartsWith("HexIDE.", StringComparison.Ordinal) == true
                    && method.DeclaringType.Namespace?.StartsWith("HexIDE.Tests", StringComparison.Ordinal) != true)
                .Select(method => method!.DeclaringType!.Name + "." + method.Name).Take(6)) : "";
            lock (gate)
                seen.Add((seam + from, path));
            return forbidden;
        }

        private List<(string Seam, string Path)> Seen
        {
            get
            {
                lock (gate)
                    return [.. seen];
            }
        }

        /// <summary>Each read that named a refused path, with its seam.</summary>
        public IEnumerable<string> OfRefused => Seen.Where(read => Forbidden(read.Path)).Select(read => $"{read.Seam}: {read.Path}");

        /// <summary>Whether a read named this path, which shows the route ran its reads.</summary>
        public bool Saw(string path) => Seen.Any(read => string.Equals(read.Path, path, StringComparison.OrdinalIgnoreCase));

        /// <summary>Whether any read named such a path.</summary>
        public bool AnyOf(Func<string, bool> which) => Seen.Any(read => which(read.Path));

        /// <summary>Every read seen, for a failure message.</summary>
        public string Described => string.Join("; ", Seen.Select(read => $"{read.Seam}: {read.Path}"));

        public void Clear()
        {
            lock (gate)
                seen.Clear();
        }
    }

    /// <summary>One IDE: a project service with a real project manager, code trust and the reach a language server asks.</summary>
    private sealed class Session
    {
        public readonly ProjectManager Manager;
        public readonly ProjectService Service;
        public readonly CodeTrust Trust;
        public readonly LanguageServerReach Reach;
        public readonly ContributedProjects Types;
        public readonly IWindowManager Windows = Substitute.For<IWindowManager>();
        public readonly ILocalizationService Strings = Substitute.For<ILocalizationService>();
        public readonly FileBaselineStore Store = new();
        public readonly IEventBus Events = Substitute.For<IEventBus>();

        public Session(Recorder reads)
        {
            var lsp = Substitute.For<ILspClient>();
            Manager = new ProjectManager(Substitute.For<IEditorService>(), Events, () => lsp);
            Strings.GetString(Arg.Any<string>()).Returns(ci => ci.Arg<string>());
            // No to every question: the trust question, a server's, and any other.
            Windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
                    Arg.Any<Window?>(), Arg.Any<MessageBoxLayout>())
                .Returns(Task.FromResult(MessageBoxResult.No));
            Trust = new CodeTrust(Windows, Strings, baselines: Store) { ReadMark = reads.ReadMark };
            Types = new ContributedProjects { ReadFile = reads.ReadFile };
            Vb6Types.Register(Types, new Vb6ProjectFileFormat());
            var sidecar = Substitute.For<IUserSidecarService>();
            sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
            sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
            Service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"),
                Windows, Events, Manager, Substitute.For<IRecentProjectsService>(),
                Substitute.For<IReferenceLibraryService>(), sidecar, Store, Strings, Substitute.For<IHeaderRefresher>(),
                InBoxRegistry.Create(), contributed: Types, trust: Trust)
            {
                FileExists = reads.ServiceExists,
            };
            Reach = new LanguageServerReach(() => Manager, Trust, Strings);
        }

        /// <summary>Crash recovery's offers at the next start, restoring whatever it offers.</summary>
        public RecoveryOffers Offers(string recoveryRoot)
        {
            var recovery = Substitute.For<IRecoveryService>();
            recovery.RunFolder.Returns(Path.Join(recoveryRoot, "this-run"));
            var windows = Substitute.For<IWindowManager>();
            windows.ShowDialog(Arg.Any<IDialog>()).Returns(async ci =>
            {
                await ((RecoveryDialogViewModel)ci.Arg<IDialog>()).RestoreSelectedAsync();
                return true;
            });
            windows.MessageBox(default!).ReturnsForAnyArgs(ci =>
                Task.FromResult(ci.ArgAt<MessageBoxButtons>(2) == MessageBoxButtons.YesNo ? MessageBoxResult.Yes : MessageBoxResult.Ok));
            var clock = Substitute.For<IClock>();
            clock.UtcNow.Returns(_ => DateTime.UtcNow);
            var dock = Substitute.For<IDocumentDockService>();
            dock.OpenDocuments.Returns(new List<BaseEditorWindowViewModel>());
            return new RecoveryOffers(recovery, Service, Manager, windows, Strings, dock, Store, clock, Events,
                Substitute.For<IStatusBarService>(), Substitute.For<IHeaderRefresher>(), Substitute.For<IEditorService>(), Types);
        }

        /// <summary>The trust question, and each question a language server asks, about a loaded project and its paths.</summary>
        public async Task AskAbout(ProjectDefinition project, IEnumerable<string> refused, string folder)
        {
            Trust.Unapproved(project);
            Trust.ReachEvidence(project, Manager.CurrentGroup).Should().Contain(file => file.Origin == CodeOrigin.Refused,
                "a refused path is evidence the trust question shows");
            foreach (var path in refused)
            {
                Reach.MayTell(path).Should().BeFalse($"{path} is refused");
                (await Reach.AskAsync("Some Server", path, TestContext.Current.CancellationToken)).Should().BeFalse();
                // A Save As moves a loaded member's mark, from a file whose folder may since lead to another computer. Only
                // a link leads there, so a device or a stream never reaches it.
                if (NamesAnotherComputerHere(path))
                    Trust.Moved(path, Path.Join(folder, "Moved.bas"));
            }
            Reach.MayTell(folder).Should().BeFalse("the project holding refused paths is held");
            (await Reach.AskAsync("Some Server", folder, TestContext.Current.CancellationToken)).Should().BeFalse();
        }
    }

    private const string LocalModule = "Attribute VB_Name = \"Local\"\r\nSub Main()\r\nEnd Sub\r\n";

    // A project of one local module, which every route reads, and a line for each refused member.
    private static string WriteProject(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Join(folder, "Local.bas"), LocalModule);
        var path = Path.Join(folder, name + ".vbp");
        File.WriteAllText(path, $"Type=Exe\r\nModule=Local; Local.bas\r\n{RefusedLines()}Name=\"{name}\"\r\n");
        return path;
    }

    private static string RefusedLines() => string.Concat(Refused(".bas").Select(m => $"Module={m.Name}; {m.Path}\r\n"));

    private void NothingReadFromARefusedPath() =>
        reads.OfRefused.Should().BeEmpty("nothing is read from where a refused path points");

    [AvaloniaFact]
    public async Task A_project_naming_refused_members_is_opened_asked_about_and_saved_without_reading_them()
    {
        var folder = Path.Join(directory, "Project");
        var path = WriteProject(folder, "Guarded");
        var session = new Session(reads);

        await session.Service.OpenProject(path);
        var project = session.Manager.LoadedProjects.Should().ContainSingle().Subject;
        project.RefusedMembers.Select(refused => refused.Written).Should().BeEquivalentTo(Refused(".bas").Select(m => m.Path),
            "the load refuses every member the lines name");
        reads.Saw(Path.Join(folder, "Local.bas")).Should().BeTrue("the open reads the local member through the seams");

        await session.AskAbout(project, project.RefusedMembers.Select(refused => refused.Where), folder);
        project.Modules.Single(m => m.Name == "Local").UpdateCode("Sub Main()\r\n' edited\r\nEnd Sub\r\n");
        await session.Service.SaveProject(project, saveAs: false);
        File.ReadAllText(path).Should().Contain(RefusedLines(), "the save keeps each refused member's line");
        File.ReadAllText(Path.Join(folder, "Local.bas")).Should().Contain("' edited");

        NothingReadFromARefusedPath();
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    // The route this guard found reading (#7658): a server asking about a path that is itself a refused device or stream was
    // answered by expanding that path, which reads each component's attributes where it holds a "~", as this folder does.
    // The reach now judges a path naming a refused one by its text alone.
    [AvaloniaFact(Skip = "A device or a stream is refused on Windows only.", SkipUnless = nameof(OnWindows))]
    public async Task A_server_asking_about_a_refused_device_or_stream_is_held_without_a_read()
    {
        var folder = Path.Join(directory, "Asked");
        var session = new Session(reads);
        await session.Service.OpenProject(WriteProject(folder, "Asked"));
        var project = session.Manager.LoadedProjects.Should().ContainSingle().Subject;
        var asked = project.RefusedMembers.Where(refused => !OnAnotherComputer(refused.Written)).Select(refused => refused.Where).ToList();
        asked.Should().HaveCount(2).And.OnlyContain(path => path.Contains('~'), "a walk that expands would read each of them");
        reads.Clear();

        foreach (var path in asked)
        {
            session.Reach.MayTell(path).Should().BeFalse($"{path} is refused");
            (await session.Reach.AskAsync("Some Server", path, TestContext.Current.CancellationToken)).Should().BeFalse();
        }

        NothingReadFromARefusedPath();
    }

    // Whether a folder made in the temporary directory gets a short name.
    public static bool HasShortNames { get; } = FindsShortNames();

    private static bool FindsShortNames()
    {
        if (!OperatingSystem.IsWindows())
            return false;
        var parent = Directory.CreateTempSubdirectory("hexide-short-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Join(parent, "AskedAboutByShortName"));
            return Directory.Exists(Path.Join(parent, "ASKEDA~1"));
        }
        finally { Directory.Delete(parent, true); }
    }

    // The refused paths are recorded under the folder's long name, and the server asks by its short one, so no text matches
    // (#7713). The folder is expanded, to find the project it belongs to, and the device and the stream aren't read.
    [AvaloniaTheory(Skip = "No short names here.", SkipUnless = nameof(HasShortNames))]
    [InlineData("")]
    [InlineData(@"\Below.bas")]
    public async Task A_server_asking_about_a_refused_device_or_stream_by_another_short_name_is_held_without_reading_it(string below)
    {
        var folder = Path.Join(directory, "AskedAboutByShortName");
        var session = new Session(reads);
        await session.Service.OpenProject(WriteProject(folder, "Asked"));
        var shortFolder = Path.Join(directory, "ASKEDA~1");
        reads.Clear();

        foreach (var name in new[] { "NUL.bas", "Hidden.bas:secret", "Hidden.bas:other", "h:secret" })
        {
            var path = Path.Join(shortFolder, name) + below;
            session.Reach.MayTell(path).Should().BeFalse($"{path} is in the held project's folder");
            (await session.Reach.AskAsync("Some Server", path, TestContext.Current.CancellationToken)).Should().BeFalse();
        }

        reads.Saw(shortFolder).Should().BeTrue("the folder is what's expanded");
        reads.AnyOf(path => path.IndexOf(':', 2) >= 0).Should().BeFalse("no stream is read, refused or not");
        NothingReadFromARefusedPath();
    }

    // Nothing is below a refused member's file, but a server can ask. It's told nothing, wherever the refused path leads.
    [AvaloniaFact]
    public async Task A_server_asking_about_a_path_below_a_refused_one_is_held_without_a_read()
    {
        var folder = Path.Join(directory, "Above");
        var session = new Session(reads);
        await session.Service.OpenProject(WriteProject(folder, "Above"));
        var project = session.Manager.LoadedProjects.Should().ContainSingle().Subject;
        project.RefusedMembers.Should().HaveCount(Refused(".bas").Count());
        reads.Clear();

        foreach (var refused in project.RefusedMembers)
            foreach (var below in new[] { "Below.bas", Path.Join("Deeper", "Below~1.bas") })
            {
                var path = Path.Join(refused.Where, below);
                session.Reach.MayTell(path).Should().BeFalse($"{path} is below a refused path");
                (await session.Reach.AskAsync("Some Server", path, TestContext.Current.CancellationToken)).Should().BeFalse();
            }

        NothingReadFromARefusedPath();
    }

    [AvaloniaFact]
    public async Task A_group_naming_refused_projects_is_opened_asked_about_and_saved_without_reading_them()
    {
        var folder = Path.Join(directory, "Group");
        WriteProject(folder, "First");
        var refusedLines = string.Concat(Refused(".vbp").Select(p => $"Project={p.Path}\r\n"));
        var path = Path.Join(folder, "Group.vbg");
        File.WriteAllText(path, $"VBGROUP 5.0\r\nStartupProject=First.vbp\r\n{refusedLines}");
        var session = new Session(reads);

        await session.Service.OpenProject(path);
        var project = session.Manager.LoadedProjects.Should().ContainSingle().Subject;
        var group = session.Manager.CurrentGroup!;
        group.RefusedProjects.Select(refused => refused.Written).Should().BeEquivalentTo(Refused(".vbp").Select(p => p.Path),
            "the group refuses every project the lines name");
        reads.Saw(Path.Join(folder, "Local.bas")).Should().BeTrue("the open reads the local project's member");

        await session.AskAbout(project, [.. group.RefusedProjects.Select(refused => refused.Where),
            .. project.RefusedMembers.Select(refused => refused.Where)], folder);
        await session.Service.SaveAllProjects(saveAs: false);
        File.ReadAllText(path).Should().Contain(refusedLines, "the save keeps each refused project's line");

        NothingReadFromARefusedPath();
    }

    [AvaloniaFact]
    public async Task An_add_ins_project_listing_refused_members_is_opened_and_asked_about_without_reading_them()
    {
        var folder = Path.Join(directory, "Addin");
        Directory.CreateDirectory(folder);
        var local = Path.Join(folder, "Local.bas");
        File.WriteAllText(local, LocalModule);
        var path = Path.Join(folder, "Ledger.sproj");
        File.WriteAllText(path, "ledger\r\n");
        // An add-in lists its members as full paths of its own choosing, so a device or a stream is listed in the folder.
        var listed = ListedByAnAddin(folder);
        var session = new Session(reads);
        using var type = session.Types.Register(new AddinProjectType("Stand-in projects")
        {
            FileNames = ["*.sproj"],
            OpenAsync = (_, _, _) => Task.FromResult(new AddinProjectContent("Ledger")
            {
                Members = [new(local, AddinMemberKind.StandardModule), .. listed.Select(p => new AddinProjectMember(p, AddinMemberKind.StandardModule))],
            }),
        }, new AddinOrigin("provider", "A provider"));

        await session.Service.OpenProject(path);
        var project = session.Manager.LoadedProjects.Should().ContainSingle().Subject;
        project.RefusedMembers.Select(refused => refused.Written).Should().BeEquivalentTo(listed,
            "every member the add-in lists somewhere refused is left out");
        reads.Saw(local).Should().BeTrue("the open reads the local member through the seams");

        await session.AskAbout(project, listed, folder);
        session.Service.CaptureUnsavedWork();

        NothingReadFromARefusedPath();
    }

    [AvaloniaFact]
    public async Task A_crash_backup_of_a_project_naming_refused_members_is_offered_and_restored_without_reading_them()
    {
        var folder = Path.Join(directory, "Crashed");
        var path = WriteProject(folder, "Crashed");
        var root = Path.Join(directory, "Recovery");
        var first = new Session(reads);
        await first.Service.OpenProject(path);
        first.Manager.LoadedProjects.Single().Modules.Single(m => m.Name == "Local").UpdateCode("Sub Main()\r\n' unsaved\r\nEnd Sub\r\n");
        var run = RecoveryRun.Begin(root, Environment.ProcessId, LongAgo);
        run.Write(first.Service.CaptureUnsavedWork(), DateTime.UtcNow);
        reads.Clear();

        var second = new Session(reads);
        await second.Service.OpenProject(path);
        var project = second.Manager.LoadedProjects.Should().ContainSingle().Subject;
        await second.Offers(root).OfferForAsync(project);
        project.Modules.Single(m => m.Name == "Local").Code.Should().Contain("' unsaved", "the restore puts the backup back");
        project.RefusedMembers.Should().HaveCount(Refused(".bas").Count(), "the reopened project refuses them again");
        reads.Saw(Path.Join(folder, "Local.bas")).Should().BeTrue("the restore reads the local member through the seams");
        await second.AskAbout(project, project.RefusedMembers.Select(refused => refused.Where), folder);

        NothingReadFromARefusedPath();
    }

    [AvaloniaFact]
    public async Task A_crash_backup_naming_a_document_at_a_refused_path_is_offered_without_reading_it()
    {
        // A backup's paths are its loaded members', but a document's folder can have become a link to another computer since
        // (#6908); a backup naming another computer outright is the plainest form of that, and the offer must not ask about
        // it. Only a link leads there, so a device or a stream, which the load refuses by name, never reaches a backup.
        var folder = Path.Join(directory, "Named");
        var path = WriteProject(folder, "Named");
        var root = Path.Join(directory, "Recovery");
        var encoding = new Vb6TextEncoding(1252);
        UnsavedDocument Document(string name, string at) => new(name, "StandardModule", at, encoding,
            new UnsavedFile(name + ".bas", $"Attribute VB_Name = \"{name}\"\r\nSub Unsaved()\r\nEnd Sub\r\n"), DiskHash: "0");
        var backup = new UnsavedProject("Named", path, null, encoding, null,
            [Document("Local", Path.Join(folder, "Local.bas")),
                .. Refused(".bas").Where(m => BackedUpOnAnotherComputer(m.Path)).Select(m => Document(m.Name, m.Path))]);
        RecoveryRun.Begin(root, Environment.ProcessId, LongAgo).Write([backup], DateTime.UtcNow);

        var session = new Session(reads);
        await session.Service.OpenProject(path);
        await session.Offers(root).OfferForAsync(session.Manager.LoadedProjects.Single());
        reads.Saw(Path.Join(folder, "Local.bas")).Should().BeTrue("the offer reads the local document through the seams; seen: " + reads.Described);

        NothingReadFromARefusedPath();
    }

    [AvaloniaFact]
    public async Task A_never_saved_projects_backup_naming_refused_members_is_restored_without_reading_them()
    {
        var folder = Path.Join(directory, "NeverSaved");
        Directory.CreateDirectory(folder);
        var local = Path.Join(folder, "Local.bas");
        File.WriteAllText(local, LocalModule);
        var encoding = new Vb6TextEncoding(1252);
        var backup = new UnsavedProject("Scratch", null, null, encoding,
            new UnsavedFile("Scratch.vbp", $"Type=Exe\r\nModule=Local; {local}\r\n{RefusedLines()}Name=\"Scratch\"\r\n"),
            [new UnsavedDocument("Local", "StandardModule", local, encoding,
                new UnsavedFile("Local.bas", "Attribute VB_Name = \"Local\"\r\nSub Edited()\r\nEnd Sub\r\n")),
                // A backed-up document whose folder has since become a link to another computer (#6908), named outright.
                .. Refused(".bas").Where(m => BackedUpOnAnotherComputer(m.Path)).Select(m => new UnsavedDocument(m.Name, "StandardModule",
                    m.Path, encoding, new UnsavedFile(m.Name + ".bas", $"Attribute VB_Name = \"{m.Name}\"\r\nSub Unsaved()\r\nEnd Sub\r\n")))],
            Path.Join(Path.GetTempPath(), "hexide-7658-" + Guid.NewGuid().ToString("N"), "Scratch.vbp"));
        var session = new Session(reads);

        var restored = await session.Service.RestoreUnsavedProject(backup, []);
        restored.Should().NotBeNull();
        restored!.RefusedMembers.Should().HaveCount(Refused(".bas").Count(), "the restore's load refuses them");
        reads.Saw(local).Should().BeTrue("the restore asks about the local member's file");

        NothingReadFromARefusedPath();
    }
}
