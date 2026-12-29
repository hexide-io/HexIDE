using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using HexIDE.Profiles;
using Serilog;

namespace HexIDE.Localization;

/// <summary>
/// Loads JSON language packs and hot-swaps a merged <see cref="ResourceDictionary"/> of
/// <c>Str.*</c> keys into <see cref="Application"/>.Resources, mirroring <c>ThemeService</c>.
/// Decoupled from thread culture: system language resolution uses the UI culture captured at startup.
/// </summary>
public sealed class LocalizationService : ILocalizationService
{
    // Startup diagnostics use only shipped resources, before the Avalonia platform is initialized.
    private readonly IAssetLoader _assets = new StandardAssetLoader();
    private Func<string, Uri> _packUri = id => new Uri($"avares://HexIDE/Localization/Packs/{id}.json");

    // Captured by App.Initialize before the invariant pin; never read the pinned thread culture (#799).
    internal static CultureInfo OsUICulture { get; set; } = CultureInfo.CurrentUICulture;

    // The IDE's own English canonical pack. Loaded once, never mutated.
    private readonly Dictionary<string, string> _ideEnglish;

    // The universal fallback: the IDE's canonical English with every registered area's (#5394), rebuilt when they change.
    private Dictionary<string, string> _englishStrings;
    private int _englishVersion = -1;
    private bool _listeningToAreas;

    /// <summary>The language-pack areas read beside the IDE's own packs; the running IDE's unless a test gives its own.</summary>
    internal LanguagePackAreas Areas { get; init; } = LanguagePackAreas.Current;

    private Dictionary<string, string> English
    {
        get
        {
            var version = Areas.Version;
            if (version != _englishVersion)
            {
                var english = new Dictionary<string, string>(_ideEnglish);
                Areas.AddEnglish(english);
                _englishStrings = english;
                _englishVersion = version;
            }

            return _englishStrings;
        }
    }

    internal bool HasCanonicalKey(string key) => English.ContainsKey(key);

    // The per-user override tier, merged LAST in resolution. Optional so existing `new LocalizationService()`
    // tests still construct without it; when present, an override change live-re-applies the active language.
    private readonly IUserTranslationsService? _userTranslations;
    private readonly DistributionIdentity _identity;
    // Only what a profile may change: the constructor leaves out the rest.
    private readonly Dictionary<string, Dictionary<string, string>> _profileStrings = new(StringComparer.Ordinal);
    private const int MostKeysNamed = 5;
    private string? _profileId;

    // The active pack's effective map, including profile and user overrides.
    private Dictionary<string, string> _currentStrings;

    // The merged dictionary currently injected into Application.Resources (the "language slot").
    private ResourceDictionary? _currentLanguageDict;
    private readonly HashSet<string> _warnedNonLocalizationKeys = new(StringComparer.Ordinal);

    public string ActiveLanguage { get; private set; } = "system";

    public string ResolvedLanguage => ActiveLanguage switch
    {
        "system" => ResolveOsLanguage(),
        "pseudo" or "pseudo-rtl" => "en",
        _ => ActiveLanguage,
    };

    // "System default" (follows the OS each launch) + the file-backed packs. The two synthetic
    // pseudo-localization locales are DEVELOPER-ONLY (appended in the ctor) so end users never see them.
    public IReadOnlyList<LanguageInfo> AvailableLanguages { get; }

    public FlowDirection FlowDirection { get; private set; } = FlowDirection.LeftToRight;

    /// <summary>
    /// The application resource holding <see cref="FlowDirection"/>, swapped with the strings. A popup takes its direction
    /// from the control it opens from, so a menu opened from code, which reads left to right, reads this instead (#1944).
    /// </summary>
    public const string FlowDirectionKey = "Ide.FlowDirection";

    public event Action? LanguageChanged;

    public LocalizationService(IUserTranslationsService? userTranslations = null, IDeveloperModeService? developerMode = null,
        DistributionIdentity? identity = null)
    {
        _identity = identity ?? Distribution.Current;
        _ideEnglish = LoadEnglish();
        _englishStrings = _ideEnglish;
        _currentStrings = new Dictionary<string, string>(_ideEnglish);

        _userTranslations = userTranslations;
        if (_userTranslations != null)
            _userTranslations.OverridesChanged += OnUserOverridesChanged;

        // Pseudo (LTR/RTL) are coverage / RTL-layout dev oracles, not real languages — list them in the
        // Language dropdown ONLY in developer mode (DEBUG + --developer-mode; always false in Release), so
        // users never see them. Apply("pseudo"/"pseudo-rtl") still works for the gate/MCP automation in dev.
        List<LanguageInfo> packs = [.. LanguageManifest.Packs];
        if (developerMode?.IsEnabled == true)
        {
            packs.Add(new LanguageInfo("pseudo", "Pseudo (LTR)", "ltr"));
            packs.Add(new LanguageInfo("pseudo-rtl", "Pseudo (RTL)", "rtl"));
        }

        // Sorted by what the list shows, so that Deutsch stands under D. The same order on every machine, whatever its culture; the
        // other alphabets come after the Latin one. The "System default" sentinel always pins to the top regardless of sort.
        packs.Sort((a, b) => string.Compare(a.ListName, b.ListName, StringComparison.InvariantCultureIgnoreCase));
        AvailableLanguages =
        [
            new LanguageInfo("system", "System default", "ltr"),
            .. packs,
        ];
    }

    internal LocalizationService(ProfileSnapshot? profile, IUserTranslationsService? userTranslations = null,
        IDeveloperModeService? developerMode = null, DistributionIdentity? identity = null)
        : this(userTranslations, developerMode, identity)
    {
        if (profile == null)
            return;
        _profileId = profile.Id;
        // Which keys are canonical is decided as each layer merges, not here: an area registers after the profile loads.
        foreach (var (id, payload) in profile.LanguageOverrides)
        {
            var pack = payload.Content.Deserialize(LocalizationJsonContext.Default.LanguagePackRecord)!;
            var strings = new Dictionary<string, string>(StringComparer.Ordinal);
            var kept = new List<string>();
            foreach (var (key, value) in pack.Strings ?? [])
            {
                if (string.IsNullOrWhiteSpace(value))
                    continue;
                // Sorted here, once: every text is worked out again each time one is asked for by language.
                if (!BrandText.KeptFromProfiles(key))
                    strings[key] = value;
                else if (UserOverride(key, id) is null)
                    kept.Add(key);
            }
            _profileStrings[id] = strings;
            if (kept.Count > 0)
                Log.Warning("LocalizationService: {Count} text(s) from {Source} were ignored: {Reason}. {Keys}", kept.Count,
                    $"profile '{_profileId}' ({id})", "a profile can't change HexIDE's own questions, or what says whether to trust an add-in",
                    string.Join(", ", kept.Take(MostKeysNamed)) + (kept.Count > MostKeysNamed ? ", …" : ""));
        }
    }

    // Tests can supply fixtures from their own assembly; canonical English still comes from the product.
    internal static LocalizationService CreateWithPackUris(Func<string, Uri> packUri) =>
        new() { _packUri = packUri };

    public void Apply(string id)
    {
        if (!TryResolveMap(id, out var map, out var direction))
        {
            // Pack failed to load — fall back to the canonical pack (en).
            id = "en";
            direction = "ltr";
        }

        ActiveLanguage = id;
        _currentStrings = map;
        ListenToAreas();
        FlowDirection = direction == "rtl"
            ? Avalonia.Media.FlowDirection.RightToLeft
            : Avalonia.Media.FlowDirection.LeftToRight;

        // Swap the language slot in Application.Resources so every {DynamicResource Str.*} re-resolves.
        // Guarded so the service stays usable headless (tests read GetString off the in-memory map).
        var app = Application.Current;
        if (app != null)
        {
            if (_currentLanguageDict != null)
                app.Resources.MergedDictionaries.Remove(_currentLanguageDict);

            _currentLanguageDict = BuildResourceDictionary(map);
            _currentLanguageDict[FlowDirectionKey] = FlowDirection;
            _currentLanguageDict["Ide.Language"] = id == "system" ? ResolvedLanguage : id;
            app.Resources.MergedDictionaries.Add(_currentLanguageDict);
        }

        ApplyFlowDirection();
        LanguageChanged?.Invoke();
        Log.Debug("LocalizationService: Applied language '{Id}'", id);
    }

    public string GetString(string key)
    {
        if (_currentStrings.TryGetValue(key, out var value)) return value;
        if (English.TryGetValue(key, out var english)) return english;
        return key;
    }

    public string this[string key] => GetString(key);

    public string GetStringFrom(string packId, string key) => StringsFrom(packId)(key);

    public Func<string, string> StringsFrom(string packId)
    {
        // TryResolveMap returns the English map on failure, so map is always usable.
        TryResolveMap(packId, out var map, out _);
        var english = English;
        return key => map.TryGetValue(key, out var value) || english.TryGetValue(key, out value) ? value : key;
    }

    public string? GetPropertyDescription(string propertyName)
    {
        var key = "Str.PropDesc." + Sanitize(propertyName);
        if (_currentStrings.TryGetValue(key, out var value)) return value;
        if (English.TryGetValue(key, out var english)) return english;
        return null; // caller falls back to the English description embedded in HexIDE.Core
    }

    public IReadOnlyList<RegionInfo> RegionsFor(string languageId) =>
        LanguageManifest.Regions.TryGetValue(languageId, out var regions) ? regions : [];

    // ── Internals ────────────────────────────────────────────────

    /// <summary>
    /// Maps the OS UI culture to a pack id. Tries (1) an exact neutral-language match (<c>fr</c> → <c>fr</c>),
    /// then (2) an exact region match against <see cref="LanguageManifest.Regions"/> (<c>en-GB</c> → <c>en-GB</c>,
    /// <c>zh-CN</c> → <c>zh-CN</c>), then (3) a neutral-language match on the two-letter code (<c>fr-CD</c> →
    /// <c>fr</c>), else (4) canonical <c>en</c>. Read-only — does NOT mutate thread culture (the invariant
    /// lock set in App.Initialize stands). Backs the "system" sentinel.
    /// </summary>
    private static string ResolveOsLanguage()
    {
        var cultureName = OsUICulture.Name;                       // e.g. "en-GB", "fr-CD", "fr"

        // (1) Exact language (neutral) match — e.g. "fr" → "fr".
        foreach (var lang in LanguageManifest.Packs)
            if (string.Equals(lang.Id, cultureName, StringComparison.OrdinalIgnoreCase))
                return lang.Id;

        // (2) Exact region match — e.g. "en-GB" → "en-GB" (so a British machine gets Colour/Customise, not
        // the `en` canonical), "zh-CN" → "zh-CN". Regions with no overrides are fileless but all resolve correctly.
        foreach (var regions in LanguageManifest.Regions.Values)
            foreach (var r in regions)
                if (string.Equals(r.Id, cultureName, StringComparison.OrdinalIgnoreCase))
                    return r.Id;

        // (3) Neutral-language match — e.g. "fr-CD" → "fr" (a francophone on an unshipped region still
        // gets French).
        var twoLetter = OsUICulture.TwoLetterISOLanguageName;     // e.g. "fr"
        foreach (var lang in LanguageManifest.Packs)
            if (string.Equals(lang.Id, twoLetter, StringComparison.OrdinalIgnoreCase))
                return lang.Id;

        return "en";
    }

    /// <summary>
    /// Live-preview hook: when a user override changes, re-apply the active language only if the changed
    /// locale id is in the active chain (the resolved active id, or its neutral) — otherwise the edit was
    /// to a non-displayed culture and is saved silently. Falls out of the existing <see cref="Apply"/>
    /// hot-swap for free.
    /// </summary>
    private void OnUserOverridesChanged(string id)
    {
        if (IsIdInActiveChain(id))
            Apply(ActiveLanguage);
    }

    /// <summary>
    /// Re-applies the active language whenever an area is added or taken out, once this service has applied one, so the
    /// running IDE's text gains or loses the area's keys as a language switch would. The handler is weak: a service built
    /// for one lookup and then dropped isn't kept alive by the process-wide registry.
    /// </summary>
    private void ListenToAreas()
    {
        if (_listeningToAreas)
            return;
        _listeningToAreas = true;
        var areas = Areas;
        var self = new WeakReference<LocalizationService>(this);
        Action? handler = null;
        handler = () =>
        {
            if (self.TryGetTarget(out var service))
                service.OnAreasChanged();
            else
                areas.Changed -= handler;
        };
        areas.Changed += handler;
    }

    // An area can be registered from any thread; the language slot belongs to the UI thread.
    private void OnAreasChanged()
    {
        if (Application.Current == null || Dispatcher.UIThread.CheckAccess())
            Apply(ActiveLanguage);
        else
            Dispatcher.UIThread.Post(() => Apply(ActiveLanguage));
    }

    /// <summary>True if <paramref name="id"/> is the resolved active id or its neutral language.</summary>
    private bool IsIdInActiveChain(string id)
    {
        var activeId = ActiveLanguage == "system" ? ResolveOsLanguage() : ActiveLanguage;
        return id == activeId || id == NeutralLanguageOf(activeId);
    }

    /// <summary>
    /// Resolves a pack id to its effective string map and reading direction. <c>"system"</c> resolves to
    /// the OS-matched pack. The map is built **3-tier** — canonical <c>en</c>, then the neutral-language
    /// pack (e.g. <c>fr</c> for <c>fr-CA</c>) if one exists, then the pack itself — so a key absent from a
    /// region inherits its neutral pack, and one absent from both inherits canonical English. Profile
    /// neutral/region overrides follow the shipped layers, then user overrides. Returns false
    /// if a file pack fails to load (map is then the canonical map).
    /// </summary>
    internal bool TryResolveMap(string id, out Dictionary<string, string> map, out string direction)
    {
        var resolved = TryResolveLayers(id, out map, out direction);
        KeepProtectedStrings(id, map);
        if (!_identity.IsStock)
            BrandText.Apply(map, _identity.Name, hasRepository: _identity.RepositoryUrl is not null);
        return resolved;
    }

    /// <summary>
    /// Restores the shipped text of every <see cref="BrandText.ProtectedKeys"/> entry a profile or user override
    /// changed. That covers HexIDE's own thanks, where Jen ruled (#2746): "a whitelabelled IDE should _not_ get an API
    /// to remove HexIDE credits, only to add to them". It also covers the lines naming HexIDE's signing keys, which a
    /// product built on it must not relabel as its own (#4060).
    /// </summary>
    private void KeepProtectedStrings(string id, Dictionary<string, string> map)
    {
        // The pseudo packs are a transformation of canonical English, with no override tier to defend against.
        if (id is "pseudo" or "pseudo-rtl")
            return;

        var language = id == "system" ? ResolveOsLanguage() : id;

        foreach (var key in BrandText.ProtectedKeys)
        {
            // This runs on every resolve, and a pack is a large file to parse for a question that is nearly always no.
            if (OverrideSources(key, language) is not { Count: > 0 } sources)
                continue;

            var shipped = Shipped(key, language);
            if (map.TryGetValue(key, out var current) && current == shipped)
                continue;

            Log.Warning("LocalizationService: An override of {Key} for '{Language}' from {Sources} was ignored: {Reason}",
                key, language, string.Join(", ", sources), key == BrandText.UpstreamCreditsKey
                    ? "HexIDE's credits can be added to, not replaced"
                    : "the lines naming HexIDE's signing keys can't be relabeled");
            map[key] = shipped;
        }
    }

    /// <summary>Each override tier that supplies <paramref name="key"/> for <paramref name="language"/>, by name.</summary>
    private List<string>? OverrideSources(string key, string language)
    {
        List<string>? sources = null;
        foreach (var layer in new[] { language, NeutralLanguageOf(language) }.Distinct())
        {
            if (_profileStrings.TryGetValue(layer, out var profile) && profile.ContainsKey(key))
                (sources ??= []).Add($"profile '{_profileId}' ({layer})");
            if (_userTranslations?.GetOverrides(layer)?.ContainsKey(key) == true)
                (sources ??= []).Add($"the user's translations ({layer})");
        }

        return sources;
    }

    /// <summary>The user's own translation of <paramref name="key"/>, the region's before its neutral's, as the merge orders them.</summary>
    private string? UserOverride(string key, string language)
    {
        foreach (var layer in new[] { language, NeutralLanguageOf(language) })
            if (_userTranslations?.GetOverrides(layer) is { } overrides && overrides.TryGetValue(key, out var value))
                return value;
        return null;
    }

    private string Shipped(string key, string language)
    {
        foreach (var layer in new[] { language, NeutralLanguageOf(language) })
        {
            if (layer != "en" && LoadPackOwnStrings(layer).TryGetValue(key, out var text)
                && !string.IsNullOrWhiteSpace(text))
                return text;
        }

        return _ideEnglish.GetValueOrDefault(key, key);
    }

    private bool TryResolveLayers(string id, out Dictionary<string, string> map, out string direction)
    {
        direction = "ltr";

        if (id == "system")
            id = ResolveOsLanguage();

        if (id == "en")
        {
            // The canonical, key-complete pack (US-spelled, the de-facto neutral English). Honor user
            // overrides on `en` itself (authoring the canonical), merged last.
            map = new Dictionary<string, string>(English);
            MergeProfileOverrides("en", map);
            MergeUserOverrides("en", map);
            return true;
        }

        if (id is "pseudo" or "pseudo-rtl")
        {
            var rtl = id == "pseudo-rtl";
            var source = new Dictionary<string, string>(English);
            if (!_identity.IsStock)
                BrandText.Apply(source, _identity.Name, hasRepository: _identity.RepositoryUrl is not null);
            map = PseudoLocalizer.Transform(source, rtl);
            direction = rtl ? "rtl" : "ltr";
            return true;
        }

        try
        {
            var merged = new Dictionary<string, string>(English);
            string? direction2 = null;
            var found = false;

            // Optional neutral-language layer: for a region id "L-R", merge the neutral "L" pack first.
            var neutral = NeutralLanguageOf(id);
            if (neutral != id && PackExists(neutral))
            {
                direction2 = MergePack(neutral, merged) ?? direction2;
                found = true;
            }

            // Each area's text for the same layer (#5394). Its keys are disjoint from the IDE's, so the order between them
            // decides nothing; an area never marks an id found, and never sets the direction.
            if (neutral != id)
                Areas.AddTranslations(neutral, merged);

            // The pack itself (region or neutral). Guarded with PackExists: most region ids are now
            // fileless (the empty regional packs were deleted) and resolve through their neutral above —
            // an absent file must NOT throw, it just contributes no overrides.
            if (PackExists(id))
            {
                direction2 = MergePack(id, merged) ?? direction2;
                found = true;
            }

            Areas.AddTranslations(id, merged);

            // Profile strings use the same locale chain, below the existing per-user tier.
            if (neutral != id && MergeProfileOverrides(neutral, merged))
                found = true;
            if (MergeProfileOverrides(id, merged))
                found = true;

            // The per-user override tier, merged LAST so it beats every shipped tier — neutral first, then
            // the region id, mirroring the shipped-pack order. An UNSHIPPED culture that has only user
            // overrides still counts as resolved (found), so it does not fall back to canonical en.
            var neutralId = NeutralLanguageOf(id);
            if (neutralId != id && MergeUserOverrides(neutralId, merged))
                found = true;
            if (MergeUserOverrides(id, merged))
                found = true;

            // Neither the id nor its neutral resolved to a real pack — a genuinely unknown id. Signal
            // failure so the caller falls back to the canonical `en` (a fileless region whose neutral
            // *does* exist counts as found, so it still resolves correctly).
            if (!found)
            {
                map = merged;
                return false;
            }

            map = merged;
            direction = direction2 ?? "ltr";
            return true;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "LocalizationService: Failed to load language pack '{Id}', falling back to English", id);
            map = new Dictionary<string, string>(English);
            return false;
        }
    }

    private bool MergeProfileOverrides(string id, Dictionary<string, string> into)
    {
        if (!_profileStrings.TryGetValue(id, out var strings) || strings.Count == 0)
            return false;
        var english = English;
        foreach (var (key, value) in strings)
            if (english.ContainsKey(key) && !BrandText.KeptFromProfiles(key)
                && UserTranslationsService.PreservesPlaceholders(english, key, value))
                into[key] = value;
        return true;
    }

    /// <summary>Merges the user override tier for <paramref name="packId"/> into <paramref name="into"/>
    /// (last-writer-wins). Returns whether any override was applied — so the caller can mark an otherwise
    /// unshipped culture as resolved.</summary>
    private bool MergeUserOverrides(string packId, Dictionary<string, string> into)
    {
        var overrides = _userTranslations?.GetOverrides(packId);
        if (overrides is null || overrides.Count == 0)
            return false;
        foreach (var (k, v) in overrides)
            into[k] = v;
        return true;
    }

    /// <summary>Loads pack <paramref name="id"/> and merges its overrides into <paramref name="into"/>;
    /// returns the pack's declared direction (or null). An empty pack is valid — it merges nothing.</summary>
    private string? MergePack(string id, Dictionary<string, string> into)
    {
        var pack = LoadPack(id);
        if (pack.Strings is not null)
            foreach (var (k, v) in pack.Strings)
                into[k] = v;
        return pack.Direction;
    }

    /// <summary>
    /// Region → neutral-pack mappings where the neutral is NOT just the language prefix. Chinese splits by
    /// <em>script</em>, not region: Simplified regions inherit <c>zh-Hans</c> and Traditional regions
    /// inherit <c>zh-Hant</c> (never the bare <c>zh</c>, which would mix the two scripts).
    /// </summary>
    private static readonly Dictionary<string, string> ScriptNeutrals = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zh-CN"] = "zh-Hans", ["zh-SG"] = "zh-Hans",
        ["zh-TW"] = "zh-Hant", ["zh-HK"] = "zh-Hant", ["zh-MO"] = "zh-Hant",
    };

    /// <summary>The neutral pack a region inherits: a script neutral for Chinese (see
    /// <see cref="ScriptNeutrals"/>), else the language prefix (<c>fr</c> from <c>fr-CA</c>), else the id
    /// itself when it has no region part.</summary>
    internal static string NeutralLanguageOf(string id)
    {
        if (ScriptNeutrals.TryGetValue(id, out var scriptNeutral))
            return scriptNeutral;
        var dash = id.IndexOf('-');
        return dash > 0 ? id[..dash] : id;
    }

    private bool PackExists(string id) =>
        _assets.Exists(_packUri(id));

    private LanguagePackRecord LoadPack(string id)
    {
        var uri = _packUri(id);
        using var stream = _assets.Open(uri);
        return JsonSerializer.Deserialize(stream, LocalizationJsonContext.Default.LanguagePackRecord)
               ?? throw new InvalidOperationException($"Language pack '{id}' deserialized to null.");
    }

    private Dictionary<string, string> LoadEnglish()
    {
        try
        {
            return LoadPack("en").Strings ?? new Dictionary<string, string>();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "LocalizationService: Failed to load canonical pack (en.json)");
            return new Dictionary<string, string>();
        }
    }

    /// <inheritdoc />
    public IReadOnlySet<string> ShippedOwnChainKeys(string id)
    {
        // en is the canonical itself — by definition nothing is an "en-only" fallback above it.
        if (id == "en")
            return new HashSet<string>();

        // The keys the From culture's OWN shipped chain (region ∪ neutral) actually defines — EXCLUDING the
        // canonical en. A key not in this set is "secretly English" (the red-fallback rule). When the neutral
        // IS en (e.g. en-GB), the neutral contributes nothing: en-GB is red wherever it doesn't override en.
        var neutral = NeutralLanguageOf(id);
        var keys = new HashSet<string>();
        if (neutral != "en")
        {
            keys.UnionWith(LoadPackOwnStrings(neutral).Keys);
            Areas.AddOwnKeys(neutral, keys);
        }
        if (id != neutral)
        {
            keys.UnionWith(LoadPackOwnStrings(id).Keys);
            Areas.AddOwnKeys(id, keys);
        }
        return keys;
    }

    /// <summary>The keys this pack file (id only — not its chain) declares, or empty if it has no file.</summary>
    private Dictionary<string, string> LoadPackOwnStrings(string id)
    {
        if (!PackExists(id))
            return new Dictionary<string, string>();
        try
        {
            return LoadPack(id).Strings ?? new Dictionary<string, string>();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "LocalizationService: Failed to load pack '{Id}' for own-key scan", id);
            return new Dictionary<string, string>();
        }
    }

    /// <summary>
    /// Pushes the active reading direction onto the open top-level windows so the IDE chrome mirrors
    /// for RTL packs. The form-designer canvas is locked to LeftToRight in FormEditView.axaml (the form
    /// being designed has its own direction; it is not IDE chrome), mirroring the Light-theme lock there.
    /// </summary>
    private void ApplyFlowDirection()
    {
        switch (Application.Current?.ApplicationLifetime)
        {
            case IClassicDesktopStyleApplicationLifetime desktop:
                foreach (var window in desktop.Windows)
                    window.FlowDirection = FlowDirection;
                break;
            case ISingleViewApplicationLifetime { MainView: { } mainView }:
                mainView.FlowDirection = FlowDirection;
                break;
        }
    }

    private ResourceDictionary BuildResourceDictionary(Dictionary<string, string> strings)
    {
        var dict = new ResourceDictionary();
        foreach (var (key, value) in strings)
        {
            if (key.StartsWith("Str.", StringComparison.Ordinal))
                dict[key] = value;
            else if (_warnedNonLocalizationKeys.Add(key))
                Log.Warning("LocalizationService: Skipped key {Key} outside Str.* when applying language '{Id}'",
                    key, ActiveLanguage);
        }
        DockStrings.Populate(dict, this);
        return dict;
    }

    /// <summary>Strips non-identifier characters so e.g. "(Name)" → "Name" for the PropDesc key.</summary>
    private static string Sanitize(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
            if (char.IsLetterOrDigit(c) || c == '_')
                sb.Append(c);
        return sb.ToString();
    }
}
