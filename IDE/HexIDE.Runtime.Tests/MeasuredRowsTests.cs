using System.Globalization;
using System.Text;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Rows of VB6's own log, each a setup, an expression and what vb6.exe gave for it: the operators and built-in functions over a grid
/// of values, and typed variables against Variants (#8138). From the grid there are up to three of every kind of result each function
/// gave, a kind being a type or an error number, and then every typed row. The whole table of 195,679 cells is in
/// docs/vb6-fidelity-oracle/every-built-in-over-one-grid-of-values.md, with the key to a result's letter. Measured under en-GB as p-code.
/// </summary>
public class MeasuredRowsTests : BaseVBTestFixture
{
    // The module the probe logged with. x, y and z are Variants, and the rest are typed, with a Variant of each beside it.
    private const string Header = """
        Option Explicit
        Private Type UDate
            D As Date
        End Type
        Private Type USng
            F As Single
        End Type
        Private Type UOut
            Inner As USng
        End Type
        Private uo As UOut, ud As UDate, us As USng, ad(2) As Date, af(2) As Single, vx As Variant, co As Collection
        Private i As Integer, g As Long, b As Byte, c As Currency, d As Double, f As Single, s As String, o As Boolean, dt As Date
        Private vi As Variant, vg As Variant, vb As Variant, vc As Variant, vd As Variant, vf As Variant, vs As Variant, vo As Variant
        Private vt As Variant, vm As Variant, ve As Variant, vn As Variant, x As Variant, y As Variant, z As Variant
        Private Sub Vals()
            i = 7: g = 100000: b = 200: c = 2.5: d = 10000000000#: f = 1.5: s = "True": o = True: dt = DateSerial(2026, 12, 22)
            vi = i: vg = g: vb = b: vc = c: vd = d: vf = f: vs = s: vo = o: vt = dt: vm = CDec(1.5): ve = Empty: vn = Null
        End Sub
        Private Function Q(r As Variant) As String
            Dim t As String, i As Long, c As Long, s As String
            If IsArray(r) Then
                s = TypeName(r) & "["
                For i = LBound(r) To UBound(r)
                    If i > LBound(r) Then s = s & "~"
                    If i > 6 Then s = s & "..": Exit For
                    s = s & Q((r(i)))
                Next
                Q = s & "]" & LBound(r) & "-" & UBound(r)
                Exit Function
            End If
            Select Case VarType(r)
                Case 0: Q = "Empty": Exit Function
                Case 1: Q = "Null": Exit Function
                Case 2: Q = "I"
                Case 3: Q = "L"
                Case 4: Q = "S"
                Case 5: Q = "D"
                Case 6: Q = "C"
                Case 7: Q = "T" & Trim$(Str$(CDbl(r))): Exit Function
                Case 8
                    If Len(r) > 60 Then t = Left$(r, 60) & "...": s = "" & Len(r) Else t = r
                    Q = "'"
                    For i = 1 To Len(t)
                        c = AscW(Mid$(t, i, 1)) And 65535
                        If c < 33 Or c > 126 Or c = 59 Or c = 124 Then Q = Q & "{" & c & "}" Else Q = Q & ChrW$(c)
                    Next
                    Q = Q & "'" & s: Exit Function
                Case 10: Q = "Err" & CStr(r): Exit Function
                Case 11: Q = IIf(r, "True", "False"): Exit Function
                Case 14: Q = "M"
                Case 17: Q = "Y"
                Case Else: Q = "?" & VarType(r): Exit Function
            End Select
            Q = Q & Trim$(Str$(r))
        End Function
        Private Sub T(ByVal row As Long, ByVal n As Long, r As Variant)
            If n <> 0 Then Debug.Print row & "|E" & n Else Debug.Print row & "|" & Q(r)
        End Sub

        """;

    private const int BatchSize = 100;

    private static readonly Lazy<string[]> Lines = new(() => File
        .ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "MeasuredRows", "built-ins.txt")));

    private static readonly Lazy<string[][]> Rows = new(() => Lines.Value
        .Where(line => line.Length > 0 && line[0] is not ('#' or '!')).Select(line => line.Split('\t')).ToArray());

    public static TheoryData<int> Batches() => new(Enumerable.Range(0, (Rows.Value.Length + BatchSize - 1) / BatchSize));

    [Theory]
    [MemberData(nameof(Batches))]
    public async Task Each_row_but_those_marked_gives_what_VB6_gave(int batch)
    {
        var rows = Rows.Value.Skip(batch * BatchSize).Take(BatchSize).ToArray();

        var got = await ResultsOf(rows);

        // Joined, so that a failure names every row that differs.
        string.Join("\n", rows.Zip(got).Where(pair => pair.First[2] != pair.Second)
            .Select(pair => $"{pair.First[0]} : {pair.First[1]} is {pair.First[2]} in VB6, and {pair.Second} here")).Should().BeEmpty();
    }

    public static TheoryData<string, string, string, string> Marked()
    {
        var rows = new TheoryData<string, string, string, string>();
        foreach (var line in Lines.Value.Where(line => line.StartsWith('!')))
            if (line[1..].Split('\t') is [var setup, var expression, var expected, var how])
                rows.Add(setup, expression, expected, how);
        return rows;
    }

    [Theory]
    [MemberData(nameof(Marked))]
    public async Task A_marked_row_still_differs(string setup, string expression, string expected, string how)
    {
        string got;
        try
        {
            got = (await ResultsOf([[setup, expression, expected]]))[0];
        }
        catch (NotImplementedException refused)
        {
            got = refused.Message;
        }

        got.Should().NotBe(expected, $"this row was marked as different ({how}). Take its mark away");
    }

    private async Task<string[]> ResultsOf(string[][] rows)
    {
        var program = new StringBuilder(Header);
        for (var n = 0; n < rows.Length; n++)
            program.Append($"Private Sub F{n}()\n    Dim r As Variant\n    On Error Resume Next\n    Call Vals: r = \"unset\": Err.Clear\n")
                .Append(rows[n][0].Length == 0 ? "" : $"    {rows[n][0]}\n    If Err.Number = 0 Then ").Append($"r = {rows[n][1]}\n")
                .Append($"    T {n}, Err.Number, r\nEnd Sub\n");
        for (var n = 0; n < rows.Length; n++)
            program.Append($"F{n}\n");

        var culture = CultureInfo.GetCultureInfo("en-GB");
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            using (VbLocale.Use(culture))
                await Run(program.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }

        var got = written.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r').Split('|', 2)[1]).ToArray();
        got.Should().HaveCount(rows.Length);
        return got;
    }
}
