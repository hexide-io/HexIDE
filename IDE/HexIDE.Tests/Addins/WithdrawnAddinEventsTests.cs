using HexIDE.Localization;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.Addins;

/// <summary>An add-in the user turned off, or withdrew consent from, hears nothing more, though its code stays loaded (#7803).</summary>
public sealed class WithdrawnAddinEventsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("hexide-7803-").FullName;
    private readonly EventBus _bus = new();
    private readonly IProjectRunnerService _runner = Substitute.For<IProjectRunnerService>();
    private readonly IProjectManager _projects = Substitute.For<IProjectManager>();
    private readonly AddinEventService _events;
    private readonly AddinRegistry _registry;
    private readonly List<string> _heard = [];
    private IHexIdeHost? _own;

    private string Package => Path.Combine(_root, "probe");

    public WithdrawnAddinEventsTests()
    {
        _events = new AddinEventService(_projects, _runner, _bus);
        var host = Substitute.For<IHexIdeHost>();
        host.ToolWindows.Returns(new AddinToolWindowService());
        host.Menus.Returns(new AddinMenuService());
        host.Options.Returns(new AddinOptionsService());
        host.Events.Returns(_events);
        _registry = new AddinRegistry(Substitute.For<IPackageVerifier>(), Substitute.For<ISettingsService>(),
            Substitute.For<IDeveloperModeService>(), Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(),
            new ConsentStore(Path.Combine(_root, "consent.json")), new RevocationStore(null, Path.Combine(_root, "revocations")),
            Path.Combine(_root, "state.json"), _root);
        host.Registry.Returns(_registry);
        var addin = Substitute.For<IAddin>();
        addin.When(a => a.Initialize(Arg.Any<IHexIdeHost>())).Do(call =>
        {
            _own = call.Arg<IHexIdeHost>();
            Subscribe(_own.Events);
        });
        _registry.InitializeAddin(new AddinContext(new AddinInfo(Package, "Probe", "", "1", "", Id: "probe", ManifestHash: "hash"))
            { PackageDirectory = Package }, addin, AddinStatus.Loaded, host);
    }

    public void Dispose()
    {
        _registry.Dispose();
        _events.Dispose();
        Directory.Delete(_root, true);
    }

    private static readonly string[] Everything = ["loaded", "unloaded", "opened", "closed", "started", "stopped"];

    [Fact]
    public void A_running_addin_hears_every_event()
    {
        RaiseEverything();

        _heard.Should().Equal(Everything);
    }

    [Theory]
    [InlineData("turned off")]
    [InlineData("consent withdrawn")]
    public void A_withdrawn_addin_hears_nothing(string how)
    {
        Withdraw(how);

        RaiseEverything();

        _heard.Should().BeEmpty();
    }

    [Theory]
    [InlineData("turned off")]
    [InlineData("consent withdrawn")]
    public void An_addin_that_subscribes_after_it_was_withdrawn_hears_nothing(string how)
    {
        Withdraw(how);
        Subscribe(_own!.Events);

        RaiseEverything();

        _heard.Should().BeEmpty();
    }

    [Fact]
    public void An_addin_turned_back_on_hears_again()
    {
        Withdraw("turned off");
        RaiseEverything();
        _registry.SetEnabled(Package, true);

        RaiseEverything();

        _heard.Should().Equal(Everything);
    }

    [Fact]
    public void Turning_off_another_addin_changes_nothing()
    {
        _registry.SetEnabled(Path.Combine(_root, "another"), false);
        _registry.RevokeConsent("another-hash");

        RaiseEverything();

        _heard.Should().Equal(Everything);
    }

    private void Withdraw(string how)
    {
        if (how == "turned off") _registry.SetEnabled(Package, false);
        else _registry.RevokeConsent("hash");
    }

    private void Subscribe(IAddinEvents events)
    {
        events.ProjectLoaded += _ => _heard.Add("loaded");
        events.ProjectUnloaded += _ => _heard.Add("unloaded");
        events.FileOpened += _ => _heard.Add("opened");
        events.FileClosed += _ => _heard.Add("closed");
        events.RunStarted += () => _heard.Add("started");
        events.RunStopped += () => _heard.Add("stopped");
    }

    private void RaiseEverything()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        _projects.ProjectLoaded += Raise.Event<Action<ProjectDefinition>>(project);
        _projects.ProjectUnloaded += Raise.Event<Action<ProjectDefinition>>(project);
        _bus.Publish(new HexIDE.Events.FileOpenedEvent("File"));
        _bus.Publish(new HexIDE.Events.FileClosedEvent("File"));
        foreach (var running in new[] { true, false })
        {
            _runner.IsRunning.Returns(running);
            _runner.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
                _runner, new PropertyChangedEventArgs(nameof(IProjectRunnerService.IsRunning)));
        }
    }
}
