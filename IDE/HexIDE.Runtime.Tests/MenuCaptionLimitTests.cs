using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions.Execution;
using HexIDE.IDE;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

public class MenuCaptionLimitTests
{
    private const string CaptionLine = "      Caption         =   $\"Form1.frx\":0000";

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Errors { get; } = [];
        public void LogError(string error) => Errors.Add(error);
    }

    private static FormDefinition Load(string type, byte[] record, Vb6TextEncoding encoding, Sink sink)
    {
        var source = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n"
            + "   ClientHeight    =   3300\r\n   ClientWidth     =   4000\r\n"
            + $"   Begin VB.{type} Ctl1 \r\n{CaptionLine}\r\n"
            + "   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, sink,
            FrxDeserializer.Read(record, source), extraComponents: null, normalizeTabIndexes: true,
            companionEncoding: encoding)!;
        form.TextEncoding = encoding;
        return form;
    }

    private static string? Caption(FormDefinition form) =>
        form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Ctl1")
            .GetPropertyOrDefault(VBProperties.CaptionProperty);

    private static byte[] DollarRecord(int asciiCount, params byte[] tail)
    {
        var length = asciiCount + tail.Length;
        var record = new byte[4 + length];
        BinaryPrimitives.WriteInt32LittleEndian(record, length);
        record.AsSpan(4, asciiCount).Fill((byte)'A');
        tail.CopyTo(record, 4 + asciiCount);
        return record;
    }

    // VB6 SP6 /make measurements in #7021 and oracle PR #7018. The 1252 300-A row was also saved in VB6.
    [Theory]
    [InlineData(932, 300, 235, false)]
    [InlineData(932, 233, 233, true)]
    [InlineData(932, 235, 235, false)]
    [InlineData(1252, 300, 235, false)]
    [InlineData(1252, 235, 235, false)]
    public void Cited_menu_caption_loads_and_saves_the_prefix_that_fits(
        int codePage, int inputAsciiCount, int expectedAsciiCount, bool japaneseTail)
    {
        var record = japaneseTail ? DollarRecord(inputAsciiCount, 0x82, 0xA0, (byte)'A') : DollarRecord(inputAsciiCount);
        var expectedCaption = new string('A', expectedAsciiCount) + (japaneseTail ? "あ" : "");
        var expectedRecord = japaneseTail ? DollarRecord(expectedAsciiCount, 0x82, 0xA0) : DollarRecord(expectedAsciiCount);
        var sink = new Sink();
        var form = Load("Menu", record, new Vb6TextEncoding(codePage), sink);

        using var scope = new AssertionScope();
        Caption(form).Should().Be(expectedCaption);
        sink.Errors.Should().BeEmpty();
        form.CanSaveFaithfully.Should().BeTrue(form.UnfaithfulSaveReason);
        var (text, binary) = new FormSerializer().Serialize(form, "Form1.frm");
        text.ReplaceLineEndings("\n").Split('\n').Should().Contain(CaptionLine);
        binary.Should().Equal(expectedRecord);
    }

    [Fact]
    public void Cited_label_caption_keeps_all_300_characters()
    {
        var sink = new Sink();
        var form = Load("Label", DollarRecord(300), new Vb6TextEncoding(1252), sink);

        Caption(form).Should().Be(new string('A', 300));
        sink.Errors.Should().BeEmpty();
    }
}
