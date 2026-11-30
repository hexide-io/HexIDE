using System.IO;
using System.Text;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A project opens only the members it may reach (#5920). A downloaded project chooses its member paths, and asking whether
/// a network path exists has Windows connect to that host, offering the signed-in account's credentials. So a member path
/// naming another computer, a device or a file stream is refused on its text, before anything touches it: the load says
/// so, and the member's line is kept, as a missing file's is.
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
    [InlineData(@"Class=Device; NUL.cls", "NUL.cls")]
    [InlineData(@"Form=Sub\COM1.frm", @"Sub\COM1.frm")]
    [InlineData(@"Module=Hidden; Hidden.bas:secret", "Hidden.bas:secret")]
    [InlineData(@"RelatedDoc=\\192.0.2.1\hexide\Readme.txt", @"\\192.0.2.1\hexide\Readme.txt")]
    public async Task A_member_the_project_may_not_reach_is_refused_before_anything_touches_it(string line, string written)
    {
        var sink = new Sink();

        var project = (await Loader().LoadAsync(WriteProject(line), sink)).Project;

        sink.Keyed.Should().ContainSingle(e => e.Key == "Str.ProjectLoad.MemberRefused")
            .Which.Arguments.Should().Equal(written);
        sink.Keyed.Should().NotContain(e => e.Key == "Str.ProjectLoad.MemberNotFound");
        asked.Should().Equal(Path.Join(dir, "Module1.bas"));
        project.PreservedItemLines.Should().Equal(line);
        project.Modules.Select(m => m.Name).Should().Equal("Module1");
        project.RelatedDocuments.Should().BeEmpty();
    }

    // The one shape that loaded before: a member in a file stream, on Windows an alternate data stream of Hidden.bas, and
    // elsewhere a file whose name holds a colon.
    [Fact]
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
    }
}
