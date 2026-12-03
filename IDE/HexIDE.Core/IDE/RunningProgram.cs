using System;
using System.Collections.Generic;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.IDE;

/// <summary>The host's installed program observer. An absent provider has no forms, activity or output.</summary>
public static class RunningProgram
{
    private static readonly Lock Gate = new();
    private static IRunningProgram current = new EmptyRunningProgram();

    /// <summary>
    /// The installed observer. A run engine replaces it when it registers and when it leaves, so read it when it's needed
    /// rather than keeping it. For its output, subscribe to <see cref="Written"/>, which follows each replacement.
    /// </summary>
    /// <remarks>
    /// Only the IDE sets it, as it registers and withdraws a run engine under the owner's grant. The IDE and its automation
    /// read a running program's windows, controls, lock keys and output from it, so an add-in that could set it would install
    /// its own with no grant, and nothing would take it out when the add-in is turned off (#6206).
    /// </remarks>
    public static IRunningProgram Current
    {
        get => current;
        internal set
        {
            ArgumentNullException.ThrowIfNull(value);
            lock (Gate)
            {
                current.Written -= Relay;
                current = value;
                current.Written += Relay;
            }
        }
    }

    /// <summary>
    /// Text as the running program prints it, from whichever observer is <see cref="Current"/>. A handler added to
    /// <c>Current.Written</c> stays with that observer, and the Immediate window's, added as the IDE started, was left on
    /// the empty one once the Basic run engine registered, so <c>Debug.Print</c> never reached it (#5945).
    /// </summary>
    public static event Action<string>? Written;

    /// <summary>Lets tests put the program output handlers back after using a composition (#5985).</summary>
    internal static Action<string>? WrittenHandlers { get => Written; set => Written = value; }

    private static void Relay(string text) => Written?.Invoke(text);
}

/// <summary>An absent engine answers without discovering windows, waiting or emitting output.</summary>
public sealed class EmptyRunningProgram : IRunningProgram
{
    public IReadOnlyList<object> ShownWindows(object window) => [];
    public RunningForm? Form(object window) => null;
    public IProgramActivity? Activity(object? window) => null;
    public string? ControlName(object element) => null;
    public bool IsMenuItem(object element) => false;
    public bool NeverShows(object element) => false;
    public (bool? On, LockKeySource Source) ReadLockKey(LockKey key) => (null, LockKeySource.Window);
    public void SetLockKey(LockKey key, bool? on) { }
    public ProgramPointer? PointerOf(object cursor) => null;
    public bool CanNameFont(string? family) => false;
    public event Action<string>? Written { add { } remove { } }
}
