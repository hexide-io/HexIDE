using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using HexIDE.Runtime.Components;
using Avalonia.Media;
using Avalonia.Threading;
using HexIDE.Controls;
using HexIDE.Events;
using HexIDE.IDE;
using R3;
using Serilog;

namespace HexIDE.VisualDesigner;

public partial class FormEditView : UserControl
{
    public FormEditView()
    {
        InitializeComponent();
        FormContainer.AddHandler(KeyDownEvent, OnDesignerKeyDown, RoutingStrategies.Tunnel);
        // Whether a button is held anywhere on the form, a control's own drag included, which marks its events handled.
        FormContainer.AddHandler(PointerPressedEvent, (_, e) => _buttonHeld = AnyButton(e.GetCurrentPoint(FormContainer)),
            RoutingStrategies.Tunnel, handledEventsToo: true);
        FormContainer.AddHandler(PointerReleasedEvent, (_, e) => _buttonHeld = AnyButton(e.GetCurrentPoint(FormContainer)),
            RoutingStrategies.Tunnel, handledEventsToo: true);
        FormContainer.AddHandler(PointerCaptureLostEvent, (_, _) => _buttonHeld = false,
            RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        ControlsContainer.ReferenceChanged += OnControlsContainerReferenceChanged;
        ControlsContainer.ContainerClearing += OnControlRemoved;
        NewControlSpawner.AddHandler(PointerPressedEvent, OnNewControlStarted);
        NewControlSpawner.AddHandler(PointerMovedEvent, OnNewControlMoving);
        NewControlSpawner.AddHandler(PointerReleasedEvent, OnNewPointerReleased);

        // DoubleTapped must be registered with handledEventsToo because ListBoxItem
        // (ControlItem) marks PointerPressed as handled, which prevents the gesture
        // recognizer from firing DoubleTapped through normal XAML routing.
        ControlsContainer.AddHandler(DoubleTappedEvent, VisualControl_OnDoubleTapped,
            Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);

        ControlsContainer.AddHandler(PointerPressedEvent, OnDesignerPagePressed,
            Avalonia.Interactivity.RoutingStrategies.Tunnel);
        FormContainer.AddHandler(PointerMovedEvent, OnFormPointerMoved);
        FormContainer.AddHandler(PointerReleasedEvent, OnFormPointerReleased);
        FormContainer.AddHandler(DoubleTappedEvent, OnFrameDoubleTapped);
        FormMenuBar.AddHandler(MenuItem.ClickEvent, OnMenuItemClicked);
        FormMenuBar.AddHandler(PointerPressedEvent, (_, e) => _pressInMenu = e);
        // An open menu lies over the form's face, and a double click in it isn't one on the form.
        FormMenuBar.AddHandler(DoubleTappedEvent, (_, e) => e.Handled = true);
    }

    // The control with the keyboard focus takes it along when it's deleted, cut, or undone, and with nothing focused
    // Ctrl+Z, Ctrl+V and the toolbar's Edit buttons do nothing until the form is clicked (#8284). So the form takes it, but
    // only when it's lost: a menu has the focus while its command runs, and has it to give back once it closes.
    private void OnControlRemoved(object? sender, ContainerClearingEventArgs e)
    {
        if (e.Container.IsKeyboardFocusWithin)
            FormContainer.Focus();
        else
            Dispatcher.UIThread.Post(() =>
            {
                if (TopLevel.GetTopLevel(this) is Window { IsActive: true } window
                    && window.FocusManager?.GetFocusedElement() is null)
                    FormContainer.Focus();
            }, DispatcherPriority.Background);
    }

    // A control's context menu is IDE chrome, but it opens from inside the ThemeVariantScope that keeps the form's canvas
    // Light, and a popup takes the theme of what it opened from (#3400). So its popup is given the IDE's theme instead, on
    // each opening, because a theme pack can change between two of them. The canvas keeps its own.
    private void ControlMenuOpening(object? sender, EventArgs e)
    {
        if (sender is PopupFlyoutBase flyout && Application.Current is { } app)
            flyout.Popup.SetValue(ThemeVariantScope.RequestedThemeVariantProperty, app.ActualThemeVariant);
    }

    private void OnDesignerPagePressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is FormEditViewModel vm && vm.ToolsBoxToolViewModel is { IsCursorSelected: true }
            && e.Source is Control { DataContext: ComponentInstanceViewModel { Instance.BaseClass: IDesignerPages } }
            && e.GetCurrentPoint(ControlsContainer).Properties.IsLeftButtonPressed
            && vm.SwitchDesignerPage(e.GetPosition(ControlsContainer)))
            e.Handled = true;
    }

    private Point newControlInitialPress;
    private bool isSpawningNewControl;
    private IDisposable? selectedComponentSub;
    private IDisposable? settingsSub;

    // Rubber-band state
    private Point _rubberBandStart;
    private bool _isRubberBanding;

    // Guards against selection-change loops between VM and ControlsContainer
    private bool _syncingSelection;

    private bool _buttonHeld;

    private static bool AnyButton(PointerPoint point) =>
        point.Properties is { IsLeftButtonPressed: true } or { IsRightButtonPressed: true } or { IsMiddleButtonPressed: true };

    private void OnNewPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (isSpawningNewControl && NewControlSpawnerPhantom.IsVisible)
        {
            if (DataContext is FormEditViewModel vm)
            {
                Log.Debug("FormEditView: Spawning control at ({Left},{Top} {Width}x{Height})",
                    Canvas.GetLeft(NewControlSpawnerPhantom), Canvas.GetTop(NewControlSpawnerPhantom),
                    NewControlSpawnerPhantom.Width, NewControlSpawnerPhantom.Height);
                vm.SpawnControlDrawn(newControlInitialPress, e.GetPosition(NewControlSpawner));
                if (ControlsContainer.ContainerFromIndex(ControlsContainer.SelectedIndex) is { } control)
                {
                    control.Focus();
                }
            }
            NewControlSpawnerPhantom.IsVisible = false;
        }
        isSpawningNewControl = false;
    }

    private void OnDesignerKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not FormEditViewModel vm)
            return;

        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var commandModifiers = Application.Current!.PlatformSettings!.HotkeyConfiguration.CommandModifiers;
            var resize = e.KeyModifiers == KeyModifiers.Shift;
            if (resize || e.KeyModifiers == commandModifiers)
            {
                var horizontal = e.Key is Key.Left or Key.Right;
                var direction = e.Key is Key.Left or Key.Up ? -1 : 1;
                e.Handled = vm.NudgeSelection(horizontal, direction, resize);
            }
            else if (e.KeyModifiers == KeyModifiers.None && vm.SelectedComponent is not null)
            {
                vm.SelectInArrowDirection(e.Key);
                e.Handled = true;
            }
            return;
        }

        // VB6's designer visits every indexed control, ignoring runtime properties and containment (#4211).
        var controls = vm.Components.Where(c => c.HasTabIndex).ToArray();

        // While a button is held, Esc belongs to the drag in progress, not to the selection. An abandoned hold presses
        // Escape and then moves back to where it was pressed and lets go, which puts a moved control back; selecting the
        // form first would leave the control where the drag had taken it (HeldButtonTests).
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && !_buttonHeld
            && vm.SelectedComponents.Count <= 1)
        {
            vm.SelectedComponent = vm.Form;
        }
        else if (e.Key == Key.Tab && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift
            && controls.Length > 0)
        {
            var ordered = controls.OrderBy(c => c.TabIndex).ToArray();
            var index = Array.IndexOf(ordered, vm.SelectedComponent);
            var backwards = e.KeyModifiers == KeyModifiers.Shift;
            var next = index < 0 ? (backwards ? ordered.Length - 1 : 0)
                : (index + (backwards ? ordered.Length - 1 : 1)) % ordered.Length;
            vm.SelectedComponent = ordered[next];
        }
        else
            return;

        FormContainer.Focus();
        e.Handled = true;
    }

    private void OnNewControlMoving(object? sender, PointerEventArgs e)
    {
        if (isSpawningNewControl && DataContext is FormEditViewModel vm)
        {
            var point = e.GetCurrentPoint(NewControlSpawner).Position;
            var (rect, _) = vm.DrawnControlRectangle(newControlInitialPress, point);
            Canvas.SetLeft(NewControlSpawnerPhantom, rect.Left);
            Canvas.SetTop(NewControlSpawnerPhantom, rect.Top);
            NewControlSpawnerPhantom.Width = rect.Width;
            NewControlSpawnerPhantom.Height = rect.Height;
            NewControlSpawnerPhantom.IsVisible = true;
        }
    }

    private void OnNewControlStarted(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(NewControlSpawner);
        if (point.Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
        {
            isSpawningNewControl = true;
            newControlInitialPress = point.Position;
        }
    }

    // A control HexIDE does not model is carried, not edited (#157): a press on its box selects nothing and starts no
    // marquee, which handling it here is enough to ensure, since OnFormPressed ignores a handled press.
    private void OnUnmodelledControlPressed(object? sender, PointerPressedEventArgs e) => e.Handled = true;

    // PointerPressed on the form canvas background (fires only when not handled by a child control).
    private void OnFormPressed(object? sender, PointerPressedEventArgs e)
    {
        // An open menu's presses come here through the menu bar. Taking the pointer for a selection box would keep the menu from
        // hearing the button come up.
        if (ReferenceEquals(e, _pressInMenu)) return;
        if (e.Handled)
            return;

        if (DataContext is not FormEditViewModel vm)
            return;

        if (!vm.ToolsBoxToolViewModel.IsCursorSelected)
            return;

        if (e.GetCurrentPoint(FormContainer).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
            return;

        _rubberBandStart = e.GetPosition(ControlsContainer);
        _isRubberBanding = false;
        e.Pointer.Capture(FormContainer);
    }

    private void OnFormPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer.Captured, FormContainer))
            return;

        if (!e.GetCurrentPoint(FormContainer).Properties.IsLeftButtonPressed)
        {
            CancelRubberBand();
            return;
        }

        var pos = e.GetPosition(ControlsContainer);
        if (!_isRubberBanding &&
            (Math.Abs(pos.X - _rubberBandStart.X) > 3 || Math.Abs(pos.Y - _rubberBandStart.Y) > 3))
        {
            _isRubberBanding = true;
        }

        if (_isRubberBanding)
            UpdateRubberBandRect(pos);
    }

    private void OnFormPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer.Captured, FormContainer))
            return;

        e.Pointer.Capture(null);

        if (_isRubberBanding)
        {
            var pos = e.GetPosition(ControlsContainer);
            CommitRubberBand(pos, (e.KeyModifiers & KeyModifiers.Control) != 0);
            HideRubberBandRect();
        }
        else
        {
            // Plain click on empty canvas — select the form (clears control selection).
            if (DataContext is FormEditViewModel vm)
                vm.SelectedComponent = vm.Form;
        }

        _isRubberBanding = false;
    }

    private void UpdateRubberBandRect(Point current)
    {
        var left   = Math.Min(_rubberBandStart.X, current.X);
        var top    = Math.Min(_rubberBandStart.Y, current.Y);
        var width  = Math.Abs(current.X - _rubberBandStart.X);
        var height = Math.Abs(current.Y - _rubberBandStart.Y);

        Canvas.SetLeft(RubberBandRect, left);
        Canvas.SetTop(RubberBandRect, top);
        RubberBandRect.Width  = Math.Max(1, width);
        RubberBandRect.Height = Math.Max(1, height);
        RubberBandRect.IsVisible = true;
    }

    private void HideRubberBandRect() => RubberBandRect.IsVisible = false;

    private void CancelRubberBand()
    {
        HideRubberBandRect();
        _isRubberBanding = false;
    }

    private void CommitRubberBand(Point end, bool addToExisting)
    {
        if (DataContext is not FormEditViewModel vm) return;

        var rubberRect = new Rect(
            Math.Min(_rubberBandStart.X, end.X),
            Math.Min(_rubberBandStart.Y, end.Y),
            Math.Abs(end.X - _rubberBandStart.X),
            Math.Abs(end.Y - _rubberBandStart.Y));

        var matched = new List<int>();
        for (int i = 0; i < ControlsContainer.Items.Count; i++)
        {
            if (ControlsContainer.Items[i] is ComponentInstanceViewModel item)
            {
                var itemRect = new Rect(item.Left, item.Top, item.Width, item.Height);
                if (rubberRect.Intersects(itemRect))
                    matched.Add(i);
            }
        }

        if (matched.Count == 0)
        {
            if (!addToExisting)
                vm.SelectedComponent = vm.Form;
            return;
        }

        _syncingSelection = true;
        try
        {
            ControlsContainer.Selection.BeginBatchUpdate();
            if (!addToExisting)
                ControlsContainer.Selection.Clear();
            foreach (var i in matched)
                ControlsContainer.Selection.Select(i);
            ControlsContainer.Selection.Select(matched[0]);
            ControlsContainer.Selection.EndBatchUpdate();
        }
        finally
        {
            _syncingSelection = false;
        }

        // Update VM primary to first matched item.
        if (ControlsContainer.ReferenceItem is ComponentInstanceViewModel primary)
        {
            _syncingSelection = true;
            try { vm.SelectedComponent = primary; }
            finally { _syncingSelection = false; }
        }
        vm.SetSelectedComponents(ControlsContainer.SelectedItems?.OfType<ComponentInstanceViewModel>() ?? []);
    }

    // Fired by ControlsContainer when the user changes selection interactively.
    private void OnControlsContainerReferenceChanged(object? sender, EventArgs e)
    {
        if (_syncingSelection) return;
        if (DataContext is not FormEditViewModel vm) return;

        _syncingSelection = true;
        try
        {
            vm.SelectedComponent = ControlsContainer.ReferenceItem as ComponentInstanceViewModel ?? vm.Form;
            vm.SetSelectedComponents(ControlsContainer.SelectedItems?.OfType<ComponentInstanceViewModel>() ?? []);
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private void VisualControl_OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        Log.Debug("FormEditView: DoubleTapped fired, sender={Sender}, e.Source={Source}, e.Source.DataContext={DC}",
            sender?.GetType().Name, (e.Source as Control)?.GetType().Name, (e.Source as Control)?.DataContext?.GetType().Name);

        // Walk up from e.Source to find the ComponentInstanceViewModel.
        // The source may be the ControlItem itself, the ControlRenderer, or a child Image.
        ComponentInstanceViewModel? vm = null;
        var current = e.Source as Control;
        while (current != null && current != this)
        {
            if (current.DataContext is ComponentInstanceViewModel found)
            {
                vm = found;
                break;
            }
            current = current.Parent as Control;
        }

        if (vm == null)
        {
            Log.Debug("FormEditView: DoubleTapped — no ComponentInstanceViewModel found in visual tree, ignoring");
            return;
        }

        if (DataContext is not FormEditViewModel rootVm)
        {
            Log.Warning("FormEditView: DoubleTapped — DataContext is not FormEditViewModel");
            return;
        }

        rootVm.RequestControlDoubleClickCode(vm);
        e.Handled = true;
    }

    private PointerPressedEventArgs? _pressInMenu;

    // A menu item that opens no menu of its own opens its Click, as in VB6 (#8314). Avalonia raises Click for a separator too, which
    // has no code.
    private void OnMenuItemClicked(object? sender, RoutedEventArgs e)
    {
        if (e.Source is MenuItem { DataContext: ComponentInstanceViewModel { MenuItems.Count: 0 } item } clicked
            && !clicked.Classes.Contains(":separator") && DataContext is FormEditViewModel form)
            form.RequestControlDoubleClickCode(item);
    }

    // OnFormPressed captures the pointer to the frame, and a double tap is raised on whatever holds the pointer, so the one a
    // person makes on the form's face starts here, outside it (#8356). The caption is the frame's too, and opens nothing in VB6.
    private void OnFrameDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (new Rect(GridPatternBorder.Bounds.Size).Contains(e.GetPosition(GridPatternBorder)))
            OnFormDoubleTapped(sender, e);
    }

    private void OnFormDoubleTapped(object? sender, TappedEventArgs e)
    {
        Log.Debug("FormEditView: Form background DoubleTapped");
        if (DataContext is not FormEditViewModel rootVm)
            return;

        rootVm.RequestCode(rootVm.RootDoubleClickProcedure,
            rootVm.Form.Instance.BaseClass.Name,
            rootVm.Form.Instance.BaseClass.DesignerDoubleClickEvent);
        e.Handled = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        selectedComponentSub?.Dispose();
        settingsSub?.Dispose();
        if (DataContext is FormEditViewModel vm)
        {
            selectedComponentSub = vm.ObservePropertyChanged(x => x.SelectedComponent)
                .Subscribe(selectedComponent =>
                {
                    // Form adorner: show resize handles on the form border when form itself is selected.
                    if (selectedComponent == vm.Form)
                    {
                        var adorner = new ResizeAdorner { AllowedDirection = ResizeAdornerDirections.All & ~(ResizeAdornerDirections.Left | ResizeAdornerDirections.Top) };
                        // VB6 gives a form the size it's dragged to, and keeps the grid for its controls (measured, #8376).
                        SnapGridUtils.SetSnapToGrid(adorner, false);
                        // The handles sit on the frame, as VB6's do, and drag the frame's size. The form's Width and
                        // Height are its client's (#924), and grow by what the frame does, in whole pixels, as VB6's do. A side
                        // that's dragged grows from the size it's drawn with, and one that isn't keeps what the file says (#8132).
                        Size frame = default, saved = default, drawn = default;
                        adorner.OnDragStarted = () =>
                        {
                            frame = FormContainer.Bounds.Size;
                            saved = new Size(vm.Form.Width, vm.Form.Height);
                            drawn = new Size(vm.ClientWidth, vm.ClientHeight);
                            vm.BeginDrag([vm.Form]);
                        };
                        adorner.ApplySize = dragged =>
                        {
                            vm.Form.Width = Grown(saved.Width, drawn.Width, Math.Round(dragged.Width - frame.Width));
                            vm.Form.Height = Grown(saved.Height, drawn.Height, Math.Round(dragged.Height - frame.Height));

                            static double Grown(double saved, double drawn, double by) => by == 0 ? saved : Math.Max(1, drawn + by);
                        };
                        adorner.OnDragCompleted = () => vm.EndDrag();
                        AdornerLayer.SetAdorner(FormContainer, adorner);
                    }
                    else
                    {
                        AdornerLayer.SetAdorner(FormContainer, null);
                    }

                    // Sync ControlsContainer to the VM-driven single selection.
                    if (!_syncingSelection)
                        ControlsContainer.SetSingleSelection(selectedComponent);
                });

            ControlsContainer.BeginDragCallback = vm.BeginDrag;
            ControlsContainer.EndDragCallback = vm.EndDrag;

            ApplyGridSettings(vm.Settings);
            vm.Settings.PropertyChanged += OnSettingsPropertyChanged;
            settingsSub = Disposable.Create(() =>
            {
                vm.Settings.PropertyChanged -= OnSettingsPropertyChanged;
                ControlsContainer.BeginDragCallback = null;
                ControlsContainer.EndDragCallback = null;
            });
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        selectedComponentSub?.Dispose();
        settingsSub?.Dispose();
    }

    private void OnSettingsPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ISettingsService.ShowGrid) or nameof(ISettingsService.GridWidth)
            or nameof(ISettingsService.GridHeight) or nameof(ISettingsService.AlignToGrid))
        {
            if (DataContext is FormEditViewModel vm)
                ApplyGridSettings(vm.Settings);
        }
    }

    private void ApplyGridSettings(ISettingsService settings)
    {
        SnapGridUtils.SetSnapToGrid(this, settings.AlignToGrid);
        SnapGridUtils.SetGridSize(this, settings.GridWidth);

        if (settings.ShowGrid)
        {
            var w = settings.GridWidth;
            var h = settings.GridHeight;
            var sizeStr = $"0,0,{w},{h}";
            GridPatternBorder.Background = new VisualBrush
            {
                SourceRect = RelativeRect.Parse(sizeStr),
                DestinationRect = RelativeRect.Parse(sizeStr),
                TileMode = TileMode.Tile,
                Stretch = Stretch.UniformToFill,
                Visual = BuildGridDotCanvas(w, h)
            };
        }
        else
        {
            GridPatternBorder.Background = Brushes.Transparent;
        }
    }

    private static Canvas BuildGridDotCanvas(int w, int h)
    {
        var canvas = new Canvas { Width = w, Height = h, Background = Brushes.Transparent };
        var dot = new Rectangle
        {
            Width = 1, Height = 1,
            Fill = (IBrush)Application.Current!.FindResource("FormGridPatternBrush")!
        };
        canvas.Children.Add(dot);
        return canvas;
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        // A letter pressed with a menu open is meant for the menu, not for the property that's selected.
        if (e.Source is Control c && !FormMenuBar.GetRealizedContainers().OfType<MenuItem>().Any(menu => menu.IsSubMenuOpen))
        {
            if (DataContext is FormEditViewModel viewModel)
            {
                viewModel.EventBus.Publish(new TextInputForPropertyEvent(e.Text));
            }
        }
    }
}
