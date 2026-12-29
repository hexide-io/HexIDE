using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

public static class AttachedEvents
{
    // The control's own focus only. GotFocus and LostFocus bubble, and the focus moving between the control and a part of
    // it, such as a ListBox's item or a ComboBox's text box, is neither: VB6 raises one GotFocus as the control is entered
    // and one LostFocus as it is left (measured, #1101). A control inside a container is its own, as a pointer event's is,
    // so a PictureBox loses the focus to a TextBox it holds.
    public static void AttachFocusEvents<T>() where T : Control
    {
        InputElement.GotFocusEvent.AddClassHandler<T>((control, e) =>
        {
            // Raised from here, an option's Click still comes after its GotFocus.
            if (e is FocusChangedEventArgs moved && !UserControlFocus.Got(moved)
                && OwnsTheFocus(control, moved.NewFocusedElement) && !OwnsTheFocus(control, moved.OldFocusedElement))
            {
                if (control.GetLogicalAncestors().OfType<IRuntimeFormView>().FirstOrDefault() is { Context.Program: not null } form)
                    form.ControlFocused(control);
                else
                    PressOrder.Raise(control, () => control.ExecuteSub(ComponentBaseClass.GotFocusEvent));
            }
        }, handledEventsToo: true);
        InputElement.LostFocusEvent.AddClassHandler<T>((control, e) =>
        {
            if (e is FocusChangedEventArgs moved && !UserControlFocus.Takes(moved)
                && OwnsTheFocus(control, moved.OldFocusedElement) && !OwnsTheFocus(control, moved.NewFocusedElement))
            {
                if (control.GetLogicalAncestors().OfType<IRuntimeFormView>().FirstOrDefault()
                    is { Context: { Program: not null, Window: { } controlRoot } } form)
                {
                    // Leaving the window belongs to the activation switch; hiding or disabling a control does not.
                    var next = VBFormRuntime.FindControl(controlRoot, moved.NewFocusedElement as ILogical);
                    // A menu never has the focus in VB6. If the focus goes on from it to another control, the form raises both events then.
                    if (next is VBMenu)
                        return;
                    if (next is not null
                        || controlRoot.IsEffectivelyVisible && controlRoot.IsEffectivelyEnabled
                        && (!control.IsEffectivelyVisible || !control.IsEffectivelyEnabled))
                        form.BlurControl(next);
                }
                else
                    PressOrder.Raise(control, () => control.ExecuteSub(ComponentBaseClass.LostFocusEvent));
            }
        }, handledEventsToo: true);
    }

    private static bool OwnsTheFocus(Control control, object? source)
    {
        if (OwnsThePointerEvent(control, source))
            return true;
        // A combo's popup items belong to the same control despite living outside its visual tree (#1101, #2325).
        if (control is not VBComboBox || source is not Visual visual)
            return false;
        var item = visual as ComboBoxItem ?? visual.FindAncestorOfType<ComboBoxItem>();
        return item is not null && ReferenceEquals(ItemsControl.ItemsControlFromItemContainer(item), control);
    }

    public static void AttachClick<T>(ClickRelease release = ClickRelease.Anywhere) where T : Control
    {
        if (typeof(T).IsSubclassOf(typeof(Button)))
        {
            Button.ClickEvent.AddClassHandler<T>((control, e) => control.ExecuteSub(ComponentBaseClass.ClickEvent));
        }
        else
        {
            InputElement.PointerReleasedEvent.AddClassHandler<T>((control, e) =>
            {
                // A double click's second release raises no Click (measured, #1031).
                if (OwnsThePointerEvent(control, e.Source) && !SecondPresses.TryGetValue(control, out _)
                    && (release == ClickRelease.Anywhere || ReleasedOver(control, e)))
                    control.ExecuteSub(ComponentBaseClass.ClickEvent);
            });
        }
    }

    /// <summary>
    /// Raise MouseDown, MouseUp and MouseMove on <typeparamref name="T"/> (#974), with VB6's arguments: Button, Shift, X
    /// and Y, behind a control array's Index.
    /// </summary>
    /// <remarks>
    /// <para>Measured with vb6.exe, native and p-code agreeing (the oracle's "Mouse events"):</para>
    /// <list type="bullet">
    /// <item>Button is 1, 2 or 4 for the left, right and middle button; on MouseMove it is the buttons held.</item>
    /// <item>Shift is 1, 2 and 4 for Shift, Ctrl and Alt: the type library's vbShiftMask, vbCtrlMask and vbAltMask. VB6
    /// reads it from the keyboard, not the message, so it could not be measured from synthetic messages.</item>
    /// <item>X and Y are twips from the control's client origin, even on a pixel form; a form's and a PictureBox's follow
    /// their own ScaleMode. A 3-D bordered TextBox's and ListBox's client area starts 2 pixels in (GetClientRect).</item>
    /// <item>A CommandButton and a CheckBox raise MouseDown, Click, MouseUp: Click comes before MouseUp. A TextBox raises
    /// MouseDown, MouseUp, Click.</item>
    /// </list>
    /// <para>So the order is set by registration. A Button raises Click in its own pointer-release handler, which
    /// Avalonia registered first, so MouseUp follows it there. A control whose Click this class raises on release must
    /// attach the mouse events before its Click, so MouseUp comes first.</para>
    /// </remarks>
    public static void AttachMouse<T>(DblClick dblClick = DblClick.None, bool raiseDoubleClick = true, bool suppressSecondMouseUp = false, bool mouseMove = true) where T : Control
    {
        InputElement.PointerPressedEvent.AddClassHandler<T>((control, e) =>
        {
            if (IsPressHeld(control))
                return;
            var second = dblClick != DblClick.None && e.ClickCount % 2 == 0 && IsVbButton(e.GetCurrentPoint(control))
                         && OwnsThePointerEvent(control, e.Source);
            if (second)
                SecondPresses.AddOrUpdate(control, Marker);
            else
                SecondPresses.Remove(control);
            if (!second || dblClick == DblClick.AfterMouseDown)
                RaiseMouse(control, e, ComponentBaseClass.MouseDownEvent);
            if (second && raiseDoubleClick)
            {
                if (control is not VBDirListBox directory)
                    control.ExecuteSub(ComponentBaseClass.DblClickEvent);
                else if (e.GetCurrentPoint(directory).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
                    directory.OpenFolder(directory.IndexAt(e.Source));
            }
        }, handledEventsToo: true);
        InputElement.PointerReleasedEvent.AddClassHandler<T>((control, e) =>
        {
            if (!suppressSecondMouseUp || !IsSecondPress(control))
                RaiseMouse(control, e, ComponentBaseClass.MouseUpEvent);
        }, handledEventsToo: true);
        if (!mouseMove)
            return;
        MovedOver.TryAdd(typeof(T), Marker);
        InputElement.PointerMovedEvent.AddClassHandler<T>(
            (control, e) => RaiseMouse(control, e, ComponentBaseClass.MouseMoveEvent), handledEventsToo: true);
    }

    /// <summary>
    /// Where a press's release has to land for the control to raise Click, measured with real input, native and p-code
    /// agreeing (the oracle's "A click with real input", #1373). The pressed control keeps the pointer either way, so
    /// its MouseUp comes wherever the release lands.
    /// </summary>
    public enum ClickRelease
    {
        /// <summary>Anywhere: a TextBox and a ListBox raise Click on any release of a press on them.</summary>
        Anywhere,
        /// <summary>Over the control again, whether or not the pointer left it: a Label, an Image, a Frame and a
        /// PictureBox. Released over the form or another control, they raise none.</summary>
        OverTheControl,
    }

    // Whether a release is over the control it ends a press on: hit-tested where it is, since the pressed control has
    // the pointer, and through the window, so a control drawn over this one has the point.
    private static bool ReleasedOver(Control control, PointerEventArgs e) =>
        TopLevel.GetTopLevel(control) is { } window && OwnsThePointerEvent(control, window.InputHitTest(e.GetPosition(window)));

    /// <summary>
    /// How a control's DblClick comes, measured with real input, native and p-code agreeing (the oracle's "A click with
    /// real input", #1031). Each control VB6 gives a DblClick raises it on a double click's second press, and that
    /// release raises no Click. A CommandButton and a CheckBox have none: a double click on either is two clicks.
    /// </summary>
    public enum DblClick
    {
        /// <summary>No DblClick: a double click is two clicks.</summary>
        None,
        /// <summary>The second press raises DblClick and no MouseDown: a Label, an Image, a PictureBox, a TextBox, a
        /// Frame, a ListBox, and the form.</summary>
        InPlaceOfMouseDown,
        /// <summary>The second press raises MouseDown, then DblClick: an OptionButton.</summary>
        AfterMouseDown,
    }

    // The controls whose current press is a double click's second, so that its release raises no Click.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> SecondPresses = new();
    private static readonly object Marker = new();

    // The kinds of control that have a MouseMove. A ComboBox and a scroll bar have none.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, object> MovedOver = new();

    /// <summary>Whether the press now held on <paramref name="control"/> is a double click's second, whose release raises
    /// no Click.</summary>
    internal static bool IsSecondPress(Control control) => SecondPresses.TryGetValue(control, out _);

    // VB6 has no event for the other buttons, as in Raise.
    private static bool IsVbButton(PointerPoint point) => point.Properties.PointerUpdateKind
        is PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.RightButtonPressed or PointerUpdateKind.MiddleButtonPressed;

    /// <summary>
    /// Raise <c>Form_MouseDown</c>, <c>Form_MouseUp</c>, <c>Form_MouseMove</c>, <c>Form_Click</c> and <c>Form_DblClick</c> from the form's client
    /// canvas, for a pointer over no control: a click on a Label is the Label's alone (measured). X and Y are in the form's
    /// ScaleMode.
    /// </summary>
    /// <remarks>
    /// Measured with real input, native and p-code agreeing (the oracle's "A click with real input", #1364):
    /// <list type="bullet">
    /// <item>Click comes on the release, after MouseUp, for every button, unlike a CommandButton's.</item>
    /// <item>Only when the press was on the form's own area and the release is over it again. Released over a control,
    /// windowless or not, or outside the window, the form has its MouseUp and no Click. So the release is hit-tested where
    /// it is: while the pointer is captured, the event's source is the canvas wherever the pointer went.</item>
    /// <item>The second press of a double click raises DblClick in place of MouseDown, and its release no Click
    /// (#1031).</item>
    /// </list>
    /// </remarks>
    public static void AttachFormMouse(Canvas client) => AttachFormMouse(client, null);

    // The client areas that raise mouse events of their own, a form's and each UserControl's, and how each raises a MouseMove.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Canvas, Action<PointerEventArgs>> Clients = new();

    // A UserControl raises its own under UserControl_, from its own client area and in its own coordinates (#7936, measured).
    internal static void AttachFormMouse(Canvas client, VBWindowContext? context, bool userControl = false)
    {
        string EventName(string name) => userControl ? $"UserControl_{name}" : context?.FormEventName(name) ?? $"Form_{name}";

        Clients.AddOrUpdate(client, e =>
        {
            if (client.FindLogicalAncestorOfType<IModuleExecutionRoot>() is { } root)
                Raise(e, ComponentBaseClass.MouseMoveEvent, [new ControlEvents.Handler(root, EventName("MouseMove"), true)], null, client,
                    VBProps.GetScaleMode(client), inset: 0, when: () => client.IsEffectivelyVisible);
        });

        // Whether an event comes from this client area, not from a UserControl's inside it, which has handled it already.
        bool FromHere(object? source)
        {
            for (var visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
                if (visual is Canvas canvas && Clients.TryGetValue(canvas, out _))
                    return ReferenceEquals(canvas, client);
            return false;
        }

        // An open list's items are in a window of their own, whose events come here through the ComboBox. They aren't the form's (#8472).
        bool OverTheForm(object? source)
        {
            if (MessageBoxFormHold.IsInputHeld(client))
                return false;
            for (var visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
            {
                if (ReferenceEquals(visual, client))
                    return true;
                if (visual is Control candidate and not VBShape && VBProps.GetName(candidate) is not null)
                    return false;
            }
            return false;
        }
        void Handler(PointerEventArgs e, EventClass eventClass)
        {
            if (OverTheForm(e.Source) && client.FindLogicalAncestorOfType<IModuleExecutionRoot>() is { } root)
                Raise(e, eventClass, [new ControlEvents.Handler(root, EventName(eventClass.Name), true)], index: null, origin: client,
                    VBProps.GetScaleMode(client), inset: 0);
        }
        // Whether the press that a release ends began on the form, and was the first click of a double click or a lone one.
        var clicking = false;
        client.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            clicking = false;
            // A press that came while a Validate had yet to answer does nothing here either.
            if (FocusMoves.IsPressRefused(client))
                return;
            clicking = OverTheForm(e.Source) && e.ClickCount % 2 == 1;
            if (e.ClickCount % 2 == 1)
                Handler(e, ComponentBaseClass.MouseDownEvent);
            else if (OverTheForm(e.Source) && IsVbButton(e.GetCurrentPoint(client))
                     && client.FindLogicalAncestorOfType<IModuleExecutionRoot>() is { } root && root.Handles(EventName("DblClick")))
                root.ExecuteSub(EventName("DblClick"));
        }, handledEventsToo: true);
        client.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            if (FocusMoves.IsPressRefused(client))
            {
                clicking = false;
                return;
            }
            // Its handlers may unload the control, and what was under it has the MouseMove then (measured, #7936).
            var over = TopLevel.GetTopLevel(client);
            // Whether the button was let go over this client area. VB6 has no event for the other buttons, as in Raise.
            bool Clicked() => clicking && (e.InitialPressMouseButton is MouseButton.Left or MouseButton.Right or MouseButton.Middle)
                        && TopLevel.GetTopLevel(client) is { } window && (userControl ? UnderNow(window, e.GetPosition(window)) : window.InputHitTest(e.GetPosition(window)) as Visual) is var under
                        && FromHere(under) && OverTheForm(under);
            // A UserControl has its Click whatever its MouseUp does to it (measured, #7936).
            var clicked = userControl && Clicked();
            Handler(e, ComponentBaseClass.MouseUpEvent);
            var click = userControl ? clicked : Clicked();
            var single = clicking;
            clicking = false;
            if (click && client.FindLogicalAncestorOfType<IModuleExecutionRoot>() is { } root && root.Handles(EventName("Click")))
                root.ExecuteSub(EventName("Click"));
            // Real-input oracle #2417 measured these left releases, #7979 a PictureBox's and a Frame's, and #7936 every button's over a client area. Hit-test after
            // MouseUp/Click, since capture still points at the pressed control in the routed event.
            Control? NamedControl(object? source)
            {
                for (var visual = source as Visual; visual is not null && !ReferenceEquals(visual, client); visual = visual.GetVisualParent())
                    if (visual is Control candidate and not VBShape && VBProps.GetName(candidate) is not null)
                        return candidate;
                return null;
            }
            var pressed = NamedControl(e.Source);
            if (FromHere(e.Source) && (pressed is null
                    ? single && e.InitialPressMouseButton is MouseButton.Left or MouseButton.Right or MouseButton.Middle
                    : e.InitialPressMouseButton == MouseButton.Left
                      && (pressed is VBCommandButton || pressed is VBLabel or VBImage or VBPictureBox or VBFrame && !IsSecondPress(pressed))))
                // Once what the handlers moved, hid or made transparent has been laid out (measured, #7936).
                Dispatcher.UIThread.Post(() => MoveUnder(over, e, anyControl: pressed is null), DispatcherPriority.Input);
        }, handledEventsToo: true);
        client.AddHandler(InputElement.PointerMovedEvent, (_, e) => Handler(e, ComponentBaseClass.MouseMoveEvent), handledEventsToo: true);
    }

    // The MouseMove Windows sends after a release goes to whatever is under the pointer: a control, or a client area, which needn't
    // be the one the press was on (measured, #7936: a press on a UserControl released on the form moves the form). After a press on a client area it goes to
    // every kind of control that has a MouseMove. After one on a control, only the kinds measured there have it.
    private static void MoveUnder(TopLevel? window, PointerEventArgs e, bool anyControl)
    {
        if (window is not { IsVisible: true })
            return;
        var hit = UnderNow(window, e.GetPosition(window));
        for (var visual = hit; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is Canvas canvas && Clients.TryGetValue(canvas, out var move))
            {
                if (!MessageBoxFormHold.IsInputHeld(canvas))
                    move(e);
                return;
            }
            if (visual is not Control control || control is VBShape || VBProps.GetName(control) is null)
                continue;
            if (anyControl ? MovedOver.Keys.Any(kind => kind.IsInstanceOfType(control)) : control is VBCommandButton or VBLabel or VBImage or VBPictureBox or VBFrame)
                RaiseMouse(control, e, ComponentBaseClass.MouseMoveEvent, hit, () => control.IsEffectivelyVisible);
            return;
        }
    }

    // What has the pointer at a point now: a named control, a client area, or a Shape that is part of one. The renderer answers for the last frame it drew, in
    // which what a handler has moved, hidden or uncovered is still as it was, so this goes by where the controls are.
    private static Visual? UnderNow(TopLevel window, Point at)
    {
        window.UpdateLayout();
        return Under(window);

        Visual? Under(Visual visual)
        {
            if (!visual.IsVisible || visual is not IInputElement { IsHitTestVisible: true, IsEffectivelyEnabled: true }
                || window.TransformToVisual(visual) is not { } move)
                return null;
            var inside = new Rect(visual.Bounds.Size).Contains(at.Transform(move));
            if (visual.ClipToBounds && !inside)
                return null;
            if (visual is VBShape)
                // Its outline is the renderer's to know, and it takes no part in what moves here.
                return inside && window.GetVisualsAt(at).Contains(visual) ? visual : null;
            foreach (var child in visual.GetVisualChildren().OrderBy(child => child.ZIndex).Reverse())
                if (Under(child) is { } found)
                    return found;
            if (visual is Canvas canvas && Clients.TryGetValue(canvas, out _))
                return canvas is Avalonia.Rendering.ICustomHitTest own ? own.HitTest(at.Transform(move)) ? canvas : null : inside ? canvas : null;
            return inside && visual is Control control and not VBUserControl && VBProps.GetName(control) is not null ? visual : null;
        }
    }

    /// <summary>Whether a press or release on <paramref name="control"/> is to go no further: a box holds its form, the
    /// Validate of the control being left refused it, or it takes a grid's column by its edge.</summary>
    internal static bool IsPressHeld(Control control) => MessageBoxFormHold.IsInputHeld(control) || FocusMoves.IsPressRefused(control)
        || control is VBMSFlexGrid { IsSizing: true };

    internal static void RaiseMouse(Control control, PointerEventArgs e, EventClass eventClass, object? source = null, Func<bool>? when = null)
    {
        if (ReferenceEquals(eventClass, ComponentBaseClass.MouseMoveEvent) ? MessageBoxFormHold.IsInputHeld(control) : IsPressHeld(control))
            return;
        if (control is VBListBox list && list.IsScrollBarSource(source ?? e.Source)
            && (eventClass == ComponentBaseClass.MouseDownEvent || eventClass == ComponentBaseClass.MouseUpEvent))
            return;
        if (!OwnsThePointerEvent(control, source ?? e.Source) || VBProps.GetName(control) is null)
            return;
        // A PictureBox counts from inside its border, in its own ScaleMode, as its child host does. Every other control
        // counts in twips, from its client origin.
        var (origin, mode) = control is VBPictureBox { ChildHost: { } host }
            ? ((Visual)host, VBProps.GetScaleMode(host))
            : (control, VBScaleMode.Twip);
        // Its own handler, and each WithEvents variable holding it (#1556).
        Raise(e, eventClass, ControlEvents.Handlers(control, control.FindLogicalAncestorOfType<IModuleExecutionRoot>(), eventClass.Name),
            VBProps.GetIndex(control), origin, mode, control switch
            {
                VBTreeView tree => tree.ClientEdge,
                VBMSFlexGrid grid => grid.Model.Border,
                _ => VBProps.GetClientInset(control),
            }, when);
    }

    private static void Raise(PointerEventArgs e, EventClass eventClass, IReadOnlyList<ControlEvents.Handler> all, int? index,
        Visual origin, VBScaleMode mode, double inset, Func<bool>? when = null)
    {
        var handlers = all.Where(h => h.Root.Handles(h.Name)).ToList();
        if (handlers.Count == 0)
            return;
        var point = e.GetCurrentPoint(origin);
        var button = ReferenceEquals(eventClass, ComponentBaseClass.MouseMoveEvent)
            ? (point.Properties.IsLeftButtonPressed ? 1 : 0) | (point.Properties.IsRightButtonPressed ? 2 : 0)
              | (point.Properties.IsMiddleButtonPressed ? 4 : 0)
            : point.Properties.PointerUpdateKind switch
            {
                PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased => 1,
                PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => 2,
                PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased => 4,
                _ => 0,
            };
        // VB6 has no event for the other buttons.
        if (button == 0 && !ReferenceEquals(eventClass, ComponentBaseClass.MouseMoveEvent))
            return;
        var shift = (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1 : 0) | (e.KeyModifiers.HasFlag(KeyModifiers.Control) ? 2 : 0)
                    | (e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? 4 : 0);
        var (x, y) = (point.Position.X - inset, point.Position.Y - inset);
        // A move waiting behind a running handler is updated by the next one rather than queued beside it, as Windows
        // coalesces WM_MOUSEMOVE: only into the newest waiting event, never past a press (inferred, #766).
        var coalescing = ReferenceEquals(eventClass, ComponentBaseClass.MouseMoveEvent) ? EventCoalescing.Latest : EventCoalescing.None;
        foreach (var handler in handlers)
            handler.Root.ExecuteEvent(handler.Name, () =>
            {
                var args = new List<Vb6Value>();
                if (handler.Own && index is { } i)
                    args.Add(new Vb6Value(i));
                args.Add(new Vb6Value(button));
                args.Add(new Vb6Value(shift));
                args.Add(new Vb6Value(ControlPositions.MouseCoordinate(x, mode, vertical: false, origin as Control)));
                args.Add(new Vb6Value(ControlPositions.MouseCoordinate(y, mode, vertical: true, origin as Control)));
                return args;
            }, coalescing, when);
    }

    /// <summary>
    /// True when <paramref name="control"/> is the innermost VB6 control under the pointer.
    ///
    /// PointerReleased is a bubbling routed event and this is a CLASS handler, so once controls are nested a
    /// click on a button inside a Frame reaches the Frame as well. VB6 raises the innermost control's Click
    /// and nothing above it, so without this a single click fires <c>Command1_Click</c> AND
    /// <c>Frame1_Click</c> — and, once containers can hold containers, every ancestor's too.
    ///
    /// The walk stops at the first thing that is either us or another VB6 control, which is why it cannot be
    /// simplified to "is the source this control". Template parts are not VB6 controls and carry no name, so
    /// a click on the TextBlock inside a Label still walks up to the Label and counts as the Label's — the
    /// behaviour every non-container control has today and must keep.
    /// </summary>
    internal static bool OwnsThePointerEvent(Control control, object? source)
    {
        for (var visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (ReferenceEquals(visual, control))
                return true;
            if (visual is Control candidate && VBProps.GetName(candidate) is not null)
                return false;
        }
        return false;
    }
}
