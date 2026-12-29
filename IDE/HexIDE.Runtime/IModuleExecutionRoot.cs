using System;
using System.Collections.Generic;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime;

public interface IModuleExecutionRoot
{
    // An editing event must return its ByRef arguments before the owner places or commits the editor.
    System.Threading.Tasks.Task ExecuteEditEventAsync(string name, IList<Vb6Value> args) =>
        throw new NotImplementedException();

    // args carries a control-array event's leading `Index As Integer` (null for a parameterless handler).
    void ExecuteSub(string name, IReadOnlyList<Vb6Value>? args = null);

    // MSFlexGrid's Compare must finish and return its ByRef Cmp before the sort continues (#1099). index is a control array's element's.
    System.Threading.Tasks.Task<int> CompareRowsAsync(string name, int row1, int row2, int cmp, int? index = null) =>
        throw new NotImplementedException("MSFlexGrid.Compare is not implemented by this execution root (#1099)");

    // The designated argument is passed through a caller slot and read back after the handler returns.
    void ExecuteEventByRef(string name, IReadOnlyList<Vb6Value> args, int byRefIndex, Action<Vb6Value> completed)
    {
        ExecuteSub(name, args);
        completed(args[byRefIndex]);
    }

    // Keyboard arguments must return before the character is applied (#2325).
    void ExecuteKeyboardEvent(string name, IReadOnlyList<Vb6Value> args, int writable, Action<int> completed)
    {
        ExecuteSub(name, args);
        completed(Convert.ToInt32(args[writable].Value));
    }

    /// <summary>
    /// Raise an event that runs only if <paramref name="when"/> still holds when its turn comes, behind whatever was raised
    /// before it. A menu shortcut's item is one: its Enabled is read after its parents' Clicks have run, since they may
    /// set it (measured, #1344). A root with no queue of its own asks at once.
    /// </summary>
    void ExecuteSubIf(string name, IReadOnlyList<Vb6Value>? args, Func<bool> when)
    {
        if (when())
            ExecuteSub(name, args);
    }

    /// <summary>
    /// Whether the module has a procedure of this name. An event raised as often as MouseMove is skipped where nothing
    /// handles it, rather than dispatched to find out.
    /// </summary>
    bool Handles(string name) => true;

    /// <summary>
    /// Raise an event whose arguments are worked out as it is dispatched (#974). One HexIDE can't work out, such as a
    /// mouse position in a ScaleMode it doesn't convert, is then refused as the run's own error, reported like any other,
    /// rather than thrown out of an input handler. <paramref name="coalescing"/> says how it waits behind a running
    /// handler: a MouseMove is <see cref="EventCoalescing.Latest"/> (#766). A supplied <paramref name="when"/>
    /// is checked at dispatch, as in ExecuteSubIf.
    /// </summary>
    void ExecuteEvent(string name, Func<IReadOnlyList<Vb6Value>> args, EventCoalescing coalescing = EventCoalescing.None, Func<bool>? when = null) =>
        ExecuteSubIf(name, args(), when ?? (() => true));

    /// <summary>An event called inside a control method, with writable arguments and completion before it returns.</summary>
    System.Threading.Tasks.Task ExecuteControlEventAsync(string name, IReadOnlyList<CallArg> args)
    {
        var values = new List<Vb6Value>();
        foreach (var arg in args)
            values.Add(arg.Value);
        ExecuteSub(name, values);
        return System.Threading.Tasks.Task.CompletedTask;
    }

    /// <summary>
    /// A Timer control's tick. While that Timer's own handler runs the tick is dropped, and while another handler runs
    /// at most one waits (measured, #766). A root with no queue of its own runs it as any event.
    /// </summary>
    void ExecuteTimer(string name, IReadOnlyList<Vb6Value>? args = null, Func<bool>? when = null) => ExecuteSubIf(name, args, when ?? (() => true));

    /// <summary>
    /// Unload the form, as VB6's <c>Unload</c> statement does (#973): QueryUnload, then Unload, either of which may cancel.
    /// <paramref name="mode"/> is VB6's UnloadMode, 1 from code. Gives back whether the form unloaded.
    /// </summary>
    System.Threading.Tasks.Task<bool> UnloadAsync(int mode) =>
        throw new NotImplementedException("Unload of a form is not implemented here");

    /// <summary>
    /// The run's event queue, which says whether a handler is running, or null for a root with none. An automation
    /// reply waits on it, so that it does not come back while the program is part way through what it did (#1232).
    /// </summary>
    EventPump? Events => null;
}
