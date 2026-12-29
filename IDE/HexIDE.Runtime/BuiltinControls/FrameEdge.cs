using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// The two lines round a Frame, one pixel each and one inside the other, as VB6 SP6 draws them at 96 DPI (#8905). With
/// <c>Appearance</c> 1 the light one is a pixel right of and below the dark one, which looks etched. With 0 it's inside a line in the
/// window frame's colour.
/// </summary>
internal sealed class FrameEdge : Control
{
    public static readonly StyledProperty<IBrush?> DarkProperty = AvaloniaProperty.Register<FrameEdge, IBrush?>(nameof(Dark));
    public static readonly StyledProperty<IBrush?> LightProperty = AvaloniaProperty.Register<FrameEdge, IBrush?>(nameof(Light));
    public static readonly StyledProperty<bool> IsFlatProperty = AvaloniaProperty.Register<FrameEdge, bool>(nameof(IsFlat));

    public IBrush? Dark
    {
        get => GetValue(DarkProperty);
        set => SetValue(DarkProperty, value);
    }

    public IBrush? Light
    {
        get => GetValue(LightProperty);
        set => SetValue(LightProperty, value);
    }

    public bool IsFlat
    {
        get => GetValue(IsFlatProperty);
        set => SetValue(IsFlatProperty, value);
    }

    static FrameEdge() => AffectsRender<FrameEdge>(DarkProperty, LightProperty, IsFlatProperty);

    public override void Render(DrawingContext context)
    {
        var outer = new Rect(Bounds.Size);
        var inner = outer.Deflate(1);
        Ring(context, outer, Dark, IsFlat ? Dark : Light);
        Ring(context, inner, Light, IsFlat ? Light : Dark);
    }

    /// <summary>A control's own border: the sunken edge, 2 pixels wide, or one line in the window frame's colour.</summary>
    internal static void Border(DrawingContext context, Rect box, bool isSunken)
    {
        static IBrush Of(VbSystemColor colour) => VBColor.FromSystemColor(colour).ToBrush();
        using var _ = context.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased });
        if (!isSunken)
        {
            Ring(context, box, Of(VbSystemColor.Windowframe), Of(VbSystemColor.Windowframe));
            return;
        }
        Ring(context, box, Of(VbSystemColor.Btnshadow), Of(VbSystemColor.Btnhighlight));
        Ring(context, box.Deflate(1), Of(VbSystemColor._3DDKSHADOW), Of(VbSystemColor._3DLIGHT));
    }

    // The bottom and the right side have the corners they share with the other two, as Windows' DrawEdge does it.
    internal static void Ring(DrawingContext context, Rect box, IBrush? topLeft, IBrush? bottomRight)
    {
        if (topLeft is null || bottomRight is null || box.Width < 1 || box.Height < 1)
            return;
        context.FillRectangle(topLeft, new Rect(box.X, box.Y, box.Width, 1));
        context.FillRectangle(topLeft, new Rect(box.X, box.Y, 1, box.Height));
        context.FillRectangle(bottomRight, new Rect(box.Right - 1, box.Y, 1, box.Height));
        context.FillRectangle(bottomRight, new Rect(box.X, box.Bottom - 1, box.Width, 1));
    }
}
