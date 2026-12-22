using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using HexIDE.Addins;

namespace HexIDE.Looks;

/// <summary>
/// Gives one of the IDE's windows a look (#7491): its control themes, in that window's own resources, where a running program,
/// the runtime's message boxes and any window not given it never read them.
/// </summary>
internal static class LookScope
{
    /// <summary>The window a look was given to, for everything inside it; null anywhere else.</summary>
    internal static readonly AttachedProperty<StyledElement?> RootProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, StyledElement?>("Root", typeof(LookScope), inherits: true);

    /// <summary>
    /// Gives <paramref name="root"/> <paramref name="look"/>. Before its content is set: a control takes its theme as it's
    /// attached and never looks again, so content already there would keep half of each look.
    /// </summary>
    internal static void Apply(ContentControl root, RegisteredLook look)
    {
        if (root.Content is not null)
            throw new InvalidOperationException("A look is given to a window before its content.");
        var themes = new ResourceDictionary();
        foreach (var (type, theme) in look.Themes)
            themes[type] = theme;
        root.Resources.MergedDictionaries.Add(themes);
        root.SetValue(RootProperty, root);
    }
}
