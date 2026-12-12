using System.Runtime.InteropServices;
using HexIDE.Runtime.AvaloniaInterop;

namespace HexIDE.Runtime.Tests;

public partial class AvaloniaDisplayFontTests
{
    // VB6 SP6, native and p-code, matched every name in the screen DC's enumeration (#6818, docs/vb6-fidelity-oracle/the-screen-object.md).
    [WindowsOnlyFact]
    public void Fonts_match_the_screen_device_context_enumeration_in_order()
    {
        var expected = EnumerateScreenFonts();
        expected.Should().NotBeEmpty();

        var display = new AvaloniaDisplay(() => null);
        display.Fonts.Should().Equal(expected);
    }

    [WindowsOnlyFact]
    public void Fonts_include_the_System_raster_family()
    {
        new AvaloniaDisplay(() => null).Fonts.Should().Contain("System");
    }

    private static List<string> EnumerateScreenFonts()
    {
        var dc = GetDC(IntPtr.Zero);
        dc.Should().NotBe(IntPtr.Zero);
        try
        {
            var names = new List<string>();
            FontCallback callback = (font, _, _, _) =>
            {
                // ENUMLOGFONTW starts with a LOGFONTW.
                names.Add(Marshal.PtrToStructure<LogFont>(font).FaceName);
                return 1;
            };
            EnumFontFamiliesW(dc, null, Marshal.GetFunctionPointerForDelegate(callback), IntPtr.Zero);
            GC.KeepAlive(callback);
            return names;
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, dc);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct LogFont
    {
        public int Height, Width, Escapement, Orientation, Weight;
        public byte Italic, Underline, StrikeOut, Charset, OutPrecision, ClipPrecision, Quality, PitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string FaceName;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int FontCallback(IntPtr font, IntPtr metrics, uint fontType, IntPtr parameter);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetDC(IntPtr window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(IntPtr window, IntPtr dc);

    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int EnumFontFamiliesW(IntPtr dc, string? family, IntPtr callback, IntPtr parameter);
}
