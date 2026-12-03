using HexIDE.Addins;
using HexIDE.Desktop;
using HexIDE.Runtime.Components;
using Serilog.Events;

namespace HexIDE.Integration.Tests.Addins;

/// <summary>
/// The composition point itself (#3411 task 2.13): <see cref="BasicProviderComposition.Register"/>, the one HexIDE.Desktop
/// file that starts the provider. Every other test composes the provider through a host of its own (TestApp's included), so
/// until these, nothing ran the file the IDE starts it from. What they pin: the provider is given an owned host or nothing,
/// a refused registration is logged and stops the provider's registering without stopping the IDE, and nothing is
/// registered after the refusal.
/// </summary>
public class BasicProviderCompositionTests
{
    [AvaloniaFact]
    public void The_provider_is_composed_under_its_own_composed_identity()
    {
        BasicProviderComposition.Origin.Id.Should().Be(RegistrationGrants.BasicProvider);
        BasicProviderComposition.Origin.IsComposed.Should().BeTrue("its grant is for a composed owner, never a package");
        BasicProviderComposition.Origin.IsFirstParty.Should().BeFalse("first-party means signed by the first-party key, which it isn't until phase 3");
        BasicProviderComposition.Origin.IsDeveloperUnsigned.Should().BeFalse();
    }

    [AvaloniaFact]
    public void A_host_with_no_add_in_tool_windows_gets_no_provider_and_is_asked_for_nothing()
    {
        // Without the add-in tool-window service there's no owned host to give it, and the provider never gets the IDE's
        // own host in its place: that would be a way in the third-party route lacks.
        var host = Substitute.For<IHexIdeHost>();
        using var log = new CapturedLog();

        BasicProviderComposition.Register(host).Should().BeNull();

        host.ReceivedCalls().Where(call => call.GetMethodInfo().Name.StartsWith("Register", StringComparison.Ordinal))
            .Should().BeEmpty();
        log.Events.Should().Contain(e => e.Level == LogEventLevel.Error
            && e.RenderMessage().Contains("no add-in tool windows", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void A_refused_registration_is_logged_and_the_provider_registers_nothing_after_it()
    {
        // The refusal a collision produces: the host throws, naming both owners, on the provider's first dictionary.
        const string refusal = "HexIDE.Basic can't register its dictionary: \"VBTimer\": already registered by Rival (rival).";
        var host = Substitute.For<IHexIdeHost>();
        host.ToolWindows.Returns(new AddinToolWindowService());
        host.RegisterResources(Arg.Any<Uri>()).Returns(_ => throw new InvalidOperationException(refusal));
        using var log = new CapturedLog();

        var provider = BasicProviderComposition.Register(host);

        provider.Should().NotBeNull("a refusal is a defect to log, not a reason the IDE doesn't start");
        host.Received(1).RegisterResources(Arg.Any<Uri>());
        host.DidNotReceive().RegisterLanguagePacks(Arg.Any<Uri>());
        host.DidNotReceive().RegisterComponent(Arg.Any<IComponentClass>());
        log.Events.Should().Contain(e => e.Level == LogEventLevel.Error
            && e.RenderMessage().Contains("registration was refused", StringComparison.Ordinal)
            && e.Exception != null && e.Exception.Message == refusal);
        provider!.Dispose();
    }

    [AvaloniaFact]
    public void A_host_that_is_not_the_IDEs_refuses_the_internal_registrations_and_the_composition_logs_it()
    {
        // The run engine's registration is internal in phase 2 (#5616): only the host HexIDE composes the provider with takes
        // it. Through any other host, the owned host refuses it, so the provider stops there, and Register logs it as any
        // refusal. Language editing (#6179) and the maker, which comes on VB6's project type (#6188), are on the host
        // interface, so they reach this host before that.
        var host = Substitute.For<IHexIdeHost>();
        host.ToolWindows.Returns(new AddinToolWindowService());
        using var log = new CapturedLog();

        using var provider = BasicProviderComposition.Register(host);

        host.Received(HexIDE.Runtime.BasicProvider.Resources.Count).RegisterResources(Arg.Any<Uri>());
        host.Received(1).RegisterLanguageEditing(Arg.Any<HexIDE.Language.LanguageEditing>());
        host.Received(1).RegisterProjectType(Arg.Is<AddinProjectType>(type => type.Maker != null));
        host.Received(1).RegisterDesignPositions(Arg.Any<IDesignPositions>());
        log.Events.Should().Contain(e => e.Level == LogEventLevel.Error
            && e.RenderMessage().Contains("registration was refused", StringComparison.Ordinal)
            && e.Exception is InvalidOperationException
            && e.Exception.Message.Contains("The run engine is registered only through the host an add-in is given", StringComparison.Ordinal));
    }

    private sealed class CapturedLog : Serilog.Core.ILogEventSink, IDisposable
    {
        private readonly Serilog.ILogger previous = Serilog.Log.Logger;
        private readonly List<LogEvent> events = [];

        public CapturedLog() => Serilog.Log.Logger = new Serilog.LoggerConfiguration().WriteTo.Sink(this).CreateLogger();

        public IReadOnlyList<LogEvent> Events
        {
            get { lock (events) return [.. events]; }
        }

        public void Emit(LogEvent logEvent)
        {
            lock (events) events.Add(logEvent);
        }

        public void Dispose() => Serilog.Log.Logger = previous;
    }
}
