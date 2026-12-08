using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace HexIDE.Utils;

/// <summary>
/// Builds theme-tinted icons for C# call sites that need an <see cref="IImage"/> (dynamic
/// loaders, tab/tree/toolbox icons) rather than an in-tree <c>Path</c>. Each dispatcher shares one
/// <see cref="SolidColorBrush"/> that tracks the active theme, so every <see cref="DrawingImage"/>
/// built here re-tints live on a theme switch — no restart. Geometries are the same
/// <c>Geo.*</c> resources used by the toolbar/menu Paths (see Themes/IconGeometry.axaml).
/// </summary>
public static class IconFactory
{
    // A dispatcher owns both the mutable brush and any cached drawings that reference it (#5990).
    private static readonly ConditionalWeakTable<Dispatcher, DispatcherIcons> Icons = new();

    private static Color ResolveInk(Application app)
        => app.ActualThemeVariant == ThemeVariant.Dark
            ? Color.Parse("#D7DEEC")   // light ink on dark themes
            : Color.Parse("#3A3D42");  // dark ink on light themes

    private sealed class DispatcherIcons
    {
        // Shared, theme-tracking neutral ink. Mutating its Color re-renders every DrawingImage built
        // from it. Kept in sync with the IconInk ThemeDictionaries values used by the XAML Paths.
        public SolidColorBrush Ink { get; } = new(Color.Parse("#3A3D42"));
        private readonly Dictionary<string, IImage> _images = new();
        private Application? _wiredApplication;

        public IImage GetCached(string geometryKey)
        {
            if (!_images.TryGetValue(geometryKey, out var image))
                _images[geometryKey] = image = Build(geometryKey, Ink);
            return image;
        }

        public void EnsureWired()
        {
            // ActualThemeVariant, Resources, and the ActualThemeVariantChanged subscription are all
            // thread-affine (they VerifyAccess against the UI thread). Off that thread — e.g. a parallel
            // xUnit worker building an icon — leave the default ink and skip wiring rather than throw a
            // cross-thread exception. At runtime IconFactory is only ever called on the UI thread.
            // Why this asks the objects rather than the ambient dispatcher, written when `Ink` was static
            // (before #5990 gave each dispatcher its own):
            // Ask the OBJECTS, not the ambient dispatcher. `Dispatcher.UIThread.CheckAccess()` alone is
            // necessary and not sufficient, which cost a long hunt to establish: an AvaloniaObject captures
            // the dispatcher it was constructed under —
            //
            //     public Dispatcher Dispatcher { get; } = Dispatcher.CurrentDispatcher;
            //     public void VerifyAccess() => Dispatcher.VerifyAccess();
            //
            // — while UIThread is whichever one is current. `Ink` is static, so it outlives any single
            // dispatcher; where a process sets Avalonia up more than once (a test run with per-test
            // isolation, or any future multi-window or restart-in-process case) the two disagree, the
            // ambient guard passes, and the assignment below throws.
            //
            // Degrade to the default ink rather than take down whatever asked for an icon — which is what
            // the guard was always meant to do.
            if (Application.Current is not { } app || !app.Dispatcher.CheckAccess())
                return;

            Ink.Color = ResolveInk(app);
            if (_wiredApplication == app)
                return;

            if (_wiredApplication is { } previous)
                previous.ActualThemeVariantChanged -= OnThemeChanged;
            _wiredApplication = app;
            app.ActualThemeVariantChanged += OnThemeChanged;
        }

        private void OnThemeChanged(object? sender, EventArgs args)
        {
            if (_wiredApplication is { } app)
                Ink.Color = ResolveInk(app);
        }
    }

    private static DispatcherIcons ForCurrentDispatcher()
    {
        var icons = Icons.GetValue(Dispatcher.CurrentDispatcher, static _ => new DispatcherIcons());
        icons.EnsureWired();
        return icons;
    }

    /// <summary>Themed (neutral-ink) icon for a <c>Geo.*</c> geometry resource key.</summary>
    public static IImage Themed(string geometryKey) => Build(geometryKey, ForCurrentDispatcher().Ink);

    internal static IImage CachedThemed(string geometryKey) => ForCurrentDispatcher().GetCached(geometryKey);

    /// <summary>Icon with a fixed (non-theme) brush — for semantic colours.</summary>
    public static IImage Colored(string geometryKey, IBrush brush) => Build(geometryKey, brush);

    private static IImage Build(string geometryKey, IBrush brush)
    {
        // The resource lookup reads ActualThemeVariant (thread-affine); guard it the same way so an
        // off-UI-thread caller gets an un-themed (null-geometry) icon instead of a VerifyAccess throw.
        // Same incomplete guard as EnsureWired had, fixed the same way and for the same reason: `app`
        // remembers the dispatcher it was built under, so asking the ambient one is not enough. Without
        // this the throw simply moves two lines down from the one EnsureWired used to take.
        Geometry? geometry = null;
        if (Application.Current is { } app && app.Dispatcher.CheckAccess() &&
            app.Resources.TryGetResource(geometryKey, app.ActualThemeVariant, out var resource))
        {
            geometry = resource as Geometry;
        }

        return new DrawingImage
        {
            Drawing = new GeometryDrawing { Geometry = geometry, Brush = brush },
        };
    }
}
