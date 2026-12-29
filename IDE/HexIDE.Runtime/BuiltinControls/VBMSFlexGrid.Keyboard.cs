using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.LogicalTree;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

public sealed partial class VBMSFlexGrid
{
    internal int? SynthesizedKeyAscii { get; set; }

    internal static bool IsNavigationKey(Key key) =>
        key is Key.Down or Key.Up or Key.Left or Key.Right or Key.Home or Key.End or Key.PageDown or Key.PageUp;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !ReferenceEquals(e.Source, this) || !IsNavigationKey(e.Key)) return;
        TakeKey(e);
    }

    // Every key stops at the grid's edges, and none raises an error (measured from every edge, #9035). With Ctrl each goes as far as there are cells. Alt with
    // Home does nothing in VB6, so Alt does nothing here with the others either.
    private void TakeKey(KeyEventArgs e)
    {
        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var extend = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if ((e.KeyModifiers & ~(KeyModifiers.Shift | KeyModifiers.Control)) != 0) return;
        e.Handled = true;
        InTurn(() => GoAsAKeyDoes(e.Key, control, extend));
    }

    private async ValueTask GoAsAKeyDoes(Key key, bool control, bool extend)
    {
        // Where the current row isn't there, as a form's file can have it, only Down goes anywhere (measured, #9023).
        // The same for a column and Right is reasoned.
        if (Model.Rows == 0 || Model.Cols == 0 || Model.NoSuchRow && key != Key.Down || Model.Col >= Model.Cols && key != Key.Right) return;
        var (fromRow, fromCol) = extend ? (Model.RowSel, Model.ColSel) : (Model.Row, Model.Col);
        var row = key switch
        {
            Key.Up or Key.PageUp or Key.Home when control => Model.FixedRows,
            Key.Down or Key.PageDown or Key.End when control => Model.Rows - 1,
            Key.Up => fromRow - 1,
            Key.Down => fromRow + 1,
            Key.PageUp => fromRow - PageRows(fromRow, -1),
            Key.PageDown => fromRow + PageRows(fromRow, 1),
            _ => fromRow,
        };
        var col = key switch
        {
            Key.Left when control => Model.FixedCols,
            Key.Right when control => Model.Cols - 1,
            Key.Left => fromCol - 1,
            Key.Right => fromCol + 1,
            Key.Home => Model.FixedCols,
            Key.End => Model.Cols - 1,
            _ => fromCol,
        };
        // A step goes into the data also from a heading, whichever way, but the first row or column has none before it (measured with one, two and three
        // fixed ones, and with all of them fixed, #9041).
        row = row == fromRow || row < 0 && key == Key.Up ? fromRow : Math.Min(Math.Max(row, Model.FixedRows), Model.Rows - 1);
        col = col == fromCol || col < 0 && key == Key.Left ? fromCol : Math.Min(Math.Max(col, Model.FixedCols), Model.Cols - 1);
        // Up and Down don't leave a whole column, nor Left and Right a whole row.
        if (Model.SelectionMode == 1) col = extend ? Model.ColSel : Model.Col;
        if (Model.SelectionMode == 2) row = extend ? Model.RowSel : Model.Row;
        await Model.SelectKeyboardCell(row, col, extend, (toRow, toCol) => Model.Rows == 0 || Model.Cols == 0 ? ValueTask.CompletedTask
            : BringIntoView(Model.SelectionMode == 2 ? null : toRow, Model.SelectionMode == 1 ? null : toCol));
        RefreshView();
    }

    /// <summary>How many rows fit under the headings, counted from the current one on, which itself may be a heading (measured with rows of two heights, #9041).</summary>
    private int PageRows(int from, int step)
    {
        var room = viewport.Height - FixedHeight;
        var count = 0;
        for (var r = from; r >= 0 && r < Model.Rows && (room -= RowSize(r)) > 0; r += step) count++;
        return Math.Max(1, count);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Handled || !ReferenceEquals(e.Source, this)) return;
        // These are the recorded keys, not a general rule for navigation KeyUp (#1099).
        var code = (e.Key, e.KeyModifiers) switch
        {
            (Key.Home, KeyModifiers.None or KeyModifiers.Control) => 36,
            (Key.End, KeyModifiers.None or KeyModifiers.Control) => 35,
            (Key.PageUp, KeyModifiers.None) => 33,
            (Key.PageDown, KeyModifiers.None) => 34,
            (Key.Down, KeyModifiers.Shift) => 40,
            (Key.Right, KeyModifiers.Shift) => 39,
            _ => 0,
        };
        if (code == 0) return;
        RaiseKey(ComponentBaseClass.KeyUpEvent, code, e.KeyModifiers == KeyModifiers.Shift ? 1 : e.KeyModifiers == KeyModifiers.Control ? 2 : 0);
        e.Handled = true;
    }

    private void RaiseKey(EventClass ev, params int[] values)
    {
        foreach (var handler in ControlEvents.Handlers(this, this.FindLogicalAncestorOfType<IModuleExecutionRoot>(), ev.Name))
            handler.Root.ExecuteEvent(handler.Name, () =>
            {
                var args = new List<Vb6Value>();
                if (handler.Own && VBProps.GetIndex(this) is { } index) args.Add(new Vb6Value(index));
                foreach (var value in values) args.Add(new Vb6Value(value));
                return args;
            });
    }
}
