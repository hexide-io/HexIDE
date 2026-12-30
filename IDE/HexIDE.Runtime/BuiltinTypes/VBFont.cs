using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Avalonia.Media;

namespace HexIDE.Runtime.BuiltinTypes;

public static class VBFontExtensions
{
    internal static bool IsPlainDefault(this VBFont font) =>
        font is { Weight: VBFont.NormalWeight, Italic: false, Underline: false, Strikethrough: false, Charset: 0 }
        && string.Equals(font.FontFamilyName, VBFont.Default.FontFamilyName, StringComparison.OrdinalIgnoreCase)
        && font.Size == VBFont.Default.Size;

    public static FontFamily ToFontFamily(this VBFont font)
    {
        // The family the form names, installed on this machine, as VB6 draws it: Courier New, Times New Roman,
        // Wingdings. It used to be looked up only in the bundled collection, which holds no fonts, so every form drew in
        // one sans serif (#1132).
        //
        // An installed family is named alone. In the list below, Marlett was passed over for the platform's default
        // face, which has none of its glyphs, though Marlett by itself resolves (#1133).
        //
        // VB6's default, MS Sans Serif, is proprietary, is not redistributed, and as a bitmap font is not one the
        // renderer draws. Microsoft Sans Serif has matching GDI measurements in the #5017 probe. Use it and the
        // Windows alias substitutes when installed.
        // Otherwise the bundled collection, for a substitute shipped there; then the libre Liberation Sans (SIL OFL);
        // then the platform's default sans serif.
        var name = font.FontFamilyName;
        var isMicrosofts = MicrosoftSansSerif.Equals(name, StringComparison.OrdinalIgnoreCase);
        if (IsInstalled(name) && !(isMicrosofts && IsOnlyPlain(name, font))) return new FontFamily(name);
        return InstalledSubstitute(name) is { } substitute && !IsOnlyPlain(substitute, font)
            ? new FontFamily(substitute) : FallbackFamily(isMicrosofts ? VBFont.Default.FontFamilyName : name);
    }

    private const string MicrosoftSansSerif = "Microsoft Sans Serif";

    // macOS has Microsoft Sans Serif in its plain face only. It says that a bold or a slanted one was made from it, and draws the plain one
    // (measured on a Mac, #5017). The platform's own sans serif has both. Windows has only the plain face too, and draws a made one well.
    private static bool IsOnlyPlain(string family, VBFont font) => OperatingSystem.IsMacOS() && (font.Bold || font.Italic)
        && FontManager.Current.TryGetGlyphTypeface(new Typeface(family, font.ToFontStyle(), font.ToFontWeight()), out var face)
        && face.FontSimulations != FontSimulations.None;

    internal static FontFamily FallbackFamily(string name) =>
        new(NamesASource(name) ? "Liberation Sans" : $"{name}, fonts:App#{name}, Liberation Sans");

    // Avalonia reads a#b as the font b out of the source a. It throws for some sources as soon as it's asked (/x#b), and for others while it draws,
    // which ends the program (#9242). VB6's fonts have no sources, so a name with a # in it is only the name of a font that's missing.
    private static bool NamesASource(string name) => name.Contains('#');

    internal static string? InstalledSubstitute(string? name)
    {
        var substitute = name?.ToUpperInvariant() switch
        {
            "MS SANS SERIF" or "HELV" or "MS SHELL DLG" => MicrosoftSansSerif,
            "MS SHELL DLG 2" => "Tahoma",
            _ => null
        };
        return IsInstalled(substitute) ? substitute : null;
    }

    // By font manager, because a test has one of its own: a face it's asked for in bold first has to be asked for plain before that.
    private static readonly ConditionalWeakTable<FontManager, ConcurrentDictionary<string, bool>> Installed = [];

    /// <summary>
    /// Whether this machine has a font of exactly this family. A platform may answer a family it lacks with a substitute,
    /// so the family found must be the one asked for.
    /// </summary>
    /// <remarks>
    /// The NULs are removed because Avalonia reads a symbol font's name a byte at a time: Wingdings comes back as
    /// "\0W\0i\0n...", its UTF-16 name read as single bytes. A comparison as it stands never matches a symbol font.
    /// </remarks>
    public static bool IsInstalled(string? family) =>
        !string.IsNullOrEmpty(family) && !NamesASource(family) && Installed.GetValue(FontManager.Current, static _ => new(StringComparer.OrdinalIgnoreCase)).GetOrAdd(family, name =>
            FontManager.Current.TryGetGlyphTypeface(new Typeface(name), out var typeface)
            && string.Equals(typeface.FamilyName.Replace("\0", ""), name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The family of a name taken as it stands, from an RTF text or a cell. One that Avalonia would look for in a source is a missing font's (#9242).
    /// </summary>
    internal static FontFamily Named(string? name) =>
        string.IsNullOrWhiteSpace(name) || NamesASource(name) ? FontFamily.Default : new FontFamily(name);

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
