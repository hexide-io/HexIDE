using System.Linq;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>Load and Unload of a control array's element named through its form, measured on vb6.exe SP6, native and p-code
/// (#7852; docs/vb6-fidelity-oracle/control-arrays.md).</summary>
public class QualifiedControlArrayLoadTests
{
    private const string Array = "Begin VB.CommandButton Cmd\nIndex = 0\nLeft = 100\nTop = 100\nWidth = 900\nHeight = 300\nEnd\n"
        + "Begin VB.TextBox Only\nLeft = 100\nTop = 600\nWidth = 900\nHeight = 300\nEnd";

    private const string Form1Code = """
        Public Sub LoadOwn()
            Load Cmd(1)
        End Sub
        Public Sub LoadMine()
            Load Me.Cmd(1)
        End Sub
        Public Sub LoadOther()
            Load Form2.Cmd(1)
        End Sub
        Public Sub LoadOtherInWith()
            With Form2
                Load .Cmd(1)
            End With
        End Sub
        Public Sub LoadOtherUnderALocal()
            Dim Cmd As Long
            Load Form2.Cmd(1)
        End Sub
        Public Sub UnloadOther()
            Load Cmd(1)
            Load Form2.Cmd(1)
            Unload Form2.Cmd(1)
        End Sub
        Public Sub UnloadOthersMissing()
            Load Cmd(1)
            Unload Form2.Cmd(1)
        End Sub
        Public Sub SetOther()
            Form2.Cmd(0).Caption = "set"
            Form2.Cmd(0).Move 200, 300
            Debug.Print Cmd(0).Caption & "|" & Cmd(0).Left & "|" & Form2.Cmd(0).Caption & "|" & Form2.Cmd(0).Left
        End Sub
        """;

    private static string[] Run(string statement, params System.Type[] errors)
    {
        var run = MDIChildRuntimeTests.Run($"""
            Form1.Show
            Load Form2
            DoEvents
            Debug.Print "--"
            On Error Resume Next
            {statement}
            Debug.Print "Err " & Err.Number & ", Form1 " & Form1.Cmd.Count & ", Form2 " & Form2.Cmd.Count
            """, designerLines: Array, form2Blocks: Array, ordinaryForm: true, form1Events: Form1Code);
        run.Errors.Select(error => error.GetType()).Should().Equal(errors);
        // Form2's own events come between when the statement unloads it and loads it again.
        return [.. run.Log.SkipWhile(line => line != "--").Skip(1).Where(line => !line.StartsWith("Form2 ", System.StringComparison.Ordinal))];
    }

    [AvaloniaTheory]
    // From a standard module, which has no array of its own.
    [InlineData("Load Form1.Cmd(1)", "Err 0, Form1 2, Form2 1")]
    [InlineData("Dim f As Form1: Set f = Form1: Load f.Cmd(1)", "Err 0, Form1 2, Form2 1")]
    [InlineData("Dim f As Object: Set f = Form2: Load f.Cmd(1)", "Err 0, Form1 1, Form2 2")]
    [InlineData("With Form2: Load .Cmd(1): End With", "Err 0, Form1 1, Form2 2")]
    [InlineData("Load Forms(1).Cmd(1)", "Err 0, Form1 1, Form2 2")]
    [InlineData("Load Form1.Cmd(1): Load Form1.Cmd(1)", "Err 360, Form1 2, Form2 1")]
    [InlineData("Unload Form1.Cmd(1)", "Err 340, Form1 1, Form2 1")]
    [InlineData("Unload Form1.Cmd(0)", "Err 362, Form1 1, Form2 1")]
    [InlineData("Load Form1.Cmd(1): Unload Form1.Cmd(1)", "Err 0, Form1 1, Form2 1")]
    [InlineData("Dim f As Form: Set f = Form2: Load f.Cmd(1)", "Err 0, Form1 1, Form2 2")]
    [InlineData("Unload Form2: Load Form2.Cmd(1)", "Err 0, Form1 1, Form2 2")]
    [InlineData("Dim o As Object: Set o = Form2: Load o.Missing(1)", "Err 438, Form1 1, Form2 1")]
    // From Form1's own code, with an array of the same name on both forms.
    [InlineData("Form1.LoadOwn", "Err 0, Form1 2, Form2 1")]
    [InlineData("Form1.LoadMine", "Err 0, Form1 2, Form2 1")]
    [InlineData("Form1.LoadOther", "Err 0, Form1 1, Form2 2")]
    [InlineData("Form1.LoadOtherInWith", "Err 0, Form1 1, Form2 2")]
    [InlineData("Form1.LoadOtherUnderALocal", "Err 0, Form1 1, Form2 2")]
    [InlineData("Form1.UnloadOther", "Err 0, Form1 2, Form2 1")]
    [InlineData("Form1.UnloadOthersMissing", "Err 340, Form1 2, Form2 1")]
    public void An_element_is_loaded_into_and_unloaded_from_the_form_named(string statement, string expected) =>
        Run(statement).Should().Equal(expected);

    [AvaloniaFact]
    public void An_elements_members_are_the_named_forms() =>
        Run("Form1.SetOther").Should().Equal("|100|set|200", "Err 0, Form1 1, Form2 1");

    [AvaloniaTheory]
    [InlineData("Load Form2.Only(1)")]
    [InlineData("Unload Form2.Only(1)")]
    public void A_TextBox_that_is_not_an_array_is_the_compile_error_reading_it_with_an_index_is(string statement) =>
        Run(statement, typeof(VBCompileErrorException)).Should().BeEmpty();
}
