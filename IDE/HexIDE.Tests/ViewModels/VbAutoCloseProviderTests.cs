// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors
// This file is part of HexIDE.Tests.

using HexIDE.Language;

namespace HexIDE.Tests.ViewModels;

public class VbAutoCloseProviderTests
{
    // ── Sub ──────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Sub Foo()")]
    [InlineData("Public Sub Foo()")]
    [InlineData("Private Sub Foo()")]
    [InlineData("Friend Sub Foo()")]
    [InlineData("Public Static Sub Foo()")]
    [InlineData("Private Static Sub Foo()")]
    [InlineData("    Sub Foo(ByVal x As Integer)")]
    [InlineData("Sub Foo(x As Integer, y As String)")]
    public void Sub_ReturnsEndSub(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be("End Sub");
    }

    // ── Function ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Function Foo() As Integer")]
    [InlineData("Public Function Foo()")]
    [InlineData("Private Function Bar() As String")]
    [InlineData("Friend Function Baz()")]
    [InlineData("Public Static Function Foo()")]
    [InlineData("    Function Foo(ByVal x As Integer) As Long")]
    public void Function_ReturnsEndFunction(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be("End Function");
    }

    // ── Property ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Property Get Name() As String")]
    [InlineData("Public Property Get Name() As String")]
    [InlineData("Private Property Let Name(ByVal value As String)")]
    [InlineData("Property Set Obj(ByVal value As Object)")]
    [InlineData("Friend Property Get X()")]
    public void Property_ReturnsEndProperty(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be("End Property");
    }

    // ── If/Then (multi-line) ─────────────────────────────────────────────────

    [Theory]
    [InlineData("If x > 0 Then")]
    [InlineData("If x > 0 And y < 10 Then")]
    [InlineData("    If condition Then")]
    [InlineData("If x Then  ' some comment")]
    public void IfThen_MultiLine_ReturnsEndIf(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be("End If");
    }

    [Theory]
    [InlineData("If x > 0 Then y = 1")]
    [InlineData("If x Then MsgBox \"hi\"")]
    [InlineData("If x Then Exit Sub")]
    public void IfThen_SingleLine_ReturnsNull(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().BeNull();
    }

    // ── ElseIf (mid-block, NOT auto-closed) ──────────────────────────────────

    [Theory]
    [InlineData("ElseIf x > 0 Then")]
    [InlineData("    ElseIf condition Then")]
    public void ElseIf_ReturnsNull(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().BeNull();
    }

    // ── Select Case ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Select Case x")]
    [InlineData("    Select Case myVar")]
    [InlineData("Select Case GetValue()")]
    public void SelectCase_ReturnsEndSelect(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be("End Select");
    }

    // ── For / For Each ───────────────────────────────────────────────────────

    [Theory]
    [InlineData("For i = 1 To 10")]
    [InlineData("For i = 0 To UBound(arr)")]
    [InlineData("    For i = 1 To 10 Step 2")]
    [InlineData("For Each item In collection")]
    [InlineData("    For Each x In arr")]
    public void For_ReturnsNext(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be("Next");
    }

    // ── Do Loop ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Do")]
    [InlineData("Do While x > 0")]
    [InlineData("Do Until x = 0")]
    [InlineData("    Do")]
    [InlineData("    Do While condition")]
    public void Do_ReturnsLoop(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be("Loop");
    }

    // ── While ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("While x > 0")]
    [InlineData("    While condition")]
    [InlineData("While Not EOF(1)")]
    public void While_ReturnsWend(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be("Wend");
    }

    // ── With ─────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("With myObject")]
    [InlineData("    With .Controls(0)")]
    [InlineData("With Me")]
    public void With_ReturnsEndWith(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be("End With");
    }

    // ── Type (UDT) ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Type MyRecord")]
    [InlineData("Private Type InternalRec")]
    [InlineData("Public Type PublicRec")]
    public void Type_ReturnsEndType(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be("End Type");
    }

    // ── Enum ─────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Enum Colors")]
    [InlineData("Public Enum Severity")]
    [InlineData("Private Enum Internal")]
    public void Enum_ReturnsEndEnum(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be("End Enum");
    }

    // ── #If preprocessor ─────────────────────────────────────────────────────

    [Theory]
    [InlineData("#If DEBUG Then")]
    [InlineData("#If VBA7 Then")]
    [InlineData("    #If Win64 Then")]
    public void HashIf_ReturnsHashEndIf(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be("#End If");
    }

    // ── Declare (API declaration — NOT a block) ──────────────────────────────

    [Theory]
    [InlineData("Declare Sub Sleep Lib \"kernel32\" (ByVal ms As Long)")]
    [InlineData("Private Declare Function GetTickCount Lib \"kernel32\" () As Long")]
    [InlineData("Public Declare Sub memcpy Lib \"msvcrt\" Alias \"memcpy\" (dest As Any, src As Any, ByVal n As Long)")]
    public void Declare_ReturnsNull(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().BeNull();
    }

    // ── Non-block lines ──────────────────────────────────────────────────────

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("' This is a comment")]
    [InlineData("Dim x As Integer")]
    [InlineData("x = 42")]
    [InlineData("MsgBox \"Hello\"")]
    [InlineData("Exit Sub")]
    [InlineData("End Sub")]
    [InlineData("End Function")]
    [InlineData("Next")]
    [InlineData("Loop")]
    [InlineData("Wend")]
    [InlineData("Else")]
    [InlineData("Case 1")]
    public void NonBlock_ReturnsNull(string line)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().BeNull();
    }

    // ── Case sensitivity ─────────────────────────────────────────────────────

    [Theory]
    [InlineData("sub foo()", "End Sub")]
    [InlineData("PUBLIC SUB FOO()", "End Sub")]
    [InlineData("if x then", "End If")]
    [InlineData("SELECT CASE X", "End Select")]
    [InlineData("for i = 1 to 10", "Next")]
    [InlineData("do while true", "Loop")]
    public void CaseInsensitive_MatchesCorrectly(string line, string expected)
    {
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be(expected);
    }

    // ── Continuation detection ───────────────────────────────────────────────

    [Theory]
    [InlineData("Private Sub Foo( _", true)]
    [InlineData("    x = 1 + _", true)]
    [InlineData("    x = 1 + _  ", true)]
    [InlineData("Sub Foo()", false)]
    [InlineData("' comment _", true)]  // VB6 treats _ as continuation even in comments
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void IsContinuationLine_DetectsCorrectly(string line, bool expected)
    {
        VbAutoCloseProvider.IsContinuationLine(line).Should().Be(expected);
    }

    // ── Logical line assembly ────────────────────────────────────────────────

    [Fact]
    public void AssembleLogicalLine_SingleLine_ReturnsAsIs()
    {
        var lines = new[] { "Sub Foo()" };
        var result = VbAutoCloseProvider.AssembleLogicalLine(i => lines[i], 0);
        result.Should().Be("Sub Foo()");
    }

    [Fact]
    public void AssembleLogicalLine_TwoContinuationLines_JoinsCorrectly()
    {
        var lines = new[]
        {
            "Private Sub Foo( _",
            "    ByVal x As Integer)"
        };
        var result = VbAutoCloseProvider.AssembleLogicalLine(i => lines[i], 1);
        result.Should().Be("Private Sub Foo( ByVal x As Integer)");
    }

    [Fact]
    public void AssembleLogicalLine_ThreeContinuationLines_JoinsAll()
    {
        var lines = new[]
        {
            "Private Sub Foo( _",
            "    ByVal x As Integer, _",
            "    ByVal y As String)"
        };
        var result = VbAutoCloseProvider.AssembleLogicalLine(i => lines[i], 2);
        result.Should().Be("Private Sub Foo( ByVal x As Integer, ByVal y As String)");
    }

    [Fact]
    public void AssembleLogicalLine_NonContinuationPrecedingLines_IgnoresThem()
    {
        var lines = new[]
        {
            "Dim x As Integer",
            "Sub Foo()"
        };
        var result = VbAutoCloseProvider.AssembleLogicalLine(i => lines[i], 1);
        result.Should().Be("Sub Foo()");
    }

    // ── Indentation helpers ──────────────────────────────────────────────────

    [Theory]
    [InlineData("Sub Foo()", "")]
    [InlineData("    Sub Foo()", "    ")]
    [InlineData("        x = 1", "        ")]
    [InlineData("\tSub Foo()", "\t")]
    [InlineData("", "")]
    public void GetIndentation_ExtractsLeadingWhitespace(string line, string expected)
    {
        VbAutoCloseProvider.GetIndentation(line).Should().Be(expected);
    }

    [Theory]
    [InlineData("", "    ")]
    [InlineData("    ", "        ")]
    public void GetBodyIndent_AddsIndentSize(string current, string expected)
    {
        VbAutoCloseProvider.GetBodyIndent(current, 4).Should().Be(expected);
    }

    // ── Inline comment stripping ─────────────────────────────────────────────

    [Fact]
    public void InlineComment_StrippedBeforeMatching()
    {
        // "If x Then  ' some comment" should match as multi-line If
        VbAutoCloseProvider.GetClosingStatement("If x > 0 Then ' comment").Should().Be("End If");
    }

    [Fact]
    public void QuotedApostrophe_NotTreatedAsComment()
    {
        // A string containing ' should not be treated as a comment
        VbAutoCloseProvider.GetClosingStatement("If x = \"it's\" Then").Should().Be("End If");
    }

    // ── Continuation + auto-close integration ────────────────────────────────

    [Fact]
    public void ContinuedSubDeclaration_AssemblesAndCloses()
    {
        var lines = new[]
        {
            "Public Sub LongName( _",
            "    ByVal param1 As Integer, _",
            "    ByVal param2 As String)"
        };
        var logicalLine = VbAutoCloseProvider.AssembleLogicalLine(i => lines[i], 2);
        VbAutoCloseProvider.GetClosingStatement(logicalLine).Should().Be("End Sub");
    }

    [Fact]
    public void ContinuedIfStatement_AssemblesAndCloses()
    {
        var lines = new[]
        {
            "If condition1 _",
            "    And condition2 Then"
        };
        var logicalLine = VbAutoCloseProvider.AssembleLogicalLine(i => lines[i], 1);
        VbAutoCloseProvider.GetClosingStatement(logicalLine).Should().Be("End If");
    }

    // #8408: a block that's closed on its own line leaves nothing to close.
    [Theory]
    [InlineData("For i = 1 To 3: n = n + i: Next", null)]
    [InlineData("For i = 1 To 3: n = n + i: Next i ' all of them", null)]
    [InlineData("    For Each x In c: x.Hide: Next", null)]
    [InlineData("While a: b = c: Wend", null)]
    [InlineData("With x: .A = 1: End With", null)]
    [InlineData("For i = 1 To 3: For j = 1 To 3: n = n + i: Next j, i", null)]
    [InlineData("For i = 1 To 3: For j = 1 To 3: n = n + i: Next", "Next")]
    [InlineData("For i = 1 To 3: n = n + i", "Next")]
    [InlineData("For i = 1 To 3: s = \": Next\"", "Next")]
    [InlineData("For i = f(a:=1) To 3", "Next")]
    public void A_block_closed_on_its_own_line_needs_no_closing_line(string line, string? closer) =>
        VbAutoCloseProvider.GetClosingStatement(line).Should().Be(closer);

    // ── Long lines ──

    public static TheoryData<string, string, string, string> LongLines => new()
    {
        // What the line begins with, what's repeated, how it ends, and the block it opens.
        { "Next a", " ", "(", "" },
        { "Next a", " ,", "(", "" },
        { "Next", " ", "(", "" },
        { "Loop", " ", "x", "" },
        { "Loop While a", " ", "", "" },
        { "End", " ", "x", "" },
        { "Do", " ", "x", "" },
        { "Do While a", " ", "", "Loop" },
        { "For", " ", "(", "" },
        { "For Each", " ", "(", "Next" },
        { "If a Then", " ", "x", "" },
        { "If a", " Then", " x", "" },
        { "#If a", " Then", " x", "" },
        { "Private", " ", "x", "" },
        { "", "1", "x", "" },
        { "", " ", "(", "" },
        { "a = 1", ":", "", "" },
        { "a = 1", ": For i = 1 To 2: Next", "", "" },
        { "a = \"", ":", "\"", "" },
        { "a = 1 '", "'", "", "" },
    };

    /// <summary>Enter asks about the line it's pressed in and those above it, so none may take longer than its length explains (#9221).</summary>
    [Theory]
    [MemberData(nameof(LongLines))]
    public async Task A_very_long_line_is_read_at_once(string start, string repeated, string end, string opens)
    {
        var line = start + string.Concat(Enumerable.Repeat(repeated, 200_000)) + end;
        string? closer = null;

        // Thousands of times what it takes. With a pattern that goes back over the blanks, the first took minutes.
        var read = Task.Run(() =>
        {
            closer = VbAutoCloseProvider.GetClosingStatement(line);
            VbAutoCloseProvider.OpenersClosedBy(index => index == 0 ? "For a = 1 To 2" : line, 1);
            VbAutoCloseProvider.OpenersClosedBy(index => index == 0 ? line : "Next", 1);
        }, TestContext.Current.CancellationToken);

        (await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken))).Should().BeSameAs(read, "it's one line");
        await read;
        (closer ?? "").Should().Be(opens);
    }

    // By what's allocated and not by the clock, which a fast machine would pass: a line that's copied for each of its colons takes 16 times as much for four times as many.
    [Theory]
    [InlineData(":")]
    [InlineData(": For i = 1 To 2: Next")]
    public void A_line_of_many_statements_isnt_copied_for_each(string repeated)
    {
        Read(100);   // what's made once
        var (one, four) = (Read(5_000), Read(20_000));

        four.Should().BeLessThan(one * 7);

        long Read(int count)
        {
            var line = "a = 1" + string.Concat(Enumerable.Repeat(repeated, count));
            var before = GC.GetAllocatedBytesForCurrentThread();
            VbAutoCloseProvider.OpenersClosedBy(index => index == 0 ? line : "Next", 1);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [Theory]
    [InlineData("Next  ", 1)]
    [InlineData("  Next i%  ", 1)]
    [InlineData("Next j , i\t", 2)]
    [InlineData("Next j, i ' both  ", 2)]
    public void Blanks_round_a_closing_line_change_nothing(string line, int closes)
    {
        string[] lines = ["For i = 1 To 2", "For j = 1 To 2", line];

        VbAutoCloseProvider.OpenersClosedBy(index => lines[index], 2)!.Value.Openers.Should().Equal(closes == 2 ? [1, 0] : [1]);
    }
}
