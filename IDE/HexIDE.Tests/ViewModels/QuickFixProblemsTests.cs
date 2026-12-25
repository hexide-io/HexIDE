using HexIDE.Forms.ViewModels;
using HexIDE.Lsp.Messages;

namespace HexIDE.Tests.ViewModels;

/// <summary>Which problems a place's quick fixes are for: those under the caret, or else the nearest on its line.</summary>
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
    [InlineData(4, "first")]
    [InlineData(7, "first")]
    [InlineData(21, "second")]
    [InlineData(23, "second,in second")]
    [InlineData(40, "point")]
    // Not under one: the nearest on the line, and what shares a place with it.
    [InlineData(0, "first")]
    [InlineData(8, "first")]
    [InlineData(18, "second,in second")]
    [InlineData(27, "second,in second")]
    [InlineData(39, "point")]
    [InlineData(99, "point")]
    public void Those_under_the_caret_or_else_the_nearest_on_its_line(int character, string expected) =>
        string.Join(",", QuickFixProblems.At(Line5, new Position(5, character)).Select(p => p.Message)).Should().Be(expected);

    [Theory]
    [InlineData(2, 9, "")]
    [InlineData(3, 1, "long")]      // before it on its first line
    [InlineData(4, 50, "long")]     // a line in the middle is all of it
    [InlineData(5, 9, "long")]      // after it on its last line
    [InlineData(6, 0, "")]
    public void One_that_goes_over_several_lines_is_on_each(int line, int character, string expected) =>
        string.Join(",", QuickFixProblems.At([Problem("long", 3, 4, 5, 6)], new Position(line, character)).Select(p => p.Message)).Should().Be(expected);

    [Fact]
    public void One_that_ends_with_the_line_before_isn_t_on_this_one() =>
        QuickFixProblems.At([Problem("line 4", 4, 2, 5, 0)], new Position(5, 3)).Should().BeEmpty();
}
