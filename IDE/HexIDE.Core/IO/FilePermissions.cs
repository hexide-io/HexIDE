using System;
using System.IO;
using Microsoft.Win32.SafeHandles;

namespace HexIDE.IO;

/// <summary>
/// The permissions of the files and folders HexIDE makes on Linux and macOS: a save keeps a file's, but for what the account's
/// umask takes from any new file (#8753). On Windows, where a file takes its folder's rights, nothing here does anything.
/// </summary>
internal static class FilePermissions
{
    private const UnixFileMode All = (UnixFileMode)0b111_111_111;
    private const UnixFileMode Owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>The read, write and execute permissions of the file at <paramref name="path"/>, a link's target's for a link. Null
    /// on Windows, and where there is no file or it doesn't say.</summary>
    public static UnixFileMode? Of(string path)
    {
        if (OperatingSystem.IsWindows())
            return null;
        try { return File.GetUnixFileMode(path) & All; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>As <see cref="Of(string)"/>, for a file that is open.</summary>
    public static UnixFileMode? Of(SafeFileHandle file)
    {
        if (OperatingSystem.IsWindows())
            return null;
        try { return File.GetUnixFileMode(file) & All; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Creates the file at <paramref name="path"/> for writing, made with <paramref name="permissions"/>, or with the account's
    /// defaults for null.
    /// </summary>
    /// <remarks>
    /// The umask takes from them what it takes from any new file, and that stays so. The new file belongs to the account's own
    /// group, whichever the old one belonged to, and that group gets no more than it gets of any new file.
    /// </remarks>
    /// <exception cref="IOException">The file is there already, or can't be made.</exception>
    public static FileStream CreateNew(string path, UnixFileMode? permissions) =>
        OperatingSystem.IsWindows() || permissions is not { } wanted
            ? new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)
            : new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, UnixCreateMode = wanted
            });

    /// <summary>Takes its owner's right to write from the file at <paramref name="path"/>, and changes nothing else. A drive that
    /// keeps no permissions may refuse, and the file is then as it was made.</summary>
    public static void MakeReadOnlyToItsOwner(string path)
    {
        if (OperatingSystem.IsWindows())
            return;
        try { File.SetUnixFileMode(path, File.GetUnixFileMode(path) & ~UnixFileMode.UserWrite); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Creates a folder for what HexIDE keeps for itself, with permissions for this account. One that is there already
    /// stays as it is.</summary>
    public static void CreateOwnFolder(string path)
    {
        if (OperatingSystem.IsWindows())
            Directory.CreateDirectory(path);
        else
            Directory.CreateDirectory(path, Owner);
    }
}
