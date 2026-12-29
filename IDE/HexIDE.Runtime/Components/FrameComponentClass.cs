using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using HexIDE.Runtime.BuiltinControls;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

public class FrameComponentClass : ComponentBaseClass
{
    public FrameComponentClass() : base([CaptionProperty, EnabledProperty,
    AppearanceProperty,
    BackColorProperty,
    BorderStyleProperty,
    ForeColorProperty,
    FontProperty,
    MousePointerProperty,
    // As a Label's: in the tab order without taking focus, and on every Frame VB6 writes (#925).
    TabIndexProperty,
    ToolTipTextProperty], [ClickEvent, DblClickEvent, DesignerRootEvents.DragDropEvent, MouseDownEvent, MouseMoveEvent, MouseUpEvent])
    {
    }

    public override string? DesignerDoubleClickEvent => "DragDrop";

    public override bool IsContainer => true;

    public override string Name => "Frame";
    public override string VBTypeName => "VB.Frame";

    protected override Control InstantiateInternal(ComponentInstance instance)
    {
        return new VBFrame()
        {
            Header = instance.GetPropertyOrDefault(CaptionProperty),
            ChildHost = CreateChildHost(),
            Appearance = instance.GetPropertyOrDefault(AppearanceProperty),
            BorderStyle = instance.GetPropertyOrDefault(BorderStyleProperty),
            [AttachedProperties.BackColorProperty] = instance.GetPropertyOrDefault(BackColorProperty),
            [AttachedProperties.ForeColorProperty] = instance.GetPropertyOrDefault(ForeColorProperty),
            [AttachedProperties.FontProperty] = instance.GetPropertyOrDefault(FontProperty),
        };
    }

    /// <summary>
    /// A Frame's host fills its OUTER bounds — no inset. A Frame has no <c>Scale*</c> of its own in the
    /// .frm, and its children's Left/Top are measured from the control's own top-left rather than from
    /// inside the etched border. PictureBox is the one that insets, by the width of the border it draws.
    /// </summary>
    public override bool TryGetChildHost(Control control, [NotNullWhen(true)] out Canvas? host)
    {
        host = (control as VBFrame)?.ChildHost;
        return host is not null;
    }

    static FrameComponentClass() => BorderStyleProperty.OverrideDefault<FrameComponentClass>(VBBorder.FixedSingle);

    public static ComponentBaseClass Instance { get; } = new FrameComponentClass();
}