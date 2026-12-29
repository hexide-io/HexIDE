using Avalonia.Controls;
using Avalonia.Input;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// Shift+Delete in a text box. It cuts, as Ctrl+X does, and with nothing selected it takes the letter before the caret (measured, #9064). Avalonia
/// deletes without the clipboard, and then what somebody meant to move is gone. A locked box does nothing, where it copies on Ctrl+X (#5300).
/// </summary>
internal static class ShiftDelete
{
    internal static bool Is(KeyEventArgs e) => !e.Handled && e is { Key: Key.Delete, KeyModifiers: KeyModifiers.Shift };

    /// <summary>Does it. To be called while the box's Change is held.</summary>
    internal static void Do(TextBox box, KeyEventArgs e)
    {
        e.Handled = true;
        if (box.IsReadOnly)
            return;
        if (box.SelectionStart != box.SelectionEnd)
        {
            // A password never goes to the clipboard, and stays where it is (measured, #9064). Cut doesn't ask.
            if (box.PasswordChar == default)
                box.Cut();
            return;
        }
        var at = box.SelectionEnd;
        if (at == 0 || box.Text is not { } text)
            return;
        box.SelectionStart = at >= 2 && (text[at - 2] == '\r' && text[at - 1] == '\n' || char.IsSurrogatePair(text[at - 2], text[at - 1])) ? at - 2 : at - 1;
        box.SelectedText = "";
    }
}
