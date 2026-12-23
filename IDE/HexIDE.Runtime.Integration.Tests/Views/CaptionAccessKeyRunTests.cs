using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using static HexIDE.Runtime.Integration.Tests.Views.UserControlKeyTests;
using AvaloniaKey = Avalonia.Input.Key;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Alt and a letter that a caption marks, on a running form (#7908). Every row was measured on vb6.exe SP6, native and p-code,
/// with real keys on 2026-12-23, unless its comment says otherwise: "Where an access key goes", on the oracle page about a
/// caption's access key. The focus starts in the TextBox Start, first in tab order.
/// </summary>
public class CaptionAccessKeyRunTests
{
    private const string Start = "Start";

    private static string Text(string name, int tab, string extra = "") => Block("VB.TextBox", name, tab, extra: extra);

    private static string Label(int tab, string caption = "&N", string name = "Label1", string extra = "") =>
        Block("VB.Label", name, tab, extra: $"Caption = \"{caption}\"\n{extra}");

    private static string Button(int tab, string caption = "", string name = "Cmd", string extra = "") =>
        Block("VB.CommandButton", name, tab, extra: $"Caption = \"{caption}\"\n{extra}");

    private static Run Form(string blocks, string validate = "")
    {
        // Every control the form holds logs its own events, whichever are there.
        var code = string.Concat(new[] { Start, "T1", "T2", "Cmd", "Cmd2", "Chk" }.SelectMany(name =>
            new[] { "Click", "GotFocus", "LostFocus" }.Where(ev => ev != "Click" || name[0] == 'C')
                .Select(ev => blocks.Contains($" {name}\n")
                    ? $"Private Sub {name}_{ev}()\nDebug.Print \"{name}_{ev}\"\nEnd Sub\n" : "")));
        var run = new Run("", blocks: blocks, formCode: code + validate);
        run.Named(Start).Focus();
        run.Lib.Printed.Clear();
        return run;
    }

    // Run.Named walks the logical tree, which leaves out what a Frame holds.
    private static string? Focused(Run run) => run.Window.GetVisualDescendants().OfType<Control>()
        .Where(c => c.IsKeyboardFocusWithin).Select(VBProps.GetName).LastOrDefault(name => !string.IsNullOrEmpty(name));

    private static string[] Log(Run run) => run.Lib.Printed.Select(v => v.Value?.ToString() ?? "").ToArray();

    [AvaloniaTheory]
    [InlineData("VB.Label", "&Name:", AvaloniaKey.N)]
    [InlineData("VB.Label", "&Quick &Yak", AvaloniaKey.Q)]
    [InlineData("VB.Label", "&Quick &Yak", AvaloniaKey.Y)]
    [InlineData("VB.Label", "Pre_&Vex", AvaloniaKey.V)]
    [InlineData("VB.Frame", "&Xen", AvaloniaKey.X)]
    [InlineData("VB.Frame", "Fra_&Xen", AvaloniaKey.X)]
    public void A_label_and_a_frame_pass_every_letter_they_mark_to_the_next_control(string type, string caption, Key key)
    {
        using var run = Form(Text(Start, 0) + Block(type, "Marked", 1, extra: $"Caption = \"{caption}\"") + Text("T1", 2) + Text("T2", 3));
        run.Key(key);
        run.Named(Start).IsFocused.Should().BeTrue("the letter alone is typed");
        run.Key(key, KeyModifiers.Alt);
        run.Named("T1").IsFocused.Should().BeTrue();
        Log(run).Should().Equal("Start_LostFocus", "T1_GotFocus");
    }

    [AvaloniaTheory]
    [InlineData("VB.TextBox", "Enabled = 0")]
    [InlineData("VB.TextBox", "Visible = 0")]
    [InlineData("VB.TextBox", "TabStop = 0")]
    [InlineData("VB.Label", "Caption = \"Plain\"")]
    [InlineData("VB.Frame", "Caption = \"Empty\"")]
    public void It_goes_past_a_control_the_Tab_key_would_not_stop_at(string type, string setting)
    {
        using var run = Form(Text(Start, 0) + Label(1) + Block(type, "Between", 2, extra: setting) + Text("T2", 3));
        run.Key(AvaloniaKey.N, KeyModifiers.Alt);
        run.Named("T2").IsFocused.Should().BeTrue();
    }

    [AvaloniaFact]
    public void It_goes_into_a_frame_and_out_of_one()
    {
        using (var run = Form(Text(Start, 0) + Label(1) + Block("VB.Frame", "Frame1", 2, child: Text("T1", 3)) + Text("T2", 4)))
        {
            run.Key(AvaloniaKey.N, KeyModifiers.Alt);
            Focused(run).Should().Be("T1");
        }
        using (var run = Form(Text(Start, 0) + Block("VB.Frame", "Frame1", 1, child: Label(2)) + Text("T2", 3)))
        {
            run.Key(AvaloniaKey.N, KeyModifiers.Alt);
            run.Named("T2").IsFocused.Should().BeTrue();
        }
    }

    [AvaloniaFact]
    public void A_button_or_a_check_box_next_is_clicked_and_then_takes_the_focus()
    {
        using (var run = Form(Text(Start, 0) + Label(1) + Button(2, "Plain")))
        {
            run.Key(AvaloniaKey.N, KeyModifiers.Alt);
            Log(run).Should().Equal("Cmd_Click", "Start_LostFocus", "Cmd_GotFocus");
        }
        using (var run = Form(Text(Start, 0) + Label(1) + Block("VB.CheckBox", "Chk", 2, extra: "Caption = \"Plain\"")))
        {
            run.Key(AvaloniaKey.N, KeyModifiers.Alt);
            Log(run).Should().Equal("Chk_Click", "Start_LostFocus", "Chk_GotFocus");
        }
    }

    [AvaloniaFact]
    public void The_last_label_wraps_to_the_first_control_that_can_take_it()
    {
        using (var run = Form(Text("T1", 0, "Enabled = 0") + Text("T2", 1) + Text(Start, 2) + Label(3)))
        {
            run.Key(AvaloniaKey.N, KeyModifiers.Alt);
            run.Named("T2").IsFocused.Should().BeTrue();
        }
        using (var run = Form(Button(0, "Plain") + Text(Start, 1) + Label(2)))
        {
            run.Key(AvaloniaKey.N, KeyModifiers.Alt);
            Log(run).Should().Equal("Cmd_Click", "Start_LostFocus", "Cmd_GotFocus");
        }
    }

    public static TheoryData<string, string, string[]> Shared() => new()
    {
        { "Label, its TextBox, CommandButton", Label(1) + Text("T1", 2) + Button(3, "&N"), ["T1", "Cmd", "T1"] },
        { "CommandButton, Label, its TextBox", Button(1, "&N") + Label(2) + Text("T1", 3), ["Cmd", "T1", "Cmd"] },
        { "two Labels, each with a TextBox", Label(1) + Text("T1", 2) + Label(3, name: "Label2") + Text("T2", 4), ["T1", "T2", "T1"] },
        { "two CommandButtons", Button(1, "&N") + Button(2, "&N", "Cmd2"), ["Cmd", "Cmd2", "Cmd"] },
        { "Label, CommandButton, Label, TextBox", Label(1) + Button(2, "Plain") + Label(3, name: "Label2") + Text("T1", 4), ["Cmd", "T1", "Cmd"] },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Shared))]
    public void A_letter_two_share_goes_round_them_and_never_clicks(string what, string blocks, string[] focused)
    {
        using var run = Form(Text(Start, 0) + blocks);
        foreach (var name in focused)
        {
            run.Key(AvaloniaKey.N, KeyModifiers.Alt);
            run.Named(name).IsFocused.Should().BeTrue(what);
        }
        Log(run).Should().NotContain(line => line.EndsWith("_Click"));
    }

    [AvaloniaTheory]
    [InlineData("Enabled = 0")]
    [InlineData("Visible = 0")]
    [InlineData("UseMnemonic = 0")]
    public void A_label_that_is_disabled_hidden_or_without_mnemonics_has_no_key(string setting)
    {
        using var run = Form(Text(Start, 0) + Label(1, extra: setting) + Text("T1", 2));
        run.Key(AvaloniaKey.N, KeyModifiers.Alt);
        run.Named(Start).IsFocused.Should().BeTrue();
        Log(run).Should().BeEmpty();
    }

    [AvaloniaFact]
    public void A_disabled_button_does_not_share_the_letter_so_the_other_is_clicked_each_time()
    {
        using var run = Form(Text(Start, 0) + Button(1, "&N", extra: "Enabled = 0") + Button(2, "&N", "Cmd2"));
        run.Key(AvaloniaKey.N, KeyModifiers.Alt);
        run.Key(AvaloniaKey.N, KeyModifiers.Alt);
        Log(run).Where(line => line.EndsWith("_Click")).Should().Equal("Cmd2_Click", "Cmd2_Click");
    }

    [AvaloniaTheory]
    [InlineData("&One &Wide", AvaloniaKey.O)]
    [InlineData("&One &Wide", AvaloniaKey.W)]
    [InlineData("Hex_&Kit", AvaloniaKey.K)]
    [InlineData("&Go", AvaloniaKey.G)]
    public void A_button_answers_to_every_letter_it_marks_and_clicks_before_it_takes_the_focus(string caption, Key key)
    {
        using var run = Form(Text(Start, 0) + Button(1, caption));
        run.Key(key, KeyModifiers.Alt);
        Log(run).Should().Equal("Cmd_Click", "Start_LostFocus", "Cmd_GotFocus");
    }

    [AvaloniaFact]
    public void A_letter_that_answers_raises_no_KeyDown_and_one_that_does_not_still_does()
    {
        using var run = new Run("", blocks: Text(Start, 0) + Label(1) + Text("T1", 2),
            formCode: "Private Sub Start_KeyDown(KeyCode As Integer, Shift As Integer)\nDebug.Print CStr(KeyCode)\nEnd Sub\n");
        run.Named(Start).Focus();
        run.Key(AvaloniaKey.B, KeyModifiers.Alt);
        run.Key(AvaloniaKey.N, KeyModifiers.Alt);
        Log(run).Should().Equal("66");
    }

    // A hidden container stays visible to Avalonia. A hidden Label's key does nothing in VB6 and a hidden TextBox is passed over;
    // that a hidden Frame and what it holds are the same follows from those, and wasn't run there.
    [AvaloniaFact]
    public void A_hidden_frame_has_no_key()
    {
        using var run = Form(Text(Start, 0) + Block("VB.Frame", "Marked", 1, extra: "Caption = \"&N\"\nVisible = 0") + Text("T1", 2));
        run.Key(AvaloniaKey.N, KeyModifiers.Alt);
        run.Named(Start).IsFocused.Should().BeTrue();
        Log(run).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("VB.Frame")]
    [InlineData("VB.PictureBox")]
    public void What_a_hidden_container_holds_is_passed_over_and_has_no_key(string type)
    {
        using var run = Form(Text(Start, 0) + Label(1) + Block(type, "Box", 2, Button(3, "&K"), "Visible = 0") + Text("T1", 4));
        run.Key(AvaloniaKey.K, KeyModifiers.Alt);
        run.Named(Start).IsFocused.Should().BeTrue();
        run.Key(AvaloniaKey.N, KeyModifiers.Alt);
        run.Named("T1").IsFocused.Should().BeTrue();
        Log(run).Should().Equal("Start_LostFocus", "T1_GotFocus");
    }

    public static TheoryData<string, string, string[]> Asking() => new()
    {
        { "a Label's, to a TextBox", Label(1) + Text("T1", 2), ["Start_LostFocus", "T1_GotFocus"] },
        { "a Frame's, to the TextBox in it", Block("VB.Frame", "Frame1", 1, Text("T1", 2), "Caption = \"&N\""), ["Start_LostFocus", "T1_GotFocus"] },
        { "a Label's, to a CommandButton", Label(1) + Button(2, "Plain"), ["Cmd_Click", "Start_LostFocus", "Cmd_GotFocus"] },
        { "a Label's, to a CheckBox", Label(1) + Block("VB.CheckBox", "Chk", 2, extra: "Caption = \"Plain\""), ["Chk_Click", "Start_LostFocus", "Chk_GotFocus"] },
        { "a CommandButton's own", Button(1, "&N"), ["Cmd_Click", "Start_LostFocus", "Cmd_GotFocus"] },
        { "a CheckBox's own", Block("VB.CheckBox", "Chk", 1, extra: "Caption = \"&N\""), ["Chk_Click", "Start_LostFocus", "Chk_GotFocus"] },
        { "two that share it", Button(1, "&N") + Button(2, "&N", "Cmd2"), ["Start_LostFocus", "Cmd_GotFocus"] },
    };

    // The oracle page about Validate has Alt and a Label's, a Frame's, a CommandButton's and a CheckBox's letter: Validate first, and
    // nothing for the target when it cancels. A Label before a button, and two that share a letter, put that together with #7908's rows.
    [AvaloniaTheory]
    [MemberData(nameof(Asking))]
    public void A_letter_asks_Validate_once_and_first_and_does_nothing_when_it_cancels(string what, string blocks, string[] allowed)
    {
        foreach (var cancel in new[] { false, true })
        {
            using var run = Form(Text(Start, 0) + blocks,
                $"Private Sub Start_Validate(Cancel As Boolean)\nDebug.Print \"Start_Validate\"\nCancel = {cancel}\nEnd Sub\n");
            run.Key(AvaloniaKey.N, KeyModifiers.Alt);
            string[] rest = cancel ? [] : allowed;
            Log(run).Should().Equal(["Start_Validate", .. rest], $"{what}, Cancel {cancel}");
            run.Named(Start).IsFocused.Should().Be(cancel, what);
        }
    }

    [AvaloniaFact]
    public void A_letter_asks_nothing_on_the_way_to_a_control_whose_CausesValidation_is_False()
    {
        using var run = Form(Text(Start, 0) + Label(1) + Text("T1", 2, "CausesValidation = 0"),
            "Private Sub Start_Validate(Cancel As Boolean)\nDebug.Print \"Start_Validate\"\nCancel = True\nEnd Sub\n");
        run.Key(AvaloniaKey.N, KeyModifiers.Alt);
        Log(run).Should().Equal("Start_LostFocus", "T1_GotFocus");
    }

    // Not run in VB6: a control from Windows Common Controls or the rich text one. The Tab key stops at each here, so the letter does.
    [AvaloniaTheory]
    [InlineData("MSComctlLib.TreeView")]
    [InlineData("MSComctlLib.ListView")]
    [InlineData("MSComctlLib.TabStrip")]
    [InlineData("RichTextLib.RichTextBox")]
    public void A_labels_letter_stops_at_a_control_from_a_library(string type)
    {
        using var run = Form(Text(Start, 0) + Label(1) + Block(type, "Ocx", 2) + Button(3));
        run.Key(AvaloniaKey.N, KeyModifiers.Alt);
        Focused(run).Should().Be("Ocx");
        Log(run).Should().Equal("Start_LostFocus");
    }

    // Not measured in VB6: a menu that marks the same letter. It keeps it, as it did before Labels had keys. The bar in the
    // window is pinned, as RuntimeMenuFocusTests pins it: on macOS a running form's menu is the system's.
    [AvaloniaFact]
    public void A_menu_with_the_same_letter_keeps_it()
    {
        var systemMenuBar = FormNativeMenu.UseSystemMenuBar;
        FormNativeMenu.UseSystemMenuBar = false;
        try { TheMenuKeepsItsLetter(); }
        finally { FormNativeMenu.UseSystemMenuBar = systemMenuBar; }
    }

    private static void TheMenuKeepsItsLetter()
    {
        using var run = Form(Text(Start, 0) + Label(1) + Text("T1", 2)
            + "Begin VB.Menu mnuNew\nCaption = \"&New\"\nBegin VB.Menu mnuItem\nCaption = \"Item\"\nEnd\nEnd\n");
        // As the keyboard sends it: the menu bar opens on the Alt key's own events.
        run.Window.KeyPress(AvaloniaKey.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
        run.Window.KeyPress(AvaloniaKey.N, RawInputModifiers.Alt, PhysicalKey.N, "n");
        run.Window.KeyRelease(AvaloniaKey.N, RawInputModifiers.Alt, PhysicalKey.N, "n");
        run.Window.KeyRelease(AvaloniaKey.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
        run.Window.GetVisualDescendants().OfType<Menu>().SelectMany(menu => menu.Items.OfType<MenuItem>()).Should().Contain(item => item.IsSubMenuOpen);
        run.Named("T1").IsFocused.Should().BeFalse();
    }
}
