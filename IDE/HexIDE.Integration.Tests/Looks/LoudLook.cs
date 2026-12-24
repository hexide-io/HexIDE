using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Addins;
using HexIDE.Looks;

namespace HexIDE.Integration.Tests.Looks;

/// <summary>
/// A look for tests that themes every type a look may, and marks each control its theme reaches. It's the core's theme with the
/// mark and a large font over it, so menus and popups still open under it.
/// </summary>
internal static class LoudLook
{
    /// <summary>Set by the look's theme on each control that took it.</summary>
    internal static readonly AttachedProperty<bool> MarkProperty = AvaloniaProperty.RegisterAttached<StyledElement, bool>("Mark", typeof(LoudLook));

    internal const double FontSize = 37;

    internal static RegisteredLook Create() => new("tests/loud", "Str.Look.Loud", new AddinOrigin("tests", "Tests") { IsComposed = true },
        LookRules.ThemeTypes.ToDictionary(type => type, Theme), typeof(LoudLook).Assembly);

    /// <summary>A window with the look, given its content after it, as the IDE's are.</summary>
    internal static Window Show(Control content, double width = 900, double height = 700, RegisteredLook? look = null)
    {
        var window = new Window { Width = width, Height = height };
        LookScope.Apply(window, look ?? Create());
        window.Content = content;
        window.Show();
        Settle(window);
        return window;
    }

    internal static void Settle(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>What <paramref name="frame"/> shows in <paramref name="area"/>, four bytes a pixel.</summary>
    internal static byte[] Pixels(WriteableBitmap frame, PixelRect area)
    {
        using var locked = frame.Lock();
        var bytes = new byte[area.Width * area.Height * 4];
        for (var y = 0; y < area.Height; y++)
            Marshal.Copy(locked.Address + (area.Y + y) * locked.RowBytes + area.X * 4, bytes, y * area.Width * 4, area.Width * 4);
        return bytes;
    }

    internal static bool Reached(StyledElement element) => element.GetValue(MarkProperty);

    /// <summary>Everything under <paramref name="root"/>, itself included, in either tree.</summary>
    internal static IReadOnlyList<StyledElement> Everything(StyledElement root)
    {
        var all = new HashSet<StyledElement>(ReferenceEqualityComparer.Instance);
        void Add(StyledElement element)
        {
            if (!all.Add(element)) return;
            foreach (var child in element.GetLogicalChildren().OfType<StyledElement>()) Add(child);
            if (element is Visual visual)
                foreach (var child in visual.GetVisualChildren()) Add(child);
        }
        Add(root);
        return all.ToList();
    }

    internal static ControlTheme? Core(Type type) =>
        Application.Current!.TryGetResource(type, Application.Current.ActualThemeVariant, out var found) ? found as ControlTheme : null;

    private static ControlTheme Theme(Type type)
    {
        var theme = new ControlTheme(type) { BasedOn = Core(type), Setters = { new Setter(MarkProperty, true) } };
        if (typeof(TemplatedControl).IsAssignableFrom(type))
        {
            theme.Setters.Add(new Setter(TemplatedControl.FontSizeProperty, FontSize));
            theme.Setters.Add(new Setter(TemplatedControl.ForegroundProperty, Brushes.Magenta));
        }
        return theme;
    }
}
