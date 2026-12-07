using HexIDE.Addins;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Addins;

// The Basic provider as the package the first-party key signs, hexide.basic, holds the grant the composed provider holds
// (#6392, 3.1.6). Two rows, so every test that pins the composed row pins the signed one through this.
public sealed class SignedProviderGrantTests
{
    private static RegistrationGrant Row(bool composed) =>
        RegistrationGrants.All.Single(grant => grant.OwnerId == RegistrationGrants.BasicProvider && grant.Composed == composed);

    [Fact]
    public void The_signed_row_grants_what_the_composed_row_grants() =>
        Row(composed: false).Should().BeEquivalentTo(Row(composed: true),
            options => options.Excluding(grant => grant.Composed).Excluding(grant => grant.Namespaces));

    // A package's namespaces are its publisher record's, never a grant's (HexIdeHost.NamespacesOf), so the signed row names
    // none: a record without vb. can't borrow the composed row's.
    [Fact]
    public void The_signed_row_names_no_namespaces()
    {
        Row(composed: false).Namespaces.Should().BeEmpty();
        Row(composed: true).Namespaces.Should().Equal("vb.");
    }

    // So the signed provider's vb/ messages and vb. commands are bound only if the first-party record issues vb.: the record
    // committed under firstparty/ must, as every package the first-party key signs carries it (supervisor's ruling 5 on
    // #6392). It fails outright until it does, so a release can't ship a provider whose server prefix nothing binds. The
    // record from before the v1 swap (#4109) carries no namespaces at all.
    [Fact]
    public void The_committed_first_party_record_issues_the_providers_namespaces()
    {
        var path = Path.Combine(RepoTree.Root(), "IDE", "HexIDE.AddinPacker", "firstparty", "publisher.json");
        var record = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllBytes(path), AddinJsonContext.Default.PublisherRecord);

        var issued = PublisherNamespaces.From(record?.Namespaces);

        issued.Should().NotBeNull("the first-party record must carry a namespaces list, as a v1 record does");
        issued.Should().Contain(Row(composed: true).Namespaces);
    }

    [Theory]
    [InlineData("composed", true)]
    [InlineData("signed", false)]
    [InlineData("unsigned build", null)]
    [InlineData("third party", null)]
    public void Each_origin_is_served_by_its_own_row_or_none(string origin, bool? row)
    {
        var owner = origin switch
        {
            "composed" => new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic") { IsComposed = true },
            "signed" => new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic", IsFirstParty: true),
            "unsigned build" => new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic", IsFirstParty: true,
                IsDeveloperUnsigned: true),
            _ => new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic"),
        };

        var grant = RegistrationGrants.For(owner);

        if (row is { } composed) grant.Should().BeSameAs(Row(composed));
        else grant.Should().BeNull();
    }
}
