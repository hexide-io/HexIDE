using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;

namespace HexIDE.Runtime;

// #7310, ta1 in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md, and #7400's Load, oracle PR #7716.
// Separate bars on one edge aren't laid out here (#7402).
internal sealed class FormToolbarArrayLayout
{
    private readonly Window window;
    private readonly Menu menu;
    private readonly List<(VBToolbar Bar, VBAlign Edge)> bars;
    private readonly HashSet<VBToolbar> loaded = [];
    private readonly Dictionary<VBToolbar, Point> placed = [];
    // Elements a program loaded and hasn't shown yet, and the edges where it has had two others hidden at once.
    private readonly HashSet<VBToolbar> neverShown = [];
    private readonly HashSet<VBAlign> orderLost = [];
    private double clientHeight;
    // A saved bottom stack with nothing hidden or wrapped starts at its .frm positions. The outside bar keeps its own
    // through a hide or a show, until something else places the edge (oracle PR #7716).
    private bool bottomAsSaved;

    private FormToolbarArrayLayout(Window window, Menu menu, List<(VBToolbar Bar, VBAlign Edge)> bars)
    {
        this.window = window;
        this.menu = menu;
        this.bars = bars;
        clientHeight = ControlPositions.ClientPixels(window, true, menu);
        foreach (var (bar, _) in bars)
        {
            bar.PropertyChanged += HeightChanged;
            bar.RememberArrayTemplate();
            placed[bar] = PlaceOf(bar);
        }
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Layoutable.WidthProperty || e.Property == TopLevel.ClientSizeProperty)
                foreach (var bar in loaded)
                    bar.SetFormWidth(ControlPositions.ClientPixels(window, false, menu), window.IsVisible);
            if (e.Property == Layoutable.HeightProperty || e.Property == TopLevel.ClientSizeProperty)
                ResizeClient();
        };
        menu.PropertyChanged += (_, e) =>
        {
            if (e.Property == Layoutable.HeightProperty || e.Property == Visual.IsVisibleProperty)
                ResizeClient();
        };
        var bottom = OnEdge(VBAlign.vbAlignBottom);
        bottomAsSaved = bottom.Length > 1 && bottom.All(bar => !bar.WrapsButtons && VBVisibility.GetOwn(bar));
        Place(bottom: !bottomAsSaved);
    }

    internal static FormToolbarArrayLayout? Create(Window window, Menu menu,
        IReadOnlyDictionary<ComponentInstance, Control> placed)
    {
        var bars = placed.Where(entry => entry.Value is VBToolbar && VBProps.GetIndex(entry.Value) is not null)
            .Select(entry => (Bar: (VBToolbar)entry.Value, Component: entry.Key))
            .Select(entry => (entry.Bar, Edge: (VBAlign)entry.Bar.LoadedAlign, entry.Component))
            .OrderBy(entry => entry.Edge).ThenBy(entry => AlignedControlLayout.SavedPosition(entry.Component, entry.Edge))
            .Select(entry => (entry.Bar, entry.Edge)).ToList();
        return bars.Count == 0 ? null : new FormToolbarArrayLayout(window, menu, bars);
    }

    internal static void CheckControls(IReadOnlyList<ComponentInstance> components)
    {
        var bars = components.Where(component => component.BaseClass is ToolbarComponentClass)
            .Select(component => (Component: component, Edge: (VBAlign)(VBLoader.RawNumber(component, "Align") ?? 1),
                Indexed: component.IsControlArrayElement)).ToArray();
        if (!bars.Any(bar => bar.Indexed))
            return;

        var aligned = components.Where(component => component.BaseClass is not ToolbarComponentClass)
            .Select(component => (Component: component, Edge: SavedEdge(component)))
            .Where(entry => entry.Edge != VBAlign.vbNone).ToArray();
        if (aligned.Any(entry => entry.Component.BaseClass is PictureBoxComponentClass))
            throw Refusal("Toolbar array with an aligned PictureBox");

        foreach (var edge in bars.GroupBy(bar => bar.Edge))
        {
            var first = edge.FirstOrDefault(bar => bar.Indexed).Component;
            if (first is null)
                continue;
            var name = first.GetPropertyOrDefault(VBProperties.NameProperty);
            if (aligned.Any(entry => entry.Edge == edge.Key)
                || edge.Any(bar => !bar.Indexed || !string.Equals(name,
                    bar.Component.GetPropertyOrDefault(VBProperties.NameProperty), StringComparison.OrdinalIgnoreCase)))
                throw Refusal("Toolbar array sharing an edge with another aligned control");
            if (edge.Select(bar => AlignedControlLayout.SavedPosition(bar.Component, edge.Key)).Distinct().Count() != edge.Count())
                throw Refusal("Toolbar array elements with the same saved position");
        }

        static VBAlign SavedEdge(ComponentInstance component) =>
            VBLoader.RawNumber(component, "Align") is { } raw ? (VBAlign)raw : component.GetPropertyOrDefault(VBProperties.AlignProperty);
    }

    internal static FormToolbarArrayLayout? Of(Control control) => RuntimePaint.Form(control)?.Context.ToolbarArrayLayout;

    internal static bool TrySetVisible(Control control, bool visible) =>
        control is VBToolbar bar && Of(bar)?.SetVisible(bar, visible) == true;

    /// <summary>Whether <paramref name="template"/> is a shape whose Load is measured: a top or bottom bar as its .frm saved it,
    /// on an edge where the program has moved no bar.</summary>
    internal bool CanLoad(VBToolbar template) =>
        template.LoadedAlign is 1 or 2 && bars.Any(entry => entry.Bar == template) && template.CanCloneArrayTemplate
        && OnEdge((VBAlign)template.LoadedAlign).All(bar => placed[bar] == PlaceOf(bar));

    private static Point PlaceOf(VBToolbar bar) => new(Canvas.GetLeft(bar), Canvas.GetTop(bar));

    internal void Add(VBToolbar bar)
    {
        var edge = (VBAlign)bar.LoadedAlign;
        var outer = bars.FindIndex(entry => entry.Edge == edge);
        var outside = bars[outer].Bar;
        // Load puts the new bar outside the stack, where it takes no room until it's shown (oracle PR #7716).
        var end = edge == VBAlign.vbAlignTop ? bar.LayoutHeight / 15d
            : bottomAsSaved ? Canvas.GetTop(outside) + outside.LayoutHeight / 15d : clientHeight;
        Canvas.SetLeft(bar, 0);
        Canvas.SetTop(bar, end - bar.LayoutHeight / 15d);
        placed[bar] = PlaceOf(bar);
        bars.Insert(outer, (bar, edge));
        loaded.Add(bar);
        neverShown.Add(bar);
        bar.PropertyChanged += HeightChanged;
    }

    internal void Remove(VBToolbar bar)
    {
        if (!loaded.Remove(bar))
            return;
        bar.PropertyChanged -= HeightChanged;
        neverShown.Remove(bar);
        bars.Remove((bar, (VBAlign)bar.LoadedAlign));
        placed.Remove(bar);
        if (VBVisibility.GetOwn(bar))
            PlaceEdgeOf(bar);
    }

    private VBToolbar[] OnEdge(VBAlign edge) => bars.Where(entry => entry.Edge == edge).Select(entry => entry.Bar).ToArray();

    private bool SetVisible(VBToolbar bar, bool visible)
    {
        if (!bars.Any(entry => entry.Bar == bar))
            return false;
        if (visible == VBVisibility.GetOwn(bar))
            return true;
        var edge = (VBAlign)bar.LoadedAlign;
        var stack = OnEdge(edge);
        // VB6 orders an edge by where each bar is when it lays them out. With one hidden at a time that never changes the
        // order kept here. With two, the hidden ones' places drift and it can (measured, #7402).
        if (!visible && stack.Any(other => other != bar && !VBVisibility.GetOwn(other) && !neverShown.Contains(other)))
            orderLost.Add(edge);
        // Showing one beside another is measured on the top and bottom edges, for bars whose buttons are in one row.
        if (visible && stack.Any(other => other != bar && VBVisibility.GetOwn(other))
            && (bar.LoadedAlign is not (1 or 2) || orderLost.Contains(edge) || stack.Any(other => other.WrapsButtons)))
            throw Refusal("Toolbar shown again on a shared edge");
        VBVisibility.Set(bar, visible);
        if (visible)
            neverShown.Remove(bar);
        PlaceEdgeOf(bar, keepOuterTop: true);
        return true;
    }

    private void HeightChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Layoutable.HeightProperty && sender is VBToolbar bar)
            PlaceEdgeOf(bar);
    }

    private void ResizeClient()
    {
        var height = ControlPositions.ClientPixels(window, true, menu);
        var changed = height != clientHeight;
        clientHeight = height;
        Place(bottom: changed);
    }

    private void PlaceEdgeOf(VBToolbar bar, bool keepOuterTop = false) =>
        Place(top: bar.LoadedAlign == 1, bottom: bar.LoadedAlign == 2, keepOuterTop);

    private void Place(bool top = true, bool bottom = true, bool keepOuterTop = false)
    {
        var client = new Size(ControlPositions.ClientPixels(window, false, menu), clientHeight);
        var entries = bars.Select(entry => new AlignedControlLayout.Entry(entry.Bar, entry.Edge,
            VBVisibility.GetOwn(entry.Bar), entry.Bar.LayoutHeight / 15d)).ToArray();
        var bounds = new Rect[entries.Length];
        var sharedEdges = bars.GroupBy(entry => entry.Edge).Where(edge => edge.Count() > 1).Select(edge => edge.Key).ToHashSet();
        AlignedControlLayout.Place(client, entries, bounds, resizeHidden: true, stackHiddenOnEdges: sharedEdges);
        bottomAsSaved &= !bottom || keepOuterTop && !OnEdge(VBAlign.vbAlignBottom).Any(bar => bar.WrapsButtons);
        var fixedTop = bottomAsSaved ? bars.FindIndex(entry => entry.Edge == VBAlign.vbAlignBottom) : -1;
        // TrackToolbarWidth and the Toolbar itself own its width and height.
        for (var i = 0; i < entries.Length; i++)
        {
            var (bar, edge) = bars[i];
            if (edge == VBAlign.vbAlignTop && !top || edge == VBAlign.vbAlignBottom && !bottom)
                continue;
            Canvas.SetLeft(bar, bounds[i].X);
            if (i != fixedTop)
                Canvas.SetTop(bar, bounds[i].Y);
            placed[bar] = PlaceOf(bar);
        }
    }

    private static NotImplementedException Refusal(string shape) =>
        new($"Form ({shape})");
}
