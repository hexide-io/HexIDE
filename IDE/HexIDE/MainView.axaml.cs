using System;
using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Linq;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.LogicalTree;
using TextEditor = AvaloniaEdit.TextEditor;
using Dock.Model.Core;
using Dock.Model.Controls;
using Dock.Model.Mvvm.Controls;
using HexIDE.Forms.Views;
using HexIDE.Forms.ViewModels;
using HexIDE.VisualDesigner;
using HexIDE.Tools;
using HexIDE.Tools.ObjectBrowser;
using HexIDE.Tools.LanguageServers;
using HexIDE.Tools.Diagnostics;
using HexIDE.Tools.ProtocolInspector;
using HexIDE.VisualDesigner.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Labs.Input;
using HexIDE.Addins;
using HexIDE.Projects;
using HexIDE.Menus;
using HexIDE.Utils;

namespace HexIDE;

public partial class MainView : UserControl
{
    private readonly ObservableCollection<MenuItem> _projectItems = [];
    private MenuRenderer? _menuRenderer;

    static MainView()
    {
        // Desktop forms have their own input route. Only Break crosses back into the IDE (#1297, measured SP6).
        // Which windows are a running program's is the contract's question, not an interpreter type's (#4067).
        InputElement.KeyDownEvent.AddClassHandler<Window>((window, e) =>
        {
            if (RunningProgram.Current.Form(window) is not { IsRunning: true }) return;
            if (Static.MainView is not { } main || TopLevel.GetTopLevel(main) is not Window { IsVisible: true }) return;
            var command = ApplicationCommands.BreakProjectCommand;
            foreach (var gesture in command.Gestures)
            {
                if (!gesture.Matches(e)) continue;
                if (command.CanExecute(null, main)) command.Execute(null, main);
                e.Handled = true;
                return;
            }
        }, RoutingStrategies.Tunnel);
    }

    public MainView()
    {
        // Register shortcut tracking before markup or the renderer assigns its first command.
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(MenuUtils).TypeHandle);
        InitializeComponent();
        DockControl.AttachedToVisualTree += (_, _) => PresentRestoredWindows();
        DockControl.PropertyChanged += (_, e) =>
        {
            if (e.Property == Dock.Avalonia.Controls.DockControl.LayoutProperty) PresentRestoredWindows();
        };
        var viewNames = this.GetLogicalDescendants().OfType<Control>().Prepend(this)
            .Where(control => control.Name is not null && ReferenceEquals(this.FindNameScope()!.Find(control.Name), control))
            .ToArray();
        DataContextChanged += (_, _) =>
        {
            _menuRenderer?.Dispose();
            _menuRenderer = DataContext is MainViewViewModel menuVm ? new MenuRenderer(menuVm) : null;
            var names = new NameScope();
            foreach (var control in viewNames) names.Register(control.Name!, control);
            if (_menuRenderer is { } renderer)
                foreach (var (name, item) in renderer.NamedItems) names.Register(name, item);
            names.Complete();
            NameScope.SetNameScope(this, names);
            MainMenuHost.Child = _menuRenderer?.Menu;
            ++_focusRequest;
            _pendingFocus = null;
            if (_focusOwner != null)
            {
                _focusOwner.KeyboardFocusRequested -= FocusDockable;
                _focusOwner.RunFocusReturning -= ReturnFocusWhenActive;
                _focusOwner.AddinWindowMoving -= KeepFocusThroughLayout;
                _focusOwner.PauseFocusRequested -= FocusPausedIde;
                _focusOwner.DesignersSuspending -= FocusBeforeDesignerSuspension;
            }
            _focusOwner = DataContext as MainViewViewModel;
            if (_focusOwner != null)
            {
                _focusOwner.KeyboardFocusRequested += FocusDockable;
                _focusOwner.RunFocusReturning += ReturnFocusWhenActive;
                _focusOwner.AddinWindowMoving += KeepFocusThroughLayout;
                _focusOwner.PauseFocusRequested += FocusPausedIde;
                _focusOwner.DesignersSuspending += FocusBeforeDesignerSuspension;
            }
        };
        LayoutUpdated += (_, _) => TryFocusDockable();
        AddHandler(GotFocusEvent, RememberWhoHasTheKeyboard, handledEventsToo: true);
        // A run that ends from its error box ends while the box still holds this window, which can't take the keyboard until it's
        // let go, and no layout follows that (#8308).
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsEffectivelyEnabledProperty && IsEffectivelyEnabled)
                Dispatcher.UIThread.Post(TryFocusDockable, DispatcherPriority.Background);
        };
        // The presenter is created before Opening; keep its source live while the handler fills it.
        ((MenuFlyout)AddProjectButton.Flyout!).ItemsSource = _projectItems;
        // The automation pipe's section (#6844), in every build, hidden unless the launch opted in with --automation.
        var pipe = new HexIDE.Automation.AutomationPipeSection(HexIDE.Automation.Pipe.AutomationLaunch.Current);
        DockPanel.SetDock(pipe, Avalonia.Controls.Dock.Right);
        StatusBarPanel.Children.Insert(2, pipe);
        // Shows only while unsaved work can't be backed up (#8591).
        var backup = new HexIDE.Recovery.BackupNoticeSection(HexIDE.Recovery.BackupHealth.Current);
        DockPanel.SetDock(backup, Avalonia.Controls.Dock.Right);
        StatusBarPanel.Children.Insert(3, backup);
#if DEBUG
        // The automation server's section (#2451), left of Ln/Col. Added here rather than in the markup so that it compiles
        // out with the server, and a distributed build carries no hidden section.
        var automation = new HexIDE.Automation.AutomationStatusSection(HexIDE.Automation.AutomationServerStatus.Current);
        DockPanel.SetDock(automation, Avalonia.Controls.Dock.Right);
        StatusBarPanel.Children.Insert(2, automation);
#endif
    }

    private void OpenStartOnceWithSubmenu(object? sender, ExecutedRoutedEventArgs e) =>
        _menuRenderer?.OpenSubmenu("StartOnceWithMenuItem");

    private void CanOpenStartOnceWithSubmenu(object? sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = CanOpenSubmenu("StartOnceWithMenuItem", vm => vm.RunWith?.Refresh());
        // As with ExecutingCommand bindings, a handled CanExecute refusal leaves the key available to the editor.
        e.Handled = true;
    }

    private void OpenMakeWithSubmenu(object? sender, ExecutedRoutedEventArgs e) =>
        _menuRenderer?.OpenSubmenu("MakeWithMenuItem");

    private void CanOpenMakeWithSubmenu(object? sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = CanOpenSubmenu("MakeWithMenuItem", vm => vm.MakeWith?.Refresh());
        e.Handled = true;
    }

    private bool CanOpenSubmenu(string name, Action<MainViewViewModel> refresh) =>
        DataContext is MainViewViewModel vm && _menuRenderer?.CanOpenSubmenu(name, () => refresh(vm)) == true;

    private void CanViewCode(object? sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = DataContext is MainViewViewModel vm && vm.ViewCodeCommand.CanExecute(FromProjectExplorer(e));
        e.Handled = true;
    }

    private void ViewCode(object? sender, ExecutedRoutedEventArgs e)
    {
        if (DataContext is not MainViewViewModel vm) return;
        _executingViewCode = true;
        try { vm.ViewCodeCommand.Execute(FromProjectExplorer(e)); }
        finally { _executingViewCode = false; }
    }

    private static bool FromProjectExplorer(RoutedEventArgs e) =>
        (e.Source as Visual)?.FindAncestorOfType<ProjectToolView>(includeSelf: true) is not null;

    private void FocusPausedIde()
    {
        if (TopLevel.GetTopLevel(this) is not Window window) return;
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        // A box over the IDE comes forward in its place. Windows brings a disabled window to the front but gives it no keyboard,
        // so the box lost Esc and Enter to a window that couldn't have them (#8308).
        var front = WindowManager.TopDialogOver(window);
        if (front.IsEnabled) front.Activate();
    }

    private void PresentRestoredWindows()
    {
        // Attachment precedes Show; wait until the owner and Dock's control registration are ready.
        Dispatcher.UIThread.Post(() =>
        {
            if (TopLevel.GetTopLevel(DockControl) is Window { IsVisible: true }
                && DockControl.Layout?.Factory is MainViewViewModel.DockFactory factory)
                factory.PresentRestoredWindows();
        }, DispatcherPriority.Background);
    }

    private MainViewViewModel? _focusOwner;
    private IDockable? _pendingFocus;
    private int _focusRequest;
    private bool _executingViewCode;
    private bool _pendingOnlyIfLost;
    private Tool? _keyboardTool;

    // VB6 gives the keyboard back to the Immediate or the Project window after a run, and from any other tool to the window in
    // front (measured, #8308).
    private void RememberWhoHasTheKeyboard(object? sender, FocusChangedEventArgs e)
    {
        if (PaneOf(e.Source) is { } pane) _keyboardTool = pane is ImmediateToolViewModel or ProjectToolViewModel ? (Tool)pane : null;
    }

    private static IDockable? PaneOf(object? control) =>
        (control as Visual)?.GetSelfAndVisualAncestors().OfType<UserControl>().Select(c => c.DataContext).OfType<IDockable>().FirstOrDefault();

    private void FocusBeforeDesignerSuspension()
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not Control focused) return;
        var designer = focused.GetVisualAncestors().Prepend(focused).OfType<FormEditView>().FirstOrDefault();
        if (designer?.DataContext is not FormEditViewModel { Owner: IDocumentDock area }) return;

        // Keep the command route attached while Dock removes the focused designer and lays out its successor.
        ++_focusRequest;
        _pendingFocus = null;
        HoldFocus();
        if (area.VisibleDockables?.LastOrDefault(tab => tab is not FormEditViewModel) is { } next)
            QueueDockableFocus(next);
    }

    private TopLevel? _holdingFocusIn;

    /// <summary>
    /// Takes the focus, and can take it only until something else in this window does. A click on a toolbar button, which
    /// declines the focus, would otherwise give it to this view, and the button's command would have nothing to act on
    /// (#8293). A running program's own window taking the keyboard is no reason to let go: coming back to the IDE, its
    /// shortcuts and menus act through this view.
    /// </summary>
    internal void HoldFocus()
    {
        Focusable = true;
        if (_holdingFocusIn is null && TopLevel.GetTopLevel(this) is { } window)
        {
            _holdingFocusIn = window;
            window.AddHandler(GotFocusEvent, LetGoOfFocus, handledEventsToo: true);
        }
        Focus();
    }

    private void LetGoOfFocus(object? sender, FocusChangedEventArgs e)
    {
        // A menu borrows the focus, and gives it back when it closes.
        if (ReferenceEquals(e.Source, this)
            || (e.Source as Visual)?.GetSelfAndVisualAncestors().Any(v => v is MenuItem or MenuBase) == true)
            return;
        _holdingFocusIn?.RemoveHandler(GotFocusEvent, LetGoOfFocus);
        _holdingFocusIn = null;
        Focusable = false;
    }

    private void FocusDockable(IDockable dockable, bool reactivating)
    {
        QueueDockableFocus(dockable is CodeEditorViewModel or FormEditViewModel or ImmediateToolViewModel or ProjectToolViewModel
            or PropertiesToolViewModel or ObjectBrowserToolViewModel
            || _executingViewCode && dockable is ArchiveDocumentViewModel or ProjectFileDocumentViewModel or RelatedDocumentEditorViewModel
            || reactivating && dockable is LanguageServersToolViewModel or DiagnosticsToolViewModel or ProtocolInspectorToolViewModel
            || dockable is Addins.AddinToolWindowViewModel { ForDocuments: true, Owner: Dock.Model.Controls.IDocumentDock }
            ? dockable : null);
    }

    /// <summary>
    /// Gives the keyboard back after a run, unless something in this window has it (#8308). This view holding it for the run
    /// (<see cref="HoldFocus"/>) counts as nothing having it. Only once this window is the active one, since until then nothing
    /// is reported to have it.
    /// </summary>
    private void ReturnFocusWhenActive()
    {
        if (TopLevel.GetTopLevel(this) is not Window window) return;
        if (window.IsActive) ReturnFocus(window, EventArgs.Empty);
        else
        {
            window.Activated -= ReturnFocus;
            window.Activated += ReturnFocus;
        }
    }

    /// <summary>
    /// Before the panes may be laid out again without anybody asking (#9235): the one with the keyboard gets it back if it's lost, or the tab in front if
    /// that pane is the one that goes. A pane that's just about to get the keyboard still gets it.
    /// </summary>
    private void KeepFocusThroughLayout()
    {
        if (_pendingFocus is not null || TopLevel.GetTopLevel(this) is not Window window) return;
        if (!window.IsActive) ReturnFocusWhenActive();
        else if (PaneOf(window.FocusManager?.GetFocusedElement()) is { } pane)
            ReturnFocusTo(() => _focusOwner?.IsInLayout(pane) == true ? pane : _focusOwner?.FrontTab);
    }

    private void ReturnFocus(object? sender, EventArgs e)
    {
        if (sender is Window window) window.Activated -= ReturnFocus;
        ReturnFocusTo(() => _keyboardTool is { } tool && _focusOwner?.IsInLayout(tool) == true ? tool : _focusOwner?.FrontTab);
    }

    private void ReturnFocusTo(Func<IDockable?> pane)
    {
        var request = ++_focusRequest;
        // Dock settles which tab is in front once the designers are back, so it's asked after that.
        Dispatcher.UIThread.Post(() =>
        {
            if (request != _focusRequest) return;
            _pendingFocus = pane();
            _pendingOnlyIfLost = true;
            TryFocusDockable();
        }, DispatcherPriority.Background);
    }

    private void QueueDockableFocus(IDockable? dockable)
    {
        var request = ++_focusRequest;
        _pendingFocus = dockable;
        _pendingOnlyIfLost = false;
        // Existing panes need no layout; new content is picked up by LayoutUpdated when Dock creates it.
        Dispatcher.UIThread.Post(() =>
        {
            if (request == _focusRequest) TryFocusDockable();
        }, DispatcherPriority.Background);
    }

    private void FocusOnceAnswered(object? sender, EventArgs e)
    {
        if (sender is Window window) window.Activated -= FocusOnceAnswered;
        Dispatcher.UIThread.Post(TryFocusDockable, DispatcherPriority.Background);
    }

    private void TryFocusDockable()
    {
        if (_pendingFocus is not { } dockable) return;
        // The dialog over this window keeps the keyboard. Avalonia gives it to any control that asks, one behind a dialog too, and
        // what was typed at a question then went into the code (#8514). The request waits for the answer.
        if (TopLevel.GetTopLevel(this) is Window window && WindowManager.IsUnderADialog(window))
        {
            window.Activated -= FocusOnceAnswered;
            window.Activated += FocusOnceAnswered;
            return;
        }
        // A program's form that has come up since keeps it too, or what's typed for the program goes into its code. The pane gets it
        // when the IDE is in front again, unless somebody has clicked into another one.
        if (TopLevel.GetTopLevel(this) is Window { IsActive: false } ide && _focusOwner?.IsProgramTakingInput == true
            && !ide.OwnedWindows.Any(owned => owned.IsActive && RunningProgram.Current.Form(owned) is not { IsRunning: true }))
        {
            _pendingOnlyIfLost = true;
            ide.Activated -= FocusOnceAnswered;
            ide.Activated += FocusOnceAnswered;
            return;
        }
        // Dock takes the view of a pane that has gone out a little later, and it has the keyboard until then.
        if (_pendingOnlyIfLost && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual focused
            && !ReferenceEquals(focused, this) && !(PaneOf(focused) is { } pane && _focusOwner?.IsInLayout(pane) == false))
        {
            // The request outlives a menu, which gives the focus back when it closes, to nothing if there was nothing, and
            // another window: what's reported here can be the button of an error box that opened as the run ended.
            if (ReferenceEquals(TopLevel.GetTopLevel(focused), TopLevel.GetTopLevel(this))
                && !focused.GetSelfAndVisualAncestors().Any(v => v is MenuItem or MenuBase))
            {
                _pendingFocus = null;
                ShowAsActive(focused.GetSelfAndVisualAncestors().OfType<UserControl>().Select(v => v.DataContext)
                    .OfType<IDockable>().FirstOrDefault());
            }
            return;
        }
        var view = this.GetVisualDescendants().OfType<UserControl>()
            .FirstOrDefault(c => ReferenceEquals(c.DataContext, dockable) && c.IsEffectivelyVisible);
        if (view == null) return;
        var children = view.GetVisualDescendants().OfType<Control>();
        Control? input = view switch
        {
            CodeEditorView code => code.ActiveTextArea,
            FormEditView designer => designer.FormContainer,
            ImmediateToolView or ArchiveDocumentView or ProjectFileDocumentView or RelatedDocumentEditorView =>
                children.OfType<TextEditor>().FirstOrDefault()?.TextArea,
            ProjectToolView => children.OfType<TreeViewItem>().FirstOrDefault(c => c.IsSelected && c.IsEffectivelyVisible)
                ?? children.OfType<TreeViewItem>().FirstOrDefault(c => c.IsEffectivelyVisible),
            PropertiesToolView => children.OfType<ListBoxItem>().FirstOrDefault(c => c.IsSelected && c.IsEffectivelyVisible)
                ?? children.OfType<ListBoxItem>().FirstOrDefault(c => c.IsEffectivelyVisible),
            ObjectBrowserToolView => children.OfType<TextBox>().FirstOrDefault(c => c.IsEffectivelyVisible),
            LanguageServersToolView or DiagnosticsToolView or ProtocolInspectorToolView => view,
            Addins.AddinToolWindowView { DataContext: Addins.AddinToolWindowViewModel { ForDocuments: true, Content: Control { Focusable: true } content } } => content,
            _ => view,
        };
        // Reactivation focuses the content itself; fresh opens retain their existing focus policy (#3393).
        if (ReferenceEquals(input, view)) view.Focusable = true;
        if (input?.Focus() != true) return;
        _pendingFocus = null;
        if (_pendingOnlyIfLost) ShowAsActive(dockable);

        // After a run, the pane that shows as the active one is the one with the keyboard, not the last tool put back.
        static void ShowAsActive(IDockable? pane)
        {
            if (pane?.Owner is IDock owner) pane.Factory?.SetFocusedDockable(owner, pane);
        }
    }

    private void ProjectFlyoutOpening(object? sender, EventArgs e)
    {
        if (sender is not MenuFlyout flyout || flyout.Target?.DataContext is not MainViewViewModel vm)
            return;

        _projectItems.Clear();
        foreach (var template in vm.Profile.AvailableProjectTypes)
        {
            var item = new MenuItem
            {
                Header = template.Name,
                Icon = new Image { Source = template.Icon, Width = 16, Height = 16 },
                Command = ApplicationCommands.AddProjectCommand,
                CommandParameter = template,
                IsEnabled = template.Supported,
            };
            if (template.NameKey is { } key)
                item.Bind(HeaderedSelectingItemsControl.HeaderProperty, this.GetResourceObservable(key));
            _projectItems.Add(item);
        }
        if (_projectItems.Count == 0)
        {
            var item = new MenuItem { IsEnabled = false };
            item.Bind(HeaderedSelectingItemsControl.HeaderProperty, this.GetResourceObservable(vm.ProjectTemplates.HasTemplates
                ? "Str.NewProject.NoTemplates" : "Str.NewProject.NoInstalledTemplates"));
            _projectItems.Add(item);
        }
    }

    internal static void PopulatePanelLayouts(MenuItem menuItem, MainViewViewModel vm)
    {
        menuItem.Items.Clear();
        MenuItem Item(string key, Action action)
        {
            var item = new MenuItem { Command = new DelegateCommand(action) };
            item.Bind(MenuItem.HeaderProperty, item.GetResourceObservable(key));
            return item;
        }
        menuItem.Items.Add(Item("Str.Layout.Save", () => vm.SaveNamedLayoutAsync().ListenErrors()));
        menuItem.Items.Add(Item("Str.Layout.FullEditor", vm.FullEditorLayout));
        foreach (var name in vm.NamedLayouts.Names)
        {
            var menu = new MenuItem { Header = new TextBlock { Text = name } };
            Avalonia.Automation.AutomationProperties.SetName(menu, name);
            menu.Items.Add(Item("Str.Layout.Switch", () => vm.SwitchNamedLayout(name)));
            menu.Items.Add(Item("Str.Layout.Rename", () => vm.RenameNamedLayoutAsync(name).ListenErrors()));
            menu.Items.Add(Item("Str.Layout.Delete", () => vm.DeleteNamedLayoutAsync(name).ListenErrors()));
            menuItem.Items.Add(menu);
        }
    }

    private void ProductOnWeb(object? sender, ExecutedRoutedEventArgs e)
    {
        (DataContext as MainViewViewModel)?.OpenGithubRepo();
    }

    private void OnDockPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        (DataContext as MainViewViewModel)?.ScheduleLayoutSave();
    }

    public MainView WindowInitialized()
    {
        if (DataContext is MainViewViewModel vm)
        {
            vm.OnInitialized();

            // Catch mouse-driven dock changes (splitter resize, drag-dock) for eager layout persistence;
            // handledEventsToo so a splitter that marks the event handled still schedules a save.
            DockControl.AddHandler(InputElement.PointerReleasedEvent, OnDockPointerReleased,
                RoutingStrategies.Bubble, handledEventsToo: true);

            var commands = vm.AddinCommandService;
            commands.CommandsChanged += () => RebuildCommandBindings(commands);
            RebuildCommandBindings(commands);
        }
        return this;
    }

    private readonly System.Collections.Generic.List<KeyBinding> _addinKeyBindings = [];

    private void RebuildCommandBindings(AddinCommandService service)
    {
        foreach (var kb in _addinKeyBindings)
            KeyBindings.Remove(kb);
        _addinKeyBindings.Clear();

        foreach (var cmd in service.Commands)
        {
            if (string.IsNullOrWhiteSpace(cmd.Gesture)) continue;

            KeyGesture gesture;
            try { gesture = KeyGesture.Parse(cmd.Gesture); }
            catch (Exception ex)
            {
                Serilog.Log.Warning(ex, "Add-in command '{Id}' has an invalid key gesture '{Gesture}'", cmd.Id, cmd.Gesture);
                continue;
            }

            var kb = new KeyBinding
            {
                Gesture = gesture,
                Command = new DelegateCommand(cmd.OnInvoke, cmd.CanExecute),
            };
            _addinKeyBindings.Add(kb);
            KeyBindings.Add(kb);
        }
    }

    internal static MenuItem BuildMenuItem(AddinMenuItemViewModel vm)
    {
        var mi = new MenuItem();
        var header = CompiledBinding.Create((AddinMenuItemViewModel model) => model.Header);
        header.Source = vm;
        mi.Bind(MenuItem.HeaderProperty, header);
        if (vm.Command is not null)
            mi.Command = vm.Command;
        foreach (var sub in vm.SubItems)
            mi.Items.Add(BuildMenuItem(sub));
        vm.SubItems.CollectionChanged += (_, _) => RebuildSubItems(mi, vm);
        return mi;
    }

    private static void RebuildSubItems(MenuItem mi, AddinMenuItemViewModel vm)
    {
        mi.Items.Clear();
        foreach (var sub in vm.SubItems)
            mi.Items.Add(BuildMenuItem(sub));
    }
}
