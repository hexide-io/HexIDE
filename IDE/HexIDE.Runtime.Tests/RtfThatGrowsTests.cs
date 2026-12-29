using HexIDE.Runtime.RichText;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A form can come from anybody, and its RichTextBox's text is read as it runs or is previewed. A small one must neither take all the memory nor keep HexIDE busy for minutes (#9220).
/// What only such a text has is refused by name, and never cut short.
/// </summary>
public class RtfThatGrowsTests
{
    private const string Row = @"\trowd", Link = @"{\field{\*\fldinst HYPERLINK ""b""}{\fldrslt a";

    private static string Times(string part, int count) => string.Concat(Enumerable.Repeat(part, count));

    private static string Table(int cells, int rows) => @"{\rtf1" + Row + Times(@"\cellx1", cells) + @"\intbl" + Times(@"\row", rows) + "}";

    private static string Links(int deep) => @"{\rtf1 " + Times(Link, deep) + Times("}}", deep) + "}";

    // Each about as long as `letters`, and of a shape that took four times as much for twice the length.
    private static string Shape(string name, int letters) => name switch
    {
        "before a list's number" => @"{\rtf1{\*\pn\pnlvlbody{\pntxtb " + Times("(", letters) + "}}x}",
        "after a list's number" => @"{\rtf1{\*\pn\pnlvlbody{\pntxta " + Times(")", letters) + "}}x}",
        "lists that ask about one number" => @"{\rtf1{\pntext " + Times("1", letters / 2) + "}" + Times(@"{\*\pn\pnlvlbody}", letters / 32) + "x}",
        "lists with one text round a number" => @"{\rtf1{\pntext " + Times("(", letters / 2) + "1}" + Times(@"{\*\pn\pnlvlbody}", letters / 32) + "x}",
        "links beside each other" => @"{\rtf1 " + Times(Link + "}}", letters / 44) + "}",
        "groups in each other" => @"{\rtf1 " + Times("{a", letters / 3) + Times("}", letters / 3) + "}",
        "rows with their own cells" => @"{\rtf1" + Times(Row + @"\cellx1\cellx2\intbl a\cell b\cell\row", letters / 40) + "}",
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    // By what's allocated and not by the clock, which a busy machine would fail.
    [Theory]
    [InlineData("before a list's number")]
    [InlineData("after a list's number")]
    [InlineData("lists that ask about one number")]
    [InlineData("lists with one text round a number")]
    [InlineData("links beside each other")]
    [InlineData("groups in each other")]
    [InlineData("rows with their own cells")]
    public void Reading_takes_about_as_much_as_the_text_is_long(string shape)
    {
        Read(Shape(shape, 1000));   // what's made once
        var (one, four) = (Read(Shape(shape, 50_000)), Read(Shape(shape, 200_000)));

        // Four times the text would take 16 times as much if each letter took the whole text again.
        four.Should().BeLessThan(one * 7);

        static long Read(string source)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            RtfDocument.Read(source, saved: true);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [Fact]
    public void Fields_can_be_a_hundred_deep()
    {
        RtfDocument.Read(Links(RtfReader.MostFields), saved: true).Text.Should().StartWith("aaa").And.EndWith("<b>");
    }

    public static TheoryData<string, string> Refused => new()
    {
        { Table(RtfReader.MostCells, RtfReader.MostFilledIn / RtfReader.MostCells + 1), "more than 100000 empty table cells" },
        { Links(RtfReader.MostFields + 1), "fields more than 100 deep" },
    };

    [Theory]
    [MemberData(nameof(Refused), DisableDiscoveryEnumeration = true)]
    public void What_only_grows_is_refused_by_name(string source, string reason)
    {
        var read = () => RtfDocument.Read(source, saved: true);
        var pasted = () => RtfDocument.ReadSelection(source, new());

        read.Should().Throw<NotImplementedException>().WithMessage($"*{reason}*#9220*");
        pasted.Should().Throw<NotImplementedException>().WithMessage($"*{reason}*#9220*");
    }

    // The limit is for what the text leaves out. Cells that have a text, or say that they're empty, are as many as anybody writes.
    [Fact]
    public void Cells_that_are_written_out_have_no_limit()
    {
        var row = Row + Times(@"\cellx1", RtfReader.MostCells) + @"\intbl" + Times(@"\cell", RtfReader.MostCells) + @"\row";

        RtfDocument.Read(@"{\rtf1" + Times(row, RtfReader.MostFilledIn / RtfReader.MostCells + 1) + "}", saved: true).Text.Count(letter => letter == '\t').Should().BeGreaterThan(RtfReader.MostFilledIn);
    }
}
