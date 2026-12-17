using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.AvaloniaInterop;

// Top and bottom span the client. The left edge uses the remaining height (#7090).
// The right edge uses the same height on ordinary forms (#7168).
internal static class AlignedControlLayout
{
    internal readonly record struct Entry(Control Control, VBAlign Edge, bool Visible, double Thickness);

    internal static Rect Place(Size client, IReadOnlyList<Entry> controls, Span<Rect> bounds, bool resizeHidden,
        bool repositionHiddenVertical = false)
    {
        double top = 0, bottom = 0;
        for (var i = 0; i < controls.Count; i++)
        {
            var entry = controls[i];
            if (!entry.Visible)
                continue;

            var thickness = entry.Thickness;
            if (entry.Edge == VBAlign.vbAlignTop)
            {
                bounds[i] = new Rect(0, top, client.Width, thickness);
                top += thickness;
            }
            else if (entry.Edge == VBAlign.vbAlignBottom)
            {
                bottom += thickness;
                bounds[i] = new Rect(0, client.Height - bottom, client.Width, thickness);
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
