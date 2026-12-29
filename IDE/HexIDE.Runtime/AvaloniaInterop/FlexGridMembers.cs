using System.Threading.Tasks;
using Avalonia.LogicalTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

internal static class FlexGridMembers
{
    internal static Vb6Value Read(VBMSFlexGrid grid, string name, IReadOnlyList<Vb6Value> args, bool throughObject = false)
    {
        if (args.Count != 0 && !IsIndexed(name)) throw Refused(name);
        var model = grid.Model;
        if (IsCellFormat(name))
        {
            var value = model.GetCellFormat(name.ToLowerInvariant());
            // The grid's own font answers for a cell without one, with the size it was given: 14.25 where Font.Size reads 13.5 (measured, #9046).
            if (value is double && ControlFont.AskedSize(grid) is { } asked && model.CellFormat(model.Row, model.Col, "cellfontsize") is null)
                value = Math.Round(asked / 0.75, MidpointRounding.ToEven) * 0.75;
            return value switch
            {
                int n => new Vb6Value(n),
                long n => new Vb6Value(n),
                double n => new Vb6Value((float)n),
                bool b => new Vb6Value(b),
                string text => new Vb6Value(text),
                _ => throw Refused(name),
            };
        }
        if (model.Appearance.TryGetValue(name.ToLowerInvariant(), out var appearance))
            return name.ToLowerInvariant() switch
            {
                "wordwrap" or "redraw" or "scrolltrack" => new Vb6Value(appearance != 0),
                "gridlinewidth" => new Vb6Value((int)appearance),
                // A system colour is a negative Long.
                var own when own.Contains("color") => new Vb6Value((long)unchecked((int)appearance)),
                _ => new Vb6Value(appearance),
            };
        return name.ToLowerInvariant() switch
        {
            "toprow" => new Vb6Value((long)model.TopRow),
            "leftcol" => new Vb6Value((long)model.LeftCol),
            "rows" => new Vb6Value((long)model.Rows),
            "cols" => new Vb6Value((long)model.Cols),
            "row" => new Vb6Value((long)model.Row),
            "col" => new Vb6Value((long)model.Col),
            "fixedrows" => new Vb6Value((long)model.FixedRows),
            "fixedcols" => new Vb6Value((long)model.FixedCols),
            "rowsel" => new Vb6Value((long)model.RowSel),
            "colsel" => new Vb6Value((long)model.ColSel),
            "selectionmode" => new Vb6Value((long)model.SelectionMode),
            "fillstyle" => new Vb6Value((long)model.FillStyle),
            "allowbigselection" => new Vb6Value(model.AllowBigSelection),
            "clip" => new Vb6Value(model.Clip),
            "textarray" when args.Count == 1 => new Vb6Value(model.GetTextArray(CellIndex(args[0], throughObject))),
            "colwidth" when args.Count == 1 => new Vb6Value((long)model.GetColWidth(Index(args[0]))),
            "rowheight" when args.Count == 1 => new Vb6Value((long)model.GetRowHeight(Index(args[0]))),
            "rowheightmin" => new Vb6Value((long)model.RowHeightMin),
            "colalignment" when args.Count == 1 => new Vb6Value(model.GetAlignment(Index(args[0]))),
            "rowdata" when args.Count == 1 => new Vb6Value((long)model.GetRowData(Index(args[0]))),
            "coldata" when args.Count == 1 => new Vb6Value((long)model.GetColData(Index(args[0]))),
            "fixedalignment" when args.Count == 1 => new Vb6Value(model.GetAlignment(Index(args[0]), true)),
            "text" => new Vb6Value(model.Text),
            "textmatrix" when args.Count == 2 => new Vb6Value(model.GetText(CellIndex(args[0], throughObject), CellIndex(args[1], throughObject))),
            "formatstring" => new Vb6Value(model.FormatString),
            "mouserow" => new Vb6Value((long)grid.MouseCell.Row),
            "mousecol" => new Vb6Value((long)grid.MouseCell.Col),
            "enabled" => new Vb6Value(VBEnabled.Get(grid)),
            "mousepointer" => new Vb6Value((long)AttachedProperties.GetMousePointer(grid)),
            "font" => new Vb6Value(ControlFont.Get(grid)),
            // Also where the form's file says True (measured, #1099).
            "righttoleft" => new Vb6Value(false),
            "mergerow" when args.Count == 1 => new Vb6Value(model.GetMergeRow(Index(args[0]))),
            "mergecol" when args.Count == 1 => new Vb6Value(model.GetMergeCol(Index(args[0]))),
            "rowpos" when args.Count == 1 => new Vb6Value((long)grid.RowPlace(Index(args[0]))),
            "colpos" when args.Count == 1 => new Vb6Value((long)grid.ColPlace(Index(args[0]))),
            "rowisvisible" when args.Count == 1 => new Vb6Value(grid.ShowsRow(Index(args[0]))),
            "colisvisible" when args.Count == 1 => new Vb6Value(grid.ShowsCol(Index(args[0]))),
            _ => throw Refused(name),
        };
    }

    /// <summary>A read by a program: CellLeft and its like scroll to the current cell, and the Scroll that this raises is through before they answer (#9106).</summary>
    internal static async ValueTask<Vb6Value> ReadAsync(VBMSFlexGrid grid, string name, IReadOnlyList<Vb6Value> args, bool throughObject = false) =>
        args.Count == 0 && name.ToLowerInvariant() is "cellleft" or "celltop" or "cellwidth" or "cellheight"
            ? new Vb6Value((long)await grid.CellPlace(name.ToLowerInvariant())) : Read(grid, name, args, throughObject);

    /// <summary>An assignment by a program. What raises LeaveCell or Scroll goes on only once their handlers are through (#9106).</summary>
    internal static async ValueTask WriteAsync(VBMSFlexGrid grid, string name, IReadOnlyList<Vb6Value> args, Vb6Value value, bool throughObject = false)
    {
        if (args.Count != 0 || !Moves(name))
        {
            Write(grid, name, args, value, throughObject);
            return;
        }
        try { await Move(grid, name, value, throughObject); }
        finally { grid.RefreshView(); }
    }

    private static bool Moves(string name) => name.ToLowerInvariant() is "row" or "col" or "toprow" or "leftcol";

    private static ValueTask Move(VBMSFlexGrid grid, string name, Vb6Value value, bool throughObject) => name.ToLowerInvariant() switch
    {
        "row" => grid.Model.SetRow(CellIndex(value, throughObject)),
        "col" => grid.Model.SetCol(Index(value)),
        "toprow" => grid.SetTopRow(Index(value)),
        _ => grid.SetLeftCol(Index(value)),
    };

    internal static void Write(VBMSFlexGrid grid, string name, IReadOnlyList<Vb6Value> args, Vb6Value value, bool throughObject = false)
    {
        if (args.Count != 0 && !IsIndexed(name)) throw Refused(name);
        var model = grid.Model;
        name = name.ToLowerInvariant();
        try
        {
            if (model.Appearance.ContainsKey(name))
            {
                if (name is "wordwrap" or "redraw" or "scrolltrack")
                    model.Appearance[name] = InBoxValues.Boolean(value) ? 1 : 0;
                else if (name.Contains("color")) model.Appearance[name] = Colour(value);
                else
                {
                    var n = name == "gridlinewidth" ? (int)InBoxValues.Integer(value) : Index(value);
                    if (name == "gridlinewidth")
                    {
                        if (n is 0 or -1) throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                        if (n < -1) throw Refused(name);
                        model.Appearance[name] = n;
                    }
                    else model.Appearance[name] = Components.InBox.FlexGridModel.Choice(n, name switch
                    {
                        "borderstyle" or "appearance" or "picturetype" or "oledropmode" => 1,
                        "highlight" or "focusrect" => 2,
                        "mergecells" or "textstyle" or "textstylefixed" => 4,
                        _ => 3,
                    });
                }
                return;
            }
            if (name == "righttoleft")
            {
                // Only for a Windows that reads from right to left, says the documentation. On this one True is refused (measured, #9046).
                if (InBoxValues.Boolean(value)) throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                return;
            }
            if (IsCellFormat(name))
            {
                var member = name.ToLowerInvariant();
                object format = member switch
                {
                    "cellalignment" or "cellpicturealignment" => (int)InBoxValues.Integer(value),
                    "celltextstyle" => (long)Index(value),
                    "cellbackcolor" or "cellforecolor" => Colour(value),
                    "cellfontname" => InBoxValues.Shown(InBoxValues.Text(value)),
                    "cellfontsize" => FontSize(value),
                    _ => InBoxValues.Boolean(value),
                };
                model.SetCellFormat(member, format);
                return;
            }
            // From a form's file, where no program runs yet.
            if (args.Count == 0 && Moves(name))
            {
                FlexGridModel.AtOnce(Move(grid, name, value, throughObject));
                return;
            }
            switch (name.ToLowerInvariant())
            {
                case "rows": model.Rows = Index(value); break;
                case "cols": model.Cols = Index(value); break;
                case "fixedrows": model.FixedRows = Index(value); break;
                case "fixedcols": model.FixedCols = Index(value); break;
                case "rowsel": model.RowSel = Index(value); break;
                case "colsel": model.ColSel = Index(value); break;
                case "selectionmode": model.SelectionMode = Index(value); break;
                case "fillstyle": model.FillStyle = Index(value); break;
                case "allowbigselection": model.AllowBigSelection = InBoxValues.Boolean(value); break;
                case "clip": model.Clip = CellText(value, throughObject); break;
                case "textarray" when args.Count == 1: model.SetTextArray(CellIndex(args[0], throughObject), CellText(value, throughObject)); break;
                case "colwidth" when args.Count == 1: model.SetColWidth(Index(args[0]), Index(value)); break;
                case "rowheight" when args.Count == 1: model.SetRowHeight(Index(args[0]), Index(value)); break;
                case "rowdata" when args.Count == 1: model.SetRowData(Index(args[0]), Index(value)); break;
                case "coldata" when args.Count == 1: model.SetColData(Index(args[0]), Index(value)); break;
                case "rowposition" when args.Count == 1: model.PutRow(Index(args[0]), Index(value)); break;
                case "colposition" when args.Count == 1: model.PutColumn(Index(args[0]), Index(value)); break;
                case "rowheightmin": model.SetRowHeightMin(Index(value)); break;
                case "colalignment" when args.Count == 1: model.SetColAlignment(Index(args[0]), (int)InBoxValues.Integer(value)); break;
                case "fixedalignment" when args.Count == 1: model.SetFixedAlignment(Index(args[0]), (int)InBoxValues.Integer(value)); break;
                case "text": model.Text = CellText(value, throughObject); break;
                case "textmatrix" when args.Count == 2:
                    model.SetText(CellIndex(args[0], throughObject), CellIndex(args[1], throughObject), CellText(value, throughObject));
                    break;
                case "formatstring": model.FormatString = CellText(value, throughObject); break;
                case "mergerow" when args.Count == 1: model.SetMergeRow(Index(args[0]), InBoxValues.Boolean(value)); break;
                case "mergecol" when args.Count == 1: model.SetMergeCol(Index(args[0]), InBoxValues.Boolean(value)); break;
                case "font": ControlFont.Set(grid, value); break;
                case "enabled": grid.IsEnabled = InBoxValues.Boolean(value); break;
                case "mousepointer":
                    if (throughObject && value.IsNull) throw new VBRunTimeException(VBStandardError.TypeMismatch);
                    AvaloniaInteroperability.TrySet(grid, VBProperties.MousePointerProperty, value);
                    break;
                default: throw Refused(name);
            }
        }
        finally { grid.RefreshView(); }
    }

    internal static async Task SortAsync(VBMSFlexGrid grid, IReadOnlyList<Vb6Value> args, Vb6Value value)
    {
        if (args.Count != 0) throw Refused("Sort arguments");
        await grid.Model.SortAsync(Index(value), async (first, second) =>
        {
            var cmp = 0;
            foreach (var handler in ControlEvents.Handlers(grid, grid.FindLogicalAncestorOfType<IModuleExecutionRoot>(), "Compare"))
            {
                if (!handler.Root.Handles(handler.Name)) continue;
                cmp = await handler.Root.CompareRowsAsync(handler.Name, first, second, cmp, handler.Own ? VBProps.GetIndex(grid) : null);
            }
            return cmp;   // Without a handler no row moves (measured, #9001).
        });
        grid.RefreshView();
    }

    internal static Vb6Value Call(VBMSFlexGrid grid, string name, IReadOnlyList<Vb6Value> args, bool throughObject = false)
    {
        switch (name.ToLowerInvariant())
        {
            case "additem" when args.Count is 1 or 2:
                grid.Model.AddItem(CellText(args[0], throughObject), args.Count == 2 ? NewRow(args[1]) : null);
                break;
            case "removeitem" when args.Count == 1:
                grid.Model.RemoveItem(Index(args[0]));
                break;
            case "clear" when args.Count == 0:
                grid.Model.Clear();
                break;
            case "refresh" when args.Count == 0:
                break;
            default: throw Refused(name);
        }
        grid.RefreshView();
        return Vb6Value.Nothing;
    }

    // AddItem's index is 380 for whatever is no number (measured, #8913).
    private static int NewRow(Vb6Value value)
    {
        try { return Index(value); }
        catch (VBRunTimeException) { throw new VBRunTimeException(VBStandardError.InvalidPropertyValue); }
    }

    private static bool IsCellFormat(string name) => FlexGridModel.CellFormats.Contains(name, StringComparer.OrdinalIgnoreCase);

    private static long Colour(Vb6Value value) => AvaloniaInteroperability.OleColor(value);

    // In steps of 0.75, one pixel (measured, #8913).
    private static double FontSize(Vb6Value value)
    {
        var size = Math.Round(InBoxValues.Double(value) / 0.75, MidpointRounding.ToEven) * 0.75;
        return Math.Abs(size) < 1e9 ? size : throw Refused("font size validation");
    }

    private static bool IsIndexed(string name) => name.ToLowerInvariant() is
        "textmatrix" or "textarray" or "colwidth" or "rowheight" or "colalignment" or "fixedalignment" or "rowdata" or "coldata" or "rowposition" or "colposition"
        or "rowpos" or "colpos" or "rowisvisible" or "colisvisible" or "mergerow" or "mergecol";

    private static int Index(Vb6Value value) => (int)InBoxValues.Long(value);

    // TextMatrix's and TextArray's index, and Row: a Long, as CLng makes one (measured, #8079). Through Object, Null is 13.
    private static int CellIndex(Vb6Value value, bool throughObject) => throughObject && value.IsNull
        ? throw new VBRunTimeException(VBStandardError.TypeMismatch)
        : Index(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Long, null));

    // A cell holds any value as CStr writes it, and reads back a String (measured, #8079). Through Object, Null is 13. An object
    // has become its value by now, or raised the error an early-bound assignment does.
    private static string CellText(Vb6Value value, bool throughObject)
    {
        if (throughObject && value.IsNull)
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        return InBoxValues.Shown(InBoxValues.Text(value));
    }

    internal static NotImplementedException Refused(string name) => new($"MSFlexGrid.{name} is not implemented (#1099)");
}
