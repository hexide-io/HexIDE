using HexIDE.Forms.ViewModels;
using HexIDE.Lsp.Messages;

namespace HexIDE.Tests.ViewModels;

/// <summary>Which problems a place's quick fixes can be for: those on the caret's line, the nearest first.</summary>
public class QuickFixProblemsTests
{
    private static Diagnostic Problem(string message, int startLine, int start, int endLine, int end) =>
        new(new(new(startLine, start), new(endLine, end)), message);

    private static readonly Diagnostic[] Line5 =
    [
        Problem("first", 5, 4, 5, 8), Problem("second", 5, 20, 5, 26), Problem("in second", 5, 22, 5, 24), Problem("point", 5, 40, 5, 40),
        Problem("above", 4, 0, 4, 30), Problem("below", 6, 0, 6, 30),
    ];

    [Theory]
    [InlineData(4, "first,second,in second,point")]
    [InlineData(21, "second,in second,first,point")]
    [InlineData(23, "second,in second,first,point")]
    [InlineData(40, "point,second,in second,first")]
    [InlineData(0, "first,second,in second,point")]
    [InlineData(8, "first,second,in second,point")]
    [InlineData(18, "second,in second,first,point")]
    [InlineData(39, "point,second,in second,first")]
    [InlineData(99, "point,second,in second,first")]
    public void Those_on_the_carets_line_the_nearest_first(int character, string expected) =>
        string.Join(",", QuickFixProblems.OnLineOf(new Position(5, character), Line5).Select(p => p.Message)).Should().Be(expected);

    [Theory]
    [InlineData(2, 9, "")]
    [InlineData(3, 1, "long")]      // before it on its first line
    [InlineData(4, 50, "long")]     // a line in the middle is all of it
    [InlineData(5, 9, "long")]      // after it on its last line
    [InlineData(6, 0, "")]
    public void One_that_goes_over_several_lines_is_on_each(int line, int character, string expected) =>
        string.Join(",", QuickFixProblems.OnLineOf(new Position(line, character), [Problem("long", 3, 4, 5, 6)]).Select(p => p.Message)).Should().Be(expected);

    [Fact]
    public void One_that_ends_with_the_line_before_isn_t_on_this_one() =>
        QuickFixProblems.OnLineOf(new Position(5, 3), [Problem("line 4", 4, 2, 5, 0)]).Should().BeEmpty();
}
