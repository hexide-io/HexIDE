using System.Globalization;
using System.Text;

namespace HexIDE.Runtime.RichText;

internal sealed partial class RtfDocument
{
    // The control writes a format against this one, so a text that starts in Arial names no font (measured, #9004).
    private static readonly RtfFont StartingFont = new("Arial", 0, @"\fnil");
    private static readonly RtfFont BulletFont = new("Symbol", 2, @"\fnil");

    public string Write()
    {
        var written = Runs.Where(run => run.Text.Length > 0).ToList();
        if (written.Count == 0 || written[^1].Format != End || !Same(written[^1].Paragraph, EndParagraph))
            written.Add(new RtfRun("", End) { Paragraph = EndParagraph });
        return Write(written, Opening, Closing);
    }

    /// <summary>
    /// SelRTF: written as the whole text is, but where it ends inside a line no line end is added (226 selections measured, #9004). <paramref name="hiddenEnd"/>
    /// tells that the end behind the last line is selected too.
    /// </summary>
    public string WriteSelection(int start, int length, bool hiddenEnd = false)
    {
        if (start < 0 || length < 0 || start > Text.Length - length)
            throw new ArgumentOutOfRangeException(nameof(start));
        var selected = Text.AsSpan(start, length);
        var end = hiddenEnd ? End : null;
        // A line's end has the line's paragraph, also where there's nothing else in it (measured, #9004).
        var endParagraph = hiddenEnd ? EndParagraph : null;
        if (!hiddenEnd && selected.EndsWith("\r\n", StringComparison.Ordinal))
        {
            var last = Slice(start + length - 1, 1).Single();
            (end, endParagraph) = (last.Format, last.Paragraph);
            length -= 2;
        }
        // Half a line's end is nothing.
        else if (selected.EndsWith("\r", StringComparison.Ordinal) && Text.AsSpan(start + length).StartsWith("\n", StringComparison.Ordinal)) length--;
        var written = Slice(start, length).ToList();
        if (end is null && written.Count == 0) return WrittenHeader() + "\\uc1 }\r\n";
        var paragraph = endParagraph ?? written.LastOrDefault()?.Paragraph ?? Slice(start, 1).FirstOrDefault()?.Paragraph ?? EndParagraph;
        if (end is not null && (written.Count == 0 || written[^1].Format != end || !Same(written[^1].Paragraph, paragraph)))
            written.Add(new RtfRun("", end) { Paragraph = paragraph });
        var lines = end is not null || written.Exists(run => run.Text.Contains('\n'));
        return Write(written, lines ? Opening : @"\uc1\pard", end is not null ? Closing : "}\r\n");
    }

    // Whether two paragraphs are written as one.
    private static bool Same(RtfParagraphFormat one, RtfParagraphFormat other) => one == other;

    private const string Opening = @"\viewkind4\uc1\pard", Closing = "\r\n\\par }\r\n", LineEnd = "\r\n\\par ";

    private string WrittenHeader() => (header.Bidi ? @"{\rtf1\fbidis\ansi" : @"{\rtf1\ansi") + Word("ansicpg", header.CodePage) + @"\deff0" + Word("deflang", header.Language) + Word("deflangfe", header.FarEastLanguage) + Word("deftab", header.TabWidth);

    private static string Word(string name, int? number) => number is { } given ? "\\" + name + given.ToString(CultureInfo.InvariantCulture) : "";

    private string Write(List<RtfRun> written, string opening, string closing)
    {
        if (written.Select(run => run.Format.Unwritten ?? run.Paragraph.Unwritten).FirstOrDefault(word => word is not null) is { } missing) throw Unsupported("writing " + missing);
        // VB6 writes them in fonts and directions of their own.
        if (written.Exists(run => run.Text.Any(FromRightToLeft))) throw Unsupported("writing " + LettersFromRightToLeft);
        var writtenFonts = new Dictionary<RtfFont, RtfFont>();
        foreach (var letters in written.GroupBy(run => run.Format.Font))
            writtenFonts[letters.Key] = WrittenFont(letters.Key, letters);
        // The tables hold what the text uses, in its order (measured, #9004). A list's dots come last, unless the text has their font, and so do the colours behind lines (#9089).
        List<RtfFont> fonts = [.. written.Select(run => writtenFonts[run.Format.Font]).Distinct()];
        if (written.Exists(run => run.Paragraph.Bullet is { Kind.Length: 0 }) && !fonts.Exists(IsBulletFont)) fonts.Add(BulletFont);
        List<int?> colors = [null];
        foreach (var color in written.SelectMany(run => new[] { ColorIn(run.Format), run.Format.Highlight }).Concat(written.Select(run => run.Paragraph.Shade)))
            if (color is not null && !colors.Contains(color)) colors.Add(color);
        var output = new StringBuilder(WrittenHeader()).Append(@"{\fonttbl");
        for (var id = 0; id < fonts.Count; id++)
        {
            var font = fonts[id];
            if (!CanName(font)) throw Unsupported("font name encoding");
            output.Append(@"{\f").Append(id).Append(font.Family).Append(Word("fcharset", font.Charset));
            // Windows has these three under a name of their own for each character set.
            var suffix = SuffixOf(font);
            if (suffix.Length > 0) output.Append(@"{\*\fname ").Append(font.Name).Append(";}");
            else output.Append(' ');
            foreach (var letter in font.Name + suffix)
            {
                if (letter is > '\u001F' and < '\u007F' and not ('\\' or '{' or '}' or ';')) output.Append(letter);
                else foreach (var part in FontLetters(font.Charset).GetBytes([letter])) AppendHex(output, part);
            }
            output.Append(";}");
        }
        output.Append("}\r\n");
        if (colors.Count > 1)
        {
            output.Append(@"{\colortbl ;");
            foreach (var color in colors.Skip(1))
                output.Append(@"\red").Append(color!.Value & 255).Append(@"\green").Append(color.Value >> 8 & 255).Append(@"\blue").Append(color.Value >> 16 & 255).Append(';');
            output.Append("}\r\n");
        }
        if (written.Select(run => run.Paragraph.Style).Where(style => style > 0).Distinct().Order().ToList() is { Count: > 0 } used)
        {
            output.Append(@"{\stylesheet");
            if (styles.TryGetValue(0, out var usual)) output.Append("{ ").Append(usual).Append(";}");
            foreach (var style in used) output.Append(@"{\s").Append(style).Append(' ').Append(styles.GetValueOrDefault(style)).Append(";}");
            output.Append("}\r\n");
        }
        output.Append(opening);
        string ColorOf(int? color) => colors.IndexOf(color).ToString(CultureInfo.InvariantCulture);
        string FontNumber(RtfFont font) => fonts.IndexOf(font).ToString(CultureInfo.InvariantCulture);
        var previous = new RtfCharacterFormat { PointSize = -1 };
        // Reading starts in the table's first font, which a bullet's can be.
        RtfFont? previousFont = fonts[0] == StartingFont ? StartingFont : null;
        var previousLanguage = header.Language;
        RtfParagraphFormat? paragraph = null;
        var number = 0;
        var numbered = (RtfBullet?)null;
        var newLine = false;
        // A word that's ended by what comes behind it: another one, a group, or else a space (measured, #9089).
        var open = false;
        void End(char next)
        {
            if (open && next is not ('\\' or '{')) output.Append(' ');
            open = false;
        }
        // The dot or number that stands before each line of a list. It's in the font of the line's end (measured, #9089).
        string Bullet(RtfBullet bullet, int index, int position, bool first)
        {
            newLine = false;
            if (bullet.Kind.Length == 0)
            {
                numbered = null;
                var dot = @"\f" + fonts.FindIndex(IsBulletFont).ToString(CultureInfo.InvariantCulture);
                return @"{\pntext" + dot + @"\'B7\tab}" + (first ? @"{\*\pn\pnlvlblt\pn" + dot[1..] + Word("pnindent", bullet.Indent) + @"{\pntxtb\'B7}}" : "");
            }
            number = numbered == bullet ? number + 1 : bullet.Start;
            numbered = bullet;
            while (index < written.Count - 1 && written[index].Text.IndexOf('\r', position) < 0) (index, position) = (index + 1, 0);
            var font = @"\f" + FontNumber(writtenFonts[written[index].Format.Font]);
            var text = "{\\pntext" + font + " " + bullet.Counted(number) + @"\tab}";
            if (!first) return text;
            text += @"{\*\pn\pnlvlbody\pn" + font[1..] + Word("pnindent", bullet.Indent) + Word("pnstart", bullet.Start) + "\\" + bullet.Kind;
            if (bullet.Before.Length > 0) text += @"{\pntxtb" + bullet.Before + "}";
            if (bullet.After.Length > 0) text += @"{\pntxta" + bullet.After + "}";
            return text + "}\r\n";
        }
        for (var index = 0; index < written.Count; index++)
        {
            var run = written[index];
            var current = run.Format;
            if (current.Color > 0xffffff || current.PointSize == 1638.35f)
                throw Unsupported("selection values without a measured RTF conversion");
            void Control(string word)
            {
                output.Append('\\').Append(word);
                open = true;
            }
            void Number(string word, int value, int before)
            {
                if (value != before) Control(word + value.ToString(CultureInfo.InvariantCulture));
            }
            if (index == 0 || !Same(run.Paragraph, paragraph!))
            {
                if (index > 0) Control("pard");
                paragraph = run.Paragraph;
                var length = output.Length;
                output.Append(paragraph.WrittenBefore(shade => colors.IndexOf(shade)));
                newLine = false;
                if (paragraph.Bullet is { } bullet) output.Append(Bullet(bullet, index, 0, first: true));
                else numbered = null;
                output.Append(paragraph.WrittenBehind(header.Bidi));
                if (output.Length > length) open = output[^1] is not (' ' or '}' or '\n');
            }
            // In VB6's order (1,000 pairs of words measured, #9089).
            if (ColorIn(current) != ColorIn(previous)) Control("cf" + ColorOf(ColorIn(current)));
            if (current.Highlight != previous.Highlight) Control("highlight" + ColorOf(current.Highlight));
            if (current.Language != previousLanguage) Control("lang" + current.Language.ToString(CultureInfo.InvariantCulture));
            previousLanguage = current.Language;
            Number("expndtw", current.Spacing, previous.Spacing);
            Number("animtext", current.Animation, previous.Animation);
            Number("kerning", current.Kerning, previous.Kerning);
            var underline = current.Underline ? current.UnderlineKind : "ulnone";
            if (underline != (previous.Underline ? previous.UnderlineKind : "ulnone")) Control(underline);
            if (current.Script != previous.Script) Control(current.Script.Length > 0 ? current.Script : "nosupersub");
            if (current.Bold != previous.Bold) Control(current.Bold ? "b" : "b0");
            if (current.Italic != previous.Italic) Control(current.Italic ? "i" : "i0");
            if (current.StrikeThrough != previous.StrikeThrough) Control(current.StrikeThrough ? "strike" : "strike0");
            if (current.Protected != previous.Protected) Control(current.Protected ? "protect" : "protect0");
            foreach (var effect in RtfCharacterFormat.EffectWords)
                if (current.Has(effect) != previous.Has(effect)) Control(current.Has(effect) ? effect : effect + "0");
            if (current.Offset != previous.Offset) Control((current.Offset < 0 ? "dn" : "up") + Math.Abs(current.Offset).ToString(CultureInfo.InvariantCulture));
            var font = writtenFonts[run.Format.Font];
            if (font != previousFont) Control("f" + FontNumber(font));
            previousFont = font;
            // 8.25 and 8.5 points are both fs17, and it's written for the one after the other (measured, #9004).
            if (current.PointSize != previous.PointSize) Control("fs" + current.HalfPoints.ToString(CultureInfo.InvariantCulture));
            var follows = index + 1 < written.Count && written[index + 1].Text.StartsWith('\n');
            // A line's end can have its vbCr in one format and its vbLf in the next.
            for (var position = 0; position < run.Text.Length; position++)
            {
                var letter = run.Text[position];
                if (letter == '\r' && (position + 1 < run.Text.Length ? run.Text[position + 1] == '\n' : follows)) continue;
                if (newLine && paragraph!.Bullet is { } next)
                {
                    End('{');
                    output.Append(Bullet(next, index, position, first: false));
                }
                newLine = letter is '\r' or '\n';
                if (letter is > '\u001F' and < '\u0080' and not ('\\' or '{' or '}'))
                {
                    End(letter);
                    output.Append(letter);
                    continue;
                }
                End(newLine ? ' ' : '\\');
                AppendLetter(output, letter, font.Charset);
                open = letter is '\t' or '\u2022' or '\v' or '\f';
            }
            previous = current;
        }
        if (newLine && paragraph!.Bullet is { } last)
        {
            End('{');
            output.Append(Bullet(last, written.Count - 1, written[^1].Text.Length, first: false));
        }
        End(' ');
        return output.Append(closing).ToString();
    }

    // Null is the usual black, which is no colour in the table.
    private static int? ColorIn(RtfCharacterFormat format) => format.Color == 0 && !format.OwnBlack ? null : format.Color;

    private static bool IsBulletFont(RtfFont font) => (font.Name, font.Charset) == (BulletFont.Name, BulletFont.Charset);

    /// <summary>A font as its entry in the table names it. A character set of its own stays where it has the letters.</summary>
    private static RtfFont WrittenFont(RtfFont font, IEnumerable<RtfRun> runs) =>
        font.Charset is null or 0 or 2 || LettersIn(CodePageOf(font.Charset.Value) ?? 1252) is var letters && runs.All(run => run.Text.All(letter => Bytes(letter, letters) is not null))
            ? font : font with { Charset = 0 };

    // Lone line ends, page and line breaks and control letters as VB6 writes them (measured, #9004), but for typographic dashes, quotes and Chr$(160):
    // VB6 has words for them that it reads back as plain ones.
    private static void AppendLetter(StringBuilder output, char letter, int? charset)
    {
        switch (letter)
        {
            case '\r' or '\n': output.Append(LineEnd); return;
            case '\t': output.Append(@"\tab"); return;
            case '\v': output.Append(@"\line"); return;
            case '\f': output.Append(@"\page"); return;
            case '\u00AD': output.Append(@"\-"); return;
            case '\u2022': output.Append(@"\bullet"); return;
            case '\\' or '{' or '}': output.Append('\\').Append(letter); return;
        }
        if (Bytes(letter, FontLetters(charset)) is not { } bytes)
        {
            output.Append(@"\u").Append(((int)letter).ToString(CultureInfo.InvariantCulture)).Append('?');
            return;
        }
        foreach (var part in bytes) AppendHex(output, part);
    }

    /// <summary>A letter in a code page, or null if it hasn't got it.</summary>
    private static byte[]? Bytes(char letter, Encoding letters) => letters.GetBytes([letter]) is var bytes && letters.GetString(bytes) is [var same] && same == letter ? bytes : null;

    private static StringBuilder AppendHex(StringBuilder output, byte letter) => output.Append(@"\'").Append(letter.ToString("x2", CultureInfo.InvariantCulture));

    internal static Encoding LettersIn(int codePage) => codePage == 1252 ? Ansi : CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Ansi;

    /// <summary>Whether a font's name can be written: its letters are in the font's own character set.</summary>
    internal static bool CanName(RtfFont font) => FontLetters(font.Charset).GetString(FontLetters(font.Charset).GetBytes(font.Name)) == font.Name;

    private static Encoding FontLetters(int? charset) => LettersIn(charset is { } own ? CodePageOf(own) ?? 1252 : 1252);

    // Windows' names for the character sets of the fonts that every version of it has.
    private static readonly Dictionary<int, string> Suffixes = new() { [238] = " CE", [204] = " CYR", [161] = " Greek", [162] = " TUR", [186] = " Baltic" };

    private static string SuffixOf(RtfFont font) =>
        font.Name is "Arial" or "Courier New" or "Times New Roman" && font.Charset is { } charset ? Suffixes.GetValueOrDefault(charset, "") : "";

    /// <summary>A font's own name: Arial for <c>Arial CYR</c>, as SelFontName has it (measured, #9089).</summary>
    internal static string WithoutSuffix(string name, int? charset) =>
        charset is { } own && Suffixes.TryGetValue(own, out var suffix) && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            && SuffixOf(new(name[..^suffix.Length], own, "")).Length > 0 ? name[..^suffix.Length] : name;

    private static readonly Dictionary<int, int> CodePages = new()
    {
        [0] = 1252, [77] = 10000, [128] = 932, [129] = 949, [134] = 936, [136] = 950, [161] = 1253, [162] = 1254, [163] = 1258, [177] = 1255, [178] = 1256, [186] = 1257,
        [204] = 1251, [222] = 874, [238] = 1250, [255] = 850,
    };

    /// <summary>A font character set's code page: Windows' own list. 255 is the machine's OEM page, 850 where it was measured.</summary>
    internal static int? CodePageOf(int charset) => CodePages.TryGetValue(charset, out var page) ? page : null;

    /// <summary>The character set that Windows' own fonts have. What it hasn't got is a font as others are (12 names measured, #9089).</summary>
    internal static int CharsetByName(string name) => name.ToUpperInvariant() switch
    {
        "SYMBOL" or "WINGDINGS" or "WINGDINGS 2" or "WINGDINGS 3" or "WEBDINGS" or "MARLETT" => 2,
        "SCRIPT" or "MODERN" or "ROMAN" or "TERMINAL" => 255,
        _ => 0,
    };

    internal static bool IsForeign(int charset) => charset is not (0 or 2) && CodePages.ContainsKey(charset);

    internal static bool IsForeignLetter(char letter) => letter > 127 && Bytes(letter, Ansi) is null;

    /// <summary>Whether one of Windows' fonts has the letters of a character set, of those that were asked.</summary>
    internal static bool HasCharset(string name, int charset) =>
        Suffixes.ContainsKey(charset) && name.ToUpperInvariant() is "ARIAL" or "COURIER NEW" or "TIMES NEW ROMAN" or "TAHOMA" or "VERDANA";

    internal static int? CharsetOf(int codePage) => CodePages.FirstOrDefault(pair => pair.Value == codePage) is { Value: > 0 } found ? found.Key : null;
}
