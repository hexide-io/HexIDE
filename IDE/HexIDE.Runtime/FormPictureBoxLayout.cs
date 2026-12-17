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
internal sealed class FormPictureBoxLayout(Window window, Menu menu, (VBPictureBox Control, VBAlign Edge)[] pictures)
{
    private bool raisedInitialResize;

    internal static FormPictureBoxLayout? Create(Window window, Menu menu, Canvas canvas,
        IReadOnlyDictionary<ComponentInstance, Control> placed, IReadOnlyList<string> carriedBlocks)
    {
        var pictures = new SortedDictionary<VBAlign, VBPictureBox>();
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
                    || !pictures.TryAdd(edge, picture))
                    return null;
            }
            else if (edge != VBAlign.vbNone
                || control is VBToolbar { LoadedAlign: not 0 }
                || UserControlMembers.TryGet(control, "Align", out var align) && align.Value is short value && value != 0
                || component.UnknownRawProperties.Any(property => property.Lines.Any(HasSavedAlignment)))
                return null;
        }

        return pictures.Count == 0 || carriedBlocks.Any(block => block.Split('\n').Any(HasSavedAlignment))
            ? null
            : new FormPictureBoxLayout(window, menu, pictures.Select(picture => (picture.Value, picture.Key)).ToArray());
    }

    private static bool HasSavedAlignment(string line)
    {
        var equals = line.IndexOf('=');
        return equals >= 0 && line.AsSpan(0, equals).Trim().Equals("Align", StringComparison.OrdinalIgnoreCase)
            && VBLoader.DesignTimeValue(line[(equals + 1)..].Split('\'', 2)[0].Trim()).Value is not (0d or 0L);
    }

    internal static FormPictureBoxLayout? Of(Control control) =>
        RuntimePaint.Form(control)?.Context.PictureBoxLayout;

    // Apply the saved client's layout at load. The first event pass is at Show or a size assignment from VB.
    // A Visible assignment can also start that pass (#7168).
    internal void PlaceAtLoad() => ResizeClient(raiseEvents: false);

    internal void Shown()
    {
        if (!raisedInitialResize)
            ResizeClient(raiseEvents: true);
    }

    internal void ResizeClient(bool raiseEvents) => Layout(raiseEvents);

    internal PropertyClass? ThicknessProperty(VBPictureBox control)
    {
        var index = Array.FindIndex(pictures, picture => picture.Control == control);
        return index < 0 ? null : ThicknessProperty(pictures[index].Edge);
    }

    private static PropertyClass ThicknessProperty(VBAlign edge) =>
        edge is VBAlign.vbAlignLeft or VBAlign.vbAlignRight ? VBProperties.WidthProperty : VBProperties.HeightProperty;

    internal bool TryAssign(VBPictureBox control, PropertyClass property, object? value)
    {
        var index = Array.FindIndex(pictures, picture => picture.Control == control);
        if (index < 0)
            return false;

        if (property == VBProperties.VisibleProperty)
        {
            VBVisibility.Set(control, (bool)value!);
            Layout(raiseEvents: true, index);
            return true;
        }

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

        return property == (vertical ? VBProperties.LeftProperty : VBProperties.TopProperty);
    }

    private void Layout(bool raiseEvents, int assigned = -1, double? thickness = null)
    {
        var client = new Size(ControlPositions.ClientPixels(window, false, menu), ControlPositions.ClientPixels(window, true, menu));
        var entries = new AlignedControlLayout.Entry[pictures.Length];
        Span<Rect> bounds = stackalloc Rect[pictures.Length];
        Span<bool> resized = stackalloc bool[pictures.Length];
        for (var i = 0; i < pictures.Length; i++)
        {
            var (control, edge) = pictures[i];
            var size = i == assigned && thickness is { } sizeAssigned ? sizeAssigned
                : ThicknessProperty(edge) == VBProperties.WidthProperty ? control.Width : control.Height;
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
        for (var i = 0; i < pictures.Length; i++)
            if (initialResize || (i != assigned && resized[i]))
                pictures[i].Control.ExecuteSub(RuntimePaint.ResizeEvent);

        if (assigned >= 0 && resized[assigned])
            pictures[assigned].Control.ExecuteSub(RuntimePaint.ResizeEvent);
    }
}
