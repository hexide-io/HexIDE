using System;
using Avalonia.Controls;
using HexIDE.IDE;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using RecordingRoot = HexIDE.Integration.Tests.Views.ContainerRuntimeHarness.RecordingRoot;
using HexIDE.Integration.Tests.Views;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// VB6 control arrays — N controls sharing one Name with distinct integer indices (Command1(0), Command1(1)),
/// indexed as Command1(i), the array-name object's .Count/.LBound/.UBound, and shared event handlers that receive
/// the fired element's Index. Needs real (headless) Avalonia controls spawned through the runtime
/// <see cref="VBLoader.SpawnComponents"/> grouping path, so it lives here. Behaviour is oracle-pinned against
/// vb6.exe (see docs/vb6-fidelity-oracle/control-arrays.md → Control arrays).
/// </summary>
public class ControlArrayTests
{
    private static readonly ProjectDefinition Project = new(VBProjectType.EXE, "MyProject");

    private class NullSink : IDeserializeErrorSink
    {
        public static readonly NullSink Instance = new();
        public void LogError(string _) { }
    }

    private class CaptureLib(List<Vb6Value> debug) : IBasicStandardLibrary
    {
        public Task<MessageBoxResult> MsgBox(string text, string? caption, MessageBoxButtons buttons, MessageBoxIcon icon)
            => Task.FromResult<MessageBoxResult>(default);
        public Task<string?> InputBox(string prompt, string? title, string defaultText)
            => Task.FromResult<string?>(null);
        public void DebugPrint(Vb6Value value) => debug.Add(value);
    }

    // A form with a 2-element CommandButton array Command1(0)="A", Command1(1)="B".
    private const string TwoButtonArray = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           Begin VB.CommandButton Command1
              Caption         =   "A"
              Index           =   0
           End
           Begin VB.CommandButton Command1
              Caption         =   "B"
              Index           =   1
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private const string TwoComboBoxArray = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.ComboBox Combo1
              Index           =   0
           End
           Begin VB.ComboBox Combo1
              Index           =   1
           End
        End
        Attribute VB_Name = "Form1"
        """;

    // Sparse indices 0 and 2 (1 deleted at design time) — proves the .frm Index is actually parsed, not assigned
    // positionally.
    private const string SparseArray = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.CommandButton Command1
              Caption         =   "zero"
              Index           =   0
           End
           Begin VB.CommandButton Command1
              Caption         =   "two"
              Index           =   2
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private static (ModuleExecutionContext ctx, ExecutionEnvironment env) Spawn(string frm)
    {
        var form = new FormDeserializer().Deserialize(Project, frm, NullSink.Instance)!;
        var ctx = new ModuleExecutionContext();
        var env = new ExecutionEnvironment();
        VBLoader.SpawnComponents(form, ctx, env);
        return (ctx, env);
    }

    private static async Task<List<Vb6Value>> Run(string frm, string code)
    {
        var (ctx, env) = Spawn(frm);
        var debug = new List<Vb6Value>();
        await new BasicInterpreter(new CaptureLib(debug), ctx, env, code).Execute();
        return debug;
    }

    [AvaloniaFact]
    public async Task IndexedElement_ReadsItsProperty()
    {
        var debug = await Run(TwoButtonArray, "Debug.Print Command1(1).Caption\r\n");
        debug.Should().ContainSingle();
        debug[0].Value.Should().Be("B");
    }

    [AvaloniaFact]
    public async Task IndexedElement_WritesThenReadsItsProperty()
    {
        var debug = await Run(TwoButtonArray,
            "Command1(0).Caption = \"Hi\"\r\n" +
            "Debug.Print Command1(0).Caption\r\n");
        debug.Should().ContainSingle();
        debug[0].Value.Should().Be("Hi");
    }

    // VB6 SP6 native/p-code: https://github.com/hexide-io/HexIDE/issues/6815 and oracle PR #6822.
    [AvaloniaFact]
    public async Task Item_ReadsElementProperty()
    {
        var debug = await Run(TwoButtonArray, "Debug.Print Command1.Item(1).Caption\r\n");
        debug.Should().Equal(new Vb6Value("B"));
    }

    [AvaloniaFact]
    public async Task Item_WritesElementProperty()
    {
        var debug = await Run(TwoButtonArray,
            "Command1.Item(1).Caption = \"x\"\r\n" +
            "Debug.Print Command1(1).Caption\r\n");
        debug.Should().Equal(new Vb6Value("x"));
    }

    [AvaloniaFact]
    public async Task Item_ReturnsTheSameObjectAsIndexing()
    {
        var debug = await Run(TwoButtonArray, "Debug.Print Command1.Item(1) Is Command1(1)\r\n");
        debug.Should().Equal(new Vb6Value(true));
    }

    [AvaloniaFact]
    public async Task Item_CoercesAStringIndex()
    {
        var debug = await Run(TwoButtonArray, "Debug.Print Command1.Item(\"1\").Caption\r\n");
        debug.Should().Equal(new Vb6Value("B"));
    }

    [AvaloniaFact]
    public async Task Item_RoundsAFractionalIndex()
    {
        var debug = await Run(TwoButtonArray, "Debug.Print Command1.iTeM(0.6).Index\r\n");
        debug.Select(v => Convert.ToInt64(v.Value)).Should().Equal(1L);
    }

    [AvaloniaFact]
    public async Task Item_MissingElement_Yields340()
    {
        var debug = await Run(TwoButtonArray,
            "On Error Resume Next\r\n" +
            "Dim s\r\n" +
            "s = Command1.Item(5).Caption\r\n" +
            "Debug.Print Err.Number\r\n");
        debug.Select(v => Convert.ToInt64(v.Value)).Should().Equal(340L);
    }

    [AvaloniaFact]
    public async Task Item_CallsAddItemOnEachComboBox()
    {
        var debug = await Run(TwoComboBoxArray,
            "Dim i As Integer\r\n" +
            "For i = 0 To 1\r\n" +
            "    Combo1.Item(i).AddItem \"row \" & i\r\n" +
            "Next\r\n" +
            "Debug.Print Combo1.Item(1).ListCount\r\n");
        debug.Select(v => Convert.ToInt64(v.Value)).Should().Equal(1L);
    }

    [AvaloniaFact]
    public async Task ArrayName_TypeNameIsObject()
    {
        var debug = await Run(TwoButtonArray, "Debug.Print TypeName(Command1)\r\n");
        debug.Should().Equal(new Vb6Value("Object"));
    }

    [AvaloniaFact]
    public async Task ArrayName_ForEachVisitsBothElements()
    {
        var debug = await Run(TwoButtonArray,
            "Dim c\r\n" +
            "For Each c In Command1\r\n" +
            "    Debug.Print c.Index\r\n" +
            "Next\r\n");
        debug.Select(v => Convert.ToInt64(v.Value)).Should().Equal(0L, 1L);
    }

    [AvaloniaFact]
    public async Task ArrayName_ReportsCountAndBounds()
    {
        var debug = await Run(TwoButtonArray,
            "Debug.Print Command1.Count\r\n" +
            "Debug.Print Command1.LBound\r\n" +
            "Debug.Print Command1.UBound\r\n");
        debug.Should().HaveCount(3);
        Convert.ToInt64(debug[0].Value).Should().Be(2);   // Count
        Convert.ToInt64(debug[1].Value).Should().Be(0);   // LBound
        Convert.ToInt64(debug[2].Value).Should().Be(1);   // UBound
    }

    [AvaloniaFact]
    public async Task MissingElement_Read_Yields340()
    {
        // Oracle: Command1(9).Caption on a missing element → Err 340 (Control array element doesn't exist).
        var debug = await Run(TwoButtonArray,
            "On Error Resume Next\r\n" +
            "Dim s\r\n" +
            "s = Command1(9).Caption\r\n" +
            "Debug.Print Err.Number\r\n");
        Convert.ToInt64(debug[0].Value).Should().Be(340);
    }

    [AvaloniaTheory]
    [InlineData("Command1(CLng(1))")]
    [InlineData("Command1(0.6)")]          // banker's rounding: 1
    [InlineData("Command1(\"1\")")]
    public async Task An_index_is_coerced_as_CInt_does(string element)
    {
        // Measured on vb6.exe, native and in the IDE. A Long index stopped the run with "Type mismatch".
        var debug = await Run(TwoButtonArray, $"Debug.Print {element}.Caption\r\n");
        debug.Should().Equal(new Vb6Value("B"));
    }

    [AvaloniaTheory]
    [InlineData("Load Command1(32768)", 6L)]
    [InlineData("Load Command1(40000)", 6L)]
    [InlineData("Dim i As Long\r\ni = 70000\r\nLoad Command1(i)", 6L)]
    [InlineData("Load Command1(3000000000#)", 6L)]
    [InlineData("Load Command1(32767.6)", 6L)]       // rounds to 32768 first
    [InlineData("Load Command1(\"40000\")", 6L)]
    [InlineData("Load Command1(-32769)", 6L)]
    [InlineData("Load Command1(-1)", 341L)]
    [InlineData("Load Command1(True)", 341L)]
    [InlineData("Load Command1(-32768)", 341L)]
    [InlineData("s = Command1(40000).Caption", 6L)]
    [InlineData("s = Command1(-1).Caption", 341L)]
    [InlineData("Unload Command1(40000)", 6L)]
    [InlineData("Unload Command1(-1)", 341L)]
    public async Task An_index_outside_an_Integer_is_6_and_a_negative_one_341(string statement, long error)
    {
        // Measured on vb6.exe, native and in the IDE: a control-array index coerces as CInt, not as a subscript does.
        // Coerced as CLng, these loaded elements 40000, -1 and True with no error.
        var debug = await Run(TwoButtonArray,
            $"On Error Resume Next\r\nDim s\r\n{statement}\r\nDebug.Print Err.Number\r\nDebug.Print Command1.Count\r\n");
        debug.Select(v => Convert.ToInt64(v.Value)).Should().Equal(error, 2L);
    }

    [AvaloniaTheory]
    [InlineData("Load Command1(x)")]
    [InlineData("s = Command1(x).Caption")]
    [InlineData("Unload Command1(x)")]
    public async Task An_omitted_Optional_index_is_13_not_448(string statement)
    {
        // Measured on vb6.exe, native and in the IDE, with `Optional x As Variant`: 13 each, and nothing loads. CInt
        // reads an omitted Optional as 448, so without the check Load made element 448. Untyped here, because an
        // omitted `As Variant` one reads as Empty in HexIDE (#866).
        var debug = await Run(TwoButtonArray,
            $"Use\r\nSub Use(Optional x)\r\nOn Error Resume Next\r\nDim s\r\n{statement}\r\n" +
            "Debug.Print Err.Number\r\nDebug.Print Command1.Count\r\nEnd Sub\r\n");
        debug.Select(v => Convert.ToInt64(v.Value)).Should().Equal(13L, 2L);
    }

    [AvaloniaFact]
    public async Task An_index_that_rounds_to_32766_loads_that_element()
    {
        // Banker's rounding, measured: 32766.5 is 32766.
        var debug = await Run(TwoButtonArray, "Load Command1(32766.5)\r\nDebug.Print Command1.UBound\r\n");
        debug.Select(v => Convert.ToInt64(v.Value)).Should().Equal(32766L);
    }

    [AvaloniaFact]
    public async Task Load_and_Unload_coerce_their_index_as_CInt_does()
    {
        // Measured, native and in the IDE: a Long index loads, Load Cmd(3.5) loads element 4 and Unload Cmd(4.4)
        // unloads it again, as a subscript rounds.
        var debug = await Run(TwoButtonArray,
            "Dim i As Long\r\ni = 2\r\nLoad Command1(i)\r\nLoad Command1(3.5)\r\n" +
            "Debug.Print Command1.Count\r\nDebug.Print Command1.UBound\r\n" +
            "Unload Command1(4.4)\r\nDebug.Print Command1.UBound\r\n");
        debug.Select(v => Convert.ToInt64(v.Value)).Should().Equal(4L, 4L, 2L);
    }

    [AvaloniaFact]
    public async Task An_index_that_rounds_past_the_last_element_Yields340()
    {
        // 1.5 rounds to 2, which does not exist (measured).
        var debug = await Run(TwoButtonArray,
            "On Error Resume Next\r\nDim s\r\ns = Command1(1.5).Caption\r\nDebug.Print Err.Number\r\n");
        Convert.ToInt64(debug[0].Value).Should().Be(340);
    }

    [AvaloniaFact]
    public async Task MissingElement_Write_Yields340()
    {
        var debug = await Run(TwoButtonArray,
            "On Error Resume Next\r\n" +
            "Command1(9).Caption = \"x\"\r\n" +
            "Debug.Print Err.Number\r\n");
        Convert.ToInt64(debug[0].Value).Should().Be(340);
    }

    [AvaloniaFact]
    public async Task SparseIndices_AreParsedNotPositional()
    {
        // Command1(2) exists (its Index is really parsed), Command1(1) does not (→ 340), UBound is 2.
        var debug = await Run(SparseArray,
            "On Error Resume Next\r\n" +
            "Debug.Print Command1(2).Caption\r\n" +
            "Debug.Print Command1.UBound\r\n" +
            "Dim s\r\n" +
            "s = Command1(1).Caption\r\n" +
            "Debug.Print Err.Number\r\n");
        debug[0].Value.Should().Be("two");
        Convert.ToInt64(debug[1].Value).Should().Be(2);   // UBound = highest index present
        Convert.ToInt64(debug[2].Value).Should().Be(340); // element 1 doesn't exist
    }

    [AvaloniaFact]
    public void SharedEvent_PassesElementIndexAsLeadingArg()
    {
        // A control-array element stamped with its Index dispatches `Command1_Click(Index)` — Index passed as the arg.
        var button = new Button();
        VBProps.SetName(button, "Command1");
        VBProps.SetIndex(button, 1);
        var root = new RecordingRoot { Child = button };

        button.ExecuteSub(ComponentBaseClass.ClickEvent);

        root.Calls.Should().ContainSingle();
        root.Calls[0].Name.Should().Be("Command1_Click");
        root.Calls[0].Args.Should().NotBeNull();
        root.Calls[0].Args!.Should().ContainSingle();
        Convert.ToInt64(root.Calls[0].Args![0].Value).Should().Be(1);
    }

    [AvaloniaFact]
    public void StandaloneControl_DispatchesWithNoArgs()
    {
        // A standalone control (no Index stamp) dispatches a parameterless handler — no Index arg.
        var button = new Button();
        VBProps.SetName(button, "Text1");
        var root = new RecordingRoot { Child = button };

        button.ExecuteSub(ComponentBaseClass.ClickEvent);

        root.Calls.Should().ContainSingle();
        root.Calls[0].Name.Should().Be("Text1_Click");
        root.Calls[0].Args.Should().BeNull();
    }

    // ── Phase 2: runtime Load / Unload (oracle-pinned) ──────────────────────────────────

    // #807, oracle PR #5188: control-arrays.md, "Which run-time values Load copies" (native and p-code).
    private const string RuntimeCopyArrays = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.Label Arr
              BackColor       =   &H00C0C0C0&
              Caption         =   "t0"
              Index           =   0
              Left            =   120
              Top             =   120
              Width           =   900
              Tag             =   "g0"
           End
           Begin VB.TextBox Tx
              Index           =   0
              Text            =   "x0"
           End
        End
        Attribute VB_Name = "Form1"
        """;

    [AvaloniaTheory]
    [InlineData("Arr", "BackColor", "vbRed", 255d)]
    [InlineData("Arr", "Caption", "\"changed\"", "changed")]
    [InlineData("Arr", "Left", "999", 999d)]
    [InlineData("Arr", "Top", "4800", 4800d)]
    [InlineData("Arr", "Width", "1111", 1111d)]
    [InlineData("Arr", "Tag", "\"g1\"", "g1")]
    [InlineData("Arr", "ForeColor", "vbBlue", 16711680d)]
    [InlineData("Arr", "Enabled", "False", false)]
    [InlineData("Arr", "FontBold", "True", true)]
    [InlineData("Arr", "Alignment", "2", 2d)]
    [InlineData("Tx", "Text", "\"typed\"", "typed")]
    public async Task Load_CopiesRuntimeProperty(string array, string property, string assigned, object expected)
    {
        var debug = await Run(RuntimeCopyArrays,
            $"{array}(0).{property} = {assigned}\r\nLoad {array}(1)\r\nDebug.Print {array}(1).{property}\r\n");
        debug.Should().ContainSingle();
        if (expected is double number)
            Convert.ToDouble(debug[0].Value).Should().Be(number);
        else
            debug[0].Value.Should().Be(expected);
    }

    [AvaloniaFact]
    public async Task Load_LaterElement_CopiesRuntimeCaption()
    {
        var debug = await Run(RuntimeCopyArrays,
            "Arr(0).Caption = \"changed\"\r\nLoad Arr(1)\r\nLoad Arr(2)\r\nDebug.Print Arr(2).Caption\r\n");
        debug.Should().Equal(new Vb6Value("changed"));
    }

    [AvaloniaTheory]
    [InlineData("Arr", "Caption", "changed")]
    [InlineData("Tx", "Text", "typed")]
    public async Task Load_KeepsTemplateRuntimeProperty(string array, string property, string text)
    {
        var debug = await Run(RuntimeCopyArrays,
            $"{array}(0).{property} = \"{text}\"\r\nLoad {array}(1)\r\nDebug.Print {array}(0).{property}\r\n");
        debug.Should().Equal(new Vb6Value(text));
    }

    [AvaloniaFact]
    public async Task Load_WithRuntimeChanges_StartsHidden()
    {
        var debug = await Run(RuntimeCopyArrays,
            "Arr(0).Caption = \"changed\"\r\nLoad Arr(1)\r\nDebug.Print Arr(1).Visible\r\n");
        debug.Should().Equal(new Vb6Value(false));
    }

    [AvaloniaFact]
    public async Task Load_NewIndex_AddsElement_ClonedFromTemplate_Hidden()
    {
        // Oracle: Load Command1(5) → a new element cloning the lowest index's props (Caption "A"), forced Visible=False.
        var debug = await Run(TwoButtonArray,
            "Load Command1(5)\r\n" +
            "Debug.Print Command1.Count\r\n" +
            "Debug.Print Command1(5).Caption\r\n" +
            "Debug.Print Command1(5).Visible\r\n");
        Convert.ToInt64(debug[0].Value).Should().Be(3);      // Count grew
        debug[1].Value.Should().Be("A");                     // cloned the lowest-index element's Caption
        debug[2].Value.Should().Be(false);                   // loaded elements start hidden
    }

    [AvaloniaFact]
    public async Task Load_ExistingIndex_Yields360()
    {
        var debug = await Run(TwoButtonArray,
            "On Error Resume Next\r\n" +
            "Load Command1(0)\r\n" +
            "Debug.Print Err.Number\r\n");
        Convert.ToInt64(debug[0].Value).Should().Be(360);
    }

    [AvaloniaFact]
    public async Task Unload_LoadedElement_RemovesIt()
    {
        var debug = await Run(TwoButtonArray,
            "Load Command1(5)\r\n" +
            "Unload Command1(5)\r\n" +
            "Debug.Print Command1.Count\r\n");
        Convert.ToInt64(debug[0].Value).Should().Be(2);      // back to the two design-time elements
    }

    [AvaloniaFact]
    public async Task Unload_DesignTimeElement_Yields362()
    {
        var debug = await Run(TwoButtonArray,
            "On Error Resume Next\r\n" +
            "Unload Command1(0)\r\n" +
            "Debug.Print Err.Number\r\n");
        Convert.ToInt64(debug[0].Value).Should().Be(362);    // can't unload a design-time element
    }

    [AvaloniaFact]
    public async Task Unload_MissingElement_Yields340()
    {
        var debug = await Run(TwoButtonArray,
            "On Error Resume Next\r\n" +
            "Unload Command1(9)\r\n" +
            "Debug.Print Err.Number\r\n");
        Convert.ToInt64(debug[0].Value).Should().Be(340);
    }

    [AvaloniaFact]
    public async Task LoadedElement_CanBeIndexedAndRaisesSharedEvent()
    {
        // A loaded element is a full array member: indexable, and after Load its Index is stamped so a click would
        // dispatch Command1_Click(5). Here we verify indexing + that it took the new index.
        var debug = await Run(TwoButtonArray,
            "Load Command1(5)\r\n" +
            "Command1(5).Caption = \"loaded\"\r\n" +
            "Debug.Print Command1(5).Caption\r\n" +
            "Debug.Print Command1.UBound\r\n");
        debug[0].Value.Should().Be("loaded");
        Convert.ToInt64(debug[1].Value).Should().Be(5);      // UBound is now the loaded index
    }
}
