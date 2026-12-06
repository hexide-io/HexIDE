using HexIDE.Lsp;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

/// <summary>
/// The composition over a user's <c>lsp-servers.json</c> of the test's own (#6215). How DISetup hands the user's adjustment
/// of the bundled server to the contributions is reached by no unit test, and losing it would drop the adjustment without a
/// word: the silent configuration loss the move to the provider was ruled not to cost.
/// </summary>
public abstract class BundledServerOverlayCompositionTests : CompositionTestBase
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hexide-overlay-composition-" + Guid.NewGuid().ToString("N"));
    private readonly string? _pathBefore = Static.LanguageServerConfigPath;

    protected BundledServerOverlayCompositionTests()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "lsp-servers.json");
        File.WriteAllText(path, """{"version":1,"servers":[{"id":"hexide.vb6","trace":"verbose"}]}""");
        Static.LanguageServerConfigPath = path;
    }

    protected LspClientRegistry Router => (LspClientRegistry)Composition.LspClient;

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Static.LanguageServerConfigPath = _pathBefore;
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    public sealed class WithTheProvider : BundledServerOverlayCompositionTests
    {
        [AvaloniaFact]
        public void The_users_adjustment_reaches_the_server_the_provider_registers()
        {
            Router.Connections.Should().ContainSingle(c => c.Id == LanguageServerDefaults.BundledVb6Id,
                "the test build carries the bundled server");
            var registration = ((IReadOnlyList<LspClientRegistry.Entry>)typeof(LspClientRegistry).GetField("_entries",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(Router)!)
                .Single(e => e.Registration.Id == LanguageServerDefaults.BundledVb6Id).Registration;

            registration.Trace.Should().Be(HexIDE.Lsp.Messages.LspTraceValue.Verbose);
            Router.ConfigurationProblems.Should().NotContain(p => p.Code == "OverlayWaiting");
        }
    }

    public sealed class WithNoProvider : BundledServerOverlayCompositionTests
    {
        protected override bool RegistersLanguageServers => false;

        [AvaloniaFact]
        public void The_users_adjustment_is_reported_as_waiting()
        {
            _ = Composition.HexIdeHost;

            Router.ConfigurationProblems.Should().ContainSingle(p => p.Code == "OverlayWaiting")
                .Which.EntryId.Should().Be(LanguageServerDefaults.BundledVb6Id);
            Router.Connections.Should().NotContain(c => c.Id == LanguageServerDefaults.BundledVb6Id);
        }
    }
}
