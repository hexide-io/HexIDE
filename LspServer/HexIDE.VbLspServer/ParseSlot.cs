// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors

namespace HexIDE.VbLspServer;

internal sealed class ParseSlot
{
    private Task? lastTask;

    public Task? LastTask => Volatile.Read(ref lastTask);

    public void Track(Task task)
    {
        Volatile.Write(ref lastTask, task);

        // A slot survives document close but should not hold a completed parse tree. Clear only this task:
        // the handler may already have seen it complete and started the next parse.
        _ = task.ContinueWith(completed => { Interlocked.CompareExchange(ref lastTask, null, completed); },
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
