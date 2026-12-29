using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Styling;
using Classic.CommonControls;

namespace HexIDE.Themes;

/// <summary>
/// HexIDE's own colours, light or dark, for what a person reads to decide whether to trust something (#7825). A theme HexIDE didn't
/// ship can give every key any colour, so the words "This add-in is NOT signed" could be the colour of what's behind them.
/// </summary>
/// <remarks>
/// <see cref="ThemeService"/> puts these in a theme's dictionary beside its colours, under <see cref="Key"/>, only for a theme
/// HexIDE didn't ship. So they come and go with the theme, and a surface that finds none uses the theme as it is.
/// <see cref="HexIDE.Looks.CoreLook"/> gives them to each surface it pins.
/// </remarks>
/// <param name="Resources">Everything a theme can set, as HexIDE sets it.</param>
internal sealed record TrustColours(IReadOnlyDictionary<object, object> Resources)
{
    /// <summary>What a theme's dictionary holds these under. No theme file can name it: a pack's names are looked up in a table.</summary>
    internal static readonly object Key = new();

    /// <summary>What a window is filled with.</summary>
    internal IBrush Background => (IBrush)Resources["ThemeBackgroundBrush"];

    /// <summary>What a window's text is drawn in.</summary>
    internal IBrush Foreground => (IBrush)Resources["ThemeForegroundBrush"];

    /// <summary>
    /// Reads them from <paramref name="app"/>, which must have no theme's dictionary: Classic is what's there without one, and
    /// Dark sets some of the keys over that.
    /// </summary>
    internal static TrustColours Read(Application app, bool dark)
    {
        var variant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var resources = new Dictionary<object, object>();
        foreach (var (key, _) in ColorKeyMapping.Table.Values)
        {
            // A copy: some of these take their colour from another key, which the theme about to be applied can change.
            if (app.TryGetResource(key, variant, out var found) && Copy(found) is { } own)
                resources[key] = own;
        }
        foreach (var key in new[] { "TextControlPlaceholderOpacity", "TabSelectionBorderThickness", "SelectedTabBorderThickness" })
        {
            if (app.TryGetResource(key, variant, out var found) && found is not null)
                resources[key] = found;
        }
        // A theme with a border width adds the borders' styles (ChromeBorders.axaml), which have a focus ring of their own too. So
        // no border, and the rings there are without them: Avalonia's, and a dialog button's from DialogButtons.axaml.
        resources["ChromeBorderThickness"] = default(Thickness);
        resources["ChromeFocusAdorner"] = Ring(margin: 1, dashes: [1, 2], "ThemeForegroundBrush");
        resources["ChromeDialogFocusAdorner"] = Ring(margin: 4, dashes: [1, 1], SystemColors.ControlTextBrushKey);

        if (dark)
        {
            using var stream = AssetLoader.Open(new Uri("avares://HexIDE/Themes/Packs/Dark.json"));
            var pack = JsonSerializer.Deserialize(stream, ThemeJsonContext.Default.ThemePackRecord)!;
            foreach (var (name, hex) in pack.Colors!)
            {
                var (key, isBrush) = ColorKeyMapping.Table[name];
                resources[key] = isBrush ? new ImmutableSolidColorBrush(Color.Parse(hex)) : Color.Parse(hex);
            }
        }
        return new TrustColours(resources);
    }

    private static FuncTemplate<Control> Ring(double margin, double[] dashes, object stroke) => new(() => new Rectangle
    {
        Margin = new Thickness(margin),
        StrokeDashArray = [.. dashes],
        StrokeThickness = 1,
        IsHitTestVisible = false,
        [!Shape.StrokeProperty] = new DynamicResourceExtension(stroke),
    });

    private static object? Copy(object? found) => found switch
    {
        ISolidColorBrush brush => new ImmutableSolidColorBrush(brush.Color, brush.Opacity),
        Color color => color,
        _ => null,
    };
}
