using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HexIDE.Runtime.RichText;

/// <summary>
/// Reads RTF as the rich edit control behind VB6's RichTextBox does (measured, #9089): what it doesn't know is passed over, what it can't read shows as its own source, and nothing
/// is refused. What VB6 keeps and HexIDE can't write yet is marked on the letters and lines that have it.
/// </summary>
/// <remarks>
/// But for what a small file could stop HexIDE with (#9220): more than <see cref="MostFilledIn"/> cells that the text leaves out, and fields more than <see cref="MostFields"/> deep.
/// Such a text is refused as a whole, by name, since a part of it would pass for all there is. Whatever else repeats is to take no longer than the text is: RtfThatGrowsTests has a
/// row for each kind that didn't.
/// </remarks>
internal sealed class RtfReader
{
    private enum Into { Text, Nothing, Fonts, RealFontName, Colors, Styles, Instruction, Picture, Bullet, BulletText, BulletBefore, BulletAfter }

    private readonly record struct State(RtfCharacterFormat Format, RtfParagraphFormat Paragraph, Into Into, int SignsForUnicode, bool InTable, bool Listed, bool Bare, bool RightToLeft)
    {
        /// <summary>Whether a <c>\row</c> here ends a row, or a line like any other. A <c>\row</c> without a cell takes it away until the next <c>\intbl</c>.</summary>
        public bool EndsRows { get; init; }
    }

    private sealed class Field(int depth, int firstRun)
    {
        public int Depth { get; } = depth;
        public int FirstRun { get; } = firstRun;
        public StringBuilder Instruction { get; } = new();
    }

    /// <summary>What VB6's box has in a row, however many are named (measured, #9220). The text of those beyond stays, in the row's last cell.</summary>
    internal const int MostCells = 32;

    /// <summary>Of a whole text. Each is a tab, and this many, from 12 KB, take a second or two to draw.</summary>
    internal const int MostFilledIn = 100_000;

    /// <summary>Each goes through all that's shown within it, so what's inside this many is gone through as often.</summary>
    internal const int MostFields = 100;

    private static readonly Encoding Ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    // Groups that VB6 drops with what's in them, though no \* tells it to (100 words measured, #9089).
    private static readonly HashSet<string> Dropped = new(StringComparer.Ordinal)
    {
        "info", "header", "headerl", "headerr", "headerf", "footer", "footerl", "footerr", "footerf", "footnote", "ftnsep", "ftnsepc", "ftncn", "xe", "tc", "pntxta", "pntxtb", "fname",
    };

    // Words that a \* in front of them doesn't hide, since VB6 knows them.
    private static readonly HashSet<string> Known = new(Dropped, StringComparer.Ordinal)
    {
        "rtf", "ansi", "ansicpg", "deff", "deflang", "deflangfe", "deftab", "uc", "u", "fonttbl", "fname", "colortbl", "stylesheet", "field", "fldinst", "fldrslt", "object", "objdata", "objclass", "objname", "result", "pict",
        "zwj", "zwnj", "ltrmark", "rtlmark", "rtlch", "ltrch", "rtlpar", "ltrpar", "pntext", "pn", "pntxtb", "pntxta", "par", "line", "page", "tab", "cell", "row", "trowd", "cellx", "intbl", "pard", "plain", "b", "i", "ul", "ulnone", "strike", "protect", "f", "fs", "cf",
        "lang", "super", "sub", "nosupersub", "up", "dn", "scaps", "caps", "v", "outl", "shad", "embo", "impr", "disabled", "revised", "deleted", "highlight", "expndtw", "kerning", "bullet",
        "lquote", "rquote", "ldblquote", "rdblquote", "emdash", "endash", "emspace", "enspace", "qc", "qr", "qj", "ql", "li", "ri", "fi", "sb", "sa", "sl", "slmult", "tx", "s", "bin",
    };

    private readonly string source;
    private readonly bool saved;
    private readonly RtfCharacterFormat own;
    private readonly Stack<State> groups = new();
    private readonly List<RtfRun> runs = [];
    private readonly StringBuilder text = new();
    private readonly List<byte> letters = [];
    // Bare is one whose entry has no character set.
    private readonly Dictionary<int, (RtfFont Font, bool Bare)> fonts = [];
    // Null is an entry without a colour, which is the usual black.
    private readonly List<int?> colors = [];
    private readonly SortedDictionary<int, string> styles = [];
    private readonly Stack<Field> fields = new();
    private State state;
    private RtfCharacterFormat usual;
    private bool usualIsBare;
    private RtfHeader header;
    private bool hasFonts;
    private bool codePageGiven;
    private bool fontNamesPage;
    private bool ended;
    private bool endsInRow;
    private bool badCode;
    private bool lineByCode;
    private int objectDepth;
    private int nextList = -1;
    private int nextLineEnd = -1;
    private int defaultFont;
    private int signsToSkip;
    // How many cells have been named, how many the row before had, and how many have had their tab (measured with some 8,800 texts, #9220).
    private int cells;
    private int cellsBefore;
    private int cellsSeen;
    private int filledIn;
    // The entry of a table that's being read.
    private readonly List<byte> name = [];
    private readonly List<byte> realName = [];
    private int? fontId;
    private int? charset;
    private int? charsetGiven;
    private string family = "";
    private string pitch = "";
    private int? color;
    private int styleId;
    private readonly StringBuilder pictureData = new();
    private string pictureKind = "";
    private RtfBullet bullet = new("", 0, 1, "", "");
    private readonly StringBuilder bulletText = new();
    private readonly StringBuilder bulletBefore = new();
    private readonly StringBuilder bulletAfter = new();
    // What stands round the number in bulletText, once a list has asked. Many lists can ask about one, and all get these two.
    private (string? Before, string? After)? roundNumber;
    private bool bulletSeen;

    private RtfReader(string source, RtfCharacterFormat own, bool saved)
    {
        (this.source, this.own, this.saved, usual) = (source, own, saved, own);
        state = new(own, RtfParagraphFormat.Read, Into.Text, 1, false, false, false, false);
    }

    /// <param name="own">The box's own font and black, for RTF that names no fonts and for what isn't RTF.</param>
    /// <param name="saved">From a form's file: VB6 behaves as if it had read the text twice, so typographic signs are plain ones at once.</param>
    /// <param name="selection">For a SelRTF, in which the last line's end is a text as the others are (measured, #9004).</param>
    public static RtfDocument Read(string source, RtfCharacterFormat own, bool saved, bool selection)
    {
        if (source.Length == 0) return RtfDocument.EmptyIn(own);
        var reader = new RtfReader(source, own, saved);
        var from = 0;
        while (from < source.Length && source[from] is '\r' or '\n') from++;
        // Any group will do, with or without its \rtf (measured, #1100).
        return from < source.Length && source[from] == '{' && reader.ReadGroups(from) ? reader.Document(selection) : reader.Source();
    }

    // Shown in the format it had come to. A code that isn't one is found out before the first letter has any.
    private RtfDocument Source() => new([new RtfRun(source, badCode && runs.Count == 0 && !lineByCode ? own : Unmarked(state.Format))], new RtfHeader(saved ? 1252 : null)) { IsPlainText = true };

    private static NotImplementedException TooMuch(string what) => new($"A RichTextBox text {what} is not implemented (#9220)");

    private static RtfCharacterFormat Unmarked(RtfCharacterFormat format) => format with { Unwritten = null };

    /// <summary>False where it can't be read.</summary>
    private bool ReadGroups(int index)
    {
        var starred = false;
        while (index < source.Length)
        {
            var sign = source[index++];
            var star = starred;
            starred = false;
            switch (sign)
            {
                case '\r' or '\n': starred = star; continue;
                case '{':
                    Flush();
                    signsToSkip = 0;
                    groups.Push(state);
                    continue;
                case '}':
                    Flush();
                    signsToSkip = 0;
                    if (groups.Count == 1) return true;
                    CloseGroup();
                    continue;
                case not '\\':
                    // A picture's data is in figures.
                    if (state.Into == Into.Picture && !char.IsAsciiHexDigit(sign) && !char.IsWhiteSpace(sign)) return false;
                    // A Chr$(0) is a space, and only \'00 ends the text (measured, #9004).
                    Put(sign == '\0' ? (byte)' ' : sign < 128 ? (byte)sign : Ansi.GetBytes([sign])[0]);
                    continue;
            }
            if (index >= source.Length) return false;
            sign = source[index];
            if (!char.IsAsciiLetter(sign))
            {
                index++;
                switch (sign)
                {
                    case '*': starred = true; break;
                    case '\'':
                        if (index + 2 > source.Length || !byte.TryParse(source.AsSpan(index, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var letter))
                        {
                            badCode = true;
                            return false;
                        }
                        index += 2;
                        Put(letter, coded: true);
                        break;
                    case '\\' or '{' or '}': Put((byte)sign); break;
                    case '~': Put(" "); break;
                    case '-': Put("\u00AD"); break;
                    case '_': Put("-"); break;
                    case '\t': Word("tab", null); break;
                    case '\r' or '\n':
                        if (sign == '\r' && index < source.Length && source[index] == '\n') index++;
                        Word("par", null);
                        break;
                }
                continue;
            }
            var start = index;
            while (index < source.Length && char.IsAsciiLetter(source[index])) index++;
            if (index - start > 32) return false;
            var word = source[start..index].ToLowerInvariant();
            start = index;
            if (index < source.Length && source[index] == '-') index++;
            var digits = index;
            while (index < source.Length && char.IsAsciiDigit(source[index])) index++;
            if (index - digits > 11) return false;
            int? number = index > digits ? (int)Math.Clamp(long.Parse(source.AsSpan(start, index - start), CultureInfo.InvariantCulture), int.MinValue, int.MaxValue) : null;
            if (index < source.Length && source[index] == ' ') index++;
            if (word == "bin")
            {
                if (state.Into == Into.Text) return false;
                index += Math.Clamp(number ?? 0, 0, source.Length - index);
                continue;
            }
            // These belong into an object.
            if (state.Into == Into.Text && objectDepth == 0 && word is "objdata" or "objclass" or "objname" or "result") return false;
            if (star && !Known.Contains(word)) state = state with { Into = Into.Nothing };
            // A line's dot or number, written out for readers that don't know lists. Without a list it's a text (measured, #9089).
            else if (word == "pntext" && state.Into == Into.Text && !state.Listed && !ListFollows(index)) continue;
            else Word(word, number);
        }
        return false;
    }

    // Whether a list's words stand between here and the line's end. Both places are kept, since a long text asks for every line of a list.
    private bool ListFollows(int index)
    {
        if (nextList < index) nextList = source.IndexOf(@"{\*\pn", index, StringComparison.Ordinal) is >= 0 and var list ? list : int.MaxValue;
        if (nextLineEnd < index) nextLineEnd = LineEnd(index);
        return nextList < nextLineEnd;
    }

    private int LineEnd(int from)
    {
        while ((from = source.IndexOf(@"\par", from, StringComparison.Ordinal)) >= 0)
        {
            if (from + 4 >= source.Length || !char.IsAsciiLetter(source[from + 4])) return from;
            from += 4;
        }
        return int.MaxValue;
    }

    private RtfDocument Document(bool selection)
    {
        // The document's code page is what its header says, or else the first font that tells one (measured, #9004). Without fonts it's a new box's as its form loads.
        if (saved && header.CodePage is null)
            header = header with { CodePage = !hasFonts ? 1252 : runs.Find(run => run.Format.Charset is not (null or 2)) is { } run ? RtfDocument.CodePageOf(run.Format.Charset!.Value) : null };
        if (state.Paragraph.RightToLeft || runs.Exists(run => run.Paragraph.RightToLeft)) header = header with { Bidi = true };
        var (end, endParagraph) = (state.Format, state.Paragraph);
        // A last line that isn't closed looks as the one before it, but for its own dot and tab stops (measured, #9089).
        if (!selection && runs.Count > 0 && !runs[^1].Text.EndsWith('\n'))
        {
            var before = runs.FindLast(run => run.Text.Contains('\n'))?.Paragraph ?? RtfParagraphFormat.Read;
            endParagraph = before with { Bullet = endParagraph.Bullet ?? before.Bullet, Tabs = endParagraph.Tabs.Length > 0 ? endParagraph.Tabs : before.Tabs };
            // And the character set that its letters got counts for its end.
            if (end with { Charset = runs[^1].Format.Charset } == runs[^1].Format) end = runs[^1].Format;
        }
        // Nothing at all is the box's own font (measured, #9089).
        if (!selection && runs.Count == 0) (end, endParagraph) = (In(end, own.Font), new());
        SettleLines(endParagraph);
        // The final rich-edit paragraph mark belongs to the document, not Text. A table's last row has one of its own.
        if (!selection && !endsInRow && runs.Count > 0 && runs[^1].Text.EndsWith("\r\n", StringComparison.Ordinal))
        {
            var last = runs[^1];
            endParagraph = last.Paragraph;
            runs.RemoveAt(runs.Count - 1);
            if (last.Text.Length > 2 || runs.Count == 0) runs.Add(last with { Text = last.Text[..^2] });
        }
        return new RtfDocument(runs, header, Unmarked(end), endParagraph, styles.Count > 0 ? styles : null);
    }

    // A line has one format, which is what holds at its end (measured, #9089).
    private void SettleLines(RtfParagraphFormat paragraph)
    {
        var settled = new List<RtfRun>();
        for (var index = runs.Count - 1; index >= 0; index--)
        {
            var run = runs[index];
            for (var to = run.Text.Length; to > 0;)
            {
                if (run.Text[to - 1] == '\n') paragraph = run.Paragraph;
                var from = to >= 2 ? run.Text.LastIndexOf('\n', to - 2) + 1 : 0;
                settled.Add(run with { Text = run.Text[from..to], Paragraph = paragraph });
                to = from;
            }
        }
        settled.Reverse();
        runs.Clear();
        runs.AddRange(settled);
    }

    private void Flush()
    {
        Decode();
        Add(state.Format);
    }

    private void Add(RtfCharacterFormat format)
    {
        if (text.Length == 0) return;
        var read = text.ToString();
        text.Clear();
        if (saved) read = Plain(read);
        if (state.RightToLeft)
        {
            header = header with { Bidi = true };
            // The line's end gets a font for it, and the word itself.
            if (read.Contains('\n')) format = format with { Unwritten = @"\rtlch" };
        }
        runs.Add(new RtfRun(read, format) { Paragraph = state.Paragraph });
    }

    private static string Plain(string read) =>
        read.AsSpan().IndexOfAny("‘’“”–—\u00A0") < 0 ? read
            : read.Replace('‘', '\'').Replace('’', '\'').Replace('“', '"').Replace('”', '"').Replace('–', '-').Replace('—', '-').Replace('\u00A0', ' ');

    private void Decode()
    {
        if (letters.Count == 0) return;
        // With a letter above 127 in it the word gets the character set that its font doesn't name (measured, #9089).
        var own = state.Bare && letters.Exists(letter => letter > 127);
        var format = state.Format;
        if (own)
        {
            Add(format);
            format = format with { Charset = RtfDocument.CharsetByName(format.FontName) };
        }
        text.Append(RtfDocument.LettersIn(PageOf(format)).GetString([.. letters]));
        letters.Clear();
        if (own) Add(format);
    }

    private void PutUnicode(char letter)
    {
        // The typographic signs are in every font.
        if (state.Into != Into.Text || !state.Bare || letter < 128 || signsToSkip > 0 || letter is >= '\u2010' and <= '\u2027')
        {
            Put(letter.ToString());
            return;
        }
        Flush();
        Put(letter.ToString());
        Add(letter is >= '\u0400' and <= '\u045F' && state.Format.FontName != "MS Sans Serif" ? state.Format with { Charset = 204 } : letter < 256 ? state.Format with { Charset = 0 } : state.Format with { Unwritten = @"\u" });
    }

    // A font's character set tells what its letters are, and where the RTF names no fonts its code page does (measured, #9004).
    private int PageOf(RtfCharacterFormat format) => !hasFonts && header.CodePage is { } page ? page : format.Charset is { } set ? RtfDocument.CodePageOf(set) ?? 1252 : 1252;

    /// <summary>A letter as the byte it's written with.</summary>
    private void Put(byte letter, bool coded = false)
    {
        switch (state.Into)
        {
            // A text within a list's words is a text (measured, #9089).
            case Into.Text or Into.Bullet:
                if (signsToSkip > 0) signsToSkip--;
                else if (ended) lineByCode |= letter is (byte)'\r' or (byte)'\n';
                // A zero byte ends the text.
                else if (letter == 0) ended = true;
                else if (letter is (byte)'\r' or (byte)'\n')
                {
                    lineByCode = true;
                    Put("\r\n");
                }
                else letters.Add(letter);
                break;
            case Into.Fonts:
                if (letter == ';' && !coded) CloseFont();
                else if (fontId is not null) name.Add(letter);
                break;
            case Into.RealFontName:
                if (letter != ';') realName.Add(letter);
                break;
            case Into.Colors:
                if (letter == ';')
                {
                    colors.Add(color);
                    color = null;
                }
                break;
            case Into.Styles:
                if (letter == ';') CloseStyle();
                else name.Add(letter);
                break;
            case Into.Instruction when fields.Count > 0: fields.Peek().Instruction.Append((char)letter); break;
            case Into.Picture: pictureData.Append((char)letter); break;
            case Into.BulletText:
                bulletText.Append(Ansi.GetString([letter]));
                roundNumber = null;
                break;
            case Into.BulletBefore: bulletBefore.Append(Ansi.GetString([letter])); break;
            case Into.BulletAfter: bulletAfter.Append(Ansi.GetString([letter])); break;
        }
    }

    private void Put(string signs)
    {
        if (state.Into is not (Into.Text or Into.Bullet)) return;
        if (signsToSkip > 0)
        {
            signsToSkip--;
            return;
        }
        if (ended) return;
        Decode();
        text.Append(signs);
        endsInRow = false;
    }

    private void CloseGroup()
    {
        var inner = state;
        state = groups.Pop();
        if (inner.Into == Into.Fonts)
        {
            if (fontId is not null) CloseFont();
            if (state.Into != Into.Fonts) CloseFonts();
        }
        else if (inner.Into == Into.Styles) CloseStyle();
        else if (inner.Into == Into.Colors && state.Into != Into.Colors) color = null;
        else if (inner.Into == Into.Picture && state.Into != Into.Picture) ClosePicture();
        else if (inner.Into == Into.Bullet && state.Into != Into.Bullet) CloseBullet();
        if (objectDepth > groups.Count) objectDepth = 0;
        if (fields.Count > 0 && fields.Peek().Depth > groups.Count) CloseField(fields.Pop(), inner.Format);
    }

    private void Word(string word, int? number)
    {
        if (state.Into is Into.Nothing) return;
        if (state.Into is Into.Instruction) return;
        if (state.Into == Into.Text && Dropped.Contains(word) || state.Into == Into.Text && word is "objdata" or "objclass" or "objname")
        {
            state = state with { Into = Into.Nothing };
            return;
        }
        switch (state.Into)
        {
            case Into.Fonts: FontWord(word, number); return;
            case Into.Colors:
                if (word is "red" or "green" or "blue") color = (color ?? 0) | (Math.Clamp(number ?? 0, 0, 255) << (word == "red" ? 0 : word == "green" ? 8 : 16));
                return;
            case Into.Styles:
                if (word == "s") styleId = number ?? 0;
                // A character's style isn't a line's.
                else if (word == "cs") styleId = -1;
                return;
            case Into.Picture:
                if (word is "wmetafile" or "dibitmap" or "emfblip" or "pngblip" or "jpegblip" or "macpict" or "wbitmap" or "pmmetafile") pictureKind = word;
                return;
            case Into.Bullet:
                BulletWord(word, number);
                return;
            case not Into.Text: return;
        }
        signsToSkip = 0;
        switch (word)
        {
            case "par" or "line" or "page":
                Put(state.InTable ? " " : "\r\n");
                // Behind a line that isn't in a table a row has to name its cells anew.
                if (!state.InTable) cells = 0;
                return;
            case "tab": Put(state.InTable ? " " : "\t"); return;
            // VB6 reads the typographic dashes and quotes as plain ones (measured, #9004).
            case "endash" or "emdash": Put("-"); return;
            case "lquote" or "rquote": Put("'"); return;
            case "ldblquote" or "rdblquote": Put("\""); return;
            case "bullet": Put("\u2022"); return;
            case "emspace" or "enspace": Put(" "); return;
            case "zwj": PutUnicode('\u200D'); return;
            case "zwnj": PutUnicode('\u200C'); return;
            case "ltrmark": PutUnicode('\u200E'); return;
            case "rtlmark": Put("\u200F"); return;
            case "u":
                if (saved && number is 13 or 10) Put("\r\n");
                else PutUnicode((char)(ushort)(number ?? 0));
                signsToSkip = state.SignsForUnicode;
                return;
            case "uc": state = state with { SignsForUnicode = Math.Max(number ?? 1, 0) }; return;
            case "cell":
                if (!state.InTable) return;
                // Without a \trowd of its own a row that has begun has the cells of the one before. Those that are named behind its last \cell count again.
                if (cells > 0 && cellsBefore > 0) cells = cellsBefore;
                // Beyond the cells that are named so far it writes nothing, and what's in it stays.
                if (cellsSeen >= cells) return;
                Put("\t");
                cellsSeen++;
                return;
            case "row":
                if ((filledIn += Math.Max(cells - cellsSeen, 0)) > MostFilledIn) throw TooMuch($"with more than {MostFilledIn} empty table cells");
                for (; cellsSeen < cells; cellsSeen++) Put("\t");
                Put("\r\n");
                endsInRow = cells > 0 && state.EndsRows;
                cellsSeen = 0;
                if (state.EndsRows) cellsBefore = cells;
                if (cells == 0) state = state with { EndsRows = false };
                return;
        }
        Flush();
        // Words that open a group of their own.
        var into = word switch
        {
            "fonttbl" => Into.Fonts, "colortbl" => Into.Colors, "stylesheet" => Into.Styles, "fldinst" => Into.Instruction, "pict" => Into.Picture,
            "pn" => Into.Bullet, "pntext" => Into.BulletText, _ => Into.Text,
        };
        if (into != Into.Text)
        {
            if (into == Into.Colors) colors.Clear();
            if (into == Into.Picture) (pictureKind, _) = ("", pictureData.Clear());
            if (into == Into.BulletText) (roundNumber, _) = (null, bulletText.Clear());
            if (into == Into.Bullet) (bullet, bulletSeen, _, _) = (new("", 0, 1, "", ""), false, bulletBefore.Clear(), bulletAfter.Clear());
            state = state with { Into = into };
            return;
        }
        var format = state.Format;
        switch (word)
        {
            case "ansicpg" when number > 0: (header, codePageGiven) = (header with { CodePage = number }, true); return;
            case "deff": defaultFont = number ?? 0; return;
            case "deflang" when number > 0:
                header = header with { Language = number };
                usual = usual with { Language = number.Value };
                state = state with { Format = format with { Language = number.Value } };
                return;
            case "deflangfe" when number > 0: header = header with { FarEastLanguage = number }; return;
            case "deftab" when number > 0: header = header with { TabWidth = number == 720 ? null : number }; return;
            case "object": objectDepth = groups.Count; return;
            case "field":
                if (fields.Count == MostFields) throw TooMuch($"with fields more than {MostFields} deep");
                fields.Push(new Field(groups.Count, runs.Count));
                return;
            case "trowd": (cells, cellsBefore) = (0, 0); return;
            case "cellx": cells = Math.Min(cells + 1, MostCells); return;
            case "intbl": state = state with { InTable = true, EndsRows = true, Paragraph = state.Paragraph with { Unwritten = @"\trowd" } }; return;
            case "pard": state = state with { Paragraph = RtfParagraphFormat.Read, InTable = false, EndsRows = false, Listed = false }; return;
            case "rtlch" or "ltrch": state = state with { RightToLeft = word == "rtlch" }; return;
            case "plain": state = state with { Format = usual, Bare = usualIsBare }; return;
            case "f" when hasFonts:
                var (font, bare) = FontOf(number ?? 0);
                state = state with { Format = In(format, font), Bare = bare };
                return;
            case "s":
                var style = number is { } id && id > 0 && styles.ContainsKey(id) ? id : 0;
                state = state with { Paragraph = state.Paragraph with { Style = style } };
                return;
            case "cbpat":
                state = state with { Paragraph = state.Paragraph with { Shade = number > 0 && number < colors.Count ? colors[number.Value] ?? 0 : null } };
                return;
        }
        var paragraph = state.Paragraph.WithControl(word, number);
        if (!ReferenceEquals(paragraph, state.Paragraph)) state = state with { Paragraph = paragraph };
        else state = state with { Format = Formatted(format, word, number) };
    }

    private RtfCharacterFormat Formatted(RtfCharacterFormat format, string word, int? number)
    {
        var on = number != 0;
        switch (word)
        {
            case "lang" when number > 0: return format with { Language = number.Value };
            case "b": return format with { Bold = on };
            case "i": return format with { Italic = on };
            case "strike": return format with { StrikeThrough = on };
            case "protect": return format with { Protected = on };
            case "ulnone": return format with { Underline = false, UnderlineKind = "ul" };
            case "ul" or "uld" or "uldb" or "ulw" or "uldash" or "uldashd" or "uldashdd" or "ulth" or "ulwave" or "ulhair": return format with { Underline = on, UnderlineKind = on ? word : "ul" };
            // Without a number, or with one that's 0, these two are on as well (measured, #9089).
            case "super" or "sub": return format with { Script = word };
            case "nosupersub": return format with { Script = "" };
            case "up": return format with { Offset = Offset(number ?? 6) };
            case "dn": return format with { Offset = -Offset(number ?? 6) };
            case "expndtw": return format with { Spacing = Offset(number ?? 0) };
            case "kerning": return format with { Kerning = Math.Max(Offset(number ?? 0), 0) };
            case "animtext": return format with { Animation = Math.Max(Offset(number ?? 0), 0) };
            case "highlight":
                return (number ?? 0) <= 0 ? format with { Highlight = null } : number < colors.Count ? format with { Highlight = colors[number.Value] ?? 0 } : format;
            case "cf":
                if ((number ?? 0) is var named && (named < 0 || named >= Math.Max(colors.Count, 1))) return format;
                var given = named < colors.Count ? colors[named] : null;
                return format with { Color = given ?? 0, OwnBlack = given == 0 };
            // More than the control holds is its largest size (measured, #9089).
            case "fs" when (number ?? 0) >= 0: return (number is > 3276 ? 409 : number ?? 0) is var halves ? format with { HalfPoints = halves, PointSize = halves / 2f } : format;
            // The author of a change has a colour, by a rule that wasn't asked.
            case "revauth" when number > 0: return format with { Unwritten = @"\revauth" };
            default: return RtfCharacterFormat.EffectWords.Contains(word) ? format.WithEffect(word, on) : format;
        }
        static int Offset(int given) => given is > -10_000 and < 10_000 ? given : 0;
    }

    private static RtfCharacterFormat In(RtfCharacterFormat format, RtfFont font) => format with { FontName = font.Name, Charset = font.Charset, Family = font.Family };

    // One that isn't in the table is the document's own, or else the box's (measured, #9089).
    private (RtfFont Font, bool Bare) FontOf(int id)
    {
        foreach (var wanted in new[] { id, defaultFont })
            if (fonts.TryGetValue(wanted, out var font)) return font;
        return (own.Font, false);
    }

    private void FontWord(string word, int? number)
    {
        switch (word)
        {
            case "f":
                if (fontId is not null) CloseFont();
                fontId = number ?? 0;
                break;
            case "fnil" or "froman" or "fswiss" or "fmodern" or "fscript" or "fdecor" or "ftech" or "fbidi": family = "\\" + word; break;
            case "fprq": pitch = @"\fprq" + (number ?? 0).ToString(CultureInfo.InvariantCulture); break;
            case "fcharset": charset = charsetGiven = number ?? 0; break;
            case "cpg" when number is { } page && RtfDocument.CharsetOf(page) is { } own: charset = own; break;
            case "fname": state = state with { Into = Into.RealFontName }; break;
        }
    }

    private void CloseFont()
    {
        if (fontId is { } id)
        {
            // A name's letters are in the font's own character set, and it has at most 31 (measured, #9089).
            var given = RtfDocument.LettersIn(charset is { } set ? RtfDocument.CodePageOf(set) ?? 1252 : 1252).GetString([.. realName.Count > 0 ? realName : name]);
            if (given.Length > 31) given = given[..31];
            // Word's name for the font of a document's text.
            if (given.EndsWith(" (Body)", StringComparison.Ordinal)) given = given[..^7];
            var bare = charset is null;
            // 1 is none, and is written as none, and one there isn't is 0 (measured, #9089).
            int? known = charset switch { null or 1 => null, 2 => 2, { } own => RtfDocument.CodePageOf(own) is null ? 0 : own };
            // The first font with one tells the document's code page, unless its header does.
            if (!codePageGiven && !fontNamesPage && charsetGiven is { } tells and not 2)
            {
                fontNamesPage = true;
                header = header with { CodePage = RtfDocument.CodePageOf(tells) };
            }
            fonts[id] = (new RtfFont(RtfDocument.WithoutSuffix(given, known), known, (family.Length == 0 ? @"\fnil" : family) + pitch), bare);
        }
        (fontId, charset, charsetGiven, family, pitch) = (null, null, null, "", "");
        name.Clear();
        realName.Clear();
    }

    // Behind a text, too, it makes what follows start afresh in its first font (measured, #9089).
    private void CloseFonts()
    {
        hasFonts = true;
        // With a table and without a size it's 12 points (measured, #9004).
        (var font, usualIsBare) = FontOf(defaultFont);
        usual = In(new RtfCharacterFormat(HalfPoints: 24, PointSize: 12) { Language = header.Language ?? 1033 }, font);
        state = state with { Format = usual, Bare = usualIsBare };
    }

    private void CloseStyle()
    {
        if (styleId >= 0 && name.Count > 0) styles.TryAdd(styleId, Ansi.GetString([.. name]).Trim());
        name.Clear();
        styleId = 0;
    }

    // A picture that VB6 can show is a space in the text. One as PNG or JPEG, or without its data, is nothing (measured, #9089).
    private void ClosePicture()
    {
        if (state.Into != Into.Text) return;
        var data = pictureData.ToString().Replace(" ", "");
        if (pictureKind == "wbitmap" ? data.Length > 0 : pictureKind == "wmetafile" ? data.Length >= 36 && (data.StartsWith("0100090000", StringComparison.Ordinal) || data.StartsWith("d7cdc69a", StringComparison.OrdinalIgnoreCase))
            : pictureKind == "dibitmap" && data.Length >= 80 && data.StartsWith("28000000", StringComparison.Ordinal))
            runs.Add(new RtfRun(" ", state.Format with { Unwritten = @"\pict" }) { Paragraph = state.Paragraph });
    }

    private void BulletWord(string word, int? number)
    {
        switch (word)
        {
            case "pnlvlblt": (bullet, bulletSeen) = (bullet with { Kind = "" }, true); break;
            case "pnlvlbody": (bullet, bulletSeen) = (bullet with { Kind = "pndec" }, true); break;
            case "pnlcltr" or "pnucltr" or "pnlcrm" or "pnucrm" when bulletSeen && bullet.Kind.Length > 0: bullet = bullet with { Kind = word }; break;
            case "pnindent": bullet = bullet with { Indent = number ?? 0 }; break;
            case "pnstart": bullet = bullet with { Start = number ?? 0 }; break;
            case "pntxtb": state = state with { Into = Into.BulletBefore }; break;
            case "pntxta": state = state with { Into = Into.BulletAfter }; break;
        }
    }

    private void CloseBullet()
    {
        state = state with { Listed = true };
        if (!bulletSeen) return;
        bullet = bullet with { Before = bulletBefore.ToString(), After = bulletAfter.ToString() };
        if (bullet.Kind.Length == 0) bullet = bullet with { Before = "", After = "", Start = 1 };
        // VB6 takes what's round the number from the number that's written out (measured, #9089).
        else if ((roundNumber ??= RoundNumber(bulletText.ToString())) is ({ } before, { } after))
            bullet = bullet with { Before = before, After = after };
        state = state with { Paragraph = state.Paragraph with { Bullet = bullet } };
    }

    private static (string? Before, string? After) RoundNumber(string written) =>
        Regex.Match(written, @"^([^A-Za-z0-9]*)[A-Za-z0-9]+([^A-Za-z0-9]*)$") is { Success: true } round ? (round.Groups[1].Value, round.Groups[2].Value) : default;

    // A link's address goes into the text, behind what it shows. What the field shows is all that's left of any other (measured, #9089).
    private void CloseField(Field field, RtfCharacterFormat inner)
    {
        if (state.Into != Into.Text) return;
        var instruction = field.Instruction.ToString();
        var link = Regex.Match(instruction, "^\\s*HYPERLINK(?<rest>\\s+\"(?<address>[^\"]*)\".*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!link.Success) return;
        var shown = runs.GetRange(field.FirstRun, runs.Count - field.FirstRun);
        runs.RemoveRange(field.FirstRun, shown.Count);
        var address = "<" + link.Groups["address"].Value + ">";
        if (shown.Count == 0)
        {
            runs.Add(new RtfRun(link.Groups["rest"].Value.TrimEnd(), state.Format) { Paragraph = state.Paragraph });
            return;
        }
        // Line ends within it come before it.
        var lines = string.Concat(shown.Select(run => run.Text)).Split("\r\n").Length - 1;
        if (lines > 0)
        {
            runs.Add(new RtfRun(string.Concat(Enumerable.Repeat("\r\n", lines)), state.Format) { Paragraph = state.Paragraph });
            shown = [.. shown.Select(run => run with { Text = run.Text.Replace("\r\n", "") }).Where(run => run.Text.Length > 0)];
        }
        if (string.Concat(shown.Select(run => run.Text)) == link.Groups["address"].Value) runs.Add(shown[0] with { Text = address });
        else
        {
            runs.AddRange(shown);
            runs.Add((shown.Count > 0 ? shown[^1] : new RtfRun("", inner) { Paragraph = state.Paragraph }) with { Text = " " + address });
        }
    }
}
