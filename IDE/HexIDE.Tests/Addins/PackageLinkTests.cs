using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Addins;

/// <summary>
/// A package holding a link is refused before any of its files is read (#7804). Opening a link reaches whatever it names, and
/// packages are verified at every start, the ones that end up refused included.
/// </summary>
public sealed class PackageLinkTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("hexide-7804-").FullName;
    private readonly FollowedLinks _links = new();

    public static bool RunLinks => SymbolicLinks.RunTests;
    public static bool OnLinux => FollowedLinks.OnLinux;

    private string Package => Path.Combine(_root, "addins", "probe");

    public PackageLinkTests()
    {
        Directory.CreateDirectory(Path.Combine(Package, "data"));
        Directory.CreateDirectory(Path.Combine(_root, "elsewhere"));
        // Read, this would be "unreadable", so an answer that names the link shows the link was judged first.
        File.WriteAllText(Path.Combine(Package, "addin.json"), "not a manifest");
        File.WriteAllText(Path.Combine(_root, "elsewhere", "file"), "{}");
    }

    public void Dispose() => Directory.Delete(_root, true);

    public static TheoryData<string, bool> Places => new()
    {
        { "addin.json", false },
        { "addin.sig", false },
        { "publisher.json", false },
        { "intermediate.sig", false },
        { "root.pub", false },
        { "Entry.dll", false },
        { "readme.txt", false },
        { "data/readme.txt", false },
        { "bin", true },
        { "data/bin", true },
    };

    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    [MemberData(nameof(Places))]
    public void A_link_anywhere_in_a_package_is_refused_before_the_manifest_is_read(string place, bool folder)
    {
        Link(place, folder);

        var result = PackageVerification.Verify(Package, TrustAnchors.RootPublicKey);

        result.LinkInPackage.Should().Be(place);
        result.Verdict.Should().Be(PackageVerdict.Untrusted);
        result.Manifest.Should().BeNull();
    }

    // Windows finds a path of up to 259 characters as it's written, and says a longer one isn't there.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    [InlineData(259, false)]
    [InlineData(259, true)]
    [InlineData(260, false)]
    [InlineData(260, true)]
    [InlineData(400, false)]
    [InlineData(400, true)]
    public void A_link_in_a_package_is_refused_however_long_its_path_is(int length, bool folder)
    {
        var place = "data";
        while (length - Path.Combine(Package, place).Length > 100)
            place += "/" + new string('d', 60);
        Directory.CreateDirectory(Path.Combine(Package, place));
        place += "/" + new string('l', length - Path.Combine(Package, place).Length - 1);
        Link(place, folder).Should().HaveLength(length);

        PackageVerification.Verify(Package, TrustAnchors.RootPublicKey).LinkInPackage.Should().Be(place);
    }

    [Theory(Skip = "The record of a followed link is Linux's", SkipUnless = nameof(OnLinux))]
    [MemberData(nameof(Places))]
    public void Verifying_a_package_never_follows_a_link_in_it(string place, bool folder)
    {
        _links.Watch(Link(place, folder));

        PackageVerification.Verify(Package, TrustAnchors.RootPublicKey);

        _links.Followed().Should().BeEmpty();
    }

    // Developer mode with unsigned add-ins on is the widest a start gets: it goes on with a package that failed verification.
    [Theory(Skip = "The record of a followed link is Linux's", SkipUnless = nameof(OnLinux))]
    [MemberData(nameof(Places))]
    public void Starting_HexIDE_never_follows_a_link_in_a_package_and_says_why_it_is_refused(string place, bool folder)
    {
        _links.Watch(Link(place, folder));
        using var registry = Registry();

        registry.LoadAll(Substitute.For<IHexIdeHost>());

        _links.Followed().Should().BeEmpty();
        registry.GetStatus(Package).Should().Be(AddinStatus.Error);
        registry.GetAll().Should().ContainSingle().Which.LoadError.Should()
            .BeEquivalentTo(new AddinMessage("Str.Addins.FileOutsidePackage", place));
    }

    // The package is verified again once the user has answered, and a file in it can have become a link by then.
    [AvaloniaFact(Skip = "The record of a followed link is Linux's", SkipUnless = nameof(OnLinux))]
    public async Task A_file_that_became_a_link_while_consent_was_asked_is_never_followed()
    {
        File.WriteAllText(Path.Combine(Package, "addin.json"),
            """{ "schema": 2, "id": "com.example.probe", "title": "Probe", "version": "1.0.0", "entry": "Entry.dll", "capabilities": [], "files": [] }""");
        File.WriteAllText(Path.Combine(Package, "Entry.dll"), "never loaded");
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(_ =>
        {
            _links.Watch(Link("Entry.dll", false));
            return Task.FromResult(true);
        });
        using var registry = Registry(windows);
        registry.LoadAll(Substitute.For<IHexIdeHost>());
        registry.GetStatus(Package).Should().Be(AddinStatus.AwaitingConsent);

        await registry.PromptPendingConsentAsync();

        _links.Followed().Should().BeEmpty();
        registry.GetStatus(Package).Should().Be(AddinStatus.Error);
        registry.GetAll().Should().ContainSingle().Which.LoadError.Should()
            .BeEquivalentTo(new AddinMessage("Str.Addins.FileOutsidePackage", "Entry.dll"));
    }

    // The user may have installed the package's folder as a link, as a developer does with a build's output.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    public void The_packages_own_folder_may_be_a_link()
    {
        var linked = Path.Combine(_root, "addins", "linked");
        Directory.CreateSymbolicLink(linked, Package);

        var result = PackageVerification.Verify(linked, TrustAnchors.RootPublicKey);

        result.LinkInPackage.Should().BeNull();
        result.Error.Should().StartWith("addin.json unreadable", "it was read");
    }

    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    public void A_folder_with_no_manifest_is_still_no_package_whatever_it_holds()
    {
        File.Delete(Path.Combine(Package, "addin.json"));
        Link("readme.txt", false);
        using var registry = Registry();

        registry.LoadAll(Substitute.For<IHexIdeHost>());

        // Developer mode is on here, and lists the folder (#8334): for its missing manifest, not for the link.
        registry.GetAll().Should().ContainSingle().Which.LoadError.Should().BeEquivalentTo(new AddinMessage("Str.Addins.NoManifest"));
        registry.GetStatus(Package).Should().Be(AddinStatus.Error);
    }

    private string Link(string place, bool folder)
    {
        var link = Path.Combine([Package, .. place.Split('/')]);
        File.Delete(link);
        if (folder) Directory.CreateSymbolicLink(link, Path.Combine(_root, "elsewhere"));
        else File.CreateSymbolicLink(link, Path.Combine(_root, "elsewhere", "file"));
        return link;
    }

    private AddinRegistry Registry(IWindowManager? windows = null)
    {
        var settings = Substitute.For<ISettingsService>();
        settings.LoadUnsignedAddins.Returns(true);
        var developer = Substitute.For<IDeveloperModeService>();
        developer.IsEnabled.Returns(true);
        return new AddinRegistry(new PackageVerifier(), settings, developer, windows ?? Substitute.For<IWindowManager>(), new LocalizationService(),
            new ConsentStore(Path.Combine(_root, "consent.json")), new RevocationStore(null, Path.Combine(_root, "revocations")),
            Path.Combine(_root, "state.json"), Path.Combine(_root, "addins"));
    }
}
