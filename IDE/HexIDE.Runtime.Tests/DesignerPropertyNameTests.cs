using System.IO;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

public class DesignerPropertyNameTests : BaseVBTestFixture
{
    private const string BandProperty = "_Band(0).Cols = 2";
    private const string GridType = "MSHierarchicalFlexGridLib.MSHFlexGrid";

    // These property lines come from VB6-saved files in https://github.com/hexide-io/HexIDE/issues/7129.
    [Theory]
    [InlineData(GridType, BandProperty)]
    [InlineData("NoSuchLib.Widget", "Name:1 = \"Form1.frx\":0000")]
    [InlineData("TabDlg.SSTab", "Tab(0)ContCtrlCap(1) = \"Command1\"")]
    public async Task A_saved_property_name_lets_the_form_code_run(string controlType, string property)
    {
        await RunStartupForm(Form($"""
               Begin {controlType} Control1
                  {property}
               End
            """));
    }

    [Fact]
    public async Task An_indexed_band_in_a_saved_user_control_lets_the_form_code_run()
    {
        await RunStartupForm(Form(""), $"""
            VERSION 5.00
            Begin VB.UserControl Control1
               Begin {GridType} Grid1
                  {BandProperty}
               End
            End
            Attribute VB_Name = "Control1"

            """);
    }

    [Theory]
    [InlineData("_Band(0).Cols 2")]
    [InlineData("Tab(0)ContCtrlCap(1 = \"Command1\"")]
    public void A_damaged_property_line_still_reports_a_syntax_error(string property)
    {
        var parse = () => new SyntaxChecker().Run(Form("   " + property));

        parse.Should().Throw<VBCompileErrorException>().WithMessage("*Syntax error*");
    }

    private static string Form(string body) => $"""
        VERSION 5.00
        Begin VB.Form Form1
           Caption = "Form1"
        {body}
        End
        Attribute VB_Name = "Form1"
        Private Sub Form_Load()
            Debug.Print "ran"
        End Sub

        """;

    private async Task RunStartupForm(string formSource, string? userControlSource = null)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-designer-property-");
        try
        {
            var path = Path.Combine(directory.FullName, "Project1.vbp");
            var projectSource = "Type=Exe\nForm=Form1.frm\nStartup=\"Form1\"\nName=\"Project1\"\n";
            if (userControlSource is not null)
            {
                projectSource += "UserControl=Control1.ctl\n";
                File.WriteAllText(Path.Combine(directory.FullName, "Control1.ctl"), userControlSource.ReplaceLineEndings("\r\n"));
            }
            File.WriteAllText(path, projectSource.ReplaceLineEndings("\r\n"));
            File.WriteAllText(Path.Combine(directory.FullName, "Form1.frm"), formSource.ReplaceLineEndings("\r\n"));
            var project = (await new ProjectLoader().LoadAsync(path, new ErrorSink())).Project;
            var window = new VBWindowContext(new MockStdLib(debug));
            var program = new VBProgram(project.StartupForm!, window, debugController: null, openForm: null);
            try
            {
                (await window.StartAsync()).Should().BeTrue();
                AssertDebugLog([new Vb6Value("ran")]);
            }
            finally
            {
                program.Abandon();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed class ErrorSink : IDeserializeErrorSink
    {
        public void LogError(string error) { }
    }
}
