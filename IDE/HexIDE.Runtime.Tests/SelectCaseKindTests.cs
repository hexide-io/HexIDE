using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Which expressions <c>Select Case</c> takes as typed and which as a Variant's (#8838): each expression against 12 values, each as <c>Case x</c>,
/// <c>Is &lt; x</c>, <c>Is &gt; x</c> and <c>x To x</c>. TestData/SelectCaseKinds/expressions.txt has the expression, its type, its kind, and what vb6.exe SP6
/// did in the 48, native and p-code alike, measured on 2026-12-25 under en-GB: 1 the Case, 0 Case Else, e an error. The page is
/// docs/vb6-fidelity-oracle/which-expressions-select-case-takes-as-typed.md.
/// </summary>
public class SelectCaseKindTests : BaseVBTestFixture
{
    private const string Shared = """
        Public gC As Collection
        Public Function Mk() As Collection
        Dim s As New Collection, h As New Nd
        s.Add 11, "A": s.Add "kid", "B": s.Add 9, "Total": s.Add 1.5, "Next": s.Add 8, "a b": s.Add 2, "Loop"
        Set Mk = New Collection
        Mk.Add 5, "A": Mk.Add "x", "B": Mk.Add 2.5, "Total": Mk.Add 7, "Next": Mk.Add 3, "a b": Mk.Add 4, "Loop": Mk.Add s, "Sub"
        h.N = 6: Set h.Kid = s: Mk.Add h, "Obj"
        End Function
        Public Function Hd() As Nd
        Set Hd = New Nd: Hd.N = 3: Set Hd.Kid = Mk()
        End Function
        Public Function Two(ByVal x As Variant, ByVal y As Variant) As String
        Two = "<" & x & "," & y & ">"
        End Function
        Public Sub Inc(ByRef x As Variant)
        x = x + 1
        End Sub
        Public Function Lo(ByVal x As Long) As Long
        Lo = x * 2
        End Function
        Public Function Sh(ByVal v As Variant) As String
        On Error Resume Next
        If IsObject(v) Then Sh = TypeName(v): Exit Function
        Sh = TypeName(v) & " " & v
        End Function
        Public Function FL() As Long
        FL = 9
        End Function
        Public Function FV() As Variant
        FV = 9
        End Function
        Public Function FS() As String
        FS = "10"
        End Function
        Public Function FVS() As Variant
        FVS = "10"
        End Function
        Public Function FB() As Boolean
        FB = True
        End Function

        """;

    private const string Setup = """
        Dim l As Long, x As Single, s As String, t As String, b As Boolean, d As Date, y As Byte, u As Currency, v9 As Variant, v2 As Variant, va As Variant, v10 As Variant, vT As Variant, vN As Variant, vE As Variant, vD As Variant, c As Collection, h As Nd, q(1) As Long, w(1) As Variant, z(1) As String
        l = 9: x = 2.5: s = "abc": t = "10": b = True: d = #1/2/2000#: y = 9: u = 9: v9 = 9: v2 = 2.5: va = "abc": v10 = "10": vT = True: vN = Null: vD = #1/2/2000#: q(0) = 9: w(0) = 9: z(0) = "10"
        Set c = Mk(): Set h = Hd(): h.V = 9
        On Error Resume Next

        """;

    private const string Nd = "Option Explicit\nPublic Kid As Collection, N As Long, V As Variant\nPublic Function Me2() As Nd\nSet Me2 = Me\nEnd Function\n";

    private static readonly string[] Values = ["l", "t", "b", "v9", "v10", "9", "d", "x", "s", "va", "vT", "\"5\""];

    // Four of the twelve are run. b, s and vT tell every typed expression of the table from a Variant with its value, and d is there for text read as a
    // date. All twelve passed on 2026-12-25, in three times the time.
    private static readonly string[] Run4 = ["b", "d", "s", "vT"];

    private const int BatchSize = 10;

    private static readonly Lazy<string[][]> Rows = new(() => File
        .ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "SelectCaseKinds", "expressions.txt"))
        .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray());

    public static TheoryData<int> Batches() => new(Enumerable.Range(0, (Rows.Value.Length + BatchSize - 1) / BatchSize));

    [Theory]
    [MemberData(nameof(Batches))]
    public async Task Beside_four_of_the_twelve_values_each_expression_goes_as_in_VB6(int batch)
    {
        var rows = Rows.Value.Skip(batch * BatchSize).Take(BatchSize).ToArray();
        // For Dir and CurDir, which need a folder to look in.
        var program = new StringBuilder(Shared).Append($"ChDir \"{Path.GetTempPath()}\"\n");
        for (var n = 0; n < rows.Length; n++)
        {
            program.Append($"Sub E{n}()\nDim n As Long, zz As String\n{Setup}");
            foreach (var value in Run4)
                foreach (var test in new[] { value, $"Is < {value}", $"Is > {value}", $"{value} To {value}" })
                    program.Append($"Err.Clear: n = 9\nSelect Case {rows[n][0]}\nCase {test}\nn = 1\nCase Else\nn = 0\nEnd Select\nzz = zz & n & IIf(Err.Number, \"e\", \"\")\n");
            program.Append("Debug.Print zz\nEnd Sub\n");
        }
        for (var n = 0; n < rows.Length; n++)
            program.Append($"E{n}\n");

        var culture = CultureInfo.GetCultureInfo("en-GB");
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            using (VbLocale.Use(culture))
                await RunClasses(program.ToString(), ("Nd", Nd));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }

        var got = written.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r')).ToArray();
        got.Should().HaveCount(rows.Length);
        // Joined, so that a failure names every expression that differs.
        string.Join("\n", rows.Zip(got).Where(pair => Of4(pair.First[3]) != pair.Second)
            .Select(pair => $"{pair.First[0]} is {pair.First[1]} {pair.First[2]}: {Of4(pair.First[3])} in VB6, and {pair.Second} here")).Should().BeEmpty();
    }

    // What #8130 found in 900 generated expressions, native and p-code alike. The first two are what a typed result does in the next sum.
    [Theory]
    [InlineData("r = (Not i) + 32000 + 32000", "e6")]
    [InlineData("r = (Not l) * 20000 * 2", "e6")]
    [InlineData("Select Case \"10\" / d: Case Is < \"9\": r = \"the Case\": Case Else: r = \"else\": End Select", "String the Case")]
    [InlineData("Select Case CDbl(i) / t: Case Is < \"9\": r = \"the Case\": Case Else: r = \"else\": End Select", "String the Case")]
    [InlineData("Select Case (k.Count + \"10\") = 0.1: Case Is > \"9\": r = \"the Case\": Case Else: r = \"else\": End Select", "String the Case")]
    [InlineData("r = (vx - l) * w", "Decimal")]
    public async Task A_result_keeps_its_kind_in_the_next_step_8130(string statement, string expected)
    {
        await Run($"""
            Go
            Sub Go()
                Dim i As Integer, l As Long, d As Double, t As String, k As New Collection, vx As Variant, w As Date, r As Variant
                i = 10: l = 70000: d = 5.5: t = "10": vx = CDec(70001): w = #1/2/2000#
                On Error Resume Next
                {statement.Replace(": Case", "\nCase").Replace(": End", "\nEnd")}
                Debug.Print IIf(Err.Number, "e" & Err.Number, TypeName(r) & IIf(VarType(r) = vbString, " " & r, ""))
            End Sub
            """);

        AssertDebugLog([new Vb6Value(expected)]);
    }

    // The answers to the four values that are run, out of the row's 48: each a 0 or a 1, with an e after it for an error.
    private static string Of4(string answers)
    {
        var all = Regex.Matches(answers, "[01]e?");
        all.Should().HaveCount(4 * Values.Length);
        return string.Concat(Run4.SelectMany(value => all.Skip(4 * Array.IndexOf(Values, value)).Take(4)).Select(match => match.Value));
    }
}
