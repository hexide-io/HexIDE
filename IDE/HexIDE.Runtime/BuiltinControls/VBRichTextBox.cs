using Avalonia.Controls;
using Avalonia.LogicalTree;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.RichText;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.BuiltinControls;

public sealed partial class VBRichTextBox : Control
{
    internal bool MultiLine { get; init; } = true;
    internal int ScrollBars { get; init; }
    internal RtfDocument Document
    {
        get;
        // Once a line has gone from right to left, every text in the box names its lines' directions (measured, #9089).
        private set => field = field.HasDirections && !value.HasDirections ? value.WithDirections() : value;
    } = RtfDocument.Empty;
    internal int Start { get; private set; }
    internal int Length { get; private set; }

    /// <summary>The format of a text the box gets while it's empty: its own Font, in black.</summary>
    internal RtfCharacterFormat OwnFormat
    {
        get => ownFormat;
        init => Document = RtfDocument.EmptyIn(ownFormat = value);
    }
    private readonly RtfCharacterFormat ownFormat = new();
    private RtfCharacterFormat? insertionFormat;

    // A picture's own mark isn't for what's written behind it, before it or in its place (measured, #9004). It stops TextRTF.
    private RtfCharacterFormat FormatAt(int position) => (Document.Slice(position, 1).FirstOrDefault()?.Format ?? Document.End) with { Unwritten = null };

    /// <summary>The look of the selection's first letter, or the caret's, for what takes its place.</summary>
    internal RtfCharacterFormat SelectedFormat => SelectedRuns.First().Format with { Unwritten = null };

    /// <summary>How much of the selection is in the text: not its last line's end, which is two more.</summary>
    internal int TextLength => Math.Min(Length, Document.Text.Length - Start);

    /// <summary>What a letter put at the caret looks like (measured, #9004): as set there with nothing selected, or as what was just removed there, else as the letter before
    /// it, and at the start of a line as the one after it. It's protected within protected text, and not behind the last letter of one.</summary>
    internal RtfCharacterFormat CaretFormat
    {
        get
        {
            if (insertionFormat is not null) return insertionFormat;
            var after = FormatAt(Start);
            if (Start == 0 || Document.Text[Start - 1] is '\r' or '\n') return after;
            var before = FormatAt(Start - 1);
            return before.Protected && !after.Protected ? before with { Protected = false } : before;
        }
    }

    private RtfRun[] Selection => [.. Document.Slice(Start, TextLength)];
    internal IEnumerable<RtfRun> SelectedRuns => Selection is { Length: > 0 } selected ? selected
        : [new RtfRun("", CaretFormat) { Paragraph = CaretParagraph }];
    private RtfParagraphFormat CaretParagraph => Document.Slice(Start, 1).FirstOrDefault()?.Paragraph ?? Document.EndParagraph;

    /// <summary>For a control array's new element, which has the text with its looks, and nothing selected (measured, #9011).</summary>
    internal void CopyTo(VBRichTextBox element)
    {
        (element.Document, element.InputLocked, element.InputMaxLength) = (Document, InputLocked, InputMaxLength);
        (element.Start, element.Length, element.insertionFormat) = (0, 0, null);
    }

    /// <summary>Selects, and raises SelChange if that's another selection than before (measured, #9004). A format set at the caret stays while the caret does.</summary>
    internal void Select(int start, int length, bool forceEvent = false, RtfCharacterFormat? caret = null, bool quiet = false)
    {
        selectionAnchor = null;
        navigationLine = null;
        navigationX = null;
        start = Math.Min(start, Document.Text.Length);
        var changed = Start != start || Length != length;
        Start = start;
        Length = length;
        if (changed || caret is not null) insertionFormat = caret;
        KeepCaretVisible();
        InvalidateVisual();
        if (!quiet && (changed || forceEvent)) this.ExecuteSub(RichTextBoxComponentClass.SelChangeEvent);
    }

    /// <summary>Selects as a program does: half a line's end, the text's own hidden one included, is the place before it (measured, #9004).</summary>
    internal void SelectText(long start, long length)
    {
        var from = Whole(Math.Min(start, Document.Text.Length));
        SelectRange(from, from + length);
    }

    private void SelectRange(long from, long to) => Select(Whole(from), Whole(to) - Whole(from));

    private int Whole(long position)
    {
        var text = Document.Text;
        return position > text.Length ? position == text.Length + 1 ? text.Length : text.Length + 2
            : position > 0 && position < text.Length && text[(int)position - 1] == '\r' && text[(int)position] == '\n' ? (int)position - 1 : (int)position;
    }

    private void Replace(RtfDocument document, RtfCharacterFormat? caret = null)
    {
        var stillEmpty = Document.Text.Length == 0 && document.Text.Length == 0;
        Document = document;
        insertionFormat = null;
        Select(0, 0, caret: caret);
        if (stillEmpty) InvalidateVisual();
        else Changed();
    }

    internal void SetRtf(RtfDocument document)
    {
        RefuseTextLimit();
        // One without MultiLine takes the first line, as from its form's file (measured, #9004).
        Replace(MultiLine ? document : RichTextBoxPersistence.FirstParagraph(document));
    }

    /// <summary>The new text looks as the first letter of the old one did, wherever the caret is. An empty box starts afresh with its own font, though the caret keeps its
    /// format until something else is written or selected (measured, #9004).</summary>
    internal void SetText(string text)
    {
        if (InputMaxLength < 0) RefuseTextLimit();
        if (InputMaxLength > 0 && text.Length > InputMaxLength) text = text[..InputMaxLength];
        if (!MultiLine) text = text.Split(['\r', '\n'])[0];
        if (text.Length == 0)
        {
            Replace(RtfDocument.EmptyIn(OwnFormat), Document.Text.Length == 0 ? null : SelectedFormat);
            return;
        }
        Replace(RtfDocument.FromText(text, FormatAt(0)));
    }

    internal void ReplaceSelection(RtfDocument replacement, bool plain, bool fromInput = false, int? taken = null)
    {
        if (!plain && !fromInput) RefuseTextLimit();
        else if (!fromInput && InputMaxLength != 0)
        {
            if (InputMaxLength > 0 && Length == 0 && Start == Document.Text.Length && Start >= InputMaxLength) return;
            throw new NotImplementedException("RichTextBox code selection replacement with MaxLength is not implemented (#1100)");
        }
        // A box for one line takes the first one, though SelText with nothing but a line's end puts that in (measured, #9004).
        if (!MultiLine && replacement.Text.IndexOfAny(['\r', '\n', '\v', '\f']) is >= 0 and var firstLine && !(plain && replacement.Text is "\r\n"))
            replacement = replacement.WithRuns(replacement.Slice(0, firstLine));
        var nothing = replacement.Text.Length == 0;
        if (nothing && Length == 0) return;
        if (!fromInput) RememberCode();
        var format = SelectedFormat;
        // What code writes is in the font's plain character set, whatever the letters round it are in (measured, #9089).
        if (plain && !fromInput && Document.Text.Length > 0 && format.Charset is not (null or 0 or 2)) format = format with { Charset = 0 };
        // Taking out the end's format with the text leaves it the first letter's (measured, #9004).
        if (nothing && Start + Length > Document.Text.Length) Document = Document.EndingIn(format);
        var paragraph = CaretParagraph;
        var until = Start + (taken ?? TextLength);
        // A line typed at the end goes on in the same format on the next line. One written by code or pasted with its RTF doesn't: that has the end's (measured, #9004).
        var typed = fromInput && plain;
        if (typed && until == Document.Text.Length && replacement.Text.EndsWith('\n')) Document = Document.EndingIn(format);
        var inserted = !plain ? replacement.IsPlainText ? [.. replacement.Runs.Select(run => run with { Paragraph = paragraph })] : replacement.Runs : nothing ? [] : new[] { new RtfRun(replacement.Text, format) { Paragraph = paragraph } };
        var before = Document.Slice(0, Start);
        // A last line that's empty afterwards has the paragraph that the text was put into.
        var endParagraph = until < Document.Text.Length ? null : plain ? paragraph : Document.EndParagraph;
        if (!plain && !replacement.IsPlainText)
        {
            // Each inserted line has its own paragraph, and so has the text before it on the first one. What follows the last line's end is in the paragraph it's
            // put into (measured, #9004).
            var lines = replacement.Text.LastIndexOf('\n') + 1;
            var into = Document.Slice(until, 1).FirstOrDefault()?.Paragraph ?? Document.EndParagraph;
            inserted = [.. replacement.Slice(0, lines),
                .. replacement.Slice(lines, replacement.Text.Length - lines).Select(run => run with { Paragraph = into })];
            if (lines > 0)
            {
                var line = Start == 0 ? 0 : Document.Text.LastIndexOf('\n', Start - 1) + 1;
                before = Document.Slice(0, line).Concat(Document.Slice(line, Start - line).Select(run => run with { Paragraph = inserted[0].Paragraph }));
            }
        }
        // Everything with the hidden end taken out leaves a paragraph like those that come with RTF (measured, #9004).
        if ((nothing || !plain) && Start == 0 && Length > Document.Text.Length) endParagraph = (endParagraph ?? Document.EndParagraph) with { FromRtf = true };
        var runs = before.Concat(inserted).Concat(Document.Slice(until, Document.Text.Length - until)).ToArray();
        Document = Document.WithRuns(runs, replacement, endParagraph);
        // Before the handlers, which can write a text of their own. That one isn't undone (measured, #9047).
        lastInputDocument = Document;
        // Behind what's typed the caret has its look, also at the start of a line that has another one (measured, #9004).
        Select(Start + replacement.Text.Length, 0, caret: nothing || typed ? format : null);
        Changed();
    }

    /// <summary>With nothing selected it's the caret's format alone, and nobody is told (measured, #9004).</summary>
    internal void FormatSelection(Func<RtfCharacterFormat, RtfCharacterFormat> apply) => FormatSelection(run => [run with { Format = apply(run.Format) }]);

    private void FormatSelection(Func<RtfRun, IReadOnlyList<RtfRun>> apply)
    {
        if (Length == 0)
        {
            insertionFormat = apply(new RtfRun("", CaretFormat))[0].Format;
            return;
        }
        RememberCode();
        var pastTheEnd = Start + Length > Document.Text.Length;
        if (Selection is { Length: > 0 } selected)
        {
            var until = Math.Min(Start + Length, Document.Text.Length);
            Document = Document.WithRuns(Document.Slice(0, Start).Concat(selected.SelectMany(apply))
                .Concat(Document.Slice(until, Document.Text.Length - until)));
        }
        // The end of the text has a format of its own, which a selection reaching past the last letter includes (measured, #9004).
        if (pastTheEnd) Document = Document.EndingIn(apply(new RtfRun("", Document.End))[0].Format);
        lastInputDocument = Document;
        Changed();
    }

    /// <summary>
    /// SelFontName. Letters of another character set keep it in a font that has it, and stay in their own font where the new one hasn't (measured, #9089).
    /// </summary>
    internal void SetFontName(string name) => FormatSelection(run =>
    {
        var other = run.Format.InFont(name);
        if (run.Format.Charset is not { } charset || !RtfDocument.IsForeign(charset)) return [run with { Format = other }];
        if (RtfDocument.HasCharset(name, charset)) return [run with { Format = other with { Charset = charset } }];
        var parts = new List<RtfRun>();
        foreach (var letter in run.Text) parts.Add(run with { Text = letter.ToString(), Format = RtfDocument.IsForeignLetter(letter) ? run.Format : other });
        return parts.Count > 0 ? parts : [run with { Format = other }];
    });

    internal void Align(string alignment, bool fromKey = false)
    {
        var text = Document.Text;
        RtfParagraphFormat Aligned(RtfParagraphFormat paragraph) => paragraph with
        {
            Alignment = alignment, FromRtf = true
        };
        var from = Start == 0 ? 0 : text.LastIndexOf('\n', Start - 1, Start) + 1;
        var end = text.IndexOf('\n', Start + Math.Max(TextLength - 1, 0));
        if (end < 0) end = text.Length;
        else end++;
        // The last line, which may be empty, with the caret in it or a selection that goes past it.
        var last = Start == text.Length || Start + Length > text.Length;
        Document = Document.WithRuns(Document.Slice(0, from)
            .Concat(Document.Slice(from, end - from).Select(run => run with { Paragraph = Aligned(run.Paragraph) }))
            .Concat(Document.Slice(end, text.Length - end)), endParagraph: last ? Aligned(Document.EndParagraph) : null);
        if (fromKey) lastInputDocument = Document;
        Changed();
    }

    private void RefuseTextLimit()
    {
        if (InputMaxLength != 0)
            throw new NotImplementedException("RichTextBox RTF editing with MaxLength is not implemented (#1100)");
    }

    // The runs of Change handlers of this box. One that's still live hasn't come to its end.
    private readonly List<object> changing = [];

    /// <summary>Raises Change, but not for what the box's own Change handler does to it. So one that colours the text isn't called for ever (measured, #9107).</summary>
    private void Changed()
    {
        InvalidateVisual();
        var module = this.FindLogicalAncestorOfType<IModuleExecutionRoot>();
        var events = module?.Events ?? (module as IFormView)?.Context.Events;
        changing.RemoveAll(run => events?.Live.Contains(run) != true);
        if (changing.Count > 0) return;
        foreach (var handler in ControlEvents.Handlers(this, module, TextBoxComponentClass.ChangeEvent.Name))
            handler.Root.ExecuteEvent(handler.Name, () =>
            {
                if (events?.Current is { } run) changing.Add(run);
                return handler.Own && VBProps.GetIndex(this) is { } index ? [new Vb6Value(index)] : [];
            });
    }
}
