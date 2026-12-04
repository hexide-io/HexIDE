using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.ProjectElements;

/// <summary>
/// Applies the measured default client size of 4560 × 3015 twips at left 120 and top 465 twips.
/// See the remarks on <see cref="FormDefinition.NewForm"/> for the measurement.
/// </summary>
public static class NewFormClientRectangle
{
    private const double TwipsPerPixel = 15;

    public static void Apply(ComponentInstance root)
    {
        root
            .SetProperty(VBProperties.WidthProperty, 4560 / TwipsPerPixel)
            .SetProperty(VBProperties.HeightProperty, 3015 / TwipsPerPixel)
            .SetProperty(VBProperties.LeftProperty, 120 / TwipsPerPixel)
            .SetProperty(VBProperties.TopProperty, 465 / TwipsPerPixel);
    }
}
