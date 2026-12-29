using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/pull/6569.
public class MDIFormRuntimeTests
{
    // VB6 SP6, native and p-code (#9120).
    [AvaloniaTheory]
    [InlineData(true, "Forms")]
    [InlineData(true, "fs")]
    [InlineData(false, "Forms")]
    [InlineData(false, "fs")]
    public void Forms_Add_of_an_MDI_form_while_one_is_loaded_is_426(bool fromMain, string receiver)
    {
        var probe = $"""
            Dim fs As Object
            Set fs = Forms
            On Error Resume Next
            {receiver}.Add "MDIForm1"
            Debug.Print Err.Number & "|" & Err.Description & "|" & Forms.Count
            """;
        var run = Run(fromMain ? "Load MDIForm1\n" + probe : "Load MDIForm1", $"""
            Private Sub MDIForm_Initialize()
                Debug.Print "initialize"
            End Sub
            Private Sub MDIForm_Load()
                If Forms.Count > 1 Then Exit Sub
                {(fromMain ? "" : probe)}
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("initialize", "426|Only one MDI Form allowed|1");
    }

    [AvaloniaFact]
    public void Load_initializes_then_loads_the_form_hidden()
    {
        var run = Run("Load MDIForm1", """
            Private Sub MDIForm_Initialize()
                Debug.Print "Initialize"
            End Sub
            Private Sub MDIForm_Load()
                Debug.Print "Load|" & Me.Visible
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Initialize", "Load|False");
    }

    [AvaloniaFact]
    public void The_loaded_form_reads_its_saved_geometry_and_default_members()
    {
        var run = Run("""
            Load MDIForm1
            Debug.Print Forms.Count & "|" & Forms(0).Name
            With MDIForm1
                Debug.Print .Visible & "|" & .Caption & "|" & .Width & "|" & .Height
                Debug.Print .ScaleWidth & "|" & .ScaleHeight & "|" & Hex$(.BackColor) & "|" & .WindowState
                Debug.Print TypeName(MDIForm1) & "|" & .AutoShowChildren & "|" & (.ActiveForm Is Nothing)
            End With
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("1|MDIForm1", "False|MDIForm1|4800|3600", "4500|2955|8000000C|0",
            "MDIForm1|True|True");
    }

    // named-arguments.md, #7723: an MDI form's Move and ZOrder bind their names as a form's do.
    [AvaloniaTheory]
    [InlineData("Me.Move Top:=700, Left:=600")]
    [InlineData("Move Top:=700, Left:=600")]
    [InlineData("With Me: .Move Top:=700, Left:=600: End With")]
    [InlineData("MDIForm1.Move Left:=600, Top:=700, Width:=Me.Width")]
    public void Move_takes_its_arguments_by_name(string move)
    {
        var run = Run("Load MDIForm1", $"""
            Private Sub MDIForm_Load()
                {move}
                Debug.Print Me.Left & "|" & Me.Top
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("600|700");
    }

    [AvaloniaFact]
    public void Move_through_an_Object_takes_no_names_and_moves_nothing()
    {
        var run = Run("Load MDIForm1", """
            Private Sub MDIForm_Load()
                Dim o As Object, l, t
                Set o = Me
                l = Me.Left: t = Me.Top
                On Error Resume Next
                o.Move Top:=700, Left:=600
                Debug.Print Err.Number & "|" & (Me.Left = l) & "|" & (Me.Top = t)
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("448|True|True");
    }

    [AvaloniaFact]
    public void ZOrder_by_name_refuses_as_it_does_by_position()
    {
        string Refusal(string call) => Run("Load MDIForm1", $"Private Sub MDIForm_Load()\n{call}\nEnd Sub")
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message;

        Refusal("Me.ZOrder Position:=0").Should().Be(Refusal("Me.ZOrder 0"));
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("Load MDIForm1")]
    public void Show_raises_Resize_inside_the_statement_and_Activate_afterwards(string load)
    {
        var run = Run($"""
            {load}
            Debug.Print "before Show"
            MDIForm1.Show
            Debug.Print "after Show"
            DoEvents
            Debug.Print "visible|" & MDIForm1.Visible & "|no child|" & (MDIForm1.ActiveForm Is Nothing)
            Unload MDIForm1
            """, """
            Private Sub MDIForm_Resize()
                Debug.Print "Resize|" & ScaleWidth & "|" & ScaleHeight
            End Sub
            Private Sub MDIForm_Activate()
                Debug.Print "Activate"
            End Sub
            Private Sub Form_GotFocus()
                Debug.Print "unexpected focus"
            End Sub
            Private Sub Form_Paint()
                Debug.Print "unexpected paint"
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("before Show", "Resize|4500|2955", "after Show", "Activate", "visible|True|no child|True");
    }

    [AvaloniaFact]
    public void Unload_drops_the_form_from_Forms_and_release_terminates_it()
    {
        var run = Run("""
            Load MDIForm1
            Unload MDIForm1
            Debug.Print "count|" & Forms.Count
            Set MDIForm1 = Nothing
            Debug.Print "released"
            """, UnloadEvents);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("QueryUnload|1", "Unload", "count|0", "Terminate", "released");
    }

    [AvaloniaFact]
    public void The_startup_form_can_unload_in_Activate_and_terminate_after_the_handler()
    {
        var run = Run(null, """
            Private Sub MDIForm_Initialize()
                Debug.Print "Initialize"
            End Sub
            Private Sub MDIForm_Load()
                Debug.Print "Load|" & Me.Visible
            End Sub
            Private Sub MDIForm_Resize()
                Debug.Print "Resize"
            End Sub
            Private Sub MDIForm_Activate()
                Debug.Print "Activate|" & Me.Visible
                Unload Me
                Debug.Print "after Unload"
            End Sub
            """ + "\r\n" + UnloadEvents);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Initialize", "Load|False", "Resize", "Activate|True", "QueryUnload|1",
            "Unload", "after Unload", "Terminate");
    }

    // The MDIForm procedure list includes Click and omits the keyboard, focus and Paint events (#6261).
    [AvaloniaFact]
    public void Input_routes_the_workspace_click_and_raises_no_form_key_events()
    {
        var run = Run(null, """
            Private Sub MDIForm_Click()
                Debug.Print "Click"
            End Sub
            Private Sub Form_Click()
                Debug.Print "unexpected Form_Click"
            End Sub
            Private Sub Form_KeyDown(KeyCode As Integer, Shift As Integer)
                Debug.Print "unexpected KeyDown"
            End Sub
            Private Sub Form_KeyPress(KeyAscii As Integer)
                Debug.Print "unexpected KeyPress"
            End Sub
            Private Sub Form_KeyUp(KeyCode As Integer, Shift As Integer)
                Debug.Print "unexpected KeyUp"
            End Sub
            """, afterShow: window =>
        {
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            var workspace = new Point(50, 50);
            window.MouseDown(workspace, MouseButton.Left);
            window.MouseUp(workspace, MouseButton.Left);
        });
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Click");
    }

    [AvaloniaTheory]
    [InlineData("Debug.Print MDIForm1.Caption", "MDIForm1")]
    [InlineData("Set MDIForm1.MouseIcon = Nothing: Debug.Print CStr(MDIForm1.MouseIcon.Type)", "0")]
    public void First_use_of_a_form_member_loads_the_window(string statement, string result)
    {
        var run = Run(statement + "\r\nUnload MDIForm1", """
            Private Sub MDIForm_Initialize()
                Debug.Print "Initialize"
            End Sub
            Private Sub MDIForm_Load()
                Debug.Print "Load|" & Me.Visible
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("Initialize", "Load|False", result);
    }

    // M1–M4: https://github.com/hexide-io/HexIDE/pull/6524.
    [AvaloniaTheory]
    [InlineData("""
        With MDIForm1.MouseIcon
            Debug.Print .Type & "|" & .Handle & "|" & .Width & "|" & .Height
        End With
        Debug.Print (MDIForm1.MouseIcon Is Nothing) & "|" & MDIForm1.MousePointer
        """, "0|0|0|0", "False|0")]
    [InlineData("""
        Dim p As Picture
        Set p = LoadPicture($ICON$)
        Set MDIForm1.MouseIcon = p
        Debug.Print MDIForm1.MouseIcon.Type & "|" & MDIForm1.MouseIcon.Width & "|" & MDIForm1.MouseIcon.Height
        Debug.Print MDIForm1.MouseIcon Is p
        """, "3|847|847", "True")]
    [InlineData("""
        Dim p As Picture, q As Picture
        Set p = LoadPicture($ICON$)
        Set q = LoadPicture($BITMAP$)
        Set MDIForm1.MouseIcon = p
        On Error Resume Next
        Set MDIForm1.MouseIcon = q
        Debug.Print Err.Number & "|" & Err.Description
        Debug.Print MDIForm1.MouseIcon Is p
        """, "380|Invalid property value", "True")]
    [InlineData("""
        Set MDIForm1.MouseIcon = LoadPicture($ICON$)
        Set MDIForm1.MouseIcon = Nothing
        Debug.Print MDIForm1.MouseIcon.Type & "|" & MDIForm1.MouseIcon.Handle
        Debug.Print MDIForm1.MouseIcon Is Nothing
        """, "0|0", "False")]
    public void MouseIcon_uses_the_form_picture_members(string statement, string first, string second)
    {
        var pictures = Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "SavePicture");
        string Literal(string file) => LoadPictureFileTests.Literal(Path.Combine(pictures, file));
        var run = Run("Load MDIForm1\r\n" + statement.Replace("$ICON$", Literal("x.ico")).Replace("$BITMAP$", Literal("x24.bmp"))
            + "\r\nUnload MDIForm1");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(first, second);
    }

    [AvaloniaTheory]
    [InlineData("Load Form1")]
    [InlineData("Form1.Show")]
    public void Load_and_Show_auto_show_an_MDI_child(string statement)
    {
        var run = Run("Debug.Print \"before\"\r\n" + statement + "\r\nDebug.Print CStr(Form1.Visible)", child: true);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("before", "child Initialize", "child Load", "True");
    }

    [AvaloniaFact]
    public void Saved_AutoShowChildren_False_reads_False()
    {
        // VB6 SP6, native and p-code: oracle PR #7187.
        var run = Run("Load MDIForm1\r\nDebug.Print CStr(MDIForm1.AutoShowChildren)",
            designerLines: "   AutoShowChildren = 0");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("False");
    }

    [AvaloniaFact]
    public void Setting_AutoShowChildren_reads_back_both_values()
    {
        // VB6 SP6, native and p-code: oracle PR #7187.
        var run = Run("""
            Load MDIForm1
            MDIForm1.AutoShowChildren = False
            Debug.Print CStr(MDIForm1.AutoShowChildren)
            MDIForm1.AutoShowChildren = True
            Debug.Print CStr(MDIForm1.AutoShowChildren)
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("False", "True");
    }

    // VB6 SP6, native and p-code: #6590, https://github.com/hexide-io/HexIDE/pull/6626.
    [AvaloniaTheory]
    [InlineData("AutoRedraw", false)]
    [InlineData("BorderStyle", false)]
    [InlineData("Circle", true)]
    [InlineData("ClipControls", false)]
    [InlineData("Cls", true)]
    [InlineData("ControlBox", false)]
    [InlineData("CurrentX", false)]
    [InlineData("CurrentY", false)]
    [InlineData("DrawMode", false)]
    [InlineData("DrawStyle", false)]
    [InlineData("DrawWidth", false)]
    [InlineData("FillColor", false)]
    [InlineData("FillStyle", false)]
    [InlineData("Font", false)]
    [InlineData("FontBold", false)]
    [InlineData("FontItalic", false)]
    [InlineData("FontName", false)]
    [InlineData("FontSize", false)]
    [InlineData("FontStrikethru", false)]
    [InlineData("FontTransparent", false)]
    [InlineData("FontUnderline", false)]
    [InlineData("ForeColor", false)]
    [InlineData("HasDC", false)]
    [InlineData("hDC", false)]
    [InlineData("Image", false)]
    [InlineData("KeyPreview", false)]
    [InlineData("Line", true)]
    [InlineData("MaxButton", false)]
    [InlineData("MDIChild", false)]
    [InlineData("MinButton", false)]
    [InlineData("PaintPicture", true)]
    [InlineData("Palette", false)]
    [InlineData("PaletteMode", false)]
    [InlineData("Point", true)]
    [InlineData("PrintForm", true)]
    [InlineData("PSet", true)]
    [InlineData("Refresh", true)]
    [InlineData("Scale", true)]
    [InlineData("ScaleLeft", false)]
    [InlineData("ScaleMode", false)]
    [InlineData("ScaleTop", false)]
    [InlineData("ScaleX", true)]
    [InlineData("ScaleY", true)]
    [InlineData("ShowInTaskbar", false)]
    [InlineData("TextHeight", true)]
    [InlineData("TextWidth", true)]
    [InlineData("WhatsThisButton", false)]
    public void CallByName_on_an_MDI_form_refuses_Form_only_members(string member, bool method)
    {
        var run = RunWithObject("MDIForm1", CallByNameProbe(member, method));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("438");
    }

    [AvaloniaTheory]
    [InlineData("o.Cls")]
    [InlineData("Call o.Cls")]
    [InlineData("o.PSet (1, 1)")]
    [InlineData("o.Line (0, 0)-(10, 10)")]
    [InlineData("o.Circle (5, 5), 3")]
    [InlineData("o.KeyPreview = True")]
    [InlineData("v = o.KeyPreview")]
    public void Late_bound_Form_only_members_raise_438(string statement)
    {
        var run = RunWithObject("MDIForm1", statement);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("438");
    }

    // #6632: docs/vb6-fidelity-oracle/which-of-a-forms-members-an-mdi-form-has.md records Print on both forms.
    [AvaloniaTheory]
    [InlineData("o.Print \"x\"")]
    [InlineData("o.Print \"A\"; \"B\"")]
    [InlineData("MDIForm1.Print \"x\"")]
    public void Print_on_an_MDI_form_is_refused_as_not_measured(string statement)
    {
        var run = RunWithObject("MDIForm1", statement);
        run.Printed.Should().BeEmpty();
        run.Errors.Should().ContainSingle().Which.Should().BeAssignableTo<NotImplementedException>()
            .Which.Message.Should().Be("The Print method is not implemented for MDIForm1");
    }

    [AvaloniaFact]
    public void An_unknown_method_on_an_MDI_form_held_in_Object_still_raises_438()
    {
        var run = RunWithObject("MDIForm1", "o.Frobnicate");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("438");
    }

    [AvaloniaTheory]
    [InlineData("Set v = Form1: v.Print \"x\"")]
    [InlineData("Form1.Print \"x\"")]
    [InlineData("o.Print \"x\"")]
    public void A_plain_form_prints_by_its_name_and_through_a_variable(string statement)
    {
        var run = RunWithObject("Form1", statement, "Debug.Print Form1.CurrentY > 0");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0", "True");
    }

    [AvaloniaTheory]
    [InlineData("o.ScaleWidth = 100")]
    [InlineData("""CallByName o, "ScaleWidth", VbLet, 100""")]
    public void Late_bound_ScaleWidth_assignment_raises_383_and_keeps_its_value(string statement)
    {
        var run = RunWithObject("MDIForm1", statement, """Debug.Print o.ScaleWidth & "|" & MDIForm1.ScaleWidth""");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("383", "4500|4500");
    }

    [AvaloniaTheory]
    [InlineData("Me.Cls", "Method or data member not found")]
    [InlineData("Call Me.Cls", "Method or data member not found")]
    [InlineData("Me.KeyPreview = True", "Method or data member not found")]
    [InlineData("Debug.Print Me.KeyPreview", "Method or data member not found")]
    [InlineData("Me.ScaleWidth = 100", "Function or interface marked as restricted, or the function uses an Automation type not supported in Visual Basic")]
    [InlineData("Cls", "Sub or Function not defined")]
    public void Early_bound_form_errors_stop_the_run_even_under_On_Error_Resume_Next(string statement, string message)
    {
        var run = Run("Load MDIForm1", $"""
            Option Explicit
            Private Sub MDIForm_Load()
                On Error Resume Next
                {statement}
                Debug.Print "continued"
            End Sub
            """);
        run.Errors.Should().ContainSingle().Which.Should().BeAssignableTo<VBCompileErrorException>()
            .Which.Message.Should().Contain(message);
        run.Printed.Should().BeEmpty();
    }

    // VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/issues/6734.
    [AvaloniaTheory]
    [InlineData("Me.PSet (10, 10)", "PSet")]
    [InlineData("Me.Line (0, 0)-(100, 100)", "Line")]
    [InlineData("Me.Circle (100, 100), 50", "Circle")]
    [InlineData("PSet (10, 10)", "PSet")]
    [InlineData("Line (0, 0)-(100, 100)", "Line")]
    [InlineData("Circle (100, 100), 50", "Circle")]
    public void Early_bound_drawing_stops_the_MDI_form_even_under_On_Error_Resume_Next(string statement, string method)
    {
        var run = Run("Load MDIForm1", $"""
            Option Explicit
            Private Sub MDIForm_Load()
                On Error Resume Next
                {statement}
                Debug.Print "continued"
            End Sub
            """);
        run.Errors.Should().ContainSingle().Which.Should().BeAssignableTo<VBCompileErrorException>()
            .Which.Message.Should().Contain($"Method or data member not found ({method})");
        run.Printed.Should().BeEmpty();
    }

    // The form-name rows in #6734 were measured from Sub Main.
    [AvaloniaTheory]
    [InlineData("MDIForm1.Cls", "Cls")]
    [InlineData("MDIForm1.PSet (10, 10)", "PSet")]
    [InlineData("MDIForm1.Line (0, 0)-(100, 100)", "Line")]
    [InlineData("MDIForm1.Circle (100, 100), 50", "Circle")]
    [InlineData("MDIForm1.Scale (0, 0)-(100, 100)", "Scale")]
    [InlineData("Set MDIForm1.Font = f", "Font")]
    public void Early_bound_Form_only_statements_stop_Sub_Main_even_under_On_Error_Resume_Next(string statement, string member)
    {
        var run = Run($"""
            Load MDIForm1
            Dim f As New StdFont
            f.Bold = True
            On Error Resume Next
            {statement}
            Debug.Print "continued"
            """, moduleDeclarations: "Option Explicit");
        run.Errors.Should().ContainSingle().Which.Should().BeAssignableTo<VBCompileErrorException>()
            .Which.Message.Should().Contain($"Method or data member not found ({member})");
        run.Printed.Should().BeEmpty();
    }

    // #6637 follows the CallByName results in docs/vb6-fidelity-oracle/which-of-a-forms-members-an-mdi-form-has.md.
    [AvaloniaTheory]
    [InlineData("Object", "o.Scale (0, 0)-(100, 100)")]
    [InlineData("Variant", "o.Scale (0, 0)-(100, 100)")]
    [InlineData("Object", "o.Scale")]
    [InlineData("Variant", "o.Scale")]
    public void Late_bound_MDI_Scale_raises_438_and_keeps_the_scale(string type, string statement)
    {
        var run = Run($"""
            Load MDIForm1
            Dim o As {type}
            Set o = MDIForm1
            On Error Resume Next
            {statement}
            Debug.Print CStr(Err.Number)
            On Error GoTo 0
            Debug.Print o.ScaleWidth & "|" & o.ScaleHeight
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("438", "4500|2955");
    }

    [AvaloniaTheory]
    [InlineData("Object")]
    [InlineData("Variant")]
    public void Late_bound_MDI_Set_Font_raises_438_and_keeps_the_font(string type)
    {
        var run = RunMdiClick($"""
            Dim f As New StdFont, o As {type}
            f.Bold = True
            Set o = Me
            On Error Resume Next
            Set o.Font = f
            Debug.Print CStr(Err.Number)
            """, out var windowUnchanged);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("438");
        windowUnchanged.Should().BeTrue();
    }

    // #6734 measured the early-bound Scale and member Set Font statements.
    [AvaloniaTheory]
    [InlineData("Me.Scale (0, 0)-(100, 100)", "Scale")]
    [InlineData("Me.Scale", "Scale")]
    [InlineData("MDIForm1.Scale (0, 0)-(100, 100)", "Scale")]
    [InlineData("Scale (0, 0)-(100, 100)", "Scale")]
    [InlineData("Set Me.Font = f", "Font")]
    [InlineData("Set MDIForm1.Font = f", "Font")]
    public void Early_bound_MDI_Scale_and_Set_Font_stop_the_run_and_keep_the_window_unchanged(string statement, string member)
    {
        var run = RunMdiClick($"""
            Dim f As New StdFont
            f.Bold = True
            On Error Resume Next
            {statement}
            Debug.Print "continued"
            """, out var windowUnchanged);
        run.Errors.Should().ContainSingle().Which.Should().BeAssignableTo<VBCompileErrorException>()
            .Which.Message.Should().Contain($"Method or data member not found ({member})");
        run.Printed.Should().BeEmpty();
        windowUnchanged.Should().BeTrue();
    }

    // Plain Form guards for #6637. See docs/vb6-fidelity-oracle/the-coordinate-system-scalemode-scale-scalex-and-scaley.md.
    [AvaloniaTheory]
    [InlineData("Me", null)]
    [InlineData("o", "Object")]
    [InlineData("o", "Variant")]
    public void A_plain_form_still_sets_and_resets_its_scale(string target, string? type)
    {
        var reference = type is null ? "" : $"Dim o As {type}: Set o = Me";
        var run = Run("Load Form1", plainForm: true, plainFormCode: $"""
            Private Sub Form_Load()
                {reference}
                Dim initial As String
                initial = Me.ScaleWidth & "|" & Me.ScaleHeight
                {target}.Scale (0, 100)-(10, 0)
                Debug.Print {target}.ScaleMode & "|" & {target}.ScaleWidth & "|" & {target}.ScaleHeight
                {target}.Scale
                Debug.Print {target}.ScaleMode & "|" & CStr(({target}.ScaleWidth & "|" & {target}.ScaleHeight) = initial)
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0|10|-100", "1|True");
    }

    // Font reference rows: docs/vb6-fidelity-oracle/a-controls-font-object.md.
    [AvaloniaTheory]
    [InlineData("Me", null)]
    [InlineData("o", "Object")]
    [InlineData("o", "Variant")]
    public void A_plain_form_still_accepts_Set_Font(string target, string? type)
    {
        var reference = type is null ? "" : $"Dim o As {type}: Set o = Me";
        var run = Run("Load Form1", plainForm: true, plainFormCode: $"""
            Private Sub Form_Load()
                {reference}
                Dim f As New StdFont
                f.Bold = True
                Set {target}.Font = f
                Debug.Print CStr(Me.Font Is f) & "|" & CStr(Me.Font.Bold)
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("True|True");
    }

    [AvaloniaFact]
    public void An_MDI_form_still_reads_its_scale_dimensions_through_an_Object()
    {
        var run = RunWithObject("MDIForm1", "Debug.Print o.ScaleWidth & \"|\" & o.ScaleHeight");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("4500|2955", "0");
    }

    [AvaloniaFact]
    public void A_bare_Form_only_name_can_be_an_implicit_variable()
    {
        var run = Run("Load MDIForm1", """
            Private Sub MDIForm_Load()
                KeyPreview = "abc"
                Debug.Print TypeName(KeyPreview) & "|" & KeyPreview
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("String|abc");
    }

    [AvaloniaFact]
    public void Only_MDIForm_members_hide_project_globals_in_its_module()
    {
        // #6590 leaves absent names to ordinary lookup, including the project globals measured in #880.
        var run = Run("""
            KeyPreview = "global"
            AutoShowChildren = "shadowed"
            Load MDIForm1
            Debug.Print KeyPreview & "|" & AutoShowChildren
            """, """
            Private Sub MDIForm_Load()
                Debug.Print KeyPreview & "|" & CStr(AutoShowChildren)
                KeyPreview = "changed"
            End Sub
            """, moduleDeclarations: """
            Public KeyPreview As String
            Public AutoShowChildren As String
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("global|True", "changed|shadowed");
    }

    [AvaloniaTheory]
    [InlineData("ActiveForm", false)]
    [InlineData("Arrange", true)]
    [InlineData("AutoShowChildren", false)]
    [InlineData("ScrollBars", false)]
    public void CallByName_on_a_plain_form_refuses_MDIForm_only_members(string member, bool method)
    {
        var run = RunWithObject("Form1", CallByNameProbe(member, method));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("438");
    }

    [AvaloniaFact]
    public void A_plain_form_still_answers_KeyPreview()
    {
        var run = RunWithObject("Form1", "o.KeyPreview = True", "Debug.Print CStr(o.KeyPreview)");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0", "True");
    }

    [AvaloniaFact]
    public void An_MDI_form_still_answers_its_own_Caption_and_AutoShowChildren()
    {
        var run = Run("Load MDIForm1", """
            Private Sub MDIForm_Load()
                Caption = "abc"
                Debug.Print Me.Caption
                Me.Caption = "x"
                Debug.Print Me.Caption & "|" & Me.AutoShowChildren
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("abc", "x|True");
    }

    // #6734 measured the same restricted-function compile error for ScaleHeight as #6590 did for ScaleWidth.
    [AvaloniaTheory]
    [InlineData("Me", false)]
    [InlineData("MDIForm1", true)]
    public void Early_bound_ScaleHeight_assignment_raises_the_restricted_function_compile_error(string target, bool fromMain)
    {
        var code = $"""
            On Error Resume Next
            {target}.ScaleHeight = 100
            Debug.Print "continued"
            """;
        var run = fromMain
            ? Run("Load MDIForm1\r\n" + code, moduleDeclarations: "Option Explicit")
            : Run("Load MDIForm1", $"""
                Option Explicit
                Private Sub MDIForm_Load()
                    {code}
                End Sub
                """);
        run.Errors.Should().ContainSingle().Which.Should().BeAssignableTo<VBCompileErrorException>()
            .Which.Message.Should().Contain("Function or interface marked as restricted, or the function uses an Automation type not supported in Visual Basic");
        run.Printed.Should().BeEmpty();
    }

    // #6734 measured 383 and read back the previous height through Object, Variant and CallByName.
    [AvaloniaTheory]
    [InlineData("o.ScaleHeight = 100")]
    [InlineData("v.ScaleHeight = 100")]
    [InlineData("""CallByName o, "ScaleHeight", VbLet, 100""")]
    public void Late_bound_ScaleHeight_assignment_raises_383_and_keeps_its_value(string statement)
    {
        var run = Run($"""
            Load MDIForm1
            Dim o As Object, v As Variant, before As Single
            Set o = MDIForm1
            Set v = MDIForm1
            before = o.ScaleHeight
            On Error Resume Next
            {statement}
            Debug.Print CStr(Err.Number)
            On Error GoTo 0
            Debug.Print CStr(o.ScaleHeight = before)
            """, moduleDeclarations: "Option Explicit");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("383", "True");
    }

    [AvaloniaFact]
    public void ScrollBars_is_recognized_and_refused_as_unimplemented()
    {
        var run = RunWithObject("MDIForm1", CallByNameProbe("ScrollBars", false));
        run.Errors.Should().ContainSingle().Which.Should().BeAssignableTo<NotImplementedException>()
            .Which.Message.Should().Contain("Reading MDIForm1's ScrollBars is not implemented");
        run.Printed.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Arrange_names_the_remaining_MDI_gap()
    {
        var run = Run("Load MDIForm1\r\nMDIForm1.Arrange 0");
        run.Errors.Should().ContainSingle().Which.Should().BeAssignableTo<NotImplementedException>()
            .Which.Message.Should().Contain("MDIForm.Arrange").And.Contain("#5313");
        run.Printed.Should().BeEmpty();
    }

    private static string CallByNameProbe(string member, bool method) => method
        // The oracle passes 16 arguments so a method that exists refuses the count before running.
        ? $"""v = CallByName(o, "{member}", VbMethod, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16)"""
        : $"""v = CallByName(o, "{member}", VbGet)""";

    private static FormRun RunWithObject(string form, string statement, string readBack = "") => Run($"""
        Load {form}
        Dim o As Object, v As Variant
        Set o = {form}
        On Error Resume Next
        {statement}
        Debug.Print CStr(Err.Number)
        On Error GoTo 0
        {readBack}
        """, plainForm: form == "Form1");

    private static FormRun RunMdiClick(string code, out bool windowUnchanged)
    {
        var unchanged = false;
        var run = Run(null, $"""
            Private Sub MDIForm_Click()
                {code}
            End Sub
            """, afterShow: window =>
        {
            var scale = RuntimeScale.Of(window)!;
            var before = (scale.CurrentMode, AttachedProperties.GetFont(window));
            window.Context.ExecuteFormEvent("Click");
            Dispatcher.UIThread.RunJobs();
            unchanged = before == (scale.CurrentMode, AttachedProperties.GetFont(window));
        });
        windowUnchanged = unchanged;
        return run;
    }

    private const string UnloadEvents = """
        Private Sub MDIForm_QueryUnload(Cancel As Integer, UnloadMode As Integer)
            Debug.Print "QueryUnload|" & UnloadMode
        End Sub
        Private Sub MDIForm_Unload(Cancel As Integer)
            Debug.Print "Unload"
        End Sub
        Private Sub MDIForm_Terminate()
            Debug.Print "Terminate"
        End Sub
        """;

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }

    private sealed record FormRun(List<string> Printed, List<Exception> Errors);

    private static FormRun Run(string? main, string events = "", string? designerLines = null, bool child = false,
        Action<VBFormRuntime>? afterShow = null, bool plainForm = false, string moduleDeclarations = "", string plainFormCode = "")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = main is not null };
        var source = """
            VERSION 5.00
            Begin VB.MDIForm MDIForm1
               BackColor       =   &H8000000C&
               Caption         =   "MDIForm1"
               ClientHeight    =   3015
               ClientLeft      =   120
               ClientTop       =   465
               ClientWidth     =   4560
               LinkTopic       =   "MDIForm1"
               StartUpPosition =   3  'Windows Default
            End
            Attribute VB_Name = "MDIForm1"
            Attribute VB_GlobalNameSpace = False
            Attribute VB_Creatable = False
            Attribute VB_PredeclaredId = True
            Attribute VB_Exposed = False
            """.ReplaceLineEndings("\r\n");
        if (designerLines is not null)
            source = source.Replace("\r\nEnd\r\n", "\r\n" + designerLines + "\r\nEnd\r\n");
        AddForm(source + "\r\n" + events);
        if (child)
            AddForm("""
                VERSION 5.00
                Begin VB.Form Form1
                   Caption = "Form1"
                   ClientWidth = 3000
                   ClientHeight = 2000
                   MDIChild = -1  'True
                End
                Attribute VB_Name = "Form1"
                Private Sub Form_Initialize()
                    Debug.Print "child Initialize"
                End Sub
                Private Sub Form_Load()
                    Debug.Print "child Load"
                End Sub
                """);
        if (plainForm)
            AddForm($"""
                VERSION 5.00
                Begin VB.Form Form1
                   Caption = "Form1"
                   ClientWidth = 3000
                   ClientHeight = 2000
                End
                Attribute VB_Name = "Form1"
                {plainFormCode}
                """);
        if (main is not null)
        {
            var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
            module.UpdateCode((moduleDeclarations + "\r\nSub Main()\r\n" + main + "\r\nEnd Sub\r\n").ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }
        else
            project.StartupForm = project.Forms[0];

        var run = new FormRun([], []);
        void Faulted(VBWindowContext _, Exception error) => run.Errors.Add(error);
        void RuntimeError(VBWindowContext _, VBRunTimeException error) => run.Errors.Add(error);
        void CompileError(VBWindowContext _, VBCompileErrorException error) => run.Errors.Add(error);
        VBDebugConsole.Output += run.Printed.Add;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += RuntimeError;
        VBWindowContext.CompileError += CompileError;
        using var cancellation = new CancellationTokenSource();
        try
        {
            var task = VBLoader.RunMadeProgram(project, cancellation.Token, out var window, null, commandLine: null, waitForForms: false);
            Dispatcher.UIThread.RunJobs();
            if (afterShow is not null)
            {
                afterShow(window!);
                Dispatcher.UIThread.RunJobs();
                cancellation.Cancel();
                Dispatcher.UIThread.RunJobs();
            }
            task.IsCompleted.Should().BeTrue("the dispatcher has completed the fixture's run");
            task.GetAwaiter().GetResult();
        }
        catch (Exception error) when (error is NotImplementedException or VBCompileErrorException)
        {
            run.Errors.Add(error);
        }
        finally
        {
            cancellation.Cancel();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= run.Printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= RuntimeError;
            VBWindowContext.CompileError -= CompileError;
        }
        return run;

        void AddForm(string text)
        {
            var form = new FormDeserializer().Deserialize(project, text.ReplaceLineEndings("\r\n"), new Sink());
            form.Should().NotBeNull();
            project.AddForm(form!);
        }
    }
}
