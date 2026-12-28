using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Tests.Addins;

/// <summary>
/// A folder under <c>addins</c> with no <c>addin.json</c> isn't an add-in, and only somebody writing one needs telling (#8334).
/// The Add-Ins page said that none was installed.
/// </summary>
public sealed class AddinFolderWithoutManifestTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("hexide-8334-").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Developer_mode_lists_it_with_what_is_missing(bool developerMode, bool loadsUnsigned)
    {
        var package = Path.Combine(_root, "addins", "acme.wordcount");
        Directory.CreateDirectory(package);
        File.WriteAllText(Path.Combine(package, "WordCount.dll"), "");
        var verifier = Substitute.For<IPackageVerifier>();
        verifier.Verify(package).Returns(new PackageVerificationResult(PackageVerdict.Untrusted, null, null, null, "addin.json not found"));
        var settings = Substitute.For<ISettingsService>();
        settings.LoadUnsignedAddins.Returns(loadsUnsigned);
        var developer = Substitute.For<IDeveloperModeService>();
        developer.IsEnabled.Returns(developerMode);
        using var registry = new AddinRegistry(verifier, settings, developer, Substitute.For<IWindowManager>(), new LocalizationService(),
            new ConsentStore(Path.Combine(_root, "consent.json")), new RevocationStore(null, Path.Combine(_root, "revocations")),
            Path.Combine(_root, "state.json"), Path.Combine(_root, "addins"));

        registry.LoadAll(Substitute.For<IHexIdeHost>());

        if (!developerMode)
        {
            registry.GetAll().Should().BeEmpty("a stray folder isn't a user's problem");
            return;
        }
        var listed = registry.GetAll().Should().ContainSingle().Subject;
        listed.Title.Should().Be("acme.wordcount");
        listed.LoadError.Should().BeEquivalentTo(new AddinMessage("Str.Addins.NoManifest"));
        registry.GetStatus(package).Should().Be(AddinStatus.Error);
    }
}
