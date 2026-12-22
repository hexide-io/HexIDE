using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using HexIDE.Addins;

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
    }

    public static bool GetPinned(StyledElement element) => element.GetValue(PinnedProperty);

    public static void SetPinned(StyledElement element, bool value) => element.SetValue(PinnedProperty, value);

    /// <summary>Pins <paramref name="element"/> and marks it as one that tells the person something is driving the IDE.</summary>
    internal static void SetIndicator(StyledElement element)
    {
        SetPinned(element, true);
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
    }

    private static void OnAttached(object? sender, LogicalTreeAttachmentEventArgs e)
    {
        var element = (StyledElement)sender!;
        // Markup that gives an element a whole new Resources drops what was put in the old one. This runs before its contents
        // are attached, in time for them.
        if (element.GetValue(ThemesProperty) is { } themes && !element.Resources.MergedDictionaries.Contains(themes))
            element.Resources.MergedDictionaries.Add(themes);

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
