using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Tests.Addins;

// A package's entry may not go by a name the host shares, HexIDE.*, Avalonia* or System.*, unless it's HexIDE's own (#6392).
// Once a Release host no longer carries HexIDE.Runtime, a third party's HexIDE.Runtime would be the only assembly of that name
// in the process, so it's refused before it loads.
public sealed class SharedEntryNameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hexide-shared-entry-" + Guid.NewGuid().ToString("N"));
    private readonly LocalizationService _localization = new();
    private readonly IHexIdeHost _host = Substitute.For<IHexIdeHost>();

    private enum Signer { ThirdParty, FirstParty, Unsigned }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* best effort: Windows may still hold the loaded probe */ }
    }

    private string Folder => Path.Combine(_root, "addins", "pkg");

    [AvaloniaFact]
    public void A_third_party_entry_named_HexIDE_Runtime_is_refused_before_it_loads()
    {
        using var registry = Load(Signer.ThirdParty, assemblyName: "HexIDE.Runtime", entryFile: "HexIDE.Runtime.dll");

        Refused(registry, "HexIDE.Runtime");
    }

    [AvaloniaFact]
    public void The_same_entry_signed_first_party_loads()
    {
        using var registry = Load(Signer.FirstParty, assemblyName: "HexIDE.Runtime", entryFile: "HexIDE.Runtime.dll");

        registry.GetStatus(Folder).Should().Be(AddinStatus.Loaded);
        _host.Received(1).RegisterCommand("initialized", "pkg", Arg.Any<Action>(), null, null);
    }

    // The file renamed doesn't hide it: the name in the assembly's own metadata is read too.
    [AvaloniaFact]
    public void An_entry_file_renamed_is_refused_by_its_metadata_name()
    {
        using var registry = Load(Signer.ThirdParty, assemblyName: "HexIDE.Runtime", entryFile: "Innocent.dll");

        Refused(registry, "HexIDE.Runtime");
    }

    [AvaloniaTheory]
    [InlineData("Avalonia.Themes.Probe")]
    [InlineData("System.Probe")]
    [InlineData("HexIDE")]
    public void Each_shared_family_is_refused_to_a_third_party(string name)
    {
        using var registry = Load(Signer.ThirdParty, assemblyName: name, entryFile: name + ".dll");

        Refused(registry, name);
    }

    [AvaloniaFact]
    public void A_third_party_entry_with_a_name_of_its_own_loads()
    {
        using var registry = Load(Signer.ThirdParty, assemblyName: "Acme.Addin", entryFile: "Acme.Addin.dll");

        registry.GetStatus(Folder).Should().Be(AddinStatus.Loaded);
    }

    // A developer's unsigned build of HexIDE's own add-in, AI Chat's HexIDE.AIChat say, loads in developer mode in a Debug
    // build, the only build where developer mode exists. A registry standing for a Release build refuses it.
    [AvaloniaTheory]
    [InlineData(true, AddinStatus.DeveloperUnsigned)]
    [InlineData(false, AddinStatus.Error)]
    public void An_unsigned_entry_with_a_shared_name_loads_only_in_a_Debug_build(bool debugBuild, AddinStatus status)
    {
        using var registry = Load(Signer.Unsigned, assemblyName: "HexIDE.AIChat", entryFile: "HexIDE.AIChat.dll",
            debugBuild: debugBuild);

        registry.GetStatus(Folder).Should().Be(status);
        if (!debugBuild) Refused(registry, "HexIDE.AIChat");
    }

    private void Refused(AddinRegistry registry, string name)
    {
        registry.GetStatus(Folder).Should().Be(AddinStatus.Error);
        registry.GetAll().Single(info => info.AssemblyPath == Folder).LoadError
            .Should().BeEquivalentTo(new AddinMessage("Str.Addins.SharedEntryName", name));
        _localization.GetString("Str.Addins.SharedEntryName").Should().Contain("{0}");
        _host.DidNotReceive().RegisterCommand("initialized", Arg.Any<string>(), Arg.Any<Action>(), null, null);
    }

    private AddinRegistry Load(Signer signer, string assemblyName, string entryFile, bool debugBuild = true)
    {
        Directory.CreateDirectory(Folder);
        Compile(Path.Combine(Folder, entryFile), assemblyName);
        var verifier = Substitute.For<IPackageVerifier>();
        verifier.Verify(Folder).Returns(new PackageVerificationResult(
            signer == Signer.Unsigned ? PackageVerdict.Untrusted : PackageVerdict.Verified,
            new AddinManifest { Id = "com.example.probe", Title = "Probe", Entry = entryFile }, null, null, null)
            { IsFirstParty = signer == Signer.FirstParty, ManifestHash = "hash" });
        var consent = new ConsentStore(Path.Combine(_root, "consent.json"));
        consent.Record("com.example.probe", "", "hash", ConsentDecisions.Allow);
        var settings = Substitute.For<ISettingsService>();
        settings.LoadUnsignedAddins.Returns(true);
        var developer = Substitute.For<IDeveloperModeService>();
        developer.IsEnabled.Returns(true);
        _host.ToolWindows.Returns(new AddinToolWindowService(_localization));
        var registry = new AddinRegistry(verifier, settings, developer, Substitute.For<IWindowManager>(), _localization,
            consent, new RevocationStore(null, Path.Combine(_root, "revocations")), Path.Combine(_root, "state.json"),
            Path.Combine(_root, "addins"))
        {
            DeveloperBuild = debugBuild,
        };
        _host.Registry.Returns(registry);
        registry.LoadAll(_host);
        return registry;
    }

    private static void Compile(string path, string assemblyName)
    {
        var source = """
            using System;
            using HexIDE.Addins;
            public sealed class SharedNameProbe : IAddin
            {
                public void Initialize(IHexIdeHost host) => host.RegisterCommand("initialized", "pkg", () => { });
                public void Dispose() { }
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(IAddin).Assembly.Location).Distinct()
            .Select(file => MetadataReference.CreateFromFile(file));
        var result = CSharpCompilation.Create(assemblyName, [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)).Emit(path);
        result.Success.Should().BeTrue(string.Join("; ", result.Diagnostics));
    }
}
