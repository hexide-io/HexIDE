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
    /// Gives <paramref name="window"/> <paramref name="look"/>, before it's shown. A control takes its theme as it's attached and
    /// never looks again, so content that's already there is taken out and put back, which attaches it anew. The main window's
    /// is: it's made before the add-in that brings the look has loaded.
    /// </summary>
    internal static void Give(Window window, RegisteredLook look)
    {
        if (window.IsVisible)
            throw new InvalidOperationException("A look is given to a window before it's shown.");
        if (window.Content is not StyledElement content)
        {
            // None yet, or a view model, whose view is made when the window is shown.
            Apply(window, look);
            return;
        }

        // Held while it's out of the window, so what's bound to it, the menus among them, isn't torn down and built again.
        var held = content.IsSet(StyledElement.DataContextProperty) ? null : content;
        if (held is not null)
            held.DataContext = window.DataContext;
        window.Content = null;
        Apply(window, look);
        window.Content = content;
        held?.ClearValue(StyledElement.DataContextProperty);
    }

    /// <summary>Gives <paramref name="root"/>, whose content isn't attached yet, <paramref name="look"/>.</summary>
    internal static void Apply(ContentControl root, RegisteredLook look)
    {
        if (root.Content is StyledElement)
            throw new InvalidOperationException("A look is given to a window before its content.");
        var themes = new ResourceDictionary();
        foreach (var (type, theme) in look.Themes)
            themes[type] = theme;
        root.Resources.MergedDictionaries.Add(themes);
        root.SetValue(RootProperty, root);
    }
}
