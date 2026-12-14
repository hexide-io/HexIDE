using HexIDE.Runtime.Serialization;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using Microsoft.Extensions.Logging.Abstractions;

namespace HexIDE.Tests.Addins;

/// <summary>
/// <see cref="IHexIdeHost.RegisterLanguageServer"/> on the real host (#2760): the server is listed under the add-in that
/// contributed it, and goes with the add-in's other contributions when its initialisation fails.
/// </summary>
public sealed class AddinLanguageServerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hexide-addin-server-" + Guid.NewGuid().ToString("N"));
    private readonly IProjectManager _projects = Substitute.For<IProjectManager>();
    private readonly IProjectRunnerService _runner = Substitute.For<IProjectRunnerService>();
    private readonly EventBus _bus = new();
    private readonly AddinEventService _events;
    private readonly LspClientRegistry _router = new([], NullLogger<LspClientRegistry>.Instance);
    private readonly AddinDiagnosticsService _diagnostics;
    private readonly IAddinRegistry _addins = Substitute.For<IAddinRegistry>();
    private readonly HexIdeHost _host;
    private readonly AddinOptionsService _options = new();
    private readonly HexIDE.Debugging.DebugLaunchService _launches = new(
        new HexIDE.Debugging.ExternalDebugService(new HexIDE.Conversations.ConversationLog()));
    private readonly HexIDE.Projects.ContributedProjects _types = new();

    public AddinLanguageServerTests()
    {
        Directory.CreateDirectory(_root);
        _events = new AddinEventService(_projects, _runner, _bus);
        _diagnostics = new AddinDiagnosticsService(_router, _projects);
        // The add-in is this test assembly, as the add-in manager would list it.
        _addins.GetAll().Returns([new AddinInfo(typeof(AddinLanguageServerTests).Assembly.Location, "Probe Add-in", "", "1.0", "")]);
        _host = new HexIdeHost(new AddinMenuService(), new AddinToolWindowService(), _events, _addins,
            new AddinEditorService(Substitute.For<IDocumentDockService>(), Substitute.For<IEditorService>(), _projects),
            new AddinProjectService(_projects), _diagnostics, new AddinCommandService(), new AddinProjectTemplateService(),
            _options, new ComponentRegistry(), _runner,
            new LanguageServerContributions(Substitute.For<HexIDE.IDE.ISettingsService>(), _router, new LanguageServerRegistrationFactory(NullLoggerFactory.Instance),
                new LanguageServerConfigLoader(NullLogger<LanguageServerConfigLoader>.Instance),
                new HashSet<string>(StringComparer.Ordinal), NullLogger<LanguageServerContributions>.Instance, null),
            _launches, _types, new AddinResourceService(), new AddinLanguagePackService(), new AddinLanguageEditingService());
    }

    public void Dispose()
    {
        _diagnostics.Dispose();
        _events.Dispose();
        Directory.Delete(_root, true);
    }

    private static AddinLanguageServer Probe() => new(new LanguageServerEntry
    {
        Id = "probe",
        DisplayName = "Probe",
        Extensions = [".md"],
        LanguageId = "markdown",
        Transport = "pipe",
        PipeName = HexIDE.Tests.LspClient.AddinServerRegistrationTests.PipeName(),
    });

    [Fact]
    public void AServerContributedFromOutsideAnyAddin_IsListedUnderItsAssemblysName()
    {
        // This test assembly is in no add-in's load context, whatever the registry lists (AddinOrigin is the add-in's).
        using var connection = _host.RegisterLanguageServer(Probe());

        _router.Connections.Should().ContainSingle().Which.Origin.Should().Be(typeof(AddinLanguageServerTests).Assembly.GetName().Name);
    }

    [Fact]
    public void OwnedHost_BindsPrefixesToItsPublishersNamespaces()
    {
        // #4258 part D: the namespaces travel from the verified add-in's origin to the registration's check.
        var owned = new AddinOwnedHost(_host, new AddinToolWindowService().ForOwner("com.example.owner"),
            new AddinOrigin("com.example.owner", "Owner Add-in") { PublisherNamespaces = ["rdcore."] });
        var outside = () => owned.RegisterLanguageServer(Probe() with { MessagePrefix = "other/" });
        outside.Should().Throw<ArgumentException>().Which.Message.Should().Contain("'other/'").And.Contain("'rdcore.'");

        using var inside = owned.RegisterLanguageServer(Probe() with { MessagePrefix = "rdcore/" });
        _router.Connections.Should().ContainSingle().Which.Origin.Should().Be("Owner Add-in");
    }

    // The Basic provider's servers belong to no package, so no package's page lists them, whatever id it names (#5597).
    [Fact]
    public void A_composed_owner_s_servers_are_listed_on_no_package_s_page()
    {
        var tools = new AddinToolWindowService();
        var provider = new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic") { IsComposed = true };
        var owned = new AddinOwnedHost(_host, tools.ForOwner(provider), provider);

        using var connection = owned.RegisterLanguageServer(Probe());

        _router.Connections.Should().ContainSingle();
        _options.ServersFor("HexIDE.Basic").Should().BeEmpty();
    }

    // The page lists a server by its registered name, and by its id where its entry names none (#6392).
    [Fact]
    public void A_server_with_no_display_name_is_listed_on_its_owner_s_page_by_its_id()
    {
        var owned = new AddinOwnedHost(_host, new AddinToolWindowService().ForOwner("com.example.owner"),
            new AddinOrigin("com.example.owner", "Owner Add-in"));
        var probe = Probe();
        probe.Entry.DisplayName = null;
        using var connection = owned.RegisterLanguageServer(probe);

        _options.ServersFor("com.example.owner").Should().ContainSingle().Which.Name.Should().Be("probe");
    }

    [Fact]
    [Trait("Issue", "4307")]
    public void OwnedHost_KeepsTheManifestOriginForEveryNewContribution()
    {
        var tools = new AddinToolWindowService();
        var owned = new AddinOwnedHost(_host, tools.ForOwner("com.example.owner"),
            new AddinOrigin("com.example.owner", "Owner Add-in"));
        using var connection = owned.RegisterLanguageServer(Probe());
        using var launch = owned.RegisterDebugLaunch(new AddinDebugLaunch("Fixture")
        {
            CreateConfigurationAsync = (_, _) => throw new NotSupportedException(),
        });
        using var type = owned.RegisterProjectType(new AddinProjectType("Fixture")
        {
            FileNames = ["*.fixture"],
            OpenAsync = (_, _, _) => throw new NotSupportedException(),
        });

        _router.Connections.Should().ContainSingle().Which.Origin.Should().Be("Owner Add-in");
        _options.ServersFor("com.example.owner").Should().ContainSingle().Which
            .Should().Be(("Probe", (AddinServerConnection)connection));
        _options.ServersFor("another-owner").Should().BeEmpty();
        _launches.Launches.Should().ContainSingle().Which.Key.Should().Be("com.example.owner/Fixture");
        _launches.Launches.Single().Origin.Should().Be("Owner Add-in");
        _types.Types.Should().ContainSingle().Which.AddinId.Should().Be("com.example.owner");
        _types.Types.Single().Origin.Should().Be("Owner Add-in");
    }

    // An assembly loaded as an add-in's: the DAP test adapter, which nothing shares with the host. From its bytes, so no
    // file stays locked behind the test.
    private static System.Reflection.Assembly LoadedAsAddin(string id, string packageDir)
    {
        var context = new AddinLoadContext(packageDir, new AddinManifest
        {
            Id = id,
            Files = [new AddinFileHash { Path = "HexIDE.Dap.TestAdapter.dll", Sha256 = new string('0', 64) }],
        });
        using var bytes = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "HexIDE.Dap.TestAdapter.dll")));
        return context.LoadFromStream(bytes);
    }

    [Fact]
    public void AnAddinIsNamedByTheManifestItsCodeWasLoadedUnder_NotByItsFiles()
    {
        // The registry lists an add-in by its package's folder, never by a DLL, and two add-ins may ship one assembly name.
        var first = LoadedAsAddin("com.example.first", Path.Combine(_root, "first"));
        var second = LoadedAsAddin("com.example.second", Path.Combine(_root, "second"));
        _addins.GetAll().Returns(
        [
            new AddinInfo(Path.Combine(_root, "first"), "First Add-in", "", "1.0", "", Id: "com.example.first"),
            new AddinInfo(Path.Combine(_root, "second"), "", "", "1.0", "", Id: "com.example.second"),
        ]);

        AddinOrigin.Of(first, _addins).Should().Be(new AddinOrigin("com.example.first", "First Add-in"));
        AddinOrigin.Of(second, _addins).Should().Be(new AddinOrigin("com.example.second", "com.example.second"),
            "an untitled add-in is called by its id, and the same assembly name in another add-in is another add-in");
    }

    [Fact]
    public void AnAddinWhoseInitialisationFails_HasTheServerItRegisteredTakenOut()
    {
        using var registry = new AddinRegistry(Substitute.For<IPackageVerifier>(), Substitute.For<ISettingsService>(),
            Substitute.For<IDeveloperModeService>(), Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(),
            new ConsentStore(Path.Combine(_root, "consent.json")),
            new RevocationStore(null, Path.Combine(_root, "revocations")), Path.Combine(_root, "state.json"), _root);
        var addin = Substitute.For<IAddin>();
        addin.When(a => a.Initialize(Arg.Any<IHexIdeHost>())).Do(call =>
        {
            call.Arg<IHexIdeHost>().RegisterLanguageServer(Probe());
            throw new InvalidOperationException("initialisation failed");
        });
        var ctx = new AddinContext(new AddinInfo("failed", "Failed", "", "", ""));

        registry.InitializeAddin(ctx, addin, AddinStatus.Loaded, _host);

        ctx.Status.Should().Be(AddinStatus.Error);
        _router.Connections.Should().BeEmpty("the server goes with the add-in's other contributions");
    }
}
