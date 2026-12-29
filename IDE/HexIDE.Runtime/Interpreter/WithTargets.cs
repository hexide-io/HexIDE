using System;
using System.Collections.Generic;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// What the Withs around a statement are on, the innermost on top. One on an object stays on it, whatever its variable holds later. One on a Variant follows the
/// Variant: after <c>Set v = other</c> inside <c>With v</c>, <c>.X</c> is the other's (measured, #9065).
/// </summary>
internal sealed class WithTargets
{
    private readonly Stack<(Vb6Value Value, Func<Vb6Value>? Read)> targets = new();

    public int Count => targets.Count;

    public void Push(Vb6Value value, Func<Vb6Value>? read) => targets.Push((value, read));

    public void Pop() => targets.Pop();

    public Vb6Value Peek() => Now(targets.Peek());

    public bool TryPeek(out Vb6Value value)
    {
        value = targets.TryPeek(out var target) ? Now(target) : default;
        return targets.Count > 0;
    }

    private static Vb6Value Now((Vb6Value Value, Func<Vb6Value>? Read) target) => target.Read is { } read ? read() : target.Value;
}
