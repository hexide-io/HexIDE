using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// #6858: VB6 SP6's /make refused the LF-only form. HexIDE's save uses CRLF throughout.
public sealed class Vb6LineEndingRoundTripTests : IDisposable
{
    private const string Form = "VERSION 5.00\r\n"
        + "Begin VB.Form Form1 \r\n"
        + "   Caption         =   \"Form1\"\r\n"
        + "   ClientHeight    =   3000\r\n"
        + "   ClientLeft      =   60\r\n"
        + "   ClientTop       =   345\r\n"
        + "   ClientWidth     =   4500\r\n"
        + "   LinkTopic       =   \"Form1\"\r\n"
        + "   ScaleHeight     =   3000\r\n"
        + "   ScaleWidth      =   4500\r\n"
        + "   StartUpPosition =   3  'Windows Default\r\n"
        + "   Begin VB.CommandButton Command1 \r\n"
        + "      Caption         =   \"Command1\"\r\n"
        + "      Height          =   495\r\n"
        + "      Left            =   240\r\n"
        + "      TabIndex        =   0\r\n"
        + "      Top             =   240\r\n"
        + "      Width           =   1215\r\n"
        + "   End\r\n"
        + "End\r\n"
        + "Attribute VB_Name = \"Form1\"\r\n"
        + "Attribute VB_GlobalNameSpace = False\r\n"
        + "Attribute VB_Creatable = False\r\n"
        + "Attribute VB_PredeclaredId = True\r\n"
        + "Attribute VB_Exposed = False\r\n"
        + "Option Explicit\r\n\r\n"
        + "Private Sub Form_Load()\r\n"
        + "    Caption = \"Loaded \"\"form\"\"\"\r\n"
        + "End Sub\r\n";

    private readonly string directory = Directory.CreateTempSubdirectory("hexide-line-ends-").FullName;
    private readonly Vb6ProjectFileFormat format = new();

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task Form_saves_with_CRLF_throughout(string lineEnding)
    {
        Write("Form1.frm", Form.ReplaceLineEndings(lineEnding));
        var project = await Load("Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"Probe\"\r\n");

        var rendered = format.RenderForm(project.Forms.Single(), "Form1.frm");

        Encoding.ASCII.GetBytes(rendered.Text).Should().Equal(Encoding.ASCII.GetBytes(Form));
    }

    [Fact]
    public async Task MDI_form_saves_its_preserved_header_and_code_with_CRLF()
    {
        const string header = "VERSION 5.00\r\nBegin VB.MDIForm Main \r\n   LinkTopic       =   \"Main\"\r\nEnd\r\n";
        const string code = "Attribute VB_Name = \"Main\"\r\nOption Explicit\r\n";
        Write("Main.frm", header.ReplaceLineEndings("\n") + code.ReplaceLineEndings("\r"));
        var project = await Load("Type=Exe\r\nForm=Main.frm\r\nStartup=\"Main\"\r\nName=\"Probe\"\r\n");

        format.RenderForm(project.Forms.Single(), "Main.frm").Text.Should().Be(header + code);
    }

    [Theory]
    [InlineData("UserControl", "ctl", "\n")]
    [InlineData("PropertyPage", "pag", "\n")]
    [InlineData("UserControl", "ctl", "\r\n")]
    [InlineData("PropertyPage", "pag", "\r\n")]
    public async Task Designer_module_saves_with_CRLF_throughout(string kind, string extension, string lineEnding)
    {
        var member = $"Probe.{extension}";
        var expected = $"VERSION 5.00\r\nBegin VB.{kind} Probe \r\nEnd\r\n"
            + "Attribute VB_Name = \"Probe\"\r\nOption Explicit\r\n\r\nPublic Sub Hello()\r\nEnd Sub";
        Write(member, expected.ReplaceLineEndings(lineEnding));
        var project = await Load($"Type=Control\r\n{kind}={member}\r\nName=\"Probe\"\r\n");

        var module = project.Modules.Single();
        module.FormPart.Should().NotBeNull();
        Encoding.ASCII.GetBytes(format.RenderModule(module, member).Text).Should().Equal(Encoding.ASCII.GetBytes(expected));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task Project_saves_with_CRLF_throughout_including_its_extensions(string lineEnding)
    {
        const string expected = "Type=Exe\r\nName=\"Probe\"\r\n\r\n[Extension]\r\nSetting=\"one\ftwo\"  \r\n";
        var project = await Load(expected.Replace("\r\n", lineEnding));

        var rendered = format.RenderProject(project, project.AbsolutePath!);

        Encoding.ASCII.GetBytes(rendered).Should().Equal(Encoding.ASCII.GetBytes(expected));
    }

    [Fact]
    public async Task A_loaded_LF_only_project_without_extensions_already_saves_with_CRLF()
    {
        const string expected = "Type=Exe\r\nName=\"Probe\"\r\n";
        var project = await Load(expected.ReplaceLineEndings("\n"));

        format.RenderProject(project, project.AbsolutePath!).Should().Be(expected);
    }

    [Theory]
    [InlineData("UserControl", "ctl")]
    [InlineData("PropertyPage", "pag")]
    public void A_headerless_designer_module_saves_with_CRLF(string kind, string extension)
    {
        const string code = "Option Explicit\r\n\r\nPublic Sub Hello()\r\nEnd Sub\r\n";
        var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.Control, "Probe"), "Probe",
            Enum.Parse<ModuleKind>(kind));
        module.UpdateCode(code.ReplaceLineEndings("\n"));

        format.RenderModule(module, $"Probe.{extension}").Text.Should().Be(code);
    }

    [Fact]
    public async Task A_loaded_LF_only_standard_module_already_saves_with_CRLF()
    {
        const string expected = "Attribute VB_Name = \"Module1\"\r\nOption Explicit\r\n\r\nPublic Sub Hello()\r\nEnd Sub\r\n";
        Write("Module1.bas", expected.ReplaceLineEndings("\n"));
        var project = await Load("Type=Exe\r\nModule=Module1; Module1.bas\r\nName=\"Probe\"\r\n");

        format.RenderModule(project.Modules.Single(), "Module1.bas").Text.Should().Be(expected);
    }

    [Fact]
    public async Task A_loaded_standard_module_with_mixed_line_endings_already_saves_with_CRLF()
    {
        const string header = "Attribute VB_Name = \"Module1\"\r\n";
        const string body = "Option Explicit\r\n\r\nPublic Sub Hello()\r\nEnd Sub";
        Write("Module1.bas", "Attribute VB_Name = \"Module1\"\rOption Explicit\n\r\nPublic Sub Hello()\nEnd Sub");
        var project = await Load("Type=Exe\r\nModule=Module1; Module1.bas\r\nName=\"Probe\"\r\n");

        var module = project.Modules.Single();
        module.Code.Should().Be(body);
        format.RenderModule(module, "Module1.bas").Text.Should().Be(header + body);
    }

    [Fact]
    public async Task An_LF_in_a_forms_companion_record_survives_the_save()
    {
        var text = Form.Replace("   Caption         =   \"Form1\"", "   Caption         =   $\"Form1.frx\":0000");
        var record = Convert.FromHexString("0500000061620A6364");
        Write("Form1.frm", text.ReplaceLineEndings("\n"));
        File.WriteAllBytes(Path.Join(directory, "Form1.frx"), record);
        var project = await Load("Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"Probe\"\r\n");

        var rendered = format.RenderForm(project.Forms.Single(), "Form1.frm");

        rendered.Text.Should().Contain("   Caption         =   $\"Form1.frx\":0000\r\n");
        rendered.Companion.Should().Equal(record);
    }

    private async Task<ProjectDefinition> Load(string text)
    {
        Write("Probe.vbp", text);
        var result = await new ProjectLoader().LoadAsync(Path.Join(directory, "Probe.vbp"), new ErrorSink());
        return result.Project;
    }

    private void Write(string name, string text) => File.WriteAllText(Path.Join(directory, name), text);

    private sealed class ErrorSink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }
}
