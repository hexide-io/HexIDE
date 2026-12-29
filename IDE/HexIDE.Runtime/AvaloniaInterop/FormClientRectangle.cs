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

        // The model holds pixels. VB6 rounds each saved number to whole twips, and then each edge to a whole pixel, before it takes
        // the size between them (#8132). See docs/vb6-fidelity-oracle/a-forms-saved-client-size-in-whole-pixels.md.
        var (x, right) = Edges(left, width);
        var (y, bottom) = Edges(top, height);
        return new Rect(x, y, right - x, bottom - y);
    }

    private static (double Start, double End) Edges(double start, double size)
    {
        var (from, extent) = (WholeTwips(start), WholeTwips(size));
        return (Pixel(from), Pixel(from + extent));
    }

    // Half to even, once the noise is gone that dividing the saved number by 15 has left.
    private static double WholeTwips(double pixels) =>
        Math.Round(Math.Round(pixels * VBScaleModeExtensions.PixelToTwips, 6), MidpointRounding.ToEven);

    // A whole number of twips is never half-way between two pixels, which are 15 of them.
    private static double Pixel(double twips) => Math.Round(twips / VBScaleModeExtensions.PixelToTwips);
}
