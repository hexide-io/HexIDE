using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using Serilog;
using HexIDE.Profiles;
using HexIDE.Runtime.Debugging;

namespace HexIDE.IDE;

/// <summary>
/// Persists IDE settings to <c>%AppData%/HexIDE/settings.json</c>.
/// Uses CommunityToolkit.Mvvm for <see cref="System.ComponentModel.INotifyPropertyChanged"/>.
/// </summary>
public partial class SettingsService : ObservableObject, ISettingsService
{
    private readonly string _filePath;
    private readonly bool _recoveryMode = Static.IsRecoveryMode;
    private readonly HashSet<string> _changedProperties = new();
    private bool _loading;
    private bool _hasSavedTheme;
    private bool _hasSavedKeymap;
    internal bool HasExplicitKeymapChoice => _hasSavedKeymap || _changedProperties.Contains("activeKeymap");
    internal bool HasExplicitThemeChoice => _hasSavedTheme || _changedProperties.Contains("activeTheme");
    internal void RecordExplicitThemeChoice() => _changedProperties.Add("activeTheme");
    private readonly ProfilePayload? _profileDefaults;
    private static readonly JsonSerializerOptions s_jsonOptions = new() { WriteIndented = true };

    private readonly object _settingsGate = new();
    private const string KeymapMigrationNoticesKey = "keymapMigrationNotices";
    private readonly HashSet<string> _keymapMigrationNotices = new(StringComparer.Ordinal);
    private Dictionary<string, JsonElement> _languageServerSettings = new(StringComparer.Ordinal);

    internal bool HasKeymapMigrationNotice(string id)
    {
        lock (_settingsGate) return _keymapMigrationNotices.Contains(id);
    }

    internal void RecordKeymapMigrationNotices(IEnumerable<string> ids)
    {
        lock (_settingsGate)
        {
            _keymapMigrationNotices.UnionWith(ids);
            MarkChangedAndSave(KeymapMigrationNoticesKey);
        }
    }

    public bool HasLanguageServerSettings(string id)
    {
        lock (_settingsGate) return _languageServerSettings.ContainsKey(id);
    }

    public JsonElement? GetLanguageServerSettings(string id)
    {
        lock (_settingsGate)
        {
            return _languageServerSettings.TryGetValue(id, out var settings) ? settings.Clone() : null;
        }
    }

    public ProfileServerSettings? GetProfileLanguageServerSettings(string id, IReadOnlyCollection<string> named) =>
        _profileDefaults is { } defaults && defaults.Content.TryGetProperty("languageServerSettings", out var servers)
        && servers.TryGetProperty(id, out var supplied) && supplied.ValueKind == JsonValueKind.Object
            ? ProfileServerSettings.Take(supplied, named) : null;

    // An add-in may write from any thread. The gate covers the dictionary and the save; the change is raised after it is
    // released, so no handler runs while it is held.
    public void SetLanguageServerSettings(string id, JsonElement settings)
    {
        if (settings.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Language server settings must be a JSON object.", nameof(settings));
        lock (_settingsGate)
        {
            _languageServerSettings[id] = settings.Clone();
            MarkChangedAndSave(nameof(SettingsData.LanguageServerSettings));
        }
        RaiseLanguageServerSettingsChanged();
    }

    public void RemoveLanguageServerSettings(string id)
    {
        lock (_settingsGate)
        {
            if (!_languageServerSettings.Remove(id)) return;
            MarkChangedAndSave(nameof(SettingsData.LanguageServerSettings));
        }
        RaiseLanguageServerSettingsChanged();
    }

    private void MarkChangedAndSave(string name)
    {
        if (!_loading) _changedProperties.Add(JsonNamingPolicy.CamelCase.ConvertName(name));
        SaveCore();
    }

    private void RaiseLanguageServerSettingsChanged() =>
        base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(SettingsData.LanguageServerSettings)));

    // Defaults derive from SettingsDefaults (the single source of truth).

    // ── Editor defaults ─────────────────────────────────────────
    private bool _requireVariableDeclaration = SettingsDefaults.RequireVariableDeclaration;
    private bool _autoListMembers = SettingsDefaults.AutoListMembers;
    private bool _listMembersAsYouType = SettingsDefaults.ListMembersAsYouType;
    private bool _linkedEditing = SettingsDefaults.LinkedEditing;
    private bool _autoQuickInfo = SettingsDefaults.AutoQuickInfo;
    private bool _autoIndent = SettingsDefaults.AutoIndent;
    private string _editorFontFamily = SettingsDefaults.EditorFontFamily;
    private double _editorFontSize = SettingsDefaults.EditorFontSize;
    private int _tabWidth = SettingsDefaults.TabWidth;
    private Dictionary<string, Dictionary<string, EditorTokenColors>> _editorColorOverrides = new();
    private bool _formatOnSave = SettingsDefaults.FormatOnSave;

    // ── General defaults ────────────────────────────────────────
    private bool _showGrid = SettingsDefaults.ShowGrid;
    private int _gridWidth = SettingsDefaults.GridWidth;
    private int _gridHeight = SettingsDefaults.GridHeight;
    private bool _alignToGrid = SettingsDefaults.AlignToGrid;

    // ── Environment defaults ────────────────────────────────────
    private bool _promptForProjectOnStartup = SettingsDefaults.PromptForProjectOnStartup;
    private bool _startAutomation = SettingsDefaults.StartAutomation;
    private string _activeTheme = SettingsDefaults.ActiveTheme;
    private string _activeLook = SettingsDefaults.ActiveLook;
    private string _activeKeymap = SettingsDefaults.ActiveKeymap;
    private string _activeLanguage = SettingsDefaults.ActiveLanguage;
    private bool _loadUnsignedAddins = SettingsDefaults.LoadUnsignedAddins;
    private Dictionary<string, string> _serverChatTools = new(StringComparer.Ordinal);
    private bool _reloadFilesChangedOutsideIde = SettingsDefaults.ReloadFilesChangedOutsideIde;
    private ErrorTrapping _errorTrapping = SettingsDefaults.ErrorTrapping;

    private string? _revocationListUrl = SettingsDefaults.RevocationListUrl;
    private string? _printedDocumentsFolder = SettingsDefaults.PrintedDocumentsFolder;

    // ── Window state default ────────────────────────────────────
    private WindowData _window = WindowData.Default;

    // ── Toolbar visibility defaults ─────────────────────────────
    private bool _isStandardToolbarVisible = SettingsDefaults.IsStandardToolbarVisible;
    private bool _isEditToolbarVisible = SettingsDefaults.IsEditToolbarVisible;
    private bool _isDebugToolbarVisible = SettingsDefaults.IsDebugToolbarVisible;
    private bool _isFormEditorToolbarVisible = SettingsDefaults.IsFormEditorToolbarVisible;

    // ── Editor extras defaults ──────────────────────────────────
    private bool _rdcoreWin64OnlySetOnWindows = SettingsDefaults.RDCoreWin64OnlySetOnWindows;
    private bool _showInlayHints = SettingsDefaults.ShowInlayHints;
    private bool _showInlineValues = SettingsDefaults.ShowInlineValues;
    private bool _showCodeLenses = SettingsDefaults.ShowCodeLenses;
    private bool _showQuickFixBulb = SettingsDefaults.ShowQuickFixBulb;
    private bool _showIndentGuides = SettingsDefaults.ShowIndentGuides;
    private bool _isMinimapVisible = SettingsDefaults.IsMinimapVisible;
    private bool _colorBracketsByDepth = SettingsDefaults.ColorBracketsByDepth;
    private bool _isStickyScrollEnabled = SettingsDefaults.IsStickyScrollEnabled;
    private int _stickyScrollDepth = SettingsDefaults.StickyScrollDepth;

    // ── Editor properties ───────────────────────────────────────

    public Dictionary<string, Dictionary<string, EditorTokenColors>> EditorColorOverrides
    {
        get => CopyEditorColors(_editorColorOverrides);
        set => SetProperty(ref _editorColorOverrides, CopyEditorColors(value));
    }

    private static Dictionary<string, Dictionary<string, EditorTokenColors>> CopyEditorColors(
        Dictionary<string, Dictionary<string, EditorTokenColors>>? source)
    {
        var copy = new Dictionary<string, Dictionary<string, EditorTokenColors>>(StringComparer.OrdinalIgnoreCase);
        if (source is not null)
            foreach (var (theme, tokens) in source)
                if (tokens is not null)
                    copy[theme] = new Dictionary<string, EditorTokenColors>(tokens, StringComparer.Ordinal);
        return copy;
    }

    public void ResetEditorColors(string theme, string? token = null)
    {
        var colors = EditorColorOverrides;
        if (token is null)
            colors.Remove(theme);
        else if (colors.TryGetValue(theme, out var tokens))
        {
            tokens.Remove(token);
            if (tokens.Count == 0) colors.Remove(theme);
        }
        EditorColorOverrides = colors;
    }

    public bool RequireVariableDeclaration
    {
        get => _requireVariableDeclaration;
        set => SetProperty(ref _requireVariableDeclaration, value);
    }

    public bool AutoListMembers
    {
        get => _autoListMembers;
        set => SetProperty(ref _autoListMembers, value);
    }

    public bool ListMembersAsYouType
    {
        get => _listMembersAsYouType;
        set => SetProperty(ref _listMembersAsYouType, value);
    }

    public bool LinkedEditing
    {
        get => _linkedEditing;
        set => SetProperty(ref _linkedEditing, value);
    }

    public bool AutoQuickInfo
    {
        get => _autoQuickInfo;
        set => SetProperty(ref _autoQuickInfo, value);
    }

    public bool AutoIndent
    {
        get => _autoIndent;
        set => SetProperty(ref _autoIndent, value);
    }

    public string EditorFontFamily
    {
        get => _editorFontFamily;
        set => SetProperty(ref _editorFontFamily, string.IsNullOrWhiteSpace(value) ? SettingsDefaults.EditorFontFamily : value);
    }

    public double EditorFontSize
    {
        get => _editorFontSize;
        set => SetProperty(ref _editorFontSize, double.IsFinite(value) ? Math.Clamp(value, 6, 72) : SettingsDefaults.EditorFontSize);
    }

    public int TabWidth
    {
        get => _tabWidth;
        set => SetProperty(ref _tabWidth, Math.Clamp(value, 1, 32));
    }

    public bool FormatOnSave
    {
        get => _formatOnSave;
        set => SetProperty(ref _formatOnSave, value);
    }

    // ── General properties ──────────────────────────────────────

    public bool ShowGrid
    {
        get => _showGrid;
        set => SetProperty(ref _showGrid, value);
    }

    public int GridWidth
    {
        get => _gridWidth;
        set => SetProperty(ref _gridWidth, Math.Clamp(value, 1, 64));
    }

    public int GridHeight
    {
        get => _gridHeight;
        set => SetProperty(ref _gridHeight, Math.Clamp(value, 1, 64));
    }

    public bool AlignToGrid
    {
        get => _alignToGrid;
        set => SetProperty(ref _alignToGrid, value);
    }

    // ── Environment properties ──────────────────────────────────

    public bool StartAutomation
    {
        get => _startAutomation;
        set => SetProperty(ref _startAutomation, value);
    }

    public bool PromptForProjectOnStartup
    {
        get => _promptForProjectOnStartup;
        set => SetProperty(ref _promptForProjectOnStartup, value);
    }

    public string ActiveTheme
    {
        get => _activeTheme;
        set => SetProperty(ref _activeTheme, value);
    }

    public string ActiveLook
    {
        get => _activeLook;
        set => SetProperty(ref _activeLook, value);
    }

    public string ActiveKeymap
    {
        get => _activeKeymap;
        set => SetProperty(ref _activeKeymap, value);
    }

    public string ActiveLanguage
    {
        get => _activeLanguage;
        set => SetProperty(ref _activeLanguage, value);
    }

    public bool LoadUnsignedAddins
    {
        get => _loadUnsignedAddins;
        set => SetProperty(ref _loadUnsignedAddins, value);
    }

    public Dictionary<string, string> ServerChatTools
    {
        get => new(_serverChatTools, StringComparer.Ordinal);
        set => SetProperty(ref _serverChatTools, new Dictionary<string, string>(value ?? [], StringComparer.Ordinal));
    }

    public ErrorTrapping ErrorTrapping
    {
        get => _errorTrapping;
        set => SetProperty(ref _errorTrapping, value);
    }

    public bool ReloadFilesChangedOutsideIde
    {
        get => _reloadFilesChangedOutsideIde;
        set => SetProperty(ref _reloadFilesChangedOutsideIde, value);
    }

    public string? RevocationListUrl
    {
        get => _revocationListUrl;
        set => SetProperty(ref _revocationListUrl, value ?? SettingsDefaults.RevocationListUrl);
    }

    public string? PrintedDocumentsFolder
    {
        get => _printedDocumentsFolder;
        set => SetProperty(ref _printedDocumentsFolder, string.IsNullOrWhiteSpace(value) ? null : value);
    }

    // ── Window state property ───────────────────────────────────

    public WindowData Window
    {
        get => _window;
        set { if (SetProperty(ref _window, value)) Save(); }
    }

    // ── Toolbar visibility properties ──────────────────────────

    public bool IsStandardToolbarVisible
    {
        get => _isStandardToolbarVisible;
        set { if (SetProperty(ref _isStandardToolbarVisible, value)) Save(); }
    }

    public bool IsEditToolbarVisible
    {
        get => _isEditToolbarVisible;
        set { if (SetProperty(ref _isEditToolbarVisible, value)) Save(); }
    }

    public bool IsDebugToolbarVisible
    {
        get => _isDebugToolbarVisible;
        set { if (SetProperty(ref _isDebugToolbarVisible, value)) Save(); }
    }

    public bool IsFormEditorToolbarVisible
    {
        get => _isFormEditorToolbarVisible;
        set { if (SetProperty(ref _isFormEditorToolbarVisible, value)) Save(); }
    }

    // ── Editor extras properties ────────────────────────────────

    public bool ShowCodeLenses
    {
        get => _showCodeLenses;
        set { if (SetProperty(ref _showCodeLenses, value)) Save(); }
    }

    public bool ShowQuickFixBulb
    {
        get => _showQuickFixBulb;
        set { if (SetProperty(ref _showQuickFixBulb, value)) Save(); }
    }

    public bool RDCoreWin64OnlySetOnWindows
    {
        get => _rdcoreWin64OnlySetOnWindows;
        set { if (SetProperty(ref _rdcoreWin64OnlySetOnWindows, value)) Save(); }
    }

    public bool ShowInlayHints
    {
        get => _showInlayHints;
        set { if (SetProperty(ref _showInlayHints, value)) Save(); }
    }

    public bool ShowInlineValues
    {
        get => _showInlineValues;
        set { if (SetProperty(ref _showInlineValues, value)) Save(); }
    }

    public bool ShowIndentGuides
    {
        get => _showIndentGuides;
        set => SetProperty(ref _showIndentGuides, value);
    }

    public bool IsMinimapVisible
    {
        get => _isMinimapVisible;
        set { if (SetProperty(ref _isMinimapVisible, value)) Save(); }
    }

    public bool ColorBracketsByDepth
    {
        get => _colorBracketsByDepth;
        set { if (SetProperty(ref _colorBracketsByDepth, value)) Save(); }
    }

    public bool IsStickyScrollEnabled
    {
        get => _isStickyScrollEnabled;
        set => SetProperty(ref _isStickyScrollEnabled, value);
    }

    public int StickyScrollDepth
    {
        get => _stickyScrollDepth;
        set => SetProperty(ref _stickyScrollDepth, Math.Clamp(value, 1, 10));
    }

    // ── Constructor ─────────────────────────────────────────────

    public SettingsService() : this(DefaultFilePath(), Static.Profile) { }

    public SettingsService(string filePath) : this(filePath, null) { }

    internal SettingsService(string filePath, ProfileSnapshot? profile)
    {
        _filePath = filePath;
        _profileDefaults = profile?.SettingsDefaults;
        if (_recoveryMode)
            _activeLanguage = "en";
        Load();
    }

    private static string DefaultFilePath()
    {
        var hexIdeDir = UserDataPath.Directory;
        if (!Static.IsRecoveryMode)
            Directory.CreateDirectory(hexIdeDir);
        return Path.Combine(hexIdeDir, "settings.json");
    }

    // ── Persistence ─────────────────────────────────────────────

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        if (!_loading && e.PropertyName is { } name)
            lock (_settingsGate) _changedProperties.Add(name == nameof(RDCoreWin64OnlySetOnWindows)
                ? "rdcoreWin64OnlySetOnWindows" : JsonNamingPolicy.CamelCase.ConvertName(name));
        base.OnPropertyChanged(e);
    }

    public void Save()
    {
        lock (_settingsGate) SaveCore();
    }

    private void SaveCore()
    {
        if (_recoveryMode || _loading || _changedProperties.Count == 0)
            return;

        try
        {
            // Preserve fields changed outside this instance, including settings from newer versions.
            var latest = File.Exists(_filePath)
                ? JsonNode.Parse(File.ReadAllText(_filePath))!.AsObject()
                : new JsonObject();
            if (_changedProperties.Contains(KeymapMigrationNoticesKey))
            {
                // Another instance's notices are kept beside this one's. A list that can't be read is replaced by this one's,
                // and the other settings are saved whatever it held: the cost is a notice shown again (#7635).
                try
                {
                    if (latest[KeymapMigrationNoticesKey] is JsonArray notices)
                        foreach (var notice in notices)
                            if (notice is JsonValue value && value.TryGetValue<string>(out var id))
                                _keymapMigrationNotices.Add(id);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "SettingsService: Replacing the unreadable keymap notice history in {Path}", _filePath);
                }
                latest[KeymapMigrationNoticesKey] = JsonSerializer.SerializeToNode(_keymapMigrationNotices);
            }

            var data = new SettingsData
            {
                LanguageServerSettings = _languageServerSettings,
                RequireVariableDeclaration = _requireVariableDeclaration,
                AutoListMembers = _autoListMembers,
                ListMembersAsYouType = _listMembersAsYouType,
                LinkedEditing = _linkedEditing,
                AutoQuickInfo = _autoQuickInfo,
                AutoIndent = _autoIndent,
                TabWidth = _tabWidth,
                EditorFontFamily = _editorFontFamily,
                EditorFontSize = _editorFontSize,
                EditorColorOverrides = _editorColorOverrides,
                FormatOnSave = _formatOnSave,
                ShowGrid = _showGrid,
                GridWidth = _gridWidth,
                GridHeight = _gridHeight,
                AlignToGrid = _alignToGrid,
                PromptForProjectOnStartup = _promptForProjectOnStartup,
                StartAutomation = _startAutomation,
                ActiveTheme = _activeTheme,
                ActiveLook = _activeLook,
                ActiveKeymap = _activeKeymap,
                ActiveLanguage = _activeLanguage,
                LoadUnsignedAddins = _loadUnsignedAddins,
                ServerChatTools = _serverChatTools,
                ReloadFilesChangedOutsideIde = _reloadFilesChangedOutsideIde,
                ErrorTrapping = _errorTrapping,
                RevocationListUrl = _revocationListUrl,
                PrintedDocumentsFolder = _printedDocumentsFolder,
                IsStandardToolbarVisible = _isStandardToolbarVisible,
                IsEditToolbarVisible = _isEditToolbarVisible,
                IsDebugToolbarVisible = _isDebugToolbarVisible,
                IsFormEditorToolbarVisible = _isFormEditorToolbarVisible,
                ShowIndentGuides = _showIndentGuides,
                IsMinimapVisible = _isMinimapVisible,
                RDCoreWin64OnlySetOnWindows = _rdcoreWin64OnlySetOnWindows,
                ShowInlayHints = _showInlayHints,
                ShowInlineValues = _showInlineValues,
                ShowCodeLenses = _showCodeLenses,
                ShowQuickFixBulb = _showQuickFixBulb,
                ColorBracketsByDepth = _colorBracketsByDepth,
                IsStickyScrollEnabled = _isStickyScrollEnabled,
                StickyScrollDepth = _stickyScrollDepth,
                Window = new SettingsData.WindowDataJson
                {
                    State = _window.State,
                    X = _window.X,
                    Y = _window.Y,
                    Width = _window.Width,
                    Height = _window.Height
                }
            };
            var current = JsonSerializer.SerializeToNode(data)!.AsObject();
            // Only keys the file actually holds: a property that raises a change but isn't persisted must not
            // write a null over whatever the file says under that name.
            foreach (var name in _changedProperties)
                if (current.ContainsKey(name))
                    latest[name] = current[name]?.DeepClone();
            AtomicFileWriter.WriteRecoverableText(_filePath, latest.ToJsonString(s_jsonOptions));
            _hasSavedTheme = HasExplicitThemeChoice;
            _hasSavedKeymap = HasExplicitKeymapChoice;
            _changedProperties.Clear();
            Log.Debug("SettingsService: Saved to {Path}", _filePath);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "SettingsService: Failed to save to {Path}", _filePath);
        }
    }

    public void Load()
    {
        lock (_settingsGate) LoadCore();
    }

    private void LoadCore()
    {
        if (_recoveryMode)
            return;
        _loading = true;
        _hasSavedTheme = false;
        _hasSavedKeymap = false;
        try
        {
            if (!File.Exists(_filePath) && _profileDefaults is null)
            {
                Log.Debug("SettingsService: No settings file found, using defaults");
                return;
            }

            var json = File.Exists(_filePath) ? File.ReadAllText(_filePath) : "{}";
            using var saved = JsonDocument.Parse(json);
            _languageServerSettings = new(StringComparer.Ordinal);
            if (saved.RootElement.TryGetProperty("languageServerSettings", out var servers)
                && servers.ValueKind == JsonValueKind.Object)
                foreach (var server in servers.EnumerateObject())
                    if (server.Value.ValueKind == JsonValueKind.Object)
                        _languageServerSettings[server.Name] = server.Value.Clone();
            OnPropertyChanged(nameof(SettingsData.LanguageServerSettings));
            var hasSavedTheme = saved.RootElement.TryGetProperty("activeTheme", out _);
            var hasSavedKeymap = saved.RootElement.TryGetProperty("activeKeymap", out _);
            _keymapMigrationNotices.Clear();
            if (saved.RootElement.TryGetProperty(KeymapMigrationNoticesKey, out var notices))
            {
                // Read on its own, so nothing it holds can cost another setting: a list that can't be read is dropped and
                // logged once, which costs a notice shown again (#7635). SettingsData has no such property, so reading the
                // rest passes over it.
                try
                {
                    if (notices.ValueKind != JsonValueKind.Array)
                        throw new JsonException($"expected an array, got {notices.ValueKind}");
                    var read = new List<string>();
                    foreach (var notice in notices.EnumerateArray())
                        read.Add(notice.ValueKind == JsonValueKind.String
                            ? notice.GetString()!
                            : throw new JsonException($"expected a string, got {notice.ValueKind}"));
                    _keymapMigrationNotices.UnionWith(read);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "SettingsService: Ignoring the unreadable keymap notice history in {Path}", _filePath);
                }
            }
            if (_profileDefaults is { } defaults)
            {
                // Presence, not equality with host defaults, makes a saved value explicit.
                var merged = JsonNode.Parse(defaults.Content.GetRawText())!.AsObject();
                foreach (var (name, value) in JsonNode.Parse(json)!.AsObject())
                    merged[name] = value?.DeepClone();
                json = merged.ToJsonString();
            }
            var data = JsonSerializer.Deserialize<SettingsData>(json);
            if (data == null)
            {
                Log.Warning("SettingsService: Deserialized null from {Path}, using defaults", _filePath);
                return;
            }

            _hasSavedTheme = hasSavedTheme;
            _hasSavedKeymap = hasSavedKeymap;
            RequireVariableDeclaration = data.RequireVariableDeclaration;
            AutoListMembers = data.AutoListMembers;
            ListMembersAsYouType = data.ListMembersAsYouType;
            LinkedEditing = data.LinkedEditing;
            AutoQuickInfo = data.AutoQuickInfo;
            AutoIndent = data.AutoIndent;
            TabWidth = data.TabWidth;
            // The file has the default too, as if it had been chosen, and this was the default everywhere until 0.12.0 (#8479).
            EditorFontFamily = data.EditorFontFamily == "Courier New,Monospace" ? SettingsDefaults.EditorFontFamily : data.EditorFontFamily;
            EditorFontSize = data.EditorFontSize;
            EditorColorOverrides = data.EditorColorOverrides;
            FormatOnSave = data.FormatOnSave;
            ShowGrid = data.ShowGrid;
            GridWidth = data.GridWidth;
            GridHeight = data.GridHeight;
            AlignToGrid = data.AlignToGrid;
            PromptForProjectOnStartup = data.PromptForProjectOnStartup;
            StartAutomation = data.StartAutomation;
            ActiveTheme = data.ActiveTheme;
            ActiveLook = data.ActiveLook ?? SettingsDefaults.ActiveLook;
            ActiveKeymap = data.ActiveKeymap;
            ActiveLanguage = data.ActiveLanguage;
            LoadUnsignedAddins = data.LoadUnsignedAddins;
            ServerChatTools = data.ServerChatTools ?? [];
            ReloadFilesChangedOutsideIde = data.ReloadFilesChangedOutsideIde;
            ErrorTrapping = data.ErrorTrapping;
            RevocationListUrl = data.RevocationListUrl;
            PrintedDocumentsFolder = data.PrintedDocumentsFolder;
            _isStandardToolbarVisible = data.IsStandardToolbarVisible;
            _isEditToolbarVisible = data.IsEditToolbarVisible;
            _isDebugToolbarVisible = data.IsDebugToolbarVisible;
            _isFormEditorToolbarVisible = data.IsFormEditorToolbarVisible;
            ShowIndentGuides = data.ShowIndentGuides;
            _isMinimapVisible = data.IsMinimapVisible;
            _rdcoreWin64OnlySetOnWindows = data.RDCoreWin64OnlySetOnWindows;
            _showInlayHints = data.ShowInlayHints;
            _showInlineValues = data.ShowInlineValues;
            _showCodeLenses = data.ShowCodeLenses;
            _showQuickFixBulb = data.ShowQuickFixBulb;
            _colorBracketsByDepth = data.ColorBracketsByDepth;
            IsStickyScrollEnabled = data.IsStickyScrollEnabled;
            StickyScrollDepth = data.StickyScrollDepth;
            if (data.Window is { } w)
                _window = new WindowData(w.State, w.X, w.Y, w.Width, w.Height);

            Log.Debug("SettingsService: Loaded from {Path}", _filePath);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "SettingsService: Failed to load from {Path}, using defaults", _filePath);
        }
        finally
        {
            _loading = false;
            _changedProperties.Clear();
        }
    }

    // ── JSON shape ──────────────────────────────────────────────

    private class SettingsData
    {
        [JsonPropertyName("languageServerSettings")]
        public Dictionary<string, JsonElement> LanguageServerSettings { get; set; } = new();

        [JsonPropertyName("requireVariableDeclaration")]
        public bool RequireVariableDeclaration { get; set; } = SettingsDefaults.RequireVariableDeclaration;

        [JsonPropertyName("autoListMembers")]
        public bool AutoListMembers { get; set; } = SettingsDefaults.AutoListMembers;

        [JsonPropertyName("listMembersAsYouType")]
        public bool ListMembersAsYouType { get; set; } = SettingsDefaults.ListMembersAsYouType;

        [JsonPropertyName("linkedEditing")]
        public bool LinkedEditing { get; set; } = SettingsDefaults.LinkedEditing;

        [JsonPropertyName("autoQuickInfo")]
        public bool AutoQuickInfo { get; set; } = SettingsDefaults.AutoQuickInfo;

        [JsonPropertyName("autoIndent")]
        public bool AutoIndent { get; set; } = SettingsDefaults.AutoIndent;

        [JsonPropertyName("editorColorOverrides")]
        public Dictionary<string, Dictionary<string, EditorTokenColors>> EditorColorOverrides { get; set; } = new();

        [JsonPropertyName("editorFontFamily")]
        public string EditorFontFamily { get; set; } = SettingsDefaults.EditorFontFamily;

        [JsonPropertyName("editorFontSize")]
        public double EditorFontSize { get; set; } = SettingsDefaults.EditorFontSize;

        [JsonPropertyName("tabWidth")]
        public int TabWidth { get; set; } = SettingsDefaults.TabWidth;

        [JsonPropertyName("formatOnSave")]
        public bool FormatOnSave { get; set; } = SettingsDefaults.FormatOnSave;

        [JsonPropertyName("showGrid")]
        public bool ShowGrid { get; set; } = SettingsDefaults.ShowGrid;

        [JsonPropertyName("gridWidth")]
        public int GridWidth { get; set; } = SettingsDefaults.GridWidth;

        [JsonPropertyName("gridHeight")]
        public int GridHeight { get; set; } = SettingsDefaults.GridHeight;

        [JsonPropertyName("alignToGrid")]
        public bool AlignToGrid { get; set; } = SettingsDefaults.AlignToGrid;

        [JsonPropertyName("promptForProjectOnStartup")]
        public bool PromptForProjectOnStartup { get; set; } = SettingsDefaults.PromptForProjectOnStartup;

        [JsonPropertyName("startAutomation")]
        public bool StartAutomation { get; set; } = SettingsDefaults.StartAutomation;

        [JsonPropertyName("activeTheme")]
        public string ActiveTheme { get; set; } = SettingsDefaults.ActiveTheme;

        [JsonPropertyName("activeLook")]
        public string ActiveLook { get; set; } = SettingsDefaults.ActiveLook;

        [JsonPropertyName("activeKeymap")]
        public string ActiveKeymap { get; set; } = SettingsDefaults.ActiveKeymap;

        [JsonPropertyName("activeLanguage")]
        public string ActiveLanguage { get; set; } = SettingsDefaults.ActiveLanguage;

        [JsonPropertyName("loadUnsignedAddins")]
        public bool LoadUnsignedAddins { get; set; } = SettingsDefaults.LoadUnsignedAddins;

        [JsonPropertyName("serverChatTools")]
        public Dictionary<string, string>? ServerChatTools { get; set; } = new();

        [JsonPropertyName("errorTrapping")]
        public ErrorTrapping ErrorTrapping { get; set; } = SettingsDefaults.ErrorTrapping;

        [JsonPropertyName("reloadFilesChangedOutsideIde")]
        public bool ReloadFilesChangedOutsideIde { get; set; } = SettingsDefaults.ReloadFilesChangedOutsideIde;

        [JsonPropertyName("revocationListUrl")]
        public string? RevocationListUrl { get; set; } = SettingsDefaults.RevocationListUrl;

        [JsonPropertyName("printedDocumentsFolder")]
        public string? PrintedDocumentsFolder { get; set; } = SettingsDefaults.PrintedDocumentsFolder;

        [JsonPropertyName("isStandardToolbarVisible")]
        public bool IsStandardToolbarVisible { get; set; } = SettingsDefaults.IsStandardToolbarVisible;

        [JsonPropertyName("isEditToolbarVisible")]
        public bool IsEditToolbarVisible { get; set; } = SettingsDefaults.IsEditToolbarVisible;

        [JsonPropertyName("isDebugToolbarVisible")]
        public bool IsDebugToolbarVisible { get; set; } = SettingsDefaults.IsDebugToolbarVisible;

        [JsonPropertyName("isFormEditorToolbarVisible")]
        public bool IsFormEditorToolbarVisible { get; set; } = SettingsDefaults.IsFormEditorToolbarVisible;

        [JsonPropertyName("showCodeLenses")]
        public bool ShowCodeLenses { get; set; } = SettingsDefaults.ShowCodeLenses;

        [JsonPropertyName("showQuickFixBulb")]
        public bool ShowQuickFixBulb { get; set; } = SettingsDefaults.ShowQuickFixBulb;

        [JsonPropertyName("rdcoreWin64OnlySetOnWindows")]
        public bool RDCoreWin64OnlySetOnWindows { get; set; } = SettingsDefaults.RDCoreWin64OnlySetOnWindows;

        [JsonPropertyName("showInlayHints")]
        public bool ShowInlayHints { get; set; } = SettingsDefaults.ShowInlayHints;

        [JsonPropertyName("showInlineValues")]
        public bool ShowInlineValues { get; set; } = SettingsDefaults.ShowInlineValues;
        [JsonPropertyName("showIndentGuides")]
        public bool ShowIndentGuides { get; set; } = SettingsDefaults.ShowIndentGuides;

        [JsonPropertyName("isMinimapVisible")]
        public bool IsMinimapVisible { get; set; } = SettingsDefaults.IsMinimapVisible;

        [JsonPropertyName("colorBracketsByDepth")]
        public bool ColorBracketsByDepth { get; set; } = SettingsDefaults.ColorBracketsByDepth;
        [JsonPropertyName("isStickyScrollEnabled")]
        public bool IsStickyScrollEnabled { get; set; } = SettingsDefaults.IsStickyScrollEnabled;

        [JsonPropertyName("stickyScrollDepth")]
        public int StickyScrollDepth { get; set; } = SettingsDefaults.StickyScrollDepth;

        [JsonPropertyName("window")]
        public WindowDataJson? Window { get; set; }

        public sealed class WindowDataJson
        {
            [JsonPropertyName("state")]  public string State  { get; set; } = "Maximized";
            [JsonPropertyName("x")]      public int    X      { get; set; } = 100;
            [JsonPropertyName("y")]      public int    Y      { get; set; } = 100;
            [JsonPropertyName("width")]  public int    Width  { get; set; } = 1280;
            [JsonPropertyName("height")] public int    Height { get; set; } = 800;
        }
    }
}
