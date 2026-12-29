using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The 15 digits VB6 writes of a Double, which it rounds to 17 or 18 first (#8988): the oracle's "A Double becomes text by way of 17 or 18 digits".
/// </summary>
public class DoubleAsTextTests : BaseVBTestFixture
{
    [Fact]
    public void Each_measured_Double_is_written_as_VB6_writes_it()
    {
        var rows = File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "DoublesAsText", "rows.txt"))
            .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split(' ')).ToArray();
        rows.Length.Should().BeGreaterThan(1000);

        var wrong = new List<string>();
        foreach (var row in rows)
        {
            var value = BitConverter.Int64BitsToDouble(long.Parse(row[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            foreach (var (sign, text) in new[] { (1, row[1]), (-1, "-" + row[1]) })
                if (VbDisplay.ToText(new Vb6Value(sign * value), CultureInfo.InvariantCulture) is var got && got != text)
                    wrong.Add($"{row[0]}: {text} in VB6, {got} here");
        }

        string.Join("\n", wrong).Should().BeEmpty();
    }

    // As Get can read one from a file.
    [Theory]
    [InlineData(0x7FF0000000000000, "1.#INF")]
    [InlineData(unchecked((long)0xFFF0000000000000), "-1.#INF")]
    [InlineData(0x7FF8000000000000, "1.#QNAN")]
    [InlineData(unchecked((long)0xFFF8000000000000), "-1.#IND")]
    public async Task One_without_digits(long bits, string expected)
    {
        var path = Path.Join(Path.GetTempPath(), Path.GetRandomFileName());
        await File.WriteAllBytesAsync(path, BitConverter.GetBytes(bits), TestContext.Current.CancellationToken);
        try
        {
            await Run($"Dim d As Double\nOpen \"{path}\" For Binary As #1\nGet #1, , d\nClose #1\n"
                + "Debug.Print CStr(d)\nDebug.Print d & \"\"\nDebug.Print Format$(d)\nDebug.Print Format$(d, \"General Number\")\nDebug.Print Str$(d)"
                + (expected == "1.#QNAN" ? "" : "\nDebug.Print Format$(d, \"0.00\")\nDebug.Print Format$(d, \"Standard\")\nDebug.Print FormatNumber(d, 2)"));
        }
        finally { File.Delete(path); }

        var signed = expected[0] == '-' ? expected : " " + expected;
        debug.Select(value => (string)value.Value!).Should().Equal(
            [expected, expected, expected, expected, signed, .. expected == "1.#QNAN" ? [] : Enumerable.Repeat(expected, 3)]);
        var value = new Vb6Value(BitConverter.Int64BitsToDouble(bits));
        VbPrint.ItemText(value).Should().Be(signed + " ");
        VbWrite.ItemText(value).Should().Be(expected);
        // Not measured.
        ((Action)(() => VbWrite.ItemText(new Vb6Value(float.PositiveInfinity)))).Should().Throw<NotImplementedException>();
    }

    [Fact]
    public void A_Single_is_rounded_once()
    {
        foreach (var line in File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "DoublesAsText", "singles.txt")).Where(line => line[0] != '#'))
            VbDisplay.ToText(new Vb6Value(BitConverter.Int32BitsToSingle(int.Parse(line[..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture))), CultureInfo.InvariantCulture)
                .Should().Be(line[9..], line[..8]);
    }

    // The other ways to text start from the same digits, and CDec from the Double itself.
    [Fact]
    public async Task Every_way_to_text_has_the_same_digits()
    {
        var rows = File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "DoublesAsText", "ways.txt"))
            .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray();
        var program = new System.Text.StringBuilder("""
            Dim d As Double, v As Variant, s As String

            Function F(ByVal d As Double) As String
                F = d
            End Function

            Function Dec(ByVal d As Double) As String
                On Error Resume Next
                Dec = CDec(d) & ""
                If Err.Number Then Dec = "error " & Err.Number
            End Function

            """);
        foreach (var row in rows)
        {
            var value = BitConverter.Int64BitsToDouble(long.Parse(row[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            program.Append($"d = {value.ToString("E16", CultureInfo.InvariantCulture)}#: v = d: s = d\n");
            foreach (var text in (string[])["CStr(d)", "d & \"\"", "s", "CStr(v)", "v & \"\"", "Join(Array(d), \"\")", "F(d)", "Format$(d)", "Format$(d, \"General Number\")",
                         "Str$(d)", "Str(d)", "Format$(d, \"0.0000000000000000\")", "Format$(d, \"Standard\")", "Dec(d)", "FormatNumber(d, 14)"])
                program.Append($"Debug.Print {text}\n");
        }

        using (VbLocale.Use(CultureInfo.GetCultureInfo("en-GB")))
            await Run(program.ToString());

        debug.Select(value => (string)value.Value!).Should().Equal(rows.SelectMany(row => Enumerable.Repeat(row[1], 9).Concat([row[2], row[2], row[5], row[6], row[7], row[8]])));
        foreach (var row in rows)
        {
            var value = new Vb6Value(BitConverter.Int64BitsToDouble(long.Parse(row[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
            VbPrint.ItemText(value).Should().Be(row[3]);
            VbWrite.ItemText(value).Should().Be(row[4]);
        }
    }

    // Where people see it: the difference of two prices (measured, hexide-read's probe).
    [Theory]
    [InlineData("7.42 - 7.98", "-0.560000000000001")]
    [InlineData("4.84 - 5.4", "-0.560000000000001")]
    [InlineData("5.33 - 4.52", "0.810000000000001")]
    [InlineData("7.36 - 7.05", "0.310000000000001")]
    [InlineData("5 / 1.1", "4.54545454545455")]
    [InlineData("15 / 31", "0.483870967741936")]
    [InlineData("60 / 13", "4.61538461538462")]
    [InlineData("94 / 11", "8.54545454545455")]
    [InlineData("88 / 31", "2.83870967741936")]
    public async Task The_last_digit(string sum, string expected)
    {
        await Run($"Dim s As String\ns = {sum}\nDebug.Print CStr({sum})\nDebug.Print {sum} & \"\"\nDebug.Print s");

        AssertDebugLog([new Vb6Value(expected), new Vb6Value(expected), new Vb6Value(expected)]);
    }
}
