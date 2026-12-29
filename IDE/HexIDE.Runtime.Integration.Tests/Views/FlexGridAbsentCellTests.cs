using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A grid whose current cell isn't there is drawn all the same (#9023, #9035). Both asked for the size of a row or a column that the grid hasn't got, and every drawing
/// after that raised it again, outside the program.
/// </summary>
public class FlexGridAbsentCellTests
{
    private static (Window Window, VBMSFlexGrid Grid) Shown(Action<VBMSFlexGrid> set)
    {
        var grid = new VBMSFlexGrid { Width = 200, Height = 110 };
        set(grid);
        var window = new Window { Width = 260, Height = 160, Content = grid };
        window.Show();
        return (window, grid);
    }

    private static void Draw(Window window, VBMSFlexGrid grid)
    {
        grid.RefreshView();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.CaptureRenderedFrame().Should().NotBeNull();
    }

    private static void Press(VBMSFlexGrid grid, Key key) =>
        grid.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = grid });

    // As a form's file has it: three rows and as many fixed columns as columns.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_whose_columns_are_all_fixed_can_be_moved_in_and_drawn(bool byKey)
    {
        var (window, grid) = Shown(g => { g.Model.Rows = 3; g.Model.LoadFixedCells(1, 2); });
        try
        {
            Draw(window, grid);
            Action move = () => { if (byKey) Press(grid, Key.Down); else grid.Model.Row = 2; };
            move.Should().NotThrow();
            Action draw = () => Draw(window, grid);
            draw.Should().NotThrow();
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_LeaveCell_handler_may_take_away_the_row_gone_to(bool byKey)
    {
        var (window, grid) = Shown(g => g.Model.Rows = 6);
        try
        {
            grid.Model.Row = 4;
            Draw(window, grid);
            var own = grid.Model.CellEvent;
            grid.Model.CellEvent = name => { own?.Invoke(name); if (name == "LeaveCell") grid.Model.Rows = 3; };
            Action move = () => { if (byKey) Press(grid, Key.Down); else grid.Model.Row = 5; };
            move.Should().NotThrow();
            Action draw = () => Draw(window, grid);
            draw.Should().NotThrow();
        }
        finally { window.Close(); }
    }
}
