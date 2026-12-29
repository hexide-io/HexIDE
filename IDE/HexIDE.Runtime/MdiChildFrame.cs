using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Dialogs;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Running;

namespace HexIDE.Runtime;

internal sealed class MdiChildFrame : UserControl, IRuntimeFormView, IModuleExecutionRoot
{
    // What each BorderStyle's frame adds to the client: a sizable one 240 by 585 twips, a fixed one 90 by 435 and None nothing (measured,
    // docs/vb6-fidelity-oracle/an-mdi-form-and-its-child-at-run-time.md). Layout uses DIPs at 15 twips each (#7076).
    private const double CaptionBarHeight = 23;
    private readonly VBFormBorderStyle borderStyle;
    private readonly Size savedClient;
    private double Side => borderStyle switch { VBFormBorderStyle.None => 0, VBFormBorderStyle.Sizable or VBFormBorderStyle.SizableToolWindow => 8, _ => 3 };
    private double CaptionHeight => borderStyle == VBFormBorderStyle.None ? 0 : CaptionBarHeight;
    private const double MinimizedHeight = 28;
    private const double MinimizedWidth = 160;
    private readonly Border frame;
    private readonly Border captionBar;
    private readonly TextBlock title;
    private readonly ContentControl client;
    private readonly Button minimize;
    private readonly Button restore;
    private readonly StackPanel buttons;
    private MdiWorkspace? workspace;
    private Rect normal;
    private Point? dragStart;
    private Point dragOrigin;
    private Control? focusedControl;

    public VBWindowContext Context { get; }
    public IFormView? HeldBy { get; set; }
    public bool IsShown => IsVisible;
    public Control? ActiveControl { get; private set; }
    public WindowState State { get; private set; }
    internal bool IsActive => ReferenceEquals(workspace?.ActiveChild, this);
    internal MdiWorkspace? Workspace => workspace;
    internal Menu? Menus { get; set; }
    internal Action<KeyEventArgs>? MenuShortcut { get; set; }

    public MdiChildFrame(ComponentInstance form, IBasicStandardLibrary library)
    {
        Context = new VBWindowContext(library) { Window = this };
        Name = form.GetPropertyOrDefault(VBProperties.NameProperty);
        VBProps.SetName(this, Name);
        if (form.GetPropertyOrDefault(VBProperties.TagProperty) is {} tag)
            Tag = tag;
        AttachedProperties.SetBackColor(this, form.GetPropertyOrDefault(VBProperties.BackColorProperty));
        AttachedProperties.SetForeColor(this, form.GetPropertyOrDefault(VBProperties.ForeColorProperty));
        AttachedProperties.SetFont(this, form.GetPropertyOrDefault(VBProperties.FontProperty));
        AttachedProperties.SetKeyPreview(this, form.GetPropertyOrDefault(VBProperties.KeyPreviewProperty));
        IsEnabled = form.GetPropertyOrDefault(VBProperties.EnabledProperty);
        IsVisible = false;
        borderStyle = form.GetPropertyOrDefault(FormProperties.FormBorderStyleProperty);
        savedClient = new(form.GetPropertyOrDefault(VBProperties.WidthProperty), form.GetPropertyOrDefault(VBProperties.HeightProperty));
        UseLayoutRounding = false;
        Focusable = true;
        // Tab goes round in the child, as in a form of its own, and the frame isn't one of its stops (measured, #9142).
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetIsTabStop(this, false);
        MessageBoxFormHold.HoldInput(this);

        title = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0) };
        Caption = form.GetPropertyOrDefault(VBProperties.CaptionProperty) ?? "";
        minimize = CaptionButton("Minimize", "−", () => ChangeState(WindowState.Minimized));
        restore = CaptionButton("Restore", "❐", () => ChangeState(WindowState.Normal));
        restore.IsVisible = false;
        var close = CaptionButton("Close", "×", () => Context.UnloadFromCloseBox());
        buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { minimize, restore, close } };
        DockPanel.SetDock(buttons, Dock.Right);
        captionBar = new Border
        {
            Name = "Title",
            Height = CaptionHeight,
            IsVisible = CaptionHeight > 0,
            Child = new DockPanel { Children = { buttons, title } }
        };
        DockPanel.SetDock(captionBar, Dock.Top);
        client = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            [!BackgroundProperty] = this[!BackgroundProperty]
        };
        frame = new Border
        {
            BorderThickness = new Thickness(Side),
            Child = new DockPanel { Children = { captionBar, client } }
        };
        Content = frame;
        SetActive(false);

        AddHandler(PointerPressedEvent, OnFramePressed, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, BlockHeldInput, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, BlockHeldInput, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, BlockHeldInput, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, BlockHeldInput, RoutingStrategies.Tunnel);
        AddHandler(PointerWheelChangedEvent, BlockHeldInput, RoutingStrategies.Tunnel);
        ControlKeyEvents.AttachFormKeys(this, Context);
        captionBar.PointerPressed += BeginDrag;
        captionBar.PointerMoved += MoveDrag;
        captionBar.PointerReleased += EndDrag;
        captionBar.PointerCaptureLost += (_, _) => dragStart = null;
    }

    private static Button CaptionButton(string name, string glyph, Action action)
    {
        var button = new Button
        {
            Name = name, Content = glyph, Width = 22, Height = 20, Focusable = false,
            Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center
        };
        button.Click += (_, _) => action();
        return button;
    }

    internal string Caption
    {
        get => title.Text ?? "";
        set
        {
            if (Caption == value)
                return;
            title.Text = value;
            workspace?.ChildCaptionChanged(this);
        }
    }

    internal void SetActive(bool active)
    {
        captionBar[!Border.BackgroundProperty] =
            captionBar.GetResourceObservable((active ? VbSystemColor.Activecaption : VbSystemColor.Inactivecaption).GetKey()).ToBinding();
        title[!TextBlock.ForegroundProperty] =
            title.GetResourceObservable((active ? VbSystemColor.Captiontext : VbSystemColor.Inactivecaptiontext).GetKey()).ToBinding();
        frame[!Border.BorderBrushProperty] =
            frame.GetResourceObservable((active ? VbSystemColor.Activeborder : VbSystemColor.Inactiveborder).GetKey()).ToBinding();
    }

    /// <summary>
    /// Where the child opens. A sizable one takes the size the workspace gives it, and one with a fixed border, or none, the size it was
    /// saved with (measured).
    /// </summary>
    internal void Place(MdiWorkspace parent, Rect bounds)
    {
        workspace = parent;
        normal = Side == 8 ? bounds
            : new Rect(bounds.Position, new Size(savedClient.Width + 2 * Side, savedClient.Height + 2 * Side + CaptionHeight));
        ApplyGeometry();
    }

    internal void SetGeometry(double? left, double? top, double? width, double? height)
    {
        if (State == WindowState.Minimized)
            throw new VBRunTimeException(VBStandardError.FormCantBeMovedOrSized);
        const double twipsPerDip = VBScaleModeExtensions.PixelToTwips;
        // Each measured: only a child with a sizable border has a smallest size, 2040 by 585 twips, or 630 by 585 for a tool window.
        // The twips assigned are what's read back, but the window's size is whole pixels, so 2627 after 2620 raises no Resize (#7839).
        var (narrowest, lowest) = borderStyle switch
        {
            VBFormBorderStyle.Sizable => (2040d, 585d),
            VBFormBorderStyle.SizableToolWindow => (630d, 585d),
            _ => (0d, 0d),
        };
        var bounds = new Rect(left / twipsPerDip ?? normal.X, top / twipsPerDip ?? normal.Y,
            width is { } w ? Math.Max(w, narrowest) / twipsPerDip : normal.Width,
            height is { } h ? Math.Max(h, lowest) / twipsPerDip : normal.Height);
        var resized = Math.Round(bounds.Width) != Math.Round(normal.Width) || Math.Round(bounds.Height) != Math.Round(normal.Height);
        normal = bounds;
        ApplyGeometry();
        if (resized)
            Context.WindowResized(sizeSet: true);
    }

    private void ApplyGeometry()
    {
        var minimized = State == WindowState.Minimized;
        var bounds = minimized
            ? new Rect(0, workspace!.ClientSize.Height - MinimizedHeight, MinimizedWidth, MinimizedHeight)
            : normal;
        Canvas.SetLeft(this, bounds.X);
        Canvas.SetTop(this, bounds.Y);
        Width = bounds.Width;
        Height = bounds.Height;
        frame.BorderThickness = new Thickness(minimized ? 2 : Side);
        client.IsVisible = !minimized;
        minimize.IsVisible = !minimized;
        restore.IsVisible = minimized;
        workspace?.UpdateScrollBars();
    }

    internal void ChangeState(WindowState state)
    {
        if (state == WindowState.Maximized)
            throw MDIFormRunRefusal.For("Form.WindowState (MDI child)");
        if (workspace is null)
            throw MDIFormRunRefusal.For("Form.WindowState before Load (MDI child)");
        if (State == state)
            return;
        State = state;
        ApplyGeometry();
        Context.WindowResized();
        if (workspace is null || !IsShown || State != state)
            return;
        if (state == WindowState.Minimized)
            workspace.Minimized(this);
        else
            ActivateForm();
    }

    internal void RepositionMinimized() =>
        Canvas.SetTop(this, workspace!.ClientSize.Height - MinimizedHeight);

    internal Size ClientSize => State == WindowState.Minimized
        ? default
        : ClientSizeOf(Width, Height);

    // #7435 infers from ordinary forms that minimizing a child preserves its AutoRedraw surface.
    internal Size DrawingClientSize => State == WindowState.Minimized
        ? ClientSizeOf(normal.Width, normal.Height)
        : ClientSize;

    // The client comes from the whole-pixel outer size less the frame, while Width and Height keep their twips (measured, #7839).
    private Size ClientSizeOf(double width, double height) =>
        new(Math.Max(0, Math.Round(width) - 2 * Side), Math.Max(0, Math.Round(height) - 2 * Side - CaptionHeight));

    public (Size Size, WindowState State) Extent
    {
        get
        {
            var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            var size = ClientSize;
            return (new Size(Math.Round(size.Width * scale), Math.Round(size.Height * scale)), State);
        }
    }

    public void SetContent(Control content) => client.Content = content;

    public void ShowForm()
    {
        if (!IsVisible)
        {
            IsVisible = true;
            workspace?.ChildShown(this);
            workspace?.UpdateScrollBars();
            Context.Shown();
        }
        ActivateForm();
    }

    public void ActivateForm()
    {
        if (HeldBy is { } held)
            held.ActivateForm();
        else if (IsVisible && IsEnabled && State != WindowState.Minimized)
            workspace?.Activate(this);
    }

    public void HideForm()
    {
        var unloading = Context.FormInstance is { FormUnloaded: true };
        if (!unloading)
            workspace?.CheckChildHide(this);
        using var posting = unloading ? null : Context.Events.Posting();
        IsVisible = false;
        workspace?.UpdateScrollBars();
        workspace?.RemoveFromActivation(this, unloading);
    }

    public void CloseForm()
    {
        IsVisible = false;
        workspace?.Detach(this);
        workspace = null;
    }

    public IDisposable? ResizeOnce() => null;

    public void ControlFocused(Control control)
    {
        ActiveControl = control;
        if (!IsActive || ReferenceEquals(focusedControl, control))
            return;
        workspace?.ParentForm.BlurControl();
        BlurControl();
        focusedControl = control;
        var member = FormControls.TryOf(control, out _);
        PressOrder.Raise(control, () => control.ExecuteSubIf(ComponentBaseClass.GotFocusEvent, () => !member || FormControls.TryOf(control, out _)));
    }

    public Control? FocusedControl => focusedControl;

    public bool FocusMoved(Control? control)
    {
        if (control is not null)
            ActiveControl = control;
        if (!IsActive)
            return false;
        if (control is not null)
            workspace?.ParentForm.BlurControl();
        focusedControl = control;
        return true;
    }

    /// <summary>Another child is taking the focus. What a UserControl raises inside itself comes when the returned action is run, after
    /// that child's GotFocus; the form's own LostFocus comes now (measured, #8063).</summary>
    internal Action? BlurForAnotherChild()
    {
        if (focusedControl is not VBUserControl left)
        {
            BlurControl();
            return null;
        }
        focusedControl = null;
        return UserControlFocus.LeaveForAnotherChild(this, left);
    }

    public void BlurControl(Control? next = null)
    {
        if (next is not null)
            ActiveControl = next;
        var previous = focusedControl;
        focusedControl = null;
        if (previous is VBUserControl left)
            UserControlFocus.Leave(this, left);
        else if (previous is not null)
            PressOrder.Raise(previous, () => previous.ExecuteSub(ComponentBaseClass.LostFocusEvent));
    }

    public void RestoreControlFocus()
    {
        if (ActiveControl is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } control)
            control.Focus();
        else
            Focus();
    }

    private void BlockHeldInput(object? sender, RoutedEventArgs e) => e.Handled |= HeldBy is not null;

    private void OnFramePressed(object? sender, PointerPressedEventArgs e)
    {
        if (HeldBy is not null)
        {
            HeldBy.ActivateForm();
            e.Handled = true;
            return;
        }
        // Caption buttons do not raise the frame first. In particular, closing an inactive child leaves activation alone.
        if (e.Source is Visual source && (ReferenceEquals(source, buttons) || buttons.IsVisualAncestorOf(source)))
            return;
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            Dispatcher.UIThread.Post(ActivateForm, DispatcherPriority.Input);
    }

    private void BeginDrag(object? sender, PointerPressedEventArgs e)
    {
        if (workspace is null || State == WindowState.Minimized || !e.GetCurrentPoint(captionBar).Properties.IsLeftButtonPressed)
            return;
        dragStart = e.GetPosition(workspace);
        dragOrigin = normal.Position;
        e.Pointer.Capture(captionBar);
        e.Handled = true;
    }

    private void MoveDrag(object? sender, PointerEventArgs e)
    {
        if (dragStart is not { } start || workspace is null)
            return;
        var position = dragOrigin + (e.GetPosition(workspace) - start);
        normal = new Rect(position, normal.Size);
        ApplyGeometry();
        e.Handled = true;
    }

    private void EndDrag(object? sender, PointerReleasedEventArgs e)
    {
        if (dragStart is null)
            return;
        MoveDrag(sender, e);
        e.Pointer.Capture(null);
        dragStart = null;
    }

    public EventPump Events => Context.Events;
    public bool Handles(string name) => Context.Handles(name);
    public void ExecuteSub(string name, IReadOnlyList<Vb6Value>? args = null) => Context.ExecuteSub(name, args);
    public void ExecuteSubIf(string name, IReadOnlyList<Vb6Value>? args, Func<bool> when) => Context.ExecuteSubIf(name, args, when);
    public void ExecuteEvent(string name, Func<IReadOnlyList<Vb6Value>> args, EventCoalescing coalescing = EventCoalescing.None, Func<bool>? when = null) =>
        Context.ExecuteEvent(name, args, coalescing, when);
    public void ExecuteTimer(string name, IReadOnlyList<Vb6Value>? args = null, Func<bool>? when = null) => Context.ExecuteTimer(name, args, when);
    public void ExecuteKeyboardEvent(string name, IReadOnlyList<Vb6Value> args, int writable, Action<int> completed) =>
        Context.ExecuteKeyboardEvent(name, args, writable, completed);
    public void ExecuteEventByRef(string name, IReadOnlyList<Vb6Value> args, int byRefIndex, Action<Vb6Value> completed) =>
        Context.ExecuteEventByRef(name, args, byRefIndex, completed);
    public Task ExecuteEditEventAsync(string name, IList<Vb6Value> args) => Context.ExecuteEditEventAsync(name, args);
    public Task ExecuteControlEventAsync(string name, IReadOnlyList<CallArg> args) => Context.ExecuteControlEventAsync(name, args);
    public Task<int> CompareRowsAsync(string name, int row1, int row2, int cmp, int? index = null) => Context.CompareRowsAsync(name, row1, row2, cmp, index);
    public Task<bool> UnloadAsync(int mode) => Context.UnloadAsync(mode);
}
