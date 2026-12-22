using System.Text;

namespace HexIDE.Redaction;

/// <summary>
/// A configured address as it may be shown anywhere: its user name and password, and the value of every query and
/// fragment parameter, replaced (#7652).
/// </summary>
/// <remarks>
/// <para>
/// <b>Applied where the address is first turned into text, not by the readers of that text.</b> A transport's
/// failure becomes the capture's lifecycle row, the Language &amp; Debug Servers window's step detail and a log line,
/// and each of those is copied onward: into a bug report, an export, a screenshot. Masking once at the source is the
/// only place that covers them all.
/// </para>
/// <para>
/// <b>Credentials only, and always.</b> Scheme, host, port, path and parameter names stay as written, so the address
/// is still recognisable and which parameter was wrong is still diagnosable. That differs from
/// <see cref="ConversationRedactor.Endpoint"/>, which pseudonymises every name for an export and can be turned off.
/// A token is never a name worth keeping, so nothing here can be turned off.
/// </para>
/// <para>
/// <b>Textual, as <see cref="ConversationRedactor.Endpoint"/> is,</b> so a malformed address, which is exactly the one
/// a failure names, is masked too.
/// </para>
/// </remarks>
public static class EndpointCredentials
{
    /// <summary>What stands in for a credential.</summary>
    public const string Mask = "<redacted>";

    /// <summary>
    /// The shortest secret <see cref="Scrub"/> looks for on its own. A shorter value would match too much of a
    /// message, such as a digit of a port, and a value that short guards little.
    /// </summary>
    private const int ShortestEchoedSecret = 4;

    /// <summary>The address with its credentials masked; text with no <c>://</c> is returned unchanged.</summary>
    public static string MaskEndpoint(string endpoint)
    {
        var mark = endpoint.IndexOf("://", StringComparison.Ordinal);
        if (mark < 0) return endpoint;

        var authorityStart = mark + 3;
        var authorityEnd = endpoint.IndexOfAny(['/', '?', '#'], authorityStart);
        if (authorityEnd < 0) authorityEnd = endpoint.Length;

        var authority = endpoint[authorityStart..authorityEnd];
        var at = authority.LastIndexOf('@');
        var shown = new StringBuilder(endpoint.Length)
            .Append(endpoint, 0, authorityStart)
            .Append(at < 0 ? authority : Mask + authority[at..]);

        var tail = endpoint[authorityEnd..];
        var cut = tail.IndexOfAny(['?', '#']);
        if (cut < 0) return shown.Append(tail).ToString();

        shown.Append(tail, 0, cut);
        foreach (var (delimiter, name, value) in Parameters(tail[cut..]))
        {
            shown.Append(delimiter);
            if (name is null) shown.Append(value.Length == 0 ? "" : Mask);
            else shown.Append(name).Append('=').Append(value.Length == 0 ? "" : Mask);
        }
        return shown.ToString();
    }

    /// <summary>
    /// Text that may name the address, such as a failure built from an exception's message, with the address masked
    /// wherever it appears, and each of its secrets masked wherever the text repeats one on its own.
    /// </summary>
    public static string Scrub(string text, string endpoint)
    {
        if (text.Length == 0) return text;
        var shown = MaskEndpoint(endpoint);
        if (shown == endpoint) return text;

        text = text.Replace(endpoint, shown, StringComparison.Ordinal);
        foreach (var secret in Secrets(endpoint).Where(s => s.Length >= ShortestEchoedSecret)
                     .OrderByDescending(s => s.Length))
        {
            text = text.Replace(secret, Mask, StringComparison.Ordinal);
        }
        return text;
    }

    /// <summary>The user information and every parameter value, as written and as a parsed URI would show them.</summary>
    private static IEnumerable<string> Secrets(string endpoint)
    {
        var mark = endpoint.IndexOf("://", StringComparison.Ordinal);
        var authorityStart = mark + 3;
        var authorityEnd = endpoint.IndexOfAny(['/', '?', '#'], authorityStart);
        if (authorityEnd < 0) authorityEnd = endpoint.Length;

        var at = endpoint.LastIndexOf('@', authorityEnd - 1, authorityEnd - authorityStart);
        var raw = new List<string>();
        if (at >= 0)
        {
            // The password on its own too: a message can name it without the user name. The user name on its own
            // is not looked for, since it is usually an ordinary word.
            var userInfo = endpoint[authorityStart..at];
            raw.Add(userInfo);
            if (userInfo.IndexOf(':') is var colon and >= 0) raw.Add(userInfo[(colon + 1)..]);
        }

        var tail = endpoint[authorityEnd..];
        var cut = tail.IndexOfAny(['?', '#']);
        if (cut >= 0) raw.AddRange(Parameters(tail[cut..]).Select(p => p.Value).Where(v => v.Length > 0));

        foreach (var secret in raw)
        {
            yield return secret;
            string decoded;
            try { decoded = Uri.UnescapeDataString(secret); }
            catch (UriFormatException) { continue; }
            if (decoded != secret) yield return decoded;
        }
    }

    /// <summary>
    /// A query or fragment, from its leading <c>?</c> or <c>#</c>, as its parameters: each with the delimiter before
    /// it, its name when it has an <c>=</c>, and its value.
    /// </summary>
    private static IEnumerable<(char Delimiter, string? Name, string Value)> Parameters(string query)
    {
        var start = 0;
        while (start < query.Length)
        {
            var next = query.IndexOfAny(['?', '#', '&'], start + 1);
            if (next < 0) next = query.Length;
            var part = query[(start + 1)..next];
            var equals = part.IndexOf('=');
            yield return equals < 0 ? (query[start], null, part) : (query[start], part[..equals], part[(equals + 1)..]);
            start = next;
        }
    }
}
