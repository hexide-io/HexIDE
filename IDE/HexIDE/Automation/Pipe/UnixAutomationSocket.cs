using System;
using System.IO;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace HexIDE.Automation.Pipe;

/// <summary>
/// The automation socket on Linux and macOS (#6843). It lives in a directory owned by the user with mode 0700, so no other
/// user can create, replace or connect to anything there. The session's claim is an exclusive <c>flock</c> on
/// <c>&lt;name&gt;.lock</c>, which .NET takes for <see cref="FileShare.None"/> and the kernel drops when the process dies.
/// A SIGKILLed IDE left its socket file behind, and an exclusive bind then refused the next IDE as if the session were
/// still served (measured 2026-12-12). So the lock holder may remove a stale socket, but only a socket owned by the user,
/// never a symbolic link or any other kind of file. Each path is read with <c>lstat</c> before it's used, and the
/// private directory rules out a swap between that read and the use.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal sealed class UnixAutomationSocket : IAutomationListener
{
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly Socket listener;
    private readonly FileStream claim;
    private readonly string path;

    private UnixAutomationSocket(Socket listener, FileStream claim, string path)
    {
        this.listener = listener;
        this.claim = claim;
        this.path = path;
    }

    /// <summary>The outcome of a claim that didn't produce a socket.</summary>
    internal enum Refusal { None, Taken, DirectoryNotPrivate, UnexpectedEntry, LockingDisabled }

    /// <summary>
    /// Whether .NET's advisory file locking is off (<c>System.IO.DisableFileLocking</c>). Then the claim would succeed for
    /// every IDE, so it's refused rather than trusted.
    /// </summary>
    internal static bool FileLockingDisabled() =>
        AppContext.TryGetSwitch("System.IO.DisableFileLocking", out var disabled) && disabled
        || Environment.GetEnvironmentVariable("DOTNET_SYSTEM_IO_DISABLEFILELOCKING") is "1" or "true";

    /// <summary>
    /// Claims the endpoint's socket, or returns <see langword="null"/> and says why. Failures other than those
    /// <see cref="Refusal"/> names throw.
    /// </summary>
    internal static UnixAutomationSocket? Claim(AutomationEndpoint endpoint, out Refusal refusal)
    {
        var directory = endpoint.Directory ?? throw new ArgumentException("A Unix endpoint has a directory.", nameof(endpoint));
        if (FileLockingDisabled())
        {
            refusal = Refusal.LockingDisabled;
            return null;
        }
        if (!EnsurePrivateDirectory(directory))
        {
            refusal = Refusal.DirectoryNotPrivate;
            return null;
        }

        var user = UnixPeer.EffectiveUserId();
        var lockPath = endpoint.Address + ".lock";
        if (UnixPeer.Status(lockPath) is not { } lockStatus
            || lockStatus.Kind is not (UnixPeer.FileKind.Missing or UnixPeer.FileKind.Other)
            || lockStatus.Kind == UnixPeer.FileKind.Other && lockStatus.UserId != user)
        {
            refusal = Refusal.UnexpectedEntry;
            return null;
        }

        FileStream claim;
        try
        {
            claim = new FileStream(lockPath, new FileStreamOptions
            {
                Mode = FileMode.OpenOrCreate,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            });
        }
        catch (IOException)
        {
            refusal = Refusal.Taken;
            return null;
        }

        try
        {
            switch (UnixPeer.Status(endpoint.Address))
            {
                case { Kind: UnixPeer.FileKind.Missing }:
                    break;
                case { Kind: UnixPeer.FileKind.Socket } stale when stale.UserId == user:
                    // The last holder died without removing it: the lock was free, so nothing serves it.
                    File.Delete(endpoint.Address);
                    break;
                default:
                    claim.Dispose();
                    refusal = Refusal.UnexpectedEntry;
                    return null;
            }

            var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                listener.Bind(new UnixDomainSocketEndPoint(endpoint.Address));
                File.SetUnixFileMode(endpoint.Address, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                listener.Listen(16);
            }
            catch
            {
                listener.Dispose();
                throw;
            }

            refusal = Refusal.None;
            return new UnixAutomationSocket(listener, claim, endpoint.Address);
        }
        catch
        {
            claim.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Creates the directory with mode 0700 if it's missing, then checks it's a real directory, owned by the user, with mode
    /// 0700. An existing directory is never adopted or repaired: one prepared by someone else is refused.
    /// </summary>
    internal static bool EnsurePrivateDirectory(string directory)
    {
        if (UnixPeer.Status(directory) is { Kind: UnixPeer.FileKind.Missing })
        {
            var parent = Path.GetDirectoryName(directory);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);
            Directory.CreateDirectory(directory, Private);
        }

        return UnixPeer.Status(directory) is { Kind: UnixPeer.FileKind.Directory } status
               && status.UserId == UnixPeer.EffectiveUserId()
               && status.Permissions == (uint)Private;
    }

    public async Task<AutomationConnection> AcceptAsync(CancellationToken cancellation)
    {
        var client = await listener.AcceptAsync(cancellation).ConfigureAwait(false);
        var credentials = UnixPeer.Read(client);
        return new AutomationConnection(new NetworkStream(client, ownsSocket: true), credentials?.ProcessId,
            credentials?.UserId);
    }

    public void Dispose()
    {
        listener.Dispose();
        // Still ours while the lock is held: remove it so a client finds nothing rather than a dead socket.
        if (UnixPeer.Status(path) is { Kind: UnixPeer.FileKind.Socket })
            File.Delete(path);
        claim.Dispose();
    }
}
