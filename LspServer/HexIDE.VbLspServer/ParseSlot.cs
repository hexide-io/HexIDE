// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors

namespace HexIDE.VbLspServer;

internal sealed class ParseSlot
{
    private Task? lastTask;
    private Task? abandoned;

    public Task? LastTask => Volatile.Read(ref lastTask);

    /// <summary>Keeps a parse that outran its budget, for the revision it was started for (#8304).</summary>
    public void Abandon(Task parse) => Volatile.Write(ref abandoned, parse);

    /// <summary>The parse the last analysis abandoned, or null when it never started one. Handed over once.</summary>
    public Task? TakeAbandoned() => Interlocked.Exchange(ref abandoned, null);

    public void Track(Task task)
    {
        Volatile.Write(ref lastTask, task);

        // A slot survives document close but should not hold a completed parse tree. Clear only this task:
        // the handler may already have seen it complete and started the next parse.
        _ = task.ContinueWith(completed => { Interlocked.CompareExchange(ref lastTask, null, completed); },
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
