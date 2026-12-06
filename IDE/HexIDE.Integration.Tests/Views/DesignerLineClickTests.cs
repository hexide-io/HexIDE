using System;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;

namespace HexIDE.Integration.Tests.Views;

// VB6 SP6 designer clicks at 96 dpi, from #163 and oracle PR #6041.
// All click coordinates are pixels from the form's client origin.
public class DesignerLineClickTests
{
    [AvaloniaTheory]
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
    public Task Horizontal_selects_the_measured_target(int x, int y, bool selectsLine) =>
        ClickLine(1, 1500, 1500, x, y, selectsLine);

    // The oracle's unexplained left lean leaves h = ±5 and h = ±8 out of the diagonal cases.
    [AvaloniaTheory]
    [InlineData(115, 119, true)]
    [InlineData(116, 119, true)]
    [InlineData(119, 119, true)]
    [InlineData(120, 119, true)]
    [InlineData(121, 119, true)]
    [InlineData(122, 119, true)]
    [InlineData(123, 119, true)]
    [InlineData(113, 119, false)]
    [InlineData(125, 119, false)]
    [InlineData(127, 119, false)]
    [InlineData(129, 119, false)]
    [InlineData(133, 119, false)]
    [InlineData(139, 119, false)]
    [InlineData(159, 119, false)]
    [InlineData(199, 119, false)]
    public Task Thin_diagonal_selects_the_measured_target(int x, int y, bool selectsLine) =>
        ClickLine(1, 300, 3300, x, y, selectsLine);

    [AvaloniaTheory]
    [InlineData(112, 119, true)]
    [InlineData(123, 119, true)]
    [InlineData(124, 119, true)]
    [InlineData(125, 119, true)]
    [InlineData(126, 119, true)]
    [InlineData(109, 119, false)]
    [InlineData(110, 119, false)]
    [InlineData(129, 119, false)]
    [InlineData(131, 119, false)]
    public Task Wide_diagonal_selects_the_measured_target(int x, int y, bool selectsLine) =>
        ClickLine(5, 300, 3300, x, y, selectsLine);

    [AvaloniaTheory]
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
    public Task Shallow_diagonal_selects_the_measured_target(int x, int y, bool selectsLine) =>
        ClickLine(1, 300, 1800, x, y, selectsLine);

    [AvaloniaTheory]
    [InlineData(120, 96, true)]
    [InlineData(120, 104, true)]
    [InlineData(224, 100, true)]
    [InlineData(120, 95, false)]
    [InlineData(120, 105, false)]
    [InlineData(225, 100, false)]
    public Task Wide_horizontal_selects_the_measured_target(int x, int y, bool selectsLine) =>
        ClickLine(3, 1500, 1500, x, y, selectsLine);

    // At 150% the reach stays in designer pixels. 3 above A is outside its box, so only the rule takes it; in screen
    // pixels it would be 4.5 away and out of reach. 4 above is out of reach, where a reach scaled up by 1.5 would
    // take it. 6 beside D is inside its box, so a box-wide hit would take it.
    [AvaloniaTheory]
    [InlineData(1500, 1500, 120, 97, true)]
    [InlineData(1500, 1500, 120, 96, false)]
    [InlineData(300, 3300, 125, 119, false)]
    public Task Distance_is_measured_in_designer_pixels_at_150_percent(int y1, int y2, int x, int y, bool selectsLine) =>
        ClickLine(1, y1, y2, x, y, selectsLine, renderScaling: 1.5);

    private static Task ClickLine(int pen, int y1, int y2, int x, int y, bool selectsLine, double renderScaling = 1)
    {
        var line = new ComponentInstance(LineComponentClass.Instance, "Line1")
            .SetProperty(VBProperties.X1Property, 300d)
            .SetProperty(VBProperties.Y1Property, (double)y1)
            .SetProperty(VBProperties.X2Property, 3300d)
            .SetProperty(VBProperties.Y2Property, (double)y2)
            .SetProperty(VBProperties.BorderWidthProperty, (double)pen);
        return DesignerClickInsideTheBoxTests.ClickInsideBox([line], null, FormattableString.Invariant($"{x},{y}"),
            selectsLine ? "Line1" : "Form1", VBScaleMode.Twip, renderScaling);
    }
}
