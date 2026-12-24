using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Assigning to a control property converts the right-hand side to the property's type, as VB6 does (#768)
/// (`Label1.Caption = 5` stores "5"). Before, anything but the property's exact CLR type threw a plain
/// exception, which the event dispatch swallowed, so the handler stopped there without a word.
///
/// <para>
/// The expectations are <c>vb6.exe</c> output, recorded under <i>Assigning to a control property</i> in
/// <c>docs/vb6-fidelity-oracle/assigning-to-a-control-property.md</c>: a real form, each assignment under <c>On Error Resume Next</c>, the value
/// read back and <c>Err.Number</c> logged. Each case resets the property first, so a refused assignment shows as
/// the reset value unchanged. The oracle machine is en-GB, and every case runs in that locale.
/// </para>
///
/// <para>
/// Not every case runs on the control it was measured on:
/// <list type="bullet">
/// <item>the OLE colour range was measured on <c>Label1.BackColor</c>, and pinned on <c>Text1</c>; the system colours
/// past <c>&amp;H18</c> and the hex strings were measured on <c>Text1</c> itself;</item>
/// <item>a colour's read-back as a Long was measured on <c>Text1</c>, and the copies here read it from a
/// PictureBox, a Label and a TextBox;</item>
/// <item><c>ListIndex</c> was measured on a ListBox and a ComboBox, as here.</item>
/// </list>
/// The refusals that name an issue pin HexIDE's behaviour. The two <c>Tag</c> idioms check that comparison and
/// arithmetic still work with <c>Tag</c> stored as a String (#7539).
/// </para>
///
/// <para>
/// Left out on purpose, because HexIDE does not match VB6 there yet:
/// <list type="bullet">
/// <item>a string with a comma (<c>Left = "1,5"</c> is 15 in VB6, the comma read as a thousands separator, #770);</item>
/// <item>a hex string past 16 bits (<c>BackColor = "&amp;H8000000F"</c> is a system colour in VB6, an Overflow here, #788);</item>
/// <item><c>Left</c> rounding to whole twips, which belongs to HexIDE's unit model.</item>
/// </list>
/// A case pinned here at HexIDE's answer would certify the divergence.
/// </para>
/// </summary>
public class PropertyAssignmentTests
{
    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption         =   "Form1"
           Begin VB.HScrollBar HScroll2
              Left            =   120
              Top             =   2700
              Width           =   2000
              Height          =   255
              Min             =   100
              Max             =   0
              Value           =   100
           End
           Begin VB.HScrollBar HScroll1
              Left            =   120
              Top             =   2400
              Width           =   2000
              Height          =   255
              Max             =   100
           End
           Begin VB.Timer Timer1
              Enabled         =   0   'False
              Interval        =   500
              Left            =   3600
              Top             =   2400
           End
           Begin VB.CheckBox Check1
              Caption         =   "Check1"
              Left            =   120
              Top             =   1800
              Width           =   1215
              Height          =   375
           End
           Begin VB.CommandButton Command1
              Caption         =   "Command1"
              Left            =   120
              Top             =   1200
              Width           =   1215
              Height          =   495
           End
           Begin VB.TextBox Text1
              Text            =   "Text1"
              Left            =   120
              Top             =   600
              Width           =   1215
              Height          =   375
           End
           Begin VB.ComboBox Combo1
              Left            =   2400
              Top             =   2300
              Width           =   1815
              Height          =   315
           End
           Begin VB.ListBox List2
              Left            =   4000
              Top             =   1200
              Width           =   1815
              Height          =   645
           End
           Begin VB.ListBox List1
              Left            =   4000
              Top             =   120
              Width           =   1815
              Height          =   645
           End
           Begin VB.PictureBox Picture2
              BackColor       =   &H8000000F&
              Left            =   2400
              Top             =   1200
              Width           =   1215
              Height          =   975
           End
           Begin VB.PictureBox Picture1
              BackColor       =   &H000000FF&
              ForeColor       =   &H00FF0000&
              Left            =   2400
              Top             =   120
              Width           =   1215
              Height          =   975
           End
           Begin VB.Label Label1
              BackColor       =   &H0000FF00&
              Caption         =   "Label1"
              Left            =   120
              Top             =   120
              Width           =   1215
              Height          =   255
           End
        End
        Attribute VB_Name = "Form1"
        """;

    /// <summary>
    /// Runs code in the oracle's locale, en-GB, as the program's explicit locale, and returns what it printed.
    /// Literal parsing is invariant (#1610); changing the dispatcher's culture across an await risks a leak (#1612).
    /// </summary>
    private static async Task<System.Collections.Generic.List<Vb6Value>> RunInOracleLocale(
        ModuleExecutionContext ctx, ExecutionEnvironment env, string code)
    {
        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-GB")))
            return await ContainerRuntimeHarness.Run(ctx, env, code);
    }

    /// <summary>Resets, assigns under On Error Resume Next, and returns what reads back and the error number.</summary>
    private static async Task<(string Value, int Err)> Assign(string reset, string assignment, string readBack)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var debug = await RunInOracleLocale(ctx, env,
            "On Error Resume Next\r\n"
          + reset + "\r\n"
          + "Err.Clear\r\n"
          + assignment + "\r\n"
          + "Debug.Print Err.Number\r\n"
          + "Debug.Print " + readBack + "\r\n");
        return (Convert.ToString(debug[1].Value, CultureInfo.InvariantCulture) ?? "", Convert.ToInt32(debug[0].Value));
    }

    /// <summary>Runs code that should stop at something HexIDE does not implement, and returns what it said.</summary>
    private static async Task<string> Refusal(string code)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);

        var act = () => RunInOracleLocale(ctx, env, "On Error Resume Next\r\n" + code + "\r\n");

        return (await act.Should().ThrowAsync<NotImplementedException>()).Which.Message;
    }

    /// <summary>The colour a control holds, read from the control rather than through VB6 code.</summary>
    private static VBColor ColourOf(Avalonia.Controls.Canvas canvas, string control, PropertyClass? property = null)
    {
        // A program reads a colour as its Long (#789), so this turns the Long back into the colour it names.
        AvaloniaInteroperability.TryGet(ContainerRuntimeHarness.Child(canvas, control), property ?? VBProperties.BackColorProperty, out var read)
            .Should().BeTrue();
        return VBColor.FromOle(read.Value.Should().BeOfType<long>().Subject);
    }

    // ── a String property takes CStr of anything; Null is 94 and changes nothing ─────────────────

    [AvaloniaTheory]
    [InlineData("Label1.Caption = 5", "5")]
    [InlineData("Label1.Caption = -7", "-7")]
    [InlineData("Label1.Caption = 1E+20", "1E+20")]
    [InlineData("Label1.Caption = 12345678901234#", "12345678901234")]
    [InlineData("Label1.Caption = True", "True")]
    [InlineData("Label1.Caption = False", "False")]
    [InlineData("Label1.Caption = Empty", "")]
    [InlineData("Label1.Caption = 1.5", "1.5")]
    [InlineData("Label1.Caption = 1 / 3", "0.333333333333333")]
    [InlineData("Label1.Caption = CSng(1) / 3", "0.3333333")]
    [InlineData("Label1.Caption = 0.1 + 0.2", "0.3")]
    [InlineData("Label1.Caption = CCur(2.5)", "2.5")]
    [InlineData("Label1.Caption = CDec(2.5)", "2.5")]
    [InlineData("Text1.Text = 5", "5")]
    [InlineData("Text1.Text = True", "True")]
    [InlineData("Command1.Caption = 5", "5")]
    [InlineData("Check1.Caption = 5", "5")]
    public async Task A_String_property_stores_the_value_as_a_string(string assignment, string expected)
    {
        var target = assignment[..assignment.IndexOf(" =", StringComparison.Ordinal)];

        var (value, err) = await Assign($"{target} = \"(unset)\"", assignment, target);

        err.Should().Be(0);
        value.Should().Be(expected);
    }

    [AvaloniaTheory]
    [InlineData("Label1.Caption", "#1/2/2003#", "02/01/2003")]
    [InlineData("Label1.Caption", "#10:30:00 AM#", "10:30:00")]
    [InlineData("Label1.Caption", "#1/2/2003 10:30:00 AM#", "02/01/2003 10:30:00")]
    [InlineData("Text1.Text", "#1/2/2003#", "02/01/2003")]
    public async Task A_Date_into_a_String_property_is_written_as_CStr_writes_it_in_the_users_locale(
        string target, string literal, string expected)
    {
        // VB6 writes a Date in the system's regional format, as CStr does: day first under en-GB (measured, #777).
        var (value, err) = await Assign($"{target} = \"(unset)\"", $"{target} = {literal}", target);

        err.Should().Be(0);
        value.Should().Be(expected);
    }

    // #7827, VB6 SP6, native and p-code: 13 and the old value, whatever the property holds and however the control is reached.
    [AvaloniaTheory]
    [InlineData("Text1.Left = e", "Text1.Left")]
    [InlineData("Text1.Top = e", "Text1.Top")]
    [InlineData("Text1.Width = e", "Text1.Width")]
    [InlineData("Text1.Height = e", "Text1.Height")]
    [InlineData("Label1.Left = e", "Label1.Left")]
    [InlineData("Label1.Height = e", "Label1.Height")]
    [InlineData("Picture1.Top = e", "Picture1.Top")]
    [InlineData("Picture1.Width = e", "Picture1.Width")]
    [InlineData("Timer1.Interval = e", "Timer1.Interval")]
    [InlineData("o.Left = e", "o.Left")]
    [InlineData("o.Width = e", "o.Width")]
    [InlineData("o.Caption = e", "o.Caption")]
    [InlineData("o.Visible = e", "o.Visible")]
    [InlineData("o.Enabled = e", "o.Enabled")]
    [InlineData("o.BackColor = e", "o.BackColor")]
    [InlineData("o.FontSize = e", "o.FontSize")]
    [InlineData("Text1.Text = e", "Text1.Text")]
    [InlineData("Label1.Caption = e", "Label1.Caption")]
    [InlineData("Label1.Visible = e", "Label1.Visible")]
    [InlineData("Text1.Enabled = e", "Text1.Enabled")]
    [InlineData("Label1.BackColor = e", "Label1.BackColor")]
    [InlineData("Text1.MaxLength = e", "Text1.MaxLength")]
    [InlineData("Label1.FontSize = e", "Label1.FontSize")]
    [InlineData("Label1.FontBold = e", "Label1.FontBold")]
    [InlineData("HScroll1.Value = e", "HScroll1.Value")]
    [InlineData("Text1.Tag = e", "Text1.Tag")]
    [InlineData("Text1.SelStart = e", "Text1.SelStart")]
    [InlineData("Picture1.ScaleMode = e", "Picture1.ScaleMode")]
    [InlineData("Picture1.CurrentX = e", "Picture1.CurrentX")]
    [InlineData("Label1.MousePointer = e", "Label1.MousePointer")]
    [InlineData("Label1.ToolTipText = e", "Label1.ToolTipText")]
    [InlineData("Text1.TabIndex = e", "Text1.TabIndex")]
    [InlineData("Text1.TabStop = e", "Text1.TabStop")]
    [InlineData("Label1.FontName = e", "Label1.FontName")]
    [InlineData("Label1.Alignment = e", "Label1.Alignment")]
    [InlineData("Text1.Move e", "Text1.Left")]
    [InlineData("Text1.Move 200, e", "Text1.Left & Text1.Top")]
    [InlineData("Text1.Move 200, 300, e", "Text1.Left & Text1.Top & Text1.Width")]
    [InlineData("Label1.Move e", "Label1.Left")]
    [InlineData("o.Move e", "o.Left")]
    [InlineData("CallByName Text1, \"Left\", VbLet, e", "Text1.Left")]
    [InlineData("Label1 = e", "Label1.Caption")]
    [InlineData("Text1 = e", "Text1.Text")]
    public async Task An_Error_value_is_13_and_leaves_the_property_as_it_was(string statement, string read)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var printed = await RunInOracleLocale(ctx, env, $"""
            Dim e As Variant, o As Object, before As String
            e = CVErr(5)
            Set o = Label1
            before = {read}
            On Error Resume Next
            {statement}
            Debug.Print Err.Number
            Debug.Print {read} = before
            """);
        printed.Should().Equal(new Vb6Value(13L), new Vb6Value(true));
    }

    // #7827, the same runs: Move checks every argument before it moves anything.
    [AvaloniaTheory]
    [InlineData("Text1.Move 200, \"abc\"", 13)]
    [InlineData("Text1.Move Null", 94)]
    [InlineData("Text1.Move Null, 300", 94)]
    [InlineData("Text1.Move 200, Null", 13)]
    [InlineData("Text1.Move 200, 1E+20", 6)]
    [InlineData("Text1.Move \"abc\", 300", 13)]
    [InlineData("Text1.Move 200, 300, Null", 13)]
    [InlineData("Text1.Move 200, 300, 400, \"abc\"", 13)]
    [InlineData("Text1.Move 200, 300, 400, 1E+20", 6)]
    [InlineData("Text1.Move 200, 300, -1", 5)]
    [InlineData("Label1.Move 200, \"abc\"", 13)]
    [InlineData("Label1.Move Null", 94)]
    [InlineData("Label1.Move Null, 300", 94)]
    [InlineData("Label1.Move 200, Null", 13)]
    [InlineData("Label1.Move 200, 1E+20", 6)]
    [InlineData("Label1.Move \"abc\", 300", 13)]
    [InlineData("Label1.Move 200, 300, Null", 13)]
    [InlineData("Label1.Move 200, 300, 400, \"abc\"", 13)]
    [InlineData("Label1.Move 200, 300, 400, 1E+20", 6)]
    [InlineData("Label1.Move 200, 300, -1", 5)]
    [InlineData("Picture1.Move 200, \"abc\"", 13)]
    [InlineData("Picture1.Move Null", 94)]
    [InlineData("Picture1.Move Null, 300", 94)]
    [InlineData("Picture1.Move 200, Null", 13)]
    [InlineData("Picture1.Move 200, 1E+20", 6)]
    [InlineData("Picture1.Move \"abc\", 300", 13)]
    [InlineData("Picture1.Move 200, 300, Null", 13)]
    [InlineData("Picture1.Move 200, 300, 400, \"abc\"", 13)]
    [InlineData("Picture1.Move 200, 300, 400, 1E+20", 6)]
    [InlineData("Picture1.Move 200, 300, -1", 5)]
    public async Task Move_with_an_argument_it_refuses_moves_nothing(string statement, int error)
    {
        var place = string.Join(" & \",\" & ", new[] { "Left", "Top", "Width", "Height" }.Select(p => statement[..statement.IndexOf('.')] + "." + p));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var printed = await RunInOracleLocale(ctx, env, $"""
            Dim before As String
            before = {place}
            On Error Resume Next
            {statement}
            Debug.Print Err.Number
            Debug.Print {place} = before
            """);
        printed.Should().Equal(new Vb6Value((long)error), new Vb6Value(true));
    }

    [AvaloniaTheory]
    [InlineData("Label1.Caption")]
    [InlineData("Text1.Text")]
    [InlineData("Label1.Tag")]
    public async Task Null_into_a_String_property_is_error_94_and_leaves_it_unchanged(string target)
    {
        var (value, err) = await Assign($"{target} = \"(unset)\"", $"{target} = Null", target);

        err.Should().Be(94);
        value.Should().Be("(unset)");
    }

    // ── Tag stores a String (#7539, assigning-to-a-control-property.md) ────────────────────────

    [AvaloniaTheory]
    [InlineData("Label1.Tag = 5", "String=5")]
    [InlineData("Label1.Tag = True", "String=True")]
    [InlineData("Label1.Tag = CSng(1) / 3", "String=0.3333333")]
    public async Task Tag_stores_a_String(string assignment, string expected)
    {
        var (value, err) = await Assign("Label1.Tag = \"(unset)\"", assignment,
            "TypeName(Label1.Tag) & \"=\" & Label1.Tag");

        err.Should().Be(0);
        value.Should().Be(expected);
    }

    [AvaloniaFact]
    public async Task A_Tag_set_to_a_number_compares_equal_to_that_number()
    {
        var (value, err) = await Assign("Command1.Tag = 1",
            "If Command1.Tag = 1 Then Label1.Caption = \"equal\" Else Label1.Caption = \"different\"", "Label1.Caption");

        err.Should().Be(0);
        value.Should().Be("equal");
    }

    [AvaloniaFact]
    public async Task A_Tag_can_count()
    {
        var (value, err) = await Assign("Label1.Tag = 5", "Label1.Tag = Label1.Tag + 1", "Label1.Tag");

        err.Should().Be(0);
        value.Should().Be("6");
    }

    [AvaloniaTheory]
    [InlineData("Label1.Tag = Empty")]
    [InlineData("Dim never\r\nLabel1.Tag = never")]
    public async Task Empty_into_Tag_is_an_empty_String(string assignment)
    {
        // Empty is "" to a String, which Tag is in VB6 (CStr(Empty) is "", measured). It used to end the run as
        // Internal error 51.
        var (value, err) = await Assign("Label1.Tag = \"(unset)\"", assignment,
            "TypeName(Label1.Tag) & \"=[\" & Label1.Tag & \"]\"");

        err.Should().Be(0);
        value.Should().Be("String=[]");
    }

    [AvaloniaFact]
    public async Task An_unset_Tag_is_an_empty_String_and_copies_without_error()
    {
        var (value, err) = await Assign("Text1.Tag = \"(unset)\"", "Text1.Tag = Label1.Tag",
            "TypeName(Text1.Tag) & \"=[\" & Text1.Tag & \"]\"");

        err.Should().Be(0);
        value.Should().Be("String=[]");
    }

    [AvaloniaFact]
    public void An_unset_Tag_reads_with_a_fixed_type()
    {
        var (_, canvas, _, _) = ContainerRuntimeHarness.Spawn(Form);
        AvaloniaInteroperability.TryGet(ContainerRuntimeHarness.Child(canvas, "Label1"), VBProperties.TagProperty, out var value)
            .Should().BeTrue();

        value.HasFixedType.Should().BeTrue();
    }

    [AvaloniaFact]
    public void A_menu_Caption_reads_with_a_fixed_type()
    {
        // Menu.Caption has its own getter and is BSTR in corpus/inbox-controls/typelib/VB6-members.jsonl.
        var menu = new VBMenu { Header = "&File" };
        AvaloniaInteroperability.TryGet(menu, VBProperties.CaptionProperty, out var value).Should().BeTrue();

        value.HasFixedType.Should().BeTrue();
    }

    // Measured in VB6 SP6, native and p-code, in assigning-to-a-control-property.md,
    // "Reading `Tag` back: a typed String early-bound, a Variant late-bound" (oracle PR #7561).
    public static TheoryData<string, string, string, string, bool> StringPropertyCaseRows => StringPropertyRows(
        ("5", "5 To 5", true, true),
        ("5", "Is > 1", true, true),
        ("5", "Is < 10", false, true),
        ("\"10\"", "10 To 10", true, true),
        ("\"10\"", "Is > 1", true, true),
        ("\"10\"", "Is > 9", false, true),
        ("\"10\"", "9 To 11", false, true));

    public static TheoryData<string, string, string, string, bool> StringPropertyComparisonRows => StringPropertyRows(
        ("5", "< v", true, false),
        ("\"10\"", "< v", true, false),
        ("\"10\"", "> v", false, true),
        ("\"10\"", "< 9", false, false));

    private static TheoryData<string, string, string, string, bool> StringPropertyRows(
        params (string Stored, string Operand, bool EarlyBound, bool LateBound)[] cases)
    {
        var rows = new TheoryData<string, string, string, string, bool>();
        foreach (var property in new[] { "Tag", "Caption" })
        foreach (var (stored, operand, earlyBound, lateBound) in cases)
        {
            rows.Add(property, stored, operand, "early", earlyBound);
            rows.Add(property, stored, operand, "Object", lateBound);
            rows.Add(property, stored, operand, "Variant", lateBound);
        }
        return rows;
    }

    [AvaloniaTheory]
    [MemberData(nameof(StringPropertyCaseRows))]
    public async Task Select_Case_on_a_String_property_observes_the_binding(
        string property, string stored, string test, string binding, bool expected)
    {
        var result = await ReadStringProperty(property, stored, binding, member => $"""
            Select Case {member}
                Case {test}
                    Debug.Print True
                Case Else
                    Debug.Print False
            End Select
            """);

        result.Value.Should().Be(expected);
    }

    [AvaloniaTheory]
    [MemberData(nameof(StringPropertyComparisonRows))]
    public async Task Comparing_a_String_property_observes_the_binding(
        string property, string stored, string comparison, string binding, bool expected)
    {
        var result = await ReadStringProperty(property, stored, binding, member => $"""
            Dim v
            v = 9
            Debug.Print {member} {comparison}
            """);

        result.Value.Should().Be(expected);
    }

    private static async Task<Vb6Value> ReadStringProperty(
        string property, string stored, string binding, Func<string, string> read)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var code = $"Label1.{property} = {stored}\r\n";
        if (binding != "early")
            code += $"Dim o As {binding}\r\nSet o = Label1\r\n";
        var receiver = binding == "early" ? "Label1" : "o";
        var debug = await RunInOracleLocale(ctx, env, code + read($"{receiver}.{property}").ReplaceLineEndings("\r\n"));
        return debug.Should().ContainSingle().Which;
    }

    // VB6 SP6, native and p-code: oracle PR #7561, assigning-to-a-control-property.md,
    // "Which reads are early-bound, empty and non-numeric Strings, and a class's members".
    // The UDT, object-array, CallByName and additional String getter rows are the 12:53Z measurements in #7539.
    [AvaloniaTheory]
    [InlineData("Form1.Label1.Tag")]
    [InlineData("lb.Tag", "Dim lb As Label\nSet lb = Form1.Label1")]
    [InlineData("lb.Tag", "Dim lb As VB.Label\nSet lb = Form1.Label1")]
    [InlineData("Form1!Label1.Tag")]
    [InlineData("Form1.Label2(0).Tag", "", "", false, false, "Form1.Label2(0).Tag")]
    [InlineData("f1.Label1.Tag", "Dim f1 As Form1\nSet f1 = Form1")]
    [InlineData(".Tag", "With Form1.Label1", "End With")]
    [InlineData("Label1.Tag", "", "", true)]
    [InlineData("Me.Label1.Tag", "", "", true)]
    [InlineData("Me!Label1.Tag", "", "", true)]
    [InlineData("Label2(0).Tag", "", "", true, false, "Label2(0).Tag")]
    [InlineData("o.Tag", "Dim o As Object\nSet o = Form1.Label1", "", false, true)]
    [InlineData("ov.Tag", "Dim ov As Variant\nSet ov = Form1.Label1", "", false, true)]
    [InlineData("c.Tag", "Dim c As Control\nSet c = Form1.Label1", "", false, true)]
    [InlineData("c.Tag", "Dim c As VB.Control\nSet c = Form1.Label1", "", false, true)]
    [InlineData("Form1.Controls(\"Label1\").Tag", "", "", false, true)]
    [InlineData("c.Tag", "Dim c As Control\nFor Each c In Form1.Controls\nIf c Is Form1.Label1 Then", "End If\nNext", false, true)]
    [InlineData("c.Tag", "Dim c As Variant\nFor Each c In Form1.Controls\nIf c Is Form1.Label1 Then", "End If\nNext", false, true)]
    [InlineData("fm.Label1.Tag", "Dim fm As Form\nSet fm = Form1", "", false, true)]
    [InlineData("Controls(\"Label1\").Tag", "", "", true, true)]
    [InlineData("Me.Controls(\"Label1\").Tag", "", "", true, true)]
    [InlineData("h.obj.Tag", "Dim h As Holder\nSet h.obj = Form1.Label1", "", false, true)]
    [InlineData("h.va.Tag", "Dim h As Holder\nSet h.va = Form1.Label1", "", false, true)]
    [InlineData(".Tag", "Dim h As Holder\nSet h.obj = Form1.Label1\nWith h.obj", "End With", false, true)]
    [InlineData("a(0).Tag", "Dim a(0) As Object\nSet a(0) = Form1.Label1", "", false, true)]
    [InlineData("a(0).Tag", "Dim a(0) As Variant\nSet a(0) = Form1.Label1", "", false, true)]
    [InlineData("a(0).Tag", "Dim a(0) As Control\nSet a(0) = Form1.Label1", "", false, true)]
    [InlineData(".Tag", "Dim a(0) As Object\nSet a(0) = Form1.Label1\nWith a(0)", "End With", false, true)]
    [InlineData(".Tag", "Dim a(0) As Variant\nSet a(0) = Form1.Label1\nWith a(0)", "End With", false, true)]
    [InlineData(".Tag", "Dim a(0) As Control\nSet a(0) = Form1.Label1\nWith a(0)", "End With", false, true)]
    [InlineData("CallByName(Form1.Label1, \"Tag\", VbGet)", "", "", false, true)]
    [InlineData("c.Caption", "Dim c As Control\nSet c = Form1.Label1", "", false, true, "Form1.Label1.Caption")]
    [InlineData("Form1.Controls(\"Label1\").Caption", "", "", false, true, "Form1.Label1.Caption")]
    public async Task String_property_reads_follow_the_receivers_binding(string member, string setup = "",
        string close = "", bool inForm = false, bool late = false, string? target = null)
    {
        target ??= inForm ? "Label1.Tag" : "Form1.Label1.Tag";
        var actual = await RunBindingProbe($"""
            Dim v
            v = 9
            {setup}
            {target} = "10"
            Debug.Print TypeName({member})
            {PrintCaseResult(member, "Is > 9")}
            Debug.Print CStr({member} < v)
            {target} = 5
            {PrintCaseResult(member, "5 To 5")}
            {close}
            """, inForm);

        actual.Should().Equal("String", late ? "True" : "False", late ? "False" : "True", "True");
    }

    [AvaloniaTheory]
    [InlineData("\"\"", false, "13", "True", "False")]
    [InlineData("\"\"", true, "False", "False", "True")]
    [InlineData("\"abc\"", false, "13", "False", "True")]
    [InlineData("\"abc\"", true, "False", "False", "True")]
    public async Task A_non_numeric_Tag_compares_according_to_its_binding(
        string stored, bool late, string numeric, string less, string greater)
    {
        var member = late ? "c.Tag" : "Form1.Label1.Tag";
        var actual = await RunBindingProbe($"""
            Dim c As Control, v
            Set c = Form1.Label1
            v = 9
            Form1.Label1.Tag = {stored}
            Debug.Print TypeName({member})
            Dim answer As Boolean
            On Error Resume Next
            {PrintComparison(member, "= 1")}
            {PrintComparison(member, "< 9")}
            {PrintComparison(member, "= 10")}
            Debug.Print CStr({member} < v)
            Debug.Print CStr({member} > v)
            {(stored == "\"abc\"" ? PrintCaseResult(member, "Is > 9") : "")}
            """);

        var expected = new List<string> { "String", numeric, numeric, numeric, less, greater };
        if (stored == "\"abc\"")
            expected.Add("True");
        actual.Should().Equal(expected);
    }

    [AvaloniaTheory]
    [InlineData("Form1.Text1.Text", "Form1.Text1.Text = $value")]
    [InlineData("Form1.Text1.SelText", "Form1.Text1.Text = $value\nForm1.Text1.SelStart = 0\nForm1.Text1.SelLength = Len($value)")]
    [InlineData("Form1.Combo1.Text", "Form1.Combo1.Text = $value")]
    [InlineData("Form1.List1.Text", "Form1.List1.Clear\nForm1.List1.AddItem $value\nForm1.List1.ListIndex = 0")]
    [InlineData("Form1.List1.List(0)", "Form1.List1.Clear\nForm1.List1.AddItem $value")]
    public async Task String_getters_outside_the_shared_bindings_are_typed(string member, string setup)
    {
        var actual = await RunBindingProbe($"""
            Dim v
            v = 9
            {setup.Replace("$value", "\"10\"")}
            Debug.Print TypeName({member})
            {PrintCaseResult(member, "Is > 9")}
            {PrintCaseResult(member, "10 To 10")}
            Debug.Print CStr({member} < v)
            {setup.Replace("$value", "\"\"")}
            Debug.Print TypeName({member})
            Dim answer As Boolean
            On Error Resume Next
            {PrintComparison(member, "= 1")}
            {PrintComparison(member, "< 9")}
            {PrintComparison(member, "= 10")}
            """);

        actual.Should().Equal("String", "False", "True", "True", "String", "13", "13", "13");
    }

    [AvaloniaTheory]
    [InlineData("Object", "P", "Long=35000")]
    [InlineData("Object", "N", "Long=35000")]
    [InlineData("Class1", "P", "6")]
    [InlineData("Class1", "N", "6")]
    public async Task Class_member_arithmetic_observes_the_receivers_binding(string binding, string member, string expected)
    {
        var actual = await RunBindingProbe($"""
            Dim obj As {binding}, answer
            Set obj = New Class1
            obj.N = 5
            On Error Resume Next
            answer = obj.{member} * 7000
            If Err.Number = 0 Then
                Debug.Print TypeName(answer) & "=" & CStr(answer)
            Else
                Debug.Print CStr(Err.Number)
            End If
            """, withClass: true);

        actual.Should().Equal(expected);
    }

    // VB6 SP6 native and p-code, #7539's 14:31Z measurements and oracle PR #7561,
    // "Which reads are early-bound, empty and non-numeric Strings, and a class's members".
    [AvaloniaTheory]
    [InlineData("N")]
    [InlineData("P")]
    public async Task A_class_typed_field_reads_early_bound_after_Set_from_a_Variant(string member)
    {
        var actual = await RunBindingProbe($"""
            Dim hc As HolderC, ov As Variant, answer
            Set ov = New Class1
            Set hc.cl = ov
            hc.cl.N = 5
            On Error Resume Next
            answer = hc.cl.{member} * 7000
            If Err.Number = 0 Then
                Debug.Print TypeName(answer) & "=" & CStr(answer)
            Else
                Debug.Print CStr(Err.Number)
            End If
            """, withClass: true, declarations: """
            Private Type HolderC
                cl As Class1
            End Type
            """);

        actual.Should().Equal("6");
    }

    [AvaloniaTheory]
    [InlineData("Form1.Controls(\"Label1\")", false, "True")]
    [InlineData("Form1.Controls(\"Label1\")", true, "False")]
    [InlineData("Form1.Label1", false, "True")]
    public async Task A_Label_array_element_reads_early_bound_regardless_of_its_source(
        string source, bool selectCase, string expected)
    {
        var actual = await RunBindingProbe($"""
            Dim al(0) As Label, v
            Form1.Label1.Tag = "10"
            v = 9
            Set al(0) = {source}
            {(selectCase ? PrintCaseResult("al(0).Tag", "Is > 9") : "Debug.Print CStr(al(0).Tag < v)")}
            """);

        actual.Should().Equal(expected);
    }

    [AvaloniaTheory]
    [InlineData("at(0)")]
    [InlineData("at(0).Text")]
    public async Task A_TextBox_array_element_compares_as_its_declared_type(string member)
    {
        var actual = await RunBindingProbe($"""
            Dim at(0) As TextBox, answer As Boolean
            Form1.Text1.Text = "T1"
            Set at(0) = Form1.Controls("Text1")
            On Error Resume Next
            {PrintComparison(member, "= 2")}
            """);

        actual.Should().Equal("13");
    }

    [AvaloniaTheory]
    [InlineData(false, false, "False")]
    [InlineData(true, false, "False")]
    [InlineData(false, true, "True")]
    public async Task A_Control_array_element_in_a_UDT_reads_late_bound(bool with, bool selectCase, string expected)
    {
        var read = selectCase ? PrintCaseResult("ha.ac(0).Tag", "Is > 9")
            : with ? "With ha.ac(0)\nDebug.Print CStr(.Tag < v)\nEnd With"
            : "Debug.Print CStr(ha.ac(0).Tag < v)";
        var actual = await RunBindingProbe($"""
            Dim ha As HolderA, v
            Form1.Label1.Tag = "10"
            v = 9
            Set ha.ac(0) = Form1.Label1
            {read}
            """, declarations: """
            Private Type HolderA
                ac(0) As Control
            End Type
            """);

        actual.Should().Equal(expected);
    }

    [AvaloniaTheory]
    [InlineData("Combo1")]
    [InlineData("List1")]
    public async Task CallByName_VbGet_returns_a_Variant_String_for_a_list_item(string control)
    {
        var member = $"CallByName(Form1.{control}, \"List\", VbGet, 0)";
        var actual = await RunBindingProbe($"""
            Dim v
            v = 9
            Form1.{control}.AddItem "10"
            Debug.Print TypeName({member})
            Debug.Print CStr({member} < v)
            """);

        actual.Should().Equal("String", "False");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_ComboBox_list_item_reads_as_a_typed_String(bool selectCase)
    {
        // The measured String selector rule converts the numeric Case values to text (a-typed-selector-and-a-variant-one.md).
        var actual = await RunBindingProbe($"""
            Dim v
            v = 9
            Form1.Combo1.AddItem "10"
            {(selectCase ? PrintCaseResult("Form1.Combo1.List(0)", "10 To 10") : "Debug.Print CStr(Form1.Combo1.List(0) < v)")}
            """);

        actual.Should().Equal("True");
    }

    [AvaloniaTheory]
    [InlineData("Dim acs(0) As Control", "acs(0)", true, "13", "Label")]
    [InlineData("Dim c As Control", "c", true, "13", "Label")]
    [InlineData("Dim aob(0) As Object", "aob(0)", false, "0", "Form1")]
    public async Task Control_and_Object_slots_keep_their_Set_constraints(
        string declaration, string slot, bool control, string error, string type)
    {
        var actual = await RunBindingProbe($"""
            {declaration}
            {(control ? $"Set {slot} = Form1.Label1" : "")}
            On Error Resume Next
            Set {slot} = Form1
            Debug.Print CStr(Err.Number)
            Debug.Print TypeName({slot})
            """);

        actual.Should().Equal(error, type);
    }

    // #7539, round 6: vb6.exe SP6, native and p-code, 2026-12-21 at 16:03Z.
    [AvaloniaTheory]
    [InlineData("P")]
    [InlineData("N")]
    public async Task A_class_array_element_in_a_UDT_reads_early_bound_after_Set_from_a_Variant(string member)
    {
        var actual = await RunBindingProbe($"""
            Dim ha As HolderArr, ov As Variant, answer
            Set ov = New Class1
            ov.N = 5
            Set ha.cls(0) = ov
            On Error Resume Next
            answer = ha.cls(0).{member} * 7000
            If Err.Number = 0 Then
                Debug.Print TypeName(answer) & "=" & CStr(answer)
            Else
                Debug.Print CStr(Err.Number)
            End If
            """, withClass: true, declarations: """
            Private Type HolderArr
                cls(0) As Class1
            End Type
            """);

        actual.Should().Equal("6");
    }

    [AvaloniaTheory]
    [InlineData("Dim ha As HolderArr", "ha.lab(0)", "Form1.Label1.Tag = \"10\"", "Label1", "ha.lab(0).Tag")]
    [InlineData("ReDim rl(0) As Label", "rl(0)", "Form1.Label1.Tag = \"10\"", "Label1", "rl(0).Tag")]
    [InlineData("Dim acb(0) As ComboBox", "acb(0)", "Form1.Combo1.AddItem \"10\"", "Combo1", "acb(0).List(0)")]
    public async Task A_specific_control_slot_reads_early_bound_after_Set_from_Controls(
        string declaration, string slot, string setup, string control, string member)
    {
        var actual = await RunBindingProbe($"""
            {declaration}
            Dim v
            v = 9
            {setup}
            Set {slot} = Form1.Controls("{control}")
            Debug.Print CStr({member} < v)
            {PrintCaseResult(member, "Is > 9")}
            """, declarations: """
            Private Type HolderArr
                lab(0) As Label
            End Type
            """);

        actual.Should().Equal("True", "False");
    }

    [AvaloniaTheory]
    [InlineData("ht.tb")]
    [InlineData("ht.tb.Text")]
    public async Task A_TextBox_field_compares_as_its_declared_type(string member)
    {
        var actual = await RunBindingProbe($"""
            Dim ht As HolderTb, answer As Boolean
            Form1.Text1.Text = "T1"
            Set ht.tb = Form1.Controls("Text1")
            On Error Resume Next
            {PrintComparison(member, "= 2")}
            """, declarations: """
            Private Type HolderTb
                tb As TextBox
            End Type
            """);

        actual.Should().Equal("13");
    }

    [AvaloniaTheory]
    [InlineData("Form1.Controls.Item(\"Label1\").Tag", "", false)]
    [InlineData("Controls.Item(\"Label1\").Tag", "", true)]
    [InlineData("Me.Controls.Item(\"Label1\").Tag", "", true)]
    [InlineData("co(\"Label1\").Tag", "Dim co As Object\nSet co = Form1.Controls", false)]
    [InlineData("co.Item(\"Label1\").Tag", "Dim co As Object\nSet co = Form1.Controls", false)]
    public async Task Controls_lookup_reads_late_bound(string member, string setup, bool inForm)
    {
        var actual = await RunBindingProbe($"""
            Dim v
            v = 9
            {(inForm ? "Label1" : "Form1.Label1")}.Tag = "10"
            {setup}
            Debug.Print CStr({member} < v)
            {PrintCaseResult(member, "Is > 9")}
            """, inForm);

        actual.Should().Equal("False", "True");
    }

    [AvaloniaTheory]
    [InlineData("Label1")]
    [InlineData("Label2(0)")]
    public async Task A_named_control_reached_through_As_Form_reads_late_bound(string control)
    {
        var member = $"fm.{control}.Tag";
        var actual = await RunBindingProbe($"""
            Dim fm As Form, v
            Form1.{control}.Tag = "10"
            v = 9
            Set fm = Form1
            Debug.Print CStr({member} < v)
            {PrintCaseResult(member, "Is > 9")}
            """);

        actual.Should().Equal("False", "True");
    }

    [AvaloniaTheory]
    [InlineData("P")]
    [InlineData("N")]
    public async Task CallByName_VbGet_returns_a_Variant_Integer(string member)
    {
        var actual = await RunBindingProbe($"""
            Dim typed As Class1, answer
            Set typed = New Class1
            typed.N = 5
            answer = CallByName(typed, "{member}", VbGet) * 7000
            Debug.Print TypeName(answer) & "=" & CStr(answer)
            Debug.Print TypeName(CallByName(typed, "{member}", VbGet))
            """, withClass: true);

        actual.Should().Equal("Long=35000", "Integer");
    }

    // VB6 SP6, native and p-code, 2026-12-21 at 18:07Z:
    // https://github.com/hexide-io/HexIDE/issues/7539#issuecomment-7921963149
    [AvaloniaTheory]
    [InlineData("co.Item(\"Label2\").Item(0).Tag", "Dim co As Object\nSet co = Form1.Controls", true)]
    [InlineData("Form1.Label2.Item(0).Tag", "", false)]
    public async Task A_control_array_Tag_observes_the_lookup_binding(string member, string setup, bool late)
    {
        var actual = await RunBindingProbe($"""
            Form1.Label2(0).Tag = "10"
            {setup}
            {CompareTagWithVariant(member)}
            """);

        actual.Should().Equal(late ? "False" : "True", late ? "True" : "False");
    }

    [AvaloniaTheory]
    [InlineData("ByRef c As Control", "c.Tag", "ctl", true)]
    [InlineData("ByVal c As Object", "c.Tag", "Form1.Label1", true)]
    [InlineData("ByVal c As Label", "c.Tag", "Form1.Label1", false)]
    [InlineData("ByVal fp As Form1", "fp.Label1.Tag", "Form1", false)]
    public async Task A_Tag_read_through_a_parameter_observes_the_parameter_binding(
        string parameter, string member, string argument, bool late)
    {
        var actual = await RunBindingProbe($"""
            Dim ctl As Control
            Set ctl = Form1.Label1
            Form1.Label1.Tag = "10"
            ReadTag {argument}
            """, procedures: $"""
            Private Sub ReadTag({parameter})
                {CompareTagWithVariant(member)}
            End Sub
            """);

        actual.Should().Equal(late ? "False" : "True", late ? "True" : "False");
    }

    [AvaloniaTheory]
    [InlineData("Object", "Form1.Label1", "GetReceiver().Tag", true)]
    [InlineData("Label", "Form1.Label1", "GetReceiver().Tag", false)]
    [InlineData("Form1", "Form1", "GetReceiver().Label1.Tag", false)]
    public async Task A_Tag_read_through_a_Function_result_observes_the_result_binding(
        string returnType, string source, string member, bool late)
    {
        var actual = await RunBindingProbe($"""
            Form1.Label1.Tag = "10"
            {CompareTagWithVariant(member)}
            """, procedures: $"""
            Private Function GetReceiver() As {returnType}
                Set GetReceiver = {source}
            End Function
            """);

        actual.Should().Equal(late ? "False" : "True", late ? "True" : "False");
    }

    [AvaloniaFact]
    public async Task A_Control_field_in_a_UDT_reads_Tag_late_bound()
    {
        var actual = await RunBindingProbe($"""
            Dim hc As HolderControl
            Form1.Label1.Tag = "10"
            Set hc.c = Form1.Label1
            {CompareTagWithVariant("hc.c.Tag")}
            """, declarations: """
            Private Type HolderControl
                c As Control
            End Type
            """);

        actual.Should().Equal("False", "True");
    }

    [AvaloniaTheory]
    [InlineData("Form1.Label3.Tag", "", "", "13")]
    [InlineData("a(0).Tag", "Dim a(0) As Label\nSet a(0) = Form1.Label3", "", "13")]
    [InlineData(".Tag", "With Form1.Label3", "End With", "13")]
    [InlineData(".Tag", "Dim a(0) As Label\nSet a(0) = Form1.Label3\nWith a(0)", "End With", "13")]
    [InlineData("h.obj.Tag", "Dim h As Holder\nSet h.obj = Form1.Label3", "", "False")]
    [InlineData("a(0).Tag", "Dim a(0) As Object\nSet a(0) = Form1.Label3", "", "False")]
    [InlineData("a(0).Tag", "Dim a(0) As Control\nSet a(0) = Form1.Label3", "", "False")]
    [InlineData("CallByName(Form1.Label3, \"Tag\", VbGet)", "", "", "False")]
    [InlineData(".Tag", "Dim o As Object\nSet o = Form1.Label3\nWith o", "End With", "False")]
    public async Task An_unset_Tag_compares_to_a_number_according_to_its_binding(
        string member, string setup, string close, string expected)
    {
        var actual = await RunBindingProbe($"""
            Dim answer As Boolean
            {setup}
            On Error Resume Next
            {PrintComparison(member, "= 1")}
            {close}
            """);

        actual.Should().Equal(expected);
    }

    // #7539, round 8, Table 1: VB6 SP6 native and p-code, 2026-12-21 at 20:12Z, 20:18Z and 20:20Z.
    // https://github.com/hexide-io/HexIDE/issues/7539
    private const string ControlsReceiver = "Dim co As Object\nSet co = Form1.Controls";
    private const string FormReceiver = "Dim fm As Form\nSet fm = Form1";

    public static TheoryData<string, string, bool, string> ControlTagRows
    {
        get
        {
            var rows = new TheoryData<string, string, bool, string>();
            foreach (var stored in new[] { "10", "\"10\"", "True" })
            {
                rows.Add("Form1.Label1.Tag", "", false, stored);
                rows.Add("Form1.Label2.Item(0).Tag", "", false, stored);
                rows.Add("o.Tag", "Dim o As Object\nSet o = Form1.Label1", true, stored);
                rows.Add("Form1.Controls(\"Label2\").Item(0).Tag", "", true, stored);
                rows.Add("co(\"Label2\").Item(0).Tag", ControlsReceiver, true, stored);
                rows.Add("co(\"Label2\")(0).Tag", ControlsReceiver, true, stored);
                rows.Add("co.Item(\"Label2\").Item(0).Tag", ControlsReceiver, true, stored);
                rows.Add("fm.Label2.Item(0).Tag", FormReceiver, true, stored);
                rows.Add("fm.Label2(0).Tag", FormReceiver, true, stored);
            }
            return rows;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(ControlTagRows))]
    public async Task A_direct_or_indirect_control_Tag_compares_according_to_its_binding(
        string member, string setup, bool late, string stored)
    {
        var actual = await RunBindingProbe($"""
            Form1.Label1.Tag = {stored}
            Form1.Label2(0).Tag = {stored}
            {setup}
            {CompareTagWithVariant(member)}
            """);

        actual.Should().Equal(ExpectedTagComparison(late, stored));
    }

    public static TheoryData<string, string, string, string> ParameterTagRows
    {
        get
        {
            var rows = new TheoryData<string, string, string, string>();
            foreach (var stored in new[] { "10", "\"10\"", "True" })
            {
                rows.Add("ByVal c As Control", "c.Tag", "ctl", stored);
                rows.Add("ByVal c As Control", "c.Tag", "Form1.Label1", stored);
                rows.Add("ByVal fp As Form", "fp.Label1.Tag", "Form1", stored);
                rows.Add("ByRef c As Control", "c.Tag", "ac(0)", stored);
                rows.Add("ByRef c As Control", "c.Tag", "hc.c", stored);
                rows.Add("ByRef c As Control", "c.Tag", "ctl", stored);
            }
            return rows;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(ParameterTagRows))]
    public async Task A_generic_Control_or_Form_parameter_reads_Tag_late_bound(
        string parameter, string member, string argument, string stored)
    {
        var actual = await RunBindingProbe($"""
            Dim ctl As Control, ac(0) As Control, hc As HolderControl
            Form1.Label1.Tag = {stored}
            Set ctl = Form1.Label1
            Set ac(0) = Form1.Label1
            Set hc.c = Form1.Label1
            ReadTag {argument}
            """, declarations: """
            Private Type HolderControl
                c As Control
            End Type
            """, procedures: $"""
            Private Sub ReadTag({parameter})
                {CompareTagWithVariant(member)}
            End Sub
            """);

        actual.Should().Equal(ExpectedTagComparison(true, stored));
    }

    [AvaloniaTheory]
    [InlineData("Control", "10")]
    [InlineData("Control", "\"10\"")]
    [InlineData("Control", "True")]
    [InlineData("Form", "10")]
    [InlineData("Form", "\"10\"")]
    [InlineData("Form", "True")]
    public async Task A_generic_Control_or_Form_Function_result_reads_Tag_late_bound(string returnType, string stored)
    {
        var source = returnType == "Control" ? "Form1.Label1" : "Form1";
        var member = returnType == "Control" ? "GetReceiver().Tag" : "GetReceiver().Label1.Tag";
        var actual = await RunBindingProbe($"""
            Form1.Label1.Tag = {stored}
            {CompareTagWithVariant(member)}
            """, procedures: $"""
            Private Function GetReceiver() As {returnType}
                Set GetReceiver = {source}
            End Function
            """);

        actual.Should().Equal(ExpectedTagComparison(true, stored));
    }

    public static TheoryData<string, string, string, string> FormArrayTagRows
    {
        get
        {
            var rows = new TheoryData<string, string, string, string>();
            foreach (var declaration in new[] { "Dim", "ReDim" })
            foreach (var formType in new[] { "Form", "Form1" })
            foreach (var source in new[] { "Form1", "held" })
            foreach (var stored in new[] { "10", "\"10\"", "True" })
                rows.Add(declaration, formType, source, stored);
            return rows;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(FormArrayTagRows))]
    public async Task A_form_array_element_reads_Tag_according_to_the_arrays_declaration(
        string declaration, string formType, string source, string stored)
    {
        var actual = await RunBindingProbe($"""
            {declaration} x(0) As {formType}
            Dim held As Variant
            Set held = Form1
            Set x(0) = {source}
            Form1.Label1.Tag = {stored}
            {CompareTagWithVariant("x(0).Label1.Tag")}
            """);

        actual.Should().Equal(ExpectedTagComparison(formType == "Form", stored));
    }

    [AvaloniaTheory]
    [InlineData("Label", "Control")]
    [InlineData("Control", "Label")]
    [InlineData("Label", "Object")]
    [InlineData("Label", "Label")]
    [InlineData("Control", "Control")]
    public async Task An_array_copied_through_a_Variant_reads_Tag_according_to_the_destination(
        string source, string destination)
    {
        var actual = await RunBindingProbe($"""
            Dim s(0) As {source}, d() As {destination}, x As Variant
            Set s(0) = Form1.Label1
            x = s
            d = x
            Debug.Print TypeName(d(0))
            Debug.Print CStr(UBound(d))
            Form1.Label1.Tag = "10"
            {CompareTagWithVariant("d(0).Tag")}
            """);

        actual.Should().Equal(["Label", "0", .. ExpectedTagComparison(destination != "Label", "\"10\"")]);
    }

    [AvaloniaTheory]
    [InlineData("10")]
    [InlineData("\"10\"")]
    [InlineData("True")]
    public async Task A_Label_Tag_read_reports_String_after_assignment(string stored)
    {
        var actual = await RunBindingProbe($"""
            Form1.Label1.Tag = {stored}
            Debug.Print TypeName(Form1.Label1.Tag)
            """);

        actual.Should().Equal("String");
    }

    // #7539, round 9, Tables 1, 1b and 2b: VB6 SP6 native and p-code, 2026-12-21.
    // https://github.com/hexide-io/HexIDE/issues/7539
    [AvaloniaTheory]
    [InlineData("m1", "TextBox", "Form1.Text1", "Control", "TextBox")]
    [InlineData("m2", "Control", "Form1.Text1", "TextBox", "TextBox")]
    [InlineData("m3", "TextBox", "Form1.Text1", "Object", "TextBox")]
    [InlineData("m4", "CommandButton", "Form1.Command1", "Control", "CommandButton")]
    [InlineData("m5", "Control", "Form1.Command1", "CommandButton", "CommandButton")]
    [InlineData("m6", "Control", "Form1.Text1", "Label", "TextBox")]
    [InlineData("m7", "Control", "Form1.Label1", "Object", "Label")]
    [InlineData("m8", "Object", "Form1.Label1", "Label", "Label")]
    [InlineData("m9", "Object", "Form1.Label1", "Control", "Label")]
    [InlineData("m10", "TextBox", "Form1.Text1", "Label", "TextBox")]
    [InlineData("m11", "Label", "Form1.Label1", "TextBox", "Label")]
    [InlineData("n3", "Collection", "New Collection", "Label", "Collection")]
    [InlineData("n4", "Label", "Form1.Label1", "Collection", "Label")]
    [InlineData("n5", "Label", null, "Control", "Nothing")]
    [InlineData("n7", "Collection", "New Collection", "Control", "Collection")]
    [InlineData("o1", "Label", "Form1.Label1", "Form1", "Label")]
    [InlineData("o2", "Form1", "Form1", "Label", "Form1")]
    [InlineData("o3", "Form", "Form1", "Form1", "Form1")]
    [InlineData("o4", "Form1", "Form1", "Form", "Form1")]
    [InlineData("o5", "Class1", "New Class1", "Label", "Class1")]
    [InlineData("o6", "Label", "Form1.Label1", "Class1", "Label")]
    [InlineData("o7", "Class1", "New Class1", "Collection", "Class1")]
    [InlineData("o8", "Object", "New Class1", "Class1", "Class1")]
    [InlineData("o9", "Class1", "New Class1", "Object", "Class1")]
    [InlineData("o10", "Form1", "Form1", "Control", "Form1")]
    [InlineData("ComboBox to Control", "ComboBox", "Form1.Combo1", "Control", "ComboBox")]
    [InlineData("Control to ComboBox", "Control", "Form1.Combo1", "ComboBox", "ComboBox")]
    public async Task Copying_an_object_array_through_a_Variant_keeps_its_objects(
        string row, string source, string? element, string destination, string typeName)
    {
        var actual = await RunBindingProbe($"""
            {CopyObjectArray(source, element, destination)}
            Debug.Print CStr(Err.Number)
            Debug.Print TypeName(d(0))
            Debug.Print CStr(UBound(d))
            """, withClass: source == "Class1" || destination == "Class1" || element == "New Class1");

        actual.Should().Equal(["0", typeName, "0"], "round 9 row {0}", row);
    }

    [AvaloniaTheory]
    [InlineData("n1", "Integer", "s(0) = 7", "Label")]
    [InlineData("n2", "Variant", "Set s(0) = Form1.Label1", "Label")]
    [InlineData("n6", "Variant", "Set s(0) = Form1.Label1", "Control")]
    public async Task Copying_a_non_object_array_through_a_Variant_leaves_the_destination_unallocated(
        string row, string source, string initialize, string destination)
    {
        var indexCheck = row == "n1" ? "Err.Clear\nDebug.Print TypeName(d(0))\nDebug.Print CStr(Err.Number)" : "";
        var actual = await RunBindingProbe($"""
            Dim s(0) As {source}, d() As {destination}, x As Variant
            {initialize}
            x = s
            On Error Resume Next
            d = x
            Debug.Print CStr(Err.Number)
            Err.Clear
            Debug.Print CStr(UBound(d))
            Debug.Print CStr(Err.Number)
            {indexCheck}
            """);

        actual.Should().Equal(row == "n1" ? ["13", "9", "9"] : ["13", "9"], "round 9 row {0}", row);
    }

    [AvaloniaTheory]
    [InlineData("m1", "TextBox", "Text1", "Control", true)]
    [InlineData("m2", "Control", "Text1", "TextBox", false)]
    [InlineData("m3", "TextBox", "Text1", "Object", true)]
    [InlineData("m4", "CommandButton", "Command1", "Control", true)]
    [InlineData("m5", "Control", "Command1", "CommandButton", false)]
    [InlineData("m6", "Control", "Text1", "Label", false)]
    [InlineData("m7", "Control", "Label1", "Object", true)]
    [InlineData("m8", "Object", "Label1", "Label", false)]
    [InlineData("m9", "Object", "Label1", "Control", true)]
    [InlineData("m10", "TextBox", "Text1", "Label", false)]
    [InlineData("m11", "Label", "Label1", "TextBox", false)]
    public async Task A_copied_object_array_reads_Tag_with_the_destinations_binding(
        string row, string source, string control, string destination, bool late)
    {
        var actual = await RunBindingProbe($"""
            {CopyObjectArray(source, $"Form1.{control}", destination)}
            Form1.{control}.Tag = "10"
            {CompareTagWithVariant("d(0).Tag")}
            """);

        actual.Should().Equal(ExpectedTagComparison(late, "\"10\""), "round 9 row {0}", row);
    }

    // n3 crashed VB6 in both builds. HexIDE gives the same 438 as n7's measured late-bound read.
    [AvaloniaTheory]
    [InlineData("n3", "Collection", "New Collection", "Label", "438")]
    [InlineData("n5", "Label", null, "Control", "91")]
    [InlineData("n7", "Collection", "New Collection", "Control", "438")]
    public async Task Reading_Tag_from_a_copied_object_array_reports_the_member_error(
        string row, string source, string? element, string destination, string error)
    {
        var actual = await RunBindingProbe($"""
            {CopyObjectArray(source, element, destination)}
            On Error Resume Next
            Debug.Print d(0).Tag
            Debug.Print CStr(Err.Number)
            """);

        actual.Should().Equal([error], "round 9 row {0}", row);
    }

    private static string CopyObjectArray(string source, string? element, string destination) => $"""
        Dim s(0) As {source}, d() As {destination}, x As Variant
        {(element is null ? "" : $"Set s(0) = {element}")}
        x = s
        d = x
        """;

    // #7539, round 9, Table 1c and the lower-case declaration in Table 2b.
    public static TheoryData<string, string, string, string, string, string> IndirectTagRows
    {
        get
        {
            var rows = new TheoryData<string, string, string, string, string, string>();
            foreach (var stored in new[] { "10", "\"10\"", "True" })
            {
                const string group = "Set g = Form1.Controls(\"Label2\")";
                rows.Add("p1", stored, "g(0).Tag", $"Dim g As Object\n{group}", "", "");
                rows.Add("p1", stored, "g.Item(0).Tag", $"Dim g As Object\n{group}", "", "");
                rows.Add("p1", stored, "g(0).Tag", $"Dim g As Variant\n{group}", "", "");
                const string controlField = "Private Type HolderControl\n    c As Control\nEnd Type";
                const string unsetField = "Dim hc As HolderControl\nReadTag hc.c";
                rows.Add("p2", stored, "z.Tag", unsetField, controlField, "z As Control\nSet z = Form1.Label1");
                rows.Add("p2", stored, "hc.c.Tag", unsetField, controlField, "z As Control\nSet z = Form1.Label1");
                const string form = "Dim a(0) As Form\nSet a(0) = Form1";
                rows.Add("p3", stored, "fp.Label1.Tag", $"{form}\nReadTag a(0)", "", "fp As Form");
                rows.Add("p3", stored, "fp.Label2(0).Tag", $"{form}\nReadTag a(0)", "", "fp As Form");
                rows.Add("p3", stored, "a(0).Label1.Tag", form, "", "");
                rows.Add("lower-case field", stored, "z.Tag",
                    "Dim ha As HolderArray\nSet ha.ac(0) = Form1.Label1\nReadTag ha.ac(0)",
                    "Private Type HolderArray\n    ac(0) As control\nEnd Type", "z As Control");
            }
            return rows;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(IndirectTagRows))]
    public async Task A_held_group_or_ByRef_alias_uses_its_declared_binding(
        string row, string stored, string member, string setup, string declarations, string parameter)
    {
        var parameterLines = parameter.Split('\n');
        var call = parameter.Length > 0;
        var readInProcedure = call && !member.StartsWith("hc.", StringComparison.Ordinal);
        var comparison = CompareTagWithVariant(member);
        var actual = await RunBindingProbe($"""
            Form1.Label1.Tag = {stored}
            Form1.Label2(0).Tag = {stored}
            {setup}
            {(readInProcedure ? "" : comparison)}
            """, declarations: declarations, procedures: call ? $"""
            Private Sub ReadTag({parameterLines[0]})
                {string.Join('\n', parameterLines.Skip(1))}
                {(readInProcedure ? comparison : "")}
            End Sub
            """ : "");

        actual.Should().Equal(ExpectedTagComparison(true, stored), "round 9 row {0}", row);
    }

    [AvaloniaFact]
    public async Task A_held_control_array_group_indexes_the_same_control_as_the_form()
    {
        var actual = await RunBindingProbe("""
            Dim g As Object
            Set g = Form1.Controls("Label2")
            Debug.Print CStr(g(0) Is Form1.Label2(0))
            """);

        actual.Should().Equal("True");
    }

    [AvaloniaTheory]
    [InlineData("p4", "Object", 1)]
    [InlineData("p4", "Object", 2)]
    [InlineData("p5", "Control", 1)]
    [InlineData("p5", "Control", 2)]
    public async Task An_unset_or_Nothing_object_array_element_copies_as_Nothing(string row, string destination, int index)
    {
        var actual = await RunBindingProbe($"""
            Dim s(2) As Label, d() As {destination}, x As Variant
            Set s(0) = Form1.Label1
            Set s(2) = Nothing
            x = s
            d = x
            Debug.Print TypeName(d({index}))
            Debug.Print CStr(IsObject(d({index})))
            Debug.Print CStr(VarType(d({index})))
            Debug.Print CStr(d({index}) Is Nothing)
            """);

        actual.Should().Equal(["Nothing", "True", "9", "True"], "round 9 row {0}", row);
    }

    // The Boolean assignment yields the same answers for both bindings.
    private static string[] ExpectedTagComparison(bool late, string stored) =>
        late || stored == "True" ? ["False", "True"] : ["True", "False"];

    private static string CompareTagWithVariant(string member) => $"""
        Dim v
        v = 9
        Debug.Print CStr({member} < v)
        {PrintCaseResult(member, "Is > 9")}
        """;

    private static string PrintCaseResult(string selector, string condition) => $"""
        Select Case {selector}
            Case {condition}
                Debug.Print "True"
            Case Else
                Debug.Print "False"
        End Select
        """;

    private static string PrintComparison(string member, string comparison) => $"""
        Err.Clear
        answer = {member} {comparison}
        If Err.Number = 0 Then
            Debug.Print CStr(answer)
        Else
            Debug.Print CStr(Err.Number)
        End If
        """;

    private sealed class BindingProbeErrorSink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    internal static async Task<List<string>> RunBindingProbe(
        string body, bool inForm = false, bool withClass = false, string declarations = "", string procedures = "",
        string formCode = "", string? class2Code = null, string projectName = "P", string className = "Class1")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, projectName) { StartsAtSubMain = !inForm };
        var formText = Form.ReplaceLineEndings("\n").Replace("   Begin VB.Label Label1", """
               Begin VB.Label Label3
                  Caption         =   "Label3"
               End
               Begin VB.Label Label2
                  Index           =   0
               End
               Begin VB.Label Label1
            """.ReplaceLineEndings("\n"));
        formText += inForm ? $"\nPrivate Sub Form_Load()\n{body}\nEnd Sub\n" : $"\n{formCode}\n";
        var form = new FormDeserializer().Deserialize(project, formText.ReplaceLineEndings("\r\n"), new BindingProbeErrorSink())!;
        project.AddForm(form);
        if (!inForm)
        {
            var main = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
            main.UpdateCode($"""
                Private Type Holder
                    obj As Object
                    va As Variant
                End Type
                {declarations}

                Sub Main()
                {body}
                End Sub
                {procedures}
                """.ReplaceLineEndings("\r\n"));
            project.AddModule(main);
        }
        if (withClass)
        {
            var cls = new ModuleDefinition(project, className, ModuleKind.ClassModule);
            cls.UpdateCode("Public N As Integer\r\nPublic Property Get P() As Integer\r\nP = 5\r\nEnd Property\r\n");
            project.AddModule(cls);
        }
        if (class2Code is not null)
        {
            var cls = new ModuleDefinition(project, "Class2", ModuleKind.ClassModule);
            cls.UpdateCode(class2Code.ReplaceLineEndings("\r\n"));
            project.AddModule(cls);
        }

        var printed = new List<string>();
        var errors = new List<Exception>();
        void Faulted(VBWindowContext _, Exception e) => errors.Add(e);
        void RuntimeError(VBWindowContext _, VBRunTimeException e) => errors.Add(e);
        void CompileError(VBWindowContext _, VBCompileErrorException e) => errors.Add(e);
        VBDebugConsole.Output += printed.Add;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += RuntimeError;
        VBWindowContext.CompileError += CompileError;
        using var cancel = new CancellationTokenSource();
        try
        {
            var run = inForm
                ? VBLoader.RunForm(form, cancel.Token, out _)
                : VBLoader.RunMadeProgram(project, cancel.Token, out _, null, commandLine: null, waitForForms: false);
            if (inForm)
            {
                Dispatcher.UIThread.RunJobs();
                cancel.Cancel();
            }
            await run;
        }
        finally
        {
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= RuntimeError;
            VBWindowContext.CompileError -= CompileError;
        }
        errors.Should().BeEmpty();
        return printed;
    }

    // ── a numeric property parses a String, rounds half to even, and raises 6, 13 or 94 ──────────

    [AvaloniaTheory]
    [InlineData("Label1.Left = \"300\"", "300", 0)]
    [InlineData("Label1.Left = \"abc\"", "120", 13)]
    [InlineData("Label1.Left = \"\"", "120", 13)]
    [InlineData("Label1.Left = Null", "120", 94)]
    [InlineData("Label1.Left = Empty", "0", 0)]
    [InlineData("Label1.Left = True", "-1", 0)]
    [InlineData("Label1.Left = 1E+20", "120", 6)]
    [InlineData("Label1.Left = \"NaN\"", "120", 13)]
    [InlineData("Label1.Left = \"Infinity\"", "120", 13)]
    [InlineData("Label1.Left = \"-Infinity\"", "120", 13)]
    [InlineData("Label1.Left = \"1.#INF\"", "120", 13)]
    [InlineData("Label1.Left = \"1.#QNAN\"", "120", 13)]
    public async Task A_position_converts_as_a_Single(string assignment, string expected, int expectedErr)
    {
        var (value, err) = await Assign("Label1.Left = 120", assignment, "Label1.Left");

        err.Should().Be(expectedErr);
        value.Should().Be(expected);
    }

    [AvaloniaTheory]
    [InlineData("Timer1.Interval = \"1000\"", "1000", 0)]
    [InlineData("Timer1.Interval = \"abc\"", "500", 13)]
    [InlineData("Timer1.Interval = 2.5", "2", 0)]
    [InlineData("Timer1.Interval = 3.5", "4", 0)]
    [InlineData("Timer1.Interval = Null", "500", 94)]
    [InlineData("Timer1.Interval = 65535", "65535", 0)]
    [InlineData("Timer1.Interval = 65536", "500", 380)]
    [InlineData("Timer1.Interval = True", "500", 380)]
    [InlineData("Timer1.Interval = 3000000000#", "500", 6)]
    public async Task Interval_converts_as_a_Long_and_refuses_what_is_out_of_range(string assignment, string expected, int expectedErr)
    {
        var (value, err) = await Assign("Timer1.Interval = 500", assignment, "Timer1.Interval");

        err.Should().Be(expectedErr);
        value.Should().Be(expected);
    }

    [AvaloniaTheory]
    [InlineData("HScroll1.Value = 50", "50", 0)]
    [InlineData("HScroll1.Value = \"50\"", "50", 0)]
    [InlineData("HScroll1.Value = 100", "100", 0)]
    [InlineData("HScroll1.Value = \"100\"", "100", 0)]
    [InlineData("HScroll1.Value = 2.5", "2", 0)]
    [InlineData("HScroll1.Value = 99.5", "100", 0)]
    [InlineData("HScroll1.Value = Empty", "0", 0)]
    [InlineData("HScroll1.Value = 101", "10", 380)]
    [InlineData("HScroll1.Value = 150", "10", 380)]
    [InlineData("HScroll1.Value = \"150\"", "10", 380)]
    [InlineData("HScroll1.Value = -1", "10", 380)]
    [InlineData("HScroll1.Value = \"-1\"", "10", 380)]
    [InlineData("HScroll1.Value = True", "10", 380)]
    [InlineData("HScroll1.Value = \"abc\"", "10", 13)]
    public async Task A_scroll_bar_Value_converts_and_refuses_what_is_outside_Min_to_Max(string assignment, string expected, int expectedErr)
    {
        // Avalonia would clamp 150 to 100. VB6 refuses it with 380, a String included.
        var (value, err) = await Assign("HScroll1.Value = 10", assignment, "HScroll1.Value");

        err.Should().Be(expectedErr);
        value.Should().Be(expected);
    }

    [AvaloniaTheory]
    [InlineData("50", "50", 0)]
    [InlineData("0", "0", 0)]
    [InlineData("100", "100", 0)]
    [InlineData("150", "100", 380)]
    [InlineData("-1", "100", 380)]
    [InlineData("\"50\"", "50", 0)]
    [InlineData("\"abc\"", "100", 13)]
    [InlineData("Empty", "0", 0)]
    [InlineData("True", "100", 380)]
    [InlineData("2.5", "2", 0)]
    [InlineData("99.5", "100", 0)]
    public async Task A_reversed_scroll_bar_converts_and_checks_Value(string expression, string expected, int expectedErr)
    {
        var (value, err) = await Assign("HScroll2.Value = 100", $"HScroll2.Value = {expression}", "HScroll2.Value");

        err.Should().Be(expectedErr);
        value.Should().Be(expected);
    }

    [AvaloniaTheory]
    [InlineData("HScrollBar")]
    [InlineData("VScrollBar")]
    public void A_reversed_scroll_bar_loads_and_maps_thumb_positions(string controlType)
    {
        var (_, canvas, _, _) = ContainerRuntimeHarness.Spawn(Form.Replace("VB.HScrollBar", "VB." + controlType));
        var bar = (HexIDE.Runtime.BuiltinControls.VBScrollBar)canvas.Children[0];

        bar.VbMin.Should().Be(100);
        bar.VbMax.Should().Be(0);
        bar.Minimum.Should().Be(0);
        bar.Maximum.Should().Be(100);
        bar.Value.Should().Be(0);
        AvaloniaInteroperability.TryGet(bar, VBProperties.ValueProperty, out var loaded).Should().BeTrue();
        loaded.Value.Should().Be(100);
        bar.Value = 100;
        AvaloniaInteroperability.TryGet(bar, VBProperties.ValueProperty, out var moved).Should().BeTrue();
        moved.Value.Should().Be(0);
    }

    private const string ThreeItems = "List1.AddItem \"a\"\r\nList1.AddItem \"b\"\r\nList1.AddItem \"c\"\r\n"
                                      + "Combo1.AddItem \"a\"\r\nCombo1.AddItem \"b\"\r\nCombo1.AddItem \"c\"\r\n";

    [AvaloniaTheory]
    [InlineData("List1.ListIndex = 2", "2", 0)]
    [InlineData("List1.ListIndex = -1", "-1", 0)]                // nothing selected
    [InlineData("List1.ListIndex = \"1\"", "1", 0)]
    [InlineData("List1.ListIndex = True", "-1", 0)]              // True is -1, which is in range
    [InlineData("List1.ListIndex = Empty", "0", 0)]
    [InlineData("List1.ListIndex = 1.5", "2", 0)]
    [InlineData("List1.ListIndex = 2.5", "2", 0)]
    [InlineData("List1.ListIndex = 3", "0", 380)]
    [InlineData("List1.ListIndex = \"3\"", "0", 380)]
    [InlineData("List1.ListIndex = -2", "0", 380)]
    [InlineData("List1.ListIndex = 40000", "0", 6)]              // an Integer, so Overflow before the range
    [InlineData("List1.ListIndex = Null", "0", 94)]
    [InlineData("List1.ListIndex = \"abc\"", "0", 13)]
    [InlineData("Combo1.ListIndex = 2", "2", 0)]
    [InlineData("Combo1.ListIndex = 3", "0", 380)]
    [InlineData("Combo1.ListIndex = -2", "0", 380)]
    [InlineData("Combo1.ListIndex = \"1\"", "1", 0)]
    public async Task ListIndex_converts_as_an_Integer_and_refuses_what_is_not_an_item(string assignment, string expected, int expectedErr)
    {
        // Three items in each, reset to the first. Avalonia would drop an index past the end rather than refuse it.
        var target = assignment[..assignment.IndexOf(" =", StringComparison.Ordinal)];

        var (value, err) = await Assign(ThreeItems + target + " = 0", assignment, target);

        err.Should().Be(expectedErr);
        value.Should().Be(expected);
    }

    [AvaloniaTheory]
    [InlineData("0", 380)]
    [InlineData("-1", 0)]
    [InlineData("-2", 380)]
    public async Task An_empty_list_takes_only_minus_one(string index, int expectedErr)
    {
        var (value, err) = await Assign("Err.Clear", $"List2.ListIndex = {index}", "List2.ListIndex");

        err.Should().Be(expectedErr);
        value.Should().Be("-1");
    }

    // ── a Boolean property converts as CBool does ─────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("Command1.Enabled = Empty", "False", 0)]
    [InlineData("Command1.Enabled = 0", "False", 0)]
    [InlineData("Command1.Enabled = Null", "True", 94)]
    [InlineData("Command1.Enabled = \"\"", "True", 13)]
    [InlineData("Command1.Enabled = \"NaN\"", "True", 13)]      // CBool("NaN") is 13, measured; it used to be True
    public async Task Enabled_converts_as_CBool(string assignment, string expected, int expectedErr)
    {
        var (value, err) = await Assign("Command1.Enabled = True", assignment, "Command1.Enabled");

        err.Should().Be(expectedErr);
        value.Should().Be(expected);
    }

    // ── an enum property converts as an Integer, then refuses a value it does not have (380) ───────

    [AvaloniaTheory]
    [InlineData("Check1.Value = 1", "1", 0)]
    [InlineData("Check1.Value = \"1\"", "1", 0)]
    [InlineData("Check1.Value = 2", "2", 0)]
    [InlineData("Check1.Value = 1.5", "2", 0)]
    [InlineData("Check1.Value = 1.6", "2", 0)]
    [InlineData("Check1.Value = 2.5", "2", 0)]
    [InlineData("Check1.Value = 2.6", "0", 380)]
    [InlineData("Check1.Value = 3", "0", 380)]
    [InlineData("Check1.Value = -1", "0", 380)]
    [InlineData("Check1.Value = True", "0", 380)]
    [InlineData("Check1.Value = \"abc\"", "0", 13)]
    [InlineData("Check1.Value = \"\"", "0", 13)]
    [InlineData("Check1.Value = Null", "0", 94)]
    [InlineData("Check1.Value = 40000", "0", 6)]
    public async Task CheckBox_Value_converts_as_an_Integer_from_0_to_2(string assignment, string expected, int expectedErr)
    {
        var (value, err) = await Assign("Check1.Value = 0", assignment, "Check1.Value");

        err.Should().Be(expectedErr);
        value.Should().Be(expected);
    }

    // VB6 ordinary-form rows: docs/vb6-fidelity-oracle/a-form-based-games-runtime-surface.md.
    [AvaloniaFact]
    public void Checking_an_unchecked_CheckBox_from_code_raises_Click_during_the_assignment()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Form1.Check1.Value = 1
            Debug.Print "first assignment returned"
            Form1.Check1.Value = 1
            Debug.Print "second assignment returned"
            DoEvents
            """, ordinaryForm: true, designerLines: """
               Begin VB.CheckBox Check1
                  TabIndex = 0
               End
            """, form1Events: """
            Private Sub Check1_Click()
                Debug.Print "Click|" & Check1.Value
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Log.Should().Equal("Form1 Initialize", "Form1 Load", "Form1 Resize", "Form1 Activate",
            "Click|1", "first assignment returned", "second assignment returned");
    }

    // VB6 SP6, native and p-code, 2026-12-23 (#8237): the value it has, the one it's given, and the state it's in.
    [AvaloniaTheory]
    [InlineData(0, 1, "", "Click|1")]
    [InlineData(1, 0, "", "Click|0")]
    [InlineData(0, 2, "", "Click|2")]
    [InlineData(2, 1, "", "Click|1")]
    [InlineData(1, 2, "", "Click|2")]
    [InlineData(2, 0, "", "Click|0")]
    [InlineData(0, 0, "", null)]
    [InlineData(1, 1, "", null)]
    [InlineData(2, 2, "", null)]
    [InlineData(0, 1, "Form1.Check1.Enabled = False", "Click|1")]
    [InlineData(1, 0, "Form1.Check1.Visible = False", "Click|0")]
    public void Every_change_of_a_CheckBoxs_Value_from_code_raises_one_Click(int from, int to, string state, string? click)
    {
        var run = MDIChildRuntimeTests.Run($"""
            Form1.Show
            DoEvents
            Form1.Check1.Value = {from}
            {state}
            Debug.Print "from here"
            Form1.Check1.Value = {to}
            Debug.Print "returned"
            DoEvents
            """, ordinaryForm: true, designerLines: """
               Begin VB.CheckBox Check1
                  TabIndex = 0
               End
            """, form1Events: """
            Private Sub Check1_Click()
                Debug.Print "Click|" & Check1.Value
            End Sub
            """);

        run.Errors.Should().BeEmpty();
        run.Log.SkipWhile(line => line != "from here").Skip(1).Should().Equal(click is null ? ["returned"] : new[] { click, "returned" });
    }

    [AvaloniaTheory]
    [InlineData("\"2\"", "2", 0)]
    [InlineData("1", "1", 0)]
    [InlineData("2", "2", 0)]
    [InlineData("3", "3", 0)]
    [InlineData("4", "4", 0)]
    [InlineData("5", "5", 0)]
    [InlineData("6", "6", 0)]
    [InlineData("7", "7", 0)]
    [InlineData("8", "8", 0)]
    [InlineData("9", "9", 0)]
    [InlineData("10", "10", 0)]
    [InlineData("11", "11", 0)]
    [InlineData("12", "12", 0)]
    [InlineData("13", "13", 0)]
    [InlineData("14", "14", 0)]
    [InlineData("15", "15", 0)]
    [InlineData("99", "99", 0)]
    [InlineData("16", "2", 380)]
    [InlineData("17", "2", 380)]
    [InlineData("98", "2", 380)]
    [InlineData("-1", "2", 380)]
    [InlineData("True", "2", 380)]
    [InlineData("40000", "2", 6)]
    public async Task MousePointer_reads_back_the_value_set(string value, string expected, int expectedErr)
    {
        var (actual, err) = await Assign("Label1.MousePointer = 2", $"Label1.MousePointer = {value}", "Label1.MousePointer");

        err.Should().Be(expectedErr);
        actual.Should().Be(expected);
    }

    [AvaloniaFact]
    public async Task MousePointer_keeps_the_loaded_value_and_can_reset_to_Default()
    {
        var form = Form.Replace("Begin VB.Label Label1", "Begin VB.Label Label1\r\n      MousePointer = 2");
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(form);
        var debug = await RunInOracleLocale(ctx, env,
            "Debug.Print Label1.MousePointer\r\nLabel1.MousePointer = 0\r\nDebug.Print Label1.MousePointer\r\n");

        Convert.ToInt32(debug[0].Value).Should().Be(2);
        Convert.ToInt32(debug[1].Value).Should().Be(0);
    }

    // ── a colour converts as a Long, then refuses what is not an OLE colour (380) ─────────────────

    [AvaloniaTheory]
    [InlineData("\"255\"", 0, 0xFF)]
    [InlineData("255.6", 0, 0x100)]
    [InlineData("\"&HFF\"", 0, 0xFF)]
    [InlineData("&HFFFFFF", 0, 0xFFFFFF)]
    [InlineData("&H80000005", 0, unchecked((int)0x80000005))]     // a system colour
    [InlineData("&H80000018", 0, unchecked((int)0x80000018))]     // the last one
    [InlineData("\"-2147483633\"", 0, unchecked((int)0x8000000F))]
    [InlineData("&H80000019", 380, 0)]
    [InlineData("&H8000001A", 380, 0)]
    [InlineData("&H80000020", 380, 0)]
    [InlineData("&H1010000", 380, 0)]      // past the last palette index
    [InlineData("&H3000000", 380, 0)]
    [InlineData("&HFF00", 380, 0)]         // an Integer literal, so -256
    [InlineData("-2", 380, 0)]
    [InlineData("True", 380, 0)]
    [InlineData("1E+20", 6, 0)]
    [InlineData("Null", 94, 0)]
    public async Task BackColor_accepts_what_OLE_accepts_as_a_colour(string value, int expectedErr, int expectedOle)
    {
        // The colour is read from the control: VB6 code reads it back as HexIDE's own colour value rather than
        // VB6's Long (#789). A refused value leaves the reset colour, 0, in place.
        var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn(Form);

        var debug = await RunInOracleLocale(ctx, env,
            $"On Error Resume Next\r\nText1.BackColor = 0\r\nErr.Clear\r\nText1.BackColor = {value}\r\nDebug.Print Err.Number\r\n");

        debug[0].Value.Should().Be(expectedErr);
        ColourOf(canvas, "Text1").Should().Be(VBColor.FromOle(expectedOle));
    }

    // Measured in #786, docs/vb6-fidelity-oracle/assigning-to-a-control-property.md.
    [AvaloniaTheory]
    [InlineData("&H1000000", "16777216", 0)]
    [InlineData("&H1000001", "16777217", 0)]
    [InlineData("&H100000F", "16777231", 0)]
    [InlineData("&H100FFFF", "16842751", 0)]
    [InlineData("&H10000FF", "16777471", 0)]
    [InlineData("&H1010000", "0", 380)]
    [InlineData("&H2000001", "33554433", 0)]
    [InlineData("&H2808080", "41975936", 0)]
    [InlineData("&H2FFFFFF", "50331647", 0)]
    [InlineData("\"&H1000001\"", "16777217", 0)]
    [InlineData("16777217#", "16777217", 0)]
    public async Task A_palette_colour_reads_back_as_given(string value, string expected, int expectedErr)
    {
        var (actual, err) = await Assign("Label1.BackColor = 0", $"Label1.BackColor = {value}", "Label1.BackColor");

        actual.Should().Be(expected);
        err.Should().Be(expectedErr);
    }

    // The source colours below come from the .frm, or are the control's default, with nothing assigned at run time
    // first: a run-time assignment would hide a colour the control failed to load. A Label's and a TextBox's did,
    // until #795.

    [AvaloniaTheory]
    [InlineData("Text1.BackColor = Picture1.BackColor", "Text1", "BackColor", 0xFF)]
    [InlineData("Text1.BackColor = Picture2.BackColor", "Text1", "BackColor", unchecked((int)0x8000000F))]
    [InlineData("Text1.ForeColor = Picture1.ForeColor", "Text1", "ForeColor", 0xFF0000)]
    [InlineData("Dim saved As Variant\r\nsaved = Picture1.BackColor\r\nPicture1.BackColor = 0\r\nPicture1.BackColor = saved", "Picture1", "BackColor", 0xFF)]
    [InlineData("Picture1.BackColor = Label1.BackColor", "Picture1", "BackColor", 0xFF00)]
    [InlineData("Picture1.BackColor = Text1.BackColor", "Picture1", "BackColor", unchecked((int)0x80000005))]
    [InlineData("Text1.ForeColor = Label1.ForeColor", "Text1", "ForeColor", unchecked((int)0x80000012))]
    public async Task A_colour_from_the_form_can_be_copied_or_saved_and_restored(string code, string target, string property, int expectedOle)
    {
        var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn(Form);

        var debug = await RunInOracleLocale(ctx, env, "On Error Resume Next\r\n" + code + "\r\nDebug.Print Err.Number\r\n");

        debug[0].Value.Should().Be(0);
        ColourOf(canvas, target, property == "ForeColor" ? VBProperties.ForeColorProperty : null)
            .Should().Be(VBColor.FromOle(expectedOle));
    }

    [AvaloniaFact]
    public async Task A_colour_shown_as_text_is_its_Long()
    {
        // Measured: a system colour reads back as a negative Long, and CStr of it is that number.
        var (value, err) = await Assign("Label1.Caption = \"\"", "Label1.Caption = Picture2.BackColor", "Label1.Caption");

        err.Should().Be(0);
        value.Should().Be("-2147483633");
    }

    [AvaloniaTheory]
    [InlineData("Label1.Caption = Text1.BackColor", "-2147483643")]   // a TextBox's default, measured
    [InlineData("Label1.Caption = Text1.ForeColor", "-2147483640")]
    [InlineData("Label1.Caption = Label1.BackColor", "65280")]        // from the form
    [InlineData("Label1.Caption = Label1.ForeColor", "-2147483630")]  // a Label's default, measured
    [InlineData("Label1.Caption = List1.ForeColor", "-2147483640")]   // a list's: the window text, measured
    [InlineData("Label1.Caption = List1.BackColor", "-2147483643")]
    [InlineData("Label1.Caption = Combo1.ForeColor", "-2147483640")]
    [InlineData("Label1.Caption = Combo1.BackColor", "-2147483643")]
    public async Task A_Labels_or_TextBoxs_colour_from_the_form_reads_back_as_its_Long(string assignment, string expected)
    {
        // These were refused until #795, because neither control held its form colours where a read could find them.
        var (value, err) = await Assign("Label1.Caption = \"\"", assignment, "Label1.Caption");

        err.Should().Be(0);
        value.Should().Be(expected);
    }

    // vb6.exe SP6, native and p-code: https://github.com/hexide-io/HexIDE/issues/7568, oracle PR #7682.
    [AvaloniaTheory]
    [InlineData("Dim c\r\nc = HScroll1.ForeColor")]
    [InlineData("Dim c\r\nc = HScroll1.BackColor")]
    [InlineData("HScroll1.ForeColor = vbRed")]
    [InlineData("HScroll1.BackColor = vbRed")]
    public async Task A_scroll_bar_colour_raises_trappable_438(string code)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var debug = await RunInOracleLocale(ctx, env, "On Error Resume Next\r\n" + code + "\r\nDebug.Print Err.Number\r\n");
        debug.Single().Value.Should().Be(438);
    }

    [AvaloniaTheory]
    [InlineData("Dim v\nv = Timer1.ForeColor", 438)]
    [InlineData("Dim o As Object\nSet o = Timer1\no.Parent = 5", 9)]
    [InlineData("Dim o As Object\nSet o = Timer1\nSet o.Parent = Nothing", 383)]
    public async Task Invalid_Timer_member_access_raises_a_trappable_error(string code, int error)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var debug = await RunInOracleLocale(ctx, env, "On Error Resume Next\n" + code + "\nDebug.Print Err.Number\n");
        debug.Single().Value.Should().Be(error);
    }

    [AvaloniaFact]
    public async Task A_colour_the_program_has_set_reads_back_as_set()
    {
        var (value, err) = await Assign("Text1.BackColor = &HFF&", "Label1.Caption = Text1.BackColor", "Label1.Caption");

        err.Should().Be(0);
        value.Should().Be("255");
    }

    // ── what is not a value to convert fails clearly rather than storing something wrong ──────────

    // Default TextBox value and property coercions: assigning-to-a-control-property.md (#790, #4520).
    [AvaloniaTheory]
    [InlineData("Text1", "Label1.Caption", "Text1", 0)]
    [InlineData("", "Command1.Enabled", "True", 13)]
    [InlineData("300", "Label1.Left", "300", 0)]
    [InlineData("Text1", "Label1.Tag", "Text1", 0)]
    public async Task A_TextBox_on_the_right_supplies_Text(string text, string property, string expected, int error)
    {
        var (value, err) = await Assign($"Text1.Text = \"{text}\"", property + " = Text1", property);
        err.Should().Be(error);
        value.Should().Be(expected);
    }

    [AvaloniaFact]
    public async Task An_array_on_the_right_is_not_converted()
    {
        (await Refusal("Dim a(2) As Integer\r\nLabel1.Caption = a")).Should().Contain("Caption");
    }

    [Fact]
    public void An_object_reference_is_not_converted()
    {
        // Asked of the conversion directly: in this harness VB code has no object to hand over. New makes only a
        // class module's instances, and `Label1.Caption = o` with o set to Nothing never reaches the conversion.
        var act = () => AvaloniaInteroperability.ConvertForAssignment(VBProperties.CaptionProperty, Vb6Value.Nothing);

        act.Should().Throw<NotImplementedException>().Which.Message.Should().Contain("Caption");
    }
}
