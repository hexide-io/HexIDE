using System.Collections.Immutable;
using SkiaSharp;

namespace HexIDE.Pdf;

public sealed record PdfFontSubstitution(string Requested, string Used, PdfFontFailure Reason);
public sealed record PdfFontRejection(string Family, PdfFontFailure Reason);

public sealed class PdfFontException(string requested, ImmutableArray<PdfFontRejection> rejections) : Exception
{
    public string Requested { get; } = requested;
    public ImmutableArray<PdfFontRejection> Rejections { get; } = rejections;
}

public sealed class PdfFontResolver(string requested, IReadOnlyList<string> fallbackFamilies, IPdfFontSource source)
{
    private readonly Queue<string> families = new(new[] { requested }.Concat(fallbackFamilies)
        .Where(family => !string.IsNullOrWhiteSpace(family)).Distinct(StringComparer.OrdinalIgnoreCase));
    private readonly ImmutableArray<PdfFontRejection>.Builder rejections = ImmutableArray.CreateBuilder<PdfFontRejection>();

    public (PdfFont Font, PdfFontSubstitution? Substitution) Resolve()
    {
        var font = NextFamily() ?? throw Refusal();
        var substitution = rejections.Count == 0 ? null
            : new PdfFontSubstitution(requested, font.Typeface.FamilyName, rejections[0].Reason);
        return (font, substitution);
    }

    public PdfFont? NextFamily()
    {
        while (families.TryDequeue(out var family))
        {
            if (Load(source.Family(family), family) is { } font)
                return font;
        }
        return null;
    }

    public PdfFont? ForCharacter(string family, IEnumerable<int> codePoints, Func<SKTypeface, bool> covers)
    {
        rejections.Add(new PdfFontRejection(family, PdfFontFailure.MissingGlyphs));
        foreach (var codePoint in codePoints)
        {
            if (Load(source.ForCharacter(family, codePoint), family, covers) is { } font)
                return font;
        }
        return null;
    }

    public int RejectionCount => rejections.Count;

    public void DiscardRejectionsAfter(int count) => rejections.Count = count;

    public PdfFontException Refusal() => new(requested, rejections.ToImmutable());

    private PdfFont? Load(PdfFontCandidate? candidate, string family, Func<SKTypeface, bool>? covers = null)
    {
        var name = candidate?.Match?.FamilyName ?? family;
        var (font, failure) = PdfFont.Open(candidate, covers);
        if (failure is { } reason)
            rejections.Add(new PdfFontRejection(name, reason));
        return font;
    }
}
