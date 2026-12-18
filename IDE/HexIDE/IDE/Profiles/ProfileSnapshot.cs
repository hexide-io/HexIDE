using System.Collections.Generic;
using System.Collections.Immutable;

namespace HexIDE.IDE.Profiles;

/// <summary>
/// A provider suite the profile names (#2904): a package at one exact version, and the bundle folder holding its signed
/// envelope. The shape is the profile's; trust is decided by the package checks when the suite is offered.
/// </summary>
internal sealed record ProfileSuite(string Package, string Version, string Manifest);

// File references are declarations, not permission to open a file. The loader must validate them first.
internal sealed class ProfileSnapshot
{
    public int SchemaVersion { get; }
    public string Id { get; }
    public string Source { get; }
    public string? Keymap { get; }
    public string? Theme { get; }
    public string? SettingsDefaults { get; }
    public ImmutableDictionary<string, string> LanguageOverrides { get; }
    public ImmutableArray<string>? ProjectTypes { get; }
    public ImmutableDictionary<string, bool> MenuVisibility { get; }
    public ImmutableDictionary<string, bool> ToolbarVisibility { get; }
    public string? DefaultRunner { get; }
    public ImmutableArray<ProfileSuite> Suites { get; }

    public ProfileSnapshot(int schemaVersion, string id, string source,
        string? keymap = null, string? theme = null, string? settingsDefaults = null,
        IEnumerable<KeyValuePair<string, string>>? languageOverrides = null,
        IEnumerable<string>? projectTypes = null,
        IEnumerable<KeyValuePair<string, bool>>? menuVisibility = null,
        IEnumerable<KeyValuePair<string, bool>>? toolbarVisibility = null,
        string? defaultRunner = null,
        IEnumerable<ProfileSuite>? suites = null)
    {
        SchemaVersion = schemaVersion;
        Id = id;
        Source = source;
        Keymap = keymap;
        Theme = theme;
        SettingsDefaults = settingsDefaults;
        LanguageOverrides = languageOverrides?.ToImmutableDictionary(StringComparer.Ordinal)
            ?? ImmutableDictionary<string, string>.Empty;
        ProjectTypes = projectTypes?.ToImmutableArray();
        MenuVisibility = menuVisibility?.ToImmutableDictionary(StringComparer.Ordinal)
            ?? ImmutableDictionary<string, bool>.Empty;
        ToolbarVisibility = toolbarVisibility?.ToImmutableDictionary(StringComparer.Ordinal)
            ?? ImmutableDictionary<string, bool>.Empty;
        DefaultRunner = defaultRunner;
        Suites = suites?.ToImmutableArray() ?? [];
    }
}
