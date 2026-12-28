using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json;
using HexIDE.PackageFormat;
using HexIDE.Keymaps;
using HexIDE.Localization;
using HexIDE.Themes;

namespace HexIDE.IDE.Profiles;

// Captured JSON is detached from its documents. Pack/default adapters remain a separate delivery.
internal sealed record ProfileBundle(ProfileSnapshot Manifest, ImmutableDictionary<string, JsonElement> Files)
{
    /// <summary>Each named suite's six envelope files, in the manifest's order, as the bytes read (#2904).</summary>
    public ImmutableArray<ProfileSuiteEnvelope> Suites { get; init; } = [];
}

/// <summary>
/// A suite's signed envelope as it was on disk when the bundle was read: the bytes the package checks verify later, never
/// parsed here, so a change on disk afterwards can't change what is verified.
/// </summary>
internal sealed record ProfileSuiteEnvelope(ProfileSuite Suite, ImmutableDictionary<string, ImmutableArray<byte>> Files);

internal static class ProfileBundleLoader
{
    public static ProfileBundle ResolveName(string userDataDirectory, string id)
    {
        var root = Path.Combine(Path.GetFullPath(userDataDirectory), "profiles");
        if (!ProfileCatalog.IsBundleId(id))
            throw Error(root, "id", "InvalidId");
        var builtin = ProfileCatalog.Builtins.FirstOrDefault(profile => profile.Id == id);
        return builtin == null
            ? Load(Path.Combine(root, id), id)
            : new ProfileBundle(builtin, ImmutableDictionary<string, JsonElement>.Empty);
    }

    public static ProfileBundle Load(string directory, string? installedId = null, Action<string>? beforeOpen = null)
    {
        directory = Path.GetFullPath(directory);
        using var reader = OpenReader();
        var manifestBytes = ReadBytes("profile.json", "$");
        var manifestJson = Parse(manifestBytes, "profile.json", "$");
        var manifest = ProfileCatalog.ParseDirectoryManifest(manifestJson, directory, installedId);
        var files = ImmutableDictionary.CreateBuilder<string, JsonElement>(StringComparer.Ordinal);
        Capture(manifest.Keymap, "keymap");
        Capture(manifest.Theme, "theme");
        Capture(manifest.SettingsDefaults, "settingsDefaults");
        foreach (var entry in manifest.LanguageOverrides)
            Capture(entry.Value, "languageOverrides." + entry.Key);
        var suites = ImmutableArray.CreateBuilder<ProfileSuiteEnvelope>(manifest.Suites.Length);
        for (var index = 0; index < manifest.Suites.Length; index++)
            suites.Add(CaptureEnvelope(manifest.Suites[index], $"suites[{index}].manifest"));
        if (!manifestBytes.AsSpan().SequenceEqual(ReadBytes("profile.json", "$")))
            throw Error(Path.Combine(directory, "profile.json"), "$", "BundleChanged");
        return new ProfileBundle(manifest, files.ToImmutable()) { Suites = suites.MoveToImmutable() };

        // By name only: the folder is never enumerated, so nothing else in it is ever read.
        ProfileSuiteEnvelope CaptureEnvelope(ProfileSuite suite, string field)
        {
            var envelope = ImmutableDictionary.CreateBuilder<string, ImmutableArray<byte>>(StringComparer.Ordinal);
            foreach (var name in PackageEnvelope.FileNames)
                envelope[name] = ImmutableArray.Create(ReadBytes(suite.Manifest + "/" + name, field));
            return new ProfileSuiteEnvelope(suite, envelope.ToImmutable());
        }

        ProfileFileReader.BundleRead OpenReader()
        {
            try { return new ProfileFileReader.BundleRead(directory); }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                throw Error(Path.Combine(directory, "profile.json"), "$",
                    error.Message == "UnsafePath" ? "UnsafePath" : "UnreadablePath");
            }
        }

        byte[] ReadBytes(string reference, string field)
        {
            var file = Path.Combine(directory, Path.Combine(ProfilePaths.Components(reference)));
            try { return reader.Read(reference, () => beforeOpen?.Invoke(reference)); }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                throw Error(file, field, error.Message is "UnsafePath" or "TooLarge" ? error.Message : "UnreadablePath");
            }
        }

        JsonElement Read(string reference, string field) => Parse(ReadBytes(reference, field), reference, field);

        JsonElement Parse(byte[] bytes, string reference, string field)
        {
            var file = Path.Combine(directory, Path.Combine(ProfilePaths.Components(reference)));
            try
            {
                using var document = JsonDocument.Parse(bytes);
                return document.RootElement.Clone();
            }
            catch (JsonException) { throw Error(file, field, "InvalidJson"); }
        }

        void Capture(string? reference, string field)
        {
            if (reference == null)
                return;
            var file = Path.Combine(directory, Path.Combine(ProfilePaths.Components(reference)));
            var json = files.TryGetValue(reference, out var existing) ? existing : Read(reference, field);
            if (json.ValueKind != JsonValueKind.Object)
                throw Error(file, field, "InvalidType");
            if (field == "settingsDefaults")
                ValidateSettings(json, file);
            else
            {
                try
                {
                    // Use the existing record formats; per-entry warn-and-skip rules belong to adapters.
                    if (field == "keymap")
                        _ = json.Deserialize(KeymapJsonContext.Default.KeymapPackRecord);
                    else if (field == "theme")
                    {
                        // The user's own editor colours are kept by the theme's name, so one without it can't be used.
                        if (string.IsNullOrWhiteSpace(json.Deserialize(ThemeJsonContext.Default.ThemePackRecord)?.Name))
                            throw new JsonException("The theme has no name.");
                    }
                    else
                        _ = json.Deserialize(LocalizationJsonContext.Default.LanguagePackRecord);
                }
                catch (JsonException) { throw Error(file, field, "InvalidPayload"); }
            }
            files[reference] = json;
        }
    }

    internal static readonly IReadOnlyDictionary<string, string> ExcludedSettings =
        new Dictionary<string, string>
        {
            ["loadUnsignedAddins"] = "Security: profiles must not weaken add-in signature checks.",
            ["revocationListUrl"] = "Security: profiles must not redirect or disable revocation updates.",
            ["errorTrapping"] = "The user's debugger halt policy, not a profile's runtime default.",
            ["reloadFilesChangedOutsideIde"] = "Replacing open documents with disk changes stays the user's choice (#2504).",
            ["editorColorOverrides"] = "Per-theme user edits; profiles supply colours through their theme payload.",
            ["serverChatTools"] = "The user's consent for each server's AI Chat tools, never a profile's decision.",
            ["window"] = "The user's window position, size and state, not a portable starting setting.",
            ["startAutomation"] = "Security: only the user turns on automation at startup, never a profile (#6844).",
            ["printedDocumentsFolder"] = "Security: a path on this machine. A profile, which may come from anyone, "
                + "must not choose where a program's output is written (#7107)."
        }.ToImmutableDictionary(StringComparer.Ordinal);

    private static void ValidateSettings(JsonElement json, string file)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in json.EnumerateObject())
        {
            var field = "settingsDefaults." + property.Name;
            if (!seen.Add(property.Name))
                throw Error(file, field, "DuplicateField");
            var kind = property.Value.ValueKind;
            var valid = property.Name switch
            {
                "languageServerSettings" => property.Value.ValueKind == JsonValueKind.Object
                    && property.Value.EnumerateObject().All(server => server.Value.ValueKind == JsonValueKind.Object),
                "tabWidth" or "gridWidth" or "gridHeight" =>
                    kind == JsonValueKind.Number && property.Value.TryGetInt32(out _),
                "activeTheme" or "activeKeymap" or "activeLanguage" => kind == JsonValueKind.String,
                // Empty for none, or an id: Options shows it when nothing offers that look.
                "activeLook" => kind == JsonValueKind.String && property.Value.GetString() is { } look
                    && (look.Length == 0 || HexIDE.Addins.LookRules.IsLookId(look)),
                "editorFontFamily" => kind == JsonValueKind.String && !string.IsNullOrWhiteSpace(property.Value.GetString()),
                "editorFontSize" => kind == JsonValueKind.Number && property.Value.TryGetDouble(out var size)
                    && double.IsFinite(size) && size is >= 6 and <= 72,
                "stickyScrollDepth" => kind == JsonValueKind.Number && property.Value.TryGetInt32(out var depth)
                    && depth is >= 1 and <= 10,
                "requireVariableDeclaration" or "autoListMembers" or "listMembersAsYouType" or "linkedEditing" or "autoQuickInfo" or "autoIndent"
                    or "showInlineValues" or "formatOnSave" or "showGrid" or "alignToGrid" or "promptForProjectOnStartup"
                    or "isStandardToolbarVisible" or "isEditToolbarVisible" or "isDebugToolbarVisible"
                    or "isFormEditorToolbarVisible" or "isMinimapVisible" or "showInlayHints" or "showCodeLenses" or "showQuickFixBulb"
                    or "colorBracketsByDepth" or "showIndentGuides" or "isStickyScrollEnabled"
                    or "rdcoreWin64OnlySetOnWindows" =>
                    kind is JsonValueKind.True or JsonValueKind.False,
                _ => throw Error(file, field, "DisallowedSetting")
            };
            if (!valid)
                throw Error(file, field, "InvalidType");
        }
    }

    private static InvalidDataException Error(string file, string field, string code)
    {
        var error = new InvalidDataException(code);
        error.Data["file"] = file;
        error.Data["field"] = field;
        error.Data["code"] = code;
        return error;
    }
}
