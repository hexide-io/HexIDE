using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// What VB6 gives, to the last bit, for a Currency times or over another type's value, and for a Date plus or minus one (#8138). It takes the
/// exact amount and rounds once, or it goes by the two Doubles, and which of them depends on the types and on whether a Variant holds either.
/// </summary>
public class CurrencyArithmeticTests : BaseVBTestFixture
{
    private static readonly string[][] Rows = [.. File
        .ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "CurrencyArithmetic", "rows.txt"))
        .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t'))];

    private static readonly string[] Held = ["both typed", "both in Variants", "the first typed", "the second typed"];

    private static Vb6Value ValueOf(string type, string text) => type switch
    {
        "Integer" => new Vb6Value(int.Parse(text, CultureInfo.InvariantCulture)),
        "Long" => new Vb6Value(long.Parse(text, CultureInfo.InvariantCulture)),
        "Byte" => new Vb6Value(byte.Parse(text, CultureInfo.InvariantCulture)),
        "Boolean" => new Vb6Value(text == "True"),
        "Single" => new Vb6Value(float.Parse(text, CultureInfo.InvariantCulture)),
        "Double" => new Vb6Value(double.Parse(text, CultureInfo.InvariantCulture)),
        "Currency" => Vb6Value.NewCurrency(decimal.Parse(text, CultureInfo.InvariantCulture)),
        "String" => new Vb6Value(text),
        _ => VbNumeric.CoerceOnStore(new Vb6Value(double.Parse(text, CultureInfo.InvariantCulture)), Vb6Value.ValueType.Date, null),
    };

    private static string Bits(Vb6Value value) => BitConverter.DoubleToInt64Bits(value.Value is VbDate date ? date.Serial : Convert.ToDouble(value.Value,
        CultureInfo.InvariantCulture)).ToString("X16", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("/", 408)]
    [InlineData("*", 192)]
    [InlineData("+", 48)]
    [InlineData("-", 48)]
    public void Every_result_has_VB6s_last_bit(string op, int count)
    {
        var wrong = new List<string>();
        var rows = Rows.Where(row => row[0] == op).ToArray();
        rows.Should().HaveCount(count);
        foreach (var row in rows)
        {
            Vb6Value other = ValueOf(row[1], row[2]), currency = ValueOf("Currency", row[3]);
            var (first, second) = row[4] == "Currency first" ? (currency, other) : (other, currency);
            var held = new[] { (first.AsFixedType(), second.AsFixedType()), (first.AsVariant(), second.AsVariant()),
                (first.AsFixedType(), second.AsVariant()), (first.AsVariant(), second.AsFixedType()) };
            for (var n = 0; n < held.Length; n++)
            {
                var (l, r) = held[n];
                var got = Bits(op switch
                {
                    "/" => VbNumeric.RealDivide(l, r, null), "*" => VbNumeric.Mul(l, r, null), "+" => VbNumeric.Add(l, r, null), _ => VbNumeric.Sub(l, r, null),
                });
                if (got != row[5 + n])
                    wrong.Add($"{row[1]} {row[2]} {op} {row[3]}, {row[4]}, {Held[n]}: {row[5 + n]} in VB6, {got} here");
            }
        }

        string.Join("\n", wrong).Should().BeEmpty();
    }

    // The same in a program: as it stands, with typed variables and with Variants. And over nothing at all.
    [Theory]
    [InlineData("256 / CCur(1.2345)", "207.371405427298")]
    [InlineData("n / c", "207.371405427298")]
    [InlineData("v / w", "207.371405427299")]
    [InlineData("5 / CCur(1.1)", "4.54545454545455")]
    [InlineData("0 / c", "0")]
    [InlineData("c / d", "0.00823")]
    public async Task A_quotient_beside_a_Currency(string expression, string expected)
    {
        await Run($"Dim n As Integer, c As Currency, d As Double, v, w\nn = 256: c = 1.2345: d = 150: v = n: w = c\nDebug.Print CStr({expression})");

        AssertDebugLog([new Vb6Value(expected)]);
    }
}
