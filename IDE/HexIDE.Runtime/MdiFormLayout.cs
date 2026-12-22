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
using HexIDE.Runtime.Interpreter;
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

    private readonly VBPictureBox? rightBox = reversedFileOrder.Where(entry => entry.Edge == VBAlign.vbAlignRight)
        .Select(entry => entry.Control).OfType<VBPictureBox>().FirstOrDefault();

    internal bool HasRightPictureBox => rightBox is not null;

    private bool initialResizeFinished;
    private Size appliedWindowSize;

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
        var pictures = new List<ComponentInstance>();
        var hasWindowList = false;
        foreach (var component in definition.Components)
        {
            foreach (var block in component.PreservedChildSubtrees)
            {
                var begin = block.Text.AsSpan().TrimStart();
                var end = begin.IndexOfAny('\r', '\n');
                var type = (end < 0 ? begin : begin[..end]).ToString().Split((char[]?)null,
                    StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1) ?? component.BaseClass.VBTypeName;
                if (!ReferenceEquals(component, root))
                {
                    if (IsInsideAlignedPictureBox(component))
                        continue;
                    throw MDIFormRunRefusal.For(RefusedShape(type, component));
                }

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
                        && IsInsideAlignedPictureBox(component.Container))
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

            if (component.BaseClass is PictureBoxComponentClass)
                pictures.Add(component);
            CheckEdge(edge, component.BaseClass, AlignedControlLayout.SavedPosition(component, edge),
                component.GetPropertyOrDefault(VBProperties.VisibleProperty));
        }

        if (edges.TryGetValue(VBAlign.vbAlignRight, out var right) && right.Any(entry => entry.Type is PictureBoxComponentClass))
        {
            if (edges.ContainsKey(VBAlign.vbAlignLeft))
                throw MDIFormRunRefusal.For("MDIForm (aligned controls on the left and right edges)");
            if ((VBLoader.RawNumber(root, "WindowState") ?? 0) != 0)
                throw RightBoxRefusal("saved WindowState");
            // #7495 ta, tb and tc: all three boxes, in either saved order, or just the right box.
            var savedOrder = pictures.Select(SavedEdge).ToArray();
            if (edges.Count != pictures.Count || edges.Values.Any(stack => stack.Count != 1)
                || savedOrder is not ([VBAlign.vbAlignRight]
                or [VBAlign.vbAlignRight, VBAlign.vbAlignBottom, VBAlign.vbAlignTop]
                or [VBAlign.vbAlignTop, VBAlign.vbAlignBottom, VBAlign.vbAlignRight]))
                throw RightBoxRefusal("PictureBox", "layout");
            foreach (var picture in pictures)
            {
                if (picture.GetPropertyOrDefault(VBProperties.AutoSizeProperty))
                    throw RightBoxRefusal("PictureBox", "AutoSize");
                if (!picture.GetPropertyOrDefault(VBProperties.VisibleProperty))
                    throw RightBoxRefusal("PictureBox", "Visible");
                if (picture.IsControlArrayElement)
                    throw RightBoxRefusal("PictureBox", "array");
                if (picture.ContainedControls.Count != 0 || picture.PreservedChildSubtrees.Count != 0)
                    throw RightBoxRefusal("PictureBox", "contents");
            }
            if (root.PreservedChildSubtrees.Count != 0 || definition.Components.Any(component =>
                    !ReferenceEquals(component, root) && !pictures.Contains(component)
                    && component.BaseClass is not (MenuComponentClass or TimerComponentClass or CommonDialogComponentClass
                        or ImageListComponentClass)))
                throw RightBoxRefusal("control", "at load");
        }

        bool IsInsideAlignedPictureBox(ComponentInstance? owner)
        {
            for (var container = owner; container is not null && !ReferenceEquals(container, root);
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

    internal enum ClientChange { Load, Show, FormResize, MenuBar, ToolbarStyle }

    internal VBPictureBox[] ResizeClient(ClientChange change, bool preserveScrollBars = false)
    {
        if (HasRightPictureBox)
        {
            var size = WindowSize();
            TryRightBoxLayoutChange(window, change.ToString(), requestedSize: size);
            if (change is ClientChange.Show or ClientChange.FormResize
                && appliedWindowSize.Width != size.Width && menu is VBMenuBar bar)
                bar.Rewrap(size.Width);
            appliedWindowSize = size;
        }
        var client = ClientSize();
        // LayoutHeight uses the width when the existing button layout wraps a row.
        foreach (var (control, _, _) in controls)
            if (control is VBToolbar toolbar)
                toolbar.Width = client.Width;
        return Apply(Plan(client, resizeHidden: true), preserveScrollBars);
    }

    internal void RaiseInitialResize() =>
        RaiseResize(controls.Select(entry => entry.Control).OfType<VBPictureBox>());

    internal void InitialResizeFinished() => initialResizeFinished = true;

    internal static void RaiseResize(IEnumerable<VBPictureBox> controls)
    {
        foreach (var control in controls)
            control.ExecuteSub(RuntimePaint.ResizeEvent);
    }

    internal bool TryAssign(VBPictureBox control, PropertyClass property, object? value)
    {
        if ((ControlPositions.IsPosition(property) || property == VBProperties.VisibleProperty)
            && TryRightBoxLayoutChange(control, property.Name, value is double size ? size : null))
            return true;
        if (property == VBProperties.TopProperty || property == VBProperties.LeftProperty)
        {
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

        // Step 4 settles the order only when the top at an earlier TabIndex and one left PictureBox resize.
        var top = controls.FirstOrDefault(entry => entry.Edge == VBAlign.vbAlignTop).Control;
        var side = controls.FirstOrDefault(entry => entry.Edge == VBAlign.vbAlignLeft).Control;
        if (property != VBProperties.HeightProperty || SharesEdge(control) || control != top || side is not VBPictureBox sideBox
            || !reversedFileOrder.Select(entry => entry.Control).OfType<VBPictureBox>()
                .Where(planAfterSize.Changed.Contains).SequenceEqual(new[] { control, sideBox }))
            throw MDIFormRunRefusal.For($"MDIForm (PictureBox {property.Name} assignment)");

        Apply(planAfterSize);
        RaiseResize([sideBox, control]);
        return true;
    }

    internal void CheckFormSizeAssignment(bool vertical, double pixels)
    {
        var size = WindowSize();
        var requested = vertical ? size.WithHeight(pixels) : size.WithWidth(pixels);
        // A change of less than a pixel reads back as assigned. ta and tb measured growth only.
        if (requested == size)
            throw RightBoxRefusal(nameof(ClientChange.FormResize));
        TryRightBoxLayoutChange(window, nameof(ClientChange.FormResize), requestedSize: requested);
    }

    internal void CheckWindowChange(string member) => TryRightBoxLayoutChange(window, member);

    internal void RestoreWindowSize(WindowState state)
    {
        window.SetCurrentValue(Window.WindowStateProperty, state);
        window.SetCurrentValue(Control.WidthProperty, FormFrame.RememberWindowSize(window, false, appliedWindowSize.Width));
        window.SetCurrentValue(Control.HeightProperty, FormFrame.RememberWindowSize(window, true, appliedWindowSize.Height));
    }

    internal bool TryRightBoxLayoutChange(Control control, string member, double? thickness = null, Size? requestedSize = null)
    {
        if (rightBox is null || (control != window && !Contains(control)))
            return false;

        switch (member)
        {
            case nameof(ClientChange.Load) when control == window:
                return false;
            // #7495 ta, tb and tc: first Show uses the saved placement. CheckControls gates the saved layout.
            // #7495 ta and tb: after Show, the form grows on one axis at a time without changing menu rows.
            case nameof(ClientChange.Show) or nameof(ClientChange.FormResize) when control == window && requestedSize is { } size:
                if (member == nameof(ClientChange.FormResize) && (!initialResizeFinished || size != appliedWindowSize
                    && !(size.Width > appliedWindowSize.Width && size.Height == appliedWindowSize.Height
                        || size.Height > appliedWindowSize.Height && size.Width == appliedWindowSize.Width)))
                    throw RightBoxRefusal(member);
                if (menu is VBMenuBar { IsVisible: true } bar && bar.RowCount(width: size.Width) != bar.AppliedRows)
                    throw RightBoxRefusal("Menu bar", "height change");
                return false;
            case nameof(ClientChange.MenuBar) when control == window:
                throw RightBoxRefusal("Menu bar", "height change");
            case "Width below 0" when control == rightBox:
            case "Left" or "Top" or "Move" when control == rightBox:
                throw MDIFormRunRefusal.For($"MDIForm (PictureBox {member} on the right edge)");
            // #7495 ta and tb: changing the right box's Width raises only its Resize.
            case "Width" when control == rightBox:
                if (initialResizeFinished && thickness is { } width)
                {
                    var plan = Plan(ClientSize(), changed: control, thickness: width);
                    if (plan.Changed is [var picture] && picture == control && OtherBoundsUnchanged(plan.Bounds, control))
                    {
                        RaiseResize(Apply(plan));
                        return true;
                    }
                }
                throw MDIFormRunRefusal.For("MDIForm (PictureBox Width assignment)");
            // #7495 ta measures the same order with the PictureBox on the right edge.
            // tc measures that same pair of Resize events with the saved file order reversed.
            case "Height" when control is VBPictureBox top && controls[0].Edge == VBAlign.vbAlignTop
                && control == controls[0].Control:
                if (initialResizeFinished && thickness is { } height)
                {
                    var plan = Plan(ClientSize(), changed: control, thickness: height);
                    if (plan.Changed is [var first, var second] && first == top && second == rightBox
                        && OtherBoundsUnchanged(plan.Bounds, top, rightBox))
                    {
                        Apply(plan);
                        RaiseResize([rightBox, top]);
                        return true;
                    }
                }
                throw MDIFormRunRefusal.For("MDIForm (PictureBox Height assignment)");
            default:
                throw control == window ? RightBoxRefusal(member)
                    : RightBoxRefusal(control is VBPictureBox ? "PictureBox" : VB6BuiltIns.ControlTypeName(control), member);
        }
    }

    private static MDIFormRunRefusal RightBoxRefusal(string type, string member) =>
        RightBoxRefusal($"{type} {member}");

    private static MDIFormRunRefusal RightBoxRefusal(string member) =>
        MDIFormRunRefusal.For($"MDIForm ({member} with a box on the right edge)");

    internal void SetBarVisible(Control control, bool visible)
    {
        TryRightBoxLayoutChange(control, "Visible");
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

    // In whole pixels: at a fractional scaling the platform reports an unchanged side up to half a pixel off.
    private Size WindowSize() => new(Math.Round(ControlPositions.WindowPixels(window, false)),
        Math.Round(ControlPositions.WindowPixels(window, true)));

    private Size ClientSize()
    {
        var size = HasRightPictureBox ? WindowSize()
            : new Size(ControlPositions.WindowPixels(window, false), ControlPositions.WindowPixels(window, true));
        return size.WithHeight(Math.Max(0, size.Height - (menu.IsVisible ? menu.Height : 0)));
    }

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

    private bool OtherBoundsUnchanged(Rect[] bounds, Control changed, Control? alsoChanged = null)
    {
        for (var i = 0; i < controls.Length; i++)
        {
            var control = controls[i].Control;
            if (control != changed && control != alsoChanged
                && bounds[i] != new Rect(Canvas.GetLeft(control), Canvas.GetTop(control), control.Width, control.Height))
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
