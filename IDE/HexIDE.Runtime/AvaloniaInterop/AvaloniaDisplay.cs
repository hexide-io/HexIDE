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

    // Every face GDI has, with each charset it's listed with, read once for FontName, which takes any of them (#6968).
    private static readonly Lazy<Dictionary<string, (string Name, List<int> Charsets)>> WindowsFaces = new(EnumerateWindowsCharsets);

    public Avalonia.Size Size => PrimarySize(topLevel())
        ?? throw new NotImplementedException("There is no screen for the Screen object to describe (#2431)");

    internal static Avalonia.Size? PrimarySize(TopLevel? topLevel) => topLevel?.Screens?.Primary is { } primary
        ? primary.Bounds.Size.ToSize(primary.Scaling) : null;

    public IReadOnlyList<string> Fonts => fonts ??= OperatingSystem.IsWindows()
        ? [.. EnumerateWindowsFonts().Select(face => face.Name)]
        : [.. FontManager.Current.SystemFonts.Select(family => family.Name)];

    /// <summary>
    /// On Windows, the face GDI has under <paramref name="name"/>, in GDI's spelling, with the charset FontName gives it;
    /// null elsewhere, and for a name GDI doesn't have.
    /// </summary>
    /// <remarks>
    /// vb6.exe, from Charset 0, kept 0 for a face GDI also lists with 0, as the @ faces and Segoe UI Light are, and set the
    /// charset a face is listed with where 0 isn't among them: 238 for Arial CE, 204 for Arial CYR, 161 for Arial Greek and
    /// 2 for Symbol and Wingdings (#6968). A face listed with several charsets and not 0 is unmeasured, and takes the first.
    /// </remarks>
    internal static (string Name, int Charset)? WindowsFace(string name) =>
        OperatingSystem.IsWindows() && WindowsFaces.Value.TryGetValue(name, out var face)
            ? (face.Name, face.Charsets.Contains(0) ? 0 : face.Charsets[0])
            : null;

    // EnumFontFamiliesExW lists each face with every charset it has, and EnumFontFamiliesW, Screen.Fonts' list, adds the
    // charset aliases such as Arial CE, which the first lists only as Arial in charset 238.
    private static Dictionary<string, (string Name, List<int> Charsets)> EnumerateWindowsCharsets()
    {
        var faces = new Dictionary<string, (string Name, List<int> Charsets)>(StringComparer.OrdinalIgnoreCase);
        var dc = GetDC(IntPtr.Zero);
        if (dc == IntPtr.Zero)
            throw new Win32Exception();

        // A LOGFONTW of zeros but lfCharSet, DEFAULT_CHARSET, which with no face name asks for every face in every charset.
        var logFont = Marshal.AllocHGlobal(LogFontSize);
        try
        {
            for (var i = 0; i < LogFontSize; i++)
                Marshal.WriteByte(logFont, i, 0);
            Marshal.WriteByte(logFont, CharsetOffset, DefaultCharset);
            FontCallback callback = (font, _, _, _) =>
            {
                var name = FaceName(font);
                if (!faces.TryGetValue(name, out var face))
                    faces[name] = face = (name, []);
                face.Charsets.Add(Marshal.ReadByte(font + CharsetOffset));
                return 1;
            };
            EnumFontFamiliesExW(dc, logFont, Marshal.GetFunctionPointerForDelegate(callback), IntPtr.Zero, 0);
            GC.KeepAlive(callback);
            foreach (var (name, charset) in EnumerateWindowsFonts())
                faces.TryAdd(name, (name, [charset]));
            return faces;
        }
        finally
        {
            Marshal.FreeHGlobal(logFont);
            ReleaseDC(IntPtr.Zero, dc);
        }
    }

    // LOGFONTW: five LONGs, eight BYTEs of which lfCharSet is the fourth, then a 32-character lfFaceName.
    private const int CharsetOffset = 5 * sizeof(int) + 3;
    private const int FaceNameOffset = 5 * sizeof(int) + 8;
    private const int FaceNameLength = 32;
    private const int LogFontSize = FaceNameOffset + FaceNameLength * sizeof(char);
    private const byte DefaultCharset = 1;

    // ENUMLOGFONTW and ENUMLOGFONTEXW both start with a LOGFONTW.
    private static string FaceName(IntPtr font)
    {
        var name = Marshal.PtrToStringUni(font + FaceNameOffset, FaceNameLength)!;
        var terminator = name.IndexOf('\0');
        return terminator < 0 ? name : name[..terminator];
    }

    private static (string Name, int Charset)[] EnumerateWindowsFonts()
    {
        var dc = GetDC(IntPtr.Zero);
        if (dc == IntPtr.Zero)
            throw new Win32Exception();

        try
        {
            var faces = new List<(string Name, int Charset)>();
            FontCallback callback = (font, _, _, _) =>
            {
                faces.Add((FaceName(font), Marshal.ReadByte(font + CharsetOffset)));
                return 1;
            };

            // VB6 follows this enumeration's order, including raster and @ names (#6818, docs/vb6-fidelity-oracle/the-screen-object.md).
            EnumFontFamiliesW(dc, null, Marshal.GetFunctionPointerForDelegate(callback), IntPtr.Zero);
            GC.KeepAlive(callback);
            return faces.ToArray();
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

    [LibraryImport("gdi32.dll")]
    private static partial int EnumFontFamiliesExW(IntPtr dc, IntPtr logFont, IntPtr callback, IntPtr parameter, uint flags);
}
