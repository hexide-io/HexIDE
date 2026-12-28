using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Headless;
using System.Linq;
using System.Text.Json;
using Dock.Model.Core;
using Dock.Model.Controls;
using System.Runtime.CompilerServices;
using Dock.Model.Mvvm.Controls;
using HexIDE;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Tools.LanguageServers;
using HexIDE.Projects;
using HexIDE.Tools;
using HexIDE.Tools.ObjectBrowser;
using HexIDE.Tools.TranslationEditor;
using HexIDE.VisualDesigner;
using HexIDE.Conversations;
using HexIDE.Tools.ProtocolInspector;

namespace HexIDE.Tests.ViewModels;

public class DockFactoryTests
{
    private static LayoutManifest RoundTripManifest(LayoutManifest manifest) =>
        ReadManifest(LayoutManifestJson.Serialize(manifest));

    private static LayoutManifest ReadManifest(string json)
    {
        var manifest = LayoutManifestJson.Deserialize(json);
        if (manifest == null)
        {
            string? error = null;
            try
            {
                // LayoutManifestJson's own options, to recover the exception its corrupt-file fallback hides.
                JsonSerializer.Deserialize<LayoutManifest>(json, LayoutManifestJson.Options);
            }
            catch (JsonException exception)
            {
                error = exception.ToString();
            }
            manifest.Should().NotBeNull("manifest JSON must round-trip. JSON: {0}; reader exception: {1}",
                json, error ?? "no JsonException was thrown");
        }
        return manifest!;
    }

    [Fact]
    public void ReadManifest_UnreadableManifest_ReportsJsonAndUnderlyingException()
    {
        var json = LayoutManifestJson.Serialize(LayoutManifest.Default)
            .Replace("\"left\"", "\"unknownRegion\"", StringComparison.Ordinal);

        Action read = () => ReadManifest(json);

        var failure = read.Should().Throw<Exception>().Which;
        failure.Message.Should().Contain(json);
        failure.Message.Should().Contain(nameof(JsonException));
        failure.Message.Should().Contain("$.tools[0].region");
    }

    internal static (MainViewViewModel.DockFactory factory, ImmediateToolViewModel immediate) CreateFactory(LayoutManifest? manifest = null, ToolBoxToolViewModel? toolbox = null, ILocalizationService? localization = null)
    {
        var (factory, tools) = CreateFactoryWithTools(manifest, toolbox, localization);
        return (factory, (ImmediateToolViewModel)tools["immediate"]);
    }

    private static (MainViewViewModel.DockFactory Factory, Dictionary<string, Tool> Bottom) CreateFactoryWithTools(LayoutManifest? manifest = null, ToolBoxToolViewModel? toolbox = null, ILocalizationService? localization = null)
    {
        var docDock = Substitute.For<IDocumentDockService>();
        var eventBus = Substitute.For<IEventBus>();
        var windowManager = Substitute.For<IWindowManager>();
        var projectManager = Substitute.For<IProjectManager>();
        var projectService = Substitute.For<IProjectService>();
        var editorService = Substitute.For<IEditorService>();
        var loc = localization ?? Substitute.For<ILocalizationService>();
        if (localization == null) loc.ActiveLanguage.Returns("en");

        // ToolBoxToolViewModel loads Avalonia bitmaps in its ctor; bypass since the tree never renders.
        var toolBox = toolbox ?? (ToolBoxToolViewModel)RuntimeHelpers.GetUninitializedObject(typeof(ToolBoxToolViewModel));
        var properties = new PropertiesToolViewModel(docDock, eventBus, windowManager, loc);
        var formLayout = new FormLayoutToolViewModel(docDock, eventBus, loc);
        var immediate = new ImmediateToolViewModel(loc, Substitute.For<HexIDE.Runtime.Debugging.IDebugController>());
        var locals = new LocalsToolViewModel(loc, Substitute.For<HexIDE.Runtime.Debugging.IDebugController>());
        var watches = new WatchesToolViewModel(loc, new HexIDE.Debugging.WatchService(), Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(), Substitute.For<HexIDE.IDE.IWindowManager>());
        var callStack = new CallStackToolViewModel(loc, Substitute.For<HexIDE.Runtime.Debugging.IDebugController>());
        var projectExplorer = new ProjectToolViewModel(new HexIDE.Debugging.RunScope(), projectManager, eventBus, projectService, editorService, loc);
        var colorPalette = new ColorPaletteToolViewModel(docDock, loc);
        var objectBrowser = new ObjectBrowserToolViewModel(projectManager, Substitute.For<ILspClient>(),
            editorService, Substitute.For<IComponentRegistry>(), Substitute.For<ITypeLibraryService>(),
            Substitute.For<IFocusedProjectUtil>(), loc,
            Substitute.For<ILanguageConnectionRegistry>());
        var translationEditor = new TranslationEditorViewModel(loc, Substitute.For<IUserTranslationsService>(), windowManager);

        // A missing manifest makes the factory build the default layout.
        var wss = Substitute.For<IWindowStateService>();
        wss.LoadLayoutManifest().Returns(manifest);

        // A registry with nothing attached: the view model reads Connections and
        // ConfigurationProblems in its constructor.
        var lsRegistry = Substitute.For<ILanguageConnectionRegistry>();
        lsRegistry.Connections.Returns([]);
        lsRegistry.ConfigurationProblems.Returns([]);
        var languageServers = new LanguageServersToolViewModel(
            lsRegistry, loc, new ConversationLog(), Substitute.For<IEventBus>(),
            new HexIDE.Redaction.Pseudonymiser());
        var protocolInspector = new ProtocolInspectorToolViewModel(
            new ConversationLog(), loc, new HexIDE.Redaction.Pseudonymiser(), Substitute.For<IWindowManager>());

        var factory = new MainViewViewModel.DockFactory(
            toolBox, projectExplorer, properties, formLayout,
            immediate, locals, watches, callStack, colorPalette, objectBrowser, translationEditor,
            languageServers, protocolInspector, wss, new DockFactoryReference(), new HexIDE.Tools.OutlineToolViewModel(
                Substitute.For<HexIDE.Localization.ILocalizationService>(), Substitute.For<IDocumentDockService>()), loc);
        return (factory, new() { ["immediate"] = immediate, ["locals"] = locals, ["watches"] = watches, ["callStack"] = callStack });
    }

    [Fact]
    public void Every_builtin_and_addin_uses_its_saved_layout_key_for_automation()
    {
        var (factory, _) = CreateFactory();
        var root = factory.CreateLayout();
        var tools = (System.Collections.Generic.Dictionary<string, IDockable>)typeof(MainViewViewModel.DockFactory)
            .GetField("toolsByKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(factory)!;
        var automation = typeof(MainViewViewModel).Assembly.GetType("HexIDE.Automation.ToolAutomation");
        automation.Should().NotBeNull();
        var keyOf = automation!.GetMethod("KeyOf")!;
        tools.Should().HaveCount(14);
        foreach (var (key, tool) in tools)
            keyOf.Invoke(null, [tool]).Should().Be(key);

        var first = new HexIDE.Addins.AddinToolWindowViewModel("inspector", "Inspector", () => new object(), "sample");
        factory.RegisterAddinTool(root, first);
        keyOf.Invoke(null, [first]).Should().Be("addin:" + first.Id);
        var (restarted, _) = CreateFactory();
        var again = new HexIDE.Addins.AddinToolWindowViewModel("inspector", "Prüfer", () => new object(), "sample");
        restarted.RegisterAddinTool(restarted.CreateLayout(), again);
        keyOf.Invoke(null, [again]).Should().Be(keyOf.Invoke(null, [first]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EmptyDocumentContentUsesActiveLanguage(bool frameworkCreated)
    {
        var loc = Substitute.For<ILocalizationService>();
        loc.GetString("Str.Dock.NoDocumentsOpen").Returns("Keine Dokumente geöffnet");
        var (factory, _) = CreateFactory(localization: loc);
        factory.CreateLayout();
        var dock = frameworkCreated ? factory.CreateDocumentDock() : factory.DocumentDock!;

        dock.EmptyContent.Should().Be("Keine Dokumente geöffnet");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EmptyDocumentContentFollowsLanguageSwitch(bool frameworkCreated)
    {
        var loc = Substitute.For<ILocalizationService>();
        loc.GetString("Str.Dock.NoDocumentsOpen").Returns("No documents open");
        var (factory, _) = CreateFactory(localization: loc);
        var root = factory.CreateLayout();
        var dock = frameworkCreated ? factory.CreateDocumentDock() : factory.DocumentDock!;
        // A split's new dock goes into the layout beside the first, as Dock's New Horizontal Document Dock puts it:
        // the switch reaches the docks in the layout, and one that has left it needs no text.
        if (frameworkCreated) factory.AddDockable(root, dock);

        loc.GetString("Str.Dock.NoDocumentsOpen").Returns("Keine Dokumente geöffnet");
        loc.LanguageChanged += Raise.Event<Action>();

        dock.EmptyContent.Should().Be("Keine Dokumente geöffnet");
    }

    [AvaloniaFact]
    public void EmptyDocumentContentIsBracketedInPseudo()
    {
        var loc = new LocalizationService();
        loc.Apply("en");
        var (factory, _) = CreateFactory(localization: loc);
        factory.CreateLayout();

        loc.Apply("pseudo");

        var text = factory.DocumentDock!.EmptyContent.Should().BeOfType<string>().Subject;
        text.Should().StartWith("⟦").And.EndWith("⟧");
    }

    [AvaloniaTheory]
    [InlineData(false, 649, false)]
    [InlineData(true, 649, false)]
    [InlineData(true, 380, false)]
    [InlineData(true, 380, true)]
    public void ResultsHeightSurvivesSavedLayout(bool savedStack, double windowHeight, bool collapsed)
    {
        Avalonia.Application.Current!.Styles.Add(new Avalonia.Themes.Simple.SimpleTheme());
        Avalonia.Application.Current.Styles.Add(new Dock.Avalonia.Themes.Simple.DockSimpleTheme());
        var (factory, immediate) = CreateFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        factory.PlaceTool(root, immediate, rightFallback: false);
        if (savedStack)
        {
            DockLayoutNode ToolNode(string key, double proportion) => new("tool", proportion,
                Dock.Model.Core.Orientation.Horizontal, Alignment.Bottom, null, [key], key, []);
            var original = factory.CaptureManifest(root);
            DockLayoutNode Stack(DockLayoutNode node) => node.Context == nameof(factory.MiddleDock)
                ? node with { Children = [new("document", collapsed ? 0 : 0.370, Dock.Model.Core.Orientation.Horizontal,
                    Alignment.Unset, null, [], null, []), ToolNode("immediate", collapsed ? 0.481 : 0.111),
                    ToolNode("locals", 0.144), ToolNode("callStack", 0.144), ToolNode("watches", 0.231)] }
                : node with { Children = node.Children.Select(Stack).ToArray() };
            var saved = original with
            {
                Tools = original.Tools.Select(t => t.Key is "locals" or "callStack" or "watches"
                    ? t with { Open = true } : t).ToArray(),
                Topology = Stack(original.Topology!)
            };
            (factory, immediate) = CreateFactory(RoundTripManifest(saved));
            root = factory.CreateLayout();
            factory.InitLayout(root);
        }
        var loc = new LocalizationService();
        loc.Apply("en");
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([]);
        var documents = Substitute.For<IDocumentDockService>();
        documents.OpenDocuments.Returns([]);
        var results = new FindReferencesToolViewModel(Substitute.For<ILspClient>(), Substitute.For<IEditorService>(),
            projects, documents, loc);
        var host = new Dock.Avalonia.Controls.DockControl { Layout = root };
        host.DataTemplates.Add(new Avalonia.Controls.Templates.FuncDataTemplate<FindReferencesToolViewModel>(
            (_, _) => new FindReferencesToolView()));
        var window = new Avalonia.Controls.Window { Content = host, Width = 1200, Height = windowHeight };
        window.SetRenderScaling(1.5);
        try
        {
            window.Show();
            LayoutWindow(window);
            if (collapsed)
            {
                factory.DocumentDock!.GetVisibleBounds(out _, out _, out _, out var loadedHeight);
                loadedHeight.Should().BeGreaterThanOrEqualTo(120);
            }
            var slot = (IToolDock)immediate.Owner!;
            factory.AddDockable(slot, results);
            slot.ActiveDockable = results;
            results.ShowLocations(Enumerable.Range(0, 12).Select(i => new HexIDE.Lsp.Messages.Location(
                "untitled:P/M.bas", new(new(i, 0), new(i, 1)))));
            for (var i = 0; i < 5; i++) LayoutWindow(window);
            var view = host.GetVisualDescendants().OfType<FindReferencesToolView>().Single();
            var list = (Avalonia.Controls.ListBox)view.Content!;
            var row = (Avalonia.Controls.ListBoxItem)list.ContainerFromIndex(0)!;
            factory.DocumentDock!.GetVisibleBounds(out _, out _, out _, out var documentHeight);
            documentHeight.Should().BeGreaterThanOrEqualTo(120);
            if (windowHeight == 649)
                list.GetVisualDescendants().OfType<Avalonia.Controls.ScrollViewer>().Single().Viewport.Height
                    .Should().BeGreaterThanOrEqualTo(6 * row.Bounds.Height, $"savedStack={savedStack}, list height={list.Bounds.Height} DIP");
            if (windowHeight == 380 && !collapsed)
            {
                documentHeight.Should().BeApproximately(120, 1);
                var viewport = list.GetVisualDescendants().OfType<Avalonia.Controls.ScrollViewer>().Single().Viewport.Height;
                viewport.Should().BeLessThan(6 * row.Bounds.Height);
            }
            var saved = RoundTripManifest(factory.CaptureManifest(root));
            System.Collections.Generic.IEnumerable<DockLayoutNode> Descendants(DockLayoutNode node) =>
                new[] { node }.Concat(node.Children.SelectMany(Descendants));
            Descendants(saved.Topology!).Single(n => n.Kind == "document").Proportion.Should().BeGreaterThan(0);

            // In the stacked layout each tool has a height of its own, and side by side the row has it.
            IDockable Tall(IDockable? home) => savedStack ? home! : home!.Owner!;
            saved.Tools.Single(t => t.Key == "immediate").Proportion.Should().Be(Tall(slot).Proportion);
            var (restored, restoredImmediate) = CreateFactory(saved);
            restored.InitLayout(restored.CreateLayout());
            Tall(restoredImmediate.Owner).Proportion.Should().Be(Tall(slot).Proportion);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CollapsedDocumentsAreNotSaved(bool debounced)
    {
        var (factory, _) = CreateFactory();
        var layout = factory.CreateLayout();
        factory.InitLayout(layout);
        factory.DocumentDock!.SetVisibleBounds(0, 0, 800, 0);
        var state = Substitute.For<IWindowStateService>();
        var vm = (MainViewViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewViewModel));
        void Set(string name, object value) => typeof(MainViewViewModel)
            .GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(vm, value);
        var project = TestHelpers.CreateProject();
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([project]);
        var editors = Substitute.For<IEditorService>();
        Set("projectManager", projects);
        Set("editorService", editors);
        Set("dockFactory", factory);
        Set("windowStateService", state);
        Set("_lastSavedLayoutJson", "previous valid layout");
        Set("_layoutSaveTimer", new Avalonia.Threading.DispatcherTimer());
        Set("_layout", layout);

        if (debounced)
            typeof(MainViewViewModel).GetMethod("FlushLayoutSaveDebounced",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(vm, null);
        else
            vm.SaveLayout();

        typeof(MainViewViewModel).GetField("_lastSavedLayoutJson",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(vm)
            .Should().Be("previous valid layout");
        state.DidNotReceive().SaveLayoutManifestJson(Arg.Any<string>());
        if (!debounced) editors.Received(1).SaveOpenDocuments(project);
        else editors.DidNotReceive().SaveOpenDocuments(Arg.Any<HexIDE.Runtime.ProjectElements.ProjectDefinition>());
    }

    [AvaloniaFact]
    public void ServerNavigationCanOpenAndReuseATabWithoutTakingFocus()
    {
        var (factory, _) = CreateFactory();
        factory.InitLayout(factory.CreateLayout());
        using var service = new DocumentDockService(new DockFactoryReference { Value = factory },
            Substitute.For<IEventBus>());
        using var first = new HexIDE.Forms.ViewModels.RelatedDocumentEditorViewModel(
            Substitute.For<ILspClient>(), Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(),
            Substitute.For<ISettingsService>(), editors: null);
        using var second = new HexIDE.Forms.ViewModels.RelatedDocumentEditorViewModel(
            Substitute.For<ILspClient>(), Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(),
            Substitute.For<ISettingsService>(), editors: null);
        service.OpenDocument(first);
        var focused = factory.DocumentDock!.FocusedDockable;

        service.OpenDocument(second, takeFocus: false);
        service.OpenDocuments.Should().Contain(second);
        factory.DocumentDock.ActiveDockable.Should().BeSameAs(first);
        factory.DocumentDock.FocusedDockable.Should().BeSameAs(focused);
        service.TryActivate<HexIDE.Forms.ViewModels.RelatedDocumentEditorViewModel>(vm => vm == second, false)
            .Should().BeTrue();
        factory.DocumentDock.ActiveDockable.Should().BeSameAs(first);

        service.TryActivate<HexIDE.Forms.ViewModels.RelatedDocumentEditorViewModel>(vm => vm == second, true)
            .Should().BeTrue();
        factory.DocumentDock.ActiveDockable.Should().BeSameAs(second);
    }

    [AvaloniaTheory]
    [InlineData("list")]
    [InlineData("close")]
    [InlineData("activate")]
    [InlineData("active")]
    public void TabServiceSeesFactorySplit(string operation)
    {
        var (factory, _) = CreateFactory();
        factory.InitLayout(factory.CreateLayout());
        using var service = new DocumentDockService(new DockFactoryReference { Value = factory },
            Substitute.For<IEventBus>());
        var original = factory.DocumentDock!;
        var first = new Document { Title = "First" };
        var moved = new Document { Title = "Moved" };
        factory.AddDockable(original, first);
        factory.AddDockable(original, moved);
        var split = factory.CreateDocumentDock();
        split.VisibleDockables = factory.CreateList<IDockable>();
        factory.MoveDockable(original, split, moved, null);
        factory.SplitToDock(original, split, DockOperation.Bottom);
        factory.SetFocusedDockable(original, first);
        original.ActiveDockable = first;
        split.ActiveDockable = moved;

        switch (operation)
        {
            case "list": service.AllTabs.Should().Equal(first, moved); break;
            case "close":
                service.TryCloseAny(t => t.Title == "Moved").Should().BeTrue();
                split.VisibleDockables.Should().BeEmpty();
                break;
            case "activate":
                service.TryActivateAny(t => t.Title == "Moved").Should().BeTrue();
                split.ActiveDockable.Should().BeSameAs(moved);
                break;
            case "active":
                factory.SetFocusedDockable(split, moved);
                service.ActiveTab.Should().BeSameAs(moved);
                break;
        }
    }

    private static void LayoutWindow(Avalonia.Controls.Window window)
    {
        var context = System.Threading.ExecutionContext.Capture();
        try
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
        finally { System.Threading.ExecutionContext.Restore(context!); }
    }

    [AvaloniaTheory]
    [InlineData("toolbox", false)]
    [InlineData("toolbox", true)]
    [InlineData("properties", false)]
    [InlineData("properties", true)]
    public void ReopenedTool_HasVisibleBoundsInItsLastColumn(string key, bool resized)
    {
        // #895: tree membership alone missed a pane that reopened with zero bounds. The bounds are the dock's, so the toolbox
        // needs no controls in it (#3663).
        Avalonia.Application.Current!.Styles.Add(new Avalonia.Themes.Simple.SimpleTheme());
        Avalonia.Application.Current.Styles.Add(new Dock.Avalonia.Themes.Simple.DockSimpleTheme());
        var toolbox = new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(),
            new ComponentRegistry(), Substitute.For<ILocalizationService>());
        var (factory, _) = CreateFactory(toolbox: toolbox);
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var main = (IDock)root.DefaultDockable!;
        var right = (IDock)main.VisibleDockables![4];
        var dock = key == "toolbox" ? (IToolDock)main.VisibleDockables[0]
            : right.VisibleDockables!.OfType<IToolDock>().Last();
        var tool = (Tool)dock.ActiveDockable!;
        factory.KeyOf(tool).Should().Be(key);
        if (resized)
        {
            main.VisibleDockables[0].Proportion = 0.19;
            right.Proportion = 0.31;
            dock.Proportion = key == "toolbox" ? 0.19 : 0.37;
        }
        var host = new Dock.Avalonia.Controls.DockControl { Layout = root };
        var window = new Avalonia.Controls.Window { Content = host, Width = 1000, Height = 700 };
        window.SetRenderScaling(1.5);
        try
        {
            window.Show();
            LayoutWindow(window);
            Rect Bounds()
            {
                var chrome = host.GetVisualDescendants().OfType<Dock.Avalonia.Controls.ToolChromeControl>()
                    .Single(c => ReferenceEquals(c.DataContext, tool.Owner));
                return new Rect(chrome.TranslatePoint(default, host)!.Value, chrome.Bounds.Size);
            }
            var before = Bounds();
            before.Width.Should().BeGreaterThan(0);
            before.Height.Should().BeGreaterThan(0);
            for (var cycle = 0; cycle < 3; cycle++)
            {
                factory.CloseDockable(tool);
                LayoutWindow(window);
                factory.CaptureManifest(root).Tools.Single(t => t.Key == key).Open.Should().BeFalse();
                factory.PlaceTool(root, tool, rightFallback: true);
                LayoutWindow(window);
                var after = Bounds();
                after.Width.Should().BeGreaterThan(0);
                after.Height.Should().BeGreaterThan(0);
                if (key == "toolbox")
                    after.Right.Should().BeLessThan(host.Bounds.Width / 2);
                else
                    after.Left.Should().BeGreaterThan(host.Bounds.Width / 2);
                after.X.Should().BeApproximately(before.X, 1);
                after.Y.Should().BeApproximately(before.Y, 1);
                after.Width.Should().BeApproximately(before.Width, 1);
                after.Height.Should().BeApproximately(before.Height, 1);
                factory.CaptureManifest(root).Tools.Single(t => t.Key == key).Region.Should()
                    .Be(key == "toolbox" ? DockRegion.Left : DockRegion.Right);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClosedLeftDock_RepeatedLayoutCyclesKeepItsWidth(bool restart)
    {
        Avalonia.Application.Current!.Styles.Add(new Avalonia.Themes.Simple.SimpleTheme());
        Avalonia.Application.Current.Styles.Add(new Dock.Avalonia.Themes.Simple.DockSimpleTheme());
        var (factory, _) = CreateFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var main = (IDock)root.DefaultDockable!;
        var left = (IToolDock)main.VisibleDockables![0];
        var tool = (Tool)left.VisibleDockables![0];
        tool.CanClose = true;
        left.Proportion = 0.14;
        var host = new Dock.Avalonia.Controls.DockControl { Layout = root };
        var window = new Avalonia.Controls.Window { Content = host, Width = 1000, Height = 700 };
        window.Show();
        try
        {
            LayoutWindow(window);
            double Width() => host.GetVisualDescendants().OfType<Dock.Avalonia.Controls.ToolChromeControl>()
                .Single(c => ReferenceEquals(c.DataContext, tool.Owner)).Bounds.Width;
            var expected = Width();
            expected.Should().BeGreaterThan(0);
            for (var cycle = 0; cycle < 4; cycle++)
            {
                factory.CloseDockable(tool);
                factory.CaptureManifest(root).Tools.Single(t => t.Key == "toolbox").Open.Should().BeFalse();
                LayoutWindow(window);
                if (restart)
                {
                    var saved = factory.CaptureManifest(root);
                    (factory, _) = CreateFactory(RoundTripManifest(saved),
                        (ToolBoxToolViewModel)tool);
                    root = factory.CreateLayout();
                    factory.InitLayout(root);
                    host.Layout = root;
                    LayoutWindow(window);
                }
                factory.PlaceTool(root, tool, rightFallback: false);
                LayoutWindow(window);
                Width().Should().BeApproximately(expected, 0.01);
            }
        }
        finally { window.Close(); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ClosedSplitMember_ReturnsToItsOwnDock(bool addin, bool closeContainer)
    {
        var (factory, immediate) = CreateFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        Tool tool = immediate;
        if (addin)
        {
            var extra = new HexIDE.Addins.AddinToolWindowViewModel("sample", "Sample", () => new object());
            factory.RegisterAddinTool(root, extra);
            tool = extra;
        }
        (tool.Owner as IDock)?.VisibleDockables?.Remove(tool);
        var main = (IDock)root.DefaultDockable!;
        var left = main.VisibleDockables![0];
        left.Proportion = 0.4;
        var dock = factory.CreateToolDock();
        dock.Proportion = 0.6;
        dock.VisibleDockables = factory.CreateList<IDockable>(tool);
        var split = new ProportionalDock
        {
            Proportion = 0.25,
            VisibleDockables = factory.CreateList(left, new ProportionalDockSplitter(), dock),
        };
        main.VisibleDockables[0] = split;
        factory.InitLayout(root);
        for (var cycle = 0; cycle < 3; cycle++)
        {
            factory.CloseDockable(closeContainer ? dock : tool);
            factory.PlaceTool(root, tool, rightFallback: false);
            tool.Owner.Should().BeSameAs(dock);
            dock.ActiveDockable.Should().BeSameAs(tool);
            main.VisibleDockables[0].Should().BeSameAs(split);
            split.VisibleDockables.Should().Equal(left, split.VisibleDockables![1], dock);
            dock.Proportion.Should().Be(0.6);
            left.Proportion.Should().Be(0.4);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ClosedSplitMember_FileRoundTripRestoresItsOwnDock(bool addin, bool closeContainer)
    {
        var (factory, immediate) = CreateFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        Tool tool = immediate;
        if (addin)
        {
            tool = new HexIDE.Addins.AddinToolWindowViewModel("sample", "Sample", () => new object());
            factory.RegisterAddinTool(root, (HexIDE.Addins.AddinToolWindowViewModel)tool);
        }
        (tool.Owner as IDock)?.VisibleDockables?.Remove(tool);
        var main = (IDock)root.DefaultDockable!;
        var left = main.VisibleDockables![0];
        left.Proportion = 0.4;
        var dock = factory.CreateToolDock();
        dock.Proportion = 0.6;
        dock.VisibleDockables = factory.CreateList<IDockable>(tool);
        main.VisibleDockables[0] = new ProportionalDock
        {
            Proportion = 0.25,
            VisibleDockables = factory.CreateList(left, new ProportionalDockSplitter(), dock),
        };
        factory.InitLayout(root);
        factory.CloseDockable(closeContainer ? dock : tool);
        var file = System.IO.Path.Combine(AppContext.BaseDirectory, System.IO.Path.GetRandomFileName());
        try
        {
            // Two restarts include an eager save before the closed add-in registers.
            for (var restart = 0; restart < 2; restart++)
            {
                System.IO.File.WriteAllText(file, LayoutManifestJson.Serialize(factory.CaptureManifest(root)));
                (factory, immediate) = CreateFactory(ReadManifest(System.IO.File.ReadAllText(file)));
                root = factory.CreateLayout();
                factory.InitLayout(root);
                factory.CaptureManifest(root).Tools.Single(t => t.Key == (addin ? "addin:sample" : "immediate"))
                    .Open.Should().BeFalse();
            }
            tool = addin
                ? new HexIDE.Addins.AddinToolWindowViewModel("sample", "Sample", () => new object()) : immediate;
            if (addin)
                factory.RegisterAddinTool(root, (HexIDE.Addins.AddinToolWindowViewModel)tool);
            factory.PlaceTool(root, tool, rightFallback: false);
            var split = (IProportionalDock)((IDock)root.DefaultDockable!).VisibleDockables![0];
            split.Proportion.Should().Be(0.25);
            split.VisibleDockables.Should().HaveCount(3);
            split.VisibleDockables![0].Proportion.Should().Be(0.4);
            var restored = (IToolDock)split.VisibleDockables[2];
            restored.VisibleDockables.Should().Equal(tool);
            restored.ActiveDockable.Should().BeSameAs(tool);
            restored.Proportion.Should().Be(0.6);
        }
        finally { System.IO.File.Delete(file); }
    }

    [AvaloniaTheory]
    [InlineData(Dock.Model.Core.Orientation.Horizontal, false, false)]
    [InlineData(Dock.Model.Core.Orientation.Vertical, false, false)]
    [InlineData(Dock.Model.Core.Orientation.Horizontal, true, false)]
    [InlineData(Dock.Model.Core.Orientation.Vertical, true, false)]
    [InlineData(Dock.Model.Core.Orientation.Horizontal, false, true)]
    [InlineData(Dock.Model.Core.Orientation.Vertical, true, true)]
    public void SplitDocks_RoundTripPreservesTopologyTabsAndProportions(Dock.Model.Core.Orientation orientation, bool nested, bool addin)
    {
        var (factory, immediate) = CreateFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        Dock.Model.Mvvm.Controls.Tool splitTool = immediate;
        if (addin)
        {
            var tool = new HexIDE.Addins.AddinToolWindowViewModel("sample", "Sample", () => new object());
            factory.RegisterAddinTool(root, tool);
            ((Dock.Model.Controls.IToolDock)tool.Owner!).VisibleDockables!.Remove(tool);
            splitTool = tool;
        }
        var main = (Dock.Model.Controls.IProportionalDock)root.DefaultDockable!;
        var toolboxDock = (Dock.Model.Controls.IToolDock)main.VisibleDockables![0];
        toolboxDock.Proportion = 0.35;
        var right = (Dock.Model.Core.IDock)main.VisibleDockables![4];
        var projectDock = (Dock.Model.Controls.IToolDock)right.VisibleDockables![0];
        var project = projectDock.VisibleDockables![0];
        projectDock.VisibleDockables.Remove(project);
        toolboxDock.VisibleDockables!.Add(project);
        toolboxDock.ActiveDockable = project;
        var extra = factory.CreateToolDock();
        extra.Alignment = Dock.Model.Core.Alignment.Left;
        extra.Proportion = 0.65;
        extra.VisibleDockables = factory.CreateList<Dock.Model.Core.IDockable>(splitTool);
        extra.ActiveDockable = splitTool;
        var split = new Dock.Model.Mvvm.Controls.ProportionalDock
        {
            Orientation = orientation,
            Proportion = 0.28,
            VisibleDockables = factory.CreateList<Dock.Model.Core.IDockable>(toolboxDock,
                new Dock.Model.Mvvm.Controls.ProportionalDockSplitter(), extra),
        };
        if (nested)
        {
            extra.Proportion = 0.8;
            split.VisibleDockables![2] = new Dock.Model.Mvvm.Controls.ProportionalDock
            {
                Orientation = orientation == Dock.Model.Core.Orientation.Horizontal
                    ? Dock.Model.Core.Orientation.Vertical : Dock.Model.Core.Orientation.Horizontal,
                Proportion = 0.65,
                VisibleDockables = factory.CreateList<Dock.Model.Core.IDockable>(extra),
            };
        }
        main.VisibleDockables[0] = split;
        factory.InitLayout(root);
        var saved = RoundTripManifest(factory.CaptureManifest(root));
        var key = addin ? "addin:sample" : "immediate";
        saved.Tools.Single(t => t.Key == key).Open.Should().BeTrue();
        saved.Tools.Single(t => t.Key == key).Region.Should().Be(DockRegion.Left);

        var (restoredFactory, restoredImmediate) = CreateFactory(saved);
        var restoredRoot = restoredFactory.CreateLayout();
        restoredFactory.InitLayout(restoredRoot);

        Dock.Model.Mvvm.Controls.Tool restoredTool = restoredImmediate;
        if (addin)
        {
            // A save before add-in registration must retain its slot too.
            var pending = RoundTripManifest(restoredFactory.CaptureManifest(restoredRoot));
            (restoredFactory, _) = CreateFactory(pending);
            restoredRoot = restoredFactory.CreateLayout();
            restoredFactory.InitLayout(restoredRoot);
            // An empty late-registration slot can be collapsed by the first layout pass.
            var pendingMain = (IProportionalDock)restoredRoot.DefaultDockable!;
            var pendingSplit = (IProportionalDock)pendingMain.VisibleDockables![0];
            IDockable pendingSlot = pendingSplit.VisibleDockables![2];
            if (nested)
                pendingSlot = ((IProportionalDock)pendingSlot).VisibleDockables!.Single();
            pendingSlot.Proportion = 0;
            pendingSplit.Proportion = 0;
            var tool = new HexIDE.Addins.AddinToolWindowViewModel("sample", "Sample", () => new object());
            if (!nested)
            {
                Avalonia.Application.Current!.Styles.Add(new Avalonia.Themes.Simple.SimpleTheme());
                Avalonia.Application.Current.Styles.Add(new Dock.Avalonia.Themes.Simple.DockSimpleTheme());
                var host = new Dock.Avalonia.Controls.DockControl { Layout = restoredRoot };
                var window = new Avalonia.Controls.Window { Content = host, Width = 1000, Height = 700 };
                window.Show();
                try
                {
                    LayoutWindow(window);
                    restoredFactory.RegisterAddinTool(restoredRoot, tool);
                    LayoutWindow(window);
                    var chrome = host.GetVisualDescendants().OfType<Dock.Avalonia.Controls.ToolChromeControl>()
                        .Single(c => ReferenceEquals(c.DataContext, tool.Owner));
                    chrome.Bounds.Width.Should().BeGreaterThan(0);
                    chrome.Bounds.Height.Should().BeGreaterThan(0);
                }
                finally { window.Close(); }
            }
            else
                restoredFactory.RegisterAddinTool(restoredRoot, tool);
            restoredTool = tool;
        }
        var restoredMain = (Dock.Model.Controls.IProportionalDock)restoredRoot.DefaultDockable!;
        restoredMain.VisibleDockables![0].Should().BeAssignableTo<Dock.Model.Controls.IProportionalDock>();
        var restoredSplit = (Dock.Model.Controls.IProportionalDock)restoredMain.VisibleDockables[0];
        restoredSplit.Orientation.Should().Be(orientation);
        restoredSplit.Proportion.Should().Be(0.28);
        restoredSplit.VisibleDockables.Should().HaveCount(3);
        restoredSplit.VisibleDockables![0].Proportion.Should().Be(0.35);
        var restoredTabs = (Dock.Model.Controls.IToolDock)restoredSplit.VisibleDockables[0];
        restoredTabs.VisibleDockables!.Select(restoredFactory.KeyOf).Should().Equal("toolbox", "project");
        restoredFactory.KeyOf(restoredTabs.ActiveDockable!).Should().Be("project");
        restoredSplit.VisibleDockables[1].Should().BeOfType<Dock.Model.Mvvm.Controls.ProportionalDockSplitter>();
        restoredSplit.VisibleDockables[2].Proportion.Should().Be(0.65);
        var restoredExtra = restoredSplit.VisibleDockables[2];
        if (nested)
        {
            var inner = (Dock.Model.Controls.IProportionalDock)restoredExtra;
            inner.Orientation.Should().NotBe(orientation);
            restoredExtra = inner.VisibleDockables!.Single();
            restoredExtra.Proportion.Should().Be(0.8);
        }
        restoredTool.Owner.Should().BeSameAs(restoredExtra);
    }

    [Theory]
    [InlineData(DockRegion.Left, false, false)]
    [InlineData(DockRegion.Left, true, false)]
    [InlineData(DockRegion.Right, false, false)]
    [InlineData(DockRegion.Right, true, false)]
    [InlineData(DockRegion.Bottom, false, false)]
    [InlineData(DockRegion.Bottom, true, false)]
    [InlineData(DockRegion.Left, false, true)]
    [InlineData(DockRegion.Right, false, true)]
    [InlineData(DockRegion.Bottom, false, true)]
    public void ClosedTool_RetainsResizedProportion(DockRegion region, bool restart, bool closeContainer)
    {
        var (factory, immediate) = CreateFactory(LayoutManifest.Default with
        {
            Tools = LayoutManifest.Default.Tools.Select(t => t.Key == "immediate"
                ? t with { Open = true, Region = region }
                : t.Region == region ? t with { Open = false } : t).ToArray()
        });
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var dock = (Dock.Model.Controls.IToolDock)immediate.Owner!;
        // The bottom tools stand side by side in a row, and the row has their height (#8495).
        (region == DockRegion.Bottom ? (IDock)dock.Owner! : dock).Proportion = 0.42;

        factory.CloseDockable(closeContainer ? dock : immediate);
        var saved = RoundTripManifest(factory.CaptureManifest(root));
        saved.Tools.Single(t => t.Key == "immediate").Open.Should().BeFalse();
        if (restart)
        {
            (factory, immediate) = CreateFactory(saved);
            root = factory.CreateLayout();
            factory.InitLayout(root);
        }

        factory.PlaceTool(root, immediate, rightFallback: false);

        var restored = factory.CaptureManifest(root).Tools.Single(t => t.Key == "immediate");
        restored.Open.Should().BeTrue();
        restored.Region.Should().Be(region);
        restored.Proportion.Should().Be(0.42);
    }

    private static readonly string[] BottomTools = ["immediate", "locals", "watches", "callStack"];

    // Every bottom tool with the saved height, open or closed.
    private static LayoutManifest WithBottomTools(bool open) => LayoutManifest.Default with
    {
        Tools = LayoutManifest.Default.Tools.Select(t => BottomTools.Contains(t.Key) ? t with { Open = open, Proportion = 0.42 } : t).ToArray()
    };

    private static IDock MiddleOf(IRootDock root, MainViewViewModel.DockFactory factory) => (IDock)factory.DocumentDock!.Owner!;

    private static string?[] Keys(MainViewViewModel.DockFactory factory, IRootDock root, IDock row)
    {
        var node = Nodes(factory.CaptureManifest(root).Topology!).Single(n => n.Context == (string?)row.Context);
        return node.Children.Select(c => c.Tools.Single()).ToArray();
    }

    private static IEnumerable<DockLayoutNode> Nodes(DockLayoutNode node) => new[] { node }.Concat(node.Children.SelectMany(Nodes));

    // VB6 opens its debugger windows side by side under the code, each at the same height (measured, #8495).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BottomTools_StandSideBySideInOneRow(bool restart)
    {
        var (factory, _) = CreateFactory(WithBottomTools(open: true));
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        if (restart)
        {
            (factory, _) = CreateFactory(RoundTripManifest(factory.CaptureManifest(root)));
            root = factory.CreateLayout();
            factory.InitLayout(root);
        }

        var middle = MiddleOf(root, factory);
        middle.VisibleDockables!.OfType<IToolDock>().Should().BeEmpty("none stands under another");
        var row = middle.VisibleDockables!.OfType<IProportionalDock>().Should().ContainSingle().Subject;
        row.Orientation.Should().Be(Dock.Model.Core.Orientation.Horizontal);
        row.Proportion.Should().Be(0.42);
        Keys(factory, root, row).Should().Equal(BottomTools);
    }

    [Fact]
    public void BottomTools_OpenedOneByOne_JoinTheRowInTheirOrder()
    {
        var (factory, tools) = CreateFactoryWithTools(WithBottomTools(open: false));
        var root = factory.CreateLayout();
        factory.InitLayout(root);

        foreach (var key in new[] { "watches", "immediate", "callStack", "locals" })
            factory.PlaceTool(root, tools[key], rightFallback: false);

        var row = MiddleOf(root, factory).VisibleDockables!.OfType<IProportionalDock>().Should().ContainSingle().Subject;
        row.Proportion.Should().Be(0.42);
        Keys(factory, root, row).Should().Equal(BottomTools);

        foreach (var key in BottomTools)
            factory.CloseDockable(tools[key]);
        factory.CaptureManifest(root).Tools.Where(t => BottomTools.Contains(t.Key)).Should().OnlyContain(t => !t.Open && t.Proportion == 0.42);

        factory.PlaceTool(root, tools["locals"], rightFallback: false);
        MiddleOf(root, factory).VisibleDockables!.OfType<IProportionalDock>().Should().ContainSingle().Which.Proportion.Should().Be(0.42);
    }

    // A window's saved order is its index among the open ones, so with a restart after each the one opened first stayed in front.
    [Theory]
    [InlineData("callStack", "watches", "locals", "immediate")]
    [InlineData("watches", "immediate", "callStack", "locals")]
    public void BottomTools_OpenedWithARestartAfterEach_StandInTheirOrder(params string[] opened)
    {
        var manifest = WithBottomTools(open: false);
        foreach (var key in opened)
        {
            var (factory, tools) = CreateFactoryWithTools(manifest);
            var root = factory.CreateLayout();
            factory.InitLayout(root);
            factory.PlaceTool(root, tools[key], rightFallback: false);
            manifest = RoundTripManifest(factory.CaptureManifest(root));
        }

        var (last, _) = CreateFactoryWithTools(manifest);
        var layout = last.CreateLayout();
        last.InitLayout(layout);
        Keys(last, layout, MiddleOf(layout, last).VisibleDockables!.OfType<IProportionalDock>().Single()).Should().Equal(BottomTools);
    }

    // Two that somebody has stacked by hand stay stacked, and one alone becomes the row's first. A layout from before the row had its
    // tools stacked by default, so that one gets the row (version 2).
    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 3)]
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    [InlineData(3, 2)]
    [InlineData(3, 2, true)]
    public void BottomTools_StackedInASavedLayout(int open, int version, bool upwards = false)
    {
        var (factory, _) = CreateFactory(WithBottomTools(open: false));
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var original = factory.CaptureManifest(root);
        DockLayoutNode ToolNode(string key) => new("tool", 0.25, Dock.Model.Core.Orientation.Horizontal, Alignment.Bottom, null, [key], key, []);
        DockLayoutNode Stack(DockLayoutNode node) => node.Context == nameof(factory.MiddleDock)
            ? node with
            {
                Children = [new("document", 1 - 0.25 * open, Dock.Model.Core.Orientation.Horizontal, Alignment.Unset, null, [], null, []),
                    .. upwards ? BottomTools.Take(open).Reverse().Select(ToolNode) : BottomTools.Take(open).Select(ToolNode)]
            }
            : node with { Children = node.Children.Select(Stack).ToArray() };
        var saved = RoundTripManifest(original with
        {
            Version = version,
            Tools = original.Tools.Select(t => BottomTools.Take(open).Contains(t.Key) ? t with { Open = true } : t).ToArray(),
            Topology = Stack(original.Topology!)
        });
        var (later, tools) = CreateFactoryWithTools(saved);
        root = later.CreateLayout();
        later.InitLayout(root);

        later.PlaceTool(root, tools["callStack"], rightFallback: false);

        var middle = MiddleOf(root, later);
        if (open == 1 || version == 2)
        {
            middle.VisibleDockables!.OfType<IToolDock>().Should().BeEmpty();
            var row = middle.VisibleDockables!.OfType<IProportionalDock>().Should().ContainSingle().Subject;
            row.Proportion.Should().Be(open == 1 ? 0.25 : 0.3);
            Keys(later, root, row).Should().Equal([.. BottomTools.Take(open), "callStack"]);
        }
        else
        {
            middle.VisibleDockables!.OfType<IProportionalDock>().Should().BeEmpty();
            middle.VisibleDockables!.OfType<IToolDock>().Should().HaveCount(3);
        }
    }

    [Theory]
    [InlineData(DockRegion.Left)]
    [InlineData(DockRegion.Right)]
    [InlineData(DockRegion.Bottom)]
    [InlineData(DockRegion.Document)]
    public void CreateLayout_UnknownKey_PreservesKnownWindows(DockRegion region)
    {
        var json = LayoutManifestJson.Serialize(new LayoutManifest(LayoutManifest.CurrentVersion, 0.17, 0.29,
        [
            new("futureTool", true, region, 0, 0.2),
            new("properties", true, DockRegion.Left, 1, null),
            new("toolbox", true, DockRegion.Right, 2, 0.4),
            new("immediate", true, DockRegion.Bottom, 3, 0.6),
            new("objectBrowser", true, DockRegion.Document, 4, null),
        ]));
        var (factory, _) = CreateFactory(ReadManifest(json));

        var root = factory.CreateLayout();
        factory.InitLayout(root);

        var restored = factory.CaptureManifest(root);
        restored.LeftProportion.Should().Be(0.17);
        restored.RightProportion.Should().Be(0.29);
        foreach (var expected in ReadManifest(json).Tools.Where(t => t.Key != "futureTool"))
        {
            var actual = restored.Tools.Single(t => t.Key == expected.Key);
            actual.Open.Should().BeTrue();
            actual.Region.Should().Be(expected.Region);
            if (expected.Proportion is { } proportion)
                actual.Proportion.Should().Be(proportion);
        }
        restored.Tools.Should().NotContain(t => t.Key == "futureTool");
    }

    [Fact]
    public void CreateLayout_RepeatedUnknownKey_LogsOnce()
    {
        using var log = new HexIDE.Tests.Sidecar.CapturedLog();
        var (factory, _) = CreateFactory(new LayoutManifest(LayoutManifest.CurrentVersion, 0.1, 0.3,
        [
            new("futureTool", true, DockRegion.Left, 0, null),
            new("futureTool", true, DockRegion.Right, 0, null),
            new("futureClosedTool", false, DockRegion.Document, 0, null),
        ]));

        factory.CreateLayout();

        log.Messages.Where(m => m.Contains("futureTool")).Should().ContainSingle();
        log.Messages.Where(m => m.Contains("futureClosedTool")).Should().ContainSingle();
    }

    [Fact]
    public void CaptureManifest_DefaultLayout_HasExpectedOpenSetAndHomes()
    {
        var (factory, _) = CreateFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);

        var m = factory.CaptureManifest(root);

        m.Tools.Where(t => t.Open).Select(t => t.Key)
            .Should().BeEquivalentTo("toolbox", "project", "properties");
        m.Tools.Single(t => t.Key == "properties").Region.Should().Be(DockRegion.Right);
        m.Tools.Single(t => t.Key == "properties").Order.Should().Be(1);
        m.Tools.Single(t => t.Key == "immediate").Open.Should().BeFalse();
    }

    [Fact]
    public void ResetLayout_ClosesSavedOpenFormLayout()
    {
        var saved = LayoutManifest.Default with
        {
            Tools = LayoutManifest.Default.Tools.Select(t => t.Key == "formLayout"
                ? t with { Open = true } : t).ToArray()
        };
        var (factory, _) = CreateFactory(RoundTripManifest(saved));
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        factory.CaptureManifest(root).Tools.Single(t => t.Key == "formLayout").Open.Should().BeTrue();

        root = factory.ResetLayout(root);
        factory.InitLayout(root);

        factory.CaptureManifest(root).Tools.Single(t => t.Key == "formLayout").Should().Be(
            new ToolLayoutState("formLayout", false, DockRegion.Right, 2, null));
    }

    [Fact]
    public void PlaceTool_OpensToolInHomeRegion_AndIsCaptured()
    {
        var (factory, immediate) = CreateFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);

        factory.PlaceTool(root, immediate, rightFallback: false);

        var imm = factory.CaptureManifest(root).Tools.Single(t => t.Key == "immediate");
        imm.Open.Should().BeTrue();
        imm.Region.Should().Be(DockRegion.Bottom);
    }

    [Fact]
    public void PlaceTool_ReopensToolbox_InNonemptyLeftDock()
    {
        var (factory, _) = CreateFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var main = (IDock)root.DefaultDockable!;
        var original = main.VisibleDockables!.OfType<IToolDock>().Single(d => d.Alignment == Alignment.Left);
        var toolbox = (Dock.Model.Mvvm.Controls.Tool)original.ActiveDockable!;
        toolbox.CanClose = true;
        factory.CloseDockable(toolbox);
        main.VisibleDockables!.OfType<IToolDock>().Should().NotContain(d => d.Alignment == Alignment.Left);

        factory.PlaceTool(root, toolbox, rightFallback: false);

        var left = main.VisibleDockables!.OfType<IToolDock>().Single(d => d.Alignment == Alignment.Left);
        left.VisibleDockables.Should().ContainSingle().Which.Should().BeSameAs(toolbox);
        left.ActiveDockable.Should().BeSameAs(toolbox);
        left.Proportion.Should().BeGreaterThan(0);
        left.IsEmpty.Should().BeFalse();
        toolbox.Owner.Should().BeSameAs(left);
    }

    [Fact]
    public void CaptureManifest_AfterClosingAnOpenedTool_RecordsItClosed()
    {
        // Regression guard: a closed dockable keeps a stale Owner pointing at its old parent.
        // Capture must determine open/closed by searching DOWN from the live root, not via Owner.
        var (factory, immediate) = CreateFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        factory.PlaceTool(root, immediate, rightFallback: false);
        factory.CaptureManifest(root).Tools.Single(t => t.Key == "immediate").Open.Should().BeTrue();

        factory.CloseDockable(immediate);

        factory.CaptureManifest(root).Tools.Single(t => t.Key == "immediate").Open.Should().BeFalse();
    }
    [Fact]
    public void FullEditor_RemovesAllPanels_PreservesTheDocumentDockAndTabs()
    {
        var (factory, _) = CreateFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var documents = factory.DocumentDock!;
        var editor = new Dock.Model.Mvvm.Controls.Document { Id = "editor" };
        documents.VisibleDockables!.Add(editor);
        var browserLayout = LayoutManifest.Default with
        {
            Tools = LayoutManifest.Default.Tools.Select(t => t.Key == "objectBrowser" ? t with { Open = true } : t).ToArray(),
        };
        root = factory.ApplyLayout(browserLayout);
        factory.InitLayout(root);
        factory.InitDockable(editor, documents);
        var tools = new HexIDE.Addins.AddinToolWindowService();
        using var window = tools.Register("output", "Output", null, () => new object());
        factory.PlaceTool(root, tools.Tools.Single(), true);

        var saved = factory.CaptureManifest(root);
        var full = factory.ApplyLayout(LayoutManifest.FullEditor);
        factory.InitLayout(full);
        factory.CaptureManifest(full).Tools.Should().OnlyContain(t => !t.Open);
        factory.DocumentDock.Should().BeSameAs(documents);
        documents.VisibleDockables.Should().Contain(editor);
        documents.ActiveDockable.Should().BeSameAs(editor);

        var restored = factory.ApplyLayout(saved);
        factory.InitLayout(restored);
        factory.CaptureManifest(restored).Tools.Should().Equal(saved.Tools);
        documents.VisibleDockables.Should().Contain(editor);
    }

    [Theory]
    [InlineData(DockRegion.Left, true)]
    [InlineData(DockRegion.Right, true)]
    [InlineData(DockRegion.Bottom, true)]
    [InlineData(DockRegion.Document, true)]
    [InlineData(DockRegion.Left, false)]
    public void LegacyAddinKey_InTopology_RestoresAndDropsTheLegacyKey(DockRegion region, bool open)
    {
        const string key = "addin:addin:17:com.hexide.aichat:aiChat";
        var manifest = LayoutManifest.Default with
        {
            Tools = LayoutManifest.Default.Tools.Append(new ToolLayoutState(key, true, region, 1, 0.4)).ToArray(),
        };
        var (source, _) = CreateFactory(manifest);
        var original = source.CreateLayout();
        source.InitLayout(original);
        var tools = new HexIDE.Addins.AddinToolWindowService();
        using var handle = tools.ForOwner("com.hexide.aichat").Register("aiChat", "AI Chat", null, () => new object());
        var tool = tools.Tools.Single();
        source.RegisterAddinTool(original, tool);
        if (!open) source.CloseDockable(tool);
        var legacy = ReadManifest(LayoutManifestJson.Serialize(source.CaptureManifest(original))
            .Replace(key, "addin:aiChat", StringComparison.Ordinal));
        legacy.Topology.Should().NotBeNull();

        var (restored, _) = CreateFactory(legacy);
        var root = restored.CreateLayout();
        restored.InitLayout(root);
        var newTools = new HexIDE.Addins.AddinToolWindowService();
        using var replacement = newTools.ForOwner("com.hexide.aichat").Register("aiChat", "AI Chat", null, () => new object());
        restored.RegisterAddinTool(root, newTools.Tools.Single());
        restored.SkippedTools.Should().BeEmpty();
        var captured = restored.CaptureManifest(root);
        captured.Tools.Single(t => t.Key == key).Open.Should().Be(open);
        if (!open) restored.PlaceTool(root, newTools.Tools.Single(), true);
        captured = restored.CaptureManifest(root);
        captured.Tools.Single(t => t.Key == key).Region.Should().Be(region);
        LayoutManifestJson.Serialize(captured).Should().NotContain("\"addin:aiChat\"");
    }

    [Fact]
    public void RestoreAddinWindow_UsesToolKeys_AndDefersMissingWindow()
    {
        var manifest = LayoutManifestJson.Deserialize("""
            {"version":2,"leftProportion":0.1,"rightProportion":0.2,"tools":[
              {"key":"addin:addin:5:owner:output","open":true,"region":"bottom","order":0,"proportion":0.4},
              {"key":"addin:addin:6:absent:output","open":true,"region":"right","order":0}
            ]}
            """)!;
        var (factory, _) = CreateFactory(manifest);
        var tools = new HexIDE.Addins.AddinToolWindowService();
        using var first = tools.ForOwner("owner").Register("output", "Owner", null, () => new object());
        using var second = tools.ForOwner("other").Register("output", "Other", null, () => new object());

        var root = factory.CreateLayout();
        factory.InitLayout(root);
        foreach (var tool in tools.Tools) factory.RegisterAddinTool(root, tool);
        factory.CloseDockable(tools.Tools[1]);
        var captured = factory.CaptureManifest(root);
        captured.Tools.Single(t => t.Key == "addin:addin:5:owner:output").Should().Be(manifest.Tools[0]);
        captured.Tools.Single(t => t.Key == "addin:addin:5:other:output").Open.Should().BeFalse();
        factory.SkippedTools.Should().Equal(manifest.Tools[1]);
        captured.Tools.Should().Contain(manifest.Tools[1]);
    }

    [Fact]
    public void ProtocolInspector_IsIncludedInCapturedLayouts()
    {
        var (factory, _) = CreateFactory();
        var root = factory.CreateLayout();
        factory.CaptureManifest(root).Tools.Should().Contain(t => t.Key == "protocolInspector" && !t.Open);
    }

    [Theory]
    [InlineData(DockRegion.Left, "toolbox")]
    [InlineData(DockRegion.Document, "objectBrowser")]
    public void CaptureManifest_PreservesToolOrderWithinTabGroups(DockRegion region, string builtIn)
    {
        var manifest = LayoutManifest.Default with
        {
            Tools = new[]
            {
                new ToolLayoutState("addin:a", true, region, 2, null),
                new ToolLayoutState(builtIn, true, region, 1, null),
                new ToolLayoutState("addin:b", true, region, 0, null),
            },
        };
        var (factory, _) = CreateFactory(manifest);
        var tools = new HexIDE.Addins.AddinToolWindowService();
        using var a = tools.Register("a", "A", null, () => new object());
        using var b = tools.Register("b", "B", null, () => new object());
        var root = factory.CreateLayout();
        factory.InitLayout(root);

        foreach (var tool in tools.Tools) factory.RegisterAddinTool(root, tool);
        var captured = factory.CaptureManifest(root);
        captured.Tools.Single(t => t.Key == builtIn).Order.Should().Be(1);
        captured.Tools.Single(t => t.Key == "addin:a").Order.Should().Be(2);
        captured.Tools.Single(t => t.Key == "addin:b").Order.Should().Be(0);
        var restored = factory.ApplyLayout(captured);
        factory.InitLayout(restored);
        factory.CaptureManifest(restored).Tools.Should().Equal(captured.Tools);
    }


    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureManifest_LiveToolInUnrecognizedDock_RestoresOpenInHomeRegion(bool nested)
    {
        var (factory, immediate) = CreateFactory();
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        if (nested)
        {
            // A far-left drop wraps the previous main dock in another proportional dock.
            var main = root.DefaultDockable!;
            var wrapper = new ProportionalDock { VisibleDockables = factory.CreateList(main) };
            root.VisibleDockables = factory.CreateList<IDockable>(wrapper);
            root.DefaultDockable = wrapper;
            main.Owner = wrapper;
            wrapper.Owner = root;
        }
        else
        {
            var main = (IDock)root.DefaultDockable!;
            var dock = new ToolDock { VisibleDockables = factory.CreateList<IDockable>(immediate) };
            main.VisibleDockables!.Add(dock);
            dock.Owner = main;
            immediate.Owner = dock;
        }

        var key = nested ? "toolbox" : "immediate";
        var home = LayoutManifest.Default.Tools.Single(t => t.Key == key);
        var manifest = factory.CaptureManifest(root);
        manifest.Tools.Single(t => t.Key == key).Should().Be(home with { Open = true });

        var (restoredFactory, _) = CreateFactory(RoundTripManifest(manifest));
        var restoredRoot = restoredFactory.CreateLayout();
        restoredFactory.InitLayout(restoredRoot);
        restoredFactory.CaptureManifest(restoredRoot).Tools.Single(t => t.Key == key).Open.Should().BeTrue();
    }

    [Theory]
    [InlineData(DockRegion.Left)]
    [InlineData(DockRegion.Right)]
    [InlineData(DockRegion.Bottom)]
    public void AddinTool_LateRegistration_RestoresPlacement(DockRegion region)
    {
        var saved = new ToolLayoutState("addin:sample", true, region, region == DockRegion.Bottom ? 0 : 1, 0.42);
        var (factory, _) = CreateFactory(LayoutManifest.Default with
        {
            LeftProportion = 0.17,
            RightProportion = 0.27,
            Tools = LayoutManifest.Default.Tools.Select(t => region == DockRegion.Right
                && t.Region == region && t.Order >= saved.Order ? t with { Order = t.Order + 1 } : t)
                .Append(saved).ToArray()
        });
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var pending = factory.CaptureManifest(root);
        pending.Tools.Should().Contain(saved);
        pending.LeftProportion.Should().Be(0.17);
        pending.RightProportion.Should().Be(0.27);
        var tool = new HexIDE.Addins.AddinToolWindowViewModel("sample", "Sample", () => new object());

        factory.RegisterAddinTool(root, tool);

        tool.KeepSavedWidth.Should().BeTrue("a saved dock width must not be replaced by first-display sizing");
        var captured = factory.CaptureManifest(root).Tools.Single(t => t.Key == saved.Key);
        captured.Open.Should().BeTrue();
        captured.Region.Should().Be(region);
        captured.Order.Should().Be(saved.Order);
        if (region != DockRegion.Left)
            captured.Proportion.Should().Be(0.42);
    }

    [Fact]
    public void AddinTool_ClosedAtSave_StaysClosedUntilShown()
    {
        var saved = new ToolLayoutState("addin:sample", false, DockRegion.Bottom, 0, 0.42);
        var (factory, _) = CreateFactory(LayoutManifest.Default with
        {
            Tools = LayoutManifest.Default.Tools.Append(saved).ToArray()
        });
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var tool = new HexIDE.Addins.AddinToolWindowViewModel("sample", "Sample", () => new object());
        factory.RegisterAddinTool(root, tool);
        factory.CaptureManifest(root).Tools.Should().Contain(saved);

        factory.PlaceTool(root, tool, rightFallback: true);

        factory.CaptureManifest(root).Tools.Should().Contain(saved with { Open = true });
    }

    [Theory]
    [InlineData(DockRegion.Left)]
    [InlineData(DockRegion.Right)]
    [InlineData(DockRegion.Bottom)]
    public void AddinTool_Reset_ReturnsOpenToolsToDefaultRegion_AndKeepsClosedToolsClosed(DockRegion region)
    {
        var saved = new ToolLayoutState("addin:sample", true, region, 0, 0.42);
        var (factory, _) = CreateFactory(LayoutManifest.Default with
        {
            LeftProportion = 0.17,
            RightProportion = 0.27,
            Tools = LayoutManifest.Default.Tools.Append(saved).ToArray()
        });
        var root = factory.CreateLayout();
        factory.InitLayout(root);
        var tool = new HexIDE.Addins.AddinToolWindowViewModel("sample", "Sample", () => new object());
        var closed = new HexIDE.Addins.AddinToolWindowViewModel("closed", "Closed", () => new object());
        factory.RegisterAddinTool(root, tool);
        factory.RegisterAddinTool(root, closed);
        factory.CloseDockable(closed);

        root = factory.ResetLayout(root);
        factory.InitLayout(root);

        var manifest = factory.CaptureManifest(root);
        var reset = manifest.Tools.Single(t => t.Key == saved.Key);
        reset.Open.Should().BeTrue();
        reset.Region.Should().Be(DockRegion.Right);
        reset.Proportion.Should().NotBe(0.42);
        manifest.Tools.Single(t => t.Key == "addin:closed").Open.Should().BeFalse();
        manifest.LeftProportion.Should().Be(LayoutManifest.DefaultLeftProportion);
        manifest.RightProportion.Should().Be(LayoutManifest.DefaultRightProportion);
    }
}
