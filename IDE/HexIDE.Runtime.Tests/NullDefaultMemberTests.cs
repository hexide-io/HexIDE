using System.Text;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// An object whose default property is Null, where a value is wanted: 94 in some functions and in every condition that a plain Null passes as False. And an
/// index on an object whose default property takes none. Each row is what VB6 SP6 answered in p-code, on 2026-12-26.
/// </summary>
public class NullDefaultMemberTests : BaseVBTestFixture
{
    private const string Nd = """
        Public V As Variant
        Public Property Get D() As Variant
        Attribute D.VB_UserMemId = 0
        If IsObject(V) Then Set D = V Else D = V
        End Property
        Public Property Let D(ByVal x As Variant)
        V = x
        End Property

        """;

    private const string Helpers = """
        Public Function NdOf(ByVal x As Variant) As Nd
        Set NdOf = New Nd
        If IsObject(x) Then Set NdOf.V = x Else NdOf.V = x
        End Function
        Public Function Cl() As Collection
        Set Cl = New Collection: Cl.Add 11: Cl.Add 22, "k"
        End Function
        Public Function Tx(x As Variant) As String
        On Error Resume Next
        Tx = TypeName(x)
        If Not IsObject(x) And Not IsArray(x) And Not IsNull(x) Then Tx = Tx & " " & CStr(x)
        End Function

        """;

    private static readonly (string Name, string Declared)[] Holders =
        [("v", "Dim v As Variant\nSet v = "), ("o", "Dim o As Object\nSet o = "), ("n", "Dim n As Nd\nSet n = "), ("h.V", "Dim h As New Nd\nSet h.V = "), ("z", "Dim z As Variant\nz = ")];

    private static string[][] Rows(string file) =>
        [.. File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "NullDefault", file)).Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('\t'))];

    [Fact]
    public async Task In_a_function_or_a_condition()
    {
        var rows = Rows("functions.txt");
        rows.Should().HaveCount(116);
        await Answer([.. from row in rows
            from holder in Enumerable.Range(0, Holders.Length)
            // Format's own second argument as an object isn't implemented (#174), and says so.
            where row[0] != "r = Format(1, {a})" || Holders[holder].Name == "z"
            let statement = row[0].Replace("{a}", Holders[holder].Name).Replace('|', '\n')
            select (statement, Holders[holder].Declared + (Holders[holder].Name == "z" ? "Null" : "NdOf(Null)") + "\nOn Error Resume Next\n" + statement, row[holder + 1])]);
    }

    [Fact]
    public async Task With_an_index()
    {
        var rows = Rows("indexes.txt");
        rows.Should().HaveCount(120);
        await Answer([.. from row in rows
            let declared = Holders.Single(holder => row[0].StartsWith(holder.Name + "(")).Declared
            select ($"{row[0]} of {row[1]}", $"{declared}NdOf({row[1]})\nOn Error Resume Next\nr = {row[0]}", row[2])]);
    }

    private async Task Answer((string Name, string Statements, string Expected)[] rows)
    {
        var program = new StringBuilder(Helpers);
        for (var i = 0; i < rows.Length; i++)
            program.Append($"Sub S{i}()\nDim r As Variant, i As Long\n{rows[i].Statements}\nDebug.Print Err.Number & \" \" & Tx(r)\nEnd Sub\n");
        for (var i = 0; i < rows.Length; i++)
            program.Append($"S{i}\n");

        await RunClasses(program.ToString(), ("Nd", Nd));

        debug.Should().HaveCount(rows.Length);
        string.Join("\n", rows.Zip(debug, (row, line) => (row, Here: ((string)line.Value!).TrimEnd())).Where(x => x.row.Expected != x.Here)
            .Select(x => $"{x.row.Name}: VB6 {x.row.Expected}, here {x.Here}")).Should().BeEmpty();
    }
}
