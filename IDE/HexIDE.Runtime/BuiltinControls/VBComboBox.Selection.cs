using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

// SelStart, SelLength and SelText of a Dropdown Combo and a Simple Combo (measured, #9028).
public partial class VBComboBox
{
    // What code selected while there was no edit box yet, as in Form_Load.
    private (int Start, int Length) selectedEarly;

    // Nothing stays selected once the focus has gone to something else (measured, #9028). An open menu doesn't take the focus in VB6.
    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        if (IsEditable && (VBMenuBar.Underlying(e.NewFocusedElement) as ILogical)?.FindLogicalAncestorOfType<VBComboBox>(includeSelf: true) != this)
            SelectText(0, 0);
    }

    /// <summary>What's selected of its Text: where it starts, and how long it is.</summary>
    internal (int Start, int Length) TextSelection
    {
        get
        {
            var length = VBText.Length;
            var (from, to) = editBox is { } box ? (box.SelectionStart, box.SelectionEnd)
                : (selectedEarly.Start, selectedEarly.Start + selectedEarly.Length);
            (from, to) = (Math.Clamp(from, 0, length), Math.Clamp(to, 0, length));
            return (Math.Min(from, to), Math.Abs(to - from));
        }
    }

    /// <summary><c>SelStart = n</c> and <c>SelLength = n</c> from code: as far as the text goes, with no error past it.</summary>
    internal void SelectText(long start, long length)
    {
        var end = VBText.Length;
        var from = (int)Math.Min(start, end);
        var to = (int)Math.Min(from + length, end);
        selectedEarly = (from, to - from);
        if (editBox is { } box)
            SelectIn(box);
    }

    // The caret goes to the selection's start first, as for a TextBox (#1385).
    private void SelectIn(TextBox box)
    {
        box.CaretIndex = selectedEarly.Start;
        box.SelectionStart = selectedEarly.Start;
        box.SelectionEnd = selectedEarly.Start + selectedEarly.Length;
    }

    /// <summary>
    /// <c>SelText = s</c>: it takes the selection's place, or goes in at the caret, and the caret stands after it. No item is selected any more, and
    /// Change is raised once, whether the text is another one now or not. It's code's, so a Locked or a disabled combo box takes it.
    /// </summary>
    internal void ReplaceSelectedText(string insert)
    {
        var (start, length) = TextSelection;
        var text = VBText;
        PutText(text[..start] + insert + text[(start + length)..], start + insert.Length);
        this.ExecuteSub(TextBoxComponentClass.ChangeEvent);
    }

    // Puts a text of code's in the edit box, with the caret at a place in it.
    private void PutText(string text, int caret)
    {
        textFromCode = true;
        try
        {
            SelectedIndex = -1;
            Text = text;
        }
        finally
        {
            textFromCode = false;
        }
        SelectText(caret, 0);
    }
}
