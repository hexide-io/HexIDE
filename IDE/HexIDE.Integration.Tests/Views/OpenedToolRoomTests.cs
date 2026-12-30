using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Core;
using Dock.Model.Mvvm.Controls;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Integration.Tests.Automation;

namespace HexIDE.Integration.Tests.Views;

/// <summary>A tool window that opens at the bottom or at the right has room there, also where somebody docked others into one another before.</summary>
public class OpenedToolRoomTests
{
    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData(DockOperation.Left)]
    [InlineData(DockOperation.Right)]
    [InlineData(DockOperation.Top)]
    [InlineData(DockOperation.Bottom)]
    public Task A_window_opened_at_the_bottom_has_room(DockOperation? side) =>
        HasRoom(side, root => root.Immediate, root => root.Properties, ("Watches", root => root.Watches), ("Locals", root => root.Locals));

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData(DockOperation.Left)]
    [InlineData(DockOperation.Right)]
    [InlineData(DockOperation.Top)]
    [InlineData(DockOperation.Bottom)]
    public Task A_window_opened_at_the_right_has_room(DockOperation? side) =>
        HasRoom(side, root => root.ProjectExplorer, root => root.Properties, ("FormLayout", root => root.FormLayout));

    /// <summary>As if one window was dragged to a side of another, and then the rest is opened from the View menu.</summary>
    private static async Task HasRoom(DockOperation? side, Func<MainViewViewModel, Tool> at, Func<MainViewViewModel, Tool> dragged,
        params (string Name, Func<MainViewViewModel, Tool> Window)[] opened)
    {
        using var layouts = new LayoutSaveRedirect();
        await using var owned = new RealComposition();
        var previousMain = Static.MainView;
        var root = layouts.Root(owned);
        root.ResetWindowLayout();
        var window = ToolbarAutomationNameTests.ShowMainView();
        try
        {
            (window.Width, window.Height) = (1600, 1000);
            var view = (MainView)window.Content!;
            view.DataTemplates.Add(new ViewLocator());
            view.DataContext = root;
            Static.MainView = view;
            var factory = (MainViewViewModel.DockFactory)root.Layout.Factory!;
            root.SetToolWindowVisible("Immediate", true).Error.Should().BeNull();
            await Settle();
            if (side is { } operation)
            {
                var pane = factory.CreateToolDock();
                pane.VisibleDockables = factory.CreateList<IDockable>();
                factory.MoveDockable((IDock)dragged(root).Owner!, pane, dragged(root), null);
                factory.SplitToDock((IDock)at(root).Owner!, pane, operation);
                await Settle();
            }
            List<Tool> open = [at(root), dragged(root)];
            foreach (var (name, next) in opened)
            {
                root.SetToolWindowVisible(name, true).Error.Should().BeNull();
                await Settle();
                open.Add(next(root));
                foreach (var shown in open)
                {
                    var room = view.GetVisualDescendants().OfType<Control>().Where(c => ReferenceEquals(c.DataContext, shown) && c.IsEffectivelyVisible)
                        .Select(c => c.Bounds.Size).OrderByDescending(size => size.Width * size.Height).FirstOrDefault();
                    Math.Min(room.Width, room.Height).Should().BeGreaterThan(40, $"{shown.Title} is open, and {name} was opened last");
                }
            }
        }
        finally
        {
            Static.MainView = previousMain;
            window.Close();
        }
    }

    private static async Task Settle()
    {
        for (var round = 0; round < 6; round++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            await Task.Delay(10);
        }
        Dispatcher.UIThread.RunJobs();
    }
}
