using System;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.Localization;

namespace HexIDE.Tests.ViewModels.Options;

public class AddinPageLocalizationTests
{
    [AvaloniaTheory]
    [InlineData("de")]
    [InlineData("pseudo")]
    public void All_statuses_and_page_strings_follow_the_active_pack(string language)
    {
        var localization = new LocalizationService();
        localization.Apply(language);
        var registry = Substitute.For<IAddinRegistry>();
        var info = new AddinInfo("/a", "", "", "1.2", "Author");
        using var page = new AddinOptionsPageViewModel(registry, info, localization: localization);
        foreach (var status in Enum.GetValues<AddinStatus>())
        {
            page.Status = status;
            var key = "Str.Options.Addin.Status." + status;
            localization.GetString(key).Should().NotBe(key);
            page.StatusText.Should().Be(localization.GetString(key));
        }
        using var signed = new AddinOptionsPageViewModel(registry, info with { Publisher = "Publisher" }, localization: localization);
        signed.Publisher.Should().Be(string.Format(localization.GetString("Str.Options.Addin.PublisherVerified"), "Publisher"));
        page.Publisher.Should().Be(localization.GetString("Str.Options.Addin.PublisherNotVerified"));
        page.Title.Should().Be(localization.GetString("Str.Options.Addin.Unnamed"));
        page.Description.Should().Be(localization.GetString("Str.Options.Addin.NoDescription"));
        foreach (var status in new[] { AddinStatus.Loaded, AddinStatus.Disabled, AddinStatus.ConsentDenied, AddinStatus.AwaitingConsent, AddinStatus.DeveloperUnsigned, AddinStatus.Untrusted })
        {
            page.Status = status;
            page.ToggleLabel.Should().Be(localization.GetString("Str.Options.Addin." + (status == AddinStatus.Disabled ? "Activate" : "Deactivate")));
            var consent = status switch { AddinStatus.Loaded or AddinStatus.DeveloperUnsigned => "ConsentAllowed", AddinStatus.ConsentDenied => "ConsentBlocked", AddinStatus.AwaitingConsent => "ConsentAwaiting", _ => null };
            page.ConsentText.Should().Be(consent is null ? "—" : localization.GetString("Str.Options.Addin." + consent));
        }
    }

    [AvaloniaTheory]
    [InlineData("de")]
    [InlineData("pseudo")]
    public void Open_page_notifies_on_switch_preserves_manifest_and_unsubscribes(string language)
    {
        var localization = new LocalizationService();
        localization.Apply("en");
        var registry = Substitute.For<IAddinRegistry>();
        var info = new AddinInfo("/a", "Signed title", "Signed description", "1.2", "Signed author", "Publisher");
        using var page = new AddinOptionsPageViewModel(registry, info, localization: localization);
        var changed = new List<string?>();
        page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        var before = page.Publisher;
        localization.Apply(language);
        page.Publisher.Should().Be(string.Format(localization.GetString("Str.Options.Addin.PublisherVerified"), "Publisher")).And.NotBe(before);
        changed.Should().Contain(new[] { "Title", "Description", "Publisher", "StatusText", "ToggleLabel", "ConsentText", "TrustChain" });
        page.Title.Should().Be(info.Title);
        page.Description.Should().Be(info.Description);
        page.Version.Should().Be(info.Version);
        page.Author.Should().Be(info.Author);
        page.Dispose();
        changed.Clear();
        localization.Apply("pseudo");
        changed.Should().BeEmpty();
    }
    // #7757: a refused add-in isn't a developer build, and may well be signed.
    [AvaloniaTheory]
    [InlineData(AddinStatus.DeveloperUnsigned, null, "PublisherUnsigned")]
    [InlineData(AddinStatus.DeveloperUnsigned, "ABCD 1234", "PublisherNotVerified")]
    [InlineData(AddinStatus.Untrusted, null, "PublisherNotVerified")]
    [InlineData(AddinStatus.Untrusted, "ABCD 1234", "PublisherNotVerified")]
    [InlineData(AddinStatus.Incompatible, null, "PublisherNotVerified")]
    [InlineData(AddinStatus.Error, null, "PublisherNotVerified")]
    public void The_publisher_line_says_unsigned_only_for_a_developer_build(AddinStatus status, string? root, string key)
    {
        var localization = new LocalizationService();
        localization.Apply("en");
        var registry = Substitute.For<IAddinRegistry>();
        registry.GetStatus("/a").Returns(status);

        using var page = new AddinOptionsPageViewModel(registry, new AddinInfo("/a", "Title", "", "1", "Claimed Author")
            { UnrecognisedRootFingerprint = root }, localization: localization);

        page.Publisher.Should().Be(localization.GetString("Str.Options.Addin." + key)).And.NotContain("Claimed");
    }

    [AvaloniaTheory]
    [InlineData("de")]
    [InlineData("pseudo")]
    public void Trust_reasons_and_every_computed_label_change_while_open(string language)
    {
        var localization = new LocalizationService();
        var registry = Substitute.For<IAddinRegistry>();
        foreach (var status in Enum.GetValues<AddinStatus>())
        {
            localization.Apply("en");
            registry.GetStatus("/a").Returns(status);
            using var page = new AddinOptionsPageViewModel(registry, new AddinInfo("/a", "", "", "", ""), localization: localization);
            var changes = new List<string?>();
            page.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
            var before = new[] { page.Title, page.Description, page.Publisher, page.ToggleLabel, page.ConsentText, page.StatusText, page.TrustChain.UnavailableReason };
            localization.Apply(language);
            var after = new[] { page.Title, page.Description, page.Publisher, page.ToggleLabel, page.ConsentText, page.StatusText, page.TrustChain.UnavailableReason };
            for (var n = 0; n < before.Length; n++)
                if (before[n] is not null && before[n] != "—") after[n].Should().NotBe(before[n]);
            changes.Should().Contain(new[] { "Title", "Description", "Publisher", "ToggleLabel", "ConsentText", "StatusText", "TrustChain" });
            var trustKey = status switch { AddinStatus.DeveloperUnsigned => "TrustUnsigned", AddinStatus.Untrusted => "TrustUnverified", _ => null };
            page.TrustChain.UnavailableReason.Should().Be(trustKey is null ? null : localization.GetString("Str.Options.Addin." + trustKey));
            page.Status = AddinStatus.Disabled;
            page.TrustChain.UnavailableReason.Should().Be(trustKey is null ? null : localization.GetString("Str.Options.Addin." + trustKey));
        }
    }

    [AvaloniaTheory]
    [InlineData(AddinStatus.Incompatible, "Str.Addins.Incompatible")]
    [InlineData(AddinStatus.Error, "Str.Addins.DuplicateId")]
    [InlineData(AddinStatus.Error, "Str.Addins.ChangedAfterVerification")]
    public void Load_messages_format_facts_in_the_display_language(AddinStatus status, string key)
    {
        var localization = new LocalizationService();
        localization.Apply("en");
        object[] arguments = key == "Str.Addins.Incompatible" ? [3, "999.0", 2, "0.2.0"] : key == "Str.Addins.DuplicateId" ? ["com.example.test", "/owner"] : [];
        var message = new AddinMessage(key, arguments);
        var original = string.Format(localization.GetString(key), arguments);
        var info = new AddinInfo("/a", "Title", "Description", "1", "Author")
        {
            CompatibilityError = status == AddinStatus.Incompatible ? original : null,
            CompatibilityMessage = status == AddinStatus.Incompatible ? message : null,
            LoadError = status == AddinStatus.Error ? message : null,
        };
        var registry = Substitute.For<IAddinRegistry>();
        registry.GetStatus("/a").Returns(status);
        localization.Apply("de");
        using var page = new AddinOptionsPageViewModel(registry, info, localization: localization);
        foreach (var language in new[] { "de", "pseudo" })
        {
            var changed = new List<string?>();
            page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            localization.Apply(language);
            page.StatusText.Should().Be(string.Format(localization.GetString(key), arguments)).And.NotBe(original);
            changed.Should().Contain("StatusText");
        }
        if (status == AddinStatus.Incompatible) info.CompatibilityError.Should().Be(original);
    }

    // #5316: a package refused because its chain leads to a root this build doesn't carry says so, with the fingerprint,
    // whether developer mode loaded it as unsigned or not. The status stays the unverified one.
    [AvaloniaTheory]
    [InlineData(AddinStatus.Untrusted)]
    [InlineData(AddinStatus.DeveloperUnsigned)]
    public void An_unrecognised_root_is_named_in_the_trust_line(AddinStatus status)
    {
        var localization = new LocalizationService();
        localization.Apply("en");
        var registry = Substitute.For<IAddinRegistry>();
        registry.GetStatus("/a").Returns(status);
        const string root = "ABCD 1234";

        using var page = new AddinOptionsPageViewModel(registry,
            new AddinInfo("/a", "Title", "", "1", "") { UnrecognisedRootFingerprint = root }, localization: localization);

        page.TrustChain.UnavailableReason.Should().Be(
            string.Format(localization.GetString("Str.Options.Addin.TrustUnrecognisedRoot"), root));
        page.TrustChain.UnavailableReason.Should().Contain(root).And.Contain("TRUST.md");
        page.StatusText.Should().Be(localization.GetString("Str.Options.Addin.Status." + status));
    }

    // #6360: no newer HexIDE will trust a retired root, so the line points at the publisher and not at TRUST.md.
    [AvaloniaTheory]
    [InlineData(AddinStatus.Untrusted)]
    [InlineData(AddinStatus.DeveloperUnsigned)]
    public void A_retired_root_has_its_own_trust_line(AddinStatus status)
    {
        var localization = new LocalizationService();
        localization.Apply("en");
        var registry = Substitute.For<IAddinRegistry>();
        registry.GetStatus("/a").Returns(status);
        const string root = "ABCD 1234";

        using var page = new AddinOptionsPageViewModel(registry, new AddinInfo("/a", "Title", "", "1", "")
            { UnrecognisedRootFingerprint = root, UnrecognisedRootIsRetired = true }, localization: localization);

        page.TrustChain.UnavailableReason.Should().Be(
            string.Format(localization.GetString("Str.Options.Addin.TrustRetiredRoot"), root));
        page.TrustChain.UnavailableReason.Should().Contain(root).And.Contain("publisher").And.NotContain("TRUST.md");
        page.StatusText.Should().Be(localization.GetString("Str.Options.Addin.Status." + status));
    }

    [AvaloniaFact]
    public async Task The_consent_prompt_names_a_retired_root_in_its_line_and_its_trust_details()
    {
        var localization = new LocalizationService();
        localization.Apply("en");
        var windows = Substitute.For<IWindowManager>();
        TrustChainViewModel? shown = null;
        await windows.ShowDialog(Arg.Do<TrustChainViewModel>(vm => shown = vm));

        var vm = new AddinConsentDialogViewModel("T", "1", "A", null, localization, windowManager: windows,
            unrecognisedRootFingerprint: "ABCD 1234", unrecognisedRootIsRetired: true);
        await vm.ViewTrustDetailsCommand.ExecuteAsync(null);

        vm.IsUnsigned.Should().BeTrue();
        vm.PublisherLine.Should().Be(string.Format(localization.GetString("Str.Dialog.AddinConsent.Vm.RetiredRoot"), "ABCD 1234"));
        shown!.UnavailableReason.Should().Be(
            string.Format(localization.GetString("Str.Options.Addin.TrustRetiredRoot"), "ABCD 1234"));
    }

    [AvaloniaFact]
    public void The_consent_line_names_an_unrecognised_root_and_a_verified_publisher_ignores_it()
    {
        var localization = new LocalizationService();
        localization.Apply("en");

        var unverified = new AddinConsentDialogViewModel("T", "1", "A", null, localization, unrecognisedRootFingerprint: "ABCD 1234");
        var verified = new AddinConsentDialogViewModel("T", "1", "A", "Acme", localization, unrecognisedRootFingerprint: "ABCD 1234");

        unverified.IsUnsigned.Should().BeTrue();
        unverified.PublisherLine.Should().Be(
            string.Format(localization.GetString("Str.Dialog.AddinConsent.Vm.UnrecognisedRoot"), "ABCD 1234"));
        verified.PublisherLine.Should().Be(string.Format(localization.GetString("Str.Dialog.AddinConsent.Vm.VerifiedPublisher"), "Acme"));
    }
}
