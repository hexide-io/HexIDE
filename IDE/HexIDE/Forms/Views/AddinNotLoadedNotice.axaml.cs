using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace HexIDE.Forms.Views;

public partial class AddinNotLoadedNotice : UserControl
{
    private long _inFrontSince = Stopwatch.GetTimestamp();

    public AddinNotLoadedNotice()
    {
        InitializeComponent();
    }

    /// <summary>
    /// How long it takes no key that would answer it, after it opens or comes to the front. It opens by itself, and may wait behind
    /// another question of the start, so a second Enter meant for that one would close this unread (#8628).
    /// </summary>
    internal TimeSpan TimeToRead { get; set; } = TimeSpan.FromSeconds(2);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this) is not Window window)
            return;
        _inFrontSince = Stopwatch.GetTimestamp();
        window.Activated += (_, _) => _inFrontSince = Stopwatch.GetTimestamp();
        window.AddHandler(KeyDownEvent, HoldBack, RoutingStrategies.Tunnel);
    }

    private void HoldBack(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space or Key.Escape && Stopwatch.GetElapsedTime(_inFrontSince) < TimeToRead)
            e.Handled = true;
    }
}
