using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using HexIDE.Automation;
using HexIDE.Controls;
using HexIDE.Dialogs;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.Localization;
using HexIDE.Utils;

namespace HexIDE.IDE;

public class WindowManager : IWindowManager, IProgramDialogWindows
{
    private readonly ILocalizationService _localization;
    private int _nativeDialogs;

    /// <summary>What gives the IDE's dialogs the look its main window has (#7491), or null in a test that makes neither.</summary>
    internal HexIDE.Looks.LookService? Looks { get; init; }

    public bool IsNativeDialogOpen => _nativeDialogs > 0;

    internal async Task<T> TrackNativeDialog<T>(Func<Task<T>> show, string? title = null, string? suggestedFileName = null)
    {
        _nativeDialogs++;
#if DEBUG
        var token = ScriptedFileDialogs.NativePickerOpened(title, suggestedFileName);
#endif
        try { return await show(); }
        finally
        {
            _nativeDialogs--;
#if DEBUG
            ScriptedFileDialogs.NativePickerClosed(token);
#endif
        }
    }


    // Avalonia's modal windows use this native API, but its reference assembly hides it. Keep the bridge local
    // rather than opting the whole project into unstable APIs; desktop regression tests exercise it (#1366).
    private static readonly Action<IWindowImpl, bool> SetNativeEnabled = typeof(IWindowImpl)
        .GetMethod("SetEnabled")!.CreateDelegate<Action<IWindowImpl, bool>>();

    public WindowManager(ILocalizationService localization)
    {
        _localization = localization;
    }

    internal Window GetTopWindow(IClassicDesktopStyleApplicationLifetime lifetime)
    {
        foreach (var window in lifetime.Windows)
        {
            if (window.IsActive)
                return window;
        }

        return lifetime.MainWindow ?? throw new Exception("No main window and trying to open a window, fatal error");
    }

    // A running program's MsgBox and InputBox (#5616): the engine shows its own boxes in windows made here, recorded as the
    // program's before they're made, so they're laid out left to right without the IDE's chrome.
    object IProgramDialogWindows.MakeWindow(string caption, object content, ProgramBox kind)
    {
        ProgramBoxes.Record(content, kind);
        return MakeDialogWindow(caption, (Control)content);
    }

    object? IProgramDialogWindows.Owner =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop ? GetTopWindow(desktop) : null;

    Task IProgramDialogWindows.ShowInView(string caption, object content, ProgramBox kind, out Action close)
    {
        ProgramBoxes.Record(content, kind);
        var task = ShowManagedWindow(out var window, caption, content, false);
        close = () => window.CloseCommand.Execute(window.CloseCommandParameter);
        return task;
    }

    // The active IDE dialog owns what it raises, so a window manager stacks it above that dialog (#5003). A running
    // program's window never does: an IDE dialog then belongs to the IDE (#1297).
    // Not on native Wayland until AvaloniaUI/Avalonia#22318 ships. A window disabled while a key is down goes on
    // repeating that key into the box it raised: Enter on Recover's Discard answered the confirmation Yes by itself
    // (measured on 12.1.6, #5021). The main window, as owner, kept boxes above the dialog there (#868).
    private Window GetIdeDialogOwner(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (desktop.Windows.OfType<DialogWindow>()
                .FirstOrDefault(window => window.IsActive && window.IsVisible && !NativeWayland.Hosts(window)) is { } dialog)
            return dialog;
        return desktop.MainWindow is { IsVisible: true, WindowState: not WindowState.Minimized } main
            ? main : GetTopWindow(desktop);
    }

    public Task ShowManagedWindow(MDIWindow window) => ShowManagedWindow(window, blockBehind: true);

    public Task ShowManagedWindow(MDIWindow window, bool blockBehind)
    {
        var tcs = new TaskCompletionSource<bool>();
        window.CloseCommand = new DelegateCommand(() => tcs.TrySetResult(true), () => true);
        var blocker = blockBehind ? new MDIBlockerControl() : null;
        var mainView = Static.MainView;
        if (blocker is not null)
            mainView.PART_ModalHost.Children.Add(blocker);
        mainView.PART_ModalHost.Children.Add(window);

        async Task WindowTask()
        {
            await tcs.Task;
            mainView.PART_ModalHost.Children.Remove(window);
            if (blocker is not null)
                mainView.PART_ModalHost.Children.Remove(blocker);
        }

        return WindowTask();
    }

    internal Task ShowManagedWindow(out MDIWindow window, string? title = null, object? content = null, bool canClose = true)
    {
        window = new MDIWindow()
        {
            Title = title ?? "",
            CanClose = canClose,
            Content = new ContentControl()
            {
                Content = content,
                DataContext = content
            },
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (!ProgramBoxes.IsProgramBox(content))
            window.Classes.Add("ideDialog");
        return ShowManagedWindow(window);
    }

    public async Task ShowWindow(IDialog dialog)
    {
        if (Static.SingleView)
        {
            var task = ShowManagedWindow(out var window, dialog.Title, dialog);

            dialog.CloseRequested += DialogOnCloseRequested;

            void DialogOnCloseRequested(bool result) => window.CloseCommand.Execute(window.CloseCommandParameter);

            await task;

            dialog.CloseRequested -= DialogOnCloseRequested;
        }
        else if (Application.Current!.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new DialogWindow()
            {
                Content = dialog,
                DataContext = dialog,
                SizeToContent = SizeToContent.WidthAndHeight,
                ShowActivated = true,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };

            Looks?.Dress(window);
            var lifetime = new TaskCompletionSource();
            void OnWindowClosed(object? sender, EventArgs e) => lifetime.SetResult();
            window.Closed += OnWindowClosed;
            // Owned by the IDE, the Find window stays above it, and so does a box it raises (#5003). Avalonia refuses a
            // hidden owner, so with the IDE hidden and nothing active it opens unowned, as it used to.
            var owner = GetIdeDialogOwner(desktop);
            if (owner.IsVisible) window.Show(owner);
            else window.Show();
            await lifetime.Task;
            window.Closed -= OnWindowClosed;
        }
        else
            throw new NotImplementedException();
    }

    public async Task<string?> InputBox(string prompt, string? caption, string defaultText)
    {
        caption ??= Distribution.DisplayName;
        if (Static.SingleView)
        {
            var inputBox = new InputBox
            {
                Prompt = prompt,
                Text = defaultText
            };
            var task = ShowManagedWindow(out var window, caption, inputBox, false);

            string?[] ret = new string?[1];

            inputBox.TextRequest += InputBoxOnCloseRequested;

            void InputBoxOnCloseRequested(string? result)
            {
                ret[0] = result;
                window.CloseCommand.Execute(window.CloseCommandParameter);
            }

            await task;

            inputBox.TextRequest -= InputBoxOnCloseRequested;

            return ret[0];
        }
        else if (Application.Current!.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            string? result = null;
            var inputBox = new InputBox { Prompt = prompt, Text = defaultText };
            var window = MakeDialogWindow(caption, inputBox);
            inputBox.TextRequest += r => { result = r; window.Close(); };
            await window.ShowDialog(GetIdeDialogOwner(desktop));
            return result;
        }
        else
            throw new NotImplementedException();
    }

    public Task<MessageBoxResult> TaskModalMessageBox(string text, string? caption = null, MessageBoxButtons buttons = MessageBoxButtons.Ok, MessageBoxIcon icon = MessageBoxIcon.None, Window? owner = null)
        => !Static.SingleView && Application.Current!.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? TaskModalMessageBox(desktop, text, caption, buttons, icon, owner)
            : MessageBox(text, caption, buttons, icon, owner);

    internal async Task<MessageBoxResult> TaskModalMessageBox(IClassicDesktopStyleApplicationLifetime desktop, string text, string? caption, MessageBoxButtons buttons, MessageBoxIcon icon, Window? owner)
    {
        owner ??= GetTopWindow(desktop);
        return await HoldDesktopWindows(desktop,
            () => ShowDesktopMessageBox(desktop, text, caption ?? Distribution.DisplayName, buttons, icon, owner,
                prepare: IgnoreKeysTypedOn));
    }

    /// <summary>The clock <see cref="IgnoreKeysTypedOn"/> goes by; for tests.</summary>
    internal Func<long> Milliseconds { get; init; } = () => Environment.TickCount64;

    /// <summary>
    /// Keeps a question that opens while somebody is typing from being answered by the rest of what they type: a space pressed its
    /// OK, which ended a paused run (#8414). A key answers once a second has gone by without one, and one held down since before
    /// that has to be let go of first. A letter that can't do anything in the box is somebody typing again, so the second starts
    /// anew.
    /// </summary>
    private void IgnoreKeysTypedOn(Window box)
    {
        const long Pause = 1000;   // a held key repeats within it, and 12 words a minute leaves less between two keys
        var last = Milliseconds();
        HashSet<Key> down = [];
        // Handled ones too: KeyUpCommit takes Enter and Escape as they go down, and sends them on again as they come up.
        box.AddHandler(InputElement.KeyDownEvent, OnDown, RoutingStrategies.Tunnel, handledEventsToo: true);
        box.AddHandler(InputElement.KeyUpEvent, OnUp, RoutingStrategies.Tunnel, handledEventsToo: true);

        void OnDown(object? sender, KeyEventArgs e)
        {
            var now = Milliseconds();
            if (now - last >= Pause && !down.Contains(e.Key))
            {
                // Pressed for the key that comes after it, as in Alt+Y and Shift+Tab.
                if (e.Key is Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl)
                    return;
                if (DoesSomethingIn(box, e))
                {
                    box.RemoveHandler(InputElement.KeyDownEvent, OnDown);
                    box.RemoveHandler(InputElement.KeyUpEvent, OnUp);
                    return;
                }
            }
            last = now;
            down.Add(e.Key);
            e.Handled = true;
        }

        void OnUp(object? sender, KeyEventArgs e) => down.Remove(e.Key);
    }

    // Moves to a button, presses one, or is one's letter.
    private static bool DoesSomethingIn(Window box, KeyEventArgs e) =>
        e.Key is Key.Tab or Key.Enter or Key.Space or Key.Escape or Key.Left or Key.Right or Key.Up or Key.Down
        || e.KeyModifiers.HasFlag(KeyModifiers.Alt)
        && box.GetVisualDescendants().OfType<AccessText>().Any(text =>
            text.AccessKey is { } letter && string.Equals(letter, e.KeySymbol ?? e.Key.ToString(), StringComparison.OrdinalIgnoreCase));

    private static async Task<T> HoldDesktopWindows<T>(IClassicDesktopStyleApplicationLifetime desktop, Func<Task<T>> show)
    {
        var held = desktop.Windows.Select(window =>
            (Window: window, WasEnabled: window.IsEnabled, Focused: window.FocusManager?.GetFocusedElement())).ToArray();
        try
        {
            foreach (var (window, _, _) in held)
            {
                window.SetCurrentValue(Window.IsEnabledProperty, false);
                // IsEnabled holds Avalonia input; the native window must also refuse activation and clicks (#1366).
                if (window.PlatformImpl is { } platform) SetNativeEnabled(platform, false);
            }
            return await show();
        }
        finally
        {
            foreach (var (window, wasEnabled, focused) in held)
            {
                window.SetCurrentValue(Window.IsEnabledProperty, wasEnabled);
                // An existing modal child still holds its owner after this question has finished.
                if (window.PlatformImpl is { } platform)
                    SetNativeEnabled(platform, wasEnabled && !IsUnderADialog(window));
                if (focused is Control control) GiveFocusBack(window, control);
            }
        }
    }

    /// <summary>
    /// Whether a dialog is open over <paramref name="window"/>. One that has just closed is still among its owned windows, and
    /// hidden: counting it disabled the window again after Windows had given it the keyboard, which Windows then took away, and
    /// nothing typed arrived until a click (#8308).
    /// </summary>
    internal static bool IsUnderADialog(Window window) => window.OwnedWindows.Any(child => child is { IsDialog: true, IsVisible: true });

    /// <summary>The dialog in front of <paramref name="window"/>, over any others, or the window itself with none open.</summary>
    internal static Window TopDialogOver(Window window)
    {
        while (window.OwnedWindows.LastOrDefault(child => child is { IsDialog: true, IsVisible: true }) is { } dialog) window = dialog;
        return window;
    }

    /// <summary>
    /// Gives a held window's keyboard back to the control that had it, once the window is the active one (#8308, #8255).
    /// Avalonia does that when a window is activated, but Windows activates this one as the box closes, while it's still
    /// disabled. A control that something else has taken it from since, or that has gone, is left alone.
    /// </summary>
    private static void GiveFocusBack(Window window, Control control)
    {
        if (window.IsActive) Give(window, EventArgs.Empty);
        else window.Activated += Give;

        void Give(object? sender, EventArgs e)
        {
            window.Activated -= Give;
            if (window.FocusManager?.GetFocusedElement() is null && ReferenceEquals(TopLevel.GetTopLevel(control), window))
                control.Focus();
        }
    }

    // Only the default button is read from the layout: the IDE's own boxes are laid out as the IDE lays them out.
    private static int DefaultButtonOf(MessageBoxLayout layout) => layout.HasFlag(MessageBoxLayout.SecondButtonDefault) ? 1 : 0;

    private Task<MessageBoxResult> ShowDesktopMessageBox(IClassicDesktopStyleApplicationLifetime desktop, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, Window? owner,
        MessageBoxLayout layout = MessageBoxLayout.None, Action<Window>? prepare = null)
    {
        var messageBox = new MessageBox
        {
            Text = text, Buttons = buttons, Icon = icon, DefaultButton = DefaultButtonOf(layout),
            IsSecurityPrompt = layout.HasFlag(MessageBoxLayout.SecurityPrompt),
        };
        var window = MakeDialogWindow(caption, messageBox);
        prepare?.Invoke(window);
        return messageBox.ShowAndWait(window, owner ?? GetTopWindow(desktop));
    }

    public async Task<MessageBoxResult> MessageBox(string text, string? caption, MessageBoxButtons buttons, MessageBoxIcon icon, Window? owner, MessageBoxLayout layout = MessageBoxLayout.None)
    {
        caption ??= Distribution.DisplayName;
        if (Static.SingleView)
        {
            var messageBox = new MessageBox
            {
                Text = text,
                Buttons = buttons,
                Icon = icon,
                DefaultButton = DefaultButtonOf(layout),
                IsSecurityPrompt = layout.HasFlag(MessageBoxLayout.SecurityPrompt),
            };
            var task = ShowManagedWindow(out var window, caption, messageBox, false);

            MessageBoxResult[] ret = [MessageBoxResult.None];

            messageBox.AcceptRequest += MessageBoxOnCloseRequested;

            void MessageBoxOnCloseRequested(MessageBoxResult result)
            {
                ret[0] = result;
                window.CloseCommand.Execute(window.CloseCommandParameter);
            }

            await task;

            messageBox.AcceptRequest -= MessageBoxOnCloseRequested;

            return ret[0];
        }
        else if (Application.Current!.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // A person's close answers as Windows' does, or is refused where the box has none, and a box hidden with
            // its owner keeps waiting (see ShowAndWait).
            var boxOwner = owner ?? GetIdeDialogOwner(desktop);
            return await HoldIdeUnder(desktop, boxOwner,
                () => ShowDesktopMessageBox(desktop, text, caption, buttons, icon, boxOwner, layout));
        }
        else
            throw new NotImplementedException();
    }

    public async Task ShowAbout(AboutDialogOptions options)
    {
        var vm = new AboutDialogViewModel(options, _localization);
        var dialog = new AboutDialog { DataContext = vm };
        var title = string.Format(_localization.GetString("Str.WindowManager.AboutTitle"), options.Title);

        if (Static.SingleView)
        {
            var task = ShowManagedWindow(out var window, title, dialog, false);
            vm.CloseRequested += () => window.CloseCommand.Execute(window.CloseCommandParameter);
            await task;
        }
        else if (Application.Current!.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = MakeDialogWindow(title, dialog);
            vm.CloseRequested += window.Close;
            await window.ShowDialog(GetIdeDialogOwner(desktop));
        }
        else
            throw new NotImplementedException();
    }

    public async Task<int?> ShowColorDialog(int initial)
    {
        var dialog = new ColorDialog(initial);
        int? result = null;
        var title = _localization.GetString("Str.Automation.ChooseColor");
        if (Static.SingleView)
        {
            var task = ShowManagedWindow(out var window, title, dialog, false);
            dialog.ColorRequest += r => { result = r; window.CloseCommand.Execute(window.CloseCommandParameter); };
            await task;
        }
        else if (Application.Current!.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = MakeDialogWindow(title, dialog);
            dialog.ColorRequest += r => { result = r; window.Close(); };
            await window.ShowDialog(GetTopWindow(desktop));
        }
        else
            throw new NotImplementedException();
        return result;
    }

    public async Task<bool> ShowPrintDialog()
    {
        var dialog = new PrintDialog();
        var result = false;
        var title = _localization.GetString("Str.Tool.Project.Menu.Print");
        if (Static.SingleView)
        {
            var task = ShowManagedWindow(out var window, title, dialog, false);
            dialog.PrintRequest += r => { result = r; window.CloseCommand.Execute(window.CloseCommandParameter); };
            await task;
        }
        else if (Application.Current!.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = MakeDialogWindow(title, dialog);
            dialog.PrintRequest += r => { result = r; window.Close(); };
            await window.ShowDialog(GetTopWindow(desktop));
        }
        else
            throw new NotImplementedException();
        return result;
    }

    internal FontDialog CreateFontDialog(FontDialogViewModel vm)
    {
        var dialog = new FontDialog { DataContext = vm };
        dialog.ShowSizeError = async key => await MessageBox(_localization.GetString(key),
            _localization.GetString("Str.WindowManager.FontTitle"), MessageBoxButtons.Ok, MessageBoxIcon.None,
            TopLevel.GetTopLevel(dialog) as Window);
        return dialog;
    }

    public async Task<FontDialogResult?> ShowFontDialog(FontDialogResult? initial = null, bool isProgramDialog = false)
    {
        var vm = new FontDialogViewModel(initial);
        var dialog = CreateFontDialog(vm);
        FontDialogResult? result = null;

        if (Static.SingleView)
        {
            var task = ShowManagedWindow(out var window, _localization.GetString("Str.WindowManager.FontTitle"), dialog, false);
            vm.AcceptRequested += r => { result = r; window.CloseCommand.Execute(window.CloseCommandParameter); };
            vm.CancelRequested += ()  => window.CloseCommand.Execute(window.CloseCommandParameter);
            await task;
        }
        else if (Application.Current!.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = MakeDialogWindow(_localization.GetString("Str.WindowManager.FontTitle"), dialog, isProgramDialog);
            vm.AcceptRequested += r => { result = r; window.Close(); };
            vm.CancelRequested += window.Close;
            await window.ShowDialog(isProgramDialog ? GetTopWindow(desktop) : GetIdeDialogOwner(desktop));
        }
        else
            throw new NotImplementedException();

        return result;
    }

    public async Task<IReadOnlyList<string>?> OpenFilePickerAsync(FilePickerOpenOptions options)
    {
#if DEBUG
        // An automation client cannot reach a native dialog — it is outside the control tree. An armed answer replaces the question a person
        // would have answered, and nothing else: every line below the picker is the code a real click
        // reaches. Compiled out of a shipped build along with the server it exists for.
        if (ScriptedFileDialogs.TryTake(options.AllowMultiple, out var scripted,
                options.AllowMultiple ? "an Open picker" : "an Open picker that takes one file"))
            return scripted;
#endif

        if (Application.Current!.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime classic)
            throw new Exception("This is supported only for desktop apps");

        var topLevel = TopLevel.GetTopLevel(GetTopWindow(classic))!;

        var files = await TrackNativeDialog(() => topLevel.StorageProvider.OpenFilePickerAsync(options), options.Title, options.SuggestedFileName);

        return files.Select(f => f.TryGetLocalPath())
            .Where(x => x != null)
            .Cast<string>()
            .ToList();
    }

    public async Task<string?> OpenFolderPickerAsync(FolderPickerOpenOptions options)
    {
#if DEBUG
        // As the file pickers: an armed answer replaces the question, and nothing else (#7107, task 3.6b).
        if (ScriptedFileDialogs.TryTakeFolder(out var scripted))
            return scripted;
#endif

        if (Application.Current!.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime classic)
            throw new Exception("This is supported only for desktop apps");

        var topLevel = TopLevel.GetTopLevel(GetTopWindow(classic))!;

        var folders = await TrackNativeDialog(() => topLevel.StorageProvider.OpenFolderPickerAsync(options), options.Title);

        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task<string?> SaveFilePickerAsync(FilePickerSaveOptions options, string? directory = null)
    {
#if DEBUG
        if (ScriptedFileDialogs.TryTake(takesSeveral: false, out var scripted, "a save picker"))
            return scripted?[0];
#endif

        if (Application.Current!.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime classic)
            throw new Exception("This is supported only for desktop apps");

        var topLevel = TopLevel.GetTopLevel(GetTopWindow(classic))!;

        if (directory is not null)
            options.SuggestedStartLocation = await topLevel.StorageProvider.TryGetFolderFromPathAsync(directory);

        var file = await TrackNativeDialog(() => topLevel.StorageProvider.SaveFilePickerAsync(options), options.Title, options.SuggestedFileName);

        return file?.TryGetLocalPath();
    }

    public async Task<bool> ShowDialog(IDialog dialog)
    {
        if (Static.SingleView)
        {
            var lifetime = ShowManagedWindow(out var window, dialog.Title, dialog);

            bool[] ret = new bool[1];
            
            dialog.CloseRequested += DialogOnCloseRequested;

            void DialogOnCloseRequested(bool result)
            {
                ret[0] = result;
                window.CloseCommand?.Execute(window.CloseCommandParameter);
            }

            await lifetime;

            dialog.CloseRequested -= DialogOnCloseRequested;

            return ret[0];
        }
        else if (Application.Current!.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            return await ShowDialog(desktop, dialog);
        }
        throw new NotImplementedException();
    }

    internal async Task<bool> ShowDialog(IClassicDesktopStyleApplicationLifetime desktop, IDialog dialog)
    {
        var owner = dialog is RuntimeErrorViewModel ? GetTopWindow(desktop) : GetIdeDialogOwner(desktop);
        if (dialog is LanguageRevertGateViewModel)
        {
            // Activation can still point at the main window while Options is open (#623).
            owner = desktop.MainWindow ?? owner;
            while (owner.OwnedWindows.LastOrDefault(child => child.IsVisible) is { } child)
                owner = child;
        }
        var window = new DialogWindow()
        {
            Content = dialog,
            DataContext = dialog,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = dialog.CanResize,
            ShowActivated = true,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            // Inherit the chrome's reading direction so dialogs mirror under an RTL language.
            FlowDirection = owner.FlowDirection
        };
        if (dialog.CanResize)
        {
            // Let the window measure itself at content size, then unlock for user resizing
            window.Opened += (_, _) => window.SizeToContent = SizeToContent.Manual;
        }
        Looks?.Dress(window);
        if (dialog is RuntimeErrorViewModel runtimeError)
        {
            // The active form owns the error, but VB6 also holds the IDE (#1297, measured SP6).
            var result = await HoldDesktopWindows(desktop, () => window.ShowDialog<bool>(owner));
            if (!result && !runtimeError.ProgramGoesOn && runtimeError.CanDebug(null)) desktop.MainWindow?.Activate();
            return result;
        }
        return await HoldIdeUnder(desktop, owner, () => window.ShowDialog<bool>(owner));
    }

    // A modal window owned by a modeless IDE window, such as the Find window, holds the IDE as one the IDE owns does.
    // Disabling only the Find window left the IDE taking keys under the box (#5003).
    private static Task<T> HoldIdeUnder<T>(IClassicDesktopStyleApplicationLifetime desktop, Window owner, Func<Task<T>> show)
        => owner is DialogWindow { IsDialog: false } ? HoldDesktopWindows(desktop, show) : show();

    internal Window MakeDialogWindow(string title, Control content, bool isProgramDialog = false)
    {
        var window = new Window
        {
            Title = title,
            Content = content,
            FlowDirection = ProgramBoxes.IsProgramBox(content)
                ? FlowDirection.LeftToRight
                : _localization.FlowDirection,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            ShowActivated = true
        };
        if (!ProgramBoxes.IsProgramBox(content))
        {
            IdeDialogChrome.Apply(window);
            // Never a running program's font dialog, which is shown as its MsgBox is.
            if (!isProgramDialog)
                Looks?.Dress(window);
        }
        return window;
    }
}