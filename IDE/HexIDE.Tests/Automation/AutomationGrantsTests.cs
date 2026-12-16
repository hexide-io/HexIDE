using HexIDE.Addins;
using HexIDE.Automation;
using HexIDE.Automation.Pipe;
using HexIDE.Desktop;
using HexIDE.Tests.Infrastructure;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace HexIDE.Tests.Automation;

/// <summary>
/// The automation grant (#6844; design §1): deny by default, judged from the add-in host facade's own origin, only in a launch
/// that opted in, one holder at a time, and ended by Stop. Each test has its own grant, never the launch's shared one.
/// </summary>
public sealed class AutomationGrantsTests
{
    private readonly List<string> log = [];
    private static readonly IAutomationConnectionHandler Handler = new AutomationHostTests.EchoHandler();

    private AutomationGrants Grants(bool optedIn = true)
    {
        var grants = new AutomationGrants(RegistrationGrants.All, log.Add);
        if (optedIn)
            grants.OptIn();
        return grants;
    }

    private static AddinOwnedHost Facade(AddinOrigin origin, Func<bool>? withdrawn = null) =>
        new(Substitute.For<IHexIdeHost>(), Substitute.For<IToolWindowContributor>(), origin, withdrawn);

    private static readonly AddinOrigin Automation = new(RegistrationGrants.AutomationAddin, "HexIDE Automation", IsFirstParty: true);

    [Fact]
    public async Task The_first_party_automation_package_holds_it_in_an_opted_in_launch()
    {
        var grants = Grants();
        var handler = new HeldHandler();

        using var registration = Facade(Automation).ServeAutomation(handler, grants);

        registration.Should().NotBeNull();
        log.Should().BeEmpty();
        _ = grants.Handler!.ServeAsync(new MemoryStream(), TestContext.Current.CancellationToken);
        await handler.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("third-party")]
    [InlineData("developer-unsigned")]
    [InlineData("first-party with another id")]
    [InlineData("composed with another id")]
    public void Any_other_add_in_is_refused_and_logged(string who)
    {
        var origin = who switch
        {
            // A package that names itself hexide.automation, signed by anyone but the first-party key.
            "third-party" => new AddinOrigin(RegistrationGrants.AutomationAddin, "Lookalike"),
            // The same id, loaded unsigned in a Debug build's developer mode (Desk card q-3658-unsigned: refused).
            "developer-unsigned" => new AddinOrigin(RegistrationGrants.AutomationAddin, "Unsigned build", IsDeveloperUnsigned: true),
            "first-party with another id" => new AddinOrigin("hexide.aichat", "AI Chat", IsFirstParty: true),
            _ => new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic") { IsComposed = true },
        };
        var grants = Grants();

        Facade(origin).ServeAutomation(Handler, grants).Should().BeNull();

        grants.Handler.Should().BeNull();
        log.Should().Equal($"Automation refused {origin.Title} ({origin.Id}): it holds no automation grant.");
    }

    [Fact]
    public void A_signed_package_that_is_also_developer_unsigned_is_refused()
    {
        var grants = Grants();

        Facade(Automation with { IsDeveloperUnsigned = true }).ServeAutomation(Handler, grants).Should().BeNull();

        log.Should().ContainSingle().Which.Should().EndWith("it holds no automation grant.");
    }

    [Fact]
    public void A_launch_that_didnt_opt_in_grants_nothing()
    {
        var grants = Grants(optedIn: false);

        Facade(Automation).ServeAutomation(Handler, grants).Should().BeNull();

        log.Should().Equal("Automation refused HexIDE Automation (hexide.automation): this launch didn't opt in with --automation.");
    }

    [Fact]
    public async Task Stop_ends_the_grant_closes_its_connections_and_nothing_is_granted_after_it()
    {
        var grants = Grants();
        using var held = Facade(Automation).ServeAutomation(new StubbornHandler(), grants);
        var (connection, _) = await Serving(grants);

        grants.Stop();

        connection.CanRead.Should().BeFalse("Stop closes a connection the holder was serving, even one whose handler ignores it");
        grants.Handler.Should().BeNull("Stop revokes the grant its holder had");
        Facade(Automation).ServeAutomation(Handler, grants).Should().BeNull();
        log.Should().Equal("Automation refused HexIDE Automation (hexide.automation): automation was stopped in this launch.");
    }

    [Fact]
    public async Task Giving_the_grant_up_closes_the_connections_it_was_serving()
    {
        var grants = Grants();
        var registration = Facade(Automation).ServeAutomation(new HeldHandler(), grants)!;
        var (connection, serving) = await Serving(grants);
        var handedOver = grants.Handler!;

        registration.Dispose();

        // Bounded, so a grant that fails to end shows as a timeout, not a hung run.
        await serving.Awaiting(task => task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken))
            .Should().ThrowAsync<OperationCanceledException>();
        connection.CanRead.Should().BeFalse();
        // And one handed over before the grant ended, but served after, is refused at once.
        await handedOver.Awaiting(handler => handler.ServeAsync(new MemoryStream(), CancellationToken.None)
                .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task A_connection_is_closed_when_its_handler_finishes_before_the_grants_close_is_reached()
    {
        // #7229. A token runs its callbacks newest first, so the handler's wait is released before the grant's close. A
        // handler that then finished before Cancel reached the close had the close unregistered under it, and the connection
        // stayed open. This handler holds the cancelling thread in its own callback until the connection closes, which
        // forces that order every time rather than now and then.
        var grants = Grants();
        var handler = new FinishesFirstHandler();
        var registration = Facade(Automation).ServeAutomation(handler, grants)!;
        var connection = new SignallingStream();
        var serving = grants.Handler!.ServeAsync(connection, CancellationToken.None);
        await handler.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        registration.Dispose();

        handler.OpenWhenHeld.Should().BeTrue("the handler's callback ran before the grant's close, as the order needs");
        await serving.Awaiting(task => task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken))
            .Should().ThrowAsync<OperationCanceledException>();
        connection.CanRead.Should().BeFalse("ending the grant closes its connection, whichever finishes first");
    }

    [Fact]
    public void One_holder_at_a_time_and_giving_it_up_frees_it()
    {
        var grants = Grants();
        var first = Facade(Automation).ServeAutomation(Handler, grants)!;
        var second = new AutomationHostTests.EchoHandler();

        Facade(Automation).ServeAutomation(second, grants).Should().BeNull();
        log.Should().Equal("Automation refused HexIDE Automation (hexide.automation): HexIDE Automation (hexide.automation) already serves automation.");

        first.Dispose();
        grants.Handler.Should().BeNull();
        using var again = Facade(Automation).ServeAutomation(second, grants);
        again.Should().NotBeNull();
        grants.Handler.Should().NotBeNull();
    }

    [Fact]
    public async Task A_holder_withdrawn_mid_session_is_handed_nothing_and_loses_its_connections()
    {
        var grants = Grants();
        var withdrawn = false;
        using var held = Facade(Automation, () => withdrawn).ServeAutomation(new StubbornHandler(), grants);
        var (connection, _) = await Serving(grants);

        withdrawn = true;

        grants.Handler.Should().BeNull("a revoked add-in's handler must not be handed another connection");
        connection.CanRead.Should().BeFalse("nor keep one it was given");
    }

    [Fact]
    public void A_withdrawn_holder_leaves_the_grant_to_its_add_in_coming_back()
    {
        var grants = Grants();
        var withdrawn = false;
        using var old = Facade(Automation, () => withdrawn).ServeAutomation(Handler, grants);
        withdrawn = true;

        using var back = Facade(Automation).ServeAutomation(Handler, grants);

        back.Should().NotBeNull("a withdrawn holder whose registration wasn't disposed holds nothing");
        log.Should().BeEmpty();
    }

    [Fact]
    public void Only_the_automation_add_in_carries_the_automation_capability()
    {
        // The Release guards below look for the automation add-in's entries. This one covers an entry of any other owner,
        // the composed provider's above all, which ships in Release.
        RegistrationGrants.All.Where(grant => grant.Automation)
            .Should().NotBeEmpty().And.OnlyContain(grant => grant.OwnerId == RegistrationGrants.AutomationAddin);
    }

    [Fact]
    public void The_automation_grants_hold_automation_and_nothing_else()
    {
        // Every other capability a grant can carry, read off the record, so one added later is covered too. A grant that
        // carried any of them would hand the automation add-in a second door into the IDE.
        var entries = RegistrationGrants.All.Where(grant => grant.OwnerId == RegistrationGrants.AutomationAddin).ToList();
        entries.Should().NotBeEmpty();
        var capabilities = typeof(RegistrationGrant).GetProperties()
            .Where(property => property.Name is not (nameof(RegistrationGrant.OwnerId) or nameof(RegistrationGrant.Composed)
                or nameof(RegistrationGrant.Automation)))
            .ToList();
        capabilities.Should().HaveCountGreaterThan(5, "the record's capabilities were found");

        foreach (var grant in entries)
        {
            grant.Automation.Should().BeTrue();
            foreach (var capability in capabilities)
            {
                var value = capability.GetValue(grant);
                var held = value switch
                {
                    bool flag => flag,
                    System.Collections.IEnumerable items => items.Cast<object>().Any(),
                    _ => value is not null,
                };
                held.Should().BeFalse($"the automation grant (composed: {grant.Composed}) must not carry {capability.Name}");
            }
        }
    }

#if DEBUG
    [Fact]
    public void A_Debug_builds_composed_copy_holds_it()
    {
        var grants = Grants();

        using var registration = Facade(new AddinOrigin(RegistrationGrants.AutomationAddin, "HexIDE Automation") { IsComposed = true })
            .ServeAutomation(Handler, grants);

        registration.Should().NotBeNull();
    }
#endif

    // A Debug test can't see a Release build, so these read the source as the Release compiler does: with DEBUG undefined, a
    // region under #if DEBUG is disabled text, not code. Each also reads it as Debug does, so a guard that found nothing
    // because it looked in the wrong place fails rather than passes.

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void A_Release_build_has_no_composed_automation_grant(bool debug, int expected)
    {
        // A composed entry that names the automation add-in, or that carries the capability under any other owner.
        var grants = Parse(Path.Join("IDE", "HexIDE", "Addins", "RegistrationGrants.cs"), debug)
            .DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>()
            .Count(creation => creation.ArgumentList is { Arguments: [var id, var composed] }
                && composed.NameColon?.Name.Identifier.Text == "Composed"
                && composed.Expression.IsKind(SyntaxKind.TrueLiteralExpression)
                && (id.Expression.ToString() == "AutomationAddin"
                    || creation.Initializer?.Expressions.OfType<AssignmentExpressionSyntax>()
                        .Any(set => set.Left.ToString() == "Automation" && !set.Right.IsKind(SyntaxKind.FalseLiteralExpression)) == true));

        grants.Should().Be(expected, debug
            ? "a Debug build's composed automation add-in needs its grant"
            : "only a Debug build may compose the automation add-in without a signing key");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_automation_flag_reaches_every_build(bool debug)
    {
        // Invocations, not statements: a statement's text includes any #if DEBUG region inside it as trivia, while a call in
        // a disabled region is no node at all.
        var calls = Parse(Path.Join("IDE", "HexIDE.Desktop", "DesktopStartup.cs"), debug)
            .DescendantNodes().OfType<InvocationExpressionSyntax>().Select(call => call.Expression.ToString()).ToList();

        calls.Should().Contain(call => call.EndsWith("AutomationLaunch.Current.Grants.OptIn", StringComparison.Ordinal),
            "the grant needs the launch's opt-in in a Release build");
        calls.Should().Contain(call => call.EndsWith("AutomationLaunch.Current.Start", StringComparison.Ordinal),
            "--automation and the setting are Release's opt-in");
    }

    [Theory]
    [InlineData(false, false, "None")]
    [InlineData(true, false, "CommandLine")]
    [InlineData(false, true, "Setting")]
    [InlineData(true, true, "CommandLine, Setting")]
    public void Either_the_flag_or_the_setting_turns_automation_on_without_the_other(bool flag, bool setting, string expected)
    {
        AutomationLaunch.RouteFor(flag, setting).ToString().Should().Be(expected);
    }

    [Fact]
    public void A_launch_needs_a_route_to_start()
    {
        new AutomationLaunch(Grants()).Invoking(launch => launch.Start(AutomationHostTests.NewSession(), AutomationRoute.None))
            .Should().Throw<ArgumentOutOfRangeException>();
    }

    // The setting is read once, at startup, and never again in that session (supervisor's review, 2026-12-13): any later read
    // would let a program that changed the file mid-session turn automation on without a restart. Outside the settings
    // plumbing and its Options page, the one read is DesktopStartup's, and it's live code in Release and in Debug.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_setting_is_read_once_at_startup_and_nowhere_else(bool debug)
    {
        var allowed = new[] { "SettingsService.cs", "EnvironmentGeneralPageViewModel.cs", "ISettingsService.cs", "SettingsDefaults.cs" };
        var reads = new[] { "HexIDE", "HexIDE.Desktop", "HexIDE.Core" }
            .SelectMany(project => Directory.EnumerateFiles(Path.Join(RepoTree.Root(), "IDE", project), "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !allowed.Contains(Path.GetFileName(file)))
            .SelectMany(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file),
                    new CSharpParseOptions(preprocessorSymbols: debug ? ["DEBUG"] : [])).GetRoot()
                .DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                .Where(access => access.Name.Identifier.Text == "StartAutomation")
                .Select(access => $"{Path.GetFileName(file)}: {access.FirstAncestorOrSelf<InvocationExpressionSyntax>()?.Expression}"))
            .ToList();

        reads.Should().ContainSingle().Which.Should().StartWith("DesktopStartup.cs: ")
            .And.EndWith("AutomationLaunch.RouteFor", "the one read decides the launch's route and nothing else");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_setting_defaults_to_off_in_every_build(bool debug)
    {
        SettingsDefaults.StartAutomation.Should().BeFalse();
        var field = Parse(Path.Join("IDE", "HexIDE.Core", "IDE", "SettingsDefaults.cs"), debug)
            .DescendantNodes().OfType<VariableDeclaratorSyntax>().Single(v => v.Identifier.Text == "StartAutomation");
        field.Initializer!.Value.IsKind(SyntaxKind.FalseLiteralExpression).Should().BeTrue(
            "a Release build must start with automation off, whatever a Debug build does");
        var stored = Parse(Path.Join("IDE", "HexIDE", "IDE", "SettingsService.cs"), debug)
            .DescendantNodes().OfType<PropertyDeclarationSyntax>()
            .Where(property => property.Identifier.Text == "StartAutomation" && property.Initializer is not null)
            .Select(property => property.Initializer!.Value.ToString());
        stored.Should().Equal("SettingsDefaults.StartAutomation");
    }

    [Fact]
    public void The_flag_and_session_are_read_from_the_command_line()
    {
        var previous = (ServerOptions.Automation, ServerOptions.Session);
        try
        {
            Set(nameof(ServerOptions.Automation), false);
            Set(nameof(ServerOptions.Session), null);

            ServerOptions.ParseArgs(["--automation", "--session", "agent-1"], Environment.CurrentDirectory);

            ServerOptions.Automation.Should().BeTrue();
            ServerOptions.Session.Should().Be("agent-1");
        }
        finally
        {
            Set(nameof(ServerOptions.Automation), previous.Automation);
            Set(nameof(ServerOptions.Session), previous.Session);
        }

        static void Set(string property, object? value) => typeof(ServerOptions).GetProperty(property)!.SetValue(null, value);
    }

    [Fact]
    public void A_session_name_outside_the_grammar_names_nothing_and_starts_nothing()
    {
        var launch = new AutomationLaunch(Grants());

        launch.Start("Not A Session", AutomationRoute.CommandLine).Should().BeNull();

        launch.Host.Should().BeNull();
    }

    [Fact]
    public async Task A_launch_claims_its_sessions_pipe_and_Stop_frees_it_and_starts_nothing_again()
    {
        var session = AutomationHostTests.NewSession();
        var endpoint = AutomationEndpoint.For(session, out _)!;
        var launch = new AutomationLaunch(Grants());
        var next = new AutomationLaunch(Grants());
        try
        {
            var host = launch.Start(session, AutomationRoute.CommandLine);
            host.Should().NotBeNull();
            launch.Host.Should().BeSameAs(host);

            await launch.StopAsync();

            launch.Host.Should().BeNull();
            launch.Start(session, AutomationRoute.CommandLine).Should().BeNull("automation stays off until the next launch");
            next.Start(session, AutomationRoute.Setting).Should().NotBeNull("Stop gave the session's pipe back");
            next.Route.Should().Be(AutomationRoute.Setting);
        }
        finally
        {
            await launch.StopAsync();
            await next.StopAsync();
            if (endpoint.Directory is not null)
                File.Delete(endpoint.Address + ".lock");
        }
    }

    /// <summary>Hands the grant's holder a connection, and returns once its handler has it.</summary>
    private static Task<(Stream Connection, Task Serving)> Serving(AutomationGrants grants)
    {
        var connection = new MemoryStream();
        var serving = grants.Handler!.ServeAsync(connection, CancellationToken.None);
        connection.CanRead.Should().BeTrue("the connection is open while the grant holds");
        serving.IsCompleted.Should().BeFalse("the handler is serving it");
        return Task.FromResult<(Stream, Task)>((connection, serving));
    }

    /// <summary>Serves until its connection ends, and says when it has one.</summary>
    private sealed class HeldHandler : IAutomationConnectionHandler
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task ServeAsync(Stream connection, CancellationToken stop)
        {
            Entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, stop);
        }
    }

    /// <summary>
    /// Finishes, on another thread, as soon as its token is cancelled, while it holds the cancelling thread in its own
    /// callback until the connection closes or 5 s pass. The grant's close, registered before this callback, runs after it.
    /// </summary>
    private sealed class FinishesFirstHandler : IAutomationConnectionHandler
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool OpenWhenHeld { get; private set; }

        public async Task ServeAsync(Stream connection, CancellationToken stop)
        {
            var stream = (SignallingStream)connection;
            var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            // Left registered: disposing a registration whose callback is running on another thread waits for it.
            _ = stop.Register(() =>
            {
                OpenWhenHeld = stream.CanRead;
                released.TrySetResult();
                stream.Closed.Wait(TimeSpan.FromSeconds(5));
            });
            Entered.TrySetResult();
            await released.Task.ConfigureAwait(false);
            stop.ThrowIfCancellationRequested();
        }
    }

    /// <summary>A stream that says when it's closed.</summary>
    private sealed class SignallingStream : MemoryStream
    {
        public ManualResetEventSlim Closed { get; } = new();

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Closed.Set();
        }
    }

    /// <summary>Never finishes and ignores the token, as a hung add-in might: only closing its stream reaches it.</summary>
    private sealed class StubbornHandler : IAutomationConnectionHandler
    {
        public Task ServeAsync(Stream connection, CancellationToken stop) => Task.Delay(Timeout.Infinite, CancellationToken.None);
    }

    private static SyntaxNode Parse(string relativePath, bool debug) =>
        CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Join(RepoTree.Root(), relativePath)),
            new CSharpParseOptions(preprocessorSymbols: debug ? ["DEBUG"] : [])).GetRoot();
}
