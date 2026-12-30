using System;
using System.IO;

namespace HexIDE.IO;

/// <summary>
/// The permissions of the files and folders HexIDE makes. A save keeps a file's: on Linux and macOS but for what the account's umask
/// takes from any new file (#8753), and on Windows those that aren't its folder's.
/// </summary>
internal static partial class FilePermissions
{
    /// <summary>What a file allows whom: its mode on Linux and macOS, and its access list on Windows. Null where there's no file or it
    /// doesn't say.</summary>
    public readonly record struct Kept(UnixFileMode? Mode, byte[]? Rights);

    private const UnixFileMode All = (UnixFileMode)0b111_111_111;
    private const UnixFileMode Owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>The permissions of the file at <paramref name="path"/>, a link's target's for a link.</summary>
    public static Kept Of(string path)
    {
        if (OperatingSystem.IsWindows())
            return new(null, RightsOf(path));
        try { return new(File.GetUnixFileMode(path) & All, null); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return default; }
    }

    /// <summary>As <see cref="Of(string)"/>, for a file that is open.</summary>
    public static Kept Of(FileStream file)
    {
        if (OperatingSystem.IsWindows())
            return new(null, RightsOf(file));
        try { return new(File.GetUnixFileMode(file.SafeFileHandle) & All, null); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return default; }
    }

    /// <summary>
    /// Creates the file at <paramref name="path"/> for writing, made with <paramref name="permissions"/>, or with the account's
    /// defaults for null.
    /// </summary>
    /// <remarks>
    /// The umask takes from them what it takes from any new file, and that stays so. The new file belongs to the account's own
    /// group, whichever the old one belonged to, and that group gets no more than it gets of any new file. On Windows a file whose
    /// rights are all its folder's is made as any other.
    /// </remarks>
    /// <exception cref="IOException">The file is there already, or can't be made.</exception>
    public static FileStream CreateNew(string path, Kept permissions) => CreateNew(path, permissions, out _);

    /// <summary>As <see cref="CreateNew(string, Kept)"/>. <paramref name="given"/> is the access list the file was made with, for
    /// <see cref="Change"/> and <see cref="Move"/>, or null where it was made as any other.</summary>
    public static FileStream CreateNew(string path, Kept permissions, out byte[]? given)
    {
        given = null;
        if (OperatingSystem.IsWindows() && permissions.Rights is { } rights && CreateWith(path, rights) is { } stream)
        {
            given = rights;
            return stream;
        }
        return OperatingSystem.IsWindows() || permissions.Mode is not { } wanted
            ? new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)
            : new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, UnixCreateMode = wanted
            });
    }

    /// <summary>Runs <paramref name="change"/> on a file that HexIDE has made, also where the rights it was made with keep its own user
    /// from writing to it. Nobody else gets any right to it meanwhile.</summary>
    public static void Change(string path, byte[]? given, Action<string> change)
    {
        if (given is not null && OperatingSystem.IsWindows())
            ChangeClosed(path, given, change);
        else
            change(path);
    }

    /// <summary>Puts a file that HexIDE has made in another one's place, also where the rights it was made with keep its own user from
    /// moving it.</summary>
    public static void Move(string from, string to, byte[]? given)
    {
        if (given is null || !OperatingSystem.IsWindows())
        {
            File.Move(from, to, overwrite: true);
            return;
        }
        var complete = !NamesTheOwner(given);
        try { File.Move(from, to, overwrite: true); }
        // Not found: File.Move asks for its attributes first, which neither the file nor its folder may show. Refused may be about the
        // other file, as while another program holds it for a moment. Then this one's rights are left alone, and it's tried once more.
        catch (Exception e) when (e is UnauthorizedAccessException or FileNotFoundException)
        {
            if (!MayMove(from))
            {
                if (!OpenToThisUserAlone(from))
                    throw;
                complete = false;
            }
            File.Move(from, to, overwrite: true);
        }
        if (!complete)
            GiveBack(to, given);
    }

    /// <summary>Deletes a file that HexIDE has made, also where the rights it was made with keep its own user from it.</summary>
    public static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows() && RightsOf(path) is { } rights && HasItsOwn(rights)
            && OpenToThisUserAlone(path))
        {
            File.Delete(path);
        }
    }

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
    /// stays as it is. On Windows it takes its parent's rights: these are in the user's own folders, which are closed to others.</summary>
    public static void CreateOwnFolder(string path)
    {
        if (OperatingSystem.IsWindows())
            Directory.CreateDirectory(path);
        else
            Directory.CreateDirectory(path, Owner);
    }
}
