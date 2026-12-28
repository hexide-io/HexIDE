using System;
using System.Collections.Generic;
using System.Linq;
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

    /// <summary>Watches the presses that pass through a form's or a UserControl's contents. The outermost one a press meets
    /// holds its events.</summary>
    internal static void Attach(InputElement root)
    {
        root.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (ReferenceEquals(press, e))
                return;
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
    }

    /// <summary>Holds the focus events raised from here until the scope is disposed, or the one around it is.</summary>
    internal static IDisposable Hold()
    {
        holds++;
        return Holding;
    }

    /// <summary>Drops the focus events raised from here until the scope is disposed: VB6 raises none for the change going through.</summary>
    internal static IDisposable Drop()
    {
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

    /// <summary>Raises a focus event now, or once the action that caused it has gone through.</summary>
    internal static void Raise(Action focusEvent)
    {
        if (holds > 0)
            (held ??= new Queue<Action>()).Enqueue(focusEvent);
        else
            focusEvent();
    }

    private static void EndPress()
    {
        (press, owner) = (null, null);
        Release();
    }

    private static void Release()
    {
        holds--;
        while (holds == 0 && held?.TryDequeue(out var focusEvent) == true)
            focusEvent();
    }

    private sealed class Scope : IDisposable
    {
        public void Dispose() => Release();
    }
}
