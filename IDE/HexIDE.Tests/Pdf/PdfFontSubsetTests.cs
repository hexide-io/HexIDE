using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using HexIDE.Pdf;
using HexIDE.Printing;
using SkiaSharp;
using Xunit.Sdk;

namespace HexIDE.Tests.Pdf;

public class PdfFontSubsetTests
{
    private const string Courier = "Courier New";
    private const string YuGothic = "Yu Gothic UI";
    private const string FontStream = @"<</Length1 ([0-9]+)\n/Filter /FlateDecode\n/Length ([0-9]+)>> stream\n";
    private static PrintLayoutSettings Settings =>
        new(612, 792, new PrintBounds(0, 0, 612, 792), new PrintMargins(36, 36, 36, 36), 10, 4);

    private static PrintSnapshot Snapshot(string text) =>
        new([new PrintModuleSnapshot("Module1", [new PrintSourceLine(text, 1, 0)])]);

    [Theory]
    [InlineData("Hello", false, 100_000)]
    [InlineData("Hello 日本語", true, 1_000_000)]
    public void AOnePageListingStaysSmall(string value, bool fallback, int limit)
    {
        var source = RequireProbeFonts(fallback);
        using var job = new PrintPdfJob(Snapshot(value), Settings, Courier, Courier, source, []);
        using var output = new MemoryStream();

        job.Write(output).Should().Be(1);

        output.Length.Should().BeLessThan(limit);
        if (fallback)
            job.Substitutions.Should().ContainSingle().Which.Used.Should().Be(YuGothic);
        else
            job.Substitutions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Hello", false)]
    [InlineData("Hello 日本語", true)]
    public async Task SubsettingPreservesExtractedTextAndRenderedPixels(string value, bool fallback)
    {
        var source = RequireProbeFonts(fallback);
        using var text = new PrintText(Snapshot(value), Settings, Courier, Courier, source, []);
        var runs = new List<PdfGlyphRun>();
        var x = 36f;
        foreach (var run in text.Shape(value, 10))
        {
            runs.Add(new PdfGlyphRun(run.Font, 10, x, 54, run.Text, run.Glyphs, run.Positions, run.Clusters));
            x += (float)run.Width;
        }
        PdfPage[] pages = [new(612, 792, runs)];
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var original = Path.Combine(directory.FullName, "original");
            var subset = Path.Combine(directory.FullName, "subset");
            using (var stream = File.Create(original + ".pdf"))
                PdfPageWriter.WriteSkia(stream, pages).Should().Be(1);
            using (var stream = File.Create(subset + ".pdf"))
                PdfPageWriter.Write(stream, pages).Should().Be(1);
            foreach (var path in new[] { original, subset })
            {
                await RunPoppler("pdftotext", path + ".pdf", path + ".txt");
                await RunPoppler("pdftoppm", "-r", "150", "-singlefile", path + ".pdf", path);
            }

            var cancellation = TestContext.Current.CancellationToken;
            var originalText = await File.ReadAllTextAsync(original + ".txt", cancellation);
            originalText.Should().Contain(value);
            (await File.ReadAllTextAsync(subset + ".txt", cancellation)).Should().Be(originalText);
            var originalPixels = await File.ReadAllBytesAsync(original + ".ppm", cancellation);
            var subsetPixels = await File.ReadAllBytesAsync(subset + ".ppm", cancellation);
            subsetPixels.AsSpan().SequenceEqual(originalPixels).Should().BeTrue("the same glyphs should render at 150 DPI");
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact(Skip = "Skia's CoreText loader only opens index zero from a collection stream", SkipWhen = nameof(IsMacOS))]
    public void ACollectionStreamBecomesTheSelectedTrueTypeFace()
    {
        using var face = OpenSecondCollectionFace();
        using var original = new MemoryStream();
        using var output = new MemoryStream();
        PdfPage[] pages = [new(100, 100, [DrawA(face, 10)])];
        PdfPageWriter.WriteSkia(original, pages).Should().Be(1);

        PdfPageWriter.Write(output, pages).Should().Be(1);

        var bytes = output.ToArray();
        var pdf = Encoding.Latin1.GetString(bytes);
        WithoutFontAndOffsets(pdf).Should().Be(WithoutFontAndOffsets(Encoding.Latin1.GetString(original.ToArray())));
        var stream = Regex.Match(pdf, FontStream);
        int.Parse(stream.Groups[1].ValueSpan, CultureInfo.InvariantCulture).Should().BeLessThan((int)face.Data.Size);
        using var encoded = new MemoryStream(bytes, stream.Index + stream.Length,
            int.Parse(stream.Groups[2].ValueSpan, CultureInfo.InvariantCulture));
        using var decoder = new ZLibStream(encoded, CompressionMode.Decompress);
        using var decoded = new MemoryStream();
        decoder.CopyTo(decoded);
        decoded.GetBuffer().AsSpan(0, 4).SequenceEqual(new byte[] { 0, 1, 0, 0 }).Should().BeTrue();
        using var font = SKData.CreateCopy(decoded.ToArray());
        using var reopened = SKTypeface.FromData(font);
        reopened.PostScriptName.Should().Be(face.Typeface.PostScriptName);
        reopened.GetGlyph('A').Should().Be(face.Typeface.GetGlyph('A'));
    }

    [Fact]
    public void AFailureAfterOneFontWasSubsetWritesTheOriginalPdf()
    {
        using var first = PdfFont.Open(PrintFontFixtures.Candidate()).Font!;
        using var second = PdfFont.Open(new PdfFontCandidate(SKData.CreateCopy(PrintFontFixtures.AsciiOnly()), 0)).Font!;
        PdfPage[] pages = [new(100, 100, [DrawA(first, 10), DrawA(second, 30)])];
        using var original = new MemoryStream();
        using var output = new MemoryStream();
        PdfPageWriter.WriteSkia(original, pages).Should().Be(1);

        var calls = 0;
        PdfPageWriter.Write(output, pages, (font, glyphs) =>
            ++calls == 1 ? PdfFontSubset.Create(font, glyphs) : throw new InvalidOperationException())
            .Should().Be(1);

        calls.Should().Be(2);
        output.ToArray().Should().Equal(original.ToArray());
    }

    [Fact]
    public void APageIteratorCanReleaseItsFontBeforeSkiaClosesTheDocument()
    {
        using var original = new MemoryStream();
        using var output = new MemoryStream();
        PdfPageWriter.WriteSkia(original, Pages()).Should().Be(1);

        PdfPageWriter.Write(output, Pages()).Should().Be(1);

        output.ToArray().Should().Equal(original.ToArray());

        static IEnumerable<PdfPage> Pages()
        {
            using var font = PdfFont.Open(PrintFontFixtures.Candidate()).Font!;
            yield return new PdfPage(100, 100, [DrawA(font, 10)]);
        }
    }

    private static PdfFont OpenSecondCollectionFace()
    {
        var collection = PrintFontFixtures.Read("HexPrintCollection.ttc");
        // The embedding-rule fixture normally has a restricted companion. Permit that face
        // in this copy so we can exercise a nonzero index through the real embedding checks.
        var entry = collection.AsSpan().LastIndexOf("OS/2"u8);
        var table = BinaryPrimitives.ReadInt32BigEndian(collection.AsSpan(entry + 8));
        collection[table + 9] = 4;
        return PdfFont.Open(new PdfFontCandidate(SKData.CreateCopy(collection), 1)).Font!;
    }

    public static bool IsMacOS => OperatingSystem.IsMacOS();

    private static string WithoutFontAndOffsets(string pdf)
    {
        const string start = "\nstartxref\n";
        var pointer = pdf.LastIndexOf(start, StringComparison.Ordinal) + start.Length;
        var xrefOffset = int.Parse(pdf.AsSpan(pointer, pdf.IndexOf('\n', pointer) - pointer), CultureInfo.InvariantCulture);
        var table = pdf[xrefOffset..pointer];
        table.Should().StartWith("xref\n");
        var entries = Regex.Matches(table, @"(?m)^([0-9]{10}) 00000 n ");
        entries.Should().NotBeEmpty();
        for (var index = 0; index < entries.Count; index++)
        {
            var objectOffset = int.Parse(entries[index].Groups[1].ValueSpan, CultureInfo.InvariantCulture);
            pdf.AsSpan(objectOffset).StartsWith(FormattableString.Invariant($"{index + 1} 0 obj\n"), StringComparison.Ordinal)
                .Should().BeTrue();
        }

        var stream = Regex.Match(pdf[..xrefOffset], FontStream);
        stream.Success.Should().BeTrue();
        var length = int.Parse(stream.Groups[2].ValueSpan, CultureInfo.InvariantCulture);
        return pdf[..stream.Index] + pdf[(stream.Index + stream.Length + length)..xrefOffset]
            + Regex.Replace(table, @"(?m)^[0-9]{10}(?= 00000 n )", "<offset>")
            + pdf[pdf.IndexOf('\n', pointer)..];
    }

    private static PdfGlyphRun DrawA(PdfFont font, float x) =>
        new(font, 10, x, 20, "A", [font.Typeface.GetGlyph('A')], [new SKPoint()], [0]);

    private static IPdfFontSource RequireProbeFonts(bool fallback)
    {
        var source = new ProbeFontSource(Environment.GetEnvironmentVariable("HEXIDE_PDF_TEST_FONT_DIR"));
        using var courier = source.Family(Courier);
        if (courier is null)
            throw SkipException.ForSkip($"{Courier} is not installed");
        if (fallback)
        {
            using var yuGothic = source.ForCharacter(Courier, '日');
            if (yuGothic is null)
                throw SkipException.ForSkip($"{YuGothic} is not installed");
        }
        return source;
    }

    private sealed class ProbeFontSource(string? directory) : IPdfFontSource
    {
        private readonly PdfFontSource installed = new();

        public PdfFontCandidate? Family(string family) => family == Courier
            ? Read(Courier, "cour.ttf", 0) : null;

        public PdfFontCandidate? ForCharacter(string family, int codePoint) =>
            Read(YuGothic, "YuGothR.ttc", 1);

        private PdfFontCandidate? Read(string family, string file, int index)
        {
            if (string.IsNullOrEmpty(directory))
                return installed.Family(family);
            var path = Path.Combine(directory, file);
            return File.Exists(path) ? new PdfFontCandidate(SKData.Create(path), index) : null;
        }
    }

    private static async Task RunPoppler(string tool, params string[] arguments)
    {
        var start = new ProcessStartInfo(tool) { UseShellExecute = false, RedirectStandardError = true };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        Process process;
        try { process = Process.Start(start)!; }
        catch (Win32Exception e) when (e.NativeErrorCode is 2 or 3)
        {
            throw SkipException.ForSkip($"Poppler's {tool} is not installed");
        }
        using (process)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
                throw;
            }
            process.ExitCode.Should().Be(0, await errors);
        }
    }
}
