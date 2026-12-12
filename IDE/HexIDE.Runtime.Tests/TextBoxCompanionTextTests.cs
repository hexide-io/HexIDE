using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using HexIDE.IDE;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// The VB6 SP6 saves and threshold follow-up are recorded in https://github.com/hexide-io/HexIDE/issues/5843.
public class TextBoxCompanionTextTests
{
    private const string Citation = "\"Form4.frx\":0000";
    private const string TextLine = "      Text            =   ";
    private const string MultiLine = "      MultiLine       =   -1  'True\r\n";
    private static readonly string Fixture = Path.Join(RepoTree.Root(), "corpus", "designer", "textbox", "Form4.frm");

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    private static FormDefinition Load(string text, byte[]? companion = null) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), text, new Sink(),
            companion is null ? null : FrxDeserializer.Read(companion, text))!;

    private static ComponentInstance Box(FormDefinition form, string name = "Text4") =>
        form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == name);

    [Fact]
    public void The_issue_form_loads_Hello_and_round_trips_both_files_byte_for_byte()
    {
        var source = File.ReadAllBytes(Fixture);
        var companion = File.ReadAllBytes(Path.ChangeExtension(Fixture, ".frx"));
        var form = Load(Encoding.ASCII.GetString(source), companion);

        Box(form).GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("Hello");
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (written, binary) = new FormSerializer().Serialize(form, "Form4.frm");
        Encoding.ASCII.GetBytes(written).Should().Equal(source);
        binary.Should().Equal(companion);
    }

    [Theory]
    [InlineData(true, 5, "05")]
    [InlineData(true, 254, "FE")]
    [InlineData(true, 255, "FFFF00")]
    [InlineData(true, 300, "FF2C01")]
    [InlineData(false, 100, null)]
    [InlineData(false, 127, null)]
    [InlineData(false, 128, null)]
    [InlineData(false, 130, null)]
    [InlineData(false, 131, "83000000")]
    [InlineData(false, 132, "84000000")]
    [InlineData(false, 135, "87000000")]
    [InlineData(false, 140, "8C000000")]
    [InlineData(false, 145, "91000000")]
    [InlineData(false, 150, "96000000")]
    [InlineData(false, 200, "C8000000")]
    [InlineData(false, 253, "FD000000")]
    [InlineData(false, 254, "FE000000")]
    [InlineData(false, 255, "FF000000")]
    [InlineData(false, 256, "00010000")]
    [InlineData(false, 300, "2C010000")]
    public void Model_text_saves_in_the_measured_record_shape(bool multiLine, int length, string? prefix)
        => AssertModelTextSave(multiLine, length == 5 ? "Hello" : new string('A', length), prefix);

    // VB6 SP6 saves in oracle PR https://github.com/hexide-io/HexIDE/pull/6686 and the #6683 repro.
    [Theory]
    [InlineData(false, "ab\r\ncd", "06000000")]
    [InlineData(false, "ab\ncd", "05000000")]
    [InlineData(false, "ab\rcd", "05000000")]
    [InlineData(false, "First line\nSecond line", "16000000")]
    [InlineData(false, "ab\tcd", null)]
    [InlineData(false, "abcd", null)]
    [InlineData(true, "ab\r\ncd", "06")]
    public void Short_model_text_saves_in_the_measured_record_shape(bool multiLine, string value, string? prefix)
        => AssertModelTextSave(multiLine, value, prefix);

    private static void AssertModelTextSave(bool multiLine, string value, string? prefix)
    {
        var form = Load(File.ReadAllText(Fixture).Replace(Citation, "\"\"").Replace(MultiLine, multiLine ? MultiLine : ""));
        Box(form).SetProperty(VBProperties.TextProperty, value);
        var (text, binary) = new FormSerializer().Serialize(form, "Form4.frm");
        var lines = text.ReplaceLineEndings("\n").Split('\n');

        if (prefix is null)
        {
            lines.Should().Contain(TextLine + "\"" + value + "\"");
            binary.Should().BeNull();
        }
        else
        {
            lines.Should().Contain(TextLine + (multiLine ? "" : "$") + Citation);
            binary.Should().Equal(Convert.FromHexString(prefix).Concat(Encoding.ASCII.GetBytes(value)));
        }
    }

    [Theory]
    [InlineData(true, "Hello\r\nWorld", "0C")]
    [InlineData(true, null, "FFFF00")]
    [InlineData(false, null, "FF000000")]
    [InlineData(false, "ab\r\ncd", "06000000")] // VB6 SP6, oracle PR #6686.
    public void Cited_text_loads_without_losing_characters_and_writes_the_same_record(
        bool multiLine, string? value, string prefix)
    {
        value ??= new string('A', 255);
        var text = File.ReadAllText(Fixture);
        if (!multiLine)
            text = text.Replace(MultiLine, "").Replace(Citation, "$" + Citation);
        byte[] companion = [.. Convert.FromHexString(prefix), .. Encoding.ASCII.GetBytes(value)];
        var form = Load(text, companion);

        Box(form).GetPropertyOrDefault(VBProperties.TextProperty).Should().Be(value);
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (written, binary) = new FormSerializer().Serialize(form, "Form4.frm");
        written.Should().Be(text);
        binary.Should().Equal(companion);
    }

    // #6724 pins HexIDE's writer limit. Oracle PR #6686 measured that VB6 rejects a raw line break in quoted text.
    [Fact]
    public void An_oversized_single_line_TextBox_record_keeps_the_form_unsaveable()
    {
        var value = new string('A', 65533) + "\r\nB";
        var form = Load(SingleLineCitationSource(), DollarRecord(value));

        form.CanSaveFaithfully.Should().BeFalse();
        form.UnfaithfulSaveCauses.Should().HaveFlag(UnfaithfulSaveCause.UnreproducibleBinaryContent);
        form.UnfaithfulSaveReason.Should().Contain("it references companion binary content HexIDE cannot re-emit");
        // Since #6731 such a record also leaves Text unset and refuses the run at load.
        Box(form).TryGetBoxedProperty(VBProperties.TextProperty, out var held).Should().BeFalse("the form held {0}", held);
        Box(form).GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty).Should().ContainSingle().Which.Key.Should().Be("Text");
    }

    [Fact]
    public void Decode_refuses_a_dollar_record_of_65536_characters()
    {
        var record = DollarRecord(new string('A', 65536));

        TextBoxTextPersistence.Decode(record, dollarPrefixed: true).Should().BeNull();
    }

    [Fact]
    public void A_single_line_TextBox_record_of_65535_characters_still_loads_and_saves()
    {
        var value = new string('A', 65532) + "\r\nB";
        var form = Load(SingleLineCitationSource(), DollarRecord(value));

        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var decoded = Box(form).GetPropertyOrDefault(VBProperties.TextProperty);
        decoded.Should().Be(value);
        (TextBoxTextPersistence.Encode(decoded, multiLine: false) is not null || !decoded.AsSpan().ContainsAny('\r', '\n'))
            .Should().BeTrue("decoded text containing a line break must save to a companion record");
        var (written, binary) = new FormSerializer().Serialize(form, "Form4.frm");
        written.ReplaceLineEndings("\n").Split('\n').Should().Contain(TextLine + "$" + Citation);
        binary.Should().HaveCount(65539);
    }

    private static string SingleLineCitationSource() => File.ReadAllText(Fixture).ReplaceLineEndings("\r\n")
        .Replace(MultiLine, "").Replace(Citation, "$" + Citation);

    private static byte[] DollarRecord(string text)
    {
        var record = new byte[4 + text.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(record, (uint)text.Length);
        Encoding.ASCII.GetBytes(text, record.AsSpan(4));
        return record;
    }

    [Fact]
    public void Two_boxes_write_consecutive_records_in_control_order_and_read_them_back()
    {
        var source = File.ReadAllText(Fixture).Replace(Citation, "\"Hello\"").Replace(
            "   End\r\nEnd\r\n", "   End\r\n"
            + "   Begin VB.TextBox Text5 \r\n" + MultiLine
            + "      TabIndex        =   1\r\n" + TextLine + "\"World!\"\r\n   End\r\nEnd\r\n");
        var (written, binary) = new FormSerializer().Serialize(Load(source), "Form4.frm");

        written.Split("\r\n").Where(line => line.StartsWith(TextLine, StringComparison.Ordinal))
            .Should().Equal(TextLine + Citation, TextLine + "\"Form4.frx\":0006");
        binary.Should().Equal("\x05Hello\x06World!"u8.ToArray());
        var reloaded = Load(written, binary);
        reloaded.CanSaveFaithfully.Should().BeTrue(reloaded.UnfaithfulSaveReason);
        Box(reloaded, "Text4").GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("Hello");
        Box(reloaded, "Text5").GetPropertyOrDefault(VBProperties.TextProperty).Should().Be("World!");
    }

    [Fact]
    public void Empty_multiline_text_stays_quoted_with_no_record()
    {
        var source = File.ReadAllText(Fixture).Replace(Citation, "\"\"");
        var (written, binary) = new FormSerializer().Serialize(Load(source), "Form4.frm");

        written.Should().Be(source);
        binary.Should().BeNull();
    }

    [Theory]
    [InlineData('é', 1, 65001)]
    [InlineData('A', 65536, 1252)]
    public void Text_outside_the_supported_write_range_stays_quoted(char character, int length, int codePage)
    {
        var value = new string(character, length);
        var source = File.ReadAllText(Fixture).Replace(Citation, "\"" + value + "\"");
        var form = Load(source);
        form.TextEncoding = new Vb6TextEncoding(codePage);
        var (written, binary) = new FormSerializer().Serialize(form, "Form4.frm");

        written.Should().Be(source);
        binary.Should().BeNull();
    }

    [Theory]
    [InlineData("", "0180")]
    [InlineData("", "0648656C6C6F")]
    [InlineData("", "0448656C6C6F")]
    [InlineData("", "FF01")]
    [InlineData("$", "050000")]
    [InlineData("$", "FFFFFFFF48656C6C6F")]
    [InlineData("$", "0400000061628063")] // Non-ASCII guard from #6724.
    public void Unreadable_records_do_not_reach_the_model(string marker, string hex)
    {
        var source = File.ReadAllText(Fixture).Replace(Citation, marker + Citation);
        var form = Load(source, Convert.FromHexString(hex));

        var box = Box(form);
        box.TryGetBoxedProperty(VBProperties.TextProperty, out _).Should().BeFalse();
        box.GetPropertyOrDefault(FormDeserializer.UnreadableCompanionPropertiesProperty).Should().ContainSingle().Which.Key.Should().Be("Text");
        form.CanSaveFaithfully.Should().BeFalse();
        form.UnfaithfulSaveCauses.Should().HaveFlag(UnfaithfulSaveCause.UnreproducibleBinaryContent);
    }

    [Fact]
    public void An_unreadable_TextBox_record_blocks_save_even_if_a_picture_captures_that_offset()
    {
        var source = File.ReadAllText(Fixture).Replace(
            "   LinkTopic", "   Icon            =   " + Citation + "\r\n   LinkTopic");
        var form = Load(source, [4, 0, 0, 0, 1, 2, 3, 4]);

        form.CanSaveFaithfully.Should().BeFalse();
        form.UnfaithfulSaveCauses.Should().HaveFlag(UnfaithfulSaveCause.UnreproducibleBinaryContent);
    }

    [Fact]
    public void A_picture_record_still_round_trips_beside_TextBox_text()
    {
        var source = File.ReadAllText(Fixture).Replace(Citation, "\"Hello\"").Replace(
            "   LinkTopic", "   Icon            =   " + Citation + "\r\n   LinkTopic");
        // Opaque record, as in CarriedCompanionRecordTests. Only the picture's existing storage is under test.
        byte[] picture = [4, 0, 0, 0, 1, 2, 3, 4];
        var (written, binary) = new FormSerializer().Serialize(Load(source, picture), "Form4.frm");

        written.Should().Contain("   Icon            =   " + Citation + "\r\n");
        FrxDeserializer.Read(binary!, written)[0].Should().Equal(picture);
    }
}
