using System.IO;
using System.IO.Enumeration;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using HexIDE.IO;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

internal sealed class VBDriveListBox : VBComboBox
{
    private readonly VbFiles files;
    private IReadOnlyList<FileSystemDrive> drives;
    private bool readingAgain;

    internal VBDriveListBox(VbFiles files) : base(VBComboStyle.DropdownList)
    {
        this.files = files;
        drives = files.FileSystemDrives;
        ItemsSource = drives.Select(drive => drive.DisplayName).ToArray();
        SelectedIndex = FileSystemDrive.IndexOfLetter(drives, files.CurrentDrive);
        SelectionChanged += (_, _) =>
        {
            if (!readingAgain)
                this.ExecuteSub(TextBoxComponentClass.ChangeEvent);
        };
    }

    /// <summary>
    /// Refresh (measured, #8259): the chosen drive stays chosen, wherever it is in the new list, and nothing is raised. One that has
    /// gone gives way to the program's current drive, with a Change.
    /// </summary>
    internal void ReadAgain()
    {
        var chosen = SelectedIndex < 0 ? (char?)null : drives[SelectedIndex].Letter;
        var now = files.ReadDrivesAgain();
        var index = FileSystemDrive.IndexOfLetter(now, chosen);
        var gone = chosen is not null && index < 0;
        readingAgain = true;
        try
        {
            drives = now;
            ItemsSource = drives.Select(drive => drive.DisplayName).ToArray();
            SelectedIndex = index < 0 ? FileSystemDrive.IndexOfLetter(now, files.CurrentDrive) : index;
        }
        finally
        {
            readingAgain = false;
        }
        if (gone)
            this.ExecuteSub(TextBoxComponentClass.ChangeEvent);
    }

    // A drive before its name, which grows with the font, and rows two pixels higher than a line (measured, #8908).
    private double Scale => CaptionLine.Height(this) / 13;
    private protected override double RowPixels(double line) => line + 2;
    private protected override double TextStart(bool inField) => 3 + Math.Round(19 * Scale);
    private protected override Action<DrawingContext>? Picture => context => DiskPictures.Drive(context, new Point(3, 2), Scale);

    internal string Drive
    {
        get => SelectedIndex < 0 ? "" : drives[SelectedIndex].DisplayName;
        set
        {
            var letter = value.Length == 0 ? '\0' : char.ToUpperInvariant(value[0]);
            var index = FileSystemDrive.IndexOfLetter(drives, letter);
            if (index >= 0)
            {
                SelectedIndex = index;
                return;
            }
            throw new VBRunTimeException(VBStandardError.DeviceUnavailable);
        }
    }
}

internal abstract class VBFileSystemListBox(VbFiles files) : VBListBox
{
    protected VbFiles Files { get; } = files;
    private string? path;

    protected string? CurrentPath => path;
    internal string DirectoryPath => path ?? throw new NotImplementedException(
        "The filesystem list has no current folder until the project is saved or the program sets an absolute folder (#164).");

    protected void StartInCurrentFolder()
    {
        if (Files.CurrentDirectory.Length != 0)
            SetDirectory(Files.CurDir(), notify: false);
    }

    internal void SetDirectory(string value, bool notify = true)
    {
        var resolved = FileSystemDrive.ResolveCurrentDirectory(Files, value);
        if (resolved is null)
        {
            var hostPath = OperatingSystem.IsWindows() ? value : value.Replace('\\', Path.DirectorySeparatorChar);
            if (!Path.IsPathFullyQualified(hostPath) && (path is null || this is VBFileListBox))
                throw new NotImplementedException("This filesystem list's relative Path assignment is not implemented (#164).");
            resolved = Files.FullPath(value, path);
        }
        resolved = Path.TrimEndingDirectorySeparator(resolved);
        if (string.Equals(path, resolved, StringComparison.Ordinal))
            return;
        if (!Directory.Exists(resolved))
            throw new VBRunTimeException(VBStandardError.PathNotFound);

        // Enumerate before changing Path, so a failed assignment leaves the list and selection intact.
        ReadDirectory(resolved);
        SetResolvedDirectory(resolved, notify);
    }

    protected void SetResolvedDirectory(string directory, bool notify = true)
    {
        path = directory;
        if (notify)
            this.ExecuteSub(PathChanged);
    }

    /// <summary>
    /// Refresh (measured, #8259): the list as the disk has it now, with nothing selected, even when nothing has changed. A folder that has
    /// gone gives an empty list and no error, and Path keeps it. Nothing is raised.
    /// </summary>
    internal void ReadAgain()
    {
        var directory = DirectoryPath;
        KeepTopRow(() => ReadDirectory(directory, mayBeGone: true));
    }

    protected abstract EventClass PathChanged { get; }
    protected abstract void ReadDirectory(string directory, bool mayBeGone = false);
    internal virtual int IndexOffset => 0;
    internal int FileSystemListIndex => SelectedIndex - IndexOffset;
    internal int FileSystemListCount => ItemCount - IndexOffset;

    internal void SelectIndex(int index)
    {
        _ = DirectoryPath;
        if (index < -Math.Max(1, IndexOffset) || index >= FileSystemListCount)
            throw new VBRunTimeException(VBStandardError.InvalidPropertyArrayIndex);
        SetListIndexFromCode(index + IndexOffset);
    }

    internal virtual string ReadListItem(int index) =>
        ListMembers.ItemText(this, index);

    // Directory enumeration is immediate, and an I/O failure must not leave a partially replaced list.
    protected static string[] ReadEntries(Func<string[]> enumerate, bool mayBeGone = false)
    {
        try
        {
            return enumerate();
        }
        catch (DirectoryNotFoundException) when (mayBeGone)
        {
            return [];
        }
        catch (DirectoryNotFoundException)
        {
            throw new VBRunTimeException(VBStandardError.PathNotFound);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new NotImplementedException("Reading an inaccessible folder in a filesystem list is not implemented (#164).", ex);
        }
    }
}

internal sealed class VBDirListBox : VBFileSystemListBox
{
    private string[] paths = [];
    private int ancestorCount;

    internal VBDirListBox(VbFiles files) : base(files)
    {
        StartInCurrentFolder();
    }

    // VB6 draws the rows itself, a disabled list's as well, and doesn't turn them grey (measured, #8908). Each is two pixels higher than a line.
    private protected override bool IsGreyWhenDisabled => false;
    private protected override double RowPixels(double line) => line + 2;

    // Everything grows with the font, and a folder inside another is 3 pixels further right, beside a line of 13.
    private double Scale => CaptionLine.Height(this) / 13;
    private double Indent(object? row) => 3 + Math.Round(Scale * 3 * ((row as FolderRow)?.Depth ?? 0));
    private protected override double TextStart(object? row) => Indent(row) + Math.Floor(Scale * DiskPictures.Width) + 2;

    private protected override void DrawPicture(DrawingContext context, object? row, double height)
    {
        if (row is FolderRow folder)
            DiskPictures.Folder(context, new Point(Indent(row), 1), Scale, folder.IsOpen);
    }

    // A row's name is what automation and type-to-find read, not the record's own text.
    private sealed record FolderRow(string Name, int Depth, bool IsOpen)
    {
        public override string ToString() => Name;
    }

    protected override EventClass PathChanged => TextBoxComponentClass.ChangeEvent;
    internal override int IndexOffset => ancestorCount;

    protected override void ReadDirectory(string directory, bool mayBeGone = false)
    {
        var ancestors = new List<string>();
        for (string? folder = directory; folder is not null; folder = Path.GetDirectoryName(folder))
            ancestors.Add(folder);
        ancestors.Reverse();
        var children = ReadEntries(() => new DirectoryInfo(directory).EnumerateDirectories()
            .Where(folder => (folder.Attributes & FileAttributes.Hidden) == 0)
            // A sorted ListBox's order, Windows' word sort, as VB6 lists folders (measured, #164).
            .OrderBy(folder => folder.Name, ListMembers.SortedOrder)
            .Select(folder => Path.Join(directory, folder.Name)).ToArray(), mayBeGone);
        paths = [.. ancestors, .. children];
        ancestorCount = ancestors.Count;
        ItemsSource = paths.Select((folder, index) => new FolderRow(
            index == 0 ? folder : Path.GetFileName(folder), Math.Min(index, ancestorCount), index < ancestorCount)).ToArray();
        SelectFromCode(ancestorCount - 1);
    }

    internal override string ReadListItem(int index) =>
        index >= -ancestorCount && index < FileSystemListCount ? paths[index + ancestorCount] : "";

    internal void OpenFolder(int index)
    {
        if (index >= 0 && index < paths.Length)
            SetDirectory(paths[index]);
    }
}

internal sealed class VBFileListBox : VBFileSystemListBox
{
    internal string Pattern { get; private set; }
    internal bool Hidden { get; private set; }
    internal bool SystemFiles { get; private set; }
    // With Archive and Normal enabled, the probe still listed r.txt after ReadOnly = False (#164).
    internal bool ReadOnlyFiles { get; set; }
    internal string FileName => ListMembers.ItemText(this, SelectedIndex);
    private protected override bool HasOuterLine => true;

    internal VBFileListBox(VbFiles files, ComponentInstance instance) : base(files)
    {
        if (instance.GetPropertyOrDefault(VBProperties.MultiSelectProperty) != VBMultiSelect.None)
            throw Unimplemented("MultiSelect");
        if (!instance.GetPropertyOrDefault(FileListBoxProperties.ArchiveProperty))
            throw Unimplemented("Archive = False");
        if (!instance.GetPropertyOrDefault(FileListBoxProperties.NormalProperty))
            throw Unimplemented("Normal = False");
        Pattern = instance.GetPropertyOrDefault(FileListBoxProperties.PatternProperty) ?? "*.*";
        Hidden = instance.GetPropertyOrDefault(FileListBoxProperties.HiddenProperty);
        SystemFiles = instance.GetPropertyOrDefault(FileListBoxProperties.SystemProperty);
        ReadOnlyFiles = instance.GetPropertyOrDefault(FileListBoxProperties.ReadOnlyProperty);
        StartInCurrentFolder();
    }

    internal static NotImplementedException Unimplemented(string member) =>
        new($"FileListBox.{member} is not implemented (#164).");

    protected override EventClass PathChanged => FileListBoxComponentClass.PathChangeEvent;

    protected override void ReadDirectory(string directory, bool mayBeGone = false) =>
        ReplaceNames(ReadNames(directory, Pattern, Hidden, SystemFiles, mayBeGone));

    internal void SetPattern(string value)
    {
        value = value.TrimEnd(' ');
        if (value.Length == 0)
            return;
        CheckPattern(value);
        if (value == Pattern)
            return;
        ChangePattern(value, ReadNames(DirectoryPath, value, Hidden, SystemFiles));
    }

    private static void CheckPattern(string pattern)
    {
        if (pattern.Length >= 260 || pattern.IndexOfAny(['/', '\\', ':']) >= 0
            || pattern.EndsWith(';') || pattern.Contains(";;", StringComparison.Ordinal))
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
    }

    private void ChangePattern(string value, string[] names)
    {
        Pattern = value;
        ReplaceNames(names);
        this.ExecuteSub(FileListBoxComponentClass.PatternChangeEvent);
    }

    internal void SetFileName(string value)
    {
        var nul = value.IndexOf('\0');
        if (nul >= 0)
            value = value[..nul];
        value = value.TrimEnd(' ');
        if (value.Length == 0)
            return;

        // Absolute paths returned by the host (for example App.Path) use its native separator.
        var windows = OperatingSystem.IsWindows();
        if (value.Length >= 260 || (windows || !value.StartsWith('/')) && value.Contains('/'))
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        var hostPath = windows ? value : value.Replace('\\', Path.DirectorySeparatorChar);
        var root = Path.GetPathRoot(hostPath) ?? "";
        hostPath = root + hostPath[root.Length..].TrimEnd(Path.DirectorySeparatorChar);
        var name = Path.GetFileName(hostPath);
        CheckPattern(name);
        // Any of these makes the last part a filter, a `;` in the folder's name included, unless it names a folder itself (measured).
        var isPattern = value.IndexOfAny(['*', '?', ';']) >= 0;
        // Leave trailing dots and device names to their existing filter behavior (#8002).
        var filterOnly = name is not ("" or "." or "..") && (name.EndsWith('.') || !ConfinedPath.IsFileName(name));

        var folder = hostPath[..^name.Length];
        var drive = windows && root.Length >= 2 && root[1] == ':' && char.IsAsciiLetter(root[0]) ? root[..2] : null;
        // Same-drive relative names use the list's Path. Other drives use the program's drive directories.
        if (drive is not null && root.Length == 2
            && CurrentPath?.StartsWith(drive, StringComparison.OrdinalIgnoreCase) == true)
            folder = folder[2..];
        var relativeTo = Path.IsPathFullyQualified(folder) || drive is not null ? CurrentPath : DirectoryPath;
        var directory = Path.TrimEndingDirectorySeparator(Files.FullPath(folder.Length == 0 ? "." : folder, relativeTo));
        var target = name is "." or ".." ? Files.FullPath(name, directory) : Path.Join(directory, name);
        // #8002 measured refusal at 255 letters in a 26-character folder. The exact FileName limit is unmeasured.
        if (target.Length >= 260)
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);

        if (drive is not null && !Directory.Exists(drive + "\\"))
            throw new VBRunTimeException(VBStandardError.DeviceUnavailable);
        if (!Directory.Exists(directory))
            throw new VBRunTimeException(VBStandardError.PathNotFound);
        if (!filterOnly && (name.Length == 0 || name.IndexOfAny(['*', '?']) < 0 && Directory.Exists(target)))
        {
            ApplyFileName(target, Pattern, selectFile: false);
            return;
        }
        if (!isPattern && !filterOnly && !File.Exists(target) && (windows || ReadEntries(() => Directory.EnumerateFiles(directory)
                .Where(file => Path.GetFileName(file).Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray()).Length == 0))
            throw new VBRunTimeException(VBStandardError.FileNotFound);
        ApplyFileName(directory, name, selectFile: !isPattern);
    }

    // The folder, the filter, the list and the selection are all in place before PathChange runs, and a file that its handler adds isn't
    // listed. Where only the filter changes, the file is selected after PatternChange (measured, #8002). Neither raises Click (#164).
    private void ApplyFileName(string directory, string pattern, bool selectFile)
    {
        var filters = pattern != Pattern;
        if (directory != CurrentPath)
        {
            var names = ReadNames(directory, pattern, Hidden, SystemFiles);
            Pattern = pattern;
            SetResolvedDirectory(directory, notify: false);
            ReplaceNames(names);
            if (selectFile)
                SelectName(pattern);
            var chosen = selectFile && filters && SelectedIndex >= 0;
            this.ExecuteSub(PathChanged);
            if (filters)
                this.ExecuteSub(FileListBoxComponentClass.PatternChangeEvent);
            if (chosen)
                this.ExecuteSub(ComponentBaseClass.DblClickEvent);
            return;
        }
        if (filters)
            ChangePattern(pattern, ReadNames(directory, pattern, Hidden, SystemFiles));
        if (selectFile)
            SelectName(pattern);
        // A file that's there is chosen as with a double click, once the filter has said that it changed (measured, #9119).
        if (filters && selectFile && SelectedIndex >= 0)
            this.ExecuteSub(ComponentBaseClass.DblClickEvent);
    }

    private void SelectName(string name) =>
        SelectFromCode(Array.FindIndex((string[])ItemsSource!, listed => listed.Equals(name, StringComparison.OrdinalIgnoreCase)));

    internal void SetAttributes(bool hidden, bool system)
    {
        if (hidden == Hidden && system == SystemFiles)
            return;
        var names = ReadNames(DirectoryPath, Pattern, hidden, system);
        Hidden = hidden;
        SystemFiles = system;
        ReplaceNames(names);
    }

    private void ReplaceNames(string[] names)
    {
        ItemsSource = names;
        SelectFromCode(-1);
    }

    private static string[] ReadNames(string directory, string pattern, bool hidden, bool system, bool mayBeGone = false)
    {
        var excluded = (hidden ? 0 : FileAttributes.Hidden) | (system ? 0 : FileAttributes.System);
        var masks = pattern.StartsWith(';') ? pattern[1..] : pattern;
        var expressions = masks.Split(';').Select(FileSystemName.TranslateWin32Expression).ToArray();
        return ReadEntries(() => new DirectoryInfo(directory).EnumerateFiles()
            .Where(file => (file.Attributes & excluded) == 0
                && expressions.Any(expression => FileSystemName.MatchesWin32Expression(expression, file.Name)))
            // A sorted ListBox's order, as the DirListBox's (measured, #164).
            .OrderBy(file => file.Name, ListMembers.SortedOrder)
            .Select(file => file.Name).ToArray(), mayBeGone);
    }
}
