using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace HexIDE.Runtime.BuiltinTypes;

public static class VBColorAvaloniaExtensions
{
    public static VBColor FromAvaloniaColor(Color color)
    {
        return VBColor.FromColor(color.R, color.G, color.B);
    }
}

public static class VBColorExtensions
{
    public static IBrush ToBrush(this VBColor color)
    {
        if (color.Type != VBColor.ColorType.SystemColor)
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

    /// <summary>The key prefix of the 25 system colours the Basic provider owns (#806).</summary>
    public const string SystemColorKeyPrefix = "VBSystemColor.";

    /// <summary>
    /// The key <paramref name="color"/> is defined under in <c>BuiltinControls/SystemColors.axaml</c>, the provider's own
    /// (#806). A theme pack restyles the IDE's SystemColors keys, never these, so a program's colours are its own.
    /// </summary>
    public static string GetKey(this VbSystemColor color) => Enum.IsDefined(color)
        ? SystemColorKeyPrefix + color
        : throw new ArgumentOutOfRangeException(nameof(color), color, null);
}
