using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Addins;

/// <summary>
/// An add-in's entry may not take a name a host HexIDE assembly grants its internals to, which would compile it against
/// them without reflection (#7526). A package the first-party key signed may.
/// </summary>
public sealed class ReservedEntryNameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hexide-7526-" + Guid.NewGuid().ToString("N"));
    private readonly LocalizationService _localization = new();
    private readonly IHexIdeHost _host = Substitute.For<IHexIdeHost>();
    private readonly IWindowManager _windows = Substitute.For<IWindowManager>();

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* best effort: Windows may still hold the loaded probe */ }
    }

    // ── The names ──────────────────────────────────────────────────────

    // The set read from the assemblies is exactly what the projects grant, so a new grant, or a host assembly whose
    // grants the reading misses, fails here. Every project beside the tests is one the IDE ships or the tests load.
    [Fact]
    public void The_names_read_from_the_host_s_assemblies_are_exactly_what_its_projects_grant()
    {
        var beside = Directory.EnumerateFiles(AppContext.BaseDirectory, "HexIDE*.dll")
            .Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var granted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var granting = new List<string>();
        // The language server is a process of its own, but its assembly is deployed beside the IDE's too.
        var projects = new[] { "IDE", "LspServer" }.SelectMany(folder =>
            Directory.EnumerateFiles(Path.Join(RepoTree.Root(), folder), "*.csproj", SearchOption.AllDirectories));
        foreach (var project in projects)
        {
            var xml = XDocument.Load(project);
            var assembly = xml.Descendants("AssemblyName").FirstOrDefault()?.Value ?? Path.GetFileNameWithoutExtension(project);
            var grants = xml.Descendants("InternalsVisibleTo").Select(item => (string?)item.Attribute("Include"))
                .OfType<string>().ToArray();
            if (grants.Length == 0)
                continue;
            granting.Add(assembly);
            if (beside.Contains(assembly))
                granted.UnionWith(grants);
        }

        granting.Should().OnlyContain(assembly => beside.Contains(assembly),
            "every project that grants its internals has to be beside the tests for this check to read it");
        granting.Should().Contain(["HexIDE.Core", "HexIDE", "HexIDE.Runtime", "HexIDE.Desktop"]);
        HostFriendAssemblies.GrantsBeside(AppContext.BaseDirectory).Should().BeEquivalentTo(granted);
        HostFriendAssemblies.Names.Should().Contain(granted);
    }

    // A file that can't be read as a PE image throws, so the package being checked is refused rather than let through.
    [Fact]
    public void A_grant_s_public_key_is_left_out_and_an_unreadable_file_refuses_rather_than_grants_nothing()
    {
        Directory.CreateDirectory(_root);
        var keyed = Path.Combine(_root, "HexIDE.Keyed.dll");
        Emit(keyed, "HexIDE.Keyed", """
            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Friend.One")]
            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Friend.Two")]
            """);
        var plain = Path.Combine(_root, "HexIDE.Plain.dll");
        Emit(plain, "HexIDE.Plain", "public static class Plain { }");

        HostFriendAssemblies.SimpleName("Friend.One, PublicKey=0024000004800000").Should().Be("Friend.One");
        HostFriendAssemblies.GrantsIn(keyed).Should().Equal("Friend.One", "Friend.Two");
        HostFriendAssemblies.GrantsIn(plain).Should().BeEmpty();
        HostFriendAssemblies.GrantsBeside(_root).Should().BeEquivalentTo(["Friend.One", "Friend.Two"]);

        File.WriteAllText(Path.Combine(_root, "HexIDE.Text.dll"), "not an image");
        FluentActions.Invoking(() => HostFriendAssemblies.GrantsBeside(_root)).Should().Throw<BadImageFormatException>();
    }

    // ── The refusal ────────────────────────────────────────────────────

    // The file's name doesn't matter, only the assembly's; nor does case, which the runtime ignores too.
    [AvaloniaTheory]
    [InlineData("HexIDE.Desktop", false)]
    [InlineData("hexide.desktop", false)]
    [InlineData("HexIDE.McpBridge", true)]
    public async Task An_entry_named_for_a_host_grant_is_refused_before_consent_is_asked(string name, bool verified)
    {
        using var registry = Load(name, verified, firstParty: false, consented: false);

        var info = registry.GetAll().Should().ContainSingle().Which;
        registry.GetStatus(Package).Should().Be(AddinStatus.Error);
        info.LoadError.Should().BeEquivalentTo(new AddinMessage("Str.Addins.ReservedAssemblyName", name));
        _localization.GetString("Str.Addins.ReservedAssemblyName").Should().Contain("{0}");
        _host.DidNotReceive().RegisterCommand("initialized", "probe", Arg.Any<Action>(), null, null);
        await registry.PromptPendingConsentAsync();
        await _windows.DidNotReceive().ShowDialog(Arg.Any<IDialog>());
    }

    [AvaloniaTheory]
    [InlineData("HexIDE.Desktop", true)]
    [InlineData("Ledger.Tools", false)]
    public void A_first_party_package_or_a_free_name_loads(string name, bool firstParty)
    {
        using var registry = Load(name, verified: true, firstParty, consented: true);

        registry.GetStatus(Package).Should().Be(AddinStatus.Loaded);
        _host.Received(1).RegisterCommand("initialized", "probe", Arg.Any<Action>(), null, null);
    }

    // Discovery reads the file before consent; the load reads the assembly the runtime's friend check reads. An entry
    // replaced while its consent prompt was open is refused there.
    [AvaloniaFact]
    public async Task An_entry_renamed_while_consent_was_pending_is_refused_at_load()
    {
        using var registry = Load("Ledger.Tools", verified: false, firstParty: false, consented: false);
        registry.GetStatus(Package).Should().Be(AddinStatus.AwaitingConsent);
        Emit(Path.Combine(Package, Entry), "HexIDE.Desktop", ProbeSource);
        _windows.ShowDialog(Arg.Any<IDialog>()).Returns(Task.FromResult(true));

        await registry.PromptPendingConsentAsync();

        registry.GetStatus(Package).Should().Be(AddinStatus.Error);
        registry.GetAll().Single().LoadError.Should().BeEquivalentTo(new AddinMessage("Str.Addins.ReservedAssemblyName", "HexIDE.Desktop"));
        _host.DidNotReceive().RegisterCommand("initialized", "probe", Arg.Any<Action>(), null, null);
    }

    private const string Entry = "Entry.dll";

    private const string ProbeSource = """
        using HexIDE.Addins;
        public sealed class Probe : IAddin
        {
            public void Initialize(IHexIdeHost host) => host.RegisterCommand("initialized", "probe", () => { });
            public void Dispose() { }
        }
        """;

    private string Package => Path.Combine(_root, "addins", "probe");

    private AddinRegistry Load(string name, bool verified, bool firstParty, bool consented)
    {
        Directory.CreateDirectory(Package);
        Emit(Path.Combine(Package, Entry), name, ProbeSource);
        var verifier = Substitute.For<IPackageVerifier>();
        verifier.Verify(Package).Returns(new PackageVerificationResult(
            verified ? PackageVerdict.Verified : PackageVerdict.Untrusted,
            new AddinManifest { Id = "com.example.probe", Title = "Probe", Entry = Entry }, null, null, null)
            { IsFirstParty = firstParty, ManifestHash = "hash" });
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
