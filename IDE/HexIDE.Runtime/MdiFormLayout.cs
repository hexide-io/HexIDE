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
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime;

internal sealed class MdiFormLayout(Window window, Menu menu, MdiWorkspace workspace,
    IReadOnlyList<(Control Control, VBAlign Edge, double Position)> reversedFileOrder)
{
    // #7168 measured edge order for Show and form resizes. The assignment checks still use reversed file order.
    // rc, rc2 and rd measured the order within an edge. Hidden boxes follow the stack order by inference.
    private readonly (Control Control, VBAlign Edge, double Position)[] controls = reversedFileOrder
        .OrderBy(entry => entry.Edge).ThenBy(entry => entry.Position).ToArray();

    private readonly HashSet<VBAlign> sharedEdges = reversedFileOrder.GroupBy(entry => entry.Edge)
        .Where(edge => edge.Count() > 1).Select(edge => edge.Key).ToHashSet();

    private bool initialResizeRaised;

    internal static bool ScrollBarsEnabled(ComponentInstance root) =>
        VBLoader.RawNumber(root, "ScrollBars") != 0
        && !root.UnknownRawProperties.Any(property => property.Name.Equals("ScrollBars", StringComparison.OrdinalIgnoreCase)
            && property.Lines.Any(line => line[(line.IndexOf('=') + 1)..].Split('\'')[0].Trim()
                .Equals("False", StringComparison.OrdinalIgnoreCase)));

    internal static VBAlign SavedEdge(ComponentInstance component)
    {
        if (component.BaseClass is not StatusBarComponentClass)
            return component.GetPropertyOrDefault(VBProperties.AlignProperty);
        if (component.TryGetProperty(VBProperties.AlignProperty, out var edge))
            return edge;
        // st0 in the MDI alignment oracle loads on top. An unreadable saved Align still refuses.
        return component.UnknownRawProperties.Any(property => property.Name.Equals("Align", StringComparison.OrdinalIgnoreCase))
            ? VBAlign.vbNone : VBAlign.vbAlignTop;
    }

    // VB6 SP6, native and p-code: docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md.
    internal static void CheckControls(FormDefinition definition, ComponentInstance root)
    {
        var edges = new Dictionary<VBAlign, List<(IComponentClass Type, double Position, string? ToolbarArray)>>();
        var hasWindowList = false;
        foreach (var component in definition.Components)
        {
            foreach (var block in component.PreservedChildSubtrees)
            {
                var begin = block.Text.AsSpan().TrimStart();
                var end = begin.IndexOfAny('\r', '\n');
                var type = (end < 0 ? begin : begin[..end]).ToString().Split((char[]?)null,
                    StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1) ?? component.BaseClass.VBTypeName;
                // Nested carried blocks stay refused until #7528 hosts them in their saved container, as #7504 does on an ordinary form.
                if (!ReferenceEquals(component, root))
                    throw MDIFormRunRefusal.For(RefusedShape(type, component));

                if (!type.Equals(ToolbarComponentClass.Instance.VBTypeName, StringComparison.OrdinalIgnoreCase))
                {
                    var (carried, _) = new VbFrmFormatDeserializer().Deserialize(block.Text);
                    var align = carried.PropertyAssignments.LastOrDefault(property =>
                        property.Key.Equals("Align", StringComparison.OrdinalIgnoreCase)).Value;
                    // VB6 allows only aligned controls and controls invisible at run time directly on an MDI form.
                    // A VB6-saved block with no alignment there is invisible at run time (#7500).
                    if (align is null or 0)
                        continue;
                    throw MDIFormRunRefusal.For(RefusedShape(type, component));
                }

                var (toolbar, _) = new VbFrmFormatDeserializer().Deserialize(block.Text);
                var properties = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                foreach (var (name, value) in toolbar.PropertyAssignments)
                    properties[name] = value;
                if (toolbar.SubComponents.Any(child => child.Type.Equals("VB.Label", StringComparison.OrdinalIgnoreCase)
                    || child.Type.Equals("VB.Image", StringComparison.OrdinalIgnoreCase)
                    || child.Type.Equals("VB.Line", StringComparison.OrdinalIgnoreCase)
                    || child.Type.Equals("VB.Shape", StringComparison.OrdinalIgnoreCase)))
                    throw MDIFormRunRefusal.For("MDIForm (Toolbar hosting controls)");
                var inArray = properties.ContainsKey("Index");
                if (inArray && toolbar.SubComponents.Count > 0)
                    throw MDIFormRunRefusal.For("MDIForm (Toolbar in a control array)");
                var savedAlign = properties.GetValueOrDefault("Align", 0);
                if (savedAlign is 2 && toolbar.SubComponents.Count > 0)
                    throw MDIFormRunRefusal.For("MDIForm (Toolbar hosting controls)");
                if (savedAlign is not int toolbarAlign || toolbarAlign is not (1 or 2))
                    throw MDIFormRunRefusal.For($"MDIForm (Toolbar Align {savedAlign})");
                var hasButtons = properties.GetValueOrDefault("Buttons") is Dictionary<string, object> buttons
                    && buttons.GetValueOrDefault("NumButtons") is int count && count > 0;
                var style = properties.GetValueOrDefault("Style", 0);
                if (!hasButtons && style is not 0)
                {
                    if (style is not 1)
                        throw MDIFormRunRefusal.For($"MDIForm (empty Toolbar Style {style})");
                    if (properties.GetValueOrDefault("ButtonHeight") is not int buttonHeight
                        || VBToolbar.SavedFlatEmptyHeight(buttonHeight) is null)
                        throw MDIFormRunRefusal.For("MDIForm (empty Toolbar Style 1)", 7268);
                }
                var toolbarEdge = (VBAlign)toolbarAlign;
                CheckEdge(toolbarEdge, ToolbarComponentClass.Instance,
                    AlignedControlLayout.SavedPosition(toolbarEdge, SavedPixels("Top"), SavedPixels("Height"), 0, 0),
                    properties.GetValueOrDefault("Visible") is not 0, inArray ? toolbar.Name : null);

                double SavedPixels(string name) => properties.GetValueOrDefault(name) switch
                {
                    int twips => twips / VBScaleModeExtensions.PixelToTwips,
                    double twips => twips / VBScaleModeExtensions.PixelToTwips,
                    _ => 0,
                };
            }

            switch (component.BaseClass)
            {
                case MDIFormRootClass:
                    continue;
                case MenuComponentClass:
                    if (component.GetPropertyOrDefault(VBProperties.WindowListProperty))
                    {
                        if (hasWindowList || !VBLoader.TopLevelMenus(definition).Contains(component))
                            throw MDIFormRunRefusal.For("Menu.WindowList (MDI form)");
                        hasWindowList = true;
                    }
                    continue;
                case TimerComponentClass or CommonDialogComponentClass or ImageListComponentClass:
                    continue;
                case PictureBoxComponentClass when ReferenceEquals(component.Container, root) || component.Container is null:
                case StatusBarComponentClass when ReferenceEquals(component.Container, root) || component.Container is null:
                    break;
                default:
                    // A project control whose .ctl didn't load is a placeholder for the same type (#7534).
                    if (component.BaseClass is not (UserControlComponentClass or PlaceholderComponentClass)
                        && component.GetPropertyOrDefault(VBProperties.AlignProperty) == VBAlign.vbNone
                        && VBLoader.RawNumber(component, "Align") is null or 0
                        && IsInsideAlignedPictureBox(component))
                        continue;
                    var name = component.Container is null || ReferenceEquals(component.Container, root)
                        ? component.BaseClass.Name : ClassName(component);
                    throw MDIFormRunRefusal.For(RefusedShape(name, component.Container));
            }

            var edge = SavedEdge(component);
            if (component.BaseClass is StatusBarComponentClass)
            {
                if (edge is not (VBAlign.vbAlignTop or VBAlign.vbAlignBottom or VBAlign.vbAlignLeft or VBAlign.vbAlignRight))
                    throw MDIFormRunRefusal.For($"MDIForm (StatusBar Align {(int)edge})");
            }
            else if (edge is not (VBAlign.vbAlignTop or VBAlign.vbAlignBottom or VBAlign.vbAlignLeft or VBAlign.vbAlignRight))
                throw MDIFormRunRefusal.For($"MDIForm (PictureBox Align {(int)edge})");
            else if (edge == VBAlign.vbAlignRight && component.IsControlArrayElement)
                throw MDIFormRunRefusal.For("MDIForm (aligned PictureBox array on the right edge)");

            CheckEdge(edge, component.BaseClass, AlignedControlLayout.SavedPosition(component, edge),
                component.GetPropertyOrDefault(VBProperties.VisibleProperty));
        }

        if (edges.ContainsKey(VBAlign.vbAlignLeft) && edges.TryGetValue(VBAlign.vbAlignRight, out var right)
            && right.Any(entry => entry.Type is PictureBoxComponentClass))
            throw MDIFormRunRefusal.For("MDIForm (aligned controls on the left and right edges)");

        bool IsInsideAlignedPictureBox(ComponentInstance component)
        {
            for (var container = component.Container; container is not null && !ReferenceEquals(container, root);
                container = container.Container)
            {
                if (container.BaseClass is PictureBoxComponentClass
                    && (container.Container is null || ReferenceEquals(container.Container, root)))
                    return container.GetPropertyOrDefault(VBProperties.AlignProperty) != VBAlign.vbNone;
            }
            return false;
        }

        string RefusedShape(string type, ComponentInstance? container) =>
            container is null || ReferenceEquals(container, root)
                ? $"MDIForm ({type})"
                : $"MDIForm ({type} inside {ClassName(container)})";

        static string ClassName(ComponentInstance component)
        {
            var type = component.BaseClass.VBTypeName;
            return type[(type.LastIndexOf('.') + 1)..];
        }

        void CheckEdge(VBAlign edge, IComponentClass type, double position, bool visible, string? toolbarArray = null)
        {
            // rd's hidden PH occupies no space. A PictureBox alone on its edge follows that rule by inference.
            if (!visible && type is not PictureBoxComponentClass)
                throw MDIFormRunRefusal.For("MDIForm (control hidden at load)");

            if (!edges.TryGetValue(edge, out var stack))
                edges.Add(edge, stack = []);
            if (stack.Count > 0)
            {
                if (edge != VBAlign.vbAlignBottom
                    && (type is StatusBarComponentClass || stack.Any(entry => entry.Type is StatusBarComponentClass)))
                {
                    var side = edge switch
                    {
                        VBAlign.vbAlignTop => "top",
                        VBAlign.vbAlignLeft => "left",
                        _ => "right",
                    };
                    throw MDIFormRunRefusal.For($"MDIForm (StatusBar sharing the {side} edge)");
                }
                if (edge == VBAlign.vbAlignLeft)
                    throw MDIFormRunRefusal.For("MDIForm (two aligned controls on the left edge)");
                if (edge == VBAlign.vbAlignRight)
                    throw MDIFormRunRefusal.For("MDIForm (two aligned controls on the right edge)");
                if (edge == VBAlign.vbAlignBottom
                    && (type is ToolbarComponentClass || stack.Any(entry => entry.Type is ToolbarComponentClass))
                    && (toolbarArray is null || stack.Any(entry => !string.Equals(entry.ToolbarArray, toolbarArray, StringComparison.OrdinalIgnoreCase))))
                    throw MDIFormRunRefusal.For("MDIForm (Toolbar sharing the bottom edge)");
                if (type is StatusBarComponentClass && stack.Any(entry => entry.Type is StatusBarComponentClass))
                    throw MDIFormRunRefusal.For("MDIForm (two StatusBars on the bottom edge)");
                if (stack.Any(entry => entry.Position == position))
                    throw MDIFormRunRefusal.For("MDIForm (aligned controls with the same saved position)");
            }
            stack.Add((type, position, toolbarArray));
        }
    }

    internal static MdiFormLayout? Of(Control control) =>
        RuntimePaint.Form(control)?.Context.MdiLayout;

    internal static MdiFormLayout? OfBar(Control control) =>
        control is VBToolbar or VBStatusBar && Of(control) is { } layout && layout.Contains(control) ? layout : null;

    private bool Contains(Control control) => controls.Any(entry => entry.Control == control);

    internal bool SharesEdge(Control control) =>
        controls.Any(entry => entry.Control == control && sharedEdges.Contains(entry.Edge));

    internal bool IsRightAligned(VBPictureBox control) =>
        controls.Any(entry => entry.Control == control && entry.Edge == VBAlign.vbAlignRight);

    internal VBPictureBox[] ResizeClient(bool preserveScrollBars = false)
    {
        var client = ClientSize();
        // LayoutHeight uses the width when the existing button layout wraps a row.
        foreach (var (control, _, _) in controls)
            if (control is VBToolbar toolbar)
                toolbar.Width = client.Width;
        return Apply(Plan(client, resizeHidden: true), preserveScrollBars);
    }

    internal void RaiseInitialResize()
    {
        RaiseResize(controls.Select(entry => entry.Control).OfType<VBPictureBox>());
        initialResizeRaised = true;
    }

    internal static void RaiseResize(IEnumerable<VBPictureBox> controls)
    {
        foreach (var control in controls)
            control.ExecuteSub(RuntimePaint.ResizeEvent);
    }

    internal bool TryAssign(VBPictureBox control, PropertyClass property, object? value)
    {
        if (property == VBProperties.TopProperty || property == VBProperties.LeftProperty)
        {
            if (IsRightAligned(control))
                throw MDIFormRunRefusal.For($"MDIForm (PictureBox {property.Name} on the right edge)");
            if (SharesEdge(control))
                throw MDIFormRunRefusal.For($"MDIForm (PictureBox {property.Name} on a shared edge)");
            return false;
        }
        if (property != VBProperties.VisibleProperty && property != VBProperties.WidthProperty && property != VBProperties.HeightProperty)
            return false;
        if (!Contains(control))
            return false;

        if (property == VBProperties.VisibleProperty)
        {
            var visible = (bool)value!;
            if (!ShouldSetVisibility(control, visible, "PictureBox"))
                return true;
            var plan = Plan(ClientSize(), changed: control, visibility: visible);
            if (plan.Changed.Length > 1)
                throw MDIFormRunRefusal.For("MDIForm (PictureBox Visible assignment)");
            VBVisibility.Set(control, visible);
            var resized = Apply(plan);
            RaiseResize(resized);
            return true;
        }

        var planAfterSize = Plan(ClientSize(), changed: control, thickness: (double)value!);
        if (property == VBProperties.HeightProperty && SharesEdge(control)
            && planAfterSize.Changed.All(picture => picture == control))
        {
            RaiseResize(Apply(planAfterSize));
            return true;
        }

        // #7495 ta and tb: changing the right box's Width raises only its Resize.
        if (property == VBProperties.WidthProperty && initialResizeRaised && IsRightAligned(control)
            && planAfterSize.Changed is [var picture] && picture == control
            && OtherBoundsUnchanged(control, planAfterSize.Bounds))
        {
            RaiseResize(Apply(planAfterSize));
            return true;
        }

        // Step 4 settles the order only when the top at an earlier TabIndex and one left PictureBox resize.
        // #7495 ta measures the same order with the PictureBox on the right edge.
        // tc measures that same pair of Resize events with the saved file order reversed.
        var top = controls.FirstOrDefault(entry => entry.Edge == VBAlign.vbAlignTop).Control;
        var (side, edge, _) = controls.FirstOrDefault(entry => entry.Edge is VBAlign.vbAlignLeft or VBAlign.vbAlignRight);
        var order = edge == VBAlign.vbAlignRight ? controls : reversedFileOrder;
        if (property != VBProperties.HeightProperty || SharesEdge(control) || control != top || side is not VBPictureBox sideBox
            || !order.Select(entry => entry.Control).OfType<VBPictureBox>()
                .Where(planAfterSize.Changed.Contains).SequenceEqual(new[] { control, sideBox }))
            throw MDIFormRunRefusal.For($"MDIForm (PictureBox {property.Name} assignment)");

        Apply(planAfterSize);
        RaiseResize([sideBox, control]);
        return true;
    }

    internal void SetBarVisible(Control control, bool visible)
    {
        if (!ShouldSetVisibility(control, visible, control is VBToolbar ? "Toolbar" : "StatusBar"))
            return;
        var plan = Plan(ClientSize(), changed: control, visibility: visible);
        VBVisibility.Set(control, visible);
        RaiseResize(Apply(plan));
    }

    private bool ShouldSetVisibility(Control control, bool visible, string type)
    {
        if (!visible || !SharesEdge(control))
            return true;
        if (!VBVisibility.GetOwn(control))
            throw MDIFormRunRefusal.For($"MDIForm ({type} shown again on a shared edge)");
        return false;
    }

    private sealed record PlanResult(Rect Workspace, Rect[] Bounds, VBPictureBox[] Changed);

    private Size ClientSize() => new(ControlPositions.WindowPixels(window, false),
        Math.Max(0, ControlPositions.WindowPixels(window, true) - (menu.IsVisible ? menu.Height : 0)));

    private PlanResult Plan(Size client, bool resizeHidden = false, Control? changed = null, bool? visibility = null,
        double? thickness = null)
    {
        var entries = controls.Select(entry => new AlignedControlLayout.Entry(entry.Control, entry.Edge,
            entry.Control == changed && visibility is { } visible ? visible : VBVisibility.GetOwn(entry.Control),
            entry.Control == changed && thickness is { } size ? size
                : entry.Control is VBToolbar toolbar ? toolbar.LayoutHeight / 15d
                : entry.Edge is VBAlign.vbAlignLeft or VBAlign.vbAlignRight ? entry.Control.Width : entry.Control.Height)).ToArray();
        var bounds = new Rect[entries.Length];
        var remaining = AlignedControlLayout.Place(client, entries, bounds, resizeHidden, stackHiddenOnEdges: sharedEdges);
        var resized = new List<VBPictureBox>();
        for (var i = 0; i < controls.Length; i++)
        {
            if (controls[i].Control is VBPictureBox picture
                && (bounds[i].Width != picture.Width || bounds[i].Height != picture.Height))
                resized.Add(picture);
        }
        return new PlanResult(remaining, bounds, [.. resized]);
    }

    private bool OtherBoundsUnchanged(Control changed, Rect[] bounds)
    {
        for (var i = 0; i < controls.Length; i++)
        {
            var control = controls[i].Control;
            if (control != changed && bounds[i] != new Rect(Canvas.GetLeft(control), Canvas.GetTop(control), control.Width, control.Height))
                return false;
        }
        return true;
    }

    private VBPictureBox[] Apply(PlanResult plan, bool preserveScrollBars = false)
    {
        for (var i = 0; i < controls.Length; i++)
        {
            var control = controls[i].Control;
            var bounds = plan.Bounds[i];
            if (control is VBPictureBox picture)
                picture.SetAlignedBounds(bounds);
            else
            {
                Canvas.SetLeft(control, bounds.X);
                Canvas.SetTop(control, bounds.Y);
                control.Width = bounds.Width;
                control.Height = bounds.Height;
            }
        }
        workspace.SetArea(plan.Workspace, preserveScrollBars);
        return plan.Changed;
    }
}
