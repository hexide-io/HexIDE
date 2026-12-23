using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using HexIDE.Chrome;
using HexIDE.Themes;

namespace HexIDE.Addins;

/// <summary>
/// What a look's control themes may style and set (#7491, <c>ide-looks</c>): two allowlists HexIDE's source keeps, and the
/// check that reads every setter against them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Anything not recognised is refused.</b> A theme keyed on <c>Button</c> reaches every button in the IDE, so a setter that
/// hid, disabled or retargeted one would do it everywhere. The check reads each theme's setters, its nested styles', and those
/// of any theme it's based on or hands to its items.
/// </para>
/// <para>
/// <b>Nothing drawn is a fault too.</b> A theme for a type replaces the core's whole, so one with no template would leave every
/// control of that type blank, as transparent text would. Each is refused.
/// </para>
/// <para>
/// <b>The core's own theme for the same type is the one base a look isn't answerable for.</b> What it sets is what the core look
/// sets already, a text box's Cut, Copy and Paste menu among it, which a look can't set and shouldn't lose. It's known by
/// reference, so nothing else passes for it, and only the look's own setters over it are read.
/// </para>
/// <para>
/// <b><see cref="Bevel"/> is held tighter,</b> because it isn't a control with a template: it frames the menu, the toolbars and
/// the status bar. A theme for it reaches those frames, so it may set only its edges' colours. A template may still use one, and
/// set what it likes on that one.
/// </para>
/// <para>
/// <b>Its limit.</b> A template is compiled code, and what its parts do can't be read here. The trust surfaces keep the core
/// look for that reason, whatever this check passes.
/// </para>
/// </remarks>
internal static partial class LookRules
{
    /// <summary>
    /// Whether <paramref name="text"/> has the shape of a look's id: its owner's id and a name of its own, as
    /// <c>hexide.basic/retro</c>. The one check for registering a look, for a profile's or a person's setting, and for showing it.
    /// </summary>
    internal static bool IsLookId(string? text) => text is { Length: <= 128 } && LookId().IsMatch(text);

    [GeneratedRegex(@"\A[a-z0-9]+([.-][a-z0-9]+)*/[a-z0-9]+([.-][a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex LookId();

    /// <summary>
    /// The control types a look may key a theme on: the chrome's own controls. Dock's, the grid's, the colour picker's and the
    /// editor's join when a shipped look draws them (the change's tasks.md 5.3).
    /// </summary>
    internal static IReadOnlySet<Type> ThemeTypes { get; } = new HashSet<Type>
    {
        typeof(Button), typeof(RepeatButton), typeof(ToggleButton), typeof(CheckBox), typeof(RadioButton), typeof(ButtonSpinner),
        typeof(DropDownButton), typeof(SplitButton),
        typeof(Menu), typeof(MenuItem), typeof(ContextMenu), typeof(MenuFlyoutPresenter), typeof(FlyoutPresenter), typeof(Separator),
        typeof(TextBox), typeof(NumericUpDown), typeof(ComboBox), typeof(ComboBoxItem), typeof(ListBox), typeof(ListBoxItem),
        typeof(TreeView), typeof(TreeViewItem), typeof(TabControl), typeof(TabItem), typeof(TabStrip), typeof(TabStripItem),
        typeof(ScrollViewer), typeof(ScrollBar), typeof(Thumb), typeof(Expander), typeof(GridSplitter), typeof(ProgressBar),
        typeof(HeaderedContentControl), typeof(ToolTip), typeof(Bevel),
    };

    /// <summary>
    /// The properties a look's setters may set: how a control is drawn, never whether it's there, enabled, or what it does. A
    /// property a control shares with another, as <c>Background</c> is, is one property object, so a template part's is covered.
    /// </summary>
    internal static IReadOnlySet<AvaloniaProperty> SetterProperties { get; } = new HashSet<AvaloniaProperty>
    {
        TemplatedControl.TemplateProperty,
        TemplatedControl.BackgroundProperty, TemplatedControl.BorderBrushProperty, TemplatedControl.ForegroundProperty,
        Shape.FillProperty, Shape.StrokeProperty,
        TemplatedControl.BorderThicknessProperty, TemplatedControl.CornerRadiusProperty, TemplatedControl.PaddingProperty,
        TemplatedControl.FontFamilyProperty, TemplatedControl.FontSizeProperty, TemplatedControl.FontStyleProperty,
        TemplatedControl.FontWeightProperty, TemplatedControl.FontStretchProperty,
        ContentControl.HorizontalContentAlignmentProperty, ContentControl.VerticalContentAlignmentProperty,
        Layoutable.MinWidthProperty, Layoutable.MinHeightProperty,
        ItemsControl.ItemContainerThemeProperty,
        Bevel.ShapeProperty, Bevel.HighlightProperty, Bevel.LightProperty, Bevel.ShadowProperty, Bevel.DarkShadowProperty, Bevel.FrameProperty,
    };

    /// <summary>
    /// All that a theme for <see cref="Bevel"/> itself may set. The status bar, which says the IDE is being driven, sits in one:
    /// a thickness, a padding or a least size could leave it no room, <see cref="BevelShape.Line"/> takes none for its child, and
    /// a background would be painted over what's behind it.
    /// </summary>
    internal static IReadOnlySet<AvaloniaProperty> BevelSetterProperties { get; } = new HashSet<AvaloniaProperty>
    {
        Bevel.HighlightProperty, Bevel.LightProperty, Bevel.ShadowProperty, Bevel.DarkShadowProperty, Bevel.FrameProperty,
    };

    /// <summary>The colour theme's keys, which are all a setter may refer to.</summary>
    internal static IReadOnlySet<object> ColourKeys { get; } = ColorKeyMapping.Table.Values.Select(entry => entry.Key).ToHashSet();

    /// <summary>
    /// The core look's own themes for the types a look may style, and those they hand to their items, as <c>Menu</c>'s does. Read
    /// from the application, where no add-in can put a theme for a type of the framework's or the IDE's.
    /// </summary>
    internal static IReadOnlySet<ControlTheme> CoreThemes()
    {
        var themes = new HashSet<ControlTheme>(ReferenceEqualityComparer.Instance);
        if (Application.Current is not { } app)
            return themes;
        foreach (var type in ThemeTypes)
        {
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                if (app.TryGetResource(type, variant, out var found))
                    Add(found as ControlTheme);
            }
        }
        return themes;

        void Add(ControlTheme? theme)
        {
            if (theme is null || !themes.Add(theme))
                return;
            foreach (var setter in theme.Setters.OfType<Setter>())
            {
                if (setter.Property == ItemsControl.ItemContainerThemeProperty)
                    Add(setter.Value as ControlTheme);
            }
        }
    }

    /// <summary>
    /// Why a look may not hold <paramref name="theme"/> under <paramref name="key"/>, one line for each fault; none when it may.
    /// <paramref name="core"/> is <see cref="CoreThemes"/>.
    /// </summary>
    internal static IReadOnlyList<string> Refusals(Type key, ControlTheme theme, IReadOnlySet<ControlTheme> core)
    {
        var refusals = new List<string>();
        if (theme.TargetType != key)
            refusals.Add($"{Name(key)}: a theme for {(theme.TargetType is { } target ? Name(target) : "no type")}");
        CheckTheme(theme, Name(key), new Check(core, refusals, new HashSet<StyleBase>(ReferenceEqualityComparer.Instance)));
        return refusals;
    }

    /// <summary>One look's check: the core's themes, what's refused so far, and what's been read.</summary>
    private sealed record Check(IReadOnlySet<ControlTheme> Core, List<string> Refusals, HashSet<StyleBase> Seen);

    private static void CheckTheme(ControlTheme theme, string where, Check check)
    {
        var (core, refusals, seen) = check;
        if (!seen.Add(theme))
            return;
        // A bevel has no template to ask for: it draws its own edges.
        var forBevel = theme.TargetType == typeof(Bevel);
        if (!forBevel && !HasTemplate(theme, core))
            refusals.Add($"{where}: no template, so the control would draw nothing");
        var allowed = forBevel ? BevelSetterProperties : SetterProperties;
        for (var (each, at) = (theme, where); ; at += " (based on)")
        {
            CheckStyle(each, at, allowed, check);
            if (each.BasedOn is not { } basedOn)
                break;
            if (core.Contains(basedOn))
            {
                // Another type's would set on this one what the core look doesn't.
                if (basedOn.TargetType != theme.TargetType)
                    refusals.Add($"{at}: based on the core's theme for {(basedOn.TargetType is { } other ? Name(other) : "no type")}");
                break;
            }
            if (!seen.Add(basedOn))
                break;
            each = basedOn;
        }
    }

    // On the theme itself or one it's based on, never only under a nested selector, which matches only some of the time. The core's
    // theme for the type draws it in every state, as a scroll bar's does with a template for each direction, and a look can't unset
    // that, so one based on it always has one.
    private static bool HasTemplate(ControlTheme theme, IReadOnlySet<ControlTheme> core)
    {
        var read = new HashSet<ControlTheme>(ReferenceEqualityComparer.Instance);
        for (var each = theme; each is not null && read.Add(each); each = each.BasedOn)
        {
            if (core.Contains(each) || each.Setters.OfType<Setter>().Any(setter => setter.Property == TemplatedControl.TemplateProperty))
                return true;
        }
        return false;
    }

    private static void CheckStyle(StyleBase style, string where, IReadOnlySet<AvaloniaProperty> allowed, Check check)
    {
        var refusals = check.Refusals;
        // A keyframe sets what a setter sets, and a resource of the style's own could restyle whatever is inside the control.
        if (style.Animations.Count > 0)
            refusals.Add($"{where}: an animation");
        if (style.Resources.Count > 0 || style.Resources.MergedDictionaries.Count > 0 || style.Resources.ThemeDictionaries.Count > 0)
            refusals.Add($"{where}: resources of its own");

        foreach (var setter in style.Setters)
            CheckSetter(setter, where, allowed, check);

        foreach (var child in style.Children)
        {
            // Exactly a Style: one of another kind could match, or set, in a way this doesn't read.
            if (child is Style nested && nested.GetType() == typeof(Style))
            {
                if (check.Seen.Add(nested))
                    CheckStyle(nested, $"{where} {nested.Selector}", allowed, check);
            }
            else
                refusals.Add($"{where}: a nested {child.GetType().Name}");
        }
    }

    private static void CheckSetter(SetterBase setterBase, string where, IReadOnlySet<AvaloniaProperty> allowed, Check check)
    {
        var refusals = check.Refusals;
        if (setterBase is not Setter { Property: { } property } setter || setterBase.GetType() != typeof(Setter))
        {
            refusals.Add($"{where}: a {setterBase.GetType().Name} that names no property");
            return;
        }

        if (!allowed.Contains(property))
        {
            refusals.Add($"{where}: sets {property.Name}, which a look may not");
            return;
        }

        if (ValueRefusal(property, setter.Value, $"{where} {property.Name}", check) is { } reason)
            refusals.Add($"{where}: sets {property.Name} to {reason}");
    }

    private static string? ValueRefusal(AvaloniaProperty property, object? value, string where, Check check)
    {
        if (property == TemplatedControl.TemplateProperty)
            return value is IControlTemplate ? null : Describe(value);

        if (property == ItemsControl.ItemContainerThemeProperty)
        {
            if (value is not ControlTheme theme || theme.GetType() != typeof(ControlTheme))
                return Describe(value);
            if (theme.TargetType is not { } target || !ThemeTypes.Contains(target))
                return $"a theme for {theme.TargetType?.FullName ?? "no type"}, which a look may not restyle";
            CheckTheme(theme, where, check);
            return null;
        }

        // Colours are the colour theme's, so a brush is one of its keys or nothing at all, and text is never nothing.
        if (typeof(IBrush).IsAssignableFrom(property.PropertyType))
        {
            return value switch
            {
                DynamicResourceExtension { ResourceKey: { } key } => ColourKeys.Contains(key)
                    ? null : $"the resource {key}, which isn't a colour theme key",
                null or ISolidColorBrush { Color.A: 0 } => property == TemplatedControl.ForegroundProperty
                    ? "nothing, which would hide text" : null,
                IBrush => "a colour of its own",
                _ => Describe(value),
            };
        }

        // What's left is a size, a font, an alignment or a bevel's shape, and only as a constant. Anything not listed is refused, a binding and a
        // resource included.
        return value is string or FontFamily or FontStyle or FontWeight or FontStretch or Thickness or CornerRadius or double or int
            or HorizontalAlignment or VerticalAlignment or BevelShape ? null : Describe(value);
    }

    private static string Describe(object? value) => value switch
    {
        null => "nothing",
        DynamicResourceExtension resource => $"the resource {resource.ResourceKey ?? "with no key"}, where only a constant may be",
        _ => $"a {value.GetType().Name}",
    };

    private static string Name(Type type) => type.Name;
}
