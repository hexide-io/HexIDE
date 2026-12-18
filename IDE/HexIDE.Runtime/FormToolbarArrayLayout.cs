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

// #7310, ta1 in docs/vb6-fidelity-oracle/in-box-controls-the-toolbar.md.
internal sealed class FormToolbarArrayLayout
{
    private readonly Window window;
    private readonly Menu menu;
    private readonly (VBToolbar Bar, VBAlign Edge)[] bars;
    private readonly HashSet<VBAlign> sharedEdges;

    private FormToolbarArrayLayout(Window window, Menu menu, (VBToolbar Bar, VBAlign Edge)[] bars)
    {
        this.window = window;
        this.menu = menu;
        this.bars = bars;
        sharedEdges = bars.GroupBy(entry => entry.Edge).Where(edge => edge.Count() > 1).Select(edge => edge.Key).ToHashSet();
        foreach (var (bar, _) in bars)
            bar.PropertyChanged += (_, e) =>
            {
                if (e.Property == Layoutable.HeightProperty)
                    Place();
            };
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Layoutable.HeightProperty || e.Property == TopLevel.ClientSizeProperty)
                Place();
        };
        menu.PropertyChanged += (_, e) =>
        {
            if (e.Property == Layoutable.HeightProperty || e.Property == Visual.IsVisibleProperty)
                Place();
        };
        Place();
    }

    internal static FormToolbarArrayLayout? Create(Window window, Menu menu,
        IReadOnlyDictionary<ComponentInstance, Control> placed)
    {
        var bars = placed.Where(entry => entry.Value is VBToolbar && VBProps.GetIndex(entry.Value) is not null)
            .Select(entry => (Bar: (VBToolbar)entry.Value, Component: entry.Key))
            .Select(entry => (entry.Bar, Edge: (VBAlign)entry.Bar.LoadedAlign, entry.Component))
            .OrderBy(entry => entry.Edge).ThenBy(entry => AlignedControlLayout.SavedPosition(entry.Component, entry.Edge))
            .Select(entry => (entry.Bar, entry.Edge)).ToArray();
        return bars.Length == 0 ? null : new FormToolbarArrayLayout(window, menu, bars);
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

    internal static bool TrySetVisible(Control control, bool visible) =>
        control is VBToolbar bar && RuntimePaint.Form(bar)?.Context.ToolbarArrayLayout?.SetVisible(bar, visible) == true;

    private bool SetVisible(VBToolbar bar, bool visible)
    {
        if (!bars.Any(entry => entry.Bar == bar))
            return false;
        if (visible == VBVisibility.GetOwn(bar))
            return true;
        if (visible
            && bars.Any(entry => entry.Bar != bar && (int)entry.Edge == bar.LoadedAlign && VBVisibility.GetOwn(entry.Bar)))
            throw Refusal("Toolbar shown again on a shared edge");
        VBVisibility.Set(bar, visible);
        Place();
        return true;
    }

    private void Place()
    {
        var client = new Size(ControlPositions.ClientPixels(window, false, menu), ControlPositions.ClientPixels(window, true, menu));
        var entries = bars.Select(entry => new AlignedControlLayout.Entry(entry.Bar, entry.Edge,
            VBVisibility.GetOwn(entry.Bar), entry.Bar.LayoutHeight / 15d)).ToArray();
        var bounds = new Rect[entries.Length];
        AlignedControlLayout.Place(client, entries, bounds, resizeHidden: true, stackHiddenOnEdges: sharedEdges);
        // TrackToolbarWidth and the Toolbar itself own its width and height.
        for (var i = 0; i < bars.Length; i++)
        {
            Canvas.SetLeft(bars[i].Bar, bounds[i].X);
            Canvas.SetTop(bars[i].Bar, bounds[i].Y);
        }
    }

    private static NotImplementedException Refusal(string shape) =>
        new($"Form ({shape})");
}
