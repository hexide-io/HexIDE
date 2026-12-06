using System;
using HexIDE.Converters;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Tests.Converters;

public class VBColorBrushesTests
{
    // Index 20 is the outer light edge and 22 the inner one; they were crossed once (#5410). Both are the provider's
    // own keys now, which no theme pack can name (#806).
    [Fact]
    public void Button_highlight_and_3D_light_use_the_provider_s_keys()
    {
        VBColorBrushes.GetKey(VbSystemColor.Btnhighlight).Should().Be("VBSystemColor.Btnhighlight");
        VBColorBrushes.GetKey(VbSystemColor._3DLIGHT).Should().Be("VBSystemColor._3DLIGHT");
    }

    [Fact]
    public void System_color_keys_match_the_provider()
    {
        foreach (var color in Enum.GetValues<VbSystemColor>())
            VBColorBrushes.GetKey(color).Should().Be(VBColorExtensions.GetKey(color), "both map {0}", color);
    }
}
