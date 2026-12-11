using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AwesomeAssertions.Execution;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 designer saves, oracle PRs #6686 and #6699 (#6687).
public class LabelCompanionCaptionTests
{
    private const string Citation = "\"Form1.frx\":0000";
    private const string CaptionLine = "      Caption         =   ";
    private const string LineBreakRecord = "0600000061620D0A6364";

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }

    private static string Source(string line, string type = "Label", string icon = "") =>
        "VERSION 5.00\r\n"
        + "Begin VB.Form Form1 \r\n"
        + "   ClientHeight    =   3300\r\n"
        + "   ClientWidth     =   4000\r\n"
        + icon
        + $"   Begin VB.{type} Ctl1 \r\n"
        + line + "\r\n"
        + "      TabIndex        =   0\r\n"
        + "   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";

    private static FormDefinition Load(string source, Sink sink, byte[]? companion = null) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink,
            companion is null ? null : FrxDeserializer.Read(companion, source))!;

    private static ComponentInstance Control(FormDefinition form) =>
        form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Ctl1");

    private static string[] Lines(string text) => text.ReplaceLineEndings("\n").Split('\n');

    [Theory]
    [InlineData("ab\r\ncd", LineBreakRecord)]
    [InlineData("ab\ncd", "0500000061620A6364")]
    [InlineData("ab\rcd", "0500000061620D6364")]
    [InlineData("abcd", "0400000061626364", "\"abcd\"")]
    public void Cited_caption_loads_as_text_and_saves_in_the_measured_shape(
        string value, string hex, string? quoted = null)
    {
        var record = Convert.FromHexString(hex);
        var sink = new Sink();
        var form = Load(Source(CaptionLine + "$" + Citation), sink, record);
        var caption = Control(form).GetPropertyOrDefault(VBProperties.CaptionProperty);

        using var scope = new AssertionScope();
        caption.Should().Be(value);
        sink.Errors.Should().BeEmpty();
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (written, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        written.Should().NotContain("\0");
        Lines(written).Should().Contain(CaptionLine + (quoted ?? "$" + Citation));

        var encoded = TextBoxTextPersistence.Encode(caption, multiLine: false);
        if (quoted is null)
        {
            binary.Should().Equal(record);
            encoded.Should().Equal(record);
        }
        else
        {
            binary.Should().BeNull();
            encoded.Should().BeNull();
            caption.Length.Should().BeLessThan(131);
            caption.Should().NotContainAny("\r", "\n");
            caption.All(c => c >= ' ' && c <= '~').Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(130, null)]
    [InlineData(131, "83000000")]
    [InlineData(255, "FF000000")]
    [InlineData(256, "00010000")]
    public void Quoted_caption_uses_the_measured_length_threshold(int length, string? prefix)
    {
        var value = new string('A', length);
        var line = CaptionLine + "\"" + value + "\"";
        var form = Load(Source(line), new Sink());

        Control(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(value);
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (written, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        if (prefix is null)
        {
            Lines(written).Should().Contain(line);
            binary.Should().BeNull();
        }
        else
        {
            using var scope = new AssertionScope();
            Lines(written).Should().Contain(CaptionLine + "$" + Citation);
            binary.Should().Equal(Convert.FromHexString(prefix).Concat(Encoding.ASCII.GetBytes(value)));
        }
    }

    [Fact]
    public void A_line_break_set_in_the_model_saves_as_a_companion_record()
    {
        var form = Load(Source(CaptionLine + "\"abcd\""), new Sink());
        Control(form).SetProperty(VBProperties.CaptionProperty, "ab\r\ncd");

        var (written, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        using var scope = new AssertionScope();
        Lines(written).Should().Contain(CaptionLine + "$" + Citation);
        binary.Should().Equal(Convert.FromHexString(LineBreakRecord));
    }

    [Fact]
    public void A_quoted_caption_with_an_unmeasured_tab_still_reloads_as_text()
    {
        var value = new string('A', 65) + "\t" + new string('B', 65);
        var line = CaptionLine + "\"" + value + "\"";
        var form = Load(Source(line), new Sink());

        Control(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(value);
        var (written, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        using var scope = new AssertionScope();
        written.Should().NotContain("\0");
        Lines(written).Should().Contain(CaptionLine + "$" + Citation);
        binary.Should().Equal(Convert.FromHexString("83000000").Concat(Encoding.ASCII.GetBytes(value)));
        var reloaded = Load(written, new Sink(), binary);
        Control(reloaded).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(value);
    }

    [Theory]
    [InlineData("01000000E9")]
    [InlineData("0500000061626364")]
    public void An_undecodable_caption_record_is_carried(string hex) =>
        AssertCarriedCaption(Convert.FromHexString(hex), withIcon: false);

    [Theory]
    [InlineData('\0', 3, false)]
    [InlineData('\0', 3, true)]
    public void A_caption_record_that_would_quote_a_nul_is_carried(char character, int length, bool withIcon) =>
        AssertCarriedCaption(CaptionRecord(character, length), withIcon);

    // #6687's HexIDE round-trip rule. VB6's designer was not measured with TAB or NUL here.
    [Theory]
    [InlineData('\t', 3, false)]
    [InlineData('\t', 3, true)]
    [InlineData('\0', 131, false)]
    [InlineData('\0', 131, true)]
    public void A_caption_record_with_a_tab_or_a_nul_that_can_be_saved_loads_as_text(char character, int length, bool withIcon)
    {
        var record = CaptionRecord(character, length);
        var value = Encoding.ASCII.GetString(record.AsSpan(4));
        var icon = withIcon ? "   Icon            =   " + Citation + "\r\n" : "";
        var citation = withIcon ? "\"Form1.frx\":0008" : Citation;
        byte[] companion = withIcon ? [.. Picture, .. record] : record;
        var sink = new Sink();
        var form = Load(Source(CaptionLine + "$" + citation, icon: icon), sink, companion);

        using var scope = new AssertionScope();
        Control(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(value);
        sink.Errors.Should().BeEmpty();
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (written, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        written.Should().NotContain("\0");
        if (character == '\t')
        {
            Lines(written).Should().Contain(CaptionLine + "\"a\tb\"");
            if (withIcon)
                binary.Should().Equal(Picture);
            else
                binary.Should().BeNull();
        }
        else
        {
            Lines(written).Should().Contain(CaptionLine + "$" + citation);
            binary.Should().Equal(companion);
        }
        var reloaded = Load(written, new Sink(), binary);
        reloaded.CanSaveFaithfully.Should().BeTrue(reloaded.UnfaithfulSaveReason);
        Control(reloaded).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be(value);
    }

    private static byte[] CaptionRecord(char character, int length)
    {
        var value = "a" + character + new string('b', length - 2);
        var record = new byte[4 + length];
        BinaryPrimitives.WriteInt32LittleEndian(record, length);
        Encoding.ASCII.GetBytes(value, record.AsSpan(4));
        return record;
    }

    // An opaque icon record, as in CarriedCompanionRecordTests.
    private static readonly byte[] Picture = [4, 0, 0, 0, 1, 2, 3, 4];

    private static void AssertCarriedCaption(byte[] record, bool withIcon)
    {
        var icon = withIcon ? "   Icon            =   " + Citation + "\r\n" : "";
        var citation = withIcon ? "\"Form1.frx\":0008" : Citation;
        var line = CaptionLine + "$" + citation;
        byte[] companion = withIcon ? [.. Picture, .. record] : record;
        var sink = new Sink();
        var form = Load(Source(line, icon: icon), sink, companion);

        using var scope = new AssertionScope();
        Control(form).TryGetBoxedProperty(VBProperties.CaptionProperty, out _).Should().BeFalse();
        sink.Errors.Should().Equal("Property Caption in Ctl1 had an invalid value.");
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (written, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        Lines(written).Should().Contain(line);
        binary.Should().Equal(companion);
        var reloaded = Load(written, new Sink(), binary);
        reloaded.CanSaveFaithfully.Should().BeTrue(reloaded.UnfaithfulSaveReason);
    }

    [Fact]
    public void A_CommandButton_caption_record_loads_and_saves_as_text()
    {
        var record = Convert.FromHexString(LineBreakRecord);
        var line = CaptionLine + "$" + Citation;
        var sink = new Sink();
        var form = Load(Source(line, type: "CommandButton"), sink, record);

        Control(form).GetPropertyOrDefault(VBProperties.CaptionProperty).Should().Be("ab\r\ncd");
        sink.Errors.Should().BeEmpty();
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (written, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        written.Should().NotContain("\0");
        Lines(written).Should().Contain(line);
        binary.Should().Equal(record);
    }
}
