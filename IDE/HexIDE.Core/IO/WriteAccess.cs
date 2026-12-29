using System;
using System.Runtime.InteropServices;

namespace HexIDE.IO;

/// <summary>
/// Whether a file of the user's may be written to, asked before a save replaces it.
/// </summary>
/// <remarks>
/// A save writes a new file and puts it in the old one's place. Windows refuses that for a read-only file. Linux and macOS ask only
/// whether the folder may be written to, so a file that its owner had closed, or that a source control keeps read-only until it's
/// checked out, was written over without a word (#8758).
/// </remarks>
internal static partial class WriteAccess
{
    private const int ToWrite = 2;                                              // W_OK
    private const int NotPermitted = 1, Denied = 13, ReadOnlyFileSystem = 30;   // EPERM, EACCES and EROFS, the same on both

    /// <summary>
    /// Refuses a file at <paramref name="path"/> that this account may not write to, as Windows does by itself. A file that isn't
    /// there passes. Nothing is opened: a pipe would block, and whoever watches the file would hear of a write.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">The file is there and may not be written to.</exception>
    public static void ThrowIfDenied(string path)
    {
        if (OperatingSystem.IsWindows() || access(path, ToWrite) == 0)
            return;
        if (Marshal.GetLastPInvokeError() is NotPermitted or Denied or ReadOnlyFileSystem)
            throw new UnauthorizedAccessException($"Access to the path '{path}' is denied.");
    }

    [LibraryImport("libc", EntryPoint = "access", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int access(string path, int mode);
}
