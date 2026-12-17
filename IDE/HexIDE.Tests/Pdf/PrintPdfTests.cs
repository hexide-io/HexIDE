using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using HexIDE.Pdf;
using HexIDE.Printing;
using SkiaSharp;

namespace HexIDE.Tests.Pdf;

public class PrintPdfTests
{
    private const string Fixture = "HexIDE Print Test";
    private static PrintLayoutSettings Settings =>
        new(100, 120, new PrintBounds(0, 0, 100, 120), new PrintMargins(10, 10, 10, 10), 10, 4);

    private static PrintSnapshot Snapshot(string text = "abcdef") =>
        new([new PrintModuleSnapshot("One", [new PrintSourceLine(text, 42, 0)]),
            new PrintModuleSnapshot("Two", [new PrintSourceLine("code", 1, 0)])]);

    [Fact]
    public void WritesTwoPagesWithPaperSizeAndPositionedTextToAFile()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var job = new PrintPdfJob(Snapshot(), Settings with { LineNumbers = true }, Fixture, Fixture,
                new Source(_ => PrintFontFixtures.Candidate()), []);
            using (var output = File.OpenWrite(path))
                job.Write(output).Should().Be(2);

            var bytes = File.ReadAllBytes(path);
            var pdf = Encoding.Latin1.GetString(bytes);
            Regex.Matches(pdf, @"/Type /Page\b").Count.Should().Be(2);
            Regex.Matches(pdf, @"/MediaBox \[0 0 100 120\]").Count.Should().Be(2);
            pdf.Should().Contain("/Count 2").And.Contain("/FontFile2").And.Contain("%%EOF");

            var pages = PdfStreams(bytes).Select(Encoding.Latin1.GetString)
                .Where(stream => stream.ReplaceLineEndings("\n").Contains("BT\n")).ToArray();
            pages.Should().HaveCount(2);
            TextOrigins(pages[0]).Should().Equal((10d, 18d), (34d, 28d), (10d, 28d));
            TextOrigins(pages[1]).Should().Equal((10d, 18d), (28d, 28d), (10d, 28d));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void AStreamFailureReturnsToTheManagedCaller()
    {
        using var job = new PrintPdfJob(Snapshot(), Settings, Fixture, Fixture,
            new Source(_ => PrintFontFixtures.Candidate()), []);
        using var stream = new FailedPdfStream();

        var write = () => job.Write(stream);

        write.Should().Throw<IOException>().WithMessage("PDF disk write failed");
    }

    private sealed class FailedPdfStream : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) =>
            throw new IOException("PDF disk write failed");
    }

    [Theory]
    [InlineData("HexPrintCollection.ttc", (int)PdfFontFailure.CollectionCompanion)]
    [InlineData("HexPrintVariable.ttf", (int)PdfFontFailure.VariableFace)]
    public void RejectedFontBytesCannotReachThePdf(string file, int reason)
    {
        const string requested = "Requested";
        var source = new Source(family => PrintFontFixtures.Candidate(family == requested ? file : "HexPrintTest.ttf"));
        using var job = new PrintPdfJob(Snapshot(), Settings, requested, "Editor", source, []);
        using var output = new MemoryStream();

        job.Write(output).Should().Be(2);

        var bytes = output.ToArray();
        var pdf = Encoding.Latin1.GetString(bytes);
        pdf.Should().Contain("/FontFile2").And.NotContain("/Subtype /Type3");
        var restricted = Encoding.BigEndianUnicode.GetBytes("HexIDE Restricted Companion");
        PdfStreams(bytes).Should().OnlyContain(stream => !Contains(stream, restricted) && !IsCollection(stream));
        Contains(bytes, restricted).Should().BeFalse();
        job.Substitutions.Should().ContainSingle().Which.Should().Be(
            new PdfFontSubstitution(requested, Fixture, (PdfFontFailure)reason));
        source.Requests.Should().Equal(requested, "Editor");
    }

    [Fact]
    public void FallbackChecksTheEditorAndPlatformFacesInOrder()
    {
        var source = new Source(family => family switch
        {
            "Requested" => new PdfFontCandidate(SKData.CreateCopy(PrintFontFixtures.WithEmbeddingBits(2)), 0),
            "Editor" => PrintFontFixtures.Candidate("HexPrintVariable.ttf"),
            "Good" => PrintFontFixtures.Candidate(),
            _ => null
        });

        using var job = new PrintPdfJob(Snapshot(), Settings, "Requested", "Editor", source, ["Absent", "Good", "Unused"]);

        source.Requests.Should().Equal("Requested", "Editor", "Absent", "Good");
        job.Substitutions.Should().ContainSingle().Which.Should().Be(
            new PdfFontSubstitution("Requested", Fixture, PdfFontFailure.RestrictedEmbedding));
    }

    [Fact]
    public void NoApprovedFamilyRefusesBeforeOutput()
    {
        var source = new Source(_ => PrintFontFixtures.Candidate("HexPrintCollection.ttc"));
        using var output = new MemoryStream();

        Action act = () =>
        {
            using var job = new PrintPdfJob(Snapshot(), Settings, "Requested", "Editor", source, []);
            job.Write(output);
        };
        var failure = act.Should().Throw<PdfFontException>().Which;
        failure.Requested.Should().Be("Requested");
        failure.Rejections.Select(rejection => rejection.Reason).Should()
            .Equal(PdfFontFailure.CollectionCompanion, PdfFontFailure.CollectionCompanion);
        output.Length.Should().Be(0);
    }

    [Fact]
    public void GlyphFallbackIsAlsoPreflightedAndReported()
    {
        var normal = PrintFontFixtures.Read();
        var ascii = PrintFontFixtures.AsciiOnly();
        var source = new Source(_ => new PdfFontCandidate(SKData.CreateCopy(ascii), 0))
        {
            Character = _ => new PdfFontCandidate(SKData.CreateCopy(normal), 0)
        };

        using var job = new PrintPdfJob(Snapshot("aΩ"), Settings, Fixture, Fixture, source, []);
        using var output = new MemoryStream();

        job.Write(output).Should().Be(2);
        job.Substitutions.Should().ContainSingle().Which.Reason.Should().Be(PdfFontFailure.MissingGlyphs);
        source.CharacterRequests.Should().Equal(0x3a9);
        source.Character = _ => PrintFontFixtures.Candidate("HexPrintVariable.ttf");
        Action act = () => new PrintPdfJob(Snapshot("aΩ"), Settings, Fixture, Fixture, source, []).Dispose();
        act.Should().Throw<PdfFontException>().Which.Rejections.Should()
            .Contain(rejection => rejection.Reason == PdfFontFailure.VariableFace);
    }

    [Fact]
    public void ShapesLigaturesAndSupplementaryGlyphsWithTheApprovedFace()
    {
        var snapshot = Snapshot("fi e\u0301Ω😀");
        using var text = new PrintText(snapshot, Settings, Fixture, Fixture, new Source(_ => PrintFontFixtures.Candidate()), []);

        text.Shape("fi", 10).Single().Glyphs.Should().ContainSingle();
        text.Width("fi", 10).Should().BeApproximately(6, .001);
        text.Shape("e\u0301Ω😀", 10).SelectMany(run => run.Glyphs).Should().HaveCount(4).And.NotContain((ushort)0);
    }

    [AvaloniaFact]
    public void BidirectionalRunUsesVisualOrderWithTheApprovedFont()
    {
        const string value = "a אב";
        using var text = new PrintText(Snapshot(value), Settings, Fixture, Fixture,
            new Source(_ => PrintFontFixtures.Candidate()), []);

        var runs = text.Shape(value, 10).ToArray();

        runs.SelectMany(run => run.Glyphs).TakeLast(2).Should().Equal(82, 81);
        runs.Select(run => run.Font.Typeface.FamilyName).Should().OnlyContain(name => name == Fixture);
    }

    [Fact]
    public void ARealInstallableFontIsEmbedded()
    {
        var family = OperatingSystem.IsWindows() ? "Consolas" : OperatingSystem.IsMacOS() ? "Menlo" : "DejaVu Sans Mono";
        using var candidate = new PdfFontSource().Family(family);
        candidate.Should().NotBeNull();
        PdfFontFile.Check(candidate!.Data!.AsSpan(), Math.Max(0, candidate.Index)).Should().BeNull();
        using var job = new PrintPdfJob(Snapshot(), Settings, family, family, platformFamilies: []);
        using var output = new MemoryStream();

        job.Write(output).Should().Be(2);

        job.Substitutions.Should().BeEmpty();
        Encoding.Latin1.GetString(output.ToArray()).Should().Contain("/FontFile2").And.Contain("/BaseFont");
    }

    private sealed class Source(Func<string, PdfFontCandidate?> load) : IPdfFontSource
    {
        public Func<int, PdfFontCandidate?>? Character { get; set; }
        public List<string> Requests { get; } = [];
        public List<int> CharacterRequests { get; } = [];
        public PdfFontCandidate? Family(string family)
        {
            Requests.Add(family);
            return load(family);
        }

        public PdfFontCandidate? ForCharacter(string family, int codePoint)
        {
            CharacterRequests.Add(codePoint);
            return Character?.Invoke(codePoint);
        }
    }

    private static bool Contains(byte[] stream, byte[] value) => stream.AsSpan().IndexOf(value) >= 0;
    private static bool IsCollection(byte[] stream) => stream.AsSpan().StartsWith("ttcf"u8);

    private static IEnumerable<byte[]> PdfStreams(byte[] pdf)
    {
        var source = Encoding.Latin1.GetString(pdf);
        foreach (Match stream in Regex.Matches(source, @"(?s)<<((?:(?!<<).)*?)>>\s*stream\r?\n"))
        {
            var dictionary = stream.Groups[1].Value;
            var length = Regex.Match(dictionary, @"/Length (\d+)");
            if (!length.Success)
                continue;
            using var input = new MemoryStream(pdf, stream.Index + stream.Length,
                int.Parse(length.Groups[1].Value, CultureInfo.InvariantCulture));
            using var expanded = new MemoryStream();
            if (dictionary.Contains("/FlateDecode"))
            {
                using var inflater = new ZLibStream(input, CompressionMode.Decompress);
                inflater.CopyTo(expanded);
            }
            else
                input.CopyTo(expanded);

            yield return expanded.ToArray();
        }
    }

    // Rounded to a thousandth of a point. On macOS arm64 the same page printed 18.000031 where Windows and Linux print 18
    // (main's macOS job, 12-16; #6249), likely from single-precision arithmetic in Skia (reasoned, not checked). A
    // thousandth of a point is far below anything a reader can see, and far above that noise.
    private static IEnumerable<(double X, double Y)> TextOrigins(string content) =>
        Regex.Matches(content, @"1 0 0 -1 ([0-9.]+) ([0-9.]+) Tm").Select(match =>
            (Math.Round(double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), 3),
                Math.Round(double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), 3)));
}
