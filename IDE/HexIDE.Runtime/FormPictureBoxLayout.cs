using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime;

// Ordinary-form PictureBox alignment measured in VB6 SP6, native and p-code (#7126, oracle PR #7166).
internal sealed class FormPictureBoxLayout(Window window, Menu menu, Canvas canvas, (VBPictureBox Control, VBAlign Edge)[] pictures)
{
    private bool raisedInitialResize;

    internal static FormPictureBoxLayout? Create(Window window, Menu menu, Canvas canvas,
        IReadOnlyDictionary<ComponentInstance, Control> placed, IReadOnlyList<string> carriedBlocks)
    {
        var pictures = new SortedDictionary<(VBAlign Edge, double Position), VBPictureBox>();
        foreach (var (component, control) in placed)
        {
            // #7168 measured that a Frame drops its PictureBox's Align. It therefore leaves the form's own
            // alignment alone, inferred because the measured form had no boxes outside the Frame.
            if (control is VBPictureBox { IsInFrame: true })
                continue;
            var edge = component.GetPropertyOrDefault(VBProperties.AlignProperty);
            if (control is VBPictureBox picture && edge != VBAlign.vbNone)
            {
                if (picture.Parent != canvas
                    || edge is not (VBAlign.vbAlignTop or VBAlign.vbAlignBottom or VBAlign.vbAlignLeft or VBAlign.vbAlignRight)
                    || !pictures.TryAdd((edge, AlignedControlLayout.SavedPosition(component, edge)), picture))
                    return null;
            }
            else if (edge != VBAlign.vbNone
                || control is VBToolbar { LoadedAlign: not 0 }
                || UserControlMembers.TryGet(control, "Align", out var align) && align.Value is short value && value != 0
                || component.UnknownRawProperties.Any(property => property.Lines.Any(HasSavedAlignment)))
                return null;
        }

        if (pictures.Count == 0 && !placed.Values.Any(control => control is VBPictureBox && control.Parent == canvas))
            return null;
        return carriedBlocks.Any(block => block.Split('\n').Any(HasSavedAlignment))
            ? null
            : new FormPictureBoxLayout(window, menu, canvas, pictures.Select(picture => (picture.Value, picture.Key.Edge)).ToArray());
    }

    internal static bool HasSavedAlignment(string line)
    {
        var equals = line.IndexOf('=');
        return equals >= 0 && line.AsSpan(0, equals).Trim().Equals("Align", StringComparison.OrdinalIgnoreCase)
            && VBLoader.DesignTimeValue(line[(equals + 1)..].Split('\'', 2)[0].Trim()).Value is not (0d or 0L);
    }

    internal static FormPictureBoxLayout? Of(Control control) =>
        RuntimePaint.Form(control)?.Context.PictureBoxLayout;

    // #9117: the first aligned box can arrive in Form_Load. It goes inside any already on this edge (#7168).
    internal void AlignTop(VBPictureBox control)
    {
        control.LoadedAlign = VBAlign.vbAlignTop;
        var index = Array.FindLastIndex(pictures, picture => picture.Edge == VBAlign.vbAlignTop) + 1;
        pictures = [.. pictures[..index], (control, VBAlign.vbAlignTop), .. pictures[index..]];
        Layout(raiseEvents: true);
    }

    // Apply the saved client's layout at load. The first event pass is at Show or a size assignment from VB.
    // A Visible assignment can also start that pass (#7168).
    internal void PlaceAtLoad()
    {
        // #922, oracle PR #6663: AutoSize supplies the top box's height and the form supplies its width.
        foreach (var (picture, edge) in pictures)
            if (edge == VBAlign.vbAlignTop && picture.AutoSize
                && PictureBoxComponentClass.AutoSizePixels(picture.PictureData, picture.ClientBorderStyle,
                    PictureBoxComponentClass.AutoSizeContext.Load) is { } fitted)
                picture.Height = fitted.Height;

        ResizeClient(raiseEvents: false);
    }

    internal bool TryFitTopBox(VBPictureBox control, double height)
    {
        if (control.Parent != canvas)
            return false;

        var index = Array.FindIndex(pictures, picture => picture.Control == control && picture.Edge == VBAlign.vbAlignTop);
        if (index < 0)
            return false;

        var shown = RuntimePaint.Form(control) is { IsShown: true };
        var grew = height > control.Height;
        // The layout leaves a hidden box the height it has, and gives it that when it shows.
        if (!VBVisibility.GetOwn(control))
            control.Height = height;
        Layout(raiseEvents: true, index, height);
        if (shown && grew)
            RuntimePaint.Post(control);
        return true;
    }

    internal void Shown()
    {
        if (!raisedInitialResize)
            ResizeClient(raiseEvents: true);
    }

    internal void ResizeClient(bool raiseEvents) => Layout(raiseEvents);

    internal PropertyClass? MoveThicknessProperty(VBPictureBox control, bool includesTop)
    {
        var index = Array.FindIndex(pictures, picture => picture.Control == control);
        if (index < 0)
            return null;

        var thickness = ThicknessProperty(pictures[index].Edge);
        if (SharesEdge(index) && (thickness == VBProperties.WidthProperty || includesTop))
            throw SharedEdgeRefusal("Move");
        return thickness;
    }

    private static PropertyClass ThicknessProperty(VBAlign edge) =>
        edge is VBAlign.vbAlignLeft or VBAlign.vbAlignRight ? VBProperties.WidthProperty : VBProperties.HeightProperty;

    private bool SharesEdge(int index) =>
        (index > 0 && pictures[index - 1].Edge == pictures[index].Edge)
        || (index + 1 < pictures.Length && pictures[index + 1].Edge == pictures[index].Edge);

    private static NotImplementedException SharedEdgeRefusal(string member) =>
        new($"PictureBox.{member} (Align, #7168)");

    internal bool TryAssign(VBPictureBox control, PropertyClass property, object? value)
    {
        var index = Array.FindIndex(pictures, picture => picture.Control == control);
        if (index < 0)
            return false;

        if (property == VBProperties.VisibleProperty)
        {
            var visible = (bool)value!;
            // Only a re-show is unsettled: a box already showing keeps its place, inferred in #7168.
            if (visible && SharesEdge(index) && !VBVisibility.GetOwn(control))
                throw SharedEdgeRefusal("Visible = True");
            VBVisibility.Set(control, visible);
            Layout(raiseEvents: true, index);
            return true;
        }

        // #7168 infers the same thickness and error 387 rules for a box on a shared edge.
        var thickness = ThicknessProperty(pictures[index].Edge);
        if (property == thickness)
        {
            Layout(raiseEvents: true, index, (double)value!);
            return true;
        }

        // #7168 measured error 387 along the edge and ignored position changes across it.
        var vertical = thickness == VBProperties.WidthProperty;
        if (property == (vertical ? VBProperties.HeightProperty : VBProperties.WidthProperty)
            || property == (vertical ? VBProperties.TopProperty : VBProperties.LeftProperty))
            throw new VBRunTimeException(new VBStandardError(387, $"'{property.Name}' property can't be set on this control"));

        var acrossEdge = property == (vertical ? VBProperties.LeftProperty : VBProperties.TopProperty);
        if (acrossEdge && SharesEdge(index))
            throw SharedEdgeRefusal(property.Name);
        return acrossEdge;
    }

    private void Layout(bool raiseEvents, int assigned = -1, double? thickness = null)
    {
        if (pictures.Length == 0)
            return;
        var client = new Size(ControlPositions.ClientPixels(window, false, menu), ControlPositions.ClientPixels(window, true, menu));
        var entries = new AlignedControlLayout.Entry[pictures.Length];
        var bounds = new Rect[pictures.Length];
        var resized = new bool[pictures.Length];
        for (var i = 0; i < pictures.Length; i++)
        {
            var (control, edge) = pictures[i];
            var size = i == assigned && thickness is { } sizeAssigned ? sizeAssigned
                : ThicknessProperty(edge) == VBProperties.WidthProperty ? control.Width : control.Height;
            // #7168 infers that a box saved hidden on a shared edge takes no space, as a box hidden later does.
            entries[i] = new AlignedControlLayout.Entry(control, edge, VBVisibility.GetOwn(control), size);
        }

        AlignedControlLayout.Place(client, entries, bounds, resizeHidden: true, repositionHiddenVertical: true);
        for (var i = 0; i < pictures.Length; i++)
        {
            var control = pictures[i].Control;
            resized[i] = bounds[i].Width != control.Width || bounds[i].Height != control.Height;
            control.SetAlignedBounds(bounds[i]);
        }

        if (!raiseEvents)
            return;

        var initialResize = !raisedInitialResize;
        raisedInitialResize = true;
        for (var start = 0; start < entries.Length;)
        {
            var end = start + 1;
            while (end < entries.Length && entries[end].Edge == entries[start].Edge)
                end++;

            // The visible left box resized before the hidden one in FormS's second run (#7168).
            RaiseResize(start, end, visible: true);
            RaiseResize(start, end, visible: false);
            start = end;
        }

        if (assigned >= 0 && resized[assigned])
            entries[assigned].Control.ExecuteSub(RuntimePaint.ResizeEvent);

        void RaiseResize(int start, int end, bool visible)
        {
            for (var i = start; i < end; i++)
                if (entries[i].Visible == visible && (initialResize || (i != assigned && resized[i])))
                    entries[i].Control.ExecuteSub(RuntimePaint.ResizeEvent);
        }
    }
}
