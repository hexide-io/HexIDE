using System.IO;
using System.Text;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A project opens only the members it may reach (#5920). A downloaded project chooses its member paths, and asking whether
/// a network path exists has Windows connect to that host, offering the signed-in account's credentials. So a member path
/// naming another computer, or on Windows a device or a file stream, is refused on its text, before anything touches it:
/// the load says so, and the member's line is kept, as a missing file's is.
/// </summary>
/// <remarks>
/// The loader joins a member path onto the project's folder, so on main a network path landed inside the folder and was
/// merely not found; the refusal makes it never asked about at all. The stream row is the one whose result changes: a
/// member in a file stream used to load. 192.0.2.1 is reserved for documentation and never answers.
/// </remarks>
public sealed class ProjectMemberReachTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "hexide-member-reach-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> asked = [];

    public ProjectMemberReachTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<(string Key, object[] Arguments)> Keyed { get; } = [];
        public void LogError(string error) { }
        public void LogError(string key, string fallback, params object[] arguments) => Keyed.Add((key, arguments));
    }

    private ProjectLoader Loader() => new() { FileExists = path => { asked.Add(path); return File.Exists(path); } };

    private string WriteProject(string memberLine)
    {
        File.WriteAllText(Path.Combine(dir, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\nEnd Sub\r\n",
            Encoding.ASCII);
        var path = Path.Combine(dir, "P.vbp");
        File.WriteAllText(path, $"Type=Exe\r\nModule=Module1; Module1.bas\r\n{memberLine}\r\nStartup=\"Sub Main\"\r\nName=\"P\"\r\n",
            Encoding.ASCII);
        return path;
    }

    [Theory]
    [InlineData(@"Module=Remote; \\192.0.2.1\hexide\Remote.bas", @"\\192.0.2.1\hexide\Remote.bas")]
    [InlineData(@"Module=Remote; //192.0.2.1/hexide/Remote.bas", @"//192.0.2.1/hexide/Remote.bas")]
    [InlineData(@"Class=Remote; \\?\UNC\192.0.2.1\hexide\Remote.cls", @"\\?\UNC\192.0.2.1\hexide\Remote.cls")]
    [InlineData(@"Form=\\192.0.2.1\hexide\Remote.frm", @"\\192.0.2.1\hexide\Remote.frm")]
    [InlineData(@"UserControl=\\192.0.2.1\hexide\Remote.ctl", @"\\192.0.2.1\hexide\Remote.ctl")]
    [InlineData(@"RelatedDoc=\\192.0.2.1\hexide\Readme.txt", @"\\192.0.2.1\hexide\Readme.txt")]
    [InlineData(@"Module=Up; \\192.0.2.1\hexide\..\other\Remote.bas", @"\\192.0.2.1\hexide\..\other\Remote.bas")]
    [InlineData(@"Module=Device; \\.\UNC\192.0.2.1\hexide\Remote.bas", @"\\.\UNC\192.0.2.1\hexide\Remote.bas")]
    public async Task A_member_the_project_may_not_reach_is_refused_before_anything_touches_it(string line, string written)
    {
        var project = await Refused(line, written);

        // Kept as written, in this host's separators, whichever folder the project is in, so one answer covers every project
        // writing it (#7618). Nothing is resolved: `..` and a \\?\ or \\.\ prefix stay as they are.
        project.RefusedMembers.Single().Where.Should().Be(HexIDE.Projects.Vb6ProjectPaths.ToHostPath(written));
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    // A device or a stream is one only on Windows (#5959).
    [Theory(Skip = "A device or a stream is Windows'.", SkipUnless = nameof(OnWindows))]
    [InlineData(@"Class=Device; NUL.cls", "NUL.cls")]
    [InlineData(@"Module=Aux; AUX.bas", "AUX.bas")]
    [InlineData(@"Form=Sub\COM1.frm", @"Sub\COM1.frm")]
    [InlineData(@"Module=Hidden; Hidden.bas:secret", "Hidden.bas:secret")]
    public async Task On_Windows_a_device_or_a_stream_is_refused_before_anything_touches_it(string line, string written)
    {
        var project = await Refused(line, written);

        // A relative path is kept joined to the project's folder, so the same text from another folder is another place (#7484).
        project.RefusedMembers.Single().Where.Should().Be(Path.Join(dir, HexIDE.Projects.Vb6ProjectPaths.ToHostPath(written)));
    }

    // A path from the root of the project's drive is joined to that root as the load joins it, not kept as written (#7618).
    [Fact(Skip = "A file stream is Windows'.", SkipUnless = nameof(OnWindows))]
    public async Task A_refused_path_from_the_drives_root_is_kept_joined_to_that_root()
    {
        var written = @"\Hidden.bas:secret";
        var project = await Refused(@"Module=Hidden; " + written, written);

        project.RefusedMembers.Single().Where.Should().Be(HexIDE.Projects.Vb6ProjectPaths.ResolveMemberPath(dir, written));
        project.RefusedMembers.Single().Where.Should().StartWith(Path.GetPathRoot(dir)!);
    }

    // A drive-relative path names whatever folder is current on that drive, which a project can't know, so it resolves to
    // nothing and is never judged or recorded (#5896): there's nothing for an answer to be kept against.
    [Fact(Skip = "A drive-relative path is Windows'.", SkipUnless = nameof(OnWindows))]
    public async Task On_Windows_a_drive_relative_member_is_recorded_as_no_refusal()
    {
        var project = (await Loader().LoadAsync(WriteProject(@"Module=Remote; C:Remote.bas"), new Sink())).Project;

        HexIDE.Projects.Vb6ProjectPaths.ResolveMemberPath(dir, "C:Remote.bas").Should().BeNull();
        project.RefusedMembers.Should().BeEmpty();
    }

    // Elsewhere than Windows a device's name and a colon are ordinary in a file's name, and refusing them protected nothing
    // while it broke real projects (#5959).
    [Fact(Skip = "Elsewhere than Windows only.", SkipUnless = nameof(NotOnWindows))]
    public async Task Elsewhere_a_member_named_like_a_device_or_with_a_colon_loads()
    {
        File.WriteAllText(Path.Combine(dir, "aux.bas"), "Attribute VB_Name = \"Aux\"\r\nSub A()\r\nEnd Sub\r\n", Encoding.ASCII);
        File.WriteAllText(Path.Combine(dir, "Notes:1.bas"), "Attribute VB_Name = \"Notes\"\r\nSub B()\r\nEnd Sub\r\n", Encoding.ASCII);
        var sink = new Sink();

        var project = (await Loader().LoadAsync(WriteProject("Module=Aux; aux.bas\r\nModule=Notes; Notes:1.bas"), sink)).Project;

        project.Modules.Select(m => m.Name).Should().Equal("Module1", "Aux", "Notes");
        sink.Keyed.Should().NotContain(e => e.Key == "Str.ProjectLoad.MemberRefused");
        project.RefusedMembers.Should().BeEmpty();
    }

    private async Task<HexIDE.Runtime.ProjectElements.ProjectDefinition> Refused(string line, string written)
    {
        var sink = new Sink();

        var project = (await Loader().LoadAsync(WriteProject(line), sink)).Project;

        sink.Keyed.Should().ContainSingle(e => e.Key == "Str.ProjectLoad.MemberRefused")
            .Which.Arguments.Should().Equal(written);
        sink.Keyed.Should().NotContain(e => e.Key == "Str.ProjectLoad.MemberNotFound");
        asked.Should().Equal(Path.Join(dir, "Module1.bas"));
        project.PreservedItemLines.Should().Equal(line);
        // Recorded as written, for the code-trust question a language server waits on (#7484).
        project.RefusedMembers.Select(r => r.Written).Should().Equal(written);
        project.Modules.Select(m => m.Name).Should().Equal("Module1");
        project.RelatedDocuments.Should().BeEmpty();
        return project;
    }

    // The one shape that loaded before: a member in an alternate data stream of Hidden.bas. Elsewhere the same name is a file
    // whose name holds a colon, which loads (#5959).
    [Fact(Skip = "An alternate data stream is Windows'.", SkipUnless = nameof(OnWindows))]
    public async Task A_member_in_a_file_stream_is_not_loaded_even_when_the_stream_exists()
    {
        File.WriteAllText(Path.Combine(dir, "Hidden.bas"), "", Encoding.ASCII);
        File.WriteAllText(Path.Combine(dir, "Hidden.bas:secret"), "Attribute VB_Name = \"Hidden\"\r\nSub Run()\r\nEnd Sub\r\n",
            Encoding.ASCII);
        var sink = new Sink();

        var project = (await Loader().LoadAsync(WriteProject("Module=Hidden; Hidden.bas:secret"), sink)).Project;

        project.Modules.Select(m => m.Name).Should().Equal("Module1");
        sink.Keyed.Select(e => e.Key).Should().Contain("Str.ProjectLoad.MemberRefused");
        asked.Should().NotContain(path => path.EndsWith(":secret", StringComparison.Ordinal));
        project.RefusedMembers.Select(r => r.Written).Should().Equal("Hidden.bas:secret");
    }

    // As before: a member the project may reach loads, and one that isn't there is reported missing, not refused.
    [Fact]
    public async Task A_local_member_loads_and_a_missing_one_is_not_found()
    {
        var sink = new Sink();

        var project = (await Loader().LoadAsync(WriteProject(@"Module=Lost; Sub\Lost.bas"), sink)).Project;

        project.Modules.Select(m => m.Name).Should().Equal("Module1");
        sink.Keyed.Select(e => e.Key).Should().Equal("Str.ProjectLoad.MemberNotFound");
        asked.Should().Equal(Path.Join(dir, "Module1.bas"), Path.Join(dir, Path.Join("Sub", "Lost.bas")));
        project.PreservedItemLines.Should().Equal(@"Module=Lost; Sub\Lost.bas");
        project.RefusedMembers.Should().BeEmpty("a missing member names nowhere else");
    }
}
