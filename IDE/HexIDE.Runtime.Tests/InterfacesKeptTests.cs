using System.IO;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A reference to an interface in an Object: given an object by a Property Let, and handed to a ByRef parameter As another class or interface, whose converted copy goes
/// back into the caller's variable (#7865, #8422). Each row is what VB6 SP6 wrote, as p-code (2026-12-26): implements-and-interface-typed-variables.md.
/// </summary>
public class InterfacesKeptTests : BaseVBTestFixture
{
    private static string Data(string name) =>
        File.ReadAllText(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "InterfacesKept", name)).ReplaceLineEndings("\n");

    [Fact]
    public async Task Every_row_answers_as_in_VB6()
    {
        var lines = Data("rows.txt").TrimEnd('\n').Split('\n');
        var declarations = lines.Where(line => line[1] == ':').ToDictionary(line => line[0], line => line[3..]);
        var rows = lines.Skip(declarations.Count).Select(line => line.Split('\t')).ToArray();
        var program = new System.Text.StringBuilder(Prints).Append(Data("helpers.bas"));
        for (var i = 0; i < rows.Length; i++)
        {
            var seen = rows[i][2].StartsWith("Seen ", StringComparison.Ordinal) ? Everything.Replace("*", rows[i][2][5..]) : rows[i][2];
            program.Append($"Sub T{i}()\nOn Error Resume Next\n{declarations[rows[i][0][0]]}: tr = \"\"\nErr.Clear\n{rows[i][1]}\nP \"e\" & Err.Number: Err.Clear\n{seen}\nDebug.Print tr\nEnd Sub\n");
        }

        await RunModulesAndClasses(program + "\n" + string.Join("\n", rows.Select((_, i) => $"T{i}")) + "\n",
            [("D", Data("D.bas"))], [.. Data("classes.txt").Split("=== ", StringSplitOptions.RemoveEmptyEntries).Select(text => (text[..text.IndexOf('\n')], text[(text.IndexOf('\n') + 1)..]))]);

        debug.Should().HaveCount(rows.Length);
        string.Join("\n", rows.Select((row, i) => (Row: row, Answer: debug[i].Value as string ?? "")).Where(x => x.Answer.Trim() != x.Row[3])
            .Select(x => $"{x.Row[1]}: VB6 {x.Row[3]}\n    is {x.Answer.Trim()}")).Should().BeEmpty();
    }

    private const string Everything = "P TypeName(*): Err.Clear: P *.Radius: P \"e\" & Err.Number: Err.Clear: *.Draw: P \"e\" & Err.Number: Err.Clear: P *.V: P \"e\" & Err.Number: Err.Clear";

    private const string Prints = "Type Rec\nO As Object\nEnd Type\nDim tr As String\nDim mo As Object\nPublic Sub P(ByVal s As String)\ntr = tr & \" \" & s\nEnd Sub\n";
}
