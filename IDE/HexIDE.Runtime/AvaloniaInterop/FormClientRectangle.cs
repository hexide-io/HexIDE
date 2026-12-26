using System;
using Avalonia;
using HexIDE.Runtime.Components;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.AvaloniaInterop;

internal static class FormClientRectangle
{
    internal static Rect For(ComponentInstance root)
    {
        var left = root.GetPropertyOrDefault(LeftProperty);
        var top = root.GetPropertyOrDefault(TopProperty);
        var width = root.GetPropertyOrDefault(WidthProperty);
        var height = root.GetPropertyOrDefault(HeightProperty);
        if (root.VBTypeName != "VB.Form" || MenuMembers.IsMdiChild(root))
            return new Rect(left, top, width, height);

        // The model already holds pixels. VB6 rounds each edge before taking the size between them (#8132).
        // See docs/vb6-fidelity-oracle/a-forms-saved-client-size-in-whole-pixels.md.
        var x = Math.Round(left);
        var y = Math.Round(top);
        return new Rect(x, y, Math.Round(left + width) - x, Math.Round(top + height) - y);
    }
}
