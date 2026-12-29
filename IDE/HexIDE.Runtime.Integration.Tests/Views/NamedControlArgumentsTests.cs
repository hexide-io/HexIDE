using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// SP6 native/p-code measurements: https://github.com/hexide-io/HexIDE/issues/1474 (2026-11-18 comment,
// measuring PR #4717). The oracle addition is not yet on main; do not duplicate its measurements here.
public sealed class NamedControlArgumentsTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           ClientHeight = 3000
           ClientWidth = 6000
           StartUpPosition = 0
           Begin VB.ListBox List1
              Left = 0
              Top = 0
              Width = 1200
              Height = 600
           End
           Begin VB.ComboBox Combo1
              Left = 1200
              Top = 0
              Width = 1200
              Height = 315
           End
           Begin VB.TextBox Text1
              Left = 120
              Top = 600
              Width = 1200
              Height = 300
           End
           Begin VB.PictureBox Picture1
              Left = 0
              Top = 1200
              Width = 1200
              Height = 600
           End
           'Extra controls
        End
        Attribute VB_Name = "Form1"

        """;

    private sealed record Run(List<string> Printed, List<Exception> Errors);

    private static Run RunLoad(string code, string controls = "", bool secondForm = false, Action<VBFormRuntime>? inspect = null)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var formSource = Form.Replace("   'Extra controls", controls);
        var form = new FormDeserializer().Deserialize(project, formSource + "Private Sub Form_Load()\n"
            + code + "\nEnd Sub\n"
            + "Private Function F(ByVal v As Variant) As Variant\nDebug.Print CStr(v)\nF = v\nEnd Function\n", new NullSink())!;
        project.AddForm(form);
        if (secondForm)
            project.AddForm(new FormDeserializer().Deserialize(project, formSource.Replace("Form1", "Form2"), new NullSink())!);
        var run = new Run([], []);
        void Error(VBWindowContext _, Exception e) => run.Errors.Add(e);
        void RuntimeError(VBWindowContext _, VBRunTimeException e) => run.Errors.Add(e);
        void CompileError(VBWindowContext _, VBCompileErrorException e) => run.Errors.Add(e);
        VBDebugConsole.Output += run.Printed.Add;
        VBWindowContext.Faulted += Error;
        VBWindowContext.RunTimeError += RuntimeError;
        VBWindowContext.CompileError += CompileError;
        try
        {
            VBLoader.RunForm(form, CancellationToken.None, out var window);
            try
            {
                Dispatcher.UIThread.RunJobs();
                inspect?.Invoke(window);
            }
            finally { window.Close(); }
        }
        catch (VBCompileErrorException e)
        {
            run.Errors.Add(e);
        }
        finally
        {
            VBDebugConsole.Output -= run.Printed.Add;
            VBWindowContext.Faulted -= Error;
            VBWindowContext.RunTimeError -= RuntimeError;
            VBWindowContext.CompileError -= CompileError;
        }
        return run;
    }

    private static void Check(string code, params string[] expected)
    {
        var run = RunLoad(code);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected);
    }

    [AvaloniaTheory]
    [InlineData("List1")]
    [InlineData("Combo1")]
    public void AddItem_evaluates_in_parameter_order(string list) => Check($"""
        {list}.AddItem "a"
        {list}.AddItem "b"
        {list}.AddItem Index:=F(1), Item:=F("c")
        Debug.Print {list}.List(0) & {list}.List(1) & {list}.List(2)
        Debug.Print CStr(Err.Number)
        """, "c", "1", "acb", "0");

    [AvaloniaTheory]
    [InlineData("List1")]
    [InlineData("Combo1")]
    public void AddItem_mixes_positional_and_named_arguments(string list) => Check($"""
        {list}.AddItem "a"
        {list}.AddItem "d", Index:=0
        Debug.Print {list}.List(0) & {list}.List(1)
        Debug.Print CStr(Err.Number)
        """, "da", "0");

    [AvaloniaTheory]
    [InlineData("List1.RemoveItem Index:=0", "List1")]
    [InlineData("Call Combo1.RemoveItem(Index:=0)", "Combo1")]
    public void RemoveItem_binds_Index(string statement, string list) => Check($"""
        {list}.AddItem "a"
        {list}.AddItem "b"
        {statement}
        Debug.Print {list}.List(0)
        Debug.Print CStr({list}.ListCount) & "|" & CStr(Err.Number)
        """, "b", "1|0");

    [AvaloniaTheory]
    [InlineData("Me.")]
    [InlineData("Form1.")]
    [InlineData("")]
    public void Form_Move_evaluates_in_parameter_order(string receiver) => Check($"""
        {receiver}Move Height:=F(3600), Width:=F(5200), Top:=F(400), Left:=F(300)
        Debug.Print Me.Left & "|" & Me.Top & "|" & Me.Width & "|" & Me.Height & "|" & Err.Number
        """, "300", "400", "5200", "3600", "300|400|5200|3600|0");

    [AvaloniaTheory]
    [InlineData("Text1.Move 200, Top:=400", "200|400|1200|300|0")]
    [InlineData("Text1.Move 220, 2600, 1100, Height:=360", "220|2600|1100|360|0")]
    [InlineData("Call Text1.Move(Height:=360, Width:=1100, Top:=2600, Left:=220)", "220|2600|1100|360|0")]
    public void TextBox_Move_without_a_gap_works(string statement, string expected) => Check(statement
        + "\nDebug.Print Text1.Left & \"|\" & Text1.Top & \"|\" & Text1.Width & \"|\" & Text1.Height & \"|\" & Err.Number", expected);

    [AvaloniaTheory]
    [InlineData("Text1.Move 200, Height:=400")]
    [InlineData("Text1.Move 200, Width:=1500")]
    [InlineData("Text1.Move Left:=240, Height:=380")]
    [InlineData("Text1.Move 230, , , 370")]
    public void TextBox_Move_with_a_gap_raises_448_without_moving(string statement) => Check("On Error Resume Next\n" + statement
        + "\nDebug.Print CStr(Err.Number) & \"|\" & Err.Description"
        + "\nDebug.Print Text1.Left & \"|\" & Text1.Top & \"|\" & Text1.Width & \"|\" & Text1.Height",
        "448|Named argument not found", "120|600|1200|300");

    [AvaloniaFact]
    public void Form_Move_with_a_gap_raises_448_without_moving() => Check("""
        Me.Move 1200, 1200, 6000, 4500
        On Error Resume Next
        Me.Move 300, Width:=5200
        Debug.Print CStr(Err.Number) & "|" & Err.Description
        Debug.Print Me.Left & "|" & Me.Top & "|" & Me.Width & "|" & Me.Height
        """, "448|Named argument not found", "1200|1200|6000|4500");

    [AvaloniaTheory]
    [InlineData("Picture1.ScaleX(1440, ToScale:=vbPixels)")]
    [InlineData("Picture1.ScaleX(1440, , vbPixels)")]
    public void ScaleX_with_a_gap_raises_448(string expression) => CheckScaleGap(expression);

    private static void CheckScaleGap(string expression) => Check("On Error Resume Next\nDim v\nv = " + expression
        + "\nDebug.Print CStr(Err.Number) & \"|\" & Err.Description\nDebug.Print IsEmpty(v)", "448|Named argument not found", "True");

    // Conversion value from docs/vb6-fidelity-oracle/the-coordinate-system-scalemode-scale-scalex-and-scaley.md.
    [AvaloniaFact]
    public void ScaleX_binds_all_three_names() => Check("""
        Debug.Print CStr(Picture1.ScaleX(ToScale:=vbTwips, FromScale:=vbInches, Width:=1))
        Debug.Print CStr(Err.Number)
        """, "1440", "0");

    // ZOrder's effect is measured in docs/vb6-fidelity-oracle/what-zorder-does-at-run-time.md.
    [AvaloniaFact]
    public void ZOrder_binds_Position() => Check("""
        On Error Resume Next
        Text1.ZOrder Position:=2
        Debug.Print CStr(Err.Number)
        """, "5");

    [AvaloniaTheory]
    [InlineData("List1.AddItem Itemx:=1", "Named argument not found")]
    [InlineData("Dim w\nw = Me.TextWidth(Text:=\"a\")", "Named argument not found")]
    [InlineData("List1.AddItem Item:=\"a\", Item:=\"b\"", "Named argument already specified")]
    [InlineData("Me.Move Top:=100", "Argument not optional")]
    [InlineData("Dim c As New Collection\nc.Add Itemx:=1", "Named argument not found")]
    [InlineData("List1.AddItem Index:=0, \"x\"", "Syntax error")]
    public void Early_bound_invalid_names_are_compile_errors(string statement, string message)
    {
        var run = RunLoad("On Error Resume Next\n" + statement + "\nDebug.Print \"continued\"");
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBCompileErrorException>()
            .Which.Message.Should().Contain(message);
        run.Printed.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("o.AddItem Item:=\"late\"", "List1")]
    [InlineData("o.AddItem Index:=0, Item:=\"x\"", "List1")]
    [InlineData("o.AddItem Itemx:=1", "List1")]
    [InlineData("o.AddItem \"p\", Index:=0", "List1")]
    [InlineData("o.AddItem Item:=\"a\", Item:=\"b\"", "List1")]
    [InlineData("Call o.AddItem(Item:=\"late\")", "Combo1")]
    [InlineData("o.Move Left:=200, Top:=400", "Text1")]
    [InlineData("o.Move Left:=200, Top:=400", "Me")]
    [InlineData("Call o.Move(Left:=200, Top:=400)", "Form1")]
    public void Object_and_Variant_control_calls_refuse_every_name(string statement, string target)
    {
        foreach (var declaration in new[] { "As Object", "As Variant" })
            Check($"""
                Me.Move 1200, 1200, 6000, 4500
                Dim o {declaration}
                Set o = {target}
                On Error Resume Next
                {statement}
                Debug.Print CStr(Err.Number) & "|" & Err.Description
                Debug.Print CStr(List1.ListCount) & "|" & CStr(Combo1.ListCount)
                Debug.Print Text1.Left & "|" & Text1.Top
                Debug.Print Me.Left & "|" & Me.Top
                """, "448|Named argument not found", "0|0", "120|600", "1200|1200");
    }

    // SP6 native/p-code: https://github.com/hexide-io/HexIDE/issues/4737 (measuring PR #4753).
    [AvaloniaTheory]
    [InlineData("Control", "List1", "c.AddItem Item:=\"viaControl\"")]
    [InlineData("VB.Control", "List1", "c.AddItem Item:=\"viaControl\"")]
    [InlineData("Control", "Text1", "c.Move Left:=300, Top:=2600")]
    public void Control_variables_refuse_names_without_changing_the_target(string type, string target, string statement) => Check($"""
        Dim c As {type}
        Set c = {target}
        On Error Resume Next
        {statement}
        Debug.Print CStr(Err.Number) & "|" & Err.Description
        Debug.Print CStr(List1.ListCount)
        Debug.Print Text1.Left & "|" & Text1.Top
        """, "448|Named argument not found", "0", "120|600");

    // Preserve the existing non-named paths when recording the new view (#4737).
    [AvaloniaTheory]
    [InlineData("Control")]
    [InlineData("VB.Control")]
    public void Control_view_preserves_Set_properties_positional_calls_and_TypeOf(string type) => Check($"""
        Dim c As {type}
        Set c = List1
        c.AddItem "posControl"
        Debug.Print CStr(c.ListCount) & "|" & c.List(0)
        Debug.Print TypeOf c Is ListBox
        Set c = Text1
        Debug.Print c.Text
        Debug.Print CStr(c.Left)
        Debug.Print CStr(Err.Number)
        """, "1|posControl", "True", "", "120", "0");

    // Measured in review (2026-11-18, SP6 native and p-code): a variable declared as the control's own class binds names.
    [AvaloniaTheory]
    [InlineData("As ListBox", "List1", "o.AddItem Item:=\"typed\"", "1|0|120|600|0|0")]
    [InlineData("As ComboBox", "Combo1", "o.AddItem Item:=\"typed\"", "0|1|120|600|0|0")]
    [InlineData("As TextBox", "Text1", "o.Move Left:=400, Top:=2700", "0|0|400|2700|0|0")]
    public void Typed_control_variables_bind_names(string declaration, string target, string statement, string expected) => Check($"""
        Dim o {declaration}
        Set o = {target}
        On Error Resume Next
        {statement}
        Debug.Print CStr(List1.ListCount) & "|" & CStr(Combo1.ListCount) & "|" & Text1.Left & "|" & Text1.Top & "|" & CStr(Err.Number) & "|" & CStr(Erl)
        """, expected);

    [AvaloniaTheory]
    [InlineData("As Form")]
    [InlineData("As Form1")]
    public void Typed_form_variables_bind_names(string declaration) => Check($"""
        Dim f {declaration}
        Set f = Me
        On Error Resume Next
        f.Move Left:=700, Top:=800
        Debug.Print CStr(Err.Number) & "|" & Me.Left & "|" & Me.Top
        """, "0|700|800");

    [AvaloniaTheory]
    [InlineData("Me.TextWidth(Str:=F(\"a\"))", "a")]
    [InlineData("TextWidth(Str:=F(\"a\"))", "a")]
    public void TextWidth_binds_Str(string expression, string argument)
    {
        var run = RunLoad("Dim w\nw = " + expression + "\nDebug.Print w = TextWidth(\"a\")");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(argument, "True");
    }

    // #7584, SP6 native and p-code: docs/vb6-fidelity-oracle/named-arguments.md, "Named arguments to the other control and form methods".
    private static string PlacedControl(string type, string name = "Target") => $"""
           Begin VB.{type} {name}
              Left = 600
              Top = 900
              Width = 1200
              Height = 600
           End
        """;

    public static TheoryData<string> MoveControls => new()
    {
        "CommandButton", "CheckBox", "OptionButton", "Label", "Frame", "ListBox", "ComboBox", "HScrollBar",
        "VScrollBar", "Image", "PictureBox", "Shape", "DriveListBox", "DirListBox", "FileListBox",
    };

    public static TheoryData<string> ZOrderControls => new(MoveControls.Select(row => row.Data).Append("Line"));

    public static TheoryData<string> DragControls => new(MoveControls.Select(row => row.Data).Where(type => type != "Shape"));

    [AvaloniaTheory]
    [MemberData(nameof(MoveControls))]
    public void Intrinsic_control_Move_binds_Left_and_Top(string type)
    {
        var run = RunLoad("Target.Move Top:=300, Left:=200\nDebug.Print Target.Left & \"|\" & Target.Top", PlacedControl(type));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("200|300");
    }

    [AvaloniaTheory]
    [MemberData(nameof(MoveControls))]
    public void Intrinsic_control_Move_rejects_named_and_positional_gaps_before_setting_geometry(string type)
    {
        var run = RunLoad("""
            On Error Resume Next
            Target.Move 100, Width:=700
            Debug.Print Err.Number & "|" & Target.Left & "|" & Target.Top
            Err.Clear
            Target.Move 100, , 700
            Debug.Print Err.Number & "|" & Target.Left & "|" & Target.Top
            """, PlacedControl(type));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("448|600|900", "448|600|900");
    }

    // The stacking readback follows docs/vb6-fidelity-oracle/what-zorder-does-at-run-time.md.
    [AvaloniaTheory]
    [MemberData(nameof(ZOrderControls))]
    public void Intrinsic_control_ZOrder_binds_Position(string type)
    {
        (int Target, int Peer) order = default;
        var run = RunLoad("Target.ZOrder 0\nTarget.ZOrder Position:=1",
            PlacedControl(type) + "\n" + PlacedControl(type, "Peer"), inspect: window =>
            {
                var controls = window.GetLogicalDescendants().OfType<Control>();
                order = (controls.Single(c => VBProps.GetName(c) == "Target").ZIndex,
                    controls.Single(c => VBProps.GetName(c) == "Peer").ZIndex);
            });
        run.Errors.Should().BeEmpty();
        order.Target.Should().BeLessThan(order.Peer);
    }

    [AvaloniaTheory]
    [MemberData(nameof(DragControls))]
    public void Intrinsic_control_Drag_binds_Action_and_keeps_its_positional_refusal(string type) =>
        CheckRefusal("Target.Drag Action:=F(1)", "Target.Drag 1", ["1"], PlacedControl(type));

    // With nothing dragged there's nothing to cancel (measured on each, the-members-every-control-has.md).
    [AvaloniaTheory]
    [MemberData(nameof(DragControls))]
    public void Intrinsic_control_Drag_cancels_nothing(string type)
    {
        var run = RunLoad("Target.Drag Action:=F(0)", PlacedControl(type));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0");
    }

    [AvaloniaFact]
    public void Data_Control_still_refuses_before_its_measured_methods_can_be_called()
    {
        Action load = () => RunLoad("Target.Move Top:=300, Left:=200\nTarget.ZOrder Position:=1\nTarget.Drag Action:=0",
            PlacedControl("Data"));
        load.Should().Throw<NotImplementedException>().WithMessage("HexIDE cannot create Target (VB.Data).");
    }

    [AvaloniaTheory]
    [InlineData("Modal:=0")]
    [InlineData("OwnerForm:=Form1, Modal:=0")]
    [InlineData("OwnerForm:=Form1")]
    public void Show_binds_its_names_and_passes_an_omitted_Modal(string arguments)
    {
        var run = RunLoad($"Form2.Show {arguments}\nDebug.Print Form2.Visible\nUnload Form2", secondForm: true);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("True");
    }

    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("Picture1")]
    public void PaintPicture_binds_all_names_in_any_order(string target)
    {
        CheckError($"""
            Dim p As Object
            {target}.PaintPicture Opcode:=F(9), Height2:=F(8), Width2:=F(7), Y2:=F(6), X2:=F(5), Height1:=F(4), Width1:=F(3), Y1:=F(2), X1:=F(1), Picture:=p
            """, $"Dim p As Object\n{target}.PaintPicture p, 1, 2, 3, 4, 5, 6, 7, 8, 9",
            ["1", "2", "3", "4", "5", "6", "7", "8", "9"]);
    }

    [AvaloniaTheory]
    [InlineData("Form1", "Height1", 4, ", , 4")]
    [InlineData("Picture1", "Height1", 4, ", , 4")]
    [InlineData("Form1", "Opcode", 9, ", , , , , , 9")]
    [InlineData("Picture1", "Opcode", 9, ", , , , , , 9")]
    public void PaintPicture_passes_optional_gaps_as_omitted(string target, string name, int value, string positional) =>
        CheckError($"Dim p As Object\n{target}.PaintPicture p, 0, 0, {name}:=F({value})",
            $"Dim p As Object\n{target}.PaintPicture p, 0, 0{positional}", [value.ToString(System.Globalization.CultureInfo.InvariantCulture)]);

    [AvaloniaTheory]
    [InlineData("Y:=F(2), X:=F(1), Flags:=F(0), DefaultMenu:=Menu1, Menu:=Menu1", "Menu1, 0, 1, 2, Menu1", "0,1,2")]
    [InlineData("X:=F(1), Y:=F(2), Menu:=Menu1", "Menu1, , 1, 2", "1,2")]
    [InlineData("Menu1, DefaultMenu:=Menu1", "Menu1, , , , Menu1", "")]
    public void PopupMenu_binds_names_and_passes_optional_gaps(string named, string positional, string trace) =>
        CheckRefusal("Form1.PopupMenu " + named, "Form1.PopupMenu " + positional,
            trace.Split(',', StringSplitOptions.RemoveEmptyEntries), """
               Begin VB.Menu Menu1
                  Caption = "Menu"
               End
            """);

    // PSet and Point readback: docs/vb6-fidelity-oracle/the-drawing-methods-line-pset-circle-cls-and-point.md.
    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("Picture1")]
    public void Point_binds_reordered_coordinates_and_reads_the_pixel(string target) => Check($"""
        {target}.ScaleMode = vbPixels
        {target}.PSet (2, 3), vbRed
        Debug.Print CStr({target}.Point(Y:=3, X:=2))
        """, "255");

    [AvaloniaTheory]
    [InlineData("Form1", "ScaleX", "Width")]
    [InlineData("Form1", "ScaleY", "Height")]
    [InlineData("Picture1", "ScaleY", "Height")]
    public void Scale_conversions_bind_all_three_names(string target, string method, string extent) =>
        Check($"Debug.Print CStr({target}.{method}(ToScale:=5, FromScale:=1, {extent}:=1440))", "1");

    [AvaloniaTheory]
    [InlineData("Form1.ScaleX(1440, ToScale:=5)")]
    [InlineData("Form1.ScaleX(1440, , 5)")]
    [InlineData("Form1.ScaleY(1440, ToScale:=5)")]
    [InlineData("Form1.ScaleY(1440, , 5)")]
    [InlineData("Picture1.ScaleY(1440, ToScale:=5)")]
    [InlineData("Picture1.ScaleY(1440, , 5)")]
    public void Scale_conversions_raise_448_for_optional_gaps(string expression) => CheckScaleGap(expression);

    [AvaloniaFact]
    public void Form_ZOrder_binds_Position_before_the_existing_execution_refusal() =>
        CheckRefusal("Form1.ZOrder Position:=F(0)", "Form1.ZOrder 0", ["0"]);

    [AvaloniaTheory]
    [InlineData("Target.Move Top:=100", "Argument not optional")]
    [InlineData("Target.Move 1, Foo:=1", "Named argument not found")]
    [InlineData("Target.Refresh Foo:=1", "Wrong number of arguments or invalid property assignment")]
    [InlineData("Target.SetFocus Foo:=1", "Wrong number of arguments or invalid property assignment")]
    [InlineData("Form1.Hide Foo:=1", "Wrong number of arguments or invalid property assignment")]
    [InlineData("Form1.Show Foo:=1", "Named argument not found")]
    [InlineData("Dim p As Object\nPicture1.PaintPicture Picture:=p", "Argument not optional")]
    [InlineData("Debug.Print Picture1.Point(X:=1)", "Argument not optional")]
    [InlineData("Picture1.Cls Foo:=1", "Wrong number of arguments or invalid property assignment")]
    [InlineData("Picture1.Circle X:=5, Y:=5, Radius:=3", "Syntax error")]
    [InlineData("Picture1.Line X1:=1, Y1:=1, X2:=5, Y2:=5", "Syntax error")]
    [InlineData("Picture1.PSet X:=1, Y:=1", "Syntax error")]
    public void Other_intrinsic_methods_report_measured_compile_errors(string statement, string message)
    {
        var run = RunLoad("On Error Resume Next\n" + statement + "\nDebug.Print \"continued\"", PlacedControl("CommandButton"));
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBCompileErrorException>()
            .Which.Message.Should().Contain(message);
        run.Printed.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("As Object")]
    [InlineData("As Variant")]
    [InlineData("As Control")]
    public void Newly_measured_control_still_refuses_late_bound_names(string declaration)
    {
        var run = RunLoad($"""
            Dim c {declaration}
            Set c = Target
            On Error Resume Next
            c.Move Left:=200, Top:=300
            Debug.Print Err.Number & "|" & Target.Left & "|" & Target.Top
            """, PlacedControl("CommandButton"));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("448|600|900");
    }

    [AvaloniaTheory]
    [InlineData("Target.Drag Action:=0")]
    [InlineData("Debug.Print Printer.ScaleX(Width:=1)")]
    public void Remaining_named_calls_report_7723(string statement)
    {
        var run = RunLoad(statement, PlacedControl("Shape"));
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain("#7723");
        run.Printed.Should().BeEmpty();
    }

    // #7584: `Form1.Move , 900` is "Argument not optional" in VB6 (docs/vb6-fidelity-oracle/a-forms-move.md).
    [AvaloniaTheory]
    [InlineData("Text1.Move , Top:=F(300)")]
    [InlineData("Form1.Move , Top:=F(300)")]
    [InlineData("List1.AddItem , Index:=F(0)")]
    [InlineData("Debug.Print Picture1.Point(, Y:=F(1))")]
    [InlineData("Debug.Print Picture1.ScaleY(, FromScale:=F(1), ToScale:=F(5))")]
    [InlineData("Form1.PopupMenu , Flags:=F(0)")]
    [InlineData("Picture1.PaintPicture , 0, 0, Opcode:=F(9)")]
    public void A_blank_does_not_supply_a_required_argument(string statement)
    {
        var run = RunLoad(statement);
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBCompileErrorException>()
            .Which.Message.Should().Contain("Argument not optional");
        run.Printed.Should().BeEmpty();
    }

    // ActiveControl is declared As Control, which takes no names (#4737, named-arguments.md).
    [AvaloniaTheory]
    [InlineData("Me.ActiveControl")]
    [InlineData("Screen.ActiveControl")]
    public void ActiveControl_takes_no_names(string receiver)
    {
        var run = RunLoad($"""
            End Sub
            Private Sub Form_Activate()
            Text1.SetFocus
            On Error Resume Next
            {receiver}.Move Top:=300, Left:=200
            Debug.Print Err.Number & "|" & Text1.Left & "|" & Text1.Top
            Err.Clear
            {receiver}.Move 200, 300
            Debug.Print Err.Number & "|" & Text1.Left & "|" & Text1.Top
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("448|120|600", "0|200|300");
    }

    [AvaloniaTheory]
    [InlineData("o.PaintPicture(Picture:=F(1), X1:=0, Y1:=0)")]
    [InlineData("o.Cls(Foo:=1)")]
    [InlineData("o.Refresh(Foo:=1)")]
    [InlineData("o.TextWidth(Str:=\"a\")")]
    public void A_late_bound_method_used_as_a_value_takes_no_names(string call) => Check($"""
        Dim o As Object, v As Variant
        Set o = Picture1
        On Error Resume Next
        v = {call}
        Debug.Print CStr(Err.Number)
        """, "448");

    [AvaloniaTheory]
    [InlineData("PaintPicture", "Opcode", 3, new[] { 3, 4, 5, 6, 7, 8 }, 10)]
    [InlineData("PaintPicture", "Height1", 3, new[] { 3 }, 5)]
    [InlineData("PopupMenu", "DefaultMenu", 1, new[] { 1, 2, 3 }, 5)]
    [InlineData("PopupMenu", "X", 1, new[] { 1 }, 3)]
    [InlineData("Show", "OwnerForm", 0, new[] { 0 }, 2)]
    public async System.Threading.Tasks.Task An_optional_gap_keeps_its_place_as_a_missing_argument(string member, string name,
        int positional, int[] missing, int length)
    {
        var target = member == "PaintPicture" ? (object)new VBPictureBox() : new Window();
        new ControlMethodParameters(target).TryGetParameters(member, out var names, out var required).Should().BeTrue();
        var args = Enumerable.Range(0, positional).Select(i => new CallArg(new Vb6Value((long)i), null))
            .Append(new CallArg(new Vb6Value(99L), null, Name: name)).ToList();

        var arranged = await NamedArguments.Arrange(args, names, i => i < required);

        arranged.Should().HaveCount(length);
        arranged[^1].Value.Value.Should().Be(99L);
        Enumerable.Range(0, length).Where(i => arranged[i].Value.IsMissing).Should().Equal(missing);
    }

    // Text is a TextBox's and a ComboBox's default member (a-control-where-a-value-is-wanted-is-its-default-member.md).
    [AvaloniaTheory]
    [InlineData("Clipboard.SetText Text1")]
    [InlineData("Clipboard.SetText Str:=Text1")]
    [InlineData("Clipboard.SetText Combo1")]
    public void SetText_reads_a_controls_default_member(string statement) => Check($"""
        Text1.Text = "hello"
        Combo1.Text = "hello"
        Clipboard.Clear
        {statement}
        Debug.Print Clipboard.GetText
        """, "hello");

    // Nothing for the picture is 91, by name as by place (#992). DrawingMethodsTests has the pixels.
    private static void CheckError(string named, string positional, string[] trace)
    {
        var expected = RunLoad(positional).Errors.Should().ContainSingle().Which.Should().BeOfType<VBRunTimeException>().Which;
        expected.Message.Should().Contain("91");
        var run = RunLoad(named);
        run.Printed.Should().Equal(trace);
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<VBRunTimeException>().Which.Message.Should().Be(expected.Message);
    }

    private static void CheckRefusal(string named, string positional, string[] trace, string controls = "")
    {
        var original = RunLoad(positional, controls);
        var expected = original.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which;
        var run = RunLoad(named, controls);
        run.Printed.Should().Equal(trace);
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>().Which.Message.Should().Be(expected.Message);
    }

    [AvaloniaTheory]
    [InlineData("As New Collection", "")]
    [InlineData("As Object", "Set c = New Collection")]
    [InlineData("As Variant", "Set c = New Collection")]
    public void Collection_keeps_its_named_statement_and_expression_calls(string declaration, string setup) => Check($"""
        Dim c {declaration}
        {setup}
        c.Add "a", "ka"
        c.Add "b", "kb", Before:=1
        c.Add Item:="c", Key:="kc"
        Debug.Print c.Item(Index:=1) & c.Item(Index:=2) & c.Item(Index:=3)
        Debug.Print CStr(Err.Number)
        """, "bac", "0");

    [AvaloniaTheory]
    [InlineData("As Object")]
    [InlineData("As Variant")]
    public void Late_bound_Collection_unknown_name_remains_448(string declaration) => Check($"""
        Dim c {declaration}
        Set c = New Collection
        On Error Resume Next
        c.Add Itemx:=1
        Debug.Print CStr(Err.Number)
        Debug.Print CStr(c.Count)
        """, "448", "0");
}
