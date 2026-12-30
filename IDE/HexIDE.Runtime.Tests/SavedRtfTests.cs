using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.RichText;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// RTF from Word, from other programs and from an older VB6, read and given back as VB6's RichTextBox does (#9089). SP6, native and p-code alike, 2026-12-27:
/// how-a-richtextbox-reads-and-writes-rtf-word-by-word.md. Whatever HexIDE can't give back it names, so nothing but VB6's answer or a refusal comes out.
/// </summary>
public class SavedRtfTests
{
    private const string Fonts = @"{\fonttbl{\f0\fswiss\fcharset0 Arial;}";
    private const string Head = @"{\rtf1\ansi\ansicpg1252\deff0" + Fonts + @"{\f1\froman\fcharset0 Times New Roman;}}{\colortbl;\red255\green0\blue0;\red0\green0\blue255;}{\stylesheet{ Normal;}{\s1 heading 1;}}";

    // The font of the box that was asked.
    private static readonly RtfCharacterFormat Own = new("Courier New", 20, PointSize: 9.75f);

    private static string Data(string name) => Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "SavedRtf", name);

    private static string Long(string row) =>
        row.Replace("~H", Head).Replace("~A", @"{\rtf1\ansi\ansicpg1252\deff0" + Fonts + "}").Replace("~F", @"{\rtf1\fbidis\ansi\ansicpg1252\deff0" + Fonts + "}");

    // The typographic signs go back as their codes, for which VB6 has words that it reads as plain signs.
    private static string InCodes(string rtf)
    {
        foreach (var (word, code) in new[] { ("lquote", "91"), ("rquote", "92"), ("ldblquote", "93"), ("rdblquote", "94"), ("emdash", "97"), ("endash", "96") })
            rtf = Regex.Replace(rtf, @"(?<!\\)\\" + word + "(?![a-z]) ?", @"\'" + code);
        return Regex.Replace(rtf, @"(?<!\\)\\~", @"\'a0");
    }

    /// <summary>What differs from VB6's answer, or nothing. A word that can't be given back goes into <paramref name="refused"/>.</summary>
    private static string? Differs(RtfDocument document, string text, string written, ISet<string> refused)
    {
        var seen = RtfDocument.AsRead(document.Text).Replace("\r\n", "¶").Replace("\r", @"\r").Replace("\t", @"\t").Replace("\0", @"\0");
        if (seen != text) return $"the text is {seen}";
        try
        {
            var rtf = document.Write().Replace("\r\n", "¶");
            return rtf == InCodes(written) ? null : $"TextRTF is {rtf}";
        }
        catch (NotImplementedException refusal)
        {
            refused.Add(Regex.Match(refusal.Message, "^RichTextBox RTF: writing (.*) is not implemented").Groups[1].Value);
            return null;
        }
    }

    [Fact]
    public void A_word_is_kept_or_passed_over_as_VB6_does()
    {
        var wrong = new List<string>();
        var refused = new SortedSet<string>(StringComparer.Ordinal);
        var rows = File.ReadAllLines(Data("words.txt"));
        rows.Should().HaveCount(2784);
        foreach (var row in rows)
        {
            var cell = row.Split('\t');
            var (source, written) = (Long(cell[0]), Long(cell[2]));
            var document = RtfDocument.Read(source, Own);
            // Some boxes had held a line from right to left before.
            if (written.Contains(@"\fbidis", StringComparison.Ordinal) && !document.HasDirections && !Regex.IsMatch(source, @"\\rtlpar")) document = document.WithDirections();
            if (Differs(document, cell[1], written, refused) is { } differs) wrong.Add($"{cell[0]}\n  {differs}\n  not {cell[1]} {cell[2]}");
        }
        // VB6 takes the bold away from the text of a list's dot, where that's no list.
        wrong.Should().ContainSingle().Which.Should().StartWith(@"~H\pard\f0\fs20 a{\b{\pntext\f0 1.\tab}}b\par}");
        refused.Should().Equal(@"\bghoriz", @"\brdrbtw", @"\brdrcf", @"\brdrsh", @"\cfpat", @"\collapsed", @"\pict", @"\revauth", @"\rtlch", @"\sbys", @"\shading", @"\trowd", @"\u",
            "letters that go from right to left");
    }

    public static TheoryData<string> Texts() => [.. Saved().Keys];

    private sealed record SavedText(string name, string rtf, string text, string written, string savedByVB6);

    private static Dictionary<string, SavedText> Saved() =>
        JsonSerializer.Deserialize<SavedText[]>(File.ReadAllText(Data("texts.json")))!.ToDictionary(text => text.name);

    [Fact]
    public void A_text_from_a_forms_file_is_VB6s()
    {
        var wrong = new List<string>();
        var refused = new List<string>();
        var texts = Saved().Values;
        texts.Should().HaveCount(146);
        foreach (var saved in texts)
        {
            var words = new HashSet<string>();
            var text = saved.text.Replace("\r\n", "¶").Replace("\t", @"\t");
            if (Differs(RtfDocument.Read(saved.rtf, saved: true), text, saved.written.Replace("\r\n", "¶"), words) is { } differs) wrong.Add($"{saved.name}: {differs}\n  not {saved.written}");
            refused.AddRange(words.Select(word => $"{saved.name} {word}"));
            // What VB6's own save made of it reads the same.
            var again = RtfDocument.AsRead(RtfDocument.Read(saved.savedByVB6, saved: true).Text);
            if (again != saved.text) wrong.Add($"{saved.name}, saved by VB6: {again}");
        }
        string.Join("\n", wrong).Should().BeEmpty();
        refused.Should().Equal(@"table \trowd", @"table, borders and shading \trowd", @"picture, metafile \pict", @"picture, DIB \pict", @"picture, Word 97's pair \pict", @"a row without cells \trowd");
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    private static FormDefinition Load(string source, byte[]? companion) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink(), companion is null ? null : FrxDeserializer.Read(companion, source))!;

    private static string Form(string text, bool multiLine) => "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n"
        + "   Begin RichTextLib.RichTextBox r \r\n      Width = 4400\r\n      Height = 3000\r\n" + (multiLine ? "" : "      MultiLine = 0\r\n")
        + "      TextRTF = " + text + "\r\n   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";

    /// <summary>VB6 writes the text anew at every save, and drops what the box doesn't hold. HexIDE writes the record back as it was, whatever is in it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_save_keeps_the_text_byte_for_byte(bool multiLine)
    {
        foreach (var saved in Saved().Values.Concat(Odd()))
        {
            var bytes = RtfDocument.AnsiBytes(saved.rtf);
            var record = new byte[bytes.Length + 4];
            BinaryPrimitives.WriteInt32LittleEndian(record, bytes.Length);
            bytes.CopyTo(record, 4);
            var form = Load(Form("$\"Form1.frx\":0000", multiLine), record);
            form.CanSaveFaithfully.Should().BeTrue(saved.name);
            form.Components[0].SetProperty(Components.VBProperties.CaptionProperty, "Another");
            var (text, companion) = new FormSerializer().Serialize(form, "Form1.frm");
            text.Should().Contain("Another").And.Contain("$\"Form1.frx\":0000", saved.name);
            companion.Should().Equal(record, saved.name);
        }
    }

    // What VB6 itself saved, and records with every byte there is, in a picture and in the text, and with a zero at the end.
    private static IEnumerable<SavedText> Odd()
    {
        var all = RtfDocument.AnsiText([.. Enumerable.Range(0, 256).Select(value => (byte)value)]);
        foreach (var saved in Saved().Values) yield return saved with { name = saved.name + ", by VB6", rtf = saved.savedByVB6 + "\0" };
        yield return new("a picture in bytes", @"{\rtf1\ansi{\pict\wmetafile8\bin256 " + all + "}x}", "", "", "");
        yield return new("every byte in the text", @"{\rtf1\ansi " + all + "}", "", "", "");
        yield return new("a table that's refused", @"{\rtf1\trowd\cellx1\cellx2\intbl x\cell\row" + string.Concat(Enumerable.Repeat(@"\row", RtfReader.MostFilledIn / 2)) + "}", "", "", "");
        yield return new("no RTF", all, "", "", "");
        yield return new("nothing", "", "", "", "");
    }

    /// <summary>VB6 never writes the text into the form itself. Where it's there and HexIDE can't write what's in it, its record gets it as it was.</summary>
    [Fact]
    public void A_text_in_the_form_itself_is_kept_where_it_cant_be_written()
    {
        const string rtf = @"{\rtf1\ansi{\fonttbl{\f0 Arial;}}\trowd\cellx1000\pard\intbl One\cell\row\pard x\par}";
        var form = Load(Form("\"" + rtf + "\"", true), null);
        form.CanSaveFaithfully.Should().BeTrue();
        var (_, companion) = new FormSerializer().Serialize(form, "Form1.frm");
        RtfDocument.AnsiText(companion![4..]).Should().Be(rtf);
    }

    [Theory]
    [InlineData(@"{\rtf1{\fonttbl{\f0 A;}}}\", "")]
    [InlineData(@"{\rtf1{\fonttbl{\f0 A;}}\fs- x}", "x")]
    [InlineData(@"{\rtf1{\fonttbl{\f0 A;}}\fs99999999999 x}", "x")]
    [InlineData(@"{\rtf1{\fonttbl{\f99999999999 A;}}x}", "x")]
    [InlineData(@"{\rtf1{\fonttbl{\f0 A;}}{\colortbl;\red99999999999\green0\blue0;}\cf1 x}", "x")]
    [InlineData(@"{\rtf1\u99999999999 ?x}", null)]
    [InlineData(@"{\rtf1{\pict\wmetafile8\bin99999999 x}}", @"{\rtf1{\pict\wmetafile8\bin99999999 x}}")]
    [InlineData(@"{\rtf1\li99999999\fi-99999999\tx99999999 x}", "x")]
    [InlineData(@"{\rtf1{\field{\*\fldinst HYPERLINK}}x}", "x")]
    [InlineData(@"{\rtf1}}}}", "")]
    [InlineData(@"{\rtf1{\fonttbl{\f0", @"{\rtf1{\fonttbl{\f0")]
    [InlineData(@"{\rtf1{\*\pn\pnlvlbody\pndec\pnstart2147483647}a\par b\par}", "a\r\nb")]
    public void A_damaged_text_opens(string source, string? text)
    {
        var document = RtfDocument.Read(source, saved: true);
        if (text is not null) document.Text.Should().Be(text);
        _ = document.Write();
    }

    [Fact]
    public void A_text_with_groups_thousands_deep_opens()
    {
        const int deep = 200_000;
        RtfDocument.Read(@"{\rtf1 " + new string('{', deep) + "x" + new string('}', deep) + "}", saved: true).Text.Should().Be("x");
    }

    /// <summary>A megabyte of lines took 22 seconds, one of tab stops a minute. Each takes a fraction of a second, and ten are enough for the slowest machine.
    /// One that's busy can stall for longer, as it did for 14.7 seconds, so there are three tries. A reader that has got slow takes too long in each. There's nothing to
    /// count instead: with each line put in at the front, it took a hundred times as long and used the same memory.</summary>
    [Theory]
    [InlineData(@"a\par ")]
    [InlineData(@"{\b a}")]
    [InlineData(@"\tx100")]
    [InlineData(@"\brdrt\brdrs\brdrw10")]
    [InlineData(@"{\pntext x}\par ")]
    [InlineData(@"{\pntext 1}{\*\pn\pnlvlbody\pndec}a\par ")]
    public void A_long_text_opens_at_once(string piece)
    {
        var source = @"{\rtf1\ansi{\fonttbl{\f0 Arial;}}\f0 " + string.Concat(Enumerable.Repeat(piece, 1_500_000 / piece.Length)) + "}";
        var limit = TimeSpan.FromSeconds(10);
        var took = limit;
        RtfDocument? document = null;
        for (var tries = 0; tries < 3 && took >= limit; tries++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            document = RtfDocument.Read(source, saved: true);
            took = clock.Elapsed;
        }
        took.Should().BeLessThan(limit, "one of three tries has to be quick");
        document!.Text.Should().NotStartWith("{");
    }

    /// <summary>Texts with a piece cut out, put in twice or mixed with another's. Each opens, and what's written of it reads as a whole again.</summary>
    [Fact]
    public void Any_damaged_text_opens()
    {
        var seeds = File.ReadAllLines(Data("words.txt")).Select(row => Long(row.Split('\t')[0])).ToArray();
        var random = new Random(9089);
        for (var i = 0; i < 10_000; i++)
        {
            var source = seeds[random.Next(seeds.Length)];
            var other = seeds[random.Next(seeds.Length)];
            var (at, from) = (random.Next(6, source.Length), random.Next(other.Length));
            source = random.Next(3) switch
            {
                0 => source.Remove(at, Math.Min(random.Next(1, 12), source.Length - at)),
                1 => source.Insert(at, other.Substring(from, Math.Min(random.Next(1, 60), other.Length - from))),
                _ => source.Insert(at, @"{}\".Substring(random.Next(3), 1)),
            };
            var document = RtfDocument.Read(source, saved: i % 2 == 0);
            string written;
            try { written = document.Write(); }
            catch (NotImplementedException) { continue; }
            Letters(RtfDocument.Read(written).Text).Should().Be(Letters(document.Text), source);
        }
    }

    // Line ends and typographic signs aren't what they were after a second reading, in VB6 neither, and a zero ends the text then.
    private static string Letters(string text) => new([.. text.TakeWhile(letter => letter != '\0').Where(char.IsAsciiLetterOrDigit)]);
}
