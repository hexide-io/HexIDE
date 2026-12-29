using HexIDE.Runtime.Serialization;
using System.Linq;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using AwesomeAssertions.Execution;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Menus;
using HexIDE.IDE;
using HexIDE.Keymaps;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Printing;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Lsp;
using HexIDE.Tools.LanguageServers;
using HexIDE.Themes;
using HexIDE.Tests.Projects;
using HexIDE.Tools;
using HexIDE.Tools.ObjectBrowser;
using HexIDE.Tools.TranslationEditor;
using HexIDE.VisualDesigner;
using HexIDE.Conversations;
using HexIDE.Tools.ProtocolInspector;

namespace HexIDE.Tests.ViewModels;

public class MainViewViewModelTests : IDisposable
{
    private readonly IWindowManager _windowManager = Substitute.For<IWindowManager>();
    private readonly IProjectManager _projectManager = Substitute.For<IProjectManager>();
    private readonly IFocusedProjectUtil _focusedProjectUtil = Substitute.For<IFocusedProjectUtil>();
    private readonly IProjectService _projectService = Substitute.For<IProjectService>();
    private readonly IProjectRunnerService _runnerService = Substitute.For<IProjectRunnerService>();
    private readonly IEventBus _eventBus = Substitute.For<IEventBus>();
    private readonly IVb6ToolchainService _vb6Toolchain = Substitute.For<IVb6ToolchainService>();
    private readonly IRecentProjectsService _recentProjects = Substitute.For<IRecentProjectsService>();
    private readonly IFindReplaceService _findReplace = Substitute.For<IFindReplaceService>();
    private readonly ISettingsService _settingsService = Substitute.For<ISettingsService>();
    private readonly IStatusBarService _statusBarService = Substitute.For<IStatusBarService>();
    private readonly HexIDE.Runtime.Debugging.IDebugController _debugController = Substitute.For<HexIDE.Runtime.Debugging.IDebugController>();
    private readonly ILocalizationService _localization = Substitute.For<ILocalizationService>();
    private readonly IDeveloperModeService _developerMode = Substitute.For<IDeveloperModeService>();
    private readonly Action<string>? _writtenHandlersBefore = RunningProgram.WrittenHandlers;
    private readonly MainViewViewModel _sut;

    public MainViewViewModelTests()
    {
        _projectManager.LoadedProjects.Returns(new List<ProjectDefinition>());
        _settingsService.IsStandardToolbarVisible.Returns(true);
        _settingsService.ActiveLanguage.Returns("en");
        // The Basic provider registers a maker for VB6's projects (#5621); a test of what happens with none says so.
        _projectService.CanMake(Arg.Any<ProjectDefinition?>()).Returns(true);

        _sut = Build(_runnerService);
    }

    public void Dispose()
    {
        RunningProgram.WrittenHandlers = _writtenHandlersBefore;
        GC.SuppressFinalize(this);
    }

    [AvaloniaFact]
    public async Task File_print_uses_the_active_designer_and_disables_without_code_context()
    {
        var dock = Substitute.For<IDocumentDockService>();
        var shell = Build(_runnerService, dock);
        using var theme = MenuTheme();
        using var renderer = new MenuRenderer(shell, MainMenuDeclaration.Load().Where(item => item.Id == "file"));
        var menu = (MenuItem)renderer.Menu.Items[0]!;
        var print = menu.Items.OfType<MenuItem>().Single(item => item.Command == shell.PrintCommand);
        var setup = menu.Items.OfType<MenuItem>().Single(item => item.Command == shell.PrintSetupCommand);
        print.Command!.CanExecute(null).Should().BeFalse();
        setup.Command!.CanExecute(null).Should().BeTrue();

        var project = TestHelpers.CreateProject();
        project.Format = new StandInFormat();
        var form = TestHelpers.CreateForm(project);
        project.AddForm(form);
        using var designer = new FormEditViewModel(null!, _eventBus, _projectService, Substitute.For<IEditorService>(),
            _windowManager, _settingsService, _localization).Initialize(form);
        var changes = 0;
        print.Command.CanExecuteChanged += (_, _) => changes++;
        dock.ActiveDocument.Returns(designer);
        dock.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(dock,
            new PropertyChangedEventArgs(nameof(dock.ActiveDocument)));
        changes.Should().Be(1);
        print.Command.CanExecute(null).Should().BeTrue();
        _windowManager.ShowDialog(Arg.Any<PrintScopeViewModel>()).Returns(call =>
        {
            var scope = call.Arg<PrintScopeViewModel>();
            scope.CanSelect.Should().BeFalse();
            scope.CanPrintProject.Should().BeTrue();
            scope.UseModule.Should().BeTrue();
            return false;
        });

        print.Command.Execute(null);
        await shell.PrintCommand.ExecutionTask!;
        await _windowManager.Received(1).ShowDialog(Arg.Any<PrintScopeViewModel>());
    }

    [AvaloniaFact]
    public void A_designer_placement_refusal_appears_in_the_status_bar()
    {
        const string reason = "CommandButton can't go here: VB6 nests controls at most 24 levels below the form.";
        var events = new EventBus();
        var status = new StatusBarService(new LocalizationService());
        var shell = Build(_runnerService, placementEvents: events, statusBar: status);
        _windowManager.ClearReceivedCalls();

        try
        {
            events.Publish(new DesignerPlacementRefusedEvent(reason));

            shell.StatusBar.Message.Should().Be(reason);
            _windowManager.ReceivedCalls().Should().BeEmpty();
        }
        finally { status.ClearMessage(); }
    }

    [AvaloniaFact]
    public void Edit_menu_relocalizes_both_designer_steps_after_a_language_switch()
    {
        var dock = Substitute.For<IDocumentDockService>();
        var shell = Build(_runnerService, dock);
        var pack = new LocalizationService();
        var language = "en";
        _localization.GetString(Arg.Any<string>()).Returns(call => pack.GetStringFrom(language, call.Arg<string>()));
        var project = TestHelpers.CreateProject();
        project.Format = new StandInFormat();
        var form = new FormDefinition(project,
            [new ComponentInstance(FormComponentClass.Instance, "Form1"),
                new ComponentInstance(CommandButtonComponentClass.Instance, "Command1")], "");
        using var designer = new FormEditViewModel(null!, _eventBus, _projectService, Substitute.For<IEditorService>(),
            _windowManager, _settingsService, _localization).Initialize(form);
        dock.ActiveDocument.Returns(designer);
        dock.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(dock,
            new PropertyChangedEventArgs(nameof(dock.ActiveDocument)));
        var button = designer.Components.Single();
        designer.BeginDrag([button]);
        button.Left += 3;
        designer.EndDrag();
        designer.ToggleLockControls();
        designer.UndoStack.Undo();
        shell.UndoHeader.Should().Be("_Undo Move: Command1");
        shell.RedoHeader.Should().Be("_Redo Lock Controls");

        language = "de";
        _localization.LanguageChanged += Raise.Event<Action>();

        var move = string.Format(pack.GetStringFrom("de", "Str.Designer.Undo.MoveControl"), "Command1");
        var lockControls = pack.GetStringFrom("de", "Str.Designer.Undo.LockControls");
        using var assertions = new AssertionScope();
        shell.UndoHeader.Should().Be(string.Format(pack.GetStringFrom("de", "Str.Menu.Edit.UndoFormat"), move));
        shell.RedoHeader.Should().Be(string.Format(pack.GetStringFrom("de", "Str.Menu.Edit.RedoFormat"), lockControls));
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void Save_project_as_requires_a_project_that_offers_moving_its_file()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Contributed") { Offers = ProjectOffers.Nothing };
        _projectManager.LoadedProjects.Returns(new List<ProjectDefinition> { project });
        _sut.SaveProjectAsCommand.CanExecute(null).Should().BeFalse();
        using var requery = new RequeryProbe();
        project.Offers = ProjectOffers.Everything;
        _sut.SaveProjectAsCommand.CanExecute(null).Should().BeTrue();
        _projectManager.ProjectLoaded += Raise.Event<Action<ProjectDefinition>>(project);
        requery.ShouldHaveRefreshed();
        DebugCommand(_sut, "SaveProjectAs").CanExecute(null).Should().BeTrue();
        _projectManager.LoadedProjects.Returns(new List<ProjectDefinition>());
        _projectManager.ProjectUnloaded += Raise.Event<Action<ProjectDefinition>>(project);
        requery.ShouldHaveRefreshed();
        _sut.SaveProjectAsCommand.CanExecute(null).Should().BeFalse();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void LogFolderCommand_OpensTheDistributionDirectory()
    {
        var paths = new List<string>();
        var opener = Substitute.For<ILogFolderOpener>();
        opener.OpenAsync(Arg.Do<System.IO.DirectoryInfo>(directory => paths.Add(directory.FullName))).Returns(Task.FromResult(true));
        var sut = Build(_runnerService, logFolderOpener: opener);
        _windowManager.ClearReceivedCalls();
        sut.OpenLogFolderCommand.Execute(null);
        paths.Should().Equal(Distribution.LogsDirectory);
        _windowManager.ReceivedCalls().Should().BeEmpty();
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void LogFolderCommand_WhenOpeningFails_ShowsThePathWithoutRetrying()
    {
        var paths = new List<string>();
        _localization.GetString("Str.Help.LogFolder.OpenFailed").Returns("Cannot open log folder: {0}");
        var opener = Substitute.For<ILogFolderOpener>();
        opener.OpenAsync(Arg.Do<System.IO.DirectoryInfo>(directory => paths.Add(directory.FullName))).Returns(Task.FromResult(false));
        var sut = Build(_runnerService, logFolderOpener: opener);
        _windowManager.ClearReceivedCalls();
        sut.OpenLogFolderCommand.Execute(null);
        paths.Should().Equal(Distribution.LogsDirectory);
        _windowManager.ReceivedCalls().Should().ContainSingle().Which.GetArguments()[0]
            .Should().Be("Cannot open log folder: " + Distribution.LogsDirectory);
    }

    [Avalonia.Headless.XUnit.AvaloniaTheory]
    [InlineData("HexIDE", "About HexIDE")]
    [InlineData("Acme Probe", "About Acme Probe")]
    public void Mac_app_menu_uses_the_brand_and_the_existing_About_path(string name, string expected)
    {
        var app = new App();
        var localization = new LocalizationService(identity: new DistributionIdentity("probe", name));
        app.Resources["Str.Menu.MacApp.About"] = localization.GetStringFrom("en", "Str.Menu.MacApp.About");
        var desktop = new Avalonia.Controls.ApplicationLifetimes.ClassicDesktopStyleApplicationLifetime();
        app.ApplicationLifetime = desktop;
        app.ConfigureNativeMenu(true);
        var menu = NativeMenu.GetMenu(app);
        menu.Should().NotBeNull();
        var item = menu!.Items[0].Should().BeOfType<NativeMenuItem>().Subject;
        item.Header.Should().Be(expected);
        var window = new Window { DataContext = _sut };
        desktop.MainWindow = window;
        ((Avalonia.Controls.INativeMenuItemExporterEventsImplBridge)item).RaiseClicked();
        _windowManager.Received(1).ShowAbout(Arg.Any<AboutDialogOptions>());
        app.Resources["Str.Menu.MacApp.About"] = "À propos de " + name;
        item.Header.Should().Be("À propos de " + name);
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void Other_platforms_do_not_get_a_native_app_menu()
    {
        var app = new App();
        app.ConfigureNativeMenu(false);
        NativeMenu.GetMenu(app).Should().BeNull();
    }

    [AvaloniaFact]
    public void Mac_app_menu_puts_Settings_after_About_and_opens_Options()
    {
        var app = new App();
        app.Resources["Str.Menu.MacApp.About"] = "About HexIDE";
        app.Resources["Str.Menu.MacApp.Settings"] = new LocalizationService().GetStringFrom("en", "Str.Menu.MacApp.Settings");
        using var desktop = new Avalonia.Controls.ApplicationLifetimes.ClassicDesktopStyleApplicationLifetime();
        desktop.MainWindow = new Window { DataContext = _sut };
        app.ApplicationLifetime = desktop;
        app.ConfigureNativeMenu(true);

        var items = NativeMenu.GetMenu(app)!.Items.Cast<NativeMenuItem>().ToArray();
        items.Should().HaveCount(2);
        items.Select(item => item.Header).Should().Equal("About HexIDE", "Settings…");
        items[1].Gesture.Should().Be(new KeyGesture(Key.OemComma, KeyModifiers.Meta));
        ((INativeMenuItemExporterEventsImplBridge)items[1]).RaiseClicked();
        _windowManager.Received(1).ShowDialog(Arg.Is<IDialog>(dialog => dialog is OptionsViewModel));
    }

    [AvaloniaFact]
    public void Mac_app_menu_updates_the_gesture_on_Avalonias_Hide_Others_item()
    {
        var app = new App();
        app.ConfigureNativeMenu(true);
        var menu = NativeMenu.GetMenu(app)!;
        var hideOthers = new NativeMenuItem("Hide Others")
        {
            Gesture = new KeyGesture(Key.Q, KeyModifiers.Meta | KeyModifiers.Alt)
        };

        // The native exporter appends this item to the existing app menu during setup.
        menu.Add(hideOthers);

        menu.Items.Last().Should().BeSameAs(hideOthers);
        hideOthers.Gesture.Should().Be(new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt));
    }

    [AvaloniaTheory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void Main_menu_places_app_commands_by_platform(bool isMacOS, bool hasRecentProjects, bool hasReferences)
    {
        if (hasRecentProjects)
            _sut.RecentProjects.Add(new RecentProjectItemViewModel("Project1", Substitute.For<System.Windows.Input.ICommand>()));
        _sut.Profile.IsToolsReferencesVisible.Returns(hasReferences);
        var original = Static.IsNotMacOS;
        try
        {
            Static.IsNotMacOS = !isMacOS;
            using var theme = MenuTheme();
            using var renderer = new MenuRenderer(_sut);
            var menus = MainMenuDeclaration.Load().ToArray();
            var appCommands = new[]
            {
                ("file", ApplicationCommands.ExitCommand),
                ("tools", ApplicationCommands.OpenOptionsCommand),
                ("help", ApplicationCommands.AboutCommand)
            };

            foreach (var (id, command) in appCommands)
            {
                var menu = (MenuItem)renderer.Menu.Items[Array.FindIndex(menus, item => item.Id == id)]!;
                var visible = menu.Items.OfType<Control>().Where(item => item.IsVisible).ToArray();
                visible.OfType<MenuItem>().Any(item => ReferenceEquals(item.Command, command)).Should().Be(!isMacOS);
                if (isMacOS)
                {
                    visible[0].Should().NotBeOfType<Separator>();
                    visible[^1].Should().NotBeOfType<Separator>();
                    visible.Zip(visible.Skip(1)).Should().NotContain(pair => pair.First is Separator && pair.Second is Separator);
                }
            }
        }
        finally
        {
            Static.IsNotMacOS = original;
        }
    }

    private static System.IDisposable MenuTheme()
    {
        var theme = new Avalonia.Themes.Simple.SimpleTheme();
        Avalonia.Application.Current!.Styles.Add(theme);
        return R3.Disposable.Create(() => Avalonia.Application.Current!.Styles.Remove(theme));
    }

    private static System.IDisposable ShowMenu(MainView view)
    {
        var window = new Avalonia.Controls.Window { Content = view };
        window.Show();
        var item = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.MenuItem>(view, "RemoveProjectMemberMenuItem")!;
        ((Avalonia.Controls.MenuItem)item.Parent!).IsSubMenuOpen = true;
        return R3.Disposable.Create(window.Close);
    }

    private ProjectService RemovalService(bool cancel = false)
    {
        _windowManager.ShowDialog(Arg.Any<IDialog>()).Returns(ci =>
        {
            if (ci.Arg<IDialog>() is HexIDE.Forms.ViewModels.SaveChangesViewModel prompt)
            {
                prompt.No();
                return Task.FromResult(!cancel);
            }
            return Task.FromResult(true);
        });
        return new ProjectService(() => throw new System.InvalidOperationException(), _windowManager,
            _eventBus, _projectManager, _recentProjects, Substitute.For<IReferenceLibraryService>(),
            Substitute.For<HexIDE.Sidecar.IUserSidecarService>(), new FileBaselineStore(), _localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
    }

    // F8 stops at the program's first line a moment after it said what it starts, and the bar was cleared then (#8927).
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    public void The_notice_of_a_start_is_still_there_when_the_program_stops_at_once(int stops)
    {
        var debug = Substitute.For<HexIDE.Runtime.Debugging.IDebugController>();
        var status = new StatusBarService(_localization);
        var sut = Build(_runnerService, debug: debug, statusBar: status);
        _runnerService.IsRunning.Returns(true);
        void Runs()
        {
            debug.State.Returns(HexIDE.Runtime.Debugging.DebugState.Running);
            debug.Continued += Raise.Event<Action>();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
        void Stops()
        {
            debug.State.Returns(HexIDE.Runtime.Debugging.DebugState.Paused);
            debug.Stopped += Raise.Event<Action<HexIDE.Runtime.Debugging.StoppedInfo>>(new HexIDE.Runtime.Debugging.StoppedInfo(
                HexIDE.Runtime.Debugging.StopReason.Step, "Module1", 3));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
        var idle = status.Message;
        try
        {
            Runs();
            var running = status.Message;
            status.SetTemporaryMessage("started here instead", TimeSpan.FromMinutes(5));
            for (var i = 0; i < stops; i++) Stops();
            status.Message.Should().Be("started here instead");

            Runs();
            status.Message.Should().Be(running).And.NotBe(idle);
            Stops();
            status.Message.Should().Be(idle);
        }
        finally { status.ClearMessage(); }
        GC.KeepAlive(sut);
    }

    [AvaloniaFact]
    public void Failed_breakpoint_condition_is_visible_in_the_status_bar_until_continue()
    {
        var debug = Substitute.For<HexIDE.Runtime.Debugging.IDebugController>();
        var sut = Build(_runnerService, debug: debug);
        _localization.GetString("Str.Debug.Conditions.EvaluationFailed").Returns("Condition {0} at {1}:{2} failed: {3}");
        var stop = new HexIDE.Runtime.Debugging.StoppedInfo(
            HexIDE.Runtime.Debugging.StopReason.Breakpoint, "Module1", 7, "x >", "Syntax error");
        debug.State.Returns(HexIDE.Runtime.Debugging.DebugState.Paused);
        debug.CurrentStop.Returns(stop);
        debug.Stopped += Raise.Event<Action<HexIDE.Runtime.Debugging.StoppedInfo>>(stop);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        _statusBarService.Received().SetImmediateMessage("Condition x > at Module1:7 failed: Syntax error");
        _statusBarService.ClearReceivedCalls();
        debug.State.Returns(HexIDE.Runtime.Debugging.DebugState.Running);
        debug.CurrentStop.Returns((HexIDE.Runtime.Debugging.StoppedInfo?)null);
        debug.Continued += Raise.Event<Action>();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        _statusBarService.Received().ClearMessage();
        GC.KeepAlive(sut);
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task NewProject_ChoosesBeforeUnloading(bool chooseTemplate, bool cancelSave)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Original");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Public Sub Edited()\r\nEnd Sub\r\n");
        project.AddModule(module);
        var loaded = new List<ProjectDefinition> { project };
        _projectManager.LoadedProjects.Returns(loaded);
        _projectManager.When(m => m.UnloadAllProjects()).Do(_ => loaded.Clear());
        var profile = Substitute.For<IProfileService>();
        profile.AvailableProjectTypes.Returns(new[] { Vb6ProjectType.StandardExe });
        _recentProjects.GetRecent().Returns(new List<string>());
        var dialogs = new List<string>();
        _windowManager.ShowDialog(Arg.Any<IDialog>()).Returns(ci =>
        {
            loaded.Should().ContainSingle().Which.Should().BeSameAs(project);
            if (ci.Arg<IDialog>() is HexIDE.Forms.ViewModels.NewProjectViewModel)
            {
                dialogs.Add("template");
                return Task.FromResult(chooseTemplate);
            }
            dialogs.Add("save");
            ((HexIDE.Forms.ViewModels.SaveChangesViewModel)ci.Arg<IDialog>()).No();
            return Task.FromResult(!cancelSave);
        });
        var service = new ProjectService(            () => new HexIDE.Forms.ViewModels.NewProjectViewModel(_windowManager, _recentProjects,
                _settingsService, profile, _localization),
            _windowManager, _eventBus, _projectManager, _recentProjects,
            Substitute.For<IReferenceLibraryService>(), Substitute.For<HexIDE.Sidecar.IUserSidecarService>(),
            new FileBaselineStore(), _localization, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
        var shell = Build(_runnerService, projects: service);

        Func<Task> create = shell.NewProject;
        if (chooseTemplate && cancelSave)
            await create.Should().ThrowAsync<OperationCanceledException>();
        else
            await create();

        dialogs.Should().Equal(chooseTemplate ? new[] { "template", "save" } : new[] { "template" });
        if (!chooseTemplate || cancelSave)
        {
            loaded.Should().ContainSingle().Which.Should().BeSameAs(project);
            module.Should().BeSameAs(project.Modules.Single());
            module.Code.Should().Contain("Edited");
            _projectManager.DidNotReceive().NewProject(Arg.Any<HexIDE.Addins.IAddinProjectTemplate>(), Arg.Any<string>(), Arg.Any<Action<ProjectDefinition>>(),
                Arg.Any<IProjectFileFormat?>());
        }
        else
        {
            loaded.Should().BeEmpty();
            _projectManager.Received(1).NewProject(Vb6ProjectType.StandardExe, "Project1", Arg.Any<Action<ProjectDefinition>>(),
                Arg.Is<IProjectFileFormat?>(format => format is Vb6ProjectFileFormat));
        }
    }

    [AvaloniaFact]
    public void GivenReferencesOpenInTheImmediateWindowGroup()
    {
        var references = new FindReferencesToolViewModel(Substitute.For<ILspClient>(),
            Substitute.For<IEditorService>(), _projectManager,
            Substitute.For<IDocumentDockService>(), _localization);
        var shell = Build(_runnerService, references: references);
        references.ShowLocations([]);
        references.Owner.Should().NotBeNull();
        references.Owner.Should().BeSameAs(shell.Immediate.Owner);
        var group = (Dock.Model.Controls.IToolDock)references.Owner!;
        group.Alignment.Should().Be(Dock.Model.Core.Alignment.Bottom);
        group.ActiveDockable.Should().BeSameAs(references);
    }

    [AvaloniaFact]
    public async Task CallHierarchyRerunsReuseTheImmediateGroupPane()
    {
        var client = Substitute.For<ILspClient>();
        client.FindCallHierarchyAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Position>(), Arg.Any<CancellationToken>())
            .Returns(new CallHierarchyResult([], []));
        var pane = new CallHierarchyToolViewModel(client, Substitute.For<IEditorService>(), _localization);
        var shell = Build(_runnerService, hierarchy: pane);
        await pane.SearchAsync("untitled:P/Module1.bas", new(0, 0), TestContext.Current.CancellationToken);
        var group = (Dock.Model.Controls.IToolDock)pane.Owner!;
        pane.Owner.Should().BeSameAs(shell.Immediate.Owner);
        group.Alignment.Should().Be(Dock.Model.Core.Alignment.Bottom);
        await pane.SearchAsync("untitled:P/Module1.bas", new(1, 0), TestContext.Current.CancellationToken);
        pane.Owner.Should().BeSameAs(group);
        group.VisibleDockables!.Count(d => ReferenceEquals(d, pane)).Should().Be(1);
        group.ActiveDockable.Should().BeSameAs(pane);
    }

    [AvaloniaFact]
    public async Task TypeHierarchyRerunsReuseTheImmediateGroupPane()
    {
        var client = Substitute.For<ILspClient>();
        client.FindTypeHierarchyAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Position>(), Arg.Any<CancellationToken>())
            .Returns(new TypeHierarchyResult([], []));
        var pane = new TypeHierarchyToolViewModel(client, Substitute.For<IEditorService>(), _localization);
        var shell = Build(_runnerService, typeHierarchy: pane);
        await pane.SearchAsync("untitled:P/Module1.bas", new(0, 0), TestContext.Current.CancellationToken);
        var group = (Dock.Model.Controls.IToolDock)pane.Owner!;
        pane.Owner.Should().BeSameAs(shell.Immediate.Owner);
        group.Alignment.Should().Be(Dock.Model.Core.Alignment.Bottom);
        await pane.SearchAsync("untitled:P/Module1.bas", new(1, 0), TestContext.Current.CancellationToken);
        pane.Owner.Should().BeSameAs(group);
        group.VisibleDockables!.Count(d => ReferenceEquals(d, pane)).Should().Be(1);
        group.ActiveDockable.Should().BeSameAs(pane);
    }

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData(ModuleKind.StandardModule)]
    [InlineData(ModuleKind.ClassModule)]
    [InlineData(ModuleKind.UserControl)]
    [InlineData(ModuleKind.PropertyPage)]
    public void ProjectRemoveMenu_RemovesTheNamedSelection(ModuleKind? kind)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var document = kind is { } moduleKind
            ? DocumentIdentity.For(new ModuleDefinition(project, "Member1", moduleKind))
            : DocumentIdentity.For(new FormDefinition(project, HexIDE.Runtime.Components.FormComponentClass.Instance, "Member1"));
        if (document.Module is { } module) project.AddModule(module);
        else project.AddForm(document.Form!);
        _projectManager.LoadedProjects.Returns(new List<ProjectDefinition> { project });
        var root = Build(_runnerService, projects: RemovalService());
        var tree = root.ProjectExplorer.LoadedProjects.Single();
        root.ProjectExplorer.SelectedItem = tree.Elements.OfType<IProjectFileNode>().Single();
        _localization.GetString("Str.Menu.Project.RemoveFormFormat").Returns("Remove {0}");
        using var theme = MenuTheme();
        var view = new MainView { DataContext = root };
        using var window = ShowMenu(view);
        var item = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.MenuItem>(view, "RemoveProjectMemberMenuItem")!;

        item.Should().NotBeNull();
        item.Header.Should().Be("Remove Member1");
        item.IsEffectivelyEnabled.Should().BeTrue();
        item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));

        DocumentLookup.DocumentsOf(project).Should().BeEmpty();
        item.IsEffectivelyEnabled.Should().BeFalse();
        _windowManager.Received(1).ShowDialog(Arg.Is<IDialog>(d => d is HexIDE.Forms.ViewModels.SaveChangesViewModel));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProjectRemoveMenu_UsesFocusedMemberAndRetainsItOnCancellation(bool cancel)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        project.AddModule(module);
        var dock = Substitute.For<IDocumentDockService>();
        var editor = Substitute.For<HexIDE.Forms.ViewModels.BaseEditorWindowViewModel>();
        editor.OpenDocument.Returns(DocumentIdentity.For(module));
        dock.ActiveDocument.Returns(editor);
        var root = Build(_runnerService, dock, projects: RemovalService(cancel));
        _localization.GetString("Str.Menu.Project.RemoveFormFormat").Returns("Remove {0}");
        using var theme = MenuTheme();
        var view = new MainView { DataContext = root };
        using var window = ShowMenu(view);
        var item = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.MenuItem>(view, "RemoveProjectMemberMenuItem")!;
        item.Header.Should().Be("Remove Module1");
        item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));

        _windowManager.Received(1).ShowDialog(Arg.Is<IDialog>(d => d is HexIDE.Forms.ViewModels.SaveChangesViewModel));
        project.Modules.Contains(module).Should().Be(cancel);
    }

    [AvaloniaFact]
    public void ProjectRemoveMenu_DisabledWithoutAMember()
    {
        using var theme = MenuTheme();
        var view = new MainView { DataContext = _sut };
        using var window = ShowMenu(view);
        var item = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.MenuItem>(view, "RemoveProjectMemberMenuItem")!;
        item.Should().NotBeNull();
        item.IsEffectivelyEnabled.Should().BeFalse();
    }

    [AvaloniaFact]
    public void OpenAddInManager_OpensOptionsAtAddIns()
    {
        _sut.OpenAddInManager();

        _windowManager.Received(1).ShowDialog(Arg.Is<HexIDE.Forms.ViewModels.OptionsViewModel>(
            vm => vm.SelectedNode != null && vm.SelectedNode.Key == "Str.Options.Node.AddIns"));
    }

    [AvaloniaFact]
    public void Options_for_an_add_in_that_has_no_page_opens_at_AddIns()
    {
        _sut.OpenAddInOptions("not there");

        _windowManager.Received(1).ShowDialog(Arg.Is<HexIDE.Forms.ViewModels.OptionsViewModel>(
            vm => vm.SelectedNode != null && vm.SelectedNode.Key == "Str.Options.Node.AddIns"));
    }

    /// <summary>
    /// The view model over the given runner. A substitute serves most tests; a real runner lets a test start
    /// where F5 does and end at what the user is shown.
    /// </summary>
    private MainViewViewModel Build(IProjectRunnerService runner, IDocumentDockService? dock = null,
        HexIDE.Debugging.IBreakpointService? breakpoints = null, IProjectService? projects = null,
        HexIDE.Recovery.IRecoveryOffers? recoveryOffers = null,
        HexIDE.Debugging.ExternalDebugService? external = null, IEditorService? editor = null,
        FindReferencesToolViewModel? references = null, CallHierarchyToolViewModel? hierarchy = null,
        IWindowStateService? windowState = null, AddinToolWindowService? tools = null,
        HexIDE.Runtime.Debugging.IDebugController? debug = null, IFocusedProjectUtil? focus = null,
        ILogFolderOpener? logFolderOpener = null, TypeHierarchyToolViewModel? typeHierarchy = null,
        IEventBus? placementEvents = null, IStatusBarService? statusBar = null, ContributedProjects? buildTypes = null)
    {
        projects ??= _projectService;
        var mockDocDock = dock ?? Substitute.For<IDocumentDockService>();
        var loc = _localization;
        loc.GetString("Str.MainWindow.NoProjectTitle").Returns("HexIDE [design]");
        loc.GetString("Str.MainWindow.DesignTag").Returns("[design]");
        loc.GetString("Str.MainWindow.RunTag").Returns("[run]");
        loc.GetString("Str.MainWindow.BreakTag").Returns("[break]");
        loc.GetString("Str.StatusBar.Running").Returns("Running…");
        loc.ActiveLanguage.Returns("en");

        // ToolBoxToolViewModel loads Avalonia bitmaps in its constructor;
        // bypass with an uninitialized instance since tests never touch it.
        var toolBox = (ToolBoxToolViewModel)RuntimeHelpers.GetUninitializedObject(typeof(ToolBoxToolViewModel));

        var properties = new PropertiesToolViewModel(mockDocDock, _eventBus, _windowManager, loc);
        var immediate = new ImmediateToolViewModel(loc, Substitute.For<HexIDE.Runtime.Debugging.IDebugController>());
        var formLayout = new FormLayoutToolViewModel(mockDocDock, _eventBus, loc);
        var locals = new LocalsToolViewModel(loc, Substitute.For<HexIDE.Runtime.Debugging.IDebugController>());
        var watches = new WatchesToolViewModel(loc, new HexIDE.Debugging.WatchService(), Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(), Substitute.For<HexIDE.IDE.IWindowManager>());
        var callStack = new CallStackToolViewModel(loc, Substitute.For<HexIDE.Runtime.Debugging.IDebugController>());
        var editorService = editor ?? Substitute.For<IEditorService>();
        var projectExplorer = new ProjectToolViewModel(new HexIDE.Debugging.RunScope(), _projectManager, _eventBus, projects, editorService, loc);
        var colorPalette = new ColorPaletteToolViewModel(mockDocDock, loc);
        var objectBrowser = new ObjectBrowserToolViewModel(_projectManager, Substitute.For<ILspClient>(), editorService, Substitute.For<IComponentRegistry>(), Substitute.For<ITypeLibraryService>(), Substitute.For<IFocusedProjectUtil>(), loc,
            Substitute.For<ILanguageConnectionRegistry>());
        var translationEditor = new TranslationEditorViewModel(loc, Substitute.For<IUserTranslationsService>(), _windowManager);
        var windowStateService = windowState ?? Substitute.For<IWindowStateService>();

        // A registry with nothing attached: the view model reads Connections and
        // ConfigurationProblems in its constructor.
        var lsRegistry = Substitute.For<ILanguageConnectionRegistry>();
        lsRegistry.Connections.Returns([]);
        lsRegistry.ConfigurationProblems.Returns([]);
        lsRegistry.Diagnostics.Returns([]);
        var languageServers = new LanguageServersToolViewModel(
            lsRegistry, loc, new ConversationLog(), Substitute.For<IEventBus>(),
            new HexIDE.Redaction.Pseudonymiser());
        var protocolInspector = new ProtocolInspectorToolViewModel(
            new ConversationLog(), loc, new HexIDE.Redaction.Pseudonymiser(), Substitute.For<IWindowManager>());

        var dockFactory = new MainViewViewModel.DockFactory(
            toolBox, projectExplorer, properties, formLayout,
            immediate, locals, watches, callStack, colorPalette, objectBrowser, translationEditor,
            languageServers,
            protocolInspector,
            windowStateService, new DockFactoryReference(), new HexIDE.Tools.OutlineToolViewModel(
                Substitute.For<HexIDE.Localization.ILocalizationService>(), Substitute.For<IDocumentDockService>()), loc);

        var languageSwitch = Substitute.For<ILanguageSwitchService>();
        languageSwitch.ActiveLanguage.Returns("en");
        languageSwitch.AvailableLanguages.Returns([new LanguageInfo("en", "English", "ltr")]);
        languageSwitch.RegionsFor(Arg.Any<string>()).Returns([]);

        if (buildTypes is null)
        {
            buildTypes = new ContributedProjects();
            var toolchain = Substitute.For<IProjectToolchain>();
            toolchain.Id.Returns("test-maker");
            toolchain.CaptionKey.Returns("Str.MakeProject.TestToolchain");
            var owner = TestMakers.BasicProvider;
            buildTypes.Toolchains.Register(toolchain, Vb6ProjectType.Id, owner, owner.Id);
        }
        var makeChoices = new MakeChoiceStore(new HexIDE.Debugging.ProjectRunRecords());
        var makes = new ProjectToolchainMakes(buildTypes, makeChoices, projects, _vb6Toolchain, _windowManager, loc);
        var makeWith = new MakeWithMenuViewModel(makes, makeChoices, focus ?? _focusedProjectUtil, loc);

        return new MainViewViewModel(
            _windowManager,
            toolBox,
            properties,
            immediate,
            formLayout,
            locals,
            watches,
            callStack,
            projectExplorer,
            colorPalette,
            objectBrowser,
            translationEditor,
            languageServers,
            protocolInspector,
            new HexIDE.Tools.Diagnostics.DiagnosticsToolViewModel(lsRegistry, Substitute.For<HexIDE.Lsp.ILspClient>(),
                mockDocDock, editorService, loc),
            _projectManager,
            focus ?? _focusedProjectUtil,
            projects,
            editorService,
            mockDocDock,
            dockFactory,
            runner,
            placementEvents ?? _eventBus,
            _recentProjects,
            _findReplace,
            _settingsService,
            Substitute.For<IThemeService>(),
            Substitute.For<IKeymapService>(),
            languageSwitch,
            loc,
            Substitute.For<IAddinRegistry>(),
            new AddinOptionsService(),
            _developerMode,
            statusBar ?? _statusBarService,
            Substitute.For<IProfileService>(),
            new AddinMenuService(),
            new AddinCommandService(),
            tools ?? new AddinToolWindowService(),
            windowStateService,
            breakpoints ?? Substitute.For<HexIDE.Debugging.IBreakpointService>(),
            debug ?? _debugController,
            new RecentEditsToolViewModel(new RecentEditHistory(_eventBus), () => editorService, loc),
            logFolderOpener: logFolderOpener, recoveryOffers: recoveryOffers, externalDebugger: external, findReferences: references, callHierarchy: hierarchy, typeHierarchy: typeHierarchy,
            runWith: null, makeWith: makeWith, toolchainMakes: makes, projectTemplates: new AddinProjectTemplateService(),
            printedDocuments: new HexIDE.Printing.PrintedDocumentsViewModel(loc, statusBar ?? _statusBarService, _settingsService));
    }

    private sealed class RequeryProbe : IDisposable
    {
        private int count;
        public RequeryProbe()
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Avalonia.Labs.Input.CommandManager.RequerySuggested += OnRequery;
        }
        private void OnRequery(object? sender, EventArgs e) => count++;
        public void ShouldHaveRefreshed()
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            count.Should().BeGreaterThan(0, "routed menus and toolbar buttons need an explicit requery");
            count = 0;
        }
        public void Dispose() => Avalonia.Labs.Input.CommandManager.RequerySuggested -= OnRequery;
    }

    private static System.Windows.Input.ICommand DebugCommand(MainViewViewModel sut, string name)
    {
        var directory = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "IDE", "HexIDE", "MainView.axaml")))
            directory = directory.Parent;
        directory.Should().NotBeNull();
        var view = System.Xml.Linq.XDocument.Load(System.IO.Path.Combine(directory!.FullName, "IDE", "HexIDE", "MainView.axaml"));
        view.Descendants().Single(e => e.Name.LocalName == "CommandBinding"
                && (string?)e.Attribute("Command") == "{x:Static vb:ApplicationCommands." + name + "Command}")
            .Attribute("ExecutingCommand")!.Value.Should().Be("{CompiledBinding " + name + "Command}");
        var property = typeof(MainViewViewModel).GetProperty(name + "Command");
        property.Should().NotBeNull("the routed binding needs a command with a predicate");
        return (System.Windows.Input.ICommand)property!.GetValue(sut)!;
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("ToggleBreakpoint")]
    [InlineData("RunToCursor")]
    [InlineData("SetNextStatement")]
    public void Code_debug_commands_follow_the_active_document(string name)
    {
        var dock = Substitute.For<IDocumentDockService>();
        var debug = Substitute.For<HexIDE.Runtime.Debugging.IDebugController>();
        debug.CurrentStop.Returns(new HexIDE.Runtime.Debugging.StoppedInfo(
            HexIDE.Runtime.Debugging.StopReason.Breakpoint, "Module1", 5));
        var sut = Build(_runnerService, dock, debug: debug);
        var command = DebugCommand(sut, name);
        command.CanExecute(null).Should().BeFalse();
        using var code = CodeWindow(new ProjectDefinition(VBProjectType.EXE, "P"), "Module1",
            new HexIDE.Debugging.BreakpointService());
        using var requery = new RequeryProbe();
        var changes = 0;
        command.CanExecuteChanged += (_, _) => changes++;
        dock.ActiveDocument.Returns(code);
        dock.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(dock, new PropertyChangedEventArgs(nameof(dock.ActiveDocument)));
        command.CanExecute(null).Should().BeTrue();
        changes.Should().BeGreaterThan(0);
        requery.ShouldHaveRefreshed();
        changes = 0;
        var otherDocument = Substitute.For<HexIDE.Forms.ViewModels.BaseEditorWindowViewModel>();
        dock.ActiveDocument.Returns(otherDocument);
        dock.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(dock, new PropertyChangedEventArgs(nameof(dock.ActiveDocument)));
        command.CanExecute(null).Should().BeFalse();
        changes.Should().BeGreaterThan(0);
        requery.ShouldHaveRefreshed();
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("ShowNextStatement")]
    [InlineData("SetNextStatement")]
    public void Next_statement_commands_follow_stop_and_continue_notifications(string name)
    {
        var debug = Substitute.For<HexIDE.Runtime.Debugging.IDebugController>();
        var dock = Substitute.For<IDocumentDockService>();
        using var code = CodeWindow(new ProjectDefinition(VBProjectType.EXE, "P"), "Module1",
            new HexIDE.Debugging.BreakpointService());
        dock.ActiveDocument.Returns(code);
        var sut = Build(_runnerService, dock, debug: debug);
        var command = DebugCommand(sut, name);
        command.CanExecute(null).Should().BeFalse();
        using var requery = new RequeryProbe();
        var changes = 0;
        command.CanExecuteChanged += (_, _) => changes++;
        var stop = new HexIDE.Runtime.Debugging.StoppedInfo(HexIDE.Runtime.Debugging.StopReason.Breakpoint, "Module1", 5);
        debug.CurrentStop.Returns(stop);
        debug.Stopped += Raise.Event<Action<HexIDE.Runtime.Debugging.StoppedInfo>>(stop);
        command.CanExecute(null).Should().BeTrue();
        changes.Should().BeGreaterThan(0);
        requery.ShouldHaveRefreshed();
        changes = 0;
        debug.CurrentStop.Returns((HexIDE.Runtime.Debugging.StoppedInfo?)null);
        debug.Continued += Raise.Event<Action>();
        command.CanExecute(null).Should().BeFalse();
        changes.Should().BeGreaterThan(0);
        requery.ShouldHaveRefreshed();
    }

    [AvaloniaFact]
    public void Edit_watch_follows_selection_and_row_rebuild_without_focus_changes()
    {
        var command = DebugCommand(_sut, "EditWatch");
        command.CanExecute(null).Should().BeFalse();
        _sut.Watches.Service.Add(new HexIDE.Debugging.WatchExpression("x", HexIDE.Debugging.WatchType.Expression, "Module1.Main"));
        using var requery = new RequeryProbe();
        var changes = 0;
        command.CanExecuteChanged += (_, _) => changes++;
        _sut.Watches.SelectedItem = _sut.Watches.Rows[0];
        command.CanExecute(null).Should().BeTrue();
        changes.Should().BeGreaterThan(0);
        requery.ShouldHaveRefreshed();
        changes = 0;
        _sut.Watches.Service.Remove(_sut.Watches.Rows[0].Watch);
        command.CanExecute(null).Should().BeFalse();
        changes.Should().BeGreaterThan(0);
        requery.ShouldHaveRefreshed();
    }

    [AvaloniaTheory]
    [InlineData("goto-refuse", "goto")]
    [InlineData("resume-refusal", "next")]
    public async Task Refused_external_move_keeps_caret_scroll_and_inspection(string mode, string command)
    {
        var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hexide-reveal-" + Guid.NewGuid());
        System.IO.Directory.CreateDirectory(directory);
        await using var log = new ConversationLog();
        var external = new HexIDE.Debugging.ExternalDebugService(log);
        using var theme = MenuTheme();
        var editorTheme = new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://AvaloniaEdit/"))
        {
            Source = new Uri("avares://AvaloniaEdit/Themes/Simple/AvaloniaEdit.xaml"),
        };
        Avalonia.Application.Current!.Styles.Add(editorTheme);
        var editor = new AvaloniaEdit.TextEditor { Text = string.Join("\n", Enumerable.Repeat("Debug.Print 1", 200)) };
        var window = new Avalonia.Controls.Window { Width = 400, Height = 200, Content = editor };
        var navigation = Substitute.For<IEditorService>();
        navigation.NavigateTo(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<int>()).Returns(call =>
        {
            editor.TextArea.Caret.Line = call.ArgAt<int>(1);
            editor.ScrollToLine(call.ArgAt<int>(1));
            return true;
        });
        var sut = Build(_runnerService, external: external, editor: navigation);
        window.Show();
        var executable = System.IO.Path.GetFullPath("../../../dotnet" + (OperatingSystem.IsWindows() ? ".exe" : ""),
            System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory());
        var file = System.IO.Path.Combine(directory, "launch.json");
        await System.IO.File.WriteAllTextAsync(file, System.Text.Json.JsonSerializer.Serialize(new
        {
            executable, arguments = new[] { typeof(HexIDE.Dap.TestAdapter.Program).Assembly.Location, mode },
            adapterId = "fixture", launch = new { },
        }));
        var run = external.StartUnaskedAsync(file);
        async Task Until(Func<bool> done)
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (!done())
            {
                DateTime.UtcNow.Should().BeBefore(deadline);
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
        }
        try
        {
            await Until(() => external.CanEvaluate && external.Variables.Count == 1);
            navigation.Received().NavigateTo(Arg.Any<string>(), 6, 1);
            editor.TextArea.Caret.Line = 100;
            editor.ScrollToLine(100);
            window.UpdateLayout();
            var caret = editor.CaretOffset;
            var scroll = editor.VerticalOffset;
            scroll.Should().BeGreaterThan(0);
            var frames = external.Frames;
            var variables = external.Variables;
            var location = external.CurrentLocation;
            var stop = external.Stop;
            navigation.ClearReceivedCalls();

            if (command == "goto") await external.SetNextStatementAsync(new Uri(System.IO.Path.Combine(directory, "Module1.bas")).AbsoluteUri, 100);
            else await external.CommandAsync(command);
            await Until(() => external.CanEvaluate && external.Stop != stop);

            editor.CaretOffset.Should().Be(caret);
            editor.VerticalOffset.Should().Be(scroll);
            navigation.DidNotReceive().NavigateTo(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<int>());
            external.Frames.Should().BeSameAs(frames);
            external.Variables.Should().BeSameAs(variables);
            external.CurrentLocation.Should().Be(location);
            GC.KeepAlive(sut);
        }
        finally
        {
            window.Close();
            Avalonia.Application.Current!.Styles.Remove(editorTheme);
            await external.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            System.IO.Directory.Delete(directory, true);
        }
    }


    [AvaloniaFact]
    public async Task NamedLayouts_SaveSwitchRenameDelete_UseCurrentPanelArrangement()
    {
        _windowManager.InputBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string>())
            .Returns(Task.FromResult<string?>("Coding"), Task.FromResult<string?>("Review"));
        _sut.OpenImmediateTool();
        await _sut.SaveNamedLayoutAsync();
        _sut.FullEditorLayout();
        _sut.GetToolWindows().Should().OnlyContain(t => !t.Visible);
        _sut.NamedLayouts.Get("Coding")!.Tools.Single(t => t.Key == "immediate").Open.Should().BeTrue();
        _sut.SwitchNamedLayout("Coding");
        _sut.GetToolWindows().Single(t => t.Name == "Immediate").Visible.Should().BeTrue();
        await _sut.RenameNamedLayoutAsync("Coding");
        await _sut.SaveNamedLayoutAsync(); // the name returned is already present: do not overwrite
        _sut.NamedLayouts.Names.Should().Equal("Review");
        _sut.NamedLayouts.Get("Review")!.Tools.Single(t => t.Key == "immediate").Open.Should().BeTrue();
        await _sut.DeleteNamedLayoutAsync("Review");
        _sut.NamedLayouts.Names.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void NamedLayouts_WindowMenu_ListsEverySavedLayoutWithManagementCommands()
    {
        using var theme = MenuTheme();
        _sut.NamedLayouts.Save("Coding", LayoutManifest.FullEditor);
        _sut.NamedLayouts.Save("Design", LayoutManifest.Default);
        var view = new MainView { DataContext = _sut };
        var menu = view.FindControl<Avalonia.Controls.MenuItem>("PanelLayoutsMenuItem");
        menu.Should().NotBeNull();
        var window = new Avalonia.Controls.Window { Content = view };
        window.Resources["Str.Layout.Save"] = "Save Layout…";
        window.Resources["Str.Layout.Layouts"] = "Panel Layouts";
        window.Resources["Str.Layout.Rename"] = "Rename";
        window.Resources["Str.Layout.Delete"] = "Delete";
        try
        {
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            ((Avalonia.Controls.MenuItem)menu!.Parent!).Open();
            HexIDE.Automation.UiAutomationDriver.Interact(menu, "expand", null).Success.Should().BeTrue();
            menu.IsSubMenuOpen.Should().BeTrue();
            Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(menu)!.GetName().Should().Be("Panel Layouts");
            menu.Items.Cast<Avalonia.Controls.MenuItem>().Should().Contain(i => Equals(i.Header, "Save Layout…"));
            menu.Items.Should().HaveCount(4);
            foreach (var entry in menu.Items.Skip(2).Cast<Avalonia.Controls.MenuItem>())
            {
                entry.Items.Should().HaveCount(3);
                entry.Items.Cast<Avalonia.Controls.MenuItem>().Select(i => i.Header)
                    .Should().Contain("Rename").And.Contain("Delete");
                entry.Items.Cast<Avalonia.Controls.MenuItem>().Should().OnlyContain(i => i.Command != null);
            }
            var coding = (Avalonia.Controls.MenuItem)menu.Items[2]!;
            var design = (Avalonia.Controls.MenuItem)menu.Items[3]!;
            Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(coding)!.GetName().Should().Be("Coding");
            ((Avalonia.Controls.TextBlock)coding.Header!).Text.Should().Be("Coding");
            ((Avalonia.Controls.TextBlock)design.Header!).Text.Should().Be("Design");
            ((Avalonia.Controls.MenuItem)coding.Items[0]!).Command!.Execute(null);
            _sut.GetToolWindows().Should().OnlyContain(t => !t.Visible);
            ((Avalonia.Controls.MenuItem)design.Items[0]!).Command!.Execute(null);
            _sut.GetToolWindows().Count(t => t.Visible).Should().Be(LayoutManifest.Default.Tools.Count(t => t.Open));
            _windowManager.InputBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string>())
                .Returns(Task.FromResult<string?>("Draft"));
            ((Avalonia.Controls.MenuItem)design.Items[1]!).Command!.Execute(null);
            ((Avalonia.Controls.MenuItem)coding.Items[2]!).Command!.Execute(null);
            _sut.NamedLayouts.Names.Should().Equal("Draft");
            HexIDE.Automation.UiAutomationDriver.Interact(menu, "collapse", null).Success.Should().BeTrue();
            ((Avalonia.Controls.MenuItem)menu.Parent!).Open();
            HexIDE.Automation.UiAutomationDriver.Interact(menu, "expand", null).Success.Should().BeTrue();
            menu.Items.Should().HaveCount(3);
            ((Avalonia.Controls.TextBlock)((Avalonia.Controls.MenuItem)menu.Items[2]!).Header!).Text.Should().Be("Draft");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void LayoutRestore_ReportsUnavailableAddin_AndLateRegistrationRestoresItsRegion()
    {
        var state = Substitute.For<IWindowStateService>();
        state.LoadLayoutManifest().Returns(LayoutManifest.Default with
        {
            Tools = LayoutManifest.Default.Tools.Append(
                new ToolLayoutState("addin:addin:5:owner:output", true, DockRegion.Bottom, 0, 0.4)).ToArray(),
        });
        var tools = new AddinToolWindowService();
        var sut = Build(_runnerService, windowState: state, tools: tools);
        sut.NamedLayouts.Save("Saved", state.LoadLayoutManifest()!);
        _localization.GetString("Str.Layout.Skipped").Returns("Skipped: {0}");
        sut.SwitchNamedLayout("Saved");
        _statusBarService.Received().SetMessage("Skipped: addin:addin:5:owner:output");
        using var handle = tools.ForOwner("owner").Register("output", "Output", null, () => new object());
        ArrangeDocuments(sut.Layout);
        sut.SaveLayout();
        var json = state.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(IWindowStateService.SaveLayoutManifestJson))
            .Last().GetArguments()[0].Should().BeOfType<string>().Subject;
        LayoutManifestJson.Deserialize(json)!.Tools.Single(t => t.Key == "addin:addin:5:owner:output")
            .Should().Be(new ToolLayoutState("addin:addin:5:owner:output", true, DockRegion.Bottom, 0, 0.4));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QueuedLayoutWrite_CannotOverwriteCloseOrNamedLayoutSave(bool switchLayout)
    {
        var state = Substitute.For<IWindowStateService>();
        var writes = new List<string>();
        state.When(s => s.SaveLayoutManifestJson(Arg.Any<string>())).Do(call => writes.Add(call.Arg<string>()));
        var sut = Build(_runnerService, windowState: state);
        var write = await QueueLayoutSave(sut);
        if (switchLayout)
        {
            sut.NamedLayouts.Save("Debugging", LayoutManifest.Default with
            {
                Tools = LayoutManifest.Default.Tools.Select(t => t.Key is "immediate" or "locals" ? t with { Open = true } : t).ToArray(),
            });
            sut.SwitchNamedLayout("Debugging");
        }
        else
        {
            sut.OpenLocalsTool();
            sut.SaveLayout();
        }
        write();

        writes.Select(LayoutHasLocals).Should().Equal(true);
    }

    [AvaloniaFact]
    public async Task LayoutWriteInProgress_FinishesBeforeCloseSave()
    {
        var state = Substitute.For<IWindowStateService>();
        var writes = new ConcurrentQueue<string>();
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var token = TestContext.Current.CancellationToken;
        state.When(s => s.SaveLayoutManifestJson(Arg.Any<string>())).Do(call =>
        {
            var json = call.Arg<string>();
            if (!LayoutHasLocals(json))
            {
                started.Set();
                release.Wait(TimeSpan.FromSeconds(15), token).Should().BeTrue();
            }
            writes.Enqueue(json);
        });
        var sut = Build(_runnerService, windowState: state);
        var write = await QueueLayoutSave(sut);
        var inProgress = Task.Run(write, token);
        var finishWrite = Task.CompletedTask;
        try
        {
            started.Wait(TimeSpan.FromSeconds(15), token).Should().BeTrue();
            sut.OpenLocalsTool();
            finishWrite = Task.Run(async () =>
            {
                await Task.Delay(300, token);
                release.Set();
            }, token);
            sut.SaveLayout();
        }
        finally
        {
            release.Set();
            await Task.WhenAll(inProgress, finishWrite);
        }

        writes.Select(LayoutHasLocals).Should().Equal(false, true);
    }

    [AvaloniaFact]
    public async Task QueuedLayoutWrite_CannotRestoreResetLayout()
    {
        var state = Substitute.For<IWindowStateService>();
        var writes = new List<string>();
        state.When(s => s.SaveLayoutManifestJson(Arg.Any<string>())).Do(call => writes.Add(call.Arg<string>()));
        var sut = Build(_runnerService, windowState: state);
        var write = await QueueLayoutSave(sut);
        sut.OpenLocalsTool();
        sut.ResetWindowLayout();
        state.Received(1).ResetLayoutManifest();
        write();

        writes.Should().BeEmpty();
    }

    private static async Task<Action> QueueLayoutSave(MainViewViewModel sut)
    {
        ArrangeDocuments(sut.Layout);
        var queued = new TaskCompletionSource<Action>(TaskCreationOptions.RunContinuationsAsynchronously);
        sut.QueueLayoutWrite = write => queued.SetResult(write);
        sut.OpenImmediateTool();
        return await queued.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
    }

    private static bool LayoutHasLocals(string json) =>
        LayoutManifestJson.Deserialize(json)!.Tools.Single(t => t.Key == "locals").Open;


    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void LegacyAddinKey_RestoresPlacementWithoutSkippedWarningOrStaleSave(bool registerLate, bool hasCurrentKey)
    {
        var state = Substitute.For<IWindowStateService>();
        var manifest = LayoutManifest.Default with
        {
            Tools = LayoutManifest.Default.Tools.Append(
                new ToolLayoutState("addin:aiChat", true, DockRegion.Left, 1, 0.4)).ToArray(),
        };
        if (hasCurrentKey)
            manifest = manifest with
            {
                Tools = manifest.Tools.Append(new ToolLayoutState(
                    "addin:addin:17:com.hexide.aichat:aiChat", true, DockRegion.Bottom, 0, 0.3)).ToArray(),
            };
        state.LoadLayoutManifest().Returns(manifest);
        state.LoadNamedLayouts().Returns(new Dictionary<string, LayoutManifest> { ["Legacy"] = manifest });
        var tools = new AddinToolWindowService();
        using var early = registerLate ? null : tools.ForOwner("com.hexide.aichat")
            .Register("aiChat", "AI Chat", null, () => new object());
        var sut = Build(_runnerService, windowState: state, tools: tools);
        using var late = registerLate ? tools.ForOwner("com.hexide.aichat")
            .Register("aiChat", "AI Chat", null, () => new object()) : null;
        ArrangeDocuments(sut.Layout);
        sut.SaveLayout();
        var json = state.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(IWindowStateService.SaveLayoutManifestJson))
            .Last().GetArguments()[0].Should().BeOfType<string>().Subject;
        var saved = LayoutManifestJson.Deserialize(json)!;
        saved.Tools.Should().NotContain(t => t.Key == "addin:aiChat");
        sut.NamedLayouts.Get("Legacy")!.Tools.Should().NotContain(t => t.Key == "addin:aiChat");
        state.Received().SaveNamedLayouts(Arg.Is<IReadOnlyDictionary<string, LayoutManifest>>(layouts =>
            layouts["Legacy"].Tools.All(t => t.Key != "addin:aiChat")));
        saved.Tools.Single(t => t.Key.EndsWith(":aiChat", StringComparison.Ordinal)).Region.Should().Be(hasCurrentKey ? DockRegion.Bottom : DockRegion.Left);
        sut.NamedLayouts.Save("Main", manifest);
        _statusBarService.ClearReceivedCalls();
        sut.SwitchNamedLayout("Main");
        _statusBarService.DidNotReceive().SetMessage(Arg.Any<string>());
    }

    [AvaloniaFact]
    public void UnregisterAddinWindow_PreservesOtherToolsSharingItsDock()
    {
        var tools = new AddinToolWindowService();
        using var one = tools.ForOwner("first").Register("output", "First", null, () => new object());
        using var two = tools.ForOwner("second").Register("output", "Second", null, () => new object());
        var state = Substitute.For<IWindowStateService>();
        state.LoadLayoutManifest().Returns(LayoutManifest.Default with
        {
            Tools = LayoutManifest.Default.Tools.Concat(new[]
            {
                new ToolLayoutState("addin:addin:5:first:output", true, DockRegion.Left, 1, null),
                new ToolLayoutState("addin:addin:6:second:output", true, DockRegion.Left, 2, null),
            }).ToArray(),
        });
        var sut = Build(_runnerService, windowState: state, tools: tools);
        one.Dispose();
        ArrangeDocuments(sut.Layout);
        sut.SaveLayout();
        var json = state.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(IWindowStateService.SaveLayoutManifestJson))
            .Last().GetArguments()[0].Should().BeOfType<string>().Subject;
        var captured = LayoutManifestJson.Deserialize(json)!;
        captured.Tools.Should().Contain(t => t.Key == "toolbox" && t.Open);
        captured.Tools.Should().Contain(t => t.Key == "addin:addin:6:second:output" && t.Open);
    }

    private static void ArrangeDocuments(Dock.Model.Core.IDock dock)
    {
        if (dock is Dock.Model.Controls.IDocumentDock document)
            document.SetVisibleBounds(0, 0, 800, 600);
        foreach (var child in dock.VisibleDockables ?? [])
            if (child is Dock.Model.Core.IDock nested)
                ArrangeDocuments(nested);
    }

    // --- Start External Debug Session: asked about as F5 is (#6987) ---

    [AvaloniaFact]
    public async Task Start_External_Debug_Session_asks_about_the_launch_file_and_the_loaded_code_and_a_No_starts_nothing()
    {
        var gate = new RefusingGate();
        var external = new HexIDE.Debugging.ExternalDebugService(new ConversationLog()) { Gate = gate };
        var directory = Directory.CreateTempSubdirectory("hexide-6987-");
        try
        {
            var launch = await DebugAdapter.ExternalDebugServiceTests.Configuration(directory.FullName, "frames");
            _windowManager.OpenFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerOpenOptions>())
                .Returns(Task.FromResult<IReadOnlyList<string>?>([launch]));
            var sut = Build(_runnerService, external: external);

            sut.StartExternalDebugCommand.Execute(null);

            (await gate.Asked.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken)).Should().Be(launch);
            external.IsActive.Should().BeFalse();
        }
        finally { directory.Delete(recursive: true); }
    }

    // The gate is internal, so nothing can be substituted for it.
    private sealed class RefusingGate : HexIDE.Debugging.IDebugLaunchGate
    {
        public TaskCompletionSource<string> Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public HexIDE.Debugging.AdapterCommand? Asking => null;

        public Task<bool> MayStartAsync(string launchFile, HexIDE.Dap.DapLaunchConfiguration configuration)
        {
            Asked.TrySetResult(launchFile);
            return Task.FromResult(false);
        }
    }

    // --- Add File: a file that joined read byte for byte ---

    private ProjectDefinition PickToAdd(string path, Adopted<ModuleDefinition> adopted)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        _projectManager.StartupProject.Returns(project);
        _focusedProjectUtil.FocusedOrStartupProject.Returns(project);
        _windowManager.OpenFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerOpenOptions>())
            .Returns(Task.FromResult<IReadOnlyList<string>?>([path]));
        _projectService.AddExistingModule(project, path, ModuleKind.StandardModule).Returns(Task.FromResult(adopted));
        return project;
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Add_File_offers_the_focused_projects_extensions(bool custom)
    {
        var format = custom
            ? (IProjectFileFormat)new HexIDE.Tests.Projects.StandInFormat
                { FormExtension = "xfrm", ClassExtension = "xcls" }
            : new Vb6ProjectFileFormat();
        var project = new ProjectDefinition(VBProjectType.EXE, "Ledger") { Format = format };
        _focusedProjectUtil.FocusedOrStartupProject.Returns(project);
        Avalonia.Platform.Storage.FilePickerOpenOptions? picked = null;
        _windowManager.OpenFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerOpenOptions>()).Returns(call =>
        {
            picked = call.Arg<Avalonia.Platform.Storage.FilePickerOpenOptions>();
            return Task.FromResult<IReadOnlyList<string>?>(null);
        });

        _sut.AddFileCommand.Execute(null);

        picked.Should().NotBeNull();
        picked!.AllowMultiple.Should().BeTrue();
        picked.FileTypeFilter![0].Patterns.Should().BeEquivalentTo(custom
            ? new[] { "*.xfrm", "*.bas", "*.xcls", "*.ctl", "*.pag" }
            : new[] { "*.frm", "*.bas", "*.cls", "*.ctl", "*.pag" });
    }

    [AvaloniaTheory]
    [InlineData(true, "C.xcls", ProjectFileKind.ClassModule)]
    [InlineData(true, "C.XCLS", ProjectFileKind.ClassModule)]
    [InlineData(true, "F.xfrm", ProjectFileKind.Form)]
    [InlineData(true, "F.XFRM", ProjectFileKind.Form)]
    [InlineData(true, "notes.md", ProjectFileKind.RelatedDocument)]
    [InlineData(true, "LICENSE", ProjectFileKind.RelatedDocument)]
    [InlineData(true, "C.cls", ProjectFileKind.RelatedDocument)]
    [InlineData(true, "F.frm", ProjectFileKind.RelatedDocument)]
    [InlineData(false, "F.frm", ProjectFileKind.Form)]
    [InlineData(false, "M.bas", ProjectFileKind.StandardModule)]
    [InlineData(false, "C.cls", ProjectFileKind.ClassModule)]
    [InlineData(false, "U.ctl", ProjectFileKind.UserControl)]
    [InlineData(false, "P.pag", ProjectFileKind.PropertyPage)]
    [InlineData(false, "D.dsr", ProjectFileKind.RelatedDocument)]
    [InlineData(false, "D.dob", ProjectFileKind.RelatedDocument)]
    [InlineData(false, "LICENSE", ProjectFileKind.RelatedDocument)]
    public void Add_File_classifies_with_the_focused_projects_format(bool custom, string fileName, ProjectFileKind expected)
    {
        var format = custom
            ? (IProjectFileFormat)new HexIDE.Tests.Projects.StandInFormat
                { FormExtension = "xfrm", ClassExtension = "xcls" }
            : new Vb6ProjectFileFormat();
        var project = new ProjectDefinition(VBProjectType.EXE, "Ledger") { Format = format };
        var path = System.IO.Path.Join(System.IO.Path.GetTempPath(), fileName);
        _focusedProjectUtil.FocusedOrStartupProject.Returns(project);
        _windowManager.OpenFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerOpenOptions>())
            .Returns(Task.FromResult<IReadOnlyList<string>?>([path]));
        _projectService.AddExistingForm(project, path).Returns(Task.FromResult(Adopted<FormDefinition>.Added(
            new FormDefinition(project, HexIDE.Runtime.Components.FormComponentClass.Instance, "F"), "F")));
        _projectService.AddExistingModule(project, path, Arg.Any<ModuleKind>()).Returns(call =>
            Task.FromResult(Adopted<ModuleDefinition>.Added(new ModuleDefinition(project, "C", call.Arg<ModuleKind>()), "C")));
        _projectService.AddExistingRelatedDocument(project, path)
            .Returns(Task.FromResult(new RelatedDocumentDefinition(project, fileName, path)));

        _sut.AddFileCommand.Execute(null);

        var calls = _projectService.ReceivedCalls().Where(c => c.GetMethodInfo().Name.StartsWith("AddExisting", StringComparison.Ordinal)).ToArray();
        calls.Should().ContainSingle();
        calls[0].GetArguments()[0].Should().BeSameAs(project);
        calls[0].GetArguments()[1].Should().Be(path);
        if (expected.AsModuleKind() is { } kind)
        {
            calls[0].GetMethodInfo().Name.Should().Be(nameof(IProjectService.AddExistingModule));
            calls[0].GetArguments()[2].Should().Be(kind);
        }
        else
            calls[0].GetMethodInfo().Name.Should().Be(expected == ProjectFileKind.Form
                ? nameof(IProjectService.AddExistingForm) : nameof(IProjectService.AddExistingRelatedDocument));
    }

    [Vb6Format]
    [AvaloniaFact]
    public void Add_File_warns_when_the_file_joined_read_byte_for_byte()
    {
        var path = System.IO.Path.Join(System.IO.Path.GetTempPath(), "Western.bas");
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        PickToAdd(path, Adopted<ModuleDefinition>.Added(
            new ModuleDefinition(project, "Western", ModuleKind.StandardModule), "Western", unreadableInCodePage: 932));

        _sut.AddFileCommand.Execute(null);

        _windowManager.Received(1).MessageBox(
            Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), MessageBoxIcon.Warning);
    }

    [AvaloniaFact]
    public void Add_File_says_nothing_when_the_file_was_read_normally()
    {
        var path = System.IO.Path.Join(System.IO.Path.GetTempPath(), "Plain.bas");
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        PickToAdd(path, Adopted<ModuleDefinition>.Added(
            new ModuleDefinition(project, "Plain", ModuleKind.StandardModule), "Plain"));

        _sut.AddFileCommand.Execute(null);

        _windowManager.DidNotReceive().MessageBox(
            Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>());
    }

    // Regression for hexide-io/HexIDE#2965; the final comment specifies Ready at a stop.
    [AvaloniaTheory]
    [InlineData("stopped", "[break]", "Ready")]
    [InlineData("running", "[run]", "Running…")]
    [InlineData("ended", "[design]", "Ready")]
    public async Task External_session_refreshes_titles_and_status(string state, string tag, string message)
    {
        var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hexide-dap-title-" + System.Guid.NewGuid());
        System.IO.Directory.CreateDirectory(directory);
        await using var log = new ConversationLog();
        var external = new HexIDE.Debugging.ExternalDebugService(log);
        _focusedProjectUtil.FocusedOrStartupProject.Returns(new ProjectDefinition(VBProjectType.EXE, "MyApp"));
        var sut = Build(_runnerService, external: external);
        var status = "stale";
        _statusBarService.When(x => x.ClearMessage()).Do(_ => status = "Ready");
        _statusBarService.When(x => x.SetImmediateMessage(Arg.Any<string>())).Do(c => status = c.Arg<string>());
        var changed = new List<string?>();
        sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        var run = external.StartUnaskedAsync(await DebugAdapter.ExternalDebugServiceTests.Configuration(directory, "evaluate-running"));
        try
        {
            await DebugAdapter.ExternalDebugServiceTests.WaitFor(external, () => external.CanEvaluate);
            changed.Clear();
            status = "stale";
            if (state == "ended")
            {
                await external.StopAsync();
                await run;
            }
            else if (state == "running")
            {
                await external.CommandAsync("continue");
                await DebugAdapter.ExternalDebugServiceTests.WaitFor(external, () => external.State == HexIDE.Dap.DapSessionState.Running);
            }
            else
            {
                var stop = external.Stop;
                await external.CommandAsync("next");
                await DebugAdapter.ExternalDebugServiceTests.WaitFor(external, () => external.Stop != stop && external.CanEvaluate);
            }
            sut.Title.Should().Be("MyApp - HexIDE " + tag);
            sut.WindowTitle.Should().Be(sut.Title);
            status.Should().Be(message);
            changed.Should().Contain(nameof(sut.Title)).And.Contain(nameof(sut.WindowTitle));
        }
        finally
        {
            await external.StopAsync();
            await run;
            System.IO.Directory.Delete(directory, true);
        }
    }

    [AvaloniaFact]
    public async Task Ending_external_session_restores_design_before_disconnect_completes()
    {
        var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hexide-dap-end-" + System.Guid.NewGuid());
        System.IO.Directory.CreateDirectory(directory);
        await using var log = new ConversationLog();
        var external = new HexIDE.Debugging.ExternalDebugService(log);
        // As the real ProjectRunnerService does: an external session counts as running until its cleanup ends.
        _runnerService.IsRunning.Returns(_ => external.IsActive);
        _focusedProjectUtil.FocusedOrStartupProject.Returns(new ProjectDefinition(VBProjectType.EXE, "MyApp"));
        var sut = Build(_runnerService, external: external);
        var status = "stale";
        _statusBarService.When(x => x.ClearMessage()).Do(_ => status = "Ready");
        _statusBarService.When(x => x.SetImmediateMessage(Arg.Any<string>())).Do(c => status = c.Arg<string>());
        var changed = new List<string?>();
        sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        var disconnectPending = false;
        external.Output += text => disconnectPending |= text.Contains("disconnect-pending", StringComparison.Ordinal);
        var run = external.StartUnaskedAsync(await DebugAdapter.ExternalDebugServiceTests.Configuration(directory, "disconnect-held"));
        try
        {
            await DebugAdapter.ExternalDebugServiceTests.WaitFor(external, () => external.CanEvaluate);
            changed.Clear();
            status = "stale";
            var ending = external.StopAsync();
            await DebugAdapter.ExternalDebugServiceTests.WaitFor(external, () => disconnectPending);

            external.State.Should().Be(HexIDE.Dap.DapSessionState.Ended);
            external.IsActive.Should().BeTrue("adapter cleanup is still pending");
            ending.IsCompleted.Should().BeFalse();
            run.IsCompleted.Should().BeFalse();
            sut.Title.Should().Be("MyApp - HexIDE [design]");
            sut.WindowTitle.Should().Be(sut.Title);
            status.Should().Be("Ready");
            changed.Should().Contain(nameof(sut.Title)).And.Contain(nameof(sut.WindowTitle));
        }
        finally
        {
            await external.StopAsync();
            await run;
            System.IO.Directory.Delete(directory, true);
        }
    }

    // A debugger from outside stopped the program on an error (#8922). A person sees which, whose it is, and what they can do.
    [AvaloniaTheory]
    [InlineData("Continue")]
    [InlineData("End")]
    [InlineData("Debug")]
    public async Task An_outside_debuggers_error_is_shown_and_answered(string answer) => await WithOutsideErrorAsync(async (sut, _, dialogs) =>
    {
        var (dialog, answered) = dialogs.Should().ContainSingle().Subject;
        dialog.Title.Should().Be("Error from fixture");
        dialog.ErrorText.Should().Be("ZeroDivisionError: division by zero");
        dialog.RefusesPersonClose.Should().BeTrue();
        (dialog.CanContinue(null), dialog.CanEnd(null), dialog.CanDebug(null), dialog.CanHelp(null)).Should().Be((true, true, true, false));
        sut.Immediate.Document.Text.Should().Be("ZeroDivisionError: division by zero\n");
        var last = sut.RuntimeErrors.Last!.Value;
        last.Message.Should().Be("ZeroDivisionError: division by zero");
        last.Where!.Value.Line.Should().Be(6);
        System.IO.Path.GetFileName(last.Where.Value.Module).Should().Be("Callee.bas");

        typeof(HexIDE.Forms.ViewModels.RuntimeErrorViewModel).GetMethod(answer)!.Invoke(dialog, null);
        await answered;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        _runnerService.Received(answer == "Continue" ? 1 : 0).ContinueProject();
        _runnerService.Received(answer == "End" ? 1 : 0).EndProject();
    });

    [AvaloniaTheory]
    [InlineData("next")]
    [InlineData("End")]
    public async Task An_outside_debuggers_error_goes_with_its_stop(string past) => await WithOutsideErrorAsync(async (sut, external, dialogs) =>
    {
        var (_, answered) = dialogs.Should().ContainSingle().Subject;
        answered.IsCompleted.Should().BeFalse();

        await (past == "End" ? external.StopAsync() : external.CommandAsync(past));

        (await answered.WaitAsync(System.TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)).Should().BeFalse();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        _runnerService.DidNotReceive().ContinueProject();
        _runnerService.DidNotReceive().EndProject();
        sut.RuntimeErrors.Last!.Value.Message.Should().Be("ZeroDivisionError: division by zero", "it's kept once the dialog has gone");
        dialogs.Should().ContainSingle().Which.Dialog.ProgramGoesOn.Should().BeTrue("the IDE doesn't come forward over the program");
        closings.Should().Be(1, "a session changes many times on its way, and a closing window is asked once");
    });

    private int closings;

    // The line that Break on All Errors has no effect is of no use in a closed window (#8925). Nobody asked for the window, so the
    // code keeps the keyboard, and a person who closes it again isn't shown it a second time.
    [AvaloniaTheory]
    [InlineData("closed")]
    [InlineData("in front")]
    [InlineData("behind another tab")]
    public async Task A_line_on_what_a_debugger_ignores_shows_Immediate_once(string immediate)
    {
        const string line = "Break on All Errors has no effect";
        var keyboard = new List<object>();
        _localization.GetString("Str.Debug.External.NoFilterForAllErrors").Returns(line);
        await WithOutsideErrorAsync((sut, external, _) =>
        {
            Lines(sut).Should().Be(1);
            sut.IsToolInLayout(sut.Immediate).Should().BeTrue();
            ((Dock.Model.Core.IDock)sut.Immediate.Owner!).ActiveDockable.Should().BeSameAs(sut.Immediate);
            keyboard.Should().NotContain(sut.Immediate);

            sut.SetToolWindowVisible("immediate", false).Error.Should().BeNull();
            external.ErrorTrapping = HexIDE.Runtime.Debugging.ErrorTrapping.BreakOnUnhandledErrors;
            external.ErrorTrapping = HexIDE.Runtime.Debugging.ErrorTrapping.BreakOnAllErrors;

            Lines(sut).Should().Be(2);
            sut.IsToolInLayout(sut.Immediate).Should().BeFalse();
            return Task.CompletedTask;
        }, "error-filters", (sut, external) =>
        {
            if (immediate != "closed") sut.OpenImmediateTool();
            if (immediate == "behind another tab")
            {
                var tabs = (Dock.Model.Core.IDock)sut.Immediate.Owner!;
                var other = new Dock.Model.Mvvm.Controls.Tool { Id = "other", Owner = tabs };
                tabs.VisibleDockables!.Add(other);
                tabs.ActiveDockable = other;
            }
            sut.IsToolInLayout(sut.Immediate).Should().Be(immediate != "closed");
            sut.KeyboardFocusRequested += (dockable, _) => keyboard.Add(dockable);
            external.ErrorTrapping = HexIDE.Runtime.Debugging.ErrorTrapping.BreakOnAllErrors;
        });

        static int Lines(MainViewViewModel sut) => sut.Immediate.Document.Text.Split(line).Length - 1;
    }

    private async Task WithOutsideErrorAsync(System.Func<MainViewViewModel, HexIDE.Debugging.ExternalDebugService,
        List<(HexIDE.Forms.ViewModels.RuntimeErrorViewModel Dialog, Task<bool> Answered)>, Task> test, string mode = "error-stop",
        System.Action<MainViewViewModel, HexIDE.Debugging.ExternalDebugService>? before = null)
    {
        var directory = System.IO.Directory.CreateTempSubdirectory("hexide-outside-error-").FullName;
        await using var log = new ConversationLog();
        _localization.GetString("Str.Debug.External.ErrorTitle").Returns("Error from {0}");
        _runnerService.CanContinueProject.Returns(true);
        _runnerService.CanEndProject.Returns(true);
        var dialogs = new List<(HexIDE.Forms.ViewModels.RuntimeErrorViewModel, Task<bool>)>();
        _windowManager.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            var answered = new TaskCompletionSource<bool>();
            var dialog = (HexIDE.Forms.ViewModels.RuntimeErrorViewModel)call.Arg<IDialog>();
            dialog.CloseRequested += answer => { closings++; answered.TrySetResult(answer); };
            dialogs.Add((dialog, answered.Task));
            return answered.Task;
        });
        var external = new HexIDE.Debugging.ExternalDebugService(log, _localization) { ErrorInfoWait = System.TimeSpan.FromMinutes(1) };
        var sut = Build(_runnerService, external: external);
        before?.Invoke(sut, external);
        var run = external.StartUnaskedAsync(await DebugAdapter.ExternalDebugServiceTests.Configuration(directory, mode));
        try
        {
            await DebugAdapter.ExternalDebugServiceTests.WaitFor(external, () => external.Error is not null && external.CanEvaluate);
            await test(sut, external, dialogs);
        }
        finally
        {
            await external.StopAsync();
            await run;
            System.IO.Directory.Delete(directory, true);
        }
    }

    [AvaloniaTheory]
    [InlineData("disconnect-held", "")]
    [InlineData("disconnect-held-stderr", "fixture stderr")]
    public async Task End_of_unresponsive_adapter_shows_one_localized_Immediate_notice(string mode, string stderr)
        => await CheckUnresponsiveAdapterEndNotice(mode, stderr);

    [AvaloniaTheory]
    [InlineData("disconnect-held-startup", "")]
    [InlineData("disconnect-held-stderr-startup", "fixture stderr")]
    public async Task End_during_pending_startup_shows_one_localized_Immediate_notice(string mode, string stderr)
        => await CheckUnresponsiveAdapterEndNotice(mode, stderr, pendingStartup: true);

    private async Task CheckUnresponsiveAdapterEndNotice(string mode, string stderr, bool pendingStartup = false)
    {
        var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hexide-dap-end-notice-" + System.Guid.NewGuid());
        System.IO.Directory.CreateDirectory(directory);
        await using var log = new ConversationLog();
        _localization.GetString("Str.Debug.External.EndTimeout").Returns("localized End: {0}; waited {1} seconds.");
        var external = new HexIDE.Debugging.ExternalDebugService(log, _localization);
        var sut = Build(_runnerService, external: external);
        var run = external.StartUnaskedAsync(await DebugAdapter.ExternalDebugServiceTests.Configuration(directory, mode));
        try
        {
            // Inspection can finish before StartAsync's threads request. Hold that reply until End cancels it.
            await DebugAdapter.ExternalDebugServiceTests.WaitFor(external, () => external.CanEvaluate &&
                (!pendingStartup || sut.Immediate.Document.Text.Contains("startup-pending", StringComparison.Ordinal)));
            var id = external.Connection!.Id;
            var waited = System.Diagnostics.Stopwatch.StartNew();
            await external.StopAsync().WaitAsync(System.TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            await run.WaitAsync(System.TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            var lines = sut.Immediate.Document.Text.ReplaceLineEndings("\n").Split('\n');
            if (pendingStartup)
            {
                lines[0].Should().Be("startup-pending");
                lines = lines.Skip(1).ToArray();
            }
            lines[0].Should().Be("disconnect-pending", "Immediate contains {0}", sut.Immediate.Document.Text);
            var notice = System.Text.RegularExpressions.Regex.Match(lines[1], @"^localized End: fixture; waited ([0-9]+) seconds\.$");
            notice.Success.Should().BeTrue("Immediate contains {0}", sut.Immediate.Document.Text);
            double.Parse(notice.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture).Should()
                .BeApproximately(waited.Elapsed.TotalSeconds, 1);
            lines.Skip(2).Should().Equal(stderr.Length == 0 ? [""] : [stderr, ""]);
            await log.DrainAsync();
            log.Snapshot(id).Should().Contain(e => e.Detail != null &&
                e.Detail.StartsWith("DAP process ended:") && e.Detail.Contains("forced termination: True"));
        }
        finally
        {
            await external.StopAsync();
            await run;
            System.IO.Directory.Delete(directory, true);
        }
    }

    // --- Title ---

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Renaming_the_current_project_or_group_refreshes_titles_and_headers(bool group)
    {
        _localization.GetString("Str.Menu.File.SaveProjectFormat").Returns("Save {0}");
        _localization.GetString("Str.Menu.File.SaveProjectGroup").Returns("Save Group {0}");
        _localization.GetString("Str.Menu.File.RemoveProjectFormat").Returns("Remove {0}");
        _localization.GetString("Str.Menu.File.MakeProjectFormat").Returns("Make {0}");
        var project = TestHelpers.CreateProject("Project1");
        var projectGroup = new ProjectGroupDefinition("Group1");
        _focusedProjectUtil.FocusedOrStartupProject.Returns(project);
        _focusedProjectUtil.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
            _focusedProjectUtil, new PropertyChangedEventArgs(nameof(IFocusedProjectUtil.FocusedOrStartupProject)));
        if (group)
        {
            _projectManager.CurrentGroup.Returns(projectGroup);
            _projectManager.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
                _projectManager, new PropertyChangedEventArgs(nameof(IProjectManager.CurrentGroup)));
        }
        var changed = new List<string?>();
        _sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        if (group)
            projectGroup.Name = "InsideName";
        else
            project.Name = "InsideName";

        changed.Should().Contain(nameof(_sut.WindowTitle)).And.Contain(nameof(_sut.Title))
            .And.Contain(nameof(_sut.SaveProjectMenuHeader));
        _sut.WindowTitle.Should().Be("InsideName - HexIDE [design]");
        _sut.SaveProjectMenuHeader.Should().Be(group ? "Save Group InsideName" : "Save InsideName");
        if (!group)
        {
            changed.Should().Contain(nameof(_sut.RemoveProjectMenuHeader)).And.Contain(nameof(_sut.MakeProjectMenuHeader));
            _sut.RemoveProjectMenuHeader.Should().Be("Remove InsideName");
            _sut.MakeProjectMenuHeader.Should().Be("Make InsideName");
        }

        _focusedProjectUtil.FocusedOrStartupProject.Returns((ProjectDefinition?)null);
        _focusedProjectUtil.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
            _focusedProjectUtil, new PropertyChangedEventArgs(nameof(IFocusedProjectUtil.FocusedOrStartupProject)));
        _projectManager.CurrentGroup.Returns((ProjectGroupDefinition?)null);
        _projectManager.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
            _projectManager, new PropertyChangedEventArgs(nameof(IProjectManager.CurrentGroup)));
        changed.Clear();

        project.Name = "DetachedProject";
        projectGroup.Name = "DetachedGroup";

        changed.Should().BeEmpty("previous projects and groups are no longer followed");
    }

    [AvaloniaFact]
    public void Title_NoFocusedProject_ReturnsDesignDefault()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns((ProjectDefinition?)null);

        _sut.Title.Should().Be("HexIDE [design]");
    }

    [AvaloniaFact]
    public void Title_WithFocusedProject_DesignMode()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns(TestHelpers.CreateProject("MyApp"));
        _runnerService.IsRunning.Returns(false);

        _sut.Title.Should().Be("MyApp - HexIDE [design]");
    }

    [AvaloniaFact]
    public void Title_WithFocusedProject_RunMode()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns(TestHelpers.CreateProject("MyApp"));
        _runnerService.IsRunning.Returns(true);

        _sut.Title.Should().Be("MyApp - HexIDE [run]");
    }

    [AvaloniaFact]
    public void Title_Paused_ShowsBreak()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns(TestHelpers.CreateProject("MyApp"));
        _runnerService.IsRunning.Returns(true);
        _debugController.State.Returns(HexIDE.Runtime.Debugging.DebugState.Paused);

        _sut.Title.Should().Be("MyApp - HexIDE [break]");
        _sut.WindowTitle.Should().Be(_sut.Title);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Debugger_events_refresh_titles_and_status(bool paused)
    {
        _runnerService.IsRunning.Returns(true);
        _debugController.State.Returns(paused ? HexIDE.Runtime.Debugging.DebugState.Paused : HexIDE.Runtime.Debugging.DebugState.Running);
        var changed = new List<string?>();
        _sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        _statusBarService.ClearReceivedCalls();

        if (paused)
            _debugController.Stopped += Raise.Event<System.Action<HexIDE.Runtime.Debugging.StoppedInfo>>(
                new HexIDE.Runtime.Debugging.StoppedInfo(HexIDE.Runtime.Debugging.StopReason.Breakpoint, "Form1", 6));
        else
            _debugController.Continued += Raise.Event<System.Action>();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        changed.Should().Contain(nameof(_sut.Title)).And.Contain(nameof(_sut.WindowTitle));
        if (paused)
            _statusBarService.Received().ClearMessage();
        else
            _statusBarService.Received().SetImmediateMessage("Running…");
    }

    [AvaloniaTheory]
    [InlineData(null, false, false, "NoProjectTitle", "translated")]
    [InlineData("P", false, false, "DesignTag", "P - HexIDE translated")]
    [InlineData("P", true, false, "RunTag", "P - HexIDE translated")]
    [InlineData("P", true, true, "BreakTag", "P - HexIDE translated")]
    public void Language_change_refreshes_localized_titles(string? project, bool running, bool paused, string key, string expected)
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns(project == null ? null : TestHelpers.CreateProject(project));
        _runnerService.IsRunning.Returns(running);
        _debugController.State.Returns(paused ? HexIDE.Runtime.Debugging.DebugState.Paused : HexIDE.Runtime.Debugging.DebugState.Running);
        _localization.GetString("Str.MainWindow." + key).Returns("translated");
        var changed = new List<string?>();
        _sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _localization.LanguageChanged += Raise.Event<System.Action>();

        _sut.Title.Should().Be(expected);
        _sut.WindowTitle.Should().Be(expected);
        changed.Should().Contain(nameof(_sut.Title)).And.Contain(nameof(_sut.WindowTitle));
    }

    [AvaloniaTheory]
    [InlineData(null, false, false)]
    [InlineData("P", false, false)]
    [InlineData("P", true, false)]
    [InlineData("P", true, true)]
    public void Recovery_window_title_keeps_notice_across_project_run_and_language_changes(string? project, bool running, bool paused)
    {
        var previous = Static.IsRecoveryMode;
        try
        {
            Static.IsRecoveryMode = true;
            _focusedProjectUtil.FocusedOrStartupProject.Returns(project == null ? null : TestHelpers.CreateProject(project));
            _runnerService.IsRunning.Returns(running);
            _debugController.State.Returns(paused ? HexIDE.Runtime.Debugging.DebugState.Paused : HexIDE.Runtime.Debugging.DebugState.Running);
            _localization.GetString("Str.MainWindow.RecoveryNotice").Returns("Recovery session — settings changes won't be saved");
            var changed = new List<string?>();
            _sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            _sut.WindowTitle.Should().Be(_sut.Title + " — Recovery session — settings changes won't be saved");
            _localization.GetString("Str.MainWindow.RecoveryNotice").Returns("Translated recovery notice");
            _localization.LanguageChanged += Raise.Event<System.Action>();

            _sut.WindowTitle.Should().Be(_sut.Title + " — Translated recovery notice");
            changed.Should().Contain(nameof(_sut.WindowTitle));
            Static.IsRecoveryMode = false;
            _sut.WindowTitle.Should().Be(_sut.Title);
        }
        finally
        {
            Static.IsRecoveryMode = previous;
        }
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Developer_window_title_uses_localized_prefix(bool enabled, bool unsigned)
    {
        _developerMode.IsEnabled.Returns(enabled);
        _settingsService.LoadUnsignedAddins.Returns(unsigned);
        _localization.GetString("Str.MainWindow.DeveloperModeNotice").Returns("Translated developer mode");
        _localization.GetString("Str.MainWindow.UnsignedAddinsNotice").Returns("Translated unsigned add-ins");

        var notice = unsigned ? "Translated unsigned add-ins" : "Translated developer mode";
        _sut.WindowTitle.Should().Be(enabled ? notice + " — " + _sut.Title : _sut.Title);
    }

    [AvaloniaFact]
    public void Developer_window_title_updates_when_unsigned_setting_or_language_changes()
    {
        _developerMode.IsEnabled.Returns(true);
        _localization.GetString("Str.MainWindow.DeveloperModeNotice").Returns("DEVELOPER MODE");
        _localization.GetString("Str.MainWindow.UnsignedAddinsNotice").Returns("DEVELOPER MODE, unsigned add-ins can load");
        var changed = new List<string?>();
        _sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        foreach (var unsigned in new[] { true, false })
        {
            changed.Clear();
            _settingsService.LoadUnsignedAddins.Returns(unsigned);
            _settingsService.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
                _settingsService, new PropertyChangedEventArgs(nameof(ISettingsService.LoadUnsignedAddins)));
            changed.Should().Contain(nameof(_sut.WindowTitle));
            _sut.WindowTitle.Should().Be((unsigned ? "DEVELOPER MODE, unsigned add-ins can load" : "DEVELOPER MODE") + " — " + _sut.Title);
        }
        changed.Clear();
        _localization.GetString("Str.MainWindow.DeveloperModeNotice").Returns("Translated notice");
        _localization.LanguageChanged += Raise.Event<Action>();
        changed.Should().Contain(nameof(_sut.WindowTitle));
        _sut.WindowTitle.Should().Be("Translated notice — " + _sut.Title);
    }

    [AvaloniaFact]
    public void Developer_window_title_keeps_recovery_notice_as_suffix()
    {
        var previous = Static.IsRecoveryMode;
        try
        {
            Static.IsRecoveryMode = true;
            _developerMode.IsEnabled.Returns(true);
            _localization.GetString("Str.MainWindow.DeveloperModeNotice").Returns("DEVELOPER MODE");
            _localization.GetString("Str.MainWindow.RecoveryNotice").Returns("Recovery notice");
            _sut.WindowTitle.Should().Be("DEVELOPER MODE — " + _sut.Title + " — Recovery notice");
        }
        finally
        {
            Static.IsRecoveryMode = previous;
        }
    }

    // --- A project an add-in opened (contributed-projects) ---

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_a_project_is_offered_follows_its_type_whoever_opened_it(bool offersEverything)
    {
        const string type = "RDCore projects";
        var owner = new AddinOrigin("example", "Example") { IsComposed = true };
        var types = new ContributedProjects
        {
            Toolchains = new ProjectToolchains
            {
                Grants = [new RegistrationGrant(owner.Id, Composed: true)
                    { BuildsProjectTypes = [type], LanguagePackKeys = ["Str.Example.*"] }],
            },
        };
        var toolchain = Substitute.For<IProjectToolchain>();
        toolchain.Id.Returns("example.builder");
        toolchain.CaptionKey.Returns("Str.Example.Builder");
        using var registration = types.Toolchains.Register(toolchain, type, owner, owner.Id);
        _focusedProjectUtil.FocusedOrStartupProject.Returns(new ProjectDefinition(VBProjectType.EXE, "Ledger")
        {
            ContributedBy = offersEverything ? type : null,
            Offers = offersEverything ? ProjectOffers.Everything : ProjectOffers.Nothing,
        });

        var shell = Build(_runnerService, buildTypes: types);
        OfferedCommands(shell).Select(entry => entry.Command.CanExecute(null)).Should().AllBeEquivalentTo(offersEverything);
    }

    [AvaloniaTheory]
    [InlineData(nameof(ProjectOffers.ChangesMembership))]
    [InlineData(nameof(ProjectOffers.Makes))]
    [InlineData(nameof(ProjectOffers.SetsProperties))]
    [InlineData(nameof(ProjectOffers.SetsReferences))]
    [InlineData(nameof(ProjectOffers.SetsComponents))]
    public void A_project_short_of_one_thing_loses_only_what_needs_it(string denied)
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns(new ProjectDefinition(VBProjectType.EXE, "Ledger")
        {
            Offers = HexIDE.Tests.Projects.ProjectOffersTests.Without(denied),
        });

        foreach (var (command, offer) in OfferedCommands(_sut))
            command.CanExecute(null).Should().Be(offer != denied, $"this command needs {offer}");
    }

    private static (System.Windows.Input.ICommand Command, string Offer)[] OfferedCommands(MainViewViewModel shell) =>
    [
        (shell.AddFormCommand, nameof(ProjectOffers.ChangesMembership)),
        (shell.AddModuleCommand, nameof(ProjectOffers.ChangesMembership)),
        (shell.AddClassModuleCommand, nameof(ProjectOffers.ChangesMembership)),
        (shell.AddUserControlCommand, nameof(ProjectOffers.ChangesMembership)),
        (shell.AddPropertyPageCommand, nameof(ProjectOffers.ChangesMembership)),
        (shell.AddFileCommand, nameof(ProjectOffers.ChangesMembership)),
        (shell.MakeProjectCommand, nameof(ProjectOffers.Makes)),
        (shell.ProjectPropertiesCommand, nameof(ProjectOffers.SetsProperties)),
        (shell.ProjectReferencesCommand, nameof(ProjectOffers.SetsReferences)),
        (shell.ProjectComponentsCommand, nameof(ProjectOffers.SetsComponents)),
    ];

    // --- StartDefaultProjectCommand ---

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void StartDefaultProjectCommand_CanExecute_DelegatesToRunner(bool allowed)
    {
        _runnerService.CanStartDefaultProject.Returns(allowed);

        _sut.StartDefaultProjectCommand.CanExecute(null).Should().Be(allowed);
    }

    [AvaloniaFact]
    public async Task F5_key_starts_the_chosen_toolchain_even_without_a_run_engine()
    {
        var project = TestHelpers.CreateProject("Invoices");
        _projectManager.StartupProject.Returns(project);
        var contributed = new ContributedProjects();
        var owner = TestMakers.BasicProvider;
        var compiler = TestMakers.InstalledCompiler();
        using var registration = contributed.Toolchains.Register(compiler, Vb6ProjectType.Id, owner, owner.Id);
        var choices = new RunChoiceStore();
        choices.SetMakeAndStart(project, owner.Id, compiler.Id);
        var engine = Substitute.For<IRunEngine>();
        var runner = new ProjectRunnerService(_eventBus, _projectManager, _localization, _debugController,
            Substitute.For<IBreakpointService>(), new WatchService(), new RunScope(), engine,
            contributed, _vb6Toolchain, runChoices: choices);
        using var theme = MenuTheme();
        var view = new MainView { DataContext = Build(runner, buildTypes: contributed), Focusable = true };
        var window = new Window { Content = view };
        try
        {
            window.Show();
            view.Focus().Should().BeTrue();
            window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            window.KeyRelease(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);

            await _vb6Toolchain.Received(1).MakeAndStartAsync(project, Arg.Is<IProjectToolchain>(tool => tool.Id == compiler.Id));
            _ = engine.DidNotReceiveWithAnyArgs().PrepareAsync(default!, default);
        }
        finally
        {
            window.Close();
        }
    }

    // --- StartDefaultProjectWithFullCompileCommand ---

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void StartDefaultProjectWithFullCompileCommand_CanExecute_DelegatesToRunner(bool allowed)
    {
        _runnerService.CanStartDefaultProjectWithFullCompile.Returns(allowed);

        _sut.StartDefaultProjectWithFullCompileCommand.CanExecute(null).Should().Be(allowed);
    }

    // #7311: Ctrl+F5 asks for a full compile. VB6 compiles the whole project before any code runs.
    [AvaloniaFact]
    public void StartDefaultProjectWithFullCompileCommand_asks_for_a_full_compile()
    {
        _runnerService.CanStartDefaultProjectWithFullCompile.Returns(true);

        _sut.StartDefaultProjectWithFullCompileCommand.Execute(null);

        _runnerService.Received(1).RunStartupProject(stepInto: false, fullCompile: true);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Designer_view_commands_follow_the_in_box_run(bool paused)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new HexIDE.Runtime.ProjectElements.FormDefinition(project, HexIDE.Runtime.Components.FormComponentClass.Instance, "Form1");
        project.AddForm(form);
        using var node = new ProjectViewModel(_sut.ProjectExplorer, project);
        _sut.ProjectExplorer.SelectedForm = new FormViewModel(node, form);
        var names = new[] { "ViewObject", "OpenProperties", "OpenFormLayout", "OpenToolBox" };
        var commands = names.Select(name => DebugCommand(_sut, name)).ToArray();
        commands.Should().OnlyContain(command => command.CanExecute(null));
        using var requery = new RequeryProbe();
        _runnerService.RunningProject.Returns(new ProjectDefinition(VBProjectType.EXE, "P"));
        _debugController.State.Returns(paused ? HexIDE.Runtime.Debugging.DebugState.Paused : HexIDE.Runtime.Debugging.DebugState.Running);
        _runnerService.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
            _runnerService, new PropertyChangedEventArgs(nameof(IProjectRunnerService.RunningProject)));
        requery.ShouldHaveRefreshed();
        commands.Should().OnlyContain(command => !command.CanExecute(null));
        _runnerService.RunningProject.Returns((ProjectDefinition?)null);
        _runnerService.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
            _runnerService, new PropertyChangedEventArgs(nameof(IProjectRunnerService.RunningProject)));
        requery.ShouldHaveRefreshed();
        commands.Should().OnlyContain(command => command.CanExecute(null));
    }

    // --- Rebuilding the layout with several document areas (#8704) ---

    private (MainViewViewModel Vm, MainViewViewModel.DockFactory Factory, DocumentDockService Tabs) BuildWithTabs()
    {
        var reference = new DockFactoryReference();
        var tabs = new DocumentDockService(reference, new EventBus());
        var vm = Build(_runnerService, dock: tabs);
        var factory = (MainViewViewModel.DockFactory)typeof(MainViewViewModel)
            .GetField("dockFactory", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(vm)!;
        reference.Value = factory;
        tabs.TrackTabs();
        return (vm, factory, tabs);
    }

    private static ProjectDocumentViewModel OpenEditor(DocumentDockService tabs)
    {
        var editor = new ProjectDocumentViewModel(Substitute.For<ILocalizationService>()).Initialize(TestHelpers.CreateProject());
        tabs.OpenDocument(editor);
        return editor;
    }

    // As a tab menu's New Vertical Document Dock does.
    private static Dock.Model.Controls.IDocumentDock SplitOff(MainViewViewModel.DockFactory factory, Dock.Model.Core.IDockable tab,
        Dock.Model.Core.DockOperation where)
    {
        var from = (Dock.Model.Controls.IDocumentDock)tab.Owner!;
        var area = factory.CreateDocumentDock();
        area.VisibleDockables = factory.CreateList<Dock.Model.Core.IDockable>();
        factory.MoveDockable(from, area, tab, null);
        factory.SplitToDock(from, area, where);
        area.ActiveDockable = tab;
        return area;
    }

    private void Run(ProjectDefinition? project)
    {
        _runnerService.RunningProject.Returns(project);
        _runnerService.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
            _runnerService, new PropertyChangedEventArgs(nameof(IProjectRunnerService.RunningProject)));
    }

    [AvaloniaTheory]
    [InlineData("reset", 0)]
    [InlineData("reset", 1)]
    [InlineData("reset", 2)]
    [InlineData("full editor", 1)]
    [InlineData("saved with one area", 0)]
    [InlineData("saved with one area", 2)]
    [InlineData("saved with several areas", 1)]
    public void Rebuilding_the_layout_brings_every_areas_tabs_together(string how, int focused)
    {
        var (vm, factory, tabs) = BuildWithTabs();
        using var _ = tabs;
        if (how == "saved with one area")
            vm.NamedLayouts.Save("Mine", factory.CaptureManifest(vm.Layout));
        var plain = new Dock.Model.Mvvm.Controls.Document { Title = "Plain" };
        factory.AddDockable(factory.DocumentDock!, plain);
        ProjectDocumentViewModel[] editors = [OpenEditor(tabs), OpenEditor(tabs), OpenEditor(tabs)];
        vm.OpenObjectBrowserTool();
        Dock.Model.Controls.IDocumentDock[] areas = [factory.DocumentDock!,
            SplitOff(factory, editors[1], Dock.Model.Core.DockOperation.Right),
            SplitOff(factory, editors[2], Dock.Model.Core.DockOperation.Bottom)];
        factory.MoveDockable(areas[0], areas[1], vm.ObjectBrowser, null);
        for (var i = 0; i < areas.Length; i++)
            areas[i].ActiveDockable = editors[i];
        factory.DocumentAreas.Should().HaveCount(3);
        if (how == "saved with several areas")
            vm.NamedLayouts.Save("Mine", factory.CaptureManifest(vm.Layout));
        factory.SetFocusedDockable(areas[focused], editors[focused]);
        tabs.ActiveTab.Should().BeSameAs(editors[focused]);

        if (how == "reset") vm.ResetWindowLayout();
        else if (how == "full editor") vm.FullEditorLayout();
        else vm.SwitchNamedLayout("Mine");

        factory.DocumentAreas.Should().ContainSingle().Which.Should().BeSameAs(factory.DocumentDock);
        Dock.Model.Core.IDockable[] documents = [plain, .. editors];
        foreach (var tab in documents)
        {
            tabs.AllTabs.Count(t => ReferenceEquals(t, tab)).Should().Be(1);
            tab.Owner.Should().BeSameAs(factory.DocumentDock);
        }
        tabs.OpenDocuments.Should().Equal(editors);
        tabs.RecentlyClosed.Entries.Should().BeEmpty();

        // The Object Browser is where the layout says: only the last one has it open, and it brings it to the front.
        var browser = how == "saved with several areas";
        tabs.AllTabs.Count(t => ReferenceEquals(t, vm.ObjectBrowser)).Should().Be(browser ? 1 : 0);
        tabs.ActiveTab.Should().BeSameAs(browser ? vm.ObjectBrowser : editors[focused], "the tab in use stays in front");
        tabs.ActiveDocument.Should().BeSameAs(browser ? null : editors[focused]);

        foreach (var editor in editors)
        {
            tabs.TryActivate<ProjectDocumentViewModel>(t => ReferenceEquals(t, editor)).Should().BeTrue();
            tabs.ActiveTab.Should().BeSameAs(editor);
            tabs.ActiveDocument.Should().BeSameAs(editor);
        }
    }

    [AvaloniaFact]
    public void Resetting_the_layout_keeps_the_tabs_when_the_first_area_is_empty()
    {
        var (vm, factory, tabs) = BuildWithTabs();
        using var _ = tabs;
        var editor = OpenEditor(tabs);
        SplitOff(factory, editor, Dock.Model.Core.DockOperation.Right);
        factory.DocumentDock!.VisibleDockables.Should().BeEmpty();

        vm.ResetWindowLayout();

        tabs.AllTabs.Should().Equal(editor);
        tabs.ActiveTab.Should().BeSameAs(editor);
        tabs.ActiveDocument.Should().BeSameAs(editor);
    }

    // A run sets the designers aside, each with the area it was in, and that area can go before the run ends.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_designer_comes_back_after_a_run_in_which_its_area_went(bool reset)
    {
        var project = StandInForms.CreateProjectWithForm();
        var (vm, factory, tabs) = BuildWithTabs();
        using var _ = tabs;
        var editor = OpenEditor(tabs);
        var designer = new FormEditViewModel(null!, Substitute.For<IEventBus>(), null!, null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(project.Forms[0]);
        tabs.OpenDocument(designer);
        var beside = new Dock.Model.Mvvm.Controls.Document { Title = "Beside" };
        factory.AddDockable(factory.DocumentDock!, beside);
        var area = SplitOff(factory, designer, Dock.Model.Core.DockOperation.Right);
        factory.MoveDockable(factory.DocumentDock!, area, beside, null);
        area.VisibleDockables.Should().Equal(beside, designer);

        Run(project);
        tabs.AllTabs.Should().NotContain(designer);
        if (reset) vm.ResetWindowLayout();
        else factory.CloseDockable(beside);
        factory.DocumentAreas.Should().ContainSingle().Which.Should().BeSameAs(factory.DocumentDock);
        Run(null);

        Dock.Model.Core.IDockable[] after = reset ? [editor, beside, designer] : [editor, designer];
        tabs.AllTabs.Should().Equal(after);
        designer.Owner.Should().BeSameAs(factory.DocumentDock);
        tabs.TryActivate<FormEditViewModel>(t => ReferenceEquals(t, designer)).Should().BeTrue();
        tabs.ActiveDocument.Should().BeSameAs(designer);
    }

    // --- BreakProjectCommand ---

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void BreakProjectCommand_CanExecute_DelegatesToRunner(bool allowed)
    {
        _runnerService.CanBreakProject.Returns(allowed);

        _sut.BreakProjectCommand.CanExecute(null).Should().Be(allowed);
    }

    // --- EndProjectCommand ---

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void EndProjectCommand_CanExecute_DelegatesToRunner(bool allowed)
    {
        _runnerService.CanEndProject.Returns(allowed);

        _sut.EndProjectCommand.CanExecute(null).Should().Be(allowed);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void EndProjectCommand_NotifiesWhenRunnerAvailabilityChanges(bool allowed)
    {
        _runnerService.CanEndProject.Returns(!allowed);
        var changes = 0;
        _sut.EndProjectCommand.CanExecuteChanged += (_, _) => changes++;
        _runnerService.CanEndProject.Returns(allowed);

        _runnerService.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(
            _runnerService, new PropertyChangedEventArgs(nameof(IProjectRunnerService.CanEndProject)));

        changes.Should().Be(1);
        _sut.EndProjectCommand.CanExecute(null).Should().Be(allowed);
    }

    // --- RestartProjectCommand ---

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void RestartProjectCommand_CanExecute_DelegatesToRunner(bool allowed)
    {
        _runnerService.CanRestartProject.Returns(allowed);

        _sut.RestartProjectCommand.CanExecute(null).Should().Be(allowed);
    }

    // --- MakeProjectGroupCommand ---

    // VB6 greys Make Project Group out until a group is open, and offers it for a group of one project (measured, #746).
    // HexIDE has a group whenever two projects are loaded, and may not have made its Group1 yet, so two count as one.
    [AvaloniaTheory]
    [InlineData(0, false, false)]
    [InlineData(1, false, false)]
    [InlineData(2, false, true)]
    [InlineData(1, true, true)]
    public void MakeProjectGroupCommand_is_offered_only_with_a_group(int projects, bool groupOpen, bool offered)
    {
        _projectManager.LoadedProjects.Returns(
            Enumerable.Range(1, projects).Select(i => new ProjectDefinition(VBProjectType.EXE, "Project" + i)).ToList());
        _projectManager.CurrentGroup.Returns(groupOpen ? new ProjectGroupDefinition("Group1") : null);

        _sut.MakeProjectGroupCommand.CanExecute(null).Should().Be(offered);
    }

    [AvaloniaFact]
    public void MakeProjectGroupCommand_is_asked_again_when_a_project_or_the_group_comes_or_goes()
    {
        var asked = 0;
        _sut.MakeProjectGroupCommand.CanExecuteChanged += (_, _) => asked++;
        var project = new ProjectDefinition(VBProjectType.EXE, "Project2");

        _projectManager.ProjectLoaded += Raise.Event<System.Action<ProjectDefinition>>(project);
        _projectManager.ProjectUnloaded += Raise.Event<System.Action<ProjectDefinition>>(project);
        _projectManager.PropertyChanged += Raise.Event<System.ComponentModel.PropertyChangedEventHandler>(
            _projectManager, new System.ComponentModel.PropertyChangedEventArgs(nameof(IProjectManager.CurrentGroup)));

        asked.Should().Be(3);
    }

    [AvaloniaFact]
    public void MakeProjectGroupCommand_shows_the_dialog_and_cancel_builds_nothing()
    {
        _projectManager.LoadedProjects.Returns([new ProjectDefinition(VBProjectType.EXE, "Project1")]);
        _projectManager.CurrentGroup.Returns(new ProjectGroupDefinition("Group1"));
        var service = RemovalService();
        _windowManager.ShowDialog(Arg.Any<HexIDE.Forms.ViewModels.MakeProjectGroupViewModel>()).Returns(false);
        var sut = Build(_runnerService, projects: service);

        sut.MakeProjectGroupCommand.Execute(null);

        _windowManager.Received(1).ShowDialog(Arg.Any<HexIDE.Forms.ViewModels.MakeProjectGroupViewModel>());
        _eventBus.DidNotReceive().Publish(Arg.Any<HexIDE.Events.ApplyAllUnsavedChangesEvent>());
        _windowManager.DidNotReceiveWithAnyArgs().SaveFilePickerAsync(default!);
    }

    // --- ProjectReferencesCommand ---

    [AvaloniaFact]
    public void ProjectReferencesCommand_CanExecute_WhenFocusedProjectExists()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns(TestHelpers.CreateProject());

        _sut.ProjectReferencesCommand.CanExecute(null).Should().BeTrue();
    }

    [AvaloniaFact]
    public void ProjectReferencesCommand_CannotExecute_WhenNoFocusedProject()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns((ProjectDefinition?)null);

        _sut.ProjectReferencesCommand.CanExecute(null).Should().BeFalse();
    }

    // --- ProjectComponentsCommand ---

    [AvaloniaFact]
    public void ProjectComponentsCommand_CanExecute_WhenFocusedProjectExists()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns(TestHelpers.CreateProject());

        _sut.ProjectComponentsCommand.CanExecute(null).Should().BeTrue();
    }

    [AvaloniaFact]
    public void ProjectComponentsCommand_CannotExecute_WhenNoFocusedProject()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns((ProjectDefinition?)null);

        _sut.ProjectComponentsCommand.CanExecute(null).Should().BeFalse();
    }

    // --- ProjectPropertiesCommand ---

    [AvaloniaFact]
    public void ProjectPropertiesCommand_CanExecute_WhenFocusedProjectExists()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns(TestHelpers.CreateProject());

        _sut.ProjectPropertiesCommand.CanExecute(null).Should().BeTrue();
    }

    [AvaloniaFact]
    public void ProjectPropertiesCommand_CannotExecute_WhenNoFocusedProject()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns((ProjectDefinition?)null);

        _sut.ProjectPropertiesCommand.CanExecute(null).Should().BeFalse();
    }

    // --- MakeProjectCommand ---

    [AvaloniaFact]
    public void MakeProjectCommand_CanExecute_WhenFocusedProjectExists()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns(TestHelpers.CreateProject());

        _sut.MakeProjectCommand.CanExecute(null).Should().BeTrue();
    }

    [AvaloniaFact]
    public void MakeProjectCommand_CannotExecute_WhenNoFocusedProject()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns((ProjectDefinition?)null);

        _sut.MakeProjectCommand.CanExecute(null).Should().BeFalse();
    }

    [AvaloniaFact]
    public void File_Make_is_disabled_and_its_submenus_are_hidden_when_no_toolchain_is_offered()
    {
        var project = TestHelpers.CreateProject();
        _focusedProjectUtil.FocusedOrStartupProject.Returns(project);
        var shell = Build(_runnerService, buildTypes: new ContributedProjects());

        shell.MakeProjectCommand.CanExecute(null).Should().BeFalse();
        using var theme = MenuTheme();
        var declaration = MainMenuDeclaration.Load().Single(item => item.Id == "file");
        using var renderer = new MenuRenderer(shell, [declaration]);
        var file = (MenuItem)renderer.Menu.Items.Single()!;
        file.IsSubMenuOpen = true;
        var ids = declaration.Children!.Select(item => item.Id).ToList();
        ((MenuItem)file.Items[ids.IndexOf("file.makewith")]!).IsVisible.Should().BeFalse();
        ((MenuItem)file.Items[ids.IndexOf("file.makeuses")]!).IsVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Opening_File_shows_the_focused_projects_toolchains_and_Make_Uses_sets_its_Make_command()
    {
        var focused = TestHelpers.CreateProject("Focused");
        _projectManager.StartupProject.Returns(TestHelpers.CreateProject("Startup"));
        _focusedProjectUtil.FocusedOrStartupProject.Returns(focused);
        var compiler = TestMakers.InstalledCompiler();
        _localization.GetString(compiler.CaptionKey).Returns("Compiler");
        _localization.GetString("Str.Menu.File.MakeWith.Bitness").Returns("{0} ({1})");
        var shell = Build(_runnerService, buildTypes: TestMakers.Vb6WithMaker(Path.GetTempPath(), compiler));

        using var theme = MenuTheme();
        var declaration = MainMenuDeclaration.Load().Single(item => item.Id == "file");
        using var renderer = new MenuRenderer(shell, [declaration]);
        var file = (MenuItem)renderer.Menu.Items.Single()!;
        var ids = declaration.Children!.Select(item => item.Id).ToList();
        var makeWith = (MenuItem)file.Items[ids.IndexOf("file.makewith")]!;
        var makeUses = (MenuItem)file.Items[ids.IndexOf("file.makeuses")]!;
        makeWith.IsVisible.Should().BeFalse();
        makeUses.IsVisible.Should().BeFalse();

        file.IsSubMenuOpen = true;

        makeWith.IsVisible.Should().BeTrue();
        makeUses.IsVisible.Should().BeTrue();
        var items = makeUses.Items.OfType<MakeMenuItemViewModel>().ToArray();
        items.Should().HaveCount(2);
        items[1].Header.Should().StartWith("Compiler");
        items[0].IsChecked.Should().BeTrue();
        items[1].Command.Execute(null);
        shell.MakeProjectCommand.CanExecute(null).Should().BeTrue();
        shell.MakeProjectCommand.Execute(null);
        await shell.MakeProjectCommand.ExecutionTask!;

        await _vb6Toolchain.Received(1).MakeInPlaceAsync(focused, Arg.Is<IProjectToolchain>(toolchain => toolchain.Id == compiler.Id));
        await _projectService.DidNotReceiveWithAnyArgs().MakeProject(default!, default, default, default);
    }

    // Decision 2 on #3411 (11-22): File > Make, Make Project Group, Make with VB6 and Start with VB6 come from the project
    // type's maker, which its provider registers (#5621). With none, all four are greyed, as F5 is with no run engine.
    // #7635 retires the two dedicated toolchain commands.
    [AvaloniaFact]
    public void Nothing_that_makes_a_program_is_offered_for_a_project_whose_type_has_no_maker()
    {
        var project = TestHelpers.CreateProject();
        _focusedProjectUtil.FocusedOrStartupProject.Returns(project);
        _projectManager.LoadedProjects.Returns([project, TestHelpers.CreateProject()]);
        _projectService.CanMake(Arg.Any<ProjectDefinition?>()).Returns(false);

        _sut.MakeProjectCommand.CanExecute(null).Should().BeFalse();
        _sut.MakeProjectGroupCommand.CanExecute(null).Should().BeFalse();
    }

    [AvaloniaFact]
    public void Every_command_that_makes_a_program_is_asked_again_when_a_maker_comes_or_goes()
    {
        var asked = new List<string>();
        _sut.MakeProjectCommand.CanExecuteChanged += (_, _) => asked.Add("Make");
        _sut.MakeProjectGroupCommand.CanExecuteChanged += (_, _) => asked.Add("Make Project Group");

        _projectService.MakersChanged += Raise.Event<System.Action>();

        asked.Should().BeEquivalentTo(["Make", "Make Project Group"]);
    }

    // --- RemoveProjectCommand ---

    [AvaloniaFact]
    public void RemoveProjectCommand_CanExecute_WhenFocusedProjectExists()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns(TestHelpers.CreateProject());

        _sut.RemoveProjectCommand.CanExecute(null).Should().BeTrue();
    }

    [AvaloniaFact]
    public void RemoveProjectCommand_CannotExecute_WhenNoFocusedProject()
    {
        _focusedProjectUtil.FocusedOrStartupProject.Returns((ProjectDefinition?)null);

        _sut.RemoveProjectCommand.CanExecute(null).Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_project_commands_do_not_dispatch_make_or_properties(bool make)
    {
        var previous = Static.WithoutVb6;
        try
        {
            Static.WithoutVb6 = true;
            _focusedProjectUtil.FocusedOrStartupProject.Returns((ProjectDefinition?)null);
            _projectService.ClearReceivedCalls();
            var command = make ? _sut.MakeProjectCommand : _sut.ProjectPropertiesCommand;
            command.CanExecute(null).Should().BeFalse();
            command.Execute(null);
            _projectService.ReceivedCalls().Should().BeEmpty();
        }
        finally { Static.WithoutVb6 = previous; }
    }

    // --- Method delegation ---

    [AvaloniaFact]
    public void SaveProject_DelegatesToProjectServiceSaveAll()
    {
        _projectService.SaveAllProjects(false).Returns(Task.CompletedTask);

        _sut.SaveProject();

        _projectService.Received(1).SaveAllProjects(false);
    }

    [AvaloniaFact]
    public void SaveProjectAs_DelegatesToProjectServiceSaveAllWithSaveAs()
    {
        _projectService.SaveAllProjects(true).Returns(Task.CompletedTask);

        _sut.SaveProjectAs();

        _projectService.Received(1).SaveAllProjects(true);
    }

    [AvaloniaFact]
    public void OpenProject_DelegatesToProjectService()
    {
        _projectService.OpenProject().Returns(Task.CompletedTask);

        _sut.OpenProject();

        _projectService.Received(1).OpenProject();
    }

    [AvaloniaFact]
    public void MakeProject_DelegatesToProjectService()
    {
        _projectService.MakeProject().Returns(Task.CompletedTask);

        _sut.MakeProject();

        _projectService.Received(1).MakeProject();
    }

    // --- Layout / defaults ---

    [AvaloniaFact]
    public void Layout_IsNotNull()
    {
        _sut.Layout.Should().NotBeNull();
    }

    [AvaloniaFact]
    public void IsStandardToolbarVisible_DefaultsToTrue()
    {
        _sut.Settings.IsStandardToolbarVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public void FocusedProjectUtil_IsExposed()
    {
        _sut.FocusedProjectUtil.Should().BeSameAs(_focusedProjectUtil);
    }

    // --- OnInitialized ---

    [AvaloniaFact]
    public void OnInitialized_ShowsNewProjectDialog_WhenNotSuppressed()
    {
        _settingsService.PromptForProjectOnStartup.Returns(true);
        _projectService.CreateNewProject().Returns(Task.CompletedTask);

        _sut.OnInitialized();

        _projectService.Received(1).CreateNewProject();
    }

    [AvaloniaFact]
    public void OnInitialized_SkipsNewProjectDialog_WhenSuppressed()
    {
        _settingsService.PromptForProjectOnStartup.Returns(false);

        _sut.OnInitialized();

        _projectService.DidNotReceive().CreateNewProject();
    }

    [AvaloniaFact]
    public async Task OnInitialized_OffersUnsavedWorkFirst_AndARestoredProjectStandsInForTheNewProjectPrompt()
    {
        _settingsService.PromptForProjectOnStartup.Returns(true);
        var offers = Substitute.For<HexIDE.Recovery.IRecoveryOffers>();
        offers.OfferAtStartAsync().Returns(true);
        var sut = Build(_runnerService, recoveryOffers: offers);

        sut.OnInitialized();
        await Task.Yield();

        await offers.Received(1).OfferAtStartAsync();
        await _projectService.DidNotReceive().CreateNewProject();
    }

    [AvaloniaFact]
    public async Task OnInitialized_StillPrompts_WhenNothingWasRestored()
    {
        _settingsService.PromptForProjectOnStartup.Returns(true);
        _projectService.CreateNewProject().Returns(Task.CompletedTask);
        var offers = Substitute.For<HexIDE.Recovery.IRecoveryOffers>();
        offers.OfferAtStartAsync().Returns(false);
        var sut = Build(_runnerService, recoveryOffers: offers);

        sut.OnInitialized();
        await Task.Yield();

        await _projectService.Received(1).CreateNewProject();
    }

    [AvaloniaFact]
    public async Task OnInitialized_OpensTheProjectNamedAtLaunch_EvenAfterARestore()
    {
        var offers = Substitute.For<HexIDE.Recovery.IRecoveryOffers>();
        offers.OfferAtStartAsync().Returns(true);
        var opened = false;
        var previous = Static.StartupProjectHook;
        Static.StartupProjectHook = (_, _) => { opened = true; return Task.CompletedTask; };
        try
        {
            Build(_runnerService, recoveryOffers: offers).OnInitialized();
            await Task.Yield();
        }
        finally
        {
            Static.StartupProjectHook = previous;
        }

        opened.Should().BeTrue("the restored work and the project named on the command line are both wanted");
    }

    // #8545: an old shortcut used to open the New Project window without a word about the project it named.
    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task OnInitialized_NamesAProjectThatIsNotThere_AndGoesOnAsUsual(bool isProject, bool restored)
    {
        var offers = Substitute.For<HexIDE.Recovery.IRecoveryOffers>();
        offers.OfferAtStartAsync().Returns(restored);
        _settingsService.PromptForProjectOnStartup.Returns(true);
        var previous = Static.StartupProjectNotThere;
        Static.StartupProjectNotThere = () => Task.FromResult(isProject ? "Gone.vbp" : null);
        try
        {
            Build(_runnerService, recoveryOffers: offers).OnInitialized();
            await Task.Yield();
        }
        finally
        {
            Static.StartupProjectNotThere = previous;
        }

        await _windowManager.Received(isProject ? 1 : 0).MessageBox(Arg.Is<string>(text => text.EndsWith("\n\nGone.vbp")),
            Arg.Any<string>(), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
        await _projectService.Received(restored ? 0 : 1).CreateNewProject();
    }

    // --- An error the program carries on after (#759) ---

    [AvaloniaFact]
    public void An_error_the_program_carries_on_after_is_recorded_and_shown()
    {
        var at = new ErrorLocation("Form1", 2);
        _windowManager.ShowDialog(Arg.Any<IDialog>()).Returns(false);

        _runnerService.ErrorMet += Raise.Event<System.Action<RunFailure>>(new RunFailure("Sub or Function not defined", at));

        _sut.RuntimeErrors.Last.Should().NotBeNull("it used to be a message box that nothing recorded");
        _sut.RuntimeErrors.Last!.Value.Message.Should().Be("Sub or Function not defined");
        _sut.RuntimeErrors.Last!.Value.Where.Should().Be(at);
        _windowManager.Received(1).ShowDialog(
            Arg.Is<HexIDE.Forms.ViewModels.RuntimeErrorViewModel>(vm => vm.ErrorText == "Sub or Function not defined" && !vm.CanDebug(null)));
        _windowManager.DidNotReceiveWithAnyArgs().MessageBox(default!, default, default, default);
    }

    // --- A halt on an error nothing handles (#1011) ---

    [AvaloniaTheory]
    [InlineData(false, true, true, false)]    // Debug, or closed by stop_project: it breaks there, and nothing ends
    [InlineData(true, true, false, true)]     // End while the run goes on: it ends
    [InlineData(true, false, false, false)]   // End after the run has ended some other way: nothing to end
    public async Task A_halt_is_recorded_before_its_dialog_and_answered_from_it(bool answer, bool canEnd, bool debug, bool ends)
    {
        var at = new ErrorLocation("Form1", 2);
        var recordedFirst = false;
        _windowManager.ShowDialog(Arg.Any<IDialog>()).Returns(_ =>
        {
            recordedFirst = _sut.RuntimeErrors.Last?.Message == "Division by zero";
            return Task.FromResult(answer);
        });
        _runnerService.CanEndProject.Returns(canEnd);

        var answered = await _runnerService.HaltHost!(new RunFailure("Division by zero", at));

        answered.Should().Be(debug);
        recordedFirst.Should().BeTrue("stop_project and shutdown_ide close the dialog");
        _sut.RuntimeErrors.Last!.Value.Where.Should().Be(at);
        _ = _windowManager.Received(1).ShowDialog(
            Arg.Is<HexIDE.Forms.ViewModels.RuntimeErrorViewModel>(vm => vm.ErrorText == "Division by zero" && vm.CanDebug(null)));
        if (ends)
            _runnerService.Received(1).EndProject();
        else
            _runnerService.DidNotReceive().EndProject();
    }

    // --- The runtime-error dialog (#600) ---

    [AvaloniaTheory]
    [InlineData(true, true, true)]     // End pressed while a run is going: the run ends
    [InlineData(false, true, false)]   // closed by code, not by a person: nothing ends
    [InlineData(true, false, false)]   // End after the run has ended some other way: nothing to end
    public void The_runtime_error_dialog_ends_the_run_only_through_End(bool answer, bool canEnd, bool ends)
    {
        _windowManager.ShowDialog(Arg.Any<IDialog>()).Returns(answer);
        _runnerService.CanEndProject.Returns(canEnd);

        // An error in an event procedure, which leaves the run going: the one dialog whose End has a run to end. A run
        // that failed or never started has its own test below.
        _runnerService.ErrorMet += Raise.Event<System.Action<RunFailure>>(new RunFailure("Run-time error '5'", null));

        if (ends)
            _runnerService.Received(1).EndProject();
        else
            _runnerService.DidNotReceive().EndProject();
        _sut.RuntimeErrors.Last.Should().NotBeNull("the error is recorded whatever the dialog answers");
    }

    [Fact]
    public void Only_End_closes_the_runtime_error_dialog_answering_true()
    {
        var vm = new HexIDE.Forms.ViewModels.RuntimeErrorViewModel("Run-time error '5'");
        var answers = new List<bool>();
        vm.CloseRequested += answers.Add;

        vm.Continue();
        vm.End();
        vm.Debug();
        vm.Help();

        answers.Should().Equal(false, true, false, false);
    }

    // --- A run that something ended (#754) ---

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_run_that_ended_or_never_started_is_shown_and_End_on_its_dialog_ends_no_later_run(bool runFailed)
    {
        const string text = "HexIDE does not implement this yet:\n\nAppActivate not implemented";
        var dialog = new TaskCompletionSource<bool>();
        _windowManager.ShowDialog(Arg.Any<IDialog>()).Returns(dialog.Task);
        _runnerService.CanEndProject.Returns(false);

        if (runFailed)
            _runnerService.RunFailed += Raise.Event<System.Action<string>>(text);
        else
            _runnerService.StartFailed += Raise.Event<System.Action<string>>(text);

        _sut.RuntimeErrors.Last.Should().NotBeNull();
        _sut.RuntimeErrors.Last!.Value.Message.Should().Be(text);
        _windowManager.Received(1).ShowDialog(
            Arg.Is<HexIDE.Forms.ViewModels.RuntimeErrorViewModel>(vm => vm.ErrorText == text));

        // While the dialog is up, a later run starts, as run_project can do. End on the stale dialog must not end it:
        // nothing of the run the dialog is about is still running.
        _runnerService.CanEndProject.Returns(true);
        dialog.SetResult(true);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        _runnerService.DidNotReceive().EndProject();
    }

    [AvaloniaFact]
    public void A_compile_error_at_start_with_a_location_still_offers_only_End()
    {
        // #3960 adds metadata; #833 leaves pre-start compile errors on this failed-start route.
        const string text = "Compile error:\n\n+= isn't part of VB6, VBA or VBScript, so this interpreter doesn't run it.";
        var at = new ErrorLocation("Module1", 3);
        _runnerService.FailureLocation.Returns(at);
        _localization.GetString("Str.ProjectRunner.CompileErrorLocation").Returns("in {0}, line {1}");

        _runnerService.StartFailed += Raise.Event<System.Action<string>>(text);

        _sut.RuntimeErrors.Last!.Value.Where.Should().Be(at);
        _windowManager.Received(1).ShowDialog(
            Arg.Is<HexIDE.Forms.ViewModels.RuntimeErrorViewModel>(vm => vm.ErrorText == text + "\nin Module1, line 3"
                && vm.CanEnd(null) && !vm.CanContinue(null) && !vm.CanDebug(null) && !vm.CanHelp(null)));
    }

    [AvaloniaFact]
    public void F5_on_a_Sub_Main_that_reaches_something_unimplemented_shows_the_person_why()
    {
        // From the start call to what the person is shown, with a real runner between them. Before #754 this
        // run ended in the log: no dialog, and nothing for get_last_runtime_error to return.
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Sub Main()\r\n    AppActivate \"Notepad\"\r\nEnd Sub\r\n");
        project.AddModule(module);
        project.StartsAtSubMain = true;
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString("Str.ProjectRunner.NotImplementedYet").Returns("Not implemented yet: {0}");
        var runner = TestRunners.WithInterpreter(_eventBus, _windowManager, _projectManager, localization,
            new HexIDE.Runtime.Debugging.DebugController(), Substitute.For<HexIDE.Debugging.IBreakpointService>(),
            new HexIDE.Debugging.WatchService(), new HexIDE.Debugging.RunScope());
        var sut = Build(runner);

        runner.RunProject(project);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var recorded = sut.RuntimeErrors.Last;
        recorded.Should().NotBeNull("get_last_runtime_error reads this");
        recorded!.Value.Message.Should().StartWith("Not implemented yet: ").And.Contain("AppActivate");
        _windowManager.Received(1).ShowDialog(
            Arg.Is<HexIDE.Forms.ViewModels.RuntimeErrorViewModel>(vm => vm.ErrorText == recorded.Value.Message));
        runner.IsRunning.Should().BeFalse();
    }

    // A directive's chain is refused by an explicit-stack check whatever the thread (#1930). A module Const's chain is
    // evaluated, and raises Error 28 only where the stack would overflow: ExpressionDepthGuardTests covers that on a 1 MiB
    // thread (#3243). Here, on the IDE's 64 MiB stack the tests now run programs with (#6034), F5 runs it, as the IDE does.
    [AvaloniaTheory]
    [InlineData("#If {0} Then\n#End If\n", 1)]
    [InlineData("Const X = {0}\n", 0)]
    public void F5_on_a_long_chain_survives_and_reports_only_what_it_refuses(string declaration, int failureCount)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode(string.Format(declaration, string.Join(" + ", System.Linq.Enumerable.Repeat("1", 10000)))
            + "Sub Main()\nEnd Sub\n");
        project.AddModule(module);
        project.StartsAtSubMain = true;
        var runner = TestRunners.WithInterpreter(_eventBus, _windowManager, _projectManager,
            Substitute.For<ILocalizationService>(), new HexIDE.Runtime.Debugging.DebugController(),
            Substitute.For<HexIDE.Debugging.IBreakpointService>(), new HexIDE.Debugging.WatchService(),
            new HexIDE.Debugging.RunScope());
        var failures = new List<string>();
        runner.StartFailed += failures.Add;
        runner.RunFailed += failures.Add;

        runner.RunProject(project);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        failures.Should().HaveCount(failureCount);
        runner.IsRunning.Should().BeFalse();
    }

    // --- Breakpoints from the main window (the interpreter-debugger delta's restated scenarios) ---

    /// <summary>A code window on a module of the given project, keeping its marks in <paramref name="breakpoints"/>.</summary>
    private static HexIDE.Forms.ViewModels.CodeEditorViewModel CodeWindow(
        ProjectDefinition project, string name, HexIDE.Debugging.IBreakpointService breakpoints,
        ModuleKind? kind = ModuleKind.StandardModule)
    {
        var module = new ModuleDefinition(project, name, kind ?? ModuleKind.StandardModule);
        module.UpdateCode("Option Explicit\r\n\r\nSub Main()\r\n    Debug.Print 1\r\nEnd Sub\r\n");
        if (kind is ModuleKind.UserControl or ModuleKind.PropertyPage)
            module.UpdateFormPart(FormDefinition.NewDesignerHalf(project,
                HexIDE.Runtime.Components.FormComponentClass.ForRoot(
                    kind == ModuleKind.UserControl ? "VB.UserControl" : "VB.PropertyPage"), name,
                kind == ModuleKind.UserControl ? "VB.UserControl" : "VB.PropertyPage"));
        if (kind is not null) project.AddModule(module);
        var eventBus = Substitute.For<IEventBus>();
        eventBus.Subscribe<HexIDE.Events.CreateOrNavigateToSubEvent>(Arg.Any<Action<HexIDE.Events.CreateOrNavigateToSubEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<HexIDE.Events.ApplyAllUnsavedChangesEvent>(Arg.Any<Action<HexIDE.Events.ApplyAllUnsavedChangesEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<HexIDE.Events.FormUnloadedEvent>(Arg.Any<Action<HexIDE.Events.FormUnloadedEvent>>()).Returns(Substitute.For<IDisposable>());
        var code = new HexIDE.Forms.ViewModels.CodeEditorViewModel(
            Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(), Substitute.For<IProjectService>(), eventBus,
            Substitute.For<ILspClient>(), Substitute.For<ISettingsService>(), Substitute.For<IStatusBarService>(),
            Substitute.For<HexIDE.Bookmarks.IBookmarkService>(), breakpoints,
            Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(), Substitute.For<HexIDE.Debugging.IRunScope>(),
            Substitute.For<ILocalizationService>());
        if (kind is not null) return code.Initialize(module);
        var form = new FormDefinition(project, HexIDE.Runtime.Components.FormComponentClass.Instance, name);
        project.AddForm(form);
        return code.Initialize(form);
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(ModuleKind.StandardModule)]
    [InlineData(ModuleKind.ClassModule)]
    [InlineData(ModuleKind.UserControl)]
    [InlineData(ModuleKind.PropertyPage)]
    [InlineData(null)]
    public void FocusedProjectUtil_CodeWindowUsesItsOwningProject(ModuleKind? kind)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "First");
        var startup = new ProjectDefinition(VBProjectType.EXE, "Startup");
        _projectManager.LoadedProjects.Returns(new List<ProjectDefinition> { project, startup });
        _projectManager.StartupProject.Returns(startup);
        using var code = CodeWindow(project, "Member1", new HexIDE.Debugging.BreakpointService(), kind);
        var dock = Substitute.For<IDocumentDockService>();
        var focus = new FocusedProjectUtil(dock, _projectManager);

        dock.ActiveDocument.Returns(code);
        dock.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(dock,
            new PropertyChangedEventArgs(nameof(IDocumentDockService.ActiveDocument)));

        focus.FocusedProject.Should().BeSameAs(project);
        focus.FocusedOrStartupProject.Should().BeSameAs(project);
        focus.FocusedForm.Should().BeSameAs(code.FormDefinition);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void AddModule_FromModuleCodeWindowAddsToItsOwningProject()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "First");
        var startup = new ProjectDefinition(VBProjectType.EXE, "Startup");
        _projectManager.LoadedProjects.Returns(new List<ProjectDefinition> { project, startup });
        _projectManager.StartupProject.Returns(startup);
        using var code = CodeWindow(project, "Module1", new HexIDE.Debugging.BreakpointService());
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(code);
        var focus = new FocusedProjectUtil(dock, _projectManager);
        _projectService.NextFreeModuleName(Arg.Any<ProjectDefinition>(), ModuleKind.StandardModule).Returns("Module2");
        _projectService.AddNewModule(Arg.Any<ProjectDefinition>(), "Module2", ModuleKind.StandardModule)
            .Returns(ci =>
            {
                var owner = ci.Arg<ProjectDefinition>();
                var module = new ModuleDefinition(owner, "Module2", ModuleKind.StandardModule);
                owner.AddModule(module);
                return Task.FromResult(module);
            });
        var shell = Build(_runnerService, dock, focus: focus);

        shell.AddModuleCommand.Execute(null);

        project.Modules.Should().Contain(m => m.Name == "Module2");
        startup.Modules.Should().BeEmpty();
    }

    // A program goes on when its project is closed (#8483), and can stop after that. Nothing asks about what's typed in a window of a
    // project that isn't open, and nothing saves it.
    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void A_stop_opens_code_only_while_its_project_is_open(bool open, bool inForm)
    {
        var running = TestHelpers.CreateProject("Running");
        var form = new FormDefinition(running, HexIDE.Runtime.Components.FormComponentClass.Instance, "Form1");
        var module = new ModuleDefinition(running, "Module1", ModuleKind.StandardModule);
        running.AddForm(form);
        running.AddModule(module);
        var other = TestHelpers.CreateProject("Other");
        _projectManager.LoadedProjects.Returns(open ? [running, other] : [other]);
        _projectManager.StartupProject.Returns(other);
        _runnerService.RunningProject.Returns(running);
        var stop = new HexIDE.Runtime.Debugging.StoppedInfo(HexIDE.Runtime.Debugging.StopReason.Breakpoint, inForm ? "Form1" : "Module1", 3);
        var debug = Substitute.For<HexIDE.Runtime.Debugging.IDebugController>();
        debug.CurrentStop.Returns(stop);
        var editors = Substitute.For<IEditorService>();
        var sut = Build(_runnerService, editor: editors, debug: debug);

        debug.Stopped += Raise.Event<System.Action<HexIDE.Runtime.Debugging.StoppedInfo>>(stop);
        sut.ShowNextStatement();

        editors.Received(open && inForm ? 2 : 0).EditCode(form);
        editors.Received(open && !inForm ? 2 : 0).EditCode(module);
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SetNextStatement_refuses_a_document_outside_the_running_project(bool noRun)
    {
        var running = new ProjectDefinition(VBProjectType.EXE, "P");
        using var runningCode = CodeWindow(running, "Module1", new HexIDE.Debugging.BreakpointService());
        using var otherCode = CodeWindow(new ProjectDefinition(VBProjectType.EXE, "P"), "Module1",
            new HexIDE.Debugging.BreakpointService());
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(otherCode);
        _runnerService.RunningProject.Returns(noRun ? null : running);
        var sut = Build(_runnerService, dock);
        _localization.GetString("Str.Debug.SetNextStatement.Refused").Returns("localized refusal");

        sut.SetNextStatement();

        _runnerService.DidNotReceive().SetNextStatementProject(Arg.Any<DocumentIdentity>(), Arg.Any<int>());
        _windowManager.Received(1).MessageBox("localized refusal", Arg.Any<string?>(),
            Arg.Any<MessageBoxButtons>(), MessageBoxIcon.Information);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void SetNextStatement_passes_the_running_documents_name_and_caret_line()
    {
        var running = new ProjectDefinition(VBProjectType.EXE, "P");
        using var code = CodeWindow(running, "Utilities", new HexIDE.Debugging.BreakpointService());
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(code);
        _runnerService.RunningProject.Returns(running);
        _runnerService.SetNextStatementProject(Arg.Any<DocumentIdentity>(), Arg.Any<int>()).Returns((true, false));
        var sut = Build(_runnerService, dock);
        code.CaretOffset = code.Document.Text.IndexOf("Debug.Print", StringComparison.Ordinal);

        sut.SetNextStatement();

        _runnerService.Received(1).SetNextStatementProject(code.Identity, code.Document.GetLineByOffset(code.CaretOffset).LineNumber);
        _windowManager.DidNotReceiveWithAnyArgs().MessageBox(default!, default, default, default);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void TogglingABreakpointOnTheCaretLine()
    {
        // F9 and Debug > Toggle Breakpoint both run the main window's ToggleBreakpoint (MainView.axaml binds the
        // command they share to it). It toggles the active code window's caret line, counted from the top of the
        // file, and toggling it again removes the breakpoint. The gutter's click and the dot it draws are
        // MarkGutterOnReadOnlyLineTests'.
        var breakpoints = new HexIDE.Debugging.BreakpointService();
        var dock = Substitute.For<IDocumentDockService>();
        using var code = CodeWindow(new ProjectDefinition(VBProjectType.EXE, "P"), "Module1", breakpoints);
        dock.ActiveDocument.Returns(code);
        var sut = Build(_runnerService, dock, breakpoints);
        code.CaretOffset = code.Document.Text.IndexOf("Debug.Print", StringComparison.Ordinal);
        var line = code.Document.GetLineByOffset(code.CaretOffset).LineNumber;
        line.Should().Be(5, "the premise: the Attribute VB_Name line is line 1, so the statement is line 5");

        sut.ToggleBreakpoint();

        breakpoints.GetBreakpoints(code.Identity).Should().Equal(line);

        sut.ToggleBreakpoint();

        breakpoints.GetBreakpoints(code.Identity).Should().BeEmpty("toggling again removes it");
    }

    [AvaloniaFact]
    public async Task ToggleBreakpointDoesNotReachACarriedFile()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        using var editor = new RelatedDocumentEditorViewModel(Substitute.For<ILspClient>(), _windowManager,
            Substitute.For<ILocalizationService>(), _settingsService, editors: null)
            .Initialize(new RelatedDocumentDefinition(project, "notes.txt"));
        editor.Document.Text = "Sub Main()\n    Dim x As Long\nEnd Sub".ReplaceLineEndings();
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(editor);
        var breakpoints = Substitute.For<HexIDE.Debugging.IBreakpointService>();
        var sut = Build(_runnerService, dock, breakpoints);

        sut.ToggleBreakpointCommand.CanExecute(null).Should().BeFalse();
        sut.ToggleBreakpoint();

        breakpoints.DidNotReceiveWithAnyArgs().Toggle(default!, default);
        await _windowManager.DidNotReceiveWithAnyArgs().MessageBox(default!);
    }

    [Vb6Format]
    [AvaloniaFact]
    public void ClearingEveryBreakpointInTheProject()
    {
        // Ctrl+Shift+F9 and Debug > Clear All Breakpoints both run the main window's ClearAllBreakpoints. Every
        // document loses its breakpoints, in a second loaded project as well.
        var breakpoints = new HexIDE.Debugging.BreakpointService();
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        using var first = CodeWindow(project, "Module1", breakpoints);
        using var second = CodeWindow(project, "Module2", breakpoints);
        using var elsewhere = CodeWindow(new ProjectDefinition(VBProjectType.EXE, "Q"), "Module1", breakpoints);
        first.ToggleBreakpoint(4).Should().BeTrue();
        second.ToggleBreakpoint(5).Should().BeTrue();
        elsewhere.ToggleBreakpoint(4).Should().BeTrue();
        var sut = Build(_runnerService, Substitute.For<IDocumentDockService>(), breakpoints);

        sut.ClearAllBreakpoints();

        breakpoints.GetBreakpoints(first.Identity).Should().BeEmpty();
        breakpoints.GetBreakpoints(second.Identity).Should().BeEmpty();
        breakpoints.GetBreakpoints(elsewhere.Identity).Should().BeEmpty();
    }

    // --- Tool windows tabbed in one dock: hiding one leaves the rest (#2362) ---

    // The Properties window dragged into the Toolbox's dock, as a person can since #2239, so the two are tabs of one dock.
    private (Dock.Model.Core.IDock Shared, Dock.Model.Core.IDockable Toolbox, Dock.Model.Core.IDockable Properties) TabPropertiesWithToolbox()
    {
        var factory = _sut.Layout.Factory!;
        var toolbox = (Dock.Model.Core.IDockable)_sut.ToolBox;
        var properties = (Dock.Model.Core.IDockable)_sut.Properties;
        var shared = (Dock.Model.Core.IDock)toolbox.Owner!;
        factory.MoveDockable((Dock.Model.Core.IDock)properties.Owner!, shared, properties, toolbox);
        shared.VisibleDockables.Should().Contain([toolbox, properties]);
        return (shared, toolbox, properties);
    }

    [AvaloniaFact]
    public void Hiding_a_tool_tabbed_with_another_closes_it_alone()
    {
        var (shared, toolbox, _) = TabPropertiesWithToolbox();

        var (error, note) = _sut.SetToolWindowVisible("Properties", false);

        error.Should().BeNull();
        note.Should().Be("Properties is now hidden.");
        var windows = _sut.GetToolWindows();
        windows.Single(t => t.Name == "Properties").Visible.Should().BeFalse();
        windows.Single(t => t.Name == "Toolbox").Visible.Should().BeTrue();
        shared.VisibleDockables.Should().ContainSingle().Which.Should().BeSameAs(toolbox);
    }

    [AvaloniaFact]
    public void A_hidden_tool_shows_again_and_the_reply_says_when_nothing_changed()
    {
        TabPropertiesWithToolbox();
        _sut.SetToolWindowVisible("Properties", false);

        _sut.SetToolWindowVisible("properties", true).Should().Be(((string?)null, "Properties is now shown."));
        _sut.GetToolWindows().Where(t => t.Name is "Properties" or "Toolbox").Should().OnlyContain(t => t.Visible);
        _sut.SetToolWindowVisible("Properties", true).Note.Should().Be("Properties is now shown, as it was already.");
    }
}
