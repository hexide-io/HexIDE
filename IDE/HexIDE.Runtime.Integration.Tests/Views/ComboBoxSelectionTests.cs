using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A combo box's SelStart, SelLength and SelText (#9028). Every expectation is what vb6.exe's program logged for the same line or the same key, and a
/// Dropdown Combo and a Simple Combo agreed: the oracle's "A combo box's selection".
/// </summary>
public class ComboBoxSelectionTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    internal static string Form(string control, int style, string text, string code) => $"""
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           ClientHeight    =   4500
           ClientWidth     =   6000
           Begin VB.{control} Box1
              Height          =   {(style == 1 ? 1200 : 315)}
              Left            =   120
              TabIndex        =   0
              Text            =   "{text}"
              Top             =   120
              Width           =   2000
              {(control == "ComboBox" ? $"Style = {style}" : "")}
           End
           Begin VB.TextBox Text2
              Height          =   315
              Left            =   120
              TabIndex        =   1
              Top             =   2000
              Width           =   2000
           End
        End
        Attribute VB_Name = "Form1"
        Option Explicit
        {code}
        """;

    // sliced: the debugger's time slice at every statement, where a handler gives the thread back (#766).
    internal static List<string> Run(string source, Action<VBFormRuntime, List<string>>? input = null, bool sliced = false)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        var printed = new List<string>();
        var errors = new List<Exception>();
        void OnFaulted(VBWindowContext _, Exception e) => errors.Add(e);
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => errors.Add(e);
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => errors.Add(e);
        Action<string> print = printed.Add;
        VBDebugConsole.Output += print;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        VBFormRuntime? window = null;
        try
        {
            VBLoader.RunForm(form, CancellationToken.None, out window, sliced ? new DebugController { TimeSliceMs = -1 } : null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            input?.Invoke(window, printed);
        }
        finally
        {
            window?.Close();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= print;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            VBWindowContext.CompileError -= OnCompileError;
        }
        errors.Should().BeEmpty();
        return printed;
    }

    private const string Events = """
        Private said As String, r As Variant, ch As Integer, cl As Integer
        Private Function Q() As String
        Q = Combo1.SelStart & "+" & Combo1.SelLength & " " & Combo1.SelText
        End Function
        Private Sub Combo1_Change()
        ch = ch + 1: said = said & "<" & Combo1.Text & " " & Combo1.SelStart & "+" & Combo1.SelLength & " " & Combo1.ListIndex & ">"
        End Sub
        Private Sub Combo1_Click()
        cl = cl + 1: said = said & "<click " & Combo1.Text & " " & Combo1.SelStart & "+" & Combo1.SelLength & ">"
        End Sub

        """;

    // The line in a program of its own. Fill comes before it, and what it did is printed after it.
    private static string Line(int style, string line, bool focus, string report)
    {
        var fill = "Combo1.AddItem \"abcdef\": Combo1.AddItem \"second\"\n" + (style == 2 ? "Combo1.ListIndex = 0\n" : "");
        var show = focus ? "Me.Show\nDoEvents\nCombo1.SetFocus: Combo1.SelStart = 0: Combo1.SelLength = 0\n" : "";
        // A Dropdown List's own Click can't ask for a selection: that's 380.
        var events = style == 2 ? "Private said As String, r As Variant, ch As Integer, cl As Integer\n" : Events;
        var code = events + "Private Sub Form_Load()\nDim e As Long\n" + fill + show + "said = \"\": ch = 0: cl = 0\nOn Error Resume Next\n" + line
            + "\ne = Err.Number\n" + report + "\nEnd Sub\n";
        return Form("ComboBox", style, "abcdef", code).Replace("Box1", "Combo1");
    }

    private static string Words(string text) => string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    [AvaloniaTheory]
    [InlineData("Combo1.SelLength = 2: Combo1.SelText = \"x\"", "0 r= <xcdef 1+0 -1>")]
    [InlineData("Combo1.SelText = \"\"", "0 r= <abcdef 0+0 -1>")]
    [InlineData("Combo1.SelLength = 2: Combo1.SelText = \"\"", "0 r= <cdef 0+0 -1>")]
    [InlineData("Combo1.SelLength = 2: Combo1.SelText = \"ab\"", "0 r= <abcdef 2+0 -1>")]
    [InlineData("Combo1.ListIndex = 0: said = \"\": Combo1.SelLength = 1: Combo1.SelText = \"z\": r = Combo1.ListIndex", "0 r=-1 <zbcdef 1+0 -1>")]
    [InlineData("Combo1.ListIndex = 0: said = \"\": Combo1.SelLength = 1: Combo1.SelText = \"a\": r = Combo1.ListIndex", "0 r=-1 <abcdef 1+0 -1>")]
    [InlineData("Combo1.SelLength = 6: Combo1.SelText = \"second\": r = Combo1.ListIndex", "0 r=-1 <second 6+0 -1>")]
    [InlineData("Combo1.Text = \"second\": r = Combo1.ListIndex", "0 r=-1 <second 0+0 -1>")]
    [InlineData("Combo1.Text = \"abcdef\": r = Combo1.SelStart", "0 r=0")]
    [InlineData("Combo1.SelStart = 4: Combo1.Text = \"abcdef\": r = Combo1.SelStart", "0 r=4")]
    [InlineData("Combo1.ListIndex = 1: Combo1.SelStart = 3: r = Combo1.ListIndex", "0 r=1 <click second 0+0>")]
    [InlineData("Combo1.SelStart = 3: Combo1.RemoveItem 1: r = Combo1.SelStart", "0 r=3")]
    [InlineData("Combo1.SelStart = 3: Combo1.Clear: r = Combo1.SelStart & Combo1.Text", "0 r=0")]
    public void Without_the_focus(string line, string vb6)
    {
        foreach (var style in new[] { 0, 1 })
            Words(Run(Line(style, line, false, "Debug.Print e & \" r=\" & r & \" \" & said")).Single()).Should().Be(vb6, "of Style {0}", style);
    }

    // The number of the error, how many Change and Click there were, the text, the selection, and what the line read.
    [AvaloniaTheory]
    [InlineData("r = Combo1.SelStart", "0 ch0 cl0 [abcdef] 0+0  r=0")]
    [InlineData("Combo1.SelStart = 2", "0 ch0 cl0 [abcdef] 2+0  r=")]
    [InlineData("Combo1.SelLength = 3", "0 ch0 cl0 [abcdef] 0+3 abc r=")]
    [InlineData("Combo1.SelStart = 1: Combo1.SelLength = 3: r = Combo1.SelText", "0 ch0 cl0 [abcdef] 1+3 bcd r=bcd")]
    [InlineData("Combo1.SelStart = 1: Combo1.SelLength = 2: Combo1.SelText = \"XYZ\"", "0 ch1 cl0 [aXYZdef] 4+0  r=")]
    [InlineData("Combo1.SelText = \"q\"", "0 ch1 cl0 [qabcdef] 1+0  r=")]
    [InlineData("Combo1.SelStart = 99", "0 ch0 cl0 [abcdef] 6+0  r=")]
    [InlineData("Combo1.SelLength = 99", "0 ch0 cl0 [abcdef] 0+6 abcdef r=")]
    [InlineData("Combo1.SelStart = 2: Combo1.SelLength = 99", "0 ch0 cl0 [abcdef] 2+4 cdef r=")]
    [InlineData("Combo1.SelStart = -1", "380 ch0 cl0 [abcdef] 0+0  r=")]
    [InlineData("Combo1.SelLength = -1", "380 ch0 cl0 [abcdef] 0+0  r=")]
    [InlineData("Combo1.SelStart = 2: Combo1.SelLength = 2: Combo1.SelText = \"\"", "0 ch1 cl0 [abef] 2+0  r=")]
    [InlineData("Combo1.SelStart = 1: Combo1.SelLength = 1: Combo1.Text = \"other\"", "0 ch1 cl0 [other] 0+0  r=")]
    [InlineData("Combo1.ListIndex = 1", "0 ch0 cl1 [second] 0+0  r=")]
    [InlineData("Combo1.SelStart = 1: Combo1.SelLength = 1: Combo1.ListIndex = 1", "0 ch0 cl1 [second] 0+0  r=")]
    [InlineData("Combo1.SelStart = 3: Combo1.SelLength = 1: Combo1.SelStart = 1", "0 ch0 cl0 [abcdef] 1+0  r=")]
    [InlineData("Combo1.SelStart = 2: Combo1.AddItem \"new\"", "0 ch0 cl0 [abcdef] 2+0  r=")]
    [InlineData("Combo1.SelStart = 2: Combo1.SelLength = 2: Combo1.Enabled = False: r = Combo1.SelText: Combo1.Enabled = True", "0 ch0 cl0 [abcdef] 2+2 cd r=cd")]
    [InlineData("Combo1.SelStart = 0: Combo1.SelLength = Len(Combo1.Text): r = Combo1.SelText", "0 ch0 cl0 [abcdef] 0+6 abcdef r=abcdef")]
    [InlineData("Combo1.SelStart = 1.5", "0 ch0 cl0 [abcdef] 2+0  r=")]
    [InlineData("Combo1.SelStart = 2.5: r = TypeName(Combo1.SelStart) & TypeName(Combo1.SelLength) & TypeName(Combo1.SelText)", "0 ch0 cl0 [abcdef] 2+0  r=LongLongString")]
    [InlineData("Combo1.SelStart = \"x\"", "13 ch0 cl0 [abcdef] 0+0  r=")]
    [InlineData("Combo1.SelStart = 40000", "0 ch0 cl0 [abcdef] 6+0  r=")]
    [InlineData("Combo1.Text = \"\": Combo1.SelText = \"new\"", "0 ch2 cl0 [new] 3+0  r=")]
    [InlineData("Combo1.SelStart = 1: Combo1.SelLength = 2: Combo1.SelText = Null", "94 ch0 cl0 [abcdef] 1+2 bc r=")]
    [InlineData("Combo1.SelStart = 1: Combo1.SelLength = 2: Combo1.SelText = 5", "0 ch1 cl0 [a5def] 2+0  r=")]
    public void What_a_line_leaves(string line, string vb6)
    {
        foreach (var style in new[] { 0, 1 })
            Run(Line(style, line, false, "Debug.Print e & \" ch\" & ch & \" cl\" & cl & \" [\" & Combo1.Text & \"] \" & Q & \" r=\" & r")).Single()
                .TrimEnd().Should().Be(vb6, "of Style {0}", style);
    }

    [AvaloniaTheory]
    [InlineData("Combo1.SelStart = 70000: r = Q", "380 r=0+0")]
    [InlineData("Combo1.SelStart = 65535: r = Q", "0 r=6+0")]
    [InlineData("Combo1.SelLength = 70000: r = Q", "380 r=0+0")]
    [InlineData("Combo1.SelStart = Null", "94 r=")]
    [InlineData("Combo1.SelLength = Null", "94 r=")]
    [InlineData("Combo1.SelStart = Empty: r = Q", "0 r=0+0")]
    [InlineData("Combo1.SelStart = 1: Combo1.SelLength = 2: r = VarType(Combo1.SelText) & TypeName(Combo1.SelStart)", "0 r=8Long")]
    [InlineData("r = Q & \" \" & Screen.ActiveControl.Name", "0 r=0+0 Combo1")]
    [InlineData("Combo1.Text = \"other\": r = Q", "0 r=0+0 <other 0+0 -1>")]
    [InlineData("Combo1.ListIndex = 1: r = Q", "0 r=0+6 second <click second 0+6>")]
    [InlineData("Combo1.ListIndex = 1: DoEvents: r = Q", "0 r=0+6 second <click second 0+6>")]
    [InlineData("Combo1.ListIndex = -1: r = Q & Combo1.Text", "0 r=0+0 abcdef")]
    [InlineData("Combo1.SelStart = 2: Combo1.SelLength = 2: r = Q", "0 r=2+2 cd")]
    [InlineData("Combo1.SelStart = 2: Combo1.SelLength = 2: Combo1.SelText = \"XYZ\": r = Q", "0 r=5+0 <abXYZef 5+0 -1>")]
    [InlineData("Combo1.SelStart = 2: Combo1.SelLength = 2: Text2.SetFocus: r = Q", "0 r=0+0")]
    [InlineData("Combo1.SelStart = 2: Combo1.SelLength = 2: Text2.SetFocus: Combo1.SetFocus: r = Q", "0 r=0+6 abcdef")]
    [InlineData("Combo1.SelStart = 2: Combo1.SelLength = 2: Combo1.SetFocus: r = Q", "0 r=0+6 abcdef")]
    [InlineData("Combo1.SelStart = 2: Combo1.AddItem \"new\": r = Q", "0 r=2+0")]
    [InlineData("Combo1.SelStart = 3: Combo1.RemoveItem 1: r = Q", "0 r=3+0")]
    [InlineData("Combo1.SelStart = 3: Combo1.Clear: r = Q & \"[\" & Combo1.Text & \"]\"", "0 r=0+0 []")]
    [InlineData("Combo1.ListIndex = 0: Combo1.SelStart = 2: Combo1.RemoveItem 0: r = Q & \"[\" & Combo1.Text & \"]\"", "0 r=0+0 [] <click abcdef 0+6>")]
    [InlineData("Text2.SetFocus: Combo1.Text = \"other\": r = Q", "0 r=0+0 <other 0+0 -1>")]
    [InlineData("Text2.SetFocus: Combo1.ListIndex = 1: r = Q", "0 r=0+0 <click second 0+0>")]
    [InlineData("Text2.SetFocus: Combo1.ListIndex = 1: Combo1.SetFocus: r = Q", "0 r=0+6 second <click second 0+0>")]
    [InlineData("Text2.SetFocus: Combo1.SelStart = 1: Combo1.SelLength = 2: Combo1.SelText = \"Q\": r = Q & \" \" & Combo1.Text", "0 r=2+0 aQdef <aQdef 2+0 -1>")]
    [InlineData("Combo1.Text = \"ab\": Combo1.Text = \"abcdef\": Combo1.SelStart = 2: Combo1.SelLength = 4: r = Q", "0 r=2+4 cdef <ab 0+0 -1><abcdef 0+0 -1>")]
    [InlineData("Combo1.Visible = False: Combo1.Visible = True: r = Q", "0 r=0+0")]
    [InlineData("Combo1.SelStart = 2: Combo1.SelLength = 2: Combo1.Enabled = False: Combo1.Enabled = True: r = Q", "0 r=0+0")]
    public void With_the_focus(string line, string vb6)
    {
        foreach (var style in new[] { 0, 1 })
            Words(Run(Line(style, line, true, "Debug.Print e & \" r=\" & r & \" \" & said")).Single()).Should().Be(vb6, "of Style {0}", style);
    }

    [AvaloniaTheory]
    [InlineData("r = Combo1.SelStart", "380 r=")]
    [InlineData("r = Combo1.SelLength", "380 r=")]
    [InlineData("r = Combo1.SelText", "380 r=")]
    [InlineData("Combo1.SelStart = 1", "380 r=")]
    [InlineData("Combo1.SelLength = 1", "380 r=")]
    [InlineData("Combo1.SelText = \"x\"", "380 r=")]
    [InlineData("r = Combo1.Text", "0 r=abcdef")]
    [InlineData("Combo1.SelStart = -1", "380 r=")]
    [InlineData("Combo1.SelStart = \"x\"", "13 r=")]
    [InlineData("Combo1.SelLength = -1", "380 r=")]
    public void A_Dropdown_List_has_no_text_to_select_in(string line, string vb6) =>
        Words(Run(Line(2, line, false, "Debug.Print e & \" r=\" & r")).Single()).Should().Be(vb6);
}
