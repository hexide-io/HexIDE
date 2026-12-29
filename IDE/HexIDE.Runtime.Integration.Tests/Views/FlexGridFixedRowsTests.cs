using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// The fixed rows and columns of an MSFlexGrid whose size changes (#9023). Every line is VB6's own answer to that very program, SP6, native and p-code alike
/// (2026-12-26): an-msflexgrid-with-only-its-header.md.
/// </summary>
public class FlexGridFixedRowsTests
{
    // Row RowSel Col ColSel | Rows FixedRows Cols FixedCols | TopRow and LeftCol | the step that was an error, and its number. The grid has three columns before.
    private const string Statements = """
        .Rows = 1 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 |
        .Rows = 1 : .AddItem 'a' >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 1 : .AddItem 'a' : .AddItem 'b' >> 1 1 1 1 | 3 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Rows = 4 >> 1 1 1 1 | 4 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Rows = 2 >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .Rows = 1 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .Rows = 1 : .AddItem 'a' >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .Rows = 1 : .Rows = 5 >> 1 1 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .RowSel = 4 : .Rows = 4 >> 3 3 1 1 | 4 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .RowSel = 4 : .Rows = 3 >> 2 2 1 1 | 3 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .Rows = 2 >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .RowSel = 1 : .Rows = 3 >> 2 1 1 1 | 3 1 3 1 | top 1 left 1 |
        .FixedRows = 0 >> 0 0 1 1 | 2 0 3 1 | top 0 left 1 |
        .FixedRows = 0 : .Rows = 1 >> 0 0 1 1 | 1 0 3 1 | top 0 left 1 |
        .FixedRows = 0 : .Rows = 1 : .AddItem 'a' >> 0 0 1 1 | 2 0 3 1 | top 0 left 1 |
        .FixedRows = 0 : .Rows = 0 >> -1 -1 1 1 | 0 0 3 1 | top 0 left 1 |
        .Rows = 0 >> -1 -1 1 1 | 0 0 3 1 | top 0 left 1 |
        .Rows = 0 : .AddItem 'a' >> 0 0 1 1 | 1 0 3 1 | top 0 left 1 |
        .Rows = 0 : .AddItem 'a' : .AddItem 'b' >> 0 0 1 1 | 2 0 3 1 | top 0 left 1 |
        .Rows = 0 : .Rows = 5 >> 0 0 1 1 | 5 0 3 1 | top 0 left 1 |
        .Rows = 0 : .Rows = 5 : .FixedRows = 1 >> 1 1 1 1 | 5 1 3 1 | top 1 left 1 |
        .FixedRows = 0 : .Rows = 5 : .FixedRows = 1 >> 1 1 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 5 : .FixedRows = 2 >> 2 2 1 1 | 5 2 3 1 | top 2 left 1 |
        .Rows = 5 : .FixedRows = 2 : .Rows = 2 >> 1 1 1 1 | 2 2 3 1 | top 2 left 1 |
        .Rows = 5 : .FixedRows = 2 : .Rows = 2 : .AddItem 'a' >> 2 2 1 1 | 3 2 3 1 | top 2 left 1 |
        .Rows = 5 : .FixedRows = 3 : .Rows = 3 : .AddItem 'a' : .AddItem 'b' >> 3 3 1 1 | 5 3 3 1 | top 3 left 1 |
        .Rows = 5 : .FixedRows = 3 : .FixedRows = 1 >> 1 1 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 4 : .FixedRows = 0 >> 0 0 1 1 | 5 0 3 1 | top 0 left 1 |
        .Rows = 5 : .Row = 4 : .FixedRows = 2 >> 2 2 1 1 | 5 2 3 1 | top 2 left 1 |
        .Rows = 5 : .Row = 0 >> 0 0 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .AddItem 'a' >> 1 1 1 1 | 6 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .Rows = 6 >> 1 1 1 1 | 6 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .Rows = 1 : .AddItem 'a' >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 2 : .RemoveItem 1 >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 | step 1 e30015
        .Rows = 3 : .RemoveItem 1 >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 3 : .Row = 2 : .RemoveItem 2 >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 3 : .Row = 2 : .RemoveItem 1 >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 3 : .RemoveItem 1 : .RemoveItem 1 >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 | step 2 e30015
        .Rows = 5 : .Row = 3 : .AddItem 'a', 2 >> 3 3 1 1 | 6 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .AddItem 'a', 4 >> 3 3 1 1 | 6 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .Clear >> 3 3 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Row = 0 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Row = 0 : .AddItem 'a' >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Row = 0 : .RowSel = 0 : .AddItem 'a' >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Col = 1 : .AddItem 'a' >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Clear : .AddItem 'a' >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 1 : .AddItem 'a' : .Row = 0 : .AddItem 'b' >> 1 1 1 1 | 3 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Rows = 1 : .AddItem 'a' >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .FormatString = 'A|B|C' >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .FormatString = 'A|B|C' : .Rows = 1 : .AddItem 'a' >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Cols = 1 >> 1 1 0 0 | 2 1 1 1 | top 1 left 1 |
        .Cols = 1 : .Cols = 4 >> 1 1 1 1 | 2 1 4 1 | top 1 left 1 |
        .Cols = 0 >> 1 1 -1 -1 | 2 1 0 0 | top 1 left 0 |
        .Cols = 0 : .Cols = 4 >> 1 1 0 0 | 2 1 4 0 | top 1 left 0 |
        .Cols = 5 : .Col = 3 : .Cols = 1 : .Cols = 5 >> 1 1 1 1 | 2 1 5 1 | top 1 left 1 |
        .Cols = 5 : .Col = 3 : .Cols = 3 >> 1 1 2 2 | 2 1 3 1 | top 1 left 1 |
        .Cols = 5 : .Col = 3 : .ColSel = 4 : .Cols = 4 >> 1 1 3 3 | 2 1 4 1 | top 1 left 1 |
        .FixedCols = 0 >> 1 1 0 0 | 2 1 3 0 | top 1 left 0 |
        .FixedCols = 0 : .Cols = 1 : .Cols = 5 >> 1 1 0 0 | 2 1 5 0 | top 1 left 0 |
        .Cols = 5 : .FixedCols = 2 >> 1 1 2 2 | 2 1 5 2 | top 1 left 2 |
        .Cols = 5 : .Col = 0 : .Cols = 6 >> 1 1 1 1 | 2 1 6 1 | top 1 left 1 |
        .SelectionMode = 1 >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .SelectionMode = 1 : .Rows = 1 : .AddItem 'a' >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .SelectionMode = 1 : .Rows = 5 : .Row = 3 >> 3 3 1 1 | 5 1 3 1 | top 1 left 1 |
        .SelectionMode = 1 : .Rows = 1 : .Rows = 4 >> 1 1 1 1 | 4 1 3 1 | top 1 left 1 |
        .SelectionMode = 2 : .Rows = 1 : .AddItem 'a' >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Rows = .Rows + 1 >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Rows = .Rows + 1 : .Rows = .Rows + 1 >> 1 1 1 1 | 3 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .Col = 1 : .Rows = 1 : .Rows = 5 >> 1 1 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 5 : .FixedRows = 2 : .Rows = 1 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 |
        .Rows = 5 : .FixedRows = 2 : .Rows = 1 : .Rows = 5 >> 1 1 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 5 : .FixedRows = 3 : .Rows = 2 : .AddItem 'a' >> 2 2 1 1 | 3 2 3 1 | top 2 left 1 |
        .Rows = 5 : .FixedRows = 3 : .Rows = 3 >> 2 2 1 1 | 3 3 3 1 | top 3 left 1 |
        .Rows = 5 : .FixedRows = 3 : .Row = 4 : .Rows = 4 >> 3 3 1 1 | 4 3 3 1 | top 3 left 1 |
        .Rows = 5 : .Row = 0 : .Rows = 5 >> 0 0 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .Rows = 4 >> 1 1 1 1 | 4 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .RowSel = 3 : .Rows = 6 >> 1 1 1 1 | 6 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .RowSel = 3 : .AddItem 'a' >> 1 1 1 1 | 6 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .RowSel = 0 : .Rows = 6 >> 3 0 1 1 | 6 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .RowSel = 0 : .AddItem 'a' >> 3 0 1 1 | 6 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .RowSel = 0 : .Rows = 4 >> 3 0 1 1 | 4 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .AddItem 'a', 1 >> 1 1 1 1 | 6 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .AddItem 'a', 0 >> 0 0 1 1 | 5 1 3 1 | top 1 left 1 | step 2 e30001
        .Rows = 1 : .AddItem 'a', 0 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 | step 1 e30001
        .Rows = 1 : .AddItem 'a', 1 >> 1 1 1 1 | 2 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .RemoveItem 1 >> 1 1 1 1 | 4 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .RemoveItem 4 >> 1 1 1 1 | 4 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .Cols = 4 >> 0 0 1 1 | 5 1 4 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .Cols = 2 >> 0 0 1 1 | 5 1 2 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .Clear >> 0 0 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .TextMatrix(2, 1) = 'x' >> 0 0 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .FormatString = 'A' & Chr$(124) & 'B' >> 0 0 1 1 | 5 1 3 1 | top 1 left 1 |
        .Cols = 5 : .Col = 0 : .Rows = 5 >> 1 1 0 0 | 5 1 5 1 | top 1 left 1 |
        .Cols = 5 : .Col = 0 : .Rows = 1 >> 0 0 0 0 | 1 1 5 1 | top 1 left 1 |
        .Cols = 5 : .Col = 0 : .AddItem 'a' >> 1 1 0 0 | 3 1 5 1 | top 1 left 1 |
        .Cols = 5 : .Col = 0 : .Cols = 4 >> 1 1 1 1 | 2 1 4 1 | top 1 left 1 |
        .Cols = 5 : .Col = 0 : .ColSel = 3 : .Cols = 6 >> 1 1 1 1 | 2 1 6 1 | top 1 left 1 |
        .Cols = 5 : .Col = 3 : .ColSel = 0 : .Cols = 6 >> 1 1 3 0 | 2 1 6 1 | top 1 left 1 |
        .Rows = 1 : .TextMatrix(0, 0) = 'x' >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Row = 1 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 | step 1 e30009
        .Rows = 1 : .RowSel = 1 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 | step 1 e30009
        .Rows = 1 : .RemoveItem 0 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 | step 1 e30000
        .Rows = 1 : .FixedRows = 1 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 | step 1 e30016
        .Rows = 1 : .FixedRows = 0 >> 0 0 1 1 | 1 0 3 1 | top 0 left 1 |
        .Rows = 1 : .FixedRows = 0 : .FixedRows = 1 >> 0 0 1 1 | 1 0 3 1 | top 0 left 1 | step 2 e30016
        .Rows = 1 : .TopRow = 1 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 | step 1 e30009
        .Rows = 1 : .TopRow = 0 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 | step 1 e30009
        .Rows = 5 : .TopRow = 3 : .Rows = 1 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Sort = 1 >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Text = 'q' >> 0 0 1 1 | 1 1 3 1 | top 1 left 1 |
        .Rows = 1 : .Rows = 0 >> -1 -1 1 1 | 0 0 3 1 | top 0 left 1 |
        .Rows = 1 : .Rows = 0 : .Rows = 1 >> 0 0 1 1 | 1 0 3 1 | top 0 left 1 |
        .Rows = 5 : .Row = 4 : .Col = 2 : .Rows = 1 : .Rows = 5 >> 1 1 2 2 | 5 1 3 1 | top 1 left 1 |
        .Cols = 5 : .Rows = 5 : .Row = 4 : .Col = 3 : .ColSel = 4 : .Rows = 1 : .Rows = 5 >> 1 1 3 4 | 5 1 5 1 | top 1 left 1 |
        .Rows = 5 : .Row = 4 : .FixedRows = 1 >> 4 4 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 0 : .FixedRows = 1 >> 0 0 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .RowSel = 4 : .FixedRows = 1 >> 3 4 1 1 | 5 1 3 1 | top 1 left 1 |
        .Rows = 5 : .Row = 3 : .RowSel = 4 : .FixedRows = 2 >> 2 2 1 1 | 5 2 3 1 | top 2 left 1 |
        .Rows = 5 : .Row = 3 : .FixedRows = -1 >> 3 3 1 1 | 5 1 3 1 | top 1 left 1 | step 2 e30009
        .Cols = 5 : .Col = 4 : .FixedCols = 1 >> 1 1 4 4 | 2 1 5 1 | top 1 left 1 |
        .Cols = 5 : .Col = 3 : .ColSel = 4 : .FixedCols = 1 >> 1 1 3 4 | 2 1 5 1 | top 1 left 1 |
        .Cols = 5 : .Col = 0 : .FixedCols = 1 >> 1 1 0 0 | 2 1 5 1 | top 1 left 1 |
        .Cols = 5 : .Col = 3 : .ColSel = 4 : .FixedCols = 2 >> 1 1 2 2 | 2 1 5 2 | top 1 left 2 |
        .Cols = 5 : .Col = 3 : .ColSel = 4 : .FixedCols = 0 >> 1 1 0 0 | 2 1 5 0 | top 1 left 0 |
        .Cols = 5 : .Col = 3 : .FixedCols = -1 >> 1 1 3 3 | 2 1 5 1 | top 1 left 1 | step 2 e30010
        .Cols = 5 : .FixedCols = 5 >> 1 1 1 1 | 2 1 5 1 | top 1 left 1 | step 1 e30017
        .Cols = 5 : .FixedCols = 6 >> 1 1 1 1 | 2 1 5 1 | top 1 left 1 | step 1 e30017
        .Rows = 5 : .Cols = 5 : .Row = 3 : .Col = 3 : .FixedCols = 2 >> 3 3 2 2 | 5 1 5 2 | top 1 left 2 |
        .Rows = 5 : .Cols = 5 : .Row = 3 : .Col = 3 : .FixedRows = 2 >> 2 2 3 3 | 5 2 5 1 | top 2 left 1 |
        .Rows = 5 : .Cols = 5 : .Row = 3 : .RowSel = 4 : .Col = 3 : .ColSel = 4 : .FixedCols = 2 >> 3 3 2 2 | 5 1 5 2 | top 1 left 2 |
        .Rows = 50 : .TopRow = 20 >> 1 1 1 1 | 50 1 3 1 | top 20 left 1 |
        .Rows = 50 : .TopRow = 20 : .Rows = 51 >> 1 1 1 1 | 51 1 3 1 | top 20 left 1 |
        .Rows = 50 : .TopRow = 20 : .Rows = 40 >> 1 1 1 1 | 40 1 3 1 | top 20 left 1 |
        .Rows = 50 : .TopRow = 20 : .Rows = 1 : .Rows = 50 >> 1 1 1 1 | 50 1 3 1 | top 1 left 1 |
        .Rows = 50 : .TopRow = 20 : .AddItem 'a' >> 1 1 1 1 | 51 1 3 1 | top 20 left 1 |
        .Rows = 50 : .TopRow = 20 : .AddItem 'a', 3 >> 1 1 1 1 | 51 1 3 1 | top 20 left 1 |
        .Rows = 50 : .TopRow = 20 : .RemoveItem 3 >> 1 1 1 1 | 49 1 3 1 | top 20 left 1 |
        .Rows = 50 : .TopRow = 20 : .FixedRows = 1 >> 1 1 1 1 | 50 1 3 1 | top 20 left 1 |
        .Rows = 50 : .TopRow = 20 : .FixedRows = 2 >> 2 2 1 1 | 50 2 3 1 | top 2 left 1 |
        .Rows = 50 : .TopRow = 20 : .Row = 0 : .Rows = 51 >> 1 1 1 1 | 51 1 3 1 | top 20 left 1 |
        .Rows = 50 : .TopRow = 20 : .Clear >> 1 1 1 1 | 50 1 3 1 | top 20 left 1 |
        .Rows = 50 : .TopRow = 20 : .Cols = 6 >> 1 1 1 1 | 50 1 6 1 | top 20 left 1 |
        .Cols = 50 : .LeftCol = 20 : .Cols = 51 >> 1 1 1 1 | 2 1 51 1 | top 1 left 20 |
        .Cols = 50 : .LeftCol = 20 : .FixedCols = 1 >> 1 1 1 1 | 2 1 50 1 | top 1 left 20 |
        .Cols = 50 : .LeftCol = 20 : .FixedCols = 2 >> 1 1 2 2 | 2 1 50 2 | top 1 left 2 |
        .Rows = 50 : .Row = 40 >> 40 40 1 1 | 50 1 3 1 | top 1 left 1 |
        .Rows = 50 : .Row = 40 : .Rows = 1 : .Rows = 50 >> 1 1 1 1 | 50 1 3 1 | top 1 left 1 |
        .Cols = 5 : .TextMatrix(1, 1) = 'q' : .Col = 3 : .FixedCols = 2 : .Text = 'z' >> 1 1 2 2 | 2 1 5 2 | top 1 left 2 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Row = 2 >> 2 2 2 2 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Row = 3 >> 3 3 2 2 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Col = 2 >> 2 2 2 2 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Col = 3 >> 2 2 3 3 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .RowSel = 3 >> 2 3 2 4 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .ColSel = 3 >> 2 4 2 3 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Row = 3 : .Col = 3 >> 3 3 3 3 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .RowSel = 2 >> 2 2 2 4 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .FixedRows = 2 >> 2 2 2 4 | 6 2 6 1 | top 2 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .FixedCols = 2 >> 2 4 2 2 | 6 1 6 2 | top 1 left 2 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .FixedRows = 1 >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .FixedCols = 1 >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Rows = 7 >> 2 4 2 4 | 7 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Cols = 7 >> 2 4 2 4 | 6 1 7 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Rows = 4 >> 2 3 2 4 | 4 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Cols = 4 >> 2 4 2 3 | 6 1 4 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Rows = 3 >> 2 2 2 4 | 3 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Cols = 3 >> 2 4 2 2 | 6 1 3 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Rows = 2 >> 1 1 2 4 | 2 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Cols = 2 >> 2 4 1 1 | 6 1 2 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .AddItem 'a' >> 2 4 2 4 | 7 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .AddItem 'a', 1 >> 2 4 2 4 | 7 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .RemoveItem 1 >> 2 4 2 4 | 5 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .RemoveItem 4 >> 2 4 2 4 | 5 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Clear >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .TextMatrix(2, 2) = 'x' >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Text = 'x' >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .TopRow = 2 >> 2 4 2 4 | 6 1 6 1 | top 2 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .LeftCol = 2 >> 2 4 2 4 | 6 1 6 1 | top 1 left 2 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Row = 9 >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 | step 6 e30009
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Col = 9 >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 | step 6 e30010
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .RowSel = 9 >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 | step 6 e30009
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .ColSel = 9 >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 | step 6 e30010
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .SelectionMode = 1 >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .SelectionMode = 2 >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Sort = 1 >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .FormatString = 'A|B' >> 2 4 2 4 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Row = 0 >> 0 0 2 2 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .Col = 0 >> 2 2 0 0 | 6 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .RowSel = 0 : .Rows = 7 >> 2 0 2 4 | 7 1 6 1 | top 1 left 1 |
        .Rows = 6 : .Cols = 6 : .Row = 2 : .Col = 2 : .RowSel = 4 : .ColSel = 4 : .ColSel = 0 : .Cols = 7 >> 2 4 2 0 | 6 1 7 1 | top 1 left 1 |
        """;

    // The second column from the top, then Row RowSel Col ColSel.
    private const string Sorts = """
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : FILL : Sort 1 >> head Apple fig pear | 1 1 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : FILL : Sort 2 >> head pear fig Apple | 1 1 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : FILL : Sort 5 >> head Apple fig pear | 1 1 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : .Rows = 4 : .TextMatrix(1, 1) = 'pear' : .TextMatrix(2, 1) = 'Apple' : .TextMatrix(3, 1) = 'fig' : Sort 1 >> head Apple fig pear | 1 1 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : .Rows = 4 : .TextMatrix(1, 1) = 'pear' : .TextMatrix(2, 1) = 'Apple' : .TextMatrix(3, 1) = 'fig' : Sort 2 >> head pear fig Apple | 1 1 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : .Rows = 4 : .TextMatrix(1, 1) = 'pear' : .TextMatrix(2, 1) = 'Apple' : .TextMatrix(3, 1) = 'fig' : Sort 5 >> head Apple fig pear | 1 1 1 1 |
        .Rows = 0 : .Col = 1 : .AddItem '0' & vbTab & 'head' : FILL : Sort 1 >> Apple fig head pear | 0 0 1 1 |
        .Rows = 0 : .Col = 1 : .AddItem '0' & vbTab & 'head' : FILL : Sort 2 >> pear head fig Apple | 0 0 1 1 |
        .Rows = 0 : .Col = 1 : .AddItem '0' & vbTab & 'head' : FILL : Sort 5 >> Apple fig head pear | 0 0 1 1 |
        .FixedRows = 0 : .TextMatrix(0, 1) = 'head' : .Rows = 1 : FILL : Sort 1 >> Apple fig head pear | 0 0 1 1 |
        .FixedRows = 0 : .TextMatrix(0, 1) = 'head' : .Rows = 1 : FILL : Sort 2 >> pear head fig Apple | 0 0 1 1 |
        .FixedRows = 0 : .TextMatrix(0, 1) = 'head' : .Rows = 1 : FILL : Sort 5 >> Apple fig head pear | 0 0 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : FILL : .Row = 1 : Sort 1 >> head Apple fig pear | 1 1 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : FILL : .Row = 1 : Sort 2 >> head pear fig Apple | 1 1 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : FILL : .Row = 1 : Sort 5 >> head Apple fig pear | 1 1 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : FILL : .Row = 0 : Sort 1 >> head Apple fig pear | 0 0 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : FILL : .Row = 0 : Sort 2 >> head pear fig Apple | 0 0 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : FILL : .Row = 0 : Sort 5 >> head Apple fig pear | 0 0 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : FILL : .Row = 1 : .RowSel = .Rows - 1 : Sort 1 >> head Apple fig pear | 1 1 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : FILL : .Row = 1 : .RowSel = .Rows - 1 : Sort 2 >> head pear fig Apple | 1 1 1 1 |
        .Rows = 1 : .TextMatrix(0, 1) = 'head' : FILL : .Row = 1 : .RowSel = .Rows - 1 : Sort 5 >> head Apple fig pear | 1 1 1 1 |
        .Rows = 5 : .TextMatrix(0, 1) = 'head' : .Row = 3 : .Rows = 1 : FILL : Sort 1 >> head Apple fig pear | 1 1 1 1 |
        .Rows = 5 : .TextMatrix(0, 1) = 'head' : .Row = 3 : .Rows = 1 : FILL : Sort 2 >> head pear fig Apple | 1 1 1 1 |
        .Rows = 5 : .TextMatrix(0, 1) = 'head' : .Row = 3 : .Rows = 1 : FILL : Sort 5 >> head Apple fig pear | 1 1 1 1 |
        .Rows = 5 : .TextMatrix(0, 1) = 'head' : .FixedRows = 2 : .Rows = 2 : FILL : Sort 1 >> head  Apple fig pear | 2 2 1 1 |
        .Rows = 5 : .TextMatrix(0, 1) = 'head' : .FixedRows = 2 : .Rows = 2 : FILL : Sort 2 >> head  pear fig Apple | 2 2 1 1 |
        .Rows = 5 : .TextMatrix(0, 1) = 'head' : .FixedRows = 2 : .Rows = 2 : FILL : Sort 5 >> head  Apple fig pear | 2 2 1 1 |
        """;

    private const string Saved = """
        file nothing >> 1 1 1 1 | 2 1 2 1 | top 1 left 1
        file nothing, then AddItem >> 1 1 1 1 | 3 1 2 1 | top 1 left 1 e0
        file Rows=1 >> 1 1 1 1 | 1 1 2 1 | top 1 left 1
        file Rows=1, then AddItem >> 1 1 1 1 | 2 1 2 1 | top 1 left 1 e0
        file Rows=1 FixedRows=1 >> 1 1 1 1 | 1 1 2 1 | top 1 left 1
        file Rows=1 FixedRows=1, then AddItem >> 1 1 1 1 | 2 1 2 1 | top 1 left 1 e0
        file Rows=1 FixedRows=0 >> 0 0 1 1 | 1 0 2 1 | top 0 left 1
        file Rows=1 FixedRows=0, then AddItem >> 0 0 1 1 | 2 0 2 1 | top 0 left 1 e0
        file Rows=1 FixedRows=2 >> 1 1 1 1 | 1 1 2 1 | top 1 left 1
        file Rows=1 FixedRows=2, then AddItem >> 1 1 1 1 | 2 1 2 1 | top 1 left 1 e0
        file Rows=2 FixedRows=2 >> 2 2 1 1 | 2 2 2 1 | top 2 left 1
        file Rows=2 FixedRows=2, then AddItem >> 2 2 1 1 | 3 2 2 1 | top 2 left 1 e0
        file Rows=3 FixedRows=2 >> 2 2 1 1 | 3 2 2 1 | top 2 left 1
        file Rows=3 FixedRows=2, then AddItem >> 2 2 1 1 | 4 2 2 1 | top 2 left 1 e0
        file Rows=0 >> 0 0 1 1 | 0 0 2 1 | top 0 left 1
        file Rows=0, then AddItem >> 0 0 1 1 | 1 0 2 1 | top 0 left 1 e0
        file Rows=0 FixedRows=0 >> 0 0 1 1 | 0 0 2 1 | top 0 left 1
        file Rows=0 FixedRows=0, then AddItem >> 0 0 1 1 | 1 0 2 1 | top 0 left 1 e0
        file Cols=1 >> 1 1 1 1 | 2 1 1 1 | top 1 left 1
        file Cols=1, then AddItem >> 1 1 1 1 | 3 1 1 1 | top 1 left 1 e0
        file Cols=1 FixedCols=1 >> 1 1 1 1 | 2 1 1 1 | top 1 left 1
        file Cols=1 FixedCols=1, then AddItem >> 1 1 1 1 | 3 1 1 1 | top 1 left 1 e0
        file Cols=1 FixedCols=0 >> 1 1 0 0 | 2 1 1 0 | top 1 left 0
        file Cols=1 FixedCols=0, then AddItem >> 1 1 0 0 | 3 1 1 0 | top 1 left 0 e0
        file Cols=0 >> 1 1 0 0 | 2 1 0 0 | top 1 left 0
        file Cols=0, then AddItem >> 1 1 0 0 | 3 1 0 0 | top 1 left 0 e0
        file Rows=1 Cols=1 >> 1 1 1 1 | 1 1 1 1 | top 1 left 1
        file Rows=1 Cols=1, then AddItem >> 1 1 1 1 | 2 1 1 1 | top 1 left 1 e0
        file Rows=1 Cols=4 >> 1 1 1 1 | 1 1 4 1 | top 1 left 1
        file Rows=1 Cols=4, then AddItem >> 1 1 1 1 | 2 1 4 1 | top 1 left 1 e0
        """;

    private const string Events = """
        events, Rows = 1 [56] >> | 0 0 1 1 | 1 1 2 1 | top 1 left 1
        events, AddItem 'a' [59] >> | 1 1 1 1 | 2 1 2 1 | top 1 left 1
        events, AddItem 'b' [62] >> | 1 1 1 1 | 3 1 2 1 | top 1 left 1
        events, Rows = 6 : Row = 0 [65] >> LeaveCell(1,1) EnterCell(0,1) RowColChange(0,1) | 0 0 1 1 | 6 1 2 1 | top 1 left 1
        events, Rows = 7 [69] >> | 1 1 1 1 | 7 1 2 1 | top 1 left 1
        events, Row = 0 [72] >> LeaveCell(1,1) EnterCell(0,1) RowColChange(0,1) | 0 0 1 1 | 7 1 2 1 | top 1 left 1
        events, AddItem 'c' [75] >> | 1 1 1 1 | 8 1 2 1 | top 1 left 1
        events, Row = 0 [78] >> LeaveCell(1,1) EnterCell(0,1) RowColChange(0,1) | 0 0 1 1 | 8 1 2 1 | top 1 left 1
        events, RemoveItem 3 [81] >> | 1 1 1 1 | 7 1 2 1 | top 1 left 1
        events, Row = 0 [84] >> LeaveCell(1,1) EnterCell(0,1) RowColChange(0,1) | 0 0 1 1 | 7 1 2 1 | top 1 left 1
        events, Rows = 5 [87] >> | 1 1 1 1 | 5 1 2 1 | top 1 left 1
        events, Col = 0 [90] >> LeaveCell(1,1) EnterCell(1,0) RowColChange(1,0) | 1 1 0 0 | 5 1 2 1 | top 1 left 1
        events, Cols = 6 [93] >> | 1 1 1 1 | 5 1 6 1 | top 1 left 1
        events, Rows = 1 [96] >> | 0 0 1 1 | 1 1 6 1 | top 1 left 1
        events, Rows = 3 [99] >> | 1 1 1 1 | 3 1 6 1 | top 1 left 1
        events, FixedRows = 2 [102] >> | 2 2 1 1 | 3 2 6 1 | top 2 left 1
        events, Rows = 2 [105] >> | 1 1 1 1 | 2 2 6 1 | top 2 left 1
        events, Rows = 5 [108] >> | 2 2 1 1 | 5 2 6 1 | top 2 left 1
        """;

    // What each says, as TypeName and value or the error's number, or what the grid is like after it, with the second column from the top.
    private const string Members = """
        Rows = 1 in code | g.Row | Long 0
        Rows = 1 in code | g.RowSel | Long 0
        Rows = 1 in code | g.Text | String head
        Rows = 1 in code | g.Clip | String head
        Rows = 1 in code | g.CellFontBold | Boolean False
        Rows = 1 in code | g.CellAlignment | Integer 0
        Rows = 1 in code | g.CellFontName | String MS Sans Serif
        Rows = 1 in code | g.RowHeight(0) | Long 240
        Rows = 1 in code | g.RowHeight(1) | e30009
        Rows = 1 in code | g.TextMatrix(1, 1) | e381
        Rows = 1 in code | g.TextArray(1) | String head
        Rows = 1 in code | g.TextArray(4) | e381
        Rows = 1 in code | g.TopRow | Long 1
        Rows = 1 in code | g.LeftCol | Long 1
        Rows = 1 in code | g.Text = 'new' | e0 | 0 0 1 1 | 1 1 top 1 | new
        Rows = 1 in code | g.Clip = 'new' | e0 | 0 0 1 1 | 1 1 top 1 | new
        Rows = 1 in code | g.CellBackColor = vbRed | e0 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.CellFontBold = True | e0 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.RowSel = 0 | e0 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.RowSel = 1 | e30009 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.Row = 0 | e0 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.Row = 1 | e30009 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.Row = g.Row | e0 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.TopRow = 0 | e30009 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.TopRow = 1 | e30009 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.Col = 2 | e0 | 0 0 2 2 | 1 1 top 1 | head
        Rows = 1 in code | g.ColSel = 2 | e0 | 0 0 1 2 | 1 1 top 1 | head
        Rows = 1 in code | g.RowHeight(1) = 500 | e30009 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.TextMatrix(1, 1) = 'z' | e381 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.Sort = 1 | e0 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.Clear | e0 | 0 0 1 1 | 1 1 top 1 |
        Rows = 1 in code | g.FormatString = 'A|B|C' | e0 | 0 0 1 1 | 1 1 top 1 | B
        Rows = 1 in code | g.Rows = 0 | e0 | -1 -1 1 1 | 0 0 top 0 |
        Rows = 1 in code | g.FixedRows = 0 | e0 | 0 0 1 1 | 1 0 top 0 | head
        Rows = 1 in code | g.RemoveItem 1 | e0 | -1 -1 1 1 | 0 0 top 0 |
        Rows = 1 in code | g.AddItem 'a' | e0 | 1 1 1 1 | 2 1 top 1 | head/
        Rows = 1 in code | g.AllowBigSelection = False | e0 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.SelectionMode = 1 | e0 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in code | g.FillStyle = 1: g.Text = 'f' | e0 | 0 0 1 1 | 1 1 top 1 | f
        Rows = 1 in the file | g.Row | Long 1
        Rows = 1 in the file | g.RowSel | Long 1
        Rows = 1 in the file | g.Text | String
        Rows = 1 in the file | g.Clip | e7
        Rows = 1 in the file | g.CellBackColor | e30009
        Rows = 1 in the file | g.CellForeColor | e30009
        Rows = 1 in the file | g.CellFontBold | Boolean False
        Rows = 1 in the file | g.CellAlignment | e30009
        Rows = 1 in the file | g.CellFontName | String
        Rows = 1 in the file | g.RowHeight(0) | Long 240
        Rows = 1 in the file | g.RowHeight(1) | e30009
        Rows = 1 in the file | g.TextMatrix(1, 1) | e381
        Rows = 1 in the file | g.TextArray(1) | String head
        Rows = 1 in the file | g.TextArray(4) | e381
        Rows = 1 in the file | g.TopRow | Long 1
        Rows = 1 in the file | g.LeftCol | Long 1
        Rows = 1 in the file | g.Text = 'new' | e381 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.Clip = 'new' | e30009 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.CellBackColor = vbRed | e30009 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.CellFontBold = True | e0 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.RowSel = 0 | e0 | 1 0 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.RowSel = 1 | e30009 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.Row = 0 | e0 | 0 0 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.Row = 1 | e30009 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.Row = g.Row | e30009 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.TopRow = 0 | e30009 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.TopRow = 1 | e30009 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.Col = 2 | e30009 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.ColSel = 2 | e0 | 1 1 1 2 | 1 1 top 1 | head
        Rows = 1 in the file | g.RowHeight(1) = 500 | e30009 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.TextMatrix(1, 1) = 'z' | e381 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.Sort = 1 | e0 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.Clear | e0 | 1 1 1 1 | 1 1 top 1 |
        Rows = 1 in the file | g.FormatString = 'A|B|C' | e0 | 1 1 1 1 | 1 1 top 1 | B
        Rows = 1 in the file | g.Rows = 0 | e0 | -1 -1 1 1 | 0 0 top 0 |
        Rows = 1 in the file | g.FixedRows = 0 | e0 | 0 0 1 1 | 1 0 top 0 | head
        Rows = 1 in the file | g.RemoveItem 1 | e0 | -1 -1 1 1 | 0 0 top 0 |
        Rows = 1 in the file | g.AddItem 'a' | e0 | 1 1 1 1 | 2 1 top 1 | head/
        Rows = 1 in the file | g.AllowBigSelection = False | e0 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.SelectionMode = 1 | e0 | 1 1 1 1 | 1 1 top 1 | head
        Rows = 1 in the file | g.FillStyle = 1: g.Text = 'f' | e381 | 1 1 1 1 | 1 1 top 1 | head
        3 rows, all fixed | g.Row | Long 2
        3 rows, all fixed | g.RowSel | Long 2
        3 rows, all fixed | g.Text | String low
        3 rows, all fixed | g.Clip | String low
        3 rows, all fixed | g.CellFontBold | Boolean False
        3 rows, all fixed | g.CellAlignment | Integer 0
        3 rows, all fixed | g.CellFontName | String MS Sans Serif
        3 rows, all fixed | g.RowHeight(0) | Long 240
        3 rows, all fixed | g.RowHeight(1) | Long 240
        3 rows, all fixed | g.TextMatrix(1, 1) | String
        3 rows, all fixed | g.TextArray(1) | String head
        3 rows, all fixed | g.TextArray(4) | String
        3 rows, all fixed | g.TopRow | Long 3
        3 rows, all fixed | g.LeftCol | Long 1
        3 rows, all fixed | g.Text = 'new' | e0 | 2 2 1 1 | 3 3 top 3 | head//new
        3 rows, all fixed | g.Clip = 'new' | e0 | 2 2 1 1 | 3 3 top 3 | head//new
        3 rows, all fixed | g.CellBackColor = vbRed | e0 | 2 2 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.CellFontBold = True | e0 | 2 2 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.RowSel = 0 | e0 | 2 0 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.RowSel = 1 | e0 | 2 1 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.Row = 0 | e0 | 0 0 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.Row = 1 | e0 | 1 1 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.Row = g.Row | e0 | 2 2 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.TopRow = 0 | e30009 | 2 2 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.TopRow = 1 | e30009 | 2 2 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.Col = 2 | e0 | 2 2 2 2 | 3 3 top 3 | head//low
        3 rows, all fixed | g.ColSel = 2 | e0 | 2 2 1 2 | 3 3 top 3 | head//low
        3 rows, all fixed | g.RowHeight(1) = 500 | e0 | 2 2 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.TextMatrix(1, 1) = 'z' | e0 | 2 2 1 1 | 3 3 top 3 | head/z/low
        3 rows, all fixed | g.Sort = 1 | e0 | 2 2 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.Clear | e0 | 2 2 1 1 | 3 3 top 3 | //
        3 rows, all fixed | g.FormatString = 'A|B|C' | e0 | 2 2 1 1 | 3 3 top 3 | B//low
        3 rows, all fixed | g.Rows = 0 | e0 | -1 -1 1 1 | 0 0 top 0 |
        3 rows, all fixed | g.FixedRows = 0 | e0 | 0 0 1 1 | 3 0 top 0 | head//low
        3 rows, all fixed | g.RemoveItem 1 | e30000 | 2 2 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.AddItem 'a' | e0 | 3 3 1 1 | 4 3 top 3 | head//low/
        3 rows, all fixed | g.AllowBigSelection = False | e0 | 2 2 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.SelectionMode = 1 | e0 | 2 2 1 1 | 3 3 top 3 | head//low
        3 rows, all fixed | g.FillStyle = 1: g.Text = 'f' | e0 | 2 2 1 1 | 3 3 top 3 | head//f
        4 rows, 1 fixed | g.Row | Long 1
        4 rows, 1 fixed | g.RowSel | Long 1
        4 rows, 1 fixed | g.Text | String one
        4 rows, 1 fixed | g.Clip | String one
        4 rows, 1 fixed | g.CellFontBold | Boolean False
        4 rows, 1 fixed | g.CellAlignment | Integer 0
        4 rows, 1 fixed | g.CellFontName | String MS Sans Serif
        4 rows, 1 fixed | g.RowHeight(0) | Long 240
        4 rows, 1 fixed | g.RowHeight(1) | Long 240
        4 rows, 1 fixed | g.TextMatrix(1, 1) | String one
        4 rows, 1 fixed | g.TextArray(1) | String head
        4 rows, 1 fixed | g.TextArray(4) | String one
        4 rows, 1 fixed | g.TopRow | Long 1
        4 rows, 1 fixed | g.LeftCol | Long 1
        4 rows, 1 fixed | g.Text = 'new' | e0 | 1 1 1 1 | 4 1 top 1 | head/new//
        4 rows, 1 fixed | g.Clip = 'new' | e0 | 1 1 1 1 | 4 1 top 1 | head/new//
        4 rows, 1 fixed | g.CellBackColor = vbRed | e0 | 1 1 1 1 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.CellFontBold = True | e0 | 1 1 1 1 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.RowSel = 0 | e0 | 1 0 1 1 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.RowSel = 1 | e0 | 1 1 1 1 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.Row = 0 | e0 | 0 0 1 1 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.Row = 1 | e0 | 1 1 1 1 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.Row = g.Row | e0 | 1 1 1 1 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.TopRow = 0 | e30009 | 1 1 1 1 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.TopRow = 1 | e0 | 1 1 1 1 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.Col = 2 | e0 | 1 1 2 2 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.ColSel = 2 | e0 | 1 1 1 2 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.RowHeight(1) = 500 | e0 | 1 1 1 1 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.TextMatrix(1, 1) = 'z' | e0 | 1 1 1 1 | 4 1 top 1 | head/z//
        4 rows, 1 fixed | g.Sort = 1 | e0 | 1 1 1 1 | 4 1 top 1 | head///one
        4 rows, 1 fixed | g.Clear | e0 | 1 1 1 1 | 4 1 top 1 | ///
        4 rows, 1 fixed | g.FormatString = 'A|B|C' | e0 | 1 1 1 1 | 4 1 top 1 | B/one//
        4 rows, 1 fixed | g.Rows = 0 | e0 | -1 -1 1 1 | 0 0 top 0 |
        4 rows, 1 fixed | g.FixedRows = 0 | e0 | 0 0 1 1 | 4 0 top 0 | head/one//
        4 rows, 1 fixed | g.RemoveItem 1 | e0 | 1 1 1 1 | 3 1 top 1 | head//
        4 rows, 1 fixed | g.AddItem 'a' | e0 | 1 1 1 1 | 5 1 top 1 | head/one///
        4 rows, 1 fixed | g.AllowBigSelection = False | e0 | 1 1 1 1 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.SelectionMode = 1 | e0 | 1 1 1 1 | 4 1 top 1 | head/one//
        4 rows, 1 fixed | g.FillStyle = 1: g.Text = 'f' | e0 | 1 1 1 1 | 4 1 top 1 | head/f//
        """;

    private const string Keys = """
        Rows = 1 in code | Down | | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in code | Up | | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in code | Right | LeaveCell SelChange EnterCell RowColChange | 0 0 2 2 | 1 1 top 1 left 1 | bars --
        Rows = 1 in code | Left | LeaveCell SelChange EnterCell RowColChange | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in code | PageDown | | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in code | PageUp | | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in code | Home | | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in code | End | LeaveCell SelChange EnterCell RowColChange | 0 0 2 2 | 1 1 top 1 left 1 | bars --
        Rows = 1 in the file | Down | LeaveCell SelChange EnterCell RowColChange | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in the file | Up | | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in the file | Right | LeaveCell SelChange EnterCell RowColChange | 0 0 2 2 | 1 1 top 1 left 1 | bars --
        Rows = 1 in the file | Left | LeaveCell SelChange EnterCell RowColChange | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in the file | PageDown | | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in the file | PageUp | | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in the file | Home | | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in the file | End | LeaveCell SelChange EnterCell RowColChange | 0 0 2 2 | 1 1 top 1 left 1 | bars --
        3 rows, all fixed | Down | | 2 2 1 1 | 3 3 top 3 left 1 | bars --
        3 rows, all fixed | Up | | 2 2 1 1 | 3 3 top 3 left 1 | bars --
        3 rows, all fixed | Right | LeaveCell SelChange EnterCell RowColChange | 2 2 2 2 | 3 3 top 3 left 1 | bars --
        3 rows, all fixed | Left | LeaveCell SelChange EnterCell RowColChange | 2 2 1 1 | 3 3 top 3 left 1 | bars --
        3 rows, all fixed | PageDown | | 2 2 1 1 | 3 3 top 3 left 1 | bars --
        3 rows, all fixed | PageUp | | 2 2 1 1 | 3 3 top 3 left 1 | bars --
        3 rows, all fixed | Home | | 2 2 1 1 | 3 3 top 3 left 1 | bars --
        3 rows, all fixed | End | LeaveCell SelChange EnterCell RowColChange | 2 2 2 2 | 3 3 top 3 left 1 | bars --
        4 rows, 1 fixed | Down | LeaveCell SelChange EnterCell RowColChange | 2 2 1 1 | 4 1 top 1 left 1 | bars --
        4 rows, 1 fixed | Up | LeaveCell SelChange EnterCell RowColChange | 1 1 1 1 | 4 1 top 1 left 1 | bars --
        4 rows, 1 fixed | Right | LeaveCell SelChange EnterCell RowColChange | 1 1 2 2 | 4 1 top 1 left 1 | bars --
        4 rows, 1 fixed | Left | LeaveCell SelChange EnterCell RowColChange | 1 1 1 1 | 4 1 top 1 left 1 | bars --
        4 rows, 1 fixed | PageDown | LeaveCell SelChange EnterCell RowColChange | 3 3 1 1 | 4 1 top 1 left 1 | bars --
        4 rows, 1 fixed | PageUp | LeaveCell SelChange EnterCell RowColChange | 1 1 1 1 | 4 1 top 1 left 1 | bars --
        4 rows, 1 fixed | Home | | 1 1 1 1 | 4 1 top 1 left 1 | bars --
        4 rows, 1 fixed | End | LeaveCell SelChange EnterCell RowColChange | 1 1 2 2 | 4 1 top 1 left 1 | bars --
        """;

    private const string Clicks = """
        Rows = 1 in code | click on the header, column 1 | MouseDown0,1 MouseUp Click | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in code | click under the rows | MouseDown1,1 MouseUp Click | 0 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in code | click on the fixed corner | MouseDown0,0 SelChange MouseUp Click | 0 0 1 2 | 1 1 top 1 left 1 | bars --
        Rows = 1 in code | click right of the columns | MouseDown0,2 MouseUp Click | 0 0 1 2 | 1 1 top 1 left 1 | bars --
        Rows = 1 in the file | click on the header, column 1 | MouseDown0,1 SelChange MouseUp Click | 1 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in the file | click under the rows | MouseDown1,1 MouseUp Click | 1 0 1 1 | 1 1 top 1 left 1 | bars --
        Rows = 1 in the file | click on the fixed corner | MouseDown0,0 SelChange MouseUp Click | 1 0 1 2 | 1 1 top 1 left 1 | bars --
        Rows = 1 in the file | click right of the columns | MouseDown0,2 MouseUp Click | 1 0 1 2 | 1 1 top 1 left 1 | bars --
        3 rows, all fixed | click on the header, column 1 | MouseDown0,1 MouseUp Click | 2 2 1 1 | 3 3 top 3 left 1 | bars --
        3 rows, all fixed | click under the rows | MouseDown3,1 MouseUp Click | 2 2 1 1 | 3 3 top 3 left 1 | bars --
        3 rows, all fixed | click on the fixed corner | MouseDown0,0 SelChange MouseUp Click | 2 2 1 2 | 3 3 top 3 left 1 | bars --
        3 rows, all fixed | click right of the columns | MouseDown0,2 MouseUp Click | 2 2 1 2 | 3 3 top 3 left 1 | bars --
        4 rows, 1 fixed | click on the header, column 1 | MouseDown0,1 SelChange MouseUp Click | 1 3 1 1 | 4 1 top 1 left 1 | bars --
        4 rows, 1 fixed | click under the rows | LeaveCell EnterCell RowColChange MouseDown3,1 SelChange MouseUp Click | 3 3 1 1 | 4 1 top 1 left 1 | bars --
        4 rows, 1 fixed | click on the fixed corner | LeaveCell EnterCell RowColChange MouseDown0,0 SelChange MouseUp Click | 1 3 1 2 | 4 1 top 1 left 1 | bars --
        4 rows, 1 fixed | click right of the columns | LeaveCell EnterCell RowColChange MouseDown0,2 SelChange MouseUp Click | 1 3 2 2 | 4 1 top 1 left 1 | bars --
        """;

    private const string At = "g.Row & \" \" & g.RowSel & \" \" & g.Col & \" \" & g.ColSel & \" | \" & g.Rows & \" \" & g.FixedRows";
    private const string State = At + " & \" \" & g.Cols & \" \" & g.FixedCols & \" | top \" & g.TopRow & \" left \" & g.LeftCol";

    private static string[] Lines(string answers) => answers.ReplaceLineEndings("\n").Split('\n').Select(line => line.TrimEnd()).ToArray();
    private static string Code(string statement) => statement.Replace('\'', '"');
    private static string Text(string text) => text.Replace("\"", "\"\"");

    private static string Fresh => "    Unload Form1: Load Form1: Set g = Form1.xMSFlexGrid: g.Cols = 3: t = \"\": Err.Clear\n";

    // One program for all of them, each on a form of its own.
    private static Task<List<string>> Run(IEnumerable<string> lines, params IReadOnlyList<string> saved) =>
        MembersOfEveryControlTests.Run("MSFlexGrid", "    Dim g As Object, t As String, i As Long\n" + string.Concat(lines), saved);

    // Each line in a program of its own, so that one that's refused says so in its place.
    private static async Task<string> Answer(string line, string program, params IReadOnlyList<string> saved)
    {
        try { return string.Join(" // ", await Run([program], saved)); }
        catch (Exception refused) { return $"{line}: {refused.Message}"; }
    }

    private static async Task Equal(IEnumerable<string> lines, Func<string, string> program, params IReadOnlyList<string> saved)
    {
        var wrong = new List<string>();
        foreach (var line in lines)
            if (await Answer(line, program(line), saved) is var answer && answer != line) wrong.Add($"VB6: {line}\n  is: {answer}");
        string.Join("\n", wrong).Should().BeEmpty();
    }

    private static string Steps(string statements)
    {
        var step = 0;
        return string.Concat(Regex.Split(statements, " : ").Select(statement => statement switch
        {
            "FILL" => "    g.AddItem \"1\" & vbTab & \"pear\": g.AddItem \"2\" & vbTab & \"Apple\": g.AddItem \"3\" & vbTab & \"fig\"\n" + Count(ref step),
            _ when statement.StartsWith("Sort ", StringComparison.Ordinal) => $"    g.Col = 1: g.Sort = {statement[5..]}\n",
            _ => $"    g{Regex.Replace(Code(statement), @"= \.", "= g.")}\n    If Err.Number Then t = t & \" step {step} e\" & Err.Number: Err.Clear\n" + Count(ref step),
        }));

        static string Count(ref int step)
        {
            step++;
            return "";
        }
    }

    [AvaloniaFact]
    public async Task After_each_change_of_size()
    {
        await Equal(Lines(Statements), line => Fresh + Steps(line[..line.IndexOf(" >> ", StringComparison.Ordinal)])
            + $"    Debug.Print \"{Text(line[..line.IndexOf(" >> ", StringComparison.Ordinal)])} >> \" & {State} & \" |\" & t\n");
    }

    [AvaloniaFact]
    public async Task A_sort_leaves_the_header_where_it_is()
    {
        await Equal(Lines(Sorts), line => Fresh + Steps(line[..line.IndexOf(" >> ", StringComparison.Ordinal)])
            + "    t = \"\": For i = 0 To g.Rows - 1: t = t & \" \" & g.TextMatrix(i, 1): Next\n"
            + $"    Debug.Print \"{Text(line[..line.IndexOf(" >> ", StringComparison.Ordinal)])} >>\" & t & \" | \" & g.Row & \" \" & g.RowSel & \" \" & g.Col & \" \" & g.ColSel & \" |\"\n");
    }

    [AvaloniaFact]
    public async Task Out_of_a_forms_file()
    {
        var lines = Lines(Saved);
        foreach (var pair in lines.Chunk(2))
        {
            var name = pair[0][..pair[0].IndexOf(" >> ", StringComparison.Ordinal)];
            var saved = Regex.Matches(name, @"(\w+)=(\d+)").Select(m => $"      {m.Groups[1].Value,-16}=   {m.Groups[2].Value}").ToArray();
            (await Run([$"    Set g = Form1.xMSFlexGrid\n    Debug.Print \"{name} >> \" & {State}\n    Err.Clear: g.AddItem \"a\"\n    Debug.Print \"{name}, then AddItem >> \" & {State} & \" e\" & Err.Number\n"], saved))
                .Should().Equal(pair);
        }
    }

    [AvaloniaFact]
    public void No_event_tells_of_it()
    {
        string[] lines = Lines(Events);
        using var run = Open([], "ev = \"\"", string.Concat(lines.Select((line, i) =>
        {
            var statements = Regex.Match(line, @"^events, (.*) \[").Groups[1].Value;
            return $"    ev = \"\"\n    {string.Join("\n    ", Regex.Split(statements, " : ").Select(s => "g." + Code(s)))}\n    Debug.Print \"{Text(line[..line.IndexOf(" >>", StringComparison.Ordinal)])} >>\" & ev & \" | \" & {State}\n";
        })));
        run.Printed.Clear();
        run.Call("Go");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(lines);
    }

    // The last page is shown when the first row was further on, and nothing tells of it. The grid is on the screen: it takes its size.
    [AvaloniaTheory]
    [InlineData("g.Cols = 3: g.Rows = 50: g.TopRow = 20", "g.Rows = 21", "| 1 1 1 1 | 21 1 top 17 left 1")]
    [InlineData("g.Cols = 3: g.Rows = 50: g.TopRow = 20", "g.Rows = 20", "| 1 1 1 1 | 20 1 top 16 left 1")]
    [InlineData("g.Cols = 3: g.Rows = 50: g.TopRow = 20", "g.Rows = 10", "| 1 1 1 1 | 10 1 top 6 left 1")]
    [InlineData("g.Cols = 3: g.Rows = 50: g.TopRow = 20", "g.Rows = 40", "| 1 1 1 1 | 40 1 top 20 left 1")]
    [InlineData("g.Cols = 3: g.Rows = 50: g.TopRow = 20", "g.Rows = 1", "| 0 0 1 1 | 1 1 top 1 left 1")]
    [InlineData("g.Cols = 50: g.LeftCol = 20", "g.Cols = 10", "| 1 1 1 1 | 2 1 top 1 left 8")]
    public void Fewer_rows_show_the_last_page(string before, string change, string expected)
    {
        using var run = Open([], before, "            " + change, width: 3000);
        run.Call("Report");
        run.Call("Go");
        run.Window.UpdateLayout();
        run.Call("Report");
        run.Errors.Should().BeEmpty();
        run.Printed[^1].Trim().Should().Be(expected);
    }

    private static readonly Dictionary<string, (string[] Saved, string Set)> Setups = new()
    {
        ["Rows = 1 in code"] = ([], "g.Rows = 1: g.TextMatrix(0, 1) = \"head\""),
        ["Rows = 1 in the file"] = (["      Rows            =   1"], "g.TextMatrix(0, 1) = \"head\""),
        ["3 rows, all fixed"] = ([], "g.Rows = 5: g.FixedRows = 3: g.Rows = 3: g.TextMatrix(0, 1) = \"head\": g.TextMatrix(2, 1) = \"low\""),
        ["4 rows, 1 fixed"] = ([], "g.Rows = 4: g.TextMatrix(0, 1) = \"head\": g.TextMatrix(1, 1) = \"one\""),
    };

    [AvaloniaTheory]
    [InlineData("Rows = 1 in code")]
    [InlineData("Rows = 1 in the file")]
    [InlineData("3 rows, all fixed")]
    [InlineData("4 rows, 1 fixed")]
    public async Task What_the_grid_says_then(string grid)
    {
        var (saved, set) = Setups[grid];
        var lines = Lines(Members).Where(line => line.StartsWith(grid + " |", StringComparison.Ordinal)).ToArray();
        await Equal(lines, line =>
        {
            var part = line.Split(" | ");
            var head = $"{Fresh}    {set}: Err.Clear\n";
            if (part.Length == 3)
                return head + $"    r = \"\": r = {Code(part[1])}\n    If Err.Number Then t = \"e\" & Err.Number Else t = TypeName(r) & \" \" & r\n    Debug.Print RTrim(\"{Text(grid + " | " + part[1])} | \" & t)\n";
            return head + $"    {Regex.Replace(Code(part[1]), "vbRed", "255")}\n    e = Err.Number\n    t = \"\": For i = 0 To g.Rows - 1: t = t & g.TextMatrix(i, 1) & IIf(i < g.Rows - 1, \"/\", \"\"): Next\n"
                + $"    Debug.Print RTrim(\"{Text(grid + " | " + part[1])} | e\" & e & \" | \" & {At} & \" top \" & g.TopRow & \" | \" & t)\n";
        }, saved);
    }

    private static OptionTabStopTests.Run Open(string[] saved, string load, string go = "", int width = 5000) => OptionTabStopTests.Start((MembersOfEveryControlTests.FormWith("MSFlexGrid", saved) + $$"""
        Private ev As String
        Private Sub xMSFlexGrid_LeaveCell(): ev = ev & " LeaveCell" & Where: End Sub
        Private Sub xMSFlexGrid_EnterCell(): ev = ev & " EnterCell" & Where: End Sub
        Private Sub xMSFlexGrid_RowColChange(): ev = ev & " RowColChange" & Where: End Sub
        Private Sub xMSFlexGrid_SelChange(): ev = ev & " SelChange" & Where: End Sub
        Private Sub xMSFlexGrid_Scroll(): ev = ev & " Scroll" & Where: End Sub
        Private Function Where() As String
            Where = "(" & xMSFlexGrid.Row & "," & xMSFlexGrid.Col & ")"
        End Function
        Private Sub Form_Load()
            Dim g As Object
            Set g = xMSFlexGrid
            g.Move 120, 120, {{width}}, 1500
            {{load}}
        End Sub
        Public Sub Go()
            Dim g As Object
            Set g = xMSFlexGrid
        {{go}}
        End Sub
        Public Sub Report()
            Dim g As Object
            Set g = xMSFlexGrid
            Debug.Print ev & " | " & {{At}} & " top " & g.TopRow & " left " & g.LeftCol
            ev = ""
        End Sub

        """).ReplaceLineEndings("\r\n"));

    [AvaloniaTheory]
    [InlineData("Rows = 1 in code")]
    [InlineData("Rows = 1 in the file")]
    [InlineData("3 rows, all fixed")]
    [InlineData("4 rows, 1 fixed")]
    public void Keys_and_clicks(string grid)
    {
        var (saved, set) = Setups[grid];
        var wrong = new List<string>();
        foreach (var answers in new[] { Keys, Clicks })
        {
            using var run = Open(saved, "g.Cols = 3: " + set);
            var control = run.Window.GetVisualDescendants().OfType<VBMSFlexGrid>().Single();
            control.Focus();
            run.Call("Report");
            run.Printed.Clear();
            foreach (var line in Lines(answers).Where(line => line.StartsWith(grid + " |", StringComparison.Ordinal)))
            {
                var part = Regex.Match(line, @"^(.*?) \| (.*?) \|(.*?)\| (.*?) \| (.*?) \| bars").Groups.Values.Select(g => g.Value).Skip(1).ToArray();
                if (Enum.TryParse<PhysicalKey>(part[1] switch { "Down" or "Up" or "Right" or "Left" => "Arrow" + part[1], var key => key }, out var pressed))
                    run.Press(pressed);
                else
                {
                    var at = part[1] switch { "click on the header, column 1" => new Point(80, 8), "click under the rows" => new Point(80, 80), "click on the fixed corner" => new Point(10, 8), _ => new Point(280, 8) };
                    var point = control.TranslatePoint(at, run.Window)!.Value;
                    run.Window.MouseDown(point, MouseButton.Left);
                    run.Window.MouseUp(point, MouseButton.Left);
                }
                run.Call("Report");
                var kinds = string.Join(' ', part[2].Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(e => !e.StartsWith("Mouse", StringComparison.Ordinal) && e != "Click"));
                if (Regex.Replace(run.Printed[^1], @"\(\d+,\d+\)", "").Trim() is var answer && answer != $"{kinds} | {part[3]} | {part[4]}".Trim())
                    wrong.Add($"VB6: {line}\n  is: {answer} {string.Join(' ', run.Errors)}");
            }
            wrong.AddRange(run.Errors.Select(error => error.ToString()!));
        }
        string.Join("\n", wrong).Should().BeEmpty();
    }
}
