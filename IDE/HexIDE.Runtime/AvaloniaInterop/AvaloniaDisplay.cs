using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Media;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// The <c>Screen</c> object's host on the desktop (#2431): the primary screen of the top level the program's windows belong to,
/// in device-independent pixels, and the font families GDI lists on Windows or Avalonia lists elsewhere.
/// </summary>
public sealed partial class AvaloniaDisplay(Func<TopLevel?> topLevel) : IVbDisplay
{
    private IReadOnlyList<string>? fonts;

    public Avalonia.Size Size => topLevel()?.Screens?.Primary is { } primary
        ? primary.Bounds.Size.ToSize(primary.Scaling)
        : throw new NotImplementedException("There is no screen for the Screen object to describe (#2431)");

    public IReadOnlyList<string> Fonts => fonts ??= OperatingSystem.IsWindows()
        ? EnumerateWindowsFonts()
        : [.. FontManager.Current.SystemFonts.Select(family => family.Name)];

    private static string[] EnumerateWindowsFonts()
    {
        var dc = GetDC(IntPtr.Zero);
        if (dc == IntPtr.Zero)
            throw new Win32Exception();

        try
        {
            var names = new List<string>();
            FontCallback callback = (font, _, _, _) =>
            {
                // ENUMLOGFONTW starts with LOGFONTW, whose lfFaceName follows five LONGs and eight BYTEs.
                const int faceNameOffset = 5 * sizeof(int) + 8;
                const int faceNameLength = 32;
                var name = Marshal.PtrToStringUni(font + faceNameOffset, faceNameLength)!;
                var terminator = name.IndexOf('\0');
                names.Add(terminator < 0 ? name : name[..terminator]);
                return 1;
            };

            // VB6 follows this enumeration's order, including raster and @ names (#6818, docs/vb6-fidelity-oracle/the-screen-object.md).
            EnumFontFamiliesW(dc, null, Marshal.GetFunctionPointerForDelegate(callback), IntPtr.Zero);
            GC.KeepAlive(callback);
            return names.ToArray();
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, dc);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int FontCallback(IntPtr font, IntPtr metrics, uint fontType, IntPtr parameter);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial IntPtr GetDC(IntPtr window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(IntPtr window, IntPtr dc);

    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int EnumFontFamiliesW(IntPtr dc, string? family, IntPtr callback, IntPtr parameter);
}
