using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.AvaloniaInterop;

[SupportedOSPlatform("windows")]
internal static partial class WindowsFontMapper
{
    private const byte DefaultCharset = 1;
    private const int FaceNameLength = 32;

    // #6816, oracle PRs #6875 and #6877: a screen family requests DEFAULT_CHARSET. A missing family uses
    // the current charset, so GDI can substitute Wingdings for an unknown name on a Symbol font.
    internal static bool HasFamily(string name)
    {
        if (name.Length == 0)
            return false;
        var screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero)
            throw new Win32Exception();
        try
        {
            var found = false;
            EnumFontFamiliesW(screen, name, (_, _, _, _) =>
            {
                found = true;
                return 0;
            }, IntPtr.Zero);
            return found;
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    internal static VBFont Realize(VBFont font, string name)
    {
        var request = new LogFont
        {
            Height = -(int)Math.Round(font.ToFontSize()),
            Weight = font.Weight,
            Italic = font.Italic ? (byte)1 : (byte)0,
            Underline = font.Underline ? (byte)1 : (byte)0,
            StrikeOut = font.Strikethrough ? (byte)1 : (byte)0,
            Charset = HasFamily(name) ? DefaultCharset : (byte)font.Charset,
        };
        MemoryMarshal.Cast<char, ushort>(name.AsSpan(0, Math.Min(name.Length, FaceNameLength - 1)))
            .CopyTo(request.FaceName);

        var dc = CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero)
            throw new Win32Exception();
        IntPtr handle = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            handle = CreateFontIndirectW(in request);
            if (handle == IntPtr.Zero)
                throw new Win32Exception();
            previous = SelectObject(dc, handle);
            if (previous == IntPtr.Zero || previous == new IntPtr(-1)
                || GetTextFaceW(dc, FaceNameLength, out var faceName) == 0 || !GetTextMetricsW(dc, out var metrics))
                throw new Win32Exception();

            var face = MemoryMarshal.Cast<ushort, char>((Span<ushort>)faceName);
            var end = face.IndexOf('\0');
            var size = (metrics.Height - metrics.InternalLeading) * 72.0 / 96.0;
            return new VBFont(new string(end < 0 ? face : face[..end]), size, italic: font.Italic,
                charset: metrics.Charset, underline: font.Underline, strikethrough: font.Strikethrough, weight: metrics.Weight);
        }
        finally
        {
            if (previous != IntPtr.Zero && previous != new IntPtr(-1))
                SelectObject(dc, previous);
            DeleteDC(dc);
            if (handle != IntPtr.Zero)
                DeleteObject(handle);
        }
    }

    [InlineArray(FaceNameLength)]
    private struct FontFaceName { private ushort first; }

    [StructLayout(LayoutKind.Sequential)]
    private struct LogFont
    {
        public int Height, Width, Escapement, Orientation, Weight;
        public byte Italic, Underline, StrikeOut, Charset, OutPrecision, ClipPrecision, Quality, PitchAndFamily;
        public FontFaceName FaceName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TextMetric
    {
        public int Height, Ascent, Descent, InternalLeading, ExternalLeading, AverageWidth, MaximumWidth, Weight, Overhang, AspectX, AspectY;
        public ushort First, Last, Default, Break;
        public byte Italic, Underline, StrikeOut, PitchAndFamily, Charset;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EnumFontCallback(IntPtr font, IntPtr metrics, uint type, IntPtr parameter);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial IntPtr GetDC(IntPtr window);
    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(IntPtr window, IntPtr dc);
    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int EnumFontFamiliesW(IntPtr dc, string family, EnumFontCallback callback, IntPtr parameter);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    private static partial IntPtr CreateCompatibleDC(IntPtr dc);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    private static partial IntPtr CreateFontIndirectW(in LogFont font);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    private static partial IntPtr SelectObject(IntPtr dc, IntPtr value);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    private static partial int GetTextFaceW(IntPtr dc, int count, out FontFaceName name);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTextMetricsW(IntPtr dc, out TextMetric metrics);
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(IntPtr dc);
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(IntPtr value);
}
