using System;
using System.Buffers.Binary;
using System.Text;
using HexIDE.IDE;

namespace HexIDE.Runtime.Serialization;

// VB6 SP6 designer saves, #5843 and oracle PRs #5848 and #5856. Only ASCII was measured.
// Oracle PR #6794 (#6771) measured ANSI payloads and byte lengths at code pages 1252 and 932. #6771's 2026-12-14 oracle
// section measured text outside ASCII with a line break at both.
internal static class TextBoxTextPersistence
{
    private const byte ExtendedLengthMarker = 0xFF;
    private const int SingleLineCompanionThreshold = 131;

    internal static string? Decode(ReadOnlySpan<byte> record, bool dollarPrefixed) =>
        Decode(record, dollarPrefixed, null, out _);

    internal static string? Decode(ReadOnlySpan<byte> record, bool dollarPrefixed, Vb6TextEncoding? encoding, out string? refusal)
    {
        const string malformed = "the record is malformed (#6731)";
        if (record.IsEmpty)
        {
            refusal = malformed;
            return null;
        }

        var prefixLength = dollarPrefixed ? 4 : record[0] == ExtendedLengthMarker ? 3 : 1;
        if (record.Length < prefixLength)
        {
            refusal = malformed;
            return null;
        }

        uint length = prefixLength switch
        {
            1 => record[0],
            3 => BinaryPrimitives.ReadUInt16LittleEndian(record[1..]),
            _ => BinaryPrimitives.ReadUInt32LittleEndian(record),
        };
        var payload = record[prefixLength..];
        refusal = length != payload.Length ? malformed
            : length > ushort.MaxValue ? "its text is over 65,535 characters (#6731)"
            : null;
        if (refusal is not null)
            return null;
        if (Ascii.IsValid(payload))
            return Encoding.ASCII.GetString(payload);

        if (encoding is { CodePage: not 65001 })
        {
            try
            {
                var text = encoding.GetEncoding().GetString(payload);
                // A line break is the code page's bytes, as VB6 SP6 saves and reads it (#6771). A NUL with text outside
                // ASCII stays unmeasured, and refused.
                if (!text.Contains('\0'))
                    return text;
            }
            catch (DecoderFallbackException)
            {
                refusal = $"its bytes aren't valid in code page {encoding.CodePage} (#6771)";
                return null;
            }
        }

        refusal = "its text is outside ASCII (#6771)";
        return null;
    }

    // A decoded value that would be quoted cannot put a NUL in the designer text (#6750).
    internal static bool CanSaveDecodedText(string text, bool multiLine, Vb6TextEncoding? encoding) =>
        !text.Contains('\0') || Encode(text, multiLine, encoding) is not null;

    internal static byte[]? Encode(string text, bool multiLine, Vb6TextEncoding? encoding = null)
    {
        if (text.Length == 0)
            return null;

        var ascii = Ascii.IsValid(text);
        if (!ascii && (encoding is null or { CodePage: 65001 } || text.Contains('\0')))
            return null;

        var codec = ascii ? Encoding.ASCII : encoding!.GetEncoding();
        var length = codec.GetByteCount(text);
        var lineBreak = text.AsSpan().ContainsAny('\r', '\n');
        // A line break puts text outside ASCII in a record too, whatever its length (#6771).
        if (length > ushort.MaxValue || !multiLine && length < SingleLineCompanionThreshold && !lineBreak)
            return null;

        var prefixLength = !multiLine ? 4 : length < ExtendedLengthMarker ? 1 : 3;
        var record = new byte[prefixLength + length];
        switch (prefixLength)
        {
            case 1:
                record[0] = (byte)length;
                break;
            case 3:
                record[0] = ExtendedLengthMarker;
                BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(1), (ushort)length);
                break;
            case 4:
                BinaryPrimitives.WriteUInt32LittleEndian(record, (uint)length);
                break;
        }
        codec.GetBytes(text, record.AsSpan(prefixLength));
        return record;
    }
}
