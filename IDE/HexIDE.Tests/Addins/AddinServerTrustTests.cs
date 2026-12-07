using HexIDE.Runtime.Serialization;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using Microsoft.Extensions.Logging.Abstractions;

namespace HexIDE.Tests.Addins;

public sealed class AddinServerTrustTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hexide-server-trust-" + Guid.NewGuid().ToString("N"));
    private readonly ConsentStore _consent;
    private readonly AddinRegistry _registry;
    private readonly RevocationStore _revocations;
    private readonly LspClientRegistry _router = new([], NullLogger<LspClientRegistry>.Instance);
    private readonly HexIdeHost _host;
    private readonly AddinEventService _events;
    private readonly AddinDiagnosticsService _diagnostics;
    private readonly AddinInfo _info;
    private readonly AddinContext _context;
    private readonly List<AddinContext> _contexts;
    private int _launches;
    private string Marker => Path.Combine(_root, "started.txt");

    // Fingerprints as TrustLink carries them: grouped, upper-case (#5315).
    private static readonly string PublisherKey = string.Join(" ", Enumerable.Repeat("A1B2", 16));
    private static readonly string IntermediateKey = string.Join(" ", Enumerable.Repeat("C3D4", 16));

    public AddinServerTrustTests()
    {
        Directory.CreateDirectory(_root);
        _consent = new ConsentStore(Path.Combine(_root, "consent.json"));
        _consent.Record("probe", "publisher", "hash", ConsentDecisions.Allow);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString("Str.Addins.ServerLaunchRefused").Returns("Language server launch refused for add-in '{0}'.");
        _revocations = new RevocationStore(null, _root);
        _registry = new AddinRegistry(Substitute.For<IPackageVerifier>(), Substitute.For<ISettingsService>(),
            Substitute.For<IDeveloperModeService>(), Substitute.For<IWindowManager>(), localization, _consent,
            _revocations, Path.Combine(_root, "state.json"), _root);
        _info = new AddinInfo(_root, "Probe Add-in", "", "1", "", Id: "probe", ManifestHash: "hash",
            Chain: new TrustChain { BuildVersion = "1", BuildHash = "hash", IsFirstParty = false,
                Publisher = new TrustLink("Publisher", "publisher", PublisherKey),
                Intermediate = new TrustLink("Marketplace", "intermediate", IntermediateKey),
                Root = new TrustLink("Root", "root", "key") });
        // Seed the state after package verification/initialization; these tests exercise session changes, not loading.
        _contexts = (List<AddinContext>)typeof(AddinRegistry).GetField("_contexts",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(_registry)!;
        _context = new AddinContext(_info) { Status = AddinStatus.Loaded };
        _contexts.Add(_context);
        var projects = Substitute.For<IProjectManager>();
        var runner = Substitute.For<IProjectRunnerService>();
        _events = new AddinEventService(projects, runner, new EventBus());
        _diagnostics = new AddinDiagnosticsService(_router, projects);
        _host = new HexIdeHost(new AddinMenuService(), new AddinToolWindowService(), _events, _registry,
            new AddinEditorService(Substitute.For<IDocumentDockService>(), Substitute.For<IEditorService>(), projects),
            new AddinProjectService(projects), _diagnostics, new AddinCommandService(), new AddinProjectTemplateService(),
            new AddinOptionsService(), new ComponentRegistry(), runner,
            new LanguageServerContributions(Substitute.For<HexIDE.IDE.ISettingsService>(), _router, new LanguageServerRegistrationFactory(NullLoggerFactory.Instance),
                new LanguageServerConfigLoader(NullLogger<LanguageServerConfigLoader>.Instance), [],
                NullLogger<LanguageServerContributions>.Instance, null),
            new HexIDE.Debugging.DebugLaunchService(new HexIDE.Debugging.ExternalDebugService(new HexIDE.Conversations.ConversationLog())),
            new HexIDE.Projects.ContributedProjects(), new AddinResourceService(), new AddinLanguagePackService(), new AddinLanguageEditingService());
    }

    private IAddinServerConnection Register(Func<CancellationToken, Task>? gate = null, AddinOrigin? origin = null,
        string id = "probe-server", int priority = 0, LanguageServerEntry? entry = null) =>
        _host.RegisterLanguageServer(new AddinLanguageServer(entry ?? ProbeEntry(id, priority))
        { BeforeLaunch = gate ?? (_ => { Interlocked.Increment(ref _launches); return Task.CompletedTask; }) },
            origin ?? new AddinOrigin(_info.Id, _info.Title));

    private LanguageServerEntry ProbeEntry(string id = "probe-server", int priority = 0) => new()
        {
            Id = id, DisplayName = "Probe", Extensions = [".md"], LanguageId = "markdown", Priority = priority,
            Transport = "stdio",
            Command = OperatingSystem.IsWindows() ? Path.Combine(System.Environment.SystemDirectory, "cmd.exe") : "/bin/sh",
            WorkingDirectory = _root,
            Arguments = new ServerArguments(null, OperatingSystem.IsWindows()
                ? ["/c", "echo started > started.txt"]
                : ["-c", "printf started > started.txt"]),
        };

    // Another package beside the probe, loaded or refused at load, signed by the probe's publisher.
    private string Seed(string id, string hash, bool refusedAtLoad = false)
    {
        var directory = Path.Combine(_root, id);
        _contexts.Add(new AddinContext(new AddinInfo(directory, "Package " + id, "", "1", "", Id: id, ManifestHash: hash,
            Chain: _info.Chain))
        {
            Status = refusedAtLoad ? AddinStatus.Error : AddinStatus.Loaded, RefusedAtLoad = refusedAtLoad,
            PackageDirectory = directory,
        });
        return directory;
    }

    private void Disable(string directory) =>
        ((HashSet<string>)typeof(AddinRegistry).GetField("_disabled",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(_registry)!).Add(directory);

    // The store's signature and refresh path has its own tests; this replaces only the active list.
    private void Revoke(RevokedSets revoked) =>
        typeof(RevocationStore).GetField("_active", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(_revocations, new RevocationList { Revoked = revoked });

    private Task OpenAsync() =>
        _router.OpenDocumentAsync("file:///probe.md", "# probe", TestContext.Current.CancellationToken);

    private void ShouldBeRefused(string title)
    {
        _router.Connections.Should().ContainSingle().Which.Attempt!.Steps.Should()
            .Contain(s => s.Detail != null && s.Detail.Contains(title));
        _launches.Should().Be(0);
        File.Exists(Marker).Should().BeFalse("the contributed command must not run");
    }

    // The composed provider has no package to ask, and is the only owner that starts without one (#6215).
    [Fact]
    public async Task TheComposedProvider_LaunchesWithNoPackage()
    {
        await using var connection = (AddinServerConnection)Register(
            origin: new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic") { IsComposed = true });

        await OpenAsync();

        _launches.Should().Be(1);
        File.Exists(Marker).Should().BeTrue();
    }

    // Before #6215 an owner with no loaded package launched unchecked, as the host's own assemblies and tests' did. One whose
    // package was refused at load, a duplicate or a reserved id, has nothing the user consented to, consent recorded or not.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnOwnerWithNoLoadedPackage_IsRefused(bool refusedAtLoad)
    {
        if (refusedAtLoad)
        {
            Seed("impostor", "impostor-hash", refusedAtLoad: true);
            _consent.Record("impostor", "publisher", "impostor-hash", ConsentDecisions.Allow);
        }
        using var connection = Register(origin: new AddinOrigin("impostor", "Impostor Add-in"));

        await OpenAsync();

        ShouldBeRefused("Impostor Add-in");
    }

    // A package under the provider's id is a package: only the composed flag, which no manifest sets, skips the checks.
    [Theory]
    [InlineData("consented")]
    [InlineData("unconsented")]
    [InlineData("disabled")]
    [InlineData("revoked")]
    public async Task APackageUnderTheProvidersId_IsCheckedAsAPackage(string state)
    {
        var directory = Seed(RegistrationGrants.BasicProvider, "basic-hash");
        if (state != "unconsented")
            _consent.Record(RegistrationGrants.BasicProvider, "publisher", "basic-hash", ConsentDecisions.Allow);
        using var connection = Register(origin: new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic"));
        // After registering, as the launch backstop test does: disabling first takes the server out before any launch.
        if (state == "disabled") Disable(directory);
        if (state == "revoked") Revoke(new RevokedSets { ManifestHashes = ["basic-hash"] });

        await OpenAsync();

        if (state == "consented")
        {
            _launches.Should().Be(1);
            File.Exists(Marker).Should().BeTrue();
        }
        else ShouldBeRefused("Package " + RegistrationGrants.BasicProvider);
    }

    [Fact]
    public void APackage_IsRefusedTheBundledServersId_BeforeTheRouterHasIt()
    {
        FluentActions.Invoking(() => Register(id: LanguageServerDefaults.BundledVb6Id,
                priority: LanguageServerRegistration.BundledPriority))
            .Should().Throw<InvalidOperationException>().WithMessage("Probe Add-in can't register *");

        _router.Connections.Should().BeEmpty();
    }

    // The composed provider has no publisher record, so its messages are under the namespaces its grant names, as a
    // package's are under its record's (#6215): vb/ is its own, and anything else is refused.
    [Theory]
    [InlineData("vb/", true)]
    [InlineData("rd/", false)]
    public void TheComposedProvidersMessages_AreUnderItsGrantsNamespaces(string prefix, bool allowed)
    {
        var composed = new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic") { IsComposed = true };
        var register = () => _host.RegisterLanguageServer(new AddinLanguageServer(ProbeEntry()) { MessagePrefix = prefix },
            composed);

        if (allowed)
        {
            using var connection = register();
            _router.Connections.Should().ContainSingle();
        }
        else
            register.Should().Throw<ArgumentException>().WithMessage("HexIDE.Basic's message prefix 'rd/' isn't under a namespace*'vb.'*");
    }

    [Fact]
    public void TheIdesOwnHost_RegistersNoObjectBrowserLibrary() =>
        FluentActions.Invoking(() => ((IHexIdeHost)_host).RegisterObjectBrowserLibrary(
                new ObjectBrowserLibrary("VBA", _ => Task.FromResult<IReadOnlyList<LibraryMember>?>([]))))
            .Should().Throw<InvalidOperationException>().WithMessage("*only through the host an add-in is given.");

    // The host checks and registers a copy (#6215). The add-in keeps the entry it passed, so without the copy it could change
    // the id or priority from another thread between the check and the registration being made from them.
    [Fact]
    public async Task WhatTheAddinChangesInItsEntryAfterward_ReachesNeitherTheRegistrationNorTheLaunch()
    {
        var entry = ProbeEntry();
        using var connection = Register(entry: entry);
        entry.Id = LanguageServerDefaults.BundledVb6Id;
        entry.Priority = LanguageServerRegistration.BundledPriority;
        entry.Command = Path.Combine(_root, "missing.exe");

        await OpenAsync();

        _router.Connections.Should().ContainSingle().Which.Id.Should().Be("probe-server");
        _launches.Should().Be(1);
        File.Exists(Marker).Should().BeTrue("the command checked at registration is the one that ran");
    }

    [Theory]
    [InlineData(AddinStatus.Loaded)]
    [InlineData(AddinStatus.AwaitingConsent)]
    public async Task AConsentedEnabledAddin_CanRunTheProbeCommand(AddinStatus status)
    {
        // Late initialization keeps AwaitingConsent until Initialize returns, even after Allow was recorded.
        _context.Status = status;
        await using var connection = (AddinServerConnection)Register();

        await _router.OpenDocumentAsync("file:///probe.md", "# probe", TestContext.Current.CancellationToken);

        _launches.Should().Be(1);
        File.Exists(Marker).Should().BeTrue(string.Join("; ",
            _router.Connections.SelectMany(c => c.Attempt?.Steps ?? []).Select(s => s.Detail)));
        File.ReadAllText(Marker).Trim().Should().Be("started");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task DisablingOrRevokingConsent_RemovesServersBeforeTheNextDocument(bool revoke, bool registerAfter)
    {
        using var connection = registerAfter ? null : Register();
        if (!registerAfter) _router.Connections.Should().ContainSingle();
        if (revoke) _registry.RevokeConsent("hash");
        else _registry.SetEnabled(_root, false);
        using var late = registerAfter ? Register() : null;

        await _router.OpenDocumentAsync("file:///probe.md", "# probe", TestContext.Current.CancellationToken);

        _router.Connections.Should().BeEmpty();
        _launches.Should().Be(0);
        File.Exists(Marker).Should().BeFalse("the contributed command must not run");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LaunchGate_RechecksLiveConsent_BeforeAndAfterTheAddinsGate(bool duringGate)
    {
        using var connection = Register(_ =>
        {
            Interlocked.Increment(ref _launches);
            if (duringGate) _consent.Revoke("hash");
            return Task.CompletedTask;
        });
        if (!duringGate) _consent.Revoke("hash");

        await _router.OpenDocumentAsync("file:///probe.md", "# probe", TestContext.Current.CancellationToken);

        _router.Connections.Should().ContainSingle().Which.Attempt!.Steps.Should()
            .Contain(s => s.Detail != null && s.Detail.Contains("Probe Add-in"));
        _launches.Should().Be(duringGate ? 1 : 0);
        File.Exists(Marker).Should().BeFalse("the contributed command must not run");
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("publisher")]
    [InlineData("intermediate")]
    [InlineData("build")]
    [InlineData("publisher key")]
    [InlineData("intermediate key")]
    public async Task LaunchGate_RefusesCurrentDisabledOrRevokedState(string reason)
    {
        using var connection = Register();
        if (reason == "disabled")
        {
            // Exercise the launch backstop independently of the disable handler's eager removal.
            var disabled = (HashSet<string>)typeof(AddinRegistry).GetField("_disabled",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(_registry)!;
            disabled.Add(_root);
        }
        if (reason != "disabled")
        {
            var revoked = new RevokedSets
            {
                PublisherIds = reason == "publisher" ? ["publisher"] : [],
                IntermediateIds = reason == "intermediate" ? ["intermediate"] : [],
                ManifestHashes = reason == "build" ? ["hash"] : [],
                KeyFingerprints = reason == "publisher key" ? [PublisherKey] : reason == "intermediate key" ? [IntermediateKey] : [],
            };
            // The store's signature/refresh path has its own tests; replace only the active list here.
            typeof(RevocationStore).GetField("_active",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(_revocations, new RevocationList { Revoked = revoked });
        }

        await _router.OpenDocumentAsync("file:///probe.md", "# probe", TestContext.Current.CancellationToken);

        _router.Connections.Should().ContainSingle().Which.Attempt!.Steps.Should()
            .Contain(s => s.Detail != null && s.Detail.Contains("Probe Add-in"));
        _launches.Should().Be(0);
        File.Exists(Marker).Should().BeFalse();
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    // The fixture creates the router, so it disposes it, and with it any connection a test left open.
    public async ValueTask DisposeAsync()
    {
        await _router.DisposeAsync();
        _registry.Dispose();
        _diagnostics.Dispose();
        _events.Dispose();
        Directory.Delete(_root, true);
    }
}
