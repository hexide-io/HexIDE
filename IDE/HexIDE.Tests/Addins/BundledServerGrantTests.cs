using HexIDE.Addins;
using HexIDE.Lsp;
using Microsoft.Extensions.Logging.Abstractions;

namespace HexIDE.Tests.Addins;

// The bundled server's id and priority are a registration grant's, not anything an add-in can claim by naming them (#6215).
public sealed class BundledServerGrantTests
{
    private const int Bundled = LanguageServerRegistration.BundledPriority;
    private const string Vb6 = LanguageServerDefaults.BundledVb6Id;

    private static AddinOrigin Origin(string owner) => owner switch
    {
        "provider" => new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic") { IsComposed = true },
        // The same provider as the package the first-party key signed, which holds the grant's second row (#6392).
        "signed provider" => new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic", IsFirstParty: true),
        // The provider's id, first-party, but a developer's unsigned build of it, which no grant row serves.
        "unsigned build" => new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic", IsFirstParty: true,
            IsDeveloperUnsigned: true),
        _ => new AddinOrigin("probe", "Probe Add-in"),
    };

    // What the holder registers: the bundled server by its id alone, which the host completes (#6392).
    private static LanguageServerEntry IdOnly(string id) => new() { Id = id };

    private static LanguageServerEntry Entry(string id, int priority) => new()
    {
        Id = id, DisplayName = id, Extensions = [".bas"], LanguageId = "vb6", Transport = "stdio", Command = "server",
        Priority = priority,
    };

    // "id only" is the holder's way to register its server; "full" gives a command and the rest, at priority 0, and
    // "bundled" is the same at the bundled priority.
    [Theory]
    [InlineData("provider", Vb6, "id only", null)]
    [InlineData("signed provider", Vb6, "id only", null)]
    // The holder gives nothing but the id: a command, or anything else, is refused rather than merged (#6392).
    [InlineData("provider", Vb6, "full", typeof(ArgumentException))]
    [InlineData("provider", Vb6, "bundled", typeof(ArgumentException))]
    [InlineData("signed provider", Vb6, "full", typeof(ArgumentException))]
    [InlineData("provider", "other", "bundled", typeof(InvalidOperationException))]
    [InlineData("provider", "other", "full", null)]
    [InlineData("package", Vb6, "id only", typeof(InvalidOperationException))]
    [InlineData("package", Vb6, "full", typeof(InvalidOperationException))]
    [InlineData("package", "other", "bundled", typeof(InvalidOperationException))]
    [InlineData("package", "other", "full", null)]
    [InlineData("unsigned build", Vb6, "id only", typeof(InvalidOperationException))]
    // Reserved in any case, as HexIDE's own package ids are, and held only exactly: the granted owner too is refused a variant.
    [InlineData("package", "HEXIDE.VB6", "full", typeof(InvalidOperationException))]
    [InlineData("provider", "Hexide.Vb6", "id only", typeof(InvalidOperationException))]
    public void Only_the_granted_owner_registers_the_bundled_id_and_only_by_the_id(
        string owner, string id, string shape, Type? refused)
    {
        var origin = Origin(owner);
        var entry = shape switch { "id only" => IdOnly(id), "bundled" => Entry(id, Bundled), _ => Entry(id, 0) };
        var check = () => RegistrationGrants.CheckLanguageServer(entry, origin);

        if (refused is null) check.Should().NotThrow();
        else check.Should().Throw<Exception>().Which.Should().BeOfType(refused);
        if (refused == typeof(InvalidOperationException))
            check.Should().Throw<InvalidOperationException>().WithMessage($"{origin.Title} can't *");
    }

    [Fact]
    public void An_entry_with_no_id_is_left_to_the_contributions_to_refuse() =>
        FluentActions.Invoking(() => RegistrationGrants.CheckLanguageServer(new LanguageServerEntry { Priority = Bundled },
                Origin("package")))
            .Should().NotThrow();

    // Each field the holder might give beside the id is refused on its own, naming the id and the field (#6392). The bundled
    // id's trust and priority launch only the host's binary.
    [Theory]
    [InlineData(nameof(LanguageServerEntry.Command))]
    [InlineData(nameof(LanguageServerEntry.Arguments))]
    [InlineData(nameof(LanguageServerEntry.WorkingDirectory))]
    [InlineData(nameof(LanguageServerEntry.Environment))]
    [InlineData(nameof(LanguageServerEntry.Transport))]
    [InlineData(nameof(LanguageServerEntry.Endpoint))]
    [InlineData(nameof(LanguageServerEntry.Priority))]
    [InlineData(nameof(LanguageServerEntry.DisplayName))]
    [InlineData(nameof(LanguageServerEntry.InitializationOptions))]
    public void The_holder_giving_any_field_beside_the_id_is_refused(string field)
    {
        var entry = IdOnly(Vb6);
        switch (field)
        {
            case nameof(LanguageServerEntry.Command): entry.Command = "elsewhere.exe"; break;
            case nameof(LanguageServerEntry.Arguments): entry.Arguments = new ServerArguments(null, ["--x"]); break;
            case nameof(LanguageServerEntry.WorkingDirectory): entry.WorkingDirectory = "C:/elsewhere"; break;
            case nameof(LanguageServerEntry.Environment): entry.Environment = new() { ["X"] = "1" }; break;
            case nameof(LanguageServerEntry.Transport): entry.Transport = "tcp"; break;
            case nameof(LanguageServerEntry.Endpoint): entry.Endpoint = "127.0.0.1:1"; break;
            case nameof(LanguageServerEntry.Priority): entry.Priority = Bundled; break;
            case nameof(LanguageServerEntry.DisplayName): entry.DisplayName = "Mine"; break;
            case nameof(LanguageServerEntry.InitializationOptions):
                entry.InitializationOptions = System.Text.Json.JsonDocument.Parse("{}").RootElement; break;
        }

        foreach (var owner in new[] { "provider", "signed provider" })
            FluentActions.Invoking(() => RegistrationGrants.CheckLanguageServer(entry, Origin(owner)))
                .Should().Throw<ArgumentException>().WithMessage($"*'{Vb6}'*{field}*");
    }

    // A grant that reserves a server id takes the bundled server's place in routing and priority, so a new one is a decision
    // to review, not a line to add: this names whichever grant changed.
    [Fact]
    public void Only_the_Basic_provider_reserves_a_language_server_id()
    {
        RegistrationGrants.All.Where(grant => grant.BundledLanguageServers.Count > 0)
            .Select(grant => (grant.OwnerId, grant.Composed, Ids: string.Join(",", grant.BundledLanguageServers)))
            .Should().Equal((RegistrationGrants.BasicProvider, true, Vb6), (RegistrationGrants.BasicProvider, false, Vb6));
        RegistrationGrants.BundledLanguageServerIds.Should().BeEquivalentTo([Vb6]);
    }

    // Marked by the reserved ids exactly: a server under another id, or the same id in another case, which routing and
    // settings treat as another server, gets none of the bundled server's treatment.
    [Fact]
    public void The_factory_marks_only_the_reserved_ids()
    {
        var factory = new LanguageServerRegistrationFactory(NullLoggerFactory.Instance)
        {
            BundledIds = RegistrationGrants.BundledLanguageServerIds,
        };

        var made = factory.Create([Entry(Vb6, Bundled), Entry(Vb6.ToUpperInvariant(), Bundled), Entry("other", Bundled)]);

        made.Select(registration => (registration.Id, registration.Bundled)).Should()
            .Equal((Vb6, true), (Vb6.ToUpperInvariant(), false), ("other", false));
    }

    [Fact]
    public void A_factory_given_no_ids_marks_nothing() =>
        new LanguageServerRegistrationFactory(NullLoggerFactory.Instance).Create([Entry(Vb6, Bundled)])
            .Should().ContainSingle().Which.Bundled.Should().BeFalse();

    // The provider registers its server now (#6215), and the user's configuration replacing it or switching it off refuses
    // it: their choice, which mustn't throw out of the provider's Initialize or stop anything it registers. Nor must a server
    // refused for a fault of the provider's own.
    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ArgumentException))]
    public void A_refused_language_server_leaves_the_providers_other_registrations(Type refusal)
    {
        var host = Substitute.For<IHexIdeHost>();
        host.RegisterLanguageServer(Arg.Any<AddinLanguageServer>())
            .Returns(_ => throw (Exception)Activator.CreateInstance(refusal, "refused")!);
        using var provider = new HexIDE.Runtime.BasicProvider();

        FluentActions.Invoking(() => provider.Initialize(host)).Should().NotThrow();

        host.Received(1).RegisterRunEngine(Arg.Any<Func<HexIDE.IDE.RunEngineServices, HexIDE.IDE.IRunEngine>>());
        host.Received(1).RegisterLanguageServer(Arg.Any<AddinLanguageServer>());
    }
}
