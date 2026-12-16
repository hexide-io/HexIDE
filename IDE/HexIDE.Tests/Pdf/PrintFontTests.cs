using System.Buffers.Binary;
using System.Text;
using HexIDE.Pdf;
using SkiaSharp;

namespace HexIDE.Tests.Pdf;

public class PrintFontTests
{
    [Theory]
    [InlineData(0, -1)]
    [InlineData(2, (int)PdfFontFailure.RestrictedEmbedding)]
    [InlineData(4, -1)]
    [InlineData(6, -1)]
    [InlineData(8, -1)]
    [InlineData(10, -1)]
    [InlineData(0x100, (int)PdfFontFailure.NoSubsetting)]
    [InlineData(0x104, (int)PdfFontFailure.NoSubsetting)]
    [InlineData(0x108, (int)PdfFontFailure.NoSubsetting)]
    [InlineData(0x200, (int)PdfFontFailure.BitmapOnly)]
    [InlineData(0x208, (int)PdfFontFailure.BitmapOnly)]
    public void ReadsEmbeddingFlagsFromTheFontFile(int bits, int expected)
    {
        var bytes = PrintFontFixtures.WithEmbeddingBits(bits);

        PdfFontFile.Check(bytes, 0).Should().Be(expected < 0 ? null : (PdfFontFailure)expected);
    }

    [Fact]
    public void MissingEmbeddingTableIsRefused()
    {
        var bytes = PrintFontFixtures.Read();
        var entry = bytes.AsSpan().IndexOf("OS/2"u8);
        "TEST"u8.CopyTo(bytes.AsSpan(entry));

        PdfFontFile.Check(bytes, 0).Should().Be(PdfFontFailure.MissingEmbeddingRights);
    }

    [Fact]
    public void AnInstallableVariableFaceIsRefused()
    {
        PdfFontFile.Check(PrintFontFixtures.Read("HexPrintVariable.ttf"), 0)
            .Should().Be(PdfFontFailure.VariableFace);
    }

    [Fact]
    public void ACollectionIsCheckedEvenIfOnlyThePermittedFaceWasSelected()
    {
        var bytes = PrintFontFixtures.Read("HexPrintCollection.ttc");
        PdfFontFile.Check(bytes, 0).Should().Be(PdfFontFailure.CollectionCompanion);
        PdfFontFile.Check(bytes, 1).Should().Be(PdfFontFailure.RestrictedEmbedding);

        var lastOs2 = bytes.AsSpan().LastIndexOf("OS/2"u8);
        var table = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(lastOs2 + 8));
        bytes[table + 9] = 4;
        PdfFontFile.Check(bytes, 0).Should().BeNull();
        PdfFontFile.Check(bytes, 1).Should().BeNull();
    }

    [Fact]
    public void TruncatedOrOutOfRangeCollectionIsRefused()
    {
        var bytes = PrintFontFixtures.Read("HexPrintCollection.ttc");
        PdfFontFile.Check(bytes.AsSpan(0, 16), 0).Should().Be(PdfFontFailure.UnreadableFile);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16), uint.MaxValue);
        PdfFontFile.Check(bytes, 0).Should().Be(PdfFontFailure.CollectionCompanion);
        PdfFontFile.Check(bytes, -1).Should().Be(PdfFontFailure.UnreadableFile);
    }

    [Fact]
    public void SyntheticFaceIsRefusedEvenWithInstallableBackingData()
    {
        PdfFontFile.Check(PrintFontFixtures.Read(), 0, synthetic: true).Should().Be(PdfFontFailure.SyntheticFace);
    }
}

internal static class PrintFontFixtures
{
    // Generate.py draws original rectangles, adds a ligature and Unicode mapping, then builds
    // the variable face with fvar/gvar and a TTC whose second face declares restricted embedding.
    public static byte[] Read(string file = "HexPrintTest.ttf") =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Pdf", "Fixtures", file));

    public static byte[] AsciiOnly()
    {
        var ascii = Read();
        var unicode = ascii.AsSpan().IndexOf(new byte[] { 0, 3, 0, 10 });
        ascii[unicode + 3] = 9; // Disable the Windows UCS-4 cmap, keeping its ASCII cmap.
        var name = ascii.AsSpan().IndexOf(Encoding.BigEndianUnicode.GetBytes("HexIDE Print Test"));
        Encoding.BigEndianUnicode.GetBytes("HexIDE ASCII Test").CopyTo(ascii, name);
        return ascii;
    }

    public static byte[] WithEmbeddingBits(int bits)
    {
        var bytes = Read();
        var entry = bytes.AsSpan().IndexOf("OS/2"u8);
        var table = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(entry + 8));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(table + 8), checked((ushort)bits));
        return bytes;
    }

    public static PdfFontCandidate Candidate(string file = "HexPrintTest.ttf") =>
        new(SKData.CreateCopy(Read(file)), 0);
}
