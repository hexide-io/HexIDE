using System.Text.Json;
using System.Text.RegularExpressions;
using HexIDE.Addins;

namespace HexIDE.Integration.Tests.Addins;

/// <summary>
/// #3411 task 2.13: a provider can't reach a consent or trust view's strings. <see cref="RegistrationGrantsTests"/> reads
/// the keys three of those views name in their markup. This reads every surface a person decides trust from, the revoked
/// add-in notice and Options → Add-Ins included, and the keys their view models read in code as well, then checks each
/// key against both ways a provider supplies text and resources.
/// </summary>
public partial class TrustSurfaceKeysTests
{
    // Each view, under IDE/HexIDE/Forms/Views, with the view model whose source reads the rest of its text.
    private static readonly (string View, string ViewModel)[] Surfaces =
    [
        ("AddinConsentDialog.axaml", "AddinConsentDialogViewModel.cs"),
        ("TrustChainView.axaml", "TrustChainViewModel.cs"),
        ("WorkspaceArtifactConsentView.axaml", "WorkspaceArtifactConsentViewModel.cs"),
        ("AddinRevokedNotice.axaml", "AddinRevokedNoticeViewModel.cs"),
        ("AddinNotLoadedNotice.axaml", "AddinNotLoadedNoticeViewModel.cs"),
        (Path.Combine("Options", "AddinOptionsPageView.axaml"), Path.Combine("Options", "AddinOptionsPageViewModel.cs")),
        (Path.Combine("Options", "AddinsOverviewPageView.axaml"), Path.Combine("Options", "AddinsOverviewPageViewModel.cs")),
    ];

    [GeneratedRegex(@"\{(?:Dynamic|Static)Resource\s+(?:ResourceKey=)?([A-Za-z_][\w.]*)\s*\}")]
    private static partial Regex ResourceReference();

    // A whole key in a string literal. A literal ending in '.' is a prefix a name is added to at run time, which
    // RegistrationGrantsTests' families-read-by-name test covers; it's left out here.
    [GeneratedRegex(@"""(Str\.[A-Za-z0-9_]+(?:\.[A-Za-z0-9_]+)+)""")]
    private static partial Regex KeyLiteral();

    private static string Repo(params string[] path) => Path.Combine([RepoTree.Root(), .. path]);

    private static IReadOnlyList<string> ResourceKeysTheSurfacesRead() => Surfaces
        .SelectMany(surface => ResourceReference().Matches(File.ReadAllText(Repo("IDE", "HexIDE", "Forms", "Views", surface.View)))
            .Select(match => match.Groups[1].Value))
        .Distinct().ToList();

    private static IReadOnlyList<string> TextKeysTheSurfacesRead() => Surfaces
        .SelectMany(surface => KeyLiteral().Matches(File.ReadAllText(Repo("IDE", "HexIDE", "Forms", "ViewModels", surface.ViewModel)))
            .Select(match => match.Groups[1].Value))
        .Concat(ResourceKeysTheSurfacesRead().Where(key => key.StartsWith("Str.", StringComparison.Ordinal)))
        .Distinct().ToList();

    private static IReadOnlySet<string> PackKeys(params string[] path) =>
        JsonDocument.Parse(File.ReadAllText(Repo(path))).RootElement.GetProperty("strings").EnumerateObject()
            .Select(property => property.Name).ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void Every_surface_and_its_view_model_is_read()
    {
        // A pattern or a path that matched nothing would pass every test below.
        var text = TextKeysTheSurfacesRead();
        text.Should().Contain("Str.Dialog.AddinConsent.Allow", "the consent dialog's markup");
        text.Should().Contain("Str.Dialog.AddinConsent.Vm.VerifiedPublisher", "the consent dialog's view model");
        text.Should().Contain("Str.Dialog.AddinRevoked.Body", "the revoked notice's view model");
        text.Should().Contain("Str.LspArtifact.Prompt", "the workspace file consent's view model");
        text.Should().Contain(key => key.StartsWith("Str.Options.Addin", StringComparison.Ordinal), "Options → Add-Ins");
        ResourceKeysTheSurfacesRead().Should().Contain("WarningBannerBackgroundBrush");
    }

    [Fact]
    public void No_grant_covers_a_key_any_trust_surface_reads()
    {
        var text = TextKeysTheSurfacesRead();
        var resources = ResourceKeysTheSurfacesRead();
        foreach (var grant in RegistrationGrants.All)
        {
            text.Where(grant.CoversLanguagePackKey).Should().BeEmpty(
                $"{grant.OwnerId}'s language packs must not reach what a person reads before trusting something");
            resources.Concat(text).Where(grant.CoversResourceKey).Should().BeEmpty(
                $"{grant.OwnerId}'s resources must not reach what a person reads before trusting something");
        }
    }

    [Fact]
    public void Every_text_key_a_trust_surface_reads_is_the_IDEs_own()
    {
        // A language pack area is refused any key the IDE's canonical pack defines, whatever its grant says. A key a trust
        // surface reads that the IDE doesn't define is one an area could supply.
        var ide = PackKeys("IDE", "HexIDE", "Localization", "Packs", "en.json");

        TextKeysTheSurfacesRead().Where(key => !ide.Contains(key)).Should().BeEmpty(
            "every key a trust surface reads must be defined by the IDE, so that no provider's pack area can hold it");
    }

    [Fact]
    public void The_providers_own_pack_holds_none_of_them()
    {
        var provider = PackKeys("IDE", "HexIDE.Runtime", "Localization", "Packs", "en.json");

        TextKeysTheSurfacesRead().Where(provider.Contains).Should().BeEmpty();
    }
}
