using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime;

// Ordinary-form StatusBar alignment measured in VB6 SP6, native and p-code (#7861).
internal sealed class FormStatusBarLayout(Window window, Menu menu, VBStatusBar bar, bool hasToolbarAtTopOrWithButtons)
{
    private int resizeDepth;
    private bool placedDuringResize;
    private bool useExistingTopAlignment;

    internal static FormStatusBarLayout? Create(Window window, Menu menu, Canvas canvas,
        IReadOnlyDictionary<ComponentInstance, Control> placed, IEnumerable<string> carriedBlocks)
    {
        var bars = placed.Where(entry => entry.Value is VBStatusBar).Take(2).ToArray();
        if (bars is not [{ Key: var component, Value: VBStatusBar bar }]
            || bar.Parent != canvas || VBProps.GetIndex(bar) is not null
            || !component.TryGetProperty(VBProperties.AlignProperty, out var edge)
            || edge is not (VBAlign.vbAlignTop or VBAlign.vbAlignBottom))
            return null;

        var hasToolbarAtTopOrWithButtons = false;
        foreach (var (other, control) in placed)
        {
            if (control == bar)
                continue;
            if (edge == VBAlign.vbAlignBottom && control is VBToolbar { LoadedAlign: 1 } && control.Parent == canvas)
            {
                hasToolbarAtTopOrWithButtons = true;
                continue;
            }
            if (other.GetPropertyOrDefault(VBProperties.AlignProperty) != VBAlign.vbNone
                || control is VBToolbar { LoadedAlign: not 0 }
                || UserControlMembers.TryGet(control, "Align", out var align) && align.Value is short value && value != 0
                || other.UnknownRawProperties.Any(property => property.Lines.Any(FormPictureBoxLayout.HasSavedAlignment)))
                return null;
            if (control is VBToolbar toolbar && toolbar.Buttons.Items.Count > 0)
                hasToolbarAtTopOrWithButtons = true;
        }
        if (carriedBlocks.Any(block => block.Split('\n').Any(FormPictureBoxLayout.HasSavedAlignment)))
            return null;

        var layout = new FormStatusBarLayout(window, menu, bar, hasToolbarAtTopOrWithButtons);
        bar.FormLayout = layout;
        layout.Place();
        return layout;
    }

    // Align 0 freezes the bar. Moving it to the top beside a Toolbar uses the existing shared-edge behavior.
    internal bool IsAligned => bar.Align == 2 || bar.Align == 1 && !useExistingTopAlignment;

    internal void AlignAssigned() => useExistingTopAlignment = bar.Align == 1 && hasToolbarAtTopOrWithButtons;

    internal void PlaceOutsideResize()
    {
        if (resizeDepth == 0)
            Place();
    }

    internal async Task Resize(Func<Task<bool>> dispatch)
    {
        if (resizeDepth++ == 0)
            placedDuringResize = false;
        bool continues;
        try
        {
            continues = await dispatch();
        }
        finally
        {
            resizeDepth--;
        }
        if (continues && !placedDuringResize)
            PlaceOutsideResize();
    }

    // Left, including the first assignment in Move, keeps its unmeasured placement through this resize (#7861).
    internal void RecordManualPlacement()
    {
        if (resizeDepth > 0)
            placedDuringResize = true;
    }

    internal void Place()
    {
        if (!IsAligned)
            return;

        var client = new Size(ControlPositions.ClientPixels(window, false, menu), ControlPositions.ClientPixels(window, true, menu));
        // Before Show, Visible reads False even when the bar itself was not hidden (#7861).
        var entry = new AlignedControlLayout.Entry(bar, (VBAlign)bar.Align, VBVisibility.GetOwn(bar), bar.Height);
        Span<Rect> bounds = stackalloc Rect[1];
        AlignedControlLayout.Place(client, [entry], bounds, resizeHidden: true);
        Canvas.SetLeft(bar, bounds[0].X);
        Canvas.SetTop(bar, bounds[0].Y);
        bar.Width = bounds[0].Width;
    }

    internal bool TryAssign(PropertyClass property, object? value)
    {
        if (!IsAligned)
            return false;
        if (property == VBProperties.WidthProperty)
            throw new VBRunTimeException(new VBStandardError(387, $"'{property.Name}' property can't be set on this control"));
        if (property == VBProperties.TopProperty)
            return true;
        if (property != VBProperties.VisibleProperty || value is not true || VBVisibility.GetOwn(bar))
            return false;

        VBVisibility.Set(bar, true);
        Place();
        return true;
    }
}
