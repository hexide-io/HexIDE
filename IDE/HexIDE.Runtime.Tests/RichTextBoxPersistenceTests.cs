using System.IO;
using System.Text;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

public class RichTextBoxPersistenceTests
{
    private const string FileNameLine = "      FileName        =   \"a.rtf\"";

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new Exception(error);
    }

    private static FormDefinition Load(string source, byte[]? companion = null) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink(),
            companion is null ? null : FrxDeserializer.Read(companion, source))!;

    private static string Source(string properties) => "VERSION 5.00\r\nBegin VB.Form Form1 \r\n"
        + "   Begin RichTextLib.RichTextBox r \r\n      Width = 4400\r\n      Height = 3000\r\n"
        + properties.ReplaceLineEndings("\r\n") + "\r\n   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";

    [Fact]
    public void Explicit_default_own_values_are_omitted_but_ReadOnly_is_preserved_in_its_own_run()
    {
        var form = Load(Source("      MultiLine = -1\n      BorderStyle = 1\n      OLEDropMode = 2\n      ReadOnly = -1  'True\n      HideSelection = -1\n      BackColor = &H80000005&\n      BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}\n         Name = \"MS Sans Serif\"\n         Size = 8.25\n         Charset = 0\n         Weight = 400\n         Underline = 0\n         Italic = 0\n         Strikethrough = 0\n      EndProperty"));
        var (text, _) = new FormSerializer().Serialize(form, "Form1.frm");
        text.Should().NotContain("MultiLine").And.NotContain("BorderStyle").And.NotContain("OLEDropMode").And.NotContain("HideSelection").And.NotContain("BackColor").And.NotContain("BeginProperty Font");
        text.Should().Contain("      ReadOnly        =   -1  'True\r\n      TextRTF").And.NotContain("Enabled");
    }

    // VB6 SP6 IDE saves measured in #6570 (oracle PR #6576).
    [Theory]
    [InlineData("1234.56", "1234.56")]
    [InlineData("10000.5", "10000.5")]
    [InlineData("12345.5", "12345.5")]
    [InlineData("50000.5", "50000.5")]
    [InlineData("90000.5", "90000.5")]
    [InlineData("95000.5", "95000.5")]
    [InlineData("99990.5", "99990.5")]
    [InlineData("99995.5", "99995.5")]
    [InlineData("99998.5", "99998.5")]
    [InlineData("99999", "99999")]
    [InlineData("99999.01", "9.9999e4")]
    [InlineData("99999.1", "9.99991e4")]
    [InlineData("99999.2", "9.99992e4")]
    [InlineData("99999.4", "9.99994e4")]
    [InlineData("99999.5", "9.99995e4")]
    [InlineData("99999.9", "9.99999e4")]
    [InlineData("100000", "1.00000e5")]
    [InlineData("123456", "1.23456e5")]
    [InlineData("123456.7", "1.23457e5")]
    [InlineData("150000", "1.50000e5")]
    [InlineData("200000", "2.00000e5")]
    [InlineData("2.00000e5", "2.00000e5")]
    [InlineData("300000", "3.00000e5")]
    [InlineData("999999", "9.99999e5")]
    [InlineData("999999.7", "1e6")]
    [InlineData("1000000", "1e6")]
    [InlineData("1234567", "1.23457e6")]
    [InlineData("1500000", "1.5e6")]
    [InlineData("10000000", "1e7")]
    [InlineData("1e7", "1e7")]
    [InlineData("20000000", "2e7")]
    public void Saved_RightMargin_uses_VB6s_number_text(string input, string expected)
    {
        var (text, _) = new FormSerializer().Serialize(Load(Source($"      RightMargin = {input}")), "Form1.frm");

        text.Should().Contain($"      RightMargin     =   {expected}\r\n");
    }

    [Theory]
    [InlineData("      HideSelection   =   -1   529992")]
    [InlineData("      ScrollBars      =0  3")]
    [InlineData("      BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851} = 3\n         Name            =   \"Arial\"\n      EndProperty")]
    public void An_own_value_that_isnt_wholly_a_number_is_written_as_it_was_read_and_saves_the_same_twice(string properties)
    {
        // The writer took such a value for a default only when the whole of it was one, then rendered the number it starts
        // with: `-1   529992` became the default `-1 'True` and the next save dropped it, and the Font block `Font = 3` (#4096).
        var (first, companion) = new FormSerializer().Serialize(Load(Source(properties)), "Form1.frm");
        var (second, _) = new FormSerializer().Serialize(Load(first, companion), "Form1.frm");

        first.Should().Contain(properties.ReplaceLineEndings("\r\n") + "\r\n");
        second.Should().Be(first);
    }

    [Fact]
    public void Recorded_save_round_trips_both_files_byte_for_byte()
    {
        var (source, bytes) = RecordedSave();
        var form = Load(source, bytes);
        form.CanSaveFaithfully.Should().BeTrue();
        var (text, companion) = new FormSerializer().Serialize(form, "Form1.frm");
        text.Should().Be(source);
        companion.Should().Equal(bytes);
    }

    private static (string Source, byte[] Companion) RecordedSave()
    {
        var root = RepoTree.Root();
        var directory = Path.Join(root, "corpus", "inbox-controls");
        var path = Path.Join(directory, "saved", "richtextbox", "Form1.frm");
        return (File.ReadAllText(path).ReplaceLineEndings("\r\n"), File.ReadAllBytes(Path.ChangeExtension(path, ".frx")));
    }

    // VB6 SP6 IDE saves with a.rtf beside the form, measured 2026-12-12 in #6860.
    [Fact]
    public void FileName_saves_between_MousePointer_and_TextRTF()
    {
        const string mousePointer = "      MousePointer    =   2";
        var source = Source($"      _Version        =   393217\n      Enabled         =   -1  'True\n{mousePointer}\n{FileNameLine}");

        var (text, _) = new FormSerializer().Serialize(Load(source), "Form1.frm");

        text.Should().Contain($"{mousePointer}\r\n{FileNameLine}\r\n      TextRTF         =   $\"Form1.frx\":0000\r\n");
    }

    [Theory]
    [InlineData("      BackColor       =   12648447")]
    [InlineData("      TextRTF         =   $\"Form1.frx\":0101")]
    public void FileName_saves_between_OLEDropMode_and_TextRTF_regardless_of_input_order(string nextProperty)
    {
        const string textRtf = "      TextRTF         =   $\"Form1.frx\":0101";
        var (source, bytes) = RecordedSave();
        var input = source.Replace(nextProperty, FileNameLine + "\r\n" + nextProperty, StringComparison.Ordinal);

        var (text, companion) = new FormSerializer().Serialize(Load(input, bytes), "Form1.frm");

        text.Should().Be(source.Replace(textRtf, FileNameLine + "\r\n" + textRtf, StringComparison.Ordinal));
        companion.Should().Equal(bytes);
    }

    // VB6 SP6 re-save cases m1, m2 and m3 in oracle PR #6577, recorded in #6571.
    [Theory]
    [InlineData("MousePointer TextRTF MouseIcon", true)]
    [InlineData("MouseIcon MousePointer TextRTF", false)]
    [InlineData("MouseIcon MousePointer Font TextRTF", false)]
    public void MouseIcon_saves_after_TextRTF_and_before_Font(string inputOrder, bool textRecordFirst)
    {
        const string mousePointer = "      MousePointer    =   99";
        const string font = "      BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851}\n"
            + "         Name            =   \"Arial\"\n      EndProperty";
        static string TextRtf(int offset) => $"      TextRTF         =   $\"Form1.frx\":{offset:X4}";
        static string MouseIcon(int offset) => $"      MouseIcon       =   \"Form1.frx\":{offset:X4}";

        var rtf = Encoding.ASCII.GetBytes("{\\rtf1\\ansi{\\fonttbl{\\f0 Arial;}}\\f0\\fs20 Text\\par}");
        byte[] rtfRecord = [.. BitConverter.GetBytes(rtf.Length), .. rtf];
        var iconRecord = MouseIconRecord();
        var properties = new Dictionary<string, string>
        {
            ["MousePointer"] = mousePointer,
            ["TextRTF"] = TextRtf(textRecordFirst ? 0 : iconRecord.Length),
            ["MouseIcon"] = MouseIcon(textRecordFirst ? rtfRecord.Length : 0),
            ["Font"] = font
        };
        var names = inputOrder.Split(' ');
        var source = Source(string.Join("\n", names.Select(name => properties[name])));
        byte[] inputCompanion = textRecordFirst ? [.. rtfRecord, .. iconRecord] : [.. iconRecord, .. rtfRecord];

        var (text, companion) = new FormSerializer().Serialize(Load(source, inputCompanion), "Form1.frm");

        var afterIcon = names.Contains("Font") ? font : "   End";
        text.ReplaceLineEndings("\n").Should().Contain($"{mousePointer}\n{TextRtf(0)}\n{MouseIcon(rtfRecord.Length)}\n{afterIcon}\n");
        companion.Should().Equal([.. rtfRecord, .. iconRecord]);
    }

    internal static byte[] MouseIconRecord()
    {
        var icon = Convert.FromHexString(
            "000001000100"                         // ICO header: one image
            + "02021000010004007800000016000000"    // Entry: 2 by 2, 16 colours, 4 bits per pixel
            + "28000000020000000400000001000400"    // Bitmap header: height includes the mask
            + "000000000800000000000000000000001000000000000000"
            + "00000000FFFFFF00" + new string('0', 14 * 8) // Palette: black and white, then unused entries
            + "01000000100000000000000000000000"); // Pixel rows, then the opaque mask
        return [.. BitConverter.GetBytes(24 + icon.Length), .. new Guid("0BE35204-8F91-11CE-9DE3-00AA004BB851").ToByteArray(),
            .. "lt\0\0"u8, .. BitConverter.GetBytes(icon.Length), .. icon];
    }

    // RTF spells a font's name in the font's own character set. A Japanese font's name with Charset 0 can't be, and that's no reason to hold a form that has no text for it.
    [Theory]
    [InlineData("\uFF2D\uFF33 \uFF30\u30B4\u30B7\u30C3\u30AF", 0, "MS Sans Serif")]
    [InlineData("Verdana", 0, "Verdana")]
    public void A_box_without_a_text_saves_in_any_font(string font, int charset, string written)
    {
        var form = Load(Source($"      BeginProperty Font {{0BE35203-8F91-11CE-9DE3-00AA004BB851}}\n         Name = \"{font}\"\n         Size = 9\n         Charset = {charset}\n         Weight = 400\n         Underline = 0\n         Italic = 0\n         Strikethrough = 0\n      EndProperty"));
        form.CanSaveFaithfully.Should().BeTrue();
        var (text, companion) = new FormSerializer().Serialize(form, "Form1.frm");
        text.Should().Contain($"\"{font}\"");
        Encoding.Latin1.GetString(companion!).Should().Contain($" {written};");
    }

    [Fact]
    public void Minimal_block_writes_empty_RTF_and_keeps_Enabled_absent()
    {
        var (text, companion) = new FormSerializer().Serialize(Load(Source("")), "Form1.frm");
        // VB6 SP6 writes Enabled here (in-box-controls-the-richtextbox.md). HexIDE keeps the file's choice (#6384).
        text.Should().Contain("      TextRTF         =   $\"Form1.frx\":0000\r\n").And.NotContain("Enabled");
        text.Should().NotContain("FileName");
        var expected = System.Text.Encoding.ASCII.GetBytes("{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 MS Sans Serif;}}\r\n\\viewkind4\\uc1\\pard\\f0\\fs17 \r\n\\par }\r\n");
        companion.Should().Equal([.. BitConverter.GetBytes(expected.Length), .. expected]);
    }

    [Fact]
    public void A_box_loaded_without_Enabled_saves_the_same_text_twice_without_it()
    {
        var (first, companion) = new FormSerializer().Serialize(Load(Source("")), "Form1.frm");
        var (second, _) = new FormSerializer().Serialize(Load(first, companion), "Form1.frm");

        first.Should().NotContain("Enabled");
        second.Should().Be(first);
    }

    [Theory]
    [InlineData("-1  'True")]
    [InlineData("0   'False")]
    public void A_box_loaded_with_Enabled_keeps_its_line(string value)
    {
        // These are the explicit True and False rows recorded in #6384.
        var line = "      Enabled         =   " + value;
        var (text, _) = new FormSerializer().Serialize(Load(Source(line)), "Form1.frm");

        text.Should().Contain(line + "\r\n");
    }

    [Fact]
    public void Inline_RTF_moves_to_a_length_prefixed_companion_as_it_was()
    {
        const string rtf = @"{\rtf1\ansi{\fonttbl{\f0 Arial;}}{\info{\title T}}\f0\fs20 Hello \unknown1 \b bold\b0\par second line}";
        var form = Load(Source("      MultiLine = 0\n      TextRTF = \"" + rtf + "\""));
        form.CanSaveFaithfully.Should().BeTrue();
        var (text, companion) = new FormSerializer().Serialize(form, "Other.frm");
        text.Should().Contain("TextRTF         =   $\"Other.frx\":0000");
        companion.Should().Equal([.. BitConverter.GetBytes(rtf.Length), .. System.Text.Encoding.ASCII.GetBytes(rtf)]);
    }

    [Fact]
    public void Inline_RTF_with_letters_that_a_record_cant_hold_holds_the_designer_read_only()
    {
        var form = Load(Source("      TextRTF = \"{\\rtf1\\ansi \u3042}\""));
        form.CanSaveFaithfully.Should().BeFalse();
        form.UnfaithfulSaveCauses.Should().HaveFlag(UnfaithfulSaveCause.UnreproducibleBinaryContent);
    }

    [Fact]
    public void A_box_for_one_line_keeps_the_lines_that_it_doesnt_show()
    {
        var rtf = System.Text.Encoding.ASCII.GetBytes(@"{\rtf1\ansi\deff0{\fonttbl{\f0\fnil\fcharset0 Arial;}}\f0\fs20 one\par two\par}");
        byte[] record = [.. BitConverter.GetBytes(rtf.Length), .. rtf];
        var form = Load(Source("      MultiLine = 0\n      TextRTF = $\"Form1.frx\":0000"), record);
        RichTextBoxPersistence.ReadDocument(form.Components.Single(component => component.BaseClass is RichTextBoxComponentClass)).Text.Should().Be("one");
        form.CanSaveFaithfully.Should().BeTrue();
        new FormSerializer().Serialize(form, "Form1.frm").Item2.Should().Equal(record);
    }

    [Fact]
    public void Handwritten_Locked_is_ignored_and_extents_are_recomputed()
    {
        var (text, _) = new FormSerializer().Serialize(Load(Source("      Locked = -1\n      _ExtentX = 7761\n      _ExtentY = 5292")), "Form1.frm");
        text.Should().NotContain("Locked").And.NotContain("ReadOnly");
        text.Should().Contain("      _ExtentX        =   7752\r\n      _ExtentY        =   5292\r\n      _Version        =   393217\r\n");
    }
}
