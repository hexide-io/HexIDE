namespace HexIDE.Runtime.Tests;

/// <summary>
/// A Date compared with a number, a Boolean, Empty and Null, and Null and Empty beside everything else (#7912). Every expected value
/// is vb6.exe's, SP6, native and p-code alike: docs/vb6-fidelity-oracle/a-date-compared-with-a-number.md.
/// </summary>
public class DateComparisonTests : BaseVBTestFixture
{
    private const string Header = """
        Private i As Integer, g As Long, b As Byte, c As Currency, d As Double, f As Single, s As String, o As Boolean, dt As Date, never As Date
        Private vi, vg, vb, vc, vd, vf, vs, vo, vt, vm, ve, vn, r
        Private af(1) As Single, ad(1) As Date
        Private Function FnD(ByVal x As Date) As Date
            FnD = x
        End Function
        Private Function FnV(ByVal x As Variant) As Variant
            FnV = x
        End Function

        """;

    // Each row is an expression and what VB6 makes of it: T, F, Null or the error's number.
    private async Task Rows(string setup, string rows)
    {
        var all = rows.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(row => row.Split(" -> ")).ToArray();
        var body = string.Concat(all.Select((row, n) => $"r = \"unset\": Err.Clear\nr = ({row[0]})\n"
            + "If Err.Number <> 0 Then\nDebug.Print CStr(Err.Number)\nElseIf IsNull(r) Then\nDebug.Print \"Null\"\nElse\nDebug.Print IIf(r, \"T\", \"F\")\nEnd If\n"));

        await Run($"{Header}Private Sub Check()\nOn Error Resume Next\nve = Empty: vn = Null\n{setup}\n{body}End Sub\nCheck\n");

        var got = written.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()).ToArray();
        all.Select((row, n) => $"{row[0]} -> {got[n]}").Should().Equal(all.Select(row => $"{row[0]} -> {row[1]}"));
    }

    [Fact]
    public Task A_date_compares_with_a_whole_number_by_its_serial() => Rows(
        "dt = DateSerial(2026, 12, 22): vt = dt: i = 7: vi = i: g = 46378: vg = g: b = 200",
        """
        never = 0 -> T
        never <> 0 -> F
        dt = 0 -> F
        dt = 0& -> F
        dt <> 0 -> T
        dt > 36526 -> T
        36526 > dt -> F
        dt = 46378 -> T
        dt = g -> T
        vg = dt -> T
        vt = g -> T
        vt = vg -> T
        dt < i -> F
        dt >= vi -> T
        vi < vt -> T
        i <= dt -> T
        b < vt -> T
        dt = i -> F
        #1/2/2003# = 37623 -> T
        #1/2/2003 6:00:00 AM# = 37623.25 -> T
        Now > 1 -> T
        (dt - 0) = 0 -> F
        DateSerial(1899, 12, 30) = 0 -> T
        """);

    [Fact]
    public Task A_date_compares_with_a_Double_to_the_last_bit() => Rows(
        "dt = 1.0000001: d = 1: vt = dt: vd = d",
        """
        dt = d -> F
        dt > d -> T
        vd < vt -> T
        vt = vd -> F
        dt = CDbl(dt) -> T
        vt = CDbl(dt) -> T
        """);

    // 46378.3 has no exact Single, and the nearest is a little more.
    [Fact]
    public Task Beside_a_Single_it_is_a_Double_when_both_are_typed_and_a_Single_when_either_is_a_Variants() => Rows(
        "dt = 46378.3: f = 46378.3: vt = dt: vf = f: af(1) = f: ad(1) = dt",
        """
        dt = f -> F
        dt < f -> T
        f > dt -> T
        dt >= f -> F
        vt = f -> T
        dt = vf -> T
        vt = vf -> T
        vf < vt -> F
        vt >= f -> T
        (dt + 0) = f -> F
        dt = (f + 0) -> F
        -(-dt) = f -> F
        f = Abs(dt) -> F
        FnD(dt) = f -> F
        CDate(dt) = f -> F
        ad(1) = f -> F
        dt = af(1) -> F
        dt = CSng(f) -> F
        dt = 46378.3! -> F
        FnV(dt) = f -> T
        dt = FnV(f) -> T
        CVar(dt) = f -> T
        (vt + 0) = f -> T
        dt = (vf + 0) -> T
        (dt + ve) = f -> T
        DateAdd("d", 0, dt) = f -> T
        IIf(True, dt, 0) = f -> T
        d = f -> F
        """);

    [Fact]
    public Task Beside_a_Currency_it_is_a_Double_when_both_are_typed_and_a_Currency_when_either_is_a_Variants() => Rows(
        "dt = 2.12345678: c = 2.1235: vt = dt: vc = c",
        """
        dt = c -> F
        dt < c -> T
        dt = (c + 0) -> F
        (dt + 0) = (c + 0) -> F
        dt = CCur(c) -> F
        dt = 2.1235@ -> F
        dt = vc -> T
        vt = c -> T
        vt = (c + 0) -> T
        vt = vc -> T
        vc > dt -> F
        DateAdd("d", 0, dt) = c -> T
        """);

    [Fact]
    public Task Beside_a_Decimal_it_is_a_Decimal() => Rows(
        "dt = 1 / 3: vt = dt: vm = CDec(\"0.333333333333333\"): vd = CDec(\"0.3333333333333333333\")",
        """
        dt = vm -> T
        vt = vm -> T
        vm < dt -> F
        dt = vd -> F
        dt < vd -> T
        vt >= vd -> F
        """);

    [Fact]
    public Task Beside_a_Boolean_and_Empty() => Rows(
        "dt = -1: vt = 0: vt = CDate(vt): o = True: vo = o",
        """
        dt = o -> T
        dt = True -> T
        dt = vo -> T
        vo < dt -> F
        dt = False -> F
        never = ve -> T
        never = Empty -> T
        vt = ve -> T
        vt = False -> T
        o < vt -> T
        dt < ve -> T
        ve <= vt -> T
        """);

    // Null < 5 raised 13 here for every type, where = and <> gave Null.
    [Fact]
    public Task Null_beside_anything_is_Null_and_Empty_equals_Empty() => Rows(
        "dt = 7: vt = dt: i = 7: s = \"7\": vs = s: c = 7: vm = CDec(7): vo = True",
        string.Join('\n', new[] { "dt", "vt", "i", "s", "vs", "c", "vm", "vo", "ve", "vn", "\"x\"", "5" }
            .SelectMany(v => new[] { $"vn < {v}", $"{v} > vn", $"vn <= {v}", $"{v} >= vn", $"vn = {v}", $"{v} <> vn" }).Select(e => e + " -> Null"))
        + "\nve = ve -> T\nve < ve -> F\nve >= ve -> T\nve <= ve -> T\nve > ve -> F");

    [Fact]
    public Task What_VB6_refuses_still_raises_13() => Rows(
        "dt = 7: vt = dt: s = \"True\": vs = s",
        """
        dt = s -> 13
        s < dt -> 13
        dt = CVErr(3) -> 13
        vt < CVErr(3) -> 13
        dt = Array(1) -> 13
        CVErr(3) < vn -> 13
        vt = s -> F
        vt < s -> T
        dt >= vs -> F
        """);

    // A Date gave 0 as a Currency and as a Decimal, and its negative and its Abs were Doubles.
    [Theory]
    [InlineData("vt = DateSerial(2026, 12, 22)", "vt", "Date -46378", "Date 46378", "Currency 46378", "Decimal 46378")]
    [InlineData("vt = CDate(-1.25)", "vt", "Date 1.25", "Date 1.25", "Currency -1.25", "Decimal -1.25")]
    [InlineData("vt = DateSerial(9999, 12, 31)", "vt", "Double -2958465", "Date 2958465", "Currency 2958465", "Decimal 2958465")]
    [InlineData("dt = DateSerial(2026, 12, 22)", "dt", "Date -46378", "Date 46378", "Currency 46378", "Decimal 46378")]
    public async Task A_dates_negative_its_Abs_and_its_value_as_a_Currency_and_a_Decimal(string setup, string x, params string[] expected)
    {
        await Run($"""
            {Header}Private Sub Show(ByVal v As Variant)
                Debug.Print TypeName(v) & " " & CStr(CDbl(v))
            End Sub
            Private Sub Check()
                {setup}
                Show -{x}
                Show Abs({x})
                Show CCur({x})
                Show CDec({x})
                c = {x}
                Show c
            End Sub
            Check

            """);

        written.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()).Should().Equal([.. expected, expected[2]]);
    }

    [Theory]
    [InlineData("c = 2.1235: dt = 2.12345678", "c", "dt", "case")]
    [InlineData("c = 2.1235: dt = 2.12345678", "c", "Is > dt", "else")]
    [InlineData("c = 2.1235: dt = 2.12345678", "c", "Is <= dt", "case")]
    [InlineData("c = 2.1235: vt = CDate(46378)", "c", "Is < vt", "case")]
    [InlineData("vc = CCur(2.1235): vt = CDate(2.12345678)", "vc", "vt", "case")]
    [InlineData("vf = CSng(46378.3): vt = CDate(46378.3)", "vf", "vt", "case")]
    [InlineData("vf = CSng(46378.3): dt = 46378.3", "vf", "dt", "else")]
    [InlineData("f = 46378.3: dt = 46378.3", "f", "dt", "case")]
    public async Task Select_Case_on_a_Single_or_a_Currency_with_a_date(string setup, string selector, string test, string expected)
    {
        await Run($"{Header}Private Sub Check()\nDim k As String\n{setup}\nSelect Case {selector}\nCase {test}\nk = \"case\"\nCase Else\nk = \"else\"\n"
            + "End Select\nDebug.Print k\nEnd Sub\nCheck\n");

        written.ToString().Trim().Should().Be(expected);
    }

    [Theory]
    [InlineData("dt = 0", "0", "case")]
    [InlineData("dt = 0", "0#", "case")]
    [InlineData("dt = 0", "Is < 1", "case")]
    [InlineData("dt = 0", "Empty", "case")]
    [InlineData("dt = 0", "\"0\"", "case")]
    [InlineData("dt = 0", "Is > 36526", "else")]
    [InlineData("dt = 46378.3", "0", "else")]
    [InlineData("dt = 46378.3", "46378", "else")]
    [InlineData("dt = 46378.3", "Is > 36526", "case")]
    [InlineData("dt = 46378.3", "1 To 50000", "case")]
    [InlineData("dt = 46378.3", "Is > #1/1/2000#", "case")]
    [InlineData("dt = -1", "True", "case")]
    [InlineData("dt = 0", "Null", "case 94")]
    [InlineData("dt = 0", "\"x\"", "case 13")]
    [InlineData("vt = CDate(0)", "0", "case")]
    [InlineData("vt = CDate(0)", "Empty", "case")]
    [InlineData("vt = CDate(0)", "\"0\"", "else")]
    [InlineData("vt = CDate(0)", "Null", "else")]
    [InlineData("vt = CDate(46378.3)", "Is > 36526", "case")]
    [InlineData("vt = CDate(46378.3)", "46378", "else")]
    [InlineData("vt = CDate(46378.3)", "1 To 50000", "case")]
    [InlineData("vt = CDate(-1)", "True", "case")]
    [InlineData("vt = CDate(0)", "\"x\"", "else")]
    public async Task Select_Case_on_a_date(string setup, string test, string expected)
    {
        await Run($"{Header}Private Sub Check()\nDim k As String\nOn Error Resume Next\n{setup}\nSelect Case {setup[..2]}\nCase {test}\nk = \"case\"\nCase Else\nk = \"else\"\n"
            + "End Select\nIf Err.Number <> 0 Then k = k & \" \" & CStr(Err.Number)\nDebug.Print k\nEnd Sub\nCheck\n");

        written.ToString().Trim().Should().Be(expected);
    }
}
