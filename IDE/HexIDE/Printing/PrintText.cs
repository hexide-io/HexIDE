using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Media.TextFormatting.Unicode;
using HexIDE.Pdf;
using SkiaSharp;
using HB = HarfBuzzSharp;

namespace HexIDE.Printing;

internal sealed record PrintGlyphRun(PdfFont Font, string Text, ushort[] Glyphs, SKPoint[] Positions,
    uint[] Clusters, double Width);

internal sealed class PrintText : IPrintTextMetrics, IDisposable
{
    // Common installed monospace families, tried after the editor's configured family.
    private static string[] PlatformFamilies() => OperatingSystem.IsWindows()
        ? ["Cascadia Mono", "Consolas", "Courier New"]
        : OperatingSystem.IsMacOS() ? ["Menlo", "Monaco", "Courier New"]
        : ["DejaVu Sans Mono", "Liberation Mono", "Noto Sans Mono", "Ubuntu Mono"];

    private readonly List<Face> faces = [];
    private readonly Dictionary<string, Face> elements = [];
    private bool disposed;
    public ImmutableArray<PdfFontSubstitution> Substitutions { get; }

    public PrintText(PrintSnapshot snapshot, PrintLayoutSettings settings, string requested, string editorFamily,
        IPdfFontSource source, IReadOnlyList<string>? platformFamilies = null)
    {
        var editorFamilies = editorFamily.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var resolver = new PdfFontResolver(requested, [.. editorFamilies, .. (platformFamilies ?? PlatformFamilies())], source);
        var substitutions = ImmutableArray.CreateBuilder<PdfFontSubstitution>();
        try
        {
            var (font, substitution) = resolver.Resolve();
            var primary = AddFace(font);
            if (substitution is not null)
                substitutions.Add(substitution);

            Add(" ");
            if (settings.LineNumbers)
                Add("0123456789");
            foreach (var module in snapshot.Modules)
            {
                Add(module.Name);
                foreach (var line in module.Lines)
                    Add(line.Text);
            }
            Substitutions = substitutions.Distinct().ToImmutableArray();

            void Add(string value)
            {
                var iterator = StringInfo.GetTextElementEnumerator(value);
                while (iterator.MoveNext())
                {
                    var element = iterator.GetTextElement();
                    if (element == "\t" || elements.ContainsKey(element))
                        continue;

                    var previousRejections = resolver.RejectionCount;
                    var face = faces.FirstOrDefault(face => Covers(face.Typeface, element));
                    while (face is null && resolver.NextFamily() is { } fallbackFont)
                    {
                        var fallback = AddFace(fallbackFont);
                        if (Covers(fallback.Typeface, element))
                            face = fallback;
                    }
                    if (face is null)
                    {
                        var codePoints = element.EnumerateRunes().Where(rune => !IsIgnorable(rune)).Select(rune => rune.Value);
                        var glyphFont = resolver.ForCharacter(primary.Typeface.FamilyName, codePoints,
                            typeface => Covers(typeface, element));
                        face = AddFace(glyphFont ?? throw resolver.Refusal());
                    }
                    elements.Add(element, face);
                    if (face != primary)
                        substitutions.Add(new PdfFontSubstitution(primary.Typeface.FamilyName,
                            face.Typeface.FamilyName, PdfFontFailure.MissingGlyphs));
                    resolver.DiscardRejectionsAfter(previousRejections);
                }
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private Face AddFace(PdfFont font)
    {
        try
        {
            var face = new Face(font);
            faces.Add(face);
            return face;
        }
        catch
        {
            font.Dispose();
            throw;
        }
    }

    private static bool Covers(SKTypeface typeface, string element) => element.EnumerateRunes()
        .All(rune => IsIgnorable(rune) || typeface.GetGlyph(rune.Value) != 0);

    private static bool IsIgnorable(Rune rune) => new Codepoint((uint)rune.Value).IsDefaultIgnorable;

    public (double Ascent, double Height) LineMetrics(double size)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var ascent = 0f;
        var descent = 0f;
        var leading = 0f;
        foreach (var face in faces)
        {
            using var font = new SKFont(face.Typeface, (float)size);
            var metrics = font.Metrics;
            ascent = Math.Max(ascent, -metrics.Ascent);
            descent = Math.Max(descent, metrics.Descent);
            leading = Math.Max(leading, metrics.Leading);
        }
        return (ascent, (double)ascent + descent + leading);
    }

    public double Width(string text, double size) => Shape(text, size).Sum(run => run.Width);

    public IEnumerable<PrintGlyphRun> Shape(string text, double size)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        // Use Avalonia's public formatter for directional runs. Its glyphs and fonts never reach
        // the PDF. Shape each run again with the checked faces used for both measurement and drawing.
        if (text.EnumerateRunes().Any(RequiresBidi))
        {
            using var layout = new TextLayout(text, Typeface.Default);
            foreach (var run in layout.TextLines.SelectMany(line => line.TextRuns).OfType<ShapedTextRun>())
            foreach (var glyphs in ShapeRun(run.Text.ToString(), (run.BidiLevel & 1) != 0, size))
                yield return glyphs;
        }
        else
        {
            foreach (var glyphs in ShapeRun(text, false, size))
                yield return glyphs;
        }
    }

    private static bool RequiresBidi(Rune rune) =>
        HB.UnicodeFunctions.Default.GetScript(rune.Value).HorizontalDirection == HB.Direction.RightToLeft
        || rune.Value is 0x061C or 0x200E or 0x200F or >= 0x202A and <= 0x202E or >= 0x2066 and <= 0x2069;

    private IEnumerable<PrintGlyphRun> ShapeRun(string text, bool rtl, double size)
    {
        var segments = new List<(int Start, int End, Face Face, HB.Script Script)>();
        var iterator = StringInfo.GetTextElementEnumerator(text);
        while (iterator.MoveNext())
        {
            var element = iterator.GetTextElement();
            var face = elements[element];
            var script = HB.UnicodeFunctions.Default.GetScript(element.EnumerateRunes().First().Value);
            var specific = !script.Equals(HB.Script.Common) && !script.Equals(HB.Script.Inherited);
            var start = iterator.ElementIndex;
            var end = start + element.Length;
            if (segments.Count > 0 && segments[^1] is var last && last.Face == face
                && (!specific || last.Script.Equals(HB.Script.Common) || last.Script.Equals(script)))
                segments[^1] = (last.Start, end, face, specific ? script : last.Script);
            else
                segments.Add((start, end, face, specific ? script : HB.Script.Common));
        }

        if (rtl)
            segments.Reverse();
        foreach (var segment in segments)
            yield return segment.Face.Shape(text.AsSpan(segment.Start, segment.End - segment.Start), rtl, size, segment.Script);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        foreach (var face in faces)
            face.Dispose();
        faces.Clear();
    }

    private sealed class Face : IDisposable
    {
        public SKTypeface Typeface => pdfFont.Typeface;
        private readonly PdfFont pdfFont;
        private readonly HB.Face shapingFace;

        public Face(PdfFont pdfFont)
        {
            this.pdfFont = pdfFont;
            var data = pdfFont.Data;
            // HarfBuzz and Skia see the same file and collection index.
            using var blob = new HB.Blob(data.Data, checked((int)data.Size), HB.MemoryMode.Duplicate);
            shapingFace = new HB.Face(blob, pdfFont.Index);
        }

        public PrintGlyphRun Shape(ReadOnlySpan<char> text, bool rtl, double size, HB.Script script)
        {
            using var font = new HB.Font(shapingFace);
            font.SetFunctionsOpenType();
            var units = Typeface.UnitsPerEm;
            if (units <= 0)
                throw new ArgumentException(null, nameof(Typeface));
            font.SetScale(units, units);
            using var buffer = new HB.Buffer();
            buffer.AddUtf16(text);
            buffer.Direction = rtl ? HB.Direction.RightToLeft : HB.Direction.LeftToRight;
            buffer.Script = script;
            buffer.GuessSegmentProperties();
            font.Shape(buffer);

            var infos = buffer.GlyphInfos;
            var advances = buffer.GlyphPositions;
            var glyphs = new ushort[infos.Length];
            var positions = new SKPoint[infos.Length];
            var scale = size / units;
            double x = 0;
            for (var index = 0; index < infos.Length; index++)
            {
                glyphs[index] = checked((ushort)infos[index].Codepoint);
                positions[index] = new SKPoint((float)(x + advances[index].XOffset * scale),
                    (float)(-advances[index].YOffset * scale));
                x += advances[index].XAdvance * scale;
            }
            return new PrintGlyphRun(pdfFont, text.ToString(), glyphs, positions,
                infos.Select(info => info.Cluster).ToArray(), x);
        }

        public void Dispose()
        {
            shapingFace.Dispose();
            pdfFont.Dispose();
        }
    }
}
