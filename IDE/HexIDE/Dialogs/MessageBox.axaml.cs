using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using HexIDE.IDE;

namespace HexIDE.Dialogs;

public partial class MessageBox : UserControl
{
    public string Text { get; set; } = "";
    public MessageBoxButtons Buttons { get; set; } = MessageBoxButtons.Ok;
    public MessageBoxIcon Icon { get; set; } = MessageBoxIcon.None;

    /// <summary>Which button, counted from 0, is the default: the one Enter presses, which has the focus.</summary>
    public int DefaultButton { get; set; }

    /// <summary>Whether the box asks the person a security question, which automation must not coach (#1121).</summary>
    public bool IsSecurityPrompt
    {
        get;
        set
        {
            field = value;
            // An ordinary box may take a look; one that asks this never does (#7491).
            if (value) HexIDE.Looks.CoreLook.SetPinned(this, true);
        }
    }

    public event Action<MessageBoxResult>? AcceptRequest;

    public static MessageBoxResult? AnswerOnClose(MessageBoxButtons buttons) =>
        MessageBoxClosePolicy.AnswerOnClose(buttons);

    /// <summary>
    /// Whether the window hosting a box should refuse a close, as Windows refuses one for a box with no close.
    /// </summary>
    /// <remarks>
    /// Only a person's close is refused: the title-bar button or Alt+F4. A close HexIDE makes itself still goes
    /// through, which is how ending the run or shutting down reaches a box that is still open, and so does one
    /// forced by the owner closing or the session ending.
    /// </remarks>
    public static bool RefusesClose(MessageBoxButtons buttons, bool isProgrammatic, WindowCloseReason reason) =>
        AnswerOnClose(buttons) is null && !isProgrammatic && reason == WindowCloseReason.WindowClosing;

    /// <summary>
    /// The box's answer once its window has closed: the button pressed, or what a person's close answers. None when
    /// HexIDE closed it, or its owner did, without one.
    /// </summary>
    public MessageBoxResult Answer { get; private set; } = MessageBoxResult.None;

    /// <summary>
    /// Shows the box in <paramref name="window"/>, modal over <paramref name="owner"/>, and waits for its answer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A button answers, and closes the window. A person's close (the title-bar button or Alt+F4) answers as
    /// <see cref="AnswerOnClose"/> says, or is refused where the box has no close.
    /// </para>
    /// <para>
    /// Hiding the owner, as <c>Me.Visible = False</c> does, hides the box too, and Avalonia then completes the
    /// dialog with no close at all. VB6 keeps the box waiting, hidden (measured: it still exists, and pressing its
    /// button afterwards returns that button). A box nobody can see cannot be answered, so it is shown again here,
    /// unowned, and still waits; it is closed, unanswered, if its owner closes. The program's statement used to
    /// carry on as though the box had been closed: Cancel answered for OK/Cancel, and a Yes/No handler stopped.
    /// </para>
    /// </remarks>
    public async Task<MessageBoxResult> ShowAndWait(Window window, Window owner)
    {
        var current = window;
        AcceptRequest += r =>
        {
            Answer = r;
            current.Close();
        };

        // Before the window is shown, which is when it's sized and placed: one that grew afterwards ran off the screen.
        Fit(owner);
        Build();
        if (owner.IsVisible)
        {
            var shown = Watch(window);
            await window.ShowDialog(owner);
            if (shown.IsCompleted)
                return Answer;
            // Hidden with its owner: Avalonia completed the dialog without closing it.
        }

        // The owner is hidden, before the box opened or while it waited. VB6 keeps the box waiting, out of sight
        // (measured both ways). A box nobody can see could never be answered, and Avalonia keeps an owned window hidden
        // while its owner is, and refuses to show a dialog over a hidden owner at all. So the box moves to a window of
        // its own, and the one it was given is closed.
        window.Content = null;
        var again = new Window
        {
            Title = window.Title,
            // The icon it had, whoever's box it is: the brand's on an IDE box, the program's own rule on a program's.
            Icon = window.Icon,
            Content = this,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        current = again;
        // It can open on another screen than the first did.
        Fit(owner);
        window.Close();
        var closed = Watch(again);
        void OnOwnerClosed(object? sender, EventArgs e) => again.Close();
        owner.Closed += OnOwnerClosed;
        again.Show();
        await closed;
        owner.Closed -= OnOwnerClosed;
        return Answer;
    }

    /// <summary>
    /// Completes when <paramref name="window"/> closes, and makes a person's close of it answer as
    /// <see cref="AnswerOnClose"/> says, or be refused where the box has no close.
    /// </summary>
    private Task Watch(Window window)
    {
        var closed = new TaskCompletionSource();
        window.Closed += (_, _) => closed.TrySetResult();
        window.Closing += (_, e) =>
        {
            if (Answer != MessageBoxResult.None)
                return;
            if (RefusesClose(Buttons, e.IsProgrammatic, e.CloseReason))
                e.Cancel = true;
            else if (!e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing)
                Answer = AnswerOnClose(Buttons) ?? MessageBoxResult.None;
        };
        return closed.Task;
    }

    public MessageBox()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        new KeyUpCommit(this);
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        // A box in no window of its own, as where there are no windows, hasn't been through ShowAndWait.
        if (TopLevel.GetTopLevel(this) is { } host and not Window)
            Fit(host);
        Build();
        // A default other than the first takes the focus too: a focused button answers Enter itself, so Enter would
        // otherwise press the first button whatever the default.
        if (DefaultButton > 0 && DefaultButton < PART_Buttons.Children.Count)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => PART_Buttons.Children[DefaultButton].Focus());
    }

    private void Build()
    {
        // Built once: a box hidden with its owner moves to a window of its own, and is loaded again there.
        if (PART_Buttons.Children.Count > 0)
            return;
        if (Icon != MessageBoxIcon.None)
            PART_Content.Children.Add(BuildIconElement(Icon));

        var text = new TextBlock
        {
            Text = Text,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 360,
            VerticalAlignment = VerticalAlignment.Center
        };
        PART_Content.Children.Add(IsSecurityPrompt ? Scrolling(text) : text);

        Classes.Add("ideDialog");

        foreach (var (label, result) in GetButtonDefs())
        {
            var captured = result;
            // Use the active language pack, with the existing English fallback.
            var caption = Application.Current?.TryFindResource($"Str.Dialog.MessageBox.Button.{result}", out var value) == true
                && value is string translated ? translated : label;
            var btn = new Button
            {
                Content = caption, MinWidth = 75,
                IsDefault = PART_Buttons.Children.Count == DefaultButton,
                // Escape answers as closing the box does, and a box with no close has no button for it (#7776).
                IsCancel = result == AnswerOnClose(Buttons),
            };
            btn.Click += (_, _) => AcceptRequest?.Invoke(captured);
            PART_Buttons.Children.Add(btn);
        }
    }

    // The least a security question is given on a screen too short for it: a few lines of text, and its buttons.
    private const double LeastHeight = 160;

    /// <summary>The working area and scaling of the screen a window is on, or null when that can't be told; for tests, which
    /// have only the one screen headless Avalonia makes up.</summary>
    internal static Func<Window, (PixelRect WorkingArea, double Scaling)?> ScreenOf { get; set; } = window =>
        (window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary) is { } screen ? (screen.WorkingArea, screen.Scaling) : null;

    // Keeps a security question whole on the screen its owner is on: no taller than the working area less a window's own frame,
    // or than the view it's in where there are no windows. An ordinary box is as tall as its text, as it was.
    private void Fit(TopLevel around)
    {
        if (!IsSecurityPrompt)
            return;
        var frame = around is Window { FrameSize: { } outer } && outer.Height > around.ClientSize.Height
            ? outer.Height - around.ClientSize.Height : ManagedFrame;
        var room = around is not Window window ? around.ClientSize.Height
            : ScreenOf(window) is { } screen ? screen.WorkingArea.Height / screen.Scaling
            : double.PositiveInfinity;
        MaxHeight = Math.Max(room - frame, LeastHeight);
    }

    // A title bar and its borders, where the window can't say what its own come to. The box's own window isn't shown yet, so its
    // owner's stand in for them.
    private const double ManagedFrame = 40;

    // A security question names every file it's about, however many (#7511), so its text scrolls and its buttons stay in view.
    // The bar shows whenever there's more to read, and the box's own keys scroll it, since the focus is on a button.
    private ScrollViewer Scrolling(TextBlock text)
    {
        var view = new ScrollViewer
        {
            Content = text,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            AllowAutoHide = false,
        };
        KeyDown += (_, e) =>
        {
            Action? scroll = e.Key switch
            {
                Key.PageDown => view.PageDown,
                Key.PageUp => view.PageUp,
                Key.Down => view.LineDown,
                Key.Up => view.LineUp,
                Key.Home => view.ScrollToHome,
                Key.End => view.ScrollToEnd,
                _ => null,
            };
            if (scroll is null || view.Extent.Height <= view.Viewport.Height)
                return;
            scroll();
            e.Handled = true;
        };
        return view;
    }

    public static Control BuildIconElement(MessageBoxIcon icon)
    {
        var (symbol, bg) = icon switch
        {
            MessageBoxIcon.Error       => ("✕", new SolidColorBrush(Colors.Crimson)),
            MessageBoxIcon.Warning     => ("!", new SolidColorBrush(Color.FromRgb(220, 120, 0))),
            MessageBoxIcon.Question    => ("?", new SolidColorBrush(Colors.RoyalBlue)),
            MessageBoxIcon.Information => ("i", new SolidColorBrush(Colors.SteelBlue)),
            _                          => ("", new SolidColorBrush(Colors.Gray))
        };
        return new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(16),
            Background = bg,
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock
            {
                Text = symbol,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 16,
                FontWeight = FontWeight.Bold
            }
        };
    }

    private IEnumerable<(string Label, MessageBoxResult Result)> GetButtonDefs() => Buttons switch
    {
        MessageBoxButtons.OkCancel =>
            [("OK", MessageBoxResult.Ok), ("Cancel", MessageBoxResult.Cancel)],
        MessageBoxButtons.AbortRetryIgnore =>
            [("Abort", MessageBoxResult.Abort), ("Retry", MessageBoxResult.Retry), ("Ignore", MessageBoxResult.Ignore)],
        MessageBoxButtons.YesNoCancel =>
            [("Yes", MessageBoxResult.Yes), ("No", MessageBoxResult.No), ("Cancel", MessageBoxResult.Cancel)],
        MessageBoxButtons.YesNo =>
            [("Yes", MessageBoxResult.Yes), ("No", MessageBoxResult.No)],
        MessageBoxButtons.RetryCancel =>
            [("Retry", MessageBoxResult.Retry), ("Cancel", MessageBoxResult.Cancel)],
        _ => [("OK", MessageBoxResult.Ok)]
    };
}
