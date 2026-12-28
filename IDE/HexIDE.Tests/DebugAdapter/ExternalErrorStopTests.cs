using Avalonia.Headless.XUnit;
using HexIDE.Conversations;
using HexIDE.Dap;
using HexIDE.Debugging;

namespace HexIDE.Tests.DebugAdapter;

/// <summary>A debugger from outside that stops the program on an error, as the service passes it on (#8922).</summary>
public class ExternalErrorStopTests
{
    private static async Task WithAsync(string mode, Func<ExternalDebugService, List<ExternalErrorStop>, Task> test, TimeSpan? wait = null,
        Action<ExternalDebugService>? before = null)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-error-stop-").FullName;
        await using var capture = new ConversationLog();
        var service = new ExternalDebugService(capture) { ErrorInfoWait = wait ?? TimeSpan.FromMinutes(1) };
        var errors = new List<ExternalErrorStop>();
        service.ErrorStopped += errors.Add;
        before?.Invoke(service);
        var run = service.StartUnaskedAsync(await ExternalDebugServiceTests.Configuration(directory, mode));
        try { await test(service, errors); }
        finally
        {
            await service.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Directory.Delete(directory, true);
        }
    }

    [AvaloniaTheory]
    [InlineData("error-stop", "ZeroDivisionError: division by zero")]
    [InlineData("error-stop-words", "ZeroDivisionError: division by zero")]
    [InlineData("error-stop-refused", "ZeroDivisionError: division by zero")]
    [InlineData("error-stop-invalidated", "ZeroDivisionError: division by zero")]
    [InlineData("error-stop-silent", "The program stopped on an error. The debugger didn't say which one.")]
    public async Task The_error_is_told_once_with_the_line_it_is_at(string mode, string text) => await WithAsync(mode, async (service, errors) =>
    {
        (string, int)? line = null;
        service.ErrorStopped += _ => line = service.CurrentLocation;

        await ExternalDebugServiceTests.WaitFor(service, () => service.Error is not null);

        errors.Should().ContainSingle().Which.Should().Be(service.Error);
        service.Error!.Text.Should().Be(text);
        service.Error.Debugger.Should().Be("fixture");
        line.Should().NotBeNull();
        line!.Value.Item2.Should().Be(6);
    });

    // A launch's title is the add-in's to choose, so the add-in's own name stands beside it.
    [AvaloniaFact]
    public async Task An_add_ins_debugger_is_named_as_in_the_Run_menu()
    {
        var directory = Directory.CreateTempSubdirectory("hexide-error-addin-").FullName;
        await using var capture = new ConversationLog();
        var service = new ExternalDebugService(capture) { ErrorInfoWait = TimeSpan.FromMinutes(1) };
        var file = await ExternalDebugServiceTests.Configuration(directory, "error-stop");
        var launch = new ContributedDebugLaunch("com.example/HexIDE", "Example add-in", new HexIDE.Addins.AddinDebugLaunch("HexIDE")
        {
            Claims = _ => true,
            CreateConfigurationAsync = (_, _) => throw new NotSupportedException(),
        });
        var run = service.StartAsync(launch, token => DapLaunchConfiguration.ReadAsync(file, token));
        try
        {
            await ExternalDebugServiceTests.WaitFor(service, () => service.Error is not null);

            service.Error!.Debugger.Should().Be("HexIDE (from Example add-in)");
        }
        finally
        {
            await service.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Directory.Delete(directory, true);
        }
    }

    [AvaloniaFact]
    public async Task A_debugger_that_never_says_more_is_not_waited_for() => await WithAsync("error-stop-held", async (service, errors) =>
    {
        await ExternalDebugServiceTests.WaitFor(service, () => service.Error is not null);

        errors.Should().ContainSingle().Which.Text.Should().Be("ZeroDivisionError: division by zero");
    }, TimeSpan.FromMilliseconds(200));

    [AvaloniaFact]
    public async Task What_the_debugger_says_is_fit_to_show() => await WithAsync("error-stop-flood", async (service, _) =>
    {
        await ExternalDebugServiceTests.WaitFor(service, () => service.Error is not null);

        service.Error!.Text.Should().StartWith("Long: first\nsecond x").And.EndWith("…");
        service.Error.Text.Length.Should().Be(DebuggerErrorText.Longest);
    });

    [AvaloniaFact]
    public async Task The_error_is_forgotten_as_the_program_goes_on_and_told_again_at_the_next_stop() => await WithAsync("error-stop", async (service, errors) =>
    {
        await ExternalDebugServiceTests.WaitFor(service, () => service.Error is not null && service.CanEvaluate);
        await service.CommandAsync("continue");
        await ExternalDebugServiceTests.WaitFor(service, () => errors.Count == 2 && service.CanEvaluate);
        errors[1].Stop.Should().NotBe(errors[0].Stop);
        errors[1].Text.Should().Be(errors[0].Text);

        await service.CommandAsync("next");
        await ExternalDebugServiceTests.WaitFor(service, () => service.Stop?.Reason == "step" && service.CanEvaluate);

        service.Error.Should().BeNull();
        errors.Should().HaveCount(2, "a step is no error");
    });

    // A debugger can send one stop for each thread, one right behind the other. By the time the first is looked at, the session is at the next.
    [AvaloniaFact]
    public async Task An_error_with_another_stop_right_behind_it_is_not_told() => await WithAsync("error-stop-passed", async (service, errors) =>
    {
        await ExternalDebugServiceTests.WaitFor(service, () => service.Stop?.Reason == "step" && service.CanEvaluate);

        errors.Should().BeEmpty();
        service.Error.Should().BeNull();
    }, before: service => service.Output += text =>
    {
        // Holds the UI thread, which hasn't seen either stop yet, until the session has both.
        if (text.Contains("two stops")) SpinWait.SpinUntil(() => service.SessionStop?.Reason == "step", TimeSpan.FromSeconds(30)).Should().BeTrue();
    });

    [AvaloniaFact]
    public async Task An_error_that_comes_too_late_for_its_stop_is_dropped() => await WithAsync("error-stop-held", async (service, errors) =>
    {
        await ExternalDebugServiceTests.WaitFor(service, () => service.CanEvaluate);
        await service.CommandAsync("next");
        await ExternalDebugServiceTests.WaitFor(service, () => service.Stop?.Reason == "step" && service.CanEvaluate);

        await service.StopAsync();

        errors.Should().BeEmpty();
        service.Error.Should().BeNull();
    });
}
