using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// An MSFlexGrid's columns and rows sized with the mouse (#9046). sizing.txt is what VB6 SP6 did, native and p-code (2026-12-26): how the grid was set up, AllowUserResizing,
/// where the button went down in the grid's client area, how far it went, and then every size, the events and the selection. in-box-controls-the-msflexgrid.md.
/// </summary>
public class FlexGridSizingTests
{
    private const string Program = """
        Private ev As String
        Private Function Where() As String
            Where = "(" & xMSFlexGrid.Row & "," & xMSFlexGrid.Col & "-" & xMSFlexGrid.RowSel & "," & xMSFlexGrid.ColSel & ")"
        End Function
        Private Sub xMSFlexGrid_LeaveCell(): ev = ev & " LeaveCell" & Where: End Sub
        Private Sub xMSFlexGrid_EnterCell(): ev = ev & " EnterCell" & Where: End Sub
        Private Sub xMSFlexGrid_RowColChange(): ev = ev & " RowColChange" & Where: End Sub
        Private Sub xMSFlexGrid_SelChange(): ev = ev & " SelChange" & Where: End Sub
        Private Sub xMSFlexGrid_Scroll(): ev = ev & " Scroll" & Where: End Sub
        Private Sub xMSFlexGrid_Click(): ev = ev & " Click" & Where: End Sub
        Private Sub xMSFlexGrid_DblClick(): ev = ev & " DblClick" & Where: End Sub
        Private Sub xMSFlexGrid_MouseDown(Button As Integer, Shift As Integer, x As Single, y As Single)
            ev = ev & " MouseDown" & xMSFlexGrid.MouseRow & "," & xMSFlexGrid.MouseCol & Where
        End Sub
        Private Sub xMSFlexGrid_MouseUp(Button As Integer, Shift As Integer, x As Single, y As Single): ev = ev & " MouseUp" & Where: End Sub
        Private Sub Form_Load()
            xMSFlexGrid.Move 60, 60, 6200, 3400
        End Sub
        Private Sub Fresh(ByVal rs As Long, ByVal cs As Long)
            With xMSFlexGrid
                .Redraw = True: .RowHeightMin = 0: .FixedRows = 0: .FixedCols = 0: .Rows = 0: .Cols = 0
                .Rows = rs: .Cols = cs: .FixedRows = 1: .FixedCols = 1: .Row = 1: .Col = 1
            End With
        End Sub
        Public Sub Report()
            Dim i As Long, s As String
            With xMSFlexGrid
                For i = 0 To .Cols - 1: s = s & .ColWidth(i) & " ": Next
                s = s & "/"
                For i = 0 To .Rows - 1: s = s & " " & .RowHeight(i): Next
                Debug.Print s & "~" & Trim$(ev) & "~" & Mid$(Where, 2, Len(Where) - 2)
            End With
            ev = ""
        End Sub

        """;

    private static OptionTabStopTests.Run Open(IEnumerable<string> prepare) => OptionTabStopTests.Start((MembersOfEveryControlTests.FormWith("MSFlexGrid", []) + Program
        + string.Concat(prepare.Select((statements, i) => $"Public Sub P{i}()\n    With xMSFlexGrid\n        {statements}\n    End With\n    ev = \"\"\nEnd Sub\n"))).ReplaceLineEndings("\r\n"));

    /// <summary>A place in the grid as VB6 counts it, from inside its border.</summary>
    private static Point At(OptionTabStopTests.Run run, double x, double y) =>
        run.Window.GetVisualDescendants().OfType<VBMSFlexGrid>().Single().TranslatePoint(new Point(x + 2.5, y + 2.5), run.Window)!.Value;

    private static void Elsewhere(OptionTabStopTests.Run run)
    {
        // So that the next press isn't another one of a double click.
        run.Window.MouseMove(new Point(1, 1));
        run.Window.MouseDown(new Point(1, 1), MouseButton.Right);
        run.Window.MouseUp(new Point(1, 1), MouseButton.Right);
    }

    private static void Drag(OptionTabStopTests.Run run, int x, int y, int dx, int dy, RawInputModifiers held = RawInputModifiers.None)
    {
        run.Window.MouseMove(At(run, x, y), held);
        run.Window.MouseDown(At(run, x, y), MouseButton.Left, held);
        if ((dx, dy) != (0, 0))
        {
            run.Window.MouseMove(At(run, x + dx / 2, y + dy / 2), held | RawInputModifiers.LeftMouseButton);
            run.Window.MouseMove(At(run, x + dx, y + dy), held | RawInputModifiers.LeftMouseButton);
        }
        run.Window.MouseUp(At(run, x + dx, y + dy), MouseButton.Left, held);
    }

    [AvaloniaFact]
    public void Columns_and_rows_are_sized_by_their_headings_edges()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "FlexGrid", "sizing.txt")).Select(line => line.Split('~')).ToArray();
        lines.Should().HaveCountGreaterThan(90);
        using var run = Open(lines.Select(line => $"{line[0]}: .AllowUserResizing = {line[1][0]}"));
        var wrong = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            Elsewhere(run);
            run.Call("P" + i);
            run.Window.UpdateLayout();
            var place = lines[i][1].Split(' ').Select(int.Parse).ToArray();
            Drag(run, place[1], place[2], place[3], place[4]);
            run.Call("Report");
            var expected = string.Join('~', lines[i][2..]);
            if (run.Printed[^1] != expected) wrong.Add($"{lines[i][0]}, {lines[i][1]}\n    VB6: {expected}\n    is:  {run.Printed[^1]}");
        }
        run.Errors.Should().BeEmpty();
        string.Join("\n", wrong).Should().BeEmpty();
    }

    /// <summary>All measured but for the pointer's shape elsewhere, which is the grid's own MousePointer.</summary>
    [AvaloniaFact]
    public void An_edge_there_and_back_with_Shift_and_with_the_right_button()
    {
        using var run = Open(["Fresh 5, 4: .AllowUserResizing = 3"]);
        var grid = run.Window.GetVisualDescendants().OfType<VBMSFlexGrid>().Single();
        void Begin()
        {
            Elsewhere(run);
            run.Call("P0");
            run.Window.UpdateLayout();
        }

        // To where the pointer is in the end, one pixel less than it was: the press was on the last pixel but one.
        Begin();
        run.Window.MouseMove(At(run, 127, 8));
        grid.Cursor!.ToString().Should().Be("SizeWestEast");
        run.Window.MouseDown(At(run, 127, 8), MouseButton.Left);
        run.Window.MouseMove(At(run, 150, 8), RawInputModifiers.LeftMouseButton);
        run.Window.MouseMove(At(run, 127, 8), RawInputModifiers.LeftMouseButton);
        run.Window.MouseUp(At(run, 127, 8), MouseButton.Left);
        run.Call("Report");
        run.Printed[^1].Should().Be("960 945 960 960 / 240 240 240 240 240~~1,1-1,1");
        run.Window.MouseMove(At(run, 90, 100));
        (grid.Cursor?.ToString() ?? "none").Should().NotStartWith("Size");
        run.Window.MouseMove(At(run, 8, 31));
        grid.Cursor!.ToString().Should().Be("SizeNorthSouth");

        Begin();
        Drag(run, 127, 8, 30, 0, RawInputModifiers.Shift);
        run.Call("Report");
        run.Printed[^1].Should().Be("960 960 960 960 / 240 240 240 240 240~~1,1-1,1");

        Begin();
        run.Window.MouseMove(At(run, 127, 8));
        run.Window.MouseDown(At(run, 127, 8), MouseButton.Right);
        run.Window.MouseMove(At(run, 157, 8), RawInputModifiers.RightMouseButton);
        run.Window.MouseUp(At(run, 157, 8), MouseButton.Right);
        run.Call("Report");
        run.Printed[^1].Should().Be("960 960 960 960 / 240 240 240 240 240~MouseDown0,1(1,1-1,1) MouseUp(1,1-1,1) Click(1,1-1,1)~1,1-1,1");

        // Two clicks on it are a double click, and size nothing.
        Begin();
        run.Window.MouseMove(At(run, 127, 8));
        for (var i = 0; i < 2; i++)
        {
            run.Window.MouseDown(At(run, 127, 8), MouseButton.Left);
            run.Window.MouseUp(At(run, 127, 8), MouseButton.Left);
        }
        run.Call("Report");
        run.Printed[^1].Should().Be("960 960 960 960 / 240 240 240 240 240~DblClick(1,1-1,1) MouseUp(1,1-1,1)~1,1-1,1");
        run.Errors.Should().BeEmpty();
    }
}
