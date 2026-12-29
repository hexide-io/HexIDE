using System.Text;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// ReDim Preserve of an array that a Variant holds, which may move the last dimension's lower bound (#8796), and of a declared one, which may not. Every row is
/// VB6 SP6's, native and p-code alike, from docs/vb6-fidelity-oracle/redim-preserve.md.
/// </summary>
public class RedimPreserveInAVariantTests : BaseVBTestFixture
{
    private const string Shared = """
        Public gv As Variant, vs(3) As Variant, u As RT, Tr As String
        Public Type RT
        V As Variant
        End Type
        Public DL() As Long, DV() As Variant, DO1() As K1
        Public Function Mk(ByVal k As Long) As Variant
        Dim a() As Long, s() As String, o() As K1, w() As Variant, b() As Byte, d() As Double, i As Long, j As Long, n As Long
        Select Case k
        Case 1: ReDim a(1 To 3): For i = 1 To 3: a(i) = 10 + i: Next: Mk = a
        Case 2: ReDim s(1 To 3): For i = 1 To 3: s(i) = "s" & i: Next: Mk = s
        Case 3: ReDim o(1 To 3): For i = 1 To 3: Set o(i) = New K1: o(i).N = i: Next: Mk = o
        Case 4: ReDim w(2 To 5): For i = 2 To 5: w(i) = i * 1.5: Next: Mk = w
        Case 5: ReDim a(-1 To 2): For i = -1 To 2: a(i) = 10 + i: Next: Mk = a
        Case 6: ReDim a(1, 1 To 3): For i = 0 To 1: For j = 1 To 3: a(i, j) = 10 * i + j: Next: Next: Mk = a
        Case 7: ReDim a(1 To 2, 1 To 3): For i = 1 To 2: For j = 1 To 3: a(i, j) = 10 * i + j: Next: Next: Mk = a
        Case 8: ReDim w(1 To 2, 1 To 2, 1 To 2): For i = 1 To 2: For j = 1 To 2: For n = 1 To 2: w(i, j, n) = 100 * i + 10 * j + n: Next: Next: Next: Mk = w
        Case 9: ReDim b(2): b(0) = 1: b(1) = 2: b(2) = 3: Mk = b
        Case 10: ReDim d(1 To 3): For i = 1 To 3: d(i) = i + 0.5: Next: Mk = d
        End Select
        End Function
        Public Function E(x As Variant) As String
        If IsObject(x) Then
        If x Is Nothing Then E = "Nothing" Else E = "K" & x.N
        ElseIf IsArray(x) Then
        E = "[" & UBound(x) & "]"
        ElseIf IsNull(x) Then
        E = "Null"
        Else
        E = Left$(TypeName(x), 1) & x
        End If
        End Function
        Public Function Sh(x As Variant) As String
        Dim r As String, i As Long, j As Long, n As Long, k As Long
        If Not IsArray(x) Then Sh = TypeName(x): Exit Function
        On Error Resume Next
        For k = 1 To 3
        Err.Clear: i = UBound(x, k): If Err.Number Then Exit For
        r = r & " " & LBound(x, k) & ":" & i
        Next
        If k = 1 Then Sh = TypeName(x) & " none": Exit Function
        r = TypeName(x) & r & " |"
        If UBound(x, 1) - LBound(x, 1) > 30 Then Sh = r & " big": Exit Function
        For i = LBound(x, 1) To UBound(x, 1)
        If k = 2 Then
        r = r & " " & E(x(i))
        Else
        For j = LBound(x, 2) To UBound(x, 2)
        If k = 3 Then
        r = r & " " & E(x(i, j))
        Else
        For n = LBound(x, 3) To UBound(x, 3): r = r & " " & E(x(i, j, n)): Next
        End If
        Next
        End If
        Next
        Sh = r
        End Function
        """;

    private const string Numbered = "Public N As Long\nPrivate Sub Class_Terminate()\nTr = Tr & \"t\" & N\nEnd Sub\n";

    private static readonly Dictionary<string, string> Fills = new()
    {
        ["A"] = "Array(1, \"b\", 3.5, Null)",
        ["E1"] = "Array(7)",
        ["L13"] = "Mk(1)",
        ["S13"] = "Mk(2)",
        ["O13"] = "Mk(3)",
        ["V25"] = "Mk(4)",
        ["Ln12"] = "Mk(5)",
        ["L2a"] = "Mk(6)",
        ["L2b"] = "Mk(7)",
        ["V3"] = "Mk(8)",
        ["B02"] = "Mk(9)",
        ["D13"] = "Mk(10)",
        ["Sp"] = "Split(\"x,y,z\", \",\")",
        ["AA"] = "Array(Array(1, 2), Array(3))",
    };

    private static readonly Lazy<string[][]> Rows = new(() => File
        .ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "RedimPreserve", "rows.txt"))
        .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray());

    [Theory]
    [InlineData("v")]
    [InlineData("gv")]
    [InlineData("u.V")]
    [InlineData("Stat")]
    [InlineData("ByRefV")]
    [InlineData("ByValV")]
    [InlineData("Untyped")]
    [InlineData("Opt")]
    [InlineData("InV")]
    [InlineData("DL")]
    [InlineData("DV")]
    [InlineData("DO")]
    [InlineData("DPL")]
    [InlineData("DPV")]
    [InlineData("DPU")]
    [InlineData("DPVal")]
    [InlineData("v in base 1")]
    public async Task The_array_ends_up_as_in_VB6(string where)
    {
        var rows = Rows.Value.Where(row => row[0] == where).ToArray();
        rows.Should().NotBeEmpty();
        Rows.Value.Should().HaveCount(596);
        var program = new StringBuilder(where.EndsWith("in base 1", StringComparison.Ordinal) ? "Option Base 1\n" : "");
        for (var n = 0; n < rows.Length; n++)
            program.Append(Row(n, where.Split(' ')[0], rows[n][1], rows[n][2]));
        for (var n = 0; n < rows.Length; n++)
            program.Append($"T{n}\n");

        await RunModulesAndClasses(program.ToString(), [("Shared", Shared)], [("K1", Numbered)]);

        var got = written.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()).ToArray();
        got.Should().HaveCount(rows.Length);
        string.Join("\n", rows.Zip(got).Where(pair => pair.First[3] != pair.Second)
            .Select(pair => $"{pair.First[1]}, ({pair.First[2]}: {pair.First[3]} in VB6, and {pair.Second} here")).Should().BeEmpty();
    }

    private static string Row(int n, string where, string fill, string bounds)
    {
        const string start = "Dim n As Long, w As String, v As Variant\nTr = \"\"\nOn Error Resume Next\n";
        string Redim(string name) => $"ReDim Preserve {name}({bounds}\nn = Err.Number\n";
        string Say(string name, bool inside = false) =>
            $"Debug.Print IIf(n, \"e\" & n & \" \", \"\") & Sh({name}) & IIf(Tr = \"\", \"\", \" ~\" & Tr){(inside ? " & \" in \" & w" : "")}\n";
        string Sub(string body) => $"Private Sub T{n}()\n{body}End Sub\n";
        string Through(string parameter, string holder, string set) =>
            $"Private Sub P{n}(n As Long, w As String, {parameter})\nOn Error Resume Next\n{Redim("x")}w = Sh(x)\nEnd Sub\n"
            + Sub($"{start}{set}Tr = \"\"\nP{n} n, w, {holder}\n{Say(holder, inside: true)}");
        const string longs = "ReDim DL(1 To 3): DL(1) = 11: DL(2) = 12: DL(3) = 13\n";
        var filled = Fills.GetValueOrDefault(fill);
        return where switch
        {
            "v" or "gv" or "u.V" => Sub($"{start}{where} = {filled}\nTr = \"\": Err.Clear\n{Redim(where)}{Say(where)}"),
            "Stat" => Sub($"Static s As Variant\n{start}s = {filled}\nTr = \"\": Err.Clear\n{Redim("s")}{Say("s")}"),
            "ByRefV" => Through("x As Variant", "v", $"v = {filled}\n"),
            "ByValV" => Through("ByVal x As Variant", "v", $"v = {filled}\n"),
            "Untyped" => Through("x", "v", $"v = {filled}\n"),
            "Opt" => Through("Optional x As Variant", "v", $"v = {filled}\n"),
            "InV" => Through("x As Variant", "vs(2)", $"vs(2) = {filled}\n"),
            "DL" => Sub($"{start}{longs}{Redim("DL")}{Say("DL")}"),
            "DV" => Sub($"{start}ReDim DV(1 To 3): DV(1) = 11: DV(2) = \"b\": DV(3) = 13\n{Redim("DV")}{Say("DV")}"),
            "DO" => Sub($"{start}ReDim DO1(1 To 3): Set DO1(1) = New K1: DO1(1).N = 1\nTr = \"\"\n{Redim("DO1")}{Say("DO1")}"),
            "DPL" => Through("x() As Long", "DL", longs),
            "DPV" => Through("x As Variant", "DL", longs),
            "DPU" => Through("x", "DL", longs),
            "DPVal" => Through("ByVal x As Variant", "DL", longs),
            _ => throw new ArgumentException(where),
        };
    }

    [Theory]
    [InlineData("For Each x In v: ReDim Preserve v(1 To 6): Exit For: Next")]
    [InlineData("Hold v(1)")]
    public async Task A_locked_one_stays_as_it_was(string statement)
    {
        await Run($"""
            Private v As Variant
            Private Sub Hold(x As Variant)
                ReDim Preserve v(0 To 3)
            End Sub
            Dim d() As Long, x As Variant
            ReDim d(1 To 3): d(1) = 11: v = d
            On Error Resume Next
            {statement}
            Debug.Print Err.Number & " " & LBound(v) & " " & UBound(v) & " " & v(1)
            """);
        AssertDebugLog([new Vb6Value("10 1 3 11")]);
    }
}
