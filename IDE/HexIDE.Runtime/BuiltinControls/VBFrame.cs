using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;

namespace HexIDE.Runtime.BuiltinControls;

public class VBFrame : HeaderedContentControl, IVBContainerControl
{
    // Its own style key, not HeaderedContentControl's. SimpleTheme's stock template draws no border at all
    // — a loaded Frame rendered as a bare floating caption — and puts its content presenter below the
    // header and inside the border, which would displace every contained control by an amount that depends
    // on whichever theme happens to be loaded.
    protected override Type StyleKeyOverride => typeof(VBFrame);

    /// <summary>
    /// The Canvas this Frame's contained controls live on.
    ///
    /// A styled property the component class fills in, presented by the template — deliberately not a
    /// <c>PART_</c> looked up from the template's name scope. <c>VBLoader.SpawnComponents</c> builds the
    /// whole control tree before it is assigned to the window's Content, so at the moment children are
    /// placed no template has been applied and no part exists to find. Owning the Canvas also means a
    /// re-templated Frame keeps the children it already has: the new presenter takes the same Canvas rather
    /// than leaving them orphaned in an old part.
    /// </summary>
    public static readonly StyledProperty<Canvas?> ChildHostProperty =
        AvaloniaProperty.Register<VBFrame, Canvas?>(nameof(ChildHost));

    public Canvas? ChildHost
    {
        get => GetValue(ChildHostProperty);
        set
        {
            SetValue(ChildHostProperty, value);
            if (value is not null)
            {
                // The frame font decorates its caption, outside the contained controls' canvas.
                Inline.SetTextDecorations(value, null);
                VBEnabled.SetOwner(value, this);
            }
        }
    }

    public static readonly StyledProperty<VBBorder> BorderStyleProperty =
        AvaloniaProperty.Register<VBFrame, VBBorder>(nameof(BorderStyle), VBBorder.FixedSingle);

    /// <summary>With None, VB6 shows neither the lines nor the caption (#8905).</summary>
    public VBBorder BorderStyle
    {
        get => GetValue(BorderStyleProperty);
        set => SetValue(BorderStyleProperty, value);
    }

    public static readonly StyledProperty<VBAppearance> AppearanceProperty =
        AvaloniaProperty.Register<VBFrame, VBAppearance>(nameof(Appearance), VBAppearance._3D);

    public VBAppearance Appearance
    {
        get => GetValue(AppearanceProperty);
        set => SetValue(AppearanceProperty, value);
    }

    private FrameEdge? edge;
    private Border? mask;
    private ContentPresenter? caption;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        edge = e.NameScope.Find<FrameEdge>("Edge");
        mask = e.NameScope.Find<Border>("CaptionMask");
        caption = e.NameScope.Find<ContentPresenter>("PART_Caption");
        UpdateLook();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BorderStyleProperty || change.Property == AppearanceProperty || change.Property == HeaderProperty
            || change.Property == FontSizeProperty || change.Property == FontFamilyProperty || change.Property == FontWeightProperty
            || change.Property == FontStyleProperty || change.Property == AttachedProperties.FontProperty)
            UpdateLook();
        else if (change.Property == IsEnabledProperty)
            DisabledCaption.Update(this, caption);
    }

    // VB6 SP6 at 96 DPI (#8905): the caption's line is at the control's top, 9 pixels in, and the upper line runs at half the height of
    // the font, so 6 pixels down in the default font and 12 in one of 24 pixels.
    private void UpdateLook()
    {
        if (edge is null || mask is null)
            return;
        var bordered = BorderStyle != VBBorder.None;
        edge.IsVisible = bordered;
        edge.IsFlat = Appearance == VBAppearance.Flat;
        mask.IsVisible = bordered && Header is string { Length: > 0 };
        edge.Margin = new Thickness(0, Math.Floor(CaptionLine.Height(this) / 2), 0, 0);
        if (caption is not null)
            TextElement.SetLetterSpacing(caption, LetterFit.ForMadeBold(this));
        DisabledCaption.Update(this, caption);
    }

    static VBFrame()
    {
        // Before Click, so MouseUp comes first, as VB6 raises them (#974).
        AttachedEvents.AttachMouse<VBFrame>(AttachedEvents.DblClick.InPlaceOfMouseDown);
        AttachedEvents.AttachClick<VBFrame>(AttachedEvents.ClickRelease.OverTheControl);
        // Named as its caption reads (#954).
        VBCaption.NameByCaption<VBFrame>(HeaderProperty);
    }
}
