using SkiaSharp;

namespace HexIDE.Pdf;

public sealed class PdfFont : IDisposable
{
    private readonly PdfFontCandidate backing;
    public SKTypeface Typeface { get; }
    public SKData Data => backing.Data!;
    public int Index => backing.Index;

    private PdfFont(SKTypeface typeface, PdfFontCandidate backing)
    {
        Typeface = typeface;
        this.backing = backing;
    }

    internal static (PdfFont? Font, PdfFontFailure? Failure) Open(PdfFontCandidate? candidate,
        Func<SKTypeface, bool>? covers = null)
    {
        PdfFont? font = null;
        SKTypeface? reopened = null;
        try
        {
            if (candidate is null)
                return (null, PdfFontFailure.Unavailable);
            if (candidate.Data is not { Size: <= int.MaxValue } data)
                return (null, candidate.Failure ?? PdfFontFailure.UnreadableFile);
            if (PdfFontFile.Check(data.AsSpan(), candidate.Index) is { } rejection)
                return (null, rejection);

            // A face reopened from the checked bytes has no platform simulations. Refuse
            // matches which change style when reopened, and never set Skia's synthetic flags.
            reopened = SKTypeface.FromData(data, candidate.Index);
            if (reopened is null)
                return (null, PdfFontFailure.UnreadableFile);
            if (candidate.Match is { } match && !SameFace(match, reopened))
                return (null, PdfFontFailure.SyntheticFace);
            if (covers is not null && !covers(reopened))
                return (null, PdfFontFailure.MissingGlyphs);

            font = new PdfFont(reopened, candidate);
            return (font, null);
        }
        finally
        {
            if (font is null)
            {
                reopened?.Dispose();
                candidate?.Dispose();
            }
        }
    }

    private static bool SameFace(SKTypeface match, SKTypeface face) =>
        match.PostScriptName == face.PostScriptName && match.FontWeight == face.FontWeight
        && match.FontWidth == face.FontWidth && match.FontSlant == face.FontSlant;

    public void Dispose()
    {
        Typeface.Dispose();
        backing.Dispose();
    }
}
