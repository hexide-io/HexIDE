using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.AvaloniaInterop;

// Top and bottom span the client. The left edge uses the remaining height (#7090).
// The right edge uses the same height on ordinary forms (#7168).
internal static class AlignedControlLayout
{
    internal readonly record struct Entry(Control Control, VBAlign Edge, bool Visible, double Thickness);

    internal static double SavedPosition(ComponentInstance component, VBAlign edge) => SavedPosition(edge,
        component.GetPropertyOrDefault(VBProperties.TopProperty), component.GetPropertyOrDefault(VBProperties.HeightProperty),
        component.GetPropertyOrDefault(VBProperties.LeftProperty), component.GetPropertyOrDefault(VBProperties.WidthProperty));

    internal static double SavedPosition(VBAlign edge, double top, double height, double left, double width)
    {
        // #7168 measured ordering from the outside in on the top, bottom and left. The right mirrors the left by inference.
        var position = edge switch
        {
            VBAlign.vbAlignTop => top,
            VBAlign.vbAlignBottom => -(top + height),
            VBAlign.vbAlignLeft => left,
            _ => -(left + width),
        };
        // Match the .frm writer's twip precision so floating-point noise does not break a saved tie.
        return Math.Round(position * VBScaleModeExtensions.PixelToTwips, 6);
    }

    internal static Rect Place(Size client, IReadOnlyList<Entry> controls, Span<Rect> bounds, bool resizeHidden,
        bool repositionHiddenVertical = false, IReadOnlySet<VBAlign>? stackHiddenOnEdges = null)
    {
        double top = 0, bottom = 0;
        for (var i = 0; i < controls.Count; i++)
        {
            var entry = controls[i];
            if (entry.Edge is not (VBAlign.vbAlignTop or VBAlign.vbAlignBottom)
                || !entry.Visible && stackHiddenOnEdges?.Contains(entry.Edge) != true)
                continue;

            var thickness = entry.Thickness;
            var x = entry.Visible ? 0 : Canvas.GetLeft(entry.Control);
            var width = entry.Visible || resizeHidden ? client.Width : entry.Control.Width;
            if (entry.Edge == VBAlign.vbAlignTop)
            {
                bounds[i] = new Rect(x, top, width, thickness);
                if (entry.Visible)
                    top += thickness;
            }
            else
            {
                var nextBottom = bottom + thickness;
                bounds[i] = new Rect(x, client.Height - nextBottom, width, thickness);
                if (entry.Visible)
                    bottom = nextBottom;
            }
        }

        var middle = Math.Max(0, client.Height - top - bottom);
        double left = 0, right = 0;
        for (var i = 0; i < controls.Count; i++)
        {
            var entry = controls[i];
            var control = entry.Control;
            if (!entry.Visible)
            {
                var horizontal = entry.Edge is VBAlign.vbAlignTop or VBAlign.vbAlignBottom;
                if (horizontal && stackHiddenOnEdges?.Contains(entry.Edge) == true)
                    continue;
                // #7168 infers that a hidden right box follows the measured hidden-left rule and keeps its Left.
                bounds[i] = new Rect(Canvas.GetLeft(control), repositionHiddenVertical && !horizontal ? top : Canvas.GetTop(control),
                    resizeHidden && horizontal ? client.Width : control.Width,
                    resizeHidden && !horizontal ? middle : control.Height);
                continue;
            }

            switch (entry.Edge)
            {
                case VBAlign.vbAlignTop:
                case VBAlign.vbAlignBottom:
                    break;
                case VBAlign.vbAlignLeft:
                    bounds[i] = new Rect(left, top, entry.Thickness, middle);
                    left += entry.Thickness;
                    break;
                case VBAlign.vbAlignRight:
                    right += entry.Thickness;
                    bounds[i] = new Rect(client.Width - right, top, entry.Thickness, middle);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(controls));
            }
        }
        return new Rect(left, top, Math.Max(0, client.Width - left - right), middle);
    }
}
