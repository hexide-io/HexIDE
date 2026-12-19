using HexIDE.Pdf;
using HexIDE.Runtime.Printing;
using SkiaSharp;

namespace HexIDE.Runtime.Tests;

// #7107 round 2 uses oracle PR #7328's VB6 SP6 measurements in native code and p-code on Microsoft Print to PDF.
public partial class PrinterPrintTests
{
    [Fact]
    public async Task Scaled_line_rounds_pixels_but_keeps_its_position_in_twips()
    {
        var path = (await DrawOnPrinter("""
            Printer.Scale (0, 0)-(100, 100)
            Printer.Line (10, 60)-(90, 60)
            Debug.Print Printer.CurrentX
            """)).Should().ContainSingle().Subject;

        AssertLine(path, 496, 4210, 4465, 4210);
        AssertStroke(path, 0.375f, SKColors.Black);
        debug.Should().ContainSingle().Which.Value.Should().BeOfType<float>().Which.Should().BeApproximately(89.99664f, 1e-4f);
    }

    [Theory]
    [InlineData(-1440, 14400, 1440, -600, 6000, 600)]
    [InlineData(20000, 20000, 21440, 8333, 8333, 8933)]
    public async Task Off_page_line_reaches_the_writer_for_clipping(int x1, int y, int x2, int px1, int py, int px2)
    {
        var path = (await DrawOnPrinter($"""
            On Error Resume Next
            Printer.CurrentX = {x1}
            Printer.Line ({x1}, {y})-({x2}, {y})
            Debug.Print Err.Number, Printer.CurrentX, Printer.CurrentY
            """)).Should().ContainSingle().Subject;

        AssertLine(path, px1, py, px2, py);
        AssertDebugLog([new(0L), new((float)x2), new((float)y)]);
    }

    [Theory]
    [InlineData(1, 0.375f)]
    [InlineData(2, 0.24f)]
    [InlineData(3, 0.36f)]
    [InlineData(10, 1.2f)]
    public async Task Line_pen_has_the_measured_width_and_round_ends(int width, float points)
    {
        var path = (await DrawOnPrinter($"""
            Printer.DrawWidth = {width}
            Printer.Line (1440, 1440)-(2880, 1440)
            """)).Should().ContainSingle().Subject;

        AssertLine(path, 600, 600, 1200, 600);
        AssertStroke(path, points, SKColors.Black);
    }

    [Theory]
    [InlineData(1, 0.375f, SKStrokeJoin.Round)]
    [InlineData(10, 1.2f, SKStrokeJoin.Miter)]
    public async Task Box_outline_starts_at_its_second_x_and_first_y(int width, float points, SKStrokeJoin join)
    {
        var path = (await DrawOnPrinter($"""
            Printer.DrawWidth = {width}
            Printer.Line (1440, 5040)-(2880, 5760), , B
            """)).Should().ContainSingle().Subject;

        AssertBoxOutline(path, 600, 2100, 1200, 2400);
        AssertStroke(path, points, SKColors.Black, join);
    }

    [Fact]
    public async Task Reversed_solid_unfilled_box_keeps_its_edges_and_moves_to_the_second_point()
    {
        // #7107 round 2 permits a reversed solid, unfilled box because its outline has the same edges.
        var path = (await DrawOnPrinter("""
            Printer.Line (2880, 5760)-(1440, 5040), , B
            Debug.Print Printer.CurrentX, Printer.CurrentY
            """)).Should().ContainSingle().Subject;

        path.Segments.OfType<PdfMoveTo>().Should().ContainSingle();
        path.Segments.OfType<PdfLineTo>().Should().HaveCount(3);
        path.Segments[^1].Should().BeOfType<PdfClose>();
        path.Segments.Take(4).Select(segment => segment is PdfMoveTo move ? (move.X, move.Y)
            : (((PdfLineTo)segment).X, ((PdfLineTo)segment).Y)).Should().BeEquivalentTo(
                [(144f, 288f), (72f, 288f), (72f, 252f), (144f, 252f)]);
        AssertStroke(path, 0.375f, SKColors.Black);
        AssertDebugLog([new(1440f), new(5040f)]);
    }

    [Theory]
    [InlineData(1, 2.25f, 0.75f)]
    [InlineData(2, 0.375f, 0.375f)]
    [InlineData(3, 1.125f, 0.75f)]
    [InlineData(4, 1.125f, 0.375f)]
    [InlineData(6)]
    public async Task Thin_line_uses_the_measured_dashes(int style, params float[] dashes)
    {
        var path = (await DrawOnPrinter($"""
            Printer.DrawStyle = {style}
            Printer.Line (1440, 1440)-(2880, 1440)
            """)).Should().ContainSingle().Subject;

        AssertStroke(path, 0.375f, SKColors.Black);
        path.Stroke!.Dashes.Should().Equal(dashes);
    }

    [Fact]
    public async Task Dashed_box_starts_its_dash_pattern_at_the_top_right()
    {
        var path = (await DrawOnPrinter("""
            Printer.DrawStyle = 1
            Printer.Line (1440, 5040)-(2880, 5760), , B
            """)).Should().ContainSingle().Subject;

        AssertBoxOutline(path, 600, 2100, 1200, 2400);
        AssertStroke(path, 0.375f, SKColors.Black);
        path.Stroke!.Dashes.Should().Equal(2.25f, 0.75f);
    }

    [Theory]
    [InlineData(1, "(5760, 1440)-(7200, 2160)", 2400, 600, 3000, 900, 0.375f, SKStrokeJoin.Round)]
    [InlineData(10, "(3600, 2880)-(5040, 3600)", 1505, 1205, 2095, 1495, 1.2f, SKStrokeJoin.Miter)]
    public async Task Inside_solid_box_only_insets_the_thick_pen(int width, string corners,
        int x1, int y1, int x2, int y2, float points, SKStrokeJoin join)
    {
        var path = (await DrawOnPrinter($"""
            Printer.DrawWidth = {width}
            Printer.DrawStyle = 6
            Printer.Line {corners}, , B
            """)).Should().ContainSingle().Subject;

        AssertBoxOutline(path, x1, y1, x2, y2);
        AssertStroke(path, points, SKColors.Black, join);
        path.Stroke!.Dashes.Should().BeEmpty();
    }

    [Fact]
    public async Task Thick_line_ignores_dashes()
    {
        var path = (await DrawOnPrinter("""
            Printer.DrawWidth = 2
            Printer.DrawStyle = 1
            Printer.Line (1440, 1440)-(2880, 1440)
            """)).Should().ContainSingle().Subject;

        AssertStroke(path, 0.24f, SKColors.Black);
        path.Stroke!.Dashes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData(", , B")]
    public async Task Invisible_pen_opens_a_blank_page_and_moves_to_the_end(string box)
    {
        (await DrawOnPrinter($"""
            Printer.DrawStyle = 5
            Printer.Line (1440, 1440)-(2880, 2160){box}
            Debug.Print Printer.CurrentX, Printer.CurrentY
            """)).Should().BeEmpty();
        AssertDebugLog([new(2880f), new(2160f)]);
    }

    [Theory]
    [InlineData("RGB(255, 0, 0), BF", true)]
    [InlineData(", B", false)]
    public async Task Filled_box_draws_its_interior_before_its_outline(string arguments, bool bf)
    {
        var paths = await DrawOnPrinter($"""
            Printer.ForeColor = vbRed
            Printer.FillColor = vbGreen
            Printer.FillStyle = {(bf ? 1 : 0)}
            Printer.Line (5760, 6480)-(7200, 7200), {arguments}
            """);

        paths.Should().HaveCount(2);
        AssertFill(paths[0], 2401, 2701, 3000, 3000, bf ? SKColors.Red : new SKColor(0, 255, 0));
        AssertBoxOutline(paths[1], 2400, 2700, 3000, 3000);
        AssertStroke(paths[1], 0.375f, SKColors.Red);
    }

    [Fact]
    public async Task Colour_depends_on_the_statement_and_the_argument_does_not_change_the_pen()
    {
        var paths = await DrawOnPrinter("""
            Printer.ForeColor = vbRed
            Printer.Line (1440, 1440)-(2880, 1440)
            Printer.Line (1440, 1440)-(2880, 2160), , B
            Printer.Line (1440, 1440)-(2880, 2160), , BF
            Printer.PSet (1440, 1440)
            Printer.DrawWidth = 10
            Printer.PSet (1440, 1440)
            Printer.DrawWidth = 3
            Printer.Line (1440, 1440)-(2880, 1440), vbBlue
            Printer.Line (1440, 1440)-(2880, 1440)
            Debug.Print Printer.ForeColor
            """);

        paths.Select(path => path.Stroke?.Color ?? path.Fill!.Color).Should().Equal(
            SKColors.Black, SKColors.Red, SKColors.Red, SKColors.Red, SKColors.Red,
            SKColors.Black, SKColors.Blue, SKColors.Black);
        AssertDebugLog([new(255L)]);
    }

    [Theory]
    [InlineData(1, 0f)]
    [InlineData(2, 0.24f)]
    [InlineData(10, 1.2f)]
    public async Task PSet_draws_a_pixel_square_or_a_round_dot(int width, float points)
    {
        var path = (await DrawOnPrinter($"""
            Printer.DrawWidth = {width}
            Printer.CurrentX = 1440
            Printer.CurrentY = 1440
            Printer.PSet (0, 0)
            Debug.Print Printer.CurrentX, Printer.CurrentY
            """)).Should().ContainSingle().Subject;

        if (width == 1)
            AssertFill(path, 0, 0, 1, 1, SKColors.Black);
        else
        {
            AssertLine(path, 0, 0, 0, 1);
            AssertStroke(path, points, SKColors.Black);
            path.Stroke!.Dashes.Should().BeEmpty();
        }
        AssertDebugLog([new(0f), new(0f)]);
    }

    [Fact]
    public async Task Step_is_relative_to_the_current_position_then_to_the_start_point()
    {
        var paths = await DrawOnPrinter("""
            Printer.CurrentX = 1440
            Printer.CurrentY = 7920
            Printer.Line -Step(1440, 0)
            Debug.Print Printer.CurrentX, Printer.CurrentY
            Printer.Line Step(720, 0)-Step(1440, 720)
            Debug.Print Printer.CurrentX, Printer.CurrentY
            """);

        paths.Should().HaveCount(2);
        AssertLine(paths[0], 600, 3300, 1200, 3300);
        AssertLine(paths[1], 1500, 3300, 2100, 3600);
        AssertDebugLog([new(2880f), new(7920f), new(5040f), new(8640f)]);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(13)]
    public async Task Draw_mode_emits_the_same_pen_over_a_filled_box(int mode)
    {
        var paths = await DrawOnPrinter($"""
            Printer.DrawMode = {mode}
            Printer.Line (1440, 1440)-(2880, 2160), , BF
            Printer.Line (1440, 1800)-(2880, 1800)
            """);

        paths.Should().HaveCount(3);
        AssertFill(paths[0], 601, 601, 1200, 900, SKColors.Black);
        AssertStroke(paths[1], 0.375f, SKColors.Black);
        AssertLine(paths[2], 600, 750, 1200, 750);
        AssertStroke(paths[2], 0.375f, SKColors.Black);
    }

    [Fact]
    public async Task Line_can_be_the_only_output()
    {
        var path = (await DrawOnPrinter("Printer.Line (1440, 1440)-(2880, 2160)")).Should().ContainSingle().Subject;

        AssertLine(path, 600, 600, 1200, 900);
    }

    [Fact]
    public async Task Print_after_a_line_starts_at_its_second_point()
    {
        var output = new RecordingOutput();
        await RunWithDevice("""
            Printer.Line (0, 0)-(1440, 1440)
            Printer.Print "Hello";
            Printer.EndDoc
            """, output);

        var items = output.Jobs.Should().ContainSingle().Subject.Pages.Should().ContainSingle().Subject.Items.ToArray();
        items.Should().HaveCount(2);
        items[0].Should().BeOfType<PdfPath>();
        var text = items[1].Should().BeOfType<PdfGlyphRun>().Which;
        text.X.Should().Be(72);
        text.Baseline.Should().Be(81); // 600 pixels down plus the fixture's 75-pixel ascent.
    }

    [Theory]
    [InlineData("Dim o As Object\nSet o = Printer\no.Line (120, 120)-(240, 240)", "Line through an Object")]
    [InlineData("Dim o As Object\nSet o = Printer\no.PSet (240, 240)", "PSet through an Object")]
    [InlineData("Printer.DrawMode = 4\nPrinter.Line (120, 120)-(240, 240)", "Drawing with DrawMode other than 6, 7 or 13")]
    [InlineData("Printer.Line (120, 120)-(240, 240), &H80000005", "Drawing with this colour")]
    [InlineData("Printer.Line (120, 120)-(240, 240), &H1000000", "Drawing with this colour")]
    [InlineData("Printer.FillStyle = 0\nPrinter.FillColor = &H80000005\nPrinter.Line (120, 120)-(240, 240), , B", "Drawing with this FillColor")]
    [InlineData("Printer.FillStyle = 0\nPrinter.FillColor = &H1000000\nPrinter.Line (120, 120)-(240, 240), , B", "Drawing with this FillColor")]
    [InlineData("Printer.FillStyle = 0\nPrinter.FillColor = &H2000000\nPrinter.Line (120, 120)-(240, 240), , B", "Drawing with this FillColor")]
    [InlineData("Printer.PSet (240, 240), vbRed", "PSet with a colour argument")]
    [InlineData("Printer.DrawStyle = 1\nPrinter.PSet (240, 240)", "PSet with DrawStyle other than 0")]
    [InlineData("Printer.DrawWidth = 2\nPrinter.ForeColor = vbRed\nPrinter.PSet (240, 240)", "A thick PSet in a ForeColor other than black")]
    [InlineData("Printer.Line (120, 120)-(240, 240), vbRed, B", "A B box with a colour argument")]
    [InlineData("Printer.DrawWidth = 2\nPrinter.Line (120, 120)-(240, 240), , B", "A box at DrawWidth other than 1 or 10")]
    [InlineData("Printer.DrawWidth = 10\nPrinter.DrawStyle = 1\nPrinter.Line (120, 120)-(240, 240), , B", "A dashed box above DrawWidth 1")]
    [InlineData("Printer.DrawWidth = 10\nPrinter.ForeColor = vbRed\nPrinter.Line (120, 120)-(240, 240), , B", "A box above DrawWidth 1 in a ForeColor other than black")]
    [InlineData("Printer.DrawWidth = 10\nPrinter.Line (120, 120)-(240, 240), , BF", "A filled box above DrawWidth 1 or with DrawStyle")]
    [InlineData("Printer.DrawStyle = 1\nPrinter.FillStyle = 0\nPrinter.Line (120, 120)-(240, 240), , B", "A filled box above DrawWidth 1 or with DrawStyle")]
    [InlineData("Printer.FillStyle = 2\nPrinter.Line (120, 120)-(240, 240), , B", "Drawing with FillStyle 2 to 7")]
    [InlineData("Printer.FillStyle = 0\nPrinter.Line (120, 120)-(240, 240), , BF", "BF with FillStyle other than 1")]
    [InlineData("Printer.Line (240, 120)-(120, 240), , BF", "A box whose first point isn't its top left corner")]
    [InlineData("Printer.DrawStyle = 1\nPrinter.Line (120, 240)-(240, 120), , B", "A box whose first point isn't its top left corner")]
    [InlineData("Printer.DrawWidth = 10\nPrinter.DrawStyle = 6\nPrinter.Line (240, 120)-(120, 240), , B", "A box whose first point isn't its top left corner")]
    [InlineData("Printer.DrawWidth = 10\nPrinter.DrawStyle = 6\nPrinter.Line (120, 120)-(144, 240), , B", "A DrawStyle 6 box no wider than its pen")]
    [InlineData("Printer.DrawWidth = 10\nPrinter.DrawStyle = 6\nPrinter.Line (120, 120)-(240, 144), , B", "A DrawStyle 6 box no wider than its pen")]
    [InlineData("Printer.Line (120, 120)-(121, 240), , B", "An empty box")]
    [InlineData("Printer.Line (120, 120)-(240, 121), , B", "An empty box")]
    [InlineData("Printer.Line (120, 120)-(121, 121)", "A line of no length")]
    [InlineData("Printer.Line (120, 120)-(3000000000#, 240)", "Drawing more than 2^31 twips from the page")]
    [InlineData("Printer.PSet (-3000000000#, 240)", "Drawing more than 2^31 twips from the page")]
    public async Task Drawing_refusal_keeps_the_page_and_position(string statement, string member)
    {
        var output = new RecordingOutput();
        var interpreter = InterpreterWithDevice($"""
            Printer.Print
            Printer.CurrentX = 1440
            Printer.CurrentY = 2160
            On Error Resume Next
            {statement}
            Debug.Print "resumed"
            """, output);
        try
        {
            var run = () => interpreter.Execute();
            await run.Should().ThrowAsync<NotImplementedException>().WithMessage($"Printer.{member} is not implemented (#7107)");
            debug.Should().BeEmpty();
            interpreter.Err.Number.Should().Be(0);
            var printer = interpreter.UnclaimedLibraryObject("Printer")!.Value.Value.Should().BeOfType<VbPrinter>().Which;
            printer.TryGetProperty("CurrentX", out var x).Should().BeTrue();
            printer.TryGetProperty("CurrentY", out var y).Should().BeTrue();
            x.Value.Should().Be(1440f);
            y.Value.Should().Be(2160f);
            interpreter.FinishPrinting();
            output.Jobs.Should().ContainSingle().Subject.Pages.Should().ContainSingle().Subject.Items.Should().BeEmpty();
        }
        finally
        {
            interpreter.DiscardPrinting();
        }
    }

    private async Task<PdfPath[]> DrawOnPrinter(string code)
    {
        var output = new RecordingOutput();
        await RunWithDevice(code + Environment.NewLine + "Printer.EndDoc", output);
        return output.Jobs.Should().ContainSingle().Subject.Pages.Should().ContainSingle().Subject.Items
            .Select(item => item.Should().BeOfType<PdfPath>().Which).ToArray();
    }

    private static float Point(int pixels) => (float)(pixels * 0.12);

    private static void AssertLine(PdfPath path, int x1, int y1, int x2, int y2) =>
        path.Segments.Should().Equal(new PdfMoveTo(Point(x1), Point(y1)), new PdfLineTo(Point(x2), Point(y2)));

    private static void AssertBoxOutline(PdfPath path, int x1, int y1, int x2, int y2) =>
        path.Segments.Should().Equal(new PdfMoveTo(Point(x2), Point(y1)), new PdfLineTo(Point(x1), Point(y1)),
            new PdfLineTo(Point(x1), Point(y2)), new PdfLineTo(Point(x2), Point(y2)), new PdfClose());

    private static void AssertFill(PdfPath path, int x1, int y1, int x2, int y2, SKColor color)
    {
        path.Stroke.Should().BeNull();
        path.Fill.Should().Be(new PdfFill(color, EvenOdd: false));
        path.Segments.Should().Equal(new PdfMoveTo(Point(x1), Point(y1)), new PdfLineTo(Point(x2), Point(y1)),
            new PdfLineTo(Point(x2), Point(y2)), new PdfLineTo(Point(x1), Point(y2)), new PdfClose());
    }

    private static void AssertStroke(PdfPath path, float width, SKColor color, SKStrokeJoin join = SKStrokeJoin.Round)
    {
        path.Fill.Should().BeNull();
        path.Stroke.Should().NotBeNull();
        path.Stroke!.Width.Should().Be(width);
        path.Stroke.Color.Should().Be(color);
        path.Stroke.Cap.Should().Be(SKStrokeCap.Round);
        path.Stroke.Join.Should().Be(join);
        path.Stroke.MiterLimit.Should().Be(10);
    }
}
