using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Converters;

internal static class VBColorBrushes
{
    public static IBrush ToBrush(this VBColor color)
    {
        if (color.Type == VBColor.ColorType.Raw)
            return new SolidColorBrush(new Color(0xFF, color.R, color.G, color.B));

        // FindResource returns AvaloniaProperty.UnsetValue (not null) when the key is missing in
        // Avalonia 12, so ?? does not help — use TryGetResource and an is-check instead.
        if (Application.Current!.TryGetResource(GetKey(color.SystemColor), null, out var resource)
            && resource is IBrush brush)
            return brush;

        // Pink, so a missing colour shows. Logged once per colour, so it can be traced to the key nothing defines; seven
        // went unnoticed until someone saw the pink (#908).
        lock (UnresolvedSystemColors)
        {
            if (UnresolvedSystemColors.Add(color.SystemColor))
                Serilog.Log.Warning("No colour is defined for the system colour {SystemColor} ({Key}); drawing it DeepPink",
                    color.SystemColor, GetKey(color.SystemColor));
        }
        return Brushes.DeepPink;
    }

    private static readonly System.Collections.Generic.HashSet<VbSystemColor> UnresolvedSystemColors = new();

    /// <summary>
    /// The key the Basic provider defines <paramref name="color"/> under (#806), as its <c>GetKey</c> names it: the
    /// program's own system colours, which no theme pack can name. The IDE's chrome keeps the SystemColors keys a pack
    /// restyles, so the design canvas and the Properties window's swatches show what the program will.
    /// </summary>
    public static string GetKey(VbSystemColor color) => Enum.IsDefined(color)
        ? "VBSystemColor." + color
        : throw new ArgumentOutOfRangeException(nameof(color), color, null);
}
