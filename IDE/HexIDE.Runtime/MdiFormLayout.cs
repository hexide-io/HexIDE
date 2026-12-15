using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;

namespace HexIDE.Runtime;

internal sealed class MdiFormLayout(Window window, Menu menu, MdiWorkspace workspace,
    IReadOnlyList<(VBPictureBox Control, VBAlign Edge)> pictures)
{
    // #7168 measured edge order for Show and form resizes. The assignment checks still use reversed file order.
    private readonly VBPictureBox[] picturesByEdge = pictures.OrderBy(picture => picture.Edge)
        .Select(picture => picture.Control).ToArray();

    // VB6 SP6, native and p-code: docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md.
    internal static void CheckControls(FormDefinition definition, ComponentInstance root)
    {
        if (VBLoader.RawNumber(root, "ScrollBars") == 0
            || root.UnknownRawProperties.Any(property => property.Name.Equals("ScrollBars", StringComparison.OrdinalIgnoreCase)
                && property.Lines.Any(line => line[(line.IndexOf('=') + 1)..].Split('\'')[0].Trim()
                    .Equals("False", StringComparison.OrdinalIgnoreCase))))
            throw MDIFormRunRefusal.For("MDIForm (ScrollBars = False)");

        var edges = new HashSet<VBAlign>();
        foreach (var component in definition.Components)
        {
            foreach (var block in component.PreservedChildSubtrees)
            {
                var begin = block.Text.AsSpan().TrimStart();
                var end = begin.IndexOfAny('\r', '\n');
                var type = (end < 0 ? begin : begin[..end]).ToString().Split((char[]?)null,
                    StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1) ?? component.BaseClass.VBTypeName;
                throw MDIFormRunRefusal.For($"MDIForm ({type[(type.LastIndexOf('.') + 1)..]})");
            }

            switch (component.BaseClass)
            {
                case MDIFormRootClass:
                    continue;
                case MenuComponentClass:
                    if (component.GetPropertyOrDefault(VBProperties.WindowListProperty))
                        throw MDIFormRunRefusal.For("Menu.WindowList (MDI form)");
                    continue;
                case TimerComponentClass or CommonDialogComponentClass or ImageListComponentClass:
                    continue;
                case PictureBoxComponentClass when ReferenceEquals(component.Container, root) || component.Container is null:
                    break;
                default:
                    throw MDIFormRunRefusal.For($"MDIForm ({component.BaseClass.Name})");
            }

            var edge = component.GetPropertyOrDefault(VBProperties.AlignProperty);
            if (edge is not (VBAlign.vbAlignTop or VBAlign.vbAlignBottom or VBAlign.vbAlignLeft))
                throw MDIFormRunRefusal.For($"MDIForm (PictureBox Align {(int)edge})");
            if (!edges.Add(edge))
                throw MDIFormRunRefusal.For("MDIForm (two aligned controls on one edge)");
            if (!component.GetPropertyOrDefault(VBProperties.VisibleProperty))
                throw MDIFormRunRefusal.For("MDIForm (control hidden at load)");
        }
    }

    internal static MdiFormLayout? Of(Control control) =>
        RuntimePaint.Form(control)?.Context.MdiLayout;

    internal VBPictureBox[] ResizeClient(bool preserveScrollBars = false)
    {
        var plan = Plan(resizeHidden: true);
        var resized = Apply(plan, preserveScrollBars);
        return picturesByEdge.Where(resized.Contains).ToArray();
    }

    internal void RaiseInitialResize() => RaiseResize(picturesByEdge);

    internal static void RaiseResize(IEnumerable<VBPictureBox> controls)
    {
        foreach (var control in controls)
            control.ExecuteSub(RuntimePaint.ResizeEvent);
    }

    internal bool TryAssign(VBPictureBox control, PropertyClass property, object? value)
    {
        if (property != VBProperties.VisibleProperty && property != VBProperties.WidthProperty && property != VBProperties.HeightProperty)
            return false;
        if (!pictures.Any(picture => picture.Control == control))
            return false;

        if (property == VBProperties.VisibleProperty)
        {
            var visible = (bool)value!;
            var plan = Plan(changed: control, visibility: visible);
            if (plan.Changed.Length > 1)
                throw MDIFormRunRefusal.For("MDIForm (PictureBox Visible assignment)");
            VBVisibility.Set(control, visible);
            var resized = Apply(plan);
            RaiseResize(resized);
            return true;
        }

        // Step 4 settles the order only when the top at an earlier TabIndex and one left PictureBox resize.
        var planAfterSize = Plan(changed: control, thickness: (double)value!);
        var top = pictures.FirstOrDefault(picture => picture.Edge == VBAlign.vbAlignTop).Control;
        var left = pictures.FirstOrDefault(picture => picture.Edge == VBAlign.vbAlignLeft).Control;
        if (property != VBProperties.HeightProperty || control != top || left is null
            || !planAfterSize.Changed.SequenceEqual(new[] { control, left }))
            throw MDIFormRunRefusal.For($"MDIForm (PictureBox {property.Name} assignment)");

        Apply(planAfterSize);
        RaiseResize([left, control]);
        return true;
    }

    private sealed record PlanResult(Rect Workspace, Rect[] Bounds, VBPictureBox[] Changed);

    private PlanResult Plan(bool resizeHidden = false, VBPictureBox? changed = null, bool? visibility = null,
        double? thickness = null)
    {
        var entries = pictures.Select(picture => new AlignedControlLayout.Entry(picture.Control, picture.Edge,
            picture.Control == changed && visibility is { } visible ? visible : VBVisibility.GetOwn(picture.Control),
            picture.Control == changed && thickness is { } size ? size
                : picture.Edge == VBAlign.vbAlignLeft ? picture.Control.Width : picture.Control.Height)).ToArray();
        var bounds = new Rect[entries.Length];
        var client = new Size(ControlPositions.WindowPixels(window, false),
            Math.Max(0, ControlPositions.WindowPixels(window, true) - (menu.IsVisible ? menu.Height : 0)));
        var remaining = AlignedControlLayout.Place(client, entries, bounds, resizeHidden);
        var resized = new List<VBPictureBox>();
        for (var i = 0; i < pictures.Count; i++)
        {
            var control = pictures[i].Control;
            if (bounds[i].Width != control.Width || bounds[i].Height != control.Height)
                resized.Add(control);
        }
        return new PlanResult(remaining, bounds, [.. resized]);
    }

    private VBPictureBox[] Apply(PlanResult plan, bool preserveScrollBars = false)
    {
        for (var i = 0; i < pictures.Count; i++)
            pictures[i].Control.SetAlignedBounds(plan.Bounds[i]);
        workspace.SetArea(plan.Workspace, preserveScrollBars);
        return plan.Changed;
    }
}
