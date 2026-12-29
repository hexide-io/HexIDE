using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace HexIDE.Localization;

/// <summary>
/// A language pack as stored on disk (<c>avares://HexIDE/Localization/Packs/{id}.json</c>).
/// Real packs are merged over the English canonical pack at load, so they need only list their
/// overrides; any missing key inherits English.
/// </summary>
public record LanguagePackRecord(
    string Name,
    string? Direction,
    Dictionary<string, string>? Strings
);

/// <summary>A selectable language for the Options Language combo (one per distinct translation).</summary>
/// <param name="Id">Neutral pack id (filename stem, e.g. <c>"en"</c>, <c>"fr"</c>, <c>"zh-Hans"</c>; or a
/// synthetic id like <c>"system"</c>/<c>"pseudo"</c>).</param>
/// <param name="DisplayName">The language's English name (e.g. "French"), which its pack's <c>name</c> repeats.</param>
/// <param name="Direction"><c>"ltr"</c> or <c>"rtl"</c>.</param>
public record LanguageInfo(string Id, string DisplayName, string Direction)
{
    /// <summary>
    /// What the Language list shows: the language's own name and then the English one, "Français – French" (#8544). Whoever can't read
    /// the language HexIDE is in finds their own by the first. The second is for everybody else, and for a machine that has no letters
    /// for the first.
    /// </summary>
    public string ListName => LanguageManifest.OwnNames.TryGetValue(Id, out var own) && own != DisplayName ? $"{own} – {DisplayName}" : DisplayName;
}

/// <summary>A region under a language, shown in the dependent Region combo.</summary>
/// <param name="Id">The region pack id (e.g. <c>"fr-FR"</c>, <c>"en-GB"</c>). Usually fileless — it
/// resolves through its neutral via the 3-tier fallback; only a few (e.g. <c>en-GB</c>) ship a real pack.</param>
/// <param name="DisplayName">Region name shown in the combo (e.g. "France").</param>
public record RegionInfo(string Id, string DisplayName);

[JsonSerializable(typeof(LanguagePackRecord))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal partial class LocalizationJsonContext : JsonSerializerContext { }

/// <summary>
/// Static registry of the shipped translations. <c>avares://</c> has no trim/AOT-safe directory
/// enumeration, so packs are registered here — mirroring <c>ThemeService.AvailableThemes</c> and
/// <c>KeymapService.AvailableKeymaps</c>.
/// <para><see cref="Packs"/> is the <b>Language</b> combo (one entry per distinct translation; the neutral
/// id is the key-complete or merge-over base). <see cref="Regions"/> is the dependent <b>Region</b> combo,
/// a data-driven map keyed by neutral id — most region ids are <i>fileless</i> and resolve through their
/// neutral via the 3-tier fallback; only a few (e.g. <c>en-GB</c>) ship a real pack. The synthetic
/// pseudo-localization entries are appended by <see cref="LocalizationService"/>.</para>
/// Adding a language = drop <c>{id}.json</c> in <c>Packs/</c> + one line in <see cref="Packs"/> + its own name in
/// <see cref="OwnNames"/> (+ its regions in <see cref="Regions"/>). See docs/localization-regions.md for the curated catalog.
/// </summary>
internal static class LanguageManifest
{
    // One entry per distinct translation (the Language combo). `en` is the canonical, key-complete pack
    // (US-spelled, the de-facto neutral English); every other pack merges over it. Chinese ships two
    // *script* neutrals (Hans/Hant), not a bare `zh`.
    internal static readonly IReadOnlyList<LanguageInfo> Packs =
    [
        new LanguageInfo("en", "English", "ltr"),
        new LanguageInfo("fr", "French", "ltr"),
        new LanguageInfo("ar", "Arabic", "rtl"),
        new LanguageInfo("zh-Hans", "Chinese (Simplified)", "ltr"),
        new LanguageInfo("zh-Hant", "Chinese (Traditional)", "ltr"),
        new LanguageInfo("de", "German", "ltr"),
        new LanguageInfo("es", "Spanish", "ltr"),
        new LanguageInfo("ca", "Catalan", "ltr"),
        new LanguageInfo("gl", "Galician", "ltr"),
        new LanguageInfo("ja", "Japanese", "ltr"),
        new LanguageInfo("he", "Hebrew", "rtl"),
        new LanguageInfo("bg", "Bulgarian", "ltr"),
        new LanguageInfo("cs", "Czech", "ltr"),
        new LanguageInfo("hr", "Croatian", "ltr"),
        new LanguageInfo("sk", "Slovak", "ltr"),
        new LanguageInfo("it", "Italian", "ltr"),
        new LanguageInfo("ko", "Korean", "ltr"),
        new LanguageInfo("ru", "Russian", "ltr"),
        new LanguageInfo("uk", "Ukrainian", "ltr"),
        new LanguageInfo("pl", "Polish", "ltr"),
        new LanguageInfo("pt", "Portuguese", "ltr"),
        new LanguageInfo("tr", "Turkish", "ltr"),
        new LanguageInfo("th", "Thai", "ltr"),
        // Batch 2 — ordered by developer-community size (see openspec/specs/language-packs/spec.md).
        new LanguageInfo("id", "Indonesian", "ltr"),
        new LanguageInfo("vi", "Vietnamese", "ltr"),
        new LanguageInfo("nl", "Dutch", "ltr"),
        new LanguageInfo("sv", "Swedish", "ltr"),
        new LanguageInfo("el", "Greek", "ltr"),
        new LanguageInfo("nb", "Norwegian Bokmål", "ltr"),
        new LanguageInfo("da", "Danish", "ltr"),
        new LanguageInfo("fi", "Finnish", "ltr"),
        new LanguageInfo("et", "Estonian", "ltr"),
        new LanguageInfo("sr-Latn", "Serbian (Latin)", "ltr"),
        new LanguageInfo("ro", "Romanian", "ltr"),
        new LanguageInfo("hu", "Hungarian", "ltr"),
        new LanguageInfo("sl", "Slovenian", "ltr"),
        new LanguageInfo("lt", "Lithuanian", "ltr"),
        new LanguageInfo("lv", "Latvian", "ltr"),
        new LanguageInfo("eu", "Basque", "ltr"),
    ];

    // What each language is called in itself, for the Language list (#8544). Every one of Packs has one. With a capital, as a list has it,
    // though French, Czech and others write the word small in a sentence.
    internal static readonly IReadOnlyDictionary<string, string> OwnNames =
        new Dictionary<string, string>
        {
            ["en"] = "English", ["fr"] = "Français", ["ar"] = "العربية", ["zh-Hans"] = "简体中文",
            ["zh-Hant"] = "繁體中文", ["de"] = "Deutsch", ["es"] = "Español", ["ca"] = "Català",
            ["gl"] = "Galego", ["ja"] = "日本語", ["he"] = "עברית", ["bg"] = "Български",
            ["cs"] = "Čeština", ["hr"] = "Hrvatski", ["sk"] = "Slovenčina", ["it"] = "Italiano",
            ["ko"] = "한국어", ["ru"] = "Русский", ["uk"] = "Українська", ["pl"] = "Polski",
            ["pt"] = "Português", ["tr"] = "Türkçe", ["th"] = "ไทย", ["id"] = "Bahasa Indonesia",
            ["vi"] = "Tiếng Việt", ["nl"] = "Nederlands", ["sv"] = "Svenska", ["el"] = "Ελληνικά",
            ["nb"] = "Norsk bokmål", ["da"] = "Dansk", ["fi"] = "Suomi", ["et"] = "Eesti",
            ["sr-Latn"] = "Srpski (latinica)", ["ro"] = "Română", ["hu"] = "Magyar", ["sl"] = "Slovenščina",
            ["lt"] = "Lietuvių", ["lv"] = "Latviešu", ["eu"] = "Euskara",
        };

    // Regions under each language (the dependent Region combo), keyed by neutral id. The VM prepends a
    // synthetic "(Standard)" entry (the bare neutral). Only regions with terminology overrides ship a
    // real pack; the rest resolve through their neutral via 3-tier fallback (Chinese region → script
    // neutral). Listed for UI consistency + "we support this region" signal.
    internal static readonly IReadOnlyDictionary<string, IReadOnlyList<RegionInfo>> Regions =
        new Dictionary<string, IReadOnlyList<RegionInfo>>
        {
            ["en"] =
            [
                new("en-US", "United States"), new("en-GB", "United Kingdom"), new("en-CA", "Canada"),
                new("en-AU", "Australia"), new("en-IN", "India"), new("en-NG", "Nigeria"),
                new("en-PH", "Philippines"), new("en-ZA", "South Africa"), new("en-IE", "Ireland"),
                new("en-NZ", "New Zealand"), new("en-SG", "Singapore"),
            ],
            ["fr"] =
            [
                new("fr-FR", "France"), new("fr-CA", "Canada"), new("fr-BE", "Belgium"),
                new("fr-CH", "Switzerland"), new("fr-LU", "Luxembourg"), new("fr-MC", "Monaco"),
                new("fr-CD", "Congo [DRC]"), new("fr-CI", "Côte d’Ivoire"), new("fr-SN", "Senegal"),
                new("fr-CM", "Cameroon"), new("fr-MA", "Morocco"), new("fr-DZ", "Algeria"),
                new("fr-HT", "Haiti"),
            ],
            ["ar"] =
            [
                new("ar-SA", "Saudi Arabia"), new("ar-EG", "Egypt"), new("ar-AE", "U.A.E."),
                new("ar-MA", "Morocco"), new("ar-DZ", "Algeria"), new("ar-IQ", "Iraq"),
                new("ar-KW", "Kuwait"), new("ar-QA", "Qatar"), new("ar-BH", "Bahrain"),
                new("ar-OM", "Oman"), new("ar-JO", "Jordan"), new("ar-LB", "Lebanon"),
                new("ar-YE", "Yemen"), new("ar-SY", "Syria"), new("ar-TN", "Tunisia"),
                new("ar-LY", "Libya"), new("ar-SD", "Sudan"), new("ar-PS", "Palestinian Authority"),
            ],
            ["zh-Hans"] = [new("zh-CN", "China"), new("zh-SG", "Singapore")],
            ["zh-Hant"] = [new("zh-TW", "Taiwan"), new("zh-HK", "Hong Kong"), new("zh-MO", "Macau")],
            ["de"] =
            [
                new("de-DE", "Germany"), new("de-AT", "Austria"), new("de-CH", "Switzerland"),
                new("de-LU", "Luxembourg"), new("de-LI", "Liechtenstein"), new("de-BE", "Belgium"),
            ],
            ["es"] =
            [
                new("es-ES", "Spain"), new("es-MX", "Mexico"), new("es-AR", "Argentina"),
                new("es-CO", "Colombia"), new("es-CL", "Chile"), new("es-US", "United States"),
                new("es-PE", "Peru"), new("es-VE", "Venezuela"), new("es-EC", "Ecuador"),
                new("es-GT", "Guatemala"), new("es-DO", "Dominican Republic"), new("es-CR", "Costa Rica"),
                new("es-PR", "Puerto Rico"), new("es-BO", "Bolivia"), new("es-CU", "Cuba"),
                new("es-GQ", "Equatorial Guinea"), new("es-HN", "Honduras"), new("es-NI", "Nicaragua"),
                new("es-PA", "Panama"), new("es-PY", "Paraguay"), new("es-SV", "El Salvador"),
                new("es-UY", "Uruguay"),
            ],
            ["gl"] = [new("gl-ES", "Spain")],
            ["ja"] = [new("ja-JP", "Japan")],
            ["he"] = [new("he-IL", "Israel")],
            ["bg"] = [new("bg-BG", "Bulgaria")],
            ["cs"] = [new("cs-CZ", "Czechia")],
            ["hr"] = [new("hr-HR", "Croatia")],
            ["sk"] = [new("sk-SK", "Slovakia")],
            ["it"] = [new("it-IT", "Italy"), new("it-CH", "Switzerland"), new("it-SM", "San Marino")],
            ["ko"] = [new("ko-KR", "Korea"), new("ko-KP", "North Korea")],
            ["ru"] =
            [
                new("ru-RU", "Russia"), new("ru-UA", "Ukraine"), new("ru-KZ", "Kazakhstan"),
                new("ru-BY", "Belarus"), new("ru-KG", "Kyrgyzstan"),
            ],
            ["uk"] = [new("uk-UA", "Ukraine")],
            ["pl"] = [new("pl-PL", "Poland")],
            ["pt"] =
            [
                new("pt-BR", "Brazil"), new("pt-PT", "Portugal"), new("pt-AO", "Angola"),
                new("pt-MZ", "Mozambique"), new("pt-CV", "Cabo Verde"), new("pt-GW", "Guinea-Bissau"),
                new("pt-ST", "São Tomé & Príncipe"), new("pt-TL", "Timor-Leste"),
                new("pt-GQ", "Equatorial Guinea"),
            ],
            ["tr"] = [new("tr-TR", "Türkiye"), new("tr-CY", "Cyprus")],
            ["th"] = [new("th-TH", "Thailand")],
            ["id"] = [new("id-ID", "Indonesia")],
            ["vi"] = [new("vi-VN", "Vietnam")],
            ["nl"] = [new("nl-NL", "Netherlands"), new("nl-BE", "Belgium"), new("nl-SR", "Suriname")],
            ["sv"] = [new("sv-SE", "Sweden"), new("sv-FI", "Finland")],
            ["el"] = [new("el-GR", "Greece"), new("el-CY", "Cyprus")],
            ["nb"] = [new("nb-NO", "Norway")],
            ["da"] = [new("da-DK", "Denmark")],
            ["fi"] = [new("fi-FI", "Finland")],
            ["et"] = [new("et-EE", "Estonia")],
            ["ro"] = [new("ro-RO", "Romania"), new("ro-MD", "Moldova")],
            ["hu"] = [new("hu-HU", "Hungary")],
            ["sl"] = [new("sl-SI", "Slovenia")],
            ["lt"] = [new("lt-LT", "Lithuania")],
            ["lv"] = [new("lv-LV", "Latvia")],
        };
}
