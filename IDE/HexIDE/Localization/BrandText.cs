using System.Text.RegularExpressions;

namespace HexIDE.Localization;

/// <summary>
/// Puts the installation's product name into the IDE's own strings, in every language (#2042).
/// </summary>
/// <remarks>
/// <para>
/// <b>The literal product name in a pack is the template argument.</b> A brand author then needs no language packs
/// to rename the product, and a string added tomorrow is covered without anybody remembering to mark it up. Packs
/// keep reading as ordinary text, and the placeholder checks on translations see no new token.
/// </para>
/// <para>
/// This runs over the IDE's own strings only. Documents, program messages, protocol text and project files never
/// pass through here.
/// </para>
/// </remarks>
internal static partial class BrandText
{
    internal static IEnumerable<string> LanguageChain(ILocalizationService localization) =>
        [localization.ResolvedLanguage, LocalizationService.NeutralLanguageOf(localization.ResolvedLanguage), "en"];

    internal const string UpstreamCreditsKey = "Str.Dialog.About.Credits.Thanks";

    /// <summary>
    /// The lines that say whose signing keys these are: About's provenance and fingerprint labels, and the trust
    /// inspector's root, trust-anchor and first-party rows. No override tier may relabel them, whether a profile (a
    /// brand's <c>defaultProfile</c> included), the user's translations or a later package tier. Otherwise a
    /// product built on HexIDE could present HexIDE's keys as its own beside the real fingerprints (#4060).
    /// </summary>
    internal static readonly IReadOnlySet<string> TrustLabelKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        "Str.Dialog.About.Provenance",
        "Str.Dialog.About.SigningKeys.Header",
        "Str.Dialog.About.SigningKeys.RootKey",
        "Str.Dialog.About.SigningKeys.FirstPartyKey",
        "Str.Dialog.TrustChain.Root",
        "Str.Dialog.TrustChain.TrustAnchor",
        "Str.Dialog.TrustChain.FirstPartyBadge",
        "Str.Dialog.TrustChain.CompareHint",
    };

    /// <summary>
    /// What tells a person whether to trust an add-in: the consent dialog's verdicts, warnings and its Allow and Block
    /// buttons, the trust inspector's revocation and signing lines, the unsigned add-ins notice, Options → Add-Ins'
    /// publisher, trust, consent and status verdicts, and the workspace file consent's prompt and answers, which decide
    /// whether a language server may write a file on the user's disk (#5890). A profile may not change them, so a brand's <c>defaultProfile</c>
    /// or one a package installs can't make an unsigned add-in read as verified (#4121). The user's own translations
    /// still apply, because they change only that person's IDE. A package tier will refuse a third party's and accept
    /// HexIDE's own first-party translations when it exists.
    /// </summary>
    internal static readonly IReadOnlySet<string> TrustVerdictKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        "Str.Dialog.AddinConsent.Title",
        "Str.Dialog.AddinConsent.Vm.Title",
        "Str.Dialog.AddinConsent.UnsignedWarning",
        "Str.Dialog.AddinConsent.AccessWarning",
        "Str.Dialog.AddinConsent.Allow",
        "Str.Dialog.AddinConsent.Block",
        "Str.Dialog.AddinConsent.Vm.NoVerifiableIdentity",
        "Str.Dialog.AddinConsent.Vm.VerifiedPublisher",
        "Str.Dialog.AddinConsent.Vm.Unsigned",
        "Str.Dialog.AddinConsent.Vm.UnrecognisedRoot",
        "Str.Dialog.AddinConsent.Vm.RetiredRoot",
        "Str.Dialog.TrustChain.RevokedBanner",
        "Str.Dialog.TrustChain.SignedBy",
        "Str.MainWindow.UnsignedAddinsNotice",
        "Str.Options.Addin.PublisherUnsigned",
        "Str.Options.Addin.PublisherVerified",
        "Str.Options.Addin.PublisherNotVerified",
        "Str.Options.Addin.TrustUnsigned",
        "Str.Options.Addin.TrustUnverified",
        "Str.Options.Addin.TrustUnrecognisedRoot",
        "Str.Options.Addin.TrustRetiredRoot",
        "Str.Options.Addin.ConsentAllowed",
        "Str.Options.Addin.ConsentBlocked",
        "Str.Options.Addin.ConsentAwaiting",
        "Str.Options.Addin.Status.Untrusted",
        "Str.Options.Addin.Status.DeveloperUnsigned",
        "Str.Options.Addin.Status.AwaitingConsent",
        "Str.Options.Addin.Status.ConsentDenied",
        "Str.Options.Addin.Status.Revoked",
        "Str.Options.Addin.RevokeConsent",
        "Str.Options.Addin.TakenOutNote",
        "Str.Options.Addins.Revocation.Off",
        "Str.Options.Addins.Revocation.NotChecked",
        "Str.Options.Addins.Revocation.Checked",
        "Str.Options.Addins.Revocation.Failed",
        "Str.Options.Addins.Revocation.FailedNever",
        "Str.Dialog.AddinRevoked.Title",
        "Str.Dialog.AddinRevoked.Body",
        "Str.Dialog.AddinRevoked.Close",
        "Str.Dialog.AddinRevoked.Later",
        "Str.Dialog.AddinNotLoaded.RetiredRoot",
        "Str.Dialog.AddinNotLoaded.UnrecognisedRoot",
        "Str.Dialog.AddinNotLoaded.Unverified",
        "Str.Dialog.AddinNotLoaded.Revoked",
        "Str.LspArtifact.Prompt",
        "Str.LspArtifact.Allow",
        "Str.LspArtifact.Deny",
        "Str.LspArtifact.Always",
    };

    /// <summary>
    /// The text of the questions only a person answers, of what HexIDE says when it won't do something, of the settings that allow
    /// something, and of what says that a tool is driving the IDE. They're HexIDE's own words, whichever profile is chosen. Whole
    /// families, each a key or a prefix that ends in <c>*</c>, so a text added to one is in it without anyone remembering.
    /// <c>QuestionWordsTests</c> opens every question the code has, and fails for one whose words aren't here.
    /// </summary>
    internal static readonly IReadOnlyList<string> QuestionFamilies =
    [
        // What the buttons of every message box say, and of the dialogs that share their words.
        "Str.Dialog.MessageBox.Button.*", "Str.Options.Shell.Buttons.*",
        "Str.AdapterLaunch.*", "Str.CodeTrust.*", "Str.Dialog.AddinConsent.*", "Str.Dialog.AddinNotLoaded.*", "Str.Dialog.AddinRevoked.*",
        "Str.Dialog.BuildSwitches.*",
        "Str.Dialog.NetworkOutput.*", "Str.Dialog.ProgramPlace.*", "Str.Dialog.SaveOutside.*", "Str.Dialog.TrustChain.*",
        "Str.FilePicker.ReplaceExisting", "Str.LspArtifact.*", "Str.Tool.LanguageServers.Trial.*",
        // What a screen reader calls the scroll bar's buttons, which a long question has.
        "Str.ScrollBar.*",
        // Its answers are asked for in the chat itself, among the rest of its text.
        "Str.AIChat.*",
        // What it says when it won't do something, some of it among a question's own lines.
        "Str.Addins.*", "Str.ContributedProject.ComponentRefused", "Str.ContributedProject.MemberRefused", "Str.Debug.SavedEdits.NotAllowed",
        "Str.Dialog.ProjectGroup.ProjectsRefused", "Str.Dialog.Save.MarkRefused", "Str.Lsp.WaitingForTrust",
        "Str.Options.Environment.PrintedDocuments.NotLocal", "Str.PrintedDocuments.*", "Str.StatusBar.SaveOutside.*",
        "Str.Tool.LanguageServers.Problem.ArtifactOutside",
        "Str.Options.Addin.*", "Str.Options.Addins.*", "Str.Options.Developer.*", "Str.Options.Environment.WhenStarts.StartAutomation*",
        "Str.Options.ServerChatTools.*", "Str.ProjectConsents.*",
        "Str.Menu.Tools.StopAutomation", "Str.StatusBar.Automation.*",
    ];

    /// <summary>
    /// Whether a profile may not change <paramref name="key"/>, though a person's own translation may: what says whether to trust
    /// an add-in, and HexIDE's questions. Not for <see cref="ProtectedKeys"/>, which nothing changes.
    /// </summary>
    internal static bool KeptFromProfiles(string key) => !ProtectedKeys.Contains(key)
        && (TrustVerdictKeys.Contains(key) || QuestionFamilies.Any(family => HexIDE.Addins.RegistrationGrant.Matches(family, key)));

    /// <summary>Every key that always shows the shipped pack's text: HexIDE's credits (#2746) and its trust labels.</summary>
    internal static readonly IReadOnlySet<string> ProtectedKeys =
        new HashSet<string>([UpstreamCreditsKey, .. TrustLabelKeys], StringComparer.Ordinal);

    /// <summary>
    /// Strings that are statements about HexIDE itself, and stay true only if they keep saying so: who built it,
    /// whose signing keys these are, which HexIDE version an add-in asks for, and what its engine implements.
    /// </summary>
    internal static readonly HashSet<string> UpstreamKeys = new(StringComparer.Ordinal)
    {
        UpstreamCreditsKey,
        "Str.Dialog.About.Provenance",
        "Str.Dialog.About.SigningKeys.RootKey",
        "Str.Dialog.TrustChain.Root",
        "Str.Dialog.TrustChain.CompareHint",
        "Str.Dialog.About.SigningKeys.FirstPartyKey",
        "Str.Addins.Incompatible",
        "Str.TranslationEditor.ProtectedCredits",
        "Str.MemberOrigin.HexIde",
        "Str.Dialog.Components.NotImplemented",
        "Str.Designer.Unmodelled.NotSupported",
        "Str.ProjectRunner.NotImplementedYet",
        "Str.ProjectRunner.NotRunByDesign",
        "Str.Dialog.UnfaithfulSave.Body.One",
        "Str.Dialog.UnfaithfulSave.Body.Many",
        "Str.Designer.ReadOnly.Banner",
        "Str.CodeEditor.FileNotSaved.Banner",
        "Str.ProjectLoad.ActiveXDocuments",
        "Str.ProjectLoad.MissingControls",
        "Str.TranslationEditor.ProtectedTrust",
    };

    // Not when a dot and a letter follow: that is a file or assembly name, HexIDE.Standalone for one, and those keep
    // their names in every distribution. A dot that ends a sentence has no letter after it.
    [GeneratedRegex(@"HexIDE(?!\.\w)", RegexOptions.CultureInvariant)]
    private static partial Regex ProductName();

    public static void Apply(Dictionary<string, string> strings, string productName, bool hasRepository = false)
    {
        foreach (var key in new List<string>(strings.Keys))
        {
            if (UpstreamKeys.Contains(key) || (key == "Str.Menu.Help.ProductOnWeb" && !hasRepository))
                continue;
            strings[key] = ProductName().Replace(strings[key], _ => productName);
        }
    }
}
