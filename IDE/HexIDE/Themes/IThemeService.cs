using System;
using System.Collections.Generic;

namespace HexIDE.Themes;

/// <summary>
/// Applies and tracks the active IDE chrome theme.
/// The form designer canvas is locked to the Light variant via a ThemeVariantScope in FormEditView.axaml, and a
/// program's system colours, on the canvas and running, are the Basic provider's own keys, which no pack can set
/// (#806). The canvas's title bar still takes the pack's colours (#6155).
/// </summary>
public interface IThemeService
{
    event Action? ThemeChanged;

    string ActiveTheme { get; }
    IReadOnlyList<string> AvailableThemes { get; }

    /// <summary>Switch the IDE chrome to <paramref name="themeName"/> at runtime. No restart required.</summary>
    void Apply(string themeName);
}
