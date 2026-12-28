using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>A number alone on its line belongs to the closing line below it, and one with a colon to its own (#8739): a GoTo lands there, and <c>Erl</c> gives it. Each row is VB6
/// SP6's own answer, native and p-code alike: docs/vb6-fidelity-oracle/a-line-number-on-a-closing-or-middle-line-of-a-block.md, and #8739's comments.</summary>
public class ClosingLineNumberTests : BaseVBTestFixture
{
    private Task Go(string lines) => Run($"Go\nSub Go()\nDim r As String, g As Integer, n As Integer, o As New Collection\n{lines}\nDebug.Print r\nEnd Sub\n");

    // `{0}` is what stands above, or at the head of, the closing line. A jump there ends the round, or leaves the block.
    [Theory]
    [InlineData("For g = 1 To 3\nIf g = 2 Then GoTo 10\nr = r & g\n{0}Next", "13")]
    [InlineData("For g = 1 To 3\nIf g = 2 Then GoTo 10\nr = r & g\n{0}Next g", "13")]
    [InlineData("Do\nn = n + 1\nIf n = 2 Then GoTo 10\nr = r & n\n{0}Loop Until n = 3", "13")]
    [InlineData("Do While n < 3\nn = n + 1\nIf n = 2 Then GoTo 10\nr = r & n\n{0}Loop", "13")]
    [InlineData("While n < 3\nn = n + 1\nIf n = 2 Then GoTo 10\nr = r & n\n{0}Wend", "13")]
    [InlineData("If n = 0 Then\nGoTo 10\nr = r & \"a\"\n{0}End If\nr = r & \"b\"", "b")]
    [InlineData("If n = 0 Then\nGoTo 10\nr = r & \"a\"\n{0}Else\nr = r & \"else\"\nEnd If\nr = r & \"b\"", "b")]
    [InlineData("If n = 0 Then\nGoTo 10\nr = r & \"a\"\n{0}ElseIf Asked() Then\nr = r & \"else\"\nEnd If\nr = r & \"b\"", "b")]
    [InlineData("Select Case n\nCase 0\nGoTo 10\nr = r & \"a\"\n{0}Case 2\nr = r & \"two\"\nEnd Select\nr = r & \"b\"", "b")]
    [InlineData("Select Case n\nCase 0\nGoTo 10\nr = r & \"a\"\n{0}End Select\nr = r & \"b\"", "b")]
    [InlineData("With o\nGoTo 10\nr = r & \"a\"\n{0}End With\nr = r & \"b\"", "b")]
    public async Task A_jump_lands_on_the_closing_line(string lines, string expected)
    {
        foreach (var above in new[] { "10\n", "10 ", "10: " })
            await Lands(lines, above, expected);
    }

    [Theory]
    [InlineData("10:\n")]
    [InlineData("10\n\n")]
    [InlineData("10\n' a comment\n")]
    [InlineData("10\nSkip: ")]
    public async Task What_stands_between_the_number_and_Next_makes_no_difference(string above)
        => await Lands("For g = 1 To 3\nIf g = 2 Then GoTo 10\nr = r & g\n{0}Next", above, "13");

    [Theory]
    [InlineData("Do While n < 3\nn = n + 1\nIf n = 2 Then GoTo {1}\nr = r & n\n{0}Loop", "13")]
    [InlineData("If n = 0 Then\nGoTo {1}\nr = r & \"a\"\n{0}End If\nr = r & \"b\"", "b")]
    [InlineData("If n = 0 Then\nGoTo {1}\nr = r & \"a\"\n{0}Else\nr = r & \"else\"\nEnd If\nr = r & \"b\"", "b")]
    public async Task Both_numbers_are_the_closing_lines(string lines, string expected)
    {
        await Lands(lines.Replace("{1}", "10"), "10\n20: ", expected);
        await Lands(lines.Replace("{1}", "20"), "10\n20: ", expected);
    }

    private async Task Lands(string lines, string above, string expected)
    {
        debug.Clear();
        await Run($"Go\nSub Go()\nDim r As String, g As Integer, n As Integer, o As New Collection\n{lines.Replace("{0}", above)}\nDebug.Print r\nEnd Sub\n"
            + "Function Asked() As Boolean\nDebug.Print \"asked\"\nEnd Function\n");

        debug.Select(line => line.Value).Should().Equal([expected], "with {0} there", above);
    }

    [Theory]
    [InlineData("If n = 0 Then\nGoTo Skip\nr = r & \"a\"\n10\nSkip: End If\nr = r & \"b\"", "b")]
    [InlineData("If n = 0 Then\nGoTo Skip\nr = r & \"a\"\n10\nSkip: Else\nr = r & \"else\"\nEnd If\nr = r & \"b\"", "b")]
    [InlineData("For g = 1 To 3\nIf g = 2 Then GoTo Skip\nr = r & g\n10\nSkip: Next", "13")]
    [InlineData("Select Case n\nCase 0\nGoTo Skip\nr = r & \"a\"\n10\nSkip: Case 2\nr = r & \"two\"\nEnd Select\nr = r & \"b\"", "b")]
    // No jump at all: the label used to be run as a call.
    [InlineData("If n = 0 Then\nr = r & \"a\"\n10\nSkip: End If\nr = r & \"b\"", "ab")]
    public async Task A_label_below_a_number_is_the_closing_lines(string lines, string expected)
    {
        await Go(lines);

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("90\n")]
    [InlineData("90 ")]
    [InlineData("90: ")]
    [InlineData("90\nSkip: ")]
    public async Task A_jump_to_the_end_of_a_procedure_returns(string head)
    {
        await Run($"Go\nDebug.Print CStr(F())\nSub Go()\nDebug.Print \"a\"\nGoTo 90\nDebug.Print \"b\"\n{head}End Sub\n"
            + $"Function F() As Long\nF = 5\nGoTo 90\nF = 7\n{head}End Function\n");

        AssertDebugLog([new Vb6Value("a"), new Vb6Value("5")]);
    }

    // From above the block. A loop asks its condition, and then runs from its top until that's met; anything else is left behind.
    [Theory]
    [InlineData("If n = 0 Then\nr = \"a\"\n{0}End If", "b")]
    [InlineData("If n = 0 Then\nr = \"a\"\n{0}Else\nr = \"else\"\nEnd If", "b")]
    [InlineData("If n = 0 Then\nr = \"a\"\n{0}ElseIf n = 0 Then\nr = \"else\"\nEnd If", "b")]
    [InlineData("With o\nr = \"a\"\n{0}End With", "b")]
    [InlineData("Select Case n\nCase 0\nr = \"a\"\n{0}End Select", "b")]
    [InlineData("Select Case n\nCase 0\nr = \"a\"\n{0}Case Else\nr = \"else\"\nEnd Select", "b")]
    [InlineData("Do\nn = n + 1\nr = r & n\n{0}Loop While n < 3", "123b")]
    [InlineData("Do\nn = n + 1\nr = r & n\n{0}Loop Until n = 2", "12b")]
    [InlineData("Do While n < 3\nn = n + 1\nr = r & n\n{0}Loop", "123b")]
    [InlineData("While n < 3\nn = n + 1\nr = r & n\n{0}Wend", "123b")]
    public async Task It_can_be_jumped_to_from_above_its_block(string lines, string expected)
    {
        foreach (var above in new[] { "10\n", "10: ", "10\nSkip: " })
            await Lands("GoTo 10\n" + lines + "\nr = r & \"b\"", above, expected);
        await Lands("GoTo Skip\n" + lines + "\nr = r & \"b\"", "10\nSkip: ", expected);
    }

    // Nothing else in the body.
    [Theory]
    [InlineData("If n = 0 Then\n{0}End If")]
    [InlineData("If n = 0 Then\n{0}Else\nr = \"else\"\nEnd If")]
    [InlineData("If n = 1 Then\nr = \"a\"\nElse\n{0}End If")]
    [InlineData("For g = 1 To 3\n{0}Next")]
    [InlineData("Do While n < 3\nn = n + 1\nWith o\n{0}End With\nLoop")]
    [InlineData("Select Case n\nCase 0\n{0}Case 2\nr = \"two\"\nEnd Select")]
    public async Task It_can_be_all_there_is(string lines)
    {
        foreach (var above in new[] { "10\n", "10 ", "10: ", "Skip: ", "10 Skip: ", "10\nSkip: " })
            await Lands(lines + "\nr = r & \"b\"", above, "b");
    }

    [Theory]
    [InlineData("10 n = 0\nIf n = 0 Then\nn = 0\n20\nEnd If\nn = 1 / n", "20")]
    [InlineData("10 n = 0\nIf n = 0 Then\nn = 0\n20: End If\nn = 1 / n", "20")]
    [InlineData("10 n = 0\nIf n = 0 Then\nn = 0\n20 End If\nn = 1 / n", "20")]
    [InlineData("10 n = 0\nFor g = 1 To 1\nn = 0\n20\nNext\nn = 1 / n", "20")]
    [InlineData("3 n = 0\nDo\nn = n + 1\n17\nLoop While 1 / (2 - n) > -5", "17")]
    [InlineData("3 n = 0\nDo\nn = n + 1\n87: Loop While 1 / (2 - n) > -5", "87")]
    [InlineData("3 n = 0\nDo\nn = n + 1\n17\n87: Loop While 1 / (2 - n) > -5", "87")]
    [InlineData("3 n = 0\nDo\nn = n + 1\n17\nSkip: Loop While 1 / (2 - n) > -5", "17")]
    [InlineData("3 n = 0\nDo\nn = n + 1\nLoop While 1 / (2 - n) > -5", "3")]
    [InlineData("3 n = 0\nIf n = 1 Then\nr = \"a\"\n88: ElseIf 1 / n > 0 Then\nr = \"b\"\nEnd If", "88")]
    [InlineData("3 n = 0\nIf n = 1 Then\nr = \"a\"\n18\nElseIf 1 / n > 0 Then\nr = \"b\"\nEnd If", "18")]
    public async Task Erl_gives_it(string lines, string expected)
    {
        await Go($"On Error GoTo Bad\n{lines}\nExit Sub\nBad:\nr = CStr(Erl)");

        AssertDebugLog([new Vb6Value(expected)]);
    }
}
