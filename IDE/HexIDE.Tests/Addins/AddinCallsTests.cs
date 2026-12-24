using System.Reflection;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.Addins;

/// <summary>What an add-in's own code throws, when HexIDE calls it, stays the add-in's (#7890): it's reported on its Options
/// page, and HexIDE goes on. Uncaught on the UI thread it ends HexIDE, with the user's unsaved work.</summary>
public sealed class AddinCallsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("hexide-7890-").FullName;
    private readonly AddinRegistry _registry;
    private readonly AddinMenuService _menus = new();
    private readonly AddinCommandService _commands = new();
    private readonly AddinProjectTemplateService _templates = new();
    private readonly IProjectManager _projects = Substitute.For<IProjectManager>();
    private readonly IProjectRunnerService _runner = Substitute.For<IProjectRunnerService>();
    private readonly AddinEventService _events;
    private readonly HexIdeHost _host;
    private readonly IHexIdeHost _owned;

    public AddinCallsTests()
    {
        _registry = new AddinRegistry(Substitute.For<IPackageVerifier>(), Substitute.For<ISettingsService>(),
            Substitute.For<IDeveloperModeService>(), Substitute.For<IWindowManager>(), new LocalizationService(),
            new ConsentStore(Path.Combine(_root, "consent.json")), new RevocationStore(null, _root),
            Path.Combine(_root, "state.json"), _root);
        _events = new AddinEventService(_projects, _runner, new EventBus());
        _host = new HexIdeHost(_menus, new AddinToolWindowService(), _events, _registry, null!, null!, null!, _commands, _templates,
            null!, null!, null!, null!, null!, null!, new AddinResourceService(), new AddinLanguagePackService(), new AddinLanguageEditingService());
        _owned = Owner("probe", "Probe Add-in");
    }

    public void Dispose()
    {
        _events.Dispose();
        Directory.Delete(_root, true);
    }

    private IHexIdeHost Owner(string id, string title)
    {
        var contexts = (List<AddinContext>)typeof(AddinRegistry).GetField("_contexts", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_registry)!;
        contexts.Add(new AddinContext(new AddinInfo(_root, title, "", "1", "", Id: id)) { Status = AddinStatus.Loaded });
        return new AddinOwnedHost(_host, new AddinToolWindowService(), new AddinOrigin(id, title));
    }

    private string? Reported => _registry.GetReportedFailure("probe")?.Message;

    private static void Boom() => throw new InvalidOperationException("boom");

    [Fact]
    public void A_menu_item_that_throws_is_reported_by_its_label()
    {
        _owned.Menus.Add("AddIns", "Do _it", null, Boom);

        _menus.AddInsItems.Should().ContainSingle().Which.Command!.Execute(null);

        Reported.Should().Be("'Do it' failed: boom");
        _registry.GetReportedFailure("probe")!.ExceptionType.Should().Be(typeof(InvalidOperationException).FullName);
    }

    [Fact]
    public void A_menu_item_with_a_translated_label_is_reported_too()
    {
        _owned.Menus.Add("Tools", new AddinTitle("Translated"), null, Boom);

        _menus.ToolsItems.Should().ContainSingle().Which.Command!.Execute(null);

        Reported.Should().Be("'Translated' failed: boom");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_command_that_throws_is_reported_by_its_label(bool titled)
    {
        if (titled) _owned.RegisterCommand("do.it", new AddinTitle("Do it"), Boom);
        else _owned.RegisterCommand("do.it", "Do it", Boom);

        _commands.Commands.Should().ContainSingle().Which.OnInvoke();

        Reported.Should().Be("'Do it' failed: boom");
    }

    // An async handler returns at its first await, so a catch around the call never sees what it throws after that.
    [Fact]
    public void An_async_handler_that_throws_after_an_await_is_reported()
    {
        var ui = new Pump();
        _owned.Menus.Add("AddIns", "Later", null, async () =>
        {
            await Task.Yield();
            await Task.Yield();
            Boom();
        });

        ui.Run(() => _menus.AddInsItems[0].Command!.Execute(null));
        Reported.Should().BeNull("it hasn't thrown yet");
        ui.RunPosted();

        Reported.Should().Be("'Later' failed: boom");
        ui.PostedCount.Should().BeGreaterThan(1, "each await must come back through the context HexIDE called from");
    }

    [Fact]
    public void An_async_handler_started_from_another_one_is_reported_too()
    {
        var ui = new Pump();
        async void Inner() { await Task.Yield(); Boom(); }
        _owned.Menus.Add("AddIns", "Nested", null, async () => { await Task.Yield(); Inner(); });

        ui.Run(() => _menus.AddInsItems[0].Command!.Execute(null));
        ui.RunPosted();

        Reported.Should().Be("'Nested' failed: boom");
    }

    [Fact]
    public void The_callers_context_is_back_after_the_call_whether_or_not_it_threw()
    {
        var ui = new Pump();
        SynchronizationContext? during = null;
        _owned.Menus.Add("AddIns", "Fine", null, () => during = SynchronizationContext.Current);
        _owned.Menus.Add("AddIns", "Throws", null, Boom);

        ui.Run(() =>
        {
            foreach (var item in _menus.AddInsItems)
            {
                item.Command!.Execute(null);
                SynchronizationContext.Current.Should().BeSameAs(ui);
            }
        });

        during.Should().NotBeNull().And.NotBeSameAs(ui);
    }

    [Fact]
    public void A_check_that_throws_answers_no_and_is_reported_once_until_it_answers_again()
    {
        var broken = true;
        var reports = 0;
        using var log = new CapturedLog(line => reports += line.Contains("reported a failure") ? 1 : 0);
        _owned.Menus.Add("AddIns", "Maybe", null, () => { }, () => broken ? throw new InvalidOperationException("boom") : true);
        var command = _menus.AddInsItems[0].Command!;

        command.CanExecute(null).Should().BeFalse();
        command.CanExecute(null).Should().BeFalse();
        reports.Should().Be(1, "it's asked again and again while its menu shows");
        Reported.Should().Be("'Maybe' failed: boom");

        broken = false;
        command.CanExecute(null).Should().BeTrue();
        broken = true;
        command.CanExecute(null).Should().BeFalse();
        reports.Should().Be(2);
    }

    [Fact]
    public void An_event_handler_that_throws_stops_neither_HexIDE_nor_the_next_addin()
    {
        var heard = new List<string>();
        var other = Owner("other", "Other Add-in");
        _owned.Events.ProjectLoaded += _ => Boom();
        other.Events.ProjectLoaded += args => heard.Add("loaded " + args.ProjectName);
        _owned.Events.ProjectUnloaded += _ => Boom();
        other.Events.ProjectUnloaded += _ => heard.Add("unloaded");
        _owned.Events.RunStarted += Boom;
        other.Events.RunStarted += () => heard.Add("started");
        _owned.Events.RunStopped += Boom;
        other.Events.RunStopped += () => heard.Add("stopped");
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");

        _projects.ProjectLoaded += Raise.Event<Action<ProjectDefinition>>(project);
        Reported.Should().Be("'ProjectLoaded' failed: boom");
        SetRunning(true);
        Reported.Should().Be("'RunStarted' failed: boom");
        SetRunning(false);
        Reported.Should().Be("'RunStopped' failed: boom");
        _projects.ProjectUnloaded += Raise.Event<Action<ProjectDefinition>>(project);
        Reported.Should().Be("'ProjectUnloaded' failed: boom");

        heard.Should().Equal("loaded Project1", "started", "stopped", "unloaded");
        _registry.GetReportedFailure("other").Should().BeNull();
    }

    private void SetRunning(bool running)
    {
        _runner.IsRunning.Returns(running);
        _runner.PropertyChanged += Raise.Event<System.ComponentModel.PropertyChangedEventHandler>(_runner,
            new System.ComponentModel.PropertyChangedEventArgs(nameof(IProjectRunnerService.IsRunning)));
    }

    [Fact]
    public void A_project_template_that_throws_never_stops_the_New_Project_dialog()
    {
        _owned.RegisterProjectTemplate(new Broken());
        var template = _templates.Templates.Should().ContainSingle().Subject;

        template.Name.Should().Be("Probe Add-in", "the dialog still lists it, under the add-in's title");
        Reported.Should().Be("'IAddinProjectTemplate.Name' failed: no name");
        template.Supported.Should().BeFalse();
        Reported.Should().EndWith("failed: no answer");
        FluentActions.Invoking(() => template.Create("Project1")).Should().Throw<InvalidOperationException>("nothing was made")
            .WithMessage("no project");
        Reported.Should().Be("'Probe Add-in' failed: no project");
    }

    private sealed class Broken : IAddinProjectTemplate
    {
        public string Name => throw new InvalidOperationException("no name");
        public bool Supported => throw new InvalidOperationException("no answer");
        public ProjectDefinition Create(string name) => throw new InvalidOperationException("no project");
    }

    /// <summary>A UI thread's context, with its posted work run by hand and nothing caught.</summary>
    private sealed class Pump : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Work, object? State)> _posted = [];
        public int PostedCount { get; private set; }

        public override void Post(SendOrPostCallback work, object? state)
        {
            PostedCount++;
            _posted.Enqueue((work, state));
        }

        public void Run(Action action)
        {
            var before = Current;
            SetSynchronizationContext(this);
            try { action(); }
            finally { SetSynchronizationContext(before); }
        }

        public void RunPosted() => Run(() => { while (_posted.TryDequeue(out var next)) next.Work(next.State); });
    }

    private sealed class CapturedLog : IDisposable
    {
        private readonly Serilog.ILogger _before = Serilog.Log.Logger;

        public CapturedLog(Action<string> line) => Serilog.Log.Logger = new Serilog.LoggerConfiguration()
            .WriteTo.Sink(new Sink(line)).CreateLogger();

        public void Dispose() => Serilog.Log.Logger = _before;

        private sealed class Sink(Action<string> line) : Serilog.Core.ILogEventSink
        {
            public void Emit(Serilog.Events.LogEvent logEvent) => line(logEvent.RenderMessage());
        }
    }
}
