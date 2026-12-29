using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

// #2325: measured buttons, lists and empty forms share the TextBox's form-first delivery path.
internal static class ControlKeyEvents
{
    private static readonly HashSet<TextInputEventArgs> Forwarded = [];
    private static readonly ConditionalWeakTable<Control, HashSet<Key>> UnmeasuredArrows = new();
    private sealed class SpaceKey
    {
        public bool Suppressed;
    }
    private static readonly ConditionalWeakTable<Control, SpaceKey> Spaces = new();

    internal static void Attach<T>() where T : Control
    {
        InputElement.KeyDownEvent.AddClassHandler<T>((control, e) => RaiseKey(control, e, false), RoutingStrategies.Tunnel);
        InputElement.KeyUpEvent.AddClassHandler<T>((control, e) => RaiseKey(control, e, true), RoutingStrategies.Tunnel);
        InputElement.TextInputEvent.AddClassHandler<T>((control, e) => Text(control, e), RoutingStrategies.Tunnel);
    }

    private static bool Eligible(Control control, object? source) => control switch
    {
        VBComboBox combo => !combo.IsSimpleCombo,
        VBMSFlexGrid => ReferenceEquals(control, source),
        _ => AttachedEvents.OwnsThePointerEvent(control, source),
    };
    private static bool Button(Control control) => control is VBCommandButton or VBCheckBox or VBOptionButton;
    private static int Shift(KeyModifiers modifiers) =>
        (modifiers.HasFlag(KeyModifiers.Shift) ? 1 : 0)
        | (modifiers.HasFlag(KeyModifiers.Control) ? 2 : 0)
        | (modifiers.HasFlag(KeyModifiers.Alt) ? 4 : 0);

    private static int GridKeyCode(KeyEventArgs e)
    {
        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift or KeyModifiers.Control or KeyModifiers.Alt))
            return TextBoxKeyEvents.KeyCode(e);
        // #7866 reasons from the measured TextBox keyboard sweep (#2325). The OEM keys are those of the UK layout.
        return e.Key switch
        {
            Key.OemPlus => 187, Key.OemOpenBrackets => 219, Key.OemCloseBrackets => 221,
            Key.OemSemicolon => 186, Key.Oem3 => 192, Key.Oem8 => 223, Key.Oem7 => 222,
            Key.OemComma => 188, Key.OemMinus => 189, Key.OemPeriod => 190, Key.OemQuestion => 191, Key.Oem5 => 220,
            Key.Tab when e.KeyModifiers == KeyModifiers.Control => 9,
            Key.Enter when e.KeyModifiers is KeyModifiers.Shift or KeyModifiers.Control => 13,
            Key.Escape when e.KeyModifiers == KeyModifiers.Shift => 27,
            _ => TextBoxKeyEvents.KeyCode(e),
        };
    }

    private static int? GridKeyAscii(KeyEventArgs e) => (e.Key, e.KeyModifiers) switch
    {
        // Avalonia on Windows filters out the Backspace character before TextInput (#7866).
        (Key.Back, KeyModifiers.None or KeyModifiers.Shift) => 8,
        (Key.Back, KeyModifiers.Control) => 127,
        (Key.Enter, KeyModifiers.None or KeyModifiers.Shift) => 13,
        (Key.Enter, KeyModifiers.Control) => 10,
        (Key.Escape, KeyModifiers.None or KeyModifiers.Shift) => 27,
        (>= Key.A and <= Key.Z, KeyModifiers.Control) => 1 + e.Key - Key.A,
        (Key.OemOpenBrackets, KeyModifiers.Control) => 27,
        (Key.OemCloseBrackets, KeyModifiers.Control) => 29,
        (Key.Oem7 or Key.Oem5, KeyModifiers.Control) => 28,
        _ => null,
    };

    private static void RaiseKey(Control control, KeyEventArgs e, bool up)
    {
        // A combo's popup is on its routed input path, though it is not a visual child.
        if (e.Handled || !Eligible(control, e.Source))
            return;
        if (!up && control is VBComboBox { IsEditable: true, IsDropDownOpen: false, SelectedIndex: < 0 } combo
            && !string.IsNullOrEmpty(combo.Text) && e.Key is Key.Up or Key.Down or Key.Left or Key.Right)
        {
            UnmeasuredArrows.GetOrCreateValue(control).Add(e.Key);
            return;
        }
        if (up && UnmeasuredArrows.TryGetValue(control, out var arrows) && arrows.Remove(e.Key))
            return;
        var grid = control as VBMSFlexGrid;
        if (grid is not null)
            grid.SynthesizedKeyAscii = null;
        var gridControlTab = grid is not null && e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Control;
        // Buttons give arrows to focus navigation. A combo that receives their release still raises KeyUp.
        if (e.Key == Key.Tab && !gridControlTab
            || grid is not null && VBMSFlexGrid.IsNavigationKey(e.Key)
            || Button(control) && e.Key is Key.Left or Key.Up or Key.Right or Key.Down)
            return;
        var code = grid is null ? TextBoxKeyEvents.KeyCode(e) : GridKeyCode(e);
        if (code == 0)
            return;
        var movingBar = !up && e.KeyModifiers == KeyModifiers.None && control is VBScrollBar
            && e.Key is Key.Left or Key.Up or Key.Right or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End;
        if (movingBar)
            e.Handled = true; // Suppress Avalonia's move even if delivery completes after this routed event.
        TextBoxKeyEvents.Deliver(control, up ? ComponentBaseClass.KeyUpEvent : ComponentBaseClass.KeyDownEvent,
            code, Shift(e.KeyModifiers), result =>
            {
                if (movingBar && result != 0)
                    ((VBScrollBar)control).MoveFromKey(e.Key);
            });
        if (grid is not null)
        {
            if (!up && GridKeyAscii(e) is { } ascii)
            {
                grid.SynthesizedKeyAscii = ascii;
                TextBoxKeyEvents.Deliver(grid, ComponentBaseClass.KeyPressEvent, ascii, null, _ => { });
            }
            if (!up && (gridControlTab || e.Key is Key.Enter or Key.Escape && e.KeyModifiers == KeyModifiers.None))
                e.Handled = true;
            return;
        }
        if (!up && e.Key is Key.Enter or Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            // The Click of an item that Enter chooses comes before the KeyPress (measured, #8908).
            if (control is VBComboBox { IsDropDownOpen: true } openCombo)
                openCombo.CloseList(e.Key);
            TextBoxKeyEvents.Deliver(control, ComponentBaseClass.KeyPressEvent, code, null, _ => { });
            e.Handled = true;
        }
        if (Button(control) && e.Key == Key.Space)
        {
            if (!up)
                Spaces.GetOrCreateValue(control).Suppressed = false;
            else if (Spaces.TryGetValue(control, out var space))
            {
                // Avalonia clicks on Space's release even when its press was swallowed.
                e.Handled |= space.Suppressed;
                Spaces.Remove(control);
            }
        }
        if (!up && (Button(control) && e.Key == Key.Space || e.Key == Key.A && e.KeyModifiers == KeyModifiers.Control))
        {
            var keyAscii = e.Key == Key.Space ? 32 : 1;
            TextBoxKeyEvents.Deliver(control, ComponentBaseClass.KeyPressEvent, keyAscii, null,
                ascii =>
                {
                    var replacement = ascii != 0 && ascii != keyAscii;
                    var suppressed = ascii == 0 || replacement;
                    if (Button(control) && e.Key == Key.Space)
                        Spaces.GetOrCreateValue(control).Suppressed = suppressed;
                    e.Handled |= suppressed;
                    if (replacement)
                        throw new NotImplementedException("Changing KeyAscii for a synthesized Space or Ctrl+A is not implemented (#8372)");
                });
        }
    }

    private static void Text(Control control, TextInputEventArgs e)
    {
        if (e.Handled || Forwarded.Contains(e) || string.IsNullOrEmpty(e.Text))
            return;
        // #7939 measured non-ASCII input and the Space replacement on a Simple Combo. Keep its other key paths.
        if (!Eligible(control, e.Source) && (control is not VBComboBox
            || e.Text != " " && !TextBoxKeyEvents.HasNonAscii(e.Text) || !VB6BuiltIns.AnsiText().IsSingleByte))
            return;
        if (Button(control) && e.Text == " ")
        {
            e.Handled = true; // Space's KeyPress precedes the button's release-time Click.
            return;
        }
        if (control is VBMSFlexGrid grid)
        {
            GridText(grid, e, e.Text);
            return;
        }
        foreach (var character in e.Text)
            if (character is '\r' or '\x1b' or '\t')
                return;
        TextBoxKeyEvents.DeliverText(control, e, (code, changed, completed) =>
            TextBoxKeyEvents.Deliver(control, ComponentBaseClass.KeyPressEvent, code, null, completed, changed), text =>
        {
            var forwarded = new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text };
            Forwarded.Add(forwarded);
            try
            {
                (e.Source as InputElement ?? control).RaiseEvent(forwarded);
            }
            finally
            {
                Forwarded.Remove(forwarded);
            }
        });
    }

    // A grid has no text of its own for a character to go into, so it only raises KeyPress (#7866).
    private static void GridText(VBMSFlexGrid grid, TextInputEventArgs e, string text)
    {
        var synthesized = grid.SynthesizedKeyAscii;
        grid.SynthesizedKeyAscii = null;
        // A host can still send text after a synthesized KeyPress, notably DEL from Ctrl+Backspace on Windows.
        if (text.Length == 1 && text[0] == synthesized)
        {
            e.Handled = true;
            return;
        }
        foreach (var character in text)
            if (character > 127 || character is '\r' or '\x1b' or '\t')
                return; // Non-ASCII input on a grid is unmeasured. #7939 measured the TextBox and the ComboBox.
        e.Handled = true;
        foreach (var character in text)
            if (character != '\b')
                TextBoxKeyEvents.Deliver(grid, ComponentBaseClass.KeyPressEvent, character, null, _ => { });
    }

    internal static void AttachFormKeys(Control form, VBWindowContext context)
    {
        // #7352, kh0–kh6: the form raises its own keys when no control has focus, with either KeyPreview setting.
        // Read live focus because the form's ActiveControl remembers the last control (#2437). A focused menu item is one of
        // the form's controls too, so keys that move through an open menu stay off the form.
        // Oracle 1218c (km0, km1, kc0, kc1) measured the same rule on modal forms and MDI children.
        // An MDI parent has no form key events and lets input tunnel to the child.
        bool ReceivesOwnKeys() => !context.IsMdiForm
            && VBFormRuntime.FindControl(form, TopLevel.GetTopLevel(form)?.FocusManager?.GetFocusedElement() as ILogical) is null;
        void Deliver(EventClass ev, int code, int? shift = null, Action<int>? completed = null)
        {
            IReadOnlyList<Vb6Value> args = shift is { } mask
                ? [new Vb6Value(code), new Vb6Value(mask)] : [new Vb6Value(code)];
            context.ExecuteKeyboardEvent($"Form_{ev.Name}", args, 0, completed ?? (_ => { }));
        }
        form.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            // Oracle 1218c (kt1, kt6) measured Tab down and press without a tab stop. Keep navigation if a control can take focus.
            if (e.Handled || !ReceivesOwnKeys() || e.Key == Key.Tab && context.FirstFocusableControl() is not null) return;
            var code = e.Key switch
            {
                Key.Enter when e.KeyModifiers == KeyModifiers.None => 13,
                Key.Escape when e.KeyModifiers == KeyModifiers.None => 27,
                Key.Tab when e.KeyModifiers == KeyModifiers.None => 9,
                _ => TextBoxKeyEvents.KeyCode(e),
            };
            if (code == 0) return;
            Deliver(ComponentBaseClass.KeyDownEvent, code, Shift(e.KeyModifiers));
            if (e.Key is Key.Enter or Key.Escape or Key.Tab || e.Key == Key.A && e.KeyModifiers == KeyModifiers.Control)
                Deliver(ComponentBaseClass.KeyPressEvent, e.Key == Key.A ? 1 : code);
        }, RoutingStrategies.Tunnel);
        form.AddHandler(InputElement.KeyUpEvent, (_, e) =>
        {
            if (e.Handled || e.Key == Key.Tab || !ReceivesOwnKeys()) return;
            var code = e.Key switch
            {
                Key.Enter when e.KeyModifiers == KeyModifiers.None => 13,
                Key.Escape when e.KeyModifiers == KeyModifiers.None => 27,
                _ => TextBoxKeyEvents.KeyCode(e),
            };
            if (code != 0) Deliver(ComponentBaseClass.KeyUpEvent, code, Shift(e.KeyModifiers));
        }, RoutingStrategies.Tunnel);
        form.AddHandler(InputElement.TextInputEvent, (_, e) =>
        {
            if (e.Handled || string.IsNullOrEmpty(e.Text) || !ReceivesOwnKeys()) return;
            TextBoxKeyEvents.DeliverText(form, e, (code, _, completed) =>
                Deliver(ComponentBaseClass.KeyPressEvent, code, completed: completed), type: null);
        }, RoutingStrategies.Tunnel);
    }
}
