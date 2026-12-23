using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Addins;

/// <summary>
/// A package folder that is a link to another computer is refused before anything is asked of that computer (#7882). Verifying one
/// contacted it, and waited 21 s for one that isn't there (measured 2026-12-23, Windows). Listing the folder it's in didn't.
/// </summary>
public sealed class LinkedPackageFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("hexide-7882-").FullName;
    private readonly IPackageVerifier _verifier = Substitute.For<IPackageVerifier>();
    private readonly List<string> _asked = [];
    private readonly Func<string, FileAttributes> _attributes = LocalPath.Attributes;
    private readonly Func<string, DriveType> _driveType = LocalPath.DriveTypeOf;

    public static bool OnWindowsWithLinks => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;
    public static bool RunLinks => SymbolicLinks.RunTests;

    private string Package => Path.Combine(_root, "addins", "probe");
    private string Build => Path.Combine(_root, "build");

    public LinkedPackageFolderTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "addins"));
        Directory.CreateDirectory(Build);
        _verifier.Verify(Arg.Any<string>()).Returns(new PackageVerificationResult(PackageVerdict.Untrusted, null, null, null, "addin.json not found"));
        LocalPath.Attributes = path =>
        {
            _asked.Add(path);
            // A test that goes wrong mustn't contact anything.
            return IsElsewhere(path) ? throw new FileNotFoundException() : _attributes(path);
        };
        LocalPath.DriveTypeOf = root => root.StartsWith('Q') ? DriveType.Network : _driveType(root);
    }

    public void Dispose()
    {
        LocalPath.Attributes = _attributes;
        LocalPath.DriveTypeOf = _driveType;
        Directory.Delete(_root, true);
    }

    private static bool IsElsewhere(string path) => path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith('Q');

    [Theory(Skip = "Windows paths, and links", SkipUnless = nameof(OnWindowsWithLinks))]
    [InlineData(@"\\203.0.113.225\s\probe")]
    [InlineData(@"Q:\probe")]
    public void A_package_folder_that_leads_to_another_computer_is_never_opened(string target)
    {
        Directory.CreateSymbolicLink(Package, target);
        using var registry = Registry();

        registry.LoadAll(Substitute.For<IHexIdeHost>());

        ShouldBeRefused(registry, target);
        _verifier.DidNotReceiveWithAnyArgs().Verify(default!);
    }

    [Fact(Skip = "Windows paths, and links", SkipUnless = nameof(OnWindowsWithLinks))]
    public void Nor_is_one_that_leads_there_through_a_link_on_this_computer()
    {
        const string target = @"\\203.0.113.226\s\probe";
        var step = Path.Combine(_root, "step");
        Directory.CreateSymbolicLink(step, target);
        Directory.CreateSymbolicLink(Package, step);
        using var registry = Registry();

        registry.LoadAll(Substitute.For<IHexIdeHost>());

        ShouldBeRefused(registry, target);
        _verifier.DidNotReceiveWithAnyArgs().Verify(default!);
    }

    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    public void One_that_leads_to_itself_is_refused_and_named()
    {
        Directory.CreateSymbolicLink(Package, Package);
        using var registry = Registry();

        registry.LoadAll(Substitute.For<IHexIdeHost>());

        // .NET doesn't list such a link as a folder everywhere, and one that isn't listed is never opened either.
        if (registry.GetAll().Count > 0) ShouldBeRefused(registry, Package);
        _verifier.DidNotReceiveWithAnyArgs().Verify(default!);
    }

    // As a developer links a build's output, or keeps an add-in on another drive.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    public void One_that_leads_to_a_folder_on_this_computer_is_verified()
    {
        Directory.CreateSymbolicLink(Package, Build);
        using var registry = Registry();

        registry.LoadAll(Substitute.For<IHexIdeHost>());

        _verifier.Received(1).Verify(Package);
    }

    // The add-ins folder's own place has been reached by the time it's listed, and a folder in it that isn't a link leads nowhere else.
    [Fact(Skip = "Windows drives, and links", SkipUnless = nameof(OnWindowsWithLinks))]
    public void On_a_network_drive_a_folder_and_a_link_to_the_same_drive_are_verified()
    {
        LocalPath.DriveTypeOf = _ => DriveType.Network;
        Directory.CreateDirectory(Package);
        var linked = Path.Combine(_root, "addins", "linked");
        Directory.CreateSymbolicLink(linked, Build);
        using var registry = Registry();

        registry.LoadAll(Substitute.For<IHexIdeHost>());

        _verifier.Received(1).Verify(Package);
        _verifier.Received(1).Verify(linked);
    }

    [AvaloniaFact(Skip = "Windows paths, and links", SkipUnless = nameof(OnWindowsWithLinks))]
    public async Task A_folder_that_became_such_a_link_while_consent_was_asked_is_never_opened()
    {
        const string target = @"\\203.0.113.227\s\probe";
        Directory.CreateDirectory(Package);
        var manifest = new AddinManifest { Id = "com.example.probe", Title = "Probe", Version = "1.0.0", Entry = "Entry.dll" };
        _verifier.Verify(Package).Returns(new PackageVerificationResult(PackageVerdict.Untrusted, manifest, null, null, "unsigned") { ManifestHash = "h" });
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(_ =>
        {
            Directory.Delete(Package);
            Directory.CreateSymbolicLink(Package, target);
            return Task.FromResult(true);
        });
        using var registry = Registry(windows);
        registry.LoadAll(Substitute.For<IHexIdeHost>());
        registry.GetStatus(Package).Should().Be(AddinStatus.AwaitingConsent);
        _verifier.ClearReceivedCalls();

        await registry.PromptPendingConsentAsync();

        ShouldBeRefused(registry, target);
        _verifier.DidNotReceiveWithAnyArgs().Verify(default!);
    }

    private void ShouldBeRefused(AddinRegistry registry, string target)
    {
        registry.GetStatus(Package).Should().Be(AddinStatus.Error);
        registry.GetAll().Should().ContainSingle().Which.LoadError.Should().BeEquivalentTo(new AddinMessage("Str.Addins.FolderElsewhere", target));
        _asked.Where(IsElsewhere).Should().BeEmpty("nothing there is asked anything");
    }

    private AddinRegistry Registry(IWindowManager? windows = null)
    {
        var settings = Substitute.For<ISettingsService>();
        settings.LoadUnsignedAddins.Returns(true);
        var developer = Substitute.For<IDeveloperModeService>();
        developer.IsEnabled.Returns(true);
        return new AddinRegistry(_verifier, settings, developer, windows ?? Substitute.For<IWindowManager>(), new LocalizationService(),
            new ConsentStore(Path.Combine(_root, "consent.json")), new RevocationStore(null, Path.Combine(_root, "revocations")),
            Path.Combine(_root, "state.json"), Path.Combine(_root, "addins"));
    }
}
