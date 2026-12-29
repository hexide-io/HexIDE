using System;
using System.Linq;
using Avalonia;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace HexIDE.Runtime.BuiltinControls;

// AllowUserResizing: a column taken by its heading's right edge, and a row by its heading's lower one. The measurements are in
// in-box-controls-the-msflexgrid.md, "Settings, places and sizing with the mouse" (#9046).
public sealed partial class VBMSFlexGrid
{
    private (bool Column, int Index, double Start)? taken;
    private double? pulledTo;
    private IDisposable? edgeCursor;
    private bool? cursorIsForColumn;

    /// <summary>The button went down on an edge. The program is told of nothing until the next press.</summary>
    internal bool IsSizing { get; private set; }

    private (bool Column, int Index, double Start)? EdgeAt(Point at)
    {
        at -= new Point(Edge, Edge);
        if (!new Rect(viewport).Contains(at)) return null;
        var how = Model.Appearance["allowuserresizing"];
        // The corner has both edges, and its column goes first.
        if (how is 1 or 3 && at.Y < FixedHeight && EdgeNear(at.X, Model.Cols, Model.FixedCols, Model.LeftCol, viewport.Width, ColSize) is { } column)
            return (true, column.Index, column.Start);
        return how is 2 or 3 && at.X < FixedWidth && EdgeNear(at.Y, Model.Rows, Model.FixedRows, Model.TopRow, viewport.Height, RowSize) is { } row
            ? (false, row.Index, row.Start) : null;
    }

    // The last two pixels of a cell, and the first one of the next, but not of the first one that isn't fixed.
    private static (int Index, double Start)? EdgeNear(double at, int count, int fixedCount, int first, double room, Func<int, double> size)
    {
        var cells = Axis(count, fixedCount, first, room, size).ToArray();
        var under = Array.FindIndex(cells, cell => at >= cell.Position && at < cell.Position + cell.Size);
        if (under < 0) return null;
        if (at >= cells[under].Position + cells[under].Size - 2) return (cells[under].Index, cells[under].Position);
        return under > 0 && at < cells[under].Position + 1 && cells[under].Index != first ? (cells[under - 1].Index, cells[under - 1].Position) : null;
    }

    private bool TakeEdge(PointerPressedEventArgs e)
    {
        taken = null;
        pulledTo = null;
        IsSizing = e.ClickCount % 2 != 0 && EdgeAt(e.GetPosition(this)) is not null;
        // With Shift it does nothing at all.
        if (IsSizing && !e.KeyModifiers.HasFlag(KeyModifiers.Shift)) taken = EdgeAt(e.GetPosition(this));
        return IsSizing;
    }

    private bool DragEdge(PointerEventArgs e)
    {
        if (taken is not { } edge) return false;
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            pulledTo = Along(edge.Column, e.GetPosition(this));
            Repaint();
        }
        return true;
    }

    // In whole pixels, and no further than four before the grid's own right or lower edge (measured, #9046).
    private double Along(bool column, Point at) => Math.Min(Math.Floor((column ? at.X : at.Y) - Edge), (column ? viewport.Width : viewport.Height) - 4);

    // The size changes when the button comes up, to where the pointer is by then, and a click by itself changes nothing. One pixel is the least,
    // whatever RowHeightMin says.
    private bool LetGoOfEdge(PointerReleasedEventArgs e)
    {
        if (!IsSizing || e.InitialPressMouseButton != MouseButton.Left) return false;
        // No Click either.
        e.Handled = true;
        if (taken is { } edge && pulledTo is not null)
        {
            var twips = (int)Math.Clamp(Along(edge.Column, e.GetPosition(this)) - edge.Start, 1, short.MaxValue) * 15;
            if (edge.Column && edge.Index < Model.Cols) Model.SetColWidth(edge.Index, twips);
            else if (!edge.Column && edge.Index < Model.Rows) Model.SetRowHeight(edge.Index, twips);
            RefreshView();
        }
        taken = null;
        pulledTo = null;
        return true;
    }

    private void DrawEdge(DrawingContext context)
    {
        if (taken is not { } edge || pulledTo is not { } at) return;
        var line = Edge + at + 0.5;
        context.DrawLine(new Pen(Brushes.Black), edge.Column ? new Point(line, Edge) : new Point(Edge, line),
            edge.Column ? new Point(line, Edge + viewport.Height) : new Point(Edge + viewport.Width, line));
    }

    private void ShowEdgeCursor(Point? at)
    {
        var column = (taken ?? (at is { } point ? EdgeAt(point) : null))?.Column;
        if (column == cursorIsForColumn) return;
        cursorIsForColumn = column;
        edgeCursor?.Dispose();
        edgeCursor = column is { } wide
            ? SetValue(CursorProperty, new Cursor(wide ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth), BindingPriority.Animation) : null;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ShowEdgeCursor(null);
    }
}
