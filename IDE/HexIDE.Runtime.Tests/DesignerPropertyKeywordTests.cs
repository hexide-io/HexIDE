using System.IO;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

public class DesignerPropertyKeywordTests : BaseVBTestFixture
{
    private const string ScaleProperty = "Scale = \"Celsius\"";

    // The carried control and its string-valued Scale property are from https://github.com/hexide-io/HexIDE/issues/6962.
    [Theory]
    [InlineData(ScaleProperty)]
    [InlineData("Scale = 100")]
    [InlineData("Circle = 1")]
    [InlineData("PSet = 1")]
    [InlineData("Currency = 1")]
    [InlineData("BeginProperty Axis\n         Scale = 1\n      EndProperty")]
    [InlineData("BeginProperty Scale\n      EndProperty")]
    [InlineData("BeginProperty Circle\n      EndProperty")]
    [InlineData("BeginProperty PSet\n      EndProperty")]
    [InlineData("BeginProperty Currency\n      EndProperty")]
    [InlineData("Line = 1")]
    public void A_keyword_can_name_a_designer_property(string property)
    {
        var parse = () => new SyntaxChecker().Run(Form(property));

        parse.Should().NotThrow();
    }

    [Theory]
    [InlineData("BeginProperty")]
    [InlineData("EndProperty")]
    public void A_property_delimiter_is_still_refused_as_a_property_line_name(string name)
    {
        var parse = () => new SyntaxChecker().Run(Form(name + " = 1"));

        parse.Should().Throw<VBCompileErrorException>().Which.Line.Should().Be(8);
    }

    [Fact]
    public async Task A_startup_form_with_a_carried_scale_property_runs_form_load()
    {
        var directory = Directory.CreateTempSubdirectory("hexide-designer-keyword-");
        try
        {
            var path = Path.Combine(directory.FullName, "Gauge.vbp");
            File.WriteAllText(path, "Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"Gauge\"\r\n");
            File.WriteAllText(Path.Combine(directory.FullName, "Form1.frm"), Form(ScaleProperty));
            var sink = new Sink();
            var project = (await new ProjectLoader().LoadAsync(path, sink)).Project;
            sink.Errors.Should().ContainSingle().Which.Should().Contain("NoSuchLib.Gauge");
            var form = project.StartupForm!;
            form.Should().NotBeNull();
            form.UnknownChildSubtreeTexts.Should().ContainSingle().Which.Should().Contain(ScaleProperty);
            var window = new VBWindowContext(new MockStdLib(debug));
            var program = new VBProgram(form, window, debugController: null, openForm: null);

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

    private static string Form(string property) => ($"""
        VERSION 5.00
        Begin VB.Form Form1
           Caption = "Form1"
           Begin NoSuchLib.Gauge Gauge1
              _ExtentX = 100
              _ExtentY = 100
              _Version = 65536
              {property}
           End
        End
        Attribute VB_Name = "Form1"
        Private Sub Form_Load()
            Debug.Print "ran"
        End Sub
        """ + "\n").ReplaceLineEndings("\r\n");

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }
}
