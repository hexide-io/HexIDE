using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.IDE;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.RichText;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class RichTextBoxInputTests
{
    private sealed class Recorder : Decorator, IModuleExecutionRoot
    {
        public List<string> Calls { get; } = new();
        public List<Vb6Value> KeyPressCodes { get; } = new();
        public void ExecuteSub(string name, IReadOnlyList<Vb6Value>? args = null)
        {
            Calls.Add(name);
            if (name.EndsWith("_KeyPress", StringComparison.Ordinal)) KeyPressCodes.Add(args![0]);
        }
    }

    private static (Window Window, VBRichTextBox Box, Recorder Events) Open(string text)
    {
        var box = new VBRichTextBox();
        box.SetText(text);
        VBProps.SetName(box, "r");
        var recorder = new Recorder { Child = box };
        var window = new Window { Content = recorder, Width = 300, Height = 100 };
        window.Show();
        window.UpdateLayout();
        box.Focus();
        recorder.Calls.Clear();
        return (window, box, recorder);
    }

    [AvaloniaFact]
    public void Typing_replaces_the_selection_keeps_its_format_and_raises_selection_before_change()
    {
        var (window, box, events) = Open("alpha beta gamma");
        try
        {
            box.Select(6, 4);
            box.FormatSelection(f => f with { Bold = true, Color = 255 });
            events.Calls.Clear();
            window.KeyPress(Key.X, RawInputModifiers.None, PhysicalKey.X, null);
            window.KeyTextInput("x");
            window.KeyRelease(Key.X, RawInputModifiers.None, PhysicalKey.X, null);
            box.Document.Text.Should().Be("alpha x gamma");
            box.Start.Should().Be(7);
            box.Length.Should().Be(0);
            box.Document.Slice(6, 1).Single().Format.Should().BeEquivalentTo(new RtfCharacterFormat(Bold: true, Color: 255));
            events.Calls.Should().Equal("r_KeyDown", "r_KeyPress", "r_SelChange", "r_Change", "r_KeyUp");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Enter_inserts_CRLF_and_Backspace_removes_both_before_KeyPress()
    {
        var (window, box, events) = Open("a");
        try
        {
            box.Select(1, 0);
            events.Calls.Clear();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            box.Document.Text.Should().Be("a\r\n");
            box.Start.Should().Be(3);
            events.Calls.Should().Equal("r_KeyDown", "r_KeyPress", "r_SelChange", "r_Change", "r_KeyUp");
            events.Calls.Clear();
            window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
            window.KeyRelease(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
            box.Document.Text.Should().Be("a");
            box.Start.Should().Be(1);
            events.Calls.Should().Equal("r_KeyDown", "r_SelChange", "r_Change", "r_KeyPress", "r_KeyUp");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Protected_text_drops_typing_without_change_events()
    {
        var (window, box, events) = Open("alpha beta gamma");
        try
        {
            box.Select(6, 4);
            box.FormatSelection(f => f with { Protected = true });
            events.Calls.Clear();
            window.KeyTextInput("x");
            box.Document.Text.Should().Be("alpha beta gamma");
            events.Calls.Should().Equal("r_KeyPress");
            box.Select(8, 0);
            events.Calls.Clear();
            window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
            window.KeyRelease(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
            box.Document.Text.Should().Be("alpha beta gamma");
            box.Start.Should().Be(8);
            box.Length.Should().Be(0);
            events.Calls.Should().Equal("r_KeyDown", "r_KeyPress", "r_KeyUp");
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("ReadOnly", -1, "abc")]
    [InlineData("MaxLength", 5, "abcxy")]
    public void Saved_limits_apply_to_real_input(string property, int value, string expected)
    {
        var instance = new HexIDE.Runtime.Components.ComponentInstance(HexIDE.Runtime.Components.RichTextBoxComponentClass.Instance, "r");
        instance.UnknownRawProperties.Add(new("TextRTF", ["TextRTF = \"abc\"" ]));
        instance.UnknownRawProperties.Add(new(property, [$"{property} = {value}"]));
        var box = (VBRichTextBox)HexIDE.Runtime.Components.RichTextBoxComponentClass.Instance.Instantiate(instance);
        VBProps.SetName(box, "r");
        var recorder = new Recorder { Child = box };
        var window = new Window { Content = recorder, Width = 300, Height = 100 };
        try
        {
            window.Show();
            box.Focus();
            box.Select(3, 0);
            window.KeyTextInput("xyz");
            box.Document.Text.Should().Be(expected);
            recorder.Calls.Should().Contain("r_KeyPress");
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Locked")]
    [InlineData("SelProtected")]
    public void Runtime_protection_drops_real_input(string member)
    {
        var (window, box, events) = Open("alpha beta gamma");
        try
        {
            box.Select(6, 4);
            RichTextBoxMembers.TrySet(box, member, new Vb6Value(true));
            events.Calls.Clear();
            window.KeyPress(Key.X, RawInputModifiers.None, PhysicalKey.X, null);
            window.KeyTextInput("x");
            window.KeyRelease(Key.X, RawInputModifiers.None, PhysicalKey.X, null);
            box.Document.Text.Should().Be("alpha beta gamma");
            events.Calls.Should().Equal("r_KeyDown", "r_KeyPress", "r_KeyUp");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Runtime_MaxLength_drops_keys_after_the_measured_twenty_character_limit()
    {
        var (window, box, events) = Open("alpha beta gamma");
        try
        {
            RichTextBoxMembers.TrySet(box, "MaxLength", new Vb6Value(20));
            box.Select(16, 0);
            events.Calls.Clear();
            window.KeyTextInput("abcdefgh");
            box.Document.Text.Should().Be("alpha beta gammaabcd");
            events.Calls.FindAll(c => c == "r_Change").Count.Should().Be(4);
            events.Calls.FindAll(c => c == "r_KeyPress").Count.Should().Be(8);
        }
        finally { window.Close(); }
    }

    internal static KeyModifiers CommandModifiers =>
        Application.Current!.PlatformSettings!.HotkeyConfiguration.CommandModifiers;

    private static void Shortcut(Window window, Key key) =>
        window.KeyPress(key, (RawInputModifiers)CommandModifiers, PhysicalKey.None, null);

    [AvaloniaFact]
    public void Select_all_tab_and_paragraph_shortcuts_follow_the_recorded_edits_and_undo()
    {
        var (window, box, events) = Open("alpha beta gamma");
        try
        {
            Shortcut(window, Key.A);
            box.Start.Should().Be(0);
            box.Length.Should().Be(18);
            events.KeyPressCodes.Should().Equal(new Vb6Value((short)1));
            Shortcut(window, Key.I);
            events.KeyPressCodes.Should().Equal(new Vb6Value((short)1), new Vb6Value((short)9));
            box.Document.Text.Should().Be("\t");
            Shortcut(window, Key.Z);
            box.Document.Text.Should().Be("alpha beta gamma");
            box.Select(0, 0);
            foreach (var (key, alignment) in new[] { (Key.E, "qc"), (Key.R, "qr"), (Key.L, "ql") })
            {
                events.Calls.Clear();
                Shortcut(window, key);
                box.Document.Runs.First().Paragraph.Alignment.Should().Be(alignment);
                events.Calls.Should().Contain("r_Change");
            }
            events.Calls.Clear();
            Shortcut(window, Key.Z);
            box.Document.Runs.First().Paragraph.Alignment.Should().Be("qr");
            events.Calls.Where(c => c is "r_SelChange" or "r_Change").Should().Equal("r_SelChange", "r_Change");
            box.SetText("assigned from code");
            Action undo = () => Shortcut(window, Key.Z);
            undo.Should().NotThrow();
            box.Document.Text.Should().Be("assigned from code");
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(Key.B)]
    [InlineData(Key.U)]
    public void Bold_and_underline_shortcuts_only_raise_keys(Key key)
    {
        var (window, box, events) = Open("alpha beta gamma");
        try
        {
            box.Select(0, 5);
            var before = box.Document.Write();
            events.Calls.Clear();
            Shortcut(window, key);
            box.Document.Write().Should().Be(before);
            events.Calls.Should().Equal("r_KeyDown", "r_KeyPress");
            events.KeyPressCodes.Should().Equal(new Vb6Value((short)(key == Key.B ? 2 : 21)));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Copy_and_paste_the_recorded_plain_selection_and_undo_preserve_the_document()
    {
        var (window, box, events) = Open("alpha beta gamma");
        try
        {
            box.Select(6, 4);
            Shortcut(window, Key.C);
            (await window.Clipboard!.TryGetTextAsync()).Should().Be("beta");
            box.Select(16, 0);
            events.Calls.Clear();
            Shortcut(window, Key.V);
            // Headless clipboard tasks complete synchronously; the assertion observes the actual key's edit.
            box.Document.Text.Should().Be("alpha beta gammabeta");
            events.Calls.Where(c => c is "r_SelChange" or "r_Change").Should().Equal("r_SelChange", "r_Change");
            Shortcut(window, Key.Z);
            box.Document.Text.Should().Be("alpha beta gamma");
        }
        finally { window.Close(); }
    }

    // VB6 SP6, native and p-code (2026-12-26, #9047): in-box-controls-the-richtextbox.md.
    [AvaloniaTheory]
    [InlineData(Key.C, true, "one two three", 4, 3, "KeyPress3")]
    [InlineData(Key.X, true, "one  three", 4, 0, "SelChange Change KeyPress24")]
    [InlineData(Key.Insert, true, "one two three", 4, 3, "")]
    [InlineData(Key.Delete, false, "one  three", 4, 0, "SelChange Change")]
    public async Task Copying_and_cutting_take_the_looks_along(Key key, bool control, string after, int start, int length, string calls)
    {
        var (window, box, events) = Open("one two three");
        try
        {
            box.Select(4, 3);
            box.FormatSelection(f => f with { Bold = true });
            events.Calls.Clear();
            if (key is Key.C or Key.X) Shortcut(window, key);
            else window.KeyPress(key, control ? RawInputModifiers.Control : RawInputModifiers.Shift, PhysicalKey.None, null);
            box.Document.Text.Should().Be(after);
            (box.Start, box.Length).Should().Be((start, length));
            Seen(events).Should().Be(calls);
            (await window.Clipboard!.TryGetTextAsync()).Should().Be("two");

            box.Select(0, 0);
            box.SetText("abc");
            box.Select(1, 0);
            events.Calls.Clear();
            if (key is Key.C or Key.X) Shortcut(window, Key.V);
            else window.KeyPress(Key.Insert, RawInputModifiers.Shift, PhysicalKey.None, null);
            box.Document.Text.Should().Be("atwobc");
            box.Start.Should().Be(4);
            Seen(events).Should().Be(key is Key.C or Key.X ? "SelChange Change KeyPress22" : "SelChange Change");
            box.Document.Runs.Select(run => (run.Text, run.Format.Bold)).Should().Equal(("a", false), ("two", true), ("bc", false));
        }
        finally { await window.Clipboard!.ClearAsync(); window.Close(); }
    }

    private static string Seen(Recorder events)
    {
        var codes = new Queue<Vb6Value>(events.KeyPressCodes);
        events.KeyPressCodes.Clear();
        return string.Join(" ", events.Calls.Where(call => call is "r_SelChange" or "r_Change" or "r_KeyPress")
            .Select(call => call == "r_KeyPress" ? $"KeyPress{codes.Dequeue().Value}" : call[2..]));
    }

    [AvaloniaTheory]
    [InlineData("rich", @"{\rtf1\ansi\deff0{\fonttbl{\f0\fnil MS Sans Serif;}}\f0\fs17 rich \b text\b0 }", "arich textbc", true)]
    [InlineData("from Word", @"{\rtf1\ansi{\stylesheet{\s0 Normal;}}\sb120 from \b Word}", "afrom Wordbc", true)]
    [InlineData("a cell\t", @"{\rtf1\ansi\trowd\cellx1000\pard\intbl\b a cell\cell\row}", "aa cell\tbc", false)]
    [InlineData("damaged", @"{\rtf1\ansi{\fonttbl{\f0 Arial;}}\f0\fs", "adamagedbc", false)]
    [InlineData("damaged", "{{{", "adamagedbc", false)]
    [InlineData("two\r\nlines", null, "atwo\r\nlinesbc", false)]
    [InlineData(null, null, "abc", false)]
    public async Task Pasting_takes_RTF_that_can_be_read_or_the_text(string? text, string? rtf, string after, bool bold)
    {
        var (window, box, events) = Open("abc");
        try
        {
            var item = new DataTransferItem();
            if (text is not null) item.SetText(text);
            if (rtf is not null) item.Set(AvaloniaTextClipboard.RtfFormat, System.Text.Encoding.ASCII.GetBytes(rtf + "\0"));
            item.Set(DataFormat.CreateStringApplicationFormat("another-programs"), "something");
            var data = new DataTransfer();
            data.Add(item);
            await window.Clipboard!.SetDataAsync(data);
            box.Select(0, 3);
            box.FormatSelection(f => f with { FontName = "Courier New" });
            box.Select(1, 0);
            events.Calls.Clear();
            events.KeyPressCodes.Clear();
            Shortcut(window, Key.V);
            box.Document.Text.Should().Be(after);
            Seen(events).Should().Be(text is null ? "KeyPress22" : "SelChange Change KeyPress22");
            box.Document.Runs.Any(run => run.Format.Bold).Should().Be(bold);
            // A plain text looks as the letters around it do.
            if (!bold) box.Document.Runs.Should().OnlyContain(run => run.Format.FontName == "Courier New");
        }
        finally { await window.Clipboard!.ClearAsync(); window.Close(); }
    }

    // The place where a drag or a Shift key began is kept, and can be the hidden end, or behind a text that a timer has shortened meanwhile.
    [AvaloniaTheory]
    [InlineData("hidden end")]
    [InlineData("hidden end by keys")]
    [InlineData("emptied")]
    [InlineData("shortened")]
    public void A_selection_never_starts_behind_the_text(string how)
    {
        var (window, box, _) = Open("first line\r\nand the last one");
        try
        {
            Point At(int letter) => box.TranslatePoint(AtCharacter(box, letter), window)!.Value;
            void Move(Point at) => window.MouseMove(at, RawInputModifiers.LeftMouseButton);
            if (how.StartsWith("hidden", StringComparison.Ordinal))
            {
                for (var click = 0; click < 3; click++)
                {
                    window.MouseDown(At(16), MouseButton.Left);
                    if (click < 2) window.MouseUp(At(16), MouseButton.Left);
                }
                Move(At(3));
                window.MouseUp(At(3), MouseButton.Left);
                if (how == "hidden end") window.MouseDown(new Point(box.Bounds.Width - 5, box.Bounds.Height - 5), MouseButton.Left, RawInputModifiers.Shift);
                else for (var i = 0; i < 40; i++) window.KeyPress(Key.Right, RawInputModifiers.Shift, PhysicalKey.None, null);
            }
            else
            {
                window.MouseDown(At(20), MouseButton.Left);
                Move(At(14));
                box.SetText(how == "emptied" ? "" : "ab");
                Move(At(0));
                Move(new Point(box.Bounds.Width - 5, box.Bounds.Height - 5));
            }
            box.Start.Should().BeInRange(0, box.Document.Text.Length);
            (box.Start + box.Length).Should().BeInRange(0, box.Document.Text.Length + 2);
            RichTextBoxMembers.TryGet(box, "SelText", out _).Should().BeTrue();
            var text = box.Document.Text;
            window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.None, null);
            box.Document.Text.Length.Should().BeLessThanOrEqualTo(text.Length);
        }
        finally { window.Close(); }
    }

    // KeyPress has the letter's number in the ANSI code page (measured).
    [AvaloniaTheory]
    [InlineData("é", 233, "é")]
    [InlineData("ü", 252, "ü")]
    [InlineData("ß", 223, "ß")]
    [InlineData("€", 128, "€")]
    [InlineData("–", 150, "–")]
    [InlineData("Ā", 65, "A")]
    [InlineData("а", 63, "?")]
    public void Letters_outside_ASCII_are_typed_as_the_code_page_has_them(string typed, short number, string letter)
    {
        var (window, box, events) = Open("ab");
        try
        {
            box.Select(1, 0);
            events.Calls.Clear();
            window.KeyTextInput(typed);
            box.Document.Text.Should().Be("a" + letter + "b");
            events.KeyPressCodes.Should().Equal(new Vb6Value(number));
            events.Calls.Should().Equal("r_KeyPress", "r_SelChange", "r_Change");
        }
        finally { window.Close(); }
    }

#if DEBUG
    // On a Polish or a Russian Windows VB6 takes that Windows' letters. HexIDE can't yet, and says so (#9072). What both code pages have is typed with its number there.
    [AvaloniaTheory]
    [InlineData(1250, "é", 233, "aéb")]
    [InlineData(1250, "ñ", 110, "anb")]
    [InlineData(1250, "ł", null, "ab")]
    [InlineData(1251, "Ж", null, "ab")]
    [InlineData(1251, "é", 101, "aeb")]
    [InlineData(1251, "§", 167, "a§b")]
    [InlineData(932, "×", null, "ab")]
    [InlineData(932, "日", null, "ab")]
    public void On_a_Windows_with_another_code_page_its_own_letters_are_refused(int codePage, string typed, int? number, string after)
    {
        var (window, box, events) = Open("ab");
        Vb6TextEncoding.SimulateHostCodePage(codePage);
        try
        {
            box.Select(1, 0);
            events.Calls.Clear();
            window.KeyTextInput(typed);
            box.Document.Text.Should().Be(after);
            events.KeyPressCodes.Select(code => Convert.ToInt32(code.Value)).Should().Equal(number is { } code ? [code] : []);

            Action byCode = () => box.ReplaceSelection(RtfDocument.FromText(typed), true);
            if (number is null && codePage != 932 || typed == "日") byCode.Should().Throw<NotImplementedException>().WithMessage("*#9072*");
            else byCode.Should().NotThrow();
        }
        finally
        {
            Vb6TextEncoding.ResetHostCodePage();
            window.Close();
        }
    }
#endif

    [AvaloniaFact]
    public void Undo_takes_back_what_code_did_with_the_selection_and_nothing_after_a_new_text()
    {
        var (window, box, events) = Open("abc");
        try
        {
            box.Select(3, 0);
            window.KeyTextInput("x");
            box.ReplaceSelection(RtfDocument.FromText("code"), true);
            Shortcut(window, Key.Z);
            box.Document.Text.Should().Be("abcx");
            box.Select(0, 2);
            box.FormatSelection(f => f with { Bold = true });
            Shortcut(window, Key.Z);
            box.Document.Runs.Should().OnlyContain(run => !run.Format.Bold);
            (box.Start, box.Length).Should().Be((0, 2));
            window.KeyTextInput("y");
            box.SetText("code");
            events.Calls.Clear();
            events.KeyPressCodes.Clear();
            Shortcut(window, Key.Z);
            box.Document.Text.Should().Be("code");
            Seen(events).Should().Be("KeyPress26");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_held_clipboard_stops_a_copy_and_a_paste_and_nothing_else()
    {
        // What Windows answers while another program holds the clipboard. Escaping, it ended the IDE (#8566).
        var held = new COMException("OpenClipboard Failed (0x800401D0 (CLIPBRD_E_CANT_OPEN))", unchecked((int)0x800401D0));
        var clipboard = Substitute.For<IClipboard>();
        clipboard.SetDataAsync(Arg.Any<IAsyncDataTransfer>()).Returns(Task.FromException(held));
        clipboard.TryGetDataAsync().Returns(Task.FromException<IAsyncDataTransfer?>(held));

        (await VBRichTextBox.CopyText(clipboard, "beta")).Should().BeFalse("Ctrl+X deletes only what the clipboard has taken");
        (await VBRichTextBox.ReadClipboard(clipboard, new())).Should().Be((null, null));

        await clipboard.Received(1).SetDataAsync(Arg.Any<IAsyncDataTransfer>());
    }

    private const string KeyboardProbe = "Hello, world. Foo-bar baz! it's 3.14 (x)\r\n\r\nSecond line, here.\r\nEnd";

    [AvaloniaTheory]
    [InlineData(0, "Right", 1)]
    [InlineData(5, "Left", 4)]
    [InlineData(40, "Right", 42)]
    [InlineData(44, "Left", 42)]
    [InlineData(9, "Home", 0)]
    [InlineData(9, "End", 40)]
    [InlineData(3, "Down", 42)]
    [InlineData(3, "Up", 3)]
    [InlineData(66, "Down", 66)]
    [InlineData(67, "Right", 67)]
    [InlineData(67, "Home", 64)]
    public void Plain_navigation_stops_at_a_lines_last_letter_and_at_the_text_ends(int start, string key, int expected)
    {
        var (window, box, _) = Open(KeyboardProbe);
        try
        {
            window.Width = 1000;
            window.UpdateLayout();
            box.Select(start, 0);
            window.KeyPress(Enum.Parse<Key>(key), RawInputModifiers.None, PhysicalKey.None, null);
            box.Start.Should().Be(expected);
            box.Length.Should().Be(0);
        }
        finally { window.Close(); }
    }

    /// <summary>Lines that end in a single vbLf weren't asked, but no key may stop the program for them.</summary>
    [AvaloniaTheory]
    [InlineData("Right", 1)]
    [InlineData("Left", 0)]
    [InlineData("Home", 0)]
    [InlineData("End", 1)]
    [InlineData("Up", 0)]
    [InlineData("Down", 2)]
    public void Plain_navigation_takes_a_single_line_feed_for_a_lines_end(string key, int expected)
    {
        var (window, box, _) = Open("a\nb");
        try
        {
            window.KeyPress(Enum.Parse<Key>(key), RawInputModifiers.None, PhysicalKey.None, null);
            (box.Start, box.Length).Should().Be((expected, 0));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(0, "Right,Left", "0+1,0+0")]
    [InlineData(5, "Left,Left", "4+1,3+2")]
    [InlineData(40, "Right,Right,Right", "40+2,40+4,40+5")]
    [InlineData(44, "Left,Left", "42+2,40+4")]
    [InlineData(9, "Home", "0+9")]
    [InlineData(9, "End,End", "9+33,9+33")]
    [InlineData(9, "Home,End", "0+9,9+33")]
    [InlineData(3, "Down,Down,Down", "3+41,3+61,3+66")]
    [InlineData(3, "Down,Up", "3+41,0+3")]
    [InlineData(3, "Up", "0+3")]
    [InlineData(66, "Down", "66+3")]
    [InlineData(67, "Right", "67+2")]
    [InlineData(67, "Home", "64+3")]
    public void Shift_navigation_matches_the_recorded_paragraph_endpoints(int start, string keys, string expected)
    {
        var (window, box, _) = Open(KeyboardProbe);
        try
        {
            window.Width = 1000;
            window.UpdateLayout();
            box.Document.Text.Length.Should().Be(67);
            box.Select(start, 0);
            var results = new List<string>();
            foreach (var key in keys.Split(','))
            {
                window.KeyPress(Enum.Parse<Key>(key), RawInputModifiers.Shift, PhysicalKey.None, null);
                results.Add($"{box.Start}+{box.Length}");
            }
            string.Join(',', results).Should().Be(expected);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, "Left", false, false, "7+0")]
    [InlineData(false, "Right", false, false, "12+0")]
    [InlineData(true, "Left", false, false, "7+0")]
    [InlineData(false, "Right", true, false, "12+0")]
    [InlineData(false, "Right", true, true, "7+7")]
    [InlineData(false, "Left", false, true, "7+4")]
    [InlineData(false, "Right", false, true, "7+6")]
    [InlineData(true, "Right", false, true, "8+4")]
    [InlineData(true, "Left", false, true, "6+6")]
    public void Navigation_moves_the_active_end_or_collapses_to_the_pressed_side(
        bool backwards, string key, bool command, bool shift, string expected)
    {
        var (window, box, _) = Open(KeyboardProbe);
        try
        {
            box.Select(backwards ? 12 : 7, backwards ? 0 : 5);
            if (backwards)
                for (var i = 0; i < 5; i++)
                    window.KeyPress(Key.Left, RawInputModifiers.Shift, PhysicalKey.None, null);
            box.Start.Should().Be(7);
            box.Length.Should().Be(5);
            var modifiers = (command ? (RawInputModifiers)CommandModifiers : RawInputModifiers.None)
                | (shift ? RawInputModifiers.Shift : RawInputModifiers.None);
            window.KeyPress(Enum.Parse<Key>(key), modifiers, PhysicalKey.None, null);
            $"{box.Start}+{box.Length}".Should().Be(expected);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(0, true, false, "5,7,12,14,17,18,22,25,27,32,33,34,37,38,39,40,42,44,51,55,57,61,62,64,67")]
    [InlineData(67, false, false, "64,62,61,57,55,51,44,42,40,39,38,37,34,33,32,27,25,22,18,17,14,12,7,5,0")]
    [InlineData(16, true, false, "17,18,22,25,27,32,33,34,37,38,39,40,42,44,51,55,57,61,62,64,67")]
    [InlineData(0, true, true, "0+5,0+7,0+12")]
    [InlineData(40, false, true, "39+1,38+2,37+3")]
    public void Command_arrows_match_the_recorded_word_stops(int start, bool right, bool shift, string expected)
    {
        var (window, box, _) = Open(KeyboardProbe);
        try
        {
            box.Select(start, 0);
            var results = new List<string>();
            foreach (var _ in expected.Split(','))
            {
                window.KeyPress(right ? Key.Right : Key.Left,
                    (RawInputModifiers)CommandModifiers | (shift ? RawInputModifiers.Shift : RawInputModifiers.None),
                    PhysicalKey.None, null);
                results.Add(shift ? $"{box.Start}+{box.Length}" : box.Start.ToString());
            }
            string.Join(',', results).Should().Be(expected);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Shift_down_scrolls_to_the_moving_end_and_mouse_hit_testing_follows_it()
    {
        var (window, box, _) = Open(string.Join("\r\n", Enumerable.Repeat("alpha beta gamma", 40)));
        try
        {
            for (var i = 0; i < 39; i++)
                window.KeyPress(Key.Down, RawInputModifiers.Shift, PhysicalKey.None, null);
            box.Start.Should().Be(0);
            window.MouseDown(new Point(2, 4), MouseButton.Left);
            window.MouseUp(new Point(2, 4), MouseButton.Left);
            box.Start.Should().BeGreaterThan(0);
        }
        finally { window.Close(); }
    }

    private static Point AtCharacter(VBRichTextBox box, int character)
    {
        using var layout = new Avalonia.Media.TextFormatting.TextLayout(box.Document.Text,
            new Typeface("MS Sans Serif"), 11, Brushes.Black, maxWidth: box.Bounds.Width - 4);
        var caret = layout.HitTestTextPosition(character);
        return new Point(caret.X + 2, caret.Y + 4);
    }

    [AvaloniaFact]
    public void Click_and_double_click_select_after_Click_and_DblClick()
    {
        var (window, box, events) = Open("alpha beta gamma");
        try
        {
            var point = AtCharacter(box, 9);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            box.Start.Should().Be(9);
            events.Calls.Should().Equal("r_MouseDown", "r_MouseUp", "r_Click", "r_SelChange");
            events.Calls.Clear();
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            box.Start.Should().Be(6);
            box.Length.Should().Be(5);
            events.Calls.Should().Equal("r_DblClick", "r_SelChange", "r_MouseUp");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Right_click_raises_Click()
    {
        var (window, box, events) = Open("alpha beta gamma");
        try
        {
            var point = AtCharacter(box, 9);
            window.MouseDown(point, MouseButton.Right);
            window.MouseUp(point, MouseButton.Right);
            events.Calls.Should().ContainInOrder("r_MouseDown", "r_MouseUp", "r_Click");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Editing_at_the_end_scrolls_the_caret_into_view_and_mouse_hit_testing_uses_that_offset()
    {
        var (window, box, _) = Open(string.Join("\r\n", Enumerable.Repeat("alpha beta gamma", 40)));
        try
        {
            box.Select(box.Document.Text.Length, 0);
            window.KeyTextInput("x");
            // The last line's x must be visible, rather than the first line's alpha.
            box.Select(box.Document.Text.Length - 1, 1);
            box.FormatSelection(f => f with { Color = 255 });
            box.Select(box.Document.Text.Length, 0);
            var atEnd = Pixels(box);
            Enumerable.Range(0, atEnd.Length / 4).Count(i => atEnd[i * 4 + 2] > 150
                && atEnd[i * 4 + 1] < 100 && atEnd[i * 4] < 100).Should().BeGreaterThan(0);
            box.Select(0, 0);
            Pixels(box).Should().NotEqual(atEnd);
            box.Select(box.Document.Text.Length, 0);
            window.MouseDown(new Point(2, 4), MouseButton.Left);
            window.MouseUp(new Point(2, 4), MouseButton.Left);
            box.Start.Should().BeGreaterThan(0);
            box.Start.Should().BeLessThan(box.Document.Text.Length);
        }
        finally { window.Close(); }
    }

    private static VBRichTextBox SavedBox(params string[] properties)
    {
        var type = HexIDE.Runtime.Components.RichTextBoxComponentClass.Instance;
        var instance = new HexIDE.Runtime.Components.ComponentInstance(type, "r");
        foreach (var property in properties)
            instance.UnknownRawProperties.Add(new(property.Split('=')[0].Trim(), [property]));
        return (VBRichTextBox)type.Instantiate(instance);
    }

    /// <summary>A name with a place in front of a # is only the name of a font that's missing. Avalonia looks for the place, and threw as it drew (#9242).</summary>
    [AvaloniaTheory]
    [InlineData("file:///C:/nope/x.ttf#Foo")]
    [InlineData("avares://Nope/x.ttf#Foo")]
    [InlineData("fonts:Nope#Foo")]
    [InlineData("Arial, fonts:Nope#Foo")]
    [InlineData("C# Font")]
    [InlineData("/x#Foo")]
    [InlineData("./x#Foo")]
    [InlineData("Tahoma/#Foo")]
    public void A_font_name_with_a_place_in_it_is_drawn_as_a_missing_font_is(string name)
    {
        var (box, missing) = (Showing(name), Showing("$Default"));
        var window = new Window { Content = new Grid { Children = { missing, box } }, Width = 300, Height = 100 };
        try
        {
            window.Show();
            window.UpdateLayout();
            Pixels(box).Should().Equal(Pixels(missing));
        }
        finally { window.Close(); }

        static VBRichTextBox Showing(string font)
        {
            var box = SavedBox();
            RichTextBoxMembers.TrySet(box, "TextRTF", new Vb6Value($@"{{\rtf1\ansi{{\fonttbl{{\f0 {font};}}}}\f0\fs24 Hello}}")).Should().BeTrue();
            box.Document.Runs[0].Format.FontName.Should().Be(font);
            return box;
        }
    }

    [AvaloniaFact]
    public void Saved_background_fills_the_box()
    {
        var box = SavedBox("BackColor = &H000000FF&");
        var window = new Window { Content = box, Width = 300, Height = 100 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var pixels = Pixels(box);
            pixels.Skip((50 * 300 + 150) * 4).Take(4).Should().Equal(0, 0, 255, 255);

        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Disabled_drawing_uses_button_face_and_grey_text_then_restores_the_background_and_colour()
    {
        var box = SavedBox("BackColor = &H000000FF&", "Enabled = 0");
        box.SetText("MMMM");
        box.Select(0, 4);
        box.FormatSelection(f => f with { Color = 16711680 });
        box.Select(4, 0);
        var window = new Window { Content = box, Width = 300, Height = 100 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var disabled = Pixels(box);
            var face = ((ISolidColorBrush)HexIDE.Runtime.BuiltinTypes.VBColorExtensions.ToBrush(
                HexIDE.Runtime.BuiltinTypes.VBColor.FromSystemColor(HexIDE.Runtime.BuiltinTypes.VbSystemColor.Btnface))).Color;
            disabled.Skip((50 * 300 + 150) * 4).Take(4).Should().Equal(face.B, face.G, face.R, face.A);
            Enumerable.Range(0, disabled.Length / 4).Count(i => disabled[i * 4 + 2] > 150
                && disabled[i * 4 + 1] < 100 && disabled[i * 4] < 100).Should().Be(0);
            var grey = ((ISolidColorBrush)HexIDE.Runtime.BuiltinTypes.VBColorExtensions.ToBrush(
                HexIDE.Runtime.BuiltinTypes.VBColor.FromSystemColor(HexIDE.Runtime.BuiltinTypes.VbSystemColor.Graytext))).Color;
            using var layout = (TextLayout)typeof(VBRichTextBox)
                .GetMethod("CreateLayout", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(box, null)!;
            var runs = layout.TextLines.SelectMany(line => line.TextRuns).OfType<ShapedTextRun>().ToArray();
            runs.Should().NotBeEmpty();
            runs.Select(run => ((ISolidColorBrush)run.Properties.ForegroundBrush!).Color).Should().OnlyContain(color => color == grey);
            // Anti-aliased glyphs blend with the face; exclude the border and the unchanged face.
            Enumerable.Range(4, 40).Sum(y => Enumerable.Range(4, 100).Count(x =>
            {
                var i = (y * 300 + x) * 4;
                var b = disabled[i];
                var g = disabled[i + 1];
                var r = disabled[i + 2];
                return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= 3
                    && r < face.R - 3 && g < face.G - 3 && b < face.B - 3;
            })).Should().BeGreaterThan(0);
            RichTextBoxMembers.TrySet(box, "Enabled", new Vb6Value(true)).Should().BeTrue();
            Pixels(box).Should().NotEqual(disabled);
            Pixels(box).Skip((50 * 300 + 150) * 4).Take(4).Should().Equal(0, 0, 255, 255);
            var enabledPixels = Pixels(box);
            Enumerable.Range(0, enabledPixels.Length / 4).Count(i => enabledPixels[i * 4] > 150
                && enabledPixels[i * 4 + 1] < 100 && enabledPixels[i * 4 + 2] < 100).Should().BeGreaterThan(0);
            RichTextBoxMembers.TryGet(box, "Enabled", out var enabled).Should().BeTrue();
            enabled.Should().Be(new Vb6Value(true));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(1, 1)]
    [InlineData(0, 1)]
    public void Saved_border_and_appearance_draw_a_border_that_borderless_omits(int appearance, int border)
    {
        var box = SavedBox($"Appearance = {appearance}", $"BorderStyle = {border}");
        var borderless = SavedBox("BorderStyle = 0");
        var panel = new Grid { Children = { box, borderless } };
        var window = new Window { Content = panel, Width = 300, Height = 100 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var withBorder = Pixels(box);
            var withoutBorder = Pixels(borderless);
            withBorder.Take(300 * 4).Should().NotEqual(withoutBorder.Take(300 * 4));
            // Appearance changes the edge treatment, rather than only storing the number.
            var other = SavedBox($"Appearance = {1 - appearance}", "BorderStyle = 1");
            panel.Children.Add(other);
            window.UpdateLayout();
            withBorder.Should().NotEqual(Pixels(other));
        }
        finally { window.Close(); }
    }

    // Blue, green, red, alpha on every host. CopyPixels copies the render target's own layout, which is RGBA on macOS,
    // and every read in this file indexes BGRA.
    internal static byte[] Pixels(VBRichTextBox box)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(300, 100));
        bitmap.Render(box);
        var bytes = new byte[300 * 4 * 100];
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try { bitmap.CopyPixels(new PixelRect(0, 0, 300, 100), handle.AddrOfPinnedObject(), bytes.Length, 300 * 4); }
        finally { handle.Free(); }
        if (bitmap.Format == Avalonia.Platform.PixelFormat.Rgba8888)
            for (var i = 0; i < bytes.Length; i += 4)
                (bytes[i], bytes[i + 2]) = (bytes[i + 2], bytes[i]);
        return bytes;
    }

    [AvaloniaTheory]
    [InlineData("SelBold")]
    [InlineData("SelItalic")]
    [InlineData("SelUnderline")]
    [InlineData("SelStrikeThru")]
    [InlineData("SelFontName")]
    public void Character_formatting_changes_the_rendered_glyphs(string member)
    {
        var (window, box, _) = Open("MMMM abcdef");
        try
        {
            box.Select(11, 0);
            var plain = Pixels(box);
            box.Select(0, 11);
            // Use an installed face so this exercises font selection even where Windows fonts are absent.
            var face = FontManager.Current.SystemFonts.First(f => f.Name.Contains("Mono", StringComparison.OrdinalIgnoreCase)
                || f.Name.Contains("Courier", StringComparison.OrdinalIgnoreCase)
                || f.Name.Contains("Consolas", StringComparison.OrdinalIgnoreCase)
                || f.Name.Contains("Menlo", StringComparison.OrdinalIgnoreCase));
            RichTextBoxMembers.TrySet(box, member, member == "SelFontName" ? new Vb6Value(face.Name) : new Vb6Value(true));
            box.Select(11, 0);
            Pixels(box).Should().NotEqual(plain);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Selection_is_black_and_hides_when_focus_leaves()
    {
        var (window, box, recorder) = Open("alpha beta gamma");
        try
        {
            var unselected = Pixels(box);
            box.Select(6, 5);
            var selected = Pixels(box);
            selected.Should().NotEqual(unselected);
            // Pure black background and white glyphs, rather than a platform highlight brush.
            Enumerable.Range(0, selected.Length / 4).Count(i => selected[i * 4] == 0 && selected[i * 4 + 1] == 0
                && selected[i * 4 + 2] == 0 && selected[i * 4 + 3] == 255).Should().BeGreaterThan(
                Enumerable.Range(0, unselected.Length / 4).Count(i => unselected[i * 4] == 0 && unselected[i * 4 + 1] == 0
                    && unselected[i * 4 + 2] == 0 && unselected[i * 4 + 3] == 255));
            var button = new Button();
            recorder.Child = null;
            recorder.Child = new Grid { Children = { box, button } };
            window.UpdateLayout();
            button.Focus();
            var hidden = Pixels(box);
            box.Select(0, 0);
            Pixels(box).Should().Equal(hidden);
        }
        finally { window.Close(); }
    }

    // A rendered red glyph, then larger red glyphs after a code edit: no host-font pixel metrics are pinned.
    [AvaloniaFact]
    public void Character_colour_and_size_are_drawn_and_code_edits_repaint()
    {
        var (window, box, _) = Open("MMMM");
        try
        {
            box.Select(0, 4);
            RichTextBoxMembers.TrySet(box, "SelColor", new Vb6Value(255));
            int RedPixels()
            {
                var bytes = Pixels(box);
                return Enumerable.Range(0, bytes.Length / 4).Count(i => bytes[i * 4 + 2] > 150 && bytes[i * 4 + 1] < 100 && bytes[i * 4] < 100);
            }
            box.Select(4, 0);
            var small = RedPixels();
            small.Should().BeGreaterThan(0);
            box.Select(0, 4);
            RichTextBoxMembers.TrySet(box, "SelFontSize", new Vb6Value(24));
            box.Select(4, 0);
            RedPixels().Should().BeGreaterThan(small);
        }
        finally { window.Close(); }
    }

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    // A refusal met while handling input is the program's run-time error. Thrown out of the input handler it would reach
    // the UI thread, and end the IDE (#643).
    [AvaloniaFact]
    public void An_input_refusal_reaches_the_program_as_its_run_time_error()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var source = "VERSION 5.00\r\nBegin VB.Form Form1\r\nClientWidth = 4500\r\nClientHeight = 3000\r\n"
            + "Begin RichTextLib.RichTextBox r\r\nWidth = 3000\r\nHeight = 1500\r\nEnd\r\nEnd\r\n"
            + "Attribute VB_Name = \"Form1\"\r\nPrivate Sub Form_Load()\r\nEnd Sub\r\n";
        project.AddForm(new FormDeserializer().Deserialize(project, source, new NullSink())!);
        using var cancel = new CancellationTokenSource();
        var context = ExecutionContext.Capture();
        VBFormRuntime? window = null;
        var faults = new List<Exception>();
        void Faulted(VBWindowContext faulted, Exception error)
        {
            if (window != null && ReferenceEquals(faulted, ((IFormView)window).Context))
                faults.Add(error);
        }
        VBWindowContext.Faulted += Faulted;
        try
        {
            _ = VBLoader.RunForm(project.StartupForm!, cancel.Token, out window);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var box = window.GetVisualDescendants().OfType<VBRichTextBox>().Single();
            box.Focus();
            Vb6TextEncoding.SimulateHostCodePage(1251);
            Action act = () => window.KeyTextInput("Ж");
            act.Should().NotThrow();
            for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();
            faults.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
                .Which.Message.Should().Match("*#9072*");
        }
        finally
        {
            Vb6TextEncoding.ResetHostCodePage();
            VBWindowContext.Faulted -= Faulted;
            cancel.Cancel();
            window?.Close();
            Dispatcher.UIThread.RunJobs();
            if (context != null) ExecutionContext.Restore(context);
        }
    }
}
