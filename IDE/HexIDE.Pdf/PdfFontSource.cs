using System.Runtime.InteropServices;
using SkiaSharp;

namespace HexIDE.Pdf;

public sealed record PdfFontCandidate(SKData? Data, int Index, SKTypeface? Match = null,
    PdfFontFailure? Failure = null) : IDisposable
{
    public void Dispose()
    {
        Match?.Dispose();
        Data?.Dispose();
    }
}

public interface IPdfFontSource
{
    PdfFontCandidate? Family(string family);
    PdfFontCandidate? ForCharacter(string family, int codePoint);
}

public sealed class PdfFontSource : IPdfFontSource
{
    private readonly SKFontStyle style;

    public PdfFontSource() : this(SKFontStyle.Normal) { }

    public PdfFontSource(SKFontStyle style) => this.style = style;

    public PdfFontCandidate? Family(string family)
    {
        // MatchFamily can return the platform default for an unknown name.
        var manager = SKFontManager.Default;
        return manager.FontFamilies.Contains(family, StringComparer.OrdinalIgnoreCase)
            ? Open(manager.MatchFamily(family, style)) : null;
    }

    public PdfFontCandidate? ForCharacter(string family, int codePoint) =>
        Open(SKFontManager.Default.MatchCharacter(family, style, [], codePoint));

    private static PdfFontCandidate? Open(SKTypeface? match)
    {
        if (match is null)
            return null;

        PdfFontCandidate? candidate = null;
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                var path = MacPdfFontFile.PathFor(match.PostScriptName);
                if (path is null)
                    return candidate = new PdfFontCandidate(null, 0, match);

                // CoreText's SkTypeface reconstructs one face from a system font. Check the
                // original collection before asking Skia for that stream. The renderer checks
                // the reconstructed stream too, which also supports faces beyond TTC index zero.
                if (PdfFontFile.Check(File.ReadAllBytes(path), 0) is { } failure)
                    return candidate = new PdfFontCandidate(null, 0, match, failure);
            }

            using var stream = match.OpenStream(out var index);
            return candidate = new PdfFontCandidate(stream is null ? null : SKData.Create(stream), index, match);
        }
        catch (IOException) { return candidate = new PdfFontCandidate(null, -1, match); }
        catch (UnauthorizedAccessException) { return candidate = new PdfFontCandidate(null, -1, match); }
        finally
        {
            if (candidate is null)
                match.Dispose();
        }
    }
}

internal static partial class MacPdfFontFile
{
    private const string CoreText = "/System/Library/Frameworks/CoreText.framework/CoreText";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    public static string? PathFor(string postScriptName)
    {
        if (string.IsNullOrEmpty(postScriptName) || !NativeLibrary.TryLoad(CoreText, out var library))
            return null;

        try
        {
            if (!NativeLibrary.TryGetExport(library, "kCTFontURLAttribute", out var attribute))
                return null;
            var name = CFStringCreateWithCString(0, postScriptName, 0x08000100); // UTF-8
            if (name == 0)
                return null;
            try
            {
                var font = CTFontCreateWithName(name, 0, 0);
                if (font == 0)
                    return null;
                try
                {
                    var url = CTFontCopyAttribute(font, Marshal.ReadIntPtr(attribute));
                    if (url == 0)
                        return null;
                    try
                    {
                        var path = new byte[4096];
                        return CFURLGetFileSystemRepresentation(url, true, path, path.Length)
                            ? System.Text.Encoding.UTF8.GetString(path.AsSpan(0, Array.IndexOf(path, (byte)0))) : null;
                    }
                    finally { CFRelease(url); }
                }
                finally { CFRelease(font); }
            }
            finally { CFRelease(name); }
        }
        finally { NativeLibrary.Free(library); }
    }

    [LibraryImport(CoreText)]
    private static partial nint CTFontCreateWithName(nint name, double size, nint matrix);

    [LibraryImport(CoreText)]
    private static partial nint CTFontCopyAttribute(nint font, nint attribute);

    [LibraryImport(CoreFoundation, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);

    [LibraryImport(CoreFoundation)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CFURLGetFileSystemRepresentation(nint url, [MarshalAs(UnmanagedType.U1)] bool resolve,
        [Out] byte[] buffer, nint size);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint value);
}
