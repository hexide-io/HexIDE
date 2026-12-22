using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Projects;

/// <summary>
/// A module of a project an add-in's type opened, as read from its file: its text, and whether it's a VB6 file or plain text (#7797).
/// </summary>
/// <param name="IsPlainText">It isn't a VB6 file, so it has no header and nothing is added as it's saved.</param>
/// <param name="IsUtf16">It's UTF-16 or UTF-32, which HexIDE can show and not write, so it's read-only.</param>
internal sealed partial record ContributedModuleText(string Text, Vb6TextEncoding Encoding, bool ByteForByte, bool IsPlainText, bool IsUtf16)
{
    /// <summary>Decodes a module's bytes as the kind of file it is.</summary>
    internal static ContributedModuleText Read(byte[] bytes, bool isVb6File, Vb6TextEncoding? lastReadIn, Vb6TextEncoding hostAnsi)
    {
        // First, whatever else says it's a VB6 file, since VB6 never writes this mark. Decoded only to be shown: in any of HexIDE's own
        // encodings it would be a NUL after each letter.
        if (WideEncodingOf(bytes) is { } wide)
            return new(wide.GetString(bytes.AsSpan(wide.Preamble.Length)), Vb6TextEncoding.Latin1, false, IsPlainText: true, IsUtf16: true);
        if (isVb6File)
        {
            var vb6 = Vb6TextFile.ReadDocument(bytes, lastReadIn, hostAnsi);
            return new(vb6.Text, vb6.Encoding, vb6.ByteForByte, IsPlainText: false, IsUtf16: false);
        }

        var plain = Vb6TextFile.ReadPlainText(bytes, lastReadIn, hostAnsi);
        return new(plain.Text, plain.Encoding, plain.ByteForByte, IsPlainText: true, IsUtf16: false);
    }

    // UTF-32's little-endian mark begins with UTF-16's, so it's looked for first.
    private static Encoding? WideEncodingOf(byte[] bytes) =>
        new Encoding[] { new UTF32Encoding(false, true), new UTF32Encoding(true, true), new UnicodeEncoding(false, true), new UnicodeEncoding(true, true) }
            .FirstOrDefault(encoding => bytes.AsSpan().StartsWith(encoding.Preamble));

    /// <summary>
    /// Whether the first line that isn't blank or a comment is one VB6 begins a module's file with. Read from the bytes, since the header
    /// says how the rest is decoded, and it's ASCII in every encoding VB6 writes. VB6 writes no comment there, but people do (#3777).
    /// </summary>
    internal static bool BeginsWithVb6Header(byte[] bytes)
    {
        var start = bytes.AsSpan().StartsWith("\uFEFF"u8) ? 3 : 0;
        // A header's first line is short, so a large file isn't read through to look for one.
        using var lines = new StringReader(System.Text.Encoding.Latin1.GetString(bytes, start, Math.Min(bytes.Length - start, 4096)));
        while (lines.ReadLine() is { } line)
            if (!string.IsNullOrWhiteSpace(line) && !line.TrimStart().StartsWith('\''))
                return Vb6HeaderLine().IsMatch(line);
        return false;
    }

    [GeneratedRegex(@"^\s*(VERSION\s+\d+\.\d+(\s+CLASS)?\s*$|Attribute\s+VB_\w+\s*=)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Vb6HeaderLine();
}
