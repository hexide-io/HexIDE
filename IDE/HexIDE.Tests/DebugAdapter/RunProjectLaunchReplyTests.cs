using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.Dap;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.DebugAdapter;

public class RunProjectLaunchReplyTests : IdeCompositionTestBase
{
    [AvaloniaTheory]
    [InlineData("start-running", DapSessionState.Ended, null)]
    [InlineData("launch-refuse-configurationDone", DapSessionState.Faulted, "fixture launch refusal")]
    // The program ends behind a lot of output, and the request for its threads is refused, or never answered.
    [InlineData("start-end-refuse-threads", DapSessionState.Ended, null)]
    [InlineData("start-end-close", DapSessionState.Ended, null)]
    // Refused while the program runs, it's still a failure, and says so.
    [InlineData("start-refuse-threads", DapSessionState.Faulted, "fixture threads refusal")]
    // The adapter refuses the launch and says the program has ended, in one write. Which of the two the IDE saw first used to
    // be chance, so it's asked more than once.
    [InlineData("launch-refuse-end-configurationDone", DapSessionState.Faulted, "fixture launch refusal", 6)]
    public async Task An_ended_launch_and_a_failed_launch_get_distinct_replies(string mode, DapSessionState state, string? failure, int times = 1)
    {
        var project = NoRunEngineReplySteps.AnAddInsProjectAtStartup(Composition);
        using var launch = ((HexIdeHost)Composition.HexIdeHost).RegisterDebugLaunch(new AddinDebugLaunch("Fixture")
        {
            CreateConfigurationAsync = (_, _) => Task.FromResult(ExternalDebugServiceTests.Contributed(mode)),
        }, new AddinOrigin(project.ContributedBy!, "Test add-in") { IsComposed = true });
        var debugger = Composition.ExternalDebugger;
        var tools = NoRunEngineReplySteps.Tools(Composition);
        tools.LaunchReplyWait = TimeSpan.FromSeconds(60);
        var ct = TestContext.Current.CancellationToken;
        Task? disconnect = null;
        if (mode == "start-running")
        {
            // Disconnect changes the DAP state before yielding, so startup asks for threads before the UI sees Ended.
            debugger.BeforeStartupThreads = session => disconnect = session.DisconnectAsync(ct);
        }
        else if (mode.StartsWith("start-end-", StringComparison.Ordinal))
        {
            // Busy while the adapter writes, the IDE reads none of it, so the end waits behind the output when the request fails.
            debugger.BeforeStartupThreads = _ => Dispatcher.UIThread.Post(() => Thread.Sleep(600));
        }

        for (var time = 0; time < times; time++)
        try
        {
            var reply = await Task.Run(() => tools.RunProjectAsync(ct), ct);

            if (state == DapSessionState.Ended)
            {
                (disconnect is not null).Should().Be(mode == "start-running");
                reply.Success.Should().BeTrue(reply.Error);
                reply.Note.Should().Be("'Fixture (from Test add-in)' ended. Use get_debug_state for its current state.");
            }
            else
            {
                reply.Success.Should().BeFalse();
                reply.Error.Should().Be($"'Fixture (from Test add-in)' failed to run. {failure} Use get_debug_state for its current state.");
            }
            (await tools.GetDebugStateAsync(ct)).State.Should().Be(state.ToString());
        }
        finally
        {
            if (disconnect is not null) await disconnect;
            else if (debugger.IsActive) await debugger.StopAsync();
            await ExternalDebugServiceTests.WaitFor(debugger, () => !debugger.IsActive);
        }
    }
}
