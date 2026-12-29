using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm.Controls;
using HexIDE.Addins;
using HexIDE.IDE;

namespace HexIDE.Tests.ViewModels;

/// <summary>
/// A window that's closed and shown again is back where it was, once, and so is everything around it (#9223). When one pane is
/// left in a split, Dock takes the split out and moves that pane up, so the split has to go back to where the pane is.
/// </summary>
public class ClosedWindowComesBackTests
{
    /// <summary>One start of HexIDE, with a code window open.</summary>
    private sealed class Start
    {
        public MainViewViewModel.DockFactory Factory { get; }
        public IRootDock Root { get; private set; }
        public IDocumentDock Documents => Factory.DocumentDock!;
        public AddinToolWindowViewModel Designer { get; } = new("designer", "designer", () => new object()) { ForDocuments = true };

        private readonly Dictionary<string, Tool> tools;

        public Start(LayoutManifest? saved = null)
        {
            (Factory, var immediate) = DockFactoryTests.CreateFactory(saved);
            Root = Factory.CreateLayout();
            Factory.InitLayout(Root);
            tools = Docks().SelectMany(dock => dock.VisibleDockables ?? []).OfType<Tool>().Append(immediate).Append(Designer).DistinctBy(Name).ToDictionary(Name);
            foreach (var tool in tools.Values) tool.CanClose = true;
            Factory.RegisterAddinTool(Root, Designer, Documents);
            AddCode(Documents, "Module1");
        }

        public void AddCode(IDocumentDock area, string title)
        {
            var code = new Document { Id = title, Title = title };
            Factory.AddDockable(area, code);
            area.ActiveDockable = code;
        }

        public Tool Of(string key) => tools[key];

        /// <summary>A tool window's key in a saved layout, or the title of a tab with code.</summary>
        private string Name(IDockable of) => of is AddinToolWindowViewModel addin ? addin.Id : Factory.KeyOf(of) ?? of.Title;

        public IDock Holder(IDockable of) => Docks().Single(dock => dock.VisibleDockables?.Contains(of) == true);

        /// <summary>Docks a window at a side of another one, as a drag does: in a pane of its own.</summary>
        public void Dock(string key, DockOperation side, IDock at)
        {
            var tool = Of(key);
            if (Docks().All(dock => dock.VisibleDockables?.Contains(tool) != true)) Show(key);
            var pane = Factory.CreateToolDock();
            pane.VisibleDockables = Factory.CreateList<IDockable>();
            Factory.MoveDockable(Holder(tool), pane, tool, null);
            Factory.SplitToDock(at, pane, side);
            LayOut();
        }

        /// <summary>The first layout pass gives each pane without a share one, as Dock does.</summary>
        public void LayOut()
        {
            foreach (var split in Docks().OfType<IProportionalDock>())
            {
                var panes = split.VisibleDockables!.Where(child => child is not IProportionalDockSplitter).ToArray();
                var open = panes.Where(pane => double.IsNaN(pane.Proportion)).ToArray();
                foreach (var pane in open) pane.Proportion = Math.Max(0.1, 1 - panes.Except(open).Sum(other => other.Proportion)) / open.Length;
            }
        }

        public void Close(string key) => Factory.CloseDockable(Of(key));
        public void Show(string key) => Factory.PlaceTool(Root, Of(key), rightFallback: true, Documents);

        public LayoutManifest Save() => LayoutManifestJson.Deserialize(LayoutManifestJson.Serialize(Factory.CaptureManifest(Root)))!;

        public void Apply(LayoutManifest layout)
        {
            var root = Factory.ApplyLayout(layout, null);
            Factory.InitLayout(root);
            Root = root;
        }

        private IEnumerable<IDock> Docks() => new[] { Root }.Concat((Root.Windows ?? []).Select(window => window.Layout).OfType<IRootDock>())
            .SelectMany(Within);

        private static IEnumerable<IDock> Within(IDock dock) =>
            [dock, .. (dock.VisibleDockables ?? []).OfType<IDock>().SelectMany(Within)];

        /// <summary>The whole tree as text, without the empty panes that Dock hides.</summary>
        public string Tree() => Text(Root) + string.Concat((Root.Windows ?? []).Select(window => " + floating " + Text(window.Layout!)));

        private string Text(IDockable at) => at switch
        {
            IDocumentDock area => $"documents[{string.Join(' ', (area.VisibleDockables ?? []).Select(Name))}]",
            IToolDock pane => string.Join('|', (pane.VisibleDockables ?? []).Select(Name)),
            IDock split => Children(split) is { Length: < 2 } few ? string.Concat(few)
                : $"{((split as IProportionalDock)?.Orientation == Orientation.Vertical ? "col" : "row")}({string.Join(", ", Children(split))})",
            _ => Name(at),
        };

        private string[] Children(IDock dock) => [.. (dock.VisibleDockables ?? []).Where(child => child is not IProportionalDockSplitter).Select(Text).Where(text => text.Length > 0)];

        /// <summary>The share of the room that a window's pane has, and every split around it.</summary>
        public double[] Shares(string key)
        {
            var shares = new List<double>();
            for (IDockable? at = Holder(Of(key)); at is not null and not IRootDock; at = at.Owner) shares.Add(Math.Round(at.Proportion, 6));
            return [.. shares];
        }

        /// <summary>Everything that's shown is there once.</summary>
        public void EachOnce()
        {
            var all = Docks().Cast<IDockable>().Concat(Docks().SelectMany(dock => dock.VisibleDockables ?? []).Where(child => child is not IDock)).ToArray();
            all.GroupBy(each => each, ReferenceEqualityComparer.Instance).Where(group => group.Count() > 1)
                .Select(group => group.Key is IDock dock ? Text(dock) : Name((IDockable)group.Key!)).Should().BeEmpty("nothing is shown twice, in {0}", Tree());
            foreach (var dock in Docks())
                foreach (var child in (dock.VisibleDockables ?? []).Where(child => child is not IProportionalDockSplitter))
                    child.Owner.Should().BeSameAs(dock, "{0} knows where it is, in {1}", Name(child), Tree());
        }
    }

    public static TheoryData<string, DockOperation, bool> BesideTheCode()
    {
        var rows = new TheoryData<string, DockOperation, bool>();
        foreach (var window in new[] { "properties", "toolbox", "immediate", "designer" })
            foreach (var side in new[] { DockOperation.Left, DockOperation.Right, DockOperation.Top, DockOperation.Bottom })
                foreach (var restarted in new[] { false, true })
                    rows.Add(window, side, restarted);
        return rows;
    }

    [AvaloniaTheory]
    [MemberData(nameof(BesideTheCode))]
    public void One_beside_the_code(string window, DockOperation side, bool restarted)
    {
        var start = new Start();
        start.Dock(window, side, start.Documents);
        if (restarted) start = new Start(start.Save());
        start.LayOut();
        var (before, shares) = (start.Tree(), start.Shares(window));
        start.EachOnce();

        for (var time = 0; time < 3; time++)
        {
            start.Close(window);
            start.EachOnce();
            start.Tree().Should().NotContain(window);
            start.Show(window);
            start.EachOnce();
            start.Tree().Should().Be(before);
            start.Shares(window).Should().Equal(shares, "it's as large as before");
        }
    }

    // The pane that stays is a tool window's, and it's the one that would be there twice.
    [AvaloniaTheory]
    [InlineData("properties", "toolbox", DockOperation.Top)]
    [InlineData("properties", "toolbox", DockOperation.Bottom)]
    [InlineData("toolbox", "project", DockOperation.Left)]
    [InlineData("designer", "properties", DockOperation.Right)]
    public void One_beside_another_window(string window, string other, DockOperation side)
    {
        var start = new Start();
        start.Dock(window, side, start.Holder(start.Of(other)));
        var before = start.Tree();

        start.Close(window);
        start.Show(window);
        start.EachOnce();
        start.Tree().Should().Be(before);

        start.Close(other);
        start.Show(other);
        start.EachOnce();
        start.Tree().Should().Be(before);
    }

    [AvaloniaTheory]
    [InlineData("the code", true, true)]
    [InlineData("the code", true, false)]
    [InlineData("the code", false, true)]
    [InlineData("the code", false, false)]
    [InlineData("toolbox", true, true)]
    [InlineData("toolbox", true, false)]
    [InlineData("toolbox", false, true)]
    [InlineData("toolbox", false, false)]
    public void Two_beside_the_same_pane_in_any_order(string beside, bool innerClosesFirst, bool innerShowsFirst)
    {
        var start = new Start();
        IDock Pane() => beside == "the code" ? start.Documents : start.Holder(start.Of(beside));
        start.Dock("properties", DockOperation.Bottom, Pane());
        start.Dock("designer", DockOperation.Left, Pane());
        var before = start.Tree();

        foreach (var window in innerClosesFirst ? new[] { "designer", "properties" } : ["properties", "designer"]) start.Close(window);
        start.EachOnce();
        foreach (var window in innerShowsFirst ? new[] { "designer", "properties" } : ["properties", "designer"])
        {
            start.Show(window);
            start.EachOnce();
        }

        start.Tree().Should().Be(before);
    }

    // The split goes to where the code is by then.
    [AvaloniaTheory]
    [InlineData(DockOperation.Bottom, "col(row(properties, documents[designer Module1]), immediate)")]
    [InlineData(DockOperation.Top, "col(immediate, row(properties, documents[designer Module1]))")]
    public void One_beside_the_code_after_another_was_docked_there(DockOperation side, string between)
    {
        var start = new Start();
        start.Dock("properties", DockOperation.Left, start.Documents);
        start.Close("properties");
        start.Dock("immediate", side, start.Documents);
        start.Documents.Proportion = 0.7;
        start.Holder(start.Of("immediate")).Proportion = 0.3;

        start.Show("properties");

        start.EachOnce();
        start.Shares("properties")[1].Should().Be(0.7, "the two have the room that the code had");
        start.Shares("immediate")[0].Should().Be(0.3);
        start.Tree().Should().Contain(between);
    }

    // It stood with the Properties window. That one has moved away on purpose, so it doesn't pull this one along.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_whose_neighbour_has_moved_away_is_back_at_its_own_side(bool withItsPane)
    {
        var start = new Start();
        start.Dock("properties", DockOperation.Bottom, start.Holder(start.Of("toolbox")));
        start.Close("toolbox");
        var pane = start.Holder(start.Of("properties"));
        if (withItsPane)
        {
            start.Factory.RemoveDockable(pane, true);
            start.Factory.SplitToDock(start.Holder(start.Of("project")), pane, DockOperation.Bottom);
        }
        else start.Dock("properties", DockOperation.Bottom, start.Holder(start.Of("project")));

        start.Show("toolbox");

        start.EachOnce();
        start.Tree().Should().StartWith("row(toolbox, ");
    }

    // A second document area, made by a split, with a window beside it.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_beside_a_second_document_area(bool areaIsClosedMeanwhile)
    {
        var start = new Start();
        var second = new DocumentDock { Id = "second", Title = "second", IsCollapsable = true, VisibleDockables = start.Factory.CreateList<IDockable>() };
        start.Factory.SplitToDock(start.Documents, second, DockOperation.Right);
        start.AddCode(second, "Module2");
        var without = start.Tree();
        start.Dock("properties", DockOperation.Bottom, second);
        var before = start.Tree();
        start.Close("properties");
        start.EachOnce();
        if (areaIsClosedMeanwhile) start.Factory.CloseDockable(second.VisibleDockables!.Single());

        start.Show("properties");

        start.EachOnce();
        if (areaIsClosedMeanwhile) start.Tree().Should().Contain("properties").And.NotContain("documents[]", "the area that's gone doesn't come back empty");
        else start.Tree().Should().Be(before).And.NotBe(without);
    }

    // Closing the floating window, or its tool, and showing it again brings the window to where it was docked.
    [AvaloniaTheory]
    [InlineData("properties")]
    [InlineData("designer")]
    public void One_that_floated_from_beside_the_code(string window)
    {
        var start = new Start();
        start.Dock(window, DockOperation.Left, start.Documents);
        var before = start.Tree();
        start.Factory.FloatDockable(start.Of(window));
        start.EachOnce();
        start.Tree().Should().Contain(" + floating ");

        start.Close(window);
        start.EachOnce();
        start.Show(window);

        start.EachOnce();
        start.Tree().Should().Be(before);
    }

    // The tab's pane is in use by another window, which floats now. It isn't put into the main window a second time.
    [AvaloniaFact]
    public void One_whose_pane_floats()
    {
        var start = new Start();
        var pane = start.Holder(start.Of("properties"));
        start.Factory.MoveDockable(start.Holder(start.Of("project")), pane, start.Of("project"), null);
        start.Close("project");
        start.Factory.FloatDockable(pane);
        start.EachOnce();

        start.Show("project");

        start.EachOnce();
        start.Tree().Should().Contain("properties").And.Contain("project");
    }

    // A layout that was saved while the code was there twice, at the next start and as a named layout.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_saved_layout_with_the_documents_twice_shows_them_once(bool named)
    {
        var from = new Start();
        from.Dock("properties", DockOperation.Left, from.Documents);
        var saved = from.Save();
        DockLayoutNode Twice(DockLayoutNode node) => node with
        {
            Children = [.. node.Children.Select(Twice).SelectMany(child => child.Kind == "document" ? new[] { child, child } : [child])],
        };
        saved = saved with { Topology = Twice(saved.Topology!) };

        var start = named ? new Start() : new Start(saved);
        if (named) start.Apply(saved);

        start.EachOnce();
        start.Tree().Split("documents[").Should().HaveCount(2);
        start.Tree().Should().Contain("properties");
    }
}
