using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.RichText;
using Serilog;

namespace HexIDE.Runtime.BuiltinControls;

public sealed partial class VBRichTextBox
{
    // Each letter typed keeps the text as it was before. So a long one keeps fewer of them, and the oldest go first: this many letters in all, and always the last.
    private const int MostToUndo = 8_000_000;

    private readonly LinkedList<(RtfDocument Document, int Start, int Length)> undo = new();
    private int lettersToUndo;
    private RtfDocument? lastInputDocument;
    private Vector scrollOffset;

    static VBRichTextBox()
    {
        AttachedEvents.AttachMouse<VBRichTextBox>(AttachedEvents.DblClick.InPlaceOfMouseDown);
        AttachedEvents.AttachClick<VBRichTextBox>();
        PointerPressedEvent.AddClassHandler<VBRichTextBox>((box, e) => box.Guarded(e, () => box.Press(e)));
        PointerMovedEvent.AddClassHandler<VBRichTextBox>((box, e) => box.Guarded(e, () => box.Drag(e)));
        PointerReleasedEvent.AddClassHandler<VBRichTextBox>((box, e) => box.Guarded(e, () => box.Release(e)));
        PointerCaptureLostEvent.AddClassHandler<VBRichTextBox>((box, _) => box.selecting = MouseSelection.None);
    }

    private void RememberEdit()
    {
        if (lastInputDocument != null && !ReferenceEquals(Document, lastInputDocument)) ForgetEdits();
        KeepEdit();
    }

    private void ForgetEdits()
    {
        undo.Clear();
        lettersToUndo = 0;
    }

    private void KeepEdit()
    {
        undo.AddLast((Document, Start, Length));
        lettersToUndo += Document.Text.Length;
        while (lettersToUndo > MostToUndo && undo.Count > 1)
        {
            lettersToUndo -= undo.First!.Value.Document.Text.Length;
            undo.RemoveFirst();
        }
    }

    // SelText and the formats can be undone as what's typed can, but only the last one, as in VB6 (measured, #9047): a program that writes a log this way would keep every text it had.
    private void RememberCode()
    {
        ForgetEdits();
        KeepEdit();
    }

    private void UndoInput()
    {
        // Text and TextRTF assigned by code leave nothing to undo (measured, #9047).
        if (!ReferenceEquals(Document, lastInputDocument)) ForgetEdits();
        if (!CanEdit || undo.Last is not { Value: var previous }) return;
        undo.RemoveLast();
        lettersToUndo -= previous.Document.Text.Length;
        Document = previous.Document;
        lastInputDocument = Document;
        insertionFormat = null;
        Select(previous.Start, previous.Length, true);
        Changed();
    }

    private bool Shortcut(Key key, KeyModifiers modifiers)
    {
        // The older keys for the same three.
        if (key is Key.Insert or Key.Delete && modifiers is KeyModifiers.Shift or KeyModifiers.Control)
        {
            if (key == Key.Delete && modifiers == KeyModifiers.Shift) CutFromKey(pressed: false);
            else if (key == Key.Insert && modifiers == KeyModifiers.Shift) PasteFromKey(pressed: false);
            else if (key == Key.Insert) _ = CopyInput(TextLength);
            else return false;
            return true;
        }
        if (modifiers != Command)
        {
            if (modifiers == (Command | KeyModifiers.Shift) && key is >= Key.A and <= Key.Z) PressCode(1 + key - Key.A);
            return false;
        }
        switch (key)
        {
            // They raise their KeyPress when the clipboard is through.
            case Key.X:
                CutFromKey(pressed: true);
                return true;
            case Key.V:
                PasteFromKey(pressed: true);
                return true;
            case Key.A:
                // The text's hidden end is selected with it, and SelLength counts it as two (measured, #9004).
                SelectText(0, Document.Text.Length + 2);
                break;
            case Key.E or Key.R or Key.L or Key.J when CanEdit:
                RememberEdit();
                Align(key switch { Key.E => "qc", Key.R => "qr", Key.J => "qj", _ => "ql" }, fromKey: true);
                break;
            case Key.Z:
                UndoInput();
                break;
            case Key.C:
                _ = CopyInput(TextLength);
                break;
        }
        // Every letter has its number in the alphabet, so Ctrl+I types a tab, and Ctrl+J and Ctrl+M a line's end (measured, #9047).
        if (key is >= Key.A and <= Key.Z) PressCode(1 + key - Key.A);
        else if (key is Key.OemOpenBrackets or Key.OemPipe or Key.OemQuotes or Key.OemCloseBrackets) PressCode(key == Key.OemOpenBrackets ? 27 : key == Key.OemCloseBrackets ? 29 : 28);
        return key is Key.A or Key.B or Key.C or Key.E or Key.I or Key.J or Key.L or Key.M or Key.R or Key.U or Key.Z;
    }

    // Only what the clipboard has taken is deleted, so nothing's lost where another program holds it.
    private async void CutFromKey(bool pressed)
    {
        try
        {
            var before = (Document, Start, Length);
            if (await CopyInput(TakenBy(letter: false), cut: true) && before == (Document, Start, Length)) InsertFromInput("", taken: TakenBy(letter: false));
            if (pressed) PressCode(24);
        }
        catch (NotImplementedException refusal) { Refuse(refusal); }
    }

    // The text, and beside it the RTF for whatever can read that (measured, #9047). True once the clipboard has it.
    private async Task<bool> CopyInput(int length, bool cut = false)
    {
        if (length == 0 || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return false;
        string? rtf = null;
        try { rtf = Document.WriteSelection(Start, length, Start + Length > Document.Text.Length + 1 && !(cut && BeginsWithinALine)); }
        catch (NotImplementedException) { /* Something in it can't be written yet. The text alone goes then. */ }
        return await CopyText(clipboard, Document.Text.Substring(Start, length), rtf);
    }

    // Another program can hold the clipboard. Out of a key's handler that failure would end the process, the IDE with it, so a
    // copy or a paste that can't reach the clipboard is logged and does nothing (#8566).
    internal static async Task<bool> CopyText(IClipboard clipboard, string text, string? rtf = null)
    {
        try
        {
            var item = DataTransferItem.CreateText(text);
            if (rtf is not null) item.Set(AvaloniaTextClipboard.RtfFormat, RtfDocument.AnsiBytes(rtf + "\0"));
            var data = new DataTransfer();
            data.Add(item);
            await clipboard.SetDataAsync(data);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "RichTextBox: the clipboard couldn't be written");
            return false;
        }
    }

    /// <summary>What a paste puts in: the RTF where there is some that HexIDE reads, as SelRTF reads it, and the text.</summary>
    internal static async Task<(RtfDocument? Formatted, string? Text)> ReadClipboard(IClipboard clipboard, RtfCharacterFormat plain)
    {
        try
        {
            RtfDocument? formatted = null;
            if ((await clipboard.GetDataFormatsAsync()).Contains(AvaloniaTextClipboard.RtfFormat))
                try
                {
                    if (await clipboard.TryGetValueAsync(AvaloniaTextClipboard.RtfFormat) is { } bytes)
                    {
                        var end = Array.IndexOf(bytes, (byte)0);
                        var rtf = RtfDocument.AnsiText(end < 0 ? bytes : bytes[..end]);
                        // TextRTF takes what isn't RTF as text, and nobody wants to paste that. A table or a picture would leave a box whose TextRTF stops the program.
                        if (RtfDocument.ReadSelection(rtf, plain) is var read && read.Text != rtf && read.CanBeWritten) formatted = read;
                    }
                }
                // From Word, say, or damaged. Its text is there as well.
                catch (Exception ex) { Log.Debug(ex, "RichTextBox: the RTF on the clipboard can't be read, so its text is taken"); }
            return (formatted, await clipboard.TryGetTextAsync());
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "RichTextBox: the clipboard couldn't be read");
            return default;
        }
    }

    // An async void that throws reaches the UI thread's context, so its refusal takes the same route as the handlers'.
    private async void PasteFromKey(bool pressed)
    {
        try
        {
            await PasteInput();
            if (pressed) PressCode(22);
        }
        catch (NotImplementedException refusal) { Refuse(refusal); }
    }

    internal async Task PasteInput()
    {
        if (!CanEdit || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        var (pasted, plain) = await ReadClipboard(clipboard, SelectedFormat);
        if (!CanEdit || (plain ?? pasted?.Text) is not { } text) return;
        // RTF goes in as SelRTF puts it in, with its lines' looks and the last line's end (measured, #9004), and a plain text looks as what's typed there does. A box of
        // one line takes the first one.
        if (pasted is null || InputMaxLength != 0 || !MultiLine) InsertFromInput(MultiLine ? text : text.Split(['\r', '\n'])[0], taken: TakenBy(letter: false));
        else
        {
            RememberEdit();
            ReplaceSelection(pasted, plain: false, fromInput: true, TakenBy(letter: false));
        }
    }

    private void KeepCaretVisible()
    {
        if (Bounds.Width <= 4 || Bounds.Height <= 4) return;
        using var layout = CreateLayout();
        var caret = CaretBounds(layout, Math.Min(selectionAnchor.HasValue ? selectionEnd : Start, Document.Text.Length));
        var x = scrollOffset.X;
        var y = scrollOffset.Y;
        if (caret.X < x) x = caret.X;
        else if (caret.Right > x + Bounds.Width - 4) x = caret.Right - Bounds.Width + 4;
        if (caret.Y < y) y = caret.Y;
        else if (caret.Bottom > y + Bounds.Height - 4) y = caret.Bottom - Bounds.Height + 4;
        scrollOffset = new Vector(Math.Max(0, x), Math.Max(0, y));
    }
}
