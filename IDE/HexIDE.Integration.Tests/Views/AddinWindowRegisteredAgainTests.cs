using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions.Execution;
using Dock.Model.Controls;
using Dock.Model.Core;
using HexIDE.Addins;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// An add-in with a window for each file takes it back when the file is closed, and registers it again when it's opened. Nobody asked
/// to see it then, so the keyboard and the document in use stay where they are (#9235).
/// </summary>
public class AddinWindowRegisteredAgainTests
{
    [AvaloniaTheory]
    [InlineData(false, false)] // the first time: this holds without #9235's change
    [InlineData(true, false)]
    [InlineData(true, true)]   // with the add-in's window in another document area than the code in use
    public async Task Registering_a_window_leaves_the_keyboard_and_the_document_in_use(bool again, bool twoAreas)
    {
        await using var ide = new Shown();
        ide.Editors.EditCode(ide.Two);
        await Settle();
        var first = again ? ide.Register() : null;   // beside Form2's code
        await Settle();
        ide.Editors.EditCode(ide.One);
        await Settle();
        if (twoAreas)
        {
            // Form1's tab is dropped on the left edge of the document area.
            var tab = ide.Documents.ActiveTab!;
            var made = ide.Split([tab], DockOperation.Left);
            ide.Factory.SetActiveDockable(tab);
            ide.Factory.SetFocusedDockable(made, tab);
            await Settle();
        }
        first?.Dispose();
        await Settle();
        ide.Editors.EditCode(ide.One);
        await Settle();
        var inUse = ide.Documents.ActiveTab!;
        ide.Code(inUse).ActiveTextArea.Focus().Should().BeTrue();

        using var handle = ide.Register();
        await Settle();

        ide.Documents.ActiveTab.Should().BeSameAs(inUse);
        ide.Code(inUse).IsKeyboardFocusWithin.Should().BeTrue();
    }

    public enum Place { BesideTheCode, AloneInAnotherArea, WithATabInAnotherArea, AtTheRight }

    /// <summary>Wherever somebody put it, it goes back there. The code's view is built again when an area or a pane goes or comes back.</summary>
    [AvaloniaTheory]
    [InlineData(Place.BesideTheCode)]
    [InlineData(Place.AloneInAnotherArea)]
    [InlineData(Place.WithATabInAnotherArea)]
    [InlineData(Place.AtTheRight)]
    public async Task Coming_and_going_it_leaves_the_keyboard_in_the_code_and_comes_back_to_its_place(Place place)
    {
        await using var ide = new Shown();
        ide.Editors.EditCode(ide.One);
        await Settle();
        var code = ide.Documents.AllTabs.Single();
        var first = ide.Register();
        using var other = place == Place.WithATabInAnotherArea ? ide.Register("other") : null;
        await Settle();
        ide.Put(place, ide.Documents.AllTabs.Except([code]).ToArray());
        await Settle();
        var home = Path(ide.Window());
        ide.Factory.FocusDockable((IDock)code.Owner!, code);
        await Settle();
        ide.Code(code).IsKeyboardFocusWithin.Should().BeTrue();

        using var all = new AssertionScope();
        first.Dispose();
        await Settle();
        ide.Code(code).IsKeyboardFocusWithin.Should().BeTrue("nobody took the window from the code when it went");
        ide.Documents.ActiveTab.Should().BeSameAs(code);

        ide.Code(code).ActiveTextArea.Focus();
        using var again = ide.Register();
        await Settle();
        ide.Code(code).IsKeyboardFocusWithin.Should().BeTrue("nobody asked to see the window when it came back");
        ide.Documents.ActiveTab.Should().BeSameAs(code);
        Path(ide.Window()).Should().Equal(home);

        again.Show();
        await Settle();
        ide.Documents.AllTabs.Contains(ide.Window()).Should().Be(place != Place.AtTheRight);
        ide.View.GetVisualDescendants().OfType<AddinToolWindowView>().Single(view => view.IsEffectivelyVisible && view.DataContext == ide.Window())
            .IsKeyboardFocusWithin.Should().Be(place != Place.AtTheRight);
    }

    /// <summary>What's typed into the Properties window doesn't end up in the code because an add-in's window came or went.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Another_pane_with_the_keyboard_keeps_it_too(bool comesBack)
    {
        await using var ide = new Shown();
        ide.Editors.EditForm(ide.One);
        await Settle();
        var code = ide.Documents.AllTabs.Single();
        var first = ide.Register();
        await Settle();
        ide.Put(Place.AloneInAnotherArea, [ide.Window()]);
        await Settle();
        if (comesBack) first.Dispose();
        ide.Factory.FocusDockable((IDock)code.Owner!, code);
        await Settle();
        ide.Factory.FocusDockable((IDock)ide.Root.Properties.Owner!, ide.Root.Properties);
        await Settle();
        ide.HasKeyboard(ide.Root.Properties).Should().BeTrue();

        using var again = comesBack ? ide.Register() : null;
        if (!comesBack) first.Dispose();
        await Settle();

        ide.HasKeyboard(ide.Root.Properties).Should().BeTrue();
        ide.Documents.ActiveTab.Should().BeSameAs(code);
    }

    /// <summary>With another window in front, such as another program's, nothing here has the keyboard. The pane that had it gets it when this one is in
    /// front again.</summary>
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task While_another_window_is_in_front_it_waits(bool comesBack, bool immediate)
    {
        await using var ide = new Shown();
        ide.Editors.EditCode(ide.One);
        await Settle();
        var code = ide.Documents.AllTabs.Single();
        ide.Root.SetToolWindowVisible("Immediate", true).Error.Should().BeNull();
        var first = ide.Register();
        await Settle();
        ide.Put(Place.AloneInAnotherArea, [ide.Window()]);
        await Settle();
        if (comesBack) first.Dispose();
        IDockable pane = immediate ? ide.Root.Immediate : code;
        ide.Factory.FocusDockable((IDock)pane.Owner!, pane);
        await Settle();
        ide.HasKeyboard(pane).Should().BeTrue();
        var window = (Window)TopLevel.GetTopLevel(ide.View)!;
        WindowActivationTests.Leave(window);
        await Settle();

        using var again = comesBack ? ide.Register() : null;
        if (!comesBack) first.Dispose();
        await Settle();
        window.IsActive.Should().BeFalse();

        window.Activate();
        await Settle();
        ide.HasKeyboard(pane).Should().BeTrue();
    }

    /// <summary>When the window that goes has the keyboard itself, the tab in front gets it, and not nobody. If somebody is in another program just then,
    /// it gets it when they come back.</summary>
    [AvaloniaTheory]
    [InlineData(Place.BesideTheCode, false)]
    [InlineData(Place.AloneInAnotherArea, false)]
    [InlineData(Place.BesideTheCode, true)]
    [InlineData(Place.AloneInAnotherArea, true)]
    public async Task When_the_window_with_the_keyboard_goes_the_tab_in_front_gets_it(Place place, bool away)
    {
        await using var ide = new Shown();
        ide.Editors.EditCode(ide.One);
        await Settle();
        var code = ide.Documents.AllTabs.Single();
        var window = ide.Register();
        await Settle();
        ide.Put(place, [ide.Window()]);
        window.Show();
        await Settle();
        ide.HasKeyboard(ide.Window()).Should().BeTrue();
        var main = (Window)TopLevel.GetTopLevel(ide.View)!;
        if (away) WindowActivationTests.Leave(main);

        window.Dispose();
        await Settle();
        if (away) main.Activate();
        await Settle();

        ide.Code(code).IsKeyboardFocusWithin.Should().BeTrue();
    }

    /// <summary>Somebody who asks at the same moment gets the keyboard: the add-in with Show, or a file that's just being opened.</summary>
    [AvaloniaTheory]
    [InlineData(Place.BesideTheCode, true)]
    [InlineData(Place.AloneInAnotherArea, true)]
    [InlineData(Place.BesideTheCode, false)]
    [InlineData(Place.AloneInAnotherArea, false)]
    public async Task Whoever_asks_for_the_keyboard_at_the_same_time_gets_it(Place place, bool shows)
    {
        await using var ide = new Shown();
        ide.Editors.EditForm(ide.One);
        await Settle();
        var first = ide.Register();
        await Settle();
        ide.Put(place, [ide.Window()]);
        await Settle();
        first.Dispose();
        await Settle();
        ide.Factory.FocusDockable((IDock)ide.Root.Properties.Owner!, ide.Root.Properties);
        await Settle();
        ide.HasKeyboard(ide.Root.Properties).Should().BeTrue();

        if (!shows) ide.Editors.EditCode(ide.Two);
        using var again = ide.Register();
        if (shows) again.Show();
        await Settle();

        if (shows) ide.HasKeyboard(ide.Window()).Should().BeTrue();
        else ide.Code(ide.Documents.ActiveTab!).IsKeyboardFocusWithin.Should().BeTrue();
    }

    /// <summary>A file that's just being opened gets the keyboard once its tab is there, and that can take longer than the add-in.</summary>
    [AvaloniaTheory]
    [InlineData(Place.BesideTheCode)]
    [InlineData(Place.AloneInAnotherArea)]
    public async Task A_file_that_is_shown_only_later_still_gets_the_keyboard(Place place)
    {
        await using var ide = new Shown();
        ide.Editors.EditForm(ide.One);
        await Settle();
        var first = ide.Register();
        await Settle();
        ide.Put(place, [ide.Window()]);
        await Settle();
        first.Dispose();
        await Settle();
        ide.Root.SetToolWindowVisible("Immediate", true).Error.Should().BeNull();
        await Settle();
        ide.Factory.FocusDockable((IDock)ide.Root.Immediate.Owner!, ide.Root.Immediate);
        await Settle();
        ide.HasKeyboard(ide.Root.Immediate).Should().BeTrue();

        ide.Editors.EditCode(ide.Two);
        ide.HasKeyboard(ide.Root.Immediate).Should().BeTrue("the file's tab isn't laid out yet");
        using var again = ide.Register();
        ide.View.IsVisible = false;
        await Settle();
        ide.View.IsVisible = true;
        await Settle();

        ide.Code(ide.Documents.ActiveTab!).IsKeyboardFocusWithin.Should().BeTrue();
    }

    // Where it is, from the main window down, without the splitters.
    private static int[] Path(IDockable tool)
    {
        var path = new List<int>();
        for (var at = tool; at.Owner is IDock { VisibleDockables: { } there } owner; at = owner)
            path.Insert(0, there.Where(d => d is not IProportionalDockSplitter).ToList().IndexOf(at));
        return [.. path];
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 3; i++)
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }

    /// <summary>The real main window with a project of two forms, and a host as an add-in is given one.</summary>
    private sealed class Shown : IAsyncDisposable
    {
        private readonly LayoutSaveRedirect layouts = new();
        private readonly RealComposition owned = new();
        private readonly Window window;
        private readonly AddinToolWindowService windows;
        private readonly AddinOwnedHost host;

        public Shown()
        {
            Root = layouts.Root(owned);
            Root.ResetWindowLayout();
            window = ToolbarAutomationNameTests.ShowMainView();
            View = (MainView)window.Content!;
            View.DataTemplates.Add(new ViewLocator());
            View.DataContext = Root;
            var project = new ProjectDefinition(VBProjectType.EXE, "P");
            (One, Two) = (new FormDefinition(project, FormComponentClass.Instance, "Form1"), new FormDefinition(project, FormComponentClass.Instance, "Form2"));
            project.AddForm(One);
            project.AddForm(Two);
            owned.Composition.ProjectManager.AddProject(project);
            windows = (AddinToolWindowService)owned.Composition.HexIdeHost.ToolWindows;
            var probe = new AddinOrigin("probe", "Probe");
            host = new AddinOwnedHost(owned.Composition.HexIdeHost, windows.ForOwner(probe), probe);
        }

        public MainViewViewModel Root { get; }
        public MainView View { get; }
        public FormDefinition One { get; }
        public FormDefinition Two { get; }
        public MainViewViewModel.DockFactory Factory => (MainViewViewModel.DockFactory)Root.Layout.Factory!;
        public IDocumentDockService Documents => owned.Composition.DocumentDockService;
        public IEditorService Editors => owned.Composition.EditorService;

        public IToolWindowHandle Register(string id = "designer") =>
            host.ToolWindows.Register(id, new AddinTitle(id), null, () => new Border(), ToolWindowPlace.Documents);

        public AddinToolWindowViewModel Window(string id = "designer") => windows.Tools.Single(tool => tool.WindowId == id);

        public CodeEditorView Code(IDockable tab) =>
            View.GetVisualDescendants().OfType<CodeEditorView>().Single(view => ReferenceEquals(view.DataContext, tab) && view.IsEffectivelyVisible);

        public bool HasKeyboard(IDockable pane) =>
            View.GetVisualDescendants().OfType<UserControl>().Any(view => ReferenceEquals(view.DataContext, pane) && view.IsKeyboardFocusWithin);

        /// <summary>As if the tabs were dragged to an edge of the document area.</summary>
        public IDocumentDock Split(IDockable[] tabs, DockOperation side)
        {
            var from = (IDocumentDock)tabs[0].Owner!;
            var made = Factory.CreateDocumentDock();
            made.VisibleDockables = Factory.CreateList<IDockable>();
            foreach (var tab in tabs) Factory.MoveDockable(from, made, tab, null);
            Factory.SplitToDock(from, made, side);
            return made;
        }

        public void Put(Place place, IDockable[] tools)
        {
            if (place is Place.AloneInAnotherArea or Place.WithATabInAnotherArea) Split(tools, DockOperation.Right);
            if (place != Place.AtTheRight) return;
            var pane = Factory.CreateToolDock();
            pane.VisibleDockables = Factory.CreateList<IDockable>();
            Factory.MoveDockable((IDock)tools[0].Owner!, pane, tools[0], null);
            Factory.SplitToDock(Factory.RightDock!.VisibleDockables!.OfType<IToolDock>().First(), pane, DockOperation.Bottom);
        }

        public async ValueTask DisposeAsync()
        {
            owned.Composition.ProjectManager.UnloadAllProjects();
            window.Close();
            await owned.DisposeAsync();
            layouts.Dispose();
        }
    }
}
