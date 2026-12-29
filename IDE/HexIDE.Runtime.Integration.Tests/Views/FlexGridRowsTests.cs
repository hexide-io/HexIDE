using System.Collections.Generic;
using System.IO;
using System.Linq;
using HexIDE.Integration.Tests;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Rows and columns of an MSFlexGrid that come, go and change places, with their looks, sizes and data (#9041). rows-program.txt is the program as VB6 ran it, SP6, native and p-code
/// alike (2026-12-26), and rows.txt what it wrote: in-box-controls-the-msflexgrid.md.
/// </summary>
public class FlexGridRowsTests
{
    private static string Data(string file) =>
        File.ReadAllText(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "FlexGrid", file)).ReplaceLineEndings("\n");

    [AvaloniaFact]
    public void Rows_and_columns_take_with_them_what_is_theirs()
    {
        var program = Data("rows-program.txt");
        var expected = Data("rows.txt").TrimEnd('\n').Split('\n');
        using var run = OptionTabStopTests.Start((MembersOfEveryControlTests.FormWith("MSFlexGrid", []) + "Private Sub Form_Load()\n    xMSFlexGrid.Move 60, 60, 5000, 3000\nEnd Sub\n" + program).ReplaceLineEndings("\r\n"));
        for (var i = 0; program.Contains($"Public Sub P{i}()"); i++)
        {
            run.Call("P" + i);
            run.Errors.Should().BeEmpty("P{0} has run", i);
        }
        var wrong = new List<string>();
        for (var i = 0; i < expected.Length; i++)
        {
            var actual = run.Printed.ElementAtOrDefault(i)?.TrimEnd();
            if (actual != expected[i]) wrong.Add($"VB6: {expected[i]}\n    is:  {actual}");
        }
        string.Join("\n", wrong).Should().BeEmpty();
        run.Printed.Should().HaveCount(expected.Length);
    }
}
