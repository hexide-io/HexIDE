using System;
using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace HexIDE.Automation.Pipe;

/// <summary>
/// The automation pipe on Windows (#6843). It's created with <c>CreateNamedPipeW</c>, not <c>NamedPipeServerStream</c>'s
/// own constructors, because three things it needs are out of their reach.
/// <list type="bullet">
/// <item><c>PIPE_REJECT_REMOTE_CLIENTS</c>: <c>NamedPipeServerStream</c> accepted a client through the SMB redirector,
/// <c>\\127.0.0.1\pipe\</c>, so it doesn't set it (measured 2026-12-12).</item>
/// <item>A mandatory integrity label at the IDE's own level, no write up and no read up. A medium-integrity process of
/// the same user reached an elevated server's pipe without it, and was refused with it (measured). .NET's ACL constructor
/// asks for SeSecurityPrivilege to set a SACL; <c>CreateNamedPipeW</c> doesn't.</item>
/// <item><c>FILE_FLAG_FIRST_PIPE_INSTANCE</c> on the first instance, so a second IDE for the session fails loudly, rather
/// than the two taking the clients in turn (measured).</item>
/// </list>
/// The owner is the token's default owner, which is what the bridge's current-user check compares it with: .NET's
/// <c>CurrentUserOnly</c> reads <c>WindowsIdentity.Owner</c>, not <c>User</c>. They're the same for most tokens, but an
/// elevated administrator's default owner is BUILTIN\Administrators where Windows Server's default policy applies, and
/// a pipe owned by the user then refused its own bridge (CI, 2026-12-12).
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsAutomationPipe : IAutomationListener
{
    private readonly string name;
    private readonly string descriptor;
    private NamedPipeServerStream? waiting;

    private WindowsAutomationPipe(string name, string descriptor, NamedPipeServerStream first)
    {
        this.name = name;
        this.descriptor = descriptor;
        waiting = first;
    }

    /// <summary>The security descriptor every instance is created with, as SDDL.</summary>
    internal string Descriptor => descriptor;

    /// <summary>
    /// Claims <paramref name="pipeName"/>, or returns <see langword="null"/> with <paramref name="taken"/> set when another
    /// process holds the name. Any other failure throws.
    /// </summary>
    internal static WindowsAutomationPipe? Claim(string pipeName, out bool taken)
    {
        var sddl = DescriptorFor(UserSid(), DefaultOwnerSid(), IntegritySid());
        try
        {
            var first = Instance(pipeName, sddl, firstInstance: true);
            taken = false;
            return new WindowsAutomationPipe(pipeName, sddl, first);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode is 5 /* ERROR_ACCESS_DENIED */ or 231 /* ERROR_PIPE_BUSY */)
        {
            taken = true;
            return null;
        }
    }

    /// <summary>
    /// Owned by the token's default owner; access for the user alone, with a protected DACL; and the mandatory label at the
    /// IDE's integrity level with no write up and no read up.
    /// </summary>
    internal static string DescriptorFor(string userSid, string ownerSid, string integritySid) =>
        $"O:{ownerSid}G:{userSid}D:P(A;;GA;;;{userSid})S:(ML;;NWNR;;;{integritySid})";

    public async Task<AutomationConnection> AcceptAsync(CancellationToken cancellation)
    {
        var pipe = waiting ?? Instance(name, descriptor, firstInstance: false);
        waiting = null;
        try
        {
            await pipe.WaitForConnectionAsync(cancellation).ConfigureAwait(false);
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        // The next instance exists before this one is handed on, so the name is never free for another process to take.
        waiting = Instance(name, descriptor, firstInstance: false);
        int? client = GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var id) ? (int)id : null;
        return new AutomationConnection(pipe, client, null);
    }

    public void Dispose()
    {
        waiting?.Dispose();
        waiting = null;
    }

    private static NamedPipeServerStream Instance(string pipeName, string sddl, bool firstInstance)
    {
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, 1, out var securityDescriptor, 0))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        try
        {
            var attributes = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                SecurityDescriptor = securityDescriptor,
            };
            // PIPE_ACCESS_DUPLEX | FILE_FLAG_OVERLAPPED, and FILE_FLAG_FIRST_PIPE_INSTANCE for the claim;
            // PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_WAIT | PIPE_REJECT_REMOTE_CLIENTS.
            var openMode = 0x3u | 0x40000000u | (firstInstance ? 0x00080000u : 0u);
            var handle = CreateNamedPipeW($@"\\.\pipe\{pipeName}", openMode, 0x8u, 255, 65536, 65536, 0, in attributes);
            if (handle.IsInvalid)
            {
                var error = Marshal.GetLastPInvokeError();
                handle.Dispose();
                throw new Win32Exception(error);
            }
            return new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: false, handle);
        }
        finally
        {
            LocalFree(securityDescriptor);
        }
    }

    private static string UserSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value ?? throw new InvalidOperationException("The current Windows identity has no user SID.");
    }

    /// <summary>The SID this process's token gives as owner to what it creates.</summary>
    internal static string DefaultOwnerSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.Owner?.Value ?? throw new InvalidOperationException("The current Windows identity has no default owner.");
    }

    /// <summary>The integrity level SID of this process's token: S-1-16-8192 for Medium, S-1-16-12288 for High.</summary>
    internal static string IntegritySid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var token = identity.AccessToken;
        GetTokenInformation(token, 25 /* TokenIntegrityLevel */, 0, 0, out var size);
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (!GetTokenInformation(token, 25, buffer, size, out _))
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            // TOKEN_MANDATORY_LABEL { SID_AND_ATTRIBUTES Label { PSID Sid; DWORD Attributes; } }
            return new SecurityIdentifier(Marshal.ReadIntPtr(buffer)).Value;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>The waiting instance's mandatory label as Windows reports it, in SDDL, such as <c>S:(ML;;NWNR;;;HI)</c>.</summary>
    internal string Label() => ReadLabel(waiting?.SafePipeHandle ?? throw new ObjectDisposedException(nameof(WindowsAutomationPipe)));

    private static string ReadLabel(SafePipeHandle pipe)
    {
        // SE_KERNEL_OBJECT (6), LABEL_SECURITY_INFORMATION (0x10).
        var status = GetSecurityInfo(pipe, 6, 0x10, 0, 0, 0, 0, out var descriptor);
        if (status != 0)
            throw new Win32Exception(status);
        try
        {
            if (!ConvertSecurityDescriptorToStringSecurityDescriptorW(descriptor, 1, 0x10, out var text, 0))
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            try
            {
                return Marshal.PtrToStringUni(text) ?? "";
            }
            finally
            {
                LocalFree(text);
            }
        }
        finally
        {
            LocalFree(descriptor);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public nint SecurityDescriptor;
        public int InheritHandle;
    }

    [LibraryImport("advapi32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string sddl, uint revision,
        out nint descriptor, nint size);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertSecurityDescriptorToStringSecurityDescriptorW(nint descriptor, uint revision,
        uint information, out nint text, nint length);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafePipeHandle CreateNamedPipeW(string name, uint openMode, uint pipeMode, uint maxInstances,
        uint outBufferSize, uint inBufferSize, uint defaultTimeout, in SecurityAttributes attributes);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(SafeAccessTokenHandle token, int informationClass, nint information,
        uint length, out uint returnLength);

    [LibraryImport("advapi32.dll")]
    private static partial int GetSecurityInfo(SafePipeHandle handle, int objectType, uint information, nint owner,
        nint group, nint dacl, nint sacl, out nint descriptor);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
