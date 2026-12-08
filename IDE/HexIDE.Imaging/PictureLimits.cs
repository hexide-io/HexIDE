using Avalonia;

namespace HexIDE.Imaging;

/// <summary>
/// How many pixels HexIDE decodes a picture to (#5461). The size is read from the picture's header by the decoder itself,
/// before any of its pixels are allocated, so a small file whose header claims a huge picture costs nothing.
/// </summary>
/// <remarks>
/// HexIDE decodes every picture to 32 bits a pixel. VB6 holds one at its own depth, and its <c>LoadPicture</c> refuses one
/// that needs more than about 1.7 GB, with no limit on width or height
/// (<c>docs/vb6-fidelity-oracle/the-largest-picture-loadpicture-loads.md</c>).
/// </remarks>
public static class PictureLimits
{
    /// <summary>
    /// Opening a project: the designer, the Properties window and every IDE preview. A project someone cloned reaches
    /// these with no consent, so the limit is tight: 2^26 pixels, 256 MB decoded.
    /// </summary>
    public const long Preview = 1L << 26;

    /// <summary>
    /// A running program, whose code the person chose to run: 2^30 pixels, 4 GB decoded. This is HexIDE's own limit, not
    /// VB6's. VB6 loads a 1-bit or 8-bit picture larger than this.
    /// </summary>
    public const long Run = 1L << 30;

    /// <summary>Whether a picture of <paramref name="size"/> has more than <paramref name="maxPixels"/> pixels.</summary>
    public static bool Exceeds(PixelSize size, long maxPixels) => (long)size.Width * size.Height > maxPixels;
}

/// <summary>What became of a picture handed to a decoder that applies <see cref="PictureLimits"/>.</summary>
public enum PictureDecodeOutcome
{
    /// <summary>Decoded.</summary>
    Decoded,

    /// <summary>
    /// Its header claims more pixels than the limit allows, so it wasn't decoded. Nothing was allocated for its pixels.
    /// </summary>
    TooLarge,

    /// <summary>Empty, of a kind the caller doesn't take, or not a picture the decoder can read.</summary>
    Undecodable,
}
