using HexIDE.Lsp;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

/// <summary>
/// A user's entry for a reserved id that no default holds is kept for the server registered under it later, the bundled
/// server its provider registers (#6215), and layered over that server then. The layering must be the one the file gets
/// over a default today, so the cases load each file both ways and compare the server that results.
/// </summary>
public sealed class ReservedServerOverlayTests : IDisposable
{
    private const string Vb6 = LanguageServerDefaults.BundledVb6Id;
    private static readonly IReadOnlySet<string> Reserved = new HashSet<string>(StringComparer.Ordinal) { Vb6 };
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hexide-overlay-" + Guid.NewGuid().ToString("N"));

    public ReservedServerOverlayTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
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

    private LanguageServerConfigResult Load(string? json, bool asDefault, IReadOnlySet<string>? reserved = null)
    {
        var path = Path.Combine(_dir, "lsp-servers.json");
        if (json is not null) File.WriteAllText(path, json);
        return new LanguageServerConfigLoader(path, NullLogger<LanguageServerConfigLoader>.Instance)
            .Load(asDefault ? [Bundled()] : [], reservedIds: reserved ?? Reserved);
    }

    private static string Json(LanguageServerEntry entry) =>
        JsonSerializer.Serialize(entry, LanguageServerConfigJsonContext.Default.LanguageServerEntry);

    [Theory]
    // The lsp-client spec's own adjustment: trace and priority change, the command and extensions are inherited.
    [InlineData("""{"version":1,"servers":[{"id":"hexide.vb6","trace":"verbose","priority":5}]}""")]
    [InlineData("""{"version":1,"servers":[{"id":"hexide.vb6","enabled":false}]}""")]
    [InlineData("""{"version":1,"servers":[{"id":"hexide.vb6","displayName":null}]}""")]
    [InlineData("""{"version":1,"servers":[{"id":"hexide.vb6","extensions":[".bas"]}]}""")]
    // A second entry for the id adjusts the first.
    [InlineData("""{"version":1,"servers":[{"id":"hexide.vb6","priority":3},{"id":"hexide.vb6","trace":"messages"}]}""")]
    [InlineData("""{"version":1,"arguments":{"hexide.vb6":["--log","x"]}}""")]
    [InlineData("""{"version":1,"servers":[{"id":"hexide.vb6","priority":3}],"arguments":{"hexide.vb6":["--log"]}}""")]
    public void An_adjustment_layered_over_the_registered_server_matches_one_layered_over_a_default(string json)
    {
        var overDefault = Load(json, asDefault: true);
        var kept = Load(json, asDefault: false);

        kept.Entries.Should().NotContain(e => e.Id == Vb6, "an adjustment alone isn't a server");
        var problems = new List<LanguageServerConfigProblem>();
        var registered = Bundled();
        var before = Json(registered);
        var layered = LanguageServerConfigLoader.Layer(registered, kept.Overlays[Vb6], problems);
        // Checked as the contributions check a registered entry, so what the user is told matches too: a switched-off
        // server's note among them.
        new LanguageServerConfigLoader(Path.Combine(_dir, "unused.json"), NullLogger<LanguageServerConfigLoader>.Instance)
            .ValidateContributed(layered, problems);

        Json(layered).Should().Be(Json(overDefault.Entries.Single(e => e.Id == Vb6)));
        Json(registered).Should().Be(before, "the registered entry is its owner's, and stays as it was");
        kept.Problems.Should().BeEmpty("an argument for a reserved id waits for its server rather than being unknown");
        problems.Select(p => p.Message).Should().Equal(overDefault.Problems.Select(p => p.Message));
    }

    [Fact]
    public void An_argument_in_another_form_is_reported_when_it_meets_the_server()
    {
        var kept = Load("""{"version":1,"arguments":{"hexide.vb6":"--log x"}}""", asDefault: false);
        var problems = new List<LanguageServerConfigProblem>();
        var registered = Bundled();
        registered.Arguments = new ServerArguments(null, ["--stdio"]);

        var layered = LanguageServerConfigLoader.Layer(registered, kept.Overlays[Vb6], problems);

        layered.Arguments!.List.Should().Equal("--stdio");
        problems.Should().ContainSingle().Which.EntryId.Should().Be(Vb6);
    }

    [Fact]
    public void A_complete_entry_for_a_reserved_id_is_a_server_and_drops_what_was_written_before_it()
    {
        var result = Load("""
            {"version":1,"servers":[{"id":"hexide.vb6","priority":3},
             {"id":"hexide.vb6","extensions":[".bas"],"languageId":"vb6","transport":"stdio","command":"my-vb6-server"}]}
            """, asDefault: false);

        result.Entries.Should().ContainSingle().Which.Command.Should().Be("my-vb6-server");
        result.Overlays.Should().BeEmpty();
    }

    [Fact]
    public void An_overlays_capture_limit_is_read_at_load()
    {
        var result = Load("""
            {"version":1,"servers":[{"id":"hexide.vb6","capture":{"envelopeEntries":5000}}]}
            """, asDefault: false);

        result.PerServerCaptureLimits.Should().ContainKey(Vb6).WhoseValue.EnvelopeEntries.Should().Be(5000);
    }

    // Only a reserved id waits for its server: any other incomplete entry, and any other id's arguments, are refused and
    // reported as before, and with no ids reserved nothing changes.
    [Theory]
    [InlineData("""{"version":1,"servers":[{"id":"rumdl","priority":3}]}""", "rumdl", true)]
    [InlineData("""{"version":1,"arguments":{"rumdl":["--x"]}}""", "rumdl", true)]
    [InlineData("""{"version":1,"servers":[{"id":"hexide.vb6","priority":3}]}""", Vb6, false)]
    [InlineData("""{"version":1,"servers":[{"id":"HEXIDE.VB6","priority":3}]}""", "HEXIDE.VB6", true)]
    public void Any_other_incomplete_entry_is_refused_as_before(string json, string id, bool reserveVb6)
    {
        var result = Load(json, asDefault: false, reserveVb6 ? Reserved : new HashSet<string>());

        result.Entries.Should().BeEmpty();
        result.Overlays.Should().BeEmpty();
        result.Problems.Should().Contain(p => p.EntryId == id);
    }
}
