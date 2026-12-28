using System.Text.Json;
using Avalonia.Headless.XUnit;
using HexIDE.Addins;
using HexIDE.Conversations;
using HexIDE.Dap;
using HexIDE.Debugging;
using HexIDE.Localization;
using HexIDE.Runtime.Debugging;

namespace HexIDE.Tests.DebugAdapter;

/// <summary>The Error Trapping choice in Options, as a debugger from outside is told it (#8925).</summary>
public class ExternalErrorTrappingTests
{
    private const string CannotDoIt = "Break on All Errors has no effect";
    private static readonly AddinExceptionFilters Both = new() { All = ["raised", "uncaught"], Unhandled = ["uncaught"] };

    // Offers `raised` and `uncaught`, the second by default.
    [Theory]
    [InlineData(null, "uncaught", "", false)]
    [InlineData("", "", "", false)]
    [InlineData("raised", "raised", "", true)]
    [InlineData("raised,uncaught,raised", "raised,uncaught", "", true)]
    [InlineData("all,raised", "raised", "all", true)]
    [InlineData("all,every", "uncaught", "all,every", false)]
    public void The_filters_are_the_named_ones_the_adapter_offers_or_its_defaults(string? named, string send, string unknown, bool hasNamed)
    {
        var chosen = DapExceptionFilters.Choose(JsonSerializer.SerializeToElement(new { exceptionBreakpointFilters = new object[]
            { new { filter = "raised", @default = false }, new { filter = "uncaught", @default = true } } }), Names(named));

        string.Join(",", chosen.Send!).Should().Be(send);
        string.Join(",", chosen.Unknown).Should().Be(unknown);
        chosen.HasNamed.Should().Be(hasNamed);
    }

    [Fact]
    public void An_adapter_without_filters_is_sent_none()
    {
        var chosen = DapExceptionFilters.Choose(JsonSerializer.SerializeToElement(new { }), ["raised"]);

        chosen.Send.Should().BeNull();
        chosen.HasNamed.Should().BeFalse();
    }

    [Fact]
    public void A_filter_without_a_name_is_left_out()
    {
        var capabilities = JsonSerializer.SerializeToElement(new { exceptionBreakpointFilters = new object[]
            { new { label = "Nameless", @default = true }, new { filter = 1 }, new { filter = "raised", @default = true } } });

        DapExceptionFilters.Choose(capabilities, null).Send.Should().Equal("raised");
    }

    private static string[]? Names(string? list) => list?.Split(',', StringSplitOptions.RemoveEmptyEntries);

    private sealed class Rig(ExternalDebugService service)
    {
        public ExternalDebugService Service { get; } = service;
        public string Output { get; set; } = "";
        public List<string> Failures { get; } = [];
        public string[] Filters => [.. Output.Split('\n').Where(line => line.StartsWith("filters: ")).Select(line => line[9..])];

        /// <summary>Has all the adapter sent so far, as its answer to a request comes after it.</summary>
        public async Task CaughtUpAsync(int filters)
        {
            var told = new TaskCompletionSource();
            void Look(string text) { if (Filters.Length >= filters) told.TrySetResult(); }
            Service.Output += Look;
            Look("");
            try { await told.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken); }
            finally { Service.Output -= Look; }
        }
    }

    private static async Task WithAsync(ErrorTrapping choice, AddinExceptionFilters? filters, Func<Rig, Task> test, string mode = "error-filters",
        ILocalizationService? strings = null)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-error-trapping-").FullName;
        await using var capture = new ConversationLog();
        var service = new ExternalDebugService(capture, strings) { ErrorTrapping = choice };
        var rig = new Rig(service);
        service.Output += text => rig.Output += text;
        service.Failed += rig.Failures.Add;
        var file = await ExternalDebugServiceTests.Configuration(directory, mode);
        var run = service.StartAsync(async token => await DapLaunchConfiguration.ReadAsync(file, token) with { ExceptionFilters = filters });
        try
        {
            await ExternalDebugServiceTests.WaitFor(service, () => service.CanEvaluate && service.Error is not null);
            await test(rig);
        }
        finally
        {
            await service.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Directory.Delete(directory, true);
        }
    }

    [AvaloniaTheory]
    [InlineData(ErrorTrapping.BreakOnAllErrors, "raised,uncaught")]
    [InlineData(ErrorTrapping.BreakInClassModule, "uncaught")]
    [InlineData(ErrorTrapping.BreakOnUnhandledErrors, "uncaught")]
    public async Task A_start_sends_the_filters_named_for_the_choice(ErrorTrapping choice, string sent) => await WithAsync(choice, Both, rig =>
    {
        rig.Filters.Should().Equal(sent);
        rig.Output.Should().NotContain(CannotDoIt);
        return Task.CompletedTask;
    });

    public static TheoryData<ErrorTrapping, string?, bool, string, bool> Unnamed() => new()
    {
        { ErrorTrapping.BreakOnAllErrors, null, false, "uncaught", true }, // nothing said at all
        { ErrorTrapping.BreakOnAllErrors, null, true, "uncaught", true }, // only the other choice's
        { ErrorTrapping.BreakOnAllErrors, "", true, "", true },
        { ErrorTrapping.BreakOnAllErrors, "every", true, "uncaught", true },
        { ErrorTrapping.BreakOnAllErrors, "every,uncaught", true, "uncaught", true }, // the one that makes the difference isn't offered
        { ErrorTrapping.BreakOnAllErrors, "every,raised", true, "raised", false },
        { ErrorTrapping.BreakOnAllErrors, "uncaught", true, "uncaught", false }, // what was named is what's sent
        { ErrorTrapping.BreakInClassModule, null, false, "uncaught", false },
        { ErrorTrapping.BreakOnUnhandledErrors, null, true, "uncaught", false },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Unnamed))]
    public async Task A_choice_that_cannot_be_honoured_says_so_once(ErrorTrapping choice, string? all, bool says, string sent, bool line) =>
        await WithAsync(choice, says ? new() { All = Names(all), Unhandled = ["uncaught"] } : null, rig =>
        {
            rig.Filters.Should().Equal(sent);
            (rig.Output.Split(CannotDoIt).Length - 1).Should().Be(line ? 1 : 0, rig.Output);
            if (line) rig.Output.Should().Contain("fixture", "the line names the debugger");
            return Task.CompletedTask;
        });

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_change_reaches_a_program_that_is_stopped_or_running(bool running) => await WithAsync(ErrorTrapping.BreakOnUnhandledErrors, Both, async rig =>
    {
        if (running)
        {
            await rig.Service.CommandAsync("continue");
            await ExternalDebugServiceTests.WaitFor(rig.Service, () => rig.Service.State == DapSessionState.Running);
        }

        rig.Service.ErrorTrapping = ErrorTrapping.BreakInClassModule; // the same filters, so nothing to send
        rig.Service.ErrorTrapping = ErrorTrapping.BreakOnAllErrors;
        await rig.CaughtUpAsync(2);
        rig.Service.ErrorTrapping = ErrorTrapping.BreakOnUnhandledErrors;
        await rig.CaughtUpAsync(3);

        rig.Filters.Should().Equal("uncaught", "raised,uncaught", "uncaught");
        rig.Failures.Should().BeEmpty();
        rig.Service.State.Should().Be(running ? DapSessionState.Running : DapSessionState.Stopped);
    });

    [AvaloniaFact]
    public async Task A_change_to_a_choice_without_a_filter_says_so_and_sends_nothing() => await WithAsync(ErrorTrapping.BreakOnUnhandledErrors, null, async rig =>
    {
        rig.Output.Should().NotContain(CannotDoIt);

        rig.Service.ErrorTrapping = ErrorTrapping.BreakOnAllErrors;
        rig.Output.Should().Contain(CannotDoIt);
        await rig.Service.CommandAsync("next");
        await ExternalDebugServiceTests.WaitFor(rig.Service, () => rig.Service.Stop?.Reason == "step");

        rig.Filters.Should().Equal("uncaught");
    });

    [AvaloniaFact]
    public async Task A_change_the_debugger_refuses_is_reported_and_the_session_goes_on() => await WithAsync(ErrorTrapping.BreakOnUnhandledErrors, Both, async rig =>
    {
        var refused = new TaskCompletionSource();
        rig.Service.Failed += _ => refused.TrySetResult();

        rig.Service.ErrorTrapping = ErrorTrapping.BreakOnAllErrors;
        await refused.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        rig.Failures.Should().ContainSingle().Which.Should().Contain("fixture refusal");
        await rig.Service.CommandAsync("next");
        await ExternalDebugServiceTests.WaitFor(rig.Service, () => rig.Service.Stop?.Reason == "step" && rig.Service.CanEvaluate);
    }, "error-filters-refused");

    [AvaloniaFact]
    public async Task A_debugger_without_filters_says_so_too() => await WithAsync(ErrorTrapping.BreakOnAllErrors, Both, rig =>
    {
        rig.Filters.Should().BeEmpty();
        rig.Output.Should().Contain(CannotDoIt);
        return Task.CompletedTask;
    }, "error-stop");

    // These packs give the option a shortcut key, which its caption shows as an underlined letter and a line of text as "(_A)".
    [AvaloniaTheory]
    [InlineData("ja", "すべてのエラーで中断")]
    [InlineData("zh-Hans", "遇到所有错误时中断")]
    [InlineData("zh-Hant", "發生所有錯誤時中斷")]
    public async Task The_line_names_the_choice_without_its_shortcut_key(string language, string choice)
    {
        // Read from the pack, as applying the language would change the app's texts for other tests.
        var packs = new LocalizationService();
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => packs.GetStringFrom(language, call.Arg<string>()));
        await WithAsync(ErrorTrapping.BreakOnAllErrors, null, rig =>
        {
            rig.Output.Should().Contain(choice).And.NotContain("_A");
            return Task.CompletedTask;
        }, "error-stop", strings);
    }

    [Theory]
    [InlineData("""{ "all": ["raised"], "unhandled": [] }""", "raised", "")]
    [InlineData("""{ "all": ["raised"] }""", "raised", null)]
    [InlineData("null", null, null)]
    public async Task A_launch_file_names_the_filters(string json, string? all, string? unhandled)
    {
        var read = await ReadAsync(json);

        read.ExceptionFilters?.All.Should().Equal(Names(all) ?? []);
        (read.ExceptionFilters?.Unhandled is { } named ? string.Join(",", named) : null).Should().Be(unhandled);
        (read.ExceptionFilters is null).Should().Be(all is null);
    }

    [Theory]
    [InlineData("""{ "every": ["raised"] }""")]
    [InlineData("""{ "all": "raised" }""")]
    [InlineData("""{ "all": [" "] }""")]
    [InlineData("""{ "all": [null] }""")]
    public async Task A_launch_file_with_other_filters_is_refused(string json)
    {
        var read = () => ReadAsync(json);

        (await read.Should().ThrowAsync<Exception>()).Which.Should().Match(error => error is JsonException || error is InvalidDataException);
    }

    private static async Task<DapLaunchConfiguration> ReadAsync(string filters)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-filter-file-").FullName;
        try
        {
            var file = Path.Combine(directory, "launch.json");
            await File.WriteAllTextAsync(file, $$"""{ "executable": "a", "adapterId": "x", "launch": {}, "exceptionFilters": {{filters}} }""",
                TestContext.Current.CancellationToken);
            return await DapLaunchConfiguration.ReadAsync(file, TestContext.Current.CancellationToken);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void An_add_ins_filters_are_taken_as_they_are_at_the_start()
    {
        var all = new List<string> { "raised" };
        var made = DapLaunchConfiguration.FromContributed(new AddinLaunchConfiguration
        {
            Executable = Environment.ProcessPath!, AdapterId = "x", Launch = JsonSerializer.SerializeToElement(new { }),
            ExceptionFilters = new() { All = all },
        });
        all[0] = "changed";

        made.ExceptionFilters!.All.Should().Equal("raised");
        made.ExceptionFilters.Unhandled.Should().BeNull();
    }
}
