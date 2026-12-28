using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 native and p-code, #8110 and docs/vb6-fidelity-oracle/a-number-property-read-by-name-has-its-declared-type.md.
public class NumericPropertyReadTests
{
    public static TheoryData<string, string, string, string> PropertyReads
    {
        get
        {
            TheoryData<string, string, string, string> rows = [];

            void Cases(string expression, string setup = "", string text = "taken",
                string fraction = "else", string product = "error 6")
            {
                rows.Add(expression, setup, "text", text);
                rows.Add(expression, setup, "fraction", fraction);
                rows.Add(expression, setup, "product", product);
            }

            Cases("Form1.Text1.MaxLength");
            Cases("Text1.MaxLength");
            Cases("Me.Text1.MaxLength");
            Cases("Form1!Text1.MaxLength");
            Cases("Form1.BackColor");
            Cases("Me.BackColor");
            Cases("BackColor");
            Cases("tb.MaxLength", "Dim tb As TextBox: Set tb = Form1.Text1");
            Cases("f.BackColor", "Dim f As Form1: Set f = Form1");
            Cases("f.BackColor", "Dim f As Form: Set f = Form1");
            Cases("f.Text1.MaxLength", "Dim f As Form1: Set f = Form1");
            Cases(".MaxLength", "With Form1.Text1");
            Cases(".BackColor", "With Form1");
            Cases("Form1.Arr(1).MaxLength");
            Cases("Form1.Arr(1).Index");
            Cases("Form1.Arr.Count");
            Cases("Form1.Arr.LBound");
            Cases("Form1.Arr.UBound");
            Cases("Form1.List1.ListCount");
            Cases("Form1.List1.ItemData(0)");
            Cases("Form1.Point(1, 1)", "Form1.PSet (1, 1), 9");
            Cases("Screen.MousePointer");
            Cases("App.Major");
            Cases("App.Revision");
            Cases("Err.Number");
            Cases("Form1.Text1.Font.Weight", text: "else");
            Cases("Form1.Text1.FontSize", fraction: "taken", product: "Single");
            Cases("Form1.Text1.Font.Size", fraction: "taken", product: "Currency");
            Cases("Form1.ScaleX(9, 1, 1)", fraction: "taken", product: "Single");
            Cases("Form1.ScaleY(9, 1, 1)", fraction: "taken", product: "Single");
            Cases("Form1.List1.Selected(0)", "Form1.List1.Selected(0) = True", text: "else");
            Cases("Form1.HScroll1");
            Cases("hs", "Dim hs As HScrollBar: Set hs = Form1.HScroll1");

            void Late(string expression, string setup = "", string text = "else") =>
                Cases(expression, setup, text, "taken", "Double");

            Late("o.MaxLength", "Dim o As Object: Set o = Form1.Text1");
            Late("o.MaxLength", "Dim o As Variant: Set o = Form1.Text1");
            Late("o.MaxLength", "Dim o As Control: Set o = Form1.Text1");
            Late("Form1.Controls(\"Text1\").MaxLength");
            Late("CallByName(Form1.Text1, \"MaxLength\", VbGet)");
            Late("Forms(0).BackColor");
            Late("Forms.Count", text: "taken");
            Late("Form1.Controls.Count");
            Late("f.BackColor", "For Each f In Forms");
            Late("f.BackColor", "Dim f As Variant: For Each f In Forms");

            return rows;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(PropertyReads))]
    public void Number_keeps_the_type_of_its_read(string expression, string setup, string check, string expected)
    {
        var end = setup.StartsWith("With ", StringComparison.Ordinal) ? "End With"
            : setup.EndsWith("In Forms", StringComparison.Ordinal) ? "Next" : "";
        var statement = check switch
        {
            "text" => CaseOf(expression, "\"10\""),
            "fraction" => CaseOf(expression, $"{expression} + 0.4"),
            _ => $"Debug.Print TypeName(({expression} + 100) * 30000 * 30000)",
        };
        var inForm = expression is "Text1.MaxLength" or "Me.Text1.MaxLength" or "Me.BackColor" or "BackColor";
        Run($"""
            On Error GoTo Failed
            {setup}
            {statement}
            {end}
            Exit Sub
            Failed:
            Debug.Print "error " & Err.Number
            """, inForm).Should().Equal(expected);
    }

    [AvaloniaTheory]
    [InlineData("HScroll1.Value")]
    [InlineData("Check1.Value")]
    [InlineData("Timer1.Interval")]
    [InlineData("Label1.Alignment")]
    [InlineData("Picture1.ScaleMode")]
    [InlineData("Text1.TabIndex")]
    [InlineData("List1.ListIndex")]
    [InlineData("ScaleMode")]
    public void More_numeric_properties_match_a_text_case(string member) =>
        Run("Form1.ScaleMode = 3\n" + CaseOf("Form1." + member, "\"10\"")).Should().Equal("taken");

    // 15 answers every other row alike, typed or not. As a Variant, 135 would compare with "9" as text.
    [AvaloniaFact]
    public void A_screens_twips_are_typed() => Run("""
        Dim by As Byte
        by = 9
        Select Case Screen.TwipsPerPixelX * by
            Case Is > "9"
                Debug.Print "taken"
            Case Else
                Debug.Print "else"
        End Select
        """).Should().Equal("taken");

    [AvaloniaTheory]
    [InlineData("(Form1.HScroll1.Value + 100) * 30000 * 30000")]
    [InlineData("(Form1.Check1.Value + 100) * 30000 * 30000")]
    [InlineData("(Form1.Timer1.Interval + 100) * 30000 * 30000")]
    [InlineData("(Form1.Label1.Alignment + 100) * 30000 * 30000")]
    [InlineData("(Form1.Picture1.ScaleMode + 100) * 30000 * 30000")]
    [InlineData("(Form1.Text1.TabIndex + 100) * 30000 * 30000")]
    [InlineData("(Form1.List1.ListIndex + 100) * 30000 * 30000")]
    [InlineData("Form1.ScaleMode * 20000")]
    [InlineData("Form1.Text1.MaxLength * 400000000")]
    [InlineData("Form1.cd1.Color * 2")]
    public void More_numeric_properties_overflow(string expression) =>
        Run($"""
            Form1.ScaleMode = 3
            On Error Resume Next
            Debug.Print {expression}
            Debug.Print CStr(Err.Number)
            """, withDialog: expression.Contains(".cd1.", StringComparison.Ordinal)).Should().Equal("6");

    [AvaloniaFact]
    public void Existing_arithmetic_comparison_concatenation_and_ByRef_calls_keep_their_results() =>
        Run("""
            Debug.Print Label1.Left / 2
            Debug.Print Me.ScaleWidth - Text1.Width
            Debug.Print Text1.Width * 2 + 15
            Label1.BackColor = vbRed
            If Label1.BackColor = vbRed Then Debug.Print "red"
            Dim s As String
            s = "n" & Form1.BackColor
            Debug.Print s
            SameType Text1.MaxLength
            WiderType Text1.MaxLength
            Debug.Print Text1.MaxLength
            """, inForm: true).Should().Equal(" 60 ", " 2700 ", " 615 ", "red", "n9", " 9 ", " 9 ", " 9 ");

    private static string CaseOf(string selector, string comparison) => $"""
        Select Case {selector}
            Case Is < {comparison}
                Debug.Print "taken"
            Case Else
                Debug.Print "else"
        End Select
        """;

    private static List<string> Run(string code, bool inForm = false, bool withDialog = false)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, $"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 2000
               ClientWidth = 3000
               BackColor = &H00000009&
               Begin VB.TextBox Text1
                  Width = 300
                  TabIndex = 1
                  MaxLength = 9
                  BeginProperty Font
                     Name = "MS Sans Serif"
                     Size = 8.25
                     Charset = 0
                     Weight = 400
                     Underline = 0
                     Italic = 0
                     Strikethrough = 0
                  EndProperty
               End
               Begin VB.TextBox Arr
                  Index = 1
                  MaxLength = 9
               End
               Begin VB.ListBox List1
                  TabIndex = 2
               End
               Begin VB.HScrollBar HScroll1
                  Value = 9
               End
               Begin VB.CheckBox Check1
                  Value = 2
               End
               Begin VB.Timer Timer1
                  Enabled = 0
                  Interval = 9
               End
               Begin VB.Label Label1
                  Left = 120
                  Alignment = 2
               End
               Begin VB.PictureBox Picture1
                  ScaleMode = 3
               End
               {(withDialog ? "Begin MSComDlg.CommonDialog cd1\nLeft = 0\nEnd" : "")}
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
                Dim i As Integer
                For i = 1 To 9
                    List1.AddItem CStr(i)
                Next
                List1.ItemData(0) = 9
                List1.ListIndex = 8
                {(withDialog ? "cd1.Color = &H80000005" : "")}
                {(inForm ? code : "Probe")}
            End Sub
            """.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode($"""
            Public Sub Probe()
                {(inForm ? "" : code)}
            End Sub

            Public Sub SameType(ByRef n As Long)
                Debug.Print n
                n = 5
            End Sub

            Public Sub WiderType(ByRef n As Double)
                Debug.Print n
                n = 6
            End Sub
            """.ReplaceLineEndings("\r\n"));
        project.AddModule(module);

        var printed = new List<string>();
        var errors = new List<Exception>();
        void OnFaulted(VBWindowContext _, Exception e) => errors.Add(e);
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => errors.Add(e);
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => errors.Add(e);
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        try
        {
            VBLoader.RunForm(form, CancellationToken.None, out var window);
            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            VBWindowContext.CompileError -= OnCompileError;
        }
        errors.Should().BeEmpty();
        return printed;
    }

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }
}
