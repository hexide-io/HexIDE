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
/// <para>
/// <b>Where an address can be read two ways, the one that hides more is taken</b> (#7917). A password or key with a
/// <c>/</c>, <c>?</c> or <c>#</c> in it, as a base64 one often has, ends the host part early and leaves the <c>@</c> that
/// marks it as a credential behind. So an <c>@</c> anywhere after the host part counts as that one, though it can be an
/// ordinary part of a path. A hidden host costs a moment, and a password in an export can't be taken back.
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

        if (LateAt(endpoint, authorityEnd) is { } late)
        {
            // Past a ? or a #, what follows the last @ can be the rest of a parameter's value, so none of it is shown.
            return endpoint.AsSpan(authorityEnd, late - authorityEnd).IndexOfAny('?', '#') >= 0
                ? endpoint[..authorityStart] + Mask
                : MaskEndpoint(string.Concat(endpoint.AsSpan(0, authorityStart), "@", endpoint.AsSpan(late + 1)));
        }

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
    /// Where the last <c>@</c> after the host part is, or null for none. It may end a user name and password that hold a
    /// character which ends a host.
    /// </summary>
    internal static int? LateAt(string endpoint, int authorityEnd) =>
        endpoint.LastIndexOf('@') is var at && at > authorityEnd ? at : null;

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

    /// <summary>
    /// The user information and every parameter value, as written and as a parsed URI would show them. An address that can be
    /// read two ways gives the secrets of both.
    /// </summary>
    private static IEnumerable<string> Secrets(string endpoint)
    {
        var mark = endpoint.IndexOf("://", StringComparison.Ordinal);
        var authorityStart = mark + 3;
        var authorityEnd = endpoint.IndexOfAny(['/', '?', '#'], authorityStart);
        if (authorityEnd < 0) authorityEnd = endpoint.Length;

        var raw = new List<string>();
        AddUserInfo(endpoint.LastIndexOf('@', authorityEnd - 1, authorityEnd - authorityStart));
        AddParameters(authorityEnd);
        if (LateAt(endpoint, authorityEnd) is { } late)
        {
            AddUserInfo(late);
            AddParameters(late + 1);
        }

        void AddUserInfo(int at)
        {
            if (at < 0) return;
            // The password on its own too: a message can name it without the user name. The user name on its own
            // is not looked for, since it is usually an ordinary word.
            var userInfo = endpoint[authorityStart..at];
            raw.Add(userInfo);
            if (userInfo.IndexOf(':') is var colon and >= 0) raw.Add(userInfo[(colon + 1)..]);
        }

        void AddParameters(int from)
        {
            if (endpoint.IndexOfAny(['?', '#'], from) is var cut and >= 0)
                raw.AddRange(Parameters(endpoint[cut..]).Select(p => p.Value).Where(v => v.Length > 0));
        }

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
