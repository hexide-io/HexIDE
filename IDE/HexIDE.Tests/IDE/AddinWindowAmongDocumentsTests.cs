using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Dock.Model.Controls;
using Dock.Model.Core;
using HexIDE.Addins;
using HexIDE.Forms.ViewModels;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.IDE;

/// <summary>An add-in's window whose place is among the documents (#8918), in the whole composed IDE and through the host an add-in is given.</summary>
public class AddinWindowAmongDocumentsTests : IdeCompositionTestBase
{
    private static readonly AddinOrigin Probe = new("probe", "Probe");

    private MainViewViewModel Ide => Composition.Root;
    private IDocumentDockService Documents => Composition.DocumentDockService;
    private AddinToolWindowService Windows => (AddinToolWindowService)Composition.HexIdeHost.ToolWindows;
    private IHexIdeHost Host => new AddinOwnedHost(Composition.HexIdeHost, Windows.ForOwner(Probe), Probe);

    private MainViewViewModel.DockFactory Factory => (MainViewViewModel.DockFactory)typeof(MainViewViewModel)
        .GetField("dockFactory", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Ide)!;

    private AddinToolWindowViewModel Window(string id) => Windows.Tools.Single(tool => tool.WindowId == id);

    private IToolWindowHandle Register(string id, ToolWindowPlace place = ToolWindowPlace.Documents)
    {
        _ = Ide;
        return Host.ToolWindows.Register(id, new AddinTitle(id), null, () => new Border(), place);
    }

    private CodeEditorViewModel OpenCode(string name)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P" + name);
        var module = new ModuleDefinition(project, name, ModuleKind.StandardModule);
        project.AddModule(module);
        _ = Ide;
        Composition.EditorService.EditCode(module);
        return Documents.OpenDocuments.OfType<CodeEditorViewModel>().Single(editor => editor.OpenDocument?.Module == module);
    }

    private void Unload(params CodeEditorViewModel[] editors)
    {
        foreach (var editor in editors)
            Composition.EventBus.Publish(new HexIDE.Events.ProjectUnloadedEvent(editor.OpenDocument!.Project));
    }

    [StandInProjectFormat]
    [AvaloniaFact]
    public void Registering_puts_it_behind_the_tab_in_front_and_showing_it_brings_it_forward()
    {
        var code = OpenCode("Module1");
        var keyboard = new List<IDockable>();
        Ide.KeyboardFocusRequested += (dockable, _) => keyboard.Add(dockable);

        using var one = Register("one");
        using var two = Register("two");

        Documents.AllTabs.Should().Equal(code, Window("one"), Window("two"));
        Documents.ActiveTab.Should().BeSameAs(code);
        Documents.ActiveDocument.Should().BeSameAs(code);
        keyboard.Should().BeEmpty();

        two.Show();
        Documents.ActiveTab.Should().BeSameAs(Window("two"));
        one.Show();
        Documents.ActiveTab.Should().BeSameAs(Window("one"));
        keyboard.Should().Equal(Window("two"), Window("one"));
        Unload(code);
    }

    [AvaloniaFact]
    public void With_no_document_open_it_is_in_front()
    {
        using var window = Register("designer");
        Documents.ActiveTab.Should().BeSameAs(Window("designer"));
        Documents.AllTabs.Should().ContainSingle();
    }

    [AvaloniaTheory]
    [InlineData(ToolWindowPlace.Side)]
    [InlineData((ToolWindowPlace)2)]
    [InlineData(null)]
    public void One_that_doesnt_ask_for_it_opens_at_the_right_as_ever(ToolWindowPlace? place)
    {
        _ = Ide;
        using var window = place is { } asked ? Register("panel", asked)
            : Host.ToolWindows.Register("panel", "panel", null, () => new Border());

        Documents.AllTabs.Should().BeEmpty();
        Window("panel").Owner.Should().BeAssignableTo<IToolDock>().Which.Owner!.Context.Should().Be("RightDock");
    }

    /// <summary>A host written before there were places: the interface's own body opens the window at the side.</summary>
    [AvaloniaFact]
    public void A_host_that_knows_no_places_is_asked_as_before()
    {
        var old = new OldHost();
        ((IToolWindowContributor)old).Register("id", new AddinTitle("Title"), null, () => new object(), ToolWindowPlace.Documents).Should().BeSameAs(old.Handle);
        old.Asked.Should().Be("id");
    }

    private sealed class OldHost : IToolWindowContributor
    {
        public IToolWindowHandle Handle { get; } = Substitute.For<IToolWindowHandle>();
        public string? Asked { get; private set; }
        public IToolWindowHandle Register(string id, string title, object? icon, Func<object> factory) => throw new InvalidOperationException();
        public IToolWindowHandle Register(string id, AddinTitle title, object? icon, Func<object> factory)
        {
            Asked = id;
            return Handle;
        }
    }

    [StandInProjectFormat]
    [AvaloniaFact]
    public void It_opens_in_the_area_in_use()
    {
        var (left, right) = (OpenCode("Module1"), OpenCode("Module2"));
        var first = (IDock)right.Owner!;
        var second = Factory.CreateDocumentDock();
        second.VisibleDockables = Factory.CreateList<IDockable>();
        Factory.MoveDockable(first, second, right, null);
        Factory.SplitToDock(first, second, DockOperation.Right);
        Factory.SetFocusedDockable(second, right);
        second.ActiveDockable = right;

        using var window = Register("designer");

        Window("designer").Owner.Should().BeSameAs(second).And.NotBeSameAs(left.Owner);
        Documents.ActiveTab.Should().BeSameAs(right);
        Unload(left, right);
    }

    [StandInProjectFormat]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Closed_and_shown_again_it_is_where_it_was(bool besideCode)
    {
        var code = besideCode ? OpenCode("Module1") : null;
        using var window = Register("designer");
        using var other = Register("other");
        var tool = Window("designer");
        var before = Documents.AllTabs.ToArray();

        Factory.CloseDockable(tool);
        Documents.AllTabs.Should().NotContain(tool);
        window.Show();

        Documents.AllTabs.Should().Equal(before);
        Documents.ActiveTab.Should().BeSameAs(tool);
        if (code is not null) Unload(code);
    }

    /// <summary>As the Object Browser's tab: it stays when a project closes, and "Close all tabs" closes it.</summary>
    [StandInProjectFormat]
    [AvaloniaFact]
    public void A_project_that_closes_leaves_it_and_closing_every_tab_closes_it()
    {
        var code = OpenCode("Module1");
        Ide.OpenObjectBrowserTool();
        using var window = Register("designer");

        Unload(code);
        Documents.AllTabs.Should().Equal(Ide.ObjectBrowser, Window("designer"));

        Factory.CloseAllDockables(Window("designer"));
        Documents.AllTabs.Should().BeEmpty();
        Documents.RecentlyClosed.Entries.Select(entry => entry.Identity).Should().BeEquivalentTo([(object)Ide.ObjectBrowser, Window("designer")]);
        window.Show();
        Documents.AllTabs.Should().Equal(Window("designer"));
    }

    [AvaloniaTheory]
    [InlineData(ToolWindowPlace.Documents, false)]
    [InlineData(ToolWindowPlace.Documents, true)]
    [InlineData(ToolWindowPlace.Side, false)]
    public void One_that_its_add_in_took_back_isnt_offered_again(ToolWindowPlace place, bool closedBefore)
    {
        var window = Register("designer", place);
        var tool = Window("designer");
        if (place == ToolWindowPlace.Side)
            Factory.MoveDockable((IDock)tool.Owner!, (IDock)Documents.FocusedArea!, tool, null);
        Documents.AllTabs.Should().Contain(tool);
        if (closedBefore) Factory.CloseDockable(tool);

        window.Dispose();

        Documents.AllTabs.Should().BeEmpty();
        Documents.RecentlyClosed.Entries.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(ToolWindowPlace.Documents)]
    [InlineData(ToolWindowPlace.Side)]
    public void A_layout_doesnt_bring_back_one_that_its_add_in_took_back(ToolWindowPlace place)
    {
        var window = Register("designer", place);
        var tool = Window("designer");
        var saved = Factory.CaptureManifest(Ide.Layout);
        window.Dispose();

        Factory.InitLayout(Factory.ApplyLayout(saved));

        Ide.IsToolInLayout(tool).Should().BeFalse();
        Everything(Factory.DocumentLayout!).Should().NotContain(tool);

        Factory.InitLayout(Factory.ResetLayout(Factory.DocumentLayout!));
        Everything(Factory.DocumentLayout!).Should().NotContain(tool);
        Factory.SkippedTools.Should().BeEmpty();
    }

    private static IEnumerable<IDockable> Everything(IDockable node) =>
        node is IDock { VisibleDockables: { } children } ? children.SelectMany(Everything).Prepend(node) : [node];
}
