using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Utils;

namespace HexIDE.Runtime.BuiltinControls;

public sealed partial class VBMSFlexGrid
{
    private readonly ScrollBar vertical = new() { Orientation = Orientation.Vertical, SmallChange = 1, AllowAutoHide = false };
    private readonly ScrollBar horizontal = new() { Orientation = Orientation.Horizontal, SmallChange = 1, AllowAutoHide = false };
    private bool updating;
    private Size viewport, arranged;
    private const double BarSize = 17;

    private void InitializeDrawing()
    {
        ClipToBounds = true;
        VisualChildren.Add(vertical);
        LogicalChildren.Add(vertical);
        VisualChildren.Add(horizontal);
        LogicalChildren.Add(horizontal);
        // At once, also while a handler runs: the thumb is where the user has pulled it, and Scroll tells of it when its turn comes.
        vertical.ValueChanged += (_, _) => { if (!updating) SetTopRow((int)vertical.Value).AsTask().ListenErrors(); };
        horizontal.ValueChanged += (_, _) => { if (!updating) SetLeftCol((int)horizontal.Value).AsTask().ListenErrors(); };
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        Repaint();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        Repaint();
    }

    /// <summary>The border, in pixels on each side. It's part of the control's size, and of CellLeft and CellTop (measured, #9046).</summary>
    private double Edge => Model.Border;

    private void Repaint()
    {
        if (Model.Redraw) InvalidateVisual();
    }

    private double RowSize(int row) => Model.GetRowHeight(row) / 15.0;
    private double ColSize(int col) => Model.GetColWidth(col) / 15.0;
    private double FixedHeight => Enumerable.Range(0, Model.FixedRows).Sum(RowSize);
    private double FixedWidth => Enumerable.Range(0, Model.FixedCols).Sum(ColSize);

    /// <summary>
    /// Whether this many rows or columns take more than the room there is. It adds no more of them than that takes, since a form file can
    /// ask for any number.
    /// </summary>
    internal static bool Overflow(int count, Func<int, double> size, double room)
    {
        var used = 0.0;
        for (var i = 0; i < count && used <= room; i++) used += size(i);
        return used > room;
    }

    private static int LastPage(int count, int fixedCount, double room, Func<int, double> size)
    {
        var first = count - 1;
        var used = first >= fixedCount ? size(first) : 0;
        // One that just reaches the edge isn't whole (measured with rows, #9041).
        while (first > fixedCount && used + size(first - 1) < room) used += size(--first);
        return Math.Max(fixedCount, first);
    }

    internal async ValueTask SetTopRow(int row)
    {
        // Also where every row is fixed and TopRow names none (measured, #9023, #9041).
        if (row < Model.FixedRows || row >= Model.Rows)
            throw new VBRunTimeException(new VBStandardError(30009, "Invalid Row Value"));
        // Where all rows fit the first one stays, as for columns. Where the list was once too long for the grid VB6 still scrolls there, by a range left over inside
        // the control, and hides rows that no bar brings back: not here, on purpose (measured, #9041).
        if (Overflow(Model.Rows, RowSize, viewport.Height)) await SetFirstCell(row, Model.LeftCol);
    }

    internal async ValueTask SetLeftCol(int col)
    {
        if (col < Model.FixedCols || col >= Model.Cols)
            throw new VBRunTimeException(new VBStandardError(30010, "Invalid Column Value"));
        await SetFirstCell(Model.TopRow, col);
    }

    /// <summary>CellLeft, CellTop, CellWidth and CellHeight: the current cell's place in the control, scrolled to if it's out of sight, and its size without the
    /// line beside it. Without a cell they're those of one at the grid's start (measured, #9046).</summary>
    internal async ValueTask<int> CellPlace(string member)
    {
        var there = Model.Row >= 0 && Model.Row < Model.Rows && Model.Col >= 0 && Model.Col < Model.Cols;
        // VB6 gives the whole of a merged one, which isn't drawn as one here.
        if (there && Model.IsMerged(Model.Row, Model.Col))
            throw new NotImplementedException("MSFlexGrid.CellLeft, CellTop, CellWidth and CellHeight of a merged cell are not implemented (#1099)");
        if (there)
        {
            UpdateViewport();
            await BringIntoView(Model.Row, Model.Col);
            RefreshView();
        }
        return member switch
        {
            "cellleft" => Model.CellInset + (there ? ColPlace(Model.Col) : 0),
            "celltop" => Model.CellInset + (there ? RowPlace(Model.Row) : 0),
            "cellwidth" => (there ? Model.GetColWidth(Model.Col) : 960) - 15,
            _ => (there ? Model.GetRowHeight(Model.Row) : 240) - 15,
        };
    }

    /// <summary>RowPos and ColPos: from the first cell of all, less than 0 for one scrolled away at the top or left (measured, #9046).</summary>
    internal int RowPlace(int row)
    {
        UpdateViewport();
        return Model.RowPlace(row);
    }

    internal int ColPlace(int col)
    {
        UpdateViewport();
        return Model.ColPlace(col);
    }

    /// <summary>RowIsVisible and ColIsVisible: also for one that's cut off, and for one that starts right at the edge (measured, #9046).</summary>
    internal bool ShowsRow(int row) => Shows(RowPlace(row), row, Model.FixedRows, Model.TopRow, viewport.Height);
    internal bool ShowsCol(int col) => Shows(ColPlace(col), col, Model.FixedCols, Model.LeftCol, viewport.Width);

    private static bool Shows(int place, int index, int fixedCount, int first, double room) =>
        (index < fixedCount || index >= first) && place / 15.0 <= room;

    private async ValueTask SetFirstCell(int row, int col)
    {
        await Model.ScrollTo(Math.Min(row, LastPage(Model.Rows, Model.FixedRows, viewport.Height - FixedHeight, RowSize)),
            Math.Min(col, LastPage(Model.Cols, Model.FixedCols, viewport.Width - FixedWidth, ColSize)));
        UpdateBars();
        Repaint();
    }

    private static int KeepVisible(int current, int first, int fixedCount, double room, Func<int, double> size)
    {
        if (current < fixedCount) return first;
        first = Math.Min(first, current);
        var used = 0.0;
        for (var i = first; i <= current; i++) used += size(i);
        while (first < current && used >= room) used -= size(first++);
        return first;
    }

    private ValueTask BringIntoView(int? row, int? col) => Model.ScrollTo(
        row is { } r ? KeepVisible(r, Model.TopRow, Model.FixedRows, viewport.Height - FixedHeight, RowSize) : Model.TopRow,
        col is { } c ? KeepVisible(c, Model.LeftCol, Model.FixedCols, viewport.Width - FixedWidth, ColSize) : Model.LeftCol);

    // The grid stays where it is, also when code puts Row out of sight: only a key goes to the current cell (measured, #9035).
    internal void RefreshView()
    {
        UpdateViewport();
        if (!Model.Redraw) return;
        InvalidateArrange();
        InvalidateVisual();
    }

    private int rowsBefore;

    private void UpdateViewport()
    {
        // A program goes on before the next layout, also after it has set Height, and TopRow and RowIsVisible ask for the room there is now.
        FitViewport(new Size(double.IsNaN(Width) ? arranged.Width : Width, double.IsNaN(Height) ? arranged.Height : Height));
        var top = Math.Max(Model.FixedRows, Model.TopRow);
        var last = LastPage(Model.Rows, Model.FixedRows, viewport.Height - FixedHeight, RowSize);
        // Where the rows under the last page's first one have gone, VB6 looks for it without counting the bar at the bottom, so it can be a row before the one TopRow scrolls to
        // (measured, #9046).
        if (top > last && Model.Rows < rowsBefore && horizontal.IsVisible) last = LastPage(Model.Rows, Model.FixedRows, viewport.Height - FixedHeight + BarSize, RowSize);
        rowsBefore = Model.Rows;
        if (viewport.Width > 0 && viewport.Height > 0 && Model.Rows > 0 && Model.Cols > 0)
            Model.StartAt(Math.Min(top, last), Math.Min(Math.Max(Model.FixedCols, Model.LeftCol), LastPage(Model.Cols, Model.FixedCols, viewport.Width - FixedWidth, ColSize)));
        UpdateBars();
    }

    private void UpdateBars()
    {
        updating = true;
        try
        {
            vertical.Minimum = Model.FixedRows;
            vertical.Maximum = Math.Max(Model.FixedRows, LastPage(Model.Rows, Model.FixedRows, viewport.Height - FixedHeight, RowSize));
            vertical.ViewportSize = Math.Max(1, Model.Rows - vertical.Maximum);
            vertical.Value = Model.TopRow;
            horizontal.Minimum = Model.FixedCols;
            horizontal.Maximum = Math.Max(Model.FixedCols, LastPage(Model.Cols, Model.FixedCols, viewport.Width - FixedWidth, ColSize));
            horizontal.ViewportSize = Math.Max(1, Model.Cols - horizontal.Maximum);
            horizontal.Value = Model.LeftCol;
        }
        finally { updating = false; }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        vertical.Measure(availableSize);
        horizontal.Measure(availableSize);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        arranged = finalSize;
        var (v, h) = FitViewport(finalSize);
        vertical.Visibility = v ? ScrollBarVisibility.Visible : ScrollBarVisibility.Hidden;
        horizontal.Visibility = h ? ScrollBarVisibility.Visible : ScrollBarVisibility.Hidden;
        vertical.Arrange(new Rect(Edge + viewport.Width, Edge, v ? BarSize : 0, viewport.Height));
        horizontal.Arrange(new Rect(Edge, Edge + viewport.Height, viewport.Width, h ? BarSize : 0));
        UpdateViewport();
        return finalSize;
    }

    /// <summary>The room for cells beside the bars that this many rows and columns need, and which bars those are.</summary>
    private (bool Vertical, bool Horizontal) FitViewport(Size size)
    {
        var bars = Model.Appearance["scrollbars"];
        size = new Size(Math.Max(0, size.Width - 2 * Edge), Math.Max(0, size.Height - 2 * Edge));
        var (v, h) = (false, false);
        for (var i = 0; i < 3; i++)
        {
            v = (bars & 2) != 0 && Overflow(Model.Rows, RowSize, size.Height - (h ? BarSize : 0));
            h = (bars & 1) != 0 && Overflow(Model.Cols, ColSize, size.Width - (v ? BarSize : 0));
        }
        viewport = new Size(Math.Max(0, size.Width - (v ? BarSize : 0)), Math.Max(0, size.Height - (h ? BarSize : 0)));
        return (v, h);
    }

    private static IEnumerable<(int Index, double Position, double Size)> Axis(int count, int fixedCount, int first,
        double limit, Func<int, double> size)
    {
        var position = 0.0;
        for (var i = 0; i < count && position < limit; i++)
        {
            if (i >= fixedCount && i < first) continue;
            var extent = size(i);
            if (extent > 0) yield return (i, position, extent);
            position += extent;
        }
    }

    private IEnumerable<(int Row, int Col, Rect Bounds)> VisibleCells()
    {
        foreach (var r in Axis(Model.Rows, Model.FixedRows, Model.TopRow, viewport.Height, RowSize))
            foreach (var c in Axis(Model.Cols, Model.FixedCols, Model.LeftCol, viewport.Width, ColSize))
                yield return (r.Index, c.Index, new Rect(Edge + c.Position, Edge + r.Position, c.Size, r.Size));
    }

    private IBrush Brush(string name) => VBColor.FromOle(Model.Appearance[name]).ToBrush();

    // A size below zero can be set, too, and is drawn as large.
    private double CellFontPixels(int row, int col) =>
        Math.Clamp(Math.Abs(Model.CellFormat(row, col, "cellfontsize") as double? ?? Model.Font.Size), 0.75, 1638) * 96 / 72;

    private IBrush CellBrush(int row, int col, string name, string fallback) =>
        Model.CellFormat(row, col, name) is long colour ? VBColor.FromOle(colour).ToBrush() : Brush(fallback);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(Brush("backcolorbkg"), new Rect(Bounds.Size));
        VBClientEdge.Draw(context, Bounds.Size, sunken: Edge == 2, singleBorder: Edge == 1);
        // Shown again while Redraw is off it has nothing in it (measured, #9046).
        if (!Model.Redraw) return;
        using var clip = context.PushClip(new Rect(new Point(Edge, Edge), viewport));
        foreach (var cell in VisibleCells()) DrawCell(context, cell.Row, cell.Col, cell.Bounds);
        DrawEdge(context);
    }

    // TextStyle's copies of the text under the text itself, each a pixel off: 1 and 2 raised and inset, 3 and 4 the same without the grey one (measured, #9046).
    private static (IBrush Brush, int Offset)[] Relief(long style) => style switch
    {
        1 => [(Brushes.White, -1), (Brushes.Gray, 1)],
        2 => [(Brushes.Gray, -1), (Brushes.White, 1)],
        3 => [(Brushes.White, -1)],
        4 => [(Brushes.White, 1)],
        _ => [],
    };

    private void DrawCell(DrawingContext context, int row, int col, Rect bounds)
    {
        var fixedCell = row < Model.FixedRows || col < Model.FixedCols;
        var current = row == Model.Row && col == Model.Col;
        var active = Model.Appearance["highlight"] != 2 || IsKeyboardFocusWithin;
        var selected = !current && active && Model.Appearance["highlight"] != 0
            && row >= Math.Min(Model.Row, Model.RowSel) && row <= Math.Max(Model.Row, Model.RowSel)
            && col >= Math.Min(Model.Col, Model.ColSel) && col <= Math.Max(Model.Col, Model.ColSel);
        var background = selected ? Brush("backcolorsel") : CellBrush(row, col, "cellbackcolor", fixedCell ? "backcolorfixed" : "backcolor");
        var foreground = selected ? Brush("forecolorsel") : CellBrush(row, col, "cellforecolor", fixedCell ? "forecolorfixed" : "forecolor");
        context.FillRectangle(background, bounds);
        var lines = Model.Appearance[fixedCell ? "gridlinesfixed" : "gridlines"];
        if (lines != 0)
        {
            var pen = new Pen(Brush(fixedCell ? "gridcolorfixed" : "gridcolor"), Model.Appearance["gridlinewidth"]);
            context.DrawRectangle(null, pen, bounds.Deflate(pen.Thickness / 2));
            if (lines is 2 or 3)
            {
                var light = VBColor.FromSystemColor(VbSystemColor.Btnhighlight).ToBrush();
                var dark = VBColor.FromSystemColor(VbSystemColor.Btnshadow).ToBrush();
                context.DrawLine(new Pen(lines == 2 ? dark : light), bounds.TopLeft, bounds.TopRight);
                context.DrawLine(new Pen(lines == 2 ? dark : light), bounds.TopLeft, bounds.BottomLeft);
                context.DrawLine(new Pen(lines == 2 ? light : dark), bounds.BottomLeft, bounds.BottomRight);
                context.DrawLine(new Pen(lines == 2 ? light : dark), bounds.TopRight, bounds.BottomRight);
            }
        }
        var text = Model.GetText(row, col);
        var alignment = Model.CellFormat(row, col, "cellalignment") as int? ?? Model.GetAlignment(col, fixedCell: row < Model.FixedRows);
        if (alignment == 9) alignment = text.Length > 0 && (text[0] is >= '0' and <= '9' or '-') ? 7 : 1;
        bool Look(string member, bool ofGrid) => Model.CellFormat(row, col, member) as bool? ?? ofGrid;
        var underlined = Look("cellfontunderline", Model.Font.Underline);
        var struck = Look("cellfontstrikethrough", Model.Font.Strikethrough);
        var typeface = new Typeface(Model.CellFormat(row, col, "cellfontname") is string name ? VBFontExtensions.Named(name) : Model.Font.ToFontFamily(),
            Look("cellfontitalic", Model.Font.Italic) ? FontStyle.Italic : FontStyle.Normal,
            Look("cellfontbold", Model.Font.Bold) ? FontWeight.Bold : FontWeight.Normal);
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface,
            CellFontPixels(row, col), foreground);
        var area = bounds.Deflate(2);
        if (area.Width > 0 && area.Height > 0)
        {
            if (Model.Appearance["wordwrap"] != 0) formatted.MaxTextWidth = area.Width;
            if (struck) formatted.SetTextDecorations(TextDecorations.Strikethrough);
            var x = (alignment / 3) switch { 1 => (area.Width - formatted.Width) / 2, 2 => area.Width - formatted.Width, _ => 0 };
            var y = (alignment % 3) switch { 1 => (area.Height - formatted.Height) / 2, 2 => area.Height - formatted.Height, _ => 0 };
            y = Math.Max(0, y);
            if (underlined && !struck)
            {
                var metrics = new TextMetrics(typeface.GlyphTypeface, CellFontPixels(row, col));
                // A font's underline can fall below the cell clip even when its glyphs fit.
                var bottom = y + formatted.Baseline + metrics.UnderlinePosition + metrics.UnderlineThickness / 2;
                formatted.SetTextDecorations(new TextDecorationCollection
                {
                    new TextDecoration { Location = TextDecorationLocation.Underline,
                        StrokeOffsetUnit = TextDecorationUnit.Pixel, StrokeOffset = Math.Min(0, area.Height - bottom) }
                });
            }
            var at = area.TopLeft + new Vector(Math.Max(0, x), y);
            var style = Model.CellFormat(row, col, "celltextstyle") as long? ?? Model.Appearance[fixedCell ? "textstylefixed" : "textstyle"];
            using var inCell = context.PushClip(area);
            foreach (var (brush, offset) in Relief(style))
            {
                formatted.SetForegroundBrush(brush);
                context.DrawText(formatted, at + new Vector(offset, offset));
            }
            formatted.SetForegroundBrush(foreground);
            context.DrawText(formatted, at);
        }
        if (current && active && Model.Appearance["focusrect"] != 0)
            context.DrawRectangle(null, new Pen(foreground, Model.Appearance["focusrect"] == 2 ? 2 : 1,
                Model.Appearance["focusrect"] == 1 ? DashStyle.Dot : null), bounds.Deflate(1));
    }
}
