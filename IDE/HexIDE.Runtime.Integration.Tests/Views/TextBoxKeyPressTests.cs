using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class TextBoxKeyPressTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new Exception(message);
    }

    // #2325: measured KeyCode/KeyAscii and form-first preview, including filtered characters.
    [AvaloniaTheory]
    [InlineData(false, "k", "k", "D75,P107,C,U75")]
    [InlineData(false, "K", "K", "D75,P75,C,U75")]
    [InlineData(false, "a", "b", "D65,P97,C,U65")]
    [InlineData(false, "q", "", "D81,P113,U81")]
    [InlineData(false, "w", "w", "D87,P119,C,U87")]
    [InlineData(true, "k", "k", "FD75,D75,FP107,P107,C,FU75,U75")]
    [InlineData(true, "x", "x", "FD88,FP120,P120,C,FU88,U88")]
    [InlineData(true, "z", "", "FD90,D90,FP122,FU90,U90")]
    [InlineData(true, "e", "E", "FD69,D69,FP101,P69,C,FU69,U69")]
    [InlineData(false, "Back", "", "D8,P8,C,U8")]
    [InlineData(true, "Back", "", "FD8,D8,FP8,P8,C,FU8,U8")]
    [InlineData(false, "Delete", "", "D46,U46")]
    [InlineData(false, "Left", "", "D37,U37")]
    [InlineData(false, "F2", "", "D113,U113")]
    [InlineData(false, "AltX", "", "D88,U88")]
    [InlineData(false, "CtrlA", "", "D65,P1,U65")]
    public void Real_handlers_filter_typing_and_preview_interleaves(bool preview, string input, string expected, string events)
        => Run(preview, input, expected, events);

    // docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md: Ctrl+Backspace is 127.
    [AvaloniaTheory]
    [InlineData(false, false, "b", "D8,P127,C,U8")]
    [InlineData(false, true, "", "D8,P127,U8")]
    [InlineData(true, false, "b", "FD8,D8,FP127,P98,C,FU8,U8")]
    [InlineData(true, true, "", "FD8,D8,FP127,FU8,U8")]
    public void Ctrl_Backspace_KeyAscii_can_be_replaced_or_swallowed(bool preview, bool swallow,
        string expected, string events) => Run(preview, swallow ? "CtrlBackSwallow" : "CtrlBackReplace", expected, events);

    [AvaloniaFact]
    public void KeyPreview_can_be_set_and_read_by_the_running_program() =>
        Run(true, "k", "k", "FD75,D75,FP107,P107,C,FU75,U75", runtimePreview: true);

    [AvaloniaFact]
    public void KeyPress_keeps_the_control_array_Index_before_KeyAscii() =>
        Run(false, "a", "b", "D65,P97,C,U65", array: true);

    [AvaloniaFact]
    public void Unmeasured_non_ASCII_replacement_is_refused() =>
        Run(false, "a", "", "D65,P97,U65", unsupported: true);

    // docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md, "The whole keyboard on a TextBox".
    public static IEnumerable<object[]> KeyboardSweep()
    {
        (Key Key, int Ascii)[] letters =
        [
            (Key.A, 1), (Key.B, 2), (Key.D, 4), (Key.E, 5), (Key.F, 6), (Key.G, 7),
            (Key.K, 11), (Key.L, 12), (Key.N, 14), (Key.O, 15), (Key.P, 16), (Key.Q, 17),
            (Key.R, 18), (Key.S, 19), (Key.T, 20), (Key.U, 21), (Key.W, 23),
        ];
        foreach (var (key, ascii) in letters)
            foreach (var preview in new[] { false, true })
                yield return [preview, key, ascii];
    }

    [AvaloniaTheory]
    [MemberData(nameof(KeyboardSweep))]
    public void Keyboard_sweep_delivers_control_letters(bool preview, Key key, int ascii) =>
        Run(preview, key, KeyModifiers.Control, null, "", KeyTrace(preview, 64 + ascii, 2, ascii));

    // #2325 leaves these chords on their existing path until the effect of KeyAscii = 0 is measured.
    public static IEnumerable<object[]> ControlLettersWithUnmeasuredCancellation()
    {
        (Key Key, int Code)[] keys =
        [
            (Key.C, 67), (Key.V, 86), (Key.X, 88), (Key.Y, 89), (Key.Z, 90),
            (Key.H, 72), (Key.I, 73), (Key.J, 74), (Key.M, 77),
        ];
        foreach (var (key, code) in keys)
            foreach (var preview in new[] { false, true })
                yield return [preview, key, code];
    }

    [AvaloniaTheory]
    [MemberData(nameof(ControlLettersWithUnmeasuredCancellation))]
    public void Excluded_control_letters_keep_their_existing_key_events(bool preview, Key key, int code)
    {
        var events = KeyTrace(preview, code, 2, ascii: 0);
        if (preview && key == Key.X)
            events.Remove("D88/2"); // This fixture's Form_KeyDown sets KeyCode to 0 for X.
        Run(preview, key, KeyModifiers.Control, null, "", events);
    }

    [AvaloniaTheory]
    [InlineData(false, 0)]
    [InlineData(false, 98)]
    [InlineData(true, 0)]
    [InlineData(true, 98)]
    public void Control_letter_KeyAscii_can_be_replaced_or_swallowed(bool preview, int replacement) =>
        Run(preview, Key.K, KeyModifiers.Control, null, replacement == 0 ? "" : "b",
            KeyTrace(preview, 75, 2, 11, change: replacement != 0, controlAscii: preview ? replacement : null),
            edit: (11, replacement), reachesWindow: replacement == 0 ? false : null);

    [AvaloniaTheory]
    [InlineData(false, Key.Enter, KeyModifiers.Control, 13, 2, 10)]
    [InlineData(true, Key.Enter, KeyModifiers.Control, 13, 2, 10)]
    [InlineData(false, Key.Enter, KeyModifiers.Shift, 13, 1, 13)]
    [InlineData(true, Key.Enter, KeyModifiers.Shift, 13, 1, 13)]
    [InlineData(false, Key.Escape, KeyModifiers.Shift, 27, 1, 27)]
    [InlineData(true, Key.Escape, KeyModifiers.Shift, 27, 1, 27)]
    [InlineData(false, Key.Tab, KeyModifiers.Control, 9, 2, 0)]
    [InlineData(true, Key.Tab, KeyModifiers.Control, 9, 2, 0)]
    public void Keyboard_sweep_delivers_modified_special_keys(bool preview, Key key, KeyModifiers modifiers,
        int code, int shift, int ascii) =>
        Run(preview, key, modifiers, null, "", KeyTrace(preview, code, shift, ascii));

    // Ctrl can go up before Tab does. Tab's own KeyUp follows its KeyDown all the same.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tab_sends_its_KeyUp_when_Ctrl_went_up_first(bool preview) =>
        Run(preview, Key.Tab, KeyModifiers.Control, null, "", preview ? ["FD9/2", "D9/2", "FU9/0", "U9/0"] : ["D9/2", "U9/0"], released: KeyModifiers.None);

    // The same oracle, "The multi-line TextBox": Ctrl+Enter adds CRLF with or without a Default button.
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Control_Enter_adds_a_line_break_in_a_multiline_box(bool preview, bool dialogButtons) =>
        Run(preview, Key.Enter, KeyModifiers.Control, null, "a\r\n", KeyTrace(preview, 13, 2, 10, change: true),
            initialText: "a", multiLine: true, dialogButtons: dialogButtons);

    // docs/vb6-fidelity-oracle/when-a-menus-click-is-raised.md, "A menu shortcut's key events".
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Shortcut_letter_raises_KeyPress_once_only_when_the_item_is_disabled(bool preview, bool enabled) =>
        Run(preview, enabled ? Key.Q : Key.E, KeyModifiers.Control, null, "",
            KeyTrace(preview, enabled ? 81 : 69, 2, enabled ? 0 : 5), menuShortcutEnabled: enabled);

    [AvaloniaTheory]
    [InlineData(false, Key.Tab, KeyModifiers.None)]
    [InlineData(true, Key.Tab, KeyModifiers.None)]
    [InlineData(false, Key.F4, KeyModifiers.Alt)]
    [InlineData(true, Key.F4, KeyModifiers.Alt)]
    [InlineData(false, Key.Space, KeyModifiers.Alt)]
    [InlineData(true, Key.Space, KeyModifiers.Alt)]
    public void Navigation_and_window_shortcuts_keep_their_existing_route(bool preview, Key key, KeyModifiers modifiers) =>
        Run(preview, key, modifiers, null, "", []);

    internal static List<string> KeyTrace(bool preview, int code, int shift, int ascii, bool change = false,
        int? controlAscii = null)
    {
        var events = new List<string>();
        void Pair(string form, string control)
        {
            if (preview) events.Add(form);
            events.Add(control);
        }
        Pair($"FD{code}/{shift}", $"D{code}/{shift}");
        if (ascii != 0)
        {
            if (preview) events.Add($"FP{ascii}");
            if (controlAscii != 0) events.Add($"P{controlAscii ?? ascii}");
        }
        if (change) events.Add("C");
        Pair($"FU{code}/{shift}", $"U{code}/{shift}");
        return events;
    }

    private static void Run(bool preview, string input, string expected, string events,
        bool runtimePreview = false, bool array = false, bool unsupported = false)
    {
        var key = input switch
        {
            "AltX" => Key.X, "CtrlA" => Key.A,
            "CtrlBackSwallow" or "CtrlBackReplace" => Key.Back,
            _ => Enum.Parse<Key>(input, true),
        };
        var modifiers = input switch
        {
            "K" => KeyModifiers.Shift, "AltX" => KeyModifiers.Alt,
            "CtrlA" or "CtrlBackSwallow" or "CtrlBackReplace" => KeyModifiers.Control, _ => KeyModifiers.None,
        };
        (int, int)? edit = input.StartsWith("CtrlBack", StringComparison.Ordinal)
            ? (127, input == "CtrlBackSwallow" ? 0 : 98) : null;
        Run(preview, key, modifiers, input.Length == 1 ? input : null, expected, events.Split(','),
            runtimePreview, array, unsupported, edit, input == "Back" ? "k" : "", logShift: false);
    }

    internal static void Run(bool preview, Key key, KeyModifiers modifiers, string? typed, string expected,
        IReadOnlyList<string> events, bool runtimePreview = false, bool array = false, bool unsupported = false,
        (int Ascii, int Replacement)? edit = null, string initialText = "", bool logShift = true,
        bool multiLine = false, bool dialogButtons = false, bool? menuShortcutEnabled = null,
        bool? reachesWindow = null, KeyModifiers? released = null)
    {
        var source = """
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 1500
               ClientWidth = 3000
               KeyPreview = PREVIEW
               Begin VB.TextBox Text1
                  Height = 315
                  Width = 1800
                  TabIndex = 0
                  MultiLine = MULTILINE
                  Text = ""
               End
               EXTRA
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_KeyDown(KeyCode As Integer, Shift As Integer)
                Debug.Print "FD" & KeyCodeSHIFT
                If KeyCode = 88 Then KeyCode = 0
            End Sub
            Private Sub Form_KeyPress(KeyAscii As Integer)
                Debug.Print "FP" & KeyAscii
                If KeyAscii = 122 Then KeyAscii = 0
                If KeyAscii = 101 Then KeyAscii = 69
            End Sub
            Private Sub Form_KeyUp(KeyCode As Integer, Shift As Integer)
                Debug.Print "FU" & KeyCodeSHIFT
            End Sub
            Private Sub Text1_KeyDown(KeyCode As Integer, Shift As Integer)
                Debug.Print "D" & KeyCodeSHIFT
                If KeyCode = 75 Then KeyCode = 0
            End Sub
            Private Sub Text1_KeyPress(KeyAscii As Integer)
                Debug.Print "P" & KeyAscii
                If KeyAscii = 97 Then KeyAscii = 98
                If KeyAscii = 113 Then KeyAscii = 0
            End Sub
            Private Sub Text1_Change()
                Debug.Print "C"
            End Sub
            Private Sub Text1_KeyUp(KeyCode As Integer, Shift As Integer)
                Debug.Print "U" & KeyCodeSHIFT
            End Sub

            """;
        var extra = "";
        if (dialogButtons || key == Key.Tab)
            extra = "Begin VB.CommandButton Command1\nTabIndex = 1\n" + (dialogButtons ? "Default = -1\nCancel = -1\n" : "") + "End";
        if (menuShortcutEnabled is { } enabled)
            extra = "Begin VB.Menu mnuTop\nCaption = \"Top\"\nBegin VB.Menu mnuItem\nCaption = \"Item\"\n"
                + $"Shortcut = {(enabled ? "^Q" : "^E")}\nEnabled = {(enabled ? -1 : 0)}\nEnd\nEnd";
        source = source.Replace("EXTRA", extra).Replace("MULTILINE", multiLine ? "-1" : "0")
            .Replace("KeyCodeSHIFT", logShift ? "KeyCode & \"/\" & Shift" : "KeyCode");
        if (edit is { } replacement)
            source = source.Replace(preview ? "If KeyAscii = 101 Then KeyAscii = 69" : "If KeyAscii = 97 Then KeyAscii = 98",
                $"If KeyAscii = {replacement.Ascii} Then KeyAscii = {replacement.Replacement}");
        if (unsupported)
            source = source.Replace("KeyAscii = 98", "KeyAscii = 128");
        if (runtimePreview)
            source += "Private Sub Form_Load()\r\nKeyPreview = True\r\nIf Not KeyPreview Then Err.Raise 5\r\nEnd Sub\r\n";
        if (array)
        {
            source = source.Replace("Begin VB.TextBox Text1", "Begin VB.TextBox Text1\r\nIndex = 3")
                .Replace("Text1_KeyDown(", "Text1_KeyDown(Index As Integer, ")
                .Replace("Text1_KeyPress(", "Text1_KeyPress(Index As Integer, ")
                .Replace("Text1_KeyUp(", "Text1_KeyUp(Index As Integer, ")
                .Replace("Text1_Change()", "Text1_Change(Index As Integer)")
                .Replace("Debug.Print \"P\" & KeyAscii", "If Index <> 3 Then Err.Raise 5\r\nDebug.Print \"P\" & KeyAscii");
        }
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project,
            source.Replace("PREVIEW", preview && !runtimePreview ? "-1" : "0").ReplaceLineEndings("\r\n"), new Sink())!;
        project.AddForm(form);
        var printed = new List<string>();
        var faults = new List<Exception>();
        void Faulted(VBWindowContext _, Exception e) => faults.Add(e);
        VBWindowContext.Faulted += Faulted;
        VBDebugConsole.Output += printed.Add;
        VBFormRuntime? window = null;
        try
        {
            VBLoader.RunForm(form, CancellationToken.None, out window, null);
            Dispatcher.UIThread.RunJobs();
            var box = window.GetVisualDescendants().OfType<VBTextBox>().Single();
            box.Focus().Should().BeTrue();
            window.UpdateLayout();
            if (initialText.Length > 0)
            {
                box.Text = initialText;
                box.CaretIndex = initialText.Length;
            }
            printed.Clear();
            var windowKeys = new List<Key>();
            if (modifiers == KeyModifiers.Alt && key is Key.F4 or Key.Space)
                reachesWindow = true;
            if (reachesWindow.HasValue)
                window.AddHandler(InputElement.KeyDownEvent, (_, e) => windowKeys.Add(e.Key), RoutingStrategies.Bubble);
            window.KeyPress(key, (RawInputModifiers)modifiers, PhysicalKey.None, null);
            if (typed is not null)
                window.KeyTextInput(typed);
            window.KeyRelease(key, (RawInputModifiers)(released ?? modifiers), PhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();
            if (unsupported)
                faults.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>();
            else
                faults.Should().BeEmpty();
            box.Text.Should().Be(expected);
            printed.Should().Equal(events);
            if (key == Key.Tab)
                window.GetVisualDescendants().OfType<VBCommandButton>().Single().IsFocused.Should().Be(modifiers == KeyModifiers.None);
            if (key == Key.Tab && modifiers == KeyModifiers.Control)
                box.IsFocused.Should().BeTrue();
            if (reachesWindow == true)
                windowKeys.Should().Equal(key);
            if (reachesWindow == false)
                windowKeys.Should().BeEmpty();
        }
        finally
        {
            window?.Close();
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= Faulted;
        }
    }
}
