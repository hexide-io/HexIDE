using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class FlexGridModelTests
{
    private static dynamic Grid()
    {
        // Discover by name so the same tests can execute against the pre-model assembly.
        var type = typeof(InBoxComponentClass).Assembly.GetType("HexIDE.Runtime.Components.InBox.FlexGridModel");
        type.Should().NotBeNull("the measured MSFlexGrid model must exist");
        return Activator.CreateInstance(type!)!;
    }

    // Measured on VB6 SP6, native and p-code (#9041): AddItem pushes a row down with what is its own, and RemoveItem takes that away with the row.
    [Fact]
    public void A_row_takes_its_height_and_its_cells_looks_with_it()
    {
        var grid = Grid();
        grid.Rows = 4;
        grid.SetText(1, 0, "keep");
        grid.SetRowHeight(1, 495);
        grid.SetCellFormat("cellfontbold", true);
        grid.AddItem("new", 1);
        ((int)grid.GetRowHeight(1)).Should().Be(240);
        ((int)grid.GetRowHeight(2)).Should().Be(495);
        ((string)grid.GetText(2, 0)).Should().Be("keep");
        ((object?)grid.CellFormat(1, 1, "cellfontbold")).Should().BeNull();
        ((object?)grid.CellFormat(2, 1, "cellfontbold")).Should().Be(true);
        grid.RemoveItem(2);
        ((int)grid.GetRowHeight(2)).Should().Be(240);
        ((object?)grid.CellFormat(2, 1, "cellfontbold")).Should().BeNull();
        ((int)grid.Rows).Should().Be(4);
    }

    [Fact]
    public void DefaultsAndEmptyDimensions()
    {
        var grid = Grid();
        ((int)grid.Rows).Should().Be(2);
        ((int)grid.Cols).Should().Be(2);
        ((int)grid.FixedRows).Should().Be(1);
        ((int)grid.FixedCols).Should().Be(1);
        ((int)grid.Row).Should().Be(1);
        ((int)grid.Col).Should().Be(1);
        grid.Rows = 0;
        grid.Cols = 0;
        ((int)grid.FixedRows).Should().Be(0);
        ((int)grid.FixedCols).Should().Be(0);
        ((int)grid.Row).Should().Be(-1);
        ((int)grid.ColSel).Should().Be(-1);
    }

    [Fact]
    public void CursorEventsObserveOldThenNewCellAndNeverSelChange()
    {
        var grid = Grid();
        var events = new List<string>();
        grid.CellEvent = (Action<string>)(name => events.Add($"{name}:{grid.Row},{grid.Col}"));
        grid.Row = 0;
        grid.Row = 0;
        grid.Col = 0;
        grid.RowSel = 1;
        grid.ColSel = 1;
        events.Should().Equal("LeaveCell:1,1", "EnterCell:0,1", "RowColChange:0,1",
            "LeaveCell:0,1", "EnterCell:0,0", "RowColChange:0,0");
    }

    [Fact]
    public void ShrinkingClampsWithoutEventsAndDiscardsRemovedText()
    {
        var grid = Grid();
        grid.Rows = 5;
        grid.Cols = 4;
        grid.Row = 4;
        grid.Col = 3;
        grid.Text = "discard";
        grid.CellEvent = (Action<string>)(_ => throw new Exception("shrinking raised an event"));
        grid.Rows = 3;
        grid.Cols = 2;
        ((int)grid.Row).Should().Be(2);
        ((int)grid.RowSel).Should().Be(2);
        ((int)grid.Col).Should().Be(1);
        grid.Rows = 5;
        grid.Cols = 4;
        ((string)grid.GetText(4, 3)).Should().BeEmpty();
    }

    [Fact]
    public void FixedRowsMoveCursorAndTopRow()
    {
        var grid = Grid();
        grid.Rows = 5;
        grid.FixedRows = 2;
        ((int)grid.Row).Should().Be(2);
        ((int)grid.RowSel).Should().Be(2);
        ((int)grid.TopRow).Should().Be(2);
    }

    [Theory]
    [InlineData("Rows", -1, 30009)]
    [InlineData("Cols", -1, 30010)]
    [InlineData("FixedRows", 2, 30016)]
    [InlineData("FixedCols", 2, 30017)]
    [InlineData("Row", 2, 30009)]
    [InlineData("Col", 2, 30010)]
    [InlineData("RowSel", -1, 30009)]
    public void InvalidShapeOrCursorLeavesValue(string name, int value, int error)
    {
        object grid = Grid();
        var property = grid.GetType().GetProperty(name)!;
        var before = property.GetValue(grid);
        Action act = () => property.SetValue(grid, value);
        act.Should().Throw<System.Reflection.TargetInvocationException>().WithInnerException<VBRunTimeException>()
            .Which.Error.ErrNo.Should().Be(error);
        property.GetValue(grid).Should().Be(before);
    }

    // Measured (#8913): 350,000 cells whatever the shape, and nothing changes when it's more.
    [Theory]
    [InlineData(2, 175000)]
    [InlineData(4, 87500)]
    [InlineData(7, 50000)]
    public void AGridTakes350000Cells(int cols, int rows)
    {
        var grid = Grid();
        grid.Rows = 2;
        grid.Cols = cols;
        grid.Rows = rows;
        grid.Rows = 2;
        var assign = () => grid.Rows = rows + 1;
        assign.Should().Throw<VBRunTimeException>().Which.Error.ErrNo.Should().Be(30006);
        ((int)grid.Rows).Should().Be(2);
    }

    [Fact]
    public void TextUsesFillStyleAndBackwardsSelectionIncludesFixedCells()
    {
        var grid = Grid();
        grid.Rows = 4;
        grid.Cols = 3;
        grid.Row = 3;
        grid.Col = 2;
        grid.RowSel = 1;
        grid.ColSel = 0;
        grid.Text = "one";
        ((string)grid.GetText(1, 0)).Should().BeEmpty();
        grid.FillStyle = 1;
        grid.Text = "all";
        ((string)grid.GetText(1, 0)).Should().Be("all");
        ((string)grid.GetText(3, 2)).Should().Be("all");
        foreach (var outside in new[] { 2, -1, 5 })
        {
            var assign = () => grid.FillStyle = outside;
            assign.Should().Throw<VBRunTimeException>().Which.Error.ErrNo.Should().Be(380);
            ((int)grid.FillStyle).Should().Be(1);
        }
        grid.SetTextArray(7, "array");
        ((string)grid.GetTextArray(7)).Should().Be("array");
        ((string)grid.GetText(2, 1)).Should().Be("array");
        Action invalid = () => grid.GetText(4, 0);
        invalid.Should().Throw<VBRunTimeException>().Which.Error.ErrNo.Should().Be(381);
        Action invalidArray = () => grid.GetTextArray(12);
        invalidArray.Should().Throw<VBRunTimeException>().Which.Error.ErrNo.Should().Be(381);
        Action invalidWrite = () => grid.SetTextArray(-1, "bad");
        invalidWrite.Should().Throw<VBRunTimeException>().Which.Error.ErrNo.Should().Be(381);
    }

    // Measured (#9023).
    [Fact]
    public void FixedColsMoveCursorAndLeftCol()
    {
        var grid = Grid();
        grid.Cols = 5;
        grid.Col = 3;
        grid.ColSel = 4;
        grid.FixedCols = 1;
        ((int)grid.Col, (int)grid.ColSel, (int)grid.LeftCol).Should().Be((3, 4, 1));
        grid.FixedCols = 2;
        ((int)grid.Col, (int)grid.ColSel, (int)grid.LeftCol).Should().Be((2, 2, 2));
        Action negative = () => grid.FixedCols = -1;
        negative.Should().Throw<VBRunTimeException>().Which.Error.ErrNo.Should().Be(30010);
        ((int)grid.FixedCols).Should().Be(2);
    }

    [Fact]
    public void ClipDropsExtraValuesAndKeepsMissingCells()
    {
        var grid = Grid();
        grid.Rows = 3;
        grid.Cols = 3;
        grid.RowSel = 2;
        grid.ColSel = 2;
        grid.SetText(2, 2, "keep");
        grid.Clip = "1\t2\t3\r4\r5\r6";
        ((string)grid.Clip).Should().Be("1\t2\r4\tkeep");
        grid.Row = 2;
        grid.Col = 2;
        grid.RowSel = 1;
        grid.ColSel = 1;
        ((string)grid.Clip).Should().Be("1\t2\r4\tkeep");
    }
}
