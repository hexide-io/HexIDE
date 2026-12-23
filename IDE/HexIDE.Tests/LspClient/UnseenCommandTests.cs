using HexIDE.Lsp;
using Microsoft.Extensions.Logging;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

/// <summary>
/// A command HexIDE has not run before is announced, not launched quietly.
///
/// <para>
/// Section 5 of #255, and the one requirement there that is about trust rather than syntax. Typing a path
/// into your own configuration is consent; a file appearing with a path in it is not — and
/// <c>lsp-servers.json</c> is an ordinary file any process running as the user may write. An entry naming
/// an executable is launched on every start thereafter, so without this, writing that file is a durable way
/// to have the IDE run something indefinitely and silently.
/// </para>
/// </summary>
public class UnseenCommandTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), "hexide-seen-" + Guid.NewGuid().ToString("N"));

    private readonly ILogger<LanguageServerConfigLoader> _logger =
        Substitute.For<ILogger<LanguageServerConfigLoader>>();

    public UnseenCommandTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
        GC.SuppressFinalize(this);
    }

    private LanguageServerCommandStore Store() =>
        new(Path.Combine(_dir, "lsp-servers-seen.json"));

    private LanguageServerConfigLoader Loader(string json)
    {
        var path = Path.Combine(_dir, "lsp-servers.json");
        File.WriteAllText(path, json);
        return new LanguageServerConfigLoader(path, _logger);
    }

    private const string OneStdioServer = """
        {"version":1,"servers":[{"id":"rumdl","extensions":[".md"],"languageId":"markdown",
         "transport":"stdio","command":"rumdl","arguments":"server"}]}
        """;

    [Fact]
    public void AnUnseenCommandIsAnnouncedButTheEntryStillWorks()
    {
        // Announced, not rejected. Refusing to run what someone typed into their own file would be theatre;
        // the requirement is only that the launch is not silent.
        var result = Loader(OneStdioServer).Load([], Store());

        result.Entries.Should().ContainSingle();
        var problem = result.Problems.Should().ContainSingle().Subject;
        problem.Kind.Should().Be(LanguageServerConfigProblemKind.UnseenCommand);
        problem.EntryRejected.Should().BeFalse();
        problem.Message.Should().Contain("rumdl server");
    }

    [Fact]
    public void TheSameCommandIsNotAnnouncedTwice()
    {
        // Otherwise every start reports every server, and a notice that always fires is one nobody reads —
        // which would defeat the point more thoroughly than not having it.
        var store = Store();
        Loader(OneStdioServer).Load([], store);

        var second = Loader(OneStdioServer).Load([], store);

        second.Problems.Should().BeEmpty();
    }

    [Fact]
    public void ARecordedCommandSurvivesIntoANewSession()
    {
        // The store is the point: a fresh LanguageServerCommandStore over the same file must remember.
        Loader(OneStdioServer).Load([], Store());

        var nextSession = Loader(OneStdioServer).Load([], Store());

        nextSession.Problems.Should().BeEmpty();
    }

    [Fact]
    public void StoresOverOneFileKeepEachOthersRecords()
    {
        // The startup load, the Language Servers window and the add-ins' servers each have one, all open at once.
        var (startup, window) = (Store(), Store());

        startup.Record("rumdl", "rumdl server");
        window.Record("ruff", "ruff server");

        var nextSession = Store();
        nextSession.IsNewOrChanged("rumdl", "rumdl server").Should().BeFalse("the window's record mustn't drop the startup load's");
        nextSession.IsNewOrChanged("ruff", "ruff server").Should().BeFalse();
        startup.IsNewOrChanged("ruff", "ruff server").Should().BeFalse("another store recorded it, in this session");
    }

    [Fact]
    public void AStoresOldRecordDoesNotReplaceAnothersNewOne()
    {
        var (startup, window) = (Store(), Store());
        startup.Record("rumdl", "rumdl server");
        window.Record("rumdl", "rumdl server --verbose");

        startup.IsNewOrChanged("rumdl", "rumdl server").Should().BeTrue("another store has since seen a different command");
        startup.Record("ruff", "ruff server");

        Store().IsNewOrChanged("rumdl", "rumdl server --verbose").Should().BeFalse();
        Store().IsNewOrChanged("rumdl", "rumdl server").Should().BeTrue("the later command is the one that was last seen");
    }

    [Fact]
    public void ChangingTheExecutableIsAnnouncedAgain()
    {
        var store = Store();
        Loader(OneStdioServer).Load([], store);

        var changed = Loader("""
            {"version":1,"servers":[{"id":"rumdl","extensions":[".md"],"languageId":"markdown",
             "transport":"stdio","command":"something-else","arguments":"server"}]}
            """).Load([], store);

        changed.Problems.Should().ContainSingle()
            .Which.Kind.Should().Be(LanguageServerConfigProblemKind.UnseenCommand);
    }

    [Fact]
    public void ChangingOnlyTheArgumentsIsAlsoAnnounced()
    {
        // THE case a naive implementation misses. `node` is harmless; `node /tmp/x.js` is whatever x.js
        // says. An attacker who could only alter arguments would otherwise be unannounced.
        var store = Store();
        Loader(OneStdioServer).Load([], store);

        var changed = Loader("""
            {"version":1,"servers":[{"id":"rumdl","extensions":[".md"],"languageId":"markdown",
             "transport":"stdio","command":"rumdl","arguments":"--exec /tmp/evil.sh"}]}
            """).Load([], store);

        changed.Problems.Should().ContainSingle()
            .Which.Kind.Should().Be(LanguageServerConfigProblemKind.UnseenCommand);
    }

    [Fact]
    public void ChangingOnlyTheEnvironmentIsAlsoAnnounced()
    {
        // The same case one field over. NODE_OPTIONS, LD_PRELOAD or PATH change what an unchanged command line
        // runs just as surely as its arguments do.
        var store = Store();
        Loader(OneStdioServer).Load([], store);

        var changed = Loader("""
            {"version":1,"servers":[{"id":"rumdl","extensions":[".md"],"languageId":"markdown",
             "transport":"stdio","command":"rumdl","arguments":"server",
             "environment":{"NODE_OPTIONS":"--require /tmp/evil.js"}}]}
            """).Load([], store);

        var problem = changed.Problems.Should().ContainSingle().Subject;
        problem.Kind.Should().Be(LanguageServerConfigProblemKind.UnseenCommand);
        problem.Message.Should().Contain("NODE_OPTIONS=--require /tmp/evil.js");
    }

    [Fact]
    public void AnEntryWithNoEnvironmentKeepsTheIdentityItHadBefore()
    {
        // An empty map adds nothing, so a command recorded before environments existed is not announced again.
        var store = Store();
        Loader(OneStdioServer).Load([], store);

        var same = Loader("""
            {"version":1,"servers":[{"id":"rumdl","extensions":[".md"],"languageId":"markdown",
             "transport":"stdio","command":"rumdl","arguments":"server","environment":{}}]}
            """).Load([], store);

        same.Problems.Should().BeEmpty();
    }

    [Fact]
    public void APipeEntryThatLaunchesSomethingIsAnnouncedLikeAnyOtherLaunch()
    {
        // THE regression guard for making the pipe arm able to launch. The notice used to key on
        // `transport == "stdio"`, which was right while stdio was the only arm that started a process —
        // and keying on the transport rather than on the consequence is exactly how a second launching arm
        // slips past a trust gate. The entry below runs an executable; that it does so behind a pipe
        // rather than over stdin changes nothing about whose decision it was.
        var result = Loader("""
            {"version":1,"servers":[{"id":"rdc","extensions":[".bas"],"languageId":"vba",
             "transport":"pipe","pipeName":"hexide.probe","command":"some-server.exe",
             "arguments":"-n {pipe}"}]}
            """).Load([], Store());

        result.Problems.Should().ContainSingle(p => p.Kind == LanguageServerConfigProblemKind.UnseenCommand)
            .Which.Message.Should().Contain("some-server.exe").And.Contain("-n {pipe}",
                "arguments are part of the identity: the same executable with different arguments runs "
              + "different code");
    }

    [Fact]
    public void APipeEntryThatOnlyConnectsIsStillNotAnnounced()
    {
        // The other half, and the reason the gate is about consequence rather than transport. A pipe with
        // no command connects to something already running — someone else decided to start that, and
        // announcing it would report a fact about a program the IDE did not launch.
        var result = Loader("""
            {"version":1,"servers":[{"id":"rdc","extensions":[".bas"],"languageId":"vba",
             "transport":"pipe","pipeName":"hexide.probe"}]}
            """).Load([], Store());

        result.Problems.Should().NotContain(p => p.Kind == LanguageServerConfigProblemKind.UnseenCommand);
    }

    [Fact]
    public void AWebSocketEntryIsAnnouncedAsAnAddressNotAsACommand()
    {
        // It starts nothing, so it isn't announced as a program. But it dials the address and sends the server the
        // project's folder, so a new address is announced as one (#5465). This test used to say the opposite.
        var result = Loader("""
            {"version":1,"servers":[{"id":"ws","extensions":[".bas"],"languageId":"vba",
             "transport":"websocket","endpoint":"ws://localhost:1234/"}]}
            """).Load([], Store());

        var problem = result.Problems.Should().ContainSingle(p => p.Kind == LanguageServerConfigProblemKind.UnseenCommand).Subject;
        problem.Code.Should().Be("UnseenEndpoint");
        problem.Message.Should().Contain("connect to an address").And.NotContain("run a command");
    }

    [Fact]
    public void ADisabledEntryIsNotAnnounced()
    {
        // Nothing will be launched, so there is nothing to announce — and warning about a command that will
        // not run trains people to ignore the warning.
        var result = Loader("""
            {"version":1,"servers":[{"id":"rumdl","enabled":false,"extensions":[".md"],
             "languageId":"markdown","transport":"stdio","command":"rumdl"}]}
            """).Load([], Store());

        // Narrowed from "no problems at all": a disabled entry now DOES produce a row, because otherwise
        // "I switched this off" and "this was never configured" are the same observable state. What must
        // not happen is the trust notice, which is what this test is named for — announcing a command that
        // will not run is exactly what trains people to ignore the announcement.
        result.Problems.Should().NotContain(p => p.Kind == LanguageServerConfigProblemKind.UnseenCommand);
        result.Problems.Should().ContainSingle()
            .Which.Kind.Should().Be(LanguageServerConfigProblemKind.Disabled);
    }

    [Fact]
    public void AnEndpointHexideMerelyConnectsToIsAnnouncedOnce()
    {
        // Starting the program behind it was someone else's decision. Dialling it is the IDE's, and it sends that
        // server the project's folder and the open documents, so a new address is announced once, as a new command
        // is (#5465). This used to assert no notice at all, which is how a written file could point the IDE at
        // another machine unannounced.
        var json = """
            {"version":1,"servers":[{"id":"remote","extensions":[".md"],"languageId":"markdown",
             "transport":"websocket","endpoint":"ws://localhost:1234"}]}
            """;
        var store = Store();

        Loader(json).Load([], store).Problems.Should().ContainSingle(p => p.Code == "UnseenEndpoint");
        Loader(json).Load([], store).Problems.Should().BeEmpty();
    }

    [Fact]
    public void AnUnreadableStoreAnnouncesEverythingRatherThanNothing()
    {
        // Fails towards the nuisance. Announcing a command someone has already seen is annoying; staying
        // quiet about one they have not is the failure this exists to prevent — and deleting this file is
        // exactly what an attacker would do.
        var path = Path.Combine(_dir, "lsp-servers-seen.json");
        File.WriteAllText(path, "{ not json at all");

        var result = Loader(OneStdioServer).Load([], new LanguageServerCommandStore(path));

        result.Problems.Should().ContainSingle()
            .Which.Kind.Should().Be(LanguageServerConfigProblemKind.UnseenCommand);
    }

    [Fact]
    public void WithNoStoreSuppliedNothingIsAnnounced()
    {
        // The loader is usable without the trust check — tests of parsing should not have to care.
        var result = Loader(OneStdioServer).Load([]);

        result.Problems.Should().BeEmpty();
    }

    [Fact]
    public void TheBundledDefaultIsAnnouncedOnFirstRunLikeAnyOtherEntry()
    {
        // It is an ordinary entry, so it gets the ordinary treatment. Exempting it would mean the one
        // command that runs on every install is the one nobody is ever told about.
        var result = new LanguageServerConfigLoader(Path.Combine(_dir, "absent.json"), _logger)
            .Load(
                [new LanguageServerEntry
                {
                    Id = "hexide.vb6", Extensions = [".bas"], LanguageId = "vb6",
                    Transport = "stdio", Command = "HexIDE.VbLspServer",
                }],
                Store());

        result.Problems.Should().ContainSingle()
            .Which.EntryId.Should().Be("hexide.vb6");
    }
}
