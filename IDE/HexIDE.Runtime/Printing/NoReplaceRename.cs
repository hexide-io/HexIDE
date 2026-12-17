using System;
using System.IO;
using System.Runtime.InteropServices;

namespace HexIDE.Runtime.Printing;

/// <summary>
/// Gives a file a new name in the same folder without ever replacing what has that name already, a link included
/// (#7107, the Printer design's decision 2). There's no plain-rename fallback. Without overwrite, .NET 10's
/// <see cref="File.Move(string, string, bool)"/> on Linux and macOS checks with <c>lstat</c> that the name is free and
/// then calls <c>rename</c>, which replaces whatever a link made between the two put there (FileSystem.Unix.cs,
/// release/10.0, read 2026-12-17).
/// Where the folder's filesystem offers no rename that refuses an existing name, <see cref="TryMove"/> throws
/// <see cref="NoReplaceRenameUnavailableException"/>.
/// </summary>
internal static partial class NoReplaceRename
{
    private const int AtCurrentDirectory = -100;     // AT_FDCWD
    private const uint RenameNoReplace = 1;          // RENAME_NOREPLACE, Linux
    private const uint RenameExclusive = 0x4;        // RENAME_EXCL, macOS
    private const int AlreadyExists = 17;            // EEXIST, Linux and macOS alike

    /// <summary>True when the file has the new name; false when the name was already taken, and nothing changed.</summary>
    internal static bool TryMove(string source, string destination)
    {
        if (OperatingSystem.IsWindows())
            return TryMoveOnWindows(source, destination);
        if (OperatingSystem.IsLinux() && TryRenameAt2(source, destination) is { } renamed)
            return renamed;
        if (OperatingSystem.IsMacOS() && TryRenamexNp(source, destination) is { } moved)
            return moved;
        return TryLinkThenUnlink(source, destination);
    }

    // A move without MOVEFILE_REPLACE_EXISTING fails on any name already there, a link or junction included.
    private static bool TryMoveOnWindows(string source, string destination)
    {
        try
        {
            File.Move(source, destination, overwrite: false);
            return true;
        }
        catch (IOException ex) when (ex.HResult is unchecked((int)0x800700B7) or unchecked((int)0x80070050))
        {
            // ERROR_ALREADY_EXISTS, ERROR_FILE_EXISTS.
            return false;
        }
    }

    // Null when this kernel or filesystem has no renameat2 flags, so the next way is tried.
    private static bool? TryRenameAt2(string source, string destination)
    {
        try
        {
            if (RenameAt2(AtCurrentDirectory, source, AtCurrentDirectory, destination, RenameNoReplace) == 0)
                return true;
        }
        catch (EntryPointNotFoundException)
        {
            return null;
        }
        return Marshal.GetLastPInvokeError() switch
        {
            AlreadyExists => false,
            22 or 38 or 95 => null, // EINVAL, ENOSYS, EOPNOTSUPP: the filesystem or kernel lacks RENAME_NOREPLACE.
            var errno => throw Failed("renameat2", errno, destination),
        };
    }

    private static bool? TryRenamexNp(string source, string destination)
    {
        try
        {
            if (RenamexNp(source, destination, RenameExclusive) == 0)
                return true;
        }
        catch (EntryPointNotFoundException)
        {
            return null;
        }
        return Marshal.GetLastPInvokeError() switch
        {
            AlreadyExists => false,
            22 or 45 or 102 => null, // EINVAL, ENOTSUP, EOPNOTSUPP: the filesystem lacks RENAME_EXCL.
            var errno => throw Failed("renamex_np", errno, destination),
        };
    }

    // link refuses an existing name and doesn't follow a link there. The source is then unlinked.
    private static bool TryLinkThenUnlink(string source, string destination)
    {
        if (Link(source, destination) != 0)
            return Marshal.GetLastPInvokeError() switch
            {
                AlreadyExists => false,
                // EPERM, EXDEV, EMLINK, EOPNOTSUPP (Linux), ENOTSUP and EOPNOTSUPP (macOS): no hard links here.
                1 or 18 or 31 or 95 or 45 or 102 => throw new NoReplaceRenameUnavailableException(destination),
                var errno => throw Failed("link", errno, destination),
            };
        if (Unlink(source) != 0)
            throw Failed("unlink", Marshal.GetLastPInvokeError(), source);
        return true;
    }

    private static IOException Failed(string call, int errno, string path) =>
        new($"{call} failed with errno {errno} for '{path}'");

    [LibraryImport("libc", EntryPoint = "renameat2", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RenameAt2(int fromDirectory, string from, int toDirectory, string to, uint flags);

    [LibraryImport("libc", EntryPoint = "renamex_np", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int RenamexNp(string from, string to, uint flags);

    [LibraryImport("libc", EntryPoint = "link", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Link(string existing, string created);

    [LibraryImport("libc", EntryPoint = "unlink", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Unlink(string path);
}

/// <summary>The folder's filesystem offers no rename that refuses an existing name, so nothing was renamed.</summary>
internal sealed class NoReplaceRenameUnavailableException(string path)
    : IOException($"No rename that refuses an existing name is available for '{path}'");
