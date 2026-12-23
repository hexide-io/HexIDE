using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Addins;

/// <summary>
/// An add-in loads only files inside its own folder, reached through no link (#6416). Verification refuses a manifest that
/// names one elsewhere, but developer mode with unsigned add-ins on loads a package that failed it, so the load checks too.
/// </summary>
public sealed class AddinFileOutsidePackageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hexide-6416-" + Guid.NewGuid().ToString("N"));
    private readonly LocalizationService _localization = new();
    private readonly IHexIdeHost _host = Substitute.For<IHexIdeHost>();
    private readonly IWindowManager _windows = Substitute.For<IWindowManager>();

    public AddinFileOutsidePackageTests() => Directory.CreateDirectory(Package);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* best effort: Windows may still hold the loaded probe */ }
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    public static bool RunLinks => SymbolicLinks.RunTests;

    private string Package => Path.Combine(_root, "addins", "probe");

    // ── The path ───────────────────────────────────────────────────────

    [Theory]
    [InlineData("Entry.dll", "Entry.dll")]
    [InlineData("bin/Entry.dll", "bin/Entry.dll")]
    [InlineData("bin@Entry.dll", "bin/Entry.dll")]
    [InlineData("./bin//Entry.dll", "bin/Entry.dll")]
    public void A_relative_path_that_stays_inside_is_kept_whether_or_not_the_file_is_there(string named, string expected)
    {
        AddinPackagePath.Inside(Package, named.Replace('@', '\\'))
            .Should().Be(Path.Combine([Path.GetFullPath(Package), .. expected.Split('/')]));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("../Outside.dll")]
    [InlineData("..@Outside.dll")]
    [InlineData("bin/../../Outside.dll")]
    [InlineData("bin/../Entry.dll")]
    [InlineData("/Outside.dll")]
    [InlineData("C:@Outside.dll")]
    [InlineData("C:Outside.dll")]
    [InlineData("@@192.0.2.1@share@Outside.dll")]
    [InlineData("//192.0.2.1/share/Outside.dll")]
    [InlineData("Entry.dll:stream")]
    public void A_path_that_could_leave_the_package_is_refused(string named)
    {
        AddinPackagePath.Inside(Package, named.Replace('@', '\\')).Should().BeNull();
    }

    [Theory(Skip = "Windows names", SkipUnless = nameof(OnWindows))]
    [InlineData("NUL.dll")]
    [InlineData("bin/COM1.dll")]
    [InlineData("Entry.dll.")]
    [InlineData("Entry.dll ")]
    public void On_Windows_a_device_or_a_name_it_would_trim_is_refused(string named)
    {
        AddinPackagePath.Inside(Package, named).Should().BeNull();
    }

    // The folder the user installed may itself be a link, as a developer's build output is. Only what's below it is judged.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    public void The_package_s_own_folder_may_be_a_link()
    {
        Directory.CreateDirectory(Path.Combine(_root, "output"));
        File.WriteAllText(Path.Combine(_root, "output", "Entry.dll"), "x");
        var linked = Path.Combine(_root, "addins", "linked");
        Directory.CreateSymbolicLink(linked, Path.Combine(_root, "output"));

        AddinPackagePath.Inside(linked, "Entry.dll").Should().Be(Path.Combine(linked, "Entry.dll"));
    }

    // ── The load ───────────────────────────────────────────────────────

    // The probe outside is a real add-in, so without the check it loads and registers its command.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_unsigned_entry_above_the_package_is_refused_before_consent(bool rooted)
    {
        var outside = Path.Combine(_root, "addins", "Outside.dll");
        EmitProbe(outside);
        var entry = rooted ? outside : "../Outside.dll";

        using var registry = Load(entry, consented: false);

        Refused(registry, entry);
        await registry.PromptPendingConsentAsync();
        await _windows.DidNotReceive().ShowDialog(Arg.Any<IDialog>());
    }

    // Naming no entry isn't naming one outside: it's refused as any unusable manifest is, and no file is blamed.
    [AvaloniaTheory]
    [InlineData("")]
    [InlineData(null)]
    public async Task An_unsigned_package_with_no_entry_is_refused_before_consent_and_names_no_file(string? entry)
    {
        using var registry = Load(entry!, consented: false);

        registry.GetStatus(Package).Should().Be(AddinStatus.Error);
        registry.GetAll().Should().ContainSingle().Which.LoadError!.Key.Should().Be("Str.Addins.CouldNotBeChecked");
        await registry.PromptPendingConsentAsync();
        await _windows.DidNotReceive().ShowDialog(Arg.Any<IDialog>());
    }

    [AvaloniaFact]
    public void An_unsigned_entry_above_the_package_is_refused_with_consent_recorded()
    {
        EmitProbe(Path.Combine(_root, "addins", "Outside.dll"));

        using var registry = Load("../Outside.dll", consented: true);

        Refused(registry, "../Outside.dll");
    }

    [AvaloniaTheory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    [InlineData("bin/Entry.dll", true)]
    [InlineData("Entry.dll", false)]
    public void An_entry_that_is_a_link_or_under_one_is_refused(string entry, bool folder)
    {
        var elsewhere = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        EmitProbe(Path.Combine(elsewhere, "Entry.dll"));
        if (folder)
            Directory.CreateSymbolicLink(Path.Combine(Package, "bin"), elsewhere);
        else
            File.CreateSymbolicLink(Path.Combine(Package, "Entry.dll"), Path.Combine(elsewhere, "Entry.dll"));

        using var registry = Load(entry, consented: true);

        Refused(registry, entry);
    }

    [AvaloniaFact]
    public void A_listed_assembly_above_the_package_is_refused_and_never_mapped()
    {
        EmitProbe(Path.Combine(Package, "Entry.dll"));
        AddinFileHash[] files = [new AddinFileHash { Path = "../Dependency.dll" }];

        using var registry = Load("Entry.dll", consented: true, files);

        Refused(registry, "../Dependency.dll");
        Emit(Path.Combine(_root, "addins", "Dependency.dll"), "Dependency", "public static class Dependency { }");
        var context = new AddinLoadContext(Package, new AddinManifest { Id = "com.example.probe", Entry = "Entry.dll", Files = files });
        FluentActions.Invoking(() => context.LoadFromAssemblyName(new System.Reflection.AssemblyName("Dependency")))
            .Should().Throw<FileNotFoundException>();
        context.Unload();
    }

    // Discovery judges the package once; a folder in it can become a link while the consent prompt is open.
    [AvaloniaFact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    public async Task A_folder_that_became_a_link_while_consent_was_pending_is_refused_at_load()
    {
        var bin = Path.Combine(Package, "bin");
        Directory.CreateDirectory(bin);
        EmitProbe(Path.Combine(bin, "Entry.dll"));
        using var registry = Load("bin/Entry.dll", consented: false);
        registry.GetStatus(Package).Should().Be(AddinStatus.AwaitingConsent);
        Directory.Move(bin, Path.Combine(_root, "elsewhere"));
        Directory.CreateSymbolicLink(bin, Path.Combine(_root, "elsewhere"));
        _windows.ShowDialog(Arg.Any<IDialog>()).Returns(Task.FromResult(true));

        await registry.PromptPendingConsentAsync();

        Refused(registry, "bin/Entry.dll");
    }

    [AvaloniaTheory]
    [InlineData("bin/Entry.dll")]
    [InlineData("bin@Entry.dll")]
    public void An_unsigned_entry_in_a_folder_of_the_package_still_loads(string entry)
    {
        Directory.CreateDirectory(Path.Combine(Package, "bin"));
        EmitProbe(Path.Combine(Package, "bin", "Entry.dll"));

        using var registry = Load(entry.Replace('@', '\\'), consented: true);

        registry.GetStatus(Package).Should().Be(AddinStatus.DeveloperUnsigned);
        _host.Received(1).RegisterCommand("initialized", "probe", Arg.Any<Action>(), null, null);
    }

    private void Refused(AddinRegistry registry, string named)
    {
        registry.GetStatus(Package).Should().Be(AddinStatus.Error);
        registry.GetAll().Should().ContainSingle().Which.LoadError.Should()
            .BeEquivalentTo(new AddinMessage("Str.Addins.FileOutsidePackage", named));
        _localization.GetString("Str.Addins.FileOutsidePackage").Should().Contain("{0}");
        _host.DidNotReceive().RegisterCommand("initialized", "probe", Arg.Any<Action>(), null, null);
    }

    private AddinRegistry Load(string entry, bool consented, AddinFileHash[]? files = null)
    {
        var verifier = Substitute.For<IPackageVerifier>();
        verifier.Verify(Package).Returns(new PackageVerificationResult(PackageVerdict.Untrusted,
            new AddinManifest { Id = "com.example.probe", Title = "Probe", Entry = entry, Files = files ?? [] }, null, null, null)
            { ManifestHash = "hash" });
        var consent = new ConsentStore(Path.Combine(_root, "consent.json"));
        if (consented)
            consent.Record("com.example.probe", "", "hash", ConsentDecisions.Allow);
        var settings = Substitute.For<ISettingsService>();
        settings.LoadUnsignedAddins.Returns(true);
        var developer = Substitute.For<IDeveloperModeService>();
        developer.IsEnabled.Returns(true);
        var registry = new AddinRegistry(verifier, settings, developer, _windows, _localization, consent,
            new RevocationStore(null, Path.Combine(_root, "revocations")), Path.Combine(_root, "state.json"), Path.Combine(_root, "addins"));
        _host.Registry.Returns(registry);
        registry.LoadAll(_host);
        return registry;
    }

    private static void EmitProbe(string path) => Emit(path, "Ledger.Tools", """
        using HexIDE.Addins;
        public sealed class Probe : IAddin
        {
            public void Initialize(IHexIdeHost host) => host.RegisterCommand("initialized", "probe", () => { });
            public void Dispose() { }
        }
        """);

    private static void Emit(string path, string assemblyName, string source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(IAddin).Assembly.Location).Distinct()
            .Select(file => MetadataReference.CreateFromFile(file));
        var compilation = CSharpCompilation.Create(assemblyName, [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var output = new MemoryStream();
        var result = compilation.Emit(output);
        result.Success.Should().BeTrue(string.Join("; ", result.Diagnostics));
        File.WriteAllBytes(path, output.ToArray());
    }
}
