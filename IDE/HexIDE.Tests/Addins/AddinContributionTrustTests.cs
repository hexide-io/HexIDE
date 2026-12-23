using HexIDE.Runtime.Serialization;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using HexIDE.Addins;
using HexIDE.Bookmarks;
using HexIDE.Conversations;
using HexIDE.Dap;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.DebugAdapter;
using Microsoft.Extensions.Logging.Abstractions;

namespace HexIDE.Tests.Addins;

/// <summary>
/// An add-in's debug launch and project type follow its trust as its language server does: taken out when it is disabled or
/// its consent is revoked, and a launch starts its adapter only while the add-in may start what it contributed, checked
/// before it is asked for its configuration and again before what it made is started. A session it started ends with it
/// (#3198).
/// </summary>
public sealed class AddinContributionTrustTests : IAsyncDisposable
{
    private const string Key = "probe/Probe";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "hexide-contribution-trust-" + Guid.NewGuid().ToString("N"));
    private readonly ConsentStore _consent;
    private readonly AddinRegistry _registry;
    private readonly RevocationStore _revocations;
    private readonly LspClientRegistry _router = new([], NullLogger<LspClientRegistry>.Instance);
    private readonly ConversationLog _log = new();
    private readonly ExternalDebugService _debugger;
    private readonly DebugLaunchService _launches;
    private readonly ContributedProjects _types = new();
    private readonly RunChoiceStore _choices = new();
    private readonly HexIdeHost _host;
    private readonly AddinEventService _events;
    private readonly AddinDiagnosticsService _diagnostics;
    private readonly AddinOrigin _origin = new("probe", "Probe Add-in");
    private readonly ProjectDefinition _project = TestHelpers.CreateProject("Invoices");
    private readonly IProjectManager _projects = Substitute.For<IProjectManager>();
    private readonly ProjectRunnerService _runner;
    private readonly IWindowManager _windows = Substitute.For<IWindowManager>();
    private readonly List<string> _failures = [];
    private readonly List<string> _interpreterStarts = [];
    // F5 that falls back to the run engine reaches this stand-in, which fails its start and says so.
    private readonly StandInRunEngine _engine = new() { StartFailure = new RunFailure("No startup form", null) };
    private int _configurations;
    private int _opens;

    public AddinContributionTrustTests()
    {
        Directory.CreateDirectory(_root);
        _consent = new ConsentStore(Path.Combine(_root, "consent.json"));
        _consent.Record("probe", "publisher", "hash", ConsentDecisions.Allow);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() switch
        {
            "Str.Addins.DebugLaunchRefused" => "Debug adapter launch refused for add-in '{0}'.",
            "Str.ContributedProject.NoTypeLoaded" => "Str.ContributedProject.NoTypeLoaded {0}",
            "Str.Debug.RunWith.Unavailable" => "{0} isn't available",
            var key => key + " {0} {1}",
        });
        _revocations = new RevocationStore(null, _root);
        _registry = new AddinRegistry(Substitute.For<IPackageVerifier>(), Substitute.For<ISettingsService>(),
            Substitute.For<IDeveloperModeService>(), Substitute.For<IWindowManager>(), localization, _consent,
            _revocations, Path.Combine(_root, "state.json"), _root);
        var info = new AddinInfo(_root, "Probe Add-in", "", "1", "", Id: "probe", ManifestHash: "hash",
            Chain: new TrustChain { BuildVersion = "1", BuildHash = "hash", IsFirstParty = false,
                Publisher = new TrustLink("Publisher", "publisher", "key"),
                Intermediate = new TrustLink("Marketplace", "intermediate", "key"),
                Root = new TrustLink("Root", "root", "key") });
        // Seeded after package verification and initialization, as AddinServerTrustTests does: these are session changes.
        var contexts = (List<AddinContext>)typeof(AddinRegistry).GetField("_contexts",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(_registry)!;
        contexts.Add(new AddinContext(info) { Status = AddinStatus.Loaded });

        _debugger = new ExternalDebugService(_log);
        _debugger.Failed += _failures.Add;
        _launches = new DebugLaunchService(_debugger);
        _projects.StartupProject.Returns(_project);
        _runner = TestRunners.WithEngine(_engine, Substitute.For<IEventBus>(), _projects, localization,
            Substitute.For<IDebugController>(), Substitute.For<IBreakpointService>(), new WatchService(), new RunScope(), _debugger,
            debugLaunches: _launches, runChoices: _choices, statusBar: Substitute.For<IStatusBarService>());
        // The test project has no startup form, so F5 that goes to the interpreter fails at once and says so.
        _runner.StartFailed += _interpreterStarts.Add;

        var runner = Substitute.For<IProjectRunnerService>();
        _events = new AddinEventService(_projects, runner, new EventBus());
        _diagnostics = new AddinDiagnosticsService(_router, _projects);
        _host = new HexIdeHost(new AddinMenuService(), new AddinToolWindowService(), _events, _registry,
            new AddinEditorService(Substitute.For<IDocumentDockService>(), Substitute.For<IEditorService>(), _projects),
            new AddinProjectService(_projects), _diagnostics, new AddinCommandService(), new AddinProjectTemplateService(),
            new AddinOptionsService(), new ComponentRegistry(), runner,
            new LanguageServerContributions(Substitute.For<HexIDE.IDE.ISettingsService>(), _router, new LanguageServerRegistrationFactory(NullLoggerFactory.Instance),
                new LanguageServerConfigLoader(NullLogger<LanguageServerConfigLoader>.Instance), [],
                NullLogger<LanguageServerContributions>.Instance, null),
            _launches, _types, new AddinResourceService(), new AddinLanguagePackService(), new AddinLanguageEditingService());
    }

    public async ValueTask DisposeAsync()
    {
        await _debugger.StopAsync();
        await ExternalDebugServiceTests.WaitFor(_debugger, () => !_debugger.IsActive);
        _registry.Dispose();
        _diagnostics.Dispose();
        _events.Dispose();
        await _log.DisposeAsync();
        Directory.Delete(_root, true);
    }

    // A launch whose configuration names a relative executable: one that gets as far as being started fails there, on
    // "not a full path", which is the step before the adapter's process is started; one refused fails on the refusal.
    private IDisposable ContributeLaunch(Action? whileMaking = null, AddinOrigin? origin = null) =>
        _host.RegisterDebugLaunch(new AddinDebugLaunch("Probe")
    {
        CreateConfigurationAsync = (_, _) =>
        {
            _configurations++;
            whileMaking?.Invoke();
            return Task.FromResult(new AddinLaunchConfiguration
            {
                Executable = "probe-adapter.exe",
                AdapterId = "probe",
                Launch = JsonDocument.Parse("{}").RootElement,
            });
        },
    }, origin ?? _origin);

    // A launch whose adapter is the fixture's, a real process, in one of its modes: "hang" never answers initialize, so its
    // session stays Starting, and "session" stops in its program.
    private static AddinDebugLaunch AdapterLaunch(string mode) => new("Probe")
    {
        CreateConfigurationAsync = (_, _) => Task.FromResult(ExternalDebugServiceTests.Contributed(mode)),
    };

    private async Task<System.Diagnostics.Process> AdapterOnceAsync(DapSessionState state)
    {
        await ExternalDebugServiceTests.WaitFor(_debugger, () => _debugger.State == state && _debugger.Connection is not null);
        await _log.DrainAsync();
        var started = _log.Snapshot().Select(entry => System.Text.RegularExpressions.Regex.Match(entry.Detail ?? "", @"process started \(pid (\d+)\)"))
            .Last(match => match.Success);
        return System.Diagnostics.Process.GetProcessById(int.Parse(started.Groups[1].Value));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void Disable(string how)
    {
        if (how == "disabled") _registry.SetEnabled(_root, false);
        else _registry.RevokeConsent("hash");
    }

    // Only an owner HexIDE composes starts a launch with no package (#6215). Before, an owner with none loaded started
    // unchecked; now it's refused before it's asked for a configuration.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_launch_starts_with_no_package_only_for_a_composed_owner(bool composed)
    {
        var owner = new AddinOrigin("impostor", "Impostor Add-in") { IsComposed = composed };
        using var launch = ContributeLaunch(origin: owner);

        await _launches.StartAsync(_launches.Find("impostor/Probe")!, _project);

        _configurations.Should().Be(composed ? 1 : 0);
        _failures.Should().ContainSingle().Which.Should().Contain(composed ? "not a full path" : "Impostor Add-in");
    }

    [AvaloniaFact]
    public async Task An_enabled_consented_add_in_s_launch_is_made_and_gets_as_far_as_its_start()
    {
        using var launch = ContributeLaunch();

        await _launches.StartAsync(_launches.Find(Key)!, _project);

        _configurations.Should().Be(1);
        _failures.Should().ContainSingle().Which.Should().Contain("not a full path", "the start got past both trust checks");
    }

    [AvaloniaTheory]
    [InlineData("disabled", false)]
    [InlineData("revoked", false)]
    [InlineData("disabled", true)]
    [InlineData("revoked", true)]
    public void Disabling_or_revoking_consent_takes_the_add_in_s_launch_out_and_F5_makes_and_starts_nothing(string how, bool registerAfter)
    {
        using var before = registerAfter ? null : ContributeLaunch();
        _choices.Set(_project, Key);
        Disable(how);
        using var after = registerAfter ? ContributeLaunch() : null;

        _runner.StartDefaultProject();

        _launches.Launches.Should().BeEmpty("the launch goes with the add-in, as its language servers do");
        _configurations.Should().Be(0, "the add-in is not asked for a configuration");
        _interpreterStarts.Should().ContainSingle("F5 falls back to the interpreter, as for a launch that is gone");
        _choices.Get(_project).Should().Be(Key, "the choice stays, for when the add-in is back");
    }

    // What F5's state kept of a chosen launch is let go of with the launch or the project: no answer kept, which holds the
    // launch and so its add-in's delegates, and the project no longer watched. Read through the cache's own inspection
    // members, as nothing it does shows a released project still watched. A launch still registered is the control.
    [AvaloniaTheory]
    [InlineData("registered")]
    [InlineData("disabled")]
    [InlineData("revoked")]
    [InlineData("unloaded")]
    public void F5_s_state_keeps_and_watches_nothing_once_the_add_in_s_launch_or_the_project_is_gone(string how)
    {
        // F5's state asks the launch only for a project an add-in read.
        var contributed = new ProjectDefinition(VBProjectType.EXE, "Ledger") { ContributedBy = "RDCore projects", Offers = ProjectOffers.Nothing };
        contributed.AddModule(new ModuleDefinition(contributed, "Startup", ModuleKind.StandardModule));
        _projects.StartupProject.Returns(contributed);
        using var registration = _host.RegisterDebugLaunch(new AddinDebugLaunch("Probe")
        {
            Claims = _ => true,
            CreateConfigurationAsync = (_, _) => throw new NotSupportedException("never started"),
        }, _origin);
        _choices.Set(contributed, Key);
        _runner.CanStartDefaultProject.Should().BeTrue();
        var cache = _runner.ChosenLaunch!;
        var launch = _launches.Find(Key)!;
        cache.Holding.Should().Be((contributed, launch), "F5's state keeps the answer it was given");
        cache.Watching.Should().BeSameAs(contributed);

        switch (how)
        {
            case "disabled" or "revoked": Disable(how); break;
            case "unloaded":
                // As the IDE does: the startup project becomes another, then the unload is said.
                _projects.StartupProject.Returns(_project);
                _projects.ProjectUnloaded += Raise.Event<Action<ProjectDefinition>>(contributed);
                break;
        }

        if (how == "registered")
        {
            cache.Holding.Should().Be((contributed, launch));
            cache.Watching.Should().BeSameAs(contributed);
        }
        else
        {
            cache.Holding.Should().BeNull("nothing holds the launch, nor so its add-in's delegates, once it or the project is gone");
            cache.Watching.Should().BeNull("nothing of the project is watched once its answer is let go of");
        }
    }

    [AvaloniaTheory]
    [InlineData("disabled")]
    [InlineData("revoked")]
    public async Task A_launch_whose_add_in_lost_its_trust_is_refused_before_it_is_asked_for_its_configuration(string how)
    {
        using var launch = ContributeLaunch();
        // The launch as a start already holds it when the add-in is turned off: taking it out doesn't reach that start.
        var contributed = _launches.Find(Key)!;
        Disable(how);
        _launches.Launches.Should().BeEmpty();

        await _launches.StartAsync(contributed, _project);

        _configurations.Should().Be(0);
        _failures.Should().ContainSingle().Which.Should().Be("Debug adapter launch refused for add-in 'Probe Add-in'.");
    }

    [AvaloniaTheory]
    [InlineData("disabled")]
    [InlineData("revoked")]
    public async Task A_launch_whose_add_in_lost_its_trust_while_making_its_configuration_starts_nothing(string how)
    {
        using var launch = ContributeLaunch(whileMaking: () => Disable(how));

        await _launches.StartAsync(_launches.Find(Key)!, _project);

        _configurations.Should().Be(1, "the add-in was trusted when it was asked");
        _failures.Should().ContainSingle().Which.Should().Be("Debug adapter launch refused for add-in 'Probe Add-in'.",
            "what it made is refused before it is started");
    }

    [AvaloniaTheory]
    [InlineData("disabled", "hang", DapSessionState.Starting)]
    [InlineData("revoked", "hang", DapSessionState.Starting)]
    [InlineData("disabled", "session", DapSessionState.Stopped)]
    [InlineData("revoked", "session", DapSessionState.Stopped)]
    [InlineData("withdrawn by the add-in", "session", DapSessionState.Stopped)]
    public async Task A_session_a_launch_started_ends_with_it_and_leaves_no_adapter(string how, string mode, DapSessionState state)
    {
        using var launch = _host.RegisterDebugLaunch(AdapterLaunch(mode), _origin);
        using var other = _launches.Register(AdapterLaunch("session"), "other", "Other Add-in");
        var run = _launches.StartAsync(_launches.Find(Key)!, _project);
        using var adapter = await AdapterOnceAsync(state);
        // One session at a time: a start refused for that leaves this one the launch's.
        await _launches.StartAsync(_launches.Find("other/Probe")!, _project).WaitAsync(Patience, Token);

        if (how == "withdrawn by the add-in") await Task.Run(launch.Dispose, Token);
        else Disable(how);
        await run.WaitAsync(Patience, Token);

        _debugger.IsActive.Should().BeFalse();
        adapter.HasExited.Should().BeTrue("the adapter ends with its session");
        _failures[0].Should().Be("The debug session ended because add-in 'Probe Add-in' no longer offers the launch that started it.");
        // One that never answers is stopped after End's own wait, which End reports. Being killed can read as a fault or an end.
        if (mode != "hang") _debugger.State.Should().Be(DapSessionState.Ended);
        _failures.Skip(1).Should().HaveCount(mode == "hang" ? 1 : 0).And.OnlyContain(message => message.Contains("did not respond to End"));
    }

    [AvaloniaTheory]
    [InlineData("by another add-in's launch")]
    [InlineData("from a launch file")]
    public async Task A_session_started_another_way_goes_on_when_the_add_in_loses_its_trust(string started)
    {
        using var launch = _host.RegisterDebugLaunch(AdapterLaunch("session"), _origin);
        using var other = _launches.Register(AdapterLaunch("session"), "other", "Other Add-in");
        var mine = _launches.Find(Key)!;
        var run = started == "from a launch file"
            ? _debugger.StartAsync(_ => Task.FromResult(DapLaunchConfiguration.FromContributed(ExternalDebugServiceTests.Contributed("session"))))
            : _launches.StartAsync(_launches.Find("other/Probe")!, _project);
        using var adapter = await AdapterOnceAsync(DapSessionState.Stopped);
        // Refused, as a session is running, so it doesn't make that session this launch's.
        await _launches.StartAsync(mine, _project).WaitAsync(Patience, Token);

        Disable("disabled");

        _launches.Find(Key).Should().BeNull();
        run.IsCompleted.Should().BeFalse();
        _debugger.State.Should().Be(DapSessionState.Stopped);
        adapter.HasExited.Should().BeFalse();
        _failures.Should().BeEmpty();
        await _debugger.StopAsync();
        await run.WaitAsync(Patience, Token);
    }

    // As when the add-in takes it out while the question about downloaded code is open: that answer still holds the launch, and
    // the add-in is still trusted, so nothing else refuses it, and nothing would end its session afterwards.
    [AvaloniaFact]
    public async Task A_launch_taken_out_after_it_was_chosen_is_refused_before_it_is_asked_for_its_configuration()
    {
        var registration = ContributeLaunch();
        var chosen = _launches.Find(Key)!;
        registration.Dispose();

        await _launches.StartAsync(chosen, _project).WaitAsync(Patience, Token);

        _configurations.Should().Be(0);
        _failures.Should().ContainSingle().Which.Should().Be("Debug adapter launch refused for add-in 'Probe Add-in'.");
        _debugger.State.Should().Be(DapSessionState.Faulted);
        await _log.DrainAsync();
        _log.Snapshot().Should().BeEmpty("no adapter was started");
    }

    // The add-in's code ignores the session's token here, and answers after its trust is gone.
    [AvaloniaTheory]
    [InlineData("disabled")]
    [InlineData("revoked")]
    public async Task A_launch_whose_add_in_lost_its_trust_while_it_waits_for_the_configuration_ends_at_once_and_says_why(string how)
    {
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var made = new TaskCompletionSource<AddinLaunchConfiguration>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var launch = _host.RegisterDebugLaunch(new AddinDebugLaunch("Probe")
        {
            CreateConfigurationAsync = (_, _) =>
            {
                asked.TrySetResult();
                return made.Task;
            },
        }, _origin);
        var run = _launches.StartAsync(_launches.Find(Key)!, _project);
        await asked.Task.WaitAsync(Patience, Token);

        Disable(how);
        await run.WaitAsync(Patience, Token);

        _debugger.State.Should().Be(DapSessionState.Faulted);
        _failures.Should().ContainSingle().Which.Should().Be("Debug adapter launch refused for add-in 'Probe Add-in'.");
        made.SetResult(ExternalDebugServiceTests.Contributed("session"));
        await _log.DrainAsync();
        _debugger.IsActive.Should().BeFalse();
        _log.Snapshot().Should().BeEmpty("no adapter was started");
    }

    [AvaloniaTheory]
    [InlineData("disabled")]
    [InlineData("revoked")]
    public async Task Disabling_or_revoking_consent_takes_the_add_in_s_project_type_out_and_its_file_is_refused_unread(string how)
    {
        var projectFile = Path.Combine(_root, ".rdproj");
        File.WriteAllText(projectFile, "{}");
        using var type = _host.RegisterProjectType(new AddinProjectType("RDCore projects")
        {
            FileNames = [".rdproj"],
            OpenAsync = (_, _, _) =>
            {
                _opens++;
                return Task.FromResult(new AddinProjectContent("Ledger"));
            },
        }, _origin);
        Disable(how);

        await ProjectService().OpenProject(projectFile);

        _types.Types.Should().BeEmpty();
        _opens.Should().Be(0, "the add-in is not asked to read it");
        await _windows.Received(1).MessageBox("Str.ContributedProject.NoTypeLoaded .rdproj",
            Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(), Arg.Any<Avalonia.Controls.Window?>());
    }

    private ProjectService ProjectService()
    {
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() switch
        {
            "Str.ContributedProject.NoTypeLoaded" => "Str.ContributedProject.NoTypeLoaded {0}",
            var key => key + " {0} {1}",
        });
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(new List<HexIDE.Forms.ViewModels.BaseEditorWindowViewModel>());
        _projects.LoadedProjects.Returns([]);
        return new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), _windows,
            Substitute.For<IEventBus>(), _projects, Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(), strings,
            new HeaderRefresher(new EventBus(), dock, new BreakpointService(), new BookmarkService()), new ComponentRegistry(),
            contributed: _types);
    }
}
