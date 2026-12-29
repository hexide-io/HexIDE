using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.VisualTree;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

public class VBScrollBar : ScrollBar, IHeldControl
{
    private Thumb? dragThumb;
    private IPointer? dragPointer;
    private int dragStartValue;
    private bool thumbChangedValue;
    private VectorEventArgs? thumbMove;
    private Point held;
    private IPointer? heldBy;
    private bool pressing;      // the press is still going through the parts
    private bool lettingGo;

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

    private ScrollBarFace? face;
    private Thumb? thumb;

    public VBScrollBar()
    {
        // VB6's own look (#8906). Its type stays a ScrollBar's, which is what the names of its parts are given by.
        Theme = Application.Current?.FindResource(typeof(VBScrollBar)) as ControlTheme;
        ValueChanged += OnValueChanged;
        AddHandler(PointerPressedEvent, (_, e) => (held, heldBy, pressing, lettingGo) = (e.GetPosition(this), e.Pointer, true, false),
            RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, (_, e) => held = e.GetPosition(this), RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnThumbPressed, handledEventsToo: true);
        AddHandler(PointerPressedEvent, (_, _) =>
        {
            pressing = false;
            if (lettingGo)
                LetGo();
        }, handledEventsToo: true);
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

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        foreach (var part in new[] { "PART_LineUpButton", "PART_LineDownButton", "PART_PageUpButton", "PART_PageDownButton" })
        {
            if (e.NameScope.Find<RepeatButton>(part) is not { } button)
                continue;
            // The first step comes with the press, as VB6's does; Avalonia's waits for the release (#8932).
            (button.ClickMode, button.Delay, button.Interval) = (ClickMode.Press, HeldScroll.First, HeldScroll.Next);
            // Held, it steps only while the pointer is over the part that was pressed: a track stops at the pointer. This handler comes
            // before the bar's own, which base adds below.
            button.Click += (_, step) => step.Handled = lettingGo || button.IsPressed && !IsHeldOver(button);
        }
        base.OnApplyTemplate(e);
        face = e.NameScope.Find<ScrollBarFace>("Face");
        thumb = e.NameScope.Find<Thumb>("thumb");
        UpdateThumb();
    }

    public void LetGo()
    {
        // A thumb being dragged stays where it is when a box opens, and no Change follows (measured, #8932).
        if (dragThumb is not null)
        {
            thumbChangedValue = false;
            EndThumbDrag(releaseCapture: true);
            return;
        }
        if (heldBy?.Captured is not Visual part || part.FindAncestorOfType<RepeatButton>(includeSelf: true) is not { } button
            || button.TemplatedParent != this)
            return;
        // A box that the press itself opened: the button starts its clock once the press is through, and only then can be stopped.
        lettingGo = pressing;
        if (!pressing)
            heldBy.Capture(null);
    }

    private bool IsHeldOver(RepeatButton button) =>
        button.TranslatePoint(default, this) is { } corner && new Rect(corner, button.Bounds.Size).Contains(held);

    // What takes the mouse is as long as the thumb that's drawn.
    private void UpdateThumb()
    {
        thumb?.SetValue(Orientation == Orientation.Vertical ? MinHeightProperty : MinWidthProperty,
            ScrollBarLayout.ShortestThumb(Maximum - Minimum, LargeChange));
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
        // Min or Max that puts Value out of range moves it to the nearest end, and Change comes once, during the assignment (measured, #8867).
        if (VbValue != value)
            this.ExecuteSub(ScrollBarComponentClass.ChangeEvent);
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
        // Setting Min and Max moves Value more than once on the way; SetRuntimeRange raises the one Change.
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
        if (change.Property == MinimumProperty || change.Property == MaximumProperty || change.Property == LargeChangeProperty)
            UpdateThumb();
        if (change.Property == ValueProperty || change.Property == MinimumProperty || change.Property == MaximumProperty
            || change.Property == LargeChangeProperty || change.Property == IsEnabledProperty
            || change.Property == IsEffectivelyEnabledProperty || change.Property == IsFocusedProperty)
            face?.Update();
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

        // The thumb goes from where the mouse left it to its value's own place, which raises nothing.
        VbValue = VbValue;
        if (changed)
            this.ExecuteSub(ScrollBarComponentClass.ChangeEvent);
    }
}
