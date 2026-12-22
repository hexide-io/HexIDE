using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using HexIDE.IO;

namespace HexIDE.IDE;

/// <summary>
/// The encoding of one source document. Keep it with the document across Save As and reloads.
/// A BOM is an explicit UTF-8 declaration. Valid UTF-8 bytes alone are not one, with the one exception
/// <see cref="Vb6TextFile.ReadDocument"/> describes: what earlier versions of the IDE wrote.
/// </summary>
/// <param name="CodePage">The code page the document's text is read and written in.</param>
/// <param name="Utf8Bom">
/// The file begins with the UTF-8 byte-order mark, which is kept on write. Normally with code page 65001.
/// With any other code page only for a file whose mark does not match its contents: the mark is kept in
/// front of whatever code page reads the rest, so the file's bytes survive and its first line still parses.
/// </param>
public sealed partial record Vb6TextEncoding(int CodePage, bool Utf8Bom = false)
{
    private static readonly int? ProviderCodePage = OperatingSystem.IsWindows()
        ? CodePagesEncodingProvider.Instance.GetEncoding(0)?.CodePage
        : null;

    private static readonly Vb6TextEncoding HostSource = new(OperatingSystem.IsWindows()
        ? SelectSourceCodePage(ProviderCodePage, HasSourceTable(ProviderCodePage) ? null : ReadUserLocaleName())
        : 1252);

    // VB6 uses the Windows ANSI code page, not the console/OEM code page or the UI language.
    // Other hosts have no Windows ACP; use Windows-1252 as the deterministic default there.
    public static Vb6TextEncoding Ansi { get; private set; } = new(ProviderCodePage ?? 1252);

    /// <summary>The default code page for VB6 sources. On UTF-8 Windows it follows the user locale (#845).</summary>
    public static Vb6TextEncoding Source { get; private set; } = HostSource;

#if DEBUG
    /// <summary>
    /// Debug builds only: treat <paramref name="codePage"/> as this machine's ANSI code page for the rest of
    /// the session, behind <c>--ansi-code-page</c>. Call it before any project is read: a document takes the
    /// host code page when it is created.
    /// </summary>
    /// <remarks>
    /// What a file the host cannot read looks like depends on the host. On a Windows-1252 machine every byte
    /// decodes, so the byte-for-byte path and its notice cannot be reached there at all, and a developer on
    /// one has no other way to see them.
    /// </remarks>
    public static void SimulateHostCodePage(int codePage)
    {
        Ansi = new(codePage);
        Source = Ansi;
    }

    internal static void ResetHostCodePage()
    {
        Ansi = new(ProviderCodePage ?? 1252);
        Source = HostSource;
    }
#endif

    /// <summary>
    /// Whether <paramref name="codePage"/> has a table of its own here, as a machine's ANSI code page must. The
    /// provider answers 0 with this machine's table, so the check is that the table is the one asked for: 0
    /// accepted would run as this machine. 65001 has none, since .NET has UTF-8 built in.
    /// </summary>
    public static bool HasTable(int codePage) =>
        CodePagesEncodingProvider.Instance.GetEncoding(codePage) is { } table && table.CodePage == codePage;

    private static bool HasSourceTable(int? codePage) =>
        codePage is int page && page is not (0 or 65001) && HasTable(page);

    internal static int SelectSourceCodePage(int? providerCodePage, string? userLocaleName)
    {
        if (providerCodePage is int providerPage && HasSourceTable(providerPage))
            return providerPage;
        if (string.IsNullOrEmpty(userLocaleName))
            return 1252;

        try
        {
            var codePage = CultureInfo.GetCultureInfo(userLocaleName).TextInfo.ANSICodePage;
            return HasSourceTable(codePage) ? codePage : 1252;
        }
        catch (CultureNotFoundException)
        {
            return 1252;
        }
    }

    private static string? ReadUserLocaleName()
    {
        var name = new char[85];
        var length = GetUserDefaultLocaleName(name, name.Length);
        return length > 0 ? new string(name, 0, length - 1) : null;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetUserDefaultLocaleName(
        [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] localeName, int count);

    public static Vb6TextEncoding Utf8 { get; } = new(65001);
    public static Vb6TextEncoding Utf8WithBom { get; } = new(65001, true);

    /// <summary>
    /// The last resort when nothing else reads a file. It maps all 256 byte values to characters and back,
    /// so a file read in it is always written back byte-for-byte, and an edit it cannot hold is refused.
    /// </summary>
    public static Vb6TextEncoding Latin1 { get; } = new(28591);

    public Encoding GetEncoding()
    {
        if (CodePage == 65001)
            return new UTF8Encoding(false, true);
        return CodePagesEncodingProvider.Instance.GetEncoding(
            CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
            ?? Encoding.GetEncoding(CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }
}

/// <summary>
/// Reads VB6 source as ANSI unless a UTF-8 BOM, an explicit caller selection, or the one signature
/// earlier versions of the IDE left declares otherwise (see <see cref="ReadDocument"/>). Whether bytes
/// merely happen to be valid UTF-8 decides nothing, and the encoding never changes to accommodate an edit.
/// Unrepresentable edits fail before writing rather than becoming '?' or silently converting the file into
/// a format VB6 cannot read.
/// </summary>
public static class Vb6TextFile
{
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    public static Vb6TextEncoding DetectEncoding(byte[] bytes, Vb6TextEncoding? fallback = null) =>
        bytes.AsSpan().StartsWith(Utf8Bom)
            ? Vb6TextEncoding.Utf8WithBom
            : fallback is { Utf8Bom: true } ? fallback with { Utf8Bom = false } : fallback ?? Vb6TextEncoding.Source;

    public static string Decode(byte[] bytes, Vb6TextEncoding? encoding = null)
    {
        encoding ??= DetectEncoding(bytes);
        var offset = encoding.Utf8Bom && bytes.AsSpan().StartsWith(Utf8Bom) ? Utf8Bom.Length : 0;
        var codec = encoding.GetEncoding();
        var text = codec.GetString(bytes, offset, bytes.Length - offset);
        // Defence, not a case that occurs: with .NET's tables a strict decode always encodes back to the
        // same bytes. Measured 2026-10-11 over every 1- and 2-byte input in code pages 874, 932, 936, 949,
        // 950 and 1250-1258. Where a double-byte page spells one character two ways, such as 932's 87 90
        // beside 81 E0 for U+2252, the strict decoder itself refuses the spelling the encoder does not
        // write. Kept so a provider that maps differently is refused here rather than written back changed.
        if (!codec.GetBytes(text).AsSpan().SequenceEqual(bytes.AsSpan(offset)))
            throw new InvalidDataException($"Source bytes cannot round-trip in code page {encoding.CodePage}.");
        return text;
    }

    public static byte[] Encode(string content, Vb6TextEncoding? encoding = null)
    {
        encoding ??= Vb6TextEncoding.Source;
        var bytes = encoding.GetEncoding().GetBytes(content);
        return encoding.Utf8Bom ? Utf8Bom.Concat(bytes).ToArray() : bytes;
    }

    /// <summary>
    /// <see cref="Encode"/> for a document about to be written, refusing text <paramref name="encoding"/>
    /// cannot hold with a <see cref="SourceEncodingRefusal"/> that names <paramref name="document"/>.
    /// </summary>
    public static byte[] EncodeDocument(string document, string content, Vb6TextEncoding encoding)
    {
        try
        {
            return Encode(content, encoding);
        }
        catch (EncoderFallbackException e)
        {
            throw new SourceEncodingRefusal(document, encoding, e, content);
        }
    }

    /// <summary>
    /// Reads a document's bytes, deciding their encoding by a chain that cannot fail. A read that throws
    /// drops a project member, and the next Save Project removes its line from the <c>.vbp</c>; so every
    /// read ends somewhere, and the last step gives every byte back.
    /// </summary>
    /// <remarks>
    /// In order, the first step that applies:
    /// <list type="number">
    /// <item>A UTF-8 byte-order mark declares UTF-8, kept on write.</item>
    /// <item>The signature of a file an earlier version of the IDE wrote: no byte-order mark, valid UTF-8
    /// throughout, and at least one character above U+00FF. Those versions wrote UTF-8 exactly then, and
    /// Latin-1 otherwise, so this reads their files as they were written and nothing else: accented text
    /// whose bytes merely form valid UTF-8 (#728) has no such character. A wrong guess here costs display,
    /// not bytes, since the file is written back in the encoding it was read in. Before the encoding last
    /// read in, so that a reload and a fresh open read the same bytes the same way.</item>
    /// <item><paramref name="lastReadIn"/>, on a reload, without its byte-order mark: an external editor
    /// that removed the mark has not changed what the file is. Skipped when the last read was the last
    /// resort, which would otherwise accept every later version too, however readable.</item>
    /// <item><paramref name="recorded"/>, the project file's encoding record, if it strictly reads these bytes.</item>
    /// <item><paramref name="ansi"/>, the host's ANSI code page.</item>
    /// <item><see cref="Vb6TextEncoding.Latin1"/>, which always succeeds; <c>ByteForByte</c> says so, and
    /// the caller warns.</item>
    /// </list>
    /// Each step must decode strictly and encode back to the same bytes (see <see cref="Decode"/>). A
    /// byte-order mark in front of bytes that are not UTF-8 is kept, and the steps read what follows it:
    /// decoded as text, the mark would sit in front of the first line and hide the header from the parser.
    /// </remarks>
    public static (string Text, Vb6TextEncoding Encoding, bool ByteForByte) ReadDocument(
        byte[] bytes, Vb6TextEncoding? lastReadIn = null, Vb6TextEncoding? ansi = null, Vb6TextEncoding? recorded = null)
    {
        var marked = bytes.AsSpan().StartsWith(Utf8Bom);
        if (marked && TryDecode(bytes, Vb6TextEncoding.Utf8WithBom, out var text))
            return (text, Vb6TextEncoding.Utf8WithBom, false);

        // A marked file is settled above either way: valid UTF-8 there, or not valid UTF-8 at all here.
        if (TryDecode(bytes, Vb6TextEncoding.Utf8, out text) && text.Any(c => c > '\u00FF'))
            return (text, Vb6TextEncoding.Utf8, false);

        if (lastReadIn is not null && lastReadIn.CodePage != Vb6TextEncoding.Latin1.CodePage)
        {
            var again = lastReadIn with { Utf8Bom = marked };
            if (TryDecode(bytes, again, out text))
                return (text, again, false);
        }

        if (recorded is not null && TryDecode(bytes, recorded with { Utf8Bom = marked }, out text))
            return (text, recorded with { Utf8Bom = marked }, false);

        var host = (ansi ?? Vb6TextEncoding.Source) with { Utf8Bom = marked };
        if (TryDecode(bytes, host, out text))
            return (text, host, false);

        var last = Vb6TextEncoding.Latin1 with { Utf8Bom = marked };
        return (Decode(bytes, last), last, true);
    }

    /// <summary>
    /// Decodes a file that isn't a VB6 one (#7797): UTF-8 wherever it's valid UTF-8, plain ASCII included, so a letter typed into it is
    /// saved as one. Otherwise as <see cref="ReadDocument"/> goes on: the encoding it was last read in, the host's code page, and last
    /// byte for byte.
    /// </summary>
    /// <remarks>
    /// A VB6 file is the other way round, because VB6 writes the host's code page and never UTF-8. Text in the host's code page
    /// is seldom valid UTF-8 by chance, and where it is, that costs display and not bytes.
    /// </remarks>
    internal static (string Text, Vb6TextEncoding Encoding, bool ByteForByte) ReadPlainText(
        byte[] bytes, Vb6TextEncoding? lastReadIn, Vb6TextEncoding? ansi) =>
        !bytes.AsSpan().StartsWith(Utf8Bom) && TryDecode(bytes, Vb6TextEncoding.Utf8, out var text)
            ? (text, Vb6TextEncoding.Utf8, false)
            : ReadDocument(bytes, lastReadIn, ansi);

    /// <summary>Reads text, original bytes for watcher baselines, and encoding for subsequent saves.</summary>
    /// <inheritdoc cref="ReadDocument"/>
    public static async Task<(string Text, byte[] Bytes, Vb6TextEncoding Encoding, bool ByteForByte)> ReadDocumentAsync(
        string path, Vb6TextEncoding? lastReadIn = null, Vb6TextEncoding? ansi = null, Vb6TextEncoding? recorded = null)
    {
        if (RegularFile.IsKnownIrregular(path))
            throw new NotARegularFileException(path);
        var bytes = await File.ReadAllBytesAsync(path);
        var (text, encoding, byteForByte) = ReadDocument(bytes, lastReadIn, ansi, recorded);
        return (text, bytes, encoding, byteForByte);
    }

    private static bool TryDecode(byte[] bytes, Vb6TextEncoding encoding, out string text)
    {
        try
        {
            text = Decode(bytes, encoding);
            return true;
        }
        catch (Exception e) when (e is DecoderFallbackException or InvalidDataException)
        {
            text = "";
            return false;
        }
    }

    public static string ReadAllText(string path) => Decode(File.ReadAllBytes(path));
}
