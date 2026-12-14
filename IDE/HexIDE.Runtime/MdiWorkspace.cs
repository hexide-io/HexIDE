using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime;

internal sealed class MdiWorkspace : Canvas
{
    // The 60-twip difference between the MDI form's client rectangle and workspace (#6569).
    internal const double InsetTwips = 60;
    private const double Inset = InsetTwips / VBScaleModeExtensions.PixelToTwips;
    private const int CascadeStep = 26;
    private readonly Window owner;
    private readonly List<MdiChildFrame> activationOrder = [];
    private int created;
    private int zOrder;

    internal MdiWorkspace(Window owner)
    {
        this.owner = owner;
        Margin = new Thickness(Inset / 2);
        UseLayoutRounding = false;
        SizeChanged += (_, _) =>
        {
            foreach (var child in Children.OfType<MdiChildFrame>())
                if (child.State == WindowState.Minimized)
                    child.RepositionMinimized();
        };
    }

    internal Size ClientSize => new(
        Math.Max(0, ControlPositions.ClientPixels(owner, false) - Inset),
        Math.Max(0, ControlPositions.ClientPixels(owner, true) - Inset));

    internal MdiChildFrame? ActiveChild { get; private set; }
    internal bool Unloading { get; set; }

    internal void Add(MdiChildFrame child)
    {
        var size = ClientSize;
        // Oracle PR #7076 fitted this size and the first three positions. Wrapping is reasoned.
        var k = (int)(size.Height / (3 * CascadeStep));
        var offset = created++ % (k + 1) * CascadeStep;
        child.Place(this, new Rect(offset, offset,
            Math.Max(0, size.Width - k * CascadeStep), Math.Max(0, size.Height - k * CascadeStep)));
        Children.Add(child);
    }

    internal void Activate(MdiChildFrame next)
    {
        if (Unloading || ReferenceEquals(ActiveChild, next))
            return;
        activationOrder.Remove(next);
        activationOrder.Add(next);
        next.ZIndex = ++zOrder;
        SwitchTo(next);
    }

    internal void Minimized(MdiChildFrame child)
    {
        child.ZIndex = 0;
        if (ReferenceEquals(ActiveChild, child))
            SwitchTo(NextChild(child));
    }

    internal void RemoveFromActivation(MdiChildFrame child)
    {
        activationOrder.Remove(child);
        if (ReferenceEquals(ActiveChild, child))
            SwitchTo(Unloading ? null : NextChild(child), unloading: true);
    }

    internal void Detach(MdiChildFrame child)
    {
        activationOrder.Remove(child);
        if (ReferenceEquals(ActiveChild, child))
            ActiveChild = null;
        Children.Remove(child);
    }

    private MdiChildFrame? NextChild(MdiChildFrame leaving) => activationOrder.LastOrDefault(child =>
        !ReferenceEquals(child, leaving) && child.IsShown && child.State != WindowState.Minimized);

    private void SwitchTo(MdiChildFrame? next, bool unloading = false)
    {
        var previous = ActiveChild;
        ActiveChild = next;
        previous?.SetActive(false);
        next?.SetActive(true);
        if (Unloading)
            return;
        using var posting = (next ?? previous)?.Context.Events.Posting();
        if (previous is not null && !unloading)
        {
            previous.BlurControl();
            previous.Context.BlurForm();
            previous.Context.ExecuteFormEvent("Deactivate");
        }
        if (next is not null)
        {
            next.Context.ExecuteFormEvent("Activate");
            next.Context.FocusFirstControl();
            next.RestoreControlFocus();
            next.Context.FocusFormWithoutControl();
        }
    }
}
