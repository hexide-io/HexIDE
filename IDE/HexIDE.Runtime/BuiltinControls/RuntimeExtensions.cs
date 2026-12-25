using System;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

internal static class RuntimeExtensions
{
    /// <summary>
    /// An event raised as <see cref="ExecuteSub"/> raises it, behind whatever was raised before it, with
    /// <paramref name="atItsTurn"/> asked when its turn comes: false runs nothing. Without a handler it is still asked.
    /// </summary>
    public static void ExecuteSubIf(this Control control, EventClass eventClass, Func<bool> atItsTurn)
    {
        var handlers = ControlEvents.Handlers(control, control.FindLogicalAncestorOfType<IModuleExecutionRoot>(), eventClass.Name);
        if (handlers.Count == 0)
        {
            atItsTurn();
            return;
        }
        // Asked once, at the first handler's turn, and what it answered holds for those behind it.
        bool? answered = null;
        bool Once() => answered ??= atItsTurn();
        foreach (var handler in handlers)
            handler.Root.ExecuteSubIf(handler.Name, ArgsFor(control, handler), Once);
    }

    public static void ExecuteSub(this Control control, EventClass eventClass)
    {
        // The LOGICAL tree, not the visual one: a window's content joins the visual tree only once the window is first
        // shown, and Form_Load now runs before that (#822). `Text1.Text = "x"` in Load raises Text1_Change in VB6, and
        // found no window through the visual tree (#1010 review). The content is a logical child as soon as it is set.
        // Asked once, at the first handler's turn: a one-shot Timer's own handler turns it off, and each class listening still gets that tick
        // (measured, #8328).
        bool? dropped = null;
        foreach (var handler in ControlEvents.Handlers(control, control.FindLogicalAncestorOfType<IModuleExecutionRoot>(), eventClass.Name))
        {
            if (ReferenceEquals(eventClass, TimerComponentClass.TimerEvent))
            {
                // A tick that waited isn't raised for a Timer that has been turned off since, or has gone, with its form or on its own:
                // another form's WithEvents variable can still hold it. Whether it has gone is asked for each handler.
                var form = control.FindLogicalAncestorOfType<IFormView>()?.Context;
                var placed = ((ILogical)control).IsAttachedToLogicalTree;
                handler.Root.ExecuteTimer(handler.Name, ArgsFor(control, handler),
                    () => form is not { Unloaded: true } && ((ILogical)control).IsAttachedToLogicalTree == placed
                        && !(dropped ??= control is VBTimer { TickDropped: true }));
            }
            else
                handler.Root.ExecuteSub(handler.Name, ArgsFor(control, handler));
        }
    }

    // A control-array element carries its Index; a shared handler is `Command1_Click(Index As Integer)`, so its own
    // handler is passed the Index as the leading arg. A standalone control, and a WithEvents variable, get no args.
    private static Vb6Value[]? ArgsFor(Control control, ControlEvents.Handler handler) =>
        handler.Own && VBProps.GetIndex(control) is { } index ? [new Vb6Value(index)] : null;
}