using System.Diagnostics;
using System.IO.Enumeration;
using System.Runtime.InteropServices;

namespace HexIDE.IO;

/// <summary>
/// A folder's entries, each with whether it is a folder and whether it is a link, listed without following a link (#7188).
/// On Linux and macOS, .NET's listing asks each link entry's target whether it is a folder. Measured on 2026-12-15 for every
/// managed listing API: listing a folder that held a link to an automounted network path contacted that host. So off
/// Windows the folder is read with <c>readdir</c>, whose entries carry their own type, and a link is asked nothing. An
/// entry whose type the filesystem doesn't report is read through <see cref="LocalPath.OwnAttributes"/>, which reads a link
/// as a link. Windows lists from what <c>FindFirstFile</c> returns, which never follows a link, so the listing there is .NET's.
/// </summary>
/// <remarks>
/// Each entry's type and name sit at fixed offsets in <c>struct dirent</c>, measured on 2026-12-15 with a C probe: 18 and 19
/// with glibc on x64, and at compile time against the aarch64 headers; 20 and 21 on macOS, Apple silicon and Intel alike.
/// Intel macOS needs the <c>$INODE64</c> entry points for that layout. Those are 64-bit processes. In a 32-bit one, glibc's
/// <c>readdir</c> puts them at 10 and 11 (measured the same day), so read at 18 and 19 a link would pass for something else;
/// a 32-bit process, and anywhere the native calls can't be found, lists with .NET, which asks a link's target, as before.
/// </remarks>
internal static partial class FolderEntries
{
    internal readonly record struct Entry(string Path, bool IsDirectory, bool IsLink);

    private const byte UnknownType = 0, DirectoryType = 4, LinkType = 10;
    private static int missingNativeCallLogged;

    /// <summary>The type each native entry reports; for tests, which make every type unknown as some filesystems do.</summary>
    internal static Func<byte, byte> EntryType { get; set; } = type => type;

    /// <summary>
    /// The entries of <paramref name="directory"/>, without <c>.</c> and <c>..</c>, each joined to it as given. Throws as
    /// .NET's listing does: <see cref="DirectoryNotFoundException"/> for a missing folder or one that isn't a folder, and
    /// <see cref="UnauthorizedAccessException"/> when it can't be read. A listing that fails part-way throws rather than
    /// returning what it had, since a short listing would read as a folder with fewer entries.
    /// </summary>
    internal static List<Entry> List(string directory)
    {
        if (Layout(OperatingSystem.IsLinux(), OperatingSystem.IsMacOS(), Environment.Is64BitProcess) is { } layout)
        {
            try { return ListNative(directory, layout.TypeAt, layout.NameAt); }
            catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
            {
                if (Interlocked.Exchange(ref missingNativeCallLogged, 1) == 0)
                    Trace.TraceWarning("Folder listings fall back to .NET's, which reads a link's target: {0}", ex.Message);
            }
        }
        return ListManaged(directory);
    }

    /// <summary>.NET's own listing, with the options <see cref="Directory.EnumerateFileSystemEntries(string)"/> uses.</summary>
    internal static List<Entry> ListManaged(string directory) =>
        new FileSystemEnumerable<Entry>(directory,
            (ref FileSystemEntry entry) => new Entry(entry.ToSpecifiedFullPath(), entry.IsDirectory,
                (entry.Attributes & FileAttributes.ReparsePoint) != 0),
            new EnumerationOptions { MatchType = MatchType.Win32, AttributesToSkip = 0, IgnoreInaccessible = false }).ToList();

    /// <summary>
    /// Where a native entry's type and name sit, or null where they weren't measured and .NET's listing is used: Windows,
    /// and any 32-bit process, whose layout differs (see the remarks).
    /// </summary>
    internal static (int TypeAt, int NameAt)? Layout(bool linux, bool macOS, bool is64BitProcess) =>
        !is64BitProcess ? null : macOS ? (20, 21) : linux ? (18, 19) : null;

    private static List<Entry> ListNative(string directory, int typeAt, int nameAt)
    {
        var intelMac = OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.X64;
        var handle = intelMac ? OpenDirInode64(directory) : OpenDir(directory);
        if (handle == IntPtr.Zero) throw Failure(Marshal.GetLastPInvokeError(), directory);
        try
        {
            var entries = new List<Entry>();
            while (true)
            {
                var entry = intelMac ? ReadDirInode64(handle) : ReadDir(handle);
                if (entry == IntPtr.Zero)
                {
                    // readdir answers NULL both at the end and on an error; only errno, cleared before the call, tells them apart.
                    var error = Marshal.GetLastPInvokeError();
                    if (error != 0) throw Failure(error, directory);
                    return entries;
                }
                var name = Marshal.PtrToStringUTF8(entry + nameAt);
                if (name is null or "." or "..") continue;
                var path = Path.Join(directory, name);
                var type = EntryType(Marshal.ReadByte(entry, typeAt));
                entries.Add(type == UnknownType ? Classified(path) : new Entry(path, type == DirectoryType, type == LinkType));
            }
        }
        finally { CloseDir(handle); }
    }

    // A filesystem that doesn't report types: read the entry's own attributes, as a link first. One that has gone since the
    // listing counts as neither a folder nor a link, as .NET's listing counts it.
    private static Entry Classified(string path)
    {
        try
        {
            var attributes = LocalPath.OwnAttributes(path);
            var link = (attributes & FileAttributes.ReparsePoint) != 0;
            return new Entry(path, !link && (attributes & FileAttributes.Directory) != 0, link);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return new Entry(path, false, false); }
    }

    // The exceptions .NET's listing throws for the same errors, which callers already catch (errno values shared by Linux and macOS).
    private static Exception Failure(int error, string directory) => error switch
    {
        2 /* ENOENT */ or 20 /* ENOTDIR */ => new DirectoryNotFoundException($"Could not find a part of the path '{directory}'."),
        1 /* EPERM */ or 13 /* EACCES */ => new UnauthorizedAccessException($"Access to the path '{directory}' is denied."),
        _ => new IOException($"{Marshal.GetPInvokeErrorMessage(error)} : '{directory}'", error),
    };

    [LibraryImport("libc", EntryPoint = "opendir", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial IntPtr OpenDir(string path);

    [LibraryImport("libc", EntryPoint = "opendir$INODE64", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial IntPtr OpenDirInode64(string path);

    [LibraryImport("libc", EntryPoint = "readdir", SetLastError = true)]
    private static partial IntPtr ReadDir(IntPtr directory);

    [LibraryImport("libc", EntryPoint = "readdir$INODE64", SetLastError = true)]
    private static partial IntPtr ReadDirInode64(IntPtr directory);

    [LibraryImport("libc", EntryPoint = "closedir")]
    private static partial int CloseDir(IntPtr directory);
}
