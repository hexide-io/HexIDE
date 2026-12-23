using System;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

public class VBScrollBar : ScrollBar
{
    private Thumb? dragThumb;
    private IPointer? dragPointer;
    private int dragStartValue;
    private bool thumbChangedValue;
    private VectorEventArgs? thumbMove;

    protected override Type StyleKeyOverride => typeof(ScrollBar);

    private int vbMin;
    private int vbMax;
    private bool settingRange;

    public int VbMin { get => vbMin; init => vbMin = value; }
    public int VbMax { get => vbMax; init => vbMax = value; }

    // Keep Avalonia's range ascending; a reversed VB6 bar maps each thumb position the other way (#787).
    public int VbValue
    {
        get => ToVbValue(Value);
        set => Value = VbMin > VbMax ? (double)VbMin + VbMax - value : value;
    }

    private int ToVbValue(double value) => (int)(VbMin > VbMax ? (double)VbMin + VbMax - value : value);

    static VBScrollBar()
    {
        // A scroll bar takes the focus, as VB6's does (measured, #1101).
        FocusableProperty.OverrideDefaultValue<VBScrollBar>(true);
        AttachedEvents.AttachFocusEvents<VBScrollBar>();
        ControlKeyEvents.Attach<VBScrollBar>();

        // Mark the delta before Track's handler on the Thumb updates the bound Value.
        Thumb.DragDeltaEvent.AddClassHandler<Thumb>((thumb, e) =>
        {
            if (e.Source == thumb && thumb.TemplatedParent is VBScrollBar bar && bar.dragThumb == thumb)
                bar.thumbMove = e;
        });
    }

    public VBScrollBar()
    {
        ValueChanged += OnValueChanged;
        AddHandler(PointerPressedEvent, OnThumbPressed, handledEventsToo: true);
        AddHandler(Thumb.DragDeltaEvent, (_, e) =>
        {
            if (thumbMove == e)
                thumbMove = null;
        }, handledEventsToo: true);
        AddHandler(Thumb.DragCompletedEvent, (_, e) =>
        {
            if (e.Source == dragThumb)
                EndThumbDrag();
        }, handledEventsToo: true);
    }

    internal void SetRuntimeRange(int min, int max)
    {
        var value = VbValue;
        vbMin = min;
        vbMax = max;
        settingRange = true;
        try
        {
            Minimum = Math.Min(Minimum, Math.Min(min, max));
            Maximum = Math.Max(min, max);
            Minimum = Math.Min(min, max);
            VbValue = Math.Clamp(value, (int)Minimum, (int)Maximum);
        }
        finally
        {
            settingRange = false;
        }
    }

    internal void MoveFromKey(Key key)
    {
        // #4575 / oracle PR #4574: arrows and pages follow Min/Max, Home/End the numeric ends.
        var direction = VbMin > VbMax ? -1 : 1;
        var value = key switch
        {
            Key.Left or Key.Up => VbValue - direction * SmallChange,
            Key.Right or Key.Down => VbValue + direction * SmallChange,
            Key.PageUp => VbValue - direction * LargeChange,
            Key.PageDown => VbValue + direction * LargeChange,
            Key.Home => Math.Min(VbMin, VbMax),
            Key.End => Math.Max(VbMin, VbMax),
            _ => VbValue,
        };
        VbValue = (int)Math.Clamp(value, Math.Min(VbMin, VbMax), Math.Max(VbMin, VbMax));
    }

    private void OnValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        // Min or Max set by the program moves Value without raising anything.
        if (settingRange)
            return;

        if (thumbMove is null)
        {
            // A drag leaves a fraction in Avalonia's Value. Assigning the Integer it shows is the same value again, which raises no
            // Change (measured, the oracle's "Where it matches the HScrollBar").
            if (ToVbValue(e.OldValue) != ToVbValue(e.NewValue))
                this.ExecuteSub(ScrollBarComponentClass.ChangeEvent);
            return;
        }

        // Consume this move before running VB code, which can set Value itself.
        thumbMove = null;
        if (ToVbValue(e.OldValue) != ToVbValue(e.NewValue))
        {
            thumbChangedValue = true;
            this.ExecuteSub(ScrollBarComponentClass.ScrollEvent);
        }
    }

    private void OnThumbPressed(object? sender, PointerPressedEventArgs e)
    {
        if (dragThumb is not null || e.Pointer.Captured is not Visual captured
            || captured.FindAncestorOfType<Thumb>(includeSelf: true) is not { TemplatedParent: VBScrollBar owner } thumb
            || owner != this)
            return;

        dragThumb = thumb;
        dragPointer = e.Pointer;
        dragStartValue = VbValue;
        thumbChangedValue = false;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if ((change.Property == IsEffectivelyEnabledProperty || change.Property == IsVisibleProperty)
            && !change.GetNewValue<bool>())
            EndThumbDrag(releaseCapture: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        EndThumbDrag(releaseCapture: true);
        base.OnDetachedFromVisualTree(e);
    }

    private void EndThumbDrag(bool releaseCapture = false)
    {
        if (dragThumb is not { } thumb)
            return;

        var pointer = dragPointer;
        var changed = thumbChangedValue && VbValue != dragStartValue;
        dragThumb = null;
        dragPointer = null;
        thumbMove = null;

        if (releaseCapture && pointer?.Captured is Visual captured
            && (captured == thumb || thumb.IsVisualAncestorOf(captured)))
            pointer.Capture(null);

        if (changed)
            this.ExecuteSub(ScrollBarComponentClass.ChangeEvent);
    }
}
