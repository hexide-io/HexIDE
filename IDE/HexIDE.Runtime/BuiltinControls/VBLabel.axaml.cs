using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using Classic.Avalonia.Theme;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

public class VBLabel : TemplatedControl, ICustomHitTest
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<VBLabel, string?>(nameof(Text));

    public static readonly StyledProperty<VBColor> BackColorProperty = AvaloniaProperty.Register<VBLabel, VBColor>(nameof(BackColor));

    public static readonly StyledProperty<BackStyles> BackStyleProperty = AvaloniaProperty.Register<VBLabel, BackStyles>(nameof(BackStyle));

    public static readonly StyledProperty<VBAppearance> AppearanceProperty = AvaloniaProperty.Register<VBLabel, VBAppearance>(nameof(Appearance));

    public static readonly StyledProperty<VBBorder> BorderStyleProperty = AvaloniaProperty.Register<VBLabel, VBBorder>(nameof(BorderStyle));

    public static readonly StyledProperty<VBTextAlignment> AlignmentProperty = AvaloniaProperty.Register<VBLabel, VBTextAlignment>(nameof(Alignment));

    public static readonly StyledProperty<bool> WordWrapProperty = AvaloniaProperty.Register<VBLabel, bool>(nameof(WordWrap));

    public static readonly StyledProperty<bool> RecognizesAccessKeyProperty = AvaloniaProperty.Register<VBLabel, bool>(nameof(RecognizesAccessKey));

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public VBColor BackColor
    {
        get => GetValue(BackColorProperty);
        set => SetValue(BackColorProperty, value);
    }

    public BackStyles BackStyle
    {
        get => GetValue(BackStyleProperty);
        set => SetValue(BackStyleProperty, value);
    }

    public VBAppearance Appearance
    {
        get => GetValue(AppearanceProperty);
        set => SetValue(AppearanceProperty, value);
    }

    public VBBorder BorderStyle
    {
        get => GetValue(BorderStyleProperty);
        set => SetValue(BorderStyleProperty, value);
    }

    public VBTextAlignment Alignment
    {
        get => GetValue(AlignmentProperty);
        set => SetValue(AlignmentProperty, value);
    }

    public bool WordWrap
    {
        get => GetValue(WordWrapProperty);
        set => SetValue(WordWrapProperty, value);
    }

    public bool RecognizesAccessKey
    {
        get => GetValue(RecognizesAccessKeyProperty);
        set => SetValue(RecognizesAccessKeyProperty, value);
    }

    private ClassicBorderDecorator? decorator;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        decorator = e.NameScope.Get<ClassicBorderDecorator>("PART_Border");
        UpdateStyle();
        UpdateDisabled();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsEnabledProperty)
            UpdateDisabled();
    }

    // VB6 SP6 draws a disabled Label's text in the grey text colour, whatever its ForeColor, and with no light copy (#7848). By its own
    // Enabled, as DisabledCaption does.
    private void UpdateDisabled()
    {
        if (decorator is null)
            return;
        if (IsEnabled)
            decorator.ClearValue(TextElement.ForegroundProperty);
        else
            decorator[!TextElement.ForegroundProperty] = decorator.GetResourceObservable(VbSystemColor.Graytext.GetKey()).ToBinding();
    }

    // Named as its caption reads, the access key's & dropped only where UseMnemonic marks one (#954).
    private void UpdateAutomationName()
    {
        var shown = Text is { } text && RecognizesAccessKey ? VBCaption.AsShown(text) : Text;
        if (shown is { Length: > 0 })
            SetValue(Avalonia.Automation.AutomationProperties.NameProperty, shown);
        else
            ClearValue(Avalonia.Automation.AutomationProperties.NameProperty);
    }

    static VBLabel()
    {
        // Its text has a clip of its own, which can be a part of a pixel larger.
        ClipToBoundsProperty.OverrideDefaultValue<VBLabel>(false);
        AffectsRender<VBLabel>(BackColorProperty, BackStyleProperty);
        AppearanceProperty.Changed.AddClassHandler<VBLabel>((label, e) => label.UpdateStyle());
        BorderStyleProperty.Changed.AddClassHandler<VBLabel>((label, e) => label.UpdateStyle());
        AlignmentProperty.Changed.AddClassHandler<VBLabel>((label, e) => label.UpdateStyle());
        WidthProperty.Changed.AddClassHandler<VBLabel>((label, e) => label.UpdateStyle());
        WordWrapProperty.Changed.AddClassHandler<VBLabel>((label, e) => label.UpdateStyle());
        RecognizesAccessKeyProperty.Changed.AddClassHandler<VBLabel>((label, e) => { label.UpdateStyle(); label.UpdateAutomationName(); });
        TextProperty.Changed.AddClassHandler<VBLabel>((label, e) => { label.UpdateStyle(); label.UpdateAutomationName(); });
        SymbolFontText.SymbolGlyphsProperty.Changed.AddClassHandler<VBLabel>((label, e) => label.UpdateStyle());
        SymbolFontText.UnicodeMappingProperty.Changed.AddClassHandler<VBLabel>((label, _) => label.UpdateStyle());

        // Before Click, so MouseUp comes first, as VB6 raises them (#974).
        AttachedEvents.AttachMouse<VBLabel>(AttachedEvents.DblClick.InPlaceOfMouseDown);
        AttachedEvents.AttachClick<VBLabel>(AttachedEvents.ClickRelease.OverTheControl);
    }

    internal void UpdateStyle()
    {
        if (decorator == null)
            return;

        // Measured with vb6.exe (#1077): Fixed Single is a sunken edge two pixels deep when 3D, and one pixel of the window
        // frame colour when Flat. The 3D shades come from the template.
        if (BorderStyle == VBBorder.None)
        {
            decorator.BorderStyle = ClassicBorderStyle.None;
            decorator.BorderThickness = new Thickness(0);
        }
        else if (BorderStyle == VBBorder.FixedSingle)
        {
            if (Appearance == VBAppearance.Flat)
            {
                decorator.BorderStyle = ClassicBorderStyle.Thin;
                decorator.BorderThickness = new Thickness(1);
                decorator[!ClassicBorderDecorator.BorderBrushProperty] =
                    decorator.GetResourceObservable(VbSystemColor.Windowframe.GetKey()).ToBinding();
            }
            else if (Appearance == VBAppearance._3D)
            {
                decorator.ClearValue(ClassicBorderDecorator.BorderBrushProperty);
                decorator.BorderStyle = ClassicBorderStyle.Sunken;
                decorator.BorderThickness = new Thickness(2);
            }
        }

        // An AccessText only where UseMnemonic is on and the caption has a key AccessText can carry; plain text otherwise,
        // which is what keeps an underscore in the caption from becoming a key VB6 never had (#920).
        var parsed = RecognizesAccessKey && Text is { } caption ? VBCaption.Parse(caption) : (VBCaption.Parsed?)null;
        var accessText = parsed is { FitsAccessText: true };
        var place = (LabelText?)decorator.Child ?? new LabelText(this);
        decorator.Child = place;
        if (accessText ? place.Child is not AccessText : place.Child is null or AccessText)
            place.Child = accessText ? new AccessText { ShowAccessKey = true, ClipToBounds = false } : new TextBlock { ClipToBounds = false };

        var textblock = (TextBlock)place.Child!;
        // In a symbol font, the glyphs GDI draws for the caption's bytes (#1133); the caption itself is unchanged. With
        // UseMnemonic off, every & is drawn.
        var mapping = SymbolFontText.Mapping(this);
        // Fixed-size Labels wrap regardless of WordWrap (VB6 SP6, #921, oracle PR #5225).
        var layout = LabelCaptionMetrics.Lines(this, parsed ?? new VBCaption.Parsed(Text ?? "", null),
            !double.IsNaN(Width) && (!LabelAutoSize.Get(this) || WordWrap));
        textblock.Text = Text is null ? null : accessText ? layout.Lines.ForAccessText(mapping) : layout.Lines.Drawn(mapping);
        textblock.TextWrapping = TextWrapping.NoWrap;
        textblock.LineHeight = CaptionLine.Height(this);
        place.Widths = layout.Widths;
        place.InvalidateMeasure();
        textblock.TextAlignment = Alignment switch
        {
            VBTextAlignment.LeftJustify => TextAlignment.Left,
            VBTextAlignment.RightJustify => TextAlignment.Right,
            VBTextAlignment.Center => TextAlignment.Center,
            _ => throw new ArgumentOutOfRangeException()
        };
    }

    // The whole rectangle takes the pointer, transparent or not, border or not, as vb6.exe measured (#4966). A transparent
    // Label draws nothing, so without this only its border and caption took the pointer, and the control beneath took
    // the rest.
    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    public override void Render(DrawingContext context)
    {
        if (BackStyle == BackStyles.Transparent)
            return;

        if (BackStyle == BackStyles.Opaque)
            context.FillRectangle(BackColor.ToBrush(), new Rect(0, 0, Bounds.Width, Bounds.Height));
    }
}