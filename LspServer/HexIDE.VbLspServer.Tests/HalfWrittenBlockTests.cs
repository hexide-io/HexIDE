// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors

namespace HexIDE.VbLspServer.Tests;

/// <summary>
/// A line that's still being written leaves its context without some of its pieces. Whatever reads the tree has to stand that, since every line is
/// half written once: `For i` left a document without diagnostics, symbols and foldings until it had its `=`.
/// </summary>
public class HalfWrittenBlockTests
{
    private const string Uri = "file:///c:/x/Module1.bas";

    public static TheoryData<string, string> Blocks => new()
    {
        { "For i = 1 To 3 Step 2", "Next" }, { "For t.A = 1 To 3", "Next t.A" }, { "For w(1) = 1 To 3", "Next" }, { "For .A = 1 To 3", "Next" },
        { "For Each v In c", "Next v" }, { "For Each t.V In c", "Next t.V" }, { "For Each w(1) In c", "Next" }, { "For Each .V In c", "Next .V" }, { "For Each M.r.A(1) In c", "Next" }, { "Do While x < 1", "Loop" }, { "Do Until x < 1", "Loop" }, { "Do", "Loop While x < 1" }, { "While x < 1", "Wend" },
        { "If x < 1 Then", "End If" }, { "If x < 1 Then", "Else\n    End If" }, { "If x < 1 Then", "ElseIf y Then\n    End If" },
        { "Select Case x", "Case 1\n    End Select" }, { "With x.Y(1)", ".Z = 1\n    End With" }, { "Open f For Input As #1", "" }, { "x.Y(1).Z = a & b", "" },
    };

    public static TheoryData<string, string> Members => new()
    {
        { "Private Sub S(ByVal a As Long)", "End Sub" }, { "Public Function F(a) As Long", "End Function" }, { "Property Get P() As Long", "End Property" },
        { "Property Let P(ByVal v As Long)", "End Property" }, { "Property Set P(v As Object)", "End Property" }, { "Private Type T", "A As Long\nEnd Type" },
        { "Private Enum E", "A = 1\nEnd Enum" }, { "Private Declare Sub D Lib \"x\" (ByVal a As Long)", "" }, { "Public Event Ev(a As Long)", "" },
        { "Private Const C As Long = 1", "" }, { "Dim a() As Long, b As New K", "" }, { "Implements K", "" },
    };

    [Theory]
    [MemberData(nameof(Blocks))]
    public void A_block_stands_being_written_a_letter_at_a_time(string line, string closer)
    {
        for (var n = 1; n <= line.Length; n++)
            foreach (var rest in new[] { $"    {closer}\n", "" })
                Read($"Sub S()\n    {line[..n]}\n        y = 1\n{rest}End Sub\n");
    }

    [Theory]
    [MemberData(nameof(Members))]
    public void A_member_stands_being_written_a_letter_at_a_time(string line, string closer)
    {
        for (var n = 1; n <= line.Length; n++)
            foreach (var rest in new[] { closer + "\n", "" })
                Read($"{line[..n]}\n{rest}Sub Z()\nEnd Sub\n");
    }

    private static readonly string[] Bare = ["' Sub", "' Function", "' Property Get", "' Property Let", "' Property Set", "' If", "' For", "' For Each", "' Do While", "' Do Until", "' While", "' Select Case", "' With"];

    private static void Read(string source)
    {
        var (_, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(source);
        // What isn't written yet has no name to show. Only Do can stand alone.
        VbInlayHintProvider.GetHints(tree, source).Should().NotContain(hint => Bare.Contains(hint.Label));
        VbSymbolProvider.GetSymbols(tree);
        VbFoldingProvider.GetFoldings(source);
        VbScopeAnalyzer.GetDeclaredTypes(tree!);
    }

    [Theory]
    [InlineData("For i")]
    [InlineData("Do While")]
    [InlineData("Select Case")]
    [InlineData("For t.A")]
    public async Task The_rest_of_the_file_is_still_looked_at(string line)
    {
        var store = new DocumentStore();
        await store.UpdateDocumentAsync(Uri, "Sub S()\n    y = 1\nEnd Sub\nSub T()\n    x = 1\nEnd Sub\n");

        var update = await store.UpdateDocumentAsync(Uri, $"Sub S()\n    {line}\n    y = 1\nEnd Sub\nSub T()\n    x = = 1\nEnd Sub\nSub U()\nEnd Sub\n");

        update.Diagnostics.Select(d => d.Range.Start.Line).Should().Contain([1, 5]);
        store.Diagnostics[Uri].Should().BeEquivalentTo(update.Diagnostics);
        store.Symbols[Uri].Select(symbol => symbol.Name).Should().Contain(["S", "T", "U"]);
        store.Foldings[Uri].Should().HaveCountGreaterThan(1);
    }

    // The Attribute line can't be read and is taken out for a second reading, so nothing behind it is where it was.
    [Fact]
    public void Hints_name_their_block_behind_an_attribute_line_that_was_cut_off()
    {
        const string source = "Property Get P() As Long\nAttribute P.VB_Description = \"cut off\nEnd Property\nSub Second()\n    If alpha > 1 Then\n        y = 1\n    End If\n"
            + "    Do While beta < 2\n    Loop\nEnd Sub\n";
        var (_, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTree(source);

        VbInlayHintProvider.GetHints(tree, source).Select(hint => hint.Label).Should().Equal("' Property Get P", "' If alpha > 1", "' Do While beta < 2", "' Sub Second");
    }

    // Whatever fails next is left out alone: the diagnostics are what somebody is waiting for.
    [Fact]
    public async Task A_reading_that_fails_leaves_the_diagnostics_and_the_others()
    {
        const string source = "Sub S()\n    x = = 1\nEnd Sub\n";
        var store = new UnreadableTreeStore();

        var update = await store.UpdateDocumentAsync(Uri, source);

        update.Diagnostics.Should().NotBeEmpty();
        store.Diagnostics[Uri].Should().BeEquivalentTo(update.Diagnostics);
        store.Foldings[Uri].Should().ContainSingle();
        store.InlayHints[Uri].Should().BeEmpty();
        store.Symbols[Uri].Should().BeEmpty();
    }

    private sealed class UnreadableTreeStore : DocumentStore
    {
        protected override Task<(List<LspDiagnostic> Diagnostics, VisualBasic6Parser.StartRuleContext? Tree)?>
            AnalyzeAsync(string source, VbCompilationContext? compilation, ParseSlot slot) =>
            Task.FromResult<(List<LspDiagnostic>, VisualBasic6Parser.StartRuleContext?)?>((VbDiagnosticsProvider.GetDiagnostics(source), new Unreadable()));

        private sealed class Unreadable() : VisualBasic6Parser.StartRuleContext(null, 0)
        {
            public override int ChildCount => throw new InvalidOperationException("This tree can't be read.");
        }
    }
}
