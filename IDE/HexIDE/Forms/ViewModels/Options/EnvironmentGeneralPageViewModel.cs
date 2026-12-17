using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Debugging;

namespace HexIDE.Forms.ViewModels.Options;

/// <summary>Environment &#8594; General: IDE startup behaviour.</summary>
public partial class EnvironmentGeneralPageViewModel : ObservableObject, IOptionsPage
{
    private readonly ISettingsService _settings;
    private readonly IWindowManager? _windows;
    private readonly ILocalizationService? _localization;

    public EnvironmentGeneralPageViewModel(ISettingsService settings, IWindowManager? windows = null,
        ILocalizationService? localization = null)
    {
        _settings = settings;
        _windows = windows;
        _localization = localization;
        LoadFromSettings();
    }

    public string Title => "General";

    [ObservableProperty] private bool _promptForProjectOnStartup;
    [ObservableProperty] [property: SecurityGrant(true)] private bool _startAutomation;
    [ObservableProperty] private bool _rDCoreWin64OnlySetOnWindows;
    [ObservableProperty] private bool _reloadFilesChangedOutsideIde;

    /// <summary>The folder a running program's printed documents are saved in, or null for Printouts in Documents (#7107).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesDefaultPrintedDocumentsFolder))]
    private string? _printedDocumentsFolder;

    /// <summary>Why the folder last picked wasn't taken, or null.</summary>
    [ObservableProperty] private string? _printedDocumentsFolderRefusal;

    public bool UsesDefaultPrintedDocumentsFolder => PrintedDocumentsFolder is null;

    // A folder the picker returns is taken only if it's on this computer's own drives, asked of its path alone, so the
    // page itself never contacts another computer. Whether it's in HexIDE's profile folder is asked where a document is
    // written, not here (#7107, task 3.6b).
    [RelayCommand]
    private async Task BrowsePrintedDocumentsFolder()
    {
        if (_windows is null) return;
        var folder = await _windows.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Text("Str.Options.Environment.PrintedDocuments.PickerTitle"),
            AllowMultiple = false,
        });
        if (folder is null) return;
        if (!System.IO.Path.IsPathFullyQualified(folder) || !HexIDE.IO.LocalPath.IsLocal(folder))
        {
            PrintedDocumentsFolderRefusal = string.Format(Text("Str.Options.Environment.PrintedDocuments.NotLocal"), folder);
            return;
        }
        PrintedDocumentsFolder = folder;
        PrintedDocumentsFolderRefusal = null;
    }

    [RelayCommand]
    private void UseDefaultPrintedDocumentsFolder()
    {
        PrintedDocumentsFolder = null;
        PrintedDocumentsFolderRefusal = null;
    }

    private string Text(string key) => _localization?.GetString(key) ?? key;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBreakOnAllErrors), nameof(IsBreakInClassModule), nameof(IsBreakOnUnhandledErrors))]
    private ErrorTrapping _errorTrapping;

    public bool IsBreakOnAllErrors
    {
        get => ErrorTrapping == ErrorTrapping.BreakOnAllErrors;
        set { if (value) ErrorTrapping = ErrorTrapping.BreakOnAllErrors; }
    }

    public bool IsBreakInClassModule
    {
        get => ErrorTrapping == ErrorTrapping.BreakInClassModule;
        set { if (value) ErrorTrapping = ErrorTrapping.BreakInClassModule; }
    }

    public bool IsBreakOnUnhandledErrors
    {
        get => ErrorTrapping == ErrorTrapping.BreakOnUnhandledErrors;
        set { if (value) ErrorTrapping = ErrorTrapping.BreakOnUnhandledErrors; }
    }

    public void LoadFromSettings()
    {
        RDCoreWin64OnlySetOnWindows = _settings.RDCoreWin64OnlySetOnWindows;
        PromptForProjectOnStartup = _settings.PromptForProjectOnStartup;
        StartAutomation = _settings.StartAutomation;
        ReloadFilesChangedOutsideIde = _settings.ReloadFilesChangedOutsideIde;
        ErrorTrapping = _settings.ErrorTrapping;
        // Blank is the default, as the setting itself stores it.
        PrintedDocumentsFolder = string.IsNullOrWhiteSpace(_settings.PrintedDocumentsFolder) ? null : _settings.PrintedDocumentsFolder;
        PrintedDocumentsFolderRefusal = null;
    }

    public void SaveToSettings()
    {
        _settings.RDCoreWin64OnlySetOnWindows = RDCoreWin64OnlySetOnWindows;
        _settings.PromptForProjectOnStartup = PromptForProjectOnStartup;
        _settings.StartAutomation = StartAutomation;
        _settings.ReloadFilesChangedOutsideIde = ReloadFilesChangedOutsideIde;
        _settings.ErrorTrapping = ErrorTrapping;
        _settings.PrintedDocumentsFolder = PrintedDocumentsFolder;
    }

    public void RestoreDefaults()
    {
        RDCoreWin64OnlySetOnWindows = SettingsDefaults.RDCoreWin64OnlySetOnWindows;
        PromptForProjectOnStartup = SettingsDefaults.PromptForProjectOnStartup;
        StartAutomation = SettingsDefaults.StartAutomation;
        ReloadFilesChangedOutsideIde = SettingsDefaults.ReloadFilesChangedOutsideIde;
        ErrorTrapping = SettingsDefaults.ErrorTrapping;
        PrintedDocumentsFolder = SettingsDefaults.PrintedDocumentsFolder;
        PrintedDocumentsFolderRefusal = null;
    }
}
