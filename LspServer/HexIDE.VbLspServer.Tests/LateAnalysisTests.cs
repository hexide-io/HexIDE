// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors
// What becomes of a parse that outruns the budget (#8304). Every slow parse here is held by the test, so nothing
// depends on how fast the parser is.

namespace HexIDE.VbLspServer.Tests;

public class LateAnalysisTests
{
    private const string Uri = "vb6://module/Slow";
    private const string Slow = "Public Total As Long\nSub First()\n    @@\nEnd Sub\n";
    private const string Quick = "Sub Second()\nEnd Sub\n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_parse_that_outran_the_budget_fills_every_cache_when_it_finishes(bool traced)
    {
        var store = new HeldStore(Slow);
        var first = await store.UpdateDocumentAsync(Uri, Slow, traced);
        first.Diagnostics.Should().BeEmpty();
        store.Symbols.Should().NotContainKey(Uri);
        first.Unfinished!.Finished.IsCompleted.Should().BeFalse();

        store.Release();
        await first.Unfinished.Finished.WaitAsync(Token);
        var late = await store.FinishDocumentAsync(Uri, first.Unfinished, traced);

        late!.Value.Unfinished.Should().BeNull();
        late.Value.Diagnostics.Should().NotBeEmpty().And.BeSameAs(store.Diagnostics[Uri]);
        store.Symbols[Uri].Select(s => s.Name).Should().Contain("First");
        store.Foldings[Uri].Should().NotBeEmpty();
        store.InlayHints.Should().ContainKey(Uri);
        store.DeclaredTypes[Uri].Should().ContainKey("Total");
        (late.Value.Analysis?.SymbolCount).Should().Be(traced ? store.Symbols[Uri].Count : null);
    }

    [Theory]
    [InlineData("edit")]
    [InlineData("edit to the same text")]
    [InlineData("close")]
    [InlineData("close and reopen")]
    public async Task A_late_parse_is_dropped_once_its_document_has_moved_on(string what)
    {
        var store = new HeldStore(Slow);
        var first = await store.UpdateDocumentAsync(Uri, Slow);

        if (what.StartsWith("close")) store.RemoveDocument(Uri);
        if (what != "close") await store.UpdateDocumentAsync(Uri, what == "edit" ? Quick : Slow);
        store.Release();
        await first.Unfinished!.Finished.WaitAsync(Token);

        (await store.FinishDocumentAsync(Uri, first.Unfinished)).Should().BeNull();
        store.Symbols.Should().NotContainKey(Uri);
        store.Diagnostics.Should().NotContainKey(Uri);
        store.Source.ContainsKey(Uri).Should().Be(what != "close");
    }

    [Fact]
    public async Task Typing_while_a_parse_runs_keeps_the_last_text_and_parses_one_at_a_time()
    {
        var store = new HeldStore(Slow);
        var updates = new List<DocumentUpdate> { await store.UpdateDocumentAsync(Uri, Slow) };
        for (var i = 1; i <= 4; i++)
            updates.Add(await store.UpdateDocumentAsync(Uri, $"Sub Typed{i}()\nEnd Sub\n"));
        updates.Should().OnlyContain(u => u.Unfinished != null);
        store.Started.Should().Be(1, "every edit waited for the parse already running");

        store.Release();
        foreach (var update in updates)
        {
            await update.Unfinished!.Finished.WaitAsync(Token);
            (await store.FinishDocumentAsync(Uri, update.Unfinished)).HasValue.Should().Be(update == updates[^1]);
        }

        store.Symbols[Uri].Select(s => s.Name).Should().Equal("Typed4");
        store.Started.Should().Be(2, "only the last text was still worth parsing");
        store.MostAtOnce.Should().Be(1);
    }

    [Fact]
    public async Task A_late_parse_that_fails_changes_nothing()
    {
        var store = new HeldStore(Slow, fails: true);
        await store.UpdateDocumentAsync(Uri, Quick);
        var symbols = store.Symbols[Uri];
        var slow = await store.UpdateDocumentAsync(Uri, Slow);

        store.Release();
        await slow.Unfinished!.Finished.ContinueWith(_ => { }, Token);

        (await store.FinishDocumentAsync(Uri, slow.Unfinished)).Should().BeNull();
        store.Symbols[Uri].Should().BeSameAs(symbols);

        (await store.UpdateDocumentAsync(Uri, Quick)).Unfinished.Should().BeNull("the slot is free again");
    }
}

/// <summary>A store whose parse of one text outruns its budget, and goes on until the test releases it.</summary>
internal sealed class HeldStore(string held, bool fails = false) : DocumentStore
{
    private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int running, mostAtOnce, started;

    public int Started => Volatile.Read(ref started);
    public int MostAtOnce => Volatile.Read(ref mostAtOnce);
    public void Release() => released.TrySetResult();

    // While the text is held, nothing can finish, so a short budget saves the test time. It has to outlast the start of a
    // thread, though: a parse that couldn't begin within it never begins, and then nothing is held. At 20 ms that made 13 of
    // 40 runs on a busy machine red (#8971). Once released, nothing is slow on purpose, so a long one keeps a busy machine
    // from deciding the outcome.
    private TimeSpan Budget => released.Task.IsCompleted ? TimeSpan.FromSeconds(30) : TimeSpan.FromMilliseconds(500);

    protected override Task<(List<LspDiagnostic> Diagnostics, VisualBasic6Parser.StartRuleContext? Tree)?>
        AnalyzeAsync(string source, VbCompilationContext? compilation, ParseSlot slot) =>
        VbDiagnosticsProvider.RunWithin(
            () => Parse(source, () => VbDiagnosticsProvider.GetDiagnosticsAndTree(source, compilation)), BudgetFor(source), slot);

    protected override Task<(List<LspDiagnostic> Diagnostics, VisualBasic6Parser.StartRuleContext? Tree, ParseReport Report)?>
        AnalyzeReportedAsync(string source, VbCompilationContext? compilation, ParseSlot slot) =>
        VbDiagnosticsProvider.RunWithinCore(
            () => Parse(source, () => VbDiagnosticsProvider.GetDiagnosticsAndTreeReported(source, compilation)), BudgetFor(source), slot);

    // A text that isn't held gets the long budget too, unless it has to wait for one that is.
    private TimeSpan BudgetFor(string source) =>
        source == held || Volatile.Read(ref running) > 0 ? Budget : TimeSpan.FromSeconds(30);

    private T Parse<T>(string source, Func<T> parse)
    {
        Interlocked.Increment(ref started);
        var now = Interlocked.Increment(ref running);
        if (now > Volatile.Read(ref mostAtOnce)) Volatile.Write(ref mostAtOnce, now);
        try
        {
            if (source != held) return parse();
            released.Task.GetAwaiter().GetResult();
            return fails ? throw new InvalidOperationException("the late parse failed") : parse();
        }
        finally { Interlocked.Decrement(ref running); }
    }
}
