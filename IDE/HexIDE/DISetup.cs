using HexIDE.Forms.ViewModels;
using HexIDE.Debugging;
using HexIDE.Runtime.Debugging;
using HexIDE.Conversations;
using System;
using Pure.DI;
using System.Diagnostics;
using HexIDE.Addins;
using HexIDE.Bookmarks;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Sidecar;
using HexIDE.Infrastructure;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Keymaps;
using HexIDE.Localization;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Themes;
using HexIDE.Tools;
using HexIDE.Tools.ObjectBrowser;
using HexIDE.Tools.LanguageServers;
using HexIDE.Tools.TranslationEditor;
using HexIDE.VisualDesigner;
using Microsoft.Extensions.Logging;
using static Pure.DI.Lifetime;

namespace HexIDE;

public partial class DISetup
{
    private static IWorkspaceArtifactProviderRegistry CreateArtifactProviders() =>
        new WorkspaceArtifactProviderRegistry([new HexIDE.Lsp.Providers.ClangdCompilationDatabaseProvider(),
            new HexIDE.Lsp.Providers.RdcoreProjectProvider()]);

    private static WorkspaceArtifactService CreateArtifacts(ILspWorkspace workspace,
        IWorkspaceArtifactProviderRegistry providers, IWindowManager windows,
        ILocalizationService localization, ILoggerFactory loggerFactory, ConversationLog capture) =>
        new((IWorkspaceArtifactWorkspace)workspace, providers, new WorkspaceArtifactConsent(windows, localization),
            loggerFactory.CreateLogger<WorkspaceArtifactService>(),
            System.IO.Path.Combine(UserDataPath.Directory, "lsp-artifact-ownership.json"), capture,
            new HexIDE.IDE.TypeLibraryNames());

    [Conditional("DI")]
    static void Setup() =>
        DI.Setup()
            // A second view model would move the singleton panes into its own layout (#4587).
            .Bind<MainViewViewModel>().As(Singleton).To<MainViewViewModel>()
            .Bind<ILogFolderOpener>().As(Singleton).To<PlatformLogFolderOpener>()
            .Bind().As(Singleton).To<ToolBoxToolViewModel>()
            // Preserve the runtime constructor: 2.5.7 otherwise selects the previewer-only overload (#4213).
            .Bind<FormEditViewModel>().To(ctx =>
            {
                ctx.Inject<ToolBoxToolViewModel>(out var toolbox);
                ctx.Inject<IEventBus>(out var events);
                ctx.Inject<IProjectService>(out var projects);
                ctx.Inject<IEditorService>(out var editors);
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<ISettingsService>(out var settings);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<RunEngineForwarder>(out var runEngine);
                return new FormEditViewModel(toolbox, events, projects, editors, windows, settings, localization)
                {
                    RunEngine = runEngine,
                };
            })
            .Bind().As(Singleton).To<PropertiesToolViewModel>()
            .Bind().As(Singleton).To(ctx =>
            {
                ctx.Inject<IProjectManager>(out var projectManager);
                ctx.Inject<IEventBus>(out var eventBus);
                ctx.Inject<IProjectService>(out var projectService);
                ctx.Inject<IEditorService>(out var editorService);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<ArchiveProjectService>(out var archives);
                ctx.Inject<RunScope>(out var scope);
                return new ProjectToolViewModel(scope, projectManager, eventBus, projectService, editorService, localization, archives);
            })
            .Bind().As(Singleton).To<FormLayoutToolViewModel>()
            .Bind<FindReferencesToolViewModel>().As(Singleton).To<FindReferencesToolViewModel>()
            .Bind<CallHierarchyToolViewModel>().As(Singleton).To<CallHierarchyToolViewModel>()
            .Bind<TypeHierarchyToolViewModel>().As(Singleton).To<TypeHierarchyToolViewModel>()
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here, not composed: its optional debugger would double Pure.DI's search, which is at its limit (#4204).
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<HexIDE.Runtime.Debugging.IDebugController>(out var debugger);
                ctx.Inject<HexIDE.Debugging.ExternalDebugService>(out var external);
                return new ImmediateToolViewModel(localization, debugger, external);
            })
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here, not composed: its optional debugger would double Pure.DI's search, which is at its limit (#4204).
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<HexIDE.Runtime.Debugging.IDebugController>(out var debugger);
                ctx.Inject<HexIDE.Debugging.ExternalDebugService>(out var external);
                return new LocalsToolViewModel(localization, debugger, external);
            })
            .Bind().As(Singleton).To<OutlineToolViewModel>()
            .Bind<WatchesToolViewModel>().As(Singleton).To(ctx =>
            {
                // Make the optional debugger dependency explicit instead of expanding constructor alternatives.
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<HexIDE.Debugging.WatchService>(out var watches);
                ctx.Inject<HexIDE.Runtime.Debugging.IDebugController>(out var debugger);
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<HexIDE.Debugging.ExternalDebugService>(out var external);
                ctx.Inject<WatchDialogContextSource>(out var contexts);
                return new WatchesToolViewModel(localization, watches, debugger, windows, external) { DialogContextSource = contexts };
            })
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here, not composed: its optional debugger would double Pure.DI's search, which is at its limit (#4204).
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<HexIDE.Runtime.Debugging.IDebugController>(out var debugger);
                ctx.Inject<HexIDE.Debugging.ExternalDebugService>(out var external);
                return new CallStackToolViewModel(localization, debugger, external);
            })
            .Bind().As(Singleton).To<RecentEditHistory>()
            .Bind().As(Singleton).To<RecentEditsToolViewModel>()
            .Bind<CodeEditorViewModel>().To(ctx =>
            {
                // Keep optional debugger dependencies explicit, as for the Watches pane above.
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<IEditorService>(out var editors);
                ctx.Inject<IProjectService>(out var projects);
                ctx.Inject<IEventBus>(out var events);
                ctx.Inject<ILspClient>(out var lsp);
                ctx.Inject<ISettingsService>(out var settings);
                ctx.Inject<IStatusBarService>(out var status);
                ctx.Inject<HexIDE.Bookmarks.IBookmarkService>(out var bookmarks);
                ctx.Inject<HexIDE.Debugging.IBreakpointService>(out var breakpoints);
                ctx.Inject<HexIDE.Runtime.Debugging.IDebugController>(out var debugger);
                ctx.Inject<HexIDE.Debugging.IRunScope>(out var run);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<HexIDE.Debugging.ExternalDebugService>(out var external);
                ctx.Inject<CallStackToolViewModel>(out var stack);
                ctx.Inject<RecentEditHistory>(out var recentEdits);
                ctx.Inject<HexIDE.Language.ILanguageEditing>(out var languageEditing);
                return new CodeEditorViewModel(windows, editors, projects, events, lsp, settings, status,
                    bookmarks, breakpoints, debugger, run, localization, external, stack, recentEdits, languageEditing);
            })
            .Bind().As(Singleton).To<ColorPaletteToolViewModel>()
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here for the declarations it lists when no language server answers, which a language's owner
                // registers (#5403): a constructor parameter would reach the twenty-six places tests make one.
                ctx.Inject<IProjectManager>(out var projects);
                ctx.Inject<ILspClient>(out var lsp);
                ctx.Inject<IEditorService>(out var editors);
                ctx.Inject<IComponentRegistry>(out var components);
                ctx.Inject<ITypeLibraryService>(out var typeLibraries);
                ctx.Inject<IFocusedProjectUtil>(out var focused);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<HexIDE.Lsp.ILanguageConnectionRegistry>(out var connections);
                ctx.Inject<HexIDE.Language.ILanguageEditing>(out var languageEditing);
                ctx.Inject<AddinObjectBrowserLibraryService>(out var addinLibraries);
                return new ObjectBrowserToolViewModel(projects, lsp, editors, components, typeLibraries, focused, localization,
                    connections) { LanguageEditing = languageEditing, AddinLibraries = addinLibraries };
            })
            .Bind().As(Singleton).To<TranslationEditorViewModel>()
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here, not composed: its optional parameters would double Pure.DI's search, which is at its limit (#4204).
                ctx.Inject<ILanguageConnectionRegistry>(out var registry);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<ConversationLog>(out var capture);
                ctx.Inject<IEventBus>(out var events);
                ctx.Inject<HexIDE.Redaction.Pseudonymiser>(out var pseudonyms);
                ctx.Inject<IProjectManager>(out var projects);
                ctx.Inject<LanguageServerEditorStore>(out var editorStore);
                ctx.Inject<ILspWorkspace>(out var workspace);
                ctx.Inject<LanguageServerTrial>(out var trial);
                return new LanguageServersToolViewModel(registry, localization, capture, events, pseudonyms, projects, editorStore, workspace, trial);
            })
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here, not composed: its optional parameters would double Pure.DI's search, which is at its limit (#4204).
                ctx.Inject<ILanguageConnectionRegistry>(out var registry);
                ctx.Inject<ILspClient>(out var client);
                ctx.Inject<IDocumentDockService>(out var documents);
                ctx.Inject<IEditorService>(out var editors);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<IProjectManager>(out var projects);
                return new HexIDE.Tools.Diagnostics.DiagnosticsToolViewModel(registry, client, documents, editors, localization, projects);
            })
            .Bind().As(Singleton).To<HexIDE.Tools.ProtocolInspector.ProtocolInspectorToolViewModel>()
            .Bind().As(Singleton).To(ctx =>
            {
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<HexIDE.Looks.LookService>(out var looks);
                return new WindowManager(localization) { Looks = looks };
            })
            .Bind().As(Singleton).To(_ => new HexIDE.Looks.LookStartMark(() => UserDataPath.For("look-starts")))
            .Bind().As(Singleton).To<HexIDE.Looks.LookService>()
            .Bind().As(Singleton).To(ctx =>
            {
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<ILocalizationService>(out var localization);
                // The baselines say whether a file still holds what HexIDE read, before a Yes removes its mark (#7511).
                ctx.Inject<IFileBaselineStore>(out var baselines);
                return new CodeTrust(windows, localization, baselines: baselines);
            })
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here, not composed: its optional parameters would double Pure.DI's search, which is at its limit (#4204).
                ctx.Inject<IEditorService>(out var editorService);
                ctx.Inject<IEventBus>(out var eventBus);
                ctx.Inject<Func<ILspClient>>(out var lspClient);
                return new ProjectManager(editorService, eventBus, lspClient);
            })
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here, not composed: its optional parameters would double Pure.DI's search, which is at its limit (#4204).
                ctx.Inject<IDocumentDockService>(out var documentDock);
                ctx.Inject<Func<CodeEditorViewModel>>(out var codeEditors);
                ctx.Inject<Func<RelatedDocumentEditorViewModel>>(out var relatedDocuments);
                ctx.Inject<Func<ProjectDocumentViewModel>>(out var projectDocuments);
                ctx.Inject<Func<FormEditViewModel>>(out var formEditors);
                ctx.Inject<Func<IProjectManager>>(out var projectManager);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<IEventBus>(out var events);
                ctx.Inject<Func<IProjectService>>(out var projects);
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<Func<IProjectRunnerService>>(out var runners);
                ctx.Inject<IStatusBarService>(out var status);
                ctx.Inject<IRunScope>(out var scope);
                var prompts = new ServerMessagePrompt(() => runners().IsRunning || windows.IsNativeDialogOpen);
                var navigation = new ServerDocumentNavigation(prompts, localization,
                    (uri, _) => Avalonia.Controls.TopLevel.GetTopLevel(Static.MainView)!.Launcher.LaunchUriAsync(uri));
                return new EditorService(windows, scope, documentDock, codeEditors, relatedDocuments, projectDocuments, formEditors,
                    projectManager, localization, events, projects,
                    target => navigation.ShowExternalAsync(Distribution.DisplayName, target, default), status)
                {
                    CarriedFileRecoveryRoot = UserDataPath.For("project-recovery"),
                };
            })
            .Bind().As(Singleton).To<DockFactoryReference>()
            .Bind().As(Singleton).To<HexIDE.Printing.PrintedDocumentsViewModel>()
            // Built here, not composed: its optional parameter would double Pure.DI's search, which is at its limit (#4204).
            .Bind<IProgramHost>().As(Singleton).To(ctx =>
            {
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<HexIDE.Printing.PrintedDocumentsViewModel>(out var printedDocuments);
                return new ProgramHost(windows, localization, printedDocuments);
            })
            // The engine an owner registers through the host (#5616): the Basic provider's, which brings its own debugger.
            .Bind().As(Singleton).To(ctx =>
            {
                ctx.Inject<IProgramHost>(out var programHost);
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<ISettingsService>(out var settings);
                return new AddinRunEngineService(programHost, windows, settings);
            })
            .Bind<IRunEngine>().Bind().As(Singleton).To<RunEngineForwarder>()
            // Each language's editing helpers, which its owner registers through the host (#5403): the Basic provider's for vb6.
            .Bind<HexIDE.Language.ILanguageEditing>().Bind().As(Singleton).To<HexIDE.Addins.AddinLanguageEditingService>()
            .Bind<IDocumentDockService>().As(Singleton).To<DocumentDockService>()
            .Bind().As(Singleton).To<MainViewViewModel.DockFactory>()
            .Bind().As(Singleton).To<EventBus>()
            .Bind().As(Singleton).To(ctx =>
            {
                ctx.Inject<IEventBus>(out var eventBus);
                ctx.Inject<IProjectManager>(out var projectManager);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<IDebugController>(out var debugController);
                ctx.Inject<IBreakpointService>(out var breakpointService);
                ctx.Inject<WatchService>(out var watchService);
                ctx.Inject<RunScope>(out var runScope);
                ctx.Inject<IRunEngine>(out var runEngine);
                ctx.Inject<ExternalDebugService>(out var externalDebugger);
                ctx.Inject<HexIDE.Projects.ArchiveProjectService>(out var archives);
                ctx.Inject<HexIDE.Debugging.DebugLaunchService>(out var debugLaunches);
                ctx.Inject<HexIDE.Debugging.IRunChoiceStore>(out var runChoices);
                ctx.Inject<IStatusBarService>(out var statusBar);
                ctx.Inject<CodeTrust>(out var trust);
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<ContributedProjects>(out var contributed);
                ctx.Inject<IVb6ToolchainService>(out var toolchainBuilder);
                // Through a Func: the project service is composed after the runner. It saves an external session's edits
                // before a resume (#7616).
                ctx.Inject<Func<IProjectService>>(out var projects);
                return new ProjectRunnerService(eventBus, projectManager, localization, debugController, breakpointService, watchService, runScope, runEngine,
                    contributed, toolchainBuilder, externalDebugger, archives,
                    debugLaunches, runChoices, statusBar, trust, new HexIDE.Debugging.RunnerQuestion(windows, localization), projects);
            })
            .Bind<RelatedDocumentEditorViewModel>().To(ctx =>
            {
                // Built here, not composed: its optional debugger would double Pure.DI's search (#4204). A new one each time, as before.
                ctx.Inject<ILspClient>(out var lspClient);
                ctx.Inject<IWindowManager>(out var windowManager);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<ISettingsService>(out var settings);
                ctx.Inject<Func<IEditorService>>(out var editors);
                ctx.Inject<ExternalDebugService>(out var externalDebugger);
                return new RelatedDocumentEditorViewModel(lspClient, windowManager, localization, settings, editors, externalDebugger);
            })
            .Bind<NewProjectViewModel>().To(ctx =>
            {
                // Built here, not composed: its optional template service would double Pure.DI's search (#4204). A new one
                // each time, as before.
                ctx.Inject<IWindowManager>(out var windowManager);
                ctx.Inject<IRecentProjectsService>(out var recentProjects);
                ctx.Inject<ISettingsService>(out var settings);
                ctx.Inject<IProfileService>(out var profiles);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<AddinProjectTemplateService>(out var templates);
                return new NewProjectViewModel(windowManager, recentProjects, settings, profiles, localization, templates);
            })
            .Bind().As(Singleton).To(ctx =>
            {
                ctx.Inject<Func<NewProjectViewModel>>(out var newProjectVm);
                ctx.Inject<IWindowManager>(out var windowManager);
                ctx.Inject<IEventBus>(out var eventBus);
                ctx.Inject<IProjectManager>(out var projectManager);
                ctx.Inject<IRecentProjectsService>(out var recentProjects);
                ctx.Inject<IReferenceLibraryService>(out var referenceLibraryService);
                ctx.Inject<IUserSidecarService>(out var sidecar);
                ctx.Inject<IFileBaselineStore>(out var baselineStore);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<IHeaderRefresher>(out var headerRefresher);
                ctx.Inject<ArchiveProjectService>(out var archives);
                ctx.Inject<Func<ILspClient>>(out var lspClient);
                ctx.Inject<HexIDE.Projects.ContributedProjects>(out var contributed);
                ctx.Inject<IComponentRegistry>(out var componentRegistry);
                ctx.Inject<IDocumentDockService>(out var documents);
                ctx.Inject<AddinProjectTemplateService>(out var templates);
                ctx.Inject<CodeTrust>(out var trust);
                ctx.Inject<HexIDE.Projects.NetworkOutputConsent>(out var networkOutput);
                ctx.Inject<HexIDE.Projects.BuildGuard>(out var builds);
                ctx.Inject<HexIDE.Debugging.ProjectRunRecords>(out var runRecords);
                ctx.Inject<Func<IProjectRunnerService>>(out var runner);
                return new ProjectService(newProjectVm, windowManager, eventBus, projectManager, recentProjects, referenceLibraryService, sidecar, baselineStore, localization, headerRefresher, componentRegistry, archives, lspClient,
                    contributed, documents, templates, trust, HexIDE.Projects.OutsideSaveConsent.Profile, networkOutput, builds, runRecords, runner);
            })
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here, not composed: its optional parameters would double Pure.DI's search, which is at its limit (#4204).
                ctx.Inject<IDocumentDockService>(out var dock);
                ctx.Inject<IRecentProjectsService>(out var recent);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<HexIDE.Language.ILanguageEditing>(out var languageEditing);
                ctx.Inject<Func<ILspClient>>(out var lspClient);
                return new ArchiveProjectService(dock, recent, localization, windows, languageEditing, lspClient);
            })
            .Bind<IFileBaselineStore>().As(Singleton).To<FileBaselineStore>()
            // One per session, and it must be the same one everywhere: it holds no state itself, but the
            // three refresh triggers reach it through three different dependents (the save path, the file
            // watcher's reloader, and its own subscription to FormLayoutChangedEvent) and a second instance
            // would mean a second, silent subscription.
            .Bind<IHeaderRefresher>().As(Singleton).To<HeaderRefresher>()
            .Bind<IClock>().As(Singleton).To<SystemClock>()
            .Bind<IFileWatcherService>().As(Singleton).To<FileWatcherService>()
            // One per session: the run's recovery folder is made once, at start, and a second timer would back up twice.
            .Bind<HexIDE.Recovery.IRecoveryOffers>().As(Singleton).To<HexIDE.Recovery.RecoveryOffers>()
            .Bind<HexIDE.Recovery.IRecoveryService>().As(Singleton).To(ctx =>
            {
                ctx.Inject<IProjectService>(out var projects);
                ctx.Inject<IClock>(out var clock);
                return new HexIDE.Recovery.RecoveryService(projects, clock);
            })
            .Bind<ISettingsService>().As(Singleton).To(_ => new SettingsService())
            .Bind<IWindowStateService>().As(Singleton).To(ctx =>
            {
                ctx.Inject<ISettingsService>(out var settings);
                return new WindowStateService(settings);
            })
            .Bind<IStatusBarService>().As(Singleton).To<StatusBarService>()
            .Bind<IRecentProjectsService>().As(Singleton).To<RecentProjectsService>()
            .Bind<IBookmarkService>().As(Singleton).To<BookmarkService>()
            // Debugger: one breakpoint store + one watch store + one interpreter controller per IDE session.
            .Bind<HexIDE.Debugging.IBreakpointService>().As(Singleton).To<HexIDE.Debugging.BreakpointService>()
            .Bind().As(Singleton).To<HexIDE.Debugging.WatchService>()
            .Bind<HexIDE.Debugging.IRunScope>().Bind().As(Singleton).To(ctx =>
            {
                ctx.Inject<IRunEngine>(out var runEngine);
                return new HexIDE.Debugging.RunScope(runEngine);
            })
            .Bind<HexIDE.Runtime.Debugging.IDebugController>().As(Singleton).To<DebuggerForwarder>()
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here, not composed: its optional parameters would double Pure.DI's search, which is at its limit (#4204).
                ctx.Inject<ConversationLog>(out var capture);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<HexIDE.Debugging.IBreakpointService>(out var breakpoints);
                ctx.Inject<CodeTrust>(out var trust);
                ctx.Inject<IProjectManager>(out var projects);
                ctx.Inject<IWindowManager>(out var windows);
                return new HexIDE.Debugging.ExternalDebugService(capture, localization, breakpoints)
                {
                    Gate = new HexIDE.Debugging.DebugLaunchGate(trust, projects, HexIDE.Debugging.AdapterCommandConsent.Profile, windows, localization),
                };
            })
            // Kept in the user's profile, never the project's sidecar (#5922). Built here: the store has a constructor that
            // keeps nothing, for tests, and Pure.DI would otherwise choose between them.
            .Bind<HexIDE.Debugging.ProjectRunRecords>().As(Singleton).To(ctx => HexIDE.Debugging.ProjectRunRecords.InProfile())
            .Bind<HexIDE.Debugging.IRunChoiceStore>().As(Singleton).To(ctx =>
            {
                ctx.Inject<HexIDE.Debugging.ProjectRunRecords>(out var records);
                return new HexIDE.Debugging.RunChoiceStore(records);
            })
            // Bound, so the main view's optional parameter is given it rather than its default.
            .Bind().As(Singleton).To<HexIDE.Forms.ViewModels.RunWithMenuViewModel>()
            .Bind<HexIDE.Projects.IMakeChoiceStore>().As(Singleton).To(ctx =>
            {
                ctx.Inject<HexIDE.Debugging.ProjectRunRecords>(out var records);
                ctx.Inject<IEventBus>(out var events);
                var choices = new HexIDE.Projects.MakeChoiceStore(records);
                events.Subscribe<ProjectFileSavedEvent>(saved =>
                {
                    if (saved.Owner is ProjectDefinition project)
                        choices.Keep(project);
                });
                return choices;
            })
            .Bind().As(Singleton).To<HexIDE.Projects.ProjectToolchainMakes>()
            .Bind<HexIDE.Forms.ViewModels.MakeWithMenuViewModel>().As(Singleton).To<HexIDE.Forms.ViewModels.MakeWithMenuViewModel>()
            // The launches add-ins contribute for that session; F5 runs one only for a project whose user chose it.
            .Bind().As(Singleton).To(ctx =>
            {
                ctx.Inject<HexIDE.Debugging.ExternalDebugService>(out var debugger);
                ctx.Inject<ILoggerFactory>(out var loggerFactory);
                return new HexIDE.Debugging.DebugLaunchService(debugger, Static.Profile?.DefaultRunner,
                    loggerFactory.CreateLogger<HexIDE.Debugging.DebugLaunchService>());
            })
            .Bind<ILanguageConnectionRegistry>().As(Singleton).To<HexIDE.Debugging.ExternalDebugConnectionRegistry>()
            .Bind<IUserSidecarService>().As(Singleton).To(ctx =>
            {
                ctx.Inject<IBookmarkService>(out var bookmarks);
                ctx.Inject<HexIDE.Debugging.IBreakpointService>(out var breakpoints);
                ctx.Inject<IProjectManager>(out var projectManager);
                ctx.Inject<HexIDE.Debugging.IRunChoiceStore>(out var runChoices);
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<ILocalizationService>(out var localization);
                return new UserSidecarService(bookmarks, breakpoints, projectManager, runChoices)
                {
                    RecoveryRoot = UserDataPath.For("project-recovery"),
                    Choose = candidates => ProjectLocalStateChoice.Ask(windows, localization, candidates),
                    // Posted: the service calls this under its lock, from whichever thread is saving.
                    Unavailable = (project, statePath) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                        _ = ProjectLocalStateChoice.SidecarUnavailable(windows, localization, project, statePath))
                };
            })
            .Bind<IFindReplaceService>().As(Singleton).To<FindReplaceService>()
            .Bind().As(Singleton).To(ctx =>
            {
                ctx.Inject<IDocumentDockService>(out var documentDockService);
                ctx.Inject<IProjectManager>(out var projectManager);
                ctx.Inject<ArchiveProjectService>(out var archives);
                return new FocusedProjectUtil(documentDockService, projectManager, archives);
            })
            .Bind<HexIDE.Projects.NetworkOutputConsent>().As(Singleton).To(_ => HexIDE.Projects.NetworkOutputConsent.Profile)
            .Bind<HexIDE.Projects.BuildGuard>().As(Singleton).To<HexIDE.Projects.BuildGuard>()
            .Bind<IVb6ToolchainService>().As(Singleton).To<Vb6ToolchainService>()
            .Bind<IReferenceLibraryService>().As(Singleton).To<ReferenceLibraryService>()
            .Bind<ITypeLibraryService>().As(Singleton).To<TypeLibraryService>()
            .Bind<IComponentRegistry, ComponentRegistry>().As(Singleton).To<ComponentRegistry>()
            // LSP
            .Bind<LanguageServerEditorStore>().As(Singleton).To(ctx =>
            {
                ctx.Inject<ILspServerLocator>(out var locator);
                ctx.Inject<ILoggerFactory>(out var loggerFactory);
                ctx.Inject<IWorkspaceArtifactProviderRegistry>(out var providers);
                var logger = loggerFactory.CreateLogger<LanguageServerConfigLoader>();
                ctx.Inject<ILspClient>(out var router);
                var store = new LanguageServerEditorStore(LanguageServerConfigLoader.DefaultFilePath(),
                    LanguageServerDefaults.For(locator, logger), logger, new LanguageServerCommandStore(), providers);
                store.Reloaded += async entries =>
                {
                    try
                    {
                        foreach (var entry in entries)
                            if (entry.Id is { } id)
                                await ((LspClientRegistry)router).UpdateServerSettingsAsync(id, entry.Settings);
                    }
                    catch (Exception ex) { logger.LogWarning(ex, "Could not update language server settings."); }
                };
                return store;
            })
            // The configuration, read exactly once for the session.
            //
            // It used to be read inside the router's own factory, which was fine until the capture needed
            // its limits: the capture is constructed first, so it would have had to read the file a second
            // time and the two reads could disagree about what the user wrote. One binding, two consumers.
            // Connection changes still take effect on restart; the entry store reloads server settings separately.
            .Bind<LanguageServerConfigResult>().As(Singleton).To(ctx =>
            {
                ctx.Inject<ILoggerFactory>(out var loggerFactory);
                ctx.Inject<IWorkspaceArtifactProviderRegistry>(out var providers);

                // No defaults: the bundled server is its provider's to register (#6215). The user's adjustment of its id is
                // kept, by the ids the grants reserve, and layered over it when the provider registers it.
                return new LanguageServerConfigLoader(
                        Static.LanguageServerConfigPath ?? LanguageServerConfigLoader.DefaultFilePath(),
                        loggerFactory.CreateLogger<LanguageServerConfigLoader>())
                    .Load([], new LanguageServerCommandStore(), providers,
                        HexIDE.Addins.RegistrationGrants.BundledLanguageServerIds);
            })
            // One record for the session, shared by every connection and outliving each of them. A server
            // that dies and is respawned gets a new client and keeps its history, because the history
            // belongs to the connection rather than to whichever process was serving it.
            // ONE mapping for the whole session, and a singleton for a reason rather than by habit: two
            // exports of the same conversation have to agree about what each path is called, or comparing
            // them is impossible. It is also what bounds the disclosure — the permutation is drawn from
            // the cryptographic generator at construction and is never written anywhere, so it dies with
            // the process.
            .Bind<HexIDE.Redaction.Pseudonymiser>().As(Singleton).To(_ => new HexIDE.Redaction.Pseudonymiser())
            .Bind<ConversationLog>().As(Singleton).To(ctx =>
            {
                ctx.Inject<LanguageServerConfigResult>(out var configuration);

                // `--capture-lsp` is honoured HERE rather than in the desktop startup hook, which is the
                // only place early enough. Servers start on the first document of a language they claim,
                // and that happens while the shell is still building — long before the hook runs.
                return new ConversationLog(
                    configuration.CaptureLimits,
                    perConnection: configuration.PerServerCaptureLimits,
                    armEveryConnection: Static.CaptureLsp);
            })
            .Bind<ILspServerLocator>().As(Singleton).To<LspServerLocator>()
            .Bind<ILspWorkspace>().As(Singleton).To<ProjectLspWorkspace>()
            // What a language server not HexIDE's own may be told about, and the workspace it is told (#7484).
            .Bind<LanguageServerReach>().As(Singleton).To(ctx =>
            {
                ctx.Inject<Func<IProjectManager>>(out var projects);
                ctx.Inject<CodeTrust>(out var trust);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<ILspWorkspace>(out var workspace);
                return new LanguageServerReach(() => projects(), trust, localization, (IWorkspaceArtifactWorkspace)workspace);
            })
            .Bind<ReachWorkspace>().As(Singleton).To(ctx =>
            {
                ctx.Inject<ILspWorkspace>(out var workspace);
                ctx.Inject<LanguageServerReach>(out var reach);
                return new ReachWorkspace((IWorkspaceArtifactWorkspace)workspace, reach);
            })
            .Bind<IWorkspaceArtifactProviderRegistry>().As(Singleton).To(_ =>
                CreateArtifactProviders())
            // ILspClient is the ROUTER, not one connection. It implements the same interface a single
            // server does — that interface already takes a URI and hides which server answered — so the
            // editor and view-models gained plurality without changing a line. The connection registry above
            // combines this router's connections with the external debug session.
            .Bind<ILspClient>().As(Singleton).To(ctx =>
            {
                ctx.Inject<ILoggerFactory>(out var loggerFactory);
                ctx.Inject<ILspWorkspace>(out var workspace);
                ctx.Inject<ConversationLog>(out var capture);
                ctx.Inject<HexIDE.Redaction.Pseudonymiser>(out var pseudonyms);
                ctx.Inject<IWorkspaceArtifactProviderRegistry>(out var providers);
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<LanguageServerReach>(out var reach);
                ctx.Inject<ReachWorkspace>(out var told);
                // Only servers not HexIDE's own have artefacts, so theirs are generated for the projects they may be told about.
                var artifacts = CreateArtifacts(told, providers, windows, localization, loggerFactory, capture);
                ctx.Inject<LanguageServerConfigResult>(out var configuration);

                // The whole of #255 meets here. Defaults are contributed in code, the user's file is
                // layered over them by id, and the result becomes registrations — so the bundled server is
                // an ordinary row a user can replace or switch off, not a special case beside the file.
                var log = loggerFactory.CreateLogger<DISetup>();

                foreach (var problem in configuration.Problems)
                    log.LogWarning("Language server configuration: {Message}", problem.Message);

                ctx.Inject<LanguageServerRegistrationFactory>(out var factory);
                var registrations = factory.Create(configuration.Entries);

                // Distinguishable from "servers fine, nothing to say" — the confusion #231 documents, and
                // which a user has no way to tell apart from inside the editor. The bundled server isn't among
                // these registrations: its provider registers it later (#6215), so it counts while it can be found.
                ctx.Inject<ILspServerLocator>(out var locator);
                var problems = configuration.Problems;
                if (registrations.Count == 0 && LanguageServerDefaults.For(locator, log).Count == 0)
                {
                    log.LogWarning("No language servers are configured; language features are unavailable.");
                    problems =
                    [
                        .. problems,
                        new LanguageServerConfigProblem(
                            null,
                            "No language servers are configured, so language features are unavailable.",
                            false).WithDetails("NoServers"),
                    ];
                }

                return new LspClientRegistry(
                    registrations, loggerFactory.CreateLogger<LspClientRegistry>(), workspace, problems, artifacts, capture: capture,
                    reach: reach);
            })
            .Bind<ILanguageServerLaunchConfirmation>().As(Singleton).To<LanguageServerLaunchConfirmation>()
            .Bind<LanguageServerTrial>().As(Singleton).To(ctx =>
            {
                ctx.Inject<ILoggerFactory>(out var loggerFactory);
                ctx.Inject<LanguageServerEditorStore>(out var editorStore);
                ctx.Inject<ILanguageServerLaunchConfirmation>(out var confirmation);
                // A trial starts a server too, so it is told only what such a server may be (#7484).
                ctx.Inject<ReachWorkspace>(out var workspace);
                ctx.Inject<ConversationLog>(out var capture);
                ctx.Inject<IWorkspaceArtifactProviderRegistry>(out var providers);
                ctx.Inject<HexIDE.Redaction.Pseudonymiser>(out var pseudonyms);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<ISettingsService>(out var settings);
                return new LanguageServerTrial(loggerFactory, editorStore.Seen, confirmation, workspace, capture,
                    providers, new HexIDE.Redaction.ConversationRedactor(pseudonyms),
                    () => localization.ResolvedLanguage, settings);
            })
            // One factory for the configured servers and the ones add-ins contribute, so both are made the same way.
            .Bind<LanguageServerRegistrationFactory>().As(Singleton).To(ctx =>
            {
                ctx.Inject<ILoggerFactory>(out var loggerFactory);
                ctx.Inject<ILspWorkspace>(out var workspace);
                ctx.Inject<ConversationLog>(out var capture);
                ctx.Inject<HexIDE.Redaction.Pseudonymiser>(out var pseudonyms);
                ctx.Inject<IWorkspaceArtifactProviderRegistry>(out var providers);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<ISettingsService>(out var settings);
                ctx.Inject<Func<IEditorService>>(out var editors);
                ctx.Inject<Func<IProjectRunnerService>>(out var runners);
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<ReachWorkspace>(out var told);
                ctx.Inject<ILspServerLocator>(out var locator);
                var located = new Lazy<LspServerInfo?>(locator.FindLspServer);
                var serverPrompts = new ServerMessagePrompt(() => runners().IsRunning || windows.IsNativeDialogOpen);
                // Taken when the composition builds this factory, not when a request arrives. A server's
                // showDocument and applyEdit arrive on the JSON-RPC thread, and asking Dispatcher.UIThread there
                // while a headless test's setup has it cleared makes that thread the UI thread (#2530).
                var uiThread = Avalonia.Threading.Dispatcher.UIThread;
                var serverDocuments = new ServerDocumentNavigation(serverPrompts, localization,
                    (uri, token) => uiThread.InvokeAsync(
                        () => Avalonia.Controls.TopLevel.GetTopLevel(Static.MainView)!.Launcher.LaunchUriAsync(uri),
                        Avalonia.Threading.DispatcherPriority.Normal, token).GetTask().Unwrap());
                return new LanguageServerRegistrationFactory(loggerFactory, workspace, capture, providers,
                    new HexIDE.Redaction.ConversationRedactor(pseudonyms),
                    () => localization.ResolvedLanguage, settings,
                    async (title, request, token) => request.External
                        ? await serverDocuments.ShowExternalAsync(title, request.Uri, token)
                        : await uiThread.InvokeAsync(
                            () => editors().ShowDocument(request), Avalonia.Threading.DispatcherPriority.Normal, token),
                    serverPrompts.ShowAsync,
                    (edit, documentFor, token) => uiThread.InvokeAsync(
                        () => editors().ApplyWorkspaceEdit(edit, documentFor), Avalonia.Threading.DispatcherPriority.Normal, token).GetTask())
                {
                    // The servers HexIDE bundles, by the ids the grants reserve for them (#6215).
                    BundledIds = HexIDE.Addins.RegistrationGrants.BundledLanguageServerIds,
                    // HexIDE's own server is the located binary, not the id, which a user's entry may reuse (#7484).
                    IsOwnServer = entry => LanguageServerDefaults.IsOwnServer(entry, located.Value),
                    ExternalWorkspace = told,
                };
            })
            // The servers add-ins contribute (#2760), added to the router above while the IDE runs. The ids the
            // configuration names, switched off or not, keep their entries.
            .Bind<LanguageServerContributions>().As(Singleton).To(ctx =>
            {
                ctx.Inject<ILspClient>(out var router);
                ctx.Inject<LanguageServerRegistrationFactory>(out var factory);
                ctx.Inject<LanguageServerConfigResult>(out var configuration);
                ctx.Inject<IWorkspaceArtifactProviderRegistry>(out var providers);
                ctx.Inject<ILoggerFactory>(out var loggerFactory);
                ctx.Inject<ISettingsService>(out var settings);
                ctx.Inject<Func<IEditorService>>(out var editors);
                ctx.Inject<IEventBus>(out var events);
                var contributions = new LanguageServerContributions(settings,
                    (LspClientRegistry)router, factory,
                    new LanguageServerConfigLoader(loggerFactory.CreateLogger<LanguageServerConfigLoader>()),
                    configuration.Entries.Select(entry => entry.Id).OfType<string>().ToHashSet(StringComparer.Ordinal),
                    loggerFactory.CreateLogger<LanguageServerContributions>(),
                    new CodeEditorClientActions(editors, events), new LanguageServerCommandStore(), providers)
                {
                    // The person's choice in Options → AI Chat Tools wins over a server's entry, an add-in's included (#4257).
                    ChatToolsSetting = ServerChatToolsSetting.FromUserSettings(settings),
                    // The user's adjustments of the bundled server, layered over it when its provider registers it (#6215).
                    Overlays = configuration.Overlays,
                    ReservedOwners = HexIDE.Addins.RegistrationGrants.All
                        .SelectMany(grant => grant.BundledLanguageServers.Select(id => (id, grant.OwnerId)))
                        .ToDictionary(pair => pair.id, pair => pair.OwnerId, StringComparer.Ordinal),
                };
                // Until the provider registers its server, which replaces the note; for good with no provider at all.
                contributions.ReportWaitingOverlays();
                return contributions;
            })
            .Bind<ILoggerFactory>().As(Singleton).To(_ => LoggingSetup.LoggerFactory)
            .Bind<ILogger<TT>>().As(Singleton).To<Logger<TT>>()
            // Pin production constructors: path/snapshot overloads are test seams, not dependencies.
            // Profiles
            .Bind<IProfileService>().As(Singleton).To(ctx =>
            {
                ctx.Inject<AddinProjectTemplateService>(out var templates);
                return new ProfileService(templates);
            })
            // Theming
            .Bind<IThemeService>().As(Singleton).To(_ => new ThemeService())
            // Keymaps
            .Bind<IKeymapService>().As(Singleton).To(_ => new KeymapService())
            // Localization
            .Bind<IUserTranslationsService>().As(Singleton).To(_ => new UserTranslationsService())
            .Bind<ILocalizationService>().As(Singleton).To(ctx =>
            {
                ctx.Inject<IUserTranslationsService>(out var translations);
                ctx.Inject<IDeveloperModeService>(out var developerMode);
                return new LocalizationService(Static.Profile, translations, developerMode);
            })
            .Bind<ILanguageSwitchService>().As(Singleton).To<LanguageSwitchService>()
            // Developer mode (session state from --developer-mode)
            .Bind<IDeveloperModeService>().As(Singleton).To<DeveloperModeService>()
            // Add-ins
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here, not composed: its optional parameters would double Pure.DI's search, which is at its limit (#4204).
                ctx.Inject<ILocalizationService>(out var localization);
                return new AddinMenuService(localization);
            })
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here, not composed: its optional parameters would double Pure.DI's search, which is at its limit (#4204).
                ctx.Inject<ILocalizationService>(out var localization);
                return new AddinToolWindowService(localization);
            })
            .Bind().As(Singleton).To<AddinEventService>()
            .Bind().As(Singleton).To<AddinEditorService>()
            .Bind().As(Singleton).To<AddinProjectService>()
            .Bind().As(Singleton).To<AddinDiagnosticsService>()
            .Bind().As(Singleton).To<LanguageServerMessageReporter>()
            .Bind().As(Singleton).To(ctx =>
            {
                // Built here, not composed: its optional parameters would double Pure.DI's search, which is at its limit (#4204).
                ctx.Inject<ILocalizationService>(out var localization);
                return new AddinCommandService(localization);
            })
            // The templates project types offer: VB6's first, as its type offers them (#3411 slice 10b), then add-ins'.
            .Bind().As(Singleton).To(ctx =>
            {
                ctx.Inject<HexIDE.Projects.ContributedProjects>(out var contributed);
                var templates = new AddinProjectTemplateService(contributed);
                if (!Static.WithoutVb6) HexIDE.Projects.Vb6ProjectType.RegisterTemplates(templates);
                return templates;
            })
            // The project types add-ins contribute, which Open Project and the recent list open as projects. VB6's is one: the
            // Basic provider registers it through the host, as an add-in registers its own (#5625).
            .Bind().As(Singleton).To(_ => new HexIDE.Projects.ContributedProjects())
            .Bind().As(Singleton).To<AddinOptionsService>()
            .Bind().As(Singleton).To<AddinResourceService>()
            .Bind().As(Singleton).To<AddinLanguagePackService>()
            .Bind().As(Singleton).To<AddinObjectBrowserLibraryService>()
            .Bind().As(Singleton).To(_ => new AddinLookService())
            .Bind<IPackageVerifier>().As(Singleton).To<PackageVerifier>()
            // One list, whatever asks about it: add-ins and packages.
            .Bind().As(Singleton).To(_ => new RevocationStore())
            .Bind().As(Singleton).To(ctx =>
            {
                ctx.Inject<RevocationStore>(out var revocations);
                return HexIDE.Packages.PackageStore.ForUser(revocations);
            })
            .Bind<IAddinRegistry, IAddinLoader>().As(Singleton).To(ctx =>
            {
                // Use the production constructor rather than searching the test-only path overloads.
                ctx.Inject<IPackageVerifier>(out var verifier);
                ctx.Inject<ISettingsService>(out var settings);
                ctx.Inject<IDeveloperModeService>(out var developerMode);
                ctx.Inject<IWindowManager>(out var windows);
                ctx.Inject<ILocalizationService>(out var localization);
                ctx.Inject<RevocationStore>(out var revocations);
                ctx.Inject<HexIDE.Packages.PackageStore>(out var packages);
                return new AddinRegistry(verifier, settings, developerMode, windows, localization, revocations, packages);
            })
            // Built here, not by Pure.DI, for the optional run engines tests leave out (#4204): DI gives it the composition's,
            // the ones the IDE's runner and debugger forward to (#5616).
            .Bind<IHexIdeHost>().As(Singleton).To(ctx =>
            {
                ctx.Inject<AddinMenuService>(out var menus);
                ctx.Inject<AddinToolWindowService>(out var toolWindows);
                ctx.Inject<AddinEventService>(out var events);
                ctx.Inject<IAddinRegistry>(out var registry);
                ctx.Inject<AddinEditorService>(out var editor);
                ctx.Inject<AddinProjectService>(out var project);
                ctx.Inject<AddinDiagnosticsService>(out var diagnostics);
                ctx.Inject<AddinCommandService>(out var commands);
                ctx.Inject<AddinProjectTemplateService>(out var templates);
                ctx.Inject<AddinOptionsService>(out var options);
                ctx.Inject<ComponentRegistry>(out var components);
                ctx.Inject<IProjectRunnerService>(out var runner);
                ctx.Inject<HexIDE.Lsp.LanguageServerContributions>(out var languageServers);
                ctx.Inject<HexIDE.Debugging.DebugLaunchService>(out var debugLaunches);
                ctx.Inject<HexIDE.Projects.ContributedProjects>(out var contributedProjects);
                ctx.Inject<AddinResourceService>(out var resources);
                ctx.Inject<AddinLanguagePackService>(out var languagePacks);
                ctx.Inject<AddinLanguageEditingService>(out var languageEditing);
                ctx.Inject<AddinRunEngineService>(out var runEngines);
                ctx.Inject<AddinObjectBrowserLibraryService>(out var libraries);
                ctx.Inject<AddinLookService>(out var looks);
                return new HexIdeHost(menus, toolWindows, events, registry, editor, project, diagnostics, commands, templates,
                    options, components, runner, languageServers, debugLaunches, contributedProjects, resources, languagePacks,
                    languageEditing, runEngines)
                {
                    // The Object Browser reads the same table (#6215).
                    ObjectBrowserLibraries = libraries,
                    Looks = looks,
                };
            })
            .Root<MainViewViewModel>("Root")
            .Root<ILspClient>("LspClient")
            // The conversation record. A root because the automation tools read it directly, and Pure.DI
            // resolves only what is declared as one — a singleton reachable transitively is not enough.
            .Root<HexIDE.Conversations.ConversationLog>("Capture")
            .Root<HexIDE.Redaction.Pseudonymiser>("Pseudonyms")
            .Root<LanguageServerMessageReporter>("LanguageServerMessages")
            .Root<IThemeService>("ThemeService")
            .Root<IKeymapService>("KeymapService")
            .Root<ILocalizationService>("LocalizationService")
            .Root<IUserTranslationsService>("UserTranslationsService")
            .Root<ILanguageSwitchService>("LanguageSwitchService")
            .Root<ISettingsService>("SettingsService")
            .Root<ArchiveProjectService>("ArchiveProjects")
            .Root<IProjectManager>("ProjectManager")
            // A root only so a test can ask it the one question it exists to answer, without first
            // building the language client. It closes a dependency cycle, and a cycle's back edge is
            // exactly what Pure.DI leaves unguarded — see ProjectLspWorkspace.
            .Root<ILspWorkspace>("LspWorkspace")
            // Roots so a test can check what a language server not HexIDE's own is told, and through which parts (#7484).
            .Root<LanguageServerReach>("LanguageServerReach")
            .Root<ReachWorkspace>("ReachWorkspace")
            .Root<LanguageServerRegistrationFactory>("LanguageServerRegistrations")
            .Root<LanguageServerTrial>("LanguageServerTrial")
            .Root<IEditorService>("EditorService")
            .Root<IDocumentDockService>("DocumentDockService")
            .Root<IProjectRunnerService>("ProjectRunnerService")
            .Root<IProjectService>("ProjectService")
            .Root<IEventBus>("EventBus")
            .Root<IUserSidecarService>("UserSidecarService")
            .Root<IFileWatcherService>("FileWatcherService")
            .Root<HexIDE.Recovery.IRecoveryService>("Recovery")
            .Root<HexIDE.Recovery.IRecoveryOffers>("RecoveryOffers")
            .Root<IBookmarkService>("BookmarkService")
            .Root<HexIDE.Debugging.IBreakpointService>("BreakpointService")
            .Root<HexIDE.Runtime.Debugging.IDebugController>("DebugController")
            .Root<HexIDE.Debugging.ExternalDebugService>("ExternalDebugger")
            .Root<HexIDE.Debugging.IRunChoiceStore>("RunChoices")
            .Root<IWindowStateService>("WindowStateService")
            .Root<IAddinRegistry>("AddinRegistry")
            .Root<IAddinLoader>("AddinLoader")
            .Root<HexIDE.Looks.LookService>("LookService", kind: RootKinds.Internal)
            .Root<IHexIdeHost>("HexIdeHost")
            .Root<ToolBoxToolViewModel>("ToolBoxViewModel")
            .Root<TranslationEditorViewModel>("TranslationEditorViewModel")
            .Root<LanguageServersToolViewModel>("LanguageServersToolViewModel")
            .Root<HexIDE.Tools.ProtocolInspector.ProtocolInspectorToolViewModel>("ProtocolInspectorToolViewModel")
            .Root<IProfileService>("ProfileService")
            .Root<ContributedProjects>("ContributedProjects")
            .Root<AddinProjectTemplateService>("AddinProjectTemplateService");

    public static MainViewViewModel DesignTimeRootViewModel => new DISetup().Root;
}
