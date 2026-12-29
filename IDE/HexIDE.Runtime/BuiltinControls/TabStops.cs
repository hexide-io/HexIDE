using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// Where a ListBox puts what follows a tab: at the next stop, of which there's one every eight average characters of the font. A text that
/// ends on a stop goes on to the next (measured, docs/vb6-fidelity-oracle/, #8788). Avalonia draws a tab as a gap of one width, so nothing
/// lines up.
/// </summary>
internal static class TabStops
{
    private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
    private static readonly Dictionary<(Typeface, double), double> Stops = [];

    /// <summary>How far from the first part's left each part after a tab begins.</summary>
    internal static IEnumerable<double> After(TextBlock first, IEnumerable<TextBlock> parts)
    {
        var stop = StopOf(new Typeface(first.FontFamily, first.FontStyle, first.FontWeight), first.FontSize);
        var end = first.TextLayout.WidthIncludingTrailingWhitespace;
        foreach (var part in parts)
        {
            var start = (Math.Floor(end / stop + 0.001) + 1) * stop;
            yield return start;
            end = start + part.TextLayout.WidthIncludingTrailingWhitespace;
        }
    }

    // Windows' own way to an average character: of the 52 letters' width, halves rounded up.
    private static double StopOf(Typeface typeface, double size)
    {
        if (!Stops.TryGetValue((typeface, size), out var stop))
        {
            var width = new TextLayout(Letters, typeface, size, null).Width;
            Stops[(typeface, size)] = stop = 8 * Math.Max(1, Math.Floor((Math.Floor(width / 26) + 1) / 2));
        }
        return stop;
    }
}
