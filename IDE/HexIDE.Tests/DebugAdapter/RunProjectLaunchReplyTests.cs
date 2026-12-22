using HexIDE.Addins;
using HexIDE.Dap;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.DebugAdapter;

public class RunProjectLaunchReplyTests : IdeCompositionTestBase
{
    [AvaloniaTheory]
    [InlineData("start-running", DapSessionState.Ended, null)]
    [InlineData("launch-refuse-configurationDone", DapSessionState.Faulted, "fixture launch refusal")]
    public async Task An_ended_launch_and_a_failed_launch_get_distinct_replies(string mode, DapSessionState state, string? failure)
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
        if (state == DapSessionState.Ended)
        {
            // Disconnect changes the DAP state before yielding, so startup asks for threads before the UI sees Ended.
            debugger.BeforeStartupThreads = session => disconnect = session.DisconnectAsync(ct);
        }

        try
        {
            var reply = await Task.Run(() => tools.RunProjectAsync(ct), ct);

            if (state == DapSessionState.Ended)
            {
                disconnect.Should().NotBeNull();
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
