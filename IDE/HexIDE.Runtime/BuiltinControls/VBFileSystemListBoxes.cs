using System.IO;
using System.IO.Enumeration;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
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
        path = resolved;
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
        ItemTemplate = new FuncDataTemplate<FolderRow>((row, _) => row is null ? null :
            new TextBlock { Text = row.Name, Margin = new Thickness(row.Depth * 12, 0, 0, 0) });
        StartInCurrentFolder();
    }

    // A row's name is what automation and type-to-find read, not the record's own text.
    private sealed record FolderRow(string Name, int Depth)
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
            index == 0 ? folder : Path.GetFileName(folder), Math.Min(index, ancestorCount))).ToArray();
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

    internal void SetPattern(string value, string? selectName = null)
    {
        var changed = !string.Equals(value, Pattern, StringComparison.Ordinal);
        if (changed)
        {
            var names = ReadNames(DirectoryPath, value, Hidden, SystemFiles);
            Pattern = value;
            ReplaceNames(names);
        }
        if (selectName is not null)
        {
            // FileName filters the list and selects an exact match, without a Click (#164).
            _ = DirectoryPath;
            var names = (string[])ItemsSource!;
            SelectFromCode(Array.FindIndex(names, name => name.Equals(selectName, StringComparison.OrdinalIgnoreCase)));
        }
        if (changed)
            this.ExecuteSub(FileListBoxComponentClass.PatternChangeEvent);
    }

    internal void SetFileName(string value)
    {
        var colon = OperatingSystem.IsWindows() && value.Length > 1 && value[1] == ':' ? 1 : -1;
        var separator = value.LastIndexOfAny(['\\', '/']);
        var split = Math.Max(colon, separator);
        if (split >= 0)
            SetDirectory(value[..(split + 1)]);
        var name = value[(split + 1)..];
        SetPattern(name, name.IndexOfAny(['*', '?', ';']) < 0 ? name : null);
    }

    internal void RequireFileName(string name)
    {
        if (!File.Exists(Files.FullPath(name, DirectoryPath)))
            throw new VBRunTimeException(VBStandardError.FileNotFound);
    }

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
        var expressions = pattern.Split(';').Select(FileSystemName.TranslateWin32Expression).ToArray();
        return ReadEntries(() => new DirectoryInfo(directory).EnumerateFiles()
            .Where(file => (file.Attributes & excluded) == 0
                && expressions.Any(expression => FileSystemName.MatchesWin32Expression(expression, file.Name)))
            // A sorted ListBox's order, as the DirListBox's (measured, #164).
            .OrderBy(file => file.Name, ListMembers.SortedOrder)
            .Select(file => file.Name).ToArray(), mayBeGone);
    }
}
