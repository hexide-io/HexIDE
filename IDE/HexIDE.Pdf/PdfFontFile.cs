using System.Buffers.Binary;

namespace HexIDE.Pdf;

public enum PdfFontFailure
{
    Unavailable,
    UnreadableFile,
    MissingEmbeddingRights,
    RestrictedEmbedding,
    NoSubsetting,
    BitmapOnly,
    VariableFace,
    CollectionCompanion,
    SyntheticFace,
    MissingGlyphs
}

internal static class PdfFontFile
{
    private const uint Collection = 0x74746366; // ttcf
    private const uint EmbeddingTable = 0x4F532F32; // OS/2
    private const uint VariationTable = 0x66766172; // fvar

    public static PdfFontFailure? Check(ReadOnlySpan<byte> file, int faceIndex, bool synthetic = false)
    {
        var count = FaceCount(file);
        if (faceIndex < 0 || faceIndex >= count)
            return PdfFontFailure.UnreadableFile;

        var selected = CheckFace(file, FaceOffset(file, faceIndex));
        if (selected is not null)
            return selected;

        // Skia may write the whole original stream if subsetting fails (#45, 2026-12-14).
        // A restricted companion can therefore reach the PDF without a single glyph being drawn from it.
        for (var index = 0; index < count; index++)
            if (index != faceIndex && CheckFace(file, FaceOffset(file, index)) is not null)
                return PdfFontFailure.CollectionCompanion;

        return synthetic ? PdfFontFailure.SyntheticFace : null;
    }

    public static int FaceCount(ReadOnlySpan<byte> file)
    {
        if (file.Length < 12)
            return 0;
        if (Read32(file, 0) != Collection)
            return 1;

        var version = Read32(file, 4);
        var count = Read32(file, 8);
        var headerSize = version == 0x20000 ? 24 : 12;
        return version is 0x10000 or 0x20000 && file.Length >= headerSize
            && count <= (file.Length - headerSize) / 4 ? (int)count : 0;
    }

    private static uint FaceOffset(ReadOnlySpan<byte> file, int index) =>
        Read32(file, 0) == Collection ? Read32(file, 12 + 4 * index) : 0;

    private static PdfFontFailure? CheckFace(ReadOnlySpan<byte> file, uint offset)
    {
        if (offset > file.Length - 12 || Read32(file, (int)offset) is not (0x10000 or 0x4F54544F or 0x74727565))
            return PdfFontFailure.UnreadableFile;

        var directory = (int)offset + 12;
        var count = Read16(file, (int)offset + 4);
        if (count == 0 || count > (file.Length - directory) / 16)
            return PdfFontFailure.UnreadableFile;

        ushort? embedding = null;
        var variable = false;
        for (var index = 0; index < count; index++)
        {
            var entry = directory + index * 16;
            var tag = Read32(file, entry);
            var table = Read32(file, entry + 8);
            var size = Read32(file, entry + 12);
            if (table > file.Length || size > file.Length - table)
                return PdfFontFailure.UnreadableFile;

            if (tag == EmbeddingTable)
            {
                if (size < 10 || embedding.HasValue)
                    return PdfFontFailure.UnreadableFile;
                embedding = Read16(file, (int)table + 8);
            }
            if (tag == VariationTable)
                variable = true;
        }

        return embedding switch
        {
            null => PdfFontFailure.MissingEmbeddingRights,
            { } bits when (bits & 0x0200) != 0 => PdfFontFailure.BitmapOnly,
            { } bits when (bits & 0x0100) != 0 => PdfFontFailure.NoSubsetting,
            { } bits when bits != 0 && (bits & 0x000C) == 0 => PdfFontFailure.RestrictedEmbedding,
            _ => variable ? PdfFontFailure.VariableFace : null
        };
    }

    private static uint Read32(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadUInt32BigEndian(data[offset..]);

    private static ushort Read16(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
}
