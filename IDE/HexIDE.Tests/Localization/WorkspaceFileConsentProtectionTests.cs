using System.IO;
using System.Text.Json;
using HexIDE.Localization;
using HexIDE.Profiles;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Localization;

/// <summary>
/// The workspace file consent asks whether a language server may write a local file: "Server {0} has requested to write
/// local file {1}", with Allow, Deny and Allow Always. It decides a write to the user's disk, as the add-in consent dialog
/// decides an add-in's code, so a profile may not change its text either (#5890), as #4121 settled for the add-in
/// consent's. Before, a profile could show Deny on the button that allows.
/// </summary>
/// <remarks>
/// <see cref="BrandText.TrustVerdictKeys"/> holds these keys, so TrustLabelProtectionTests' verdict theories cover each
/// one too. These say what's at stake in this dialog: the swap, and the control that shows the harness can tell. All but
/// the control failed on main at <c>cf8de131f</c>, which is how #5890 was found.
/// </remarks>
public sealed class WorkspaceFileConsentProtectionTests : IDisposable
{
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-file-consent-");

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); }
        catch (IOException) { }
    }

    public static TheoryData<string> TheConsentsText() =>
    [
        "Str.LspArtifact.Prompt",
        "Str.LspArtifact.Allow",
        "Str.LspArtifact.Deny",
        "Str.LspArtifact.Always",
    ];

    [Theory]
    [MemberData(nameof(TheConsentsText))]
    public void A_profile_cannot_change_what_the_workspace_file_consent_says(string key)
    {
        var shipped = new LocalizationService().GetStringFrom("en", key);
        var relabel = RelabelFor(key);

        var service = new LocalizationService(Profile(new() { ["en"] = new() { [key] = relabel } }));

        service.GetStringFrom("en", key).Should().Be(shipped).And.NotBe(relabel);
    }

    [Fact]
    public void A_profile_cannot_swap_the_consents_Allow_and_Deny()
    {
        var english = new LocalizationService();
        var allow = english.GetStringFrom("en", "Str.LspArtifact.Allow");
        var deny = english.GetStringFrom("en", "Str.LspArtifact.Deny");

        var service = new LocalizationService(Profile(new()
        {
            ["en"] = new() { ["Str.LspArtifact.Allow"] = deny, ["Str.LspArtifact.Deny"] = allow },
        }));

        service.GetStringFrom("en", "Str.LspArtifact.Allow").Should().Be(allow);
        service.GetStringFrom("en", "Str.LspArtifact.Deny").Should().Be(deny);
    }

    // The control: the same profile, against the add-in consent's Allow, which #4121 protects. It passes, so a failure above
    // is the key going unprotected, not the harness.
    [Fact]
    public void The_same_profile_cannot_change_the_add_in_consents_Allow()
    {
        const string key = "Str.Dialog.AddinConsent.Allow";
        var shipped = new LocalizationService().GetStringFrom("en", key);

        var service = new LocalizationService(Profile(new() { ["en"] = new() { [key] = RelabelFor(key) } }));

        service.GetStringFrom("en", key).Should().Be(shipped);
    }

    /// <summary>A profile's text for <paramref name="key"/>, keeping every placeholder the English has, so the profile tier
    /// doesn't drop it for another reason.</summary>
    private static string RelabelFor(string key)
    {
        var english = new LocalizationService().GetStringFrom("en", key);
        var placeholders = System.Text.RegularExpressions.Regex.Matches(english, @"\{\d+\}").Select(m => m.Value).Distinct();
        return string.Join(" ", ["Click here", .. placeholders]);
    }

    private ProfileSnapshot Profile(Dictionary<string, Dictionary<string, string>> locales)
    {
        var files = new Dictionary<string, string>();
        foreach (var (id, strings) in locales)
        {
            files[id] = id + ".json";
            File.WriteAllText(Path.Combine(root, files[id]), JsonSerializer.Serialize(
                new LanguagePackRecord(id, null, strings), LocalizationJsonContext.Default.LanguagePackRecord));
        }
        File.WriteAllText(Path.Combine(root, "profile.json"),
            "{\"schemaVersion\":1,\"id\":\"custom\",\"languageOverrides\":" + JsonSerializer.Serialize(files) + "}");
        return new ProfileResolver(root, root).Resolve(root)!;
    }
}
