// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors
// Builds and wires the MIT VB6 language server on the EmmyLua LSP framework.

using System.Text.Json;
using EmmyLua.LanguageServer.Framework.Protocol.JsonRpc;
using EmmyLua.LanguageServer.Framework.Server;
using EmmyLua.LanguageServer.Framework.Server.Scheduler;
using Serilog;

namespace HexIDE.VbLspServer;

/// <summary>
/// The single construction seam for the language server, shared by the stdio entry point
/// (<c>Program</c>) and in-process protocol tests. Both hand it a <see cref="Stream"/> pair — the
/// console's for the real process, a pipe pair for tests.
/// </summary>
public static class LspServerHost
{
    /// <summary>
    /// Create a fully-wired but not-yet-running server over the given streams. Call
    /// <c>await server.Run()</c> to start the read loop; <c>server.Exit()</c> stops it.
    /// </summary>
    public static LanguageServer Create(Stream input, Stream output)
        => Create(input, output, new DocumentStore());

    internal static RenameLanguageServer Create(Stream input, Stream output, DocumentStore store)
    {
        var ls = new RenameLanguageServer(input, output, store);

        // Keep didChange-before-next-request ordering (especially format-on-save), except completion,
        // which can answer from the last published declaration snapshot during a parse (#2434).
        var scheduler = new TimingScheduler();
        ls.SetScheduler(scheduler);

        // The server's own trace channel. Off until a client asks for it, at which point it carries what
        // only this process knows about an analysis — never a restatement of the frames the client sent.
        var trace = new TraceReporter(ls);

        // ── Lifecycle ───────────────────────────────────────────────────────────────────────────
        // Capabilities are declared by VbServerCapabilities, which the framework calls during initialize.
        // It handles no messages; it exists only to declare, which keeps the whole payload in one readable
        // block and leaves the dispatch path below untouched.
        ls.AddHandler(new VbServerCapabilities());

        const string serverName = "HexIDE VB6 Language Server";
        const string serverVersion = "1.0.0";
        ls.OnInitialize((initializeParams, serverInfo) =>
        {
            serverInfo.Name = serverName;
            serverInfo.Version = serverVersion;
            // Trace level is per connection and arrives here first. Absent means off, which it already is.
            trace.ApplyInitialize(initializeParams.Trace);
            Log.Information("initialize received");
            return Task.CompletedTask;
        });
        ls.OnInitialized(async _ =>
        {
            Log.Information("client initialized");
            await ls.SendNotification(new NotificationMessage("window/logMessage", LspJson.Doc(w =>
            {
                w.WriteStartObject();
                w.WriteNumber("type", 3);
                w.WriteString("message", $"{serverName} {serverVersion} started.");
                w.WriteEndObject();
            })));
        });
        ls.OnShutdown(() => { Log.Information("shutdown received"); return Task.CompletedTask; });

        // $/setTrace changes the level on a running server. The framework carries the parameter types but
        // dispatches nothing for this method, so the registration is ours.
        ls.AddNotificationHandler("$/setTrace", (NotificationMessage m, CancellationToken _) =>
            trace.ApplySetTraceAsync(m.Params?.RootElement));

        // ── Document sync ───────────────────────────────────────────────────────────────────────
        // Publish diagnostics on EVERY didOpen/didChange (no debounce — the IDE's procedure-dropdown
        // refresh piggybacks on the publish arrival). didClose evicts caches and publishes an EMPTY
        // diagnostics array (three cache-eviction consumers depend on it).
        ls.AddNotificationHandler("textDocument/didOpen", async (NotificationMessage m, CancellationToken _) =>
        {
            var p = m.Params!.RootElement;
            if (TryReadDoc(p, out var uri, out var text) && text is not null)
                await PublishAsync(ls, scheduler, store, trace, uri, text);
        });

        ls.AddNotificationHandler("textDocument/didChange", async (NotificationMessage m, CancellationToken _) =>
        {
            var p = m.Params!.RootElement;
            var uri = ReadUri(p);
            if (uri is null) return;

            switch (ReadContentChange(p, out var text))
            {
                case ContentChange.Full when text is not null:
                    await PublishAsync(ls, scheduler, store, trace, uri, text);
                    break;

                case ContentChange.Ranged:
                    // We advertise Full sync, so a ranged change means the client ignored us or something
                    // is confused about who it is talking to. Applying it would take the replacement text
                    // for a few characters as the WHOLE document — after which formatting answers with
                    // edits computed from the fragment, and a client applies them to the user's real file.
                    // (It was once a single edit spanning the file, which replaced the source with the
                    // fragment outright.) That is a destructive write, not a degraded feature.
                    //
                    // So refuse, and evict. Eviction is what closes the path structurally: with no source
                    // entry, formatting physically cannot emit an edit. Logging and ignoring would leave the
                    // stale buffer in place and the hazard live.
                    Log.Error("Ranged contentChange for {Uri}; Full sync was advertised. Document evicted "
                            + "rather than mis-applied.", uri);
                    store.RemoveDocument(uri);
                    await ls.SendNotification(new NotificationMessage("textDocument/publishDiagnostics",
                        LspRequestHandlers.BuildPublishParams(uri, [])));
                    // On the wire this refusal is indistinguishable from a file with nothing wrong: an
                    // empty diagnostics array either way. Say what actually happened.
                    await trace.ReportDocumentRefusedAsync(uri,
                        "ranged contentChange refused (this server advertises Full sync); document evicted "
                      + "rather than mis-applied");
                    break;
            }
        });

        ls.AddNotificationHandler("textDocument/didClose", async (NotificationMessage m, CancellationToken _) =>
        {
            var uri = ReadUri(m.Params!.RootElement);
            if (uri is null) return;
            store.RemoveDocument(uri);
            await ls.SendNotification(new NotificationMessage("textDocument/publishDiagnostics",
                LspRequestHandlers.BuildPublishParams(uri, [])));
        });

        // ── Request handlers (all 17-method contract; result:null over errors for "nothing found") ─
        Request(ls, "textDocument/inlayHint",         (s, p) => LspRequestHandlers.InlayHint(s, p));
        Request(ls, "textDocument/hover",             (s, p) => LspRequestHandlers.Hover(s, p));
        Request(ls, "textDocument/documentSymbol",    (s, p) => LspRequestHandlers.DocumentSymbol(s, p));
        Request(ls, "textDocument/foldingRange",      (s, p) => LspRequestHandlers.FoldingRange(s, p));
        Request(ls, "textDocument/completion",        (s, p) => LspRequestHandlers.Completion(s, p));
        Request(ls, "textDocument/signatureHelp",     (s, p) => LspRequestHandlers.SignatureHelp(s, p));
        Request(ls, "textDocument/definition",        (s, p) => LspRequestHandlers.Definition(s, p));
        Request(ls, "textDocument/documentHighlight", (s, p) => LspRequestHandlers.DocumentHighlight(s, p));
        Request(ls, "textDocument/formatting",        (s, p) => LspRequestHandlers.Formatting(s, p));
        Request(ls, "vb/builtinSymbols",              (_, _) => LspRequestHandlers.BuiltinSymbols());

        return ls;

        void Request(LanguageServer server, string method, Func<DocumentStore, JsonElement, JsonDocument> handler)
        {
            server.AddRequestHandler(method, (RequestMessage m, CancellationToken _) =>
            {
                var result = m.Params is { } pd ? handler(store, pd.RootElement) : LspJson.Null();
                return Task.FromResult<JsonDocument?>(result);
            });
        }
    }

    /// <remarks>
    /// The publish goes first and the trace line behind it, so the functional message keeps exactly the
    /// ordering it had before tracing existed. <c>trace.IsEnabled</c> is read before the analysis, not
    /// after: with tracing off no analysis report is allocated or sent. Debug timings are independent.
    /// </remarks>
    private static async Task PublishAsync(LanguageServer ls, IScheduler scheduler, DocumentStore store,
        TraceReporter trace, string uri, string text)
    {
        using var uriContext = Serilog.Context.LogContext.PushProperty("Uri", uri);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var update = await store.UpdateDocumentAsync(uri, text, trace.IsEnabled);
        Log.Debug("Diagnostics {Uri} elapsed {ElapsedMs} ms", uri,
            System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        await PublishAsync(ls, scheduler, store, trace, uri, update);
    }

    private static async Task PublishAsync(LanguageServer ls, IScheduler scheduler, DocumentStore store,
        TraceReporter trace, string uri, DocumentUpdate update)
    {
        await ls.SendNotification(new NotificationMessage("textDocument/publishDiagnostics",
            LspRequestHandlers.BuildPublishParams(uri, update.Diagnostics)));
        if (update.Analysis is { } analysis)
            await trace.ReportAnalysisAsync(uri, analysis);
        if (update.Unfinished is not { } unfinished)
            return;

        // The parse ends on a thread of its own, and the store is written only from the scheduler's. So queue the rest
        // of the work behind whatever has arrived by then; the store drops it if the document has changed (#8304).
        _ = unfinished.Finished.ContinueWith(_ => scheduler.Schedule(async _ =>
        {
            if (await store.FinishDocumentAsync(uri, unfinished, trace.IsEnabled) is { } late)
                await PublishAsync(ls, scheduler, store, trace, uri, late);
        }, new NotificationMessage(FinishAnalysis, null)), CancellationToken.None, TaskContinuationOptions.None,
            TaskScheduler.Default);
    }

    /// <summary>What the log calls the server's own work of finishing an analysis. It never goes on the wire.</summary>
    private const string FinishAnalysis = "finish analysis";

    private static string? ReadUri(JsonElement p) =>
        p.TryGetProperty("textDocument", out var td) && td.TryGetProperty("uri", out var u)
            ? u.GetString()
            : null;

    private static bool TryReadDoc(JsonElement p, out string uri, out string? text)
    {
        uri = ""; text = null;
        if (!p.TryGetProperty("textDocument", out var td)) return false;
        if (td.TryGetProperty("uri", out var u) && u.GetString() is { } s) uri = s; else return false;
        if (td.TryGetProperty("text", out var t)) text = t.GetString();
        return true;
    }

    /// <summary>What a didChange payload turned out to be.</summary>
    private enum ContentChange
    {
        /// <summary>Nothing usable — no contentChanges array, or no text in it.</summary>
        None,

        /// <summary>Whole-document replacement, which is what this server advertises and accepts.</summary>
        Full,

        /// <summary>At least one change scoped to a range. Refused — see the didChange handler.</summary>
        Ranged,
    }

    /// <summary>
    /// Reads a didChange payload. A change carrying a <c>range</c> is reported as
    /// <see cref="ContentChange.Ranged"/> rather than guessed at: under incremental sync a change's
    /// <c>text</c> is the replacement for its range only — often a single keystroke — and treating that as
    /// the document silently destroys it.
    /// </summary>
    private static ContentChange ReadContentChange(JsonElement p, out string? text)
    {
        text = null;
        if (!p.TryGetProperty("contentChanges", out var changes) || changes.ValueKind != JsonValueKind.Array)
            return ContentChange.None;

        foreach (var change in changes.EnumerateArray())
        {
            // Checked for every element, not just the last: a batch mixing a full replacement with a ranged
            // edit cannot be applied by taking the final text, whichever order they arrive in.
            if (change.TryGetProperty("range", out var range) && range.ValueKind != JsonValueKind.Null)
            {
                text = null;
                return ContentChange.Ranged;
            }
            if (change.TryGetProperty("text", out var t)) text = t.GetString();
        }

        return text is null ? ContentChange.None : ContentChange.Full;
    }
}
