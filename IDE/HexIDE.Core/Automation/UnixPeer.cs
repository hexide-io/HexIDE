using System;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace HexIDE.Automation;

/// <summary>
/// What Linux and macOS say about the user and the process at the other end of a Unix domain socket, and about a path,
/// for the automation socket (#6843). Linux answers <c>SO_PEERCRED</c> with the peer's PID and UID. macOS answers
/// <c>LOCAL_PEERCRED</c> with the UID and <c>LOCAL_PEERPID</c> with the PID (<c>sys/un.h</c>, read from the macOS SDK on
/// 2026-12-12). <c>getpeereid</c> gives no PID.
/// </summary>
internal static partial class UnixPeer
{
    /// <summary>The peer's process ID, where the platform reports one, and its effective UID.</summary>
    internal readonly record struct Credentials(int? ProcessId, uint UserId);

    /// <summary>A path's file type and owner, read without following a final symbolic link.</summary>
    internal readonly record struct PathStatus(FileKind Kind, uint UserId, uint Permissions);

    internal enum FileKind { Missing, Socket, Directory, SymbolicLink, Other }

    internal static uint EffectiveUserId() => GetEffectiveUserId();

    /// <summary>The peer's credentials, or <see langword="null"/> where the platform won't say.</summary>
    internal static Credentials? Read(Socket socket)
    {
        var fd = (int)socket.SafeHandle.DangerousGetHandle();
        if (OperatingSystem.IsLinux())
        {
            // struct ucred { pid_t pid; uid_t uid; gid_t gid; } at SOL_SOCKET (1), SO_PEERCRED (17).
            var buffer = new byte[12];
            var length = (uint)buffer.Length;
            if (GetSocketOption(fd, 1, 17, buffer, ref length) != 0 || length < 8)
                return null;
            return new Credentials(BitConverter.ToInt32(buffer, 0), BitConverter.ToUInt32(buffer, 4));
        }

        if (OperatingSystem.IsMacOS())
        {
            // struct xucred { u_int cr_version; uid_t cr_uid; short cr_ngroups; gid_t cr_groups[16]; } at SOL_LOCAL (0),
            // LOCAL_PEERCRED (1); pid_t at LOCAL_PEERPID (2).
            var credentials = new byte[76];
            var length = (uint)credentials.Length;
            if (GetSocketOption(fd, 0, 1, credentials, ref length) != 0 || length < 8)
                return null;
            var pid = new byte[4];
            var pidLength = (uint)pid.Length;
            int? processId = GetSocketOption(fd, 0, 2, pid, ref pidLength) == 0 && pidLength == 4
                ? BitConverter.ToInt32(pid, 0)
                : null;
            return new Credentials(processId, BitConverter.ToUInt32(credentials, 4));
        }

        return null;
    }

    /// <summary>The path's status, not following a final symbolic link, or <see langword="null"/> if it can't be read.</summary>
    internal static PathStatus? Status(string path)
    {
        uint mode, uid;
        if (OperatingSystem.IsLinux())
        {
            var buffer = new byte[256];
            // AT_FDCWD, AT_SYMLINK_NOFOLLOW (0x100), STATX_TYPE | STATX_MODE | STATX_UID (0x1 | 0x2 | 0x8).
            if (Statx(-100, path, 0x100, 0x1 | 0x2 | 0x8, buffer) != 0)
                return Marshal.GetLastPInvokeError() == 2 /* ENOENT */ ? new PathStatus(FileKind.Missing, 0, 0) : null;
            uid = BitConverter.ToUInt32(buffer, 20);
            mode = BitConverter.ToUInt16(buffer, 28);
        }
        else if (OperatingSystem.IsMacOS())
        {
            var buffer = new byte[144];
            var result = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? LstatInode64(path, buffer) : Lstat(path, buffer);
            if (result != 0)
                return Marshal.GetLastPInvokeError() == 2 /* ENOENT */ ? new PathStatus(FileKind.Missing, 0, 0) : null;
            mode = BitConverter.ToUInt16(buffer, 4);
            uid = BitConverter.ToUInt32(buffer, 16);
        }
        else
            return null;

        var kind = (mode & 0xF000) switch
        {
            0xC000 => FileKind.Socket,
            0x4000 => FileKind.Directory,
            0xA000 => FileKind.SymbolicLink,
            _ => FileKind.Other,
        };
        return new PathStatus(kind, uid, mode & 0x1FF);
    }

    [LibraryImport("libc", EntryPoint = "geteuid")]
    private static partial uint GetEffectiveUserId();

    [LibraryImport("libc", EntryPoint = "getsockopt", SetLastError = true)]
    private static partial int GetSocketOption(int socket, int level, int option, [Out] byte[] value, ref uint length);

    [LibraryImport("libc", EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Statx(int directory, string path, int flags, uint mask, [Out] byte[] buffer);

    [LibraryImport("libc", EntryPoint = "lstat$INODE64", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int LstatInode64(string path, [Out] byte[] buffer);

    [LibraryImport("libc", EntryPoint = "lstat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Lstat(string path, [Out] byte[] buffer);
}
