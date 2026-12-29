using System;
using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using Serilog;

namespace HexIDE.VisualDesigner;

/// <summary>
/// The designer's calls into a registered component class's optional contracts (#5633): its title-bar caption,
/// the starting values of a control it draws, where a control added by double-clicking its tool goes (#5681), a
/// container's pages (#5742), which automation asks through here too, and the library a control is in (#5749). A
/// class's code is the provider's or an add-in's, so a throw, or a null where an answer is needed, answers as though
/// the class didn't have the contract, and the designer stays usable. VB6's scale rules come the same way from the
/// positions service its provider registered (#5758), which the Properties window, the toolbar's readout and automation
/// ask through here too.
/// </summary>
/// <remarks>
/// The first failure from each class and contract is logged as a warning, and later ones at debug: the caption is asked
/// again on every property change, so a class that always throws would otherwise fill the log.
/// </remarks>
internal static class DesignerClassCalls
{
    /// <summary>What a root whose class gives no caption shows: the generic window glyph, in a title bar that shows one.</summary>
    internal static readonly DesignerCaption NoCaption = new(null, UseFormGlyph: true, Visible: true);

    private static readonly ConcurrentDictionary<(Type Class, string Contract), bool> Reported = new();

    /// <summary>The caption <paramref name="root"/>'s class gives it, or <see cref="NoCaption"/>.</summary>
    /// <remarks>Only ever asked of a designer's root: a control on it is never asked, whatever its class implements.</remarks>
    internal static DesignerCaption CaptionOf(ComponentInstance root)
    {
        if (root.BaseClass is not IDesignerCaption caption)
            return NoCaption;
        try
        {
            if (caption.CaptionOf(root) is { } answer)
                return answer;
            Failed(caption, nameof(IDesignerCaption), null);
        }
        catch (Exception ex)
        {
            Failed(caption, nameof(IDesignerCaption), ex);
        }
        return NoCaption;
    }

    /// <summary>Lets <paramref name="instance"/>'s class set its starting values, for a control just drawn and named.</summary>
    internal static void Drawn(ComponentInstance instance, string name)
    {
        if (instance.BaseClass is not IDesignerDrawnDefaults defaults)
            return;
        try
        {
            defaults.Drawn(instance, name);
        }
        catch (Exception ex)
        {
            Failed(defaults, nameof(IDesignerDrawnDefaults), ex);
        }
    }

    /// <summary>
    /// The bounds <paramref name="componentClass"/> gives a control added by double-clicking its tool on a form of the
    /// given size, in pixels, or null to centre it at its added size as any other class's (#5681).
    /// </summary>
    internal static DesignerBounds? AddedBounds(IComponentClass componentClass, double formWidth, double formHeight)
    {
        if (componentClass is not IDesignerAddedPlacement placement)
            return null;
        try
        {
            if (placement.AddedBounds(formWidth, formHeight) is not { } bounds)
                return null;
            if (Usable(bounds))
                return bounds;
            Failed(placement, nameof(IDesignerAddedPlacement), null);
        }
        catch (Exception ex)
        {
            Failed(placement, nameof(IDesignerAddedPlacement), ex);
        }
        return null;
    }

    /// <summary>Whether Align to Grid moves a control of <paramref name="componentClass"/> added by double-clicking its tool.</summary>
    internal static bool AddedOnGrid(IComponentClass componentClass)
    {
        if (componentClass is not IDesignerAddedPlacement placement)
            return true;
        try
        {
            return placement.AddedOnGrid;
        }
        catch (Exception ex)
        {
            Failed(placement, nameof(IDesignerAddedPlacement), ex);
            return true;
        }
    }

    /// <summary>
    /// Whether the designer and automation ask <paramref name="componentClass"/> for pages: only through
    /// <see cref="IDesignerPages"/>, and only of a container's class, since registering a container needs the provider's
    /// grant and a plain control doesn't (#5742).
    /// </summary>
    internal static bool HasPages(IComponentClass componentClass) =>
        componentClass is IDesignerPages && componentClass.PinnedIsContainer();

    /// <summary>Lets <paramref name="instance"/>'s class read its pages, for a container on a form the designer opens.</summary>
    internal static void LoadPages(ComponentInstance instance) =>
        AskPages(instance, pages => { pages.LoadPages(instance); return true; }, out _);

    /// <summary>Lets <paramref name="instance"/>'s class record which page each of <paramref name="children"/> is on.</summary>
    internal static void SynchronizePages(ComponentInstance instance, IReadOnlyList<ComponentInstance> children) =>
        AskPages(instance, pages => { pages.SynchronizePages(instance, children); return true; }, out _);

    /// <summary>
    /// Whether <paramref name="instance"/>'s class showed the page whose tab is under a click at (x, y), in pixels from
    /// its top-left corner: false for a class without pages, a click on no tab, or a throw.
    /// </summary>
    internal static bool ShowPageAt(ComponentInstance instance, double x, double y, double width, double height,
        IReadOnlyList<ComponentInstance> children) =>
        AskPages(instance, pages => pages.ShowPageAt(instance, x, y, width, height, children), out var shown) && shown;

    /// <summary>Whether <paramref name="instance"/>'s class showed <paramref name="page"/>: false for a class without pages, or a throw.</summary>
    internal static bool ShowPage(ComponentInstance instance, int page, IReadOnlyList<ComponentInstance> children) =>
        AskPages(instance, pages => { pages.ShowPage(instance, page, children); return true; }, out _);

    /// <summary>The page <paramref name="instance"/> shows, or null for a class without pages, or a throw.</summary>
    internal static int? ShownPage(ComponentInstance instance) =>
        AskPages(instance, pages => pages.ShownPage(instance), out var page) ? page : null;

    /// <summary>How many pages <paramref name="instance"/> has, or null for a class without pages, or a throw.</summary>
    internal static int? PageCount(ComponentInstance instance) =>
        AskPages(instance, pages => pages.PageCount(instance), out var count) ? count : null;

    /// <summary>
    /// The page of <paramref name="container"/>'s child named <paramref name="childName"/>, or null when no page names
    /// it, the class has no pages, or it throws.
    /// </summary>
    internal static int? PageOf(ComponentInstance container, string childName) =>
        AskPages(container, pages => pages.PageOf(container, childName), out var page) ? page : null;

    /// <summary>
    /// Whether <paramref name="instance"/>'s class answered whether its page can be switched: false for a class without
    /// pages, or a throw, so a caller can refuse rather than switch without the class's check.
    /// </summary>
    internal static bool PageSwitchRefusal(ComponentInstance instance, out string? refusal) =>
        AskPages(instance, pages => pages.PageSwitchRefusal(instance), out refusal);

    private const int MostQuoted = 300;

    /// <summary>
    /// A class's own <paramref name="text"/> made safe to put between double quotes in a reply (#7735): a double quote becomes a
    /// single one, so the text can't close the quotes and go on as the IDE's words. Line breaks and other control characters
    /// become spaces, characters that reorder or hide text are dropped, and long text is cut short with an ellipsis.
    /// </summary>
    internal static string Quotable(string text)
    {
        // By rune, not by char: a character outside the basic plane is two chars, neither of which says it's invisible, and a
        // model reads the tag characters (U+E0020 to U+E007F) that a person never sees.
        var quoted = new System.Text.StringBuilder(Math.Min(text.Length, MostQuoted + 1));
        foreach (var rune in text.EnumerateRunes())
        {
            var category = System.Text.Rune.GetUnicodeCategory(rune);
            if (category == System.Globalization.UnicodeCategory.Format)
                continue;
            var shown = category is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.LineSeparator
                    or System.Globalization.UnicodeCategory.ParagraphSeparator ? " "
                : rune.Value == '"' ? "'"
                : rune.ToString();
            if (quoted.Length + shown.Length > MostQuoted)
                return quoted.Append('\u2026').ToString();
            quoted.Append(shown);
        }
        return quoted.ToString();
    }

    private static bool AskPages<T>(ComponentInstance instance, Func<IDesignerPages, T> question, out T answer)
    {
        answer = default!;
        if (!HasPages(instance.BaseClass) || instance.BaseClass is not IDesignerPages pages)
            return false;
        try
        {
            answer = question(pages);
            return true;
        }
        catch (Exception ex)
        {
            Failed(pages, nameof(IDesignerPages), ex);
            answer = default!;
            return false;
        }
    }

    /// <summary>
    /// The library <paramref name="instance"/>'s class says it's in, or null for a class without the contract, one in no
    /// library, or a throw. The caller still checks that the registry lists the library as offering the class.
    /// </summary>
    internal static IControlLibrary? LibraryOf(ComponentInstance instance)
    {
        if (instance.BaseClass is not IDesignerLibraryControl control)
            return null;
        try
        {
            return control.LibraryOf(instance);
        }
        catch (Exception ex)
        {
            Failed(control, nameof(IDesignerLibraryControl), ex);
            return null;
        }
    }

    /// <summary>The identity of <see cref="LibraryOf"/>'s library, whether the registry lists it or not, or null where it throws when asked.</summary>
    internal static PinnedControlLibrary? PinnedLibraryOf(ComponentInstance instance)
    {
        if (LibraryOf(instance) is not { } library)
            return null;
        try
        {
            return library.Pinned();
        }
        catch (Exception ex)
        {
            Failed(instance.BaseClass, nameof(IDesignerLibraryControl), ex);
            return null;
        }
    }

    /// <summary>Tells <paramref name="instance"/>'s class which library's toolbox entry it was placed from.</summary>
    internal static void PlacedFrom(ComponentInstance instance, IControlLibrary library)
    {
        if (instance.BaseClass is not IDesignerLibraryControl control)
            return;
        try
        {
            control.PlacedFrom(instance, library);
        }
        catch (Exception ex)
        {
            Failed(control, nameof(IDesignerLibraryControl), ex);
        }
    }

    /// <summary>
    /// Logs that <paramref name="component"/> named a library the registry doesn't list as offering it, which declares
    /// nothing. The library isn't asked its name: it may be the class's own object.
    /// </summary>
    internal static void UnofferedLibrary(IComponentClass component) =>
        Failed(component, nameof(IDesignerLibraryControl), null);

    // What the designer can place and save: finite, no negative size, and each within a whole number of twips, as a
    // class's added size is (IDesignerComponent.AddedSize).
    private static bool Usable(DesignerBounds bounds) =>
        Within(bounds.Left) && Within(bounds.Top) && Within(bounds.Width) && Within(bounds.Height)
        && bounds.Width >= 0 && bounds.Height >= 0;

    /// <summary>
    /// The units VB6's Properties window shows a position in, as a reply names them (#1636). An answer naming any other unit
    /// isn't used, because the unit goes into automation's replies as the IDE's own text.
    /// </summary>
    internal static readonly IReadOnlyList<string> PositionUnits =
        ["twips", "points", "pixels", "characters", "inches", "millimetres", "centimetres", "user units"];

    /// <summary>
    /// Whether <paramref name="property"/> is a control's Left, Top, Width or Height, which the Properties window shows in
    /// VB6's units rather than the model's pixels.
    /// </summary>
    internal static bool IsPosition(PropertyClass property) =>
        ReferenceEquals(property, VBProperties.LeftProperty) || ReferenceEquals(property, VBProperties.TopProperty)
        || IsSize(property);

    internal static bool IsFormLeftOrTop(ComponentInstance component, PropertyClass property) =>
        component.VBTypeName == "VB.Form"
        && (ReferenceEquals(property, VBProperties.LeftProperty) || ReferenceEquals(property, VBProperties.TopProperty));

    /// <summary>
    /// <paramref name="property"/>'s value and unit as the Properties window shows them, from the model's
    /// <paramref name="pixels"/>, and the text it shows in place of the number, if any. Null with no positions registered,
    /// after a throw, or for an answer that isn't a finite value in one of <see cref="PositionUnits"/>: the caller then shows
    /// the model's value, as with no form. A text that doesn't spell the value is logged and dropped, and the rest of the
    /// answer is kept, so the row shows the value as a number in its unit (#6414).
    /// </summary>
    internal static (double Value, string Unit, string? Text)? ShownPosition(FormDefinition form, ComponentInstance component,
        PropertyClass property, double pixels)
    {
        if (Positions is not { } positions)
            return null;
        try
        {
            var shown = positions.Shown(form, component, property, pixels);
            if (double.IsFinite(shown.Value) && PositionUnits.Contains(shown.Unit, StringComparer.Ordinal))
            {
                if (shown.Text is null || Spells(shown.Text, shown.Value))
                    return shown;
                Failed(positions, nameof(IDesignPositions), null,
                    "Designer: {Class} failed its {Contract}. The designer drops text that doesn't spell its value and "
                    + "shows the value as a number in its unit. Later failures are logged at debug");
                return (shown.Value, shown.Unit, null);
            }
            Failed(positions, nameof(IDesignPositions), null);
        }
        catch (Exception ex)
        {
            Failed(positions, nameof(IDesignPositions), ex);
        }
        return null;
    }

    // Longer than any number the window shows needs, and short enough that a text can't crowd the row.
    private const int MaxPositionText = 32;

    // A provider's text goes into the Properties window, so it must be the same value spelled another way: a sign, digits, a
    // decimal point and an exponent, read under the invariant culture, with no white space or group separators (#6414).
    private static bool Spells(string text, double value) =>
        text.Length is > 0 and <= MaxPositionText
        && double.TryParse(text,
            System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint
            | System.Globalization.NumberStyles.AllowExponent,
            System.Globalization.CultureInfo.InvariantCulture, out var spelled)
        && spelled == value;

    /// <summary>
    /// The model's pixels for <paramref name="value"/>, typed in the unit <paramref name="property"/> is shown in. Null for
    /// a value no position can hold, and null with <paramref name="failed"/> set with no positions registered, after a throw,
    /// or for an answer that isn't finite or is a Width or Height below zero. Either way the caller changes nothing.
    /// </summary>
    internal static double? PositionPixels(FormDefinition form, ComponentInstance component, PropertyClass property,
        double value, out bool failed)
    {
        failed = true;
        if (Positions is not { } positions)
            return null;
        try
        {
            if (positions.ToPixels(form, component, property, value) is not { } pixels)
            {
                failed = false;
                return null;
            }
            if (double.IsFinite(pixels) && !(IsSize(property) && pixels < 0))
            {
                failed = false;
                return pixels;
            }
            Failed(positions, nameof(IDesignPositions), null);
        }
        catch (Exception ex)
        {
            Failed(positions, nameof(IDesignPositions), ex);
        }
        return null;
    }

    internal enum PositionRefusal
    {
        None,
        InvalidValue,
        Overflow,
        NoPosition,
        ConversionFailed,
    }

    internal static (PixelSize Bounds, double Scaling)? PrimaryScreen()
    {
        var desktop = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        return desktop?.MainWindow?.Screens?.Primary is { } screen
            ? (screen.Bounds.Size, screen.Scaling)
            : null;
    }

    internal static (double? Pixels, PositionRefusal Refusal, double? ClampedTo) BoundedPositionPixels(
        FormDefinition form, ComponentInstance component, PropertyClass property, double value,
        Func<(PixelSize Bounds, double Scaling)?> primaryScreen)
    {
        if (!double.IsFinite(value))
            return (null, PositionRefusal.InvalidValue, null);

        const int minPositionPixels = -16384;
        const int maxPositionPixels = 16383;

        // #5762 / oracle PR #6133: check the typed Single in twips before the provider rounds to whole twips
        // or accounts for the form's frame. For other scales, check the twips the converted pixels represent.
        var inTwips = component.GetBoxedPropertyOrDefault(property) is double current
            && ShownPosition(form, component, property, current)?.Unit == "twips";
        var convertedValue = value;
        if (inTwips)
        {
            var single = (float)value;
            var refusal = TwipsRefusal(single);
            if (refusal != PositionRefusal.None)
                return (null, refusal, null);
            convertedValue = single;
        }

        // VB6 SP6 bounds the typed outer position before adding the frame (#6140).
        var boundOuterPosition = inTwips && IsFormLeftOrTop(component, property);
        const double twipsPerPixel = VBScaleModeExtensions.PixelToTwips;
        double? outerBound = null;
        if (boundOuterPosition)
        {
            var boundedTwips = Math.Clamp(convertedValue, minPositionPixels * twipsPerPixel, maxPositionPixels * twipsPerPixel);
            if (boundedTwips != convertedValue)
                outerBound = boundedTwips / twipsPerPixel;
            convertedValue = boundedTwips;
        }

        // #6140: on the two measured screen sizes the form's typed outer size stops at the screen edge.
        // A host without a screen keeps the previous client-size bound.
        var outerSizeLimit = inTwips ? FormOuterSizeLimit(component, property, primaryScreen) : null;
        if (outerSizeLimit is { } screenPixels && convertedValue > screenPixels * twipsPerPixel)
        {
            outerBound = screenPixels;
            convertedValue = screenPixels * twipsPerPixel;
        }

        if (PositionPixels(form, component, property, convertedValue, out var failed) is not { } pixels)
            return (null, failed ? PositionRefusal.ConversionFailed : PositionRefusal.NoPosition, null);

        if (boundOuterPosition || outerSizeLimit.HasValue)
            return (pixels, PositionRefusal.None, outerBound);

        if (!inTwips)
        {
            var refusal = TwipsRefusal((float)(pixels * VBScaleModeExtensions.PixelToTwips));
            if (refusal != PositionRefusal.None)
                return (null, refusal, null);
        }

        var bounded = Math.Clamp(pixels, IsSize(property) ? 0 : minPositionPixels, maxPositionPixels);
        return (bounded, PositionRefusal.None, bounded != pixels ? bounded : null);
    }

    private static double? FormOuterSizeLimit(ComponentInstance component, PropertyClass property,
        Func<(PixelSize Bounds, double Scaling)?> primaryScreen)
    {
        if (component.VBTypeName != "VB.Form" || !IsSize(property) || primaryScreen() is not { } screen)
            return null;

        // Whole device-independent pixels: VB6 isn't DPI-aware, and Windows gives such a program whole pixels at 175%
        // too, so 1920 across is 1097 (reasoned, not measured).
        var size = screen.Bounds.ToSize(screen.Scaling);
        var limit = Math.Round(ReferenceEquals(property, VBProperties.WidthProperty) ? size.Width : size.Height,
            MidpointRounding.AwayFromZero);
        return double.IsFinite(limit) && limit > 0 ? limit : null;
    }

    private static PositionRefusal TwipsRefusal(float twips)
    {
        if (!float.IsFinite(twips))
            return PositionRefusal.InvalidValue;
        // Exactly -2^31 is accepted. HexIDE clamps it to the lower bound. VB6 clamps it to the upper one (#5762).
        return twips is >= 2147483648f or < -2147483648f ? PositionRefusal.Overflow : PositionRefusal.None;
    }

    /// <summary>
    /// How many twips one unit of <paramref name="line"/>'s container is, across and down, in <paramref name="units"/>.
    /// True with the provider's usable answer. False with twips for a scale it can't run (#5759), when no positions are
    /// registered, after a throw, or for an answer that isn't finite and above zero. The designer lays the Line out and
    /// draws it in twips then and leaves it where it is, since a move written in twips would be wrong in any other scale.
    /// </summary>
    internal static bool LineTwipsPerUnit(FormDefinition form, ComponentInstance line, out (double X, double Y) units)
    {
        units = (1, 1);
        if (Positions is not { } positions)
            return false;
        try
        {
            if (positions.LineTwipsPerUnit(form, line) is not { } answer)
                return false;
            if (double.IsFinite(answer.X) && double.IsFinite(answer.Y) && answer.X > 0 && answer.Y > 0)
            {
                units = answer;
                return true;
            }
            Failed(positions, nameof(IDesignPositions), null);
        }
        catch (Exception ex)
        {
            Failed(positions, nameof(IDesignPositions), ex);
        }
        return false;
    }

    internal static (double Width, double Height)? ClientSizeOf(ComponentInstance root)
    {
        if (Positions is not { } positions)
            return null;
        try
        {
            if (positions.ClientSize(root) is not { } size)
                return null;
            if (double.IsFinite(size.Width) && size.Width >= 0 && double.IsFinite(size.Height) && size.Height >= 0)
                return size;
            Failed(positions, nameof(IDesignPositions), null);
        }
        catch (Exception ex)
        {
            Failed(positions, nameof(IDesignPositions), ex);
        }
        return null;
    }

    private static IDesignPositions? Positions => Addins.AddinDesignPositionService.For(Avalonia.Application.Current);

    private static bool IsSize(PropertyClass property) =>
        ReferenceEquals(property, VBProperties.WidthProperty) || ReferenceEquals(property, VBProperties.HeightProperty);

    private static bool Within(double pixels) =>
        double.IsFinite(pixels) && Math.Abs(pixels * VBScaleModeExtensions.PixelToTwips) <= int.MaxValue;

    private static void Failed(object component, string contract, Exception? ex, string? warningTemplate = null)
    {
        var name = component is IComponentClass known ? known.PinnedTypeName() : component.GetType().FullName;
        if (Reported.TryAdd((component.GetType(), contract), true))
            Log.Warning(ex, warningTemplate
                ?? "Designer: {Class} failed its {Contract}; the designer answers as though it had none, and later "
                + "failures are logged at debug", name, contract);
        else
            Log.Debug(ex, "Designer: {Class} failed its {Contract} again", name, contract);
    }

    /// <summary>Forgets which failures were reported, so a test sees the first again.</summary>
    internal static void ForgetReported() => Reported.Clear();
}
