using HexIDE.Debugging;

namespace HexIDE.Tests.Debugging;

/// <summary>What Quick Watch looks at with nothing selected (#8481). The | marks the caret.</summary>
public class WatchedNameTests
{
    [Theory]
    // VB6's: the word the caret is in or beside, in a string or a comment as well, and nothing on a blank line. Measured:
    // docs/vb6-fidelity-oracle/a-watch-and-its-context.md, "What Quick Watch looks at".
    [InlineData("    |c.Amount = 1", "c")]
    [InlineData("    a|(2) = 1", "a")]
    [InlineData("    a(|2) = 1", "2")]
    [InlineData("    n| = 1", "n")]
    [InlineData("    s = \"|word here\"", "word")]
    [InlineData("    ' |n zz", "n")]
    [InlineData("    |For n = 1 To 2", "For")]
    [InlineData("n = 1\n|\nn = 2", null)]
    [InlineData("n |= 1", null)]
    [InlineData("|", null)]
    // HexIDE's own: a member comes with what it belongs to, where VB6 takes the member's name alone.
    [InlineData("    c.A|mount = 1", "c.Amount")]
    [InlineData("x = mItems(i).|Price * 2", "mItems(i).Price")]
    [InlineData("x = mItems(|i).Price * 2", "i")]
    [InlineData("x = m|Items(i).Price * 2", "mItems")]
    [InlineData("x = a.b(c(1), \")\").d|", "a.b(c(1), \")\").d")]
    [InlineData("x = a(1)(2).d|", "a(1)(2).d")]
    [InlineData("x = rs!Na|me", "rs!Name")]
    [InlineData("x = 1.|5", "1.5")]
    [InlineData("With p\n    .|X = 1", ".X")]
    [InlineData("x = 1)\n.|X", ".X")]
    public void The_name_at_the_caret(string text, string? expected)
        => WatchedName.At(text.Replace("|", ""), text.IndexOf('|')).Should().Be(expected);

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void A_caret_off_the_text_has_none(int offset) => WatchedName.At("abc", offset).Should().BeNull();

    [Fact]
    public void Brackets_that_do_not_match_leave_the_member_alone()
        => WatchedName.At("x = 1).Price", 8).Should().Be("Price");
}
