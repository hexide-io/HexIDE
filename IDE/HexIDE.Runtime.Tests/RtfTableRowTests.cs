using HexIDE.Runtime.RichText;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Which cells a table's row has in VB6's RichTextBox, and what's a line's end or a space in it (#9220). SP6, native and p-code alike, 2026-12-29. A row has as many cells as
/// <c>\cellx</c> names up to there, at most 32, and what's beyond them loses its tab and never its text. The reader was compared with 11,402 of VB6's answers, most of them to
/// table words put together at random. Here is the shortest text for each rule.
/// </summary>
public class RtfTableRowTests
{
    private const string Two = @"\trowd\cellx1\cellx2", Three = Two + @"\cellx3", In = @"\pard\intbl ";

    private static string Times(string part, int count) => string.Concat(Enumerable.Repeat(part, count));

    private static string Named(int cells) => @"\trowd" + Times(@"\cellx100", cells) + In;

    // ~ is a tab, ¶ a line's end.
    private static void Reads(string rtf, string text)
    {
        foreach (var saved in new[] { true, false })
            RtfDocument.Read(@"{\rtf1\ansi{\fonttbl{\f0 Arial;}}\f0 " + rtf + "}", saved: saved).Text.Replace("\r\n", "¶").Replace('\t', '~').Should().Be(text, $"{rtf}, saved: {saved}");
    }

    [Theory]
    // More written than named.
    [InlineData(Two + In + @"a\cell b\cell c\cell \row ", "a~b~c¶")]
    [InlineData(Two + In + @"a\cell b\cell \cell \cell \row ", "a~b~¶")]
    [InlineData(Two + In + @"a\cell b\cell c\par d\cell \row ", "a~b~c d¶")]
    [InlineData(Two + In + @"a\cell b\cell c\cell \pard x", "a~b~cx")]
    // Named again, or late.
    [InlineData(Two + In + @"a\cell b\cell " + Three + @"\row ", "a~b~~¶")]
    [InlineData(Two + In + @"a\cell b\cell " + Three + @" c\cell \row ", "a~b~c~¶")]
    [InlineData(Three + In + @"a\cell b\cell " + Two + @" c\cell \row ", "a~b~c¶")]
    [InlineData(@"\trowd\cellx1" + In + @"a\cell \cellx2 b\cell \row ", "a~b~¶")]
    [InlineData(@"\trowd" + In + @"a\cell \cellx1 b\cell \row ", "ab~¶")]
    [InlineData(In + @"a\cell b\cell " + Two + @"\row ", "ab~~¶")]
    // The next row has the cells of the one before it, unless it names its own.
    [InlineData(Two + In + @"a\cell b\cell \row " + In + @"c\cell d\cell e\cell \row ", "a~b~¶c~d~e¶")]
    [InlineData(Two + In + @"a\cell b\cell \row " + Three + In + @"c\cell d\cell e\cell \row ", "a~b~¶c~d~e~¶")]
    [InlineData(Two + In + @"a\cell b\cell \row \pard x\cell y", "a~b~¶xy")]
    // Once it has begun without a \trowd, it has theirs whatever it names. What's named behind its last \cell counts again.
    [InlineData(Three + In + @"a\cell \row b\cellx9\cell \row ", "a~~~¶b~~~¶")]
    [InlineData(Three + In + @"a\cell \row b\cellx9\row ", "a~~~¶b~~~~¶")]
    [InlineData(Three + In + @"a\cell \row b\cell \cellx9\row ", "a~~~¶b~~~~¶")]
    [InlineData(Three + In + @"a\cell \row \trowd b\cellx9\cell \row ", "a~~~¶b~¶")]
    [InlineData(Three + In + @"a\cell \row \pard\par\pard\intbl b\cellx9\cell \row ", "a~~~¶¶b~~~¶")]
    // A row that ended outside the table is none to go back to.
    [InlineData(Two + In + @"a\cell b\cell {\pard \row }\cellx900\cellx1000\cell a\row ", "a~b~¶~a~~~¶")]
    // A line outside the table forgets what's named, and not what has been written.
    [InlineData(Two + In + @"a\cell b\cell \row \pard c\par \pard\intbl d\row ", "a~b~¶c¶d")]
    [InlineData(Two + In + @"a\cell b\cell \row \pard\intbl c\par \row ", "a~b~¶c ~~¶")]
    [InlineData(@"\cellx200a\par \cellx300\row ", "a¶~")]
    [InlineData(Two + In + @"a\cell \pard\par\cellx1\cell b\intbl\cell c", "a~¶bc")]
    // Outside the table, and behind a row without a cell until the next \intbl, a row's end is a line's end. The last one isn't in the text.
    [InlineData(Two + In + @"a\cell b\cell \row ", "a~b~¶")]
    [InlineData(Two + In + @"a\cell b\cell \pard\row ", "a~b~")]
    [InlineData(Two + In + @"a\cell b\cell \pard\row c", "a~b~¶c")]
    [InlineData(Two + In + @"a\cell b\cell \pard\par\row ", "a~b~¶")]
    [InlineData(@"\trowd" + In + @"a\row b\cellx1\row ", "a¶b~")]
    [InlineData(@"\trowd" + In + @"a\row \intbl b\cellx1\row ", "a¶b~¶")]
    [InlineData(@"\pard\intbl \trowd\par a{\row {\cellx200\row }}", " a¶~")]
    // Without a cell a row's end is a line's end.
    [InlineData(@"\trowd" + In + @"a\cell b\cell \row ", "ab")]
    [InlineData(@"\trowd" + In + @"a\cell b\cell \row c", "ab¶c")]
    [InlineData(@"\pard a\row b", "a¶b")]
    [InlineData(@"\trowd\pard a\row b\row ", "a¶b")]
    [InlineData(@"\trowd" + In + @"a\row\row ", "a¶")]
    [InlineData(Two + In + @"a\cell b\cell \trowd \row " + In + @"c\cell d\cell \row ", "a~b~¶cd")]
    [InlineData(Two + In + @"a\cell b\cell \row\trowd\row ", "a~b~¶")]
    [InlineData(Two + In + @"a\cell b\cell \row\trowd\row c", "a~b~¶¶c")]
    // A tab and a line's end are spaces, by \intbl alone. A tab as a code stays one.
    [InlineData(Two + In + @"a\tab b\cell c\cell \row ", "a b~c~¶")]
    [InlineData(In + @"a\tab b", "a b")]
    [InlineData(In + @"a\par b", "a b")]
    [InlineData(Two + @"\pard a\tab b\cell c", "a~bc")]
    [InlineData(Two + @"\pard a\par b", "a¶b")]
    [InlineData(Two + In + @"a\cell b\cell \row \pard c\tab d", "a~b~¶c~d")]
    [InlineData(Two + In + @"a\'09b\cell c\cell \row ", "a~b~c~¶")]
    [InlineData(Two + In + @"a\u9 ?b\cell c\cell \row ", "a~b~c~¶")]
    public void A_row_has_the_cells_that_are_named(string rtf, string text) => Reads(rtf, text);

    [Theory]
    [InlineData(31, 64)]
    [InlineData(32, 66)]
    [InlineData(33, 67)]
    [InlineData(64, 98)]
    [InlineData(200, 234)]
    [InlineData(2000, 2034)]
    public void A_row_has_32_cells_at_most_and_keeps_all_its_text(int cells, int length)
    {
        var tabs = Math.Min(cells, 32);
        var text = Times("a~", tabs) + Times("a", cells - tabs) + "¶";
        (text.Length + 1).Should().Be(length, "that's VB6's Len");

        Reads(Named(cells) + Times(@"a\cell ", cells) + @"\row ", text);
        Reads(Named(cells) + Times(@"\cell ", cells) + @"\row ", Times("~", tabs) + "¶");
        Reads(Named(cells) + @"\row ", Times("~", tabs) + "¶");
        // And the row behind it has its own.
        Reads(Named(cells) + Times(@"a\cell ", cells) + @"\row " + Three + In + @"b\cell c\cell d\cell \row ", text + "b~c~d~¶");
    }
}
