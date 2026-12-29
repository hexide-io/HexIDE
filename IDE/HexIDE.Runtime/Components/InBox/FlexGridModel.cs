using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HexIDE.Runtime.Printing;

namespace HexIDE.Runtime.Components.InBox;

/// <summary>The measured MSFlexGrid shape, cursor and text state (#1099), independent of drawing and input.</summary>
internal sealed class FlexGridModel
{
    private int rows = 2, cols = 2, fixedRows = 1, fixedCols = 1;
    private int row = 1, col = 1, rowSel = 1, colSel = 1, fillStyle, selectionMode;
    private readonly Dictionary<(int Row, int Col), string> text = new();

    public Action<string>? CellEvent { get; set; }

    /// <summary>
    /// Waits for the handlers that <see cref="CellEvent"/> has started. One can stand at a MsgBox, and in every run with a debugger mostly at its first
    /// statement, when CellEvent returns. The grid goes on once it's through, as in VB6, or what LeaveCell saves lands in the next cell (#9106).
    /// </summary>
    internal Func<ValueTask>? HandlersDone { get; set; }

    private ValueTask Raise(string name)
    {
        CellEvent?.Invoke(name);
        return HandlersDone?.Invoke() ?? ValueTask.CompletedTask;
    }

    public int TopRow { get; private set; } = 1;
    public int LeftCol { get; private set; } = 1;

    internal readonly Dictionary<string, long> Appearance = new()
    {
        ["backcolor"] = 0x80000005, ["forecolor"] = 0x80000008,
        ["backcolorfixed"] = 0x8000000f, ["forecolorfixed"] = 0x80000012,
        ["backcolorsel"] = 0x8000000d, ["forecolorsel"] = 0x8000000e,
        ["backcolorbkg"] = 0x808080, ["gridcolor"] = 0xc0c0c0, ["gridcolorfixed"] = 0,
        ["gridlines"] = 1, ["gridlinesfixed"] = 2, ["gridlinewidth"] = 1,
        ["focusrect"] = 1, ["highlight"] = 1, ["wordwrap"] = 0, ["scrollbars"] = 3,
        ["redraw"] = 1, ["borderstyle"] = 1, ["appearance"] = 1, ["textstyle"] = 0, ["textstylefixed"] = 0,
        ["scrolltrack"] = 0, ["allowuserresizing"] = 0, ["mergecells"] = 0, ["picturetype"] = 0, ["oledropmode"] = 0,
    };

    /// <summary>With it off nothing new is drawn, also not by Refresh, and everything else goes on as with it on (measured, #9046).</summary>
    internal bool Redraw => Appearance["redraw"] != 0;

    /// <summary>The border's width in pixels: a sunken edge with Appearance 1, and a line with 0 (measured, #9046).</summary>
    internal int Border => Appearance["borderstyle"] == 0 ? 0 : Appearance["appearance"] == 0 ? 1 : 2;

    /// <summary>What CellLeft and CellTop count besides, in twips: a pixel more than the sunken edge has (measured, #9046).</summary>
    internal int CellInset => Border switch { 0 => 0, 1 => 15, _ => 45 };

    private VBFont font = VBFont.Default;
    private int fontHeight = 13;

    /// <summary>The grid's font. A row nobody gave a height is as high as it needs, and a column four times as wide (measured, #9046).</summary>
    internal VBFont Font
    {
        get => font;
        set
        {
            if (font == value) return;
            font = value;
            fontHeight = value.IsPlainDefault() ? 13 : InFont(metrics => metrics.Height);
            WriteHeadings();
        }
    }

    private int LineHeight => (fontHeight + 3) * 15;

    /// <summary>Where a row or a column starts in the grid as it's scrolled now, in twips.</summary>
    internal int RowPlace(int index)
    {
        if (index < 0 || index >= rows) throw InvalidRow();
        return Place(index, fixedRows, TopRow, GetRowHeight);
    }

    internal int ColPlace(int index)
    {
        if (index < 0 || index >= cols) throw InvalidColumn();
        return Place(index, fixedCols, LeftCol, GetColWidth);
    }

    private static int Place(int index, int fixedCount, int first, Func<int, int> size)
    {
        var place = 0;
        for (var i = 0; i < index; i++) place += size(i);
        if (index >= fixedCount)
            for (var i = fixedCount; i < first; i++) place -= size(i);
        return place;
    }

    private T InFont<T>(Func<IPrinterFontMetrics, T> measure)
    {
        using var metrics = PrinterTextMetrics.Instance.Open(new PrinterTextStyle(font.FontFamilyName, Math.Max(1, (int)Math.Round(font.ToFontSize())), font.Bold, font.Italic)
        {
            Charset = (byte)font.Charset,
        });
        return measure(metrics);
    }

    internal object? CellFormat(int r, int c, string member) =>
        cellFormatting.GetValueOrDefault((r, c, member));

    internal async ValueTask ScrollTo(int firstRow, int firstCol)
    {
        if (TopRow != firstRow)
        {
            TopRow = firstRow;
            await Raise("Scroll");
            firstCol = Math.Min(firstCol, Math.Max(fixedCols, cols - 1));
        }
        if (LeftCol != firstCol)
        {
            LeftCol = firstCol;
            await Raise("Scroll");
        }
    }

    // Fewer rows or columns can move the first one shown, and no Scroll tells of that (measured, #9023).
    internal void StartAt(int firstRow, int firstCol) => (TopRow, LeftCol) = (firstRow, firstCol);

    // Saved-file probe: cursor and viewport start at the first cell that isn't fixed, whether the grid has one or not (measured, #9023).
    internal void LoadFixedCells(int loadedRows, int loadedCols)
    {
        fixedRows = row = rowSel = TopRow = Math.Min(loadedRows, rows);
        fixedCols = col = colSel = LeftCol = Math.Min(loadedCols, cols);
    }

    /// <summary>
    /// What another number of rows does to the fixed ones, the current one, the end of the selection and the first one shown, and the same for columns. All
    /// may be fixed. A current one that is fixed goes to the first that isn't, or to the last there is, and takes the selection along; one that is
    /// gone goes to the last. No event tells of it (measured: an-msflexgrid-with-only-its-header.md, #9023).
    /// </summary>
    private static (int Fixed, int Current, int Selected, int First) Fit(int count, int fixedCount, int current, int selected, int first)
    {
        fixedCount = Math.Min(fixedCount, count);
        if (current < fixedCount) current = selected = fixedCount;
        return (fixedCount, Math.Min(current, count - 1), Math.Min(selected, count - 1), Math.Clamp(first, fixedCount, Math.Max(fixedCount, count - 1)));
    }

    /// <summary>For a control array's new element: how the grid is laid out and what it looks like, not what's in the cells (measured, #9011).</summary>
    internal void CopyTo(FlexGridModel copy)
    {
        foreach (var (name, value) in Appearance)
            copy.Appearance[name] = value;
        (copy.rows, copy.cols) = (rows, cols);
        copy.DiscardRemoved();
        copy.LoadFixedCells(fixedRows, fixedCols);
        (copy.fillStyle, copy.selectionMode, copy.AllowBigSelection) = (fillStyle, selectionMode, AllowBigSelection);
        if (RowHeightMin > 0)
            copy.SetRowHeightMin(RowHeightMin);
        if (formatString.Length != 0)
            copy.FormatString = formatString;
    }

    public int Rows
    {
        get => rows;
        set
        {
            if (value < 0) throw InvalidRow();
            if (value == rows) return;
            CheckCells(value, cols);
            var fewer = value < rows;
            rows = value;
            (fixedRows, row, rowSel, TopRow) = Fit(rows, fixedRows, row, rowSel, TopRow);
            if (fewer) DiscardRemoved();
        }
    }

    public int Cols
    {
        get => cols;
        set
        {
            if (value < 0) throw InvalidColumn();
            if (value == cols) return;
            CheckCells(rows, value);
            var fewer = value < cols;
            cols = value;
            (fixedCols, col, colSel, LeftCol) = Fit(cols, fixedCols, col, colSel, LeftCol);
            if (fewer) DiscardRemoved();
        }
    }

    public int FixedRows
    {
        get => fixedRows;
        set
        {
            if (value < 0) throw InvalidRow();
            if (value >= rows) throw Error(30016, "FixedRows must be at least one less than Rows value");
            if (value != fixedRows) fixedRows = row = rowSel = TopRow = value;
        }
    }

    public int FixedCols
    {
        get => fixedCols;
        set
        {
            if (value < 0) throw InvalidColumn();
            if (value >= cols) throw Error(30017, "FixedCols must be at least one less than Cols value");
            if (value != fixedCols) fixedCols = col = colSel = LeftCol = value;
        }
    }

    public int Row
    {
        get => row;
        set => AtOnce(SetRow(value));
    }

    public int Col
    {
        get => col;
        set => AtOnce(SetCol(value));
    }

    // Where no program runs that could have a handler. A statement of a program awaits SetRow or SetCol.
    internal static void AtOnce(ValueTask moving)
    {
        if (!moving.IsCompleted) throw new InvalidOperationException("The program's LeaveCell isn't through yet: await SetRow or SetCol.");
        moving.GetAwaiter().GetResult();
    }

    internal ValueTask SetRow(int value)
    {
        CheckRow(value);
        return MoveTo(value, col);
    }

    internal ValueTask SetCol(int value)
    {
        CheckColumn(value);
        if (NoSuchRow) throw InvalidRow();
        return MoveTo(row, value);
    }

    // Row and Col take the selection away, both its rows and its columns, also where they're set to what they are (measured, #9023).
    private async ValueTask MoveTo(int toRow, int toCol)
    {
        var moved = (toRow, toCol) != (row, col);
        if (moved) (toRow, toCol) = await Leave(toRow, toCol);
        (row, rowSel, col, colSel) = (toRow, toRow, toCol, toCol);
        if (moved) await EnterCell();
    }

    // A form's file with all its rows fixed has the row behind them as the current one, where there is none. It stays so until the program or the user goes
    // to another, or adds one (measured, #9023).
    internal bool NoSuchRow => rows > 0 && row >= rows;

    public int RowSel { get => rowSel; set { CheckRow(value); rowSel = value; } }
    public int ColSel { get => colSel; set { CheckColumn(value); colSel = value; } }
    public int FillStyle { get => fillStyle; set => fillStyle = Choice(value, 1); }

    public int SelectionMode { get => selectionMode; set => selectionMode = Choice(value, 2); }

    public bool AllowBigSelection { get; set; } = true;

    /// <summary>
    /// What pressing the left button on a cell selects, before MouseDown is told of it (measured with real clicks in every SelectionMode, #9035). With whole rows the
    /// current cell is in the row's first column that isn't fixed, and with whole columns in the column's first row. A heading selects its column or its row
    /// with AllowBigSelection, and the corner everything. With Shift the current cell stays, but for a heading's side. It returns whether it took whole rows or
    /// whole columns, which a drag after it leaves whole.
    /// </summary>
    internal async ValueTask<(bool Rows, bool Columns)> SelectMouseCell(int atRow, int atCol, bool extend)
    {
        var heading = AllowBigSelection && atRow < fixedRows && selectionMode != 1;
        var side = AllowBigSelection && atCol < fixedCols && selectionMode != 2;
        var corner = AllowBigSelection && atRow < fixedRows && atCol < fixedCols;
        // With nothing but fixed cells, the current one stays (measured, #9023).
        if (rows <= fixedRows || cols <= fixedCols)
        {
            if (heading) rowSel = rows - 1;
            if (side) colSel = cols - 1;
            return (true, true);
        }
        (atRow, atCol) = (Math.Max(atRow, fixedRows), Math.Max(atCol, fixedCols));
        var wholeColumn = heading || corner || selectionMode == 2;
        var wholeRow = side || corner || selectionMode == 1;
        var toRow = wholeColumn ? fixedRows : extend ? row : atRow;
        var toCol = wholeRow ? fixedCols : extend ? col : atCol;
        var moved = (toRow, toCol) != (row, col);
        if (moved) (toRow, toCol) = await Leave(toRow, toCol);
        (row, rowSel, col, colSel) = (toRow, toRow, toCol, toCol);
        if (moved) await EnterCell();
        rowSel = wholeColumn ? rows - 1 : Math.Min(atRow, rows - 1);
        colSel = wholeRow ? cols - 1 : Math.Min(atCol, cols - 1);
        return (wholeRow, wholeColumn);
    }

    // The program's LeaveCell or Scroll may take rows or columns away, the one gone to among them. VB6 goes there all the same (measured, #9035).
    private async ValueTask<(int Row, int Col)> Leave(int toRow, int toCol)
    {
        await Raise("LeaveCell");
        return Within(toRow, toCol);
    }

    private (int Row, int Col) Within(int r, int c) => (Math.Clamp(r, 0, Math.Max(0, rows - 1)), Math.Clamp(c, 0, Math.Max(0, cols - 1)));

    /// <summary>Drags the end of the selection to a cell, but for whole rows or columns. Over the headings it's the first cell shown.</summary>
    internal void DragSelection(int atRow, int atCol, (bool Rows, bool Columns) whole)
    {
        var end = Within(atRow < fixedRows ? TopRow : atRow, atCol < fixedCols ? LeftCol : atCol);
        if (!whole.Columns) rowSel = end.Row;
        if (!whole.Rows) colSel = end.Col;
    }

    internal (int Row, int Col, int RowSel, int ColSel) Selected => (row, col, rowSel, colSel);

    /// <summary>
    /// Goes to a cell as a key does, or takes the end of the selection there with Shift (measured from every edge in every SelectionMode, #9035). Whole rows or
    /// columns are widened to in a step of their own, which SelChange tells of again. Scroll comes after LeaveCell, or before that second step.
    /// </summary>
    internal async ValueTask SelectKeyboardCell(int atRow, int atCol, bool extend, Func<int, int, ValueTask> scroll)
    {
        var whole = selectionMode != 0;
        if (!extend)
        {
            var moved = (atRow, atCol) != (row, col);
            var changed = Selected != (atRow, atCol, atRow, atCol);
            if (moved) (atRow, atCol) = await Leave(atRow, atCol);
            if (!whole) await scroll(atRow, atCol);
            (atRow, atCol) = Within(atRow, atCol);
            (row, rowSel, col, colSel) = (atRow, atRow, atCol, atCol);
            if (changed) await Raise("SelChange");
            if (moved) await EnterCell();
            if (!whole) return;
        }
        (atRow, atCol) = Within(atRow, atCol);
        var end = (Row: selectionMode == 2 ? rows - 1 : atRow, Col: selectionMode == 1 ? cols - 1 : atCol);
        var widens = end != (rowSel, colSel);
        // With Shift, a key that changes nothing doesn't scroll to the cell either.
        if (widens || !extend) await scroll(atRow, atCol);
        if (!widens) return;
        (rowSel, colSel) = Within(end.Row, end.Col);
        await Raise("SelChange");
    }

    private readonly Dictionary<int, int> columnWidths = new();
    private readonly Dictionary<int, int> rowHeights = new();
    private readonly Dictionary<int, int> columnAlignments = new();
    private readonly Dictionary<int, int> fixedAlignments = new();
    private readonly Dictionary<int, int> rowData = new();
    private readonly Dictionary<int, int> columnData = new();
    private readonly Dictionary<int, int> mergedRows = new();
    private readonly Dictionary<int, int> mergedColumns = new();

    public bool GetMergeRow(int index) { CheckRow(index); return mergedRows.ContainsKey(index); }
    public bool GetMergeCol(int index) { CheckColumn(index); return mergedColumns.ContainsKey(index); }
    public void SetMergeRow(int index, bool value) { CheckRow(index); Set(mergedRows, index, value); }
    public void SetMergeCol(int index, bool value) { CheckColumn(index); Set(mergedColumns, index, value); }

    /// <summary>Whether MergeCells makes this cell one with a neighbour of the same text.</summary>
    internal bool IsMerged(int r, int c)
    {
        if (Appearance["mergecells"] == 0) return false;
        var own = GetText(r, c);
        return mergedRows.ContainsKey(r) && (c > 0 && GetText(r, c - 1) == own || c < cols - 1 && GetText(r, c + 1) == own)
            || mergedColumns.ContainsKey(c) && (r > 0 && GetText(r - 1, c) == own || r < rows - 1 && GetText(r + 1, c) == own);
    }

    private static void Set(Dictionary<int, int> flags, int index, bool value)
    {
        if (value) flags[index] = 1;
        else flags.Remove(index);
    }

    public int GetColWidth(int index)
    {
        CheckColumn(index);
        return columnWidths.GetValueOrDefault(index, LineHeight * 4);
    }

    public void SetColWidth(int index, int value)
    {
        if (index != -1) CheckColumn(index);
        if (value < -1) throw Error(30014, "Invalid Column Width Value");
        foreach (var c in index == -1 ? Enumerable.Range(0, cols) : [index])
            if (value == -1) columnWidths.Remove(c);
            else columnWidths[c] = PixelTwips(value);
    }

    public int GetRowHeight(int index)
    {
        CheckRow(index);
        return rowHeights.TryGetValue(index, out var height) ? height : Math.Max(LineHeight, PixelTwips(RowHeightMin));
    }

    /// <summary>A row given a height keeps it, also one under RowHeightMin. -1 as the height takes it back, and -1 as the row is every row there is
    /// (measured, #9041).</summary>
    public void SetRowHeight(int index, int value)
    {
        if (index != -1) CheckRow(index);
        if (value < -1) throw Error(30013, "Invalid Row Height Value");
        foreach (var r in index == -1 ? Enumerable.Range(0, rows) : [index])
            if (value == -1) rowHeights.Remove(r);
            else rowHeights[r] = PixelTwips(value);
    }

    public int RowHeightMin { get; private set; }
    public void SetRowHeightMin(int value)
    {
        if (value < 0) throw Error(30013, "Invalid Row Height Value");
        RowHeightMin = value;
    }

    public int GetAlignment(int index, bool fixedCell = false)
    {
        if (index < 0 || index >= cols) throw Error(30004, "Application-defined or object-defined error");
        // A FixedAlignment nobody set is the column's own (measured, #9046).
        return fixedCell && fixedAlignments.TryGetValue(index, out var own) ? own : columnAlignments.GetValueOrDefault(index, 9);
    }

    public void SetFixedAlignment(int index, int value)
    {
        if (index < 0 || index >= cols) throw Error(30004, "Application-defined or object-defined error");
        if (value is < 0 or > 9) throw Error(30005, "Invalid Alignment value");
        fixedAlignments[index] = value;
    }

    public void SetColAlignment(int index, int value)
    {
        if (index < -1 || index >= cols) throw Error(30004, "Application-defined or object-defined error");
        if (value < 0 || value > 9) throw Error(30005, "Invalid Alignment value");
        foreach (var c in index == -1 ? Enumerable.Range(0, cols) : [index]) columnAlignments[c] = value;
    }

    private static int PixelTwips(int value) => checked((int)(Math.Round(value / 15.0) * 15));

    public string Text
    {
        get => NoSuchRow ? "" : GetText(row, col);
        set
        {
            if (fillStyle == 0) SetText(row, col, value);
            else
                foreach (var cell in Selection()) SetText(cell.Row, cell.Col, value);
        }
    }

    public string GetText(int atRow, int atCol)
    {
        CheckCell(atRow, atCol);
        return text.GetValueOrDefault((atRow, atCol), "");
    }

    public void SetText(int atRow, int atCol, string value)
    {
        CheckCell(atRow, atCol);
        if (value.Length == 0) text.Remove((atRow, atCol));
        else text[(atRow, atCol)] = value;
    }

    public string GetTextArray(int index)
    {
        CheckIndex(index);
        return GetText(index / cols, index % cols);
    }

    public void SetTextArray(int index, string value)
    {
        CheckIndex(index);
        SetText(index / cols, index % cols, value);
    }

    public string Clip
    {
        get
        {
            if (NoSuchRow) throw new VBRunTimeException(VBStandardError.OutOfMemory);
            var lines = new List<string>();
            for (var r = Math.Min(row, rowSel); r <= Math.Max(row, rowSel); r++)
            {
                var fields = new List<string>();
                for (var c = Math.Min(col, colSel); c <= Math.Max(col, colSel); c++)
                    fields.Add(GetText(r, c));
                lines.Add(string.Join('\t', fields));
            }
            return string.Join('\r', lines);
        }
        set
        {
            if (NoSuchRow) throw InvalidRow();
            var lines = value.Split('\r');
            var firstRow = Math.Min(row, rowSel);
            var firstCol = Math.Min(col, colSel);
            for (var r = 0; r < lines.Length && firstRow + r <= Math.Max(row, rowSel); r++)
            {
                var fields = lines[r].Split('\t');
                for (var c = 0; c < fields.Length && firstCol + c <= Math.Max(col, colSel); c++)
                    SetText(firstRow + r, firstCol + c, fields[c]);
            }
        }
    }

    private readonly Dictionary<(int Row, int Col, string Member), object> cellFormatting = new();
    internal static readonly string[] CellFormats =
    [
        "cellbackcolor", "cellforecolor", "cellalignment", "cellfontname", "cellfontsize", "cellfontbold", "cellfontitalic", "cellfontunderline", "cellfontstrikethrough",
        "celltextstyle", "cellpicturealignment",
    ];

    public object GetCellFormat(string member)
    {
        if (NoSuchRow)
            return member switch
            {
                "cellfontname" => "",
                "cellfontsize" => 0.0,
                "cellfontbold" => false,
                "cellbackcolor" or "cellforecolor" or "cellalignment" => throw InvalidRow(),
                _ => throw new NotImplementedException($"MSFlexGrid.{member} without a current row is not implemented (#1099)"),
            };
        CheckFormattingCell();
        if (cellFormatting.TryGetValue((row, col, member), out var value)) return value;
        return member switch
        {
            "cellfontname" => font.FontFamilyName,
            "cellfontsize" => font.Size,
            "cellfontbold" => font.Bold,
            "cellfontitalic" => font.Italic,
            "cellfontunderline" => font.Underline,
            "cellfontstrikethrough" => font.Strikethrough,
            "cellbackcolor" or "cellforecolor" or "celltextstyle" => 0L,
            "cellpicturealignment" => 0,
            // 0 for a cell nothing was set for, though it's drawn as 9 is (measured, #8913), or as its column's ColAlignment (#9041).
            "cellalignment" => 0,
            _ => throw new NotImplementedException($"MSFlexGrid.{member} default is not implemented (#1099)"),
        };
    }

    public void SetCellFormat(string member, object value)
    {
        if (NoSuchRow)
        {
            if (member == "cellfontbold") return;
            throw member == "cellbackcolor" ? InvalidRow()
                : new NotImplementedException($"MSFlexGrid.{member} without a current row is not implemented (#1099)");
        }
        CheckFormattingCell();
        if (member == "cellalignment")
        {
            var alignment = (int)value;
            if (alignment is < 0 or > 9) throw Error(30005, "Invalid Alignment value");
        }
        if (member == "celltextstyle") Choice((int)(long)value, 4);
        foreach (var cell in fillStyle == 0 ? [(row, col)] : Selection())
            // No name and no size give back the grid's own (measured, #8913).
            if (value is "" or 0.0) cellFormatting.Remove((cell.Item1, cell.Item2, member));
            else cellFormatting[(cell.Item1, cell.Item2, member)] = value;
    }

    public void AddItem(string item, int? index = null)
    {
        var at = index ?? rows;
        if (at >= 0 && at < fixedRows) throw Error(30001, "Cannot use AddItem on a fixed row");
        if (at < 0 || at > rows) throw Error(30002, "Grid does not contain that row");
        var fields = item.Split('\t');
        Rows++;
        if (at < rows - 1) MoveRows(r => r >= at ? r + 1 : r);
        for (var c = 0; c < fields.Length && c < cols; c++) SetText(at, c, fields[c]);
    }

    /// <summary>Takes the text and the looks of every cell, the fixed ones included. The sizes, the alignment of a column and the current cell stay (measured, #1099).</summary>
    public void Clear()
    {
        text.Clear();
        cellFormatting.Clear();
    }

    public void RemoveItem(int index)
    {
        if (index >= 0 && index < fixedRows) throw Error(30000, "Cannot do a RemoveItem on a fixed row");
        if (index < 0) throw new NotImplementedException("MSFlexGrid.RemoveItem negative index is not implemented (#1099)");
        // With only its fixed row left, the row behind it takes that one away, and no error (measured, #9023).
        if (rows == 1 && fixedRows == 1 && index == 1)
        {
            Rows = 0;
            return;
        }
        if (index >= rows) throw Error(30002, "Grid does not contain that row");
        if (rows - fixedRows == 1) throw Error(30015, "Can not remove last non-fixed row");
        if (cols == 0) throw new NotImplementedException("MSFlexGrid.RemoveItem without a column is not implemented (#1099)");
        Keep(text, cell => cell.Row != index);
        Keep(cellFormatting, cell => cell.Row != index);
        rowHeights.Remove(index);
        rowData.Remove(index);
        mergedRows.Remove(index);
        MoveRows(r => r > index ? r - 1 : r);
        Rows--;
    }

    public async Task SortAsync(int setting, Func<int, int, Task<int>>? compare = null)
    {
        if (setting is < 0 or > 9) throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        if (setting == 0) return;
        if (rows == 0 || cols == 0)
            throw new NotImplementedException("MSFlexGrid.Sort with empty dimensions is not implemented (#1099)");
        // With one row selected it's the whole grid, wherever that row is, and the fixed rows stay (measured, #9001).
        var (first, last) = row == rowSel ? (fixedRows, rows - 1) : (Math.Max(fixedRows, Math.Min(row, rowSel)), Math.Max(row, rowSel));
        var firstCol = Math.Min(col, colSel);
        var lastCol = Math.Max(col, colSel);
        var ended = false;

        // After the first pass, a Cmp above 1 ends the sort and leaves the rows as they are then. So does running off the top of the grid, which a handler
        // that answers 1 for equal rows leads to; it's asked about the rows above the range on the way, the fixed one too (measured, #9001).
        async Task<int> Ask(int a, int b)
        {
            if (ended) return 0;
            if (a >= 0 && await Compare(a, b) is var result and <= 1) return result;
            ended = true;
            return 0;
        }

        async Task<int> Compare(int a, int b)
        {
            if (a == b) return 0;
            if (setting == 9) return compare is null
                ? throw new NotImplementedException("MSFlexGrid.Sort without a Compare handler is not implemented (#1099)")
                : await compare(a, b);
            for (var c = firstCol; c <= lastCol; c++)
            {
                var left = GetText(a, c);
                var right = GetText(b, c);
                var leftNumber = double.TryParse(left, out var x);
                var rightNumber = double.TryParse(right, out var y);
                var result = setting switch
                {
                    1 or 2 when leftNumber && rightNumber => x.CompareTo(y),
                    1 or 2 when leftNumber != rightNumber => leftNumber ? -1 : 1,
                    3 or 4 => (leftNumber ? x : 0).CompareTo(rightNumber ? y : 0),
                    7 or 8 => string.Compare(left, right, StringComparison.CurrentCulture),
                    _ => string.Compare(left, right, StringComparison.CurrentCultureIgnoreCase),
                };
                if (result != 0) return setting % 2 == 0 ? -Math.Sign(result) : Math.Sign(result);
            }
            return 0;
        }

        // Whatever belongs to a row moves with it (measured, #9001).
        void Swap(int a, int b)
        {
            if (a == b) return;
            for (var c = 0; c < cols; c++)
            {
                var saved = GetText(a, c);
                SetText(a, c, GetText(b, c));
                SetText(b, c, saved);
                if (cellFormatting.Count != 0)
                    foreach (var member in CellFormats) SwapEntries(cellFormatting, (a, c, member), (b, c, member));
            }
            SwapEntries(rowHeights, a, b);
            SwapEntries(rowData, a, b);
            SwapEntries(mergedRows, a, b);
        }

        // The smaller part is a call and the larger one goes on here, so equal rows by the thousand don't go deep.
        async Task QuickSort(int lo, int hi)
        {
            while (!ended && hi > lo)
            {
                var mid = (lo + hi) / 2;
                if (await Ask(lo, mid) > 0) Swap(lo, mid);
                if (await Ask(lo, hi) > 0) Swap(lo, hi);
                if (await Ask(mid, hi) > 0) Swap(mid, hi);
                if (ended || hi - lo < 2) return;
                Swap(mid, hi - 1);
                var pivot = hi - 1;
                var i = lo;
                var j = pivot;
                while (true)
                {
                    do { i++; } while (await Ask(i, pivot) < 0);
                    do { j--; } while (await Ask(j, pivot) > 0);
                    if (ended) return;
                    if (i >= j) break;
                    Swap(i, j);
                }
                Swap(i, pivot);
                if (i - lo <= hi - i)
                {
                    await QuickSort(lo, i - 1);
                    lo = i + 1;
                }
                else
                {
                    await QuickSort(i + 1, hi);
                    hi = i - 1;
                }
            }
        }

        // Measured MSFlexGrid algorithm, including tie order and stateful Compare calls (#1099).
        for (var k = first; k < last; k++)
            if (await Compare(k, k + 1) > 0)
            {
                await QuickSort(first, last);
                return;
            }
    }

    private static void SwapEntries<TKey, TValue>(Dictionary<TKey, TValue> entries, TKey a, TKey b) where TKey : notnull
    {
        var hadA = entries.Remove(a, out var ofA);
        if (entries.Remove(b, out var ofB)) entries[a] = ofB;
        if (hadA) entries[b] = ofA!;
    }

    public int GetRowData(int index)
    {
        CheckRow(index);
        return rowData.GetValueOrDefault(index);
    }

    public void SetRowData(int index, int value)
    {
        CheckRow(index);
        rowData[index] = value;
    }

    public int GetColData(int index)
    {
        CheckColumn(index);
        return columnData.GetValueOrDefault(index);
    }

    public void SetColData(int index, int value)
    {
        CheckColumn(index);
        columnData[index] = value;
    }

    /// <summary>RowPosition: puts a row at another place, and the ones between move up or down (measured, #9041).</summary>
    public void PutRow(int from, int to)
    {
        CheckPlaces(from, to, rows);
        MoveRows(r => Moved(r, from, to));
    }

    /// <summary>ColPosition, the same for a column.</summary>
    public void PutColumn(int from, int to)
    {
        CheckPlaces(from, to, cols);
        Move(text, cell => (cell.Row, Moved(cell.Col, from, to)));
        Move(cellFormatting, cell => (cell.Row, Moved(cell.Col, from, to), cell.Member));
        foreach (var entries in new[] { columnWidths, columnAlignments, fixedAlignments, columnData, mergedColumns }) Move(entries, c => Moved(c, from, to));
    }

    private static void CheckPlaces(int from, int to, int count)
    {
        if (from < 0 || from >= count || to < 0 || to >= count) throw Error(381, "Subscript out of range");
    }

    private static int Moved(int index, int from, int to) =>
        index == from ? to : index > from && index <= to ? index - 1 : index < from && index >= to ? index + 1 : index;

    // A row's looks, its height and its RowData move with it (measured, #9041).
    private void MoveRows(Func<int, int> to)
    {
        Move(text, cell => (to(cell.Row), cell.Col));
        Move(cellFormatting, cell => (to(cell.Row), cell.Col, cell.Member));
        Move(rowHeights, to);
        Move(rowData, to);
        Move(mergedRows, to);
    }

    private static void Move<TKey, TValue>(Dictionary<TKey, TValue> entries, Func<TKey, TKey> to) where TKey : notnull
    {
        if (entries.Count == 0) return;
        var moved = new List<KeyValuePair<TKey, TValue>>(entries);
        entries.Clear();
        foreach (var (key, value) in moved) entries[to(key)] = value;
    }

    private static void Keep<TKey, TValue>(Dictionary<TKey, TValue> entries, Func<TKey, bool> stays) where TKey : notnull
    {
        foreach (var key in entries.Keys)
            if (!stays(key)) entries.Remove(key);   // Which doesn't end the loop, as adding one would.
    }

    private string formatString = "";
    /// <summary>
    /// The headings: texts for the fixed row, and after a semicolon those for the fixed column. It reads back as it was set, whatever came of it.
    /// </summary>
    public string FormatString
    {
        get => formatString;
        set
        {
            formatString = value;
            WriteHeadings();
        }
    }

    /// <summary>
    /// Puts the headings in, when FormatString is set and again with every change of the font, so what a program put there in the meantime is gone (measured with 20
    /// texts beside every number of fixed rows and columns, #9046). A tab parts them as well as a bar, and a new line as well as the semicolon.
    /// </summary>
    private void WriteHeadings()
    {
        // Without a fixed row nothing comes of it, and with texts for the fixed column that isn't there, nothing but more columns.
        if (formatString.Length == 0 || fixedRows == 0) return;
        var end = formatString.AsSpan().IndexOfAny(";\r\n");
        var across = (end < 0 ? formatString : formatString[..end]).Split('|', '\t');
        var down = end < 0 ? null : formatString[(end + (formatString.AsSpan(end).StartsWith("\r\n") ? 2 : 1))..].Split('|', '\t');
        if (across.Length > cols) Cols = across.Length;
        if (down is not null)
        {
            if (fixedCols == 0) return;
            if (down.Length > rows) Rows = down.Length;
        }
        InFont(metrics =>
        {
            // The spaces count for the width, and aren't in the text. A width that's there already, a program's or that of longer headings, isn't made smaller.
            void Widen(int c, string heading) => columnWidths[c] = Math.Max(columnWidths.GetValueOrDefault(c), (metrics.Measure(heading) + 6) * 15);
            for (var c = 0; c < across.Length; c++)
            {
                var heading = across[c];
                var mark = heading.AsSpan().IndexOfAny("<^>");
                columnAlignments[c] = mark < 0 ? 9 : heading[mark] switch { '<' => 1, '^' => 4, _ => 7 };
                // Wherever the sign is, it's the first letter that goes.
                if (mark >= 0) heading = heading[1..];
                SetText(0, c, heading.Trim(' '));
                Widen(c, heading);
            }
            for (var r = 0; r < down?.Length; r++)
            {
                SetText(r, 0, down[r].Trim(' '));
                Widen(0, down[r]);
            }
            return true;
        });
    }

    private IEnumerable<(int Row, int Col)> Selection()
    {
        for (var r = Math.Min(row, rowSel); r <= Math.Max(row, rowSel); r++)
            for (var c = Math.Min(col, colSel); c <= Math.Max(col, colSel); c++)
                yield return (r, c);
    }

    private async ValueTask EnterCell()
    {
        await Raise("EnterCell");
        await Raise("RowColChange");
    }

    private void CheckFormattingCell()
    {
        if (row < 0 || col < 0)
            throw new NotImplementedException("MSFlexGrid formatting without a current cell is not implemented (#1099)");
    }

    // What went with a row or a column doesn't come back with it: its cells' texts and looks, a row's height, a column's width and alignment (measured, #9041).
    private void DiscardRemoved()
    {
        Keep(text, cell => cell.Row < rows && cell.Col < cols);
        Keep(cellFormatting, cell => cell.Row < rows && cell.Col < cols);
        Keep(rowHeights, r => r < rows);
        Keep(columnWidths, c => c < cols);
        Keep(columnAlignments, c => c < cols);
        Keep(fixedAlignments, c => c < cols);
        Keep(rowData, r => r < rows);
        Keep(columnData, c => c < cols);
        Keep(mergedRows, r => r < rows);
        Keep(mergedColumns, c => c < cols);
    }

    private void CheckRow(int value) { if (value < 0 || value >= rows) throw InvalidRow(); }
    private void CheckColumn(int value) { if (value < 0 || value >= cols) throw InvalidColumn(); }
    private void CheckCell(int r, int c)
    {
        if (r < 0 || r >= rows || c < 0 || c >= cols) throw Error(381, "Subscript out of range");
    }
    private void CheckIndex(int index)
    {
        if (index < 0 || index >= (long)rows * cols) throw Error(381, "Subscript out of range");
    }
    // Every setting out of range is 380, however it's written (measured, 13 properties, #8913).
    internal static int Choice(int value, int maximum) => value >= 0 && value <= maximum ? value : throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);

    // 350,000 cells are taken and one row or column more isn't, whatever the shape (measured, #8913).
    private static void CheckCells(int newRows, int newCols)
    {
        if ((long)newRows * newCols > 350_000) throw Error(30006, "Unable to Allocate Memory For FlexGrid");
    }

    private static VBRunTimeException InvalidRow() => Error(30009, "Invalid Row Value");
    private static VBRunTimeException InvalidColumn() => Error(30010, "Invalid Column Value");
    private static VBRunTimeException Error(int number, string description) => new(new VBStandardError(number, description));
}
