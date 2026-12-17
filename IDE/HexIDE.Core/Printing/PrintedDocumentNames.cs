using System.Text;
using System.Text.RegularExpressions;

namespace HexIDE.Printing;

/// <summary>
/// The names a printed document may have, as the IDE checks a name an engine reports (#7107, the Printer design's
/// decisions 2 and 3). An engine's printer names its documents to match, and the IDE accepts no other name.
/// </summary>
internal static partial class PrintedDocumentNames
{
    /// <summary>How much of an ignored name the log quotes.</summary>
    internal const int QuotedLength = 100;

    /// <summary>
    /// One ASCII path segment: a title of up to 40 letters, digits, spaces, <c>-</c> and <c>_</c>, a timestamp, an optional
    /// number from the writer's " (2)" on, and <c>.pdf</c>. <c>\z</c>, not <c>$</c>, which would admit a trailing line break.
    /// </summary>
    [GeneratedRegex(@"^[A-Za-z0-9 _-]{1,40} [0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}-[0-9]{2}-[0-9]{2}( \([0-9]{1,3}\))?\.pdf\z",
        RegexOptions.CultureInvariant)]
    internal static partial Regex Pattern();

    /// <summary>
    /// <paramref name="text"/> for a log line: cut to <see cref="QuotedLength"/> characters, with control characters,
    /// quotes, backslashes and anything outside printable ASCII escaped, since it came from a running program.
    /// </summary>
    internal static string Quoted(string? text)
    {
        if (text is null)
            return "null";
        var quoted = new StringBuilder("\"");
        foreach (var c in text.Length > QuotedLength ? text[..QuotedLength] : text)
        {
            if (c is '"' or '\\')
                quoted.Append('\\').Append(c);
            else if (c is >= ' ' and <= '~')
                quoted.Append(c);
            else
                quoted.Append($"\\u{(int)c:x4}");
        }
        quoted.Append('"');
        if (text.Length > QuotedLength)
            quoted.Append($" (cut from {text.Length} characters)");
        return quoted.ToString();
    }
}
