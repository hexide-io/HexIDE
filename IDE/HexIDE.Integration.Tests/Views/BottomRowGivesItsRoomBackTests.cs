using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Core;
using Dock.Model.Mvvm.Controls;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Views;

/// <summary>The row at the bottom, where the debugger's windows stand, goes with its last window, and the documents have the whole height again (#9463).</summary>
public class BottomRowGivesItsRoomBackTests
{
    [AvaloniaTheory]
    [InlineData("Immediate")]
    [InlineData("Locals")]
    [InlineData("Watches")]
    [InlineData("CallStack")]
    [InlineData("Immediate", "Locals")]
    [InlineData("Watches", "Immediate", "CallStack", "Locals")]
    public Task Closing_the_last_window(params string[] names) => Leaves(names, When.Designing);

    [AvaloniaTheory]
    [InlineData("Immediate")]
    [InlineData("Locals", "Immediate")]
    public Task Closing_it_while_a_program_runs(params string[] names) => Leaves(names, When.Running);

    [AvaloniaTheory]
    [InlineData("Immediate")]
    [InlineData("Locals", "Immediate")]
    public Task Closing_it_after_a_run(params string[] names) => Leaves(names, When.AfterARun);

    [AvaloniaTheory]
    [InlineData("Immediate")]
    [InlineData("Immediate", "Locals")]
    public Task Docking_the_last_window_elsewhere(params string[] names) => Leaves(names, When.Designing, elsewhere: true);

    public enum When { Designing, Running, AfterARun }

    private static async Task Leaves(string[] names, When when, bool elsewhere = false)
    {
        await using var ide = await Shown.Open();
        var (root, factory) = (ide.Root, ide.Factory);
        var whole = ide.Documents.Height;
        whole.Should().BeGreaterThan(600);

        // A second time as well: each window comes back to its place, and the row goes again.
        var places = new Dictionary<string, Rect>();
        for (var round = 1; round <= 2; round++)
        {
            if (when == When.Running) await ide.Run();
            foreach (var name in names)
            {
                root.SetToolWindowVisible(name, true).Error.Should().BeNull();
                await Settle();
            }
            if (when == When.AfterARun)
            {
                await ide.Run();
                await ide.End();
            }
            var row = ide.Documents.Height;
            row.Should().BeInRange(200, whole - 100, "the row has room while a window is in it");
            foreach (var name in names)
            {
                var place = ide.Place(Of(root, name));
                Math.Min(place.Width, place.Height).Should().BeGreaterThan(40, $"{name} is open");
                if (!places.TryAdd(name, place))
                {
                    place.Y.Should().BeApproximately(places[name].Y, 3, $"{name} is where it was");
                    place.Height.Should().BeApproximately(places[name].Height, 3, $"{name} is as high as it was");
                    // Several closed one after the other can come back in another order, with the row or without it.
                    if (names.Length > 1) continue;
                    place.X.Should().BeApproximately(places[name].X, 3, $"{name} is where it was");
                    place.Width.Should().BeApproximately(places[name].Width, 3, $"{name} is as wide as it was");
                }
            }
            foreach (var name in names)
            {
                var tool = Of(root, name);
                if (elsewhere) factory.MoveDockable((IDock)tool.Owner!, (IDock)root.Properties.Owner!, tool, null);
                else ide.ClickTheCrossOf(tool);
                await Settle();
                if (name != names[^1]) ide.Documents.Height.Should().BeApproximately(row, 3, "the others in the row keep its height");
            }
            ide.Documents.Height.Should().BeApproximately(whole, 3, $"no window is in the row, in round {round}");
            if (when == When.Running)
            {
                await ide.End();
                ide.Documents.Height.Should().BeApproximately(whole, 3, $"no window is in the row after the run, in round {round}");
            }
            if (elsewhere) break;
        }

        await ide.OpenSaved(LayoutManifestJson.Deserialize(LayoutManifestJson.Serialize(factory.CaptureManifest(root.Layout)))!);
        ide.Documents.Height.Should().BeApproximately(whole, 3, "a saved layout has no window in the row either");
    }

    /// <summary>
    /// The windows opened and closed in any order, each at its home or back at the place it had. There's one row, as high as at first, with every
    /// open window in it, or none. A number stands for twelve steps at random, with runs, saved layouts and Reset Window Layout among them.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("+Immediate -Immediate +Locals +Immediate")]
    [InlineData("+Immediate +Locals -Immediate -Locals +Watches +CallStack -Watches +Immediate +Locals -CallStack -Immediate -Locals +Watches")]
    [InlineData("+Immediate -Immediate +Locals Run -Locals +Immediate End -Immediate +Watches +Locals Run +Immediate End -Locals -Watches -Immediate")]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("3")]
    public async Task In_any_order(string steps)
    {
        await using var ide = await Shown.Open();
        string[] all = ["Immediate", "Locals", "Watches", "CallStack"];
        var open = new HashSet<string>();
        if (int.TryParse(steps, out var seed))
        {
            var random = new Random(seed);
            var running = false;
            steps = string.Join(" ", Enumerable.Range(0, 12).Select(_ => random.Next(16)).Select(pick =>
            {
                if (pick == 0) return (running = !running) ? "Run" : "End";
                if (pick == 1) return "Saved";
                if (pick == 2) { open.Clear(); return "Reset"; }
                var name = all[pick % 4];
                return (open.Remove(name) ? "-" : open.Add(name) ? "+" : "") + name;
            }));
            open.Clear();
        }
        var whole = ide.Documents.Height;
        double? row = null;
        var done = "";
        foreach (var step in steps.Split(' '))
        {
            done += " " + step;
            if (step == "Run") await ide.Run();
            else if (step == "End") await ide.End();
            else if (step == "Saved") await ide.OpenSaved(LayoutManifestJson.Deserialize(LayoutManifestJson.Serialize(ide.Factory.CaptureManifest(ide.Root.Layout)))!);
            else if (step == "Reset")
            {
                ide.Root.ResetWindowLayout();
                open.Clear();
            }
            else if (step[0] == '+')
            {
                ide.Root.SetToolWindowVisible(step[1..], true).Error.Should().BeNull();
                open.Add(step[1..]);
            }
            else
            {
                ide.ClickTheCrossOf(Of(ide.Root, step[1..]));
                open.Remove(step[1..]);
            }
            await Settle();
            var rows = Within(ide.Root.Layout).Count(pane => pane.Context as string == LayoutManifest.BottomRow);
            rows.Should().Be(open.Count == 0 ? 0 : 1, $"{open.Count} windows are open after{done}");
            if (open.Count == 0)
            {
                ide.Documents.Height.Should().BeApproximately(whole, 3, $"no window is open after{done}");
                continue;
            }
            row ??= ide.Documents.Height;
            ide.Documents.Height.Should().BeApproximately(row.Value, 3, $"there's one row, as high as at first, after{done}").And.BeLessThan(whole - 100);
            var places = open.Select(name => ide.Place(Of(ide.Root, name))).OrderBy(place => place.X).ToArray();
            places.Should().OnlyContain(place => place.Width > 40 && Math.Abs(place.Y - places[0].Y) < 3 && Math.Abs(place.Height - places[0].Height) < 3,
                $"the open windows stand side by side after{done}");
            places.Zip(places.Skip(1)).Should().OnlyContain(pair => pair.First.Right <= pair.Second.X + 1, $"none covers another after{done}");
        }
    }

    /// <summary>A height that somebody gave the row stays its own, though the row goes and comes back.</summary>
    [AvaloniaFact]
    public async Task The_row_comes_back_as_high_as_somebody_made_it()
    {
        await using var ide = await Shown.Open();
        ide.Root.SetToolWindowVisible("Immediate", true).Error.Should().BeNull();
        await Settle();
        var before = ide.Place(ide.Root.Immediate).Height;
        ide.DragTheSplitterAbove(ide.Root.Immediate, -150);
        await Settle();
        var higher = ide.Place(ide.Root.Immediate).Height;
        higher.Should().BeApproximately(before + 150, 10);

        ide.ClickTheCrossOf(ide.Root.Immediate);
        await Settle();
        ide.Root.SetToolWindowVisible("Immediate", true).Error.Should().BeNull();
        await Settle();

        ide.Place(ide.Root.Immediate).Height.Should().BeApproximately(higher, 3);
    }

    /// <summary>What was saved while the row stood there empty: the closed window is still in it, for the way back to its place.</summary>
    [AvaloniaFact]
    public async Task A_layout_saved_with_the_row_empty()
    {
        await using var ide = await Shown.Open();
        var whole = ide.Documents.Height;
        ide.Root.SetToolWindowVisible("Immediate", true).Error.Should().BeNull();
        await Settle();
        var open = ide.Factory.CaptureManifest(ide.Root.Layout);
        var place = ide.Place(ide.Root.Immediate);

        await ide.OpenSaved(open with { Tools = [.. open.Tools.Select(tool => tool.Key == "immediate" ? tool with { Open = false } : tool)] });
        ide.Documents.Height.Should().BeApproximately(whole, 3);

        ide.Root.SetToolWindowVisible("Immediate", true).Error.Should().BeNull();
        await Settle();
        ide.Place(ide.Root.Immediate).Height.Should().BeApproximately(place.Height, 3);
    }

    /// <summary>The main view on a screen, with an empty form's project open.</summary>
    private sealed class Shown : IAsyncDisposable
    {
        private readonly LayoutSaveRedirect layouts = new();
        private readonly RealComposition owned = new();
        private readonly string layout = Guid.NewGuid().ToString("N");
        private readonly MainView previousMain = Static.MainView;
        private readonly ProjectDefinition project = new(VBProjectType.EXE, "P");
        private Window window = null!;
        private MainView view = null!;

        public MainViewViewModel Root { get; private set; } = null!;
        public MainViewViewModel.DockFactory Factory => (MainViewViewModel.DockFactory)Root.Layout.Factory!;

        public static async Task<Shown> Open()
        {
            var ide = new Shown();
            ide.Root = ide.layouts.Root(ide.owned);
            ide.Root.ResetWindowLayout();
            ide.window = ToolbarAutomationNameTests.ShowMainView();
            (ide.window.Width, ide.window.Height) = (1600, 1000);
            ide.view = (MainView)ide.window.Content!;
            ide.view.DataTemplates.Add(new ViewLocator());
            ide.view.DataContext = ide.Root;
            Static.MainView = ide.view;
            ide.project.AddForm(new FormDefinition(ide.project, FormComponentClass.Instance, "Form1"));
            ide.owned.Composition.ProjectManager.AddProject(ide.project);
            ide.owned.Composition.EditorService.EditCode(ide.project.Forms.Single());
            await Settle();
            return ide;
        }

        public Size Documents => Places(Factory.DocumentDock!, "DocumentDockControl").Single().Size;

        public Rect Place(Tool tool) => Places(tool.Owner!, "ToolDockControl").Single();

        private IEnumerable<Rect> Places(object dock, string control) => view.GetVisualDescendants().OfType<Control>()
            .Where(c => ReferenceEquals(c.DataContext, dock) && c.GetType().Name == control && c.IsEffectivelyVisible)
            .Select(c => new Rect(c.TranslatePoint(default, view)!.Value, c.Bounds.Size));

        public void ClickTheCrossOf(Tool tool)
        {
            var cross = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_CloseButton" && ReferenceEquals(b.DataContext, tool.Owner));
            var at = cross.TranslatePoint(new Point(cross.Bounds.Width / 2, cross.Bounds.Height / 2), window)!.Value;
            Drag(at, 0);
        }

        public void DragTheSplitterAbove(Tool tool, double by)
        {
            var place = Place(tool);
            var splitter = view.GetVisualDescendants().OfType<Dock.Controls.ProportionalStackPanel.ProportionalStackPanelSplitter>()
                .Where(s => s.Bounds.Width > s.Bounds.Height && s.IsEffectivelyVisible).MinBy(s => Math.Abs(s.TranslatePoint(default, view)!.Value.Y - place.Y))!;
            Drag(splitter.TranslatePoint(new Point(splitter.Bounds.Width / 2, splitter.Bounds.Height / 2), window)!.Value, by);
        }

        private void Drag(Point at, double down)
        {
            window.MouseMove(at, RawInputModifiers.None);
            window.MouseDown(at, MouseButton.Left, RawInputModifiers.None);
            if (down != 0) window.MouseMove(at + new Point(0, down), RawInputModifiers.LeftMouseButton);
            window.MouseUp(at + new Point(0, down), MouseButton.Left, RawInputModifiers.None);
        }

        public async Task Run()
        {
            owned.Composition.ProjectRunnerService.RunProject(project);
            await Settle();
            owned.Composition.ProjectRunnerService.RunningProject.Should().BeSameAs(project, "the run must start: {0}", Root.RuntimeErrors.Last?.Message);
        }

        public async Task End()
        {
            owned.Composition.ProjectRunnerService.EndProject();
            await Settle();
        }

        /// <summary>As a start does, and a panel layout that somebody chooses.</summary>
        public async Task OpenSaved(LayoutManifest saved)
        {
            Root.NamedLayouts.Delete(layout);
            Root.NamedLayouts.Save(layout, saved).Should().BeTrue();
            Root.SwitchNamedLayout(layout);
            await Settle();
        }

        public async ValueTask DisposeAsync()
        {
            await End();
            Root.NamedLayouts.Delete(layout);
            owned.Composition.ProjectManager.UnloadAllProjects();
            Static.MainView = previousMain;
            window.Close();
            await owned.DisposeAsync();
            layouts.Dispose();
        }
    }

    private static IEnumerable<IDockable> Within(IDockable pane) => pane is IDock { VisibleDockables: { } panes } ? panes.SelectMany(Within).Prepend(pane) : [pane];

    private static Tool Of(MainViewViewModel root, string name) => name switch
    {
        "Immediate" => root.Immediate,
        "Locals" => root.Locals,
        "Watches" => root.Watches,
        _ => root.CallStack,
    };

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
