// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors
// Guards the two-stage (SLL->LL) parse: it must stay correctness-identical to LL. The regression this
// pins is SLL-only prediction, which mispredicts the call/array/member decision — the most common VB6
// construct — and would flag valid code with false "mismatched input '('" errors (and, because scope
// analysis is skipped when parse errors exist, silently kill Option Explicit checks).

using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

public class ParseHardeningTests
{
    // Each of these is valid VB6 that LL parses cleanly but SLL-only mispredicts. Two-stage must fall
    // back to LL and produce ZERO diagnostics.
    [Theory]
    [InlineData("Sub S()\n    x = Foo(1)\nEnd Sub\n")]
    [InlineData("Sub S()\n    y = Mid(a, b)\nEnd Sub\n")]
    [InlineData("Sub S()\n    z = arr(1)\nEnd Sub\n")]
    [InlineData("Sub S()\n    Call obj.Method(1)\nEnd Sub\n")]
    [InlineData("Sub S()\n    x = Foo(a:=1, b:=2)\nEnd Sub\n")]
    [InlineData("Sub S()\n    v = col!Item.Foo(1)\nEnd Sub\n")]
    [InlineData("Sub S()\n    x = obj.Items(5)\nEnd Sub\n")]
    public void Call_with_args_in_rvalue_produces_no_false_diagnostics(string code)
    {
        VbDiagnosticsProvider.GetDiagnostics(code).Should()
            .BeEmpty("two-stage falls back to LL, which parses calls-with-args cleanly (SLL-only flags them)");
    }

    [Fact]
    public void Oversized_input_pauses_analysis_without_hanging()
    {
        // One character over the size guard → analysis paused with a single diagnostic
        // (and, crucially, no multi-second parse on the keystroke path).
        var huge = CommentModule(VbDiagnosticsProvider.MaxParseInputChars + 1);

        var diags = VbDiagnosticsProvider.GetDiagnostics(huge);

        diags.Should().ContainSingle();
        diags[0].Message.Should().Contain("too large");
    }

    // #5842 measured comment-heavy modules so the boundary can be tested without relying on parse time.
    [Fact]
    public void Input_at_the_million_character_cap_is_parsed()
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(CommentModule(1_000_000));

        tree.Should().NotBeNull();
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Input_one_character_over_the_cap_reports_the_size_and_cap()
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(CommentModule(1_000_001));

        tree.Should().BeNull();
        var diagnostic = diagnostics.Should().ContainSingle().Which;
        diagnostic.Message.Should().Be(
            "File too large for live analysis: 1,000,001 characters, over the 1,000,000 analysed; diagnostics paused.");
        diagnostic.Range.Should().Be(new LspRange(new LspPosition(0, 0), new LspPosition(0, 1)));
        diagnostic.Severity.Should().Be(2);
    }

    private static string CommentModule(int length)
    {
        var line = "'" + new string('x', 269) + "\n";
        return string.Concat(Enumerable.Repeat(line, length / line.Length + 1))[..length];
    }

    // ── wall-clock parse backstop ────────────────────────────────────────────────────────────────
    [Fact]
    public async Task Parse_within_the_budget_returns_diagnostics()
    {
        // A syntax error is the budget-independent "a diagnostic exists" signal (the undeclared-variable
        // check is default-off in the live path now). '@@' is an invalid token.
        var result = await VbDiagnosticsProvider.TryGetDiagnosticsAndTreeWithin(
            "Sub S()\n    @@\nEnd Sub\n", TimeSpan.FromSeconds(10));

        result.Should().NotBeNull();
        result!.Value.Diagnostics.Should().NotBeEmpty("a syntax error must surface within the budget");
    }

    [Fact]
    public async Task A_budget_that_has_already_expired_parses_nothing()
    {
        // Asserts the guard, not a race. This test used to hand a zero budget a two-line input and expect
        // the already-complete delay to win — but Task.WhenAny returns the first task it finds COMPLETED,
        // scanning in argument order, and the parse is argument zero. Parsing `Sub Foo()` is microseconds,
        // so on an idle runner both were complete by the time WhenAny looked and the parse won the scan.
        //
        // It was therefore asserting "the thread pool was slower than the current thread" — true almost
        // always, never by design, and a re-run away from green when it was not. The provider now answers
        // a non-positive budget without starting work at all.
        var result = await VbDiagnosticsProvider.TryGetDiagnosticsAndTreeWithin(
            "Sub Foo()\nEnd Sub\n", TimeSpan.Zero);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Work_exceeding_the_budget_is_abandoned()
    {
        // The decision, with work whose duration this test controls — NOT a real parse.
        //
        // Two earlier versions of this test drove it through the parser and both were flaky. ANTLR caches
        // its DFA across parses, so an input taking many milliseconds cold takes well under one warm; the
        // outcome then depends on which tests ran before it, and the test passes alone while failing in a
        // full-suite run. The second version was written while fixing the first, and reproduced it exactly
        // — caught only by running the suite ten times rather than once.
        //
        // The parser being fast is not a defect, so its speed is not what is worth asserting here.
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();

        var result = await VbDiagnosticsProvider.RunWithin(
            () =>
            {
                started.TrySetResult();
                release.Task.Wait(TimeSpan.FromSeconds(30));
                return (new List<LspDiagnostic>(), (VisualBasic6Parser.StartRuleContext?)null);
            },
            TimeSpan.FromMilliseconds(20));

        result.Should().BeNull("work that outlasts the budget is abandoned, and the caller keeps whatever "
                             + "diagnostics it already had");

        // Let the orphan finish rather than leaving a blocked pool thread behind for the rest of the run.
        await started.Task;
        release.TrySetResult();
    }

    [Fact]
    public async Task Work_inside_the_budget_is_returned()
    {
        // The other direction, and the reason the test above cannot stand alone: a RunWithin that returned
        // null unconditionally would satisfy it. Instant work against a generous budget has no race in it.
        var marker = new List<LspDiagnostic>();

        var result = await VbDiagnosticsProvider.RunWithin(
            () => (marker, (VisualBasic6Parser.StartRuleContext?)null),
            TimeSpan.FromSeconds(30));

        result.Should().NotBeNull();
        result!.Value.Diagnostics.Should().BeSameAs(marker);
    }

    [Fact]
    public async Task Pending_parse_uses_the_budget_without_starting_another_parse_in_its_slot()
    {
        var slot = new ParseSlot();
        var release = new TaskCompletionSource();
        var starts = 0;
        var marker = new List<LspDiagnostic>();
        var nextWork = () =>
        {
            Interlocked.Increment(ref starts);
            return (marker, (VisualBasic6Parser.StartRuleContext?)null);
        };

        try
        {
            (await StartBlockedParse(slot, release.Task)).Should().BeNull();
            var result = await VbDiagnosticsProvider.RunWithin(nextWork, TimeSpan.FromMilliseconds(20), slot);

            result.Should().BeNull();
            Volatile.Read(ref starts).Should().Be(0);
        }
        finally { release.TrySetResult(); }

        var next = await VbDiagnosticsProvider.RunWithin(nextWork, TimeSpan.FromSeconds(30), slot);
        next.Should().NotBeNull();
        next!.Value.Diagnostics.Should().BeSameAs(marker);
        Volatile.Read(ref starts).Should().Be(1);
    }

    [Fact]
    public async Task A_revision_starts_when_the_pending_parse_finishes_within_its_budget()
    {
        var slot = new ParseSlot();
        var release = new TaskCompletionSource();
        var marker = new List<LspDiagnostic>();
        try
        {
            (await StartBlockedParse(slot, release.Task)).Should().BeNull();
            var abandoned = slot.LastTask;
            abandoned.Should().NotBeNull();
            var next = VbDiagnosticsProvider.RunWithin(
                () => (marker, (VisualBasic6Parser.StartRuleContext?)null), TimeSpan.FromSeconds(30), slot);

            slot.LastTask.Should().BeSameAs(abandoned, "the next work cannot be queued until the first parse ends");
            release.TrySetResult();
            var result = await next;
            result.Should().NotBeNull();
            result!.Value.Diagnostics.Should().BeSameAs(marker);
        }
        finally { release.TrySetResult(); }
    }

    [Fact]
    public async Task Pending_work_in_one_slot_does_not_block_another_slot()
    {
        var release = new TaskCompletionSource();
        var marker = new List<LspDiagnostic>();
        try
        {
            (await StartBlockedParse(new ParseSlot(), release.Task)).Should().BeNull();
            var result = await VbDiagnosticsProvider.RunWithin(
                () => (marker, (VisualBasic6Parser.StartRuleContext?)null), TimeSpan.FromSeconds(30), new ParseSlot());

            result.Should().NotBeNull();
            result!.Value.Diagnostics.Should().BeSameAs(marker);
        }
        finally { release.TrySetResult(); }
    }

    [Fact]
    public async Task An_abandoned_parses_fault_does_not_carry_over_to_the_next_revision()
    {
        var slot = new ParseSlot();
        var release = new TaskCompletionSource();
        var marker = new List<LspDiagnostic>();
        try
        {
            var first = await VbDiagnosticsProvider.RunWithin(() =>
            {
                release.Task.Wait(TimeSpan.FromSeconds(30));
                throw new InvalidOperationException();
            }, TimeSpan.FromMilliseconds(20), slot);
            first.Should().BeNull();
            var abandoned = slot.LastTask;
            abandoned.Should().NotBeNull();
            release.TrySetResult();
            Func<Task> faulted = () => abandoned!;
            await faulted.Should().ThrowAsync<InvalidOperationException>();

            var result = await VbDiagnosticsProvider.RunWithin(
                () => (marker, (VisualBasic6Parser.StartRuleContext?)null), TimeSpan.FromSeconds(30), slot);
            result.Should().NotBeNull();
            result!.Value.Diagnostics.Should().BeSameAs(marker);
        }
        finally { release.TrySetResult(); }
    }

    private static Task<(List<LspDiagnostic> Diagnostics, VisualBasic6Parser.StartRuleContext? Tree)?>
        StartBlockedParse(ParseSlot slot, Task release) =>
        VbDiagnosticsProvider.RunWithin(() =>
        {
            release.Wait(TimeSpan.FromSeconds(30));
            return ([], null);
        }, TimeSpan.FromMilliseconds(20), slot);

    // ── parser depth guard (bug-hunt HIGH) ───────────────────────────────────────────────────────
    // The recursive-descent parser itself overflows the C# stack on deeply-nested input (~600 parens) — an
    // UNCATCHABLE StackOverflowException that kills the server regardless of thread (so the wall-clock backstop
    // can't save it). ParseDepthGuard aborts such a parse with a catchable exception at a rule-depth of 300 —
    // proven (during development) to fire well before the overflow under both SLL and LL prediction. These inputs
    // are ~400 levels: past the guard, below the overflow, so the guard is what stops them. Without it, running
    // either test would abort the whole test run.

    [Fact]
    public void Deeply_nested_parens_pause_analysis_without_crashing()
    {
        var deep = "Sub S()\n    x = " + new string('(', 400) + "1" + new string(')', 400) + "\nEnd Sub\n";

        var diags = VbDiagnosticsProvider.GetDiagnostics(deep);

        diags.Should().ContainSingle();
        diags[0].Message.Should().Contain("too deep");
    }

    [Fact]
    public void Deeply_nested_blocks_pause_analysis_without_crashing()
    {
        // Deep statement-block nesting is a DISTINCT parser recursion path from parenthesised expressions.
        var sb = new System.Text.StringBuilder("Sub S()\n");
        for (int i = 0; i < 400; i++) sb.Append("If True Then\n");
        sb.Append("    x = 1\n");
        for (int i = 0; i < 400; i++) sb.Append("End If\n");
        sb.Append("End Sub\n");

        var diags = VbDiagnosticsProvider.GetDiagnostics(sb.ToString());

        diags.Should().Contain(d => d.Message.Contains("too deep"));
    }

    [Fact]
    public void Deeply_nested_input_yields_no_symbols_without_crashing()
    {
        var deep = "Sub S()\n    x = " + new string('(', 400) + "1" + new string(')', 400) + "\nEnd Sub\n";

        VbSymbolProvider.GetSymbols(deep).Should()
            .BeEmpty("a degenerate deep parse yields no symbols rather than overflowing the server's stack");
    }

    // #1894: parser rule depth stays shallow while the finished addition tree is 100,000 levels deep.
    // Without the visitor guards these tests terminate the test host with a stack overflow.
    private static string LongAdditionModule =>
        "Option Explicit\nSub S()\nDim x As Long, a As Long\nx = "
        + string.Concat(Enumerable.Repeat("a+", 100_000))
        + "a\nDim afterChain As String\nunknown = a\nEnd Sub\nSub After()\nEnd Sub\n";

    [Fact]
    public void Long_addition_chain_preserves_symbols_after_the_expression()
    {
        VbSymbolProvider.GetSymbols(LongAdditionModule).Select(s => s.Name).Should().Equal("S", "After");
    }

    [Fact]
    public void Long_addition_chain_preserves_declarations_after_the_expression()
    {
        var tree = VbDiagnosticsProvider.ParseSource(LongAdditionModule);
        tree.Should().NotBeNull();
        var declarations = VbScopeAnalyzer.GetDeclaredTypes(tree!);
        declarations["afterChain"].TypeText.Should().Be("String");
        declarations.Should().ContainKey("After");
    }

    [Fact]
    public void Long_addition_chain_preserves_option_explicit_checks_after_the_expression()
    {
        var tree = VbDiagnosticsProvider.ParseSource(LongAdditionModule);
        tree.Should().NotBeNull();
        VbScopeAnalyzer.GetOptionExplicitDiagnostics(tree!).Should()
            .ContainSingle(d => d.Message.Contains("'unknown'"));
    }
}
