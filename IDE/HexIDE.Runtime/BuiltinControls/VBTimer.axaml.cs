using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

public class VBTimer : TemplatedControl
{
    public static readonly StyledProperty<int> IntervalProperty =
        AvaloniaProperty.Register<VBTimer, int>(nameof(Interval));

    public int Interval
    {
        get => GetValue(IntervalProperty);
        set => SetValue(IntervalProperty, value);
    }

    private IDisposable? timer;

    internal bool IsRunning => timer is not null;

    /// <summary>
    /// Enabled was set to False after the last tick came due. VB6 drops a tick that was still waiting for another handler to end, even if
    /// Enabled is True again by then. A new Interval, 0 included, keeps it (measured, #8328).
    /// </summary>
    internal bool TickDropped { get; private set; }

    /// <summary>The form's Timers start as it loads, and stop as it unloads.</summary>
    internal static void FormLoadChanged(ILogical form)
    {
        foreach (var timer in form.GetLogicalDescendants().OfType<VBTimer>().ToList())
            timer.UpdateTimer(restart: false);
    }

    protected override void OnAttachedToLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        base.OnAttachedToLogicalTree(e);
        UpdateTimer(restart: false);
    }

    protected override void OnDetachedFromLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromLogicalTree(e);
        UpdateTimer(restart: false);
    }

    /// <summary>
    /// A Timer has started counting towards its next event: enabled, with an Interval, on a form that is showing. Only the
    /// corpus smoke run listens, to know a startup Timer is armed even when Form_Load set it going (#4774).
    /// </summary>
    internal static event Action<VBTimer>? Armed;

    static VBTimer()
    {
        IntervalProperty.Changed.AddClassHandler<VBTimer>((timer, e) =>
        {
            timer.UpdateTimer();
        });
        IsEnabledProperty.Changed.AddClassHandler<VBTimer>((timer, e) =>
        {
            timer.TickDropped |= !timer.IsEnabled;
            timer.UpdateTimer();
        });
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UpdateTimer(restart: false);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UpdateTimer(restart: false);
    }

    private void UpdateTimer(bool restart = true)
    {
        var showing = this.IsAttachedToVisualTree();
        // A Timer ticks on a loaded form that was never shown (measured, #8066), whose controls aren't in the visual tree yet.
        var form = this.FindLogicalAncestorOfType<IFormView>()?.Context;
        var runs = IsEnabled && Interval > 0 && (form is { Program: not null } ? form.RunsTimers : showing || form is { RunsTimers: true });
        if (restart || !runs)
        {
            timer?.Dispose();
            timer = null;
        }
        if (!runs)
            return;
        timer ??= DispatcherTimer.Run(() =>
        {
            TickDropped = false;
            this.ExecuteSub(TimerComponentClass.TimerEvent);
            return true;
        }, TimeSpan.FromMilliseconds(Interval));
        if (showing)
            Armed?.Invoke(this);
    }
}