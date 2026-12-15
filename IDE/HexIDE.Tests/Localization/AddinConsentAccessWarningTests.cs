using HexIDE.Localization;

namespace HexIDE.Tests.Localization;

/// <summary>
/// The add-in consent dialog's warning says what an allowed add-in can do at full user rights (#7020). It once named only
/// files and the network, while a real add-in downloads and runs another program and changes the user's PATH. The wording
/// is plain for every add-in, not a list the add-in declares, since nothing holds an add-in to its declarations.
/// </summary>
public class AddinConsentAccessWarningTests
{
    private const string Key = "Str.Dialog.AddinConsent.AccessWarning";

    [AvaloniaFact]
    public void The_warning_names_settings_the_network_and_other_programs_as_well_as_files()
    {
        var warning = new LocalizationService().GetStringFrom("en", Key);

        warning.Should().Contain("full access to your computer")
            .And.Contain("files")
            .And.Contain("settings")
            .And.Contain("network")
            .And.Contain("download and run other programs")
            .And.Contain("Only allow add-ins you trust");
    }

    [AvaloniaFact]
    public void The_warning_stays_a_trust_verdict_no_profile_or_package_can_relabel() =>
        BrandText.TrustVerdictKeys.Should().Contain(Key);
}
