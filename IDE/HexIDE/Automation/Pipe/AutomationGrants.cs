using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using HexIDE.Addins;
using Serilog;

namespace HexIDE.Automation.Pipe;

/// <summary>
/// The automation grant (#6844; design: openspec/changes/2026-12-12-automation-as-an-addin, §1 and §3): which add-in the
/// host's automation connections are handed to. Deny by default. An add-in holds it only when all of these are true:
/// <list type="bullet">
/// <item>its grant in <see cref="RegistrationGrants"/> says <see cref="RegistrationGrant.Automation"/>, which is true only for
/// the package <c>hexide.automation</c> signed with the first-party key, and for a Debug build's composed copy;</item>
/// <item>the launch opted in with <c>--automation</c>;</item>
/// <item>automation hasn't been stopped in this launch;</item>
/// <item>no other add-in holds it.</item>
/// </list>
/// The origin is the one the host's own facade carries (<see cref="AddinOwnedHost.ServeAutomation(IAutomationConnectionHandler)"/>),
/// never one a caller passes. Every refusal is logged, naming the add-in and the reason.
/// </summary>
/// <remarks>
/// The grant ends when its holder gives it up (disposing the registration, which revoking or disabling the add-in does
/// with its other contributions), when the holder is withdrawn, or at Stop. Ending it closes every connection already
/// handed to the holder, not only the next one, so a revoked add-in keeps no session it was given.
/// </remarks>
internal sealed class AutomationGrants(IReadOnlyList<RegistrationGrant> grants, Action<string>? log = null)
{
    /// <summary>The launch's own grant, which the host's pipe reads.</summary>
    internal static AutomationGrants Shared { get; } = new(RegistrationGrants.All);

    private readonly Action<string> log = log ?? (message => Log.Warning("{Automation}", message));
    private readonly object gate = new();
    private Registration? holder;
    private bool optedIn;
    private bool stopped;

    /// <summary>
    /// Raised, on whichever thread made the change, when an add-in takes the grant or the grant ends, so the status bar can
    /// say whether the automation add-in is serving.
    /// </summary>
    internal event Action? Changed;

    /// <summary>Whether an add-in holds the grant and hasn't been withdrawn. Reading it changes nothing.</summary>
    internal bool IsServing
    {
        get
        {
            lock (gate)
                return holder is { } held && !held.Withdrawn();
        }
    }

    /// <summary>Records that this launch opted in with <c>--automation</c>. Without it, nothing is granted.</summary>
    internal void OptIn()
    {
        lock (gate)
            optedIn = true;
    }

    /// <summary>
    /// What a connection is handed to: the holder, while it holds the grant and hasn't been withdrawn, or
    /// <see langword="null"/>. It serves each connection through the holder's handler until the connection ends or the
    /// grant does, and closes the connection before it returns.
    /// </summary>
    internal IAutomationConnectionHandler? Handler
    {
        get
        {
            Registration? ended = null;
            try
            {
                lock (gate)
                {
                    if (holder is not { } held)
                        return null;
                    if (!held.Withdrawn())
                        return held;
                    ended = held;
                    holder = null;
                    return null;
                }
            }
            finally
            {
                if (ended is not null)
                {
                    ended.End();
                    Changed?.Invoke();
                }
            }
        }
    }

    /// <summary>
    /// Grants <paramref name="origin"/> the automation connections, or logs why not and returns <see langword="null"/>. The
    /// registration, when disposed, gives the grant up.
    /// </summary>
    internal IDisposable? Serve(AddinOrigin origin, IAutomationConnectionHandler handler, Func<bool> withdrawn)
    {
        ArgumentNullException.ThrowIfNull(handler);
        string reason;
        Registration? replaced = null;
        Registration? granted = null;
        try
        {
            lock (gate)
            {
                if (RegistrationGrants.For(origin, grants) is not { Automation: true })
                    reason = "it holds no automation grant";
                else if (!optedIn)
                    reason = "this launch didn't opt in with --automation";
                else if (stopped)
                    reason = "automation was stopped in this launch";
                else if (holder is { } held && !held.Withdrawn())
                    reason = $"{held.Origin.Title} ({held.Origin.Id}) already serves automation";
                else
                {
                    // A withdrawn holder whose registration wasn't disposed holds nothing: its add-in may come back.
                    replaced = holder;
                    holder = granted = new Registration(this, origin, handler, withdrawn);
                    reason = "";
                }
            }
        }
        finally
        {
            replaced?.End();
        }

        if (granted is not null)
        {
            Changed?.Invoke();
            return granted;
        }

        log($"Automation refused {origin.Title} ({origin.Id}): {reason}.");
        return null;
    }

    /// <summary>Stop: ends the grant for the rest of the launch, and closes the connections its holder was serving.</summary>
    internal void Stop()
    {
        Registration? ended;
        lock (gate)
        {
            stopped = true;
            ended = holder;
            holder = null;
        }
        ended?.End();
        Changed?.Invoke();
    }

    private sealed class Registration(AutomationGrants owner, AddinOrigin origin, IAutomationConnectionHandler handler,
        Func<bool> withdrawn) : IDisposable, IAutomationConnectionHandler
    {
        // Never disposed: a connection may still register on it after the grant ends, and a cancelled source only says no.
        private readonly CancellationTokenSource ended = new();

        internal AddinOrigin Origin => origin;
        internal bool Withdrawn() => withdrawn();

        public async Task ServeAsync(Stream connection, CancellationToken stop)
        {
            using var serving = CancellationTokenSource.CreateLinkedTokenSource(stop, ended.Token);
            try
            {
                // Closing the stream is what ends a handler that doesn't watch the token, as Stop's own close does.
                await using var close = serving.Token.Register(connection.Dispose);
                serving.Token.ThrowIfCancellationRequested();
                await handler.ServeAsync(connection, serving.Token).ConfigureAwait(false);
            }
            finally
            {
                // The registration alone can't promise the close (#7229). A token runs its callbacks newest first, so a
                // handler that watches it is released before the close. If the handler finishes first, disposing the
                // registration unregisters a close that hasn't run. So the connection is closed here too, before this
                // method can finish, whatever ended it. The pipe host closes it on return as well, but the grant keeps its
                // own promise rather than leaning on its caller.
                connection.Dispose();
            }
        }

        /// <summary>Ends the grant's connections: those being served, and any handed over after this.</summary>
        internal void End()
        {
            try
            {
                ended.Cancel();
            }
            catch (AggregateException ex)
            {
                // A connection's close threw. The rest were closed; the grant has ended either way.
                Trace.TraceWarning($"Closing automation's connections threw: {ex.InnerException?.Message}");
            }
        }

        public void Dispose()
        {
            bool held;
            lock (owner.gate)
            {
                held = ReferenceEquals(owner.holder, this);
                if (held)
                    owner.holder = null;
            }
            End();
            if (held)
                owner.Changed?.Invoke();
        }
    }
}
