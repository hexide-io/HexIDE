using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace HexIDE.Pdf;

// This reads the classic xref table and font dictionaries emitted by SKDocument.CreatePdf.
// Objects are located by offset, so bytes inside streams never look like PDF syntax here.
internal static partial class PdfFontStreams
{
    private const int XrefEntryLength = 20;

    public static MemoryStream? Rewrite(MemoryStream original, Dictionary<PdfFont, HashSet<ushort>> drawn,
        Func<PdfFont, IReadOnlySet<ushort>, byte[]?> subset)
    {
        // A page iterator can release its fonts as it advances. Skia holds its own references.
        Require(drawn.Keys.All(font => font.Typeface.Handle != 0 && font.Data.Handle != 0),
            "A drawn face was released before subsetting.");

        var bytes = original.GetBuffer();
        var pdf = bytes.AsSpan(0, checked((int)original.Length));
        var xref = Xref.Read(pdf);
        var faces = drawn.ToLookup(entry => entry.Key.Typeface.PostScriptName, StringComparer.Ordinal);
        var descriptors = new List<(int Id, string Name, int StreamId)>();
        var identityDescendants = new Dictionary<int, int>();
        var identityFonts = new HashSet<int>();
        foreach (var obj in xref.Objects)
        {
            var body = pdf[obj.Body..obj.End];
            if (body.StartsWith("<</Type /FontDescriptor\n"u8))
            {
                var dictionary = Encoding.UTF8.GetString(body);
                var streamId = Reference(dictionary, "/FontFile2 ");
                if (streamId != 0)
                {
                    var name = FontName().Match(dictionary);
                    Require(name.Success, "Unrecognized Skia font name.");
                    descriptors.Add((obj.Id, DecodeName().Replace(name.Groups[1].Value,
                        escape => ((char)int.Parse(escape.Value.AsSpan(1), NumberStyles.HexNumber,
                            CultureInfo.InvariantCulture)).ToString()), streamId));
                }
            }
            else if (body.StartsWith("<</Type /Font\n"u8))
            {
                var dictionary = Encoding.UTF8.GetString(body);
                if (dictionary.Contains("\n/Subtype /CIDFontType2\n", StringComparison.Ordinal)
                    && dictionary.Contains("\n/CIDToGIDMap /Identity\n", StringComparison.Ordinal))
                    identityDescendants.Add(obj.Id, Reference(dictionary, "/FontDescriptor "));
                if (dictionary.Contains("\n/Subtype /Type0\n", StringComparison.Ordinal)
                    && dictionary.Contains("\n/Encoding /Identity-H\n", StringComparison.Ordinal))
                    identityFonts.Add(Reference(dictionary, "/DescendantFonts ["));
            }
        }

        var identityDescriptors = identityDescendants.Where(entry => identityFonts.Contains(entry.Key))
            .Select(entry => entry.Value).ToHashSet();
        var objectsById = xref.Objects.ToDictionary(obj => obj.Id);
        var replacements = new Dictionary<int, byte[]>();
        foreach (var (id, name, streamId) in descriptors)
        {
            Require(identityDescriptors.Contains(id) && objectsById.ContainsKey(streamId),
                "Unrecognized Skia TrueType font references.");
            var obj = objectsById[streamId];
            replacements.Add(streamId, ReplaceStream(bytes, obj, faces[name], subset));
        }

        return replacements.Count == 0 ? null : xref.Write(pdf, replacements);
    }

    private static byte[] ReplaceStream(byte[] bytes, PdfObject obj, IEnumerable<KeyValuePair<PdfFont, HashSet<ushort>>> faces,
        Func<PdfFont, IReadOnlySet<ushort>, byte[]?> subset)
    {
        ReadOnlySpan<byte> body = bytes.AsSpan(obj.Body, obj.End - obj.Body);
        ReadOnlySpan<byte> marker = ">> stream\n"u8;
        var dictionaryEnd = body[..Math.Min(body.Length, 128)].IndexOf(marker);
        Require(dictionaryEnd >= 0, "Unrecognized Skia font stream dictionary.");
        var dictionary = StreamDictionary().Match(Encoding.ASCII.GetString(body[..dictionaryEnd]));
        Require(dictionary.Success, "Unrecognized Skia font stream fields.");
        var expandedLength = int.Parse(dictionary.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
        var compressed = dictionary.Groups[2].Success;
        var length = int.Parse(dictionary.Groups[3].ValueSpan, CultureInfo.InvariantCulture);
        var start = dictionaryEnd + marker.Length;
        Require(length <= body.Length - start && body[(start + length)..].SequenceEqual("\nendstream\nendobj\n"u8),
            "Invalid Skia font stream length.");

        PdfFont? face = null;
        var glyphs = new HashSet<ushort>();
        foreach (var (candidate, drawn) in faces)
        {
            var program = candidate.Data.AsSpan();
            if (program.Length != expandedLength || !Matches(bytes, obj.Body + start, length, compressed, program))
                continue;

            Require(face is null || face.Index == candidate.Index, "Ambiguous Skia collection face.");
            face = candidate;
            glyphs.UnionWith(drawn);
        }
        Require(face is not null, "Skia font stream does not match a checked face.");
        var smaller = subset(face, glyphs);
        Require(smaller is { Length: > 0 } && smaller.Length < expandedLength, "No smaller TrueType subset.");
        Require(smaller.AsSpan().StartsWith("\0\u0001\0\0"u8) || smaller.AsSpan().StartsWith("true"u8),
            "The subset is not a single TrueType face.");

        using var output = new MemoryStream();
        using (var deflater = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            deflater.Write(smaller);
        Require(output.Length < length, "Compressed TrueType subset is no smaller.");

        using var replacement = new MemoryStream();
        replacement.Write(Encoding.ASCII.GetBytes(FormattableString.Invariant(
            $"<</Length1 {smaller.Length}\n/Filter /FlateDecode\n/Length {output.Length}>> stream\n")));
        output.WriteTo(replacement);
        replacement.Write(body[(start + length)..]);
        Require(replacement.Length < body.Length, "TrueType stream replacement is no smaller.");
        return replacement.ToArray();
    }

    private static bool Matches(byte[] bytes, int start, int length, bool compressed, ReadOnlySpan<byte> program)
    {
        if (!compressed)
            return bytes.AsSpan(start, length).SequenceEqual(program);
        using var encoded = new MemoryStream(bytes, start, length);
        using var stream = new ZLibStream(encoded, CompressionMode.Decompress);
        Span<byte> buffer = stackalloc byte[8192];
        while (!program.IsEmpty)
        {
            var block = buffer[..Math.Min(buffer.Length, program.Length)];
            stream.ReadExactly(block);
            if (!block.SequenceEqual(program[..block.Length]))
                return false;
            program = program[block.Length..];
        }
        return stream.ReadByte() == -1;
    }

    private static int Reference(string dictionary, string key)
    {
        var index = dictionary.IndexOf("\n" + key, StringComparison.Ordinal);
        if (index < 0)
            return 0;
        var value = dictionary.AsSpan(index + 1 + key.Length);
        var end = value.IndexOf(' ');
        Require(end > 0 && value[end..].StartsWith(" 0 R", StringComparison.Ordinal),
            "Invalid Skia indirect reference.");
        return int.Parse(value[..end], CultureInfo.InvariantCulture);
    }

    private static int Number(ReadOnlySpan<byte> digits)
    {
        Require(Utf8Parser.TryParse(digits, out int value, out var read) && read == digits.Length && value >= 0,
            "Invalid Skia xref number.");
        return value;
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string reason)
    {
        if (!condition)
            throw new InvalidDataException(reason);
    }

    [GeneratedRegex(@"\n/FontName /[A-Z]{6}\+([^\n]+)\n", RegexOptions.CultureInvariant)]
    private static partial Regex FontName();

    [GeneratedRegex(@"#[0-9A-Fa-f]{2}", RegexOptions.CultureInvariant)]
    private static partial Regex DecodeName();

    [GeneratedRegex(@"\A<</Length1 ([0-9]+)(\n/Filter /FlateDecode)?\n/Length ([0-9]+)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex StreamDictionary();

    private sealed record PdfObject(int Id, int Offset, int Body, int End);

    private sealed record Xref(int Offset, int FirstEntry, int Pointer, int PointerEnd, PdfObject[] Objects)
    {
        public static Xref Read(ReadOnlySpan<byte> pdf)
        {
            ReadOnlySpan<byte> marker = "\nstartxref\n"u8;
            ReadOnlySpan<byte> eof = "\n%%EOF\n"u8;
            var start = pdf.LastIndexOf(marker);
            Require(start >= 0 && pdf.EndsWith(eof), "Missing Skia xref pointer.");
            var pointer = start + marker.Length;
            var pointerEnd = pdf.Length - eof.Length;
            Require(pointer < pointerEnd, "Missing Skia xref offset.");
            var offset = Number(pdf[pointer..pointerEnd]);
            ReadOnlySpan<byte> header = "xref\n0 "u8;
            Require(offset < start && pdf[offset..start].StartsWith(header), "Unrecognized Skia xref header.");
            var table = pdf[(offset + header.Length)..start];
            var newline = table.IndexOf((byte)'\n');
            Require(newline > 0, "Missing Skia xref count.");
            var count = Number(table[..newline]);
            var entries = table[(newline + 1)..];
            Require(count > 0 && count <= entries.Length / XrefEntryLength
                && entries.StartsWith("0000000000 65535 f \n"u8)
                && entries[(count * XrefEntryLength)..].StartsWith("trailer\n"u8),
                "Unrecognized Skia xref table.");

            var offsets = new (int Id, int Offset)[count - 1];
            for (var id = 1; id < count; id++)
            {
                var entry = entries.Slice(id * XrefEntryLength, XrefEntryLength);
                Require(entry[10..].SequenceEqual(" 00000 n \n"u8), "Unrecognized Skia xref entry.");
                offsets[id - 1] = (id, Number(entry[..10]));
            }
            Array.Sort(offsets, (left, right) => left.Offset.CompareTo(right.Offset));
            var objects = new PdfObject[offsets.Length];
            for (var index = 0; index < offsets.Length; index++)
            {
                var (id, position) = offsets[index];
                var end = index + 1 < offsets.Length ? offsets[index + 1].Offset : offset;
                var label = Encoding.ASCII.GetBytes(FormattableString.Invariant($"{id} 0 obj\n"));
                Require(position < end && end <= offset && pdf[position..end].StartsWith(label),
                    "Invalid Skia object offset.");
                objects[index] = new PdfObject(id, position, position + label.Length, end);
            }
            return new Xref(offset, offset + header.Length + newline + 1 + XrefEntryLength,
                pointer, pointerEnd, objects);
        }

        public MemoryStream Write(ReadOnlySpan<byte> pdf, Dictionary<int, byte[]> replacements)
        {
            var saved = Objects.Sum(obj => replacements.TryGetValue(obj.Id, out var body) ? obj.End - obj.Body - body.Length : 0);
            var result = new MemoryStream(pdf.Length - saved);
            var offsets = new int[Objects.Length + 1];
            result.Write(pdf[..Objects[0].Offset]);
            foreach (var obj in Objects)
            {
                offsets[obj.Id] = checked((int)result.Position);
                if (replacements.TryGetValue(obj.Id, out var body))
                {
                    result.Write(pdf[obj.Offset..obj.Body]);
                    result.Write(body);
                }
                else
                    result.Write(pdf[obj.Offset..obj.End]);
            }

            var newXref = result.Position;
            result.Write(pdf[Offset..FirstEntry]);
            for (var id = 1; id < offsets.Length; id++)
            {
                var entry = FirstEntry + (id - 1) * XrefEntryLength;
                result.Write(Encoding.ASCII.GetBytes(offsets[id].ToString("D10", CultureInfo.InvariantCulture)));
                result.Write(pdf[(entry + 10)..(entry + XrefEntryLength)]);
            }
            result.Write(pdf[(FirstEntry + Objects.Length * XrefEntryLength)..Pointer]);
            result.Write(Encoding.ASCII.GetBytes(newXref.ToString(CultureInfo.InvariantCulture)));
            result.Write(pdf[PointerEnd..]);
            return result;
        }
    }
}
