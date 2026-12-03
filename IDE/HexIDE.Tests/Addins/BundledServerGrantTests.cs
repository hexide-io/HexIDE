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
        // A package under the provider's id isn't the provider: the grant is the composed owner's until phase 3 moves it.
        "package named as the provider" => new AddinOrigin(RegistrationGrants.BasicProvider, "Impostor", IsFirstParty: true),
        _ => new AddinOrigin("probe", "Probe Add-in"),
    };

    private static LanguageServerEntry Entry(string id, int priority) => new()
    {
        Id = id, DisplayName = id, Extensions = [".bas"], LanguageId = "vb6", Transport = "stdio", Command = "server",
        Priority = priority,
    };

    [Theory]
    [InlineData("provider", Vb6, Bundled, null)]
    [InlineData("provider", Vb6, 0, typeof(ArgumentException))]
    [InlineData("provider", "other", Bundled, typeof(InvalidOperationException))]
    [InlineData("provider", "other", 0, null)]
    [InlineData("package", Vb6, Bundled, typeof(InvalidOperationException))]
    [InlineData("package", Vb6, 0, typeof(InvalidOperationException))]
    [InlineData("package", "other", Bundled, typeof(InvalidOperationException))]
    [InlineData("package", "other", Bundled - 1, null)]
    [InlineData("package", "other", 0, null)]
    [InlineData("package named as the provider", Vb6, Bundled, typeof(InvalidOperationException))]
    // Reserved in any case, as HexIDE's own package ids are, and held only exactly: the granted owner too is refused a variant.
    [InlineData("package", "HEXIDE.VB6", 0, typeof(InvalidOperationException))]
    [InlineData("provider", "Hexide.Vb6", Bundled, typeof(InvalidOperationException))]
    public void Only_the_granted_owner_registers_the_bundled_id_and_only_with_the_bundled_priority(
        string owner, string id, int priority, Type? refused)
    {
        var origin = Origin(owner);
        var check = () => RegistrationGrants.CheckLanguageServer(Entry(id, priority), origin);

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

    // Phase 3 loads the provider as a package the first-party key signs, and its grant moves with it: the check follows the
    // grant, so a signed package holds it then, and an unsigned developer build of the same id never does.
    [Theory]
    [InlineData(false, null)]
    [InlineData(true, typeof(InvalidOperationException))]
    public void A_package_grant_is_held_only_by_the_signed_package(bool developerUnsigned, Type? refused)
    {
        IReadOnlyList<RegistrationGrant> grants =
            [new RegistrationGrant(RegistrationGrants.BasicProvider, Composed: false) { BundledLanguageServers = [Vb6] }];
        var origin = new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic", IsFirstParty: true,
            IsDeveloperUnsigned: developerUnsigned);

        var check = () => RegistrationGrants.CheckLanguageServer(Entry(Vb6, Bundled), origin, grants);

        if (refused is null) check.Should().NotThrow();
        else check.Should().Throw<InvalidOperationException>();
    }

    // A grant that reserves a server id takes the bundled server's place in routing and priority, so a new one is a decision
    // to review, not a line to add: this names whichever grant changed.
    [Fact]
    public void Only_the_Basic_provider_reserves_a_language_server_id()
    {
        RegistrationGrants.All.Where(grant => grant.BundledLanguageServers.Count > 0)
            .Select(grant => (grant.OwnerId, grant.Composed, Ids: string.Join(",", grant.BundledLanguageServers)))
            .Should().Equal((RegistrationGrants.BasicProvider, true, Vb6));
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
        using var provider = new HexIDE.Runtime.BasicProvider { LanguageServers = [Entry(Vb6, Bundled), Entry("second", 0)] };

        FluentActions.Invoking(() => provider.Initialize(host)).Should().NotThrow();

        host.Received(1).RegisterRunEngine(Arg.Any<Func<HexIDE.IDE.RunEngineServices, HexIDE.IDE.IRunEngine>>());
        host.Received(2).RegisterLanguageServer(Arg.Any<AddinLanguageServer>());
    }
}
