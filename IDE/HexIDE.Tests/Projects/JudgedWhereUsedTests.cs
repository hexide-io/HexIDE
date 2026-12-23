using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Paths a project, a profile or a link chose, each judged by the walk on the call that uses it. Asking anything about a path on
/// another computer contacts it, so each of these is refused, or worked out by its text, before the disk is asked.
/// </summary>
/// <remarks>
/// No test can watch a network contact, so another computer is stood in for by a folder whose attributes the walk can't read,
/// as <see cref="PostLoadLinkReachTests"/> does. The walk then says the path leaves, while a call that follows the link finds an
/// ordinary local file, so each case fails by its value where the path isn't judged.
/// </remarks>
public sealed class JudgedWhereUsedTests : IDisposable
{
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-judged-");
    private readonly Func<string, FileAttributes> attributesOf = LocalPath.Attributes;
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService strings = Substitute.For<ILocalizationService>();

    public JudgedWhereUsedTests() => strings.GetString(Arg.Any<string>()).Returns(call =>
        call.Arg<string>() is "Str.CodeTrust.Prompt" ? "Run {0}? {1} {2}" : call.Arg<string>());

    public void Dispose()
    {
        LocalPath.Attributes = attributesOf;
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    public static bool CanCreateSymbolicLinks => SymbolicLinks.RunTests;
    public static bool OnWindows => OperatingSystem.IsWindows();
    public static bool OnWindowsWithLinks => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;
    public static bool AdminShareAnswers => CompanionReachableTests.AdminShareAnswers && Directory.Exists(@"C:\PROGRA~1");

    /// <summary>A folder that stands in for one on another computer: the walk can't read it.</summary>
    private string OtherComputer()
    {
        var other = Directory.CreateDirectory(Path.Join(root, "other")).FullName;
        LocalPath.Attributes = path => path.StartsWith(other, StringComparison.OrdinalIgnoreCase)
            ? throw new IOException("stands in for a computer the walk won't contact") : attributesOf(path);
        return other;
    }

    private static void SwapForLink(string folder, string target)
    {
        Directory.Delete(folder, recursive: true);
        Directory.CreateSymbolicLink(folder, target);
    }

    // The question about code from outside this computer compares each marked file with what HexIDE read, to say whether a Yes
    // removes its mark. That happens before the question is shown.
    [Fact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(OnWindowsWithLinks))]
    public async Task The_trust_question_does_not_read_a_file_whose_folder_came_to_lead_elsewhere()
    {
        var folder = Directory.CreateDirectory(Path.Join(root, "P", "code")).FullName;
        var module = Path.Join(folder, "Module1.bas");
        File.WriteAllText(module, "Sub Main()\r\nEnd Sub\r\n");
        File.WriteAllText(module + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        var baselines = new FileBaselineStore();
        baselines.Record(module, File.ReadAllBytes(module));
        var trust = new CodeTrust(windows, strings, baselines: baselines);
        trust.Observe(module);
        var other = OtherComputer();
        File.Copy(module, Path.Join(other, "Module1.bas"));
        SwapForLink(folder, other);
        string? asked = null;
        windows.MessageBox(Arg.Do<string>(text => asked = text), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(MessageBoxResult.No);

        await trust.AskAsync("P", [new UntrustedFile(LocalPath.Comparable(module), CodeOrigin.Downloaded)]);

        asked.Should().NotBeNull().And.NotContain("Str.CodeTrust.RemovesMark", "the file isn't read to find out");
    }

    // Two forward slashes name another computer as two backslashes do.
    [Fact(Skip = @"Needs this machine's administrative share and C:\PROGRA~1.", SkipUnless = nameof(AdminShareAnswers))]
    public void A_reference_on_another_computer_keeps_its_short_name_whichever_slashes_it_has()
    {
        const string path = "//localhost/c$/PROGRA~1/Probe.tlb";
        Path.GetFullPath(path).Should().Contain("Program Files", "GetFullPath asks the share, which is what this stands in for");

        SerializedProject.ReferencePath(path, @"\\127.0.0.1\c$\work", @"\\127.0.0.1\c$\work").Should().Contain("PROGRA~1");
    }

    [Theory]
    [InlineData(@"\\203.0.113.9\share\a.res")]
    [InlineData("//203.0.113.9/share/a~1.res")]
    public void A_resource_file_its_project_may_not_read_is_not_looked_for(string written) => ReadsNoResourceFile(written);

    // Elsewhere each is an ordinary file's name.
    [Theory(Skip = "A device and a file stream are Windows' own", SkipUnless = nameof(OnWindows))]
    [InlineData("a.res:stream")]
    [InlineData("NUL")]
    public void A_resource_file_that_is_a_device_or_a_stream_is_not_looked_for(string written) => ReadsNoResourceFile(written);

    private void ReadsNoResourceFile(string written)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { AbsolutePath = Path.Join(root, "P.vbp") };
        project.UnknownPreSectionLines.Add((0, $"ResFile32=\"{written}\""));

        Win32Resources.PathFor(project).Should().BeNull();
    }

    [Fact]
    public void A_resource_file_beside_its_project_is_read()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { AbsolutePath = Path.Join(root, "P.vbp") };
        project.UnknownPreSectionLines.Add((0, @"ResFile32=""res\a.res"""));

        Win32Resources.PathFor(project).Should().Be(Path.Join(root, "res", "a.res"));
    }

    // Add File gives a member of a project with no file yet the path it was opened from, and one file's Save writes it there.
    // The link names a documentation address, and the walk reads only the link's text, so nothing is contacted.
    [Fact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(OnWindowsWithLinks))]
    public void One_file_of_a_project_with_no_file_yet_is_not_saved_where_its_folder_came_to_lead()
    {
        var folder = Directory.CreateDirectory(Path.Join(root, "shared")).FullName;
        var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "Module1", ModuleKind.StandardModule)
            { AbsolutePath = Path.Join(folder, "Module1.bas") };
        module.Owner.AddModule(module);
        Service().LeavesThisComputer(module, module.AbsolutePath!).Should().BeFalse();

        SwapForLink(folder, @"\\192.0.2.1\hexide");

        Service().LeavesThisComputer(module, module.AbsolutePath!).Should().BeTrue();
    }

    // Judged as the text names it, as Windows and .NET open it: ".." after a link is taken from the text, not from where the link leads.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public void The_walk_takes_a_parent_step_from_the_text()
    {
        var target = Directory.CreateDirectory(Path.Join(root, "deep", "target")).FullName;
        Directory.CreateSymbolicLink(Path.Join(root, "link"), target);
        var beside = Directory.CreateDirectory(Path.Join(root, "beside")).FullName;
        File.WriteAllText(Path.Join(beside, "a.tlb"), "the file the path opens");
        var path = Path.Join(root, "link", "..", "beside", "a.tlb");
        File.ReadAllText(path).Should().Be("the file the path opens");

        LocalPath.Follow(path, null)!.Value.Path.Should().Be(Path.Join(beside, "a.tlb"));
    }

    // The root is judged as it was written, and the path comes back so: off Windows, a path made full first has lost the
    // second slash, and reads as this computer's.
    [Theory]
    [InlineData("//203.0.113.9/share/a.tlb")]
    [InlineData("//203.0.113.9/share/sub/../a.tlb")]
    public void The_walk_judges_two_slashes_before_it_works_out_the_path(string path)
    {
        List<string> asked = [];
        LocalPath.Attributes = one => { asked.Add(one); return attributesOf(one); };

        LocalPath.Follow(path, null).Should().Be((path, false));
        asked.Should().BeEmpty();
    }

    [Fact]
    public void The_walk_cannot_judge_a_name_no_file_can_have() =>
        LocalPath.Follow(Path.Join(root, "a\0b.tlb"), null).Should().BeNull();

    private ProjectService Service() => new(() => throw new InvalidOperationException(), windows, Substitute.For<IEventBus>(),
        Substitute.For<IProjectManager>(), Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
        Substitute.For<IUserSidecarService>(), new FileBaselineStore(), strings, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
}
