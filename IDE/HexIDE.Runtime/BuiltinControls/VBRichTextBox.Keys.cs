using Avalonia.Input;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.RichText;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// The keys, their events, and what a handler makes of them (each key measured by itself, with KeyPreview and with codes that a handler changes, #9047). It isn't as in a
/// TextBox: KeyDown and KeyUp come to the box first and to its form afterwards, and only KeyPress the other way round.
/// </summary>
public sealed partial class VBRichTextBox
{
    // The Insert key by itself turns it on and off. A letter then takes the place of the next one in its line.
    private bool overtyping;

    /// <summary>The keys that the control has done with itself, so that its form isn't told, with KeyPreview neither: what moves the caret, deletes or is for the clipboard.</summary>
    private static bool IsOwn(int code, KeyModifiers modifiers) => code switch
    {
        8 or 13 or (>= 33 and <= 40) or 45 or 46 => true,
        9 => !modifiers.HasFlag(KeyModifiers.Control),
        'C' or 'V' or 'X' or 'Z' => modifiers == Command,
        _ => false,
    };

    private static int CodeOf(KeyEventArgs e) => e.Key switch
    {
        _ when e.KeyModifiers.HasFlag(KeyModifiers.Alt) => TextBoxKeyEvents.TextBoxKeyCode(e),
        Key.Tab => 9,
        Key.Enter => 13,
        Key.Escape => 27,
        _ => TextBoxKeyEvents.TextBoxKeyCode(e),
    };

    private void RaiseKey(EventClass eventClass, int code, KeyModifiers modifiers, Action<int> completed)
    {
        var shift = (modifiers.HasFlag(KeyModifiers.Shift) ? 1 : 0) | (modifiers.HasFlag(KeyModifiers.Control) ? 2 : 0) | (modifiers.HasFlag(KeyModifiers.Alt) ? 4 : 0);
        TextBoxKeyEvents.DeliverToControl(this, eventClass, code, shift, result =>
        {
            if (IsOwn(eventClass == ComponentBaseClass.KeyUpEvent ? code : result, modifiers)) completed(result);
            else TextBoxKeyEvents.DeliverToForm(this, eventClass, result, shift, completed);
        });
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        Guarded(e, () =>
        {
            if (CodeOf(e) is var code && code == 0) e.Handled = Act(e.Key, e.KeyModifiers);
            else
                RaiseKey(ComponentBaseClass.KeyDownEvent, code, e.KeyModifiers, result =>
                {
                    // 0 stops the key. Another code makes it that key, with the same Shift and Ctrl.
                    if (result != code) e.Handled = true;
                    if (result == code) e.Handled |= Act(e.Key, e.KeyModifiers);
                    else if (KeyOf(result) is { } other && !Act(other, e.KeyModifiers) && LetterOf(result, e.KeyModifiers) is { } letter) PressLetter(letter);
                });
        });
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (CodeOf(e) is not 0 and var code) RaiseKey(ComponentBaseClass.KeyUpEvent, code, e.KeyModifiers, _ => { });
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || e.Text is not { Length: > 0 } text) return;
        // KeyPress has the letter's number in the code page, and what isn't in it is typed as the nearest letter or as a question mark (measured, #9047).
        Guarded(e, () =>
        {
            foreach (var letter in text.EnumerateRunes())
                foreach (var kept in RtfDocument.InCodePage(letter.ToString())) PressLetter(kept);
        });
        e.Handled = true;
    }

    private static Key? KeyOf(int code) => code switch
    {
        8 => Key.Back, 13 => Key.Enter, 27 => Key.Escape, 32 => Key.Space, 33 => Key.PageUp, 34 => Key.PageDown, 35 => Key.End, 36 => Key.Home, 37 => Key.Left, 38 => Key.Up,
        39 => Key.Right, 40 => Key.Down, 45 => Key.Insert, 46 => Key.Delete, >= '0' and <= '9' => Key.D0 + code - '0', >= 'A' and <= 'Z' => Key.A + code - 'A', _ => null,
    };

    // What a key types that a handler has chosen. The signs, and those over the figures, depend on the keyboard.
    private static char? LetterOf(int code, KeyModifiers modifiers) => (code, modifiers) switch
    {
        (32, KeyModifiers.None or KeyModifiers.Shift) or (>= '0' and <= '9', KeyModifiers.None) or (>= 'A' and <= 'Z', KeyModifiers.Shift) => (char)code,
        (>= 'A' and <= 'Z', KeyModifiers.None) => char.ToLowerInvariant((char)code),
        _ => null,
    };

    /// <summary>What a key does, with its KeyPress. False where that's for whoever comes next, as with a letter, which comes as text.</summary>
    private bool Act(Key key, KeyModifiers modifiers)
    {
        if (Navigate(key, modifiers) || Shortcut(key, modifiers)) return true;
        var far = modifiers == Command;
        switch (key)
        {
            case Key.Enter:
                PressCode(modifiers.HasFlag(KeyModifiers.Control) ? 10 : 13);
                return MultiLine;
            // Tab by itself goes to the next control.
            case Key.Tab when modifiers.HasFlag(KeyModifiers.Control):
                TypeLetter("\t");
                return true;
            case Key.Escape:
                PressCode(27);
                return false;
            case Key.Insert when modifiers == KeyModifiers.None:
                overtyping = !overtyping;
                return true;
            case Key.Back:
                TakeOut(right: false, far);
                PressCode(far ? 127 : 8);
                return true;
            case Key.Delete when far || modifiers == KeyModifiers.None:
                TakeOut(right: true, far);
                return true;
            default:
                return false;
        }
    }

    private void PressLetter(char letter)
    {
        var code = RtfDocument.CodeOf(letter);
        TextBoxKeyEvents.Deliver(this, ComponentBaseClass.KeyPressEvent, code, null, result =>
        {
            if (result == code) TypeLetter(letter.ToString());
            else TypeCode(result);
        });
    }

    /// <summary>
    /// KeyPress for a key that types no letter. A handler can make it one, which is typed even after a Backspace has deleted something. The form isn't told of 13.
    /// </summary>
    private void PressCode(int code)
    {
        if (code == 13) TextBoxKeyEvents.DeliverToControl(this, ComponentBaseClass.KeyPressEvent, code, null, TypeCode);
        else TextBoxKeyEvents.Deliver(this, ComponentBaseClass.KeyPressEvent, code, null, TypeCode);
    }

    // What KeyAscii ends as is typed: a line's end for 10 and 13, a tab for 9, and nothing for the other codes below 32, Backspace's too, nor for one above 255.
    private void TypeCode(int code)
    {
        if (code is 10 or 13)
        {
            if (MultiLine) InsertFromInput("\r\n");
        }
        else if (code == 9) TypeLetter("\t");
        else if (code is >= -128 and < 0 or >= 32 and < 256 and not 127 && TextBoxKeyEvents.ReplacementText(code) is { } letter) TypeLetter(letter);
    }

    private void TypeLetter(string letter)
    {
        var over = overtyping && Length == 0 && Start < Document.Text.Length && !IsBreak(Document.Text[Start]);
        // One more letter than MaxLength isn't taken, though it would take the place of another.
        if (over && InputMaxLength > 0 && Document.Text.Length >= InputMaxLength) return;
        InsertFromInput(letter, taken: over ? 1 : TakenBy(letter: true));
    }
}
