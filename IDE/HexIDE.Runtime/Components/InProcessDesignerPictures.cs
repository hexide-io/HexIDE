using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Components;

/// <summary>
/// Draws a control with the provider's own controls, in the IDE's process, and hands back its pixels. The provider registers
/// it as what draws the designer's controls (#5591), and the designer lends each control a place while it's drawn.
/// </summary>
internal sealed class InProcessDesignerPictures(IDesignerDrawingSurface host) : IDesignerPictures
{
    public DesignerPicture Draw(ComponentInstance instance, DesignerDrawRequest request)
    {
        // The toolbox offers any class with Core's designer facts, so one that can't draw itself is refused here, in its place.
        if (instance.BaseClass is not IDesignerComponentClass drawn)
            throw new NotSupportedException($"{instance.BaseClass.Name} doesn't draw itself in the designer.");
        var visual = drawn.InstantiateForDesigner(instance);
        // The control at its own size, enlarged into a bitmap that stays at 96 DPI: at any other, what a control draws after a clip lands outside the
        // bitmap (#2293).
        var (across, down, scale) = request.Display ?? (request.PixelWidth, request.PixelHeight, 1);
        var size = new Size(across / scale, down / scale);
        // A wider border than anybody draws is cut there, and doesn't take a picture of its own size.
        var overhang = visual is VBShape shape ? Math.Min(shape.Around, 100) : 0;
        // Out to a whole pixel of the display, which at 125% is every fourth unit, or the designer has to put the picture between two.
        for (var more = 0; more < 3 && overhang * scale % 1 != 0; more++)
            overhang++;
        var edge = (int)Math.Ceiling(overhang * scale);
        using var target = new RenderTargetBitmap(new PixelSize(across + 2 * edge, down + 2 * edge), new Vector(96, 96));
        // A Line draws itself from its endpoints in its container's scale, which only the form knows (#163).
        if (visual is VBLine line)
            line.Resolve(request.LineTwipsPerUnit);
        (visual.Width, visual.Height) = (size.Width, size.Height);
        var holder = scale == 1 && overhang == 0 ? null : new Holder(visual, size, edge, scale);
        Control whole = holder ?? visual;
        host.Attach(whole);
        try
        {
            var picture = new Size(target.PixelSize.Width, target.PixelSize.Height);
            whole.Measure(picture);
            whole.Arrange(new Rect(picture));

            host.UpdateLayout();
            // LayoutUpdated can change row padding; lay that out before capturing the picture (#5121).
            whole.UpdateLayout();

            TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Antialias);
            target.Render(whole);
            return new DesignerPicture(target.PixelSize.Width, target.PixelSize.Height, PixelsOf(target),
                visual.MinWidth, visual.MinHeight, visual.MaxWidth, visual.MaxHeight) { Overhang = overhang };
        }
        finally
        {
            host.Detach(whole);
            holder?.LetGo();
        }
    }

    // As large as the picture, with the control in it at its own size: in from the edge by what it draws beyond itself, and drawn larger. The control
    // can't be enlarged by itself, because what's rendered is clipped at its bounds as they are without the transform.
    private sealed class Holder : Control
    {
        private readonly Control control;
        private readonly Rect place;

        public Holder(Control control, Size size, int edge, double scale)
        {
            (this.control, place) = (control, new Rect(new Point(edge, edge), size));
            // This place is in the picture's pixels, and rounding it to the display's puts the whole Shape a part of one aside.
            if (edge > 0)
                control.UseLayoutRounding = false;
            control.RenderTransformOrigin = RelativePoint.TopLeft;
            control.RenderTransform = new ScaleTransform(scale, scale);
            VisualChildren.Add(control);
            LogicalChildren.Add(control);
        }

        public void LetGo()
        {
            LogicalChildren.Remove(control);
            VisualChildren.Remove(control);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            control.Measure(place.Size);
            return availableSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            control.Arrange(place);
            return finalSize;
        }
    }

    private static byte[] PixelsOf(RenderTargetBitmap target)
    {
        var stride = target.PixelSize.Width * 4;
        var pixels = new byte[stride * target.PixelSize.Height];
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            target.CopyPixels(new PixelRect(target.PixelSize), pin.AddrOfPinnedObject(), pixels.Length, stride);
        }
        finally
        {
            pin.Free();
        }
        return target.Format == PixelFormat.Rgba8888 ? SwapRedAndBlue(pixels) : pixels;
    }

    // Skia's native order differs by platform, and the picture's doesn't.
    internal static byte[] SwapRedAndBlue(byte[] pixels)
    {
        for (var i = 0; i < pixels.Length; i += 4)
            (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        return pixels;
    }
}
