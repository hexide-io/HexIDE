using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime;

public class VBFormRuntime : Window, IModuleExecutionRoot, IRuntimeFormView
{

    private VBWindowContext windowContext;

    public VBWindowContext Context => windowContext;

    public EventPump Events => windowContext.Events;

    // Kept beyond window focus: inactive and hidden forms answer their last control (#2437, measured).
    internal Control? ActiveControl { get; private set; }

    Control? IRuntimeFormView.ActiveControl => ActiveControl;
    void IRuntimeFormView.ControlFocused(Control control) => ControlFocused(control);
    void IRuntimeFormView.BlurControl(Control? next) => BlurControl(next);
    void IRuntimeFormView.RestoreControlFocus() => RestoreControlFocus();
    Control? IRuntimeFormView.FocusedControl => focusedControl;

    bool IRuntimeFormView.FocusMoved(Control? control)
    {
        if (control is not null)
            ActiveControl = nativeFocusControl = control;
        if (!ReferenceEquals(windowContext.Program?.ActiveForm, windowContext.FormInstance))
            return false;
        if (control is not null)
            windowContext.MdiWorkspace?.ActiveChild?.BlurControl();
        focusedControl = control;
        return true;
    }

    IDisposable IRuntimeFormView.ResizeOnce() => ResizeOnce();
    Window IRuntimeFormView.NativeWindow => this;
    void IRuntimeFormView.ShowModalForm(Window? owner) => ShowModalForm(owner);
    void IRuntimeFormView.ClearModalOwner() => ClearModalOwner();

    // The control whose VB GotFocus was raised, independent of native focus arriving around activation (#3932).
    private Control? focusedControl;
    private Control? nativeFocusControl;

    internal void ControlFocused(Control control)
    {
        ActiveControl = control;
        nativeFocusControl = control;
        if (!ReferenceEquals(windowContext.Program?.ActiveForm, windowContext.FormInstance)
            || ReferenceEquals(focusedControl, control))
            return;
        windowContext.MdiWorkspace?.ActiveChild?.BlurControl();
        BlurControl();
        focusedControl = control;
        // Nor has one that the LostFocus before it has unloaded a GotFocus (measured, #9092).
        var member = FormControls.TryOf(control, out _);
        PressOrder.Raise(control, () => control.ExecuteSubIf(ComponentBaseClass.GotFocusEvent, () => !member || FormControls.TryOf(control, out _)));
    }

    internal void BlurControl(Control? next = null)
    {
        if (next is not null)
            ActiveControl = next;
        var previous = focusedControl;
        focusedControl = null;
        // An element that is unloaded before its LostFocus comes has none (measured, #7978).
        if (previous is VBUserControl left)
            UserControlFocus.Leave(this, left);
        else if (previous is not null)
        {
            var member = FormControls.TryOf(previous, out _);
            PressOrder.Raise(previous, () => previous.ExecuteSubIf(ComponentBaseClass.LostFocusEvent, () => !member || FormControls.TryOf(previous, out _)));
        }
    }

    /// <summary>The control with the focus can't have it any more, and no other can: the form has no active control (measured, #7978).</summary>
    internal void LoseActiveControl()
    {
        BlurControl();
        ActiveControl = nativeFocusControl = null;
        FocusManager?.Focus(null, NavigationMethod.Unspecified, KeyModifiers.None);
    }

    internal void RestoreControlFocus()
    {
        if (ActiveControl is not { } control || !ReferenceEquals(control, nativeFocusControl))
            return;
        if (control is VBUserControl back)
            UserControlFocus.Return(this, back);
        else
            ControlFocused(control);
    }

    internal void MoveFocusFromHiddenToolbar(Control previous)
    {
        if (!ReferenceEquals(ActiveControl, previous))
            return;
        ActiveControl = null;
        nativeFocusControl = null;
        if (ReferenceEquals(windowContext.Program?.ActiveForm, windowContext.FormInstance)
            && windowContext.FirstFocusableControl()?.Focus() != true)
            FocusManager?.Focus(null, NavigationMethod.Unspecified, KeyModifiers.None);
    }

    internal static Control? FindControl(Control window, ILogical? focused)
    {
        Control? found = null;
        for (var element = focused; element is not null; element = element.LogicalParent)
        {
            if (ReferenceEquals(element, window))
                return found;
            if (element is IRuntimeFormView)
                return null;
            // A control inside a UserControl isn't the form's: the UserControl is (measured, #8063).
            if ((found is null || element is VBUserControl uc && UserControlFocus.IsPartOf(found, uc)) && element is Control control
                && FormControls.TryOf(control, out _))
                found = control;
        }
        return null;
    }
    
    public VBFormRuntime()
    {
        MessageBoxFormHold.HoldInput(this);
        AddHandler(GotFocusEvent, (_, e) =>
        {
            // #7387 (oracle PR #7396, kmt and kmn): menu navigation leaves the remembered control alone by inference.
            if (e is FocusChangedEventArgs moved
                && FindControl(this, moved.NewFocusedElement as ILogical) is { } control and not VBMenu
                // The control's own GotFocus has run by now, and may have moved the focus on.
                && (FindControl(this, FocusManager?.GetFocusedElement() as ILogical) is not { } now || ReferenceEquals(now, control)))
                ActiveControl = control;
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        windowContext = new VBWindowContext(new StandaloneStandardLib(this, "")) { Window = this };
        // Held by a modal form, the window takes no input of its own (#822): what reaches it is stopped on the way down, and
        // activating it brings the modal form forward instead.
        foreach (var input in new RoutedEvent[] { KeyDownEvent, KeyUpEvent, TextInputEvent, PointerPressedEvent, PointerReleasedEvent, PointerWheelChangedEvent })
            AddHandler(input, new EventHandler<RoutedEventArgs>((_, e) => e.Handled |= heldBy is not null), RoutingStrategies.Tunnel);
        ControlKeyEvents.AttachFormKeys(this, windowContext);
        // Activating a form tells the program, which raises Activate and Deactivate (#994). A held form is never active: Windows
        // doesn't activate a disabled window, and activating it brings the modal form forward.
        Activated += (_, _) =>
        {
            // Once this activation is through. Windows gives this window the keyboard at the end of it, and took it from the modal form that had come forward
            // meanwhile (measured, #9138).
            if (heldBy is not null)
                Dispatcher.UIThread.Post(() => heldBy?.ActivateForm(), DispatcherPriority.Send);
            else
                windowContext.Program?.Activated(windowContext);
        };
    }

    private IFormView? heldBy;

    public IFormView? HeldBy
    {
        get => heldBy;
        set
        {
            heldBy = value;
            // Its controls stop taking hits, which disabling them would do too, greying each one (#822).
            if (Content is InputElement content)
                content.IsHitTestVisible = value is null;
        }
    }

    public void ActivateForm() => Activate();

    // Form_Load is not raised here: the program raises Initialize and Load before the window is shown (#822, #994).

    // VB size setters raise inside their scope; Move holds both Width and Height together (#1569, #2389).
    private int resizingOnce;
    private bool resizePending;

    /// <summary>
    /// Holds Resize back until the returned scope ends, and then raises it once if the size changed: a form's Move sets
    /// Width and Height together, and VB6 raises one Resize for the two, with both new (measured, #1569).
    /// </summary>
    internal IDisposable ResizeOnce()
    {
        resizingOnce++;
        return new ResizeScope(this);
    }

    private sealed class ResizeScope(VBFormRuntime form) : IDisposable
    {
        private bool done;

        public void Dispose()
        {
            if (done)
                return;
            done = true;
            if (--form.resizingOnce == 0 && form.resizePending)
            {
                form.resizePending = false;
                form.windowContext.WindowResized(sizeSet: true);
            }
        }
    }

    // Whether the window system has sized the window since it was first shown. Until then ClientSize is still the size the
    // window was made at, the platform's default, and the size it is being shown at is its Width and Height (#994).
    private bool sized;

    /// <inheritdoc/>
    public (Size Size, WindowState State) Extent
    {
        get
        {
            if (WindowState == WindowState.Minimized)
                return (default, WindowState.Minimized);
            // A native size report can round the assigned size without changing the VB dimensions (#5512).
            var useClientSize = sized || double.IsNaN(Width) || double.IsNaN(Height);
            var size = useClientSize ? ClientSize : new Size(Width, Height);
            // At 150% the window system can already have truncated the other axis. Use the same dimensions
            // for the setter and its later native report, so that truncation cannot raise a second Resize (#5313, #7155).
            size = new Size(FormFrame.WindowSize(this, vertical: false, size.Width),
                FormFrame.WindowSize(this, vertical: true, size.Height));
            return (new Size(Math.Round(size.Width * RenderScaling), Math.Round(size.Height * RenderScaling)), WindowState);
        }
    }

    private bool windowResizePending;

    // State and client-size notifications describe one window change (#2389). Wait for layout to settle, but drain
    // before the next input, so a border drag still raises Resize for each move rather than only at its end.
    private void QueueWindowResize()
    {
        if (windowResizePending)
            return;
        windowResizePending = true;
        Dispatcher.UIThread.Post(() =>
        {
            windowResizePending = false;
            windowContext.WindowResized(paintGrowth: true);
        }, DispatcherPriority.Loaded);
    }

    protected override void OnResized(WindowResizedEventArgs e)
    {
        base.OnResized(e);
        sized |= IsVisible;
        QueueWindowResize();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // Shown, Resize the first time since the form loaded (#994). Win32 doesn't report a client resize when minimizing,
        // where VB6 raises Resize with WindowState already 1, so the state is watched too.
        if (change.Property == IsVisibleProperty && IsVisible)
            windowContext.Shown();
        else if (change.Property == WidthProperty || change.Property == HeightProperty)
        {
            // Use the requested size until layout reports it, and raise inside the setter, even in Load (#1570).
            sized = false;
            if (resizingOnce > 0)
                resizePending = true;
            else if (IsVisible)
                QueueWindowResize();
            else
                windowContext.WindowResized(sizeSet: true);
        }
        else if (change.Property == WindowStateProperty)
        {
            if (WindowState == WindowState.Minimized)
                windowContext.WindowResized();
            else
                QueueWindowResize();
        }
    }

    public System.Threading.Tasks.Task<int> CompareRowsAsync(string name, int row1, int row2, int cmp, int? index = null) =>
        windowContext.CompareRowsAsync(name, row1, row2, cmp, index);

    public void ExecuteKeyboardEvent(string name, IReadOnlyList<Vb6Value> args, int writable, Action<int> completed) =>
        windowContext.ExecuteKeyboardEvent(name, args, writable, completed);

    public void ExecuteSub(string name, IReadOnlyList<Vb6Value>? args = null)
    {
        windowContext.ExecuteSub(name, args);
    }

    public void ExecuteEventByRef(string name, IReadOnlyList<Vb6Value> args, int byRefIndex, Action<Vb6Value> completed) =>
        windowContext.ExecuteEventByRef(name, args, byRefIndex, completed);

    public System.Threading.Tasks.Task ExecuteEditEventAsync(string name, IList<Vb6Value> args) =>
        windowContext.ExecuteEditEventAsync(name, args);

    public void ExecuteSubIf(string name, IReadOnlyList<Vb6Value>? args, Func<bool> when) =>
        windowContext.ExecuteSubIf(name, args, when);

    public System.Threading.Tasks.Task ExecuteControlEventAsync(string name, IReadOnlyList<CallArg> args) =>
        windowContext.ExecuteControlEventAsync(name, args);

    public bool Handles(string name) => windowContext.Handles(name);

    public void ExecuteEvent(string name, Func<IReadOnlyList<Vb6Value>> args, EventCoalescing coalescing = EventCoalescing.None, Func<bool>? when = null) =>
        windowContext.ExecuteEvent(name, args, coalescing, when);

    public void ExecuteTimer(string name, IReadOnlyList<Vb6Value>? args = null, Func<bool>? when = null) => windowContext.ExecuteTimer(name, args, when);

    public Task<bool> UnloadAsync(int mode) => windowContext.UnloadAsync(mode);

    public void SetContent(Control content) => Content = content;

    private bool positioned;
    internal bool CenterOnShow { get; set; }

    // A disabled form is shown without being activated, so the control that had the focus keeps it (measured, #1101).

    public void ShowForm() => ShowForm(null);

    // A child brings its hidden parent back without another parent Activate after the first Show. The first Activate
    // waits for the running handler even inside the parent's own Load, as the child's does (oracle PR #7187, qj and qk).
    internal void ShowForMdiChild() => ShowForm(null, activate: !positioned);

    internal void ShowModalForm(Window? owner)
    {
        ShowInTaskbar = false;
        // Ownership for promotion over an owned descendant is unmeasured; keep that form unowned, not a native cycle.
        for (WindowBase? ancestor = owner; ancestor is not null; ancestor = ancestor.Owner)
            if (ReferenceEquals(ancestor, this))
            {
                ClearLeavingOwnership();
                owner = null;
                break;
            }
        ShowForm(owner);
    }

    internal void ClearModalOwner() => Owner = null;

    private void ShowForm(Window? owner, bool activate = true)
    {
        if (!positioned && CenterOnShow)
        {
            AvaloniaInterop.FormPosition.Center(this);
            WindowStartupLocation = WindowStartupLocation.Manual;
        }
        positioned = true;
        ShowActivated = activate && IsEnabled;
        var wasShown = IsVisible;
        if (owner is null)
            Show();
        else
        {
            // Show(owner) leaves an already visible window alone; VB6 also allows modeless-to-modal Show (#822).
            Owner = owner;
            Show(owner);
        }
        // The last visible form hidden and re-shown keeps its VB focus, without another GotFocus (#3936).
        if (activate && ReferenceEquals(windowContext.Program?.ActiveForm, windowContext.FormInstance))
            ActiveControl?.Focus();
        // Own a new window's activation before the next statement, even when the platform callback waits (#4744,
        // Sub Main). Activated posts the events (#994).
        if (activate && (windowContext.Loading || !wasShown) && IsEnabled && heldBy is null)
            windowContext.Program?.Activated(windowContext);
        MessageBoxFormHold.RefreshNative(this);
    }

    private void ClearLeavingOwnership()
    {
        // VB6 hides only the requested form (#3936); Avalonia hides owned children too.
        foreach (var child in OwnedWindows)
            if (child is IRuntimeFormView form)
                form.ClearModalOwner();
        ClearModalOwner();
    }

    public void HideForm()
    {
        ClearLeavingOwnership();
        Hide();
        MessageBoxFormHold.RefreshNative(this);
    }

    public bool IsShown => IsVisible;

    public void CloseForm()
    {
        // The program chooses the previously active form (#994), not necessarily this modal form's owner (#4618).
        ClearLeavingOwnership();
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        windowContext.WindowClosed();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // The close box asks the program first, as VB6's does: QueryUnload with UnloadMode 0, then Unload, and either may
        // cancel. The window closes once the form has unloaded (#973). A close from code, End, Stop or the IDE shutting
        // down is not the program's to refuse.
        if (e.CloseReason == WindowCloseReason.WindowClosing && !e.IsProgrammatic && windowContext.UnloadFromCloseBox())
            e.Cancel = true;
        base.OnClosing(e);
    }
}
