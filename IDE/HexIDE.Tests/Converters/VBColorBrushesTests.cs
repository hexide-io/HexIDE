using System;
using Classic.CommonControls;
using HexIDE.Converters;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Tests.Converters;

public class VBColorBrushesTests
{
    [Fact]
    public void Button_highlight_uses_the_outer_light_brush() =>
        VBColorBrushes.GetKey(VbSystemColor.Btnhighlight).Should().Be(SystemColors.ControlLightLightBrushKey);

    [Fact]
    public void Three_D_light_uses_the_inner_light_brush() =>
        VBColorBrushes.GetKey(VbSystemColor._3DLIGHT).Should().Be(SystemColors.ControlLightBrushKey);

    [Fact]
    public void System_color_keys_match_the_provider()
    {
        foreach (var color in Enum.GetValues<VbSystemColor>())
            VBColorBrushes.GetKey(color).Should().Be(VBColorExtensions.GetKey(color), "both map {0}", color);
    }
}
