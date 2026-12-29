using System.IO;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A For Each whose variable is a parameter: As Object it ends as Nothing, and an untyped one that stands for the caller's object variable can't be used (#7865). Before those,
/// what an As Object parameter takes while the procedure runs (#9049). VB6 SP6, native and p-code alike (2026-12-26): implements-and-interface-typed-variables.md.
/// </summary>
public class ForEachParametersTests : BaseVBTestFixture
{
    private static string Data(string name) =>
        File.ReadAllText(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "ForEachParameters", name)).ReplaceLineEndings("\n");

    [Fact]
    public async Task Every_row_answers_as_in_VB6()
    {
        var rows = Data("rows.txt").TrimEnd('\n').Split('\n').Select(line => line.Split('\t')).ToArray();
        var table = rows.Where(row => row.Length == 2).ToArray();
        var loops = rows.Where(row => row.Length == 3).ToArray();
        var program = new System.Text.StringBuilder(Data("helpers.bas"));
        for (var i = 0; i < loops.Length; i++)
            program.Append($"Sub T{i}()\nOn Error Resume Next\n{Start}\n{loops[i][0]}\nErr.Clear\n{loops[i][1]}\nRow \"\", \"\"\nEnd Sub\n");

        await RunModulesAndClasses(program + "\nFirst\n" + string.Join("\n", loops.Select((_, i) => $"T{i}")) + "\n", [],
            [("Class1", "Public N As Long\n"), ("Class2", "Public N As Long\n")]);

        debug.Should().HaveCount(rows.Length);
        string.Join("\n", rows.Select((row, i) => (Row: row, VB6: i < table.Length ? row[1] : "| " + row[2], Is: (debug[i].Value as string ?? "").Trim())).Where(x => x.Is != x.VB6.Trim())
            .Select(x => $"{string.Join(" // ", x.Row[..^1])}: VB6 {x.VB6}\n    is {x.Is}")).Should().BeEmpty();
    }

    // i has two objects of one class, m has one of another class between two, and e is empty.
    private const string Start = "Dim c As Class1, q As Object, v As Variant, i As New Collection, e As New Collection, m As New Collection, w As Class1, t1 As T, a(1) As Class1, ao(1) As Object, av(1) As Variant\nSet w = New Class1: w.N = 9: i.Add New Class1: i.Add New Class1: m.Add New Class1: m.Add New Class2: m.Add New Class1: i(2).N = 1";
}
