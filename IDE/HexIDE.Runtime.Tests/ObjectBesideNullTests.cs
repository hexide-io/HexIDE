using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// An object beside Null, and Abs of an object, from thirteen places that can hold one (#8155). VB6 SP6, native and p-code alike, on 2026-12-26: held by
/// a Variant, the sum is Null and raises nothing, and Abs raises what arithmetic does. Declared as an object, both raise the object's own error.
/// </summary>
public class ObjectBesideNullTests : BaseVBTestFixture
{
    public static TheoryData<string, string, long> Rows()
    {
        var rows = new TheoryData<string, string, long>();
        foreach (var (created, inAVariant, declared) in new[] { ("New Pe", 438L, 438L), ("Nothing", 13L, 91L), ("New Collection", 438L, 450L) })
        {
            foreach (var place in new[] { "v", "p", "q", "a(1)", "t.V", "h.F", "l.F", "l.G", "c(1)", "GV()" })
            {
                rows.Add(created, $"{place} + Null", 0);
                rows.Add(created, $"Abs({place})", inAVariant);
            }
            foreach (var place in new[] { "o", "oa(1)", "t.O" })
            {
                rows.Add(created, $"{place} + Null", declared);
                rows.Add(created, $"Abs({place})", declared);
            }
        }
        return rows;
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public async Task Each_place_answers_as_in_VB6(string created, string expression, long error)
    {
        await RunClasses($"""
            Private Type TT
                V As Variant
                O As Object
            End Type
            Public gK As Object
            Go
            Sub Go()
                Dim w As Variant
                Set gK = {created}
                Set w = gK
                Probe w, w
            End Sub
            Function GV() As Variant
                Set GV = gK
            End Function
            Sub Probe(p As Variant, ByVal q As Variant)
                Dim v As Variant, o As Object, a(2) As Variant, oa(2) As Object, t As TT, h As New Hf, l As Object, c As New Collection, r As Variant
                Set v = gK: Set o = gK: Set a(1) = gK: Set oa(1) = gK: Set t.V = gK: Set t.O = gK: Set h.F = gK: Set h.G = gK: Set l = h: c.Add gK
                r = "unset"
                On Error Resume Next
                r = {expression}
                Debug.Print Err.Number
                Debug.Print IsNull(r)
            End Sub

            """, ("Pe", "Public Name As String\n"), ("Hf", """
            Public F As Variant
            Private m As Variant
            Public Property Get G() As Variant
                Set G = m
            End Property
            Public Property Set G(ByVal x As Variant)
                Set m = x
            End Property

            """));

        AssertDebugLog([new Vb6Value(error), new Vb6Value(error == 0)]);
    }

    /// <summary>What <c>X op Null</c> and <c>Null op X</c> give, for fourteen operators and eleven kinds of X, from VB6's own log.</summary>
    [Fact]
    public async Task Each_operator_beside_Null_answers_as_in_VB6()
    {
        var names = new Dictionary<string, string>
        {
            ["Empty"] = "vE", ["Nothing in a Variant"] = "vN", ["a Collection in a Variant"] = "vC", ["a Nothing Object variable"] = "oX", ["a String 'abc'"] = "sA",
            ["an Error value"] = "vM", ["an array in a Variant"] = "vA", ["an object with one in a Variant"] = "vD", ["an object with one, typed"] = "oD",
            ["an object without a default member in a Variant"] = "vP", ["an object without one, typed"] = "oP",
        };
        var rows = File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "ObjectBesideNull", "rows.txt"))
            .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t')).ToArray();
        rows.Should().HaveCount(572);
        var program = new System.Text.StringBuilder("""
            Dim vC, vN, vP, vD, vA, vE, vM, vZ, oX As Object, oP As New Pn, oD As New Pd, sA As String
            Go
            Function A(ByVal v As Variant) As String
                If IsNull(v) Then A = "Null" Else A = TypeName(v) & " " & v
            End Function
            Sub P(s As String)
                If Err.Number Then Debug.Print "e" & Err.Number Else Debug.Print s
                Err.Clear
            End Sub
            Sub Go()
                Dim s As String
                Set vC = New Collection: Set vN = Nothing: Set vP = New Pn: Set vD = New Pd: vA = Array(1, 2): vM = CVErr(5): vZ = Null: sA = "abc"
                On Error Resume Next

            """);
        foreach (var row in rows)
        {
            var (x, held) = (names[row[1]], row[3] == "Null" ? "Null" : "vZ");
            var (left, right) = row[2] == "X op Null" ? (x, held) : (held, x);
            program.Append($"s = A({left} {row[0]} {right}): P s\n");
        }
        program.Append("End Sub\n");

        await RunClasses(program.ToString(), ("Pn", "Public Name As String\n"),
            ("Pd", "Public Property Get V() As Long\nAttribute V.VB_UserMemId = 0\nV = 5\nEnd Property\n"));

        string.Join("\n", rows.Zip(debug, (row, given) => (row, given: ((string)given.Value!).TrimEnd())).Where(pair => pair.row[4] != pair.given)
            .Select(pair => $"{string.Join(" | ", pair.row)}, here {pair.given}")).Should().BeEmpty();
        debug.Should().HaveCount(rows.Length);
    }
}
