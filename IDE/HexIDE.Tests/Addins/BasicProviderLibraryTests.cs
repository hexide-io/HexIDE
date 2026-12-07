using System.Text.Json;
using HexIDE.Addins;
using HexIDE.Runtime;

namespace HexIDE.Tests.Addins;

// The Basic provider lists VBA's built-in functions from its own server, under vb/ (#6215).
public sealed class BasicProviderLibraryTests
{
    private static IAddinServerConnection Server(bool running, string? reply)
    {
        var connection = Substitute.For<IAddinServerConnection>();
        connection.IsRunning.Returns(running);
        // With "params":{}: the bundled server answers a request with no params with null, which the live check found.
        connection.RequestAsync("vb/builtinSymbols",
                Arg.Is<JsonElement?>(p => p.HasValue && p.Value.ValueKind == JsonValueKind.Object && !p.Value.EnumerateObject().Any()),
                null, Arg.Any<CancellationToken>())
            .Returns(reply is null ? (JsonElement?)null : JsonDocument.Parse(reply).RootElement.Clone());
        return connection;
    }

    [Fact]
    public async Task A_server_that_isnt_running_is_asked_nothing_and_the_list_is_unknown()
    {
        var connection = Server(false, "[]");

        (await BasicProvider.BuiltinFunctionsAsync(connection, TestContext.Current.CancellationToken)).Should().BeNull();

        await connection.DidNotReceiveWithAnyArgs().RequestAsync(default!, default, default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Each_entry_with_a_name_becomes_a_member_and_the_rest_are_left_out()
    {
        var connection = Server(true, """
            [{"name":"Abs","signature":"Function Abs(number)","documentation":"Absolute value"},
             {"name":"Len"},
             {"signature":"no name"},
             {"name":""},
             42,
             {"name":"Mid$","signature":7,"documentation":null}]
            """);

        var members = await BasicProvider.BuiltinFunctionsAsync(connection, TestContext.Current.CancellationToken);

        members.Should().Equal(
            new LibraryMember("Abs", "Function Abs(number)", "Absolute value"),
            new LibraryMember("Len", "Len"),
            new LibraryMember("Mid$", "Mid$"));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    public async Task A_reply_that_isnt_a_list_lists_nothing(string reply)
    {
        var members = await BasicProvider.BuiltinFunctionsAsync(Server(true, reply), TestContext.Current.CancellationToken);

        members.Should().BeEmpty();
    }

    [Fact]
    public void The_provider_lists_VBA_beside_its_server_and_asks_under_vb()
    {
        var host = Substitute.For<IHexIdeHost>();
        var provider = new BasicProvider
        {
            LanguageServers = [new HexIDE.Lsp.LanguageServerEntry { Id = "hexide.vb6", Command = "vb6-server" }],
        };

        provider.Initialize(host);

        host.Received(1).RegisterLanguageServer(Arg.Is<AddinLanguageServer>(s => s.MessagePrefix == "vb/"));
        host.Received(1).RegisterObjectBrowserLibrary(Arg.Is<ObjectBrowserLibrary>(l => l.Name == "VBA"));
    }

    [Fact]
    public void A_refused_library_leaves_the_server_registered()
    {
        var host = Substitute.For<IHexIdeHost>();
        host.RegisterObjectBrowserLibrary(Arg.Any<ObjectBrowserLibrary>()).Returns(_ => throw new InvalidOperationException("no"));
        var provider = new BasicProvider
        {
            LanguageServers = [new HexIDE.Lsp.LanguageServerEntry { Id = "hexide.vb6", Command = "vb6-server" }],
        };

        provider.Initialize(host);

        host.Received(1).RegisterLanguageServer(Arg.Any<AddinLanguageServer>());
    }
}
