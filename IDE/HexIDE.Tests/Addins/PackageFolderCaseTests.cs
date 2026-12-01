using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Tests.Addins;

/// <summary>
/// How add-in package folders are compared (#6048). On Linux, folders that differ only in case are two packages: a refused
/// one's status, and turning its row off, are its own. Windows and macOS ignore case, as they always did, so a choice saved
/// under another spelling of a folder still applies there.
/// </summary>
public sealed class PackageFolderCaseTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "hexide-folder-case-" + Guid.NewGuid().ToString("N"));

    public static bool IsLinux => OperatingSystem.IsLinux();
    public static bool NotOnLinux => !OperatingSystem.IsLinux();

    public void Dispose()
    {
        try { Directory.Delete(root, true); } catch { /* best effort: Windows may still hold the loaded probe */ }
    }

    private string Package(string folder) => Path.Combine(root, "addins", folder);

    // Packages with one id, first-party so no consent is asked. Folders load in ordinal order, so "A" wins over "a", which
    // is refused as a duplicate. Each call is a start of HexIDE over the same saved choices.
    private (AddinRegistry Registry, AddinToolWindowService Tools) Load(params string[] folders)
    {
        var verifier = Substitute.For<IPackageVerifier>();
        foreach (var name in folders)
        {
            var folder = Package(name);
            Directory.CreateDirectory(folder);
            const string entry = "DuplicateProbe.dll";
            if (!File.Exists(Path.Combine(folder, entry)))
                DuplicateAddinTests.WriteProbe(Path.Combine(folder, entry), name);
            verifier.Verify(folder).Returns(new PackageVerificationResult(PackageVerdict.Verified,
                new AddinManifest { Id = "com.example.cased", Title = "Cased", Entry = entry }, null, null, null)
                { IsFirstParty = true, ManifestHash = name });
        }
        var localization = new LocalizationService();
        var tools = new AddinToolWindowService(localization);
        var host = Substitute.For<IHexIdeHost>();
        host.ToolWindows.Returns(tools);
        host.Menus.Returns(new AddinMenuService(localization));
        var registry = new AddinRegistry(verifier, Substitute.For<ISettingsService>(), Substitute.For<IDeveloperModeService>(),
            Substitute.For<IWindowManager>(), localization, new ConsentStore(Path.Combine(root, "consent.json")),
            new RevocationStore(null, Path.Combine(root, "revocations")), Path.Combine(root, "state.json"), Path.Combine(root, "addins"));
        // The registry tracks what each package contributes, so turning one off takes out what it registered.
        host.Registry.Returns(registry);
        registry.LoadAll(host);
        return (registry, tools);
    }

    [AvaloniaFact(Skip = "Folders that differ only in case are one folder here", SkipUnless = nameof(IsLinux))]
    public void A_refused_package_in_a_folder_differing_only_in_case_has_its_own_status_and_choice()
    {
        var (registry, tools) = Load("A", "a");
        try
        {
            registry.GetStatus(Package("A")).Should().Be(AddinStatus.Loaded);
            registry.GetStatus(Package("a")).Should().Be(AddinStatus.Error, "it was refused as a duplicate, whatever A's status");

            registry.SetEnabled(Package("a"), false);

            registry.GetStatus(Package("A")).Should().Be(AddinStatus.Loaded, "turning a's row off is a's choice, not A's");
            tools.Tools.Should().ContainSingle("A's contributions stay").Which.Title.Should().Be("A");
        }
        finally { registry.Dispose(); }

        var (next, _) = Load("A", "a");
        using (next)
        {
            next.GetStatus(Package("A")).Should().Be(AddinStatus.Loaded, "the saved choice names a, not A");
            next.GetStatus(Package("a")).Should().Be(AddinStatus.Disabled);
        }
    }

    [AvaloniaFact(Skip = "Linux compares folders exactly", SkipUnless = nameof(NotOnLinux))]
    public void Off_Linux_a_folder_named_in_another_case_is_the_same_package_now_and_at_the_next_start()
    {
        var (registry, _) = Load("A");
        try
        {
            registry.SetEnabled(Package("A").ToUpperInvariant(), false);

            registry.GetStatus(Package("A")).Should().Be(AddinStatus.Disabled);
        }
        finally { registry.Dispose(); }

        var (next, _) = Load("A");
        using (next)
            next.GetStatus(Package("A")).Should().Be(AddinStatus.Disabled, "a choice saved under another spelling still applies");
    }
}
