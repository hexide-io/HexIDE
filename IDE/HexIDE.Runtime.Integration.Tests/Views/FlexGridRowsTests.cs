using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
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
        var expected = AShortListStays(Data("rows.txt").TrimEnd('\n').Split('\n'));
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

    // The programs' grid once had more rows than it has room for, and there VB6 goes on scrolling a list that fits. Here it stays on its first row, as VB6 has it in a new grid,
    // with no heading, one, two or three (on purpose, #9041). 12 rows of 240 fit into the 2940 there are, and 13 don't.
    internal static string[] AShortListStays(string[] rows)
    {
        for (var i = 0; i < rows.Length; i++)
            if (Regex.Match(rows[i], @"^TopRow = \d+ of (\d+) > [^p]*(pos)?") is { Success: true } one && int.Parse(one.Groups[1].Value) is <= 12 and var count)
            {
                rows[i] = rows[i][..(rows[i].IndexOf('>') + 1)] + " 1 drawn 1" + (one.Groups[2].Success ? $" pos {240 * (count - 1)}" : "");
                rows[i + 1] = "   Rows + 1 > 1, back > 1";
            }
            // The log's grid has no heading.
            else if (Regex.Match(rows[i], @"^log line (\d+) > top ") is { Success: true } line && int.Parse(line.Groups[1].Value) <= 11)
                rows[i] = line.Value + "0";
            else if (rows[i].StartsWith("TopRow = 4 > e0 Scroll(2,1-2,1)"))
                rows[i] = rows[i].Replace(" Scroll(2,1-2,1)", "").Replace(" | 4 1", " | 1 1");
            else if (rows[i].StartsWith("TopRow = 2 > e0 Scroll(2,2-2,2) | cell 2,2 at 1965 285 "))
                rows[i] = rows[i].Replace(" Scroll(2,2-2,2)", "").Replace(" 1965 285 ", " 1965 525 ").Replace(" 0/240/0 240/240/-1 480/240/-1 720/240/-1 cols", " 240/240/-1 480/240/-1 720/240/-1 960/240/-1 cols").Replace("| top 2 ", "| top 1 ");
        return rows;
    }

    // A log: AddItem and TopRow = Rows - 1, in a new grid as VB6 SP6 answered, native and p-code alike, shown or only loaded (2026-12-28, #9041), and in the same grid once more. The
    // second time VB6 gives 1 2 3 4 5 6 7 8 9 10 11 2 3 4 with two columns, and the same as the first time with twelve.
    [AvaloniaTheory]
    [InlineData(2, true, "1 1 1 1 1 1 1 1 1 1 1 2 3 4")]
    [InlineData(2, false, "1 1 1 1 1 1 1 1 1 1 1 2 3 4")]
    [InlineData(12, true, "1 1 1 1 1 1 1 1 1 1 2 3 4 5")]
    public void A_log_shows_all_its_lines_until_the_grid_is_full(int cols, bool pumps, string topRows)
    {
        using var run = OptionTabStopTests.Start(MembersOfEveryControlTests.FormWith("MSFlexGrid", []) + $"""
            Private Sub Form_Load()
                xMSFlexGrid.Move 60, 60, 5000, 3000: xMSFlexGrid.Cols = {cols}
            End Sub
            Public Sub Log1()
                Dim i As Long, s As String
                With xMSFlexGrid
                    .Rows = 1
                    For i = 1 To 14
                        .AddItem "line " & i
                        {(pumps ? "DoEvents" : "")}
                        .TopRow = .Rows - 1
                        s = s & " " & .TopRow
                    Next
                End With
                Debug.Print Mid$(s, 2)
            End Sub

            """);
        run.Call("Log1");
        run.Call("Log1");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(topRows, topRows);
    }
}
