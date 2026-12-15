using System.Globalization;
using HexIDE.Printing;

namespace HexIDE.Tests.Printing;

public class PrintLayoutTests
{
    private sealed class FixedMetrics : IPrintTextMetrics
    {
        public int Calls { get; private set; }
        public (double Ascent, double Height) LineMetrics(double size) => (8, 10);
        public double Width(string text, double size)
        {
            Calls++;
            return 6 * new StringInfo(text).LengthInTextElements;
        }
    }

    private static PrintLayoutSettings Settings =>
        new(60, 100, new PrintBounds(0, 0, 60, 100), new PrintMargins(0, 0, 0, 0), 10, 4);

    [Fact]
    public void ClampsEachMarginAgainstHardwareInPoints()
    {
        var settings = Settings with { Hardware = new PrintBounds(10, 3, 47, 80), Margins = new PrintMargins(6, 4, 7, 10) };

        PrintLayout.Body(settings).Should().Be(new PrintBounds(10, 4, 43, 79));
        PrintMargins.Default.Should().Be(new PrintMargins(36, 36, 36, 36));
    }

    [Fact]
    public void WrapAccountsForNumberGutterAndPreservesIndentationAndTabs()
    {
        var snapshot = new PrintSnapshot([new PrintModuleSnapshot("M", [new PrintSourceLine("\tabcdef", 42, 9)])]);
        var pages = PrintLayout.Pages(snapshot, Settings with { LineNumbers = true }, new FixedMetrics());

        var rows = pages.Single().Rows;
        rows.Select(row => row.Text).Should().Equal("M", "    ab", "cd", "ef");
        rows.Select(row => row.X).Should().Equal(0d, 24, 48, 48);
        rows.Select(row => row.Baseline).Should().Equal(8d, 18, 28, 38);
        rows.Select(row => row.OriginalLine).Should().Equal(null, 42, null, null);
    }

    [Fact]
    public void SelectionTabsKeepTheirOriginalStopAndWrapKeepsUnicodeClustersWhole()
    {
        var snapshot = new PrintSnapshot([new PrintModuleSnapshot("M",
            [new PrintSourceLine("\te\u0301Ω😀", 10, 100, "\txy")])]);
        var settings = Settings with { PaperWidth = 24, Hardware = new PrintBounds(0, 0, 24, 100) };

        var rows = PrintLayout.Pages(snapshot, settings, new FixedMetrics()).Single().Rows;

        rows.Select(row => row.Text).Should().Equal("M", "  e\u0301Ω", "😀");
        rows.Select(row => row.X).Should().Equal(0d, 0, 12);
        rows.Should().OnlyContain(row => row.OriginalLine == null);
    }

    [Fact]
    public void StartsEachModuleOnItsOwnPageAndMeasuresPagesOnDemand()
    {
        var snapshot = new PrintSnapshot([.. Enumerable.Range(1, 1000).Select(index =>
            new PrintModuleSnapshot($"M{index}", [new PrintSourceLine("code", 1, 0)]))]);
        var metrics = new FixedMetrics();
        using var pages = PrintLayout.Pages(snapshot, Settings, metrics).GetEnumerator();
        metrics.Calls.Should().Be(0);

        pages.MoveNext().Should().BeTrue();
        pages.Current.Rows.Select(row => row.Text).Should().Equal("M1", "code");
        var firstPageCalls = metrics.Calls;
        firstPageCalls.Should().BeInRange(1, 15);

        pages.MoveNext().Should().BeTrue();
        pages.Current.Rows.Select(row => row.Text).Should().Equal("M2", "code");
        metrics.Calls.Should().Be(firstPageCalls * 2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.MaxValue)]
    public void InvalidFontSizeIsRefused(double size)
    {
        Action act = () => PrintLayout.Body(Settings with { FontSize = size });
        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void InvalidGeometryIsRefused(int kind)
    {
        var settings = kind switch
        {
            0 => Settings with { Hardware = new PrintBounds(0, 0, 61, 100) },
            1 => Settings with { Margins = new PrintMargins(30, 0, 30, 0) },
            _ => Settings with { PaperHeight = double.NaN }
        };
        Action act = () => PrintLayout.Body(settings);
        act.Should().Throw<ArgumentException>();
    }
}
