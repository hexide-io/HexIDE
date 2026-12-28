using System.Text.Json;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Lsp;
using HexIDE.Profiles;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace HexIDE.Tests.Profiles;

/// <summary>
/// A profile supplies the settings a server's add-in names, and no others.
/// </summary>
public sealed class ProfileServerSettingsTests : IAsyncDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("hexide-profile-server-").FullName;
    private readonly List<LspClientRegistry> _routers = [];

    public async ValueTask DisposeAsync()
    {
        foreach (var router in _routers)
            await router.DisposeAsync();
        Directory.Delete(_dir, recursive: true);
    }

    [Theory]
    // Only what is named, whatever is beside it, above it or below it.
    [InlineData("""{"a":{"run":"x","hint":true},"b":1}""", "/a/hint", null, """{"a":{"hint":true}}""")]
    [InlineData("""{"a":{"hint":true}}""", "", null, null)]
    [InlineData("""{"a":{"hint":true}}""", "/a/other", null, null)]
    [InlineData("""{"a":"text","b":-1.50,"c":null}""", "/a /b /c", null, """{"a":"text","b":-1.50,"c":null}""")]
    // An object isn't taken, on its own or in a list.
    [InlineData("""{"a":{"run":"x"}}""", "/a", null, null)]
    [InlineData("""{"a":[{"run":"x"}],"b":[["x"]],"c":[1,"y",false]}""", "/a /b /c", null, """{"c":[1,"y",false]}""")]
    [InlineData("""{"a":[1,2]}""", "/a/0", null, null)]
    // A name written twice: the last one is what everything that reads JSON here sees, and the first leaves nothing behind.
    [InlineData("""{"a":{"hint":true,"run":"x"},"a":{"hint":false}}""", "/a/hint", null, """{"a":{"hint":false}}""")]
    [InlineData("""{"a":{"hint":true},"a":"text"}""", "/a/hint", null, null)]
    // Names are matched exactly, however the profile writes them.
    [InlineData("""{"A":{"hint":true},"a":{"Hint":true}}""", "/a/hint", null, null)]
    [InlineData("""{"\u0061":{"h\u0069nt":true}}""", "/a/hint", null, """{"a":{"hint":true}}""")]
    [InlineData("""{"a/b":{"~c":1},"a":{"b":{"~c":2}}}""", "/a~1b/~0c", null, """{"a/b":{"~c":1}}""")]
    // Over the add-in's own, which otherwise stays, also where the two don't have the same shape.
    [InlineData("""{"a":{"hint":true}}""", "/a/hint", """{"a":{"hint":false,"own":1},"z":[{}]}""", """{"a":{"hint":true,"own":1},"z":[{}]}""")]
    [InlineData("""{"a":{"hint":true}}""", "/a/hint", """{"a":1}""", """{"a":1}""")]
    [InlineData("""{"a":5}""", "/a", """{"a":{"own":1}}""", """{"a":{"own":1}}""")]
    [InlineData("""{"a":{"hint":true}}""", "", """{"a":{"own":1}}""", """{"a":{"own":1}}""")]
    // Half of a surrogate pair can't be read as text, and nothing beside it is used either.
    [InlineData("""{"a":{"hint":"\ud800"}}""", "/a/hint", null, null)]
    [InlineData("""{"a":{"hint":true},"\ud800":1}""", "/a/hint", null, null)]
    public void Only_the_values_named_are_taken(string profile, string named, string? own, string? expected)
    {
        var supplied = ProfileServerSettings.Take(Json(profile), named.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        supplied.Over(own is null ? null : Json(own))?.GetRawText().Should().Be(expected);
        if (expected is null)
            supplied.Over(null).Should().BeNull();
    }

    [Theory]
    [InlineData("""{"a":{"run":"x","hint":true},"b":[1]}""", "/a/hint", "/a/run /b")]
    [InlineData("""{"a":{"hint":true}}""", "/a/hint", "")]
    [InlineData("""{"a":{"run":"x"}}""", "/a", "/a/run")]
    [InlineData("""{"a/b":1,"~":2}""", "", "/a~1b /~0")]
    public void What_is_left_out_is_named(string profile, string named, string leftOut) =>
        string.Join(' ', ProfileServerSettings.Take(Json(profile), named.Split(' ', StringSplitOptions.RemoveEmptyEntries)).LeftOut)
            .Should().Be(leftOut);

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("a/hint")]
    [InlineData("/a~")]
    [InlineData("/a~2b")]
    [InlineData(null)]
    public void A_registration_that_names_no_setting_is_refused(string? pointer)
    {
        // Whether or not the profile has anything for the server, or a mistake would show only to somebody with such a profile.
        var (contributions, router, _) = Compose("""{"another":{"a":1}}""");

        var register = () => contributions.Register(new AddinLanguageServer(Entry("one")) { ProfileSettings = ["/a", pointer!] }, "My Add-in");

        register.Should().Throw<ArgumentException>().WithMessage("*is not a JSON Pointer to a setting*");
        router.Knows("one").Should().BeFalse();
    }

    [Fact]
    public void The_log_names_what_is_left_out_without_its_values()
    {
        var many = string.Join(',', Enumerable.Range(1, 6).Select(i => $"\"n{i}\":\"value{i}\""));
        var (contributions, _, log) = Compose("{\"one\":{\"hint\":true,\"a\\nb\":\"secret\",\"" + new string('x', 200) + "\":1," + many + "}}");

        using var connection = contributions.Register(new AddinLanguageServer(Entry("one")) { ProfileSettings = ["/hint"] }, "My Add-in");

        var line = log.Lines.Should().ContainSingle().Subject;
        line.Should().StartWith("Warning: The profile has 8 setting(s) for the language server 'one' that My Add-in doesn't let a profile supply.")
            .And.Contain("/a\\nb, /xxx").And.EndWith("/n1, /n2, /n3")
            .And.NotContain("\n").And.NotContain("secret").And.NotContain("value").And.NotContain(new string('x', 101));
    }

    [Fact]
    public void Nothing_is_logged_where_nothing_is_left_out()
    {
        var (contributions, _, log) = Compose("""{"one":{"hint":true}}""");
        using var one = contributions.Register(new AddinLanguageServer(Entry("one")) { ProfileSettings = ["/hint"] }, "My Add-in");
        using var two = contributions.Register(new AddinLanguageServer(Entry("two")), "My Add-in");

        log.Lines.Should().BeEmpty();
        one.GetSettings()!.Value.GetRawText().Should().Be("""{"hint":true}""");
        two.GetSettings().Should().BeNull();
    }

    // Half of a surrogate pair. Somebody would otherwise look for a long time for why nothing in their profile arrives.
    [Fact]
    public void Settings_that_cannot_be_read_are_said_in_the_log_and_beside_the_server()
    {
        var (contributions, router, log) = Compose("""{"one":{"hint":true,"\ud800":1}}""");

        using var connection = contributions.Register(new AddinLanguageServer(Entry("one")) { ProfileSettings = ["/hint"] }, "My Add-in");

        connection.GetSettings().Should().BeNull();
        const string said = "The profile's settings for 'one' contain text that can't be read, so none of them are used.";
        log.Lines.Should().Equal("Warning: " + said);
        var problem = router.ConfigurationProblems.Should().ContainSingle(p => p.Code == "ProfileSettingsUnreadable").Subject;
        (problem.EntryId, problem.Message, problem.EntryRejected).Should().Be(("one", said, false));
        var key = "Str.Tool.LanguageServers.Problem." + problem.Code;
        string.Format(HexIDE.Tests.Localization.InTreeLanguagePacks.Merged("en")[key], problem.Arguments).Should().Be(said);
    }

    // An add-in may read its settings, change one and store them.
    [Fact]
    public async Task Storing_the_settings_read_never_stores_what_the_profile_was_refused()
    {
        var (contributions, _, _) = Compose("""{"one":{"run":"x","hint":true}}""");
        await using var connection = contributions.Register(new AddinLanguageServer(Entry("one")) { ProfileSettings = ["/hint"] }, "My Add-in");

        await connection.SetSettingsAsync(connection.GetSettings()!.Value, TestContext.Current.CancellationToken);

        File.ReadAllText(Path.Join(_dir, "settings.json")).Should().Contain("\"hint\"").And.NotContain("\"run\"");
    }

    // What the user wrote for the server in lsp-servers.json is their own choice, as what they set in Options is.
    [Theory]
    [InlineData("""{"id":"one","settings":{"hint":false}}""", """{"hint":false}""")]
    [InlineData("""{"id":"one","settings":null}""", null)]
    [InlineData("""{"id":"one","priority":3}""", """{"hint":true,"own":1}""")]
    public void The_users_own_entry_for_the_server_wins_over_the_profile(string written, string? expected)
    {
        var (contributions, _, _) = Compose("""{"one":{"hint":true}}""", new Dictionary<string, LanguageServerOverlay>(StringComparer.Ordinal)
        {
            ["one"] = new("one", Json(written), null),
        });
        var entry = Entry("one");
        entry.Settings = Json("""{"hint":false,"own":1}""");

        using var connection = contributions.Register(new AddinLanguageServer(entry) { ProfileSettings = ["/hint"] }, "My Add-in", "my.addin",
            holdsReservedId: true);

        connection.GetSettings()?.GetRawText().Should().Be(expected);
    }

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static LanguageServerEntry Entry(string id) => new()
    {
        Id = id,
        DisplayName = id,
        Extensions = [".md"],
        LanguageId = "markdown",
        Transport = "stdio",
        Command = "never-started",
    };

    private (LanguageServerContributions Contributions, LspClientRegistry Router, Warnings Log) Compose(string servers,
        IReadOnlyDictionary<string, LanguageServerOverlay>? overlays = null)
    {
        File.WriteAllText(Path.Join(_dir, "profile.json"), """{"schemaVersion":1,"id":"settings","settingsDefaults":"defaults.json"}""");
        File.WriteAllText(Path.Join(_dir, "defaults.json"), $$"""{"languageServerSettings":{{servers}}}""");
        var settings = new SettingsService(Path.Join(_dir, "settings.json"), new ProfileResolver(_dir, _dir).Resolve(_dir));
        var router = new LspClientRegistry([], NullLogger<LspClientRegistry>.Instance);
        _routers.Add(router);
        var log = new Warnings();
        return (new LanguageServerContributions(settings, router, new LanguageServerRegistrationFactory(NullLoggerFactory.Instance),
            new LanguageServerConfigLoader(NullLogger<LanguageServerConfigLoader>.Instance), new HashSet<string>(StringComparer.Ordinal), log, null)
        {
            Overlays = overlays ?? new Dictionary<string, LanguageServerOverlay>(StringComparer.Ordinal),
        }, router, log);
    }

    private sealed class Warnings : ILogger<LanguageServerContributions>
    {
        public List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning) Lines.Add($"{logLevel}: {formatter(state, exception)}");
        }
    }
}
