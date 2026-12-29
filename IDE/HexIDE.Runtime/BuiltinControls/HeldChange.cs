using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// Raises Change once an edit is done, not in the middle of it (#9038). For a key, Avalonia's TextBox sets the text first; then it moves the caret and
/// sets the typed text once more. In VB6 the caret stands behind what was typed already when Change runs, and what the program does there, to the text or
/// to the selection, stays (measured, docs/vb6-fidelity-oracle/what-change-sees-while-somebody-types.md).
/// </summary>
internal sealed class HeldChange(Action raise)
{
    private bool editing;
    private bool changed;

    // Cut and Paste wait for the clipboard, and edit after the key's own work.
    private bool clipboard;

    /// <summary>Does <paramref name="edit"/>, and then raises Change if the text has become another. Inside another edit it doesn't wait for that one.</summary>
    public void Edit(Action edit)
    {
        var outer = (editing, changed);
        (editing, changed) = (true, false);
        bool raises;
        try
        {
            edit();
        }
        finally
        {
            raises = changed;
            (editing, changed) = outer;
        }
        if (raises)
            raise();
    }

    /// <summary>The text is another one now.</summary>
    public void Changed()
    {
        var pasted = clipboard;
        clipboard = false;
        if (editing)
            changed = true;
        else if (pasted)
            Dispatcher.UIThread.Post(raise, DispatcherPriority.Send);
        else
            raise();
    }

    /// <summary>Holds Change back while <paramref name="box"/> cuts or pastes.</summary>
    public void WatchClipboard(TextBox box)
    {
        box.CuttingToClipboard += (_, _) => clipboard = true;
        box.PastingFromClipboard += (_, _) => clipboard = true;
    }

    /// <summary>Holds Change back while <paramref name="box"/>, a part of a control, works on a key. To be called once for each such box.</summary>
    public void WatchKeys(TextBox box)
    {
        // Avalonia's own handlers are the class's, and run between these two.
        foreach (var input in new RoutedEvent[] { InputElement.TextInputEvent, InputElement.KeyDownEvent })
        {
            box.AddHandler(input, (EventHandler<RoutedEventArgs>)((_, _) => (editing, changed, clipboard) = (true, false, false)), RoutingStrategies.Tunnel);
            box.AddHandler(input, (EventHandler<RoutedEventArgs>)((_, _) => KeyDone()), RoutingStrategies.Bubble, handledEventsToo: true);
        }
    }

    private void KeyDone()
    {
        var raises = changed;
        (editing, changed) = (false, false);
        if (raises)
            raise();
    }
}
