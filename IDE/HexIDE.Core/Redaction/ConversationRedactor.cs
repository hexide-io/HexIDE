using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HexIDE.Redaction;

/// <summary>
/// Rewrites the six places a captured conversation carries something about the machine it ran on.
/// </summary>
/// <remarks>
/// <b>The surface is enumerable, and that is a finding rather than a simplification.</b> Names reach the
/// wire through the handshake's root URI, its workspace folders, and the URI of every document — and three
/// further categories are not paths at all: the server launch configuration a user wrote by hand, the
/// settings a user wrote for the server itself, which the client sends it, and a debug session's launch
/// configuration, which the client sends its adapter (<see cref="Message"/>).
///
/// <para>
/// <b>This used to say the primary editor's traffic was already path-free</b>, because VB6 forms and
/// modules rode an opaque <c>vb6:</c> scheme that carried a component name and nothing else. That scheme is
/// retired (hexide-io/HexIDE#273): a document is now named by its file where it has one, and
/// <c>untitled:&lt;Project&gt;/&lt;Name&gt;.&lt;ext&gt;</c> where it does not. So the editor's own traffic
/// is the largest source of real paths in a capture rather than the one source with none, and the reasoning
/// is recorded here because a reader meeting the old sentence would reasonably conclude this file had less
/// to do than it does.
/// </para>
///
/// <para>
/// <b>Launch configuration is its own category because no content-agnostic rule would recognise it.</b>
/// Command, arguments, working directory, endpoint and pipe name are user-authored, and a command-line
/// argument is where a token or an internal hostname lives. So an argument is treated as opaque and
/// replaced whole, rather than parsed for things that look like secrets — a rule that only catches the
/// secrets somebody thought of.
/// </para>
///
/// <para>
/// <b>This governs egress, never display.</b> The live view belongs to the person who owns the files and
/// needs no protection from their own paths; redacting it would also break the raw-body affordance, which
/// is the only thing that proves what actually crossed the wire.
/// </para>
///
/// <para>
/// <b>An <c>untitled:</c> name is pseudonymised like a path, because it is made of exactly what a path is
/// made of.</b> Its two segments are the project's name and the document's own name, both typed by the
/// developer, and a document having no file yet is no reason to disclose what they called it. It is treated
/// as a path rather than replaced whole for the same reason a <c>file:</c> URI is: the shape survives, so a
/// reader can still see that two messages concerned two documents of one project.
/// </para>
///
/// <para>
/// <b>What it deliberately leaves alone: the extension, the drive letter, and a bare switch.</b> Each is
/// argued at its own member below. What it no longer leaves alone is a VB6 document's name — that was a
/// recorded limit of the <c>vb6:</c> scheme and it went with the scheme.
/// </para>
/// </remarks>
public sealed partial class ConversationRedactor
{
    private readonly Pseudonymiser _names;
    private readonly List<(string Path, string Token)> _roots = [];

    /// <param name="names">
    /// The session's mapping. Shared across every surface on purpose: the same directory appearing in a
    /// root URI, a document URI and a working directory must come back as the same name, or a reader
    /// cannot tell that the three referred to one place.
    /// </param>
    /// <param name="pseudonymise">
    /// False turns every method below into an identity function, which is the opt-out for a developer who
    /// wants real values and accepts what that means, with one exception: <see cref="Body"/> still masks a
    /// credential in a web or WebSocket address, which is not a name worth keeping (#7652). No caller in the
    /// IDE passes false. <b>Strictly non-default, and its state must travel
    /// with anything exported</b> — an export that does not say whether it was redacted is worse than one
    /// that never was, because the reader cannot tell which they are holding.
    /// </param>
    /// <param name="sensitiveRoots">An explicit root set, for callers supplying their own environment.</param>
    public ConversationRedactor(Pseudonymiser names, bool pseudonymise = true,
        IEnumerable<(string Path, string Token)>? sensitiveRoots = null)
    {
        _names = names;
        IsPseudonymising = pseudonymise;
        foreach (var (path, token) in sensitiveRoots ?? [
            (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "<home>"),
            (System.IO.Path.GetTempPath(), "<temp>")])
            AddRoot(path, token);
    }

    public void AddWorkspaceRoot(string path) => AddRoot(path, "<workspace>");

    private void AddRoot(string path, string token)
    {
        if (System.Uri.TryCreate(path, UriKind.Absolute, out var uri) && uri.IsFile)
            path = System.Uri.UnescapeDataString(uri.LocalPath);
        path = path.Replace('\\', '/').TrimEnd('/');
        if (path.Length == 0) return;
        foreach (var spelling in new[] { path, path.Replace('/', '\\'),
                     string.Join('/', path.Split('/').Select(System.Uri.EscapeDataString)).Replace("%3A", ":") })
            _roots.Add((spelling, token));
        _roots.Sort((a, b) => b.Path.Length.CompareTo(a.Path.Length));
    }

    private string ReplaceRoots(string text)
    {
        foreach (var (path, token) in _roots)
        {
            var comparison = OperatingSystem.IsWindows() || path.Contains(':') || path.StartsWith("\\\\") || path.StartsWith("//")
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            text = text.Replace(path, token, comparison);
            // JSON carries backslashes doubled, including in prose inside a message.
            text = text.Replace(path.Replace("\\", "\\\\"), token, comparison);
        }
        return text;
    }

    /// <summary>Whether anything here is actually being rewritten.</summary>
    public bool IsPseudonymising { get; }

    /// <summary>How many distinct values have been given names.</summary>
    public long NamedValues => _names.Assigned;

    /// <summary>
    /// Document URIs, JSON path fields and plain absolute paths in a message body, rewritten in place.
    /// </summary>
    /// <remarks>
    /// Textual rather than structural, because the body may be one this client could not decode — which is
    /// exactly when an export is worth having — and because the capture's whole claim is that it holds the
    /// bytes that crossed the wire rather than a re-serialization of a decoded object. A message that carries
    /// configuration a user wrote needs one structural step first, and <see cref="Message"/> is the entry for it.
    ///
    /// <para>
    /// <b>A web or WebSocket address keeps its host and path, and loses its credentials</b> (#7652), whether or not
    /// names are pseudonymised: a user name,
    /// password or parameter value is masked by <see cref="EndpointCredentials.MaskEndpoint"/>. A failure to reach a
    /// configured endpoint names it in a lifecycle row, so a token written into the address was exported as it
    /// was typed. The transports mask it where they name it now; this covers a capture recorded before that, and
    /// an address a server sends.
    /// </para>
    /// </remarks>
    public string Body(string json)
    {
        if (json.Length == 0) return json;
        if (!IsPseudonymising) return WithoutCredentials(json);

        // One pass keeps a path inside a URI or JSON field from being named a second time.
        var named = BodyValue().Replace(ReplaceRoots(json), match =>
        {
            if (match.Groups["uri"].Success) return Uri(match.Value);
            if (!match.Groups["field"].Success) return LocalPath(match.Value);
            try
            {
                var path = JsonSerializer.Deserialize<string>(match.Groups["value"].Value)!;
                // A configuration value under a key called path is already a name (Message), and naming it again
                // would give one value two names.
                if (SchemeOf(path) is not null || _names.Issued(path)) return match.Value;
                return match.Groups["field"].Value + JsonSerializer.Serialize(LocalPath(path));
            }
            catch (JsonException) { return match.Value; }
        });
        return WithoutCredentials(named);
    }

    private static string WithoutCredentials(string text) =>
        WebAddress().Replace(text, address => EndpointCredentials.MaskEndpoint(address.Value));

    /// <summary>What stands in for a body that carries configuration a user wrote and can't be read whole.</summary>
    public const string WithheldBody =
        """{"hexide":"withheld","reason":"it carries configuration a user wrote and could not be read whole"}""";

    /// <summary>
    /// Whether a message carries configuration a user wrote: a language server's settings, or a debug session's
    /// launch configuration.
    /// </summary>
    /// <remarks>
    /// A server's settings are <c>initialize</c>'s <c>initializationOptions</c>,
    /// <c>workspace/didChangeConfiguration</c>'s <c>settings</c>, and the client's reply to
    /// <c>workspace/configuration</c> (#7114). A launch configuration is the <c>arguments</c> of <c>launch</c>,
    /// <c>attach</c> and <c>restart</c>, and of the adapter's <c>runInTerminal</c> and <c>startDebugging</c>, which
    /// carry it back by specification (#7118).
    ///
    /// <para>
    /// <b>Keyed on the method alone, which fails closed.</b> The two protocols share no carrier's shape: a JSON-RPC
    /// message has <c>params</c> and no top-level <c>arguments</c>, and a debug adapter's has no <c>params</c>. So
    /// a message of the other protocol that shares a carrier's name has nothing found in it and keeps its bytes,
    /// unless it can't be read whole, when it is withheld. Asking the connection which protocol it speaks would
    /// instead let a debug session's carrier out whole wherever the answer was wrong.
    /// </para>
    /// </remarks>
    /// <param name="method">The message's method, or for a reply, the method of the request it answers.</param>
    /// <param name="isAnswer">True for a reply, whose body names no method of its own.</param>
    public static bool CarriesConfiguration(string? method, bool isAnswer) => ConfigurationAt(method, isAnswer) is not null;

    private static string[]? ConfigurationAt(string? method, bool isAnswer) => (method, isAnswer) switch
    {
        ("initialize", false) => ["params", "initializationOptions"],
        ("workspace/didChangeConfiguration", false) => ["params", "settings"],
        ("workspace/configuration", true) => ["result"],
        ("launch" or "attach" or "restart" or "runInTerminal" or "startDebugging", false) => ["arguments"],
        _ => null,
    };

    /// <summary>
    /// A stored body's halves, ready to leave the machine: configuration a user wrote replaced value by value, then
    /// <see cref="Body(string)"/>. Null when the body carries configuration and can't be read whole, so none of it
    /// may leave.
    /// </summary>
    /// <remarks>
    /// <b>Configuration is treated as launch arguments are,</b> and for the same reason. A server's settings come
    /// from <c>lsp-servers.json</c> (#7114) and a debug session's from a launch file (#7118), both written by hand,
    /// and a token, an environment variable or an internal host sits there. No content-agnostic rule would
    /// recognise one, so every value is replaced whole: a string or a number becomes a pseudonym, the same one
    /// wherever that value appears. Keys, nesting, <c>true</c>, <c>false</c> and <c>null</c> are kept, because a
    /// reader needs to see what was set, and none of those can carry a secret. A key a user chose, such as a host
    /// name used as one or an environment variable's name, is therefore kept too. No field is exempt, a debug
    /// adapter's own included: a launch's <c>program</c> becomes one name rather than a path named segment by
    /// segment, which costs a reader its alignment with later source paths and costs no secret.
    ///
    /// <para>
    /// <b>Only the configuration's own bytes change.</b> Its span is found by reading the body and replaced in
    /// place, so everything around them is still the bytes that crossed the wire.
    /// </para>
    ///
    /// <para>
    /// <b>Fails closed.</b> A truncated body is a head and a tail, neither of them JSON, and a body that won't
    /// parse can't be searched; the text rule alone would let a token through either. So such a carrier
    /// doesn't leave at all, and the caller puts <see cref="WithheldBody"/> in its place.
    /// </para>
    ///
    /// <para>
    /// <b>Not covered:</b> a server or an adapter that echoes a value back, in a log message, a diagnostic or a
    /// debuggee's output, sends it in a message this rule doesn't know to look in.
    /// </para>
    /// </remarks>
    /// <param name="head">The body, or its head when it was truncated.</param>
    /// <param name="tail">The truncated body's tail, or null.</param>
    /// <param name="method">The message's method, or for a reply, the method of the request it answers.</param>
    /// <param name="isAnswer">True for a reply.</param>
    public (string Head, string? Tail)? Message(string head, string? tail, string? method, bool isAnswer)
    {
        if (!IsPseudonymising) return (head, tail);

        if (ConfigurationAt(method, isAnswer) is { } path)
        {
            if (tail is not null || ReplaceConfiguration(head, path) is not { } replaced) return null;
            head = replaced;
        }

        return (Body(head), tail is null ? null : Body(tail));
    }

    /// <summary>The body with each value under <paramref name="path"/> replaced, or null if it won't parse.</summary>
    private string? ReplaceConfiguration(string json, string[] path)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        try
        {
            var spans = ConfigurationSpans(bytes, path);
            if (spans.Count == 0) return json;

            var text = new StringBuilder(json.Length);
            var at = 0;
            foreach (var (start, end) in spans)
            {
                var value = JsonNode.Parse(bytes.AsSpan(start, end - start));
                text.Append(Encoding.UTF8.GetString(bytes, at, start - at));
                text.Append(Opaque(value)?.ToJsonString() ?? "null");
                at = end;
            }

            text.Append(Encoding.UTF8.GetString(bytes, at, bytes.Length - at));
            return text.ToString();
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            // Not JSON, or JSON a node can't hold, such as a repeated key. Either way the configuration can't be
            // found for certain, so the body is withheld.
            return null;
        }
    }

    /// <summary>
    /// Where each value at <paramref name="path"/> sits in the body, as byte offsets. Reads the whole body, so
    /// one that isn't JSON throws rather than answering for the part before the fault.
    /// </summary>
    private static List<(int Start, int End)> ConfigurationSpans(byte[] json, string[] path)
    {
        var spans = new List<(int Start, int End)>();
        var reader = new Utf8JsonReader(json);
        if (!reader.Read()) throw new JsonException("an empty body");
        if (reader.TokenType == JsonTokenType.StartObject) Descend(ref reader, path, 0, spans);
        else reader.Skip();
        while (reader.Read()) { /* the rest must be JSON too */ }
        return spans;

        static void Descend(ref Utf8JsonReader reader, string[] path, int level, List<(int Start, int End)> spans)
        {
            // At an object's start. Every property is visited, so a repeated key is found each time.
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var named = reader.ValueTextEquals(path[level]);
                reader.Read();
                if (named && level == path.Length - 1)
                {
                    var start = (int)reader.TokenStartIndex;
                    reader.Skip();
                    spans.Add((start, (int)reader.BytesConsumed));
                }
                else if (named && reader.TokenType == JsonTokenType.StartObject)
                    Descend(ref reader, path, level + 1, spans);
                else
                    reader.Skip();
            }
        }
    }

    /// <summary>The same shape, with every string and number replaced by its pseudonym.</summary>
    private JsonNode? Opaque(JsonNode? node) => node switch
    {
        null => null,
        JsonObject properties => new JsonObject(properties.Select(p => KeyValuePair.Create(p.Key, Opaque(p.Value)))),
        JsonArray items => new JsonArray([.. items.Select(Opaque)]),
        JsonValue value => value.GetValueKind() switch
        {
            JsonValueKind.True or JsonValueKind.False => JsonValue.Create(value.GetValue<bool>()),
            JsonValueKind.String => JsonValue.Create(_names.For(value.GetValue<string>())),
            _ => JsonValue.Create(_names.For(value.ToJsonString())),
        },
        _ => null,
    };

    /// <summary>
    /// A document URI — <c>file:</c>, <c>untitled:</c> or <c>archive-entry:</c> — as it appears inside a JSON body.
    /// </summary>
    /// <remarks>
    /// Stops at the JSON string delimiter and steps over escape sequences, so a path carrying a
    /// <c>\uXXXX</c> escape is matched whole rather than truncated mid-escape. The matched text is never
    /// decoded: two differently-escaped spellings of one path are meant to produce two different
    /// pseudonyms, because that difference is precisely the kind of defect this preserves. The same applies
    /// to case, which matters more for <c>untitled:</c> than for a path — two <c>untitled:</c> names are
    /// compared case-insensitively by the client, so two spellings reaching the wire is a defect worth
    /// seeing rather than one worth folding away here.
    ///
    /// <para>
    /// <b>All three schemes, one expression, and it will match the word in prose too.</b> A diagnostic message
    /// quoting a URI has it replaced along with the real ones. That is the safe direction for something
    /// that governs egress, and it was already true of <c>file:</c>.
    /// </para>
    /// </remarks>
    // Quoted paths may contain spaces. Unquoted paths stop at prose punctuation; a slash inside a
    // method name or URL is not a Unix root. Relative paths cannot be distinguished from ordinary words.
    [GeneratedRegex("""(?<field>"path"\s*:\s*)(?<value>"(?!(?:archive-entry|file|untitled):)(?:\\.|[^"\\])*")|(?<uri>(?:archive-entry|file|untitled):(?:\\.|[^"\\\s])*)|(?<=["'])(?:[A-Za-z]:[/\\]|\\\\|/)[^"'\r\n]+|(?<![\w:/\\])(?:[A-Za-z]:[/\\]|\\\\|/)[^\s"'<>|,;()\[\]{}]+""", RegexOptions.IgnoreCase)]
    private static partial Regex BodyValue();

    /// <summary>A web or WebSocket address, up to the first space, quote or angle bracket.</summary>
    /// <remarks>
    /// A JSON escape such as <c>\u0026</c> stays inside the match, so a parameter after an escaped ampersand is
    /// masked with the one before it rather than left out.
    /// </remarks>
    [GeneratedRegex("""\b(?:wss?|https?)://[^\s"'<>]+""", RegexOptions.IgnoreCase)]
    private static partial Regex WebAddress();

    /// <summary>
    /// One URI. File, untitled and archive-entry URIs are rewritten segment by segment; every other scheme
    /// is left alone.
    /// </summary>
    /// <remarks>
    /// <b>Per segment, not per URI, and the drive letter is kept verbatim.</b> Naming a whole URI with one
    /// pseudonym loses the structure a reader needs — that two documents sit in one directory, that a path
    /// is three deep rather than eight — and it loses the case question entirely. A drive letter is not
    /// user content, and its case is the single most expensive normalisation defect this project has
    /// recorded, so it survives untouched.
    ///
    /// <para>
    /// The extension survives too. Routing is by extension here, by specification, so <c>.cls</c> against
    /// <c>.frm</c> is a diagnosis rather than a detail — and an extension is not somebody's name.
    /// </para>
    /// </remarks>
    public string Uri(string uri)
    {
        if (!IsPseudonymising || uri.Length == 0) return uri;
        if (HexIDE.Lsp.ArchiveEntryUri.TryParse(uri, out var container, out _))
        {
            var query = uri.IndexOf("?container=", StringComparison.Ordinal);
            var pathStart = "archive-entry:/".Length;
            return uri[..pathStart] + string.Join('/', uri[pathStart..query].Split('/')
                .Select(e => Segment(e, keepExtension: true)))
                + "?container=" + System.Uri.EscapeDataString(Uri(container));
        }
        if (uri.StartsWith("archive-entry:", StringComparison.OrdinalIgnoreCase))
            return "archive-entry:" + _names.For(uri["archive-entry:".Length..]);
        if (SchemeOf(uri) is not { } scheme) return uri;

        var rest = ReplaceRoots(uri[scheme.Length..]);

        var segments = rest.Split('/');
        for (var i = 0; i < segments.Length; i++)
        {
            var last = i == segments.Length - 1;
            segments[i] = Segment(segments[i], keepExtension: last);
        }

        return scheme + string.Join('/', segments);
    }

    /// <summary>
    /// The scheme of a URI this rewrites, sliced from the original so its own capitalisation survives.
    /// </summary>
    /// <remarks>
    /// Two schemes, listed rather than derived from the first colon. A scheme this file does not understand
    /// must be left alone — its part after the colon may not be a path at all, and splitting it on slashes
    /// would produce a plausible-looking URI that means something else.
    /// </remarks>
    private static string? SchemeOf(string uri) =>
        uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? uri[.."file:".Length]
        : uri.StartsWith("untitled:", StringComparison.OrdinalIgnoreCase) ? uri[.."untitled:".Length]
        : null;

    /// <summary>A path on this machine, such as a server's working directory.</summary>
    /// <remarks>
    /// Both separators are handled and each is put back as it was found. A path written with backslashes
    /// coming back with forward ones would be a change to the very thing a reader is examining.
    /// </remarks>
    public string LocalPath(string path)
    {
        if (!IsPseudonymising || path.Length == 0) return path;

        path = ReplaceRoots(path);
        var rebuilt = new StringBuilder(path.Length);
        var segment = new StringBuilder(32);

        foreach (var c in path)
        {
            if (c is '/' or '\\')
            {
                rebuilt.Append(Segment(segment.ToString(), keepExtension: false)).Append(c);
                segment.Clear();
                continue;
            }

            segment.Append(c);
        }

        return rebuilt.Append(Segment(segment.ToString(), keepExtension: true)).ToString();
    }

    /// <summary>
    /// A server's executable, whose directories are rewritten and whose file name is not.
    /// </summary>
    /// <remarks>
    /// <b>The file name is the one thing an author needs and the directories are the part that identifies
    /// a machine.</b> Knowing the server was <c>texlab</c> is most of what makes a capture readable;
    /// knowing which folder somebody keeps it in is not. This does mean an executable whose own name is
    /// sensitive is disclosed, which the opt-in preview exists to catch.
    /// </remarks>
    public string CommandPath(string command)
    {
        if (!IsPseudonymising || command.Length == 0) return command;

        var cut = command.LastIndexOfAny(['/', '\\']);
        return cut < 0 ? command : LocalPath(command[..cut]) + command[cut..];
    }

    /// <summary>
    /// A server's launch arguments: switches kept, everything else replaced whole.
    /// </summary>
    /// <remarks>
    /// A bare switch is protocol and says nothing about the machine — <c>--stdio</c> is worth keeping and
    /// costs nothing. Anything carrying a value is opaque, because the value could be a path, a port, a
    /// hostname or a token, and there is no way to tell which from the outside. Replacing it whole is the
    /// only honest answer; guessing which arguments are safe is how a token ships.
    /// </remarks>
    public IReadOnlyList<string> LaunchArguments(IReadOnlyList<string> arguments)
    {
        if (!IsPseudonymising || arguments.Count == 0) return arguments;

        var result = new string[arguments.Count];
        for (var i = 0; i < arguments.Count; i++)
        {
            result[i] = IsBareSwitch(arguments[i]) ? arguments[i] : _names.For(arguments[i]);
        }

        return result;
    }

    /// <summary>
    /// The address a server was reached at: scheme and port kept as written, host and path rewritten.
    /// </summary>
    /// <remarks>
    /// <b>Textual, and deliberately not built from a parsed <see cref="System.Uri"/>.</b> An earlier
    /// version handed the whole string to <c>Uri.TryCreate</c> and rebuilt the result from its parts, which
    /// produced two misrepresentations rather than a leak — and a diagnostic record that misdescribes what
    /// was configured is worse than one that says less.
    ///
    /// <list type="bullet">
    /// <item><description>
    /// <c>C:\pipe\foo.sock</c> came back as <c>file://C:/…/….sock</c>. A Windows path parses as an
    /// absolute URI, so the redactor invented a scheme the configuration never had and flipped the
    /// separators on the way. Measured, not imagined.
    /// </description></item>
    /// <item><description>
    /// <c>ws://host/lsp</c> came back as <c>ws://…:80/…</c>. <c>Uri.Port</c> answers with the scheme's
    /// default when none was written, so the record stated a port the user had not chosen.
    /// </description></item>
    /// </list>
    ///
    /// <para>
    /// So the authority is located in the original text and only the parts that name something are
    /// replaced. Everything else — the scheme's spelling, the presence or absence of a port, the
    /// separators — survives exactly as it was typed.
    /// </para>
    /// </remarks>
    public string Endpoint(string endpoint)
    {
        if (!IsPseudonymising || endpoint.Length == 0) return endpoint;

        var mark = endpoint.IndexOf("://", StringComparison.Ordinal);
        if (mark < 0)
        {
            // Not a URI at all. A Unix socket address and a Windows pipe path are both written as paths,
            // and going through the path rule keeps their depth and their separators instead of collapsing
            // the whole address to one word.
            return LocalPath(endpoint);
        }

        var authorityStart = mark + 3;
        var authorityEnd = endpoint.IndexOfAny(['/', '?', '#'], authorityStart);
        // A password or key holding one of those ends the host part early, and its first part would be taken for a host and a
        // port, which is kept (#7917). So what is before the last @ is one name, whatever it holds.
        if (authorityEnd >= 0 && EndpointCredentials.LateAt(endpoint, authorityEnd) is { } late)
            return endpoint[..authorityStart] + _names.For(endpoint[authorityStart..late]) + "@"
                + Endpoint("x://" + endpoint[(late + 1)..])["x://".Length..];
        var authority = authorityEnd < 0 ? endpoint[authorityStart..] : endpoint[authorityStart..authorityEnd];
        var tail = authorityEnd < 0 ? string.Empty : endpoint[authorityEnd..];

        return endpoint[..authorityStart] + Authority(authority) + Tail(tail);
    }

    /// <summary>Userinfo and host replaced; the port left exactly as written, or absent as written.</summary>
    private string Authority(string authority)
    {
        var at = authority.LastIndexOf('@');
        var credentials = at < 0 ? string.Empty : _names.For(authority[..at]) + "@";
        var hostAndPort = at < 0 ? authority : authority[(at + 1)..];

        // A port is found after the host, so an IPv6 literal's own colons have to be stepped over first.
        var closing = hostAndPort.LastIndexOf(']');
        var colon = hostAndPort.LastIndexOf(':');
        var hasPort = colon > closing;

        var host = hasPort ? hostAndPort[..colon] : hostAndPort;
        var port = hasPort ? hostAndPort[colon..] : string.Empty;

        return credentials + Host(host) + port;
    }

    /// <summary>A host, unless it is an address that names nothing and is therefore worth keeping.</summary>
    /// <remarks>
    /// Loopback and a wildcard bind both survive. Hiding loopback would make every local server look
    /// remote, and a wildcard is a material fact about how a server was reached — that it accepted a
    /// connection on every interface — rather than a name belonging to anybody.
    /// </remarks>
    private string Host(string host)
    {
        if (host.Length == 0) return host;

        var bare = host.StartsWith('[') && host.EndsWith(']') ? host[1..^1] : host;

        if (bare is "0.0.0.0" or "::" or "*"
            || bare.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            return host;
        }

        if (System.Net.IPAddress.TryParse(bare, out var address)
            && (System.Net.IPAddress.IsLoopback(address)
                || address.Equals(System.Net.IPAddress.Any)
                || address.Equals(System.Net.IPAddress.IPv6Any)))
        {
            return host;
        }

        // The brackets are punctuation the scheme requires, not part of the name, so they are put back
        // around the pseudonym rather than pseudonymised with it.
        return host.StartsWith('[') && host.EndsWith(']') ? $"[{_names.For(bare)}]" : _names.For(host);
    }

    /// <summary>
    /// The path, and a query or fragment as one opaque value each.
    /// </summary>
    /// <remarks>
    /// A path has structure worth keeping. A query does not, and it is a plausible place for a token, so it
    /// is replaced whole for the same reason a launch argument is.
    /// </remarks>
    private string Tail(string tail)
    {
        if (tail.Length == 0) return tail;

        var cut = tail.IndexOfAny(['?', '#']);
        var path = cut < 0 ? tail : tail[..cut];
        var query = cut < 0 ? string.Empty : tail[cut..];

        var rewritten = path is "" or "/" ? path : LocalPath(path);

        return query.Length == 0 ? rewritten : rewritten + query[0] + _names.For(query[1..]);
    }

    /// <summary>A named pipe, replaced whole.</summary>
    /// <remarks>
    /// A pipe name has no structure worth keeping and is frequently derived from a project or a user name.
    /// </remarks>
    public string PipeName(string pipe) =>
        !IsPseudonymising || pipe.Length == 0 ? pipe : _names.For(pipe);

    private string Segment(string segment, bool keepExtension)
    {
        if (segment.Length == 0 || segment is "<home>" or "<temp>" or "<workspace>") return segment;
        if (IsDriveLetter(segment)) return segment;

        if (!keepExtension) return _names.For(segment);

        var dot = segment.LastIndexOf('.');

        // A leading dot is the whole name, not an extension: `.gitignore` has nothing to keep.
        return dot <= 0
            ? _names.For(segment)
            : _names.For(segment[..dot]) + segment[dot..];
    }

    /// <summary>A switch with no value attached, which is protocol rather than content.</summary>
    /// <remarks>
    /// Deliberately narrow. A leading separator is allowed because VB6 convention accepts <c>/flag</c>, but
    /// a second one means this is a path wearing a switch's clothes. Anything with an <c>=</c> or a
    /// <c>:</c> carries a value, and a value is opaque.
    /// </remarks>
    private static bool IsBareSwitch(string argument) =>
        argument.Length > 1
        && argument[0] is '-' or '/'
        && !argument.Contains('=')
        && !argument.Contains(':')
        && argument.IndexOf('/', 1) < 0
        && !argument.Contains('\\');

    /// <summary>
    /// A Windows drive designator, percent-encoded or not.
    /// </summary>
    /// <remarks>
    /// Kept verbatim wherever it appears, case included. The case of a drive letter is the single most
    /// expensive normalisation defect recorded in this project, and a redactor that folded the two
    /// spellings together would hide the next one.
    /// </remarks>
    private static bool IsDriveLetter(string segment) =>
        (segment.Length == 2 && char.IsAsciiLetter(segment[0]) && segment[1] == ':')
     || (segment.Length == 4 && char.IsAsciiLetter(segment[0]) && segment[1] == '%'
         && segment[2] == '3' && segment[3] is 'A' or 'a');
}
