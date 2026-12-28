using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 native and p-code, https://github.com/hexide-io/HexIDE/issues/7880.
public class InBoxTabOrderTests
{
    private const string TreeView = "MSComctlLib.TreeView";
    private const string Toolbar = "MSComctlLib.Toolbar";
    private const string TabStrip = "MSComctlLib.TabStrip";
    private const string FormHeader = "VERSION 5.00\nBegin VB.Form Form1\nClientWidth = 6000\nClientHeight = 4800\n";
    private const string FormFooter = "End\nAttribute VB_Name = \"Form1\"\n";
    private const string PlacedArrayIndices =
        "Lbl(0).TabIndex & \" \" & Cmd(0).TabIndex & \" \" & Fra(0).TabIndex & \" \" & " +
        "Chk(0).TabIndex & \" \" & Lst(0).TabIndex & \" \" & Tvw(0).TabIndex & \" \" & Text1.TabIndex";
    private const string LoadArrays = """
        Load Lbl(1)
        Load Cmd(1)
        Load Fra(1)
        Load Chk(1)
        Load Lst(1)
        Load Tvw(1)
        """;

    private static string ArrayForm() => FormHeader
        + Block("VB.Label", "Lbl", 0, "Index = 0")
        + Block("VB.CommandButton", "Cmd", 1, "Index = 0")
        + Block("VB.Frame", "Fra", 2, "Index = 0")
        + Block("VB.CheckBox", "Chk", 3, "Index = 0")
        + Block("VB.ListBox", "Lst", 4, "Index = 0")
        + Block(TreeView, "Tvw", 5, "Index = 0")
        + Block("VB.TextBox", "Text1", 6)
        + FormFooter;

    private static string Block(string type, string name, int tab, string extra = "") =>
        UserControlKeyTests.Block(type, name, tab, extra: type == TabStrip
            ? extra + "\n_ExtentX = 2117\n_ExtentY = 662\n_Version = 393216"
            : extra);

    private static string MixedBlocks(string firstType) =>
        Block(firstType, "First", 0)
        + Block("VB.TextBox", "Text1", 1)
        + Block(Toolbar, "Bar1", 2)
        + Block("VB.TextBox", "Text2", 3)
        + Block("VB.TextBox", "Text3", 4, "Index = 0")
        + Block("VB.CommandButton", "Command1", 5);

    // VB6 always writes the line. HexIDE's own designer left it out for a ListView, and so may a form written by hand.
    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("Text2.TabIndex = Text2.TabIndex")]
    public async Task A_control_with_no_TabIndex_line_comes_after_the_others(string line)
    {
        var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn(FormHeader
            + "Begin MSComctlLib.ListView ListView1\nHeight = 375\nWidth = 1200\nTop = 1800\nLeft = 120\nEnd\n"
            + Block("VB.TextBox", "Text1", 0) + Block("VB.TextBox", "Text2", 1) + Block("VB.CommandButton", "Command1", 2) + FormFooter);
        await ContainerRuntimeHarness.Run(ctx, env, line + "\r\n");

        new[] { "Text1", "Text2", "Command1", "ListView1" }
            .Select(name => KeyboardNavigation.GetTabIndex(ContainerRuntimeHarness.Child(canvas, name))).Should().Equal(0, 1, 2, 3);
    }

    private static readonly string[] Statements =
    [
        "Text2.TabIndex = Text2.TabIndex",
        "Text2.TabIndex = 1",
        "Load Text3(1)",
        "Text3(1).TabIndex = Text3(1).TabIndex",
        "Command1.TabIndex = 0",
        "Command1.TabIndex = 99",
        "Bar1.TabIndex = 0",
        "Unload Text3(1)",
    ];

    [AvaloniaTheory]
    [InlineData(0, "0 1 2 3 4 5")]
    [InlineData(1, "0 1 2 3 4 5")]
    [InlineData(2, "0 2 3 1 4 5")]
    [InlineData(3, "0 2 3 1 4 5 6")]
    [InlineData(4, "0 2 3 1 4 5 6")]
    [InlineData(5, "1 3 4 2 5 0 6")]
    [InlineData(6, "0 2 3 1 4 6 5")]
    [InlineData(7, "1 3 0 2 4 6 5")]
    [InlineData(8, "1 3 0 2 4 5")]
    public Task TreeView_form_keeps_one_tab_order(int step, string expected) =>
        CheckOrder(TreeView, step, expected);

    // #7880 infers the first three rows for these controls from the TreeView probe and the saved TabIndex lines.
    [AvaloniaTheory]
    [InlineData("MSComctlLib.ListView", 0, "0 1 2 3 4 5")]
    [InlineData("MSComctlLib.ListView", 1, "0 1 2 3 4 5")]
    [InlineData("MSComctlLib.ListView", 2, "0 2 3 1 4 5")]
    [InlineData(TabStrip, 0, "0 1 2 3 4 5")]
    [InlineData(TabStrip, 1, "0 1 2 3 4 5")]
    [InlineData(TabStrip, 2, "0 2 3 1 4 5")]
    [InlineData("RichTextLib.RichTextBox", 0, "0 1 2 3 4 5")]
    [InlineData("RichTextLib.RichTextBox", 1, "0 1 2 3 4 5")]
    [InlineData("RichTextLib.RichTextBox", 2, "0 2 3 1 4 5")]
    [InlineData("MSFlexGridLib.MSFlexGrid", 0, "0 1 2 3 4 5")]
    [InlineData("MSFlexGridLib.MSFlexGrid", 1, "0 1 2 3 4 5")]
    [InlineData("MSFlexGridLib.MSFlexGrid", 2, "0 2 3 1 4 5")]
    public Task Other_in_box_controls_take_their_place_in_tab_order(string firstType, int step, string expected) =>
        CheckOrder(firstType, step, expected);

    private static async Task CheckOrder(string firstType, int step, string expected)
    {
        var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn(FormHeader + MixedBlocks(firstType) + FormFooter);
        if (step != 0)
            await ContainerRuntimeHarness.Run(ctx, env, string.Join("\r\n", Statements.Take(step)) + "\r\n");

        var controls = new[] { "First", "Text1", "Bar1", "Text2", "Text3", "Command1" }
            .Select(name => ContainerRuntimeHarness.Child(canvas, name));
        var order = controls.Select(KeyboardNavigation.GetTabIndex).ToList();
        var loaded = canvas.Children.SingleOrDefault(c => VBProps.GetName(c) == "Text3" && VBProps.GetIndex(c) == 1);
        if (loaded is not null)
            order.Add(KeyboardNavigation.GetTabIndex(loaded));
        string.Join(" ", order).Should().Be(expected);
    }

    // The two places exercise #7880's shared order. See corpus/inbox-controls/{saved,pending} for the saved
    // fields and docs/vb6-fidelity-oracle/the-ole-container-the-data-control-and-two-controls-with-one-name.md for OLE.
    [AvaloniaTheory]
    [InlineData(Toolbar)]
    [InlineData(TreeView)]
    [InlineData("MSComctlLib.ListView")]
    [InlineData(TabStrip)]
    [InlineData("MSComctlLib.ProgressBar")]
    [InlineData("MSComctlLib.StatusBar")]
    [InlineData("MSComctlLib.Slider")]
    [InlineData("MSComCtl2.UpDown")]
    [InlineData("MSComCtl2.FlatScrollBar")]
    [InlineData("RichTextLib.RichTextBox")]
    [InlineData("MSMask.MaskEdBox")]
    [InlineData("MSFlexGridLib.MSFlexGrid")]
    [InlineData("MSComCtl2.MonthView")]
    [InlineData("MSComCtl2.DTPicker")]
    [InlineData("MSComCtl2.Animation")]
    [InlineData("TabDlg.SSTab")]
    [InlineData("VB.OLE")]
    public async Task Saved_TabIndex_is_readable_and_moves_through_an_Object_reference(string type)
    {
        // The minimal blocks omit the saved MaskEdBox PromptChar (#1098) and DTPicker Format (#1094)
        // that still prevent the corpus forms from loading.
        var source = FormHeader + Block("VB.TextBox", "Text1", 0) + Block(type, "Subject", 1) + FormFooter;
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(source);
        await CheckTabIndex(ctx, env);
    }

    [AvaloniaFact]
    public async Task ImageCombo_model_loads_and_exposes_its_TabIndex()
    {
        // The saved-property loader exists, but F5 still refuses ImageCombo pending drawing and input (#1092).
        var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn(FormHeader + Block("VB.TextBox", "Text1", 0) + FormFooter);
        var (saved, _) = new VbFrmFormatDeserializer().Deserialize(Block("MSComctlLib.ImageCombo", "Subject", 1));
        var combo = new VBImageCombo(new EventPump(), () => Task.CompletedTask);
        combo.Load(saved);
        FormControls.TryOf(ContainerRuntimeHarness.Child(canvas, "Text1"), out var form).Should().BeTrue();
        form!.Loaded(combo);
        ctx.AllocNamedControl(env, "Subject", new Vb6Value((Control)combo));

        await CheckTabIndex(ctx, env);
    }

    private static async Task CheckTabIndex(ModuleExecutionContext ctx, ExecutionEnvironment env)
    {
        var printed = await ContainerRuntimeHarness.Run(ctx, env, """
            Dim member As Object
            Set member = Subject
            Debug.Print Subject.TabIndex, member.TabIndex
            member.TabIndex = 0
            Debug.Print Subject.TabIndex, Text1.TabIndex
            Subject.TabIndex = 1
            Debug.Print member.TabIndex, Text1.TabIndex
            """);

        printed.Select(v => v.Value).Should().Equal(1, 1, 0, 1, 1, 0);
    }

    // #7880 round 2 measures the same moves and removal for all four ProgIDs on VB6 SP6.
    [AvaloniaTheory]
    [InlineData("VB.TextBox")]
    [InlineData("VB.Label")]
    [InlineData("VB.CommandButton")]
    [InlineData("MSComctlLib.TreeCtrl.2")]
    public void Added_control_moves_in_the_forms_tab_order_and_removal_closes_its_gap(string progId)
    {
        const string others = "Lbl(0).TabIndex & \" \" & Cmd(0).TabIndex & \" \" & Fra(0).TabIndex & \" \" & Text1.TabIndex & \" \" & Tvw(1).TabIndex";
        const string order = "added.TabIndex & \" \" & " + others;
        var (printed, errors) = ControlsAddTests.Run($"""
            {LoadArrays}
            Unload Lbl(1)
            Debug.Print {others}
            Dim added As Object
            Set added = Controls.Add("{progId}", "Added")
            Debug.Print {order}
            added.TabIndex = 0
            Debug.Print {order}
            added.TabIndex = 99
            Debug.Print {order}
            added.TabIndex = 2
            Debug.Print {order}
            Text1.TabIndex = 0
            Debug.Print {order}
            Controls.Remove "Added"
            Debug.Print {others}
            """, "", ArrayForm());

        errors.Should().BeEmpty();
        printed.Should().Equal("0 1 2 6 11", "12 0 1 2 6 11", "0 1 2 3 7 12", "12 0 1 2 6 11",
            "2 0 1 3 7 12", "3 1 2 4 0 12", "1 2 3 0 11");
    }

    [AvaloniaFact]
    public void A_TextBox_added_inside_a_Frame_appends_to_the_forms_order()
    {
        var (printed, errors) = ControlsAddTests.Run($"""
            {LoadArrays}
            Unload Lbl(1)
            Dim added As Object
            Set added = Controls.Add("VB.TextBox", "Inside", Fra(0))
            Debug.Print CStr(added.TabIndex)
            """, "", ArrayForm());

        errors.Should().BeEmpty();
        printed.Should().Equal("12");
    }

    [AvaloniaFact]
    public void A_negative_TabIndex_leaves_the_order_unchanged()
    {
        var (printed, errors) = ControlsAddTests.Run($"""
            {LoadArrays}
            Unload Lbl(1)
            Dim added As Object
            Set added = Controls.Add("VB.TextBox", "Added")
            On Error Resume Next
            Text1.TabIndex = -1
            Debug.Print CStr(Err.Number)
            Debug.Print {PlacedArrayIndices} & " " & Cmd(1).TabIndex & " " & Fra(1).TabIndex & " " & Chk(1).TabIndex & " " & Lst(1).TabIndex & " " & Tvw(1).TabIndex & " " & added.TabIndex
            """, "", ArrayForm());

        errors.Should().BeEmpty();
        printed.Should().Equal("380", "0 1 2 3 4 5 6 7 8 9 10 11 12");
    }

    [AvaloniaFact]
    public void Loading_indexed_arrays_appends_each_kind_and_unloading_closes_the_gap()
    {
        const string remaining = "Cmd(1).TabIndex & \" \" & Fra(1).TabIndex & \" \" & Chk(1).TabIndex & \" \" & Lst(1).TabIndex & \" \" & Tvw(1).TabIndex";
        var (printed, errors) = ControlsAddTests.Run($"""
            {LoadArrays}
            Debug.Print {PlacedArrayIndices}
            Debug.Print Lbl(1).TabIndex & " " & {remaining}
            Unload Lbl(1)
            Debug.Print {PlacedArrayIndices}
            Debug.Print {remaining}
            """, "", ArrayForm());

        errors.Should().BeEmpty();
        printed.Should().Equal("0 1 2 3 4 5 6", "7 8 9 10 11 12", "0 1 2 3 4 5 6", "7 8 9 10 11");
    }

    [AvaloniaFact]
    public void Tab_follows_the_saved_form_order()
    {
        var (canvas, window, _, _) = ContainerRuntimeHarness.Laid(FormHeader + MixedBlocks(TreeView) + FormFooter);
        try
        {
            ContainerRuntimeHarness.Child(canvas, "Text1").Focus().Should().BeTrue();
            foreach (var name in new[] { "Text2", "Text3", "Command1", "First", "Text1" })
            {
                window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
                window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.None, null);
                window.FocusManager!.GetFocusedElement().Should().Be(ContainerRuntimeHarness.Child(canvas, name));
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_form_with_a_UserControl_keeps_its_initial_focus_and_Tab_stops()
    {
        using var run = new UserControlKeyTests.Run("", blocks: Block("VB.TextBox", "Text1", 0)
            + Block("P.Dial", "uc1", 1) + Block(TreeView, "First", 2)
            + Block("VB.CommandButton", "Command1", 3), activate: true);
        run.Named("Text1").IsFocused.Should().BeTrue();
        // VB6 SP6, 2026-12-23: Tab stopped at a TreeView and at each other in-box control, in the order of their TabIndex.
        foreach (var name in new[] { "uc1", "First", "Command1", "Text1" })
        {
            run.Key(Key.Tab);
            run.Named(name).IsFocused.Should().BeTrue($"Tab should focus {name}");
        }
    }

    [AvaloniaFact]
    public void A_UserControl_reached_by_Tab_keeps_its_saved_place()
    {
        // #7880 round 2: with the TreeView left out of the places, Command1 moved into its gap.
        using var run = new UserControlKeyTests.Run("", blocks: Block("VB.TextBox", "Text1", 0)
            + Block(TreeView, "First", 1) + Block("VB.CommandButton", "Command1", 3)
            + Block("P.Dial", "uc1", 2), activate: true);

        run.Named("Text1").IsFocused.Should().BeTrue();
        run.Key(Key.Tab);
        run.Named("First").IsFocused.Should().BeTrue();
        run.Key(Key.Tab);
        run.Named("uc1").IsFocused.Should().BeTrue();
        run.Key(Key.Tab);
        run.Named("Command1").IsFocused.Should().BeTrue();
    }
}
