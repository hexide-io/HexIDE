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

    // Its look (#7491) is judged as an add-in's is. Were it put in place some other way, a fault in it would reach the IDE.
    [AvaloniaFact]
    public async Task Its_look_is_registered_through_the_host_its_other_registrations_use_which_refuses_one_with_a_fault()
    {
        await using var real = new RealComposition();
        var host = (HexIdeHost)real.Composition.HexIdeHost;
        var own = BasicProviderComposition.OwnHost(host)!;

        FluentActions.Invoking(() => own.RegisterLook(new AddinLook(HexIDE.Basic.Look.RetroLook.Id, HexIDE.Basic.Look.RetroLook.NameKey,
                new Uri("avares://HexIDE.Integration.Tests/Addins/Looks/HidesATemplatePart.axaml"))))
            .Should().Throw<InvalidOperationException>().WithMessage("*PART_ContentPresenter: sets IsVisible, which a look may not*");
        host.Looks.Looks.Should().BeEmpty();

        using var registration = HexIDE.Basic.Look.RetroLook.Register(own);
        host.Looks.Looks.Should().ContainSingle().Which.Origin.Should().Be(BasicProviderComposition.Origin);
    }

    // The IDE's own host has no grant for a look, so given that one in place of the provider's, it would be refused and never offered.
    [AvaloniaFact]
    public async Task Starting_the_provider_as_the_IDE_does_offers_its_look()
    {
        var composition = new DISetup();
        var host = (HexIdeHost)composition.HexIdeHost;
        var (program, handlers) = (HexIDE.IDE.RunningProgram.Current, HexIDE.IDE.RunningProgram.WrittenHandlers);
        try
        {
            // The application's own provider holds the same resources, and a key is given to one owner.
            using var suspended = ((TestApp)Avalonia.Application.Current!).SuspendProvider();
            using var log = new CapturedLog();

            using var provider = BasicProviderComposition.Register(host);

            log.Events.Where(e => e.Level >= LogEventLevel.Error).Select(e => $"{e.RenderMessage()} {e.Exception?.Message}").Should().BeEmpty();
            var look = host.Looks.Looks.Should().ContainSingle().Which;
            (look.Id, look.Origin).Should().Be((HexIDE.Basic.Look.RetroLook.Id, BasicProviderComposition.Origin));
        }
        finally
        {
            (HexIDE.IDE.RunningProgram.Current, HexIDE.IDE.RunningProgram.WrittenHandlers) = (program, handlers);
            await composition.LspClient.DisposeAsync();
        }
    }

    [AvaloniaFact]
    public void A_refused_look_is_logged_and_the_provider_keeps_what_it_registered()
    {
        var host = Substitute.For<IHexIdeHost>();
        host.ToolWindows.Returns(new AddinToolWindowService());
        host.RegisterLook(Arg.Any<AddinLook>()).Returns(_ => throw new InvalidOperationException("the look has a fault"));
        using var log = new CapturedLog();

        using var provider = BasicProviderComposition.Register(host);

        provider.Should().NotBeNull();
        host.Received(1).RegisterLook(Arg.Is<AddinLook>(look => look.Id == HexIDE.Basic.Look.RetroLook.Id));
        host.Received(1).RegisterProjectType(Arg.Any<AddinProjectType>());
        log.Events.Should().Contain(e => e.Level == LogEventLevel.Error && e.Exception != null && e.Exception.Message == "the look has a fault");
    }

    [AvaloniaFact]
    public void A_host_that_is_not_the_IDEs_takes_every_registration_through_the_host_interface()
    {
        // Every registration the provider makes is on the host interface since phase 3: language editing (#6179), the maker on
        // VB6's project type (#6188), its two toolchains for that type (#6812) and the run engine (#6206). So a host that isn't
        // the IDE's takes them all, and the owned host refuses none.
        var host = Substitute.For<IHexIdeHost>();
        host.ToolWindows.Returns(new AddinToolWindowService());
        using var log = new CapturedLog();

        using var provider = BasicProviderComposition.Register(host);

        provider.Should().NotBeNull();
        host.Received(HexIDE.Runtime.BasicProvider.Resources.Count).RegisterResources(Arg.Any<Uri>());
        host.Received(1).RegisterLanguageEditing(Arg.Any<HexIDE.Language.LanguageEditing>());
        host.Received(1).RegisterProjectType(Arg.Is<AddinProjectType>(type => type.Maker != null));
        host.Received(2).RegisterToolchain(HexIDE.Projects.Vb6ProjectType.Id, Arg.Any<HexIDE.IDE.IProjectToolchain>());
        host.Received(1).RegisterDesignPositions(Arg.Any<IDesignPositions>());
        host.Received(1).RegisterRunEngine(Arg.Any<Func<HexIDE.IDE.RunEngineServices, HexIDE.IDE.IRunEngine>>());
        log.Events.Should().NotContain(e => e.RenderMessage().Contains("registration was refused", StringComparison.Ordinal));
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
