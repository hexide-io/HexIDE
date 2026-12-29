using HexIDE.Runtime.Components.InBox;

namespace HexIDE.Runtime.Integration.Tests.Views;

// For #9041: a grid's rows and columns beside plain lists of rows and columns that own what is theirs. After every step all of it has to agree: each
// cell's text and looks, each row's height and RowData, each column's width, alignment and ColData. A new row or column starts with nothing, whatever was there before.
public class FlexGridRandomRowsTests
{
    private sealed class Line { public int Id; public int? Size, Alignment; }
    private sealed class Cell { public string Text = ""; public object? Bold, Back; }

    [Fact]
    public async Task Rows_and_columns_keep_what_is_theirs_through_random_changes()
    {
        var said = new List<string>();
        var counts = new SortedDictionary<string, int>();
        var steps = 0;
        for (var seed = 0; seed < 300 && said.Count < 12; seed++)
        {
            var random = new Random(seed);
            var fresh = new FlexGridModel();
            var (width, alignment) = (fresh.GetColWidth(0), fresh.GetAlignment(0));
            var model = new FlexGridModel();
            var rows = new List<Line>();
            var cols = new List<Line>();
            var cells = new Dictionary<(Line, Line), Cell>();
            var (ids, minimum, log) = (0, 0, new List<string>());
            string? wrong = null;

            Cell At(Line r, Line c) => cells.TryGetValue((r, c), out var cell) ? cell : cells[(r, c)] = new Cell();

            // Rows and columns that are new get a number of their own, after a look that they had none.
            void Catch(bool front = false, int at = 0)
            {
                while (rows.Count > model.Rows) rows.RemoveAt(rows.Count - 1);
                while (cols.Count > model.Cols) cols.RemoveAt(cols.Count - 1);
                while (rows.Count < model.Rows) { rows.Insert(front ? at : rows.Count, new Line()); if (front) break; }
                while (cols.Count < model.Cols) cols.Add(new Line());
                for (var r = 0; r < rows.Count; r++)
                    if (rows[r].Id == 0)
                    {
                        if (model.GetRowData(r) != 0) wrong ??= $"a new row {r} has RowData {model.GetRowData(r)}";
                        model.SetRowData(r, rows[r].Id = ++ids);
                    }
                for (var c = 0; c < cols.Count; c++)
                    if (cols[c].Id == 0)
                    {
                        if (model.GetColData(c) != 0) wrong ??= $"a new column {c} has ColData {model.GetColData(c)}";
                        model.SetColData(c, cols[c].Id = ++ids);
                    }
            }

            Catch();
            for (var step = 0; step < 60 && wrong is null; step++, steps++)
            {
                var (n, m) = (model.Rows, model.Cols);
                int R() => random.Next(n);
                int C() => random.Next(m);
                var what = random.Next(17);
                var (name, line) = ("", "");
                try
                {
                    switch (what)
                    {
                        case 0 or 1:
                            var at = random.Next(model.FixedRows, n + 1);
                            line = $"AddItem at {at}";
                            if (at == n && random.Next(2) == 0) model.AddItem($"n{step}\tm{step}"); else model.AddItem($"n{step}\tm{step}", at);
                            Catch(true, at);
                            if (m > 0) At(rows[at], cols[0]).Text = $"n{step}";
                            if (m > 1) At(rows[at], cols[1]).Text = $"m{step}";
                            break;
                        case 2 when n - model.FixedRows > 1 && m > 0:
                            var gone = random.Next(model.FixedRows, n);
                            line = $"RemoveItem {gone}";
                            model.RemoveItem(gone);
                            rows.RemoveAt(gone);
                            break;
                        case 3:
                            var number = random.Next(0, 9);
                            line = $"Rows = {number}";
                            model.Rows = number;
                            break;
                        case 4:
                            number = random.Next(0, 7);
                            line = $"Cols = {number}";
                            model.Cols = number;
                            break;
                        case 5 when n > 0:
                            var (from, to) = (R(), R());
                            line = $"RowPosition({from}) = {to}";
                            model.PutRow(from, to);
                            var row = rows[from]; rows.RemoveAt(from); rows.Insert(to, row);
                            break;
                        case 6 when m > 0:
                            (from, to) = (C(), C());
                            line = $"ColPosition({from}) = {to}";
                            model.PutColumn(from, to);
                            var column = cols[from]; cols.RemoveAt(from); cols.Insert(to, column);
                            break;
                        case 7 when n > 0:
                            var (r, size) = (random.Next(6) == 0 ? -1 : R(), random.Next(5) == 0 ? -1 : random.Next(1, 50) * 15);
                            line = $"RowHeight({r}) = {size}";
                            model.SetRowHeight(r, size);
                            foreach (var x in r == -1 ? rows : [rows[r]]) x.Size = size == -1 ? null : size;
                            break;
                        case 8 when m > 0:
                            var (c, wide) = (C(), random.Next(1, 90) * 15);
                            line = $"ColWidth({c}) = {wide}";
                            model.SetColWidth(c, wide);
                            cols[c].Size = wide;
                            break;
                        case 9 when m > 0:
                            (c, var side) = (random.Next(6) == 0 ? -1 : C(), random.Next(10));
                            line = $"ColAlignment({c}) = {side}";
                            model.SetColAlignment(c, side);
                            foreach (var x in c == -1 ? cols : [cols[c]]) x.Alignment = side;
                            break;
                        case 10:
                            minimum = random.Next(0, 40) * 15;
                            line = $"RowHeightMin = {minimum}";
                            model.SetRowHeightMin(minimum);
                            break;
                        case 11 or 12 when n > 0 && m > 0:
                            (r, c) = (R(), C());
                            line = $"TextMatrix({r}, {c})";
                            model.SetText(r, c, $"t{step}");
                            At(rows[r], cols[c]).Text = $"t{step}";
                            break;
                        case 13 or 14 when n > 0 && m > 0:
                            (r, c) = (R(), C());
                            line = $"CellFontBold, CellBackColor at {r}, {c}";
                            (model.Row, model.Col) = (r, c);
                            var bold = random.Next(2) == 0;
                            if (bold) model.SetCellFormat("cellfontbold", true); else model.SetCellFormat("cellbackcolor", (long)(step + 1));
                            var cell = At(rows[r], cols[c]);
                            if (bold) cell.Bold = true; else cell.Back = (long)(step + 1);
                            break;
                        case 15 when n > 0 && m > 0:
                            (model.Row, model.Col) = (R(), C());
                            var way = random.Next(1, 9);
                            line = $"Sort = {way} by {model.Col}";
                            await model.SortAsync(way);
                            var sorted = Enumerable.Range(0, n).Select(i => rows.SingleOrDefault(x => x.Id == model.GetRowData(i))).OfType<Line>().ToList();
                            if (sorted.Distinct().Count() != n) wrong = "after Sort the RowData isn't each row's own";
                            else if (!sorted.Take(model.FixedRows).SequenceEqual(rows.Take(model.FixedRows))) wrong = "Sort moved a fixed row";
                            else rows = sorted;
                            break;
                        case 16 when random.Next(8) == 0:
                            line = "Clear";
                            model.Clear();
                            cells.Clear();
                            break;
                        default: continue;
                    }
                }
                catch (Exception ex) when (ex is not NullReferenceException)
                {
                    wrong = $"{ex.GetType().Name}: {ex.Message.ReplaceLineEndings(" ")}";
                }
                name = line.Split(' ', '(')[0];
                counts[name] = counts.GetValueOrDefault(name) + 1;
                log.Add(line);
                if (wrong is null) Catch();
                for (var r = 0; r < model.Rows && wrong is null; r++)
                {
                    if (model.GetRowData(r) != rows[r].Id) wrong = $"RowData({r}) is {model.GetRowData(r)}, not {rows[r].Id}";
                    else if (model.GetRowHeight(r) != (rows[r].Size ?? Math.Max(240, minimum))) wrong = $"RowHeight({r}) is {model.GetRowHeight(r)}, not {rows[r].Size?.ToString() ?? "the default"}";
                    for (var c = 0; c < model.Cols && wrong is null; c++)
                    {
                        var cell = cells.GetValueOrDefault((rows[r], cols[c])) ?? new Cell();
                        if (model.GetText(r, c) != cell.Text) wrong = $"the text at {r}, {c} is '{model.GetText(r, c)}', not '{cell.Text}'";
                        else if (!Equals(model.CellFormat(r, c, "cellfontbold"), cell.Bold)) wrong = $"bold at {r}, {c} is {model.CellFormat(r, c, "cellfontbold")}, not {cell.Bold}";
                        else if (!Equals(model.CellFormat(r, c, "cellbackcolor"), cell.Back)) wrong = $"the colour at {r}, {c} is {model.CellFormat(r, c, "cellbackcolor")}, not {cell.Back}";
                    }
                }
                for (var c = 0; c < model.Cols && wrong is null; c++)
                    if (model.GetColData(c) != cols[c].Id) wrong = $"ColData({c}) is {model.GetColData(c)}, not {cols[c].Id}";
                    else if (model.GetColWidth(c) != (cols[c].Size ?? width)) wrong = $"ColWidth({c}) is {model.GetColWidth(c)}, not {cols[c].Size ?? width}";
                    else if (model.GetAlignment(c) != (cols[c].Alignment ?? alignment)) wrong = $"ColAlignment({c}) is {model.GetAlignment(c)}, not {cols[c].Alignment ?? alignment}";
            }
            if (wrong is not null) said.Add($"seed {seed}: {wrong} after: {string.Join("; ", log.TakeLast(8))}");
        }
        steps.Should().BeGreaterThan(5000);
        counts.Should().HaveCountGreaterThan(10);
        said.Should().BeEmpty();
    }
}
