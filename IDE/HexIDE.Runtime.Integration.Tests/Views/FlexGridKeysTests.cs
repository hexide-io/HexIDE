using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// An MSFlexGrid's keys and clicks, from every edge and in every SelectionMode (#9035). Every line of the two files is VB6's own answer to real keys and real clicks, SP6,
/// native and p-code (2026-12-26): in-box-controls-the-msflexgrid.md.
/// </summary>
public class FlexGridKeysTests
{
    private static string[] Lines(string file) => File.ReadAllLines(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "FlexGrid", file));

    private static string Events(params string[] names) =>
        string.Concat(names.Select(name => $"Private Sub xMSFlexGrid_{name}(): ev = ev & \" {name}\" & Where: End Sub\n"));

    private static OptionTabStopTests.Run Open(string where, IEnumerable<string> prepare)
    {
        var code = new StringBuilder($"""
            Private ev As String
            Private Function Where() As String
                {where}
            End Function

            """);
        code.Append(Events("LeaveCell", "EnterCell", "RowColChange", "SelChange", "Scroll", "Click", "DblClick"));
        code.Append("""
            Private Sub xMSFlexGrid_MouseDown(Button As Integer, Shift As Integer, x As Single, y As Single)
                ev = ev & " MouseDown" & xMSFlexGrid.MouseRow & "," & xMSFlexGrid.MouseCol & Where
            End Sub
            Private Sub xMSFlexGrid_MouseUp(Button As Integer, Shift As Integer, x As Single, y As Single)
                ev = ev & " MouseUp" & Where
            End Sub
            Private Sub Form_Load()
                xMSFlexGrid.Move 60, 60, 5000, 3000
            End Sub
            Public Sub Report()
                With xMSFlexGrid
                    Debug.Print ev & " | " & .Row & " " & .Col & " " & .RowSel & " " & .ColSel & " top " & .TopRow & " left " & .LeftCol
                End With
                ev = ""
            End Sub

            """);
        foreach (var (statements, i) in prepare.Select((statements, i) => (statements, i)))
            code.Append($"Public Sub P{i}()\n    On Error Resume Next\n    With xMSFlexGrid\n        {statements}\n    End With\n    ev = \"\"\nEnd Sub\n");
        return OptionTabStopTests.Start((MembersOfEveryControlTests.FormWith("MSFlexGrid", []) + code).ReplaceLineEndings("\r\n"));
    }

    private static string Prepare(string rows, string cols, string fixedRows, string fixedCols, string mode, string at, string more = "")
    {
        var cell = at.Split(',', '-');
        // A grid with nothing but fixed rows is left by one that had another.
        var (first, then) = rows == fixedRows ? (int.Parse(rows) + 1 + "", $": .Rows = {rows}") : (rows, "");
        return $".SelectionMode = 0: .FixedRows = 0: .FixedCols = 0: .Rows = {first}: .Cols = {cols}: .FixedRows = {fixedRows}: .FixedCols = {fixedCols}{then}: .SelectionMode = {mode}{more}\n"
            + $"        .TopRow = {fixedRows}: {(cols == fixedCols ? "" : $".LeftCol = {fixedCols}: ")}.Row = {cell[0]}: .Col = {cell[1]}: .RowSel = {cell[2]}: .ColSel = {cell[3]}";
    }

    private static readonly Dictionary<string, PhysicalKey> KeyNames = new()
    {
        ["UP"] = PhysicalKey.ArrowUp, ["DOWN"] = PhysicalKey.ArrowDown, ["LEFT"] = PhysicalKey.ArrowLeft, ["RIGHT"] = PhysicalKey.ArrowRight,
        ["HOME"] = PhysicalKey.Home, ["END"] = PhysicalKey.End, ["PGUP"] = PhysicalKey.PageUp, ["PGDN"] = PhysicalKey.PageDown,
    };

    /// <summary>
    /// In keys-unclicked.txt nobody had clicked in the grid yet. VB6 then raises no SelChange for a selection that only a Shift key or SelectionMode widened, and does so
    /// after the first click (measured, #9041). HexIDE always raises it, as the documentation has it.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("0", "keys.txt")]
    [InlineData("1", "keys.txt")]
    [InlineData("2", "keys.txt")]
    [InlineData("0", "keys-unclicked.txt")]
    [InlineData("1", "keys-unclicked.txt")]
    [InlineData("2", "keys-unclicked.txt")]
    public void Every_key_from_every_edge(string mode, string file)
    {
        var lines = Lines(file).Select(line => Regex.Match(line, @"^(\d+)x(\d+) (\d),(\d) (\d) (\S+) (\+?)(\^?)(%?)\{(\w+)\} >(.*)$")).Where(line => line.Groups[5].Value == mode).ToArray();
        lines.Should().HaveCountGreaterThan(file == "keys.txt" ? 150 : 15);
        using var run = Open("Where = \"\"", lines.Select(line => Prepare(line.Groups[1].Value, line.Groups[2].Value, line.Groups[3].Value, line.Groups[4].Value, mode, line.Groups[6].Value,
            // VB6 had one high row in the grids with two fixed columns.
            $": .RowHeight(3) = {(line.Groups[4].Value == "2" ? 900 : 240)}")));
        run.Window.GetVisualDescendants().OfType<VBMSFlexGrid>().Single().Focus();
        var wrong = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            run.Call("P" + i);
            run.Window.UpdateLayout();
            run.Call("Report");
            run.Press(KeyNames[lines[i].Groups[10].Value], (lines[i].Groups[7].Length > 0 ? RawInputModifiers.Shift : 0) | (lines[i].Groups[8].Length > 0 ? RawInputModifiers.Control : 0)
                | (lines[i].Groups[9].Length > 0 ? RawInputModifiers.Alt : 0));
            run.Call("Report");
            var told = file == "keys.txt" ? run.Printed[^1] : Regex.Replace(run.Printed[^1], @"(?<!LeaveCell(?: Scroll)*) SelChange", "");
            if (told != lines[i].Groups[11].Value) wrong.Add($"{lines[i].Value}\n    is:{run.Printed[^1]}");
        }
        run.Errors.Should().BeEmpty();
        string.Join("\n", wrong).Should().BeEmpty();
    }

    // Where the clicks of the file landed. VB6's were three pixels further down, for the control's border, so the one meant for row 12 hit row 11.
    private static readonly Dictionary<string, Point> Places = new()
    {
        ["corner"] = new(10, 8), ["header 1"] = new(80, 8), ["header 3"] = new(210, 8), ["row head 1"] = new(10, 24), ["row head 3"] = new(10, 56), ["cell 1,1"] = new(80, 24),
        ["cell 2,2"] = new(150, 40), ["cell 3,3"] = new(210, 56), ["under the rows, 1"] = new(80, 120), ["under the row heads"] = new(10, 120), ["right of row 1"] = new(300, 24),
        ["right of the header"] = new(300, 8), ["beyond both"] = new(300, 120), ["cell 5,1"] = new(80, 88), ["cell 12,3"] = new(210, 190), ["1,1"] = new(80, 24), ["3,3"] = new(210, 56),
        ["under the rows"] = new(80, 120),
    };

    [AvaloniaTheory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("2")]
    public void Clicks_and_drags_in_and_beside_the_cells(string mode)
    {
        var lines = Lines("clicks.txt").Select(line => Regex.Match(line, @"^(\d) (\w+) (\d+) (\w+) (.*?) >(.*)$")).Where(line => line.Groups[1].Value == mode).ToArray();
        lines.Should().HaveCountGreaterThan(80);
        using var run = Open("Where = \"(\" & xMSFlexGrid.Row & \",\" & xMSFlexGrid.Col & \"-\" & xMSFlexGrid.RowSel & \",\" & xMSFlexGrid.ColSel & \")\"",
            lines.Select(line => Prepare(line.Groups[3].Value, "4", "1", "1", mode, "2,2-2,2", $": .AllowBigSelection = {line.Groups[2].Value}")));
        var grid = run.Window.GetVisualDescendants().OfType<VBMSFlexGrid>().Single();
        Point At(string place) => grid.TranslatePoint(Places[place], run.Window)!.Value;
        var wrong = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            var (how, place) = (lines[i].Groups[4].Value, lines[i].Groups[5].Value);
            // Away from the last place, so that the press isn't another one of a double click.
            run.Window.MouseMove(new Point(1, 1));
            run.Window.MouseDown(new Point(1, 1), MouseButton.Right);
            run.Window.MouseUp(new Point(1, 1), MouseButton.Right);
            run.Call("P" + i);
            run.Window.UpdateLayout();
            run.Call("Report");
            var modifiers = how == "shift" ? RawInputModifiers.Shift : RawInputModifiers.None;
            var ends = place.Split(" to ");
            run.Window.MouseMove(At(ends[0]), modifiers);
            run.Window.MouseDown(At(ends[0]), MouseButton.Left, modifiers);
            if (how == "drag")
            {
                run.Window.MouseMove((At(ends[0]) + At(ends[1])) / 2, RawInputModifiers.LeftMouseButton);
                run.Window.MouseMove(At(ends[1]), RawInputModifiers.LeftMouseButton);
            }
            run.Window.MouseUp(At(ends[^1]), MouseButton.Left, modifiers);
            if (how == "double")
            {
                run.Window.MouseDown(At(place), MouseButton.Left);
                run.Window.MouseUp(At(place), MouseButton.Left);
            }
            run.Call("Report");
            var expected = lines[i].Groups[6].Value.Replace(" /", "");
            if (run.Printed[^1] != expected) wrong.Add($"{lines[i].Value}\n    is:{run.Printed[^1]}");
        }
        run.Errors.Should().BeEmpty();
        string.Join("\n", wrong).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("xMSFlexGrid.Rows = 2", "1 3")]
    [InlineData("xMSFlexGrid.Rows = 1", "0 3")]
    [InlineData("xMSFlexGrid.Cols = 2", "3 1")]
    [InlineData("xMSFlexGrid.FixedRows = 0: xMSFlexGrid.Rows = 0", "0 3")]
    public void A_LeaveCell_that_takes_the_cell_away_leaves_a_key_and_a_click_at_the_last_one(string taken, string cell)
    {
        foreach (var click in new[] { false, true })
        {
            using var run = OptionTabStopTests.Start((MembersOfEveryControlTests.FormWith("MSFlexGrid", []) + $"""
                Private Sub Form_Load()
                    With xMSFlexGrid
                        .Move 60, 60, 5000, 3000
                        .Rows = 4: .Cols = 4: .Row = 1: .Col = 1
                    End With
                End Sub
                Private Sub xMSFlexGrid_LeaveCell()
                    {taken}
                End Sub
                Public Sub Report()
                    Debug.Print xMSFlexGrid.Row & " " & xMSFlexGrid.Col
                End Sub

                """).ReplaceLineEndings("\r\n"));
            var grid = run.Window.GetVisualDescendants().OfType<VBMSFlexGrid>().Single();
            grid.Focus();
            var at = grid.TranslatePoint(Places["3,3"], run.Window)!.Value;
            if (click)
            {
                run.Window.MouseDown(at, MouseButton.Left);
                run.Window.MouseMove(at + new Point(2, 2), RawInputModifiers.LeftMouseButton);
                run.Window.MouseUp(at, MouseButton.Left);
            }
            else run.Press(PhysicalKey.End, RawInputModifiers.Control);
            run.Press(PhysicalKey.ArrowDown);
            run.Call("Report");
            run.Errors.Should().BeEmpty();
            run.Printed[^1].Should().Be(cell);
        }
    }
    /// <summary>Page Up and Page Down count the rows that fit from the current one on, whatever their heights (measured, #9041).</summary>
    [AvaloniaFact]
    public void Pages_of_rows_with_several_heights()
    {
        var lines = Lines("keys-unclicked.txt").Select(line => Regex.Match(line, @"^mixed (\d+) (\d+) (\+?)(\^?)\{(\w+)\} > (.*)$")).Where(line => line.Success).ToArray();
        lines.Should().HaveCount(52);
        using var run = Open("Where = \"\"", lines.Select(line =>
            $".SelectionMode = 0: .Rows = 40: .Cols = 4: .RowHeight(5) = 900: .RowHeight(12) = 900: .RowHeight(20) = 1500: .RowHeight(21) = 0: .RowHeight(22) = 0: .Row = {line.Groups[1].Value}: .Col = 1: .TopRow = {line.Groups[2].Value}"));
        run.Window.GetVisualDescendants().OfType<VBMSFlexGrid>().Single().Focus();
        var wrong = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            run.Call("P" + i);
            run.Window.UpdateLayout();
            run.Press(KeyNames[lines[i].Groups[5].Value], (lines[i].Groups[3].Length > 0 ? RawInputModifiers.Shift : 0) | (lines[i].Groups[4].Length > 0 ? RawInputModifiers.Control : 0));
            run.Call("Report");
            var found = Regex.Match(run.Printed[^1], @"\| (\d+) \d+ (\d+) \d+ top (\d+)");
            if ($"{found.Groups[1].Value} {found.Groups[2].Value} {found.Groups[3].Value}" != lines[i].Groups[6].Value) wrong.Add($"{lines[i].Value}\n    is:{run.Printed[^1]}");
        }
        string.Join("\n", wrong).Should().BeEmpty();
    }
}
