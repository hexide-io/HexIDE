using HexIDE.IDE;

namespace HexIDE.Tests.Infrastructure;

internal static class ProcedureDescriptionOracle
{
    // The distinct two-byte characters used to locate the cut in oracle PRs #6505 and #6507.
    public static string CodePage932Characters { get; } = BuildCodePage932Characters();

    private static string BuildCodePage932Characters()
    {
        (int First, int Last)[] ranges =
        [
            (0x3041, 0x3093), (0x30a1, 0x30f6), (0xff21, 0xff3a), (0xff41, 0xff5a),
            (0xff10, 0xff19), (0x0391, 0x03a9), (0x0410, 0x042f), (0x4e00, 0x4e20)
        ];
        var encoding = new Vb6TextEncoding(932).GetEncoding();
        return string.Concat(ranges.SelectMany(range => Enumerable.Range(range.First, range.Last - range.First + 1))
            .Select(value => ((char)value).ToString()).Where(IsTwoByte).Take(300));

        bool IsTwoByte(string character)
        {
            try { return encoding.GetByteCount(character) == 2; }
            catch (System.Text.EncoderFallbackException) { return false; }
        }
    }
}
