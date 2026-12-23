using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// What starts when a project's <c>Startup=</c> line is missing, or names nothing the project has (#8012). Measured in VB6 SP6 on
/// 2026-12-23, by F5 and as native and p-code EXEs, which agreed:
/// docs/vb6-fidelity-oracle/when-a-document-gets-a-file-and-what-a-dangling-startup-does.md.
/// </summary>
public sealed class ImpliedSubMainTests : IDisposable
{
    private const string Main = "Sub Main()\r\nEnd Sub\r\n";
    private const string Other = "Sub Other()\r\nEnd Sub\r\n";
    private const string Module = "Module=Module1; Module1.bas\r\n";
    private const string Form1 = "Form=Form1.frm\r\n";
    private const string Form2 = "Form=Form2.frm\r\n";
    private const string Name = "Name=\"P\"\r\n";

    private readonly string directory = Directory.CreateTempSubdirectory("hexide-implied-main-").FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) { }
    }

    private string ProjectPath => Path.Combine(directory, "P.vbp");

    private async Task<ProjectDefinition> Load(string vbp, string code = Main, bool form1 = true)
    {
        foreach (var form in form1 ? new[] { "Form1", "Form2" } : ["Form2"])
            File.WriteAllText(Path.Combine(directory, form + ".frm"),
                $"VERSION 5.00\r\nBegin VB.Form {form}\r\nEnd\r\nAttribute VB_Name = \"{form}\"\r\n");
        File.WriteAllText(Path.Combine(directory, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\n" + code);
        File.WriteAllText(ProjectPath, vbp);
        return (await new ProjectLoader().LoadAsync(ProjectPath, new Sink())).Project;
    }

    private string Saved(ProjectDefinition project) => new ProjectSerializer().Serialize(project, ProjectPath);

    private static string? StartOf(ProjectDefinition project) => project.StartsAtSubMain ? "Sub Main" : project.StartupForm?.Name;

    [Theory]
    // No line: the first form in the file, even beside a Sub Main, and Sub Main where there's no form.
    [InlineData("Type=Exe\r\n" + Module + Name, "Sub Main")]
    [InlineData("Type=Exe\r\n" + Module + Form1 + Name, "Form1")]
    [InlineData("Type=Exe\r\n" + Module + Form2 + Form1 + Name, "Form2")]
    // A line that names nothing: only Sub Main will do.
    [InlineData("Type=Exe\r\n" + Module + "Startup=\"Form9\"\r\n" + Name, "Sub Main")]
    [InlineData("Type=Exe\r\n" + Module + Form1 + "Startup=\"Form9\"\r\n" + Name, "Sub Main")]
    [InlineData("Type=Exe\r\n" + Module + "Startup=\"(None)\"\r\n" + Name, "Sub Main")]
    [InlineData("Type=Exe\r\n" + Module + Form1 + "Startup=\"(None)\"\r\n" + Name, "Sub Main")]
    [InlineData("Type=Exe\r\n" + Module + Form1 + "Startup=\"\"\r\n" + Name, "Sub Main")]
    [InlineData("Type=OleExe\r\n" + Module + Name, "Sub Main")]
    [InlineData("Type=OleExe\r\n" + Module + "Startup=\"Form9\"\r\n" + Name, "Sub Main")]
    // The ordinary lines, which name what starts.
    [InlineData("Type=Exe\r\n" + Module + Form1 + "Startup=\"Sub Main\"\r\n" + Name, "Sub Main")]
    [InlineData("Type=Exe\r\n" + Module + Form1 + Form2 + "Startup=\"Form2\"\r\n" + Name, "Form2")]
    // Not measured, so as before: an ActiveX EXE set to (None), and a library, which nothing starts.
    [InlineData("Type=OleExe\r\n" + Module + "Startup=\"(None)\"\r\n" + Name, null)]
    [InlineData("Type=OleDll\r\n" + Module + "Startup=\"(None)\"\r\n" + Name, null)]
    [InlineData("Type=OleDll\r\n" + Module + Name, null)]
    [InlineData("Type=Control\r\n" + Module + Name, null)]
    public async Task What_starts(string vbp, string? start)
    {
        StartOf(await Load(vbp)).Should().Be(start);
    }

    [Theory]
    [InlineData(Module + Name, Other)]
    [InlineData(Module + "Startup=\"Form9\"\r\n" + Name, Other)]
    [InlineData(Module + Form1 + "Startup=\"Form9\"\r\n" + Name, Other)]
    [InlineData(Module + Form1 + "Startup=\"(None)\"\r\n" + Name, Other)]
    [InlineData(Module + Name, "Function Main()\r\nEnd Function\r\n")]
    [InlineData(Module + Name, "Sub Mainframe()\r\nEnd Sub\r\n")]
    [InlineData(Module + Name, "'Sub Main()\r\n")]
    public async Task With_no_Sub_Main_there_is_nothing_to_start(string lines, string code)
    {
        // VB6: "Must have startup form or Sub Main()", though there's a form.
        var project = await Load("Type=Exe\r\n" + lines, code);

        StartOf(project).Should().BeNull();
        Action start = () => _ = VBLoader.RunMadeProgram(project, TestContext.Current.CancellationToken, out _);
        start.Should().Throw<VBCompileErrorException>().WithMessage($"*{BasicInterpreter.NoStartupObject}*");
        Saved(project).Should().Be("Type=Exe\r\n" + lines);
    }

    [Theory]
    [InlineData("Private Sub Main()\r\nEnd Sub\r\n")]
    [InlineData("Dim n\r\n\r\n  public static sub main ' starts here\r\nEnd Sub\r\n")]
    [InlineData("Sub Main _\r\n()\r\nEnd Sub\r\n")]
    public async Task Sub_Main_is_found_however_it_is_written(string code) =>
        StartOf(await Load("Type=Exe\r\n" + Module + Name, code)).Should().Be("Sub Main");

    [Theory]
    [InlineData(Module + Name)]
    [InlineData(Module + "Startup=\"Form9\"\r\n" + Name)]
    [InlineData(Module + Form1 + "Startup=\"Form9\"\r\n" + Name)]
    [InlineData(Module + Form1 + "Startup=\"(None)\"\r\n" + Name)]
    [InlineData(Module + Form1 + "Startup=\"\"\r\n" + Name)]
    public async Task A_save_keeps_the_startup_line_as_the_file_had_it(string lines)
    {
        // VB6 writes Startup="Sub Main" for each of these.
        var project = await Load("Type=Exe\r\n" + lines);

        project.SubMainIsImplied.Should().BeTrue();
        Saved(project).Should().Be("Type=Exe\r\n" + lines);
    }

    [Fact]
    public async Task A_form_that_did_not_load_may_be_the_startup_form()
    {
        const string vbp = "Type=Exe\r\n" + Module + Form1 + "Startup=\"Form1\"\r\n" + Name;

        var project = await Load(vbp, form1: false);

        StartOf(project).Should().BeNull();
        Saved(project).Should().Be(vbp);
    }

    // The file's own line would now start the form, so Sub Main is written down.
    [Theory]
    [InlineData("", "Form1")]
    [InlineData("Startup=\"Form9\"\r\n", "Form9")]
    public async Task A_form_added_later_does_not_take_over_the_start(string line, string form)
    {
        var project = await Load("Type=Exe\r\n" + Module + line + Name);

        project.AddForm(new FormDefinition(project, FormComponentClass.Instance, form));

        StartOf(project).Should().Be("Sub Main");
        Saved(project).Should().Contain("Startup=\"Sub Main\"\r\n").And.NotContain("Form9\"");
    }

    [Fact]
    public async Task Choosing_Sub_Main_writes_it()
    {
        var project = await Load("Type=Exe\r\n" + Module + Form1 + "Startup=\"Form9\"\r\n" + Name);

        project.StartupForm = project.Forms[0];
        project.SubMainIsImplied.Should().BeFalse();
        Saved(project).Should().Contain("Startup=\"Form1\"\r\n");
        project.StartsAtSubMain = true;

        Saved(project).Should().Contain("Startup=\"Sub Main\"\r\n");
    }
}
