using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A list that isn't a whole number of rows high, and the ways into one that <see cref="ListBoxWholeRowsTests"/> leaves out (#8139). Each expected line
/// is what VB6 SP6 logged on 2026-12-23, native and p-code alike: ListIndex and TopIndex after the step, and each event with what it read.
/// </summary>
public class ListBoxPartRowsTests : WindowTestFixture
{
    private const string Part = "IntegralHeight = 0\n";
    private const string Simple = "MultiSelect = 1\n";
    private const string Extended = "MultiSelect = 2\n";

    [AvaloniaTheory]
    // Three rows and a part of one: the last page is three rows, from a whole one.
    [InlineData(Part, 765, 0, 0, "code List1.TopIndex = 59", "0 57 | Scroll57")]
    [InlineData(Part, 765, 0, 0, "code List1.TopIndex = 57", "0 57 | Scroll57")]
    [InlineData(Part, 765, 0, 0, "code List1.TopIndex = 56", "0 56 | Scroll56")]
    [InlineData(Part, 765, 0, 0, "key End", "59 57 | Click59/57 Scroll57")]
    [InlineData(Part, 765, 0, 0, "key PageDown PageDown", "4 2 | Click2/0 Click4/2 Scroll2")]
    // A press on the row shown in part at the bottom brings it whole into view before Click, and moving onto the scroll bar then changes nothing.
    [InlineData(Part, 2160, 0, 0, "press", "10 1 | Click10/1")]
    [InlineData(Part + Simple, 2160, 0, 0, "press", "10 1 | Click10/1")]
    [InlineData(Part + Extended, 2160, 0, 0, "press", "10 1 | Click10/1")]
    [InlineData(Part, 2160, 0, 0, "press hover", "10 1 | Click10/1")]
    [InlineData(Part + Simple, 2160, 0, 0, "press hover", "10 1 | Click10/1")]
    [InlineData(Part + Extended, 2160, 0, 0, "press hover", "10 1 | Click10/1")]
    // A letter that finds the item already selected raises Click, and brings it into view.
    [InlineData(Part, 2160, 40, 0, "type x", "40 31 | Click40/31 Scroll31")]
    [InlineData(Part + Simple, 2160, 40, 0, "type x", "40 31 | Click40/31 Scroll31")]
    [InlineData(Part + Extended, 2160, 40, 0, "type x", "40 31 | Click40/31 Scroll31")]
    [InlineData(Part, 2160, 40, 36, "type xx", "40 36 | Click40/36 Click40/36")]
    [InlineData(Part + Simple, 2160, 40, 36, "type xx", "40 36 | Click40/36 Click40/36")]
    [InlineData(Part + Extended, 2160, 40, 36, "type xx", "40 36 | Click40/36 Click40/36")]
    [InlineData(Part, 2160, 40, 0, "type z", "40 0 |")]
    [InlineData(Part + Simple, 2160, 40, 0, "type z", "40 0 |")]
    [InlineData(Part, 2160, 40, 0, "code List1.ListIndex = 40", "40 0 |")]
    // The keys go on from the ListIndex a handler set, not from the item the letter or the click found.
    [InlineData("", 2205, 0, 0, "jump type x key Down", "51 41 | Click40/30 Click50/40 Scroll40 Click51/41 Scroll41")]
    // The same row stays first in a new font.
    [InlineData("", 2205, 7, 5, "code List1.FontSize = 12", "7 5 |")]
    [InlineData("", 2205, 7, 5, "code List1.FontName = \"Arial\"", "7 5 |")]
    // A sideways notch of the wheel.
    [InlineData("Columns = 2\n", 2205, 0, 0, "wheel 120", "0 27 |")]
    [InlineData("Columns = 2\n", 2205, 0, 0, "wheel 40", "0 9 |")]
    [InlineData("Columns = 2\n", 2205, 0, 27, "wheel -120", "0 0 |")]
    [InlineData(Part, 2160, 0, 0, "wheel 120", "0 0 |")]
    public void Every_step_gives_what_VB6_logged(string settings, int height, int index, int top, string steps, string expected)
    {
        using var run = Start(settings, height, "For i = 0 To 59\nList1.AddItem IIf(i = 40, \"x\", \"item\") & Format$(i, \"00\")\nNext\n",
            steps.StartsWith("code ") ? steps[5..] : "");
        var list = List(run);
        run.Call("Focus1");
        run.Call($"At{index}");
        run.Call($"Top{top}");
        run.Printed.Clear();
        if (steps.StartsWith("code "))
            run.Call("Code");
        else
            Do(run, list, steps);
        run.Errors.Should().BeEmpty();
        $"{list.ListIndex} {list.TopIndex} |{string.Concat(run.Printed.Select(e => " " + e))}".Should().Be(expected);
    }

    // One prefix for the letters typed close together, whatever the MultiSelect, and Clear doesn't end it.
    [AvaloniaTheory]
    [InlineData("av", "3 0 | Click1/0 Click3/0")]
    [InlineData("a", "1 0 | Click1/0")]
    [InlineData("aa", "2 0 | Click1/0 Click2/0")]
    [InlineData("bl", "5 0 | Click4/0 Click5/0")]
    public void A_sorted_list_searches_alike_with_any_MultiSelect(string typed, string expected)
    {
        foreach (var settings in new[] { "", Simple, Extended })
        {
            using var run = StartSorted(settings);
            var list = List(run);
            run.Printed.Clear();
            Do(run, list, "type " + typed);
            $"{list.ListIndex} {list.TopIndex} |{string.Concat(run.Printed.Select(e => " " + e))}".Should().Be(expected, "MultiSelect {0}", settings);
        }
    }

    [AvaloniaTheory]
    [InlineData("", 100, "0 0 |")]
    [InlineData(Simple, 100, "0 0 |")]
    [InlineData("", 3000, "1 0 | Click1/0")]
    [InlineData(Simple, 3000, "1 0 | Click1/0")]
    public void Clear_leaves_what_was_typed(string settings, int wait, string expected)
    {
        using var run = StartSorted(settings, "List1.Clear\nList1.AddItem \"alpha\"\nList1.AddItem \"blue\"\nList1.ListIndex = 0\n");
        var list = List(run);
        var now = 100_000L;
        list.Clock = () => now;
        Do(run, list, "type av");
        run.Call("Code");
        run.Printed.Clear();
        now += wait;
        Do(run, list, "type b");
        run.Errors.Should().BeEmpty();
        $"{list.ListIndex} {list.TopIndex} |{string.Concat(run.Printed.Select(e => " " + e))}".Should().Be(expected);
    }

    // In Form_Load, before the list has shown: the columns have room for the scroll bar already.
    [AvaloniaTheory]
    [InlineData("Columns = 2\n", 2205, "Scroll45 read 45", 45)]
    [InlineData(Part, 765, "Scroll57 read 57", 57)]
    public void TopIndex_set_in_Load_is_what_the_list_shows(string settings, int height, string printed, int shown)
    {
        using var run = Start(settings, height, "For i = 0 To 59\nList1.AddItem \"item\" & i\nNext\nList1.TopIndex = 59\nDebug.Print \"read \" & List1.TopIndex\n");
        string.Join(" ", run.Printed).Should().Be(printed);
        List(run).TopIndex.Should().Be(shown);
    }

    // The last page follows the list's height and its number of items, and only code and the bar raise Scroll. "up" and "down" are the bar's arrows.
    [AvaloniaTheory]
    [InlineData(Part, "At49 49 Scroll49; down 50 Scroll50; down 50; up 49 Scroll49; At59 50 Scroll50; RemoveLast 49; Add 49; At59 50 Scroll50; High2205 49; up 48 Scroll48; "
        + "High1500 48; High2160 48; At20 20 Scroll20; High1500 20; High2160 20; One 0; Add 0; Fill 0; At59 50 Scroll50; Cut 0")]
    [InlineData(Part + Simple, "At49 49 Scroll49; down 50 Scroll50; down 50; up 49 Scroll49; At59 50 Scroll50; RemoveLast 49; Add 49; At59 50 Scroll50; High2205 49; up 48 Scroll48; "
        + "High1500 48; High2160 48; At20 20 Scroll20; High1500 20; High2160 20; One 0; Add 0; Fill 0; At59 50 Scroll50; Cut 0")]
    [InlineData(Part + Extended, "At49 49 Scroll49; down 50 Scroll50; down 50; up 49 Scroll49; At59 50 Scroll50; RemoveLast 49; Add 49; At59 50 Scroll50; High2205 49; up 48 Scroll48; "
        + "High1500 48; High2160 48; At20 20 Scroll20; High1500 20; High2160 20; One 0; Add 0; Fill 0; At59 50 Scroll50; Cut 0")]
    [InlineData("Columns = 2\n", "At59 48 Scroll48; Wide 48; At59 48; At0 0 Scroll0")]
    public void The_last_page_follows_the_list(string settings, string expected)
    {
        using var run = OptionTabStopTests.Start($"""
            VERSION 5.00
            Begin VB.Form Form1
            ClientHeight = 4000
            ClientWidth = 4000
            Begin VB.ListBox List1
            Height = 2160
            Left = 120
            Top = 120
            Width = 2400
            {settings}End
            End
            Attribute VB_Name = "Form1"
            Private Sub List1_Scroll()
            Debug.Print "Scroll" & List1.TopIndex
            End Sub
            Private Sub Form_Load()
            Fill
            End Sub
            Public Sub Fill()
            Dim i As Integer
            List1.Clear
            For i = 0 To 59
            List1.AddItem "item" & Format$(i, "00")
            Next
            End Sub
            Public Sub Cut()
            Dim i As Integer
            For i = 59 To 5 Step -1
            List1.RemoveItem i
            Next
            End Sub
            Public Sub One()
            List1.Clear
            List1.AddItem "a"
            List1.TopIndex = 0
            End Sub
            Public Sub Add()
            List1.AddItem "new"
            End Sub
            Public Sub RemoveLast()
            List1.RemoveItem 59
            End Sub
            Public Sub Wide()
            List1.Width = 3000
            End Sub
            {string.Concat(new[] { 0, 20, 49, 59 }.Select(i => $"Public Sub At{i}()\nList1.TopIndex = {i}\nEnd Sub\n"))}
            {string.Concat(new[] { 1500, 2160, 2205 }.Select(i => $"Public Sub High{i}()\nList1.Height = {i}\nEnd Sub\n"))}
            """);
        var list = List(run);
        var got = expected.Split("; ").Select(line =>
        {
            var step = line.Split(' ')[0];
            run.Printed.Clear();
            if (step is "up" or "down")
            {
                var button = list.GetVisualDescendants().OfType<RepeatButton>().Single(b => b.IsEffectivelyVisible && b.Name == (step == "up" ? "PART_LineUpButton" : "PART_LineDownButton"));
                var at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), run.Window)!.Value;
                run.Window.MouseMove(at);
                run.Window.MouseDown(at, MouseButton.Left);
                run.Window.MouseUp(at, MouseButton.Left);
            }
            else
                run.Call(step);
            OptionTabStopTests.Pump();
            // The first row, or column, is shown whole.
            var first = list.ContainerFromIndex(list.TopIndex)!.TranslatePoint(default, list)!.Value;
            (step == "Cut" ? 0 : list.Columns > 0 ? first.X : first.Y).Should().BeInRange(0, 3, "after {0}", step);
            return $"{step} {list.TopIndex}{string.Concat(run.Printed.Select(e => " " + e))}";
        }).ToList();
        run.Errors.Should().BeEmpty();
        string.Join("; ", got).Should().Be(expected);
    }

    private static OptionTabStopTests.Run StartSorted(string settings, string code = "")
    {
        var run = Start("Sorted = -1\n" + settings, 2205,
            string.Concat("apple,banana,avocado,blue,42,Apex".Split(',').Select(item => $"List1.AddItem \"{item}\"\n")), code);
        run.Call("Focus1");
        run.Call("At0");
        return run;
    }

    // Every font whose rows have VB6's own height. The one drawn for it can have a taller line, whose bottom was cut off (#8332).
    [AvaloniaTheory]
    [InlineData("", "")]
    [InlineData("Style = 1\n", "")]
    [InlineData("Enabled = 0\n", "")]
    [InlineData("", "List1.FontSize = 9.75")]
    [InlineData("", "List1.FontName = \"Segoe UI\"\nList1.FontSize = 9")]
    [InlineData("", "List1.FontName = \"Tahoma\"")]
    [InlineData("", "List1.FontName = \"Arial\"")]
    [InlineData("", "List1.FontName = \"Courier New\"\nList1.FontSize = 9.75")]
    public void A_row_shows_the_whole_of_its_letters(string settings, string code)
    {
        using var run = Start(settings, 2205, "For i = 0 To 59\nList1.AddItem \"gypsy \" & i\nNext\n", code);
        run.Call("Code");
        run.Call("Top36");
        var texts = List(run).GetVisualDescendants().OfType<TextBlock>().Where(text => text.Text?.StartsWith("gypsy") == true).ToList();
        texts.Should().NotBeEmpty();
        foreach (var text in texts)
        {
            var row = text.FindAncestorOfType<ListBoxItem>()!;
            // The letters themselves, and not their line: they stand on VB6's baseline (#8908).
            var top = text.TranslatePoint(default, row)!.Value.Y;
            CaptionLine.Tails(text, top).Should().BeLessThanOrEqualTo(row.Bounds.Height + 0.5, "less than half a pixel isn't seen");
            var ink = text.TextLayout.TextLines[0].TextRuns.OfType<Avalonia.Media.TextFormatting.ShapedTextRun>().Single().GlyphRun.InkBounds;
            // The bounds are rounded outwards on a Mac.
            (top + ink.Top).Should().BeGreaterThan(OperatingSystem.IsWindows() ? 0 : -1);
        }
    }

    // Only the letters moved for #8332. The heights are VB6's: 2205 twips have 143 pixels inside, eleven rows of 13, or eight of 16 and a part.
    [AvaloniaTheory]
    [InlineData("List1.FontSize = 8.25", 13, 11)]
    [InlineData("List1.FontSize = 9.75", 16, 8)]
    public void A_row_stays_where_it_was(string code, int height, int shown)
    {
        using var run = Start(Part, 2205, "For i = 0 To 59\nList1.AddItem \"gypsy \" & i\nNext\n", code);
        run.Call("Code");
        run.Call("Focus1");
        run.Call("At0");
        var list = List(run);
        var rows = list.GetVisualDescendants().OfType<ListBoxItem>().OrderBy(row => list.IndexFromContainer(row)).Take(shown).ToList();
        var top = rows[0].TranslatePoint(default, list)!.Value.Y;
        for (var i = 0; i < shown; i++)
        {
            rows[i].TranslatePoint(default, list)!.Value.Y.Should().BeApproximately(top + i * height, 0.01);
            rows[i].Bounds.Height.Should().Be(height);
            // The dotted line fills the row, and so does its colour.
            foreach (var part in rows[i].GetVisualChildren().Single().GetVisualChildren().Where(part => part is not TextBlock))
                part.Bounds.Height.Should().BeApproximately(height, 0.01);
            foreach (var y in new[] { 0.5, height - 0.5 })
            {
                var at = list.TranslatePoint(new Point(20, top + i * height + y), run.Window)!.Value;
                run.Window.MouseDown(at, MouseButton.Left);
                run.Window.MouseUp(at, MouseButton.Left);
                list.ListIndex.Should().Be(i);
            }
        }
        list.TopIndex.Should().Be(0);
        run.Call("Top59");
        list.TopIndex.Should().Be(60 - shown);
    }

    private static OptionTabStopTests.Run Start(string settings, int height, string load, string code = "") => OptionTabStopTests.Start($"""
        VERSION 5.00
        Begin VB.Form Form1
        ClientHeight = 4000
        ClientWidth = 4000
        Begin VB.ListBox List1
        Height = {height}
        Left = 120
        Top = 120
        Width = 2400
        {settings}End
        End
        Attribute VB_Name = "Form1"
        Private Jump As Boolean
        Private Sub Form_Load()
        Dim i As Integer
        {load}End Sub
        Private Sub List1_Click()
        Debug.Print "Click" & List1.ListIndex & "/" & List1.TopIndex
        If Jump And List1.ListIndex <> 50 Then List1.ListIndex = 50
        End Sub
        Private Sub List1_Scroll()
        Debug.Print "Scroll" & List1.TopIndex
        End Sub
        Public Sub Focus1()
        List1.SetFocus
        End Sub
        Public Sub Code()
        {code}
        End Sub
        Public Sub JumpOn()
        Jump = True
        End Sub
        Public Sub JumpOff()
        Jump = False
        End Sub
        {string.Concat(new[] { 0, 7, 40 }.Select(i => $"Public Sub At{i}()\nList1.ListIndex = {i}\nEnd Sub\n"))}
        {string.Concat(new[] { 0, 5, 27, 36, 59 }.Select(i => $"Public Sub Top{i}()\nList1.TopIndex = {i}\nEnd Sub\n"))}
        """);

    private static VBListBox List(OptionTabStopTests.Run run) => run.Window.GetVisualDescendants().OfType<VBListBox>().Single();

    private static void Do(OptionTabStopTests.Run run, VBListBox list, string steps)
    {
        Point In(double x, double y) => list.TranslatePoint(new Point(x, y), run.Window)!.Value;
        var words = steps.Split(' ');
        var verb = "";
        foreach (var word in words)
        {
            if (word is "type" or "key" or "wheel" or "jump" or "press" or "hover")
                verb = word;
            switch (verb)
            {
                case "jump":
                    run.Call("JumpOn");
                    break;
                case "press":
                    run.Window.MouseDown(In(20, list.Bounds.Height - 4), MouseButton.Left);
                    run.Window.MouseUp(In(20, list.Bounds.Height - 4), MouseButton.Left);
                    break;
                case "hover":
                    run.Window.MouseMove(In(list.Bounds.Width - 10, list.Bounds.Height - 10));
                    break;
                case "type" when word != verb:
                    foreach (var letter in word)
                    {
                        run.Window.KeyTextInput(letter.ToString());
                        OptionTabStopTests.Pump();
                    }
                    run.Call("JumpOff");
                    break;
                case "key" when word != verb:
                    run.Window.KeyPress(Enum.Parse<Key>(word), RawInputModifiers.None, PhysicalKey.None, null);
                    break;
                case "wheel" when word != verb:
                    // Avalonia counts a notch to the right as -1.
                    run.Window.MouseWheel(In(20, 20), new Vector(-int.Parse(word, CultureInfo.InvariantCulture) / 120.0, 0));
                    break;
            }
            OptionTabStopTests.Pump();
        }
    }
}
