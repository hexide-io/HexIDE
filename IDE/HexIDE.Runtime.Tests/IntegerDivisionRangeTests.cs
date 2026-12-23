using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Interpreter.ConditionalCompilation;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// What <c>\</c> and <c>Mod</c> do with a value past a Long, and a Decimal's negative (#7972). The cells are vb6.exe's,
/// native and p-code, and p-code's where the two differ. A LongLong isn't a VB6 type, so its cells only pin what HexIDE did.
/// </summary>
public class IntegerDivisionRangeTests : BaseVBTestFixture
{
    private void Use64BitProject() => Compilation = CompilationConstants.ForProject(
        new ProjectDefinition(VBProjectType.EXE, "Test") { VbaBitness = VbaBitness.Bit64 });

    private const string Declarations =
        "    Dim v As Variant, a As Variant, b As Variant\r\n" +
        "    Dim i As Integer, j As Integer, l As Long, y As Byte, z As Byte, d As Double, c As Currency, s As String\r\n" +
        "    Dim t As Date, f As Boolean, g As Boolean\r\n";

    // The statement leaves its result in v, or leaves v Empty when it raises.
    private async Task<string> Cell(string statement)
    {
        await Run("Sub P()\r\n    On Error Resume Next\r\n" + Declarations + "    " + statement + "\r\n" +
                  "    Debug.Print TypeName(v) & \" \" & v & \" Err \" & Err.Number\r\nEnd Sub\r\nP\r\n");
        return (string)debug[^1].Value!;
    }

    public static IEnumerable<object[]> OperandsPastALong()
    {
        // Each value as written, and whether it fits once rounded half to even.
        (string Value, bool Fits)[] values =
        [
            ("2147483647.4", true), ("2147483647.5", false), ("2147483648", false), ("9000000000", false),
            ("-2147483648.4", true), ("-2147483648.5", true), ("-2147483649", false),
        ];
        string[] holders =
        [
            "a = CDbl({0})", "d = {0}: a = d", "a = CCur({0})", "a = CDec(\"{0}\")", "a = \"{0}\"",
        ];
        foreach (var (value, fits) in values)
        foreach (var holder in holders)
            yield return [string.Format(holder, value), fits];
    }

    [Theory]
    [MemberData(nameof(OperandsPastALong))]
    public async Task An_operand_that_does_not_fit_a_Long_is_6_on_either_side(string setup, bool fits)
    {
        foreach (var expression in new[] { @"a \ 7", @"7 \ a", "a Mod 7", "7 Mod a" })
        {
            var cell = await Cell($"{setup}: v = {expression}");
            if (fits)
                cell.Should().StartWith("Long ", expression).And.EndWith(" Err 0", expression);
            else
                cell.Should().Be("Empty  Err 6", expression);
        }
    }

    [Theory]
    [InlineData(@"d = 9000000000#: v = d \ 7", "Empty  Err 6")]
    [InlineData(@"c = 9000000000@: v = c \ 7", "Empty  Err 6")]
    [InlineData("s = \"9000000000\": v = s Mod 7", "Empty  Err 6")]
    [InlineData("v = 1E30 Mod 3", "Empty  Err 6")]
    [InlineData(@"v = 1E30 \ 1", "Empty  Err 6")]
    [InlineData(@"v = 2147483647.4 \ 7", "Long 306783378 Err 0")]
    [InlineData("v = 2147483647.4 Mod 7", "Long 1 Err 0")]
    [InlineData("v = -2147483648# Mod 7", "Long -2 Err 0")]
    public async Task Typed_operands_and_the_values_that_fit(string statement, string expected) =>
        (await Cell(statement)).Should().Be(expected);

    [Theory]
    [InlineData(@"v = 2147483648# \ 0", 6)]
    [InlineData("v = 2147483648# Mod 0", 6)]
    [InlineData(@"v = 0 \ 2147483648#", 6)]
    [InlineData("v = 0 Mod 2147483648#", 6)]
    [InlineData(@"v = 2147483647# \ 0", 11)]
    [InlineData("v = 2147483647# Mod 0", 11)]
    public async Task Overflow_comes_before_division_by_zero(string statement, int error) =>
        (await Cell(statement)).Should().Be($"Empty  Err {error}");

    [Theory]
    [InlineData(@"l = &H80000000: v = l \ -1", "Empty  Err 6")]
    [InlineData("l = &H80000000: v = l Mod -1", "Empty  Err 6")]
    [InlineData(@"l = &H80000000: v = l \ -1#", "Empty  Err 6")]
    [InlineData("l = &H80000000: v = l Mod -1#", "Empty  Err 6")]
    [InlineData(@"a = &H80000000: v = a \ -1", "Empty  Err 6")]
    [InlineData("a = &H80000000: v = a Mod -1", "Long 0 Err 0")]
    [InlineData(@"a = &H80000000: v = a \ -1#", "Empty  Err 6")]
    [InlineData("a = &H80000000: v = a Mod -1#", "Long 0 Err 0")]
    [InlineData(@"i = -32768: v = i \ -1", "Empty  Err 6")]
    [InlineData("i = -32768: v = i Mod -1", "Empty  Err 6")]
    [InlineData(@"a = CInt(-32768): b = CInt(-1): v = a \ b", "Long 32768 Err 0")]
    [InlineData(@"a = &H80000000: b = CLng(-1): v = a \ b", "Empty  Err 6")]
    public async Task The_smallest_value_and_minus_one(string statement, string expected) =>
        (await Cell(statement)).Should().Be(expected);

    // The quotient of a computed Double is a typed Long, so what's done with it next can still overflow.
    // Reasoned from the measured rows for a Long times a Long, not measured itself.
    [Theory]
    [InlineData(@"d = 50000: v = ((d * 2) \ 1) * 100000", "Empty  Err 6")]
    [InlineData(@"a = CDbl(50000): v = ((a * 2) \ 1) * 100000", "Double 10000000000 Err 0")]
    public async Task A_quotient_is_as_typed_as_what_was_divided(string statement, string expected) =>
        (await Cell(statement)).Should().Be(expected);

    // A LongLong pair is not held to a Long, whatever is on the other side.
    [Theory]
    [InlineData(@"v = CLngLng(""9000000000"") \ 7", "LongLong 1285714285 Err 0")]
    [InlineData(@"t = 2: v = CLngLng(""9000000000"") \ t", "LongLong 4500000000 Err 0")]
    [InlineData(@"v = CLngLng(""9000000000"") Mod ""7""", "LongLong 5 Err 0")]
    public async Task A_LongLong_pair_keeps_its_own_range(string statement, string expected)
    {
        Use64BitProject();
        (await Cell(statement)).Should().Be(expected);
    }

    [Theory]
    [InlineData("v = -CDec(12)", "Decimal -12 Err 0")]
    [InlineData("v = -CDec(\"79228162514264337593543950335\")", "Decimal -79228162514264337593543950335 Err 0")]
    [InlineData("a = CDec(\"0.1234567890123456789012345678\"): v = -a", "Decimal -0.1234567890123456789012345678 Err 0")]
    public async Task A_Decimals_negative_is_a_Decimal_with_every_digit(string statement, string expected) =>
        (await Cell(statement)).Should().Be(expected);

    // Rows of the same oracle page that nothing held: main already answered them.
    [Theory]
    [InlineData("a = CInt(30000): b = CInt(30000): v = a + b", "Long 60000 Err 0")]
    [InlineData("a = CByte(200): b = CByte(200): v = a + b", "Integer 400 Err 0")]
    [InlineData("a = CByte(20): b = CByte(20): v = a * b", "Integer 400 Err 0")]
    [InlineData("a = CLng(2000000000): v = a + a", "Double 4000000000 Err 0")]
    [InlineData("a = CCur(1000000000): v = a * a", "Empty  Err 6")]
    [InlineData("a = CDec(\"79000000000000000000000000000\"): v = a * CDec(10)", "Empty  Err 6")]
    [InlineData("y = 1: z = 2: v = y - z", "Empty  Err 6")]
    [InlineData("y = 20: z = 20: v = y * z", "Empty  Err 6")]
    [InlineData("f = True: i = 7: v = f + i", "Integer 6 Err 0")]
    [InlineData("f = True: g = True: v = f + g", "Integer -2 Err 0")]
    [InlineData("f = True: i = 7: v = f * i", "Integer -7 Err 0")]
    [InlineData("f = True: d = 10: v = f + d", "Double 9 Err 0")]
    [InlineData("f = True: c = 11: v = f + c", "Currency 10 Err 0")]
    [InlineData("c = 100.0001@: l = 100: v = (c = l)", "Boolean False Err 0")]
    public async Task A_Variants_overflow_and_a_Booleans_arithmetic(string statement, string expected) =>
        (await Cell(statement)).Should().Be(expected);
}
