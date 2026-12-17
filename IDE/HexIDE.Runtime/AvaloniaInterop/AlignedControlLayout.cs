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
        double top = 0, bottom = 0, left = 0, right = 0;
        foreach (var entry in controls)
        {
            if (!entry.Visible)
                continue;
            switch (entry.Edge)
            {
                case VBAlign.vbAlignTop: top = entry.Thickness; break;
                case VBAlign.vbAlignBottom: bottom = entry.Thickness; break;
                case VBAlign.vbAlignLeft: left = entry.Thickness; break;
                case VBAlign.vbAlignRight: right = entry.Thickness; break;
            }
        }

        var middle = Math.Max(0, client.Height - top - bottom);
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

            bounds[i] = entry.Edge switch
            {
                VBAlign.vbAlignTop => new Rect(0, 0, client.Width, entry.Thickness),
                VBAlign.vbAlignBottom => new Rect(0, client.Height - bottom, client.Width, entry.Thickness),
                VBAlign.vbAlignLeft => new Rect(0, top, entry.Thickness, middle),
                VBAlign.vbAlignRight => new Rect(client.Width - right, top, entry.Thickness, middle),
                _ => throw new ArgumentOutOfRangeException(nameof(controls)),
            };
        }
        return new Rect(left, top, Math.Max(0, client.Width - left - right), middle);
    }
}
