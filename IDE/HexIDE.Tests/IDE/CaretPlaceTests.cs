using HexIDE.IDE;

namespace HexIDE.Tests.IDE;

public class CaretPlaceTests
{
    // The caret is the bar in each text.
    [Theory]
    [InlineData("a|b\r\nc\r\n", "a|b\r\nc\r\nd\r\n")]                            // a line added below
    [InlineData("a\r\nb\r\n    De|bug\r\n", "a\r\nnew\r\nb\r\n    De|bug\r\n")]     // above: it moves with its text
    [InlineData("a\r\nb\r\nc\r\nd|\r\n", "a\r\nd|\r\n")]                          // two lines above are gone
    [InlineData("a\r\nPrint 1|23\r\nb\r\n", "a\r\nPrint 4|56\r\nb\r\n")]           // in the line that changed
    [InlineData("a\r\na long lin|e\r\nb\r\n", "a\r\nshort|\r\nb\r\n")]             // which is shorter now
    [InlineData("a\r\nb1\r\nb2\r\nb|3\r\nc\r\n", "a\r\nB|1\r\nc\r\n")]            // three changed lines are one
    [InlineData("a\r\nb\r\n|", "x\r\ny\r\nz\r\n|")]                                // the end stays the end
    [InlineData("a\r\n|b\r\n", "|")]
    [InlineData("|", "a\r\nb\r\n|")]
    [InlineData("a\nb\n  c|\n", "a\nnew\nb\n  c|\n")]                                // lines that end in LF
    [InlineData("same\r\nsa|me\r\nsame\r\n", "same\r\nsa|me\r\nsame\r\nsame\r\n")]
    public void It_stays_with_its_text(string before, string after)
    {
        var offset = before.IndexOf('|');

        CaretPlace.In(before.Remove(offset, 1), after.Replace("|", ""), offset).Should().Be(after.IndexOf('|'));
    }

    [Fact]
    public void It_is_always_somewhere_in_the_new_text()
    {
        string[] texts = ["", "\n", "\r\n", "a", "a\r\n", "a\r\nb", "\r\n\r\nb\r\n", "b\na\nb\n", "a\r\nb\r\na\r\nb\r\n"];
        foreach (var before in texts)
            foreach (var after in texts)
                for (var offset = -1; offset <= before.Length + 1; offset++)
                    CaretPlace.In(before, after, offset).Should().BeInRange(0, after.Length, $"'{before}' at {offset} in '{after}'");
    }
}
