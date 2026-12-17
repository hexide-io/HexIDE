using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HexIDE.Printing;

/// <summary>Which file a handle or path is: the volume and file index on Windows, the device and inode elsewhere.</summary>
internal readonly record struct FileIdentity(ulong Device, ulong Node);

/// <summary>
/// The printed-documents folder, fixed for a run (#7107, the Printer design's decision 3, step 2), and the files in it
/// opened without following a link (steps 3 to 5).
/// <list type="bullet">
/// <item>On Windows the folder is held open without delete sharing, so it can't be renamed or replaced by a link while
/// it's held. A file is opened with <c>FILE_FLAG_OPEN_REPARSE_POINT</c>, and its handle is held with read sharing only,
/// so nothing can write, rename, delete or replace it.</item>
/// <item>On Linux and macOS the folder is held as a descriptor, and a file is opened with <c>openat</c> and
/// <c>O_NOFOLLOW</c> relative to it. A descriptor can't stop a rename, so <see cref="Verify"/> compares identities
/// again.</item>
/// </list>
/// Anything the platform calls can't establish is refused, never assumed: a missing native call, an unknown
/// architecture's open flags, or a status that doesn't report the fields this needs.
/// </summary>
/// <remarks>
/// The flags and offsets were read on 2026-12-17: with Python's <c>os</c> module on Linux x64 (glibc) and macOS arm64, from
/// the aarch64 kernel headers for Linux arm64, and with a C probe for <c>struct statx</c> (Linux x64) and for macOS's
/// <c>struct stat</c> (arm64, and x86_64 under Rosetta, whose 64-bit-inode layout is the same through the <c>$INODE64</c>
/// entry points).
/// </remarks>
internal sealed partial class PinnedFolder : IDisposable
{
    private readonly SafeFileHandle handle;
    private readonly FileIdentity identity;

    private PinnedFolder(string path, SafeFileHandle handle, FileIdentity identity)
    {
        FullPath = path;
        this.handle = handle;
        this.identity = identity;
    }

    /// <summary>The folder's absolute path, as given. A document's path is this joined with its name.</summary>
    internal string FullPath { get; }

    /// <summary>
    /// Creates <paramref name="folder"/> if it's missing and holds it. The IDE pins at a run's first <c>EndDoc</c>, so a
    /// run that never prints makes and holds nothing (the supervisor, 2026-12-17).
    /// </summary>
    /// <param name="refuseLink">For the default folder: a folder that is a link is refused. A symbolic link, junction or
    /// other name-surrogate reparse point is a link; a cloud placeholder or any other reparse point is the folder itself.</param>
    /// <param name="expected">The folder's identity when the run started, from <see cref="Identify"/>: a folder that isn't
    /// that folder now is refused.</param>
    /// <exception cref="PrintedDocumentsFolderException">The folder can't be made, is a refused link, isn't the folder it
    /// was, or can't be held.</exception>
    internal static PinnedFolder Pin(string folder, bool refuseLink, FileIdentity? expected = null)
    {
        var path = Path.GetFullPath(folder);
        try
        {
            if (refuseLink && IsLinkAt(path))
                throw new PrintedDocumentsFolderException($"The printed-documents folder '{path}' is a link");
            Directory.CreateDirectory(path);
            var pinned = OperatingSystem.IsWindows() ? PinOnWindows(path, refuseLink) : PinElsewhere(path, refuseLink);
            if (expected is { } identity && pinned.identity != identity)
            {
                pinned.Dispose();
                throw new PrintedDocumentsFolderException(
                    $"The printed-documents folder '{path}' isn't the folder it was when the run started");
            }
            return pinned;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException
                                       or EntryPointNotFoundException or DllNotFoundException
                                   && ex is not PrintedDocumentsFolderException)
        {
            throw new PrintedDocumentsFolderException($"The printed-documents folder '{path}' can't be held: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Whether the entry at <paramref name="path"/> is a link, read without following it: on Windows a name-surrogate
    /// reparse point (see <see cref="IsLink(SafeFileHandle, uint)"/>), elsewhere a symbolic link. False if nothing is there.
    /// </summary>
    internal static bool IsLinkAt(string path)
    {
        if (!OperatingSystem.IsWindows())
            return new FileInfo(path).LinkTarget is not null;
        using var entry = CreateFile(path, ReadAttributes, ShareRead | ShareWrite | ShareDelete, IntPtr.Zero, OpenExisting,
            BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        if (entry.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            return error is 2 or 3 /* not found */ ? false : throw new IOException(Marshal.GetPInvokeErrorMessage(error));
        }
        return IsLink(entry, Information(entry).FileAttributes);
    }

    /// <summary>
    /// Pins a folder the person chose in Options, given its identity at the run's start. One that existed then is used as
    /// they chose it, a link included, but must still be that folder. One that didn't exist then must not be a link now,
    /// as the default folder mustn't, since the running program could have put one there.
    /// </summary>
    internal static PinnedFolder PinChosen(string folder, FileIdentity? atStart) =>
        Pin(folder, refuseLink: atStart is null, expected: atStart);

    /// <summary>
    /// The identity of the folder at <paramref name="folder"/>, following links, or null if nothing is there. Recorded at
    /// a run's start for a folder chosen in Options: it reads, and makes and holds nothing.
    /// </summary>
    /// <exception cref="PrintedDocumentsFolderException">Something is there, but its identity can't be read.</exception>
    internal static FileIdentity? Identify(string folder)
    {
        var path = Path.GetFullPath(folder);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var entry = CreateFile(path, ReadAttributes, ShareRead | ShareWrite | ShareDelete, IntPtr.Zero,
                    OpenExisting, BackupSemantics, IntPtr.Zero);
                if (!entry.IsInvalid)
                    return IdentityOf(Information(entry));
                var error = Marshal.GetLastPInvokeError();
                return error is 2 or 3 /* not found */ ? null : throw new IOException(Marshal.GetPInvokeErrorMessage(error));
            }
            return PathStatus(path)?.Identity
                ?? (Path.Exists(path) ? throw new IOException("its status reports no identity") : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EntryPointNotFoundException
                                       or DllNotFoundException)
        {
            throw new PrintedDocumentsFolderException($"The printed-documents folder '{path}' can't be read: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Opens <paramref name="name"/> in the folder without following a link, and refuses it unless it's a regular file
    /// with one link whose parent is this folder. On Windows the returned handle holds the file; elsewhere it's null.
    /// </summary>
    /// <returns>The file's identity and handle, or the reason it's refused.</returns>
    internal (FileIdentity Identity, SafeFileHandle? Held, string? Refusal) OpenDocument(string name) =>
        OperatingSystem.IsWindows() ? OpenOnWindows(name) : OpenElsewhere(name);

    /// <summary>
    /// Whether <paramref name="name"/> is still the file accepted as <paramref name="document"/>, in this folder, at its
    /// path. On Windows the held handles guarantee it. Elsewhere the name is opened again relative to the held folder,
    /// and the folder's path is checked to be the held folder. A window remains between this and the handler opening
    /// the path (decision 3, step 5).
    /// </summary>
    internal string? Verify(string name, FileIdentity document)
    {
        if (OperatingSystem.IsWindows())
            return null;
        var (current, _, refusal) = OpenElsewhere(name);
        if (refusal is not null)
            return refusal;
        if (current != document)
            return "it was replaced after it was printed";
        return PathStatus(FullPath) is { Type: DirectoryType } folder && folder.Identity == identity
            ? null : "the printed-documents folder's path no longer leads to the folder held for the run";
    }

    public void Dispose() => handle.Dispose();

    // ---- Windows ----

    private const uint GenericRead = 0x80000000, ReadAttributes = 0x80, ShareRead = 1, ShareWrite = 2, ShareDelete = 4;
    private const uint OpenExisting = 3, BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    private const uint DirectoryAttribute = 0x10, ReparsePointAttribute = 0x400, NameSurrogate = 0x20000000;

    /// <summary>
    /// Whether an entry opened with <c>FILE_FLAG_OPEN_REPARSE_POINT</c> is a link: a reparse point whose tag is a name
    /// surrogate, such as a symbolic link or a junction, which names another place. A cloud placeholder, a deduplicated or
    /// compressed file, or any other reparse point holds the entry's own content, and is the file or folder itself (the
    /// supervisor, 2026-12-17: a OneDrive-synced Documents folder would otherwise refuse every document).
    /// </summary>
    private static bool IsLink(SafeFileHandle entry, uint attributes)
    {
        if ((attributes & ReparsePointAttribute) == 0)
            return false;
        return GetFileInformationByHandleEx(entry, 9 /* FileAttributeTagInfo */, out var tag, 8)
            ? (tag.ReparseTag & NameSurrogate) != 0
            : throw new IOException(Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError()));
    }

    private static PinnedFolder PinOnWindows(string path, bool refuseLink)
    {
        // Write sharing lets the writer create and rename files inside; no delete sharing, so the folder can't be renamed.
        var folder = CreateFile(path, GenericRead, ShareRead | ShareWrite, IntPtr.Zero, OpenExisting,
            BackupSemantics | (refuseLink ? OpenReparsePoint : 0), IntPtr.Zero);
        if (folder.IsInvalid)
            throw new IOException(Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError()));
        try
        {
            var info = Information(folder);
            if (IsLink(folder, info.FileAttributes))
                throw new PrintedDocumentsFolderException($"The printed-documents folder '{path}' is a link");
            if ((info.FileAttributes & DirectoryAttribute) == 0)
                throw new PrintedDocumentsFolderException($"The printed-documents folder '{path}' isn't a folder");
            return new PinnedFolder(path, folder, IdentityOf(info));
        }
        catch
        {
            folder.Dispose();
            throw;
        }
    }

    private (FileIdentity, SafeFileHandle?, string?) OpenOnWindows(string name)
    {
        // Read sharing only, and read access rather than attributes alone, which takes no part in sharing: while this is
        // held nothing can write, rename, delete or replace the file.
        var path = Path.Join(FullPath, name);
        var file = CreateFile(path, GenericRead, ShareRead, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero);
        if (file.IsInvalid)
        {
            // A folder can't be opened as a file without backup semantics, which this doesn't ask for: access is denied.
            var error = Marshal.GetLastPInvokeError();
            return (default, null, error == 5 /* ERROR_ACCESS_DENIED */ && Directory.Exists(path)
                ? "it's a folder" : Marshal.GetPInvokeErrorMessage(error));
        }
        try
        {
            var info = Information(file);
            var refusal = IsLink(file, info.FileAttributes) ? "it's a link"
                : (info.FileAttributes & DirectoryAttribute) != 0 ? "it's a folder"
                : info.NumberOfLinks != 1 ? $"it has {info.NumberOfLinks} links"
                // The held folder's path read now, not at the start: a folder renamed above it would leave a new folder
                // where the old path pointed, which a path recorded at the start would still match.
                : !string.Equals(Path.GetDirectoryName(FinalPath(file)), FinalPath(handle), StringComparison.OrdinalIgnoreCase)
                    ? "it isn't in the printed-documents folder held for the run"
                : null;
            if (refusal is null)
                return (IdentityOf(info), file, null);
            file.Dispose();
            return (default, null, refusal);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    private static ByHandleFileInformation Information(SafeFileHandle file) =>
        GetFileInformationByHandle(file, out var info)
            ? info : throw new IOException(Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError()));

    private static FileIdentity IdentityOf(ByHandleFileInformation info) =>
        new(info.VolumeSerialNumber, (ulong)info.FileIndexHigh << 32 | info.FileIndexLow);

    private static string FinalPath(SafeFileHandle file)
    {
        var buffer = new char[1024];
        while (true)
        {
            var length = GetFinalPathNameByHandle(file, buffer, (uint)buffer.Length, 0);
            if (length == 0)
                throw new IOException(Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError()));
            if (length < buffer.Length)
                return new string(buffer, 0, (int)length);
            buffer = new char[length];
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AttributeTagInfo
    {
        public uint Attributes;
        public uint ReparseTag;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public uint CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh, FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh, FileIndexLow;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition,
        uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandle", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandle(SafeFileHandle file, out ByHandleFileInformation information);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle file, int informationClass,
        out AttributeTagInfo information, uint size);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", StringMarshalling = StringMarshalling.Utf16,
        SetLastError = true)]
    private static partial uint GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] buffer, uint length, uint flags);

    // ---- Linux and macOS ----

    private const int DirectoryType = 0x4000, RegularType = 0x8000, TypeMask = 0xF000;
    private const int NoEntry = 2, NotADirectory = 20;

    private readonly record struct Status(FileIdentity Identity, int Type, uint Links);

    /// <summary>
    /// The open flags for this platform, or null where they weren't read: they differ between Linux's architectures, and a
    /// wrong value would silently drop <c>O_NOFOLLOW</c>.
    /// </summary>
    internal static (int Directory, int NoFollow, int CloseOnExec, int NonBlocking)? FlagsFor(bool linux, bool macOS,
        Architecture architecture) =>
        macOS ? (0x100000, 0x100, 0x1000000, 0x4)
        : !linux ? null
        : architecture is Architecture.X64 ? (0x10000, 0x20000, 0x80000, 0x800)
        : architecture is Architecture.Arm64 ? (0x4000, 0x8000, 0x80000, 0x800)
        : null;

    private static (int Directory, int NoFollow, int CloseOnExec, int NonBlocking) Flags =>
        FlagsFor(OperatingSystem.IsLinux(), OperatingSystem.IsMacOS(), RuntimeInformation.ProcessArchitecture)
            ?? throw new PlatformNotSupportedException("The printed-documents folder can't be held on this platform");

    private static int LinkLoop => OperatingSystem.IsMacOS() ? 62 : 40;

    private static PinnedFolder PinElsewhere(string path, bool refuseLink)
    {
        var flags = Flags;
        var descriptor = Open(path, flags.Directory | flags.CloseOnExec | (refuseLink ? flags.NoFollow : 0));
        if (descriptor < 0)
        {
            var error = Marshal.GetLastPInvokeError();
            throw error == LinkLoop || error == NotADirectory && new DirectoryInfo(path).LinkTarget is not null
                ? new PrintedDocumentsFolderException($"The printed-documents folder '{path}' is a link")
                : new IOException(Marshal.GetPInvokeErrorMessage(error));
        }
        var folder = new SafeFileHandle(descriptor, ownsHandle: true);
        try
        {
            var status = DescriptorStatus(folder)
                ?? throw new IOException($"The printed-documents folder '{path}' reports no identity");
            if (status.Type != DirectoryType)
                throw new PrintedDocumentsFolderException($"The printed-documents folder '{path}' isn't a folder");
            return new PinnedFolder(path, folder, status.Identity);
        }
        catch
        {
            folder.Dispose();
            throw;
        }
    }

    private (FileIdentity, SafeFileHandle?, string?) OpenElsewhere(string name)
    {
        var flags = Flags;
        int descriptor;
        var added = false;
        try
        {
            handle.DangerousAddRef(ref added);
            // O_NONBLOCK, so a FIFO given a document's name can't block the open.
            descriptor = OpenAt((int)handle.DangerousGetHandle(), name, flags.NoFollow | flags.CloseOnExec | flags.NonBlocking);
        }
        finally
        {
            if (added)
                handle.DangerousRelease();
        }
        if (descriptor < 0)
        {
            var error = Marshal.GetLastPInvokeError();
            return (default, null, error == LinkLoop ? "it's a link"
                : error == NoEntry ? "there's no such file in the printed-documents folder"
                : Marshal.GetPInvokeErrorMessage(error));
        }
        using var file = new SafeFileHandle(descriptor, ownsHandle: true);
        if (DescriptorStatus(file) is not { } status)
            return (default, null, "its status reports no identity");
        if (status.Type != RegularType)
            return (default, null, "it isn't a regular file");
        return status.Links == 1 ? (status.Identity, null, null) : (default, null, $"it has {status.Links} links");
    }

    private static Status? DescriptorStatus(SafeFileHandle file)
    {
        var added = false;
        try
        {
            file.DangerousAddRef(ref added);
            var descriptor = (int)file.DangerousGetHandle();
            if (OperatingSystem.IsLinux())
            {
                var buffer = new byte[256];
                return Statx(descriptor, "", 0x1000 /* AT_EMPTY_PATH */, 0x7FF /* STATX_BASIC_STATS */, buffer) == 0
                    ? FromStatx(buffer) : null;
            }
            var stat = new byte[144];
            var result = RuntimeInformation.ProcessArchitecture == Architecture.X64
                ? FStatInode64(descriptor, stat) : FStat(descriptor, stat);
            return result == 0 ? FromStat(stat) : null;
        }
        finally
        {
            if (added)
                file.DangerousRelease();
        }
    }

    // Follows links: the folder's path, as the handler will open it, must still lead to the held folder.
    private static Status? PathStatus(string path)
    {
        if (OperatingSystem.IsLinux())
        {
            var buffer = new byte[256];
            return Statx(-100 /* AT_FDCWD */, path, 0, 0x7FF, buffer) == 0 ? FromStatx(buffer) : null;
        }
        var stat = new byte[144];
        var result = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? StatInode64(path, stat) : Stat(path, stat);
        return result == 0 ? FromStat(stat) : null;
    }

    // struct statx: stx_mask at 0, stx_nlink at 16, stx_mode at 28, stx_ino at 32, stx_dev_major and _minor at 136 and 140.
    private static Status? FromStatx(byte[] buffer)
    {
        const uint type = 0x1, links = 0x4, node = 0x100;
        if ((BitConverter.ToUInt32(buffer, 0) & (type | links | node)) != (type | links | node))
            return null;
        var device = (ulong)BitConverter.ToUInt32(buffer, 136) << 32 | BitConverter.ToUInt32(buffer, 140);
        return new Status(new FileIdentity(device, BitConverter.ToUInt64(buffer, 32)),
            BitConverter.ToUInt16(buffer, 28) & TypeMask, BitConverter.ToUInt32(buffer, 16));
    }

    // macOS's struct stat with 64-bit inodes: st_dev at 0 (32 bits), st_mode at 4, st_nlink at 6, st_ino at 8.
    private static Status FromStat(byte[] buffer) =>
        new(new FileIdentity(BitConverter.ToUInt32(buffer, 0), BitConverter.ToUInt64(buffer, 8)),
            BitConverter.ToUInt16(buffer, 4) & TypeMask, BitConverter.ToUInt16(buffer, 6));

    [LibraryImport("libc", EntryPoint = "open", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int Open(string path, int flags);

    [LibraryImport("libc", EntryPoint = "openat", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int OpenAt(int directory, string path, int flags);

    [LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int Statx(int directory, string path, int flags, uint mask, [Out] byte[] buffer);

    [LibraryImport("libc", EntryPoint = "fstat", SetLastError = true)]
    private static partial int FStat(int descriptor, [Out] byte[] buffer);

    [LibraryImport("libc", EntryPoint = "fstat$INODE64", SetLastError = true)]
    private static partial int FStatInode64(int descriptor, [Out] byte[] buffer);

    [LibraryImport("libc", EntryPoint = "stat", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int Stat(string path, [Out] byte[] buffer);

    [LibraryImport("libc", EntryPoint = "stat$INODE64", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int StatInode64(string path, [Out] byte[] buffer);
}

/// <summary>The printed-documents folder can't be used: it can't be made or held, or it's a refused link.</summary>
internal sealed class PrintedDocumentsFolderException(string message, Exception? inner = null) : IOException(message, inner);
