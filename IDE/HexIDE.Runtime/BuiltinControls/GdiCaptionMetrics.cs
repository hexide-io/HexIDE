using System.Runtime.InteropServices;

namespace HexIDE.Runtime.BuiltinControls;

internal static partial class GdiCaptionMetrics
{
    internal static int TabWidth(IntPtr dc)
    {
        if (GetGlyphIndicesW(dc, "\t", 1, out var glyph, 0) == GdiError
            || !GetTextExtentPointI(dc, in glyph, 1, out var glyphExtent))
            throw new Win32Exception();
        return glyphExtent.Width;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Extent { public int Width; public int Height; }

    private const uint GdiError = 0xFFFFFFFF;
    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial uint GetGlyphIndicesW(IntPtr dc, string text, int count, out ushort glyph, uint flags);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTextExtentPointI(IntPtr dc, in ushort glyph, int count, out Extent extent);
}
