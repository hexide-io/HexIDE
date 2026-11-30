using System.IO;
using System.Text;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A form's companion binary is read only when it resolves somewhere local (#5946). Its name follows its member's, but the
/// file can be a link, and reading a link to a share has Windows connect to the host, offering the signed-in account's
/// credentials: hexide-sign measured 21.1 s against 192.0.2.1, reserved for documentation, which never answers.
/// </summary>
public sealed class CompanionReachTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "hexide-companion-reach-" + Guid.NewGuid().ToString("N"));

    public CompanionReachTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<(string Key, object[] Arguments)> Keyed { get; } = [];
        public void LogError(string error) { }
        public void LogError(string key, string fallback, params object[] arguments) => Keyed.Add((key, arguments));
    }

    private string WriteProject()
    {
        File.WriteAllText(Path.Combine(dir, "Form1.frm"), """
            VERSION 5.00
            Begin VB.Form Form1
               Caption         =   "Form1"
               ClientHeight    =   3000
               ClientWidth     =   4000
            End
            Attribute VB_Name = "Form1"

            """.ReplaceLineEndings("\r\n"), Encoding.ASCII);
        var path = Path.Combine(dir, "P.vbp");
        File.WriteAllText(path, "Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n", Encoding.ASCII);
        return path;
    }

    [Fact(Skip = "A link to a share is a Windows path.", SkipUnless = nameof(OnWindows))]
    public async Task A_companion_linked_to_a_share_is_not_read()
    {
        File.CreateSymbolicLink(Path.Combine(dir, "Form1.frx"), @"\\192.0.2.1\hexide\Form1.frx");
        var read = new List<string>();
        var sink = new Sink();

        var project = (await new ProjectLoader { FileRead = (path, _) => read.Add(path) }.LoadAsync(WriteProject(), sink)).Project;

        sink.Keyed.Should().ContainSingle(e => e.Key == "Str.ProjectLoad.CompanionRefused")
            .Which.Arguments.Should().Equal("Form1.frx");
        read.Should().NotContain(path => path.EndsWith(".frx", StringComparison.OrdinalIgnoreCase));
        project.Forms.Select(f => f.Name).Should().Equal("Form1");
    }

    /// <summary>A local path as the machine's own administrative share shows it, as hexide-sign measured through it.</summary>
    private static string OnShare(string path) => @"\\localhost\" + path[0] + "$" + path[2..];

    public static bool AdminShareAnswers => OperatingSystem.IsWindows() && Directory.Exists(OnShare(Path.GetTempPath()));

    // A project opened from a share has reached that host already, so the ordinary companion beside its form is read: the
    // first version refused it, as it refuses any path on a share, and lost every companion such a project had.
    [Fact(Skip = @"Needs this machine's administrative share, \\localhost\<drive>$.", SkipUnless = nameof(AdminShareAnswers))]
    public async Task A_companion_beside_a_project_opened_from_a_share_is_read()
    {
        File.WriteAllBytes(Path.Combine(dir, "Form1.frx"), []);
        var project = OnShare(WriteProject());
        var read = new List<string>();
        var sink = new Sink();

        var loaded = (await new ProjectLoader { FileRead = (path, _) => read.Add(path) }.LoadAsync(project, sink)).Project;

        sink.Keyed.Should().NotContain(e => e.Key == "Str.ProjectLoad.CompanionRefused");
        read.Should().Contain(Path.Combine(OnShare(dir), "Form1.frx"));
        loaded.Forms.Select(f => f.Name).Should().Equal("Form1");
    }

    // A companion on that share can itself be a link, and Windows followed one read through \\localhost\C$ to another host,
    // spending 21 s on it. A link whose target leaves the project's share is not read.
    [Fact(Skip = @"Needs this machine's administrative share, \\localhost\<drive>$.", SkipUnless = nameof(AdminShareAnswers))]
    public async Task A_companion_on_a_projects_share_that_links_to_another_host_is_not_read()
    {
        File.CreateSymbolicLink(Path.Combine(dir, "Form1.frx"), @"\\192.0.2.80\hexide\Form1.frx");
        var project = OnShare(WriteProject());
        var read = new List<string>();
        var sink = new Sink();

        var loaded = (await new ProjectLoader { FileRead = (path, _) => read.Add(path) }.LoadAsync(project, sink)).Project;

        sink.Keyed.Should().ContainSingle(e => e.Key == "Str.ProjectLoad.CompanionRefused")
            .Which.Arguments.Should().Equal("Form1.frx");
        read.Should().NotContain(path => path.EndsWith(".frx", StringComparison.OrdinalIgnoreCase));
        loaded.Forms.Select(f => f.Name).Should().Equal("Form1");
    }

    // As before: a companion that is an ordinary local file is read.
    [Fact]
    public async Task A_local_companion_is_read()
    {
        File.WriteAllBytes(Path.Combine(dir, "Form1.frx"), []);
        var read = new List<string>();
        var sink = new Sink();

        await new ProjectLoader { FileRead = (path, _) => read.Add(path) }.LoadAsync(WriteProject(), sink);

        sink.Keyed.Should().NotContain(e => e.Key == "Str.ProjectLoad.CompanionRefused");
        read.Should().Contain(Path.Combine(dir, "Form1.frx"));
    }
}
