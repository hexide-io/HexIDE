using System;
using Avalonia;
using Avalonia.Input;
using HexIDE.Runtime.Components;

namespace HexIDE.VisualDesigner;

public partial class FormEditViewModel
{
    internal void SelectInArrowDirection(Key key)
    {
        if (SelectedComponent is not { } start || start == Form)
            return;

        // The selected control's adorner owns the pointer capture until its drag ends.
        if (IsDragging)
            return;

        // A shared edge or equal gaps can differ by floating-point roundoff after conversion from twips.
        const double edgeTolerance = 1e-9;
        var origin = Bounds(start);
        var horizontal = key is Key.Left or Key.Right;
        var parent = ParentOf(start.Instance);

        // Unmeasured in #6057: skip controls on hidden SSTab pages, including descendants of a hidden container.
        // Shape and Image participate like Label and Line. Carried controls have no component view model to select.
        for (var container = parent; container.Container is { } outer; container = outer)
        {
            if (TryGetViewModel(container, out var owner) && IsOnHiddenPage(owner, outer, DesignerClassCalls.ShownPage(outer)))
                return;
        }

        var shownPage = DesignerClassCalls.ShownPage(parent);
        ComponentInstanceViewModel? nearest = null;
        var nearestGap = double.PositiveInfinity;

        // VB6 breaks ties in file order (#6057, oracle PR #6079).
        foreach (var instance in ComponentsAsSaved().Ordered)
        {
            if (instance == start.Instance || instance == Form.Instance || ParentOf(instance) != parent
                || !TryGetViewModel(instance, out var candidate) || IsMenu(candidate) || !candidate.HasDesignerPreview)
                continue;

            if (IsOnHiddenPage(candidate, parent, shownPage))
                continue;

            var bounds = Bounds(candidate);
            var gap = key switch
            {
                Key.Left => origin.Left - bounds.Right,
                Key.Right => bounds.Left - origin.Right,
                Key.Up => origin.Top - bounds.Bottom,
                Key.Down => bounds.Top - origin.Bottom,
                _ => throw new ArgumentOutOfRangeException(nameof(key)),
            };
            var crossGap = horizontal
                ? Math.Max(bounds.Top - origin.Bottom, origin.Top - bounds.Bottom)
                : Math.Max(bounds.Left - origin.Right, origin.Left - bounds.Right);
            if (gap >= -edgeTolerance && gap < nearestGap - edgeTolerance && crossGap <= gap + edgeTolerance)
            {
                nearest = candidate;
                nearestGap = gap;
            }
        }

        if (nearest is not null)
            SelectedComponent = nearest;

        static Rect Bounds(ComponentInstanceViewModel component) =>
            new(component.RelativeLeft, component.RelativeTop, component.Width, component.Height);

        static bool IsOnHiddenPage(ComponentInstanceViewModel child, ComponentInstance container, int? shownPage) =>
            shownPage is { } page && DesignerClassCalls.PageOf(container, PropertyText.AddressedName(child.Instance)) is { } childPage && childPage != page;
    }
}
