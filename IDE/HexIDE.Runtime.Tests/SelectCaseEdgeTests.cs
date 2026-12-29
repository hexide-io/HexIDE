using System.Globalization;
using System.Text;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Edges of <c>Select Case</c>: an element straight from a Function's array, a Byte beside True, an array beside Null, a Single beside more than it
/// holds, a Date beside text, <c>LenB</c> of a long String and a Variant given an object without a default member. VB6 SP6 as p-code, 2026-12-25, for
/// #8838, #8751, #8784 and #8740. TestData/SelectCaseKinds/edges.txt has each row's program and vb6.exe's answer.
/// </summary>
public class SelectCaseEdgeTests : BaseVBTestFixture
{
    private const string Shared = """
        Private Type T1
            V As Variant
        End Type
        Private Function GS() As String()
        Dim a() As String
        ReDim a(0): a(0) = "5": GS = a
        End Function
        Private Function GL() As Long()
        Dim a() As Long
        ReDim a(0): a(0) = 5: GL = a
        End Function
        Private Function GV() As Variant
        GV = Array("5")
        End Function
        Private Function GW() As Variant
        GW = Array(5&)
        End Function
        Private Function GO() As Object
        Set GO = New Pe
        End Function
        Private Function GN() As Object
        End Function
        Private Function GC() As Object
        Set GC = New Collection
        End Function
        Private Function Runs(ByVal s As String) As String
        Dim i As Long, j As Long
        i = 1
        Do While i <= Len(s)
        j = i
        Do While Mid$(s, j + 1, 1) = Mid$(s, i, 1): j = j + 1: Loop
        If Mid$(s, i, 1) = "1" Then Runs = Runs & (i - 1) & IIf(j > i, "-" & (j - 1), "") & " "
        i = j + 1
        Loop
        If Runs = "" Then Runs = "none"
        End Function

        """;

    private const string Declared = "Dim r As String, s As String, t As String, l As Long, k As Long, b As Byte, i As Integer, db As Double, v5 As Variant, "
        + "vl As Variant, vn As Variant, vs As Variant, vt As Variant, asx(1) As String, al(1) As Long\n";

    private const string Values = "s = \"5\": t = \"5 6\": l = 5: v5 = \"5\": vl = 5&: vn = 7: vs = \"10\": vt = True: asx(0) = \"5\": al(0) = 5\nOn Error Resume Next";

    private const int BatchSize = 50;

    private static readonly Lazy<string[][]> Rows = new(() => File
        .ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "SelectCaseKinds", "edges.txt"))
        .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray());

    public static TheoryData<int> Batches() => new(Enumerable.Range(0, (Rows.Value.Length + BatchSize - 1) / BatchSize));

    [Theory]
    [MemberData(nameof(Batches))]
    public async Task Every_edge_is_VB6s(int batch)
    {
        var rows = Rows.Value.Skip(batch * BatchSize).Take(BatchSize).ToArray();
        var program = new StringBuilder(Shared);
        for (var n = 0; n < rows.Length; n++)
            program.Append($"Private Sub S{n}()\n{Declared}{rows[n][1].Replace("\\n", "\n").Replace("@", Values)}\nDebug.Print r & IIf(Err.Number, \" e\" & Err.Number, \"\")\nEnd Sub\n");
        for (var n = 0; n < rows.Length; n++)
            program.Append($"S{n}\n");

        var culture = CultureInfo.GetCultureInfo("en-GB");
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            using (VbLocale.Use(culture))
                await RunClasses(program.ToString(), ("Pe", "Public Name As String\n"));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }

        var got = written.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()).ToArray();
        got.Should().HaveCount(rows.Length);
        // Joined, so that a failure names every row that differs.
        string.Join("\n", rows.Zip(got).Where(pair => pair.First[2] != pair.Second)
            .Select(pair => $"{pair.First[0]}: {pair.First[2]} in VB6, and {pair.Second} here")).Should().BeEmpty();
    }
}
