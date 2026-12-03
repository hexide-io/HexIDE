using HexIDE.Conversations;
using HexIDE.IDE;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

using HexIDE.Lsp.Messages;

namespace HexIDE.Lsp;

/// <summary>What the configuration came to, and everything wrong with it.</summary>
/// <param name="Entries">The servers, defaults with the user's file layered over them.</param>
/// <param name="Problems">Everything wrong with the file, including any limit that had to be clamped.</param>
/// <param name="CaptureLimits">
/// What the protocol capture may hold for a connection that did not override it. Already clamped.
/// </param>
/// <param name="PerServerCaptureLimits">
/// Overrides by server id, for the servers that wrote one. Already clamped, and absent from this map is
/// the ordinary case rather than a missing value.
/// </param>
public sealed record LanguageServerConfigResult(
    IReadOnlyList<LanguageServerEntry> Entries,
    IReadOnlyList<LanguageServerConfigProblem> Problems,
    CaptureLimits CaptureLimits,
    IReadOnlyDictionary<string, CaptureLimits> PerServerCaptureLimits)
{
    /// <summary>
    /// The user's adjustments of servers under a reserved id that the file doesn't replace and no default holds, by id: the
    /// bundled server, which its provider registers (#6215). Each is layered over the server when it's registered, with
    /// <see cref="LanguageServerConfigLoader.Layer"/>. A per-server capture limit one writes is in
    /// <see cref="PerServerCaptureLimits"/> already.
    /// </summary>
    public IReadOnlyDictionary<string, LanguageServerOverlay> Overlays { get; init; } =
        new Dictionary<string, LanguageServerOverlay>(StringComparer.Ordinal);
}

/// <summary>
/// The user's adjustment of a server under a reserved id, kept from the file for when the server is registered (#6215).
/// </summary>
/// <param name="Id">The reserved id the adjustment names.</param>
/// <param name="Written">The fields the user's entry writes, as written, or null when only the file's arguments name it.</param>
/// <param name="Arguments">What the file's top-level <c>arguments</c> add for the id, or null.</param>
public sealed record LanguageServerOverlay(string Id, JsonElement? Written, ServerArguments? Arguments);

/// <summary>
/// Reads <c>%AppData%/HexIDE/lsp-servers.json</c> and layers it over the entries HexIDE contributes itself.
///
/// <para>
/// <b>Layering rather than replacement is what makes the bundled server safe to express as an entry.</b>
/// Defaults live in code, so an improvement to one reaches an existing user, and a user who renders their
/// own file unusable recovers by deleting it rather than by reinstalling. That is the same shape every
/// other extension point here uses — themes over Classic, keymaps over a factory snapshot, translations
/// over canonical English, settings over their defaults.
/// </para>
///
/// <para>
/// Nothing here throws. A configuration file is the one input guaranteed to be written by hand, so every
/// way it can be wrong is an ordinary occurrence rather than an exceptional one, and the IDE has to start
/// regardless.
/// </para>
/// </summary>
public sealed class LanguageServerConfigLoader
{
    /// <summary>The shape this loader understands. A file declaring a later one is left alone.</summary>
    public const int SupportedVersion = 1;

    private const string PathEscapeHint = """Use forward slashes (C:/tools/new/...) or doubled backslashes (C:\\tools\\new\\...).""";
    private const string PathControlWarning = "Field '{0}' contains an escaped control character; likely intended backslash path: {1}. The value is unchanged.";

    private readonly string _filePath;
    private string? _previewText;
    private readonly ILogger<LanguageServerConfigLoader> _logger;

    public LanguageServerConfigLoader(ILogger<LanguageServerConfigLoader> logger)
        : this(DefaultFilePath(), logger) { }

    /// <param name="filePath">Explicit path, so tests drive real files rather than a mocked filesystem.</param>
    public LanguageServerConfigLoader(string filePath, ILogger<LanguageServerConfigLoader> logger)
    {
        _filePath = filePath;
        _logger = logger;
    }

    /// <summary>Validates an editor preview through the ordinary file loader, without writing or announcing commands.</summary>
    public LanguageServerConfigResult Preview(string text, IReadOnlyList<LanguageServerEntry> defaults,
        IWorkspaceArtifactProviderRegistry? artifactProviders = null)
    {
        var preview = new LanguageServerConfigLoader(_filePath, _logger) { _previewText = text };
        return preview.Load(defaults, artifactProviders: artifactProviders);
    }

    public static string DefaultFilePath()
    {
        return UserDataPath.For("lsp-servers.json");
    }

    /// <summary>
    /// The defaults with the user's file layered over them, and everything that was wrong with it.
    ///
    /// <para>
    /// A complete user entry sharing a default's id replaces that default rather than merging field by
    /// field, so its effective configuration can still be read off the user's own file. Only an entry
    /// omitting required fields adjusts the default. Explicit null clears a field; objects and arrays
    /// replace the whole field. Neither the file nor the defaults are changed.
    /// </para>
    /// </summary>
    /// <param name="reservedIds">
    /// Ids kept for servers registered later, the bundled server's (#6215). A user entry for one that writes only some of
    /// the required fields, with no default to layer over, is kept as an overlay for when the server is registered, rather
    /// than refused as incomplete. A complete one is an entry as any other, and replaces the server.
    /// </param>
    public LanguageServerConfigResult Load(
        IReadOnlyList<LanguageServerEntry> defaults, LanguageServerCommandStore? seen = null,
        IWorkspaceArtifactProviderRegistry? artifactProviders = null, IReadOnlySet<string>? reservedIds = null)
    {
        var problems = new List<LanguageServerConfigProblem>();
        var file = ReadUserFile(problems, out var writtenEntries);
        var user = file?.Servers ?? [];

        // Defaults first, then user entries replace or adjust by id and new ones append. Ordinal because an id is an
        // identifier, not prose — two ids differing only by case are two servers.
        var byId = new Dictionary<string, LanguageServerEntry>(StringComparer.Ordinal);
        var order = new List<string>();
        var overlays = new Dictionary<string, LanguageServerOverlay>(StringComparer.Ordinal);

        foreach (var original in defaults.Concat(user))
        {
            var entry = original;
            if (writtenEntries.TryGetValue(original, out var written) && original.Id is { } writtenId)
            {
                if (byId.TryGetValue(writtenId, out var baseline)
                    && OmitsRequiredFields(written, original.Transport ?? baseline.Transport))
                    entry = LayerWritten(baseline, written);
                else if (!byId.ContainsKey(writtenId) && reservedIds?.Contains(writtenId) == true
                    && OmitsRequiredFields(written, original.Transport))
                {
                    // Nothing to layer over yet: kept for the server registered under the id, and a second entry for it
                    // adjusts the first, as it would a default.
                    overlays[writtenId] = overlays.TryGetValue(writtenId, out var earlier) && earlier.Written is { } before
                        ? earlier with { Written = LayerWritten(before, written) }
                        : new LanguageServerOverlay(writtenId, written, null);
                    continue;
                }
            }
            if (!Validate(entry, problems, artifactProviders, out var id))
                continue;
            if (!byId.ContainsKey(id))
                order.Add(id);
            byId[id] = entry;
            // A complete entry replaces the server, so nothing written before it is left to layer over it.
            overlays.Remove(id);
        }

        // Before the announcement, because added arguments change what runs.
        ApplyArgumentOverrides(byId, file?.Arguments, problems, overlays, reservedIds);
        var entries = order.Select(id => byId[id]).ToList();
        AnnounceUnseenCommands(entries, seen, problems);   // instance: it logs

        var limits = ReadCaptureLimits(file?.Capture, null, CaptureLimits.Default, problems);

        var perServer = new Dictionary<string, CaptureLimits>(StringComparer.Ordinal);

        // An overlay's own limit is read here too, since the capture is built before the server it adjusts is registered.
        var captures = order.Select(id => (Id: id, byId[id].Capture))
            .Concat(overlays.Values.Select(overlay => (overlay.Id, overlay.Written?.Deserialize(
                LanguageServerConfigJsonContext.Default.LanguageServerEntry)?.Capture)));
        foreach (var (id, capture) in captures)
        {
            if (capture is not { IsEmpty: false } override_) continue;

            if (override_.GlobalPayloadBytes is not null)
            {
                // Reported rather than obeyed. One server's entry must not decide what every other server
                // is allowed to cost, and silently ignoring it would leave a user believing they had
                // raised a ceiling they had not.
                problems.Add(new LanguageServerConfigProblem(
                    id,
                    "capture.globalPayloadBytes is a ceiling across every connection, so it is only read "
                  + "from the top level of the file. The value on this entry has been ignored.",
                    false,
                    LanguageServerConfigProblemKind.IgnoredField).WithDetails("GlobalCapture", "capture.globalPayloadBytes"));
            }

            perServer[id] = ReadCaptureLimits(override_, id, limits, problems, includeGlobalCeiling: false);
        }

        return new LanguageServerConfigResult(entries, problems, limits, perServer) { Overlays = overlays };
    }

    /// <summary>
    /// <paramref name="registered"/>, with <paramref name="overlay"/> layered over it as the file layers an entry over a
    /// default (#6215): the fields it writes replace the registered ones, an explicit null clears one, and its arguments are
    /// added in the entry's own form. Unchecked: the caller checks the result as it checks any entry.
    /// </summary>
    /// <param name="problems">Where an argument the entry can't take is reported, as the file's own load reports it.</param>
    public static LanguageServerEntry Layer(LanguageServerEntry registered, LanguageServerOverlay overlay,
        List<LanguageServerConfigProblem> problems)
    {
        ArgumentNullException.ThrowIfNull(registered);
        ArgumentNullException.ThrowIfNull(overlay);
        var entry = overlay.Written is { } written ? LayerWritten(registered, written) : registered;
        if (overlay.Arguments is not { } added || entry.Id is not { } id) return entry;
        var byId = new Dictionary<string, LanguageServerEntry>(StringComparer.Ordinal) { [id] = entry };
        ApplyArgumentOverrides(byId, new Dictionary<string, ServerArguments>(StringComparer.Ordinal) { [id] = added }, problems);
        return byId[id];
    }

    // The fields written replace the baseline's, whole objects and arrays included, and an explicit null clears one. The
    // baseline isn't changed: a default is an instance its caller still holds.
    private static LanguageServerEntry LayerWritten(LanguageServerEntry baseline, JsonElement written) =>
        Over(JsonSerializer.SerializeToNode(baseline, LanguageServerConfigJsonContext.Default.LanguageServerEntry)!.AsObject(),
            written).Deserialize(LanguageServerConfigJsonContext.Default.LanguageServerEntry)!;

    private static JsonElement LayerWritten(JsonElement baseline, JsonElement written)
    {
        using var document = JsonDocument.Parse(Over(JsonNode.Parse(baseline.GetRawText())!.AsObject(), written).ToJsonString());
        return document.RootElement.Clone();
    }

    private static JsonObject Over(JsonObject baseline, JsonElement written)
    {
        foreach (var field in written.EnumerateObject())
            baseline[field.Name] = JsonNode.Parse(field.Value.GetRawText(), documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
        return baseline;
    }

    private static bool OmitsRequiredFields(JsonElement written, string? transport)
    {
        if (!written.TryGetProperty("extensions", out _)
            || !written.TryGetProperty("languageId", out _)
            || !written.TryGetProperty("transport", out _))
            return true;

        var destination = transport?.Trim().ToLowerInvariant() switch
        {
            "stdio" => "command",
            "pipe" => "pipeName",
            "websocket" => "endpoint",
            _ => null,
        };
        return destination is not null && !written.TryGetProperty(destination, out _);
    }

    /// <summary>
    /// Adds the file's top-level <c>arguments</c> to the entries they name (#262), after the user's entries have been
    /// layered over the defaults, so an override follows the id whichever entry holds it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Added, never replacing.</b> The point is the entries whose command a user cannot write, and replacing their
    /// arguments would drop whatever the found command was given.
    /// </para>
    /// <para>
    /// <b>In the entry's own form, or not at all.</b> Two lists join, and two command lines join with a space. A list
    /// added to a command line, or the reverse, is reported and left out. Joining them would mean quoting the list or
    /// splitting the line, and the server would then receive HexIDE's guess at its arguments. An entry with no
    /// arguments takes the override as written, which is the bundled server's case.
    /// </para>
    /// <para>
    /// The entry is copied before it changes, since a default is an instance the caller still holds.
    /// </para>
    /// </remarks>
    private static void ApplyArgumentOverrides(Dictionary<string, LanguageServerEntry> byId,
        Dictionary<string, ServerArguments>? overrides, List<LanguageServerConfigProblem> problems,
        Dictionary<string, LanguageServerOverlay>? overlays = null, IReadOnlySet<string>? reservedIds = null)
    {
        if (overrides is not { Count: > 0 }) return;

        foreach (var (id, added) in overrides.OrderBy(o => o.Key, StringComparer.Ordinal))
        {
            if (!byId.TryGetValue(id, out var entry) && overlays is not null && reservedIds?.Contains(id) == true)
            {
                // For the server registered under a reserved id later (#6215): added to it then, in its own form.
                overlays[id] = (overlays.TryGetValue(id, out var overlay) ? overlay : new LanguageServerOverlay(id, null, null))
                    with { Arguments = added };
                continue;
            }
            if (entry is null)
            {
                problems.Add(new LanguageServerConfigProblem(id,
                    $"\"arguments\" names '{id}', but no server has that id. They have been ignored.", false).WithDetails("ArgumentsUnknown", "arguments", id));
                continue;
            }
            if (entry.Enabled == false) continue; // already reported as switched off, and nothing will run
            if (LaunchedCommandOf(entry) is null)
            {
                problems.Add(new LanguageServerConfigProblem(id,
                    $"\"arguments\" names '{id}', which {HexIDE.IDE.Distribution.DisplayName} connects to but starts no process for. They have been ignored.",
                    false, LanguageServerConfigProblemKind.IgnoredField).WithDetails("ArgumentsNoProcess", "arguments", id));
                continue;
            }
            if (added is null || added.ToString().Length == 0) continue;

            var own = entry.Arguments;
            ServerArguments? combined =
                own is null || (own.List is null && string.IsNullOrWhiteSpace(own.Text)) || own.List is { Length: 0 } ? added
                : own.List is { } ownList && added.List is { } addedList ? new ServerArguments(null, [.. ownList, .. addedList])
                : own.List is null && added.List is null ? new ServerArguments($"{own.Text!.Trim()} {added.Text!.Trim()}", null)
                : null;
            if (combined is null)
            {
                problems.Add(new LanguageServerConfigProblem(id,
                    $"\"arguments\" for '{id}' must be written in the same form as the entry's own: "
                  + $"{(own!.List is null ? "a command-line string" : "an array of strings")}. They have been ignored.",
                    false).WithDetails(own!.List is null ? "ArgumentsString" : "ArgumentsArray", "arguments", id));
                continue;
            }

            var copy = JsonSerializer.Deserialize(
                JsonSerializer.Serialize(entry, LanguageServerConfigJsonContext.Default.LanguageServerEntry),
                LanguageServerConfigJsonContext.Default.LanguageServerEntry)!;
            copy.Arguments = combined;
            byId[id] = copy;
        }
    }

    /// <summary>
    /// One tier of capture limits, layered over a baseline and forced into a range the capture can honour.
    /// </summary>
    /// <remarks>
    /// <b>Clamped and reported, never rejected.</b> These arrive from a file somebody edits by hand, so a
    /// zero, a negative, or a number with three extra digits are all ordinary typing accidents — and
    /// refusing the whole configuration over one of them would cost a working capture. Silently accepting
    /// a two-gigabyte payload budget would cost the machine. So the value is bounded and the correction
    /// goes into the problems list, which is already rendered: a clamp nobody is told about is the failure
    /// this reporting exists to prevent.
    /// </remarks>
    private static CaptureLimits ReadCaptureLimits(
        CaptureLimitsEntry? written,
        string? entryId,
        CaptureLimits baseline,
        List<LanguageServerConfigProblem> problems,
        bool includeGlobalCeiling = true)
    {
        var requested = written?.Over(baseline, includeGlobalCeiling) ?? baseline;
        var clamped = requested.Clamped(out var adjustments);

        // Match Clamped's order to retain its English log messages.
        var adjustmentIndex = 0;
        void Report(string field, long before, long after)
        {
            if (before == after) return;
            problems.Add(new LanguageServerConfigProblem(entryId,
                $"{(entryId is null ? "capture" : "capture (this server)")}: "
              + $"{adjustments[adjustmentIndex++]}", false)
                .WithDetails(before < after ? "CaptureBelow" : "CaptureAbove",
                    entryId is null ? $"capture.{field}" : $"'{entryId}': capture.{field}", before, after));
        }
        Report("envelopeEntries", requested.EnvelopeEntries, clamped.EnvelopeEntries);
        Report("frameBytes", requested.FrameBytes, clamped.FrameBytes);
        Report("globalPayloadBytes", requested.GlobalPayloadBytes, clamped.GlobalPayloadBytes);
        Report("payloadBytesPerConnection", requested.PayloadBytesPerConnection, clamped.PayloadBytesPerConnection);
        Report("prologueEntries", requested.PrologueEntries, clamped.PrologueEntries);

        return clamped;
    }

    /// <summary>
    /// Reports any entry naming a command the IDE has not launched before, and records it as seen.
    ///
    /// <para>
    /// The entry is <b>not</b> rejected. The overwhelmingly common case is a user who just wrote it, and
    /// refusing to run what someone typed into their own file would be theatre. What this prevents is the
    /// launch being <em>silent</em>: <c>lsp-servers.json</c> is an ordinary file any process running as the
    /// user may write, and an entry naming an executable is launched on every start thereafter.
    /// </para>
    ///
    /// <para>
    /// <b>Recorded as seen at the same moment it is announced</b>, so a command is reported once rather than
    /// on every start. That is only sound because announcing costs a notice: were this a gate, recording
    /// before the user had actually answered would defeat it.
    /// </para>
    ///
    /// <para>
    /// A disabled entry is skipped — nothing will be launched, so there is nothing to announce, and warning
    /// about a command that will not run trains people to ignore the warning.
    /// </para>
    /// </summary>
    private void AnnounceUnseenCommands(
        IReadOnlyList<LanguageServerEntry> entries,
        LanguageServerCommandStore? seen,
        List<LanguageServerConfigProblem> problems)
    {
        if (seen is null) return;

        foreach (var entry in entries)
        {
            if (entry.Enabled == false || entry.Id is not { } id) continue;
            if (SeenIdentityOf(entry) is not { } command) continue;

            if (!seen.IsNewOrChanged(id, command)) continue;

            // An entry that starts nothing and only dials an address gets a sentence of its own (#5465). Its kind
            // is the same, so whatever reads these as "something new will be reached" needs no second case.
            var connectsOnly = LaunchedCommandOf(entry) is null;
            problems.Add(new LanguageServerConfigProblem(
                id,
                connectsOnly
                    ? $"'{id}' will connect to an address {HexIDE.IDE.Distribution.DisplayName} has not connected to before: {DialledEndpointOf(entry)}"
                    : $"'{id}' will run a command {HexIDE.IDE.Distribution.DisplayName} has not run before: {command}",
                false,
                LanguageServerConfigProblemKind.UnseenCommand).WithDetails(
                    connectsOnly ? "UnseenEndpoint" : "UnseenCommand", id, connectsOnly ? DialledEndpointOf(entry)! : command));

            // Warning, not debug, and deliberately not only carried in the problem list. Until something
            // renders these (#259), the log is the ONLY place this reaches a person — and a notice nobody
            // can see is the failure this requirement exists to prevent.
            if (connectsOnly)
                _logger.LogWarning(
                    "Language server '{Id}' will connect to an address HexIDE has not connected to before: {Endpoint}",
                    id, DialledEndpointOf(entry));
            else
                _logger.LogWarning(
                    "Language server '{Id}' will run a command HexIDE has not run before: {Command}", id, command);

            seen.Record(id, command);
        }
    }

    /// <summary>
    /// What the seen store keys an entry on, for the startup notice, the window's Save and a trial launch: the command
    /// it starts, and the address it dials (#5465).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the address counts.</b> An entry that only connects starts nothing, so <see cref="LaunchedCommandOf"/>
    /// has nothing to say about it. But it still sends a server the project's folder in <c>initialize</c>, and then
    /// each open document's text, and a <c>connect</c> address may be another machine. A file appearing with an
    /// address in it is no more consent than one appearing with a path in it, so a new or changed address is
    /// announced, as a new command is.
    /// </para>
    /// <para>
    /// For an entry that only launches, this is exactly <see cref="LaunchedCommandOf"/>, so a stdio or pipe command
    /// already recorded stays seen. A tcp entry with a command and a <c>connect</c> endpoint gains its address, so it
    /// is announced once more after this change.
    /// </para>
    /// </remarks>
    public static string? SeenIdentityOf(LanguageServerEntry entry)
    {
        var command = LaunchedCommandOf(entry);
        if (DialledEndpointOf(entry) is not { } endpoint) return command;
        return command is null ? $"connect {endpoint}" : $"{command}; connect {endpoint}";
    }

    /// <summary>
    /// The address a tcp or WebSocket entry dials, or null for one that listens, or names no endpoint, or uses
    /// another transport. Pipes are left out on purpose: a pipe is dialled on this machine only.
    /// </summary>
    public static string? DialledEndpointOf(LanguageServerEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.Endpoint)) return null;
        var role = entry.Transport?.Trim().ToLowerInvariant() switch
        {
            "tcp" => entry.TcpRole,
            "websocket" => entry.WebSocketRole,
            _ => "listen",
        };
        return string.Equals(role?.Trim(), "listen", StringComparison.OrdinalIgnoreCase) ? null : entry.Endpoint.Trim();
    }

    /// <summary>
    /// What this entry will actually launch, or null when it launches nothing.
    ///
    /// <para>
    /// The question is whether HEXIDE STARTS A PROCESS, not which transport is named. A WebSocket
    /// endpoint, or a pipe HexIDE merely connects to, is someone else's decision to have run something,
    /// and announcing it would report a fact about a program the IDE did not start. A pipe entry that
    /// carries a <c>command</c> is not that: HexIDE launches it, exactly as it launches a stdio server,
    /// so it belongs behind the same notice.
    /// </para>
    ///
    /// <para>
    /// This used to test <c>transport == "stdio"</c>, which was right while stdio was the only arm that
    /// could launch anything. Keying on the transport rather than on the consequence is precisely how
    /// adding a second launching arm would have slipped past the gate.
    /// </para>
    ///
    /// <para>
    /// Arguments are part of the identity. <c>node</c> is harmless; <c>node /tmp/x.js</c> is whatever
    /// <c>x.js</c> says, so changing the arguments changes what runs just as surely as changing the
    /// executable.
    /// </para>
    /// </summary>
    public static string? LaunchedCommandOf(LanguageServerEntry entry)
    {
        var transport = entry.Transport?.Trim();
        var launches =
            string.Equals(transport, "stdio", StringComparison.OrdinalIgnoreCase)
            || string.Equals(transport, "pipe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(transport, "tcp", StringComparison.OrdinalIgnoreCase);

        if (!launches) return null;

        // A pipe entry WITHOUT a command connects to something already running — nothing is started, so
        // there is nothing to announce.
        if (string.IsNullOrWhiteSpace(entry.Command)) return null;

        var command = string.IsNullOrWhiteSpace(entry.Arguments?.ToString())
            ? entry.Command.Trim()
            : $"{entry.Command.Trim()} {entry.Arguments!.ToString()}";

        // So is the environment: NODE_OPTIONS, LD_PRELOAD or PATH change what the same command line runs. Sorted,
        // so reordering the map is not a new command; absent or empty, so an entry with none keeps the identity it
        // had before environments existed.
        if (entry.Environment is not { Count: > 0 } environment) return command;
        var variables = environment.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => $"{v.Key}={v.Value}");
        return $"{command} [environment: {string.Join("; ", variables)}]";
    }

    /// <summary>
    /// The user's file, or null when there is nothing usable to read.
    /// </summary>
    /// <remarks>
    /// The whole file rather than only its servers, because the capture limits live at its top level and a
    /// method that returned entries alone would have to read it twice or hand them out separately — either
    /// of which lets the two halves disagree about which file they came from.
    /// </remarks>
    private LanguageServerConfigFile? ReadUserFile(List<LanguageServerConfigProblem> problems,
        out Dictionary<LanguageServerEntry, JsonElement> writtenEntries)
    {
        writtenEntries = [];
        string? text = null;
        try
        {
            if (_previewText is null && !File.Exists(_filePath))
            {
                _logger.LogDebug("No language server configuration at {Path}; using defaults", _filePath);
                return null;
            }

            // Comments and trailing commas are allowed in this one file. It is hand-edited, it is the file
            // a user can lock themselves out of, and it therefore ships explaining itself — which JSON
            // cannot do without them.
            var options = new JsonSerializerOptions(LanguageServerConfigJsonContext.Default.Options)
            {
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            };

            text = _previewText ?? File.ReadAllText(_filePath);
            var file = JsonSerializer.Deserialize<LanguageServerConfigFile>(text, options);
            if (file is null)
            {
                problems.Add(new LanguageServerConfigProblem(null, "The configuration file is empty.", true)
                    .WithDetails("EmptyFile"));
                return null;
            }

            if (file.Version > SupportedVersion)
            {
                // Ignored rather than guessed at. A file from a newer HexIDE may mean something different by
                // the same field, and half-reading it is worse than not reading it — the same call the
                // add-in consent store makes about a future schema.
                problems.Add(new LanguageServerConfigProblem(
                    null,
                    $"The configuration declares version {file.Version}, but this {HexIDE.IDE.Distribution.DisplayName} understands "
                  + $"{SupportedVersion}. It has been ignored; the built-in servers are in use.",
                    true).WithDetails("FutureVersion", file.Version, SupportedVersion));
                return null;
            }

            // Keep field presence: deserialization alone cannot distinguish absent from explicit null.
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
            if (file.Servers is { } servers && document.RootElement.TryGetProperty("servers", out var writtenServers))
                for (var i = 0; i < servers.Length; i++)
                    writtenEntries[servers[i]] = writtenServers[i].Clone();

            foreach (var entry in file.Servers ?? [])
            {
                CheckPath(entry, "command", entry.Command, problems);
                CheckPath(entry, "arguments", entry.Arguments?.Text, problems);
                if (entry.Arguments?.List is { } arguments)
                    for (var i = 0; i < arguments.Length; i++)
                        CheckPath(entry, $"arguments[{i}]", arguments[i], problems);
                if (entry.Environment is { } environment)
                    foreach (var variable in environment)
                        CheckPath(entry, $"environment.{variable.Key}", variable.Value, problems);
                CheckPath(entry, "workingDirectory", entry.WorkingDirectory, problems);
                CheckPath(entry, "workspaceArtifact.path", entry.WorkspaceArtifact?.Path, problems);
            }

            return file;
        }
        catch (JsonException ex) when (text is not null && ex.LineNumber is { } line && ex.BytePositionInLine is { } position)
        {
            // The parser counts UTF-8 bytes from zero; the editor counts characters from one.
            var bytes = Encoding.UTF8.GetBytes(text);
            var start = 0;
            // Clamped, because a throw here would escape the loader: this is already the catch.
            for (long current = 0; current < line && start < bytes.Length; current++)
            {
                var next = Array.IndexOf(bytes, (byte)'\n', start);
                if (next < 0) break;
                start = next + 1;
            }
            var length = (int)Math.Clamp(position, 0, bytes.Length - start);
            var column = Encoding.UTF8.GetCharCount(bytes.AsSpan(start, length)) + 1;
            var badEscape = ex.Message.Contains("invalid escapable character", StringComparison.Ordinal)
                || ex.Message.Contains("hex digit following", StringComparison.Ordinal);
            var message = $"The configuration file '{_filePath}' contains invalid JSON at line {line + 1}, column {column}. Path: {ex.Path}";
            if (badEscape) message += " " + PathEscapeHint;
            // DISetup logs every problem the loader returns.
            problems.Add(new LanguageServerConfigProblem(null, message, true)
                .WithDetails(badEscape ? "JsonSyntaxEscape" : "JsonSyntax", _filePath, line + 1, column, ex.Path ?? ""));
            return null;
        }
        catch (Exception ex)
        {
            // Every entry is lost, which is why the message has to reach a person and not only the log.
            _logger.LogWarning(ex, "Could not read language server configuration at {Path}", _filePath);
            problems.Add(new LanguageServerConfigProblem(
                null, $"The configuration file could not be read: {ex.Message}", true).WithDetails("ReadFailed", _filePath, ex.Message));
            return null;
        }
    }

    private void CheckPath(LanguageServerEntry entry, string field, string? value,
        List<LanguageServerConfigProblem> problems)
    {
        if (value is null || value.IndexOfAny(['\t', '\n', '\r', '\b', '\f']) < 0) return;

        var intended = value.Replace("\t", @"\t").Replace("\n", @"\n").Replace("\r", @"\r")
            .Replace("\b", @"\b").Replace("\f", @"\f");
        problems.Add(new LanguageServerConfigProblem(entry.Id,
            string.Format(PathControlWarning, field, intended), false).WithDetails("PathControlWarning", field, intended));
    }

    /// <summary>
    /// Whether an entry can be used, recording why not when it cannot.
    ///
    /// <para>
    /// Only what is needed to <em>reach</em> the server is required. A disabled entry needs nothing but an
    /// id — demanding a valid command from an entry that will never be launched would make switching a
    /// server off harder than deleting it, which is backwards.
    /// </para>
    /// </summary>
    /// <summary>
    /// Reports fields that belong to a different transport than the one this entry chose.
    /// </summary>
    /// <remarks>
    /// One method rather than a line per <c>case</c>: which fields are meaningless for which transport is
    /// a single fact, and splitting it across the switch is how one arm gains a field the others forget.
    /// Never fatal — the entry is usable, and the user has simply written something that will not be read.
    /// </remarks>
    private static void ReportIgnoredFields(
        LanguageServerEntry entry, List<LanguageServerConfigProblem> problems)
    {
        var transport = entry.Transport?.Trim().ToLowerInvariant();

        var ignored = new List<string>();
        void Note(string name, object? value)
        {
            if (value is string s ? !string.IsNullOrWhiteSpace(s) : value is not null) ignored.Add(name);
        }

        // Not "pipe" any more: a pipe entry may now carry a command, and HexIDE launches it. Only
        // websocket has nothing to start.
        if (transport is "websocket")
        {
            Note("command", entry.Command);
            Note("arguments", entry.Arguments?.ToString());
            Note("workingDirectory", entry.WorkingDirectory);
            Note("environment", entry.Environment);
        }

        if (transport is "stdio" or "websocket" or "tcp")
        {
            Note("pipeName", entry.PipeName);
            Note("pipeRole", entry.PipeRole);
        }

        if (transport is "stdio" or "pipe")
        {
            Note("endpoint", entry.Endpoint);
        }

        if (transport != "websocket") Note("websocketRole", entry.WebSocketRole);
        if (transport != "tcp") Note("tcpRole", entry.TcpRole);

        if (ignored.Count == 0) return;

        problems.Add(new LanguageServerConfigProblem(
            entry.Id,
            $"{(ignored.Count == 1 ? "Field" : "Fields")} {string.Join(", ", ignored)} "
          + $"{(ignored.Count == 1 ? "does" : "do")} not apply to transport '{transport}' and will be ignored.",
            false,
            LanguageServerConfigProblemKind.IgnoredField).WithDetails("IgnoredFields", entry.Transport!, string.Join(", ", ignored)));
    }

    /// <summary>
    /// The checks an entry of the file gets, for one an add-in contributes (#2760), and the notice of a command HexIDE has
    /// not run before, so a contributed launch is shown before it runs as a hand-written one is.
    /// </summary>
    /// <returns>Whether the entry can be used. What was wrong with it is added to <paramref name="problems"/> either way.</returns>
    public bool ValidateContributed(
        LanguageServerEntry entry, List<LanguageServerConfigProblem> problems, LanguageServerCommandStore? seen = null,
        IWorkspaceArtifactProviderRegistry? artifactProviders = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(problems);
        if (!Validate(entry, problems, artifactProviders, out _)) return false;

        AnnounceUnseenCommands([entry], seen, problems);
        return true;
    }

    private static bool Validate(
        LanguageServerEntry entry, List<LanguageServerConfigProblem> problems,
        IWorkspaceArtifactProviderRegistry? artifactProviders, out string id)
    {
        id = entry.Id ?? "";

        if (string.IsNullOrWhiteSpace(entry.Id))
        {
            problems.Add(new LanguageServerConfigProblem(
                null, "An entry has no id, so nothing can refer to it. It has been ignored.", true).WithDetails("MissingId", "id"));
            return false;
        }

        // Reported before the enabled check: a typo is worth surfacing whether or not the entry is on,
        // because "I disabled it and it still does not work when I re-enable it" is the same confusion
        // deferred.
        if (entry.Unrecognized is { Count: > 0 })
            problems.Add(new LanguageServerConfigProblem(
                entry.Id,
                $"Unrecognised {(entry.Unrecognized.Count == 1 ? "field" : "fields")}: "
              + $"{string.Join(", ", entry.Unrecognized.Keys.Order(StringComparer.Ordinal))}. "
              + "Ignored — check the spelling.",
                false,
                LanguageServerConfigProblemKind.UnrecognisedField)
                .WithDetails(entry.Unrecognized.Count == 1 ? "UnknownField" : "UnknownFields", string.Join(", ", entry.Unrecognized.Keys.Order(StringComparer.Ordinal))));

        // Reported, and then survivable. A trace level nobody can read is a mistake worth naming, and it
        // is emphatically not a reason to refuse the server: the entry still says how to reach a working
        // language service, and turning a misspelled diagnostic setting into no language features at all
        // would be a wildly disproportionate answer to a typo.
        if (entry.Trace is { } trace && !string.IsNullOrWhiteSpace(trace)
            && LspTraceValue.Normalise(trace) is null)
        {
            problems.Add(new LanguageServerConfigProblem(
                entry.Id,
                $"'{entry.Id}' asks for trace level '{trace.Trim()}', which is not one of "
              + $"'{LspTraceValue.Off}', '{LspTraceValue.Messages}' or '{LspTraceValue.Verbose}'. "
              + "Tracing is off for this server.",
                false,
                LanguageServerConfigProblemKind.Configuration)
                .WithDetails("Trace", entry.Id!, trace,
                    LspTraceValue.Off, LspTraceValue.Messages, LspTraceValue.Verbose));
        }

        // Reported and survivable, as trace is. An approval setting nobody can read asks before every call, which is the
        // safe reading of a typo in it (#4257).
        if (entry.ChatTools is { } chatTools && ServerChatToolsSetting.Parse(chatTools) is null)
        {
            problems.Add(new LanguageServerConfigProblem(
                entry.Id,
                $"'{entry.Id}' sets chatTools to '{chatTools.Trim()}', which is not one of "
              + $"'{ServerChatToolsSetting.Hints}', '{ServerChatToolsSetting.Ask}' or '{ServerChatToolsSetting.Off}'. "
              + "AI Chat asks before every call to this server's tools.",
                false,
                LanguageServerConfigProblemKind.Configuration)
                .WithDetails("ChatTools", entry.Id!, chatTools.Trim(),
                    ServerChatToolsSetting.Hints, ServerChatToolsSetting.Ask, ServerChatToolsSetting.Off));
        }

        if (string.Equals(entry.Transport?.Trim(), "pipe", StringComparison.OrdinalIgnoreCase)
            && entry.PipeRole is { } pipeRole && !string.IsNullOrWhiteSpace(pipeRole)
            && !string.Equals(pipeRole.Trim(), "connect", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(pipeRole.Trim(), "listen", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add(new LanguageServerConfigProblem(
                entry.Id,
                $"'{entry.Id}' asks for pipeRole '{pipeRole.Trim()}', which is not one of "
              + "'connect' or 'listen'. Falling back to 'connect' for this server.",
                false,
                LanguageServerConfigProblemKind.Configuration)
                .WithDetails("PipeRole", entry.Id!, "pipeRole", pipeRole, "connect", "listen"));
        }

        // Same judgement as trace above, and for the same reason: reported, then survivable. A server that
        // generates no descriptor may still be useful; one that refuses to start is not. Checked before the
        // enabled gate so a typo surfaces whether or not the entry is currently on.
        WorkspaceArtifactSpecReader.TryRead(
            entry.Id!, entry.WorkspaceArtifact, artifactProviders, out _, out var artifactProblems);
        problems.AddRange(artifactProblems);

        ProjectImportSpecReader.TryRead(entry.Id!, entry.ProjectImport, out _, out var importProblems);
        problems.AddRange(importProblems);

        if (entry.Enabled == false)
        {
            problems.Add(new LanguageServerConfigProblem(
                entry.Id,
                $"'{entry.Id}' is switched off (\"enabled\": false) and was not registered.",
                false,
                LanguageServerConfigProblemKind.Disabled).WithDetails("Disabled", entry.Id!, "\"enabled\": false"));
            return true;
        }

        var missing = new List<string>();

        if (entry.Extensions is null or { Length: 0 })
            missing.Add("extensions");
        if (string.IsNullOrWhiteSpace(entry.LanguageId))
            missing.Add("languageId");

        // Fields that are real, correctly spelled, and meaningless for the chosen transport. The
        // extension-data catch above cannot see them: they are DECLARED properties, so they bind cleanly
        // and are then simply never read.
        ReportIgnoredFields(entry, problems);

        switch (entry.Transport?.Trim().ToLowerInvariant())
        {
            case "stdio":
                if (string.IsNullOrWhiteSpace(entry.Command)) missing.Add("command");
                break;
            case "tcp":
                if (string.IsNullOrWhiteSpace(entry.Endpoint)) missing.Add("endpoint");
                else if (!TcpLspTransport.TryAddress(entry.Endpoint.Trim(), out var address)
                    || (string.Equals(entry.TcpRole?.Trim(), "listen", StringComparison.OrdinalIgnoreCase)
                        // On this machine only, as a WebSocket listener is (#5465): whatever dials in first is taken
                        // as the server, so a bind on the network lets any host there take that role.
                        && !TcpLspTransport.IsLoopbackHost(address!.Host))
                    || (!string.Equals(entry.TcpRole?.Trim(), "listen", StringComparison.OrdinalIgnoreCase)
                        && address!.Port == 0))
                {
                    problems.Add(new LanguageServerConfigProblem(entry.Id,
                        "TCP requires tcp://host:port; listen requires localhost, 127.0.0.1 or [::1], and connect requires a nonzero port. A server on another machine is reached with connect.", true)
                        .WithDetails("Tcp", "endpoint=tcp://host:port; listen=localhost/127.0.0.1/[::1]; connect port=1..65535"));
                    return false;
                }
                if (!string.IsNullOrWhiteSpace(entry.TcpRole)
                    && !string.Equals(entry.TcpRole.Trim(), "listen", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(entry.TcpRole.Trim(), "connect", StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add(new LanguageServerConfigProblem(entry.Id,
                        "tcpRole must be connect or listen. The entry has been ignored.", true)
                        .WithDetails("Tcp", "tcpRole=connect|listen"));
                    return false;
                }
                break;
            case "websocket":
                if (string.IsNullOrWhiteSpace(entry.Endpoint)) missing.Add("endpoint");
                break;
            case "pipe":
                if (string.IsNullOrWhiteSpace(entry.PipeName)) missing.Add("pipeName");
                // Refused HERE, where every other problem with this file is already reported, rather than
                // at connect time. Unchecked, an over-long name passed validation, produced a registration,
                // and then threw ArgumentOutOfRangeException about a socket path the reader never wrote
                // (#694). The length that is legal depends on the host, so this is the one validation in
                // the file whose answer differs per machine — which the message says, because the entry
                // may be perfectly correct on the machine it was written on.
                else if (PipeNameLimit.IsTooLong(entry.PipeName!.Trim()))
                {
                    problems.Add(new LanguageServerConfigProblem(
                        entry.Id,
                        PipeNameLimit.Refusal(entry.PipeName!.Trim()) + " The entry has been ignored.",
                        true).WithDetails(OperatingSystem.IsWindows() ? "PipeTooLong" : "PipeTooLongUnix",
                            PipeNameLimit.RefusalArguments(entry.PipeName!.Trim())));
                    return false;
                }
                break;
            case null or "":
                missing.Add("transport");
                break;
            default:
                problems.Add(new LanguageServerConfigProblem(
                    entry.Id,
                    $"Unknown transport '{entry.Transport}'. Expected stdio, pipe, websocket or tcp. "
                  + "The entry has been ignored.",
                    true).WithDetails("UnknownTransport", entry.Transport!, "stdio", "pipe", "websocket", "tcp"));
                return false;
        }

        if (missing.Count == 0)
            return true;

        problems.Add(new LanguageServerConfigProblem(
            entry.Id,
            $"Missing required {(missing.Count == 1 ? "field" : "fields")}: {string.Join(", ", missing)}. "
          + "The entry has been ignored.",
            true).WithDetails("MissingFields", string.Join(", ", missing)));
        return false;
    }
}
