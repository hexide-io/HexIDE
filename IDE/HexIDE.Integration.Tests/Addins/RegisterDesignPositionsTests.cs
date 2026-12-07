using Avalonia;
using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Addins;

/// <summary>
/// Who may give the designer VB6's scale rules, and what a registration may take out (#5758). Their answers decide the
/// positions written into the user's forms, so this is deny by default, and one owner's rules are never replaced by
/// another's. These are #3411 task 2.13's colliding-registration tests for this registration kind, which had none. Each
/// test reads what the service then holds, not only what the call returned, as <see cref="RegisterDesignerPicturesTests"/>
/// does for the drawer.
/// </summary>
public class RegisterDesignPositionsTests
{
    private static AddinOrigin Owner(string id) => new(id, "Owner " + id) { IsComposed = true };

    private static RegistrationGrant Grant(string id, bool positions) => new(id, Composed: true) { DesignPositions = positions };

    private static AddinDesignPositionService Service(object scope, params RegistrationGrant[] grants) =>
        new() { Scope = scope, Grants = grants };

    private sealed class Rules : IDesignPositions
    {
        public (double Value, string Unit, string? Text) Shown(FormDefinition form, ComponentInstance component,
            PropertyClass property, double pixels) => throw new NotSupportedException();

        public double? ToPixels(FormDefinition form, ComponentInstance component, PropertyClass property, double value) =>
            throw new NotSupportedException();

        public (double X, double Y)? LineTwipsPerUnit(FormDefinition form, ComponentInstance line) =>
            throw new NotSupportedException();
    }

    [AvaloniaFact]
    public void An_owner_whose_grant_doesnt_say_so_or_with_no_grant_is_refused()
    {
        var scope = new object();
        var service = Service(scope, Grant("themes-only", positions: false));

        FluentActions.Invoking(() => service.Register(new Rules(), Owner("themes-only")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner themes-only isn't one HexIDE lets give the designer's scale rules.");
        FluentActions.Invoking(() => service.Register(new Rules(), Owner("stranger")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner stranger isn't one HexIDE lets give the designer's scale rules.");

        AddinDesignPositionService.For(scope).Should().BeNull();
    }

    [AvaloniaFact]
    public void A_package_naming_itself_after_the_composed_provider_is_refused()
    {
        // The provider's grant is for a composed owner. A package that only calls itself hexide.basic isn't composed, and
        // isn't signed by the first-party key either.
        var scope = new object();
        var service = Service(scope, Grant(RegistrationGrants.BasicProvider, positions: true));

        FluentActions.Invoking(() => service.Register(new Rules(), new AddinOrigin(RegistrationGrants.BasicProvider, "Impostor")))
            .Should().Throw<InvalidOperationException>().WithMessage("Impostor isn't one HexIDE lets give the designer's scale rules.");

        AddinDesignPositionService.For(scope).Should().BeNull();
    }

    [AvaloniaFact]
    public void A_granted_owner_gives_the_rules_until_its_registration_is_disposed()
    {
        var scope = new object();
        var rules = new Rules();
        var registration = Service(scope, Grant("a", positions: true)).Register(rules, Owner("a"));

        AddinDesignPositionService.For(scope).Should().BeSameAs(rules);
        registration.Dispose();
        AddinDesignPositionService.For(scope).Should().BeNull();
    }

    [AvaloniaFact]
    public void A_second_owners_rules_are_refused_naming_both_owners_and_the_first_stand()
    {
        var scope = new object();
        var service = Service(scope, Grant("a", positions: true), Grant("b", positions: true));
        var first = new Rules();
        using var held = service.Register(first, Owner("a"));
        using var log = new CapturedLog();

        FluentActions.Invoking(() => service.Register(new Rules(), Owner("b")))
            .Should().Throw<InvalidOperationException>()
            .WithMessage("Owner b can't give the designer's scale rules: Owner a (a) gives them already.");

        AddinDesignPositionService.For(scope).Should().BeSameAs(first);
        log.Messages.Should().Contain(m => m.Contains("Owner b", StringComparison.Ordinal)
            && m.Contains("Owner a", StringComparison.Ordinal) && m.Contains("gives them already", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void A_registration_disposed_again_never_takes_out_a_later_one()
    {
        var scope = new object();
        var service = Service(scope, Grant("a", positions: true), Grant("b", positions: true));
        var earlier = service.Register(new Rules(), Owner("a"));
        earlier.Dispose();
        var later = new Rules();
        using var current = service.Register(later, Owner("b"));

        earlier.Dispose();

        AddinDesignPositionService.For(scope).Should().BeSameAs(later);
    }

    [AvaloniaFact]
    public void Disposing_on_a_worker_returns_while_the_UI_thread_is_waiting_and_hides_the_rules()
    {
        var scope = new object();
        var registration = Service(scope, Grant("a", positions: true)).Register(new Rules(), Owner("a"));

        var disposed = DisposeOnWorker(registration);
        if (!disposed)
            RunJobsKeepingContext();

        disposed.Should().BeTrue("Dispose must return before the UI thread processes its queue");
        AddinDesignPositionService.For(scope).Should().BeNull();
    }

    [AvaloniaFact]
    public void A_new_owner_can_register_before_the_queued_clear_runs()
    {
        var scope = new object();
        var service = Service(scope, Grant("a", positions: true), Grant("b", positions: true));
        var earlier = service.Register(new Rules(), Owner("a"));
        var later = new Rules();

        var disposed = DisposeOnWorker(earlier);
        try
        {
            // Try to register before releasing a worker that still waits for the dispatcher on the old code.
            using var current = service.Register(later, Owner("b"));
            disposed.Should().BeTrue();

            RunJobsKeepingContext();

            AddinDesignPositionService.For(scope).Should().BeSameAs(later);
        }
        finally
        {
            if (!disposed)
                RunJobsKeepingContext();
        }
    }

    private static bool DisposeOnWorker(IDisposable registration) =>
        Task.Run(registration.Dispose).Wait(TimeSpan.FromSeconds(5));

    private static void RunJobsKeepingContext()
    {
        var context = ExecutionContext.Capture();
        try { Dispatcher.UIThread.RunJobs(); }
        finally { if (context is not null) ExecutionContext.Restore(context); }
    }

    [AvaloniaFact]
    public void The_IDEs_own_host_refuses_it_with_no_owner_to_check()
    {
        var host = new HexIdeHost(null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, new AddinResourceService(), new AddinLanguagePackService(), new AddinLanguageEditingService());

        FluentActions.Invoking(() => host.RegisterDesignPositions(new Rules()))
            .Should().Throw<InvalidOperationException>().WithMessage("*only through the host an add-in is given.");
    }

    // The provider's own path: an add-in's owned host passes its origin to the IDE's host, which checks it.
    [AvaloniaFact]
    public void An_add_ins_owned_host_registers_under_its_own_origin()
    {
        var scope = new object();
        var ide = new HexIdeHost(null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, new AddinResourceService(), new AddinLanguagePackService(), new AddinLanguageEditingService())
        {
            DesignPositions = Service(scope, Grant("granted", positions: true)),
        };
        var rules = new Rules();

        FluentActions.Invoking(() => new AddinOwnedHost(ide, null!, Owner("other")).RegisterDesignPositions(new Rules()))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner other isn't one HexIDE lets give the designer's scale rules.");
        AddinDesignPositionService.For(scope).Should().BeNull();

        using var registration = new AddinOwnedHost(ide, null!, Owner("granted")).RegisterDesignPositions(rules);
        AddinDesignPositionService.For(scope).Should().BeSameAs(rules);
    }

    // The collision as it would happen in the IDE: TestApp registers the provider's rules for the application, as the IDE
    // does, and an owner that holds the grant tries to give its own.
    [AvaloniaFact]
    public void Another_owner_cannot_replace_the_providers_rules_in_the_running_application()
    {
        var providers = AddinDesignPositionService.For(Application.Current);
        providers.Should().BeOfType<HexIDE.Runtime.AvaloniaInterop.ProviderDesignPositions>();
        var service = new AddinDesignPositionService { Grants = [Grant("rival", positions: true)] };

        FluentActions.Invoking(() => service.Register(new Rules(), Owner("rival")))
            .Should().Throw<InvalidOperationException>()
            .WithMessage("Owner rival can't give the designer's scale rules: HexIDE.Basic (hexide.basic) gives them already.");

        AddinDesignPositionService.For(Application.Current).Should().BeSameAs(providers);
    }

    private sealed class CapturedLog : Serilog.Core.ILogEventSink, IDisposable
    {
        private readonly Serilog.ILogger previous = Serilog.Log.Logger;
        private readonly List<string> messages = [];

        public CapturedLog() => Serilog.Log.Logger = new Serilog.LoggerConfiguration().WriteTo.Sink(this).CreateLogger();

        public IReadOnlyList<string> Messages
        {
            get { lock (messages) return [.. messages]; }
        }

        public void Emit(Serilog.Events.LogEvent logEvent)
        {
            lock (messages) messages.Add(logEvent.RenderMessage());
        }

        public void Dispose() => Serilog.Log.Logger = previous;
    }
}
