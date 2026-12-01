using Avalonia;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.ViewModels;

// VB6 SP6 designer clicks at 96 dpi, from #163 and oracle PR #6041.
public class DesignerLineHitTestTests
{
    [Theory]
    [InlineData(120, 97, true)]
    [InlineData(120, 98, true)]
    [InlineData(120, 99, true)]
    [InlineData(120, 100, true)]
    [InlineData(120, 101, true)]
    [InlineData(120, 102, true)]
    [InlineData(120, 103, true)]
    [InlineData(220, 100, true)]
    [InlineData(221, 100, true)]
    [InlineData(221, 102, true)]
    [InlineData(222, 100, true)]
    [InlineData(223, 100, true)]
    [InlineData(17, 100, true)]
    [InlineData(18, 100, true)]
    [InlineData(19, 100, true)]
    [InlineData(120, 96, false)]
    [InlineData(120, 104, false)]
    [InlineData(224, 100, false)]
    [InlineData(225, 100, false)]
    [InlineData(16, 100, false)]
    [InlineData(15, 100, false)]
    [InlineData(222, 103, false)]
    [InlineData(223, 102, false)]
    public void Horizontal_segment_hit_matches_the_measured_click(int x, int y, bool expected) =>
        ComponentInstanceViewModel.IsWithinLineHitArea(new Point(x, y), new Point(20, 100), new Point(220, 100), 1)
            .Should().Be(expected);

    [Theory]
    [InlineData(120, 67, true)]
    [InlineData(120, 73, true)]
    [InlineData(113, 70, true)]
    [InlineData(127, 70, true)]
    [InlineData(120, 66, false)]
    [InlineData(120, 74, false)]
    [InlineData(120, 65, false)]
    [InlineData(120, 75, false)]
    [InlineData(111, 70, false)]
    [InlineData(129, 70, false)]
    public void Shallow_diagonal_segment_hit_matches_the_measured_click(int x, int y, bool expected) =>
        ComponentInstanceViewModel.IsWithinLineHitArea(new Point(x, y), new Point(20, 20), new Point(220, 120), 1)
            .Should().Be(expected);
}
