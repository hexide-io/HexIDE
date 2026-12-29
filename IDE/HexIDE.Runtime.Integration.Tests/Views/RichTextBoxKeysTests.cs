using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.RichText;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// Where VB6's keys lead in a RichTextBox: the arrows, Home and End by themselves (#9004) and with Shift, Ctrl and both, and Ctrl with Delete and Backspace (#9077), from every
/// place of these texts and with much selected. Each line of TestData/RichTextBox/keys.txt has the text, the keys, and "from>to", or "from-end>to" where something was selected:
/// "to" is where the caret is, or with Shift the end that moves. SP6, native and p-code alike (2026-12-27): in-box-controls-the-richtextbox.md.
/// </summary>
public class RichTextBoxKeysTests
{
    // The first seven were asked in Courier New 9.75, where the first two are wrapped, and the rest in MS Sans Serif 8.
    private static readonly string[] Texts =
    [
        "one two three four five six seven eight nine ten\r\nshort\r\n\r\nlast line, which has to go round once more",
        "eins drüben äh, éa böse Ü\r\n§ 5 aß Été x²  y",
        "a b\nc d\re f\r\ng h",
        string.Join("\r\n", Enumerable.Range(0, 14).Select(i => $"line {i}")),
        "", "x", "ab cd\r\n",
        "abc\r\nde\r\nfghi", "abcde\r\n\r\nf", "abc\r\n", "abc",
        "'tis the 'quoted' word's dogs' x", " , (a)  'b' -c", "end\r\n  two spaces\r\n'a",
    ];

    private static readonly Dictionary<int, int[]> Wraps = new() { [0] = [0, 24, 45, 50, 57, 59, 83], [1] = [0, 24, 27] };

    private static readonly string[][] Lines =
        [.. File.ReadAllLines(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "RichTextBox", "keys.txt")).Select(line => line.Split(' '))];

    [AvaloniaTheory]
    [InlineData(0, 2448)]
    [InlineData(1, 1328)]
    [InlineData(2, 788)]
    [InlineData(3, 720)]
    [InlineData(4, 18)]
    [InlineData(5, 108)]
    [InlineData(6, 198)]
    [InlineData(7, 121)]
    [InlineData(8, 64)]
    [InlineData(9, 29)]
    [InlineData(10, 42)]
    [InlineData(11, 66)]
    [InlineData(12, 30)]
    [InlineData(13, 40)]
    public void A_key_goes_where_VB6s_does(int text, int count)
    {
        using var opened = new Opened(text);
        var asked = 0;
        var wrong = new List<string>();
        foreach (var line in Lines.Where(line => line[0] == text.ToString()))
            foreach (Match row in line.Skip(2).Select(cell => Regex.Match(cell, @"^(\d+)(?:-(\d+))?>(\d+)(!?)$")))
            {
                asked++;
                // VB6's own places here, which HexIDE doesn't copy: a word that begins with a letter like ä begins one letter later for it, Ctrl+Shift+Up goes to the
                // very beginning from behind the last line's hidden end, and an apostrophe is no part of the text's first word for Ctrl+Left.
                if (row.Groups[4].Length > 0 || !opened.LinesAsInVb6 && line[1].Split(',').Any(key => !key.Contains('^') && key.TrimStart('+') is not ("LEFT" or "RIGHT"))) continue;
                var from = int.Parse(row.Groups[1].Value);
                opened.Start(from, row.Groups[2].Success ? int.Parse(row.Groups[2].Value) - from : 0);
                foreach (var key in line[1].Split(',')) opened.Press(key);
                var to = line[1] == "^DEL" ? from + Texts[text].Length - opened.Box.Document.Text.Length : opened.MovingEnd(from);
                if (to.ToString() != row.Groups[3].Value) wrong.Add($"{line[1]} from {row.Groups[1]}-{row.Groups[2]}: VB6 {row.Groups[3]}, is {to}");
            }
        asked.Should().Be(count);
        string.Join("\n", wrong).Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Keys_one_after_another_go_where_VB6s_do()
    {
        var wrong = new List<string>();
        var chains = Lines.Where(line => line[0] == "chain").ToArray();
        chains.Should().HaveCount(241);
        foreach (var group in chains.GroupBy(chain => int.Parse(chain[1])))
        {
            using var opened = new Opened(group.Key);
            if (!opened.LinesAsInVb6) continue;
            foreach (var chain in group)
            {
                var from = int.Parse(chain[2]);
                opened.Start(from, 0);
                var seen = new List<string>();
                foreach (var step in chain.Skip(3))
                {
                    var key = step.Split('>')[0];
                    opened.Press(key);
                    seen.Add($"{key}>{opened.MovingEnd(from)}");
                }
                if (!seen.SequenceEqual(chain.Skip(3))) wrong.Add($"{string.Join(' ', chain)}\n is {string.Join(' ', seen)}");
            }
        }
        string.Join("\n", wrong).Should().BeEmpty();
    }

    /// <summary>
    /// The events of these keys, and what they leave: TestData/RichTextBox/key-events.txt has the text, the selection, the key and VB6's own log, SP6, native and p-code alike (2026-12-27).
    /// </summary>
    [AvaloniaFact]
    public void A_key_raises_VB6s_events_in_its_order()
    {
        using var run = OptionTabStopTests.Start((MembersOfEveryControlTests.FormWith("RichTextBox", []) + """
            Private said As String
            Private Sub xRichTextBox_KeyDown(KeyCode As Integer, Shift As Integer)
                said = said & " Down" & KeyCode & "/" & Shift
            End Sub
            Private Sub xRichTextBox_KeyPress(KeyAscii As Integer)
                said = said & " Press" & KeyAscii
            End Sub
            Private Sub xRichTextBox_KeyUp(KeyCode As Integer, Shift As Integer)
                said = said & " Up" & KeyCode & "/" & Shift
            End Sub
            Private Sub xRichTextBox_SelChange()
                said = said & " SelChange" & xRichTextBox.SelStart & "," & xRichTextBox.SelLength
            End Sub
            Private Sub xRichTextBox_Change()
                said = said & " Change"
            End Sub
            Public Sub Report()
                Debug.Print Mid$(said, 2) & " > " & xRichTextBox.SelStart & "," & xRichTextBox.SelLength
                said = ""
            End Sub

            """).ReplaceLineEndings("\r\n"));
        var box = run.Window.GetVisualDescendants().OfType<VBRichTextBox>().Single();
        box.Focus();
        var wrong = new List<string>();
        var rows = File.ReadAllLines(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "RichTextBox", "key-events.txt"));
        rows.Should().HaveCount(160);
        foreach (var row in rows)
        {
            var head = row.Split(' ', 4);
            var at = head[1].Split(',').Select(int.Parse).ToArray();
            box.SetText(head[0].Replace('_', ' ').Replace("|", "\r\n"));
            // As a program does it: half a line's end isn't selected.
            box.SelectText(at[0], at[1]);
            run.Call("Report");
            var key = head[2].TrimStart('+', '^');
            var physical = key switch
            {
                "LEFT" => PhysicalKey.ArrowLeft, "RIGHT" => PhysicalKey.ArrowRight, "UP" => PhysicalKey.ArrowUp, "DOWN" => PhysicalKey.ArrowDown, "HOME" => PhysicalKey.Home,
                "END" => PhysicalKey.End, "DEL" => PhysicalKey.Delete, _ => PhysicalKey.Backspace,
            };
            var held = (head[2].Contains('+') ? RawInputModifiers.Shift : default) | (head[2].Contains('^') ? RawInputModifiers.Control : default);
            run.Press(physical, held);
            run.Window.KeyReleaseQwerty(physical, held);
            run.Call("Report");
            var seen = $"{run.Printed[^1].Trim()} {box.Document.Text.Replace(' ', '_').Replace("\r\n", "|")}";
            // With Ctrl and Shift held most keys raise no KeyDown and KeyUp yet, in any control (#9082).
            var vb6 = held == (RawInputModifiers.Shift | RawInputModifiers.Control) ? Regex.Replace(head[3], @"(Down|Up)\d+/3 ", "") : head[3];
            if (seen != vb6) wrong.Add($"{string.Join(' ', head[..3])}\n  VB6 {vb6}\n  is  {seen}");
        }
        run.Errors.Should().BeEmpty();
        string.Join("\n", wrong).Should().BeEmpty();
    }

    /// <summary>
    /// What a letter, Enter, Backspace, Delete, a cut and a paste leave of a selection up to a line's end (#9004): TestData/RichTextBox/line-ends.txt has the text, the selection, the
    /// key, the clipboard's text, and then VB6's text, selection and what a cut took, SP6, native and p-code alike (2026-12-27).
    /// </summary>
    [AvaloniaFact]
    public async Task A_key_leaves_a_selected_lines_end_where_VB6s_does()
    {
        var box = new VBRichTextBox();
        var window = new Window { Content = box, Width = 230, Height = 100 };
        window.Show();
        var wrong = new List<string>();
        var rows = File.ReadAllLines(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "RichTextBox", "line-ends.txt"));
        rows.Should().HaveCount(376);
        static string Read(string written) => written == "-" ? "" : written.Replace('_', ' ').Replace("|", "\r\n");
        foreach (var row in rows)
        {
            var cell = row.Split(' ');
            box.SetText("");
            box.SetText(Read(cell[0]));
            box.Focus();
            var at = cell[1].Split(',').Select(int.Parse).ToArray();
            // VB6 empties the clipboard for a cut of the text's hidden end alone.
            if (cell[2] == "^x" && at[0] == box.Document.Text.Length) continue;
            box.SelectText(at[0], at[1]);
            if (cell[2] is "^x" or "^v") await window.Clipboard!.SetTextAsync(Read(cell[3]));
            if (cell[2] == "x") window.KeyTextInput("x");
            else window.KeyPress(cell[2] switch { "~" => Key.Enter, "{BS}" => Key.Back, "{DEL}" => Key.Delete, "^x" => Key.X, _ => Key.V },
                cell[2][0] == '^' ? (RawInputModifiers)RichTextBoxInputTests.CommandModifiers : RawInputModifiers.None, PhysicalKey.None, null);
            for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
            var seen = $"{box.Document.Text} {box.Start},{box.Length}" + (cell[2] == "^x" ? " " + await window.Clipboard!.TryGetTextAsync() : "");
            var vb6 = $"{Read(cell[5])} {cell[6]}" + (cell[2] == "^x" ? " " + Read(cell[7]) : "");
            if (seen != vb6) wrong.Add($"{row}\n  is {seen.Replace("\r\n", "|")}");
        }
        window.Close();
        string.Join("\n", wrong).Should().BeEmpty();
    }

    /// <summary>
    /// A paste of RTF is a SelRTF (#9004): its lines keep their looks and the last one its end, and what's typed behind it looks as it does. TestData/RichTextBox/pastes.txt has
    /// what's done, the text, its look, the selection, where it's pasted and another program's RTF, and then VB6's text, caret and TextRTF, SP6 (2026-12-27).
    /// </summary>
    [AvaloniaFact]
    public async Task A_paste_puts_in_what_VB6s_does()
    {
        const string arial = @"{\rtf1\ansi\ansicpg1252\deff0{\fonttbl{\f0\fswiss\fcharset0 Arial;}}\pard\f0\fs20 ";
        const string own = @"{\rtf1\ansi\deff0{\fonttbl{\f0\fnil\fcharset0 Courier New;}}";
        var window = new Window { Width = 300, Height = 200 };
        window.Show();
        var wrong = new List<string>();
        var rows = File.ReadAllLines(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "RichTextBox", "pastes.txt"));
        rows.Should().HaveCount(367);
        void Press(Key key) => window.KeyPress(key, (RawInputModifiers)RichTextBoxInputTests.CommandModifiers, PhysicalKey.None, null);
        foreach (var row in rows)
        {
            var cell = row.Split('\t');
            // VB6 copies and cuts the text's hidden end alone, as a line's end. HexIDE leaves the clipboard as it is.
            if (cell[4] == "99" && int.Parse(cell[3]) == cell[1].Replace("|", "  ").Length || cell is ["all-cut" or "all-over" or "all-end" or "all-start", "-", ..]) continue;
            var box = new VBRichTextBox { OwnFormat = new("Courier New", 20, PointSize: 9.75f) };
            window.Content = box;
            box.SetText(cell[1] == "-" ? "" : cell[1].Replace("|", "\r\n"));
            if (cell[2] is "bold" or "boldend")
            {
                box.SelectText(5, cell[2] == "bold" ? 3 : 5);
                box.FormatSelection(format => format with { Bold = true });
                if (cell[2] == "boldend") box.Align("qc");
            }
            box.Focus();
            await window.Clipboard!.ClearAsync();
            var all = cell[0].StartsWith("all-", StringComparison.Ordinal);
            if (all) Press(Key.A);
            else box.SelectText(int.Parse(cell[3]), int.Parse(cell[4]));
            switch (cell[0])
            {
                case "cut" or "all-cut": Press(Key.X); break;
                case "copy" or "over" or "typed" or "all-over" or "all-end" or "all-start" or "all-clip": Press(Key.C); break;
                case "after": { var rtf = box.Document.WriteSelection(box.Start, box.TextLength); box.SelectText(int.Parse(cell[5]), 0); box.ReplaceSelection(RtfDocument.ReadSelection(rtf, box.SelectedRuns.First().Format), false); break; }
                case "rtf": { var item = new DataTransferItem(); item.Set(AvaloniaTextClipboard.RtfFormat, RtfDocument.AnsiBytes(arial + cell[6] + "}\0")); var data = new DataTransfer(); data.Add(item); await window.Clipboard!.SetDataAsync(data); break; }
                case "all-del": window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.None, null); break;
                case "all-letter": window.KeyTextInput("x"); break;
                case "all-look": box.FormatSelection(format => format with { Bold = true }); break;
            }
            for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
            if (cell[0] is "copy" or "typed") box.SelectText(int.Parse(cell[5]), 0);
            else if (cell[0] == "all-end") box.SelectText(box.Document.Text.Length, 0);
            else if (cell[0] is "all-start" or "all-clip") box.SelectText(0, 0);
            if (cell[0] == "all-clip") box.ReplaceSelection(RtfDocument.FromText($"[{await window.Clipboard!.TryGetTextAsync()}]"), true);
            else if (cell[0] is "cut" or "copy" or "over" or "typed" or "rtf" or "all-cut" or "all-over" or "all-end" or "all-start") Press(Key.V);
            for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
            if (cell[0] is "typed" or "after") window.KeyTextInput("x");
            var seen = $"{box.Document.Text} {box.Start},{box.Length}\t{box.Document.Write()}".Replace("\r\n", "¶");
            var vb6 = $"{cell[7]}\t{cell[8].Replace("@", own + @"¶\viewkind4\uc1")}";
            if (seen != vb6) wrong.Add($"{row}\n  is {seen.Replace(own + @"¶\viewkind4\uc1", "@")}");
        }
        window.Close();
        string.Join("\n", wrong).Should().BeEmpty();
    }

    /// <summary>End in a wrapped line leaves the caret at that line, though the next line's first letter has the same place (asked in another wrapped text, #9004).</summary>
    [AvaloniaTheory]
    [InlineData("END", 24)]
    [InlineData("END,END", 24)]
    [InlineData("END,LEFT", 23)]
    [InlineData("END,RIGHT", 25)]
    [InlineData("END,HOME", 0)]
    [InlineData("END,DOWN", 45)]
    [InlineData("HOME,LEFT", 0)]
    public void After_End_the_caret_is_at_the_end_of_its_line_on_the_screen(string keys, int expected)
    {
        using var opened = new Opened(0);
        if (!opened.LinesAsInVb6) return;
        foreach (var from in new[] { 0, 7, 23 })
        {
            opened.Start(from, 0);
            foreach (var key in keys.Split(',')) opened.Press(key);
            (opened.Box.Start, opened.Box.Length).Should().Be((expected, 0), "from {0}", from);
        }
        if (keys == "END") opened.CaretRow().Should().Be(0, "it's drawn there");
        opened.Box.Height = 20;
        opened.Start(0, 0);
        opened.Press("END");
        opened.CaretRow().Should().Be(0, "it's drawn in the first line, and the box hasn't scrolled to the second");
    }

    [AvaloniaFact]
    public void After_Enter_the_caret_is_in_the_new_line_on_the_screen()
    {
        using var opened = new Opened(0);
        if (!opened.LinesAsInVb6) return;
        opened.Start(24, 0);
        opened.Box.Select(24, opened.Box.Document.Text.Length - 24);
        opened.Press("DEL");
        opened.Press("ENTER");
        opened.Box.Start.Should().Be(opened.Box.Document.Text.Length);
        opened.CaretTopAtTheLeft().Should().BeInRange(14, 24, "the empty line is there, though it's the last one");
        opened.Press("UP");
        opened.CaretTopAtTheLeft().Should().BeInRange(1, 4);
    }

    [AvaloniaFact]
    public void Delete_can_be_undone_and_does_nothing_in_a_locked_box_or_at_the_end()
    {
        using var opened = new Opened(10);
        void Is(string text, int start, int length) => (opened.Box.Document.Text, opened.Box.Start, opened.Box.Length).Should().Be((text, start, length));
        opened.Start(1, 0);
        opened.Press("DEL");
        Is("ac", 1, 0);
        opened.Undo();
        Is("abc", 1, 0);
        opened.Box.Select(0, 2);
        opened.Press("DEL");
        Is("c", 0, 0);
        opened.Undo();
        Is("abc", 0, 2);
        // At the end there's nothing to take out, and nothing more to undo.
        opened.Box.Select(1, 0);
        opened.Press("DEL");
        opened.Box.Select(2, 0);
        opened.Press("DEL");
        opened.Undo();
        Is("abc", 1, 0);
        opened.Box.InputLocked = true;
        foreach (var key in new[] { "DEL", "BS", "^DEL", "^BS" })
        {
            opened.Press(key);
            Is("abc", 1, 0);
        }
        opened.Box.Select(0, 3);
        opened.Press("DEL");
        Is("abc", 0, 3);
    }

    private sealed class Opened : IDisposable
    {
        private readonly Window window;
        private readonly string text;
        private readonly int index;
        internal VBRichTextBox Box { get; } = new();

        /// <summary>Whether the lines end where VB6's do and their letters stand as in VB6. That takes the fonts, which Linux doesn't have by itself.</summary>
        internal bool LinesAsInVb6 { get; }

        internal Opened(int index)
        {
            this.index = index;
            text = Texts[index];
            window = new Window { Content = Box, Width = 230, Height = 100 };
            window.Show();
            Start(0, 0);
            var font = index < 7 ? new Typeface("Courier New") : new Typeface("MS Sans Serif");
            double Wide(string letters)
            {
                using var layout = new TextLayout(letters, font, 13, Brushes.Black);
                return layout.WidthIncludingTrailingWhitespace;
            }
            LinesAsInVb6 = index >= 7 ? OperatingSystem.IsWindows() : Math.Abs(Wide("iiii") - Wide("WWWW")) < 0.01;
            if (!LinesAsInVb6 || !Wraps.TryGetValue(index, out var starts)) return;
            for (var width = 170; ; width++)
            {
                width.Should().BeLessThan(230, "one width has to wrap the text as VB6 does");
                Box.Width = width;
                window.UpdateLayout();
                using var layout = new TextLayout(text, font, 13, Brushes.Black, textWrapping: TextWrapping.Wrap, maxWidth: Box.Bounds.Width - 4);
                if (layout.TextLines.Select(line => line.FirstTextSourceIndex).SequenceEqual(starts)) break;
            }
        }

        internal void Start(int from, int length)
        {
            if (Box.Document.Text != text)
            {
                Box.SetText(text);
                Box.Select(0, text.Length);
                if (index < 7) Box.FormatSelection(format => format with { FontName = "Courier New", PointSize = 9.75f, HalfPoints = 20 });
            }
            Box.Focus();
            Box.Select(from, length);
        }

        internal void Press(string key)
        {
            var modifiers = (key.Contains('+') ? RawInputModifiers.Shift : RawInputModifiers.None) | (key.Contains('^') ? (RawInputModifiers)RichTextBoxInputTests.CommandModifiers : RawInputModifiers.None);
            window.KeyPress(key.TrimStart('+', '^') switch
            {
                "LEFT" => Key.Left, "RIGHT" => Key.Right, "UP" => Key.Up, "DOWN" => Key.Down, "HOME" => Key.Home, "END" => Key.End, "DEL" => Key.Delete, "BS" => Key.Back, "ENTER" => Key.Enter,
                _ => throw new InvalidOperationException(key),
            }, modifiers, PhysicalKey.None, null);
        }

        internal void Undo() => window.KeyPress(Key.Z, (RawInputModifiers)RichTextBoxInputTests.CommandModifiers, PhysicalKey.None, null);

        /// <summary>The line on the screen in which the caret is drawn: the one column that's dark from the top of a line to its bottom.</summary>
        internal int CaretRow()
        {
            window.UpdateLayout();
            var pixels = RichTextBoxInputTests.Pixels(Box);
            // Letters are lower than their line, and beside the box the picture is empty.
            var high = Enumerable.Range(3, (int)Box.Bounds.Width - 6).SelectMany(x => Enumerable.Range(2, (int)Box.Bounds.Height - 18).Where(y => Enumerable.Range(y, 14).All(row => pixels[(row * 300 + x) * 4] is < 220 and var grey && pixels[(row * 300 + x) * 4 + 2] == grey))).ToArray();
            return high.Min() / 14;
        }

        /// <summary>How far down the caret begins, for one at a line's start.</summary>
        internal int CaretTopAtTheLeft()
        {
            window.UpdateLayout();
            var pixels = RichTextBoxInputTests.Pixels(Box);
            return Enumerable.Range(2, 80).First(y => Enumerable.Range(y, 9).All(row => pixels[(row * 300 + 2) * 4] < 220));
        }

        internal int MovingEnd(int from) => Box.Start == from ? Box.Start + Box.Length : Box.Start;

        public void Dispose() => window.Close();
    }
}
