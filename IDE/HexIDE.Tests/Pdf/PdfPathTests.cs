using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HexIDE.Pdf;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Printing;
using SkiaSharp;

namespace HexIDE.Tests.Pdf;

public class PdfPathTests
{
    private static PdfPage Page(params PdfPageItem[] items) => new(595.32f, 841.92f, items);

    // #7107, oracle PR #7328 supplies the width and dash lengths used as PDF test inputs.
    private static PdfPath Line() => new([new PdfMoveTo(72, 72), new PdfLineTo(288, 72)])
    {
        Stroke = new PdfStroke(0.375f, SKColors.Black, SKStrokeCap.Round, SKStrokeJoin.Round),
    };

    private static PdfPath Box() => new([
        new PdfMoveTo(120, 120), new PdfLineTo(200, 120), new PdfLineTo(200, 200),
        new PdfLineTo(120, 200), new PdfLineTo(120, 120), new PdfClose(),
    ]);

    [Fact]
    public void StrokesARoundLine()
    {
        var pdf = Write(Page(Line()));

        Content(pdf).Should().Contain("72 72 m\n288 72 l\nS\n");
        PdfText(pdf).Should().MatchRegex(@"(?m)^/LW \.375$").And.Contain("/LC 1\n").And.Contain("/LJ 1\n");
    }

    [Fact]
    public void StrokesAClosedMitredBox()
    {
        var box = Box() with { Stroke = new PdfStroke(1.2f, SKColors.Black, SKStrokeCap.Butt, SKStrokeJoin.Miter) };
        var pdf = Write(Page(box));

        Content(pdf).Should().Contain("120 120 80 80 re\nS\n");
        PdfText(pdf).Should().MatchRegex(@"(?m)^/LW 1\.2\d*$").And.Contain("/LJ 0\n").And.Contain("/ML 10\n");
    }

    [Fact]
    public void DashesTheLine()
    {
        var line = Line();
        var dashed = line with { Stroke = line.Stroke! with { Dashes = [2.25f, 0.75f] } };

        var content = Content(Write(Page(dashed)));

        // Skia expands the dash effect to filled outlines. These are the starts of its first two dashes.
        content.Should().Contain("72 71.8125 m\n74.25 71.8125 l\n")
            .And.Contain("h\n75 71.8125 m\n77.25 71.8125 l\n").And.Contain("h\nf\n");
        content.Should().NotBe(Content(Write(Page(line))));
    }

    [Fact]
    public async Task PrinterBoxDashesLeftFromItsTopRightCorner()
    {
        // The dash starts at (144, 252) points and runs left (#7107 round 2 and oracle PR #7328).
        var output = new RecordingOutput();
        var interpreter = new BasicInterpreter(Substitute.For<IBasicStandardLibrary>(), new ModuleExecutionContext(),
            new ExecutionEnvironment(), """
                Printer.DrawStyle = 1
                Printer.Line (1440, 5040)-(2880, 5760), , B
                Printer.EndDoc
                """)
        {
            PrinterRegion = new RegionInfo("DE"),
            PrinterOutput = output,
        };

        await interpreter.Execute();

        // Skia expands the dashes into filled outlines and can emit another dash first.
        output.Pages.Should().ContainSingle();
        Content(Write(output.Pages.Single())).Should().Contain("144 252.1875 m\n141.75 252.1875 l\n");
    }

    private sealed class RecordingOutput : IPrinterOutput
    {
        internal List<PdfPage> Pages { get; } = [];

        public void Deliver(string title, IReadOnlyList<PdfPage> pages, int copies = 1) => Pages.AddRange(pages);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FillsBeforeStroking(bool evenOdd)
    {
        var box = Box() with { Fill = new PdfFill(SKColors.Red, evenOdd), Stroke = Line().Stroke };

        var fill = evenOdd ? "f*" : "f";

        Content(Write(Page(box))).Should().MatchRegex(
            $@"1 0 0 RG 1 0 0 rg\n120 120 80 80 re\n{Regex.Escape(fill)}\n0 0 0 RG 0 0 0 rg\n/G\d+ gs\n120 120 80 80 re\nS\n");
    }

    [Fact]
    public void DrawsACubicCurve()
    {
        var curve = new PdfPath([new PdfMoveTo(100, 100), new PdfCurveTo(100, 73.5f, 121.49f, 52, 148, 52)])
        {
            Stroke = Line().Stroke,
        };

        Content(Write(Page(curve))).Should().Contain("100 100 m\n100 73.5 121.489998 52 148 52 c\nS\n");
    }

    [Fact]
    public void DrawsThePathBetweenTextRuns()
    {
        using var font = PdfFont.Open(PrintFontFixtures.Candidate()).Font!;
        var path = Box() with { Fill = new PdfFill(SKColors.Red, true) };

        var content = Content(Write(Page(Text(font, 60), path, Text(font, 240))));

        content.Should().MatchRegex(@"(?s)20 60 Tm\n.*?ET\n.*?120 120 80 80 re\nf\*\n.*?BT\n.*?20 240 Tm\n");
    }

    [Fact]
    public void TheFontSubsetKeepsThePath()
    {
        using var font = PdfFont.Open(PrintFontFixtures.Candidate()).Font!;
        var path = Box() with { Fill = new PdfFill(SKColors.Red, true) };
        var page = Page(Text(font, 60), path, Text(font, 240));

        var pdf = Write(page, subset: true);

        var source = PdfText(pdf);
        Regex.Matches(source, @"/Type /Page\b").Should().ContainSingle();
        var fontStream = Regex.Match(source, @"/Length1 (\d+)\n/Filter /FlateDecode");
        fontStream.Success.Should().BeTrue();
        int.Parse(fontStream.Groups[1].ValueSpan, CultureInfo.InvariantCulture).Should().BeLessThan((int)font.Data.Size);
        Content(pdf).Should().Contain("120 120 80 80 re\nf*\n").And.Be(Content(Write(page)));
    }

    [Fact]
    public void APageOfPathsNeedsNoFont()
    {
        var pdf = Write(Page(Line()), subset: true);

        var source = PdfText(pdf);
        Regex.Matches(source, @"/Type /Page\b").Should().ContainSingle();
        source.Should().NotContain("/Type /Font");
        Content(pdf).Should().Contain("72 72 m\n288 72 l\nS\n");
    }

    [Fact]
    public void ClipsAPathCrossingThePageEdge()
    {
        var path = Line() with { Segments = [new PdfMoveTo(-100, 400), new PdfLineTo(100, 400)] };

        Content(Write(Page(path))).Should().MatchRegex(
            @"(?s)\nq\n0 0 595\.32001 841\.91998 re\nW\* n\n.*?-100 400 m\n100 400 l\nS\nQ\n");
    }

    [Fact]
    public void APathWhollyOutsideThePageIsCulled()
    {
        var path = Line() with { Segments = [new PdfMoveTo(-200, -200), new PdfLineTo(-100, -100)] };

        Content(Write(Page(path))).Should().Be(Content(Write(Page())));
    }

    [Fact]
    public void APathWithNoFillOrStrokeDrawsNothing() =>
        Content(Write(Page(Box()))).Should().Be(Content(Write(Page())));

    [Fact]
    public void RunsReturnsOnlyTextInOrder()
    {
        using var font = PdfFont.Open(PrintFontFixtures.Candidate()).Font!;
        var first = Text(font, 60);
        var second = Text(font, 240);

        Page(first, Line(), second).Runs.Should().Equal(first, second);
    }

    private static PdfGlyphRun Text(PdfFont font, float baseline) =>
        new(font, 10, 20, baseline, "A", [font.Typeface.GetGlyph('A')], [new SKPoint()], [0]);

    private static string PdfText(byte[] pdf) => Encoding.Latin1.GetString(pdf).ReplaceLineEndings("\n");

    private static string Content(byte[] pdf) => PdfText(PdfTestStreams.Read(pdf).First());

    private static byte[] Write(PdfPage page, bool subset = false)
    {
        using var stream = new MemoryStream();
        (subset ? PdfPageWriter.Write(stream, [page]) : PdfPageWriter.WriteSkia(stream, [page])).Should().Be(1);
        return stream.ToArray();
    }
}
