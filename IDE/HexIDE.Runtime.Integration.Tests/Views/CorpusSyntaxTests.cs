using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 native and p-code measurements, 2026-12-16: https://github.com/hexide-io/HexIDE/pull/7224
public class CorpusSyntaxTests
{
    [AvaloniaFact]
    public async Task Binary_file_statements_read_the_file_number_from_a_placed_TextBox()
    {
        var file = Path.GetTempFileName();
        var library = new UserControlKeyTests.Library();
        try
        {
            await Run($$"""
                Dim b As Byte
                t.MaxLength = FreeFile
                On Error Resume Next
                Open "{{file}}" For Binary As #t.MaxLength
                Debug.Print Err.Number
                b = 42
                Put #t.MaxLength, 1, b
                Debug.Print Err.Number
                b = 0
                Get #t.MaxLength, 1, b
                Debug.Print Err.Number
                Debug.Print b
                Close #t.MaxLength
                Debug.Print Err.Number
                Put #t.MaxLength, 1, b
                Debug.Print Err.Number
                """, library);

            var noError = new Vb6Value(0L);
            library.Printed.Should().Equal(noError, noError, noError, new Vb6Value((byte)42), noError, new Vb6Value(52L));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [AvaloniaFact]
    public async Task For_rejects_a_placed_TextBox_property_before_evaluating_its_bounds()
    {
        var library = new UserControlKeyTests.Library();
        var run = () => Run("""
            On Error Resume Next
            For t.MaxLength = Bound() To 3
            Next
            """, library);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).Which.Message
            .Should().Be("Compile error:\n\nVariable required - can't assign to this expression");
        library.Printed.Should().BeEmpty();
    }

    private static async Task Run(string statements, UserControlKeyTests.Library library)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var deserializer = new FormDeserializer();
        project.AddForm(deserializer.Deserialize(project, """
            VERSION 5.00
            Begin VB.Form Form1
                ClientWidth = 6000
                ClientHeight = 4000
                Begin VB.TextBox Text1
                    Height = 315
                    Left = 120
                    Top = 120
                    Width = 1200
                End
            End
            Attribute VB_Name = "Form1"
            """ + "\n", new UserControlKeyTests.Sink())!);

        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode($$"""
            Option Explicit

            Private Function Bound() As Integer
                Debug.Print "header"
                Bound = 1
            End Function

            Sub Main()
                Dim t As TextBox
                Load Form1
                Set t = Form1.Text1
                {{statements}}
                Unload Form1
            End Sub
            """);
        project.AddModule(module);

        var program = new VBProgram(project, new VBWindowContext(library), null, VBLoader.OpenWindow);
        await VBLoader.RunSubMain(program, CancellationToken.None);
    }
}
