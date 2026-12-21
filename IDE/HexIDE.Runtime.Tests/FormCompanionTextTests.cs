using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AwesomeAssertions.Execution;
using HexIDE.IDE;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 designer saves from oracle PRs #6686, #6699 and #6747 (#6687).
public class FormCompanionTextTests
{
    private const string Citation = "\"Form1.frx\":0000";
    private const string LineBreakRecord = "0600000061620D0A6364";
    private const string Client = "   ClientHeight = 3300\r\n   ClientWidth = 4000\r\n";
    private const string Outer = "   Left = 1200\r\n   Top = 1200\r\n   Width = 8000\r\n   Height = 5000\r\n";

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }

    private static string Form(string root, string controls = "") =>
        "VERSION 5.00\r\nBegin VB.Form Form1 \r\n" + root + controls + "End\r\nAttribute VB_Name = \"Form1\"\r\n";

    private static string ControlBlock(string type, string properties, string name = "Ctl1") =>
        $"   Begin VB.{type} {name} \r\n" + properties + "   End\r\n";

    private static string Source(string type, string line, string otherProperties = "") => type == "Form"
        ? Form(Client + "   " + line + "\r\n")
        : Form(Client, ControlBlock(type, "      " + line + "\r\n" + otherProperties));

    private static FormDefinition Load(string source, Sink sink, byte[]? companion = null) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink,
            companion is null ? null : FrxDeserializer.Read(companion, source))!;

    private static ComponentInstance Component(FormDefinition form, string type) => type == "Form"
        ? form.Components[0]
        : form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Ctl1");

    private static byte[] DollarRecord(string text)
    {
        var record = new byte[4 + text.Length];
        BinaryPrimitives.WriteInt32LittleEndian(record, text.Length);
        Encoding.ASCII.GetBytes(text, record.AsSpan(4));
        return record;
    }

    private static string PropertyLine(string type, string property, string value) =>
        (type == "Form" ? "   " : "      ") + property.PadRight(16) + "=   " + value;

    private static void CheckSave(FormDefinition form, string line, byte[]? record)
    {
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (text, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        text.Should().NotContain("\0");
        text.ReplaceLineEndings("\n").Split('\n').Should().Contain(line);
        if (record is null)
            binary.Should().BeNull();
        else
            binary.Should().Equal(record);
    }

    [Theory]
    [InlineData("CommandButton", "Caption", "ab\r\ncd", LineBreakRecord)]
    [InlineData("CommandButton", "Caption", "ab\rcd", "0500000061620D6364")]
    [InlineData("Frame", "Caption", "ab\r\ncd", LineBreakRecord)]
    [InlineData("ComboBox", "Text", "ab\r\ncd", LineBreakRecord)]
    [InlineData("ComboBox", "Text", "ab\ncd", "0500000061620A6364")]
    [InlineData("CommandButton", "ToolTipText", "ab\r\ncd", LineBreakRecord)]
    [InlineData("CommandButton", "ToolTipText", "ab\rcd", "0500000061620D6364")]
    [InlineData("Label", "Tag", "ab\r\ncd", LineBreakRecord)]
    [InlineData("Label", "Tag", "ab\ncd", "0500000061620A6364")]
    [InlineData("CommandButton", "Caption", "abcd", "0400000061626364")]
    [InlineData("CommandButton", "ToolTipText", "abcd", "0400000061626364")]
    [InlineData("ComboBox", "Text", "abcd", "0400000061626364")]
    [InlineData("Label", "Tag", "abcd", "0400000061626364")]
    // HexIDE applies the same rule to these other owners. VB6 did not measure these combinations.
    [InlineData("TextBox", "ToolTipText", "ab\r\ncd", LineBreakRecord)]
    [InlineData("CommandButton", "Tag", "ab\r\ncd", LineBreakRecord)]
    public void Cited_text_loads_and_saves_for_the_property(string type, string property, string value, string hex)
    {
        var line = PropertyLine(type, property, "$" + Citation);
        var record = Convert.FromHexString(hex);
        var sink = new Sink();
        var form = Load(Source(type, line.TrimStart(), type == "ComboBox" ? "      Style = 0\r\n" : ""), sink, record);
        var component = Component(form, type);

        using var scope = new AssertionScope();
        component.GetBoxedPropertyOrDefault(component.BaseClass.PropertiesByName[property]).Should().Be(value);
        sink.Errors.Should().BeEmpty();
        if (value == "abcd")
            CheckSave(form, PropertyLine(type, property, "\"abcd\""), null);
        else
            CheckSave(form, line, record);
    }

    [Theory]
    [InlineData("Form", "Caption", 131)]
    [InlineData("CommandButton", "Caption", 131)]
    [InlineData("Frame", "Caption", 131)]
    [InlineData("CheckBox", "Caption", 131)]
    [InlineData("OptionButton", "Caption", 131)]
    [InlineData("CommandButton", "ToolTipText", 131)]
    [InlineData("ComboBox", "Text", 131)]
    [InlineData("Label", "Tag", 131)]
    [InlineData("CommandButton", "Caption", 130)]
    [InlineData("CommandButton", "ToolTipText", 130)]
    [InlineData("ComboBox", "Text", 130)]
    [InlineData("Label", "Tag", 130)]
    public void Quoted_text_uses_the_measured_length_threshold(string type, string property, int length)
    {
        var value = new string('A', length);
        var quoted = "\"" + value + "\"";
        var form = Load(Source(type, property + " = " + quoted, type == "ComboBox" ? "      Style = 0\r\n" : ""), new Sink());
        var component = Component(form, type);

        component.GetBoxedPropertyOrDefault(component.BaseClass.PropertiesByName[property]).Should().Be(value);
        if (length == 130)
            CheckSave(form, PropertyLine(type, property, quoted), null);
        else
            CheckSave(form, PropertyLine(type, property, "$" + Citation),
                [.. Convert.FromHexString("83000000"), .. Encoding.ASCII.GetBytes(value)]);
    }

    // VB6 SP6 at 1252 and 932, #6771 and oracle PR #6794. The field lengths and payloads are byte fixtures.
    [Theory]
    [InlineData(1252, false, 129, "é", null)]
    [InlineData(1252, false, 130, "é", "83000000")]
    [InlineData(932, false, 65, "", null)]
    [InlineData(932, false, 65, "A", "83000000")]
    [InlineData(932, false, 130, "", "04010000")]
    [InlineData(932, true, 65, "A", "83")]
    [InlineData(932, true, 130, "", "FF0401")]
    public async Task TextBox_records_use_the_measured_ANSI_bytes(int codePage, bool multiLine, int count,
        string tail, string? prefix)
    {
        var value = new string(codePage == 1252 ? 'A' : 'あ', count) + tail;
        var marker = multiLine ? "" : "$";
        var multilineLine = multiLine ? "      MultiLine       =   -1  'True\r\n" : "";
        var form = Load(Source("TextBox", "Text = \"\"", multilineLine), new Sink());
        form.TextEncoding = new Vb6TextEncoding(codePage);
        Component(form, "TextBox").SetProperty(VBProperties.TextProperty, value);

        if (prefix is null)
        {
            CheckSave(form, PropertyLine("TextBox", "Text", $"\"{value}\""), null);
            return;
        }

        byte[] record = codePage == 1252
            ? [.. Convert.FromHexString(prefix), .. Enumerable.Repeat((byte)'A', count), 0xE9]
            : [.. Convert.FromHexString(prefix), .. JapaneseBytes(count), .. Encoding.ASCII.GetBytes(tail)];
        var citedLine = PropertyLine("TextBox", "Text", marker + Citation);
        var loaded = await LoadFromDisk(Source("TextBox", citedLine.TrimStart(), multilineLine), record, form.TextEncoding);

        using var scope = new AssertionScope();
        CheckSave(form, citedLine, record);
        Component(loaded, "TextBox").GetPropertyOrDefault(VBProperties.TextProperty).Should().Be(value);
    }

    // VB6 SP6 at 1252 and 932, #6771's 2026-12-14 oracle section: text outside ASCII with a line break goes to a record
    // whatever its length, holding the code page's bytes, the break included, and a run reads it back whole.
    [Theory]
    [InlineData(1252, "TextBox", "Text", false, "é\r\nx", "04000000E90D0A78")]
    [InlineData(1252, "TextBox", "Text", true, "é\r\nx", "04E90D0A78")]
    [InlineData(1252, "TextBox", "Text", false, "é\nx", "03000000E90A78")]
    [InlineData(1252, "TextBox", "Text", true, "é\nx", "03E90A78")]
    [InlineData(1252, "Label", "Caption", false, "é\r\nx", "04000000E90D0A78")]
    [InlineData(1252, "Menu", "Caption", false, "é\r\nx", "04000000E90D0A78")]
    [InlineData(932, "TextBox", "Text", false, "あ\r\nx", "0500000082A00D0A78")]
    [InlineData(932, "TextBox", "Text", true, "あ\r\nx", "0582A00D0A78")]
    [InlineData(932, "Label", "Caption", false, "あ\r\nx", "0500000082A00D0A78")]
    public async Task Text_outside_ASCII_with_a_line_break_goes_to_a_record_of_the_code_pages_bytes(int codePage,
        string type, string property, bool multiLine, string value, string record)
    {
        var multilineLine = multiLine ? "      MultiLine       =   -1  'True\r\n" : "";
        var form = Load(Source(type, $"{property} = \"\"", multilineLine), new Sink());
        form.TextEncoding = new Vb6TextEncoding(codePage);
        Component(form, type).SetUntypedProperty(Component(form, type).BaseClass.PropertiesByName[property], value);
        var citedLine = PropertyLine(type, property, (multiLine ? "" : "$") + Citation);
        var bytes = Convert.FromHexString(record);
        var loaded = await LoadFromDisk(Source(type, citedLine.TrimStart(), multilineLine), bytes, form.TextEncoding);

        using var scope = new AssertionScope();
        CheckSave(form, citedLine, bytes);
        Component(loaded, type).GetBoxedPropertyOrDefault(Component(loaded, type).BaseClass.PropertiesByName[property])
            .Should().Be(value);
    }

    // 130 あ, CR, LF and x: 263 bytes, past a one-byte length, measured at 932 in the same section.
    [Theory]
    [InlineData(false, "07010000")]
    [InlineData(true, "FF0701")]
    public async Task A_long_932_value_with_a_line_break_counts_its_bytes(bool multiLine, string prefix)
    {
        var value = new string('あ', 130) + "\r\nx";
        var multilineLine = multiLine ? "      MultiLine       =   -1  'True\r\n" : "";
        var form = Load(Source("TextBox", "Text = \"\"", multilineLine), new Sink());
        form.TextEncoding = new Vb6TextEncoding(932);
        Component(form, "TextBox").SetProperty(VBProperties.TextProperty, value);
        byte[] record = [.. Convert.FromHexString(prefix), .. JapaneseBytes(130), 0x0D, 0x0A, (byte)'x'];
        var citedLine = PropertyLine("TextBox", "Text", (multiLine ? "" : "$") + Citation);
        var loaded = await LoadFromDisk(Source("TextBox", citedLine.TrimStart(), multilineLine), record, form.TextEncoding);

        using var scope = new AssertionScope();
        CheckSave(form, citedLine, record);
        Component(loaded, "TextBox").GetPropertyOrDefault(VBProperties.TextProperty).Should().Be(value);
    }

    private static byte[] JapaneseBytes(int count) => Convert.FromHexString(string.Concat(Enumerable.Repeat("82A0", count)));

    private static async Task<FormDefinition> LoadFromDisk(string source, byte[] record, Vb6TextEncoding hostEncoding,
        Sink? sink = null, Vb6TextEncoding? sourceEncoding = null)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-companion-text-");
        try
        {
            var path = Path.Join(directory.FullName, "P.vbp");
            File.WriteAllText(path, "Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n");
            File.WriteAllBytes(Path.Join(directory.FullName, "Form1.frm"), Vb6TextFile.Encode(source, sourceEncoding ?? hostEncoding));
            File.WriteAllBytes(Path.Join(directory.FullName, "Form1.frx"), record);
            var result = await new ProjectLoader { HostAnsi = hostEncoding }.LoadAsync(path, sink ?? new Sink());
            return result.Project.Forms.Single();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_932_form_round_trips_caption_tooltip_and_multiline_text()
    {
        var encoding = new Vb6TextEncoding(932);
        var source = Form("   Caption         =   \"あ\"\r\n"
            + "   ClientHeight    =   3300\r\n   ClientWidth     =   4000\r\n"
            + "   ScaleHeight     =   3300\r\n   ScaleWidth      =   4000\r\n",
            ControlBlock("CommandButton", "      Height          =   480\r\n      TabIndex        =   0\r\n"
                + "      ToolTipText     =   $\"Form1.frx\":0000\r\n      Width           =   1215\r\n", "Command1")
            + ControlBlock("TextBox", "      Height          =   375\r\n      MultiLine       =   -1  'True\r\n"
                + "      TabIndex        =   1\r\n      Text            =   \"Form1.frx\":0087\r\n"
                + "      Width           =   1215\r\n", "Text1")
            + ControlBlock("Label", "      Caption         =   $\"Form1.frx\":018E\r\n"
                + "      Height          =   375\r\n      TabIndex        =   2\r\n      Width           =   1215\r\n", "Label1"));
        byte[] singleLine = [0x83, 0, 0, 0, .. JapaneseBytes(65), (byte)'A'];
        byte[] companion = [.. singleLine, 0xFF, 0x04, 0x01, .. JapaneseBytes(130), .. singleLine];
        var sink = new Sink();
        var form = await LoadFromDisk(source, companion, encoding, sink);
        ComponentInstance Named(string name) => form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == name);

        using var scope = new AssertionScope();
        form.TextEncoding.Should().Be(encoding);
        sink.Errors.Should().BeEmpty();
        Named("Label1").GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(new string('あ', 65) + "A");
        Named("Command1").GetPropertyOrDefault(VBProperties.ToolTipTextProperty).Should().Be(new string('あ', 65) + "A");
        Named("Text1").GetPropertyOrDefault(VBProperties.TextProperty).Should().Be(new string('あ', 130));
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (text, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        Vb6TextFile.Encode(text, form.TextEncoding).Should().Equal(Vb6TextFile.Encode(source, encoding));
        binary.Should().Equal(companion);
    }

    // VB6 SP6 menu captions in #6771 and oracle PR #6794.
    [Theory]
    [InlineData(130, false)]
    [InlineData(131, true)]
    public void Menu_caption_uses_the_measured_threshold(int length, bool cited)
    {
        var value = new string('A', length);
        var form = Load(Source("Menu", $"Caption = \"{value}\""), new Sink());

        CheckSave(form, PropertyLine("Menu", "Caption", cited ? "$" + Citation : $"\"{value}\""),
            cited ? [0x83, 0, 0, 0, .. Encoding.ASCII.GetBytes(value)] : null);
    }

    [Fact]
    public void A_cited_menu_caption_round_trips_its_line_break()
    {
        var line = PropertyLine("Menu", "Caption", "$" + Citation);
        var record = Convert.FromHexString(LineBreakRecord);
        var sink = new Sink();
        var form = Load(Source("Menu", line.TrimStart()), sink, record);

        using var scope = new AssertionScope();
        Component(form, "Menu").GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be("ab\r\ncd");
        sink.Errors.Should().BeEmpty();
        CheckSave(form, line, record);
    }

    [Fact]
    public async Task A_truncated_932_lead_byte_marks_the_record_with_its_code_page()
    {
        var form = await LoadFromDisk(Source("TextBox", "Text = $" + Citation), [1, 0, 0, 0, 0x81], new Vb6TextEncoding(932));

        Component(form, "TextBox").GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty)
            .Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>(
                "Text", "its bytes aren't valid in code page 932 (#6771)"));
        form.CanSaveFaithfully.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_form_read_without_a_known_ANSI_code_page_still_refuses_non_ASCII(bool utf8)
    {
        var source = Source("TextBox", "Text = $" + Citation);
        var encoding = utf8 ? Vb6TextEncoding.Utf8WithBom : Vb6TextEncoding.Latin1;
        if (!utf8)
            source += "'\u0081\r\n"; // An incomplete 932 pair sends the form through the byte-for-byte fallback.
        var form = await LoadFromDisk(source, [1, 0, 0, 0, 0xE9], new Vb6TextEncoding(932), sourceEncoding: encoding);

        form.TextEncoding.Should().Be(encoding);
        Component(form, "TextBox").GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty)
            .Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>("Text", "its text is outside ASCII (#6771)"));
    }

    [Theory]
    [InlineData(65001)]
    [InlineData(28591)]
    public void UTF8_and_byte_for_byte_forms_keep_non_ASCII_text_out_of_records(int codePage)
    {
        var form = Load(Source("TextBox", "Text = \"\""), new Sink());
        form.TextEncoding = new Vb6TextEncoding(codePage);
        var value = new string('A', 130) + "é";
        Component(form, "TextBox").SetProperty(VBProperties.TextProperty, value);

        CheckSave(form, PropertyLine("TextBox", "Text", $"\"{value}\""), null);
    }

    // With no ANSI code page, text outside ASCII stays quoted, so a line break in it still refuses the save (#6771).
    [Theory]
    [InlineData(65001)]
    [InlineData(28591)]
    public void UTF8_and_byte_for_byte_forms_refuse_a_line_break_outside_ASCII(int codePage)
    {
        var form = Load(Source("TextBox", "Text = \"\""), new Sink());
        form.TextEncoding = new Vb6TextEncoding(codePage);
        Component(form, "TextBox").SetProperty(VBProperties.TextProperty, "é\r\nx");
        var serializer = new FormSerializer();

        using var scope = new AssertionScope();
        serializer.UnwritableQuotedProperties(form, "Form1.frm").Should().ContainSingle().Which.Should().EndWith(".Text");
        serializer.Serialize(form, "Form1.frm").Item2.Should().BeNull();
    }

    // #6771 applies HexIDE's 65,535-byte limit to ANSI text.
    [Theory]
    [InlineData(32767, "A", 65535)]
    [InlineData(32768, "", null)]
    public void The_companion_size_limit_counts_932_bytes(int count, string tail, int? recordLength)
    {
        var form = Load(Source("TextBox", "Text = \"\""), new Sink());
        form.TextEncoding = new Vb6TextEncoding(932);
        Component(form, "TextBox").SetProperty(VBProperties.TextProperty, new string('あ', count) + tail);

        var (_, companion) = new FormSerializer().Serialize(form, "Form1.frm");
        if (recordLength is { } length)
        {
            companion.Should().NotBeNull().And.HaveCount(length + 4);
            BinaryPrimitives.ReadUInt32LittleEndian(companion).Should().Be((uint)length);
        }
        else
            companion.Should().BeNull();
    }

    // These owners use the same save rule in HexIDE. VB6's line-break case was unmeasured for them.
    [Theory]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    [InlineData("Form")]
    public void A_caption_with_a_line_break_set_in_the_model_saves_as_a_record(string type)
    {
        var form = Load(Source(type, "Caption = \"abcd\""), new Sink());
        Component(form, type).SetProperty(VBProperties.CaptionProperty, "ab\r\ncd");

        CheckSave(form, PropertyLine(type, "Caption", "$" + Citation), Convert.FromHexString(LineBreakRecord));
    }

    // The twips frame was measured with a short title (oracle PR #6698, #6229).
    // HexIDE derives the same rectangle when a companion record supplies the title.
    [Fact]
    public void A_form_caption_from_a_companion_record_supplies_the_frame()
    {
        var title = new string('A', 131);
        var line = PropertyLine("Form", "Caption", "$" + Citation);
        var record = DollarRecord(title);
        var sink = new Sink();
        var form = Load(Form(line + "\r\n" + Outer), sink, record);
        var root = form.Components[0];

        using var scope = new AssertionScope();
        sink.Errors.Should().BeEmpty();
        root.GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(title);
        root.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(1320 / 15d);
        root.GetPropertyOrDefault(VBProperties.TopProperty).Should().Be(1665 / 15d);
        root.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(7755 / 15d);
        root.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(4410 / 15d);
        form.HasOuterRectangleOnDisk.Should().BeTrue();
        form.HeldOuterLines.Width.Should().BeNull();
        form.HeldOuterLines.Height.Should().BeNull();
        CheckSave(form, line, record);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_single_line_TextBox_record_that_would_quote_a_nul_keeps_the_form_unsaveable(bool withSecondRecord)
    {
        var controls = ControlBlock("TextBox", "      Text = $" + Citation + "\r\n");
        if (withSecondRecord)
            controls += ControlBlock("TextBox", "      Text = $\"Form1.frx\":0007\r\n", name: "Ctl2");
        byte[] record = [3, 0, 0, 0, 0x61, 0, 0x62];
        byte[] companion = withSecondRecord ? [.. record, .. DollarRecord(new string('A', 131))] : record;
        var form = Load(Form(Client, controls), new Sink(), companion);
        var box = Component(form, "TextBox");

        using var scope = new AssertionScope();
        box.TryGetBoxedProperty(VBProperties.TextProperty, out _).Should().BeFalse();
        box.GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty).Should().ContainSingle().Which.Key.Should().Be("Text");
        form.CanSaveFaithfully.Should().BeFalse();
        form.UnfaithfulSaveCauses.Should().HaveFlag(UnfaithfulSaveCause.UnreproducibleBinaryContent);
        // The normal save uses the gate above. Even a direct render should not throw or contain a raw NUL.
        var (text, _) = new FormSerializer().Serialize(form, "Form1.frm");
        text.Should().NotContain("\0");
    }

    [Theory]
    [InlineData("03610962", "a\tb", "", "      MultiLine = -1\r\n", true)]
    [InlineData("03610062", "a\0b", "", "      MultiLine = -1\r\n", true)]
    [InlineData("03000000610962", "a\tb", "$", "", false)]
    public void A_TextBox_that_can_save_the_text_still_reads_its_record(
        string hex, string value, string marker, string otherProperties, bool multiLine)
    {
        var line = PropertyLine("TextBox", "Text", marker + Citation);
        var record = Convert.FromHexString(hex);
        var form = Load(Source("TextBox", line.TrimStart(), otherProperties), new Sink(), record);

        Component(form, "TextBox").GetPropertyOrDefault(VBProperties.TextProperty).Should().Be(value);
        if (multiLine)
            CheckSave(form, line, record);
        else
            CheckSave(form, PropertyLine("TextBox", "Text", "\"a\tb\""), null);
    }

    public static TheoryData<string, string, string, string> UnreadableRecords()
    {
        var rows = new TheoryData<string, string, string, string>();
        foreach (var (type, property) in new (string, string)[]
        {
            ("Form", "Caption"), ("Label", "Caption"), ("CommandButton", "Caption"), ("Frame", "Caption"),
            ("CheckBox", "Caption"), ("OptionButton", "Caption"), ("CommandButton", "ToolTipText"),
            ("TextBox", "ToolTipText"), ("Label", "Tag"), ("CommandButton", "Tag"), ("ComboBox", "Text"),
        })
        {
            rows.Add(type, property, "", "0461626364");
            rows.Add(type, property, "$", "01000000E9");
            rows.Add(type, property, "$", "0500000061626364");
            rows.Add(type, property, "$", "03000000610062");
        }
        rows.Add("Menu", "Caption", "$", "03000000610062");
        rows.Add("Menu", "Tag", "$", LineBreakRecord);
        return rows;
    }

    [Theory]
    [MemberData(nameof(UnreadableRecords))]
    public void Unreadable_records_keep_their_existing_load_and_save_path(
        string type, string property, string marker, string hex)
    {
        var record = Convert.FromHexString(hex);
        var line = PropertyLine(type, property, marker + Citation);
        var sink = new Sink();
        var form = Load(Source(type, line.TrimStart()), sink, record);
        var component = Component(form, type);
        var propertyClass = component.BaseClass.PropertiesByName[property];

        using var scope = new AssertionScope();
        component.TryGetBoxedProperty(propertyClass, out _).Should().BeFalse();
        if (marker == "$" && property is "Caption" or "Tag")
        {
            var name = component.GetPropertyOrDefault(VBProperties.NameProperty);
            sink.Errors.Should().Equal($"Property {property} in {name} had an invalid value.");
            component.GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty).Should().BeNull();
            CheckSave(form, line, record);
        }
        else
        {
            sink.Errors.Should().BeEmpty();
            component.GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty).Should().ContainSingle().Which.Key.Should().Be(property);
            form.CanSaveFaithfully.Should().BeFalse();
            form.UnfaithfulSaveCauses.Should().HaveFlag(UnfaithfulSaveCause.UnreproducibleBinaryContent);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_numeric_Tag_still_saves_as_a_bare_number(bool setInModel)
    {
        var line = PropertyLine("Label", "Tag", "12");
        var sink = new Sink();
        var form = Load(Source("Label", setInModel ? "Tag = \"abcd\"" : line.TrimStart()), sink);
        var label = Component(form, "Label");

        if (setInModel)
        {
            label.SetProperty(VBProperties.TagProperty, 12);
            sink.Errors.Should().BeEmpty();
        }
        else
        {
            label.TryGetBoxedProperty(VBProperties.TagProperty, out _).Should().BeFalse();
            sink.Errors.Should().Equal("Property Tag in Ctl1 had an invalid value.");
        }
        CheckSave(form, line, null);
    }
}
