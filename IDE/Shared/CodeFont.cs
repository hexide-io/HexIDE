using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using HexIDE.IDE;

namespace HexIDE.Shared;

/// <summary>
/// The fixed-width fonts for code, and for text that's compared letter by letter. A view takes one from here and names none itself: a list that a view had
/// was right on Windows and drew in a proportional font on Linux (#8479). Compiled into the IDE and AI Chat, and internal in each.
/// </summary>
internal static class CodeFont
{
    /// <summary>What the code window has until somebody chooses a font: Courier New where it's installed.</summary>
    public static FontFamily Code => field ??= Of(SettingsDefaults.EditorFontFamily);

    /// <summary>For files, fingerprints and messages: Consolas where it's installed.</summary>
    public static FontFamily Text => field ??= Of("Consolas," + SettingsDefaults.EditorFontFamily);

    private static readonly Lazy<string?> systems = new(() => FindSystems(FontManager.Current.SystemFonts.Select(family => family.Name), FixedWidth));

    /// <summary>The family for a list as somebody writes it, in which "Monospace" is the system's own fixed-width font.</summary>
    /// <remarks>
    /// Avalonia takes a font from a list only if the font's own name has the listed name in it. On Linux "Monospace" is no font's name: the system answers it
    /// with the font that the person or the distribution chose. So the list passed over that font, and ended in the proportional default font.
    /// </remarks>
    public static FontFamily Of(string names) =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? new(names) : new(WithSystems(names, () => systems.Value));

    internal static string WithSystems(string names, Func<string?> systems) =>
        string.Join(",", names.Split(',').Select(name => name.Trim().Equals("Monospace", StringComparison.OrdinalIgnoreCase) ? systems() ?? name : name));

    // The one that the system names. It names none where a machine has only a font that nobody told it about, such as Ubuntu Sans Mono, and then it's the first one
    // that's installed. Each has to be opened for that, so those that say "Mono" come first.
    internal static string? FindSystems(IEnumerable<string> installed, Func<string, string?> fixedWidth) =>
        fixedWidth("Monospace") ?? installed.OrderByDescending(name => name.Contains("Mono", StringComparison.Ordinal)).Select(fixedWidth).FirstOrDefault(name => name is not null);

    /// <summary>The name of the font that the system answers with, if its letters all have one width.</summary>
    internal static string? FixedWidth(string name)
    {
        return FontManager.Current.SystemFonts.TryGetGlyphTypeface(name, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal, out var face)
            && Width('i') is { } narrow && narrow == Width('M') && narrow == Width('0') ? face.FamilyName : null;

        ushort? Width(char letter) =>
            face.CharacterToGlyphMap.TryGetGlyph(letter, out var glyph) && face.TryGetHorizontalGlyphAdvance(glyph, out var width) && width > 0 ? width : null;
    }
}
