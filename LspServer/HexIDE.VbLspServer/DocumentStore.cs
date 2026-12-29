// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors
// Per-URI document cache for the LSP server. Written only from the sequential notification handlers;
// the parse runs off-thread (see UpdateDocumentAsync) but the SingleThreadScheduler awaits each handler
// to completion. Completion alone bypasses the worker and reads published declaration snapshots.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Serilog;

namespace HexIDE.VbLspServer;

/// <summary>
/// What one analysis of one document did, for the server's own trace channel. Every field here is
/// something a client watching the wire cannot recover: it sees the diagnostics that came out, never
/// which prediction stage produced them, what that cost, or whether anything was produced at all.
/// </summary>
internal sealed record DocumentAnalysis(
    ParseOutcome Outcome,
    ParsePrediction Prediction,
    TimeSpan Elapsed,
    int SourceLength,
    int DiagnosticCount,
    int SymbolCount);

/// <summary>
/// The result of a document update: always the diagnostics to publish, plus — only when a trace was
/// asked for — what the analysis did to produce them, and — only when the budget ran out — what is left to do.
/// </summary>
internal readonly record struct DocumentUpdate(
    List<LspDiagnostic> Diagnostics, DocumentAnalysis? Analysis, UnfinishedAnalysis? Unfinished = null);

/// <summary>
/// An analysis the budget cut short. When <paramref name="Finished"/> completes, the document's parse slot is free, and
/// <see cref="DocumentStore.FinishDocumentAsync"/> can complete <paramref name="Revision"/>: from
/// <paramref name="Parse"/>, or, where that's null because the whole budget went on waiting for an earlier revision's
/// parse, by parsing it then.
/// </summary>
internal sealed record UnfinishedAnalysis(int Revision, Task Finished, Task? Parse);

/// <summary>
/// Holds per-document analysis results, refreshed once per didOpen/didChange. Request handlers read
/// from these caches; the notification handlers write via <see cref="UpdateDocumentAsync"/> /
/// <see cref="RemoveDocument"/>.
/// </summary>
internal class DocumentStore
{
    public Dictionary<string, string> Source { get; } = new();
    public Dictionary<string, List<LspDiagnostic>> Diagnostics { get; } = new();
    public Dictionary<string, List<LspSymbol>> Symbols { get; } = new();
    public Dictionary<string, List<LspInlayHint>> InlayHints { get; } = new();
    public Dictionary<string, List<LspFoldingRange>> Foldings { get; } = new();
    // Values are built completely before publication and never mutated afterwards.
    public ConcurrentDictionary<string, IReadOnlyDictionary<string, VbDeclaration>> DeclaredTypes { get; } = new();

    // Each document's project, read from its .vbp, for conditional compilation (#1112).
    private readonly VbProjectArguments projects = new();

    // Keep slots on close so a reopened document still waits for its abandoned parse.
    private readonly Dictionary<string, ParseSlot> parseSlots = new();

    // Counts each document's opens, edits and closes, and keeps counting across a close, so that a parse finishing
    // late can tell whether its text is still the document's (#8304).
    private readonly Dictionary<string, int> revisions = new();

    private static readonly IReadOnlyDictionary<string, VbDeclaration> EmptyTypes =
        new Dictionary<string, VbDeclaration>();

    /// <summary>
    /// Analyse the document ONCE (off-thread, under a wall-clock budget), refresh every cache from the one
    /// tree that analysis keeps, and return the diagnostics for the caller to publish. The analysis may parse
    /// more than once to recover, as the language-server spec's "analyse a document once per change"
    /// requirement lists; every cache still reads the same tree. If the parse exceeds
    /// <see cref="VbDiagnosticsProvider.ParseBudget"/> the revision is treated as "analysis pending":
    /// every cache is left untouched (so the editor keeps its last-good markers rather than flickering to
    /// empty) and the last-known diagnostics are returned, with an <see cref="UnfinishedAnalysis"/> for
    /// <see cref="FinishDocumentAsync"/>. The source itself is always updated first, so
    /// the text-based handlers (hover/rename/highlight) still see the current buffer.
    /// </summary>
    /// <param name="collectAnalysis">
    /// Whether to also report what the analysis did. False is the whole-of-history path and stays exactly
    /// as it was: no report allocated, the same provider call as before. Debug timing logs do not depend
    /// on protocol tracing.
    /// </param>
    public Task<DocumentUpdate> UpdateDocumentAsync(string uri, string source, bool collectAnalysis = false)
    {
        Source[uri] = source;
        NextRevision(uri);
        // Keywords need no tree; keep any existing declarations while the new parse runs.
        DeclaredTypes.TryAdd(uri, EmptyTypes);
        return AnalyzeRevisionAsync(uri, source, collectAnalysis);
    }

    /// <summary>
    /// Completes an analysis the budget cut short, once its <see cref="UnfinishedAnalysis.Finished"/> has completed
    /// (#8304). Without this a module whose first parse outran the budget had no symbols until somebody edited it. Call
    /// it from the sequential handlers only: it writes the caches.
    /// </summary>
    /// <returns>What to publish, or null when the document was edited or closed since, or the parse failed.</returns>
    public async Task<DocumentUpdate?> FinishDocumentAsync(string uri, UnfinishedAnalysis unfinished,
        bool collectAnalysis = false)
    {
        if (revisions.GetValueOrDefault(uri) != unfinished.Revision || !Source.TryGetValue(uri, out var source))
            return null;

        if (unfinished.Parse is not { } parse)
            return await AnalyzeRevisionAsync(uri, source, collectAnalysis).ConfigureAwait(false);

        try
        {
            switch (parse)
            {
                case Task<(List<LspDiagnostic>, VisualBasic6Parser.StartRuleContext?, ParseReport)> traced:
                    var (tracedDiagnostics, tracedTree, report) = await traced.ConfigureAwait(false);
                    Refresh(uri, source, tracedDiagnostics, tracedTree);
                    return new DocumentUpdate(tracedDiagnostics,
                        collectAnalysis ? Describe(uri, source, tracedDiagnostics, report) : null);
                case Task<(List<LspDiagnostic>, VisualBasic6Parser.StartRuleContext?)> plain:
                    var (diagnostics, tree) = await plain.ConfigureAwait(false);
                    Refresh(uri, source, diagnostics, tree);
                    return new DocumentUpdate(diagnostics, null);
                default:
                    throw new InvalidOperationException($"Not a parse: {parse.GetType()}");
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "The parse of {Uri} that outran its budget failed; its previous results are kept", uri);
            return null;
        }
    }

    private void NextRevision(string uri) => revisions[uri] = revisions.GetValueOrDefault(uri) + 1;

    // Nothing holds the slot by now if the earlier revision's parse finished just as the budget did.
    private UnfinishedAnalysis Unfinished(string uri, ParseSlot slot)
    {
        var parse = slot.TakeAbandoned();
        return new UnfinishedAnalysis(revisions[uri], parse ?? slot.LastTask ?? Task.CompletedTask, parse);
    }

    private async Task<DocumentUpdate> AnalyzeRevisionAsync(string uri, string source, bool collectAnalysis)
    {
        // The project that lists the document, for the arguments its #If reads (#1112).
        var compilation = projects.For(uri);
        if (!parseSlots.TryGetValue(uri, out var slot))
            parseSlots[uri] = slot = new ParseSlot();

        if (!collectAnalysis)
        {
            var plain = await AnalyzeAsync(source, compilation, slot).ConfigureAwait(false);
            if (plain is null)
                return new DocumentUpdate(PriorDiagnostics(uri), null, Unfinished(uri, slot)); // keep prior state

            var (plainDiagnostics, plainTree) = plain.Value;
            Refresh(uri, source, plainDiagnostics, plainTree);
            return new DocumentUpdate(plainDiagnostics, null);
        }

        // The outer clock, which the report cannot supply: when the budget wins the race there is no
        // report at all, and "how long before we gave up" is the only number worth having.
        var startedAt = Stopwatch.GetTimestamp();
        var traced = await AnalyzeReportedAsync(source, compilation, slot).ConfigureAwait(false);

        if (traced is null)
        {
            var prior = PriorDiagnostics(uri);
            return new DocumentUpdate(prior, new DocumentAnalysis(
                ParseOutcome.BudgetExhausted,
                ParsePrediction.None, // the orphan may still settle on a stage; we are not there to hear it
                Stopwatch.GetElapsedTime(startedAt),
                source.Length,
                prior.Count,
                PriorSymbolCount(uri)), Unfinished(uri, slot));
        }

        var (diagnostics, tree, report) = traced.Value;
        Refresh(uri, source, diagnostics, tree);
        return new DocumentUpdate(diagnostics, Describe(uri, source, diagnostics, report));
    }

    private DocumentAnalysis Describe(string uri, string source, List<LspDiagnostic> diagnostics, ParseReport report) =>
        new(report.Outcome, report.Prediction, report.Elapsed, source.Length, diagnostics.Count, Symbols[uri].Count);

    protected virtual Task<(List<LspDiagnostic> Diagnostics, VisualBasic6Parser.StartRuleContext? Tree)?>
        AnalyzeAsync(string source, VbCompilationContext? compilation, ParseSlot slot)
        => VbDiagnosticsProvider.TryGetDiagnosticsAndTreeWithin(source, VbDiagnosticsProvider.ParseBudget, compilation, slot);

    protected virtual Task<(List<LspDiagnostic> Diagnostics, VisualBasic6Parser.StartRuleContext? Tree, ParseReport Report)?>
        AnalyzeReportedAsync(string source, VbCompilationContext? compilation, ParseSlot slot)
        => VbDiagnosticsProvider.TryGetDiagnosticsAndTreeReportedWithin(source, VbDiagnosticsProvider.ParseBudget, compilation, slot);

    public void RemoveDocument(string uri)
    {
        NextRevision(uri);
        Source.Remove(uri);
        Diagnostics.Remove(uri);
        Symbols.Remove(uri);
        Foldings.Remove(uri);
        InlayHints.Remove(uri);
        DeclaredTypes.TryRemove(uri, out _);
    }

    private void Refresh(string uri, string source, List<LspDiagnostic> diagnostics,
                         VisualBasic6Parser.StartRuleContext? tree)
    {
        Diagnostics[uri]   = diagnostics;
        Symbols[uri]       = OrNone(() => VbSymbolProvider.GetSymbols(tree), []);      // shares the tree (no reparse)
        Foldings[uri]      = OrNone(() => VbFoldingProvider.GetFoldings(source), []);  // regex, no parse
        DeclaredTypes[uri] = OrNone(() => tree is not null ? VbScopeAnalyzer.GetDeclaredTypes(tree) : EmptyTypes, EmptyTypes);
        InlayHints[uri]    = OrNone(() => VbInlayHintProvider.GetHints(tree, source), []);

        // One that fails, on a line half written, must not take the others and the diagnostics with it.
        T OrNone<T>(Func<T> read, T none, [CallerArgumentExpression(nameof(read))] string what = "")
        {
            try { return read(); }
            catch (Exception ex)
            {
                Log.Error(ex, "{What} failed for {Uri}, and is left out until the next change", what, uri);
                return none;
            }
        }
    }

    private List<LspDiagnostic> PriorDiagnostics(string uri) =>
        Diagnostics.TryGetValue(uri, out var prev) ? prev : [];

    private int PriorSymbolCount(string uri) =>
        Symbols.TryGetValue(uri, out var prev) ? prev.Count : 0;
}
