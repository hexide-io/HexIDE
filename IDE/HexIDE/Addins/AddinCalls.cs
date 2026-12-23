using System;
using System.Threading;

namespace HexIDE.Addins;

/// <summary>
/// Calls the code an add-in handed HexIDE, so that what it throws stays the add-in's own (#7890). Its commands, menu items,
/// events and templates all go through here. An exception nothing catches on the UI thread ends HexIDE with the user's
/// unsaved work, and on macOS a menu item is a native one, where no handler on the UI thread is even asked (measured on
/// #459). So the catch has to be around the call.
/// </summary>
/// <remarks>
/// <b>A failure reported here isn't always the add-in's fault.</b> HexIDE's own code that a handler calls runs inside the same catch,
/// and so does everything that code goes on to do later. A menu item that starts a run or a debug session is blamed for a fault
/// in HexIDE's part of it, however much later it comes. The log has the whole exception, so read its stack before the add-in's name.
/// </remarks>
/// <param name="withdrawn">Whether the add-in was turned off or lost its consent since it registered. It is then not called.</param>
/// <param name="failed">Told what failed, by the name the user knows it by, and with what.</param>
internal sealed class AddinCalls(Func<bool> withdrawn, Action<AddinTitle, Exception> failed)
{
    public Action Guard(Action call, AddinTitle name) => () => { if (!withdrawn()) Run(call, name); };

    public Action<T> Guard<T>(Action<T> call, AddinTitle name) => args => { if (!withdrawn()) Run(() => call(args), name); };

    /// <summary>One that throws answers no. It's asked again and again while its menu shows, so a run of failures is reported
    /// once, until it next answers. One the add-in didn't give stays absent.</summary>
    public Func<bool>? Guard(Func<bool>? check, AddinTitle name)
    {
        if (check is null) return null;
        var failing = false;
        return () =>
        {
            if (withdrawn()) return false;
            try
            {
                var answer = check();
                failing = false;
                return answer;
            }
            catch (Exception ex)
            {
                if (!failing) failed(name, ex);
                failing = true;
                return false;
            }
        };
    }

    /// <summary>What <paramref name="ask"/> answers, or <paramref name="otherwise"/> when it throws, which is reported.</summary>
    public T Ask<T>(Func<T> ask, T otherwise, AddinTitle name)
    {
        try { return ask(); }
        catch (Exception ex)
        {
            failed(name, ex);
            return otherwise;
        }
    }

    /// <summary>What <paramref name="make"/> makes. A failure is reported and goes on to the caller, which can't do without it.</summary>
    public T Make<T>(Func<T> make, AddinTitle name)
    {
        try { return make(); }
        catch (Exception ex)
        {
            failed(name, ex);
            throw;
        }
    }

    private void Run(Action call, AddinTitle name) =>
        new Continuations(SynchronizationContext.Current ?? new SynchronizationContext(), ex => failed(name, ex)).Run(static c => ((Action)c!)(), call);

    /// <summary>
    /// The synchronization context while an add-in's handler runs. A handler written as an <c>async</c> lambda returns at its
    /// first <c>await</c>, and what it throws after that is posted to the context it started on, past any catch around the
    /// call. Posting through this one brings it back here. Everything else goes to the context HexIDE called from.
    /// </summary>
    private sealed class Continuations : SynchronizationContext
    {
        private readonly SynchronizationContext _outer;
        private readonly Action<Exception> _failed;

        public Continuations(SynchronizationContext outer, Action<Exception> failed)
        {
            (_outer, _failed) = (outer, failed);
            // Avalonia's own context asks for this, so that waiting for a lock on the UI thread runs no other window's work.
            if (outer.IsWaitNotificationRequired()) SetWaitNotificationRequired();
        }

        public void Run(SendOrPostCallback work, object? state)
        {
            var before = Current;
            SetSynchronizationContext(this);
            try { work(state); }
            catch (Exception ex) { _failed(ex); }
            finally { SetSynchronizationContext(before); }
        }

        public override void Post(SendOrPostCallback work, object? state) => _outer.Post(_ => Run(work, state), null);
        // What a Send throws is its sender's, who is waiting for it.
        public override void Send(SendOrPostCallback work, object? state) => _outer.Send(work, state);
        public override SynchronizationContext CreateCopy() => this;
        public override void OperationStarted() => _outer.OperationStarted();
        public override void OperationCompleted() => _outer.OperationCompleted();
        public override int Wait(IntPtr[] waitHandles, bool waitAll, int millisecondsTimeout) => _outer.Wait(waitHandles, waitAll, millisecondsTimeout);
    }
}
