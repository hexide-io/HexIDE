using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.VisualTree;
using HexIDE.Addins;
using HexIDE.Themes;

namespace HexIDE.Looks;

/// <summary>
/// Keeps an element, and everything inside it, in the core look whatever look its window has (#7491, <c>ide-looks</c>): what a
/// person reads to decide whether to trust something, and what says the IDE is being driven, and the form design surface.
/// </summary>
/// <remarks>
/// <para>
/// <b>A property, not a control around it,</b> so pinning moves nothing in the tree: no automation path changes, and a single menu
/// item can be pinned.
/// </para>
/// <para>
/// <b>How it holds.</b> An element's own resources are read before its window's, so it carries the core's theme for every type a
/// look may style, an opened menu's or popup's contents included. What a look's theme hands down by inheritance, a font or a text
/// colour set on a control around it, is put back to the window's own.
/// </para>
/// <para>
/// <b>Its colours, too, unless the theme is HexIDE's.</b> A theme from anyone else can make the words and what's behind them one
/// colour, so under one a pinned element uses HexIDE's own light or dark colours, its background included (#7825,
/// <see cref="TrustColours"/>). The form design surface opts out: its colours are the form's.
/// </para>
/// <para>
/// <b>What it can't hold</b> is the room it's given: a look's template for a control around it could leave it none. The test that
/// opens each pinned surface under a look checks that it's shown.
/// </para>
/// </remarks>
public static class CoreLook
{
    /// <summary>Whether the element keeps the core look. Set before it's shown, and never taken back.</summary>
    public static readonly AttachedProperty<bool> PinnedProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, bool>("Pinned", typeof(CoreLook));

    /// <summary>
    /// Whether the element tells the person that something is driving the IDE, or stops it. Such an element is pinned, and a test
    /// finds each by this.
    /// </summary>
    internal static readonly AttachedProperty<bool> IndicatorProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, bool>("Indicator", typeof(CoreLook));

    /// <summary>
    /// Whether a pinned element takes any theme's colours all the same, as the form design surface does. Nothing a person decides
    /// trust from may.
    /// </summary>
    public static readonly AttachedProperty<bool> FollowsThemeProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, bool>("FollowsTheme", typeof(CoreLook));

    // What's painted behind a pinned element that can't paint its own background: an element inside it that fills it.
    private static readonly AttachedProperty<StyledElement?> BackdropProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, StyledElement?>("Backdrop", typeof(CoreLook));

    // HexIDE's own colours, found in the active theme when it isn't HexIDE's, and what was done here with them.
    private static readonly AttachedProperty<TrustColours?> ColoursProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, TrustColours?>("Colours", typeof(CoreLook));

    private static readonly AttachedProperty<ColoursInUse?> InUseProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, ColoursInUse?>("InUse", typeof(CoreLook));

    private sealed record ColoursInUse(TrustColours Colours, ResourceDictionary Resources, IDisposable?[] Values);

    // The core's themes this element was given, so attaching can tell whether they're still there.
    private static readonly AttachedProperty<ResourceDictionary?> ThemesProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, ResourceDictionary?>("Themes", typeof(CoreLook));

    private static readonly AttachedProperty<IDisposable[]?> TextProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, IDisposable[]?>("Text", typeof(CoreLook));

    // The text properties an element inherits, so a theme on any control around it sets them here too.
    private static readonly AvaloniaProperty[] InheritedText =
    [
        TextElement.FontFamilyProperty, TextElement.FontSizeProperty, TextElement.FontStyleProperty, TextElement.FontWeightProperty,
        TextElement.FontStretchProperty, TextElement.ForegroundProperty,
    ];

    static CoreLook()
    {
        PinnedProperty.Changed.AddClassHandler<StyledElement>((element, change) =>
        {
            if (change.NewValue is true)
                Pin(element);
        });
        ColoursProperty.Changed.AddClassHandler<StyledElement>((element, _) => UseColours(element));
        // After the control's own handler, which draws the ring.
        InputElement.GotFocusEvent.AddClassHandler<Control>((control, e) =>
        {
            if (ReferenceEquals(e.Source, control)
                && control.GetSelfAndLogicalAncestors().OfType<StyledElement>().Select(element => element.GetValue(InUseProperty))
                    .FirstOrDefault(used => used is not null) is { } used)
                ColourRings(control, used.Colours);
        }, handledEventsToo: true);
    }

    public static bool GetPinned(StyledElement element) => element.GetValue(PinnedProperty);

    public static void SetPinned(StyledElement element, bool value) => element.SetValue(PinnedProperty, value);

    public static bool GetFollowsTheme(StyledElement element) => element.GetValue(FollowsThemeProperty);

    public static void SetFollowsTheme(StyledElement element, bool value) => element.SetValue(FollowsThemeProperty, value);

    /// <summary>
    /// Whether HexIDE's colour can be put behind <paramref name="element"/>. A check box, say, fills only its box with its own.
    /// </summary>
    internal static bool CanPaint(StyledElement element) =>
        element is Panel or Border or UserControl or MenuItem || element.GetValue(BackdropProperty) is not null;

    /// <summary>Pins <paramref name="element"/> and marks it as one that tells the person something is driving the IDE.</summary>
    /// <param name="element">The element.</param>
    /// <param name="backdrop">What inside it fills it, when it has no background of its own to paint.</param>
    internal static void SetIndicator(StyledElement element, StyledElement? backdrop = null)
    {
        SetPinned(element, true);
        element.SetValue(BackdropProperty, backdrop);
        element.SetValue(IndicatorProperty, true);
    }

    private static void Pin(StyledElement element)
    {
        // Its controls took their themes as they were attached and won't look again, so a late pin would hold nothing.
        if (((ILogical)element).IsAttachedToLogicalTree)
            throw new InvalidOperationException($"{element.GetType().Name} is pinned to the core look after it was shown.");
        var themes = CoreThemes();
        element.SetValue(ThemesProperty, themes);
        element.Resources.MergedDictionaries.Add(themes);
        element.AttachedToLogicalTree += OnAttached;
        element.DetachedFromLogicalTree += OnDetached;
        // Found when it's attached, and again whenever the theme changes.
        element.Bind(ColoursProperty, element.GetResourceObservable(TrustColours.Key));
    }

    private static void UseColours(StyledElement element)
    {
        var colours = GetFollowsTheme(element) ? null : element.GetValue(ColoursProperty);
        var before = element.GetValue(InUseProperty);
        if (ReferenceEquals(before?.Colours, colours))
            return;
        if (before is not null)
        {
            element.Resources.MergedDictionaries.Remove(before.Resources);
            foreach (var value in before.Values)
                value?.Dispose();
        }
        if (element is Visual visual)
            ColourRings(visual, colours);
        if (colours is null)
        {
            element.ClearValue(InUseProperty);
            return;
        }

        var resources = Dictionary(colours);
        element.Resources.MergedDictionaries.Add(resources);
        // As a style sets them, so a menu item under the pointer still changes, and to HexIDE's own highlight.
        var painted = element.GetValue(BackdropProperty) ?? element;
        element.SetValue(InUseProperty, new ColoursInUse(colours, resources,
        [
            element.SetValue(TextElement.ForegroundProperty, colours.Foreground, BindingPriority.Style),
            CanPaint(element) ? painted.SetValue(Border.BackgroundProperty, colours.Background, BindingPriority.Style) : null,
        ]));
    }

    // A focus ring is drawn in its window's adorner layer, so it looks for its colours there and not at what it rings. A theme
    // could otherwise hide which button of a trust question Enter presses, or paint over the button's edge.
    private static void ColourRings(Visual within, TrustColours? colours)
    {
        if (AdornerLayer.GetAdornerLayer(within) is not { } layer)
            return;
        foreach (var ring in layer.Children)
            if (AdornerLayer.GetAdornedElement(ring) is { } ringed && (ReferenceEquals(ringed, within) || within.IsVisualAncestorOf(ringed)))
                ring.Resources = colours is null ? new ResourceDictionary() : Dictionary(colours);
    }

    // One for each element, since a dictionary belongs to the element it's given to.
    private static ResourceDictionary Dictionary(TrustColours colours)
    {
        var resources = new ResourceDictionary();
        foreach (var (key, value) in colours.Resources)
            resources[key] = value;
        return resources;
    }

    private static void OnAttached(object? sender, LogicalTreeAttachmentEventArgs e)
    {
        var element = (StyledElement)sender!;
        // Markup that gives an element a whole new Resources drops what was put in the old one. This runs before its contents
        // are attached, in time for them.
        if (element.GetValue(ThemesProperty) is { } themes && !element.Resources.MergedDictionaries.Contains(themes))
            element.Resources.MergedDictionaries.Add(themes);
        if (element.GetValue(InUseProperty) is { Resources: { } colours } && !element.Resources.MergedDictionaries.Contains(colours))
            element.Resources.MergedDictionaries.Add(colours);

        if (element.GetValue(LookScope.RootProperty) is not { } root || ReferenceEquals(root, element))
            return;
        // Bound, since the window's text colour changes with the colour theme.
        element.SetValue(TextProperty, InheritedText.Where(property => !element.IsSet(property))
            .Select(property => element.Bind(property, root.GetObservable(property), BindingPriority.Style)).ToArray());
    }

    private static void OnDetached(object? sender, LogicalTreeAttachmentEventArgs e)
    {
        var element = (StyledElement)sender!;
        foreach (var binding in element.GetValue(TextProperty) ?? [])
            binding.Dispose();
        element.ClearValue(TextProperty);
    }

    /// <summary>
    /// The core look's theme for every type a look may style. Where the core has none, as for a scroll bar's <c>Thumb</c> outside
    /// its bar, an empty one: with nothing here the search would go on to the look's.
    /// </summary>
    private static ResourceDictionary CoreThemes()
    {
        var themes = new ResourceDictionary();
        if (Application.Current is not { } app)
            return themes;
        foreach (var type in LookRules.ThemeTypes)
            themes[type] = app.TryGetResource(type, app.ActualThemeVariant, out var found) && found is ControlTheme core ? core : new ControlTheme(type);
        return themes;
    }
}
