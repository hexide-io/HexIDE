using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

// A tab in an item, measured with vb6.exe SP6: docs/vb6-fidelity-oracle/a-tab-in-a-listboxs-item-and-a-comboboxs-list.md (#8788).
public class ListItemTabTests : WindowTestFixture
{
    private static async Task<(Canvas Canvas, Window Window)> Shown(string control, string code)
    {
        var (root, canvas, ctx, env) = ContainerRuntimeHarness.Spawn($"""
            VERSION 5.00
            Begin VB.Form Form1
               {control}
                  Left = 120
                  Top = 120
                  Width = 4800
                  Height = 6000
               End
            End
            Attribute VB_Name = "Form1"
            """.ReplaceLineEndings("\r\n"));
        var window = new Window { Content = root, Width = 400, Height = 500 };
        ContainerRuntimeHarness.MergeAppResources(window);
        window.Show();
        await ContainerRuntimeHarness.Run(ctx, env, code.ReplaceLineEndings("\r\n"));
        Dispatcher.UIThread.RunJobs();
        return (canvas, window);
    }

    private static TextBlock[] Parts(ItemsControl list, int index) =>
        [.. list.ContainerFromIndex(index)!.GetVisualDescendants().OfType<TextBlock>()];

    // Where each part of an item stands, from the first one's left.
    private static double[] Places(ItemsControl list, int index)
    {
        var parts = Parts(list, index);
        return [.. parts.Select(part => part.TranslatePoint(default, parts[0])!.Value.X)];
    }

    [AvaloniaTheory]
    [InlineData("Begin VB.ListBox List1")]
    [InlineData("Begin VB.ListBox List1\n      Style = 1")]
    [InlineData("Begin VB.ListBox List1\n      Columns = 1")]
    [InlineData("Begin VB.ListBox List1\n      BeginProperty Font\n         Name = \"Courier New\"\n         Size = 9.75\n      EndProperty")]
    public async Task What_follows_a_tab_in_a_ListBox_stands_at_the_next_stop(string control)
    {
        var (canvas, window) = await Shown(control, """
            For i = 0 To 9
            List1.AddItem String(i, "m") & vbTab & "|" & i
            Next
            List1.AddItem vbTab & vbTab & "|two"
            List1.AddItem "a " & vbTab & "b" & vbTab & "|abc"
            List1.AddItem "plain"
            """);
        try
        {
            var list = canvas.Children.OfType<VBListBox>().Single();
            var stop = Places(list, 0)[1];

            stop.Should().BeGreaterThan(30).And.Be(System.Math.Round(stop), "a stop is a whole number of pixels, eight whole characters");
            for (var i = 0; i < 10; i++)
            {
                var before = Parts(list, i)[0].TextLayout.WidthIncludingTrailingWhitespace;
                Places(list, i)[1].Should().BeApproximately((System.Math.Floor(before / stop) + 1) * stop, 0.01, $"{i} m are {before} wide");
            }
            Places(list, 10).Should().Equal([0, stop, 2 * stop], "an empty text ends on a stop, and goes on to the next");
            Places(list, 11).Should().Equal(0, stop, 2 * stop);
            Parts(list, 12).Select(part => part.Text).Should().Equal("plain");
            list.ContainerFromIndex(0)!.Bounds.Height.Should().Be(list.ContainerFromIndex(12)!.Bounds.Height, "a tab doesn't change a row");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task An_item_that_changes_is_drawn_by_what_it_holds_now()
    {
        var (canvas, window) = await Shown("Begin VB.ListBox List1", """
            List1.AddItem "a" & vbTab & "b"
            List1.AddItem "plain"
            List1.List(0) = "now plain"
            List1.List(1) = "c" & vbTab & "d"
            """);
        try
        {
            var list = canvas.Children.OfType<VBListBox>().Single();
            Parts(list, 0).Select(part => part.Text).Should().Equal("now plain");
            Parts(list, 1).Select(part => part.Text).Should().Equal("c", "d");
            list.Items.Should().Equal("now plain", "c\td");
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_tab_in_a_ComboBoxs_list_takes_no_room(int style)
    {
        var (canvas, window) = await Shown($"Begin VB.ComboBox Combo1\n      Style = {style}", """
            Combo1.AddItem "m" & vbTab & "|1"
            Combo1.AddItem "plain"
            """);
        try
        {
            var combo = canvas.Children.OfType<VBComboBox>().Single();
            combo.IsDropDownOpen = style != 1;
            Dispatcher.UIThread.RunJobs();

            Parts(combo, 0).Select(part => part.Text).Should().Equal("m|1");
            Parts(combo, 1).Select(part => part.Text).Should().Equal("plain");
            combo.Items.Should().Equal("m\t|1", "plain");
        }
        finally { window.Close(); }
    }

    // The bar would take a line's height (#8827).
    [AvaloniaTheory]
    [InlineData("Begin VB.ListBox List1")]
    [InlineData("Begin VB.ListBox List1\n      Style = 1")]
    [InlineData("Begin VB.ListBox List1\n      MultiSelect = 2")]
    [InlineData("Begin VB.ListBox List1\n      Columns = 1")]
    public async Task A_line_wider_than_the_list_brings_no_scroll_bar(string control)
    {
        var (canvas, window) = await Shown(control, """
            List1.AddItem "short"
            List1.AddItem String(300, "m")
            List1.AddItem String(300, "m") & vbTab & "m"
            """);
        try
        {
            var list = canvas.Children.OfType<VBListBox>().Single();
            var scroll = list.GetVisualDescendants().OfType<ScrollViewer>().First();

            list.GetVisualDescendants().OfType<ScrollBar>().Where(bar => bar.IsEffectivelyVisible).Should().BeEmpty();
            scroll.Viewport.Height.Should().BeApproximately(scroll.Bounds.Height, 0.01, "no line's height is lost");
        }
        finally { window.Close(); }
    }
}
