using System;
using System.Collections.Concurrent;
using Avalonia.Media;

namespace HexIDE.Runtime.BuiltinTypes;

public static class VBFontExtensions
{
    internal static bool IsPlainDefault(this VBFont font) =>
        font is { Weight: VBFont.NormalWeight, Italic: false, Underline: false, Strikethrough: false, Charset: 0 }
        && string.Equals(font.FontFamilyName, VBFont.Default.FontFamilyName, StringComparison.OrdinalIgnoreCase)
        && font.Size == VBFont.Default.Size;

    public static FontFamily ToFontFamily(this VBFont font) =>
        // The family the form names, installed on this machine, as VB6 draws it: Courier New, Times New Roman,
        // Wingdings. It used to be looked up only in the bundled collection, which holds no fonts, so every form drew in
        // one sans serif (#1132).
        //
        // An installed family is named alone. In the list below, Marlett was passed over for the platform's default
        // face, which has none of its glyphs, though Marlett by itself resolves (#1133).
        //
        // Otherwise the bundled collection, for a substitute shipped there; then the libre Liberation Sans (SIL OFL);
        // then the platform's default sans serif. VB6's default, MS Sans Serif, is proprietary, is not redistributed,
        // and as a bitmap font is not one the renderer draws, so a form on it still falls through.
        IsInstalled(font.FontFamilyName)
            ? new FontFamily(font.FontFamilyName)
            : new FontFamily($"{font.FontFamilyName}, fonts:App#{font.FontFamilyName}, Liberation Sans");

    private static readonly ConcurrentDictionary<string, bool> Installed = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether this machine has a font of exactly this family. A platform may answer a family it lacks with a substitute,
    /// so the family found must be the one asked for.
    /// </summary>
    /// <remarks>
    /// The NULs are removed because Avalonia reads a symbol font's name a byte at a time: Wingdings comes back as
    /// "\0W\0i\0n...", its UTF-16 name read as single bytes. A comparison as it stands never matches a symbol font.
    /// </remarks>
    public static bool IsInstalled(string? family) =>
        !string.IsNullOrEmpty(family) && Installed.GetOrAdd(family, name =>
            FontManager.Current.TryGetGlyphTypeface(new Typeface(name), out var typeface)
            && string.Equals(typeface.FamilyName.Replace("\0", ""), name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Whether a program's FontName could name this family here: installed, or one of the Windows text fonts vb6.exe
    /// takes by name (#1141). set_control_property takes such a face from text even when its name ends in a number or a
    /// style word, as Wingdings 2 and MS Shell Dlg 2 do (#1311).
    /// </summary>
    public static bool IsNameable(string? family) =>
        !string.IsNullOrEmpty(family) && AvaloniaInterop.FontMembers.Takes(family);

    public static FontWeight ToFontWeight(this VBFont font) =>
        font.Bold ? FontWeight.Bold : FontWeight.Normal;

    public static FontStyle ToFontStyle(this VBFont font) =>
        font.Italic ? FontStyle.Italic : FontStyle.Normal;

    /// <summary>
    /// The size to draw at, in device-independent pixels. A VB6 size is in points, and Avalonia's FontSize is in pixels at
    /// 96 to the inch, so 12 points draw at 16. Handing the points straight over drew every VB6 font a quarter too small
    /// (#910).
    /// </summary>
    public static double ToFontSize(this VBFont font) => font.Size * 96.0 / 72.0;
}
