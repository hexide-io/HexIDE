using HexIDE.Addins;

namespace HexIDE.Tests.Addins;

// The libraries an add-in lists in the Object Browser (#6215): granted by name, held exactly, and only added.
public sealed class ObjectBrowserLibraryRegistrationTests
{
    private static readonly AddinOrigin Provider = new(RegistrationGrants.BasicProvider, "HexIDE.Basic") { IsComposed = true };

    private static ObjectBrowserLibrary Library(string name, IReadOnlyList<LibraryMember>? members = null) =>
        new(name, _ => Task.FromResult<IReadOnlyList<LibraryMember>?>(members ?? [new LibraryMember("Len", "Len(String)")]));

    [Fact]
    public async Task The_provider_lists_VBA_until_it_takes_it_out()
    {
        var service = new AddinObjectBrowserLibraryService();
        var changes = new List<string>();
        service.Changed += changes.Add;

        var handle = service.Register(Library("VBA"), Provider);

        service.Has("VBA").Should().BeTrue();
        (await service.MembersAsync("VBA", TestContext.Current.CancellationToken)).Should().ContainSingle()
            .Which.Name.Should().Be("Len");
        handle.Dispose();
        handle.Dispose();
        service.Has("VBA").Should().BeFalse();
        (await service.MembersAsync("VBA", TestContext.Current.CancellationToken)).Should().BeNull();
        changes.Should().Equal("VBA", "VBA");
    }

    // Held exactly, and only by a grant that names it: a package under the provider's id holds the composed grant no more
    // than any other package does.
    [Theory]
    [InlineData("package", "VBA")]
    [InlineData("unsigned build of the provider", "VBA")]
    [InlineData("provider", "vba")]
    [InlineData("provider", "Excel")]
    public void A_library_the_owners_grant_doesnt_name_is_refused(string owner, string name)
    {
        var origin = owner switch
        {
            "provider" => Provider,
            // A developer's unsigned build of the provider's id holds neither row (#6392).
            "unsigned build of the provider" => new AddinOrigin(RegistrationGrants.BasicProvider, "Impostor", IsFirstParty: true,
                IsDeveloperUnsigned: true),
            _ => new AddinOrigin("probe", "Probe Add-in"),
        };
        var service = new AddinObjectBrowserLibraryService();

        FluentActions.Invoking(() => service.Register(Library(name), origin)).Should().Throw<InvalidOperationException>()
            .WithMessage($"{origin.Title} isn't one HexIDE lets list the {name} library*");

        service.Has(name).Should().BeFalse();
    }

    [Fact]
    public void A_second_owner_of_a_held_name_is_refused_naming_both()
    {
        var other = new AddinOrigin("other", "Other Add-in", IsFirstParty: true);
        var service = new AddinObjectBrowserLibraryService
        {
            Grants =
            [
                new RegistrationGrant(RegistrationGrants.BasicProvider, Composed: true) { ObjectBrowserLibraries = ["VBA"] },
                new RegistrationGrant("other", Composed: false) { ObjectBrowserLibraries = ["VBA"] },
            ],
        };
        using var first = service.Register(Library("VBA"), Provider);

        FluentActions.Invoking(() => service.Register(Library("VBA"), other)).Should().Throw<InvalidOperationException>()
            .WithMessage("Other Add-in can't list the VBA library: HexIDE.Basic (hexide.basic) lists it already.");
    }

    [Fact]
    public async Task A_throw_listing_the_members_is_passed_on_for_the_Object_Browser_to_show()
    {
        var service = new AddinObjectBrowserLibraryService();
        using var handle = service.Register(new ObjectBrowserLibrary("VBA", _ => throw new InvalidOperationException("broken")),
            Provider);

        await FluentActions.Awaiting(() => service.MembersAsync("VBA", TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("broken");
    }

    // The contract is VBA's globals' shape, a flat member list. Another owner's library would need classes and members.
    // Before another owner is granted a library, MembersAsync also invokes the owner off the UI thread (Task.Run), inside the
    // Object Browser's bound: today it's called on the UI thread, so a delegate that blocks before returning its task isn't
    // bounded. Accepted while the only owner is our own provider, composed or signed as hexide.basic (supervisor, #6215,
    // 2026-12-07; #6392).
    [Fact]
    public void Only_the_Basic_provider_is_granted_a_library_while_the_contract_is_VB_shaped()
    {
        RegistrationGrants.All.Where(grant => grant.ObjectBrowserLibraries.Count > 0)
            .Select(grant => (grant.OwnerId, grant.Composed, Libraries: string.Join(",", grant.ObjectBrowserLibraries)))
            .Should().Equal([(RegistrationGrants.BasicProvider, true, "VBA"), (RegistrationGrants.BasicProvider, false, "VBA")],
                "ObjectBrowserLibrary is VB-shaped, a flat member list as VBA's globals are: reshape it into classes and "
                + "their members before any other owner is granted a library");
    }

    // A composed owner has no publisher record, so its grant names its namespaces, in a record's form; a package's are its
    // record's, whatever a grant says, and none is still none.
    [Fact]
    public void Only_a_composed_owner_takes_its_namespaces_from_its_grant()
    {
        HexIdeHost.NamespacesOf(Provider).Should().Equal("vb.");
        HexIdeHost.NamespacesOf(new AddinOrigin(RegistrationGrants.BasicProvider, "Impostor", IsFirstParty: true))
            .Should().BeNull();
        HexIdeHost.NamespacesOf(new AddinOrigin("probe", "Probe") { PublisherNamespaces = ["rd."] }).Should().Equal("rd.");
        HexIdeHost.NamespacesOf(Provider with { PublisherNamespaces = ["rd."] }).Should().Equal("rd.");
    }
}
