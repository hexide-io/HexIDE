using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class ToolbarDrawingTests
{
    [AvaloniaFact]
    public async Task The_button_tip_wins_on_hover_and_the_control_tip_shows_beside_it()
    {
        // #8034: a bar's new tip must leave the existing button hover route intact.
        const string form = """
            VERSION 5.00
            Begin VB.Form Form1
               ClientWidth = 6000
               ClientHeight = 4000
               Begin MSComctlLib.Toolbar Toolbar1
                  Height = 660
                  Width = 6000
               End
            End
            Attribute VB_Name = "Form1"
            """;
        var (canvas, window, ctx, env) = ContainerRuntimeHarness.Laid(form);
        try
        {
            await ContainerRuntimeHarness.Run(ctx, env, """
                Toolbar1.Buttons.Add , "one", "Alpha"
                Toolbar1.Buttons(1).ToolTipText = "button tip"
                Toolbar1.ToolTipText = "bar tip"
                """);
            window.UpdateLayout();
            var bar = (VBToolbar)ContainerRuntimeHarness.Child(canvas, "Toolbar1");
            var button = bar.GetVisualDescendants().OfType<Button>().Single();
            ToolTip.SetShowDelay(button, 0);
            ToolTip.SetShowDelay(bar, 0);

            window.MouseMove(button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value);
            await WaitForTip(button);
            ToolTip.GetTip(button).Should().Be("button tip");
            ToolTip.GetIsOpen(bar).Should().BeFalse();

            window.MouseMove(bar.TranslatePoint(new Point(bar.Bounds.Width - 10, bar.Bounds.Height / 2), window)!.Value);
            await WaitForTip(bar);
            ToolTip.GetTip(bar).Should().Be("bar tip");
            ToolTip.GetIsOpen(button).Should().BeFalse();
        }
        finally { window.Close(); }

        static async Task WaitForTip(Control control)
        {
            var deadline = Stopwatch.StartNew();
            while (!ToolTip.GetIsOpen(control) && deadline.Elapsed < TimeSpan.FromSeconds(2))
                await Task.Delay(10, TestContext.Current.CancellationToken);
            ToolTip.GetIsOpen(control).Should().BeTrue();
        }
    }

    [AvaloniaFact]
    public async Task All_styles_have_distinct_visuals_and_follow_model_changes()
    {
        var bar = new VBToolbar();
        for (var style = 0; style <= 5; style++)
            await bar.Buttons.CallAsync("Add", [Vb6Value.Missing, new Vb6Value("k" + style), new Vb6Value("Alpha"), new Vb6Value(style)]);
        var window = new Window { Content = bar };
        window.Show();
        window.UpdateLayout();
        var panel = bar.GetVisualDescendants().OfType<Canvas>().First();
        panel.Children.Should().HaveCount(6);
        panel.Children[0].Should().BeOfType<Button>();
        panel.Children[1].Should().BeOfType<ToggleButton>();
        panel.Children[2].Should().BeOfType<ToggleButton>();
        panel.Children[3].Should().BeOfType<Border>();
        panel.Children[4].Should().BeOfType<Border>();
        ((Border)panel.Children[4]).Width.Should().Be(0);
        panel.Children[5].GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Should().Contain("▾");
        var check = (ToolbarItem)bar.Buttons.Item([new Vb6Value(2)]).Value!;
        check.TrySetProperty("Value", new Vb6Value(1));
        panel.Children.OfType<ToggleButton>().First().IsChecked.Should().BeTrue();
        check.TrySetProperty("Enabled", new Vb6Value(false));
        panel.Children[1].IsEnabled.Should().BeFalse();
        check.TrySetProperty("Caption", new Vb6Value("Changed"));
        ((ToggleButton)panel.Children[1]).Content.Should().Be("Changed");
        check.TrySetProperty("Visible", new Vb6Value(false));
        panel.Children.Should().HaveCount(5);
        var placeholder = (ToolbarItem)bar.Buttons.Item([new Vb6Value(5)]).Value!;
        placeholder.TrySetProperty("Width", new Vb6Value(1500));
        ((Border)panel.Children[3]).Width.Should().BeGreaterThan(0);
        bar.TrySetProperty("Style", new Vb6Value(1));
        panel.Children.OfType<Button>().Should().OnlyContain(b => b.Classes.Contains("flat"));
        var normal = (ToolbarItem)bar.Buttons.Item([new Vb6Value(1)]).Value!;
        normal.TrySetProperty("ToolTipText", new Vb6Value("Tip"));
        ToolTip.GetTip(panel.Children[0]).Should().Be("Tip");
        bar.TrySetProperty("ShowTips", new Vb6Value(false));
        ToolTip.GetTip(panel.Children[0]).Should().BeNull();
        normal.TrySetProperty("Value", new Vb6Value(1));
        ((ToggleButton)panel.Children[0]).IsChecked.Should().BeTrue();
        await bar.Buttons.CallAsync("Clear", []);
        panel.Children.Should().BeEmpty();
        window.Close();
    }
}
