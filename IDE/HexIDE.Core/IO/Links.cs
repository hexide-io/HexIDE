using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HexIDE.IO;

/// <summary>
/// What a link is, for every check that refuses to follow one (#7107). On Windows a link is a reparse point whose tag is a
/// name surrogate, such as a symbolic link or a junction, which names another place. A cloud placeholder, a deduplicated or
/// compressed file, or any other reparse point holds the entry's own content, and is the file or folder itself: refusing
/// those would refuse a Documents folder that OneDrive syncs (the supervisor, 2026-12-17). Elsewhere a link is a symbolic
/// link.
/// </summary>
/// <remarks>
/// Public so that a check in a provider asks the same question as the IDE's, rather than keeping a copy that could drift
/// from it. It reads only what any caller could read about the path for itself.
/// </remarks>
public static partial class Links
{
    /// <summary>
    /// Whether the entry at <paramref name="path"/> is a link, read without following it. False if nothing is there.
    /// </summary>
    /// <remarks>
    /// The path is made absolute, and a separator at its end is ignored: off Windows a name ending in one names what a link
    /// leads to, and reading it walks through the link (#7189; measured 2026-12-17, such a name read as no link).
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or not a valid path.</exception>
    /// <exception cref="IOException">Something is there, but it can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Something is there, but reading it isn't permitted.</exception>
    public static bool IsLink(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!OperatingSystem.IsWindows())
            return new FileInfo(path).LinkTarget is not null;
        using var entry = CreateFile(Extended(path), ReadAttributes, ShareRead | ShareWrite | ShareDelete, IntPtr.Zero, OpenExisting,
            BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        if (entry.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            return error is 2 or 3 /* not found */ ? false : throw new IOException(Marshal.GetPInvokeErrorMessage(error));
        }
        return IsLink(entry);
    }

    /// <summary>
    /// Whether a listed entry is a link, asking nothing of what it leads to (#7804). Windows' listing marks other entries the
    /// same way, such as a cloud placeholder, so there a marked one is asked about itself.
    /// </summary>
    internal static bool IsLink(FolderEntries.Entry entry) => entry.IsLink && (!OperatingSystem.IsWindows() || IsLink(entry.Path));

    /// <summary>
    /// Whether an entry is a link, on Windows. Opened with <c>FILE_FLAG_OPEN_REPARSE_POINT</c>, the handle is the entry
    /// itself; opened without, it is what a link leads to, which is never one.
    /// </summary>
    internal static bool IsLink(SafeFileHandle entry) =>
        GetFileInformationByHandleEx(entry, 9 /* FileAttributeTagInfo */, out var tag, 8)
            ? (tag.Attributes & ReparsePointAttribute) != 0 && (tag.ReparseTag & NameSurrogate) != 0
            : throw new IOException(Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError()));

    // Windows says a path of 260 characters or more isn't there, unless it's spelled this way (measured 2026-12-23). .NET spells one
    // so itself when it opens a file, so a link there would be followed after this had found nothing.
    private static string Extended(string path) =>
        path.Length < 260 || path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal) ? path
            : path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..]
            : @"\\?\" + path;

    private const uint ReadAttributes = 0x80, ShareRead = 1, ShareWrite = 2, ShareDelete = 4, OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    private const uint ReparsePointAttribute = 0x400, NameSurrogate = 0x20000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct AttributeTagInfo
    {
        public uint Attributes;
        public uint ReparseTag;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition,
        uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle file, int informationClass,
        out AttributeTagInfo information, uint size);
}
