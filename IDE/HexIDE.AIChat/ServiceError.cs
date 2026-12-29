using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HexIDE.Redaction;
using HexIDE.Shared;

namespace HexIDE.AIChat;

/// <summary>
/// Sends a request, and says why a service won't answer it (#8462). The reason is the service's own text, shown in the panel, where
/// people copy it from: so no key, no address and no person's folder stays in it, whichever of the two protocols it came by.
/// </summary>
internal static partial class ServiceError
{
    /// <summary>The most of a reason that is shown. A service's own is a sentence or two.</summary>
    internal const int Longest = 300;

    // The most of a text that is searched for what to hide. A pattern takes long over a single word of 64 KB, and only the start is shown.
    private const int MostSearched = 4000;

    // A service that keeps its refusal open, or never ends it, is one that gave no reason.
    private const int MostRead = 64 * 1024;
    private static readonly TimeSpan ReadFor = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The service's reply, once its status says that it has one. A refusal is an <see cref="HttpRequestException"/> with that
    /// status, and the service's reason as its message, or no message when it gave none.
    /// </summary>
    public static async Task<HttpResponseMessage> SendAsync(HttpClient http, HttpRequestMessage request, string apiKey, string baseUrl,
        CancellationToken ct)
    {
        HttpResponseMessage response;
        try { response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct); }
        catch (HttpRequestException ex)
        {
            // .NET names the computer it couldn't reach, or a proxy on the way.
            throw new HttpRequestException(ex.HttpRequestError, Shown(ex.Message, apiKey, baseUrl), ex, ex.StatusCode);
        }
        if (response.IsSuccessStatusCode) return response;
        using (response)
            throw new HttpRequestException(Shown(await ReasonAsync(response.Content, ct), apiKey, baseUrl), null, response.StatusCode);
    }

    private static async Task<string?> ReasonAsync(HttpContent content, CancellationToken ct)
    {
        string body;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(ReadFor);
        try
        {
            using var reader = new StreamReader(await content.ReadAsStreamAsync(limit.Token));
            var buffer = new char[MostRead];
            body = new string(buffer, 0, await reader.ReadBlockAsync(buffer, limit.Token));
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException
                                   || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            return null;
        }
        try { return ReasonIn(JsonNode.Parse(body)); }
        catch (JsonException)
        {
            // Not a web page: what a gateway puts there is no sentence.
            return IsPlainText(content.Headers.ContentType) ? body : null;
        }
    }

    private static bool IsPlainText(MediaTypeHeaderValue? type) => type?.MediaType?.Equals("text/plain", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// The reason in an error a service sent as JSON, or null where it holds none. Most put it in <c>error.message</c>. Ollama has
    /// sent <c>error</c> as the text itself, other local servers <c>message</c> or <c>detail</c>, and one puts it all in an array.
    /// </summary>
    public static string? ReasonIn(JsonNode? reply)
    {
        if (reply is JsonArray { Count: > 0 } list) reply = list[0];
        if (reply is not JsonObject error) return null;
        return (error["error"] is JsonObject inner ? Text(inner["message"]) ?? Text(inner["type"]) : Text(error["error"]))
            ?? Text(error["message"]) ?? Text(error["detail"]);
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;

    /// <summary>
    /// A text from outside, fit to show: on one line, no longer than <see cref="Longest"/>, without characters that show nothing,
    /// and with <see cref="EndpointCredentials.Mask"/> for each word that holds the key, a part of it, or an address, and for the
    /// person's name in a path. The rest of a path stays, since a model's file is what the reason is about.
    /// </summary>
    public static string Shown(string? text, string apiKey, string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var line = new StringBuilder();
        foreach (var (rune, hidden) in HiddenText.Read(text))
        {
            if (line.Length > MostSearched) break;
            if (Rune.IsControl(rune) || Rune.IsWhiteSpace(rune)) line.Append(' ');
            else if (!hidden) line.Append(rune.ToString());
        }
        var host = Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ? uri.Host : null;
        var start = Start(line.ToString(), out var cut);
        var shown = Words().Replace(PersonsFolder().Replace(start, EndpointCredentials.Mask), word => IsPrivate(word.Value, apiKey.Trim(), host)
            // The quotes, brackets and full stop round it stay, so the sentence still reads as one.
            ? Punctuation().Match(word.Value).Value + EndpointCredentials.Mask + ClosingPunctuation().Match(word.Value).Value
            : word.Value);
        shown = Spaces().Replace(shown, " ").Trim();
        if (shown.Length <= Longest) return cut ? shown + "…" : shown;
        var end = shown.LastIndexOf(' ', Longest - 1);
        if (end < Longest / 2) end = char.IsHighSurrogate(shown[Longest - 2]) ? Longest - 2 : Longest - 1;
        return shown[..end].TrimEnd() + "…";
    }

    // Cut between two words, since half an address or half a key can't be told from any other word.
    private static string Start(string line, out bool cut)
    {
        cut = line.Length > MostSearched;
        if (!cut) return line;
        var start = line[..Math.Max(line.LastIndexOf(' ', MostSearched), 0)];
        return string.IsNullOrWhiteSpace(start) ? EndpointCredentials.Mask : start;
    }

    private static bool IsPrivate(string word, string key, string? host)
    {
        // An address: any at all, as a service may name one that says more than its own, and this service's by its name alone.
        if (word.Contains("://") || word.Contains("www.", StringComparison.OrdinalIgnoreCase)) return true;
        if (host is { Length: > 0 } && word.Contains(host, StringComparison.OrdinalIgnoreCase)) return true;
        // Another computer's, where a port, a path or its shape tells it from "output_config.format".
        if (Address().IsMatch(word) || HoldsIpv6(word)) return true;
        // A key: this one, whole or in part, and what looks like any. Services show the ends of a refused key, with stars between.
        if (key.Length > 0 && word.Contains(key, StringComparison.Ordinal)) return true;
        if (StarredKey().IsMatch(word)) return true;
        if (key.Length < 16) return false;
        for (var i = 0; i + SharedRun <= key.Length; i++)
            if (word.Contains(key.AsSpan(i, SharedRun), StringComparison.Ordinal)) return true;
        return false;
    }

    private static bool HoldsIpv6(string word)
    {
        foreach (Match run in ColonRun().Matches(word))
        {
            // In a sentence a colon can follow the address. A time, 12:30:45, isn't one.
            var text = run.Value.EndsWith(':') && !run.Value.EndsWith("::", StringComparison.Ordinal) ? run.Value[..^1] : run.Value;
            if (text.Any(char.IsAsciiHexDigit) && IPAddress.TryParse(text, out var address) && address.AddressFamily == AddressFamily.InterNetworkV6)
                return true;
        }
        return false;
    }

    // Long enough that a word of the language isn't in a key by chance.
    private const int SharedRun = 6;

    // The name behind Users or home in a path. With a drive letter it can be of several words, up to the next separator.
    [GeneratedRegex(@"(?<=[A-Za-z]:[\\/]+Users[\\/]+)[^\\/""'<>|:*?]{1,64}(?=[\\/])|(?<=[\\/](?:Users|home)[\\/]+)[^\s\\/""'`<>|:*?,;)\]}]+(?<!\.)",
        RegexOptions.IgnoreCase)]
    private static partial Regex PersonsFolder();
    [GeneratedRegex(@"(?<![\w:.])[0-9A-Fa-f]*:[0-9A-Fa-f:]*:[0-9A-Fa-f]*(?:(?<=:\d+)(?:\.\d+){3}|:)?")] private static partial Regex ColonRun();
    [GeneratedRegex(@"\S+")] private static partial Regex Words();
    [GeneratedRegex(@" {2,}")] private static partial Regex Spaces();
    [GeneratedRegex(@"^[""'`(\[{<]*")] private static partial Regex Punctuation();
    [GeneratedRegex(@"[""'`)\]}>.,;:!?]*$")] private static partial Regex ClosingPunctuation();
    [GeneratedRegex(@"(?<![\w.])\d{1,3}(\.\d{1,3}){3}(?![\w.])|[A-Za-z][\w.-]*:\d{2,5}(?!\w)|\w\.[A-Za-z]{2,}/")] private static partial Regex Address();
    [GeneratedRegex(@"\bsk-\w|\w[*•]{3,}|[*•]{3,}\w")] private static partial Regex StarredKey();
}
