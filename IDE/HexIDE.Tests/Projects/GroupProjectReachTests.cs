using System.Collections.Generic;
using System.IO;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A project group opens only projects it may reach (#5920). Path.Combine took a rooted project path as it was, so a group
/// naming \\host\share\x.vbp had Windows connect to that host as the group opened, offering the user's credentials. A
/// refused project is never handed to the opener, the user is told which, and its line stays in the group's file.
/// </summary>
/// <remarks>
/// 192.0.2.1 is reserved for documentation (RFC 5737) and never answers, so a regression here waits out a connection
/// timeout rather than reaching a host.
/// </remarks>
public sealed class GroupProjectReachTests : IDisposable
{
    private const string Remote = @"\\192.0.2.1\hexide\Remote.vbp";
    private readonly string directory = Path.Join(Path.GetTempPath(), "hexide-group-reach-" + Guid.NewGuid().ToString("N"));
    private readonly ProjectManager manager;
    private readonly ProjectService service;
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly List<string> opened = [];
    private readonly List<string> messages = [];

    public GroupProjectReachTests()
    {
        Directory.CreateDirectory(directory);
        var events = Substitute.For<IEventBus>();
        var lsp = Substitute.For<ILspClient>();
        manager = new ProjectManager(Substitute.For<IEditorService>(), events, () => lsp);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString("Str.Dialog.ProjectGroup.ProjectsRefused").Returns("Refused:{0}");
        strings.GetString(Arg.Is<string>(key => key != "Str.Dialog.ProjectGroup.ProjectsRefused")).Returns(ci => ci.Arg<string>());
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>())
            .Returns(ci => { messages.Add(ci.ArgAt<string>(0)); return Task.FromResult(MessageBoxResult.Ok); });
        var types = new ContributedProjects();
        Vb6Types.Register(types, new Vb6ProjectFileFormat());
        service = new ProjectService(() => throw new InvalidOperationException(),
            windows, events, manager, Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(), Substitute.For<IUserSidecarService>(), new FileBaselineStore(),
            strings, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), contributed: types)
        {
            OpeningGroupProject = opened.Add,
        };
    }

    public void Dispose()
    {
        Directory.Delete(directory, true);
        GC.SuppressFinalize(this);
    }

    private string WriteProject(string name)
    {
        var path = Path.Join(directory, name + ".vbp");
        File.WriteAllText(path, $"Type=Exe\r\nName=\"{name}\"\r\n");
        return path;
    }

    private string WriteGroup(string lines)
    {
        var path = Path.Join(directory, "Group.vbg");
        File.WriteAllText(path, "VBGROUP 5.0\r\n" + lines);
        return path;
    }

    [Fact]
    public async Task A_network_project_is_never_opened_and_its_line_is_kept()
    {
        WriteProject("First");
        var group = WriteGroup($"Project=First.vbp\r\nProject={Remote}\r\n");

        await service.OpenProject(group);

        opened.Should().ContainSingle().Which.Should().Be(Path.Join(directory, "First.vbp"));
        manager.LoadedProjects.Select(p => p.Name).Should().Equal("First");
        messages.Should().ContainSingle().Which.Should().StartWith("Refused:").And.Contain(Remote);
        // Recorded as written, for the code-trust question a language server waits on (#7484).
        manager.CurrentGroup!.RefusedProjects.Select(r => r.Written).Should().Equal(Remote);
        await service.SaveAllProjects(saveAs: false);
        // The one project loaded becomes the startup project when the group is written, as with any group of one.
        File.ReadAllText(group).Split("\r\n").Should().Contain("StartupProject=First.vbp").And.Contain("Project=" + Remote);
    }

    [Fact]
    public async Task A_network_startup_project_is_kept_as_the_startup_line()
    {
        WriteProject("First");
        var group = WriteGroup($"Project=First.vbp\r\nStartupProject={Remote}\r\n");

        await service.OpenProject(group);

        opened.Should().Equal(Path.Join(directory, "First.vbp"));
        manager.StartupProject.Should().BeNull();
        await service.SaveAllProjects(saveAs: false);
        File.ReadAllText(group).Split("\r\n").Should().Contain("StartupProject=" + Remote);
    }

    // A group file has one startup line, and the reader keeps only the last: a kept startup line written beside a loaded
    // project's would make the reopened group lose that project. So once a loaded project is the startup, the kept line
    // is written as an ordinary project line.
    [Fact]
    public async Task A_kept_startup_line_gives_way_to_a_loaded_startup_project()
    {
        WriteProject("First");
        var group = WriteGroup($"Project=First.vbp\r\nStartupProject={Remote}\r\n");
        await service.OpenProject(group);
        manager.StartupProject = manager.LoadedProjects.Single();

        await service.SaveAllProjects(saveAs: false);

        var lines = File.ReadAllText(group).Split("\r\n");
        lines.Where(line => line.StartsWith("StartupProject=", StringComparison.OrdinalIgnoreCase))
            .Should().Equal("StartupProject=First.vbp");
        lines.Should().Contain("Project=" + Remote);
        var reread = new GroupDeserializer().Deserialize(File.ReadAllText(group));
        reread.ProjectRelativePaths.Should().Equal("First.vbp", Remote);
        reread.StartupProjectRelativePath.Should().Be("First.vbp");
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    // A device or a stream is one only on Windows (#5959): elsewhere the same names are ordinary files.
    [Theory(Skip = "A device or a stream is Windows'.", SkipUnless = nameof(OnWindows))]
    [InlineData(@"NUL.vbp")]
    [InlineData(@"Sub\COM1.vbp")]
    [InlineData(@"First.vbp:hidden")]
    public Task On_Windows_a_device_or_stream_path_is_refused(string written) => A_device_stream_or_namespace_path_is_refused(written);

    [Theory]
    [InlineData(@"//192.0.2.1/hexide/Remote.vbp")]
    [InlineData(@"\\?\UNC\192.0.2.1\hexide\Remote.vbp")]
    public async Task A_device_stream_or_namespace_path_is_refused(string written)
    {
        WriteProject("First");
        var group = WriteGroup($"Project=First.vbp\r\nProject={written}\r\n");

        await service.OpenProject(group);

        opened.Should().Equal(Path.Join(directory, "First.vbp"));
        messages.Should().ContainSingle().Which.Should().Contain(written);
        manager.CurrentGroup!.RefusedProjects.Select(r => r.Written).Should().Equal(written);
    }

    // #7632: a project on another computer leads there from any folder, so the group's refusal is kept as written, in this
    // host's separators, as a project member's is (#7618). Nothing is resolved: off Windows GetFullPath collapses the leading
    // `//` into a local path, and on Windows it folds `..` into the share.
    [Theory]
    [InlineData(Remote)]
    [InlineData("//192.0.2.1/hexide/Remote.vbp")]
    [InlineData(@"\\192.0.2.1\hexide\..\other\Remote.vbp")]
    [InlineData(@"\\?\UNC\192.0.2.1\hexide\Remote.vbp")]
    [InlineData(@"\\.\UNC\192.0.2.1\hexide\Remote.vbp")]
    public async Task A_refused_project_on_another_computer_is_kept_as_written_in_this_hosts_separators(string written)
    {
        WriteProject("First");

        await service.OpenProject(WriteGroup($"Project=First.vbp\r\nProject={written}\r\n"));

        manager.CurrentGroup!.RefusedProjects.Should().ContainSingle()
            .Which.Where.Should().Be(Vb6ProjectPaths.ToHostPath(written));
    }

    // Anything else stays joined to the group's folder, so two groups writing it from different folders are asked about
    // separately (#7484).
    [Theory(Skip = "A file stream is Windows'.", SkipUnless = nameof(OnWindows))]
    [InlineData(@"First.vbp:hidden")]
    [InlineData(@"Sub\First.vbp:hidden")]
    public async Task On_Windows_a_refused_stream_stays_joined_to_the_groups_folder(string written)
    {
        WriteProject("First");

        await service.OpenProject(WriteGroup($"Project=First.vbp\r\nProject={written}\r\n"));

        manager.CurrentGroup!.RefusedProjects.Should().ContainSingle()
            .Which.Where.Should().Be(Path.Join(directory, written));
    }

    // #7632: a held group's refused project is held by its own path, which is in none of the group's places, and so is any
    // folder holding it, until a Yes. Off Windows that path is the one the group's file names, in this host's separators.
    [AvaloniaFact]
    public async Task A_groups_refused_project_is_held_by_its_own_path_until_a_yes()
    {
        WriteProject("First");
        await service.OpenProject(WriteGroup($"Project=First.vbp\r\nProject={Remote}\r\n"));
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(ci => ci.Arg<string>());
        var reach = new LanguageServerReach(() => manager, new CodeTrust(windows, strings, _ => false), strings);
        var remote = Vb6ProjectPaths.ToHostPath(Remote);
        var spellings = new[] { remote, LspDocumentUri.ForFile(remote), Vb6ProjectPaths.ToHostPath(@"\\192.0.2.1\hexide") };

        foreach (var spelling in spellings)
            reach.MayTell(spelling).Should().BeFalse($"{spelling} names the refused project or a folder holding it");
        reach.MayTell(Vb6ProjectPaths.ToHostPath(@"\\192.0.2.1\hexide\Other.vbp")).Should().BeTrue("nothing of the group's");

        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
                Arg.Any<Window?>(), Arg.Any<MessageBoxLayout>())
            .Returns(Task.FromResult(MessageBoxResult.Yes));
        (await reach.AskAsync("Some Server", remote, TestContext.Current.CancellationToken)).Should().BeTrue();

        foreach (var spelling in spellings)
            reach.MayTell(spelling).Should().BeTrue($"the Yes covers {spelling}");
    }

    // .NET takes \??\UNC\host\share\x as fully qualified, with that whole prefix as its root, so the text check passes it and
    // where it resolves must refuse it (#5932). Windows only: elsewhere the same text is an ordinary local path.
    [WindowsOnlyFact]
    public async Task A_project_behind_the_nt_namespace_prefix_is_refused()
    {
        WriteProject("First");
        const string written = @"\??\UNC\192.0.2.1\hexide\Remote.vbp";
        var group = WriteGroup($"Project=First.vbp\r\nProject={written}\r\n");
        // An unreachable host's attributes throw, which also ends in a refusal, so only this record shows the contact.
        var touched = new List<string>();
        var original = HexIDE.TypeLibrary.TypeLibReader.Attributes;
        HexIDE.TypeLibrary.TypeLibReader.Attributes = p =>
        {
            touched.Add(p);
            return p.Contains("192.0.2.1") ? throw new FileNotFoundException(p) : original(p);
        };
        try
        {
            await service.OpenProject(group);
        }
        finally { HexIDE.TypeLibrary.TypeLibReader.Attributes = original; }

        opened.Should().Equal(Path.Join(directory, "First.vbp"));
        messages.Should().ContainSingle().Which.Should().Contain(written);
        touched.Should().NotContain(p => p.Contains("192.0.2.1"));
    }

    // A group opened from a share has already reached that host, so a project it names relatively, on the same share, opens.
    // A path on that share is walked for links (#5946), which asks only that share; a recorded stand-in answers here, so
    // nothing reaches 192.0.2.x, and the record shows no other host or share was asked.
    [WindowsOnlyFact]
    public void A_group_on_a_share_opens_its_own_relative_projects_and_no_others()
    {
        const string share = @"\\192.0.2.1\hexide\Group";
        var asked = new List<string>();
        var original = LocalPath.Attributes;
        LocalPath.Attributes = path => { asked.Add(path); return FileAttributes.Directory; };
        try
        {
            ProjectService.MayOpenFromGroup("Remote.vbp", share + @"\Remote.vbp", share).Should().BeTrue();
            ProjectService.MayOpenFromGroup(@"..\Other\Remote.vbp", @"\\192.0.2.1\hexide\Other\Remote.vbp", share).Should().BeTrue();
            ProjectService.MayOpenFromGroup(@"\\192.0.2.1\hexide\Group\Remote.vbp", share + @"\Remote.vbp", share)
                .Should().BeFalse("a path written as a network path is refused on its text, wherever the group is");
            ProjectService.MayOpenFromGroup("Remote.vbp", @"\\192.0.2.2\hexide\Remote.vbp", share)
                .Should().BeFalse("a link to another host is not the group's share");
            ProjectService.MayOpenFromGroup("Remote.vbp", @"\\192.0.2.1\other\Remote.vbp", share)
                .Should().BeFalse("another share on the same host is not the group's share");
        }
        finally { LocalPath.Attributes = original; }

        asked.Should().NotBeEmpty().And.OnlyContain(path => path.StartsWith(@"\\192.0.2.1\hexide\", StringComparison.OrdinalIgnoreCase));
    }

    // As before: a local project, named relatively or absolutely, opens, and nothing is said.
    [Fact]
    public async Task Local_projects_open_whether_relative_or_absolute()
    {
        WriteProject("First");
        var second = WriteProject("Second");
        var group = WriteGroup($"Project=First.vbp\r\nProject={second}\r\n");

        await service.OpenProject(group);

        manager.LoadedProjects.Select(p => p.Name).Should().Equal("First", "Second");
        opened.Should().HaveCount(2);
        messages.Should().BeEmpty();
        manager.CurrentGroup!.RefusedProjects.Should().BeEmpty();
    }
}
