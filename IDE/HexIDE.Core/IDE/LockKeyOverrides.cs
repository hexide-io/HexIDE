using System;
using System.Collections.Generic;
using System.Threading;

namespace HexIDE.IDE;

/// <summary>
/// The lock-key states automation has set, which a running program reads in place of the keyboard's (#2296).
/// </summary>
/// <remarks>
/// Reading is public, since a run engine reads it. Setting is internal to Core and reached only by the Debug automation
/// server, through <see cref="IProgramAutomation"/> (#7001): add-ins share this assembly and the run engine's, so a
/// public setter in either would let any add-in change what a running program reads. A shipped build has nothing that
/// sets one, as the automation server compiles out of it.
/// </remarks>
public static class LockKeyOverrides
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<LockKey, bool> Overrides = [];

    /// <summary>Raised after a key's state is set or cleared, so a StatusBar on screen repaints at once.</summary>
    public static event Action? Changed;

    /// <summary>The state automation set for <paramref name="key"/>, or null when it set none.</summary>
    public static bool? Get(LockKey key)
    {
        lock (Gate) return Overrides.TryGetValue(key, out var on) ? on : null;
    }

    /// <summary>Sets <paramref name="key"/>'s state as a running program reads it, or with null returns it to the keyboard.</summary>
    internal static void Set(LockKey key, bool? on)
    {
        lock (Gate)
        {
            if (on is { } state)
                Overrides[key] = state;
            else
                Overrides.Remove(key);
        }
        Changed?.Invoke();
    }
}
