using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using HexIDE.Addins;

namespace HexIDE.AIChat.Views;

public partial class ChatView : UserControl, IToolWindowMinimumWidth
{
    private ChatViewModel? _vm;

    public ChatView(IHexIdeHost host, string settingsDir)
    {
        InitializeComponent();
        _vm = new ChatViewModel(host, settingsDir);
        DataContext = _vm;
        AttachedToVisualTree += (_, _) => _vm.ReloadSettings();
        // Once the new line has its height: scrolling at once stops above it, and a question would be out of sight (#8342).
        _vm.Messages.CollectionChanged += (_, _) => Dispatcher.UIThread.Post(ScrollToBottom, DispatcherPriority.Loaded);
    }

    public double MeasureMinimumUsableWidth()
    {
        InputRow.Measure(Avalonia.Size.Infinity);
        return InputRow.DesiredSize.Width;
    }

    private void ScrollToBottom()
    {
        Scroller.ScrollToEnd();
    }

    private void OnSendClicked(object? sender, RoutedEventArgs e) =>
        _vm?.SendAsync().ConfigureAwait(false);

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            _vm?.SendAsync().ConfigureAwait(false);
        }
    }

    private void OnStopClicked(object? sender, RoutedEventArgs e) => _vm?.Stop();

    private void OnNewChatClicked(object? sender, RoutedEventArgs e) =>
        _vm?.NewChatAsync().ConfigureAwait(false);

    private void OnApplyClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string code)
            _vm?.ApplyToActiveFileAsync(code).ConfigureAwait(false);
    }

    private void OnApproveClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ChatMessageViewModel vm }) vm.Approve();
    }

    private void OnRejectClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ChatMessageViewModel vm }) vm.Reject();
    }

    private void OnEgressSendClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ChatMessageViewModel message }) _vm?.ConfirmEgressAsync(message).ConfigureAwait(false);
    }

    private void OnEgressCancelClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ChatMessageViewModel message }) _vm?.DeclineEgress(message);
    }
}
