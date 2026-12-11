using HexIDE.Addins;
using HexIDE.AddinPacker;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Tests.Addins;

// The Basic provider as the package the first-party key signs (#6392, 3.1.6a): the real HexIDE.Runtime packed with its two
// libraries and a throwaway chain, verified against that chain's root and first-party key (decision 1's seam), loaded into its
// own context and initialized.
//
// Measured 2026-12-07, why the host here is a stand-in: loaded into the IDE's composition, the provider's first registration,
// its control themes, is refused. Avalonia resolves avares://HexIDE.Runtime/... by name, to the HexIDE.Runtime this test host
// carries, so the themes' types aren't the package's own. A host with no HexIDE.Runtime of its own, which is what a Release
// build is after 3.1.6c, is where that is checked (3.1.6c), and the IDE-side end-to-end tests follow in 3.1b (decision 4).
// The grant the signed origin holds is pinned on its own, in SignedProviderGrantTests.
public sealed class PackedBasicProviderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hexide-packed-provider-" + Guid.NewGuid().ToString("N"));
    private readonly LocalizationService _localization = new();
    private readonly IHexIdeHost _host = Substitute.For<IHexIdeHost>();

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* best effort: Windows may still hold the loaded provider */ }
    }

    // The registry's reason, which it keeps for the add-in details pane and nothing public reads, so a failure says why.
    private static string ErrorOf(AddinRegistry registry)
    {
        var contexts = (System.Collections.IEnumerable)typeof(AddinRegistry).GetField("_contexts",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(registry)!;
        return string.Join("; ", contexts.Cast<object>()
            .Select(context => context.GetType().GetProperty("ErrorMessage")?.GetValue(context) as string ?? ""));
    }

    [AvaloniaFact]
    public void The_signed_package_verifies_as_first_party_loads_and_registers_VB6()
    {
        var trust = Path.Combine(_root, "trust");
        PackageSigner.GenerateDevTrust(trust);
        var rootPub = File.ReadAllText(Path.Combine(trust, "hexide-root.pub")).Trim();
        var firstPartyPub = File.ReadAllText(Path.Combine(trust, "hexide-firstparty.pub")).Trim();
        var addins = Path.Combine(_root, "addins");
        var package = Path.Combine(addins, RegistrationGrants.BasicProvider);
        PackageSigner.Pack(new PackRequest
        {
            SrcDir = Path.GetDirectoryName(typeof(HexIDE.Runtime.BasicProvider).Assembly.Location)!,
            OutDir = package,
            Id = RegistrationGrants.BasicProvider,
            Title = "HexIDE.Basic",
            Version = "1.0.0",
            Author = "HexIDE",
            Entry = "HexIDE.Runtime.dll",
            // What the host won't carry once Release stops composing the provider (#3411 issuecomment-7471805916).
            Include = ["LanguageExt.Core.dll", "Antlr4.Runtime.Standard.dll"],
            TrustDir = trust,
        });
        var verified = PackageVerification.Verify(package, rootPub, firstPartyPub);
        verified.IsVerified.Should().BeTrue(verified.Error);
        verified.IsFirstParty.Should().BeTrue();
        var verifier = Substitute.For<IPackageVerifier>();
        verifier.Verify(Arg.Any<string>()).Returns(call => PackageVerification.Verify(call.Arg<string>(), rootPub, firstPartyPub));
        _host.ToolWindows.Returns(new AddinToolWindowService(_localization));
        using var registry = new AddinRegistry(verifier, Substitute.For<ISettingsService>(), Substitute.For<IDeveloperModeService>(),
            Substitute.For<IWindowManager>(), _localization, new ConsentStore(Path.Combine(_root, "consent.json")),
            new RevocationStore(null, Path.Combine(_root, "revocations")), Path.Combine(_root, "state.json"), addins);
        _host.Registry.Returns(registry);

        registry.LoadAll(_host);

        registry.GetStatus(package).Should().Be(AddinStatus.Loaded, ErrorOf(registry));
        // The provider's entry, from the package's own context: not the HexIDE.Runtime this test host carries.
        _host.Received(1).RegisterRunEngine(Arg.Any<Func<RunEngineServices, IRunEngine>>());
        _host.Received(1).RegisterProjectType(Arg.Any<AddinProjectType>());
        // Its server by id alone, for the host to complete.
        _host.Received(1).RegisterLanguageServer(Arg.Is<AddinLanguageServer>(server =>
            server.Entry.Id == HexIDE.Lsp.LanguageServerDefaults.BundledVb6Id && server.Entry.Command == null));
    }
}
