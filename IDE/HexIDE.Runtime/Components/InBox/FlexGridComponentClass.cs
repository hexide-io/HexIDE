using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Components.InBox;

public sealed class FlexGridComponentClass : InBoxComponentClass
{
    private FlexGridComponentClass() : base([VBProperties.TabIndexProperty], [], []) { }
    public static FlexGridComponentClass Instance { get; } = new();
    public override string Name => "MSFlexGrid";
    public override string ControlClassName => "MSFlexGrid";
    public override RuntimeLibrary Library => ControlLibraries.MSFlexGridLib;
    public override (int X, int Y) DefaultExtent => (2646, 1323);
    public override (int Width, int Height) AddedSize => (1500, 750);
    public override IReadOnlyList<string> CarriedPropertyOrder { get; } =
    [
        "Rows", "Cols", "FixedRows", "FixedCols", "RowHeightMin", "BackColor", "ForeColor",
        "BackColorFixed", "ForeColorFixed", "BackColorSel", "ForeColorSel", "BackColorBkg",
        "GridColor", "GridColorFixed", "WordWrap", "Redraw", "AllowBigSelection", "ScrollTrack",
        "RightToLeft", "TextStyle", "TextStyleFixed", "FocusRect", "HighLight", "FillStyle",
        "GridLines", "GridLinesFixed", "ScrollBars", "SelectionMode", "MergeCells", "AllowUserResizing",
        "PictureType", "BorderStyle", "Appearance", "MousePointer", "GridLineWidth", "FormatString",
        "Font", "OLEDropMode"
    ];
    public override IReadOnlyList<InBoxMember> Members { get; } =
    [
        new("Rows", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("Cols", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("Row", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("Col", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("Text", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("TextMatrix", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("FixedRows", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("FixedCols", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("FormatString", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("RowSel", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("ColSel", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("TopRow", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("LeftCol", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("TextArray", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("Clip", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("ColWidth", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("RowHeight", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("ColAlignment", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("FixedAlignment", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("MergeRow", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("MergeCol", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("RowData", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("ColData", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("RowIsVisible", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("ColIsVisible", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("RowPos", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("ColPos", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("RowPosition", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("ColPosition", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellBackColor", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellForeColor", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellAlignment", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellTextStyle", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellPicture", MemberKind.Property, MemberOrigin.Version6, false, false),
        new("CellPictureAlignment", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellFontName", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellFontSize", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellFontBold", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellFontItalic", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellFontUnderline", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellFontStrikeThrough", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellFontWidth", MemberKind.Property, MemberOrigin.Version6, false, false),
        new("CellLeft", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellTop", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellWidth", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("CellHeight", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("BackColor", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("ForeColor", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("BackColorFixed", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("ForeColorFixed", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("BackColorSel", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("ForeColorSel", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("BackColorBkg", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("GridColor", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("GridColorFixed", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("GridLines", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("GridLinesFixed", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("GridLineWidth", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("TextStyle", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("TextStyleFixed", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("FocusRect", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("HighLight", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("FillStyle", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("SelectionMode", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("MergeCells", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("AllowBigSelection", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("AllowUserResizing", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("ScrollBars", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("ScrollTrack", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("WordWrap", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("RowHeightMin", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("Redraw", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("BorderStyle", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("Appearance", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("Font", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("FontWidth", MemberKind.Property, MemberOrigin.Version6, false, false),
        new("Picture", MemberKind.Property, MemberOrigin.Version6, false, false),
        new("PictureType", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("RightToLeft", MemberKind.Property, MemberOrigin.Version6, true, false),
        new("MousePointer", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("MouseIcon", MemberKind.Property, MemberOrigin.Version6, false, false),
        new("MouseRow", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("MouseCol", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("OLEDropMode", MemberKind.Property, MemberOrigin.Version6, true, true),
        new("Sort", MemberKind.Property, MemberOrigin.Version6, false, true),
        new("hWnd", MemberKind.Property, MemberOrigin.Version6, false, false),
        new("AddItem", MemberKind.Method, MemberOrigin.Version6, false, true),
        new("RemoveItem", MemberKind.Method, MemberOrigin.Version6, false, true),
        new("Clear", MemberKind.Method, MemberOrigin.Version6, false, true),
        new("Refresh", MemberKind.Method, MemberOrigin.Version6, false, true),
        new("OLEDrag", MemberKind.Method, MemberOrigin.Version6, false, false),
        new("Click", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("DblClick", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("KeyDown", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("KeyPress", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("KeyUp", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("MouseDown", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("MouseMove", MemberKind.Event, MemberOrigin.Version6, false, false),
        new("MouseUp", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("SelChange", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("RowColChange", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("EnterCell", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("LeaveCell", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("Scroll", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("Compare", MemberKind.Event, MemberOrigin.Version6, false, true),
        new("OLEStartDrag", MemberKind.Event, MemberOrigin.Version6, false, false),
        new("OLEGiveFeedback", MemberKind.Event, MemberOrigin.Version6, false, false),
        new("OLESetData", MemberKind.Event, MemberOrigin.Version6, false, false),
        new("OLECompleteDrag", MemberKind.Event, MemberOrigin.Version6, false, false),
        new("OLEDragOver", MemberKind.Event, MemberOrigin.Version6, false, false),
        new("OLEDragDrop", MemberKind.Event, MemberOrigin.Version6, false, false),
    ];
    public override Control InstantiateForDesigner(ComponentInstance instance) => new VBMSFlexGrid();

    protected override Control InstantiateInternal(ComponentInstance instance)
    {
        var grid = new VBMSFlexGrid();
        // Keep the file's lines untouched. Loading is separate from writing and from what a program sets.
        var saved = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        string? headings = null;
        foreach (var property in instance.UnknownRawProperties)
        {
            var name = property.Name;
            if (name.Equals("_ExtentX", StringComparison.OrdinalIgnoreCase)
                || name.Equals("_ExtentY", StringComparison.OrdinalIgnoreCase)
                || name.Equals("_Version", StringComparison.OrdinalIgnoreCase)
                || ExtenderMembers.IsSaved(grid, name)) continue;
            // The form loader supplies the saved control-array index to event handlers (#7866).
            if (name.Equals("Index", StringComparison.OrdinalIgnoreCase)
                && VBLoader.TryParseControlArrayIndex(instance, out var index) && index is >= 0 and <= short.MaxValue) continue;
            if (!grid.Model.Appearance.ContainsKey(name.ToLowerInvariant())
                && name.ToLowerInvariant() is not ("rows" or "cols" or "fixedrows" or "fixedcols"
                    or "rowheightmin" or "allowbigselection" or "fillstyle" or "selectionmode" or "enabled" or "mousepointer" or "font" or "formatstring" or "righttoleft"))
                throw FlexGridMembers.Refused(name);
            if (name.Equals("Font", StringComparison.OrdinalIgnoreCase))
            {
                AttachedProperties.SetFont(grid, FontMembers.Snapped(SavedFont(property.Lines)));
                continue;
            }
            if (property.Lines is not [var line])
                throw FlexGridMembers.Refused(name);
            var equals = line.IndexOf('=');
            if (equals < 0) throw FlexGridMembers.Refused(name);
            var text = line[(equals + 1)..].Split('\'')[0].Trim();
            if (name.Equals("FormatString", StringComparison.OrdinalIgnoreCase))
            {
                text = line[(equals + 1)..].Trim();
                headings = text is ['"', .., '"'] ? text[1..^1].Replace("\"\"", "\"") : throw FlexGridMembers.Refused(name);
                continue;
            }
            var hex = text.StartsWith("&H", StringComparison.OrdinalIgnoreCase);
            if (!long.TryParse(hex ? text[2..].TrimEnd('&') : text,
                    hex ? NumberStyles.HexNumber : NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
                throw FlexGridMembers.Refused(name);
            saved[name] = value;
        }
        int Dimension(string name, int fallback)
        {
            if (!saved.TryGetValue(name, out var value)) return fallback;
            return value >= 0 && value <= int.MaxValue ? (int)value : throw FlexGridMembers.Refused(name);
        }
        // The smaller one first: 200000 rows are too many beside the two columns a new grid has, and not beside the one the form asks for.
        var savedCols = Dimension("Cols", 2);
        if (savedCols < 2) grid.Model.Cols = savedCols;
        grid.Model.Rows = Dimension("Rows", 2);
        grid.Model.Cols = savedCols;
        grid.Model.LoadFixedCells(Dimension("FixedRows", grid.Model.FixedRows),
            Dimension("FixedCols", grid.Model.FixedCols));
        foreach (var (name, value) in saved)
        {
            if (name.ToLowerInvariant() is "rows" or "cols" or "fixedrows" or "fixedcols") continue;
            if (name.Equals("Enabled", StringComparison.OrdinalIgnoreCase))
            {
                grid.IsEnabled = value != 0;
                continue;
            }
            // Written, and it reads False again at run time (measured, #1099).
            if (name.Equals("RightToLeft", StringComparison.OrdinalIgnoreCase)) continue;
            // Not looked at when it's loaded: a 7 reads 7 (measured, #9046).
            if (name.ToLowerInvariant() is "allowuserresizing" or "mergecells" or "borderstyle" or "appearance" or "textstyle" or "textstylefixed" or "picturetype" or "oledropmode")
            {
                grid.Model.Appearance[name.ToLowerInvariant()] = value;
                continue;
            }
            var boolean = name.ToLowerInvariant() is "allowbigselection" or "wordwrap" or "redraw" or "scrolltrack";
            try
            {
                FlexGridMembers.Write(grid, name, [], boolean ? new Vb6Value(value != 0) : new Vb6Value(value));
            }
            // A setting that VB6 doesn't write. The grid keeps its own, and the form loads.
            catch (VBRunTimeException error) when (error.Error.ErrNo == VBStandardError.InvalidPropertyValue.ErrNo
                && name.ToLowerInvariant() is "fillstyle" or "selectionmode" or "highlight" or "focusrect" or "gridlines" or "gridlinesfixed" or "scrollbars")
            {
            }
        }
        // In the grid's own font and over the columns it has by then (measured, #1099).
        if (headings is not null) grid.Model.FormatString = headings;
        return grid;
    }

    private static VBFont SavedFont(IReadOnlyList<string> lines)
    {
        string Field(string name) => lines.Select(line => line.Split('=', 2))
            .FirstOrDefault(part => part.Length == 2 && part[0].Trim().Equals(name, StringComparison.OrdinalIgnoreCase))?[1].Trim() ?? "";
        double Metric(string name, double fallback) =>
            double.TryParse(Field(name).Split('\'')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : fallback;
        var size = Metric("Size", 0);
        if (Field("Name") is not ['"', .. var family, '"'] || size is not (> 0 and < 1639)) throw FlexGridMembers.Refused("Font");
        return new VBFont(family, size, italic: Metric("Italic", 0) != 0, charset: (int)Metric("Charset", 0),
            underline: Metric("Underline", 0) != 0, strikethrough: Metric("Strikethrough", 0) != 0, weight: (int)Metric("Weight", VBFont.NormalWeight));
    }
}
