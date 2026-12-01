using Avalonia.Headless.XUnit;
using HexIDE.Addins;
using HexIDE.Bookmarks;
using HexIDE.Conversations;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.DebugAdapter;

/// <summary>
/// What F5 runs: the interpreter or the project's own add-in's default launch, overridden by the user's choice,
/// and the interpreter again, said so, when a chosen launch is gone.
/// </summary>
public class RunWithTests : CompositionTestBase
{
    private const string Key = "com.rdcore.hexide/RDCore";
    private const string ProfileRunner = "rdcore/RDCore";

    private readonly ConversationLog _log = new();
    private readonly ProjectDefinition _project = TestHelpers.CreateProject("Invoices");
    private readonly IProjectManager _projects = Substitute.For<IProjectManager>();
    private readonly RunChoiceStore _choices = new();
    private readonly IStatusBarService _status = Substitute.For<IStatusBarService>();
    private readonly DebugLaunchService _launches;
    private readonly ProjectRunnerService _runner;
    private readonly List<string> _interpreterStarts = [];
    private readonly StandInRunEngine _engine = new() { StartFailure = new RunFailure("No startup form", null) };
    private readonly TaskCompletionSource<AddinProjectInfo> _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public RunWithTests()
    {
        var debugger = new ExternalDebugService(_log);
        _launches = new DebugLaunchService(debugger);
        _projects.StartupProject.Returns(_project);
        _runner = CreateRunner(debugger, _launches);
    }

    private ProjectRunnerService CreateRunner(ExternalDebugService debugger, DebugLaunchService launches)
    {
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString("Str.Debug.RunWith.Default").Returns("F5 runs {0}. Change it under Run > F5 Runs.");
        strings.GetString("Str.Debug.RunWith.Unavailable").Returns("{0} isn't available");
        strings.GetString("Str.Debug.RunWith.ProfileRunnerUnavailable").Returns("The profile's runner {0} isn't available for this project.");
        var runner = TestRunners.WithEngine(_engine, Substitute.For<IEventBus>(), _projects, strings,
            Substitute.For<IDebugController>(), Substitute.For<IBreakpointService>(), new WatchService(), new RunScope(), debugger,
            debugLaunches: launches, runChoices: _choices, statusBar: _status);
        // The stand-in engine fails its start at once and says so: that is how a test sees that F5 went to the engine.
        runner.StartFailed += _interpreterStarts.Add;
        return runner;
    }

    private ProjectRunnerService CreateProfileRunner(out DebugLaunchService launches)
    {
        var debugger = new ExternalDebugService(_log);
        launches = new DebugLaunchService(debugger, ProfileRunner, null);
        return CreateRunner(debugger, launches);
    }

    public override async ValueTask DisposeAsync()
    {
        await _log.DisposeAsync();
        await base.DisposeAsync();
    }

    private IDisposable _registrations = new HexIDE.Utils.ActionDisposable(() => { });

    private void Contribute(Func<AddinProjectInfo, bool>? claims = null) =>
        _registrations = _launches.Register(new AddinDebugLaunch("RDCore")
        {
            Claims = claims ?? (_ => true),
            CreateConfigurationAsync = (project, _) =>
            {
                _asked.TrySetResult(project);
                throw new InvalidOperationException("this test stops at the configuration");
            },
        }, "com.rdcore.hexide", "RDCore for HexIDE");

    // An add-in's launch runs the project's code too, so downloaded code is asked about first, as F5 is (#1121).
    [AvaloniaTheory]
    [InlineData(MessageBoxResult.No, false)]
    [InlineData(MessageBoxResult.Yes, true)]
    public async Task An_add_in_s_launch_of_downloaded_code_asks_first_and_starts_only_on_a_Yes(MessageBoxResult answer, bool starts)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Invoices") { AbsolutePath = Path.Combine(Path.GetTempPath(), "Invoices.vbp") };
        var windows = Substitute.For<IWindowManager>();
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(answer);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        var trust = new CodeTrust(windows, strings, path => path == project.AbsolutePath);
        _projects.StartupProject.Returns(project);
        var runner = TestRunners.WithEngine(_engine, Substitute.For<IEventBus>(), _projects, strings,
            Substitute.For<IDebugController>(), Substitute.For<IBreakpointService>(), new WatchService(), new RunScope(),
            new ExternalDebugService(_log), debugLaunches: _launches, runChoices: _choices, statusBar: _status, trust: trust);
        Contribute();
        _choices.Set(project, Key);

        runner.StartDefaultProject();

        await windows.Received(1).MessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt);
        if (starts)
            (await _asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken)).ProjectName.Should().Be("Invoices");
        else
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
            _asked.Task.IsCompleted.Should().BeFalse("a No starts nothing");
        }
    }

    [AvaloniaFact]
    public void F5_runs_the_interpreter_though_an_add_in_offers_a_launch_until_the_user_chooses_it()
    {
        _projects.StartupProject.Returns(new ProjectDefinition(VBProjectType.EXE, "Invoices")
            { ContributedBy = "com.rdcore.hexide", Offers = ProjectOffers.Everything });
        Contribute();

        _runner.StartDefaultProject();

        _interpreterStarts.Should().ContainSingle();
        _asked.Task.IsCompleted.Should().BeFalse("installing an add-in changes nothing about F5");
    }

    // A sidecar sits beside the project, and a download can carry one. What F5 runs is the user's choice alone, kept in their
    // profile, so a shipped file naming a launch changes nothing (#5922).
    [AvaloniaFact]
    public async Task A_shipped_sidecar_naming_a_launch_changes_nothing_about_what_F5_runs()
    {
        var folder = Path.Combine(Path.GetTempPath(), "hexide-shipped-runwith-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            _project.AbsolutePath = Path.Combine(folder, "Invoices.vbp");
            File.WriteAllText(Path.Combine(folder, "Invoices.user.hexproj"), $$"""{ "version": 3, "runWith": "{{Key}}" }""");
            await new UserSidecarService(new BookmarkService(), new BreakpointService(), _projects, _choices)
            {
                ReadText = path => Task.FromResult(File.ReadAllText(path)),
            }.LoadAsync(_project);
            Contribute();

            _runner.StartDefaultProject();

            _choices.HasChoice(_project).Should().BeFalse("a file that came with the project chose nothing");
            _interpreterStarts.Should().ContainSingle();
            _asked.Task.IsCompleted.Should().BeFalse("the launch the shipped file names never starts");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task F5_runs_the_launch_its_user_chose_for_the_project()
    {
        Contribute();
        _choices.Set(_project, Key);

        _runner.StartDefaultProject();

        (await _asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken)).ProjectName.Should().Be("Invoices");
        _interpreterStarts.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_start_in_the_IDE_by_name_stays_the_interpreter_s_whatever_F5_runs(bool stepInto)
    {
        // RunStartupProject is what Restart, a full compile, Run To Cursor and F8 from idle start with.
        Contribute();
        _choices.Set(_project, Key);

        _runner.RunStartupProject(stepInto);

        _interpreterStarts.Should().ContainSingle();
        _asked.Task.IsCompleted.Should().BeFalse();
    }

    [AvaloniaFact]
    public void Run_To_Cursor_from_idle_stays_the_interpreter_s_whatever_F5_runs()
    {
        Contribute();
        _choices.Set(_project, Key);

        _runner.RunToCursorProject(HexIDE.Runtime.ProjectElements.DocumentIdentity.For(TestHelpers.CreateModule()), 1);

        _interpreterStarts.Should().ContainSingle("the cursor is the interpreter's to run to");
        _asked.Task.IsCompleted.Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData("gone")]
    [InlineData("no longer claims it")]
    public void A_chosen_launch_that_is_not_there_falls_back_to_the_interpreter_and_says_so(string why)
    {
        if (why != "gone") Contribute(claims: _ => false);
        _choices.Set(_project, Key);

        _runner.StartDefaultProject();

        _interpreterStarts.Should().ContainSingle();
        _status.Received(1).SetTemporaryMessage("RDCore isn't available", Arg.Any<TimeSpan>());
        _choices.Get(_project).Should().Be(Key, "the choice stays, for when the add-in is back");
    }

    [AvaloniaTheory]
    [InlineData("no choice", false)]
    [InlineData("chosen", true)]
    [InlineData("chosen, gone", false)]
    [InlineData("chosen, no longer claims it", false)]
    public void F5_starts_a_project_an_add_in_read_only_with_the_launch_its_user_chose_for_it(string state, bool starts)
    {
        var contributed = new ProjectDefinition(VBProjectType.EXE, "Ledger") { ContributedBy = "RDCore projects", Offers = ProjectOffers.Nothing };
        _projects.StartupProject.Returns(contributed);
        if (state != "chosen, gone") Contribute(claims: _ => state != "chosen, no longer claims it");
        if (state != "no choice") _choices.Set(contributed, Key);

        _runner.CanStartDefaultProject.Should().Be(starts);
        _runner.CanRunStartupProject.Should().BeFalse("HexIDE's interpreter runs only the projects it read itself");
        _runner.CanStartDefaultProjectWithFullCompile.Should().BeFalse();
        _runner.CanStepIntoProject.Should().BeFalse("F8 from idle starts the interpreter");
        _runner.CanRunToCursor.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task An_add_in_project_defaults_to_its_own_first_launch_and_says_so_once_per_project()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Ledger")
            { ContributedBy = "com.rdcore.hexide", Offers = ProjectOffers.Nothing };
        _projects.StartupProject.Returns(project);
        _launches.Register(new AddinDebugLaunch("Other")
        {
            Claims = _ => true,
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("wrong add-in"),
        }, "com.other", "Other");
        Contribute();
        _launches.Register(new AddinDebugLaunch("Second")
        {
            Claims = _ => true,
            CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("wrong launch"),
        }, "com.rdcore.hexide", "RDCore for HexIDE");

        _runner.CanStartDefaultProject.Should().BeTrue();
        _runner.CanStartDefaultProject.Should().BeTrue();
        _runner.StartDefaultProject();
        (await _asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken)).ProjectName.Should().Be("Ledger");
        _status.Received(1).SetTemporaryMessage("F5 runs RDCore. Change it under Run > F5 Runs.", Arg.Any<TimeSpan>());
        _choices.Get(project).Should().BeNull("a default is not a stored choice");

        var other = new ProjectDefinition(VBProjectType.EXE, "Other")
            { ContributedBy = "com.rdcore.hexide", Offers = ProjectOffers.Nothing };
        _projects.StartupProject.Returns(other);
        _runner.CanStartDefaultProject.Should().BeTrue();
        _status.Received(2).SetTemporaryMessage("F5 runs RDCore. Change it under Run > F5 Runs.", Arg.Any<TimeSpan>());
        _projects.StartupProject.Returns(project);
        _runner.CanStartDefaultProject.Should().BeTrue();
        _status.Received(2).SetTemporaryMessage("F5 runs RDCore. Change it under Run > F5 Runs.", Arg.Any<TimeSpan>());
    }

    [AvaloniaTheory]
    [InlineData(".vbp", "Type=Exe\r\nName=\"Invoices\"\r\n")]
    [InlineData(".rdproj", "{\"name\":\"Invoices\"}")]
    public async Task F5_starts_the_profile_s_launch_without_saving_a_choice_or_the_project(string extension, string content)
    {
        var directory = ResolvedTemp.CreateDirectory("hexide-run-with-");
        try
        {
            var path = Path.Combine(directory, "Invoices" + extension);
            File.WriteAllText(path, content);
            var original = File.ReadAllBytes(path);
            _project.AbsolutePath = path;
            if (extension == ".rdproj")
            {
                _project.ContributedBy = "other";
                _project.Offers = ProjectOffers.Nothing;
            }
            var runner = CreateProfileRunner(out var launches);
            var claimsAsked = 0;
            launches.Register(new AddinDebugLaunch("RDCore")
            {
                Claims = _ => ++claimsAsked > 0,
                CreateConfigurationAsync = (project, _) =>
                {
                    _asked.TrySetResult(project);
                    throw new InvalidOperationException("this test stops at the configuration");
                },
            }, "rdcore", "RDCore");

            runner.CanStartDefaultProject.Should().BeTrue();
            runner.CanStartDefaultProject.Should().BeTrue();
            runner.StartDefaultProject();

            _interpreterStarts.Should().BeEmpty();
            (await _asked.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).ProjectName.Should().Be("Invoices");
            claimsAsked.Should().Be(extension == ".rdproj" ? 2 : 1, "the state keeps its answer and F5 asks again");
            _choices.HasChoice(_project).Should().BeFalse();
            File.ReadAllBytes(path).Should().Equal(original);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void F5_reports_an_unavailable_profile_runner_once_for_each_project(bool registered)
    {
        var runner = CreateProfileRunner(out var launches);
        var notice = $"The profile's runner {ProfileRunner} isn't available for this project.";
        if (registered)
            launches.Register(new AddinDebugLaunch("RDCore")
            {
                Claims = _ => false,
                CreateConfigurationAsync = (_, _) => throw new InvalidOperationException("never started"),
            }, "rdcore", "RDCore");

        _choices.Set(_project, null);
        runner.StartDefaultProject();
        _status.DidNotReceive().SetTemporaryMessage(notice, Arg.Any<TimeSpan>());
        _choices.ClearProject(_project);
        runner.StartDefaultProject();
        runner.StartDefaultProject();

        _interpreterStarts.Should().HaveCount(3);
        _status.Received(1).SetTemporaryMessage(notice, Arg.Any<TimeSpan>());
        _projects.StartupProject.Returns(TestHelpers.CreateProject("Other"));
        runner.StartDefaultProject();
        _status.Received(2).SetTemporaryMessage(notice, Arg.Any<TimeSpan>());
        _projects.StartupProject.Returns(_project);
        runner.StartDefaultProject();
        _status.Received(2).SetTemporaryMessage(notice, Arg.Any<TimeSpan>());
    }

    [AvaloniaFact]
    public void An_unavailable_profile_runner_is_visible_after_the_interpreter_starts()
    {
        var directory = ResolvedTemp.CreateDirectory("hexide-run-profile-");
        var previousProfile = Static.Profile;
        try
        {
            File.WriteAllText(Path.Combine(directory, "profile.json"),
                """{"schemaVersion":1,"id":"custom","defaultRunner":"rdcore/RDCore"}""");
            Static.Profile = new HexIDE.Profiles.ProfileResolver(directory, directory).Resolve(directory);
            var project = TestHelpers.CreateProjectWithForm("Invoices");
            project.StartupForm = project.Forms.Single();
            Composition.ProjectManager.StartupProject = project;
            var root = Composition.Root;

            try
            {
                root.StartDefaultProjectCommand.Execute(null);

                Composition.ProjectRunnerService.IsRunning.Should().BeTrue();
                root.StatusBar.Message.Should().Contain(ProfileRunner);
            }
            finally
            {
                Composition.ProjectRunnerService.EndProject();
            }
        }
        finally
        {
            Static.Profile = previousProfile;
            Directory.Delete(directory, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_add_in_project_without_a_launch_or_with_an_explicit_IDE_choice_stays_disabled(bool chooseIde)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Ledger")
            { ContributedBy = "com.rdcore.hexide", Offers = ProjectOffers.Nothing };
        _projects.StartupProject.Returns(project);
        if (chooseIde)
        {
            Contribute();
            _choices.Set(project, null);
        }
        _runner.CanStartDefaultProject.Should().BeFalse();
        _runner.StartDefaultProject();
        _asked.Task.IsCompleted.Should().BeFalse();
        _status.DidNotReceive().SetTemporaryMessage(Arg.Any<string>(), Arg.Any<TimeSpan>());
    }

    // A project an add-in read, with a module, as the startup project, its user's choice the launch, which counts the times
    // it is asked whether it runs the project.
    private (ProjectDefinition Project, ModuleDefinition Module) ContributedAndChosen(Func<bool>? answer = null)
    {
        var contributed = new ProjectDefinition(VBProjectType.EXE, "Ledger") { ContributedBy = "RDCore projects", Offers = ProjectOffers.Nothing };
        var module = new ModuleDefinition(contributed, "Startup", ModuleKind.StandardModule);
        contributed.AddModule(module);
        _projects.StartupProject.Returns(contributed);
        Contribute(claims: _ =>
        {
            _claimsAsked++;
            return answer?.Invoke() ?? true;
        });
        _choices.Set(contributed, Key);
        return (contributed, module);
    }

    private int _claimsAsked;

    [AvaloniaFact]
    public async Task F5_s_state_asks_the_chosen_launch_once_not_at_each_edit_and_a_start_asks_it_again()
    {
        var (_, module) = ContributedAndChosen();
        _runner.CanStartDefaultProject.Should().BeTrue();
        _claimsAsked.Should().Be(1);

        // Every edit requeries the commands, F5's among them.
        for (var edit = 0; edit < 25; edit++)
        {
            module.UpdateCode($"Sub Main()\r\n    Debug.Print {edit}\r\nEnd Sub\r\n");
            _runner.CanStartDefaultProject.Should().BeTrue();
        }
        _claimsAsked.Should().Be(1, "an edit changes nothing the launch is told of the project");

        _runner.StartDefaultProject();

        _claimsAsked.Should().Be(2, "a start asks the launch, whatever F5's state kept of its answer");
        (await _asked.Task.WaitAsync(TestContext.Current.CancellationToken)).ProjectName.Should().Be("Ledger");
    }

    [AvaloniaFact]
    public void A_start_whose_launch_says_no_now_runs_nothing_of_it_and_F5_s_state_follows()
    {
        var claims = true;
        ContributedAndChosen(() => claims);
        _runner.CanStartDefaultProject.Should().BeTrue();
        claims = false;
        _runner.CanStartDefaultProject.Should().BeTrue("nothing the launch is told of changed, so its answer is kept");

        _runner.StartDefaultProject();

        _asked.Task.IsCompleted.Should().BeFalse("the kept answer does not start a launch that says no");
        _status.Received(1).SetTemporaryMessage("RDCore isn't available", Arg.Any<TimeSpan>());
        _runner.CanStartDefaultProject.Should().BeFalse("F5's state is the start's answer");
        _claimsAsked.Should().Be(2);
    }

    [AvaloniaTheory]
    [InlineData("a module added")]
    [InlineData("a module deleted")]
    [InlineData("a module renamed")]
    [InlineData("a module's file")]
    [InlineData("a form added")]
    [InlineData("a form deleted")]
    [InlineData("a form renamed")]
    [InlineData("a form's file")]
    [InlineData("the project renamed")]
    [InlineData("the project's file")]
    [InlineData("the startup object")]
    [InlineData("the startup form")]
    [InlineData("its references")]
    [InlineData("another choice")]
    [InlineData("the launch registered again")]
    [InlineData("another startup project")]
    public void F5_s_state_asks_the_chosen_launch_again_when_what_it_is_told_of_the_project_changes(string change)
    {
        var (project, module) = ContributedAndChosen();
        // The first form added is the startup object.
        var form = new FormDefinition(project, FormComponentClass.Instance, "Form1");
        var second = new FormDefinition(project, FormComponentClass.Instance, "Form2");
        project.AddForm(form);
        project.AddForm(second);
        _runner.CanStartDefaultProject.Should().BeTrue();
        var requeried = 0;
        _runner.PropertyChanged += (_, e) => requeried += e.PropertyName == nameof(ProjectRunnerService.CanStartDefaultProject) ? 1 : 0;

        switch (change)
        {
            case "a module added": project.AddModule(new ModuleDefinition(project, "Accounts", ModuleKind.StandardModule)); break;
            case "a module deleted": project.DeleteModule(module); break;
            case "a module renamed": module.Name = "Main"; break;
            case "a module's file": module.AbsolutePath = Path.Join(Path.GetTempPath(), "Startup.bas"); break;
            case "a form added": project.AddForm(new FormDefinition(project, FormComponentClass.Instance, "Form3")); break;
            case "a form deleted": project.DeleteForm(second); break;
            case "a form renamed":
                // As a rename that doesn't go through the designer says it: automation's set_control_property.
                second.Components[0].SetProperty(VBProperties.NameProperty, "Totals");
                second.NotifyRootPropertiesChanged();
                break;
            case "a form's file": second.AbsolutePath = Path.Join(Path.GetTempPath(), "Form2.frm"); break;
            case "the project renamed": project.Name = "Accounts"; break;
            case "the project's file": project.AbsolutePath = Path.Join(Path.GetTempPath(), ".rdproj"); break;
            case "the startup object": project.StartsAtSubMain = true; break;
            case "the startup form": project.StartupForm = second; break;
            case "its references": project.SetReferences([new VbReference("", "", 0, "scrrun.dll", "Scripting")]); break;
            case "another choice":
                _launches.Register(_launches.Find(Key)!.Launch with { Title = "Other" }, "com.rdcore.hexide", "RDCore for HexIDE");
                _choices.Set(project, "com.rdcore.hexide/Other");
                break;
            case "the launch registered again": Reregister(); break;
            case "another startup project":
                var other = new ProjectDefinition(VBProjectType.EXE, "Other") { ContributedBy = "RDCore projects", Offers = ProjectOffers.Nothing };
                _choices.Set(other, Key);
                _projects.StartupProject.Returns(other);
                break;
        }
        _runner.CanStartDefaultProject.Should().BeTrue();

        _claimsAsked.Should().Be(2);
        requeried.Should().BeGreaterThan(0, "F5's state is read again when its answer is let go of");
    }

    [AvaloniaFact]
    public void An_answer_given_while_the_project_changed_is_not_kept()
    {
        // The change comes while the launch is being asked, as one from elsewhere would come between the question and its
        // answer; the answer is to a project that is no longer there.
        ProjectDefinition? ledger = null;
        var changed = false;
        (ledger, _) = ContributedAndChosen(() =>
        {
            if (!changed)
            {
                changed = true;
                ledger!.Name = "Accounts";
            }
            return true;
        });

        _runner.CanStartDefaultProject.Should().BeTrue();
        _runner.CanStartDefaultProject.Should().BeTrue();
        _runner.CanStartDefaultProject.Should().BeTrue();

        _claimsAsked.Should().Be(2, "the first answer was let go of, and the second one kept");
    }

    // What F5's state kept is let go of once it is no use, project and launch alike: a launch's delegates are its
    // add-in's, in a load context let go of with it. One that still held them would still watch the project, and read
    // F5's state again when it changed.
    [AvaloniaTheory]
    [InlineData("the choice cleared")]
    [InlineData("the launch taken out")]
    [InlineData("the project unloaded")]
    public void F5_s_state_lets_go_of_the_project_and_the_launch_once_it_has_no_use_for_its_answer(string change)
    {
        var (project, _) = ContributedAndChosen();
        _runner.CanStartDefaultProject.Should().BeTrue();

        // Each on its own: F5's state read again finds no choice; the launch is taken out, and nothing reads F5's state;
        // the project is unloaded, and the startup project is none.
        switch (change)
        {
            case "the choice cleared":
                _choices.Set(project, null);
                _runner.CanStartDefaultProject.Should().BeFalse();
                break;
            case "the launch taken out": _registrations.Dispose(); break;
            case "the project unloaded":
                _projects.StartupProject.Returns((ProjectDefinition?)null);
                _projects.ProjectUnloaded += Raise.Event<Action<ProjectDefinition>>(project);
                break;
        }
        var requeried = 0;
        _runner.PropertyChanged += (_, e) => requeried += e.PropertyName == nameof(ProjectRunnerService.CanStartDefaultProject) ? 1 : 0;

        project.Name = "Accounts";
        project.Modules[0].Name = "Main";

        requeried.Should().Be(0, "nothing of the project is watched any more");
        _claimsAsked.Should().Be(1);
    }

    // The launch taken out and contributed again: another registration, which may answer otherwise.
    private void Reregister()
    {
        var launch = _launches.Find(Key)!;
        _launches.Launches.Should().ContainSingle();
        _registrations.Dispose();
        _registrations = _launches.Register(launch.Launch, "com.rdcore.hexide", "RDCore for HexIDE");
    }

    [AvaloniaFact]
    public void Choosing_a_launch_or_its_coming_and_going_says_whether_F5_can_start()
    {
        var changed = new List<string?>();
        _runner.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        using (_launches.Register(new AddinDebugLaunch("RDCore") { Claims = _ => true, CreateConfigurationAsync = (_, _) => throw new NotSupportedException() },
            "com.rdcore.hexide", "RDCore for HexIDE"))
        {
            _choices.Set(_project, Key);
        }

        changed.Should().Equal(Enumerable.Repeat(nameof(ProjectRunnerService.CanStartDefaultProject), 3),
            "the launch came, was chosen and went");
    }
}
