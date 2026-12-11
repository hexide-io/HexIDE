using System;
using System.Buffers.Binary;
using System.Text;

namespace HexIDE.Runtime.Serialization;

// VB6 SP6 designer saves, #5843 and oracle PRs #5848 and #5856. Only ASCII was measured.
internal static class TextBoxTextPersistence
{
    private const byte ExtendedLengthMarker = 0xFF;
    private const int SingleLineCompanionThreshold = 131;

    internal static string? Decode(ReadOnlySpan<byte> record, bool dollarPrefixed) =>
        Decode(record, dollarPrefixed, out _);

    internal static string? Decode(ReadOnlySpan<byte> record, bool dollarPrefixed, out string? refusal)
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
            : !Ascii.IsValid(payload) ? "its text is outside ASCII (#6771)"
            : null;
        return refusal is null ? Encoding.ASCII.GetString(payload) : null;
    }

    // A decoded value that would be quoted cannot put a NUL in the designer text (#6750).
    internal static bool CanSaveDecodedText(string text, bool multiLine) =>
        !text.Contains('\0') || Encode(text, multiLine) is not null;

    internal static byte[]? Encode(string text, bool multiLine)
    {
        if (text.Length == 0 || text.Length > ushort.MaxValue || !Ascii.IsValid(text)
            || (!multiLine && text.Length < SingleLineCompanionThreshold && !text.AsSpan().ContainsAny('\r', '\n')))
            return null;

        var prefixLength = !multiLine ? 4 : text.Length < ExtendedLengthMarker ? 1 : 3;
        var record = new byte[prefixLength + text.Length];
        switch (prefixLength)
        {
            case 1:
                record[0] = (byte)text.Length;
                break;
            case 3:
                record[0] = ExtendedLengthMarker;
                BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(1), (ushort)text.Length);
                break;
            case 4:
                BinaryPrimitives.WriteUInt32LittleEndian(record, (uint)text.Length);
                break;
        }
        Encoding.ASCII.GetBytes(text, record.AsSpan(prefixLength));
        return record;
    }
}
