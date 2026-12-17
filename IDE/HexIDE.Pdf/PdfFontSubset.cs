using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HarfBuzzSharp;

namespace HexIDE.Pdf;

internal static partial class PdfFontSubset
{
    private const string HarfBuzz = "libHarfBuzzSharp";
    private const uint RetainGids = 0x00000002;
    private const uint NotdefOutline = 0x00000040;
    private const int GlyphIndexes = 0;
    private const int DropTableTags = 3;

    public static byte[]? Create(PdfFont font, IReadOnlySet<ushort> glyphs)
    {
        var data = font.Data;
        using var blob = new Blob(data.Data, checked((int)data.Size), MemoryMode.ReadOnly);
        using var face = new Face(blob, font.Index);
        var input = hb_subset_input_create_or_fail();
        if (input == 0)
            return null;

        try
        {
            hb_subset_input_set_flags(input, RetainGids | NotdefOutline);
            var wanted = hb_subset_input_set(input, GlyphIndexes);
            foreach (var glyph in glyphs)
                hb_set_add(wanted, glyph);

            // The PDF content already holds positioned glyph IDs. Keep outlines and hinting,
            // but leave table-driven shaping and positioning to the print job.
            var drop = hb_subset_input_set(input, DropTableTags);
            ReadOnlySpan<byte> tags = "GSUBGPOSGDEFBASEJSTFkernkerxmortmorx"u8;
            for (var index = 0; index < tags.Length; index += 4)
                hb_set_add(drop, BinaryPrimitives.ReadUInt32BigEndian(tags[index..]));

            var result = hb_subset_or_fail(face.Handle, input);
            if (result == 0)
                return null;
            try
            {
                return CopyFont(result);
            }
            finally { hb_face_destroy(result); }
        }
        finally { hb_subset_input_destroy(input); }
    }

    private static byte[]? CopyFont(nint face)
    {
        var blob = hb_face_reference_blob(face);
        if (blob == 0)
            return null;
        try
        {
            var data = hb_blob_get_data(blob, out var length);
            if (data == 0 || length == 0)
                return null;
            var bytes = new byte[checked((int)length)];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            return bytes;
        }
        finally { hb_blob_destroy(blob); }
    }

    [LibraryImport(HarfBuzz)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial nint hb_subset_input_create_or_fail();

    [LibraryImport(HarfBuzz)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void hb_subset_input_destroy(nint input);

    [LibraryImport(HarfBuzz)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void hb_subset_input_set_flags(nint input, uint flags);

    [LibraryImport(HarfBuzz)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial nint hb_subset_input_set(nint input, int set);

    [LibraryImport(HarfBuzz)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void hb_set_add(nint set, uint value);

    [LibraryImport(HarfBuzz)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial nint hb_subset_or_fail(nint face, nint input);

    [LibraryImport(HarfBuzz)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void hb_face_destroy(nint face);

    [LibraryImport(HarfBuzz)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial nint hb_face_reference_blob(nint face);

    [LibraryImport(HarfBuzz)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial nint hb_blob_get_data(nint blob, out uint length);

    [LibraryImport(HarfBuzz)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void hb_blob_destroy(nint blob);
}
