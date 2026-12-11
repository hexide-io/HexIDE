using HexIDE.Addins;
using HexIDE.Lsp;
using Microsoft.Extensions.Logging.Abstractions;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

/// <summary>
/// The bundled server registered by its provider through the contributions, with the user's adjustment of its id layered
/// over it there, rather than contributed as a default the file is layered over (#6215). What the user wrote, and what they
/// are told, must come out as it did.
/// </summary>
public sealed class BundledServerRegistrationTests : IDisposable
{
    private const string Vb6 = LanguageServerDefaults.BundledVb6Id;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hexide-bundled-" + Guid.NewGuid().ToString("N"));
    private readonly List<IAsyncDisposable> _routers = [];


    public BundledServerRegistrationTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        foreach (var router in _routers) router.DisposeAsync().AsTask().GetAwaiter().GetResult();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private static LanguageServerEntry Bundled() => new()
    {
        Id = Vb6,
        DisplayName = "HexIDE VB6 Language Server",
        Extensions = DocumentLanguage.Vb6Extensions,
        LanguageId = DocumentLanguage.Vb6,
        Transport = "stdio",
        Command = "HexIDE.VbLspServer",
        Priority = LanguageServerRegistration.BundledPriority,
    };

    private LanguageServerConfigLoader Loader(string? json)
    {
        var path = Path.Combine(_dir, "lsp-servers.json");
        if (json is null) File.Delete(path);
        else File.WriteAllText(path, json);
        return new LanguageServerConfigLoader(path, NullLogger<LanguageServerConfigLoader>.Instance);
    }

    private LanguageServerCommandStore Store(string name) => new(Path.Combine(_dir, name + ".json"));

    // Before #6215: the bundled entry a default, the file layered over it by the load.
    private IReadOnlyList<LanguageServerConfigProblem> LoadOverDefault(string? json, LanguageServerCommandStore seen) =>
        Loader(json).Load([Bundled()], seen).Problems;

    // After: no default, and the provider's entry registered through the contributions with the adjustment layered over it.
    private (LspClientRegistry Router, LanguageServerContributions Contributions) Compose(string? json,
        LanguageServerCommandStore? seen = null, IReadOnlyList<LanguageServerEntry>? installed = null)
    {
        var loader = Loader(json);
        var configuration = loader.Load([], seen, reservedIds: RegistrationGrants.BundledLanguageServerIds);
        var router = new LspClientRegistry([], NullLogger<LspClientRegistry>.Instance);
        _routers.Add(router);
        var contributions = new LanguageServerContributions(Substitute.For<HexIDE.IDE.ISettingsService>(), router,
            new LanguageServerRegistrationFactory(NullLoggerFactory.Instance) { BundledIds = RegistrationGrants.BundledLanguageServerIds },
            loader, configuration.Entries.Select(e => e.Id).OfType<string>().ToHashSet(StringComparer.Ordinal),
            NullLogger<LanguageServerContributions>.Instance, null, seen)
        {
            Overlays = configuration.Overlays,
            ReservedOwners = new Dictionary<string, string>(StringComparer.Ordinal) { [Vb6] = RegistrationGrants.BasicProvider },
            // The host's own entry for its server, which the holder's registration is completed with (#6392).
            BundledEntries = () => installed ?? [Bundled()],
        };
        contributions.ReportWaitingOverlays();
        return (router, contributions);
    }

    private static AddinServerConnection RegisterAsProvider(LanguageServerContributions contributions, bool holds = true) =>
        contributions.Register(new AddinLanguageServer(Bundled()), "HexIDE.Basic", RegistrationGrants.BasicProvider, null, holds);

    private static string[] Announced(IEnumerable<LanguageServerConfigProblem> problems) =>
        problems.Where(p => p.Kind == LanguageServerConfigProblemKind.UnseenCommand).Select(p => p.Message).ToArray();

    // The one that matters most: a file that changes what runs under the bundled id is announced as before, and the
    // bundled server's own command is announced no more and no less. Each route has a store of its own, and each starts
    // once with no file, which records the shipped command, then once with the file.
    [Theory]
    [InlineData(null, false)]
    [InlineData("""{"version":1,"servers":[{"id":"hexide.vb6","command":"C:/elsewhere/server.exe"}]}""", true)]
    [InlineData("""{"version":1,"arguments":{"hexide.vb6":["--elsewhere"]}}""", true)]
    [InlineData("""{"version":1,"servers":[{"id":"hexide.vb6","priority":3}],"arguments":{"hexide.vb6":["--x"]}}""", true)]
    [InlineData("""{"version":1,"servers":[{"id":"hexide.vb6","transport":"websocket","endpoint":"ws://127.0.0.1:9/"}]}""", true)]
    [InlineData("""{"version":1,"servers":[{"id":"hexide.vb6","environment":{"X":"1"}}]}""", true)]
    // What changes nothing that runs is announced by neither.
    [InlineData("""{"version":1,"servers":[{"id":"hexide.vb6","priority":3,"trace":"verbose"}]}""", false)]
    public void What_runs_under_the_bundled_id_is_announced_as_it_was(string? json, bool announcedOnTheSecondStart)
    {
        var before = Store("before");
        var after = Store("after");

        foreach (var (file, start) in new[] { ((string?)null, 1), (json, 2) })
        {
            var expected = Announced(LoadOverDefault(file, before));
            var (router, contributions) = Compose(file, after);
            using var connection = RegisterAsProvider(contributions);

            Announced(router.ConfigurationProblems).Should().Equal(expected, $"start {start} announces as before");
            if (start == 1) expected.Should().ContainSingle("the shipped command is new to a fresh store");
            else if (announcedOnTheSecondStart) expected.Should().ContainSingle();
            else expected.Should().BeEmpty();
        }
    }

    [Fact]
    public void An_adjustment_is_layered_over_the_server_each_time_it_registers_and_waits_between()
    {
        var (router, contributions) = Compose("""{"version":1,"servers":[{"id":"hexide.vb6","priority":7}]}""");
        router.ConfigurationProblems.Should().ContainSingle(p => p.EntryId == Vb6)
            .Which.Code.Should().Be("OverlayWaiting");

        for (var time = 1; time <= 2; time++)
        {
            var connection = RegisterAsProvider(contributions);
            router.Connections.Should().ContainSingle().Which.Priority.Should().Be(7, $"registration {time} is adjusted");
            router.ConfigurationProblems.Should().NotContain(p => p.Code == "OverlayWaiting");

            connection.Dispose();
            router.ConfigurationProblems.Should().ContainSingle(p => p.Code == "OverlayWaiting", "withdrawn, it waits again");
        }
    }

    // Only the owner the id is reserved for has the adjustment layered over its server: the host decides that, and the
    // contributions take nothing else's server as the user's to adjust.
    [Fact]
    public void An_adjustment_is_layered_only_over_the_holders_server()
    {
        var (router, contributions) = Compose("""{"version":1,"servers":[{"id":"hexide.vb6","priority":7}]}""");

        using var connection = RegisterAsProvider(contributions, holds: false);

        router.Connections.Should().ContainSingle().Which.Priority.Should().Be(LanguageServerRegistration.BundledPriority);
    }

    // The user replacing the server, or switching it off, is their choice for the holder's server, not a clash: no problem
    // row beyond what they're told today, and a refusal the provider logs and carries on from.
    [Fact]
    public void A_complete_entry_replaces_the_holders_server_quietly()
    {
        var (router, contributions) = Compose("""
            {"version":1,"servers":[{"id":"hexide.vb6","extensions":[".bas"],"languageId":"vb6","transport":"stdio",
             "command":"my-vb6-server"}]}
            """);

        FluentActions.Invoking(() => RegisterAsProvider(contributions)).Should().Throw<InvalidOperationException>();

        router.ConfigurationProblems.Should().NotContain(p => p.EntryId == Vb6);
        router.Connections.Should().BeEmpty("the configured replacement is the router's own, built at startup in the IDE");
    }

    [Fact]
    public void Another_owners_id_that_the_configuration_names_is_still_reported()
    {
        var (router, contributions) = Compose("""
            {"version":1,"servers":[{"id":"md","extensions":[".md"],"languageId":"markdown","transport":"stdio","command":"md"}]}
            """);
        var entry = Bundled();
        entry.Id = "md";
        entry.Priority = 0;

        FluentActions.Invoking(() => contributions.Register(new AddinLanguageServer(entry), "Probe", "probe", null, false))
            .Should().Throw<InvalidOperationException>();

        router.ConfigurationProblems.Should().ContainSingle(p => p.EntryId == "md").Which.EntryRejected.Should().BeTrue();
    }

    [Fact]
    public void Switching_the_server_off_says_so_as_before_and_quietly_refuses_it()
    {
        const string off = """{"version":1,"servers":[{"id":"hexide.vb6","enabled":false}]}""";
        var before = LoadOverDefault(off, Store("before")).Where(p => p.EntryId == Vb6).Select(p => p.Message);
        var (router, contributions) = Compose(off);

        FluentActions.Invoking(() => RegisterAsProvider(contributions)).Should().Throw<InvalidOperationException>();

        router.ConfigurationProblems.Where(p => p.EntryId == Vb6).Select(p => p.Message).Should().Equal(before);
        router.Connections.Should().BeEmpty();
    }

    // Layered, the entry is checked as any contributed one: one the user's adjustment breaks registers nothing, and says why.
    [Fact]
    public void An_adjustment_that_breaks_the_entry_registers_nothing_and_says_why()
    {
        var (router, contributions) = Compose("""{"version":1,"servers":[{"id":"hexide.vb6","transport":"carrier-pigeon"}]}""");

        FluentActions.Invoking(() => RegisterAsProvider(contributions)).Should().Throw<ArgumentException>();

        router.Connections.Should().BeEmpty();
        router.ConfigurationProblems.Should().Contain(p => p.EntryId == Vb6 && p.EntryRejected);
    }

    // The holder names its server by id alone, and what runs is the host's own entry (#6392): its name and the bundled
    // priority, neither of which the holder gave.
    [Fact]
    public void The_holder_names_its_server_by_id_and_the_host_s_entry_runs()
    {
        var (router, contributions) = Compose(null);

        using var connection = contributions.Register(new AddinLanguageServer(new LanguageServerEntry { Id = Vb6 }), "HexIDE.Basic",
            RegistrationGrants.BasicProvider, null, holdsReservedId: true);

        var registered = router.Connections.Should().ContainSingle().Subject;
        registered.Id.Should().Be(Vb6);
        registered.DisplayName.Should().Be(Bundled().DisplayName);
        registered.Priority.Should().Be(LanguageServerRegistration.BundledPriority);
        // The name the add-in's page lists it by is the completed entry's too, not the holder's id (supervisor, #6411).
        connection.DisplayName.Should().Be(Bundled().DisplayName);
    }

    // An installation without the server has no entry to complete it with, so nothing is registered, as nothing was before
    // the provider registered it.
    [Fact]
    public void An_installation_without_the_server_registers_nothing()
    {
        var (router, contributions) = Compose(null, installed: []);

        FluentActions.Invoking(() => contributions.Register(new AddinLanguageServer(new LanguageServerEntry { Id = Vb6 }),
                "HexIDE.Basic", RegistrationGrants.BasicProvider, null, holdsReservedId: true))
            .Should().Throw<InvalidOperationException>().WithMessage($"*'{Vb6}'*isn't in this installation*");
        router.Connections.Should().BeEmpty();
    }

    // Only the holder's entry is completed: anyone else's id-only entry is checked as it stands, and has no command to run.
    [Fact]
    public void An_owner_without_the_grant_gets_nothing_completed()
    {
        var (router, contributions) = Compose(null);

        FluentActions.Invoking(() => contributions.Register(new AddinLanguageServer(new LanguageServerEntry { Id = "probe.server" }),
                "Probe", "probe", null, holdsReservedId: false))
            .Should().Throw<ArgumentException>();
        router.Connections.Should().BeEmpty();
    }
}
