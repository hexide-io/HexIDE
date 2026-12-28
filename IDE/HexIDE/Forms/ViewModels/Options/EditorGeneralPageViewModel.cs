using CommunityToolkit.Mvvm.ComponentModel;
using HexIDE.IDE;

namespace HexIDE.Forms.ViewModels.Options;

/// <summary>Editor &#8594; General: code-editing behaviour toggles.</summary>
public partial class EditorGeneralPageViewModel : ObservableObject, IOptionsPage
{
    private readonly ISettingsService _settings;

    public EditorGeneralPageViewModel(ISettingsService settings)
    {
        _settings = settings;
        LoadFromSettings();
    }

    public string Title => "General";

    [ObservableProperty] private bool _requireVariableDeclaration;
    [ObservableProperty] private bool _autoListMembers;
    [ObservableProperty] private bool _listMembersAsYouType;
    [ObservableProperty] private bool _linkedEditing;
    [ObservableProperty] private bool _autoQuickInfo;
    [ObservableProperty] private bool _autoIndent;
    [ObservableProperty] private bool _formatOnSave;
    [ObservableProperty] private bool _isMinimapVisible;
    [ObservableProperty] private bool _showInlayHints;
    [ObservableProperty] private bool _showInlineValues;
    [ObservableProperty] private bool _showCodeLenses;
    [ObservableProperty] private bool _showQuickFixBulb;
    [ObservableProperty] private bool _showIndentGuides;
    [ObservableProperty] private bool _colorBracketsByDepth;
    [ObservableProperty] private bool _isStickyScrollEnabled;
    [ObservableProperty] private int _stickyScrollDepth;

    public void LoadFromSettings()
    {
        RequireVariableDeclaration = _settings.RequireVariableDeclaration;
        AutoListMembers = _settings.AutoListMembers;
        ListMembersAsYouType = _settings.ListMembersAsYouType;
        LinkedEditing = _settings.LinkedEditing;
        AutoQuickInfo = _settings.AutoQuickInfo;
        AutoIndent = _settings.AutoIndent;
        FormatOnSave = _settings.FormatOnSave;
        IsMinimapVisible = _settings.IsMinimapVisible;
        ShowInlayHints = _settings.ShowInlayHints;
        ShowInlineValues = _settings.ShowInlineValues;
        ShowCodeLenses = _settings.ShowCodeLenses;
        ShowQuickFixBulb = _settings.ShowQuickFixBulb;
        ShowIndentGuides = _settings.ShowIndentGuides;
        ColorBracketsByDepth = _settings.ColorBracketsByDepth;
        IsStickyScrollEnabled = _settings.IsStickyScrollEnabled;
        StickyScrollDepth = _settings.StickyScrollDepth;
    }

    public void SaveToSettings()
    {
        _settings.RequireVariableDeclaration = RequireVariableDeclaration;
        _settings.AutoListMembers = AutoListMembers;
        _settings.ListMembersAsYouType = ListMembersAsYouType;
        _settings.LinkedEditing = LinkedEditing;
        _settings.AutoQuickInfo = AutoQuickInfo;
        _settings.AutoIndent = AutoIndent;
        _settings.FormatOnSave = FormatOnSave;
        _settings.IsMinimapVisible = IsMinimapVisible;
        _settings.ShowInlayHints = ShowInlayHints;
        _settings.ShowInlineValues = ShowInlineValues;
        _settings.ShowCodeLenses = ShowCodeLenses;
        _settings.ShowQuickFixBulb = ShowQuickFixBulb;
        _settings.ShowIndentGuides = ShowIndentGuides;
        _settings.ColorBracketsByDepth = ColorBracketsByDepth;
        _settings.IsStickyScrollEnabled = IsStickyScrollEnabled;
        _settings.StickyScrollDepth = StickyScrollDepth;
    }

    public void RestoreDefaults()
    {
        RequireVariableDeclaration = SettingsDefaults.RequireVariableDeclaration;
        AutoListMembers = SettingsDefaults.AutoListMembers;
        ListMembersAsYouType = SettingsDefaults.ListMembersAsYouType;
        LinkedEditing = SettingsDefaults.LinkedEditing;
        AutoQuickInfo = SettingsDefaults.AutoQuickInfo;
        AutoIndent = SettingsDefaults.AutoIndent;
        FormatOnSave = SettingsDefaults.FormatOnSave;
        IsMinimapVisible = SettingsDefaults.IsMinimapVisible;
        ShowInlayHints = SettingsDefaults.ShowInlayHints;
        ShowInlineValues = SettingsDefaults.ShowInlineValues;
        ShowCodeLenses = SettingsDefaults.ShowCodeLenses;
        ShowQuickFixBulb = SettingsDefaults.ShowQuickFixBulb;
        ShowIndentGuides = SettingsDefaults.ShowIndentGuides;
        ColorBracketsByDepth = SettingsDefaults.ColorBracketsByDepth;
        IsStickyScrollEnabled = SettingsDefaults.IsStickyScrollEnabled;
        StickyScrollDepth = SettingsDefaults.StickyScrollDepth;
    }
}
