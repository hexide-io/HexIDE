using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using HexIDE.Utils;
using HexIDE.Localization;
using PropertyChanged.SourceGenerator;

namespace HexIDE.Forms.ViewModels;

public partial class FileBrowserViewModel : ObservableObject
{
    private readonly Stack<string> _backStack = new();
    private bool _hasBeenShown;

    [Notify] private string currentDirectory;
    [Notify] private string fileName = "";
    [Notify] private int selectedFilterIndex;
    [Notify] private FileSystemEntryViewModel? selectedEntry;

    public ObservableCollection<FileSystemEntryViewModel> Entries { get; } = new();

    private readonly ILocalizationService localization;
    [Notify] private string[] fileTypeFilters = [];

    // The files the registered project types read (#3411 slice 10b), as whoever shows the browser says, or the
    // containers' until it does.
    private string[] _projectPatterns = [];
    private static readonly string[] s_allPatterns = ["*.*"];

    /// <summary>The project files the first filter offers: those the registered project types read.</summary>
    public void OfferProjects(IReadOnlyList<string> patterns)
    {
        _projectPatterns = [.. patterns];
        FileTypeFilters =
        [
            $"{localization.GetString("Str.Office.ProjectFiles")} ({string.Join(", ", _projectPatterns)})",
            $"{localization.GetString("Str.Office.AllFiles")} (*.*)"
        ];
        // Not while the constructor sets the first patterns, before it has a folder to list.
        if (_hasBeenShown)
            RefreshEntries();
    }

    public DelegateCommand NavigateUpCommand { get; }
    public DelegateCommand NavigateBackCommand { get; }

    public FileBrowserViewModel(ILocalizationService localization)
        : this(localization, GetStartDirectory())
    {
    }

    internal FileBrowserViewModel(ILocalizationService localization, string startDirectory)
    {
        this.localization = localization;
        OfferProjects(HexIDE.Projects.ArchiveProjectService.FilePatterns);
        currentDirectory = startDirectory;

        NavigateUpCommand = new DelegateCommand(NavigateUp, () =>
        {
            var parent = Directory.GetParent(CurrentDirectory);
            return parent != null;
        });
        NavigateBackCommand = new DelegateCommand(NavigateBack, () => _backStack.Count > 0);
    }

    private static string GetStartDirectory()
    {
        // Start in Documents or user profile
        var startDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrEmpty(startDir))
            startDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return startDir;
    }

    public void Show()
    {
        if (_hasBeenShown)
            return;

        _hasBeenShown = true;
        RefreshEntries();
    }

    public void NavigateToDirectory(string path)
    {
        if (!Directory.Exists(path))
            return;

        _backStack.Push(CurrentDirectory);
        CurrentDirectory = Path.GetFullPath(path);
        RefreshEntries();
        NavigateUpCommand.RaiseCanExecutedChanged();
        NavigateBackCommand.RaiseCanExecutedChanged();
    }

    private void NavigateUp()
    {
        var parent = Directory.GetParent(CurrentDirectory);
        if (parent == null)
            return;

        _backStack.Push(CurrentDirectory);
        CurrentDirectory = parent.FullName;
        RefreshEntries();
        NavigateUpCommand.RaiseCanExecutedChanged();
        NavigateBackCommand.RaiseCanExecutedChanged();
    }

    private void NavigateBack()
    {
        if (_backStack.Count == 0)
            return;

        CurrentDirectory = _backStack.Pop();
        RefreshEntries();
        NavigateUpCommand.RaiseCanExecutedChanged();
        NavigateBackCommand.RaiseCanExecutedChanged();
    }

    private void OnSelectedFilterIndexChanged()
    {
        if (_hasBeenShown)
            RefreshEntries();
    }

    private void OnSelectedEntryChanged()
    {
        if (SelectedEntry != null && !SelectedEntry.IsDirectory)
            FileName = SelectedEntry.Name;
    }

    private string[] GetActivePatterns()
    {
        return SelectedFilterIndex == 0 ? _projectPatterns : s_allPatterns;
    }

    private void RefreshEntries()
    {
        Entries.Clear();

        if (!Directory.Exists(CurrentDirectory))
            return;

        try
        {
            // Directories first, sorted alphabetically
            var dirs = new DirectoryInfo(CurrentDirectory).GetDirectories()
                .Where(d => (d.Attributes & FileAttributes.Hidden) == 0)
                .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase);

            foreach (var dir in dirs)
                Entries.Add(new FileSystemEntryViewModel(dir.Name, dir.FullName, true));

            // Files matching the current filter
            var patterns = GetActivePatterns();
            var files = new List<FileInfo>();
            foreach (var pattern in patterns)
            {
                files.AddRange(new DirectoryInfo(CurrentDirectory).GetFiles(pattern)
                    .Where(f => (f.Attributes & FileAttributes.Hidden) == 0));
            }

            foreach (var file in files.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
                Entries.Add(new FileSystemEntryViewModel(file.Name, file.FullName, false));
        }
        catch (UnauthorizedAccessException)
        {
            // Silently skip directories we can't read
        }
        catch (IOException)
        {
            // Silently skip IO errors
        }
    }

    /// <summary>Goes to the folder that the file name box names, and empties the box. False where it names none.</summary>
    public bool ShowTypedFolder()
    {
        if (TypedName is not { Length: > 0 } typed || Path.Combine(CurrentDirectory, typed) is not { } folder || !Directory.Exists(folder))
            return false;
        NavigateToDirectory(folder);
        FileName = "";
        return true;
    }

    /// <summary>
    /// Resolves the full path of the file the user has selected/typed.
    /// Returns null if the file doesn't exist.
    /// </summary>
    public string? ResolveSelectedFile()
    {
        if (TypedName is not { Length: > 0 } typed)
            return null;

        // An absolute path is used as it is.
        var path = Path.Combine(CurrentDirectory, typed);
        return File.Exists(path) ? Path.GetFullPath(path) : null;
    }

    // Windows' "Copy as path" puts quotation marks around a path (#8593).
    private string TypedName => FileName.Trim() is ['"', .. var quoted, '"'] ? quoted.Trim() : FileName.Trim();
}

public class FileSystemEntryViewModel : ObservableObject
{
    public string Name { get; }
    public string FullPath { get; }
    public bool IsDirectory { get; }

    public FileSystemEntryViewModel(string name, string fullPath, bool isDirectory)
    {
        Name = name;
        FullPath = fullPath;
        IsDirectory = isDirectory;
    }
}
