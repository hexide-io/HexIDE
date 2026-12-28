using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A form's Controls collection (#1060): <c>For Each c In Controls</c>, <c>Controls.Count</c>, and <c>Controls(i)</c> and
/// <c>Controls("Name")</c>. Every expectation was measured on vb6.exe, native and p-code agreeing: the oracle's "A form's
/// Controls collection".
/// </summary>
/// <remarks>
/// The form below is the probe's: its blocks are a Timer, a CommandButton, element 0 of a TextBox array, a Frame holding a
/// CheckBox, element 1 of the array, a Label, a Line, then a menu holding a submenu. Run from <see cref="VBLoader.RunForm"/>,
/// as F5 runs it.
/// </remarks>
public class FormControlsTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string Designer = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           ClientHeight    =   3015
           ClientWidth     =   4560
           Begin VB.Timer Timer1
              Left            =   4080
              Top             =   2520
           End
           Begin VB.CommandButton Command1
              Caption         =   "Command1"
              Height          =   495
              Left            =   120
              TabIndex        =   0
              Top             =   120
              Width           =   1215
           End
           Begin VB.TextBox Text1
              Height          =   285
              Index           =   0
              Left            =   1440
              TabIndex        =   1
              Text            =   "Text1"
              Top             =   120
              Width           =   1215
           End
           Begin VB.Frame Frame1
              Caption         =   "Frame1"
              Height          =   975
              Left            =   120
              TabIndex        =   2
              Top             =   720
              Width           =   2055
              Begin VB.CheckBox Check1
                 Caption         =   "Check1"
                 Height          =   255
                 Left            =   120
                 TabIndex        =   3
                 Top             =   360
                 Width           =   1215
              End
           End
           Begin VB.TextBox Text1
              Height          =   285
              Index           =   1
              Left            =   1440
              TabIndex        =   4
              Text            =   "Text1"
              Top             =   480
              Width           =   1215
           End
           Begin VB.Label Label1
              Caption         =   "Label1"
              Height          =   255
              Left            =   2400
              TabIndex        =   5
              Top             =   840
              Width           =   1215
           End
           Begin VB.Line Line1
              X1              =   120
              X2              =   2400
              Y1              =   2040
              Y2              =   2040
           End
           Begin VB.Menu mnuFile
              Caption         =   "File"
              Begin VB.Menu mnuOpen
                 Caption         =   "Open"
              End
           End
        End
        Attribute VB_Name = "Form1"

        """;

    // The second probe's, where a CommonDialog, a control HexIDE keeps as the text it was read as, sits between two others.
    private const string WithDialog = """
        VERSION 5.00
        Object = "{F9043C88-F6F2-101A-A3C9-08002B2F49FB}#1.2#0"; "comdlg32.ocx"
        Begin VB.Form Form1
           Caption         =   "Form1"
           Begin VB.CommandButton Command1
              Caption         =   "Command1"
              Height          =   495
              Left            =   120
              TabIndex        =   0
              Top             =   120
              Width           =   1215
           End
           Begin MSComDlg.CommonDialog CommonDialog1
              Left            =   3960
              Top             =   1680
              _ExtentX        =   847
              _ExtentY        =   847
              _Version        =   393216
           End
           Begin VB.TextBox Text1
              Height          =   285
              Left            =   1440
              TabIndex        =   1
              Text            =   "Text1"
              Top             =   120
              Width           =   1215
           End
        End
        Attribute VB_Name = "Form1"

        """;

    private const string Form2 = """
        VERSION 5.00
        Begin VB.Form Form2
           Caption         =   "Form2"
           Begin VB.TextBox Text1
              Height          =   495
              Left            =   120
              TabIndex        =   0
              Top             =   120
              Width           =   1215
           End
           Begin VB.Label Label1
              Caption         =   "label"
              Height          =   255
              Left            =   1440
              TabIndex        =   1
              Top             =   120
              Width           =   1215
           End
        End
        Attribute VB_Name = "Form2"
        Private Sub Form_Load()
            Debug.Print "f2 load"
        End Sub

        """;

    /// <summary>Run a program whose startup form is <paramref name="designer"/> with <paramref name="load"/> as its Form_Load.</summary>
    private static (List<string> Printed, List<Exception> Errors) Run(string load, string designer = Designer, string? moduleCode = null)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var code = "Option Explicit\r\nPrivate Sub Form_Load()\r\n" + load + "\r\nEnd Sub\r\n";
        var form1 = new FormDeserializer().Deserialize(project, (designer + code).ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form1);
        project.AddForm(new FormDeserializer().Deserialize(project, Form2.ReplaceLineEndings("\r\n"), new NullSink())!);
        if (moduleCode is not null)
        {
            var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
            module.UpdateCode(moduleCode.ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }

        var printed = new List<string>();
        var errors = new List<Exception>();
        Action<string> print = printed.Add;
        void OnFaulted(VBWindowContext _, Exception e) => errors.Add(e);
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => errors.Add(e);
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => errors.Add(e);
        VBDebugConsole.Output += print;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunForm(form1, cancel.Token, out _);
            Pump();
        }
        finally
        {
            cancel.Cancel();
            Pump();
            VBDebugConsole.Output -= print;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            VBWindowContext.CompileError -= OnCompileError;
        }
        return (printed, errors);
    }

    [AvaloniaFact]
    public void Timer_Parent_returns_the_owning_form_by_both_routes()
    {
        Printed("Dim o As Object\nSet o = Timer1\nDebug.Print Timer1.Parent.Name\nDebug.Print o.Parent.Name\n"
                + "Set o = Timer2(0)\nDebug.Print Timer2(0).Parent.Name\nDebug.Print o.Parent.Name",
                Designer.Replace("Begin VB.Timer Timer1", "Begin VB.Timer Timer2\nIndex = 0\nEnd\nBegin VB.Timer Timer1"))
            .Should().Equal("Form1", "Form1", "Form1", "Form1");
    }

    private static void Pump()
    {
        for (var i = 0; i < 20; i++)
            Dispatcher.UIThread.RunJobs();
    }

    private static List<string> Printed(string load, string designer = Designer, string? moduleCode = null)
    {
        var (printed, errors) = Run(load, designer, moduleCode);
        errors.Should().BeEmpty();
        return printed;
    }

    private const string SingleTextBox = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption = "Form1"
           Begin VB.TextBox Text1
              Text = "Text1"
           End
        End
        Attribute VB_Name = "Form1"

        """;

    // #4906 round 3: measured with VB6 SP6, native and p-code, on 2026-12-14.
    [AvaloniaTheory]
    [InlineData("Form1", "Object", "x = o(1)", "9")]
    [InlineData("Form1", "Object", "o(1) = 5", "9")]
    [InlineData("Form1", "Variant", "x = o(1)", "9")]
    [InlineData("Form1", "Variant", "o(1) = 5", "9")]
    [InlineData("Form1.Text1", "Object", "x = o(1)", "344")]
    [InlineData("Form1.Text1", "Object", "o(1) = 5", "344")]
    [InlineData("Form1.Text1", "Variant", "x = o(1)", "344")]
    [InlineData("Form1.Text1", "Variant", "o(1) = 5", "344")]
    public void Arguments_on_a_late_bound_form_or_control(string source, string binding, string statement, string error)
    {
        Printed($"""
            Dim x As Variant, o As {binding}
            Set o = {source}
            On Error Resume Next
            {statement}
            Debug.Print CStr(Err.Number)
            """, SingleTextBox).Should().Equal(error);
    }

    [AvaloniaTheory]
    [InlineData("x = Form1.Text1(1)", "Wrong number of arguments or invalid property assignment")]
    [InlineData("Form1.Text1(1) = 5", "Can't assign to read-only property")]
    public void Arguments_on_an_early_bound_TextBox_give_a_compile_error(string statement, string message)
    {
        var (_, errors) = Run($"Dim x As Variant\n{statement}", SingleTextBox);
        errors.Should().ContainSingle().Which.Should().BeOfType<VBCompileErrorException>()
            .Which.Message.ReplaceLineEndings().Should().Be($"Compile error:\n\n{message}".ReplaceLineEndings());
    }

    [AvaloniaTheory]
    [InlineData("x = o(0)")]
    [InlineData("o(0) = 5")]
    public void An_existing_control_index_on_the_form_remains_unmeasured(string statement)
    {
        var (_, errors) = Run($"Dim x As Variant, o As Object\nSet o = Form1\n{statement}", SingleTextBox);
        errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().Contain("#4906");
    }

    // Names every control the loop reaches, an array element with its index.
    private const string NameOf = """
            n = -1
            If TypeOf c Is TextBox Then n = c.Index
            s = s & c.Name & IIf(n = -1, "", "(" & n & ")") & " "
        """;

    private const string Declare = "Dim c As Object, s As String, n As Integer\r\n";

    private static string Loop(string body = "") => "\r\ns = \"\"\r\nFor Each c In Controls\r\n" + NameOf + "\r\n" + body + "\r\nNext\r\n";

    // #913, oracle PR #5217: the collection is a late-bound route to the same read-only Style.
    [AvaloniaFact]
    public void CommandButton_Style_through_Me_Controls_is_382_and_unchanged()
    {
        Printed("""
            On Error Resume Next
            Me.Controls("Command1").Style = 1
            Debug.Print CStr(Err.Number)
            Debug.Print Err.Description
            Debug.Print CStr(Me.Controls("Command1").Style)
            """).Should().Equal("382", "'Style' property cannot be set at run time", "0");
    }

    // ── what it holds, and in what order ─────────────────────────────────────────────────────────────────

    // The two hand-written forms from #8004, measured in VB6 SP6 native and p-code.
    private const string MixedControls = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientWidth = 6000
           ClientHeight = 4500
           Begin VB.Timer Tm1
           End
           Begin VB.CommandButton A
           End
           Begin VB.Label L
              Index = 0
           End
           Begin VB.Shape Sh1
           End
           Begin VB.TextBox T
              Index = 0
           End
           Begin VB.Line Ln1
           End
           Begin VB.Image I
              Index = 0
           End
           Begin VB.Frame F
              Begin VB.Label LF
              End
              Begin VB.OptionButton O
                 Index = 0
              End
              Begin VB.Image IF1
              End
              Begin VB.Timer TmF
              End
              Begin VB.Shape ShF
              End
              Begin VB.CheckBox CF
              End
           End
           Begin VB.PictureBox P
              Begin VB.Label LP
              End
              Begin VB.TextBox TP
              End
              Begin VB.Line LnP
              End
           End
           Begin VB.ListBox K
           End
           Begin VB.Label L
              Index = 1
           End
           Begin VB.HScrollBar H
           End
           Begin VB.TextBox T
              Index = 1
           End
           Begin VB.Label Lx
           End
           Begin VB.Timer Tm9
              Index = 0
           End
           Begin VB.CommandButton C
           End
           Begin VB.Menu mFile
              Caption = "File"
              Begin VB.Menu mOpen
                 Caption = "Open"
              End
              Begin VB.Menu mArr
                 Caption = "Recent"
                 Index = 0
              End
           End
           Begin VB.Menu mHelp
              Caption = "Help"
           End
        End
        Attribute VB_Name = "Form1"

        """;

    private const string NonSequentialArrays = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientWidth = 6000
           ClientHeight = 4500
           Begin VB.Label X1
           End
           Begin VB.TextBox X2
           End
           Begin VB.Label X3
              Index = 5
           End
           Begin VB.TextBox X4
           End
           Begin VB.Label X3
              Index = 2
           End
           Begin VB.Image X5
           End
           Begin VB.TextBox X6
              Index = 7
           End
           Begin VB.Line X7
           End
           Begin VB.TextBox X6
              Index = 1
           End
           Begin VB.OLE X9
           End
           Begin VB.DriveListBox X10
              Height = 315
              Width = 1455
           End
        End
        Attribute VB_Name = "Form1"

        """;

    private const string LoadMixedControls = "Load T(2): Load L(2): Load I(1): Load O(1): Load Tm9(1): Load mArr(1)";

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Mixed_controls_keep_the_measured_order_through_run_time_changes(bool byPosition)
    {
        var printed = Printed($"""
            Dim ctl As Object, added As Object, position As Integer, names As String
            GoSub ReadControls
            {LoadMixedControls}
            GoSub ReadControls
            Unload T(2): Load T(3): Load L(3)
            GoSub ReadControls
            Set added = Controls.Add("VB.Label", "D1")
            Set added = Controls.Add("VB.TextBox", "D2")
            Set added = Controls.Add("VB.Label", "D3", P)
            GoSub ReadControls
            A.ZOrder 0: C.ZOrder 1: L(0).ZOrder 0: Lx.ZOrder 1
            GoSub ReadControls
            Exit Sub
            {ReadControls(byPosition)}
            """, MixedControls);

        const string initial = "Tm1 A T(0) F O(0) TmF CF LF IF1 ShF P TP LP LnP K H T(1) Tm9(0) C L(0) Sh1 Ln1 I(0) L(1) Lx mFile mOpen mArr(0) mHelp";
        const string reloaded = initial + " L(2) I(1) O(1) Tm9(1) mArr(1) T(3) L(3)";
        const string added = reloaded + " D1 D2 D3";
        printed.Should().Equal(initial, initial + " T(2) L(2) I(1) O(1) Tm9(1) mArr(1)", reloaded, added, added);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Array_elements_keep_their_block_order_in_each_group(bool byPosition)
    {
        Printed($"""
            Dim ctl As Object, position As Integer, names As String
            GoSub ReadControls
            Exit Sub
            {ReadControls(byPosition)}
            """, NonSequentialArrays).Should().Equal("X2 X4 X6(7) X6(1) X10 X1 X3(5) X3(2) X5 X7 X9");
    }

    private static string ReadControls(bool byPosition)
    {
        var loop = byPosition
            ? "For position = 0 To Me.Controls.Count - 1\nSet ctl = Me.Controls(position)"
            : "For Each ctl In Me.Controls";
        return $"""
        ReadControls:
            names = ""
            {loop}
                names = names & " " & ctl.Name
                Select Case ctl.Name
                    Case "T", "L", "I", "O", "Tm9", "mArr", "X3", "X6"
                        names = names & "(" & ctl.Index & ")"
                End Select
            Next
            Debug.Print Trim$(names)
            Return
        """;
    }

    [AvaloniaFact]
    public void For_Each_reaches_every_control_in_the_order_the_file_holds_them_menus_and_each_array_element_included()
    {
        var printed = Printed("""
            Dim c As Object
            For Each c In Controls
                Debug.Print c.Name & " " & TypeName(c)
            Next
            Debug.Print Controls.Count & " " & Me.Controls.Count & " " & TypeName(Controls)
            """);

        printed.Should().Equal(
            "Timer1 Timer", "Command1 CommandButton", "Text1 TextBox", "Frame1 Frame", "Check1 CheckBox", "Text1 TextBox",
            "Label1 Label", "Line1 Line", "mnuFile Menu", "mnuOpen Menu", "10 10 Object");
    }

    [AvaloniaFact]
    public void A_control_HexIDE_carries_as_text_is_reached_where_the_file_holds_it()
    {
        var printed = Printed("""
            Dim c As Object
            For Each c In Controls
                Debug.Print c.Name & " " & TypeName(c)
            Next
            """, WithDialog);

        printed.Should().Equal("Command1 CommandButton", "CommonDialog1 CommonDialog", "Text1 TextBox");
    }

    [AvaloniaFact]
    public void The_idiom_a_loop_over_every_TextBox_reaches_each_array_element()
    {
        var printed = Printed("""
            Dim c As Control
            For Each c In Me.Controls
                If TypeOf c Is TextBox Then c.Text = "cleared"
            Next
            Debug.Print Text1(0).Text & " " & Text1(1).Text
            """);

        printed.Should().Equal("cleared cleared");
    }

    [AvaloniaFact]
    public void ControlsEnumeration_ReadsDisabledContainers()
    {
        var printed = Printed("""
            Frame1.Enabled = False
            Dim c As Control
            For Each c In Me.Controls
                If c.Name = "Check1" Then Debug.Print c.Enabled
            Next
            """);

        printed.Should().Equal("False");
    }

    // #6404: vb6.exe 6.00.9782 counts both TextBoxes when Me is passed as Object.
    [AvaloniaFact]
    public void For_Each_over_a_form_passed_as_Object_counts_its_controls()
    {
        const string designer = """
            VERSION 5.00
            Begin VB.Form Form1
               Begin VB.TextBox Text1
                  TabIndex        =   0
               End
               Begin VB.TextBox Text2
                  TabIndex        =   1
               End
            End
            Attribute VB_Name = "Form1"

            """;
        Printed("""
            Debug.Print CStr(CountControls(Me))
            Debug.Print CStr(Controls.Count)
            """, designer, """
            Public Function CountControls(ByVal target As Object) As Long
                Dim item As Object
                For Each item In target
                    CountControls = CountControls + 1
                Next
            End Function
            """).Should().Equal("2", "2");
    }

    private const string WalkDesigner = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.Frame Frame1
              TabIndex = 0
              Begin VB.CheckBox Check1
                 TabIndex = 1
              End
           End
           Begin VB.TextBox Text1
              TabIndex = 2
           End
        End
        Attribute VB_Name = "Form1"

        """;

    private const string WalkObjects = """
           Begin VB.Timer Timer1
              Left = 120
           End
           Begin MSComctlLib.Toolbar Toolbar1
              Height = 660
              Width = 1200
              TabIndex = 3
           End
        """;

    private static List<string> WalkObject(string target, string moduleCode) =>
        Printed($"Dim font As New StdFont\nWalk {target}",
            WalkDesigner.Replace("Begin VB.Form Form1", "Begin VB.Form Form1\n" + WalkObjects), moduleCode);

    // #7006, VB6 SP6 native and p-code: through an Object parameter, 438 in the only pass and 92 after Next.
    [AvaloniaTheory]
    [InlineData("Text1")]
    [InlineData("Frame1")]
    [InlineData("Timer1")]
    [InlineData("Toolbar1")]
    [InlineData("Screen")]
    [InlineData("App")]
    [InlineData("font")]
    public void For_Each_over_an_object_without_an_enumerator_resumes_into_the_body(string target)
    {
        WalkObject(target, """
            Public Sub Walk(ByVal target As Object)
                Dim item As Object
                On Error Resume Next
                For Each item In target
                    Debug.Print Err.Number & " " & Err.Description & " " & CStr(item Is Nothing)
                Next
                Debug.Print CStr(Err.Number)
            End Sub
            """).Should().Equal("438 Object doesn't support this property or method True", "92");
    }

    // #7006: On Error GoTo traps 438 before the body runs.
    [AvaloniaTheory]
    [InlineData("Text1")]
    [InlineData("Frame1")]
    [InlineData("Timer1")]
    [InlineData("Toolbar1")]
    [InlineData("Screen")]
    [InlineData("App")]
    [InlineData("font")]
    public void For_Each_over_an_object_without_an_enumerator_transfers_to_the_handler(string target)
    {
        WalkObject(target, """
            Public Sub Walk(ByVal target As Object)
                Dim item As Object
                On Error GoTo handler
                For Each item In target
                    Debug.Print "body"
                Next
                Exit Sub
            handler:
                Debug.Print Err.Number & " " & Err.Description
            End Sub
            """).Should().Equal("438 Object doesn't support this property or method");
    }

    [AvaloniaFact]
    public void For_Each_over_a_single_control_raises_438_without_a_handler()
    {
        // #7006: untrapped For Each over a TextBox.
        var (printed, errors) = Run("Walk Text1", WalkDesigner, """
            Public Sub Walk(ByVal target As Object)
                Dim item As Object
                For Each item In target
                    Debug.Print "body"
                Next
            End Sub
            """);

        printed.Should().BeEmpty();
        var error = errors.Should().ContainSingle().Which.Should().BeOfType<VBRunTimeException>().Which;
        error.Error.ErrNo.Should().Be(438);
        error.Error.Description.Should().Be("Object doesn't support this property or method");
    }

    [AvaloniaFact]
    public void For_Each_over_a_TextBox_passed_as_Variant_sees_an_Empty_item()
    {
        // #7006: VB6 SP6, the Variant parameter and loop variable row.
        Printed("Walk Text1", WalkDesigner, """
            Public Sub Walk(ByVal target As Variant)
                Dim item As Variant
                On Error Resume Next
                For Each item In target
                    Debug.Print Err.Number & " " & VarType(item)
                Next
                Debug.Print CStr(Err.Number)
            End Sub
            """).Should().Equal("438 0", "92");
    }

    // #7006's one-line measurements: p-code and the IDE skip Next after the 438.
    [AvaloniaTheory]
    [InlineData("For Each item In target: Next", false)]
    [InlineData("For Each item In target: Next: Debug.Print \"after\"", true)]
    public void An_empty_one_line_For_Each_over_a_TextBox_keeps_438(string loop, bool printsAfter)
    {
        var printed = Printed("Walk Text1", WalkDesigner, $"""
            Public Sub Walk(ByVal target As Object)
                Dim item As Object
                On Error Resume Next
                {loop}
                Debug.Print Err.Number & " " & TypeName(item)
            End Sub
            """);
        printed.Should().Equal(printsAfter ? ["after", "438 Nothing"] : new[] { "438 Nothing" });
    }

    // #7006, p-code rows X1, X2 and E11. As in the probe, the body clears Err after logging it, so the 92 after Exit For
    // and the 92 after Next are each that statement's own, and Err is 0 at the label because the body cleared it.
    [AvaloniaTheory]
    [InlineData("Exit For", "after statement 92", "after Next 92")]
    [InlineData("GoTo done", "done 0", null)]
    [InlineData("If item Is Nothing Then Exit For", "after statement 92", "after Next 92")]
    public void A_failed_For_Each_traps_Exit_For_and_can_be_left_with_GoTo(string statement, string after, string? afterNext)
    {
        var printed = Printed("Walk Text1", WalkDesigner, $"""
            Public Sub Walk(ByVal target As Object)
                Dim item As Object
                On Error Resume Next
                For Each item In target
                    Debug.Print "body " & Err.Number
                    Err.Clear
                    {statement}
                    Debug.Print "after statement " & Err.Number
                    Err.Clear
                Next
                Debug.Print "after Next " & Err.Number
                Exit Sub
            done:
                Debug.Print "done " & Err.Number
            End Sub
            """);
        printed.Should().Equal(afterNext is null ? ["body 438", after] : new[] { "body 438", after, afterNext });
    }

    [AvaloniaFact]
    public void A_recursive_For_Each_walk_keeps_going_after_a_control()
    {
        // #7006, p-code row E12. The saved control order is Frame1, Check1, Text1.
        Printed("Walk Me", WalkDesigner, """
            Private seen As String

            Public Sub Walk(ByVal target As Object)
                Nested target
                Debug.Print Trim$(seen)
            End Sub

            Private Sub Nested(ByVal target As Object)
                Dim item As Object
                On Error Resume Next
                For Each item In target
                    If item Is Nothing Then Exit For
                    seen = seen & " " & item.Name & "(Err=" & Err.Number & ")"
                    Err.Clear
                    Nested item
                Next
            End Sub
            """).Should().Equal("Frame1(Err=0) Check1(Err=92) Text1(Err=92)");
    }

    [AvaloniaFact]
    public void For_Each_over_a_forms_Controls_passed_as_Object_visits_all_three_controls()
    {
        // #7006: the form's Controls collection is the positive control for the 438 rows.
        Printed("Walk Me.Controls", WalkDesigner, """
            Public Sub Walk(ByVal target As Object)
                Dim item As Object
                On Error GoTo handler
                For Each item In target
                    Debug.Print item.Name
                Next
                Exit Sub
            handler:
                Debug.Print Err.Number & " " & Err.Description
            End Sub
            """).Should().Equal("Frame1", "Check1", "Text1");
    }

    // ── Item ─────────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Item_counts_from_zero_and_finds_a_name_in_any_case_nested_or_a_menu()
    {
        var printed = Printed("""
            Dim i As Integer, s As String
            For i = 0 To Controls.Count - 1
                s = s & Controls(i).Name & " "
            Next
            Debug.Print s
            Debug.Print Controls.Item(0).Name & " " & Controls("command1").Name & " " & Controls("Check1").Name & " " & Controls("mnuOpen").Name
            Debug.Print Controls!Label1.Name & " " & Me.Controls(1).Name & " " & (Controls("Command1") Is Command1)
            """);

        printed.Should().Equal(
            "Timer1 Command1 Text1 Frame1 Check1 Text1 Label1 Line1 mnuFile mnuOpen ",
            "Timer1 Command1 Check1 mnuOpen",
            "Label1 Command1 True");
    }

    [AvaloniaFact]
    public void Bang_on_Me_reads_a_controls_name()
    {
        Printed("Debug.Print Me!Command1.Name").Should().Equal("Command1");
    }

    [AvaloniaFact]
    public void Bang_on_Me_returns_the_same_control_as_Controls()
    {
        Printed("""
            Dim c As Object
            Set c = Me!Command1
            Debug.Print c Is Controls!Command1
            Debug.Print c Is Controls("Command1")
            """).Should().Equal("True", "True");
    }

    private const string WithDesigner = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight = 3015
           ClientWidth = 4560
           Begin VB.PictureBox Picture1
              Height = 600
              Left = 0
              Top = 0
              Width = 1200
           End
           Begin VB.TextBox Text1
              Height = 300
              Left = 120
              Top = 1200
              Width = 1200
           End
        End
        Attribute VB_Name = "Form1"

        """;

    // VB6 SP6 /make and run, https://github.com/hexide-io/HexIDE/issues/6604.
    [AvaloniaTheory]
    [InlineData(".Picture1.Move .Text1.Left, .Text1.Top + 400")]
    [InlineData(".Picture1.Move Text1.Left, Text1.Top + 400")]
    [InlineData("Call .Picture1.Move(.Text1.Left, .Text1.Top + 400)")]
    public void With_member_statement_moves_the_picture_box(string call)
    {
        Printed($"""
            With Me
                {call}
            End With
            Debug.Print Picture1.Left & " " & Picture1.Top
            """, WithDesigner).Should().Equal("120 1600");
    }

    // #6604 measured both stores.
    [AvaloniaTheory]
    [InlineData("With Me\n    !Text1.Text = \"bang\"\nEnd With")]
    [InlineData("Me!Text1.Text = \"bang\"")]
    public void Form_bang_assigns_through_the_named_control(string statement)
    {
        Printed(statement + "\nDebug.Print Text1.Text", WithDesigner).Should().Equal("bang");
    }

    // The form's bang lookup through Controls was measured in the oracle's "Bang access on the form" (#2066).
    [AvaloniaFact]
    public void With_bang_reads_through_the_named_control()
    {
        Printed("""
            Dim result As String
            With Me
                Text1.Text = "bang"
                result = !Text1.Text
            End With
            Debug.Print result
            """, WithDesigner).Should().Equal("bang");
    }

    private const string BangArrayDesigner = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.TextBox Text1
              Height = 300
              Index = 0
              Text = "t"
              Top = 120
              Width = 1200
           End
        End
        Attribute VB_Name = "Form1"

        """;

    // VB6 SP6, native and p-code, measured in https://github.com/hexide-io/HexIDE/pull/6982 (#6965).
    [AvaloniaTheory]
    [InlineData("Form", "Debug.Print TypeName(p!Text1)", "Object")]
    [InlineData("Form", "Debug.Print TypeName(p!Text1(0))", "TextBox")]
    [InlineData("Form", "With p\n!Text1(0).Top = 300\nEnd With\nDebug.Print CStr(p.Text1(0).Top)", "300")]
    [InlineData("Form", "With p\nx = !Text1(0).Top\nEnd With\nDebug.Print x & \" \" & TypeName(x)", "120 Single")]
    [InlineData("Form", "p!Text1(0).Top = 300\nDebug.Print CStr(p.Text1(0).Top)", "300")]
    [InlineData("Form", "x = p!Text1(0).Top\nDebug.Print x & \" \" & TypeName(x)", "120 Single")]
    [InlineData("Form", "With p\n!Text1(0) = \"a\"\nEnd With\nDebug.Print p.Text1(0).Text", "a")]
    [InlineData("Form1", "With p\n!Text1(0).Top = 300\nEnd With\nDebug.Print CStr(p.Text1(0).Top)", "300")]
    [InlineData("Form1", "With p\nx = !Text1(0).Top\nEnd With\nDebug.Print x & \" \" & TypeName(x)", "120 Single")]
    [InlineData("Form1", "With p\n!Text1(0) = \"a\"\nEnd With\nDebug.Print p.Text1(0).Text", "a")]
    [InlineData("Object", "With p\n!Text1(0).Top = 300\nEnd With\nDebug.Print CStr(p.Text1(0).Top)", "300")]
    // Measured on 2026-12-25 (#8735).
    [InlineData("Form", "p!Text1(0).Move 0, 300\nDebug.Print CStr(p.Text1(0).Top)", "300")]
    [InlineData("Form", "With p!Text1(0)\n.Text = \"x\"\nEnd With\nDebug.Print p.Text1(0).Text", "x")]
    [InlineData("Form", "p.Controls!Text1(0).Text = \"x\"\nDebug.Print p.Text1(0).Text", "x")]
    [InlineData("Form1", "p!Text1(0).Move 0, 300\nDebug.Print CStr(p.Text1(0).Top)", "300")]
    [InlineData("Form1", "With p!Text1(0)\n.Text = \"x\"\nEnd With\nDebug.Print p.Text1(0).Text", "x")]
    [InlineData("Form1", "p.Controls!Text1(0).Text = \"x\"\nDebug.Print p.Text1(0).Text", "x")]
    [InlineData("Form1", "Form1!Text1(0).Text = \"x\"\nWith Form1!Text1(0)\nDebug.Print .Text\nEnd With", "x")]
    public void Form_bang_indexes_the_named_control_array(string parameterType, string statement, string expected)
    {
        Printed("Probe Me", BangArrayDesigner, $"""
            Option Explicit
            Public Sub Probe(p As {parameterType})
                Dim x As Variant
                {statement}
            End Sub
            """).Should().Equal(expected);
    }

    // VB6 SP6, native and p-code alike (#8846).
    [AvaloniaTheory]
    [InlineData("Form1!List1(0).AddItem \"x\"")]
    [InlineData("Form1!List1(0).AddItem (\"x\")")]
    [InlineData("Form1!List1(0).AddItem \"x\", 0")]
    [InlineData("With Form1\n!List1(0).AddItem \"x\"\nEnd With")]
    [InlineData("With Form1!List1(0)\n.AddItem \"x\"\nEnd With")]
    [InlineData("Dim o As Object\nSet o = Form1\no!List1(0).AddItem \"x\"")]
    public void A_method_of_an_element_reached_by_a_bang_takes_arguments(string statement)
    {
        const string designer = """
            VERSION 5.00
            Begin VB.Form Form1
               Begin VB.ListBox List1
                  Height = 900
                  Index = 0
                  TabIndex = 0
                  Width = 1200
               End
            End
            Attribute VB_Name = "Form1"

            """;
        Printed("Probe", designer, $"Public Sub Probe()\n{statement}\nDebug.Print Form1.List1(0).ListCount & \" \" & Form1.List1(0).List(0)\nEnd Sub\n")
            .Should().Equal("1 x");
    }

    // A number is an index as CInt makes one, so 2.5 is 2. A String is an index only when it starts with a digit: VB6 reads
    // "1e0" as 1 and "-1" as the name of a control.
    [AvaloniaTheory]
    [InlineData("1.6", "Text1")]
    [InlineData("2.5", "Text1")]
    [InlineData("-0.4", "Timer1")]
    [InlineData("CByte(2)", "Text1")]
    [InlineData("\"1\"", "Command1")]
    [InlineData("\"01\"", "Command1")]
    [InlineData("\"1 \"", "Command1")]
    [InlineData("\"1e0\"", "Command1")]
    [InlineData("\"1.5\"", "Text1")]
    public void An_index_converts_as_CInt_does(string index, string name)
    {
        Printed($"Debug.Print Controls({index}).Name").Should().Equal(name);
    }

    [AvaloniaTheory]
    [InlineData("Controls.Count", 9, "Subscript out of range")]
    [InlineData("-1", 9, "Subscript out of range")]
    [InlineData("True", 9, "Subscript out of range")]
    [InlineData("100000", 6, "Overflow")]
    [InlineData("Null", 13, "Type mismatch")]
    [InlineData("\"Nope\"", 730, "Control 'Nope' not found")]
    [InlineData("\"-1\"", 730, "Control '-1' not found")]
    [InlineData("\" 1\"", 730, "Control ' 1' not found")]
    [InlineData("\"\"", 728, "'' is not a legal control name")]
    public void An_index_out_of_range_or_a_name_not_there_raises_VB6s_error(string index, int number, string description)
    {
        Printed($"""
            Dim s As String
            On Error Resume Next
            s = Controls({index}).Name
            Debug.Print Err.Number & " " & Err.Description
            """).Should().Equal($"{number} {description}");
    }

    // ── TypeOf ───────────────────────────────────────────────────────────────────────────────────────────

    // Every loop over Controls picks its controls this way. HexIDE answered False for every control, so the loop did
    // nothing, silently.
    [AvaloniaTheory]
    [InlineData("Text1(0) Is TextBox", true)]
    [InlineData("Text1(0) Is VB.TextBox", true)]
    [InlineData("Text1(0) Is Control", true)]
    [InlineData("Text1(0) Is Object", true)]
    [InlineData("Text1(0) Is CommandButton", false)]
    [InlineData("Command1 Is CommandButton", true)]
    [InlineData("mnuOpen Is Menu", true)]
    [InlineData("mnuOpen Is Control", true)]
    [InlineData("Controls Is Object", true)]
    [InlineData("Controls Is Collection", false)]
    [InlineData("Text1 Is Object", true)]
    [InlineData("Me Is Form", true)]
    [InlineData("Me Is Form1", true)]
    [InlineData("Me Is Control", false)]
    public void TypeOf_matches_a_control_by_its_class_and_as_a_Control(string test, bool expected)
    {
        Printed($"""
            Dim o As Object
            Set o = {test.Split(' ')[0]}
            Debug.Print CStr(TypeOf o Is {test.Split(' ')[2]})
            """).Should().Equal(expected ? "True" : "False");
    }

    [AvaloniaFact]
    public void TypeOf_matches_a_CommonDialog_by_its_class_and_its_library()
    {
        Printed("""
            Debug.Print CStr(TypeOf CommonDialog1 Is CommonDialog) & " " & CStr(TypeOf CommonDialog1 Is MSComDlg.CommonDialog) _
                & " " & CStr(TypeOf CommonDialog1 Is Control)
            """, WithDialog).Should().Equal("True True True");
    }

    [AvaloniaFact]
    public void A_control_arrays_name_gives_the_array()
    {
        Printed("""
            Debug.Print TypeName(Controls("Text1")) & " " & Controls("Text1").Count
            """).Should().Equal("Object 2");
    }

    [AvaloniaFact]
    public void Set_takes_the_collection_and_it_answers_through_the_variable()
    {
        Printed("""
            Dim o As Object
            Set o = Controls
            Debug.Print TypeName(o) & " " & o.Count & " " & o(1).Name
            """).Should().Equal("Object 10 Command1");
    }

    [AvaloniaFact]
    public void Let_of_the_collection_into_a_Variant_is_450()
    {
        Printed("""
            Dim v As Variant
            On Error Resume Next
            v = Controls
            Debug.Print Err.Number & " " & TypeName(v)
            """).Should().Equal("450 Empty");
    }

    // ── controls loaded and unloaded ─────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void An_element_loaded_goes_at_the_end_and_one_unloaded_goes_out()
    {
        Printed(Declare + """
            Load Text1(2): Load Text1(3)
            Debug.Print CStr(Controls.Count)
            """ + Loop() + """
            Debug.Print s
            Unload Text1(2)
            """ + Loop() + """
            Debug.Print s
            """).Should().Equal(
            "12",
            "Timer1 Command1 Text1(0) Frame1 Check1 Text1(1) Label1 Line1 mnuFile mnuOpen Text1(2) Text1(3) ",
            "Timer1 Command1 Text1(0) Frame1 Check1 Text1(1) Label1 Line1 mnuFile mnuOpen Text1(3) ");
    }

    // The usual way to clear a form of the elements it loaded: each is unloaded as the loop reaches it, and the loop goes
    // on to the next.
    [AvaloniaFact]
    public void A_loop_that_unloads_the_control_it_is_on_goes_on_to_the_next()
    {
        Printed(Declare + "Load Text1(2): Load Text1(3): Load Text1(4)\r\n" + Loop("If TypeOf c Is TextBox Then If c.Index > 1 Then Unload c") + """
            Debug.Print s
            Debug.Print CStr(Controls.Count)
            """).Should().Equal(
            "Timer1 Command1 Text1(0) Frame1 Check1 Text1(1) Label1 Line1 mnuFile mnuOpen Text1(2) Text1(3) Text1(4) ",
            "10");
    }

    [AvaloniaFact]
    public void A_loop_does_not_reach_a_control_unloaded_ahead_of_it_or_one_loaded_while_it_runs()
    {
        Printed(Declare + "Load Text1(2): Load Text1(3)\r\n" + Loop("If c.Name = \"Command1\" Then Unload Text1(3): Load Text1(4)") + """
            Debug.Print s
            Debug.Print CStr(Controls.Count)
            """).Should().Equal(
            "Timer1 Command1 Text1(0) Frame1 Check1 Text1(1) Label1 Line1 mnuFile mnuOpen Text1(2) ",
            "12");
    }

    // ── another form's ───────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Another_forms_Controls_loads_it_and_lists_its_own()
    {
        Printed("""
            Dim c As Object
            For Each c In Form2.Controls
                Debug.Print TypeName(c)
            Next
            Debug.Print Form2.Controls.Count & " " & Form2.Controls(1).Name
            """).Should().Equal("f2 load", "TextBox", "Label", "2 Label1");
    }
}
