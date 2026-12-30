using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm.Controls;
using HexIDE.Addins;
using HexIDE.IDE;

namespace HexIDE.Tests.ViewModels;

/// <summary>Where an add-in's window that asks for a place among the documents is after a restart, with whatever layout was saved (#8918).</summary>
public class AddinWindowLayoutTests
{
    private const string Key = "addin:designer";

    /// <summary>One start of HexIDE: a docking factory with a saved layout, and the add-ins' windows that register after it.</summary>
    private sealed class Start
    {
        public MainViewViewModel.DockFactory Factory { get; }
        public IRootDock Root { get; private set; }
        public IDocumentDock Documents => Factory.DocumentDock!;

        public Start(LayoutManifest? saved = null)
        {
            (Factory, _) = DockFactoryTests.CreateFactory(saved);
            Root = Factory.CreateLayout();
            Factory.InitLayout(Root);
        }

        public AddinToolWindowViewModel Register(string id = "designer", bool forDocuments = true)
        {
            var tool = new AddinToolWindowViewModel(id, id, () => new object()) { ForDocuments = forDocuments };
            Factory.RegisterAddinTool(Root, tool, Documents);
            return tool;
        }

        public Document OpenCode(string title = "Module1")
        {
            var code = new Document { Title = title };
            Factory.AddDockable(Documents, code);
            Documents.ActiveDockable = code;
            return code;
        }

        public void Show(Tool tool) => Factory.PlaceTool(Root, tool, rightFallback: true, Documents);

        public void Apply(LayoutManifest layout, IDockable? inFront = null) => Init(Factory.ApplyLayout(layout, inFront));
        public void Reset(IDockable? inFront = null) => Init(Factory.ResetLayout(Root, inFront));

        private void Init(IRootDock root)
        {
            Factory.InitLayout(root);
            Root = root;
        }

        /// <summary>What's written to the file and read at the next start.</summary>
        public LayoutManifest Save() => LayoutManifestJson.Deserialize(LayoutManifestJson.Serialize(Factory.CaptureManifest(Root)))!;

        public string? ColumnOf(IDockable tool) => (tool.Owner as IToolDock)?.Owner?.Context as string;
    }

    private static ToolLayoutState Saved(LayoutManifest layout, string key = Key) => layout.Tools.Single(tool => tool.Key == key);

    private static bool Holds(DockLayoutNode node, string key) => node.Tools.Contains(key) || node.Children.Any(child => Holds(child, key));

    /// <summary>What a HexIDE saved whose add-ins couldn't ask: the window at the right, among others there.</summary>
    private static LayoutManifest SavedBeforeItAsked(bool open = true)
    {
        var start = new Start();
        start.Register("above", forDocuments: false);
        var designer = start.Register(forDocuments: false);
        start.Register("below", forDocuments: false);
        if (!open) start.Factory.CloseDockable(designer);
        var saved = start.Save();
        Saved(saved).Should().Match<ToolLayoutState>(state => state.Open == open && state.Region == DockRegion.Right && !state.AskedForDocuments);
        Holds(saved.Topology!, Key).Should().BeTrue();
        return saved;
    }

    [Fact]
    public void A_window_saved_at_the_right_before_it_asked_moves_once()
    {
        var second = new Start(SavedBeforeItAsked());
        var code = second.OpenCode();
        var (above, designer, below) = (second.Register("above", false), second.Register(), second.Register("below", false));

        second.Documents.VisibleDockables.Should().Equal(code, designer);
        second.Documents.ActiveDockable.Should().BeSameAs(code);
        second.ColumnOf(above).Should().Be("RightDock");
        second.ColumnOf(below).Should().Be("RightDock");
        var saved = second.Save();
        Saved(saved).Should().Be(new ToolLayoutState(Key, true, DockRegion.Document, 0, null) { AskedForDocuments = true });
        Holds(saved.Topology!, "addin:above").Should().BeTrue();
        Holds(saved.Topology!, "addin:below").Should().BeTrue();

        // Whoever wants it at the right puts it back there, and it stays.
        second.Factory.MoveDockable(second.Documents, (IDock)above.Owner!, designer, null);
        var third = new Start(second.Save());
        third.OpenCode();
        third.Register("above", false);
        designer = third.Register();
        third.ColumnOf(designer).Should().Be("RightDock");
        Saved(third.Save()).Should().Match<ToolLayoutState>(state => state.Open && state.Region == DockRegion.Right && state.AskedForDocuments);
        third.Documents.VisibleDockables.Should().NotContain(designer);
    }

    [Fact]
    public void One_that_was_closed_stays_closed_and_moves_when_its_shown()
    {
        var second = new Start(SavedBeforeItAsked(open: false));
        var code = second.OpenCode();
        var designer = second.Register();
        second.Documents.VisibleDockables.Should().Equal(code);
        Saved(second.Save()).Should().Match<ToolLayoutState>(state => !state.Open && state.Region == DockRegion.Right && !state.AskedForDocuments);

        second.Show(designer);

        second.Documents.VisibleDockables.Should().Equal(code, designer);
        second.Documents.ActiveDockable.Should().BeSameAs(designer);
        Saved(second.Save()).Should().Be(new ToolLayoutState(Key, true, DockRegion.Document, 0, null) { AskedForDocuments = true });
    }

    /// <summary>Its add-in is asked about, or switched off, so nothing registers in that start. It moves at the next.</summary>
    [Fact]
    public void One_whose_add_in_didnt_start_moves_at_a_later_start()
    {
        var before = SavedBeforeItAsked();
        var second = new Start(before);
        second.Register("above", false);
        second.Register("below", false);
        Saved(second.Save()).Should().Be(Saved(before));

        var third = new Start(second.Save());
        third.Register();
        Saved(third.Save()).Region.Should().Be(DockRegion.Document);
    }

    /// <summary>And one that was withdrawn in the same start, after it had its place, has had it.</summary>
    [Fact]
    public void One_that_went_again_has_had_its_place()
    {
        var second = new Start(SavedBeforeItAsked());
        second.Factory.CloseDockable(second.Register());
        Saved(second.Save()).Should().Match<ToolLayoutState>(state => !state.Open && state.Region == DockRegion.Document && state.AskedForDocuments);
    }

    [Theory]
    [InlineData(DockOperation.Right)]
    [InlineData(DockOperation.Bottom)]
    public void One_that_somebody_put_beside_the_code_is_there_after_a_restart(DockOperation side)
    {
        var start = new Start();
        start.OpenCode();
        var designer = start.Register();
        var beside = start.Factory.CreateToolDock();
        beside.VisibleDockables = start.Factory.CreateList<IDockable>();
        start.Factory.MoveDockable(start.Documents, beside, designer, null);
        start.Factory.SplitToDock(start.Documents, beside, side);

        for (var restart = 0; restart < 2; restart++)
        {
            var saved = start.Save();
            Saved(saved).Should().Match<ToolLayoutState>(state => state.Open && state.AskedForDocuments);
            start = new Start(saved);
            var code = start.OpenCode();
            designer = start.Register();
            start.Documents.VisibleDockables.Should().Equal(code);
            Beside(start, designer);
        }

        // A named layout, applied while it's there.
        var named = start.Save();
        start.Reset();
        start.Apply(named);
        start.Documents.VisibleDockables.Should().NotContain(designer);
        Beside(start, designer);

        void Beside(Start now, IDockable tool)
        {
            var split = now.Documents.Owner.Should().BeAssignableTo<IProportionalDock>().Subject;
            split.Orientation.Should().Be(side == DockOperation.Right ? Orientation.Horizontal : Orientation.Vertical);
            split.VisibleDockables!.OfType<IToolDock>().Should().ContainSingle(dock => dock.VisibleDockables!.Contains(tool));
        }
    }

    /// <summary>
    /// No add-in's window floats again at the next start, since it registers after the floating windows are back (#9216). One that asks for the
    /// documents is there then, whether it floated before its add-in asked or since.
    /// </summary>
    [Theory]
    [InlineData(false, false, DockRegion.Right)]
    [InlineData(true, false, DockRegion.Document)]
    [InlineData(true, true, DockRegion.Document)]
    public void One_that_floated_is_docked_at_the_next_start(bool asks, bool askedBefore, DockRegion region)
    {
        var saved = askedBefore ? AskedBefore() : SavedBeforeItAsked();
        var start = new Start(saved with { Floating = [new FloatingLayoutState([Key], Key, 100, 120, 700, 420, Avalonia.Controls.WindowState.Normal)] });
        var code = start.OpenCode();

        var designer = start.Register(forDocuments: asks);

        start.Root.Windows.Should().BeNullOrEmpty();
        start.Documents.ActiveDockable.Should().BeSameAs(code);
        Saved(start.Save()).Should().Match<ToolLayoutState>(state => state.Open && state.Region == region && state.AskedForDocuments == asks);
        start.Documents.VisibleDockables!.Contains(designer).Should().Be(asks);

        static LayoutManifest AskedBefore()
        {
            var before = new Start();
            before.OpenCode();
            before.Register();
            return before.Save();
        }
    }

    /// <summary>A window for each open file: the file that's closed leaves nothing in the layout, and one that isn't open yet isn't missed.</summary>
    [Fact]
    public void A_window_of_a_closed_file_leaves_no_trace_and_one_of_an_open_file_isnt_missed_at_the_next_start()
    {
        var first = new Start();
        var (closed, _, moved) = (first.Register("closed.txt"), first.Register("open.txt"), first.Register("moved.txt"));
        var side = first.Register("side", false);
        first.Factory.MoveDockable(first.Documents, (IDock)side.Owner!, moved, null);
        foreach (var tool in new[] { closed, moved })
        {
            first.Factory.CloseDockable(tool);
            tool.IsWithdrawn = true;
        }

        var saved = first.Save();
        saved.Tools.Where(tool => tool.Key.EndsWith(".txt", StringComparison.Ordinal)).Select(tool => (tool.Key, tool.Region))
            .Should().BeEquivalentTo([("addin:open.txt", DockRegion.Document), ("addin:moved.txt", DockRegion.Right)]);

        var second = new Start(saved);
        second.Factory.SkippedTools.Select(tool => tool.Key).Should().Equal("addin:side");
    }

    [Theory]
    [InlineData(DockRegion.Left)]
    [InlineData(DockRegion.Bottom)]
    [InlineData(DockRegion.Document)]
    public void One_that_somebody_put_elsewhere_stays_there(DockRegion region)
    {
        var start = new Start(LayoutManifest.Default with
        {
            Tools = [.. LayoutManifest.Default.Tools, new ToolLayoutState(Key, true, region, 0, null)],
        });
        start.OpenCode();
        start.Register();
        Saved(start.Save()).Should().Match<ToolLayoutState>(state => state.Open && state.Region == region && state.AskedForDocuments);
    }

    /// <summary>Opened with its file, say: wherever it was saved, nobody asked to see it, so the code stays in use (#9235).</summary>
    [Theory]
    [InlineData(DockRegion.Left)]
    [InlineData(DockRegion.Right)]
    [InlineData(DockRegion.Bottom)]
    [InlineData(DockRegion.Document)]
    public void Registering_one_leaves_the_pane_in_use(DockRegion region)
    {
        var start = new Start(LayoutManifest.Default with
        {
            Tools = [.. LayoutManifest.Default.Tools, new ToolLayoutState(Key, true, region, 0, null) { AskedForDocuments = true }],
        });
        var code = start.OpenCode();
        start.Factory.SetFocusedDockable(start.Documents, code);
        var asked = new List<IDockable>();
        start.Factory.KeyboardFocusRequested += (pane, _) => asked.Add(pane);

        var tool = start.Register();

        start.Root.FocusedDockable.Should().BeSameAs(code);
        asked.Should().BeEmpty();
        tool.Owner.Should().NotBeNull();
    }

    /// <summary>A tab takes no room, so a splitter that somebody moved while it was closed stays there, asked for or not (#9235).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Going_back_among_the_documents_it_leaves_the_others_their_room(bool shown)
    {
        var start = new Start();
        var code = start.OpenCode();
        var tool = start.Register();
        start.Factory.CloseDockable(tool);
        start.Factory.RightDock!.Proportion = 0.4;

        if (shown) start.Show(tool);
        else tool = start.Register();

        start.Factory.RightDock!.Proportion.Should().Be(0.4);
        start.Documents.VisibleDockables.Should().Equal(code, tool);
        start.Documents.ActiveDockable.Should().BeSameAs(shown ? tool : code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_a_restart_it_is_in_front_only_if_it_was(bool front)
    {
        var first = new Start();
        var code = first.OpenCode();
        first.Register("other");
        var designer = first.Register();
        first.Documents.ActiveDockable = front ? designer : code;

        var second = new Start(first.Save());
        code = second.OpenCode();
        // The add-in needn't register its windows in the same order.
        designer = second.Register();
        var other = second.Register("other");

        second.Documents.VisibleDockables.Should().Equal(code, other, designer);
        second.Documents.ActiveDockable.Should().BeSameAs(front ? designer : code);
    }

    [Theory]
    [InlineData(DockRegion.Document)]
    [InlineData(DockRegion.Left)]
    public void Reset_puts_it_among_the_documents_behind_the_tab_in_front(DockRegion moved)
    {
        var start = new Start();
        var code = start.OpenCode();
        var (designer, closed, side) = (start.Register(), start.Register("closed"), start.Register("side", false));
        start.Factory.CloseDockable(closed);
        if (moved == DockRegion.Left)
            start.Factory.MoveDockable(start.Documents, (IDock)((IDock)start.Root.DefaultDockable!).VisibleDockables!.OfType<IToolDock>().First(), designer, null);

        start.Reset(code);

        start.Documents.VisibleDockables.Should().Equal(code, designer);
        start.Documents.ActiveDockable.Should().BeSameAs(code);
        start.ColumnOf(side).Should().Be("RightDock");
        var saved = start.Save();
        Saved(saved).Should().Be(new ToolLayoutState(Key, true, DockRegion.Document, 0, null) { AskedForDocuments = true });
        Saved(saved, "addin:closed").Should().Match<ToolLayoutState>(state => !state.Open && state.Region == DockRegion.Document);
    }

    /// <summary>A named layout, which is applied while the window is there.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_named_layout_from_before_it_asked_has_it_among_the_documents(bool front)
    {
        var start = new Start();
        var code = start.OpenCode();
        var designer = start.Register();
        start.Documents.ActiveDockable = front ? designer : code;

        start.Apply(SavedBeforeItAsked(), start.Documents.ActiveDockable);

        start.Documents.VisibleDockables.Should().Equal(code, designer);
        start.Documents.ActiveDockable.Should().BeSameAs(front ? designer : code);
        var saved = start.Save();
        Holds(saved.Topology!, "addin:above").Should().BeTrue();

        // One that was saved since then is as it was saved.
        start.Factory.MoveDockable(start.Documents, start.Factory.RightDock!.VisibleDockables!.OfType<IToolDock>().First(), designer, null);
        var named = start.Save();
        start.Reset();
        start.Apply(named);
        start.ColumnOf(designer).Should().Be("RightDock");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_named_layout_has_it_in_front_only_if_it_was(bool front)
    {
        var start = new Start();
        var (code, designer) = (start.OpenCode(), start.Register());
        start.Documents.ActiveDockable = front ? designer : code;
        var named = start.Save();

        start.Documents.ActiveDockable = code;
        start.Apply(named, code);

        start.Documents.VisibleDockables.Should().Equal(code, designer);
        start.Documents.ActiveDockable.Should().BeSameAs(front ? designer : code);
    }

    [Fact]
    public void With_every_panel_closed_it_opens_among_the_documents_when_its_shown()
    {
        var start = new Start();
        var code = start.OpenCode();
        var designer = start.Register();
        start.Apply(LayoutManifest.FullEditor, code);
        start.Documents.VisibleDockables.Should().Equal(code);
        start.Save();

        start.Show(designer);

        start.Documents.VisibleDockables.Should().Equal(code, designer);
        start.Documents.ActiveDockable.Should().BeSameAs(designer);
    }

    /// <summary>The file says it only of a window whose add-in asked, so nothing else in it changes.</summary>
    [Fact]
    public void The_saved_layout_names_only_the_windows_that_asked()
    {
        var start = new Start();
        start.Register("side", false);
        LayoutManifestJson.Serialize(start.Factory.CaptureManifest(start.Root)).Should().NotContain("askedForDocuments");
        start.Register();
        LayoutManifestJson.Serialize(start.Factory.CaptureManifest(start.Root)).Split("\"askedForDocuments\": true").Should().HaveCount(2);
    }
}
