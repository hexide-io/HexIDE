using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace HexIDE.Runtime.Interpreter;

// Filesystem semantics measured with compiled VB6 EXEs (#1561); see the fidelity oracle.
internal sealed partial class VbFiles
{
    private string[]? listing;
    private int listingIndex;

    private readonly Dictionary<char, string> driveDirectories = new();
    private FileSystemDrive? currentDrive;
    private string? directoryWithoutDrive;

    /// <summary>The run's current folder, initially the project folder or empty for an unsaved project.</summary>
    internal string CurrentDirectory => currentDrive is { } drive ? DirectoryOnDrive(drive) : directoryWithoutDrive ?? ProjectFolder();
    internal char? CurrentDrive => (currentDrive ?? DriveForDirectory(CurrentDirectory))?.Letter;

    internal Func<IReadOnlyList<FileSystemDrive>>? ReadFileSystemDrives { get; set; }
    internal IReadOnlyList<FileSystemDrive> FileSystemDrives => fileSystemDrives ??= ReadFileSystemDrives?.Invoke() ?? FileSystemDrive.Enumerate();
    private IReadOnlyList<FileSystemDrive>? fileSystemDrives;

    internal IReadOnlyList<FileSystemDrive> ReadDrivesAgain()
    {
        fileSystemDrives = null;
        return FileSystemDrives;
    }
    internal Func<string, bool> DirectoryExists { get; set; } = Directory.Exists;

    public string CurDir(string drive = "")
    {
        if (drive.Length == 0 || CurrentDirectory.Length == 0) return FullPath(".");
        var letter = char.ToUpperInvariant(drive[0]);
        if (letter is < 'A' or > 'Z') Fail(VBStandardError.InvalidProcedureCall);
        if (AvailableDrive(letter) is not { } volume)
            throw new VBRunTimeException(VBStandardError.DeviceUnavailable);
        return Path.GetFullPath(".", DirectoryOnDrive(volume));
    }

    public void ChangeDirectory(string path)
    {
        if (path.Length == 0) Fail(VBStandardError.PathNotFound);
        var full = FullPath(path);
        if (!DirectoryExists(full)) Fail(VBStandardError.PathNotFound);

        if (DriveForDirectory(full) is { } drive)
        {
            // An unsaved project without a current drive can start with an absolute ChDir.
            if (CurrentDrive is null || CurrentDrive == drive.Letter)
                currentDrive = drive;
            driveDirectories[drive.Letter] = full;
        }
        else
        {
            currentDrive = null;
            directoryWithoutDrive = full;
        }
    }

    /// <summary>The current folder, and the current drive with it, after an accepted file dialog: the chosen file's, as
    /// Windows' own dialog leaves them (measured, #7870). A folder that isn't there changes nothing.</summary>
    internal void FollowFileDialog(string folder)
    {
        if (!Path.IsPathFullyQualified(folder) || !DirectoryExists(folder))
            return;
        if (DriveForDirectory(folder) is { } drive)
            currentDrive = drive;
        ChangeDirectory(folder);
    }

    internal bool TryChangeDrive(char letter)
    {
        if (AvailableDrive(letter) is not { } drive)
            return false;
        currentDrive = drive;
        return true;
    }

    internal string DirectoryOnDrive(FileSystemDrive drive)
    {
        if (driveDirectories.TryGetValue(drive.Letter, out var directory))
            return directory;
        var projectFolder = ProjectFolder();
        return DriveForDirectory(projectFolder)?.Letter == drive.Letter ? projectFolder : drive.Root;
    }

    private FileSystemDrive? AvailableDrive(char letter) =>
        FindDrive(letter) is { } drive && DirectoryExists(drive.Root) ? drive : null;

    private FileSystemDrive? FindDrive(char letter)
    {
        if (ReadFileSystemDrives is not null)
        {
            var drives = FileSystemDrives;
            var index = FileSystemDrive.IndexOfLetter(drives, letter);
            if (index >= 0)
                return drives[index];
        }
        return OperatingSystem.IsWindows() ? new FileSystemDrive(letter, $"{letter}:\\") : null;
    }

    private FileSystemDrive? DriveForDirectory(string path)
    {
        // An injected drive can use an ordinary folder as its root. Native paths supply their own
        // drive letter without enumerating volumes, which can include disconnected network drives.
        if (ReadFileSystemDrives is not null)
        {
            var drives = FileSystemDrives;
            var index = FileSystemDrive.IndexOfDirectory(drives, path);
            if (index >= 0)
                return drives[index];
        }
        if (OperatingSystem.IsWindows())
        {
            var root = Path.GetPathRoot(path.AsSpan());
            if (root.Length is 3 or 7 && root[^2] == ':' && char.IsAsciiLetter(root[^3]))
            {
                var letter = char.ToUpperInvariant(root[^3]);
                return new FileSystemDrive(letter, $"{letter}:\\");
            }
        }
        return null;
    }

    private static void Fail(VBStandardError error) => throw new VBRunTimeException(error);
    private static void NoWildcards(string path)
    {
        if (path.IndexOfAny(['*', '?']) >= 0) Fail(VBStandardError.BadFileNameOrNumber);
    }

    private string Existing(string path)
    {
        NoWildcards(path);
        if (path.Length == 0) Fail(VBStandardError.FileNotFound);
        var full = FullPath(path);
        if (!File.Exists(full) && !Directory.Exists(full)) Fail(VBStandardError.FileNotFound);
        return full;
    }

    private string ExistingWithName(string path)
    {
        var full = Existing(path);
        // FileLen and FileDateTime accept a folder's name, but a trailing backslash leaves no name (#8005).
        if (path.EndsWith('\\')) Fail(VBStandardError.FileNotFound);
        return full;
    }

    private void CheckOpen(string path, bool inputAllowed)
    {
        if (open.Values.Any(f => SamePath(f.Path, path) && (!inputAllowed || f.Mode != VbFileMode.Input)))
            Fail(VBStandardError.FileAlreadyOpen);
    }

    private static void Access(Action action)
    {
        try { action(); }
        catch (UnauthorizedAccessException) { Fail(VBStandardError.PathFileAccessError); }
        catch (IOException) { Fail(VBStandardError.PathFileAccessError); }
    }

    public void MakeDirectory(string path)
    {
        if (path.Length == 0) Fail(VBStandardError.PathNotFound);
        var full = Path.TrimEndingDirectorySeparator(FullPath(path));
        if (File.Exists(full) || Directory.Exists(full)) Fail(VBStandardError.PathFileAccessError);
        if (!Directory.Exists(Path.GetDirectoryName(full))) Fail(VBStandardError.PathNotFound);
        Access(() => Directory.CreateDirectory(full));
    }

    public void RemoveDirectory(string path)
    {
        if (path.Length == 0 || path.IndexOfAny(['*', '?']) >= 0) Fail(VBStandardError.PathNotFound);
        var full = FullPath(path);
        if (!Directory.Exists(full)) Fail(VBStandardError.PathNotFound);
        Access(() => Directory.Delete(full));
    }

    public int FileLength(string path)
    {
        var full = ExistingWithName(path);
        return Directory.Exists(full) ? 0 : checked((int)new FileInfo(full).Length);
    }

    public DateTime FileDateTime(string path)
    {
        var date = File.GetLastWriteTime(ExistingWithName(path));
        return new DateTime(date.Ticks - date.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Unspecified);
    }

    public int GetAttributes(string path) => (int)File.GetAttributes(Existing(path)) & 55;

    public void SetAttributes(string path, int attributes)
    {
        if ((attributes & ~39) != 0) Fail(VBStandardError.InvalidProcedureCall);
        var full = Existing(path);
        CheckOpen(full, true);
        Access(() => File.SetAttributes(full, (FileAttributes)attributes | (File.GetAttributes(full) & FileAttributes.Directory)));
    }

    public void Copy(string source, string destination)
    {
        var from = Existing(source);
        NoWildcards(destination);
        var to = FullPath(destination);
        CheckOpen(from, true);
        CheckOpen(to, true);
        if (SamePath(from, to)) Fail(VBStandardError.PermissionDenied);
        var sourceIsDirectory = Directory.Exists(from);
        var destinationIsDirectory = Directory.Exists(to);
        if ((sourceIsDirectory && source.EndsWith('\\')) || (destinationIsDirectory && destination.EndsWith('\\')))
            Fail(VBStandardError.PathNotFound);
        if (sourceIsDirectory || destinationIsDirectory) Fail(VBStandardError.PathFileAccessError);
        if (!Directory.Exists(Path.GetDirectoryName(to))) Fail(VBStandardError.PathNotFound);
        if (File.Exists(to) && (File.GetAttributes(to) & (FileAttributes.Hidden | FileAttributes.ReadOnly)) != 0)
            Fail(VBStandardError.PathFileAccessError);
        Access(() =>
        {
            // File.Copy propagates attributes. Write bytes instead: VB6 creates an Archive copy.
            var lastWriteTime = File.GetLastWriteTimeUtc(from);
            File.WriteAllBytes(to, File.ReadAllBytes(from));
            File.SetLastWriteTimeUtc(to, lastWriteTime);
            File.SetAttributes(to, FileAttributes.Archive);
        });
    }

    public void Rename(string source, string destination)
    {
        var from = Existing(source);
        NoWildcards(destination);
        var to = FullPath(destination);
        // #8005 measured a new folder name with a trailing backslash.
        if (destination.EndsWith('\\') && Directory.Exists(from))
        {
            var trimmed = Path.TrimEndingDirectorySeparator(to);
            if (!File.Exists(trimmed) && !Directory.Exists(trimmed))
                to = trimmed;
        }
        CheckOpen(from, false);
        if (string.Equals(from, to, StringComparison.Ordinal)) return;
        if (!Directory.Exists(Path.GetDirectoryName(to))) Fail(VBStandardError.FileNotFound);
        if (!SamePath(from, to) && !CaseOnlyRename(from, to) && (File.Exists(to) || Directory.Exists(to)))
            Fail(VBStandardError.FileAlreadyExists);
        Access(() => { if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to); });
    }

    // A rename that changes only the case of the name, on a file system that ignores case (macOS's by default), where the
    // name asked for "exists" because it is the source itself: no entry in the folder is spelled exactly as asked.
    private static bool CaseOnlyRename(string from, string to)
    {
        if (!string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) return false;
        var name = Path.GetFileName(to);
        return !Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(to)!)
            .Any(entry => string.Equals(Path.GetFileName(entry), name, StringComparison.Ordinal));
    }

    // `?` never matches a dot, so `???.txt` leaves a.b.txt alone (measured, #7971). One before a `*` adds nothing in VB6, where
    // `?*` is every file, so it still matches any character. Neither matches a line feed, which a name can hold off Windows.
    private static bool Matches(string name, string pattern)
    {
        var mask = Regex.Replace(Regex.Escape(pattern == "*.*" ? "*" : pattern), @"(?:\\\?)+(?=\\\*)", run => run.Value.Replace("\\?", "."));
        return Regex.IsMatch(name, "\\A" + mask.Replace("\\*", ".*").Replace("\\?", "[^.\n]") + "\\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private string[] Entries(string pattern, int attributes)
    {
        var full = FullPath(pattern.Length == 0 ? "." + Path.DirectorySeparatorChar : pattern);
        var trailing = Path.EndsInDirectorySeparator(full);
        var parent = trailing ? full : Path.GetDirectoryName(full)!;
        var mask = trailing ? "*" : Path.GetFileName(full);
        if (!Directory.Exists(parent)) return [];
        var found = Directory.EnumerateFileSystemEntries(parent).Where(p => Matches(Path.GetFileName(p), mask)).ToList();
        // Where the file system tells case apart, a name means the entry it spells, when there is one, and not other spellings.
        // A folder counts: `Kill "readme"` beside a folder of that name mustn't go on to delete README.
        if (mask.IndexOfAny(['*', '?']) < 0 && found.Find(p => Path.GetFileName(p) == mask) is { } spelled) found = [spelled];
        var names = found
            .Where(p =>
            {
                var flags = (int)File.GetAttributes(p);
                return (flags & 2) <= (attributes & 2) && (flags & 4) <= (attributes & 4)
                    && ((flags & 16) == 0 || (attributes & 16) != 0);
            }).Select(Path.GetFileName).Cast<string>().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        if ((attributes & 16) != 0)
        {
            if (Matches("..", mask)) names.Insert(0, "..");
            if (Matches(".", mask)) names.Insert(0, ".");
        }
        return names.ToArray();
    }

    public void Kill(string pattern)
    {
        // The path must end in a name (measured, #7956). `Dir "t\"` lists the folder, so a path like that must never reach
        // Entries from here: `Kill App.Path & "\" & sName` with an empty sName would delete the program's own folder's files.
        // Both checks are needed: what the program wrote, and the full path, which loses a last part of only dots and spaces.
        if (pattern[(pattern.LastIndexOfAny(['\\', '/']) + 1)..].Trim().Length == 0) Fail(VBStandardError.FileNotFound);
        var full = FullPath(pattern);
        if (Path.EndsInDirectorySeparator(full)) Fail(VBStandardError.FileNotFound);
        var names = Entries(pattern, 0);
        if (names.Length == 0) Fail(VBStandardError.FileNotFound);
        // A name means one file. Where two differ from it only in case, nothing says which, so neither is deleted.
        if (names.Length > 1 && Path.GetFileName(full).IndexOfAny(['*', '?']) < 0) Fail(VBStandardError.FileNotFound);
        foreach (var name in names)
        {
            var path = Path.Combine(Path.GetDirectoryName(full)!, name);
            CheckOpen(path, false);
            if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0) Fail(VBStandardError.PathFileAccessError);
            Access(() => File.Delete(path));
        }
    }

    public string Dir(string? pattern, int attributes)
    {
        if (attributes < 0 || (attributes & ~63) != 0) Fail(VBStandardError.InvalidProcedureCall);
        if (pattern is not null)
        {
            listing = attributes == 8 ? [] : Entries(pattern, attributes);
            listingIndex = 0;
        }
        else if (listing is null) Fail(VBStandardError.InvalidProcedureCall);
        if (listingIndex < listing!.Length) return listing[listingIndex++];
        listing = null;
        return "";
    }
}
