using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Rendering;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;

namespace HexIDE.Runtime.BuiltinControls;

public sealed partial class VBMSFlexGrid : Control, ICustomHitTest
{
    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    internal FlexGridModel Model { get; } = new();
    private static readonly EventClass SelChange = new("SelChange");
    // While the left button is down: what was selected before, whether the press took whole rows or columns, and whether SelChange is to come.
    private (int Row, int Col, int RowSel, int ColSel)? before;
    private (bool Rows, bool Columns) whole;
    private bool selectionChanged;

    /// <summary>The cell under the pointer, or the nearest one: MouseRow and MouseCol, 0 for a heading (measured, #1099).</summary>
    internal (int Row, int Col) MouseCell { get; private set; }

    public VBMSFlexGrid()
    {
        Focusable = true;
        AttachedProperties.SetFont(this, VBFont.Default);
        Model.CellEvent = name =>
        {
            if (name == "RowColChange") RefreshView();
            this.ExecuteSub(new EventClass(name));
        };
        InitializeDrawing();
    }

    static VBMSFlexGrid()
    {
        AttachedProperties.FontProperty.Changed.AddClassHandler<VBMSFlexGrid>((grid, e) =>
        {
            grid.Model.Font = e.GetNewValue<VBFont?>() ?? VBFont.Default;
            grid.RefreshView();
        });
        // The selection changes before MouseDown, and SelChange tells of it when the button comes up, before MouseUp (measured, #9035).
        PointerPressedEvent.AddClassHandler<VBMSFlexGrid>((grid, e) => grid.SelectAtPress(e));
        PointerReleasedEvent.AddClassHandler<VBMSFlexGrid>((grid, e) => grid.FinishPress(e));
        AttachedEvents.AttachMouse<VBMSFlexGrid>(AttachedEvents.DblClick.InPlaceOfMouseDown, mouseMove: false);
        PointerMovedEvent.AddClassHandler<VBMSFlexGrid>((grid, e) => grid.DragTo(e));
        AttachedEvents.AttachClick<VBMSFlexGrid>();
        ControlKeyEvents.Attach<VBMSFlexGrid>();
    }

    private void SelectAtPress(PointerPressedEventArgs e)
    {
        Follow(e);
        IsSizing = false;
        if (e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed) return;
        before = null;
        if (TakeEdge(e)) return;
        // A double click's second press selects nothing, and tells once more of what the first one did (measured).
        if (e.ClickCount % 2 == 0)
        {
            before = Model.Selected;
            return;
        }
        selectionChanged = false;
        // Not on a scroll bar.
        if (!new Rect(new Point(Edge, Edge), viewport).Contains(e.GetPosition(this)) || Model.Rows == 0 || Model.Cols == 0) return;
        var cell = MouseCell;
        before = Model.Selected;
        whole = Model.SelectMouseCell(cell.Row, cell.Col, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        Repaint();
    }

    private void DragTo(PointerEventArgs e)
    {
        Follow(e);
        if (DragEdge(e)) return;
        if (before is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Model.Rows == 0 || Model.Cols == 0) return;
        Model.DragSelection(MouseCell.Row, MouseCell.Col, whole);
        Repaint();
    }

    private void Follow(PointerEventArgs e)
    {
        var at = e.GetPosition(this);
        ShowEdgeCursor(at);
        // The border belongs to the cells beside it.
        if (CellAt(new Point(Math.Max(Edge, at.X), Math.Max(Edge, at.Y))) is { } cell) MouseCell = cell;
    }

    private void FinishPress(PointerReleasedEventArgs e)
    {
        if (LetGoOfEdge(e)) return;
        if (e.InitialPressMouseButton != MouseButton.Left || before is not { } was) return;
        before = null;
        selectionChanged |= was != Model.Selected;
        if (selectionChanged) this.ExecuteSub(SelChange);
        Repaint();
    }

    private (int Row, int Col)? CellAt(Point point)
    {
        // Under the last row and right of the last column it's the nearest cell (measured, #9035).
        (int Row, int Col)? nearest = null;
        foreach (var cell in VisibleCells())
            if (cell.Bounds.X <= point.X && cell.Bounds.Y <= point.Y) nearest = (cell.Row, cell.Col);
        return nearest;
    }
}
