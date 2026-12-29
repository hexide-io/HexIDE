using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// Holds the LostFocus and GotFocus a person's action causes until the action has gone through (#7948). VB6 raises MouseDown first,
/// on every control a click gives the focus to, and any focus events come after it (measured,
/// docs/vb6-fidelity-oracle/validate-and-leaving-a-control.md). Avalonia moves the focus as the press goes down to the control,
/// before the control's own handlers have it.
/// </summary>
internal static class PressOrder
{
    private static readonly Scope Holding = new();

    [ThreadStatic] private static int holds;
    [ThreadStatic] private static Queue<Action>? held;
    [ThreadStatic] private static PointerPressedEventArgs? press;
    [ThreadStatic] private static InputElement? owner;
    // Whether a move by a key is being held, and the dispatcher that holds go by. Tests replace that one, and the job that would end a hold
    // with it (#2921).
    [ThreadStatic] private static bool moving;
    [ThreadStatic] private static Dispatcher? dispatcher;
    // The events of the program that the held ones belong to.
    [ThreadStatic] private static EventPump? events;

    /// <summary>Watches the presses that pass through a form's or a UserControl's contents. The outermost one a press meets
    /// holds its events.</summary>
    internal static void Attach(InputElement root)
    {
        root.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (ReferenceEquals(press, e))
                return;
            EndMove();
            // A press whose way back never came, its window gone say, gives up what it held.
            if (press is not null)
                EndPress();
            (press, owner) = (e, root);
            holds++;
            // Nor does it come when a handler of the press threw. This runs once the press is over either way.
            Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(press, e))
                    EndPress();
            }, DispatcherPriority.Send);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        root.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (ReferenceEquals(press, e) && ReferenceEquals(owner, root))
                EndPress();
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        // A key that comes before the job that ends the move has the move's events before its own.
        foreach (var key in new RoutedEvent[] { InputElement.KeyDownEvent, InputElement.KeyUpEvent })
            root.AddHandler(key, new EventHandler<RoutedEventArgs>((_, _) => EndMove()), RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>
    /// Holds the focus events of a move that Tab, an arrow or an access key has begun (#9092). Avalonia raises LostFocus and then GotFocus on its way, and
    /// a SetFocus in the program's LostFocus would begin a second move inside the first: the keys went to one control and the form took another for the
    /// active one, and with a ComboBox next to it the two moves called each other without end. The move has gone through, or come to nothing,
    /// once its input has been dealt with.
    /// </summary>
    internal static void HoldMove()
    {
        DropWhatWasLeft();
        if (moving)
            return;
        moving = true;
        holds++;
        Dispatcher.UIThread.Post(EndMove, DispatcherPriority.Send);
    }

    private static void EndMove()
    {
        DropWhatWasLeft();
        if (!moving)
            return;
        moving = false;
        Release();
    }

    private static void DropWhatWasLeft()
    {
        if (ReferenceEquals(dispatcher, Dispatcher.UIThread))
            return;
        dispatcher = Dispatcher.UIThread;
        (holds, held, moving, press, owner, events) = (0, null, false, null, null, null);
    }

    /// <summary>Holds the focus events raised from here until the scope is disposed, or the one around it is.</summary>
    internal static IDisposable Hold()
    {
        DropWhatWasLeft();
        holds++;
        return Holding;
    }

    /// <summary>Drops the focus events raised from here until the scope is disposed: VB6 raises none for the change going through.</summary>
    internal static IDisposable Drop()
    {
        DropWhatWasLeft();
        holds++;
        return new Dropping(held?.Count ?? 0);
    }

    private sealed class Dropping(int kept) : IDisposable
    {
        public void Dispose()
        {
            if (held?.Count > kept)
                held = new Queue<Action>(held.Take(kept));
            Release();
        }
    }

    /// <summary>Raises a focus event of <paramref name="control"/>'s now, or once the action that caused it has gone through.</summary>
    internal static void Raise(Control? control, Action focusEvent)
    {
        DropWhatWasLeft();
        if (holds == 0)
        {
            focusEvent();
            return;
        }
        (held ??= new Queue<Action>()).Enqueue(focusEvent);
        events ??= control is null ? null : FocusMoves.ViewOf(control)?.Context.Events;
    }

    private static void EndPress()
    {
        (press, owner) = (null, null);
        Release();
    }

    private static void Release()
    {
        if (--holds > 0)
            return;
        // All of them wait before the first handler starts, so what a LostFocus causes with its SetFocus comes behind the GotFocus of the move it answers.
        using var together = events?.Together();
        events = null;
        while (holds == 0 && held?.TryDequeue(out var focusEvent) == true)
            focusEvent();
    }

    private sealed class Scope : IDisposable
    {
        public void Dispose() => Release();
    }
}
