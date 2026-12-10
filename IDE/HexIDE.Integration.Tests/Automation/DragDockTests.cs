using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;
using HexIDE.Automation;
using HexIDE.IDE;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// A tool window docks where <c>click</c>'s drag drops it (#2175). The held moves came in one burst, so Dock's drop
/// target, added on the first move, had no layout when the release looked for it, and the tool stayed where it was
/// while the reply read as a drag that worked.
/// </summary>
public class DragDockTests
{
    internal sealed record Layout(Window Window, DockControl Host, ToolDock Left, ToolDock Right, Tool Alpha, Tool Beta);

    internal static Layout Shown(Action<Tool, Tool>? configure = null, IFactory? factory = null)
    {
        factory ??= new Factory();
        var alpha = new Tool { Id = "Alpha", Title = "Alpha" };
        var beta = new Tool { Id = "Beta", Title = "Beta" };
        configure?.Invoke(alpha, beta);
        var left = new ToolDock
        {
            Id = "Left", Proportion = 0.5,
            VisibleDockables = factory.CreateList<IDockable>(alpha), ActiveDockable = alpha,
        };
        var right = new ToolDock
        {
            Id = "Right", Proportion = 0.5,
            VisibleDockables = factory.CreateList<IDockable>(beta), ActiveDockable = beta,
        };
        var columns = new ProportionalDock
        {
            Orientation = Dock.Model.Core.Orientation.Horizontal,
            VisibleDockables = factory.CreateList<IDockable>(left, new ProportionalDockSplitter(), right),
            ActiveDockable = left,
        };
        var root = new RootDock
        {
            VisibleDockables = factory.CreateList<IDockable>(columns), ActiveDockable = columns,
        };
        factory.InitLayout(root);
        var host = new DockControl { Layout = root };
        var window = new Window { Content = host, Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new Layout(window, host, left, right, alpha, beta);
    }

    internal static ToolChromeControl ChromeOf(Layout layout, ToolDock dock) =>
        layout.Host.GetVisualDescendants().OfType<ToolChromeControl>().Single(c => ReferenceEquals(c.DataContext, dock));

    internal static async Task WithIdeFactory(Func<Layout, Task> test)
    {
        var programBefore = RunningProgram.Current;
        var writtenHandlersBefore = RunningProgram.WrittenHandlers;
        var composition = new DISetup();
        await using var client = composition.LspClient;
        try
        {
            var factory = composition.Root.Layout.Factory.Should().BeOfType<MainViewViewModel.DockFactory>().Subject;
            var layout = Shown(factory: factory);
            try { await test(layout); }
            finally { layout.Window.Close(); }
        }
        finally
        {
            RunningProgram.Current = programBefore;
            RunningProgram.WrittenHandlers = writtenHandlersBefore;
        }
    }

    [AvaloniaFact]
    public Task A_tool_dragged_by_its_title_onto_another_dock_moves_there() =>
        WithIdeFactory(async layout =>
        {
            var from = ChromeOf(layout, layout.Right);
            var onto = ChromeOf(layout, layout.Left);
            var centre = onto.TranslatePoint(new Point(onto.Bounds.Width / 2, onto.Bounds.Height / 2), from)!.Value;

            var pressed = await UiAutomationDriver.InteractAsync(from, "click",
                FormattableString.Invariant($"40,8 to {centre.X:0.#},{centre.Y:0.#}"));
            var outcome = await UiAutomationDriver.FinishAsync(pressed);

            outcome.Success.Should().BeTrue(outcome.Error);
            layout.Left.VisibleDockables.Should().Contain(layout.Beta);
            outcome.Detail.Should().EndWith("; Dock moved 'Beta' from a dock of its own to the dock with 'Alpha'");
        });

    // A drop that docks nothing says so: it read the same as one that docked.
    [AvaloniaFact]
    public Task A_drag_that_docks_nothing_says_the_layout_is_unchanged() =>
        WithIdeFactory(async layout =>
        {
            var from = ChromeOf(layout, layout.Right);

            var outcome = await UiAutomationDriver.FinishAsync(
                await UiAutomationDriver.InteractAsync(from, "click", "40,8 to 60,8"));

            outcome.Success.Should().BeTrue(outcome.Error);
            layout.Right.VisibleDockables.Should().Contain(layout.Beta);
            outcome.Detail.Should().EndWith("; Dock's layout is unchanged, so nothing was docked: the release was not over one "
                                            + "of Dock's drop targets, or dropped what it dragged where it was");
        });

    // A drag pressed in Dock's layout but not on a tab or title strip, as every designer drag is, could not have docked,
    // so the reply leaves Dock out: "nothing was docked" on all of them read as the drag having failed (#2232).
    [AvaloniaFact]
    public async Task A_drag_pressed_off_Dock_s_drag_areas_says_nothing_about_docking()
    {
        var layout = Shown();
        try
        {
            var from = ChromeOf(layout, layout.Right);
            var below = FormattableString.Invariant($"{from.Bounds.Width / 2:0.#},{from.Bounds.Height / 2:0.#}");
            var onto = ChromeOf(layout, layout.Left);
            var centre = onto.TranslatePoint(new Point(onto.Bounds.Width / 2, onto.Bounds.Height / 2), from)!.Value;

            var outcome = await UiAutomationDriver.FinishAsync(
                await UiAutomationDriver.InteractAsync(from, "click", FormattableString.Invariant($"{below} to {centre.X:0.#},{centre.Y:0.#}")));

            outcome.Success.Should().BeTrue(outcome.Error);
            layout.Right.VisibleDockables.Should().Contain(layout.Beta);
            outcome.Detail.Should().StartWith("dragged").And.EndWith("(pointer capturer)")
                .And.NotContain("Dock's layout").And.NotContain("Dock moved").And.NotContain("docked");
        }
        finally { layout.Window.Close(); }
    }
}
