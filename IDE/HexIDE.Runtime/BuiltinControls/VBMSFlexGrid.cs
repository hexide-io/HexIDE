using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Rendering;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Utils;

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
    private DragStep? waiting;

    /// <summary>Where a drag has got to. While it waits for a handler, the pointer takes it along, so that they don't pile up.</summary>
    private sealed class DragStep
    {
        internal (int Row, int Col) To;
    }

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
        Model.HandlersDone = () => Events?.WaitForRaised() ?? ValueTask.CompletedTask;
        InitializeDrawing();
    }

    private EventPump? Events => this.FindLogicalAncestorOfType<IModuleExecutionRoot>()?.Events;

    /// <summary>
    /// What the mouse or a key does to the grid, as a handler of its own among the program's: after the one that is running, and before whatever comes
    /// after it, such as the MouseDown of the same press. In it the grid can wait for the handlers it raises (#9106).
    /// </summary>
    private void InTurn(Func<ValueTask> work)
    {
        if (this.FindLogicalAncestorOfType<IFormView>() is { } form) form.Context.ExecuteControlInput($"{VBProps.GetName(this)}_Input", () => work().AsTask());
        else work().AsTask().ListenErrors();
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
        var onAnEdge = TakeEdge(e);
        var second = e.ClickCount % 2 == 0;
        var onTheCells = new Rect(new Point(Edge, Edge), viewport).Contains(e.GetPosition(this));
        var extend = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var cell = MouseCell;
        waiting = null;
        InTurn(async () =>
        {
            before = null;
            if (onAnEdge) return;
            // A double click's second press selects nothing, and tells once more of what the first one did (measured).
            if (second)
            {
                before = Model.Selected;
                return;
            }
            selectionChanged = false;
            // Not on a scroll bar.
            if (!onTheCells || Model.Rows == 0 || Model.Cols == 0) return;
            before = Model.Selected;
            whole = await Model.SelectMouseCell(cell.Row, cell.Col, extend);
            Repaint();
        });
    }

    private void DragTo(PointerEventArgs e)
    {
        Follow(e);
        if (DragEdge(e)) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (waiting is { } still)
        {
            still.To = MouseCell;
            return;
        }
        var step = waiting = new DragStep { To = MouseCell };
        InTurn(() =>
        {
            if (waiting == step) waiting = null;
            if (before is null || Model.Rows == 0 || Model.Cols == 0) return ValueTask.CompletedTask;
            Model.DragSelection(step.To.Row, step.To.Col, whole);
            Repaint();
            return ValueTask.CompletedTask;
        });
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
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        InTurn(() =>
        {
            if (before is not { } was) return ValueTask.CompletedTask;
            before = null;
            selectionChanged |= was != Model.Selected;
            if (selectionChanged) this.ExecuteSub(SelChange);
            Repaint();
            return ValueTask.CompletedTask;
        });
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
