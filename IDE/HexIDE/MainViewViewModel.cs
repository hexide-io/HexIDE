using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Labs.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Controls;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.IDE;
using HexIDE.Keymaps;
using HexIDE.Localization;
using HexIDE.Themes;
using HexIDE.Projects;
using HexIDE.Runtime;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Addins;
using HexIDE.Tools;
using HexIDE.Tools.ObjectBrowser;
using System.Windows.Input;
using HexIDE.Tools.LanguageServers;
using HexIDE.Tools.TranslationEditor;
using HexIDE.Utils;
using HexIDE.VisualDesigner;
using CommunityToolkit.Mvvm.ComponentModel;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;
using PropertyChanged.SourceGenerator;
using R3;
using Serilog;

namespace HexIDE;

public partial class MainViewViewModel : ObservableObject
{
    /// <summary>The last runtime error a program raised, kept after its dialog has gone.</summary>
    public RuntimeErrorLog RuntimeErrors { get; } = new();

    private readonly IWindowManager windowManager;
    private readonly IProjectService projectService;
    private readonly IDocumentDockService documentDockService;
    public DelegateCommand ReopenClosedDocumentCommand { get; }
    public DelegateCommand LastPositionCommand { get; }
    public ObservableCollection<RecentProjectItemViewModel> ClosedDocumentMenuItems { get; } = new();

    /// <summary>The Run menu's F5 Runs and Start Once With, for the launches add-ins contribute; null when none can be.</summary>
    public RunWithMenuViewModel? RunWith { get; }
    internal MakeWithMenuViewModel? MakeWith { get; }
    private readonly DockFactory dockFactory;
    private readonly IProjectRunnerService projectRunnerService;
    private readonly IEventBus eventBus;
    private readonly IRecentProjectsService recentProjectsService;
    private readonly IFindReplaceService findReplaceService;
    private readonly ISettingsService settingsService;
    private readonly IThemeService themeService;
    private readonly IKeymapService keymapService;
    private readonly ILanguageSwitchService languageSwitch;
    private readonly ILocalizationService localization;
    private readonly IAddinRegistry addinRegistry;
    private readonly AddinOptionsService addinOptionsService;
    private readonly IDeveloperModeService developerModeService;
    private readonly IProjectManager projectManager;
    private readonly IEditorService editorService;
    private readonly IWindowStateService windowStateService;

    // Eager dock-layout persistence: a layout change schedules a debounced flush; the flush captures the
    // live manifest, dedupes against the last write, and writes off the UI thread (Phase 5).
    private readonly DispatcherTimer _layoutSaveTimer;
    private string? _lastSavedLayoutJson;
    private readonly object _layoutWriteLock = new();
    private long _layoutGeneration; // advanced only on the UI thread
    private long _lastWrittenLayoutGeneration;

    internal Action<Action> QueueLayoutWrite { get; set; } = write => Task.Run(write);

    public IWindowManager WindowManager => windowManager;

    public ToolBoxToolViewModel ToolBox { get; }

    public PropertiesToolViewModel Properties { get; }
    public ImmediateToolViewModel Immediate { get; }
    public FormLayoutToolViewModel FormLayout { get; }
    public LocalsToolViewModel Locals { get; }
    public OutlineToolViewModel Outline => dockFactory.Outline;
    public ICommand OpenOutlineCommand { get; private set; } = null!;
    public WatchesToolViewModel Watches { get; }
    public CallStackToolViewModel CallStack { get; }
    public RecentEditsToolViewModel RecentEdits { get; }
    public ProjectToolViewModel ProjectExplorer { get; }
    public ColorPaletteToolViewModel ColorPalette { get; }
    public ObjectBrowserToolViewModel ObjectBrowser { get; }
    public TranslationEditorViewModel TranslationEditor { get; }
    public LanguageServersToolViewModel LanguageServers { get; }

    /// <summary>The status bar's word for a language server that couldn't start, for the file in front.</summary>
    public HexIDE.Tools.LanguageServers.LanguageServerNotice LanguageServerNotice { get; }

    /// <summary>What actually went over the wire to a language server.</summary>
    public HexIDE.Tools.ProtocolInspector.ProtocolInspectorToolViewModel ProtocolInspector { get; }
    public HexIDE.Tools.Diagnostics.DiagnosticsToolViewModel Diagnostics { get; }
    public IFocusedProjectUtil FocusedProjectUtil { get; }

    public IStatusBarService StatusBar { get; }

    private IRootDock _layout = null!;
    public IRootDock Layout
    {
        get => _layout;
        private set => SetProperty(ref _layout, value);
    }

    public DelegateCommand ToggleBreakpointCommand { get; }
    public DelegateCommand RunToCursorCommand { get; }
    public DelegateCommand SetNextStatementCommand { get; }
    public DelegateCommand ShowNextStatementCommand { get; }
    public DelegateCommand OpenCallStackCommand { get; }
    public DelegateCommand EditWatchCommand { get; }
    public DelegateCommand SaveFormCommand { get; }
    public DelegateCommand RemoveDocumentCommand { get; }
    public DelegateCommand SaveFormAsCommand { get; }
    public DelegateCommand SaveProjectCommand { get; }
    public DelegateCommand SaveProjectAsCommand { get; }

    public DelegateCommand StartDefaultProjectCommand { get; }
    public DelegateCommand StartExternalDebugCommand { get; }
    internal DelegateCommand<bool> ViewCodeCommand { get; }
    public DelegateCommand ViewObjectCommand { get; }
    public DelegateCommand OpenPropertiesCommand { get; }
    public DelegateCommand OpenFormLayoutCommand { get; }
    public DelegateCommand OpenToolBoxCommand { get; }
    private readonly List<Tool> runHiddenTools = [];

    public HexIDE.Debugging.ExternalDebugService? ExternalDebugger { get; }

    public DelegateCommand StartDefaultProjectWithFullCompileCommand { get; }

    public DelegateCommand BreakProjectCommand { get; }
    public DelegateCommand StepIntoProjectCommand { get; }
    public DelegateCommand StepOverProjectCommand { get; }
    public DelegateCommand StepOutProjectCommand { get; }

    public DelegateCommand EndProjectCommand { get; }

    public DelegateCommand RestartProjectCommand { get; }

    public DelegateCommand ProjectReferencesCommand { get; }

    public DelegateCommand ProjectComponentsCommand { get; }

    public DelegateCommand ProjectPropertiesCommand { get; }

    public DelegateCommand AddFormCommand { get; }

    public DelegateCommand AddModuleCommand { get; }

    public DelegateCommand AddClassModuleCommand { get; }

    public DelegateCommand AddUserControlCommand { get; }

    public DelegateCommand AddPropertyPageCommand { get; }

    public DelegateCommand AddFileCommand { get; }

    /// <summary>File → Recover Unsaved Work: lists the work crash recovery is still holding (hexide-io/HexIDE#499).</summary>
    public DelegateCommand RecoverUnsavedWorkCommand { get; }

    private readonly HexIDE.Recovery.IRecoveryOffers? recoveryOffers;

    public ObservableCollection<RecentProjectItemViewModel> RecentProjects { get; } = new();
    public bool HasRecentProjects => RecentProjects.Count > 0;

    private bool IsInBreakMode => ExternalDebugger?.IsActive == true
        ? ExternalDebugger.State == HexIDE.Dap.DapSessionState.Stopped
        : debugController.State == DebugState.Paused;

    /// <summary>A program runs and isn't stopped at a statement, so its windows take what's typed into them.</summary>
    internal bool IsProgramTakingInput => IsProgramRunning && !IsInBreakMode;

    // The runner's IsRunning counts an external session as running until its cleanup ends, which can be seconds
    // after End when an adapter doesn't answer disconnect (#2965), so while one is active its state decides.
    private bool IsProgramRunning => ExternalDebugger?.IsActive == true
        ? ExternalDebugger.State is HexIDE.Dap.DapSessionState.Starting or HexIDE.Dap.DapSessionState.Running
            or HexIDE.Dap.DapSessionState.Stopped
        : projectRunnerService.IsRunning;

    private bool _showingExternalRunStatus;
    private bool _showingBreakStatus;

    private void UpdateRunState()
    {
        // Break is bound directly so a running form's focus cannot divert it from the IDE (#2179).
        BreakProjectCommand.RaiseCanExecutedChanged();
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(WindowTitle));
        var running = IsProgramRunning && !IsInBreakMode;
        var externalRunning = running && ExternalDebugger?.IsActive == true;
        var sameExternalRunStatus = _showingExternalRunStatus && externalRunning;
        _showingExternalRunStatus = externalRunning;
        var sameBreakStatus = _showingBreakStatus && IsInBreakMode;
        _showingBreakStatus = false;
        if (running)
        {
            var message = localization.GetString("Str.StatusBar.Running");
            // Adapter startup publishes several updates while the status is already Running. Leave F5's notice up.
            if (sameExternalRunStatus) StatusBar.SetMessage(message);
            else StatusBar.SetImmediateMessage(message);
        }
        else if (IsInBreakMode && debugController.CurrentStop is { ConditionError: { } error } stop)
            StatusBar.SetImmediateMessage(string.Format(localization.GetString("Str.Debug.Conditions.EvaluationFailed"),
                stop.ConditionExpression, stop.Module, stop.Line, error));
        else if (!IsInBreakMode && PrintedDocuments.StatusAfterRun is { } printed)
            StatusBar.SetMessage(printed);   // names the run's latest printed document (#7107)
        else if (sameBreakStatus || (IsInBreakMode && StatusBar.TryReplaceMessage(localization.GetString("Str.StatusBar.Running"), null)))
            _showingBreakStatus = true;   // F8's first stop comes at once, and the notice of its start is still to be read (#8927)
        else
            StatusBar.ClearMessage();
    }

    public string Title
    {
        get
        {
            var prefix = projectManager.CurrentGroup?.Name
                      ?? FocusedProjectUtil.FocusedOrStartupProject?.Name;
            return prefix == null
                ? localization.GetString("Str.MainWindow.NoProjectTitle")
                : $"{prefix} - {Distribution.DisplayName} " + localization.GetString(IsInBreakMode
                    ? "Str.MainWindow.BreakTag"
                    : IsProgramRunning ? "Str.MainWindow.RunTag" : "Str.MainWindow.DesignTag");
        }
    }

    /// <summary>The OS window title adds session notices to <see cref="Title"/>. Kept separate
    /// so the VB6 Caption proxy (Get/SetPropertyValue) is unaffected.</summary>
    public string WindowTitle
    {
        get
        {
            var title = Static.IsRecoveryMode
                ? $"{Title} — {localization.GetString("Str.MainWindow.RecoveryNotice")}"
                : Title;
            if (!developerModeService.IsEnabled)
                return title;
            var notice = localization.GetString(settingsService.LoadUnsignedAddins
                ? "Str.MainWindow.UnsignedAddinsNotice"
                : "Str.MainWindow.DeveloperModeNotice");
            return $"{notice} — {title}";
        }
    }

    public string SaveProjectMenuHeader =>
        projectManager.CurrentGroup != null
            ? string.Format(localization.GetString("Str.Menu.File.SaveProjectGroup"), projectManager.CurrentGroup.Name)
            : FocusedProjectUtil.FocusedOrStartupProject?.Name is { } n
                ? string.Format(localization.GetString("Str.Menu.File.SaveProjectFormat"), n)
                : localization.GetString("Str.Menu.File.SaveProjectFallback");

    // Name-aware, localized menu headers (formerly AXAML StringFormat/FallbackValue). Each re-raises on
    // the relevant focus change and on LanguageChanged (see the subscriptions in the constructor).
    public string SaveFormMenuHeader => FormatHeader("Str.Menu.File.SaveFormFormat", "Str.Menu.File.SaveFormFallback", FocusedProjectUtil.FocusedForm?.Name);
    public string SaveFormAsMenuHeader => FormatHeader("Str.Menu.File.SaveFormAsFormat", "Str.Menu.File.SaveFormAsFallback", FocusedProjectUtil.FocusedForm?.Name);
    public string RemoveProjectMenuHeader => FormatHeader("Str.Menu.File.RemoveProjectFormat", "Str.Menu.File.RemoveProjectFallback", FocusedProjectUtil.FocusedOrStartupProject?.Name);
    public string MakeProjectMenuHeader => FormatHeader("Str.Menu.File.MakeProjectFormat", "Str.Menu.File.MakeProjectFallback", FocusedProjectUtil.FocusedOrStartupProject?.Name);
    public string RemoveFormMenuHeader => FormatHeader("Str.Menu.Project.RemoveFormFormat", "Str.Menu.Project.RemoveFormFallback", RemovableDocument?.Name);
    public string ProjectPropertiesMenuHeader => FormatHeader("Str.Menu.Project.PropertiesFormat", "Str.Menu.Project.PropertiesFallback", FocusedProjectUtil.FocusedOrStartupProject?.Name);

    public bool HasBrandHome => Distribution.Current.HomeUrl is not null;
    public bool HasBrandSupport => Distribution.Current.SupportUrl is not null;
    public string BrandHomeMenuHeader => string.Format(localization.GetString("Str.Menu.Help.BrandHome"), Distribution.DisplayName);
    public string BrandSupportMenuHeader => string.Format(localization.GetString("Str.Menu.Help.BrandSupport"), Distribution.DisplayName);
    public DelegateCommand OpenLogFolderCommand { get; }
    public DelegateCommand PrintCommand { get; }
    public DelegateCommand PrintSetupCommand { get; }

    private static async Task OpenLogFolderAsync(IWindowManager windows, ILocalizationService strings,
        ILogFolderOpener opener)
    {
        var directory = new DirectoryInfo(Distribution.LogsDirectory);
        if (!await opener.OpenAsync(directory))
            await windows.MessageBox(string.Format(strings.GetString("Str.Help.LogFolder.OpenFailed"), directory.FullName),
                icon: MessageBoxIcon.Information);
    }

    public DelegateCommand OpenBrandHomeCommand { get; }
    public DelegateCommand OpenBrandSupportCommand { get; }

    private DocumentIdentity? RemovableDocument
    {
        get
        {
            var document = ProjectExplorer.SelectedForm is { } form ? DocumentIdentity.For(form.FormDefinition)
                : ProjectExplorer.SelectedModule is { } module ? DocumentIdentity.For(module.ModuleDefinition)
                : documentDockService.ActiveDocument?.OpenDocument;
            return document != null && DocumentLookup.DocumentsOf(document.Project).Contains(document) ? document : null;
        }
    }

    private void UpdateRemoveDocumentMenu()
    {
        OnPropertyChanged(nameof(RemoveFormMenuHeader));
        RemoveDocumentCommand.RaiseCanExecutedChanged();
    }

    internal CodeEditorViewModel? ActiveCodeDocument => documentDockService.ActiveDocument as CodeEditorViewModel;

    private async Task RemoveActiveDocument()
    {
        if (RemovableDocument is not { } document) return;
        if (ProjectExplorer.HasRemovableSelection)
            await ProjectExplorer.RemoveSelectedDocument();
        else
            await projectService.RemoveDocument(document);
        UpdateRemoveDocumentMenu();
    }

    private string FormatHeader(string formatKey, string fallbackKey, string? name) =>
        name is { } n ? string.Format(localization.GetString(formatKey), n) : localization.GetString(fallbackKey);

    private static readonly string[] DynamicMenuHeaders =
    [
        nameof(SaveProjectMenuHeader), nameof(SaveFormMenuHeader), nameof(SaveFormAsMenuHeader),
        nameof(RemoveProjectMenuHeader), nameof(MakeProjectMenuHeader),
        nameof(RemoveFormMenuHeader), nameof(ProjectPropertiesMenuHeader),
        nameof(BrandHomeMenuHeader), nameof(BrandSupportMenuHeader),
    ];

    private void RaiseDynamicMenuHeaders()
    {
        foreach (var name in DynamicMenuHeaders)
            OnPropertyChanged(name);
    }

    public ISettingsService Settings => settingsService;

    public IProfileService Profile { get; }
    public AddinProjectTemplateService ProjectTemplates { get; }

    /// <summary>The bar listing the documents a run printed (#7107).</summary>
    public HexIDE.Printing.PrintedDocumentsViewModel PrintedDocuments { get; }

    internal AddinMenuService AddinMenuService { get; }

    internal AddinCommandService AddinCommandService { get; }

    private readonly AddinToolWindowService _addinToolWindowService;

    internal event Action? PauseFocusRequested;
    internal event Action? DesignersSuspending;
    internal event Action<IDockable, bool>? KeyboardFocusRequested;

    /// <summary>
    /// A run has ended and its hidden tools are back (#8308), Immediate was shown unasked (#8925), or a project was opened again (#8586). Each lays the panes out
    /// again, so the tab in front gets the keyboard if nothing has it.
    /// </summary>
    internal event Action? RunFocusReturning;

    /// <summary>
    /// An add-in's window among the documents is about to come or go, and no person asked for it (#9235). If the panes are laid out again for that,
    /// the pane with the keyboard gets it back.
    /// </summary>
    internal event Action? AddinWindowMoving;

    internal IDockable? FrontTab => documentDockService.ActiveTab;

    public class DockFactory : Factory
    {
        internal event Action<IDockable, bool>? KeyboardFocusRequested;

        /// <summary>
        /// While tools are shown that nobody asked for: those a run hid are put back (#8308), or Immediate has a line that would go
        /// unseen (#8925), or a project's tabs open again with it (#8586). None of them asks for the keyboard.
        /// </summary>
        internal bool ShowingUnasked { get; set; }

        // While an add-in's window gets its place among the documents and nobody asked to see it: the pane in use stays that (#9235).
        private bool placingUnasked;

        // Dock makes a pane the one in use whenever one of its tabs comes to the front, and the document in use goes with it.
        protected override bool ShouldFocusActiveDockable(IDockable dockable, IDock owner) => !placingUnasked && base.ShouldFocusActiveDockable(dockable, owner);

        /// <summary>Gives a window that floats tools the look the main one has (#7491), or null with the core look.</summary>
        internal Action<Window>? DressFloating { get; set; }

        internal void FocusDockable(IDock dock, IDockable dockable, bool reactivating = false)
        {
            if (ShowingUnasked || placingUnasked) return;
            base.SetFocusedDockable(dock, dockable);
            KeyboardFocusRequested?.Invoke(dockable, reactivating);
        }

        internal const double MinimumDocumentHeight = 120;

        private readonly IWindowStateService windowStateService;
        private readonly ILocalizationService localization;
        private readonly Dictionary<string, IDockable> toolsByKey;
        private readonly Dictionary<string, ToolLayoutState> deferredTools = new();
        private readonly Dictionary<string, int> savedOrders = new();
        private readonly Dictionary<string, ToolLayoutState> lastPlacements = new();
        // Of the add-ins' windows that ask for a place among the documents, those that have had one (#8918).
        private readonly HashSet<string> placedAsAsked = new();
        private string? frontWhenSaved;
        private sealed record DockSlot(IDock Parent, IDockable Child, int Index,
            (IDockable Dock, double Proportion)[] Siblings);
        private readonly Dictionary<string, List<DockSlot>> closedSlots = new();
        private readonly Dictionary<IDockable, double> restoredProportions = new();
        private IRootDock? liveLayout;
        private readonly Dictionary<IDockWindow, FloatingLayoutState> restoredWindows = new();
        private readonly Dictionary<string, IToolDock> pendingToolDocks = new();
        private readonly Dictionary<IToolDock, DockLayoutNode> pendingToolGroups = new();
        private double leftProportion = LayoutManifest.DefaultLeftProportion;
        private double rightProportion = LayoutManifest.DefaultRightProportion;

        // One among the documents can belong to a file that isn't open yet, as a code window does, so nothing is missing (#8918).
        public IReadOnlyList<ToolLayoutState> SkippedTools => deferredTools.Values
            .Where(t => !toolsByKey.ContainsKey(t.Key) && !t.AskedForDocuments).ToArray();

        public IRootDock ApplyLayout(LayoutManifest manifest, IDockable? activeTab = null) =>
            BuildLayout(manifest, DocumentDock, activeTab);

        // Every tool's "home" region/order — the single source of truth for defaults and for
        // restoring a closed-then-reopened tool to its slot.
        private static readonly IReadOnlyDictionary<string, ToolLayoutState> Home =
            LayoutManifest.Default.Tools.ToDictionary(t => t.Key);

        public ProportionalDock? RightDock;
        public ProportionalDock? MiddleDock;
        public DocumentDock? DocumentDock { get; private set; }

        internal IRootDock? DocumentLayout => liveLayout;

        internal IEnumerable<IDocumentDock> DocumentAreas => Walk(liveLayout).OfType<IDocumentDock>();

        private static IEnumerable<IDockable> Walk(IDockable? node)
        {
            if (node is null) yield break;
            yield return node;
            if (node is IDock { VisibleDockables: { } children })
                foreach (var child in children)
                    foreach (var descendant in Walk(child))
                        yield return descendant;
        }


        public OutlineToolViewModel Outline { get; }

        public DockFactory(ToolBoxToolViewModel toolBox,
            ProjectToolViewModel project,
            PropertiesToolViewModel properties,
            FormLayoutToolViewModel formLayout,
            ImmediateToolViewModel immediate,
            LocalsToolViewModel locals,
            WatchesToolViewModel watches,
            CallStackToolViewModel callStack,
            ColorPaletteToolViewModel colorPalette,
            ObjectBrowserToolViewModel objectBrowser,
            TranslationEditorViewModel translationEditor,
            LanguageServersToolViewModel languageServers,
            HexIDE.Tools.ProtocolInspector.ProtocolInspectorToolViewModel protocolInspector,
            IWindowStateService windowStateService,
            DockFactoryReference documentDockFactory,
            OutlineToolViewModel outline,
            ILocalizationService localization)
        {
            ArgumentNullException.ThrowIfNull(toolBox);
            ArgumentNullException.ThrowIfNull(project);
            ArgumentNullException.ThrowIfNull(properties);
            ArgumentNullException.ThrowIfNull(formLayout);
            ArgumentNullException.ThrowIfNull(immediate);
            ArgumentNullException.ThrowIfNull(locals);
            ArgumentNullException.ThrowIfNull(watches);
            ArgumentNullException.ThrowIfNull(callStack);
            ArgumentNullException.ThrowIfNull(colorPalette);
            ArgumentNullException.ThrowIfNull(objectBrowser);
            ArgumentNullException.ThrowIfNull(translationEditor);
            ArgumentNullException.ThrowIfNull(languageServers);
            ArgumentNullException.ThrowIfNull(protocolInspector);
            ArgumentNullException.ThrowIfNull(windowStateService);
            ArgumentNullException.ThrowIfNull(documentDockFactory);
            ArgumentNullException.ThrowIfNull(outline);
            ArgumentNullException.ThrowIfNull(localization);

            Outline = outline;
            this.windowStateService = windowStateService;
            this.localization = localization;
            // One subscription for every document dock in the layout, not one per dock: a dock that collapses or is
            // removed would otherwise stay subscribed to this singleton for the rest of the session (#3771).
            localization.LanguageChanged += () =>
            {
                if (liveLayout is null) return;
                var empty = localization.GetString("Str.Dock.NoDocumentsOpen");
                Find<IDocumentDock>(liveLayout, d => { d.EmptyContent = empty; return false; });
            };
            toolsByKey = new Dictionary<string, IDockable>
            {
                ["toolbox"]           = toolBox,
                ["project"]           = project,
                ["properties"]        = properties,
                ["formLayout"]        = formLayout,
                ["immediate"]         = immediate,
                ["locals"]            = locals,
                ["outline"]           = outline,
                ["watches"]           = watches,
                ["callStack"]         = callStack,
                ["colorPalette"]      = colorPalette,
                ["objectBrowser"]     = objectBrowser,
                ["translationEditor"] = translationEditor,
                ["languageServers"]   = languageServers,
                ["protocolInspector"] = protocolInspector,
            };
            foreach (var (key, tool) in toolsByKey)
                HexIDE.Automation.ToolAutomation.Register(tool, key);
            DefaultHostWindowLocator = () => new ToolHostWindow(this);
            documentDockFactory.Value = this;
        }

        public static bool IsToolHostWindow(Window window) => window is ToolHostWindow;

        internal static IEnumerable<(string Key, string? Title)> FloatingTools(Window window)
        {
            if (window is not ToolHostWindow { Window.Layout: { } layout }) yield break;
            foreach (var tool in Descendants(layout))
                if (HexIDE.Automation.ToolAutomation.KeyOf(tool) is { } key)
                    yield return (key, tool.Title);

            static IEnumerable<IDockable> Descendants(IDockable node)
            {
                yield return node;
                if (node is IDock { VisibleDockables: { } children })
                    foreach (var child in children)
                        foreach (var item in Descendants(child)) yield return item;
            }
        }

        public override IDocumentDock CreateDocumentDock()
        {
            var dock = base.CreateDocumentDock();
            dock.EmptyContent = localization.GetString("Str.Dock.NoDocumentsOpen");
            return dock;
        }

        private sealed class ToolHostWindow : Dock.Avalonia.Controls.HostWindow, IHostWindow
        {
            private readonly DockFactory factory;
            private readonly List<INotifyPropertyChanged> titleSources = new();
            private FloatingLayoutState? normalBounds;
            private bool discardingLayout;

            internal void DiscardLayout()
            {
                discardingLayout = true;
                Close();
            }

            internal FloatingLayoutState Capture(IReadOnlyList<string> tools, string? active)
            {
                if (WindowState == WindowState.Normal || normalBounds == null) RememberNormalBounds();
                var bounds = normalBounds ?? new FloatingLayoutState([], null,
                    Position.X / RenderScaling, Position.Y / RenderScaling, Width, Height, WindowState.Normal);
                return bounds with { Tools = tools, ActiveTool = active, State = WindowState };
            }

            private void RememberNormalBounds()
            {
                if (WindowState != WindowState.Normal || !IsVisible) return;
                normalBounds = new FloatingLayoutState([], null, Position.X / RenderScaling,
                    Position.Y / RenderScaling, Width, Height, WindowState.Normal);
            }

            public ToolHostWindow(DockFactory factory)
            {
                this.factory = factory;
                BrandAssets.ApplyWindowIcon(this);
                PositionChanged += (_, _) => Dispatcher.UIThread.Post(RememberNormalBounds);
                SizeChanged += (_, _) => Dispatcher.UIThread.Post(RememberNormalBounds);
                AddHandler(PointerPressedEvent, OnTitlePressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
                // The pane's close box runs its tool command; Dock's extra host-close handler
                // would return the tool first and clear the command parameter (#3770, Dock#1109).
                LayoutUpdated += (_, _) => UpdateChrome();
                PropertyChanged += (_, e) =>
                {
                    if (e.Property == IsActiveProperty) UpdateChrome();
                };
                factory.DressFloating?.Invoke(this);
            }

            private void UpdateChrome()
            {
                foreach (var chrome in this.GetVisualDescendants().OfType<Dock.Avalonia.Controls.ToolChromeControl>())
                {
                    DetachGrip(chrome);
                    chrome.Classes.Set("floatingHostActive", IsActive);
                }
            }

            private void OnTitlePressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
            {
                if (e.ClickCount != 2 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                for (var visual = e.Source as Visual; visual != null && visual != this; visual = visual.GetVisualParent())
                {
                    if (visual is Button) return;
                    if (visual is Control { Name: "PART_Grip" })
                    {
                        e.Handled = true;
                        Dispatcher.UIThread.Post(Close);
                        return;
                    }
                }
            }

            private void UpdateTitle(object? sender = null, PropertyChangedEventArgs? e = null)
            {
                if (e != null && e.PropertyName is not (nameof(IDock.ActiveDockable) or nameof(IDockable.Title))) return;
                foreach (var source in titleSources) source.PropertyChanged -= UpdateTitle;
                titleSources.Clear();
                IDockable? active = Window?.Layout;
                while (active != null)
                {
                    if (active is INotifyPropertyChanged source)
                    {
                        titleSources.Add(source);
                        source.PropertyChanged += UpdateTitle;
                    }
                    if (active is not IDock dock || dock.ActiveDockable == null) break;
                    active = dock.ActiveDockable;
                }
                if (Window is { } model && active != null)
                    model.Title = Title = active.Title;
            }

            protected override void OnClosing(WindowClosingEventArgs e)
            {
                // Avalonia asks owned windows first, before the main window can veto exit.
                // Leave their layout intact for both a cancelled exit and the confirmed save.
                if (discardingLayout || e.CloseReason == WindowCloseReason.OwnerWindowClosing) return;
                base.OnClosing(e);
            }

            protected override void OnClosed(EventArgs e)
            {
                foreach (var source in titleSources) source.PropertyChanged -= UpdateTitle;
                titleSources.Clear();
                base.OnClosed(e);
            }

            void IHostWindow.Present(bool isDialog)
            {
                var restored = Window is { } model && factory.restoredWindows.ContainsKey(model);
                try { PresentCore(isDialog); }
                catch (Exception ex) when (restored && Window != null)
                {
                    Log.Warning(ex, "Failed to present a restored tool window; returning its tools home");
                    factory.ReturnRestoredWindow(Window);
                }
            }

            private void PresentCore(bool isDialog)
            {
                if (IsVisible) return;
                // Use the workspace's native window as the owner.
                var owner = factory.DockControls.OfType<Dock.Avalonia.Controls.DockControl>()
                    .Where(c => ReferenceEquals(c.Layout, factory.liveLayout))
                    .Select(TopLevel.GetTopLevel).OfType<Window>().FirstOrDefault();
                // InitLayout presents saved windows before the workspace has joined a native window.
                // MainView retries on attachment and on a layout switch, once an owner is available.
                if (owner == null && Window is { } pending && factory.restoredWindows.ContainsKey(pending)) return;
                factory.OnWindowOpened(Window);
                UpdateTitle();
                Width = Math.Max(320, double.IsFinite(Width) ? Width : 320);
                Height = Math.Max(200, double.IsFinite(Height) ? Height : 200);
                if (owner != null)
                {
                    if (owner.Screens.ScreenFromWindow(owner) is { } screen)
                    {
                        var area = screen.WorkingArea;
                        var scaling = screen.Scaling;
                        Width = Math.Min(Width, area.Width / scaling);
                        Height = Math.Min(Height, area.Height / scaling);
                        Position = new PixelPoint(
                            Math.Clamp(Position.X, area.X, area.Right - (int)Math.Ceiling(Width * scaling)),
                            Math.Clamp(Position.Y, area.Y, area.Bottom - (int)Math.Ceiling(Height * scaling)));
                    }
                    if (isDialog) _ = ShowDialog(owner);
                    else Show(owner);
                }
                else Show();
                if (Window is { } model && factory.restoredWindows.Remove(model, out var saved))
                {
                    Width = saved.Width;
                    Height = saved.Height;
                    Position = new PixelPoint((int)Math.Round(saved.X * RenderScaling), (int)Math.Round(saved.Y * RenderScaling));
                    ClampToScreen(owner ?? this);
                    RememberNormalBounds();
                    UpdateLayout();
                    WindowState = saved.State;
                }
                if (owner != null && WindowState == WindowState.Normal) ClampToScreen(owner);
                RememberNormalBounds();
                if (Window is { } current)
                {
                    current.X = Position.X;
                    current.Y = Position.Y;
                    current.Width = Width;
                    current.Height = Height;
                }
            }

            internal void ClampToScreen(Window owner, Size? measuredFrame = null)
            {
                var screen = Screens.ScreenFromPoint(Position) ?? owner.Screens.ScreenFromWindow(owner);
                if (screen == null) return;
                var area = screen.WorkingArea;
                var frame = measuredFrame ?? FrameSize ?? ClientSize;
                var borderWidth = Math.Max(0, frame.Width - ClientSize.Width);
                var borderHeight = Math.Max(0, frame.Height - ClientSize.Height);
                Width = Math.Min(Width, Math.Max(0, area.Width / RenderScaling - borderWidth));
                Height = Math.Min(Height, Math.Max(0, area.Height / RenderScaling - borderHeight));
                var width = (int)Math.Ceiling((Width + borderWidth) * RenderScaling);
                var height = (int)Math.Ceiling((Height + borderHeight) * RenderScaling);
                Position = new PixelPoint(Math.Clamp(Position.X, area.X, Math.Max(area.X, area.Right - width)),
                    Math.Clamp(Position.Y, area.Y, Math.Max(area.Y, area.Bottom - height)));
            }
        }

        internal void PresentRestoredWindows()
        {
            foreach (var window in restoredWindows.Keys.ToArray())
            {
                try
                {
                    window.Present(false);
                    if (window.Host is Window { IsVisible: true }) continue;
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to present a restored tool window; returning its tools home");
                }
                ReturnRestoredWindow(window);
            }
        }

        private void ReturnRestoredWindow(IDockWindow window)
        {
            ReturnWindowTools(window);
            restoredWindows.Remove(window);
            window.Exit();
            RemoveWindow(window);
        }

        private void RememberToolSlots(IDockable dockable, bool restoring = false)
        {
            if (liveLayout == null) return;
            // Restore removes tools from an unrendered tree; its collapsed sizes are not home sizes.
            if (!restoring) CaptureManifest(liveLayout);
            double HomeProportion(IDockable sibling)
            {
                if (!restoring) return sibling.Proportion;
                if (sibling is IToolDock dock && dock.VisibleDockables?.Select(KeyOf).OfType<string>().FirstOrDefault() is { } key)
                {
                    var proportion = lastPlacements.GetValueOrDefault(key)?.Proportion;
                    return proportion is > 0 ? proportion.Value : Home.GetValueOrDefault(key)?.Proportion ?? 0.3;
                }
                if (sibling is IToolDock)
                    foreach (var slot in closedSlots.Values.SelectMany(p => p))
                        foreach (var saved in slot.Siblings)
                            if (ReferenceEquals(saved.Dock, sibling)) return saved.Proportion;
                return restoredProportions.GetValueOrDefault(sibling, sibling.Proportion);
            }
            foreach (var (key, tool) in toolsByKey)
                if ((ReferenceEquals(tool, dockable) || FindContainer(dockable, tool) != null)
                    && FindContainer(liveLayout, tool) != null)
                {
                    var path = new List<DockSlot>();
                    IDockable child = tool;
                    while (FindContainer(liveLayout, child) is { } parent && parent is not IRootDock)
                    {
                        path.Add(new DockSlot(parent, child, parent.VisibleDockables!.IndexOf(child),
                            parent.VisibleDockables.Where(d => d is not IProportionalDockSplitter)
                                .Select(d => (d, HomeProportion(d))).ToArray()));
                        child = parent;
                    }
                    closedSlots[key] = path;
                }
        }

        public override void SplitToWindow(IDock dock, IDockable dockable, double x, double y,
            double width, double height, DockWindowOptions? options)
        {
            RememberToolSlots(dockable);
            var pane = dockable is IToolDock ? dockable : dock;
            pane.GetVisibleBounds(out _, out _, out var paneWidth, out var paneHeight);
            if (double.IsFinite(paneWidth)) width = Math.Max(width, paneWidth);
            if (double.IsFinite(paneHeight)) height = Math.Max(height, paneHeight);
            base.SplitToWindow(dock, dockable, x, y, width, height, options);
        }

        public override void FloatAllDockables(IDockable dockable, DockWindowOptions? options)
        {
            if (dockable.Owner is IToolDock dock) RememberToolSlots(dock);
            base.FloatAllDockables(dockable, options);
        }

        public override IDockWindow? CreateWindowFrom(IDockable dockable)
        {
            var window = base.CreateWindowFrom(dockable);
            if (window != null)
                window.Title = dockable is IDock dock ? dock.ActiveDockable?.Title ?? dockable.Title : dockable.Title;
            return window;
        }

        public override void PinDockable(IDockable dockable)
        {
            // Dock's pin command handles auto-hide; floating tools return through the saved home slots.
            if (FindRoot(dockable, _ => true)?.Window?.Host is ToolHostWindow host)
            {
                host.Close();
                return;
            }
            base.PinDockable(dockable);
        }

        public override bool OnWindowClosing(IDockWindow? window)
        {
            if (!base.OnWindowClosing(window)) return false;
            ReturnWindowTools(window);
            return true;
        }

        private void ReturnWindowTools(IDockWindow? window)
        {
            if (liveLayout != null && window?.Layout is { } floating)
            {
                // Closing a floating tool window returns its tools to the workspace.
                // Insert earlier tabs first: a later index clamps to zero in an empty home dock.
                var tools = toolsByKey.Values.OfType<Tool>()
                    .Where(t => FindContainer(floating, t) != null)
                    .OrderBy(t => KeyOf(t) is { } key && closedSlots.TryGetValue(key, out var path) && path.Count > 0
                        ? path[0].Index : int.MaxValue).ToArray();
                foreach (var tool in tools) RemoveDockable(tool, false);
                // A floated dock can itself be a saved slot: detach it before reusing it, so host
                // teardown cannot close tools that have already returned to the workspace.
                foreach (var child in floating.VisibleDockables?.ToArray() ?? []) RemoveDockable(child, false);
                foreach (var tool in tools) PlaceTool(liveLayout, tool, rightFallback: true);
            }
        }

        public override IRootDock CreateLayout() =>
            BuildLayout(windowStateService.LoadLayoutManifest() ?? LayoutManifest.Default, reuseDocument: null);

        /// <summary>Raised after a programmatic layout mutation (a tool opened or closed) so the owner can
        /// schedule an eager save. Mouse-driven changes (splitter resize, drag-dock) are caught by the
        /// view's pointer handler instead.</summary>
        public event Action? LayoutChanged;

        internal Func<CodeEditorViewModel, Task>? SharedCodeClosing { get; set; }
        private readonly HashSet<CodeEditorViewModel> closingCode = [];
        private bool skipSharedQuestion;

        // Service-driven teardown has already resolved unsaved changes. Dock's close command is the
        // person-facing route used by the tab's close box and close_document_tab.
        internal void CloseWithoutSharedQuestion(IDockable dockable)
        {
            var previous = skipSharedQuestion;
            skipSharedQuestion = true;
            try { CloseDockable(dockable); }
            finally { skipSharedQuestion = previous; }
        }

        private async Task CloseCode(CodeEditorViewModel editor)
        {
            if (!closingCode.Add(editor)) return;
            try
            {
                await SharedCodeClosing!(editor);
            }
            finally
            {
                closingCode.Remove(editor);
                if (editor.IsOpen) CloseWithoutSharedQuestion(editor);
            }
        }

        private readonly List<(IDockable Tab, Func<Task<bool>> Confirm)> closing = [];

        // One question at a time, whichever kind of file it's about (#8413): Close all tabs closes each tab without waiting for
        // the last, and a prompt over a prompt would leave the first to be answered last. Cancel keeps every tab still waiting,
        // as it keeps the one it names.
        private async Task CloseOnceConfirmed(IDockable tab, Func<Task<bool>> confirm)
        {
            if (closing.Exists(waiting => ReferenceEquals(waiting.Tab, tab))) return;
            closing.Add((tab, confirm));
            if (closing.Count > 1) return;
            try
            {
                // One that went while it waited, with its project say, has nothing left to ask about.
                while (closing.Count > 0 && (!IsThere(closing[0].Tab) || await closing[0].Confirm()))
                {
                    if (IsThere(closing[0].Tab)) CloseWithoutSharedQuestion(closing[0].Tab);
                    closing.RemoveAt(0);
                }
            }
            finally
            {
                closing.Clear();
            }

            static bool IsThere(IDockable tab) => tab.Owner is IDock { VisibleDockables: { } tabs } && tabs.Contains(tab);
        }

        public override void CloseDockable(IDockable? dockable)
        {
            if (!skipSharedQuestion && dockable is CodeEditorViewModel code && SharedCodeClosing is not null)
            {
                CloseCode(code).ListenErrors();
                return;
            }
            if (!skipSharedQuestion && dockable is RelatedDocumentEditorViewModel { IsDirty: true } carried)
            {
                CloseOnceConfirmed(carried, carried.ConfirmCloseAsync).ListenErrors();
                return;
            }
            if (dockable is ArchiveDocumentViewModel archive && (archive.IsModified || archive.Saving))
            {
                CloseOnceConfirmed(archive, archive.ConfirmCloseAsync).ListenErrors();
                return;
            }
            if (dockable is ProjectFileDocumentViewModel file && (file.IsModified || file.Applying))
            {
                CloseOnceConfirmed(file, file.ConfirmCloseAsync).ListenErrors();
                return;
            }
            if (dockable == null) return; // Dock's close command can lose its parameter during teardown.
            RememberToolSlots(dockable);
            base.CloseDockable(dockable);
            LayoutChanged?.Invoke();
        }

        /// <summary>Discard the saved manifest and rebuild the default arrangement, reusing the live
        /// document dock so open editor/designer tabs (and their service subscription) survive the reset. The tabs of every other
        /// document area come into it, and <paramref name="activeTab"/> stays in front.</summary>
        public IRootDock ResetLayout(IRootDock layout, IDockable? activeTab = null)
        {
            windowStateService.ResetLayoutManifest();
            var defaults = LayoutManifest.Default with
            {
                Tools = LayoutManifest.Default.Tools.Concat(toolsByKey
                    .Where(t => t.Key.StartsWith("addin:", StringComparison.Ordinal) && t.Value is not AddinToolWindowViewModel { IsWithdrawn: true })
                    .Select(t => HomeOfAddin(t.Key, t.Value, open: Locate(layout, t.Value) != null))).ToArray()
            };
            return BuildLayout(defaults, DocumentDock, activeTab);
        }

        // ---- build a fresh layout tree from a manifest ----

        // A tab left in an area that goes still counts as open, so its file can't be opened again and its unsaved text looks lost
        // (#8704). Taken from the lists and not closed: closing a tab disposes its editor.
        private void GatherTabs(IDocumentDock kept)
        {
            foreach (var area in DocumentAreas.Where(area => !ReferenceEquals(area, kept)).ToArray())
            {
                var tabs = area.VisibleDockables?.ToArray() ?? [];
                area.ActiveDockable = null;
                area.VisibleDockables?.Clear();
                foreach (var tab in tabs.Where(tab => !kept.VisibleDockables!.Contains(tab)))
                {
                    kept.VisibleDockables!.Add(tab);
                    InitDockable(tab, kept);
                }
            }
        }

        private IRootDock BuildLayout(LayoutManifest m, IDocumentDock? reuseDocument, IDockable? activeTab = null)
        {
            // Retire native hosts before reusing the tools in the incoming layout.
            foreach (var window in liveLayout?.Windows?.ToArray() ?? [])
            {
                if (window.Host is ToolHostWindow host) host.DiscardLayout();
                else window.Exit();
                RemoveWindow(window);
            }
            foreach (var tool in toolsByKey.Values.OfType<AddinToolWindowViewModel>().ToArray())
            {
                m = MoveToDocuments(MigrateAddinKey(m, tool), tool);
                if (tool.IsWithdrawn) toolsByKey.Remove("addin:" + tool.Id);
            }
            placedAsAsked.Clear();
            placedAsAsked.UnionWith(m.Tools.Where(t => t.AskedForDocuments).Select(t => t.Key));
            frontWhenSaved = m.Topology is { } tree ? FrontTabOf(tree) : null;
            closedSlots.Clear();
            emptiedRow = null;
            restoredWindows.Clear();
            restoredProportions.Clear();
            pendingToolDocks.Clear();
            pendingToolGroups.Clear();
            leftProportion = m.LeftProportion;
            rightProportion = m.RightProportion;
            lastPlacements.Clear();
            foreach (var state in m.Tools)
                lastPlacements[state.Key] = state;
            savedOrders.Clear();
            foreach (var state in m.Tools)
                savedOrders[state.Key] = state.Order;
            deferredTools.Clear();
            foreach (var state in m.Tools.Where(t => t.Key.StartsWith("addin:", StringComparison.Ordinal)))
                deferredTools[state.Key] = state;

            var knownStates = new List<ToolLayoutState>();
            var unknownKeys = new HashSet<string>();
            foreach (var state in m.Tools)
            {
                if (toolsByKey.ContainsKey(state.Key))
                    knownStates.Add(state);
                else if (!deferredTools.ContainsKey(state.Key) && unknownKeys.Add(state.Key))
                    Log.Warning("DockFactory: Skipping unknown layout tool key {Key}", state.Key);
            }

            List<ToolLayoutState> OpenIn(DockRegion r) =>
                knownStates.Where(t => t.Open && t.Region == r).OrderBy(t => t.Order).ToList();

            // LEFT — single ToolDock holding the left tool(s) (the toolbox).
            IToolDock? leftDock = null;
            var leftTools = OpenIn(DockRegion.Left)
                .Select(s => toolsByKey.GetValueOrDefault(s.Key)).OfType<Tool>().Cast<IDockable>().ToArray();
            if (leftTools.Length > 0)
            {
                leftDock = CreateToolDock();
                leftDock.VisibleDockables = CreateList(leftTools);
                leftDock.ActiveDockable = leftTools[0];
                leftDock.Alignment = Alignment.Left;
                leftDock.Proportion = m.LeftProportion;
            }

            // RIGHT — vertical stack of single-tool ToolDocks.
            RightDock = null;
            var rightStates = OpenIn(DockRegion.Right);
            if (rightStates.Any(s => toolsByKey.GetValueOrDefault(s.Key) is Tool))
            {
                var children = new List<IDockable>();
                foreach (var s in rightStates)
                {
                    if (toolsByKey.GetValueOrDefault(s.Key) is not Tool t) continue;
                    if (children.Count > 0) children.Add(new ProportionalDockSplitter());
                    children.Add(MakeToolDock(t, Alignment.Top, s.Proportion));
                }
                RightDock = new ProportionalDock
                {
                    Orientation = Orientation.Vertical,
                    Proportion = m.RightProportion,
                    CanClose = false,
                    CanFloat = false,
                    IsCollapsable = false,
                    Context = nameof(RightDock),
                    VisibleDockables = CreateList(children.ToArray()),
                };
            }

            // DOCUMENT dock (editor/designer file tabs + Object Browser / Translation Editor).
            // On reset we reuse the live dock so open editor/designer tabs — and the
            // DocumentDockService subscription bound to it — survive; only the manifest-managed
            // document tools (Object Browser / Translation Editor) are reconciled. Keep the same
            // VisibleDockables list instance so that subscription is not lost.
            DocumentDock dd;
            if (reuseDocument is DocumentDock live)
            {
                dd = live;
                dd.VisibleDockables ??= CreateList<IDockable>();
                GatherTabs(dd);
                foreach (var managed in dd.VisibleDockables.Where(d => KeyOf(d) != null || d is AddinToolWindowViewModel).ToList())
                    dd.VisibleDockables.Remove(managed);
            }
            else
            {
                dd = (DocumentDock)CreateDocumentDock();
                dd.CanClose = false;
                dd.CanFloat = false;
                dd.CanCreateDocument = false;
                dd.IsCollapsable = false;
                dd.VisibleDockables = CreateList<IDockable>();
            }
            dd.MinHeight = Math.Max(MinimumDocumentHeight, double.IsFinite(dd.MinHeight) ? dd.MinHeight : 0);
            DocumentDock = dd;

            var documentTools = OpenIn(DockRegion.Document)
                .Select(s => toolsByKey.GetValueOrDefault(s.Key)).OfType<IDockable>().ToArray();
            foreach (var d in documentTools)
                if (!dd.VisibleDockables!.Contains(d))
                    dd.VisibleDockables!.Add(d);
            if (documentTools.FirstOrDefault(d => !StaysBehind(d)) is { } front)
                dd.ActiveDockable = front;
            else if (dd.ActiveDockable is null || !dd.VisibleDockables!.Contains(dd.ActiveDockable))
                dd.ActiveDockable = dd.VisibleDockables!.FirstOrDefault();

            // MIDDLE — document on top, bottom tools side by side in a row below it.
            var middleChildren = new List<IDockable> { DocumentDock };
            var bottomStates = OpenIn(DockRegion.Bottom).Where(s => toolsByKey.GetValueOrDefault(s.Key) is Tool).ToArray();
            if (bottomStates.Length > 0)
            {
                // One height for all of them: the greatest saved, so that no window comes back lower than it was.
                var row = MakeBottomRow(bottomStates.Max(s => s.Proportion));
                row.VisibleDockables = CreateList(Interleave(bottomStates
                    .Select(s => (IDockable)MakeToolDock((Tool)toolsByKey[s.Key], Alignment.Bottom, null)).ToList()));
                middleChildren.Add(new ProportionalDockSplitter());
                middleChildren.Add(row);
            }
            MiddleDock = new ProportionalDock
            {
                Orientation = Orientation.Vertical,
                CanClose = false,
                IsCollapsable = false,
                CanFloat = false,
                Context = nameof(MiddleDock),
                VisibleDockables = CreateList(middleChildren.ToArray()),
            };

            // MAIN horizontal split: [left?] middle [right?]
            var horiz = new List<IDockable>();
            if (leftDock != null) horiz.Add(leftDock);
            horiz.Add(MiddleDock);
            if (RightDock != null) horiz.Add(RightDock);

            var mainLayout = new ProportionalDock
            {
                Orientation = Orientation.Horizontal,
                CanFloat = false,
                VisibleDockables = CreateList(Interleave(horiz)),
            };

            if (m.Topology is { Kind: "split" } topology && ValidTopology(topology) && RestoreTopology(topology) is ProportionalDock restoredMain)
            {
                mainLayout = restoredMain;
                RightDock = Find<ProportionalDock>(mainLayout, d => (d.Context as string) == nameof(RightDock));
                MiddleDock = Find<ProportionalDock>(mainLayout, d => (d.Context as string) == nameof(MiddleDock)) ?? MiddleDock;
            }

            // The tab in use stays in front, unless the layout has a tool's tab there.
            if (activeTab is not null && dd.VisibleDockables!.Contains(activeTab)
                && (dd.ActiveDockable is null || KeyOf(dd.ActiveDockable) is null || StaysBehind(dd.ActiveDockable)))
                dd.ActiveDockable = activeTab;

            var rootDock = CreateRootDock();
            rootDock.IsFocusableRoot = true;
            rootDock.IsCollapsable = false;
            rootDock.ActiveDockable = mainLayout;
            rootDock.DefaultDockable = mainLayout;
            rootDock.VisibleDockables = CreateList<IDockable>(mainLayout);
            liveLayout = rootDock;
            // Recreate the ordinary close/show paths before exposing the restored layout.
            // Closed add-ins need a temporary leaf until their real tool registers.
            var closed = m.Tools.Where(t => !t.Open).Select(t => t.Key).ToHashSet();
            var placeholders = new List<string>();
            if (m.Topology != null)
            {
                foreach (var key in closed.Where(k => deferredTools.ContainsKey(k) && !toolsByKey.ContainsKey(k)))
                {
                    if (!pendingToolDocks.Remove(key, out var pending)) continue;
                    var placeholder = new Tool { CanClose = true };
                    toolsByKey[key] = placeholder;
                    placeholders.Add(key);
                    pending.VisibleDockables!.Add(placeholder);
                    if (!pendingToolDocks.Values.Contains(pending)) pendingToolGroups.Remove(pending);
                }
                InitLayout(rootDock);
                foreach (var key in closed)
                    if (toolsByKey.TryGetValue(key, out var tool) && FindContainer(rootDock, tool) != null)
                        CloseDockable(tool);
                foreach (var key in placeholders) toolsByKey.Remove(key);
                foreach (var key in closed)
                    if (lastPlacements.TryGetValue(key, out var placement))
                        lastPlacements[key] = placement with { Open = false };
            }
            if (m.Floating.Count > 0)
            {
                InitLayout(rootDock);
                var used = new HashSet<string>();
                foreach (var saved in m.Floating)
                {
                    var tools = saved.Tools.Where(k => toolsByKey.TryGetValue(k, out var tool)
                            && tool is Tool && used.Add(k))
                        .Select(k => toolsByKey[k]).ToArray();
                    if (tools.Length == 0) continue;
                    // Older manifests have only individual home placements. Preserve a saved
                    // floating tab group there too, rather than returning it as separate panes.
                    if (m.Topology == null && tools[0].Owner is IToolDock home)
                    {
                        foreach (var tool in tools.Skip(1))
                            if (tool.Owner is IToolDock source && !ReferenceEquals(source, home)
                                && lastPlacements.GetValueOrDefault(KeyOf(tool)!)?.Region
                                    == lastPlacements.GetValueOrDefault(KeyOf(tools[0])!)?.Region)
                                MoveDockable(source, home, tool, home.VisibleDockables!.LastOrDefault());
                    }
                    foreach (var tool in tools) RememberToolSlots(tool, restoring: true);
                    foreach (var tool in tools) RemoveDockable(tool, false);
                    var group = CreateToolDock();
                    group.VisibleDockables = CreateList(tools);
                    group.ActiveDockable = tools.FirstOrDefault(t => KeyOf(t) == saved.ActiveTool) ?? tools[0];
                    var window = CreateWindowFrom(group);
                    if (window == null)
                    {
                        foreach (var tool in tools) RemoveDockable(tool, false);
                        foreach (var tool in tools.OfType<Tool>()) PlaceTool(rootDock, tool, rightFallback: true);
                        continue;
                    }
                    window.X = saved.X;
                    window.Y = saved.Y;
                    window.Width = saved.Width;
                    window.Height = saved.Height;
                    restoredWindows[window] = saved;
                    AddWindow(rootDock, window);
                }
            }
            return rootDock;
        }

        // Nobody asks for an add-in's window among the documents when it registers, so it comes in front only where it was (#8918).
        private bool StaysBehind(IDockable tab) => tab is AddinToolWindowViewModel { ForDocuments: true } && KeyOf(tab) != frontWhenSaved;

        private static string? FrontTabOf(DockLayoutNode node) => node.Kind == "document" ? node.ActiveTool
            : node.Children?.Select(FrontTabOf).FirstOrDefault(key => key is not null);

        private static bool ValidTopology(DockLayoutNode root)
        {
            var keys = new HashSet<string>();
            var documents = 0;
            bool Visit(DockLayoutNode node)
            {
                if (node.Tools == null || node.Children == null || node.Tools.Any(k => !keys.Add(k)))
                    return false;
                if (node.Kind == "document") documents++;
                return node.Kind is "split" or "tool" or "document" && node.Children.All(Visit);
            }
            return Visit(root) && documents == 1;
        }

        private DockLayoutNode? CaptureTopology(IDockable node)
        {
            if (node is not IDock dock) return null;
            var kind = node is IDocumentDock ? "document" : node is IToolDock ? "tool" : "split";
            // Save removed branches alongside live ones; Tools.Open keeps them closed on restore.
            var slots = closedSlots.Values.SelectMany(p => p).ToArray();
            IEnumerable<IDockable> SavedChildren(IDock parent) =>
                liveLayout != null && !ReferenceEquals(parent, liveLayout.DefaultDockable)
                    && FindContainer(liveLayout, parent) == null && slots.FirstOrDefault(s => ReferenceEquals(s.Parent, parent)) is { } saved
                    ? saved.Siblings.Select(s => s.Dock)
                    : (parent.VisibleDockables ?? CreateList<IDockable>()).Where(d => d is not IProportionalDockSplitter);
            bool WasInside(IDockable branch, IDockable child) => branch is IDock parent
                && SavedChildren(parent).Any(d => ReferenceEquals(d, child) || WasInside(d, child));
            var children = SavedChildren(dock).ToList();
            var proportions = new Dictionary<IDockable, double>();
            foreach (var slot in closedSlots.Values.SelectMany(p => p).Where(s => ReferenceEquals(s.Parent, dock)))
            {
                if (liveLayout != null && FindContainer(liveLayout, dock) == null)
                    foreach (var (sibling, proportion) in slot.Siblings) proportions[sibling] = proportion;
                if (children.Contains(slot.Child)) continue;
                // Dock may have promoted a surviving descendant when it collapsed this branch.
                children.RemoveAll(child => WasInside(slot.Child, child));
                var index = slot.Siblings.TakeWhile(s => !ReferenceEquals(s.Dock, slot.Child))
                    .Count(s => children.Contains(s.Dock));
                children.Insert(Math.Min(index, children.Count), slot.Child);
                foreach (var (sibling, proportion) in slot.Siblings) proportions[sibling] = proportion;
            }
            string? SavedKey(IDockable child) => KeyOf(child) ?? closedSlots
                .FirstOrDefault(p => p.Value.Count > 0 && ReferenceEquals(p.Value[0].Child, child)).Key;
            var keys = children.Select(SavedKey).OfType<string>()
                .Concat(pendingToolDocks.Where(p => ReferenceEquals(p.Value, dock)).Select(p => p.Key)).ToArray();
            var pendingGroup = node is IToolDock group ? pendingToolGroups.GetValueOrDefault(group) : null;
            if (pendingGroup != null)
                keys = keys.OrderBy(k => pendingGroup.Tools.ToList().IndexOf(k)).ToArray();
            DockLayoutNode? CaptureChild(IDockable child)
            {
                var captured = CaptureTopology(child);
                return captured != null && proportions.TryGetValue(child, out var proportion)
                    ? captured with { Proportion = double.IsNaN(proportion) ? null : proportion } : captured;
            }
            return new DockLayoutNode(kind, double.IsNaN(node.Proportion) ? null : node.Proportion,
                node is IProportionalDock pd ? pd.Orientation : Orientation.Horizontal,
                node is IToolDock td ? td.Alignment : Alignment.Unset, node.Context as string,
                keys, pendingGroup?.ActiveTool ?? (dock.ActiveDockable is { } active ? KeyOf(active) : null),
                kind == "split" ? children.Select(CaptureChild).OfType<DockLayoutNode>().ToArray() : []);
        }

        private IDock? RestoreTopology(DockLayoutNode node)
        {
            IDock dock;
            if (node.Kind == "document")
                dock = DocumentDock!;
            else if (node.Kind == "tool")
            {
                var td = CreateToolDock();
                td.Alignment = node.Alignment;
                td.VisibleDockables = CreateList(node.Tools.Where(toolsByKey.ContainsKey)
                    .Select(k => toolsByKey[k]).OfType<Tool>().Cast<IDockable>().ToArray());
                foreach (var key in node.Tools.Where(k => !toolsByKey.ContainsKey(k) && deferredTools.ContainsKey(k)))
                    pendingToolDocks[key] = td;
                if (pendingToolDocks.Values.Contains(td))
                    pendingToolGroups[td] = node;
                if (td.VisibleDockables.Count == 0 && !pendingToolDocks.Values.Contains(td))
                    return null;
                dock = td;
            }
            else
                dock = new ProportionalDock
                {
                    Orientation = node.Orientation,
                    CanClose = false,
                    CanFloat = false,
                    IsCollapsable = false,
                    VisibleDockables = CreateList(Interleave(node.Children.Select(RestoreTopology).OfType<IDockable>().ToList())),
                };
            dock.Proportion = node.Proportion ?? double.NaN;
            restoredProportions[dock] = dock.Proportion;
            dock.Context = node.Context;
            dock.ActiveDockable = node.ActiveTool is { } activeKey && toolsByKey.TryGetValue(activeKey, out var active)
                && dock.VisibleDockables?.Contains(active) == true ? active : dock.VisibleDockables?.FirstOrDefault();
            return dock;
        }

        // The bottom tools' home: side by side under the documents, each at the row's full height, as VB6 opens its debugger
        // windows (measured, #8495). One under another, four of them had a row or two each. A saved height of 0 or none is the usual one.
        // There's only ever one row: a closed window comes back to it, so the one that went with its last window is used again, at its height.
        private ProportionalDock MakeBottomRow(double? height)
        {
            if (emptiedRow is { } row && liveLayout is not null && FindContainer(liveLayout, row) is null) return row;
            return new()
            {
                Orientation = Orientation.Horizontal,
                Proportion = height is > 0 ? height.Value : LayoutManifest.DefaultBottomHeight,
                CanClose = false,
                CanFloat = false,
                IsCollapsable = false,
                Context = LayoutManifest.BottomRow,
                VisibleDockables = CreateList<IDockable>(),
            };
        }

        private ProportionalDock? emptiedRow;

        // The row stays for a single window, where Dock would take it out. With its last window it goes, or its height stays empty (#9463).
        public override void CollapseDock(IDock dock)
        {
            var row = (dock.Context as string) == LayoutManifest.BottomRow ? dock as ProportionalDock : null;
            if (row is { VisibleDockables: not { Count: > 0 } }) (emptiedRow = row).IsCollapsable = true;
            base.CollapseDock(dock);
            if (row is not null) row.IsCollapsable = false;
        }

        private IToolDock MakeToolDock(Tool tool, Alignment alignment, double? proportion)
        {
            var d = CreateToolDock();
            d.ActiveDockable = tool;
            d.VisibleDockables = CreateList<IDockable>(tool);
            d.Alignment = alignment;
            if (proportion is { } p && !double.IsNaN(p))
                d.Proportion = p;
            return d;
        }

        // Dock writes back concrete proportions after the first render, so a NaN-proportioned dock
        // inserted into an already-laid-out stack gets squeezed to nothing. Give a runtime-inserted
        // dock the average of its (concrete) siblings so it appears at a fair size; null when the stack
        // has no sized tool docks yet (a single auto dock fills the region). Panes somebody docked over or
        // under each other stand in a stack of their own, which counts as one of them.
        private static double? FairProportion(IDock container)
        {
            var props = (container.VisibleDockables ?? new List<IDockable>())
                .Where(d => d is IToolDock || d is IProportionalDock && Find<IDocumentDock>(d, _ => true) is null)
                .Select(d => d.Proportion)
                .Where(p => !double.IsNaN(p) && p > 0)
                .ToList();
            return props.Count > 0 ? props.Average() : (double?)null;
        }

        private static IDockable[] Interleave(List<IDockable> items)
        {
            var res = new List<IDockable>();
            for (int i = 0; i < items.Count; i++)
            {
                if (i > 0) res.Add(new ProportionalDockSplitter());
                res.Add(items[i]);
            }
            return res.ToArray();
        }

        // ---- capture the live tree back into a manifest (Closing save) ----

        // Temporary run-mode hides must never become the persisted layout, even on shutdown or a named-layout save.
        internal LayoutManifest? SuspendedLayout { get; set; }

        public LayoutManifest CaptureManifest(IRootDock layout)
        {
            if (SuspendedLayout is { } beforeRun) return beforeRun;
            var main = layout.DefaultDockable as IDock;

            var left = leftProportion;
            if (main?.VisibleDockables?.OfType<IToolDock>().FirstOrDefault(d => d.Alignment == Alignment.Left)
                is { Proportion: > 0 } ld)
                left = ld.Proportion;

            var right = rightProportion;
            if (Find<IProportionalDock>(layout, d => (d.Context as string) == nameof(RightDock))
                is { Proportion: > 0 } rd)
                right = rd.Proportion;

            var floating = new List<FloatingLayoutState>();
            foreach (var window in layout.Windows ?? [])
            {
                if (window.Layout == null) continue;
                IEnumerable<IDockable> Leaves(IDockable node) => node is IDock dock
                    ? (dock.VisibleDockables ?? []).SelectMany(Leaves) : [node];
                var keys = Leaves(window.Layout).Select(KeyOf).OfType<string>().ToArray();
                if (keys.Length == 0) continue;
                IDockable active = window.Layout;
                while (active is IDock { ActiveDockable: { } child }) active = child;
                var host = window.Host as Window;
                var scaling = host?.RenderScaling ?? 1;
                floating.Add(restoredWindows.TryGetValue(window, out var pending) ? pending : host is ToolHostWindow toolHost ? toolHost.Capture(keys, KeyOf(active)) : new FloatingLayoutState(keys, KeyOf(active),
                    (host?.Position.X ?? window.X) / scaling, (host?.Position.Y ?? window.Y) / scaling,
                    host?.Width ?? window.Width, host?.Height ?? window.Height, host?.WindowState ?? WindowState.Normal));
            }
            var floatingKeys = floating.SelectMany(w => w.Tools).ToHashSet();
            var states = new List<ToolLayoutState>(LayoutManifest.Default.Tools.Count);
            foreach (var def in LayoutManifest.Default.Tools)
            {
                var located = Locate(layout, toolsByKey[def.Key]);
                states.Add(located is { } loc
                    ? new ToolLayoutState(def.Key, true, loc.Region, loc.Order, loc.Proportion)
                    : lastPlacements.GetValueOrDefault(def.Key, def) with { Open = floatingKeys.Contains(def.Key) });
            }

            foreach (var key in deferredTools.Keys.Concat(toolsByKey.Keys.Where(k => k.StartsWith("addin:", StringComparison.Ordinal))).Distinct())
            {
                var tool = toolsByKey.GetValueOrDefault(key);
                var saved = lastPlacements.GetValueOrDefault(key) ?? deferredTools.GetValueOrDefault(key) ?? HomeOfAddin(key, tool, open: false);
                // An add-in takes one back when its file is closed. Its place was the usual one, so the layout doesn't grow by each file.
                if (saved.Region == DockRegion.Document && tool is AddinToolWindowViewModel { ForDocuments: true, IsWithdrawn: true }) continue;
                var located = tool is not null ? Locate(layout, tool) : null;
                states.Add(located is { } loc
                    ? new ToolLayoutState(key, true, loc.Region, loc.Order, loc.Proportion) { AskedForDocuments = placedAsAsked.Contains(key) }
                    : toolsByKey.ContainsKey(key) ? saved with { Open = floatingKeys.Contains(key) } : saved);
            }

            leftProportion = left;
            rightProportion = right;
            foreach (var state in states)
                lastPlacements[state.Key] = state;
            return new LayoutManifest(LayoutManifest.CurrentVersion, left, right, states)
            {
                Topology = layout.DefaultDockable is { } tree ? CaptureTopology(tree) : null,
                Floating = floating,
            };
        }

        private (DockRegion Region, int Order, double? Proportion)? Locate(IRootDock layout, IDockable tool)
        {
            // Resolve the container by searching DOWN from the live root — never via tool.Owner, which
            // goes stale on closed/orphaned dockables (a discarded ToolDock keeps pointing at its old
            // parent) and would otherwise report a closed tool as still open.
            var container = FindContainer(layout, tool);
            if (container is null)
                return null; // not in the live tree → closed

            // Ignore editor/designer tabs when ordering the manifest-managed document tools.
            if (container is IDocumentDock && (tool is Document || tool is AddinToolWindowViewModel))
            {
                var order = container.VisibleDockables!
                    .Where(d => KeyOf(d) != null || d is AddinToolWindowViewModel)
                    .TakeWhile(d => !ReferenceEquals(d, tool)).Count();
                return (DockRegion.Document, order, null);
            }
            if (tool is Document) return null;

            if (container is IToolDock td && FindContainer(layout, td) is { } parent)
            {
                double? prop = double.IsNaN(td.Proportion) ? null : td.Proportion;

                if (ReferenceEquals(parent, layout.DefaultDockable) && td.Alignment == Alignment.Left)
                    return (DockRegion.Left, td.VisibleDockables?.IndexOf(tool) ?? 0, prop);

                var ctx = parent.Context as string;
                if (ctx == nameof(RightDock))
                    return (DockRegion.Right, ToolDockIndex(parent, td), prop);
                // Its share of the height is what a manifest with no split tree goes by. The tree has its width.
                if (ctx == LayoutManifest.BottomRow)
                    return (DockRegion.Bottom, ToolDockIndex(parent, td), double.IsNaN(parent.Proportion) ? null : parent.Proportion);
                if (ctx == nameof(MiddleDock))
                    return (DockRegion.Bottom, ToolDockIndex(parent, td), prop);
            }

            if (container is IToolDock splitTool)
            {
                IDockable branch = splitTool;
                while (FindContainer(layout, branch) is { } ancestor && !ReferenceEquals(ancestor, layout.DefaultDockable))
                    branch = ancestor;
                var siblings = (layout.DefaultDockable as IDock)?.VisibleDockables;
                var documentBranch = siblings?.FirstOrDefault(d => Find<IDocumentDock>(d, _ => true) != null);
                if (siblings != null && documentBranch != null && !ReferenceEquals(branch, documentBranch)
                    && (!ReferenceEquals(branch, splitTool) || splitTool.Alignment != Alignment.Unset))
                    return (siblings.IndexOf(branch) < siblings.IndexOf(documentBranch) ? DockRegion.Left : DockRegion.Right,
                        container.VisibleDockables!.IndexOf(tool),
                        double.IsNaN(splitTool.Proportion) ? null : splitTool.Proportion);
            }

            Log.Debug("DockFactory: tool {Key} in an unrecognized dock; snapping to its default region", KeyOf(tool));
            // Beside the code, say, where somebody put it. The split tree has that place, and the right is for a layout without one (#8918).
            if (tool is AddinToolWindowViewModel { ForDocuments: true }) return (DockRegion.Right, int.MaxValue, null);
            return KeyOf(tool) is { } key && Home.TryGetValue(key, out var home)
                ? (home.Region, home.Order, home.Proportion)
                : null;
        }

        // The IDock that directly contains 'target' in the live tree, or null if not present.
        private static IDock? FindContainer(IDockable root, IDockable target)
        {
            if (root is IDock dock && dock.VisibleDockables != null)
            {
                foreach (var child in dock.VisibleDockables)
                {
                    if (ReferenceEquals(child, target))
                        return dock;
                    if (FindContainer(child, target) is { } found)
                        return found;
                }
            }
            return null;
        }

        private static int ToolDockIndex(IDock parent, IToolDock td)
        {
            int i = 0;
            foreach (var c in parent.VisibleDockables ?? new List<IDockable>())
            {
                if (ReferenceEquals(c, td)) return i;
                if (c is IToolDock) i++;
            }
            return i;
        }

        // ---- runtime open: place a tool into its home region, restoring its slot ----

        internal static LayoutManifest MigrateAddinKey(LayoutManifest manifest, AddinToolWindowViewModel tool)
        {
            var oldKey = "addin:" + tool.WindowId;
            var key = "addin:" + tool.Id;
            if (oldKey == key || !manifest.Tools.Any(t => t.Key == oldKey)) return manifest;
            string Rename(string value) => value == oldKey ? key : value;
            DockLayoutNode Node(DockLayoutNode node) => node with
            {
                Tools = node.Tools.Select(Rename).Distinct().ToArray(),
                ActiveTool = node.ActiveTool is { } active ? Rename(active) : null,
                Children = node.Children.Select(Node).ToArray(),
            };
            var hasCurrent = manifest.Tools.Any(t => t.Key == key);
            return manifest with
            {
                Tools = manifest.Tools.Where(t => t.Key != oldKey || !hasCurrent)
                    .Select(t => t with { Key = Rename(t.Key) }).ToArray(),
                Topology = manifest.Topology is { } topology ? Node(topology) : null,
            };
        }

        /// <summary>
        /// Moves a window that asks for a place among the documents there in a layout that was saved before it asked. Only from the right, where
        /// every add-in's window opened: anywhere else somebody put it. Once: the layout says from then on that it was asked for (#8918).
        /// </summary>
        internal static LayoutManifest MoveToDocuments(LayoutManifest manifest, AddinToolWindowViewModel tool)
        {
            var key = "addin:" + tool.Id;
            if (!tool.ForDocuments || !manifest.Tools.Any(t => t.Key == key && IsUnasked(t))) return manifest;
            DockLayoutNode Without(DockLayoutNode node) => node with
            {
                Tools = node.Tools.Where(k => k != key).ToArray(),
                ActiveTool = node.ActiveTool == key ? node.Tools.FirstOrDefault(k => k != key) : node.ActiveTool,
                Children = node.Children.Select(Without).ToArray(),
            };
            return manifest with
            {
                Tools = manifest.Tools.Select(t => t.Key == key ? ToolLayoutState.AmongDocuments(key, t.Open) : t).ToArray(),
                Topology = manifest.Topology is { } topology ? Without(topology) : null,
            };
        }

        private static bool IsUnasked(ToolLayoutState saved) => saved is { Region: DockRegion.Right, AskedForDocuments: false };

        private static ToolLayoutState HomeOfAddin(string key, IDockable? tool, bool open) => tool is AddinToolWindowViewModel { ForDocuments: true }
            ? ToolLayoutState.AmongDocuments(key, open) : new ToolLayoutState(key, open, DockRegion.Right, int.MaxValue, null);

        // The place it had at the right goes, with all that was kept to bring it back there.
        private void ForgetPlaceAtTheRight(string key, ToolLayoutState saved)
        {
            closedSlots.Remove(key);
            if (pendingToolDocks.Remove(key, out var pending))
            {
                if (pendingToolDocks.Values.Contains(pending))
                    pendingToolGroups[pending] = pendingToolGroups[pending] with { Tools = pendingToolGroups[pending].Tools.Where(k => k != key).ToArray() };
                else
                    pendingToolGroups.Remove(pending);
            }
            lastPlacements[key] = deferredTools[key] = ToolLayoutState.AmongDocuments(key, saved.Open);
            savedOrders[key] = int.MaxValue;
        }

        /// <param name="area">The document area in use, for a window that asks for a place there.</param>
        public void RegisterAddinTool(IRootDock layout, AddinToolWindowViewModel tool, IDocumentDock? area = null)
        {
            var key = "addin:" + tool.Id;
            toolsByKey[key] = tool;
            HexIDE.Automation.ToolAutomation.Register(tool, key);
            var oldKey = "addin:" + tool.WindowId;
            if (oldKey != key && deferredTools.Remove(oldKey, out var legacy))
            {
                deferredTools.TryAdd(key, legacy with { Key = key });
                if (lastPlacements.Remove(oldKey, out var placement))
                    lastPlacements.TryAdd(key, placement with { Key = key });
                if (savedOrders.Remove(oldKey, out var order)) savedOrders.TryAdd(key, order);
                if (closedSlots.Remove(oldKey, out var slots)) closedSlots.TryAdd(key, slots);
                if (pendingToolDocks.Remove(oldKey, out var pending))
                {
                    pendingToolDocks.TryAdd(key, pending);
                    var group = pendingToolGroups[pending];
                    pendingToolGroups[pending] = group with
                    {
                        Tools = group.Tools.Select(k => k == oldKey ? key : k).ToArray(),
                        ActiveTool = group.ActiveTool == oldKey ? key : group.ActiveTool,
                    };
                }
            }
            tool.KeepSavedWidth = deferredTools.GetValueOrDefault(key)?.Proportion is not null;
            if (!deferredTools.TryGetValue(key, out var saved) || saved.Open)
            {
                placingUnasked = tool.ForDocuments && key != frontWhenSaved;
                try { PlaceTool(layout, tool, rightFallback: true, area, unasked: true); }
                finally { placingUnasked = false; }
            }
            if (frontWhenSaved == key) frontWhenSaved = null;
        }

        // One step of the way back to a closed window's place. Dock takes a split out when a single pane is left in it, and moves that pane up.
        // Such a split goes to where the pane is now, with the pane in it: next to it, the pane would be there twice, often the code (#9223).
        private void PutBack(IRootDock layout, DockSlot slot)
        {
            IDock? HolderOf(IDockable of) => FindContainer(layout, of)
                ?? (layout.Windows ?? []).Select(window => window.Layout is { } floating ? FindContainer(floating, of) : null).FirstOrDefault(holder => holder is not null);
            IDockable? InPlace(IDockable pane) => HolderOf(pane) is not null ? pane
                : pane is IProportionalDock { VisibleDockables: { } within } ? within.Select(InPlace).FirstOrDefault(inner => inner is not null) : null;
            // One that somebody has moved elsewhere since stays there. The code can only have got a new neighbour.
            bool IsThere(IDockable pane) => FindContainer(slot.Parent, pane) is not null && (Find<IDocumentDock>(pane, _ => true) is not null
                || slot.Parent.VisibleDockables!.ElementAtOrDefault(slot.Index) is { } at && (ReferenceEquals(at, pane) || FindContainer(at, pane) is not null));

            var holder = HolderOf(slot.Child);
            if (holder is null && slot.Child is IProportionalDock { VisibleDockables: { } panes } split)
            {
                var stayed = panes.Where(pane => pane is not IProportionalDockSplitter).Select(InPlace).OfType<IDockable>().FirstOrDefault(IsThere);
                panes.Clear();
                if (stayed is not null)
                {
                    holder = HolderOf(stayed)!;
                    ApplyProportion(split, stayed.Proportion);
                    holder.VisibleDockables![holder.VisibleDockables.IndexOf(stayed)] = split;
                    panes.Add(stayed);
                    holder.ActiveDockable = split;
                    return;
                }
            }
            if (holder is null)
            {
                holder = slot.Parent;
                var list = holder.VisibleDockables ??= CreateList<IDockable>();
                var index = Math.Min(slot.Index, list.Count);
                if (holder is IProportionalDock && list.Count > 0)
                {
                    list.Insert(index, new ProportionalDockSplitter());
                    if (index == list.Count - 1) index++;
                }
                list.Insert(index, slot.Child);
            }
            if (ReferenceEquals(holder, slot.Parent))
                foreach (var (sibling, proportion) in slot.Siblings)
                    ApplyProportion(sibling, proportion);
            holder.ActiveDockable = slot.Child;
        }

        /// <param name="area">The document area in use, for an add-in's window that asks for a place among the documents.</param>
        /// <param name="unasked">Whether nobody asked to see it, so that such a window stays behind the tab in front (#8918).</param>
        public void PlaceTool(IRootDock layout, Tool tool, bool rightFallback, IDocumentDock? area = null, bool unasked = false)
        {
            var forDocuments = tool is AddinToolWindowViewModel { ForDocuments: true };
            if (tool is AddinToolWindowViewModel)
            {
                toolsByKey["addin:" + tool.Id] = tool;
                HexIDE.Automation.ToolAutomation.Register(tool, "addin:" + tool.Id);
            }
            var key = KeyOf(tool);
            if (key != null && forDocuments && placedAsAsked.Add(key)
                && (lastPlacements.GetValueOrDefault(key) ?? deferredTools.GetValueOrDefault(key)) is { } before && IsUnasked(before))
                ForgetPlaceAtTheRight(key, before);
            var staysBehind = forDocuments && unasked && key != frontWhenSaved;
            // A tab among the documents takes no other window's room, and a view that's built again loses the keyboard. So nothing else is touched.
            void AddTab(IDocumentDock documents, int index)
            {
                documents.VisibleDockables!.Insert(index, tool);
                InitDockable(tool, documents);
                if (staysBehind && documents.ActiveDockable is not null) return;
                documents.ActiveDockable = tool;
                if (!unasked) FocusDockable(documents, tool);
            }
            if (key != null && closedSlots.Remove(key, out var path) && path.Count > 0)
            {
                var leaf = path[0];
                if (forDocuments && leaf.Parent is IDocumentDock { VisibleDockables: { } tabs } home && FindContainer(layout, home) is not null)
                {
                    AddTab(home, Math.Min(leaf.Index, tabs.Count));
                    LayoutChanged?.Invoke();
                    return;
                }
                var inFront = staysBehind && leaf.Parent is IDocumentDock { ActiveDockable: { } tab } ? tab : null;
                if (!ReferenceEquals(leaf.Child, tool))
                    path[0] = leaf with
                    {
                        Child = tool,
                        Siblings = leaf.Siblings.Select(s => ReferenceEquals(s.Dock, leaf.Child)
                            ? ((IDockable)tool, s.Proportion) : s).ToArray(),
                    };
                foreach (var slot in path.AsEnumerable().Reverse())
                    PutBack(layout, slot);
                // Empty home docks will collapse again; reserve only panes that now hold tools.
                foreach (var parent in path.Select(s => s.Parent).Distinct())
                    if (parent.Context as string == nameof(MiddleDock)
                        && parent.VisibleDockables?.OfType<IDocumentDock>().FirstOrDefault() is { } documents)
                    {
                        var shares = parent.VisibleDockables.Where(d => d is not IDocumentDock
                            && Find<IToolDock>(d, t => t.VisibleDockables?.Count > 0) != null).Sum(d => d.Proportion);
                        if (double.IsFinite(shares) && shares < 1) ApplyProportion(documents, 1 - shares);
                    }
                InitDockable(path[^1].Parent, path[^1].Parent.Owner);
                if (inFront is not null) leaf.Parent.ActiveDockable = inFront;
                else if (!forDocuments || !unasked) FocusDockable((IDock)tool.Owner!, tool);
                RefreshLayout(layout);
                LayoutChanged?.Invoke();
                return;
            }
            if (key != null && pendingToolDocks.Remove(key, out var pending) && FindContainer(layout, pending) != null)
            {
                pending.VisibleDockables ??= CreateList<IDockable>();
                var group = pendingToolGroups[pending];
                var tabOrder = group.Tools.ToList();
                var index = pending.VisibleDockables.TakeWhile(t => tabOrder.IndexOf(KeyOf(t)!) < tabOrder.IndexOf(key)).Count();
                pending.VisibleDockables.Insert(index, tool);
                if (group.ActiveTool == key || pending.ActiveDockable == null)
                    pending.ActiveDockable = tool;
                if (!pendingToolDocks.Values.Contains(pending))
                    pendingToolGroups.Remove(pending);
                // The first layout pass can collapse an empty add-in slot before registration.
                IDockable branch = pending;
                while (FindContainer(layout, branch) is { } parent)
                {
                    foreach (var sibling in parent.VisibleDockables ?? CreateList<IDockable>())
                        if (restoredProportions.TryGetValue(sibling, out var savedProportion))
                            ApplyProportion(sibling, savedProportion);
                    branch = parent;
                }
                InitDockable(pending, pending.Owner);
                RefreshLayout(layout);
                LayoutChanged?.Invoke();
                return;
            }
            var placement = key != null ? lastPlacements.GetValueOrDefault(key) ?? deferredTools.GetValueOrDefault(key) ?? Home.GetValueOrDefault(key) : null;
            var region = placement?.Region ?? (forDocuments ? DockRegion.Document : rightFallback ? DockRegion.Right : DockRegion.Bottom);
            var order = placement?.Order ?? int.MaxValue;
            var proportion = placement?.Proportion;

            switch (region)
            {
                case DockRegion.Document:
                {
                    if (((forDocuments ? area : null) ?? DocumentDock) is not { } documents) return;
                    documents.VisibleDockables ??= CreateList<IDockable>();
                    var next = documents.VisibleDockables.FirstOrDefault(d =>
                        KeyOf(d) is { } k && savedOrders.GetValueOrDefault(k, int.MaxValue) > order);
                    var index = next != null ? documents.VisibleDockables.IndexOf(next) : documents.VisibleDockables.Count;
                    if (forDocuments)
                    {
                        AddTab(documents, index);
                        break;
                    }
                    documents.VisibleDockables.Insert(index, tool);
                    documents.ActiveDockable = tool;
                    InitDockable(tool, documents);
                    SetFocusedDockable(documents, tool);
                    break;
                }
                case DockRegion.Left:
                {
                    var left = GetOrCreateLeftDock(layout);
                    left.VisibleDockables ??= CreateList<IDockable>();
                    left.VisibleDockables.Insert(Math.Min(order, left.VisibleDockables.Count), tool);
                    left.ActiveDockable = tool;
                    // Initialize after adding the tool so Dock does not retain IsEmpty = true.
                    InitDockable(left, layout.DefaultDockable);
                    FocusDockable(left, tool);
                    break;
                }
                case DockRegion.Right:
                {
                    var rd = GetOrCreateRightDock(layout);
                    var td = MakeToolDock(tool, Alignment.Top, proportion ?? FairProportion(rd));
                    InsertToolDock(rd, td, order, documentFirst: false);
                    InitDockable(td, rd);
                    FocusDockable(td, tool);
                    break;
                }
                case DockRegion.Bottom:
                default:
                {
                    if (Find<IProportionalDock>(layout, d => (d.Context as string) == nameof(MiddleDock)) is not { } mid)
                        return;
                    var row = Find<IProportionalDock>(mid, d => (d.Context as string) == LayoutManifest.BottomRow);
                    var stack = row is null ? mid.VisibleDockables?.OfType<IToolDock>().ToArray() ?? [] : [];
                    // One tool docked there by hand gets a row round it at its own height.
                    if (stack.Length == 1 && mid.VisibleDockables!.IndexOf(stack[0]) is var at)
                    {
                        row = MakeBottomRow(stack[0].Proportion);
                        row.VisibleDockables!.Add(stack[0]);
                        ApplyProportion(stack[0], double.NaN);
                        mid.VisibleDockables[at] = row;
                    }
                    // Several stacked under each other by hand stay a stack.
                    else if (stack.Length > 1)
                    {
                        var stacked = MakeToolDock(tool, Alignment.Bottom, proportion ?? FairProportion(mid) ?? LayoutManifest.DefaultBottomHeight);
                        InsertToolDock(mid, stacked, order, documentFirst: true);
                        InitDockable(stacked, mid);
                        FocusDockable(stacked, tool);
                        break;
                    }
                    var beside = MakeToolDock(tool, Alignment.Bottom, row is null ? null : FairProportion(row));
                    if (row is null)
                    {
                        row = MakeBottomRow(proportion);
                        ReserveProportion(mid, row.Proportion);
                        mid.VisibleDockables ??= CreateList<IDockable>();
                        mid.VisibleDockables.Add(new ProportionalDockSplitter());
                        mid.VisibleDockables.Add(row);
                    }
                    InsertToolDock(row, beside, RowOrderOf(beside), documentFirst: false, RowOrderOf);
                    // After adding the tool, so that Dock doesn't keep the row as empty.
                    InitDockable(row, mid);
                    FocusDockable(beside, tool);
                    break;
                }
            }

            if (!forDocuments || region != DockRegion.Document) RefreshLayout(layout);
            LayoutChanged?.Invoke();
        }

        // Recreate the proportional presenters: Dock keeps local sizing values on them which
        // override later model updates. The document dock and its tab collection stay intact.
        private void RefreshLayout(IRootDock layout)
        {
            if (layout.DefaultDockable is IDock main)
                main.VisibleDockables = CreateList(main.VisibleDockables?.ToArray() ?? []);
        }

        // Dock prefers its cached collapsed share during layout, even after Proportion changes.
        private static void ApplyProportion(IDockable dock, double proportion)
        {
            dock.Proportion = proportion;
            dock.CollapsedProportion = proportion;
        }

        // Reserve the closed tool's share of a stack that has since expanded to fill its space.
        private static void ReserveProportion(IDock container, double proportion)
        {
            var siblings = container.VisibleDockables?.Where(d => d is not IProportionalDockSplitter).ToArray() ?? [];
            if (proportion <= 0 || proportion >= 1 || double.IsNaN(proportion))
                return;
            if (siblings.Any(d => double.IsNaN(d.Proportion)))
            {
                foreach (var sibling in siblings)
                    ApplyProportion(sibling, sibling.Proportion);
                return;
            }
            var total = siblings.Sum(d => d.Proportion);
            if (total > 0)
                foreach (var sibling in siblings)
                    ApplyProportion(sibling, sibling.Proportion * (1 - proportion) / total);
        }

        // Insert a single-tool dock into a stack at its home-order position, with a separating splitter.
        private void InsertToolDock(IDock container, IToolDock td, int order, bool documentFirst, Func<IToolDock, int>? orderOf = null)
        {
            container.VisibleDockables ??= CreateList<IDockable>();
            var list = container.VisibleDockables;

            int idx = list.Count;
            for (int i = 0; i < list.Count; i++)
                if (list[i] is IToolDock ex && (orderOf ?? HomeOrderOf)(ex) > order) { idx = i; break; }

            // Never insert ahead of the editor DocumentDock in the middle region.
            if (documentFirst && idx == 0 && list.Count > 0 && list[0] is IDocumentDock)
                idx = 1;

            // VisibleDockables is the alternating sequence [dock, splitter, dock, splitter, ...].
            // Front and mid insertions both prepend [splitter, dock] at the target dock's index
            // (yielding [td, splitter, next]); only the empty/append cases differ.
            if (list.Count == 0)
                list.Add(td);
            else if (idx >= list.Count)
            {
                list.Add(new ProportionalDockSplitter());
                list.Add(td);
            }
            else
            {
                list.Insert(idx, new ProportionalDockSplitter());
                list.Insert(idx, td);
            }
        }

        private ProportionalDock GetOrCreateRightDock(IRootDock layout)
        {
            if (Find<IProportionalDock>(layout, d => (d.Context as string) == nameof(RightDock)) is ProportionalDock existing)
            {
                RightDock = existing;
                return existing;
            }
            var main = (IDock)layout.DefaultDockable!;
            var rd = new ProportionalDock
            {
                Orientation = Orientation.Vertical,
                Proportion = rightProportion,
                CanClose = false,
                CanFloat = false,
                IsCollapsable = false,
                Context = nameof(RightDock),
                VisibleDockables = CreateList<IDockable>(),
            };
            main.VisibleDockables ??= CreateList<IDockable>();
            main.VisibleDockables.Add(new ProportionalDockSplitter());
            main.VisibleDockables.Add(rd);
            InitDockable(rd, main);
            RightDock = rd;
            return rd;
        }

        private IToolDock GetOrCreateLeftDock(IRootDock layout)
        {
            var main = (IDock)layout.DefaultDockable!;
            if (main.VisibleDockables?.OfType<IToolDock>().FirstOrDefault(d => d.Alignment == Alignment.Left) is { } existing)
                return existing;
            var left = CreateToolDock();
            left.Alignment = Alignment.Left;
            left.Proportion = leftProportion;
            left.VisibleDockables = CreateList<IDockable>();
            main.VisibleDockables ??= CreateList<IDockable>();
            ReserveProportion(main, left.Proportion);
            main.VisibleDockables.Insert(0, new ProportionalDockSplitter());
            main.VisibleDockables.Insert(0, left);
            return left;
        }

        // ---- helpers ----

        public string? KeyOf(IDockable dockable)
        {
            foreach (var kv in toolsByKey)
                if (ReferenceEquals(kv.Value, dockable)) return kv.Key;
            return null;
        }

        // A window's place in the row at the bottom. The saved order won't do: it's an index among the windows that were open, so one
        // that was open alone before a restart would stay in front of every other (#8495).
        private int RowOrderOf(IToolDock dock) => dock.ActiveDockable is { } active && KeyOf(active) is { } key
            ? LayoutManifest.PlaceInBottomRow(key) : int.MaxValue;

        private int HomeOrderOf(IDockable dockable) =>
            dockable is IToolDock { ActiveDockable: { } active } && KeyOf(active) is { } k
                ? savedOrders.GetValueOrDefault(k, Home.GetValueOrDefault(k)?.Order ?? int.MaxValue) : int.MaxValue;

        private static T? Find<T>(IDockable node, Func<T, bool> predicate) where T : class, IDockable
        {
            if (node is T t && predicate(t))
                return t;
            if (node is IDock dock && dock.VisibleDockables != null)
                foreach (var child in dock.VisibleDockables)
                    if (Find(child, predicate) is { } found)
                        return found;
            return null;
        }
    }

    private readonly HexIDE.Debugging.IBreakpointService breakpointService;
    private readonly HexIDE.Runtime.Debugging.IDebugController debugController;

    private void ShowResultsTool(ResultsToolViewModel tool)
    {
        if (FindDock<IDockable>(d => ReferenceEquals(d, tool)) is null)
        {
            OpenImmediateTool();
            dockFactory.AddDockable((IToolDock)Immediate.Owner!, tool);
        }
        ((IDock)tool.Owner!).ActiveDockable = tool;
        dockFactory.FocusDockable((IDock)tool.Owner!, tool);
    }

    internal MainViewViewModel(IWindowManager windowManager,
        ToolBoxToolViewModel toolBox,
        PropertiesToolViewModel properties,
        ImmediateToolViewModel immediate,
        FormLayoutToolViewModel formLayout,
        LocalsToolViewModel locals,
        WatchesToolViewModel watches,
        CallStackToolViewModel callStack,
        ProjectToolViewModel projectExplorer,
        ColorPaletteToolViewModel colorPalette,
        ObjectBrowserToolViewModel objectBrowser,
        TranslationEditorViewModel translationEditor,
        LanguageServersToolViewModel languageServers,
        HexIDE.Tools.ProtocolInspector.ProtocolInspectorToolViewModel protocolInspector,
        HexIDE.Tools.Diagnostics.DiagnosticsToolViewModel diagnostics,
        IProjectManager projectManager,
        IFocusedProjectUtil focusedProjectUtil,
        IProjectService projectService,
        IEditorService editorService,
        IDocumentDockService documentDockService,
        DockFactory dockFactory,
        IProjectRunnerService projectRunnerService,
        IEventBus eventBus,
        IRecentProjectsService recentProjectsService,
        IFindReplaceService findReplaceService,
        ISettingsService settingsService,
        IThemeService themeService,
        IKeymapService keymapService,
        ILanguageSwitchService languageSwitch,
        ILocalizationService localization,
        IAddinRegistry addinRegistry,
        AddinOptionsService addinOptionsService,
        IDeveloperModeService developerModeService,
        IStatusBarService statusBarService,
        IProfileService profileService,
        AddinMenuService addinMenuService,
        AddinCommandService addinCommandService,
        AddinToolWindowService addinToolWindowService,
        IWindowStateService windowStateService,
        HexIDE.Debugging.IBreakpointService breakpointService,
        HexIDE.Runtime.Debugging.IDebugController debugController,
        RecentEditsToolViewModel recentEdits,
        FindReferencesToolViewModel? findReferences,
        CallHierarchyToolViewModel? callHierarchy,
        // Not optional, like the two above: each optional parameter here doubles Pure.DI's search for the graph, and one
        // more took it past its 16,384-iteration limit (DIE031).
        TypeHierarchyToolViewModel? typeHierarchy,
        HexIDE.Debugging.ExternalDebugService? externalDebugger,
        HexIDE.Recovery.IRecoveryOffers? recoveryOffers,
        RunWithMenuViewModel? runWith,
        MakeWithMenuViewModel? makeWith,
        ProjectToolchainMakes? toolchainMakes,
        ILogFolderOpener? logFolderOpener,
        AddinProjectTemplateService projectTemplates,
        HexIDE.Printing.PrintedDocumentsViewModel printedDocuments)
    {
        ProjectTemplates = projectTemplates;
        PrintedDocuments = printedDocuments;
        logFolderOpener ??= new PlatformLogFolderOpener();
        OpenLogFolderCommand = new DelegateCommand(() => OpenLogFolderAsync(windowManager, localization, logFolderOpener).ListenErrors());
        RunWith = runWith;
        MakeWith = makeWith;
        if (findReferences is not null)
        {
            eventBus.Subscribe<NavigationLocationsEvent>(e => findReferences.ShowLocations(e.Locations));
            findReferences.LayoutResized += ScheduleLayoutSave;
            eventBus.Subscribe<ShowReferenceLocationsEvent>(e => findReferences.ShowLocations(e.Locations));
            eventBus.Subscribe<FindReferencesEvent>(e => findReferences.SearchAsync(e.Uri, e.Position).ListenErrors());
            findReferences.ShowRequested += () => ShowResultsTool(findReferences);
        }
        if (callHierarchy is not null)
        {
            eventBus.Subscribe<CallHierarchyEvent>(e => callHierarchy.SearchAsync(e.Uri, e.Position).ListenErrors());
            callHierarchy.LayoutResized += ScheduleLayoutSave;
            callHierarchy.ShowRequested += () => ShowResultsTool(callHierarchy);
        }
        if (typeHierarchy is not null)
        {
            eventBus.Subscribe<TypeHierarchyEvent>(e => typeHierarchy.SearchAsync(e.Uri, e.Position).ListenErrors());
            typeHierarchy.LayoutResized += ScheduleLayoutSave;
            typeHierarchy.ShowRequested += () => ShowResultsTool(typeHierarchy);
        }
        this.recoveryOffers = recoveryOffers;
        RecoverUnsavedWorkCommand = new DelegateCommand(
            () => (recoveryOffers?.ShowPendingAsync() ?? Task.CompletedTask).ListenErrors(),
            () => recoveryOffers is not null);
        RecentEdits = recentEdits;
        Profile = profileService;
        AddinMenuService = addinMenuService;
        AddinCommandService = addinCommandService;
        _addinToolWindowService = addinToolWindowService;
        addinToolWindowService.ToolRegistered   += tool =>
        {
            RegisterAddinTool(tool);
            ReportSkippedPanelWindows();
        };
        addinToolWindowService.ShowRequested    += tool => OpenOrActivateTool(tool, true);
        addinToolWindowService.ToolUnregistered += tool =>
        {
            if (IsToolInLayout(tool))
            {
                if (tool.ForDocuments) AddinWindowMoving?.Invoke();
                CloseTool(tool);
            }
            documentDockService.RecentlyClosed?.Forget(tool);
        };
        this.windowManager = windowManager;
        this.projectService = projectService;
        this.documentDockService = documentDockService;
        this.dockFactory = dockFactory;
        dockFactory.KeyboardFocusRequested += (dockable, reactivating) => KeyboardFocusRequested?.Invoke(dockable, reactivating);
        this.projectRunnerService = projectRunnerService;
        this.eventBus = eventBus;
        this.recentProjectsService = recentProjectsService;
        this.findReplaceService = findReplaceService;
        this.settingsService = settingsService;
        this.themeService = themeService;
        this.keymapService = keymapService;
        this.languageSwitch = languageSwitch;
        this.localization = localization;
        this.addinRegistry = addinRegistry;
        this.addinOptionsService = addinOptionsService;
        this.developerModeService = developerModeService;
        this.projectManager = projectManager;
        this.editorService = editorService;
        this.breakpointService = breakpointService;
        this.debugController = debugController;
        ExternalDebugger = externalDebugger;
        StartExternalDebugCommand = new DelegateCommand(() => StartExternalDebugAsync().ListenErrors(),
            () => externalDebugger is not null && !projectRunnerService.IsRunning);
        // An archive's, a project file's or a carried file's tab is its own code.
        BaseEditorWindowViewModel? ActiveWithCode(bool fromProjectExplorer) => fromProjectExplorer ? null
            : documentDockService.ActiveDocument is { } active
                && (active.OpenDocument is not null || active is ArchiveDocumentViewModel or ProjectFileDocumentViewModel
                    or RelatedDocumentEditorViewModel) ? active : null;
        ViewCodeCommand = new DelegateCommand<bool>(fromProjectExplorer =>
        {
            if (ActiveWithCode(fromProjectExplorer) is { } active)
            {
                if (active.OpenDocument is not { } document) documentDockService.TryActivate<BaseEditorWindowViewModel>(tab => tab == active);
                else if (document.Module is { } module) editorService.EditCode(module);
                else editorService.EditCode(document.Form);
            }
            else if (projectExplorer.ViewCodeCommand.CanExecute(null)) projectExplorer.ViewCodeCommand.Execute(null);
        }, fromProjectExplorer => ActiveWithCode(fromProjectExplorer) is not null
            || projectExplorer.ViewCodeCommand.CanExecute(null));
        projectExplorer.ViewCodeCommand.CanExecuteChanged += (_, _) => ViewCodeCommand.RaiseCanExecutedChanged();
        ViewCodeCommand.CanExecuteChanged += (_, _) => CommandManager.InvalidateRequerySuggested();
        ViewObjectCommand = new DelegateCommand(() =>
        {
            if (projectRunnerService.RunningProject is not null) return;
            if (ReferenceEquals(Layout.FocusedDockable, projectExplorer) && projectExplorer.ViewObjectCommand.CanExecute(null))
                projectExplorer.ViewObjectCommand.Execute(null);
            else if (documentDockService.ActiveDocument?.OpenDocument is { } document)
                editorService.EditForm(document.Form ?? document.Module?.FormPart);
            else if (projectExplorer.ViewObjectCommand.CanExecute(null)) projectExplorer.ViewObjectCommand.Execute(null);
        }, () => projectRunnerService.RunningProject is null
            && (documentDockService.ActiveDocument?.OpenDocument is { } document
                && (document.Form is not null || document.Module?.FormPart is not null)
                || projectExplorer.SelectedFormOrFormPart));
        OpenPropertiesCommand = new DelegateCommand(OpenPropertiesTool, () => projectRunnerService.RunningProject is null);
        OpenFormLayoutCommand = new DelegateCommand(OpenFormLayoutTool, () => projectRunnerService.RunningProject is null);
        OpenToolBoxCommand = new DelegateCommand(OpenToolBox, () => projectRunnerService.RunningProject is null);
        // When the interpreter breaks, bring the offending form/module's code editor forward. The editor view then
        // paints the amber current-statement bar and scrolls to it (it reads the controller's CurrentStop on open).
        debugController.Stopped += info =>
        {
            // What was typed during a loop with no DoEvents is still waiting, and goes to whichever window is in front: in the
            // IDE's code window it would edit the program, or answer a box (#8263). So the program's form has it first.
            if (info is { Reason: StopReason.Pause, HasStatement: true })
                Dispatcher.UIThread.Post(() =>
                {
                    if (debugController.State == DebugState.Paused) PauseFocusRequested?.Invoke();
                }, DispatcherPriority.Background);
            else if (info.Reason == StopReason.Pause) PauseFocusRequested?.Invoke();
            if (info.HasStatement) RevealBreak(info.Module);
        };
        StatusBar = statusBarService;
        eventBus.Subscribe<DesignerPlacementRefusedEvent>(e =>
            StatusBar.SetTemporaryMessage(e.Message, TimeSpan.FromSeconds(6)));
        debugController.Stopped += _ => Dispatcher.UIThread.Post(UpdateRunState);
        debugController.Continued += () => Dispatcher.UIThread.Post(UpdateRunState);
        ToolBox = toolBox;
        Properties = properties;
        Immediate = immediate;
        FormLayout = formLayout;
        Locals = locals;
        OpenBrandHomeCommand = new DelegateCommand(() => OpenBrandLink(Distribution.Current.HomeUrl), () => HasBrandHome);
        OpenBrandSupportCommand = new DelegateCommand(() => OpenBrandLink(Distribution.Current.SupportUrl), () => HasBrandSupport);
        OpenOutlineCommand = new DelegateCommand(() => OpenOrActivateTool(Outline, true));
        Watches = watches;
        CallStack = callStack;
        callStack.FrameShown += () =>
        {
            if (callStack.ShownFrame?.Module is { } module) RevealBreak(module);
        };
        ProjectExplorer = projectExplorer;
        var printing = new Printing.PrintCodeService(windowManager, editorService, settingsService, localization, UserRegion.Culture);
        ProjectExplorer.ConnectPrinting(printing, () => ActiveCodeDocument);
        PrintCommand = printing.CreatePrintCommand(() =>
        {
            var editor = ActiveCodeDocument;
            var explorer = ProjectExplorer.GetPrintContext(editor);
            var module = documentDockService.ActiveDocument?.OpenDocument ?? explorer.Module;
            return new Printing.PrintContext(module, explorer.Project ?? module?.Project, editor);
        });
        PrintSetupCommand = new DelegateCommand(printing.ShowSetup);
        ProjectExplorer.PrintContextChanged += PrintCommand.RaiseCanExecutedChanged;
        ColorPalette = colorPalette;
        ObjectBrowser = objectBrowser;
        TranslationEditor = translationEditor;
        LanguageServers = languageServers;
        LanguageServerNotice = languageServers.NoticeFor(documentDockService, id =>
        {
            OpenLanguageServers();
            languageServers.ShowServer(id);
        });
        OpenLanguageServersCommand = new DelegateCommand(OpenLanguageServers);
        ProtocolInspector = protocolInspector;
        Diagnostics = diagnostics;
        OpenDiagnosticsCommand = new DelegateCommand(OpenDiagnostics);
        OpenProtocolInspectorCommand = new DelegateCommand(OpenProtocolInspector);
        UseAutomationLaunch(HexIDE.Automation.Pipe.AutomationLaunch.Current);
        FocusedProjectUtil = focusedProjectUtil;

        this.windowStateService = windowStateService;
        NamedLayouts = new NamedLayoutService(windowStateService);

        Layout = dockFactory.CreateLayout();
        dockFactory.InitLayout(Layout);
        foreach (var tool in addinToolWindowService.Tools)
            RegisterAddinTool(tool);
        var lastPositions = new LastPositionHistory(eventBus);
        LastPositionCommand = new DelegateCommand(
            () => lastPositions.GoBack(editorService, ActiveCodeDocument),
            () => lastPositions.Entries.Count > 0);
        lastPositions.Changed += () =>
        {
            LastPositionCommand.RaiseCanExecutedChanged();
            Avalonia.Labs.Input.CommandManager.InvalidateRequerySuggested();
        };
        CodeEditorViewModel? previousCode = ActiveCodeDocument;
        documentDockService.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(IDocumentDockService.ActiveDocument)) return;
            PrintCommand.RaiseCanExecutedChanged();
            ViewCodeCommand.RaiseCanExecutedChanged();
            if (!ReferenceEquals(previousCode, ActiveCodeDocument)) previousCode?.LeaveLastPositionLine();
            previousCode = ActiveCodeDocument;
        };
        projectRunnerService.RunStarting += () =>
        {
            ActiveCodeDocument?.LeaveLastPositionLine();
            ActiveCodeDocument?.RecordLastPosition();
        };
        documentDockService.TrackTabs();
        ReopenClosedDocumentCommand = new DelegateCommand(
            () => documentDockService.ReopenClosedDocument(editorService),
            () => documentDockService.RecentlyClosed?.Entries.Count > 0);
        if (documentDockService.RecentlyClosed is { } history)
            ((System.Collections.Specialized.INotifyCollectionChanged)history.Entries).CollectionChanged += (_, _) =>
            {
                ReopenClosedDocumentCommand.RaiseCanExecutedChanged();
                ClosedDocumentMenuItems.Clear();
                foreach (var entry in history.Entries)
                    ClosedDocumentMenuItems.Add(new RecentProjectItemViewModel(entry.Title,
                        new DelegateCommand(() => documentDockService.ReopenClosedDocument(editorService, entry))));
            };

        // Eager-save wiring: baseline the just-restored layout (so a no-op gesture won't rewrite it),
        // debounce changes ~400ms, and listen for programmatic open/close. Mouse-driven changes
        // (splitter resize, drag-dock) are funnelled in by the view via ScheduleLayoutSave().
        _layoutSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _layoutSaveTimer.Tick += (_, _) => LoggedTimerCallback.Run("dock-layout save", FlushLayoutSaveDebounced);
        _lastSavedLayoutJson = LayoutManifestJson.Serialize(dockFactory.CaptureManifest(Layout));
        dockFactory.LayoutChanged += ScheduleLayoutSave;
        ReportSkippedPanelWindows();

        projectRunnerService.ErrorMet += ReportRuntimeError;

        // A startup form that cannot be built is reported the way a runtime error is, so the person sees it and
        // get_last_runtime_error returns it. It used to reach only the log, while F5 appeared to do nothing (#590).
        projectRunnerService.StartFailed += message => ReportEndedRun(message, startFailed: true);

        // So is a run that something ended: a construct HexIDE does not implement, a fault in the engine, or an
        // error Sub Main did not handle. Those reached only the log or an unrecorded message box (#754).
        projectRunnerService.RunFailed += message => ReportEndedRun(message, startFailed: false);

        // Recorded BEFORE the dialog, and deliberately not tied to its lifetime: stop_project and
        // shutdown_ide both close open dialogs, so anything that only exists while the modal is up is
        // gone by the time a caller looks. (docs/mcp-server-gaps.md)
        void ReportRuntimeError(RunFailure failure)
        {
            EndIfAsked(RecordErrorInRun(failure)).ListenErrors();
        }

        // Nothing of a run that failed to start, or that something ended, is still running when it is reported.
        // So End on its dialog has nothing to end, and its answer is not acted on. Acting on it would end whatever
        // run is live when the dialog closes, which can be a later one started meanwhile by run_project.
        void ReportEndedRun(string message, bool startFailed)
        {
            var reported = projectRunnerService.ReportedFailure;
            var location = projectRunnerService.FailureLocation;
            var detail = reported?.Failure.ParserDetail;
            RuntimeErrors.Record(message, location, detail);
            var text = startFailed || detail is not null ? WithErrorLocation(message, reported?.Project, location) : message;
            windowManager.ShowDialog(new RuntimeErrorViewModel(text)).ListenErrors();
        }

        RuntimeErrorViewModel RecordErrorInRun(RunFailure failure, bool canDebug = false)
        {
            RuntimeErrors.Record(failure.Text, failure.Location, failure.ParserDetail);
            // A halt shows the error's location in the dialog. Debug then reveals the suspended frame.
            var text = failure.ParserDetail is null ? failure.Text
                : WithErrorLocation(failure.Text, canDebug ? null : projectRunnerService.RunningProject, failure.Location);
            return new RuntimeErrorViewModel(text, canDebug);
        }

        // End on this dialog ends the run, as VB6's does. It used to close the dialog and leave the program
        // running (#600). The dialog answers true only for End. The run may have ended while the dialog was up,
        // so the runner is asked first.
        async Task EndIfAsked(RuntimeErrorViewModel vm)
        {
            if (await windowManager.ShowDialog(vm) && projectRunnerService.CanEndProject)
                projectRunnerService.EndProject();
        }

        // A run-time error nothing handles halts the program at the statement that raised it, as VB6's IDE does (#1011).
        // The dialog offers End and Debug, and nothing runs behind it. Debug breaks there with the procedure still live,
        // and Continue runs the statement again. Recorded before the dialog, as every run-time error is. A person cannot
        // close it without an answer (docs/vb6-fidelity-oracle/closing-the-run-time-error-dialog.md). A close from code,
        // as shutdown_ide makes, still answers false and takes Debug. stop_project ends the run past the dialog, and then answers
        // it with End, which has nothing left to end (#8490).
        projectRunnerService.ErrorTrapping = settingsService.ErrorTrapping;
        projectRunnerService.HaltHost = async failure =>
        {
            if (!await windowManager.ShowDialog(RecordErrorInRun(failure, canDebug: true)))
                return true;
            if (projectRunnerService.CanEndProject)
                projectRunnerService.EndProject();
            return false;
        };

        // Route `Debug.Print` output from the running program into the Immediate pane (VB6's Immediate window), as it is
        // written, so a line a statement left open shows at once and the next Debug.Print continues it (#1380).
        // Through RunningProgram.Written, which follows each run engine that registers or leaves: Current.Written would stay
        // with whichever observer was installed as the IDE started (#5945).
        RunningProgram.Written += text =>
        {
            Dispatcher.UIThread.Post(() =>
                Immediate.Document.Insert(Immediate.Document.TextLength, text.Replace("\r\n", "\n")));
        };

        var runVersion = 0;
        var refusalPrompt = new SemaphoreSlim(1);
        projectRunnerService.RunStarting += () => runVersion++;
        debugController.ResumeRefused += refusal =>
        {
            var run = runVersion;
            Dispatcher.UIThread.Post(() => ReportResumeRefusalAsync(refusal, run).ListenErrors());
        };
        debugController.EditsApplied += procedures =>
        {
            var names = string.Join(", ", procedures);
            Dispatcher.UIThread.Post(() => WriteImmediateLine(
                string.Format(localization.GetString("Str.Debug.EditsApplied"), names)));
        };

        void WriteImmediateLine(string text)
        {
            var line = string.Join(" ", text.ReplaceLineEndings("\n")
                .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            var document = Immediate.Document;
            if (document.TextLength > 0 && document.GetCharAt(document.TextLength - 1) != '\n')
                document.Insert(document.TextLength, "\n");
            document.Insert(document.TextLength, line + "\n");
        }

        async Task ReportResumeRefusalAsync(ResumeRefusal refusal, int run)
        {
            var location = refusal.Line > 0 ? $"{refusal.Module}({refusal.Line})" : refusal.Module;
            WriteImmediateLine(string.IsNullOrEmpty(location) ? refusal.Reason : $"{location}: {refusal.Reason}");
            await refusalPrompt.WaitAsync();
            try
            {
                if (run != runVersion || debugController.State != DebugState.Paused)
                    return;
                OpenImmediateTool();
                var result = await windowManager.TaskModalMessageBox(
                    localization.GetString("Str.ProjectRunner.EditWhileRunningConfirm"),
                    buttons: MessageBoxButtons.OkCancel, icon: MessageBoxIcon.Warning);
                if (result == MessageBoxResult.Ok && run == runVersion && debugController.State == DebugState.Paused)
                    projectRunnerService.EndProject();
            }
            finally
            {
                refusalPrompt.Release();
            }
        }

        // OK ends the session, as End does; Cancel leaves it stopped, its edits saved, for the developer to change and resume.
        async Task ReportExternalEditsRefusalAsync(string message, int run)
        {
            WriteImmediateLine(message);
            await refusalPrompt.WaitAsync();
            try
            {
                // Not "stopped": a refusal leaves the program stopped by definition, and the session learns of that stop
                // after the reply that raised this, so it can still read as resuming here.
                if (run != runVersion || externalDebugger is not { IsActive: true })
                    return;
                OpenImmediateTool();
                var result = await windowManager.TaskModalMessageBox(
                    localization.GetString("Str.ProjectRunner.EditWhileRunningConfirm"),
                    buttons: MessageBoxButtons.OkCancel, icon: MessageBoxIcon.Warning);
                if (result == MessageBoxResult.Ok && run == runVersion && externalDebugger.IsActive)
                    projectRunnerService.EndProject();
            }
            finally
            {
                refusalPrompt.Release();
            }
        }

        if (externalDebugger is not null)
        {
            externalDebugger.Output += text => Immediate.Document.Insert(Immediate.Document.TextLength, text);
            externalDebugger.Noticed += ShowImmediateTool;
            externalDebugger.Failed += message =>
            {
                Immediate.Document.Insert(Immediate.Document.TextLength, message + "\n");
                OpenImmediateTool();
            };
            // A launch that applies saved edits (#7616): what a resume saved, or why it was held, and an adapter's refusal of
            // the edits, which asks the reset prompt as an in-box refusal does.
            externalDebugger.ResumeNotice += (line, held) =>
            {
                void Write()
                {
                    WriteImmediateLine(line);
                    if (held) OpenImmediateTool();
                }
                if (Dispatcher.UIThread.CheckAccess()) Write();
                else Dispatcher.UIThread.Post(Write);
            };
            externalDebugger.EditsRefused += message =>
            {
                var run = runVersion;
                Dispatcher.UIThread.Post(() => ReportExternalEditsRefusalAsync(message, run).ListenErrors());
            };
            // The debugger stopped the program on an error (#8922). It's recorded and written to Immediate before the dialog, which goes when
            // the program goes on or ends without it.
            (HexIDE.Debugging.ExternalErrorStop Error, RuntimeErrorViewModel Dialog)? openError = null;
            async Task ReportExternalErrorAsync(HexIDE.Debugging.ExternalErrorStop error)
            {
                RuntimeErrors.Record(error.Text, externalDebugger.CurrentLocation is { } at ? new(new Uri(at.Uri).LocalPath, at.Line) : null);
                WriteImmediateLine(error.Text);
                var dialog = new RuntimeErrorViewModel(error.Text, canDebug: true, canContinue: true,
                    title: string.Format(localization.GetString("Str.Debug.External.ErrorTitle"), error.Debugger));
                openError = (error, dialog);
                bool end;
                try { end = await windowManager.ShowDialog(dialog); }
                finally { if (openError?.Dialog == dialog) openError = null; }
                if (externalDebugger.Error != error) return;
                if (end && projectRunnerService.CanEndProject)
                    projectRunnerService.EndProject();
                else if (dialog.Continues && projectRunnerService.CanContinueProject)
                    projectRunnerService.ContinueProject();
            }
            externalDebugger.ErrorStopped += error => ReportExternalErrorAsync(error).ListenErrors();
            externalDebugger.Changed += () =>
            {
                if (openError is not { } open || externalDebugger.Error == open.Error) return;
                openError = null; // It closes once, however many changes come before it has.
                open.Dialog.Pass();
            };
            HexIDE.Dap.DapStop? revealed = null;
            int? revealedFrame = null;
            externalDebugger.Changed += () =>
            {
                UpdateRunState();
                if (externalDebugger.Stop is not { } stop || externalDebugger.SelectedFrame is not { } frame)
                { revealed = null; revealedFrame = null; return; }
                var frameId = frame.GetProperty("id").GetInt32();
                var sameLocation = revealed is not null && stop.SessionId == revealed.SessionId &&
                    stop.NavigationGeneration == revealed.NavigationGeneration;
                if (sameLocation && frameId == revealedFrame) return;
                if (!sameLocation) { OpenLocalsTool(); OpenCallStackTool(); }
                revealed = stop;
                revealedFrame = frameId;
                if (externalDebugger.SelectedLocation is { } location)
                    editorService.NavigateTo(location.Uri, location.Line, 1);
            };
        }

        RemoveDocumentCommand = new DelegateCommand(() => RemoveActiveDocument().ListenErrors(),
            () => RemovableDocument != null);
        ProjectExplorer.ObservePropertyChanged(x => x.SelectedItem).Subscribe(_ => UpdateRemoveDocumentMenu());
        SaveProjectCommand = new DelegateCommand(SaveProject, () => projectManager.LoadedProjects.Count > 0);
        // A project opened again in its place, as after a switch of git branch, opens its tabs without anybody having asked (#8586).
        projectManager.ReloadStarted += () => dockFactory.ShowingUnasked |= projectManager.ReopensInPlace;
        projectManager.ReloadFinished += () =>
        {
            if (!projectManager.ReopensInPlace) return;
            dockFactory.ShowingUnasked = false;
            RunFocusReturning?.Invoke();
        };
        projectManager.ProjectLoaded += _ => SaveProjectCommand.RaiseCanExecutedChanged();
        projectManager.ProjectUnloaded += _ => SaveProjectCommand.RaiseCanExecutedChanged();
        SaveProjectAsCommand = new DelegateCommand(SaveProjectAs,
            () => projectManager.LoadedProjects.Any(project => project.Offers.MovesProjectFile));
        projectManager.ProjectLoaded += _ => SaveProjectAsCommand.RaiseCanExecutedChanged();
        projectManager.ProjectUnloaded += _ => SaveProjectAsCommand.RaiseCanExecutedChanged();

        SaveFormCommand = new DelegateCommand(() => SaveActiveForm(false),
            () => FocusedProjectUtil.FocusedForm != null
                || documentDockService.ActiveDocument is ProjectFileDocumentViewModel { IsReadOnlyDocument: false }
                || documentDockService.ActiveDocument is ArchiveDocumentViewModel { IsReadOnlyDocument: false });
        SaveFormAsCommand = new DelegateCommand(() => SaveActiveForm(true),
            () => FocusedProjectUtil.FocusedForm != null);

        // F5 doubles as Continue in break mode (VB6 semantics): resume if paused, otherwise start.
        StartDefaultProjectCommand = new DelegateCommand(
            () =>
            {
                if (projectRunnerService.CanContinueProject)
                    projectRunnerService.ContinueProject();
                else
                    projectRunnerService.StartDefaultProject();
            },
            () => projectRunnerService.CanStartDefaultProject || projectRunnerService.CanContinueProject);
        StartDefaultProjectWithFullCompileCommand = new DelegateCommand(() => projectRunnerService.RunStartupProject(fullCompile: true),
            () => projectRunnerService.CanStartDefaultProjectWithFullCompile);
        StepIntoProjectCommand = new DelegateCommand(StepInto, () => projectRunnerService.CanStepIntoProject);
        StepOverProjectCommand = new DelegateCommand(StepOver, () => projectRunnerService.CanStepOverProject);
        StepOutProjectCommand = new DelegateCommand(StepOut, () => projectRunnerService.CanStepOutProject);
        BreakProjectCommand = new DelegateCommand(projectRunnerService.BreakCurrentProject,
            () => projectRunnerService.CanBreakProject);
        EndProjectCommand = new DelegateCommand(projectRunnerService.EndProject,
            () => projectRunnerService.CanEndProject);
        RestartProjectCommand = new DelegateCommand(projectRunnerService.RestartProject,
            () => projectRunnerService.CanRestartProject);
        // What a project's type doesn't offer isn't offered here.
        ProjectReferencesCommand = new DelegateCommand(() => { _ = projectService.EditProjectReferences(FocusedProjectUtil.FocusedOrStartupProject!); },
            () => FocusedProjectUtil.FocusedOrStartupProject is { Offers.SetsReferences: true });
        ProjectComponentsCommand = new DelegateCommand(() => { _ = projectService.EditProjectComponents(FocusedProjectUtil.FocusedOrStartupProject!); },
            () => FocusedProjectUtil.FocusedOrStartupProject is { Offers.SetsComponents: true });
        ProjectPropertiesCommand = new DelegateCommand(() =>
            {
                if (FocusedProjectUtil.FocusedOrStartupProject is { } project)
                    projectService.EditProjectProperties(project).ListenErrors();
            },
            () => FocusedProjectUtil.FocusedOrStartupProject is { Offers.SetsProperties: true });
        MakeProjectCommand = new DelegateCommand(() => FocusedProjectUtil.FocusedOrStartupProject is { } project
            && toolchainMakes is not null ? toolchainMakes.MakeAsync(project) : Task.CompletedTask,
            // Offered only while the project's type has a maker, which its provider registers (#5621).
            () => FocusedProjectUtil.FocusedOrStartupProject is { Offers.Makes: true } project
                && projectService.CanMake(project) && toolchainMakes?.Offered(project).Count > 0);
        RemoveProjectCommand = new DelegateCommand(() => projectService.UnloadProject(FocusedProjectUtil.FocusedOrStartupProject!).ListenErrors(),
            () => FocusedProjectUtil.FocusedOrStartupProject != null);
        // Offered only with a group open, as VB6 offers it (measured, #746). Two projects loaded are a group, even before
        // HexIDE has made its Group1.
        MakeProjectGroupCommand = new DelegateCommand(MakeProjectGroup,
            () => (projectManager.CurrentGroup != null || projectManager.LoadedProjects.Count > 1)
                  && projectManager.LoadedProjects.Any(projectService.CanMake));
        projectManager.ProjectLoaded += _ => MakeProjectGroupCommand.RaiseCanExecutedChanged();
        projectManager.ProjectUnloaded += _ => MakeProjectGroupCommand.RaiseCanExecutedChanged();
        // A maker comes and goes with its provider (#5621), so what Make offers is asked again when one does.
        projectService.MakersChanged += () =>
        {
            MakeProjectCommand.RaiseCanExecutedChanged();
            MakeProjectGroupCommand.RaiseCanExecutedChanged();
        };

        AddFormCommand = new DelegateCommand(
            () => AddFormAsync().ListenErrors(),
            () => FocusedProjectUtil.FocusedOrStartupProject is { Offers.ChangesMembership: true });
        AddModuleCommand = new DelegateCommand(
            () => AddModuleAsync(ModuleKind.StandardModule).ListenErrors(),
            () => FocusedProjectUtil.FocusedOrStartupProject is { Offers.ChangesMembership: true });
        AddClassModuleCommand = new DelegateCommand(
            () => AddModuleAsync(ModuleKind.ClassModule).ListenErrors(),
            () => FocusedProjectUtil.FocusedOrStartupProject is { Offers.ChangesMembership: true });
        AddUserControlCommand = new DelegateCommand(
            () => AddUserControlAsync().ListenErrors(),
            () => FocusedProjectUtil.FocusedOrStartupProject is { Offers.ChangesMembership: true });
        AddPropertyPageCommand = new DelegateCommand(
            () => AddPropertyPageAsync().ListenErrors(),
            () => FocusedProjectUtil.FocusedOrStartupProject is { Offers.ChangesMembership: true });
        AddFileCommand = new DelegateCommand(
            () => AddFileAsync().ListenErrors(),
            () => FocusedProjectUtil.FocusedOrStartupProject is { Offers.ChangesMembership: true });

        bool HasActiveCodeWindow() => documentDockService.ActiveDocument is CodeEditorViewModel;
        ToggleBreakpointCommand = new DelegateCommand(ToggleBreakpoint, HasActiveCodeWindow);
        RunToCursorCommand = new DelegateCommand(RunToCursor, () => HasActiveCodeWindow() && debugController.CurrentStop is not { HasStatement: false });
        SetNextStatementCommand = new DelegateCommand(SetNextStatement, () => ExternalDebugger?.IsActive == true || (HasActiveCodeWindow() && debugController.CurrentStop is { HasStatement: true }));
        ShowNextStatementCommand = new DelegateCommand(ShowNextStatement, () => ExternalDebugger?.IsActive == true || debugController.CurrentStop is { HasStatement: true });
        OpenCallStackCommand = new DelegateCommand(OpenCallStackTool, () => ExternalDebugger?.IsActive == true || debugController.CurrentStop is not { HasStatement: false });
        EditWatchCommand = new DelegateCommand(EditWatch, () => Watches.SelectedRow is not null);

        // Routed commands listen to CommandManager, not to the delegate behind their binding.
        foreach (var command in new[] { ToggleBreakpointCommand, RunToCursorCommand, SetNextStatementCommand,
                     ShowNextStatementCommand, OpenCallStackCommand, EditWatchCommand, SaveProjectCommand, SaveProjectAsCommand })
            command.CanExecuteChanged += (_, _) => Avalonia.Labs.Input.CommandManager.InvalidateRequerySuggested();

        if (externalDebugger is not null)
            externalDebugger.Changed += () =>
            {
                SetNextStatementCommand.RaiseCanExecutedChanged();
                ShowNextStatementCommand.RaiseCanExecutedChanged();
                OpenCallStackCommand.RaiseCanExecutedChanged();
                RunToCursorCommand.RaiseCanExecutedChanged();
            };
        debugController.Stopped += _ =>
        {
            SetNextStatementCommand.RaiseCanExecutedChanged();
            ShowNextStatementCommand.RaiseCanExecutedChanged();
            OpenCallStackCommand.RaiseCanExecutedChanged();
            RunToCursorCommand.RaiseCanExecutedChanged();
        };
        debugController.Continued += () =>
        {
            SetNextStatementCommand.RaiseCanExecutedChanged();
            ShowNextStatementCommand.RaiseCanExecutedChanged();
            OpenCallStackCommand.RaiseCanExecutedChanged();
            RunToCursorCommand.RaiseCanExecutedChanged();
        };
        Watches.ObservePropertyChanged(x => x.SelectedRow)
            .Subscribe(_ => EditWatchCommand.RaiseCanExecutedChanged());

        bool CanSearchActiveDocument() =>
            documentDockService.ActiveDocument is HexIDE.Forms.ViewModels.ISearchableDocument;

        FindInCodeCommand = new DelegateCommand(findReplaceService.ShowFind, CanSearchActiveDocument);
        ReplaceInCodeCommand = new DelegateCommand(findReplaceService.ShowReplace, CanSearchActiveDocument);
        FindNextInCodeCommand = new DelegateCommand(findReplaceService.FindNext, CanSearchActiveDocument);

        FocusedProjectUtil.ObservePropertyChanged(x => x.FocusedOrStartupProject)
            .Subscribe(_ =>
            {
                SaveProjectAsCommand.RaiseCanExecutedChanged();
                ProjectReferencesCommand.RaiseCanExecutedChanged();
                ProjectComponentsCommand.RaiseCanExecutedChanged();
                ProjectPropertiesCommand.RaiseCanExecutedChanged();
                MakeProjectCommand.RaiseCanExecutedChanged();
                RemoveProjectCommand.RaiseCanExecutedChanged();
                AddFormCommand.RaiseCanExecutedChanged();
                AddModuleCommand.RaiseCanExecutedChanged();
                AddClassModuleCommand.RaiseCanExecutedChanged();
                AddUserControlCommand.RaiseCanExecutedChanged();
                AddPropertyPageCommand.RaiseCanExecutedChanged();
                AddFileCommand.RaiseCanExecutedChanged();
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(WindowTitle));
                RaiseDynamicMenuHeaders();
            });

        projectManager.ObservePropertyChanged(x => x.CurrentGroup)
            .Subscribe(_ =>
            {
                MakeProjectGroupCommand.RaiseCanExecutedChanged();
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(WindowTitle));
                RaiseDynamicMenuHeaders();
            });

        FocusedProjectUtil.ObservePropertyChanged(x => x.FocusedOrStartupProject)
            .Select(project => project?.ObservePropertyChanged(x => x.Name) ?? Observable.Empty<string>())
            .Switch()
            .Subscribe(_ =>
            {
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(WindowTitle));
                RaiseDynamicMenuHeaders();
            });

        projectManager.ObservePropertyChanged(x => x.CurrentGroup)
            .Select(group => group?.ObservePropertyChanged(x => x.Name) ?? Observable.Empty<string>())
            .Switch()
            .Subscribe(_ =>
            {
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(WindowTitle));
                RaiseDynamicMenuHeaders();
            });

        projectRunnerService.ObservePropertyChanged(x => x.CanEndProject)
            .Subscribe(_ => EndProjectCommand.RaiseCanExecutedChanged());

        projectRunnerService.ObservePropertyChanged(x => x.RunningProject)
            .Subscribe(_ => UpdateDesignerRunState());

        // A run pins its printed-documents folder at its first EndDoc; the bar lets it go after the run, once it's emptied.
        projectRunnerService.ObservePropertyChanged(x => x.RunningProject)
            .Subscribe(_ =>
            {
                if (projectRunnerService.RunningProject is null)
                    PrintedDocuments.RunEnded();
                else
                    PrintedDocuments.RunStarted();
            });

        projectRunnerService.ObservePropertyChanged(x => x.IsRunning)
            .Subscribe(_ =>
            {
                StartExternalDebugCommand.RaiseCanExecutedChanged();
                UpdateRunState();
            });

        FocusedProjectUtil.ObservePropertyChanged(x => x.FocusedOrStartupProject)
            .Subscribe(_ => RefreshRecentProjects());

        recentProjectsService.Changed += RefreshRecentProjects;

        RefreshRecentProjects();

        documentDockService.ObservePropertyChanged(x => x.ActiveDocument)
            .Subscribe(document =>
            {
                if (_activeDesigner != null && _activeDesignerUndoHandler != null)
                    _activeDesigner.UndoStack.Changed -= _activeDesignerUndoHandler;

                _activeDesigner = document as FormEditViewModel;
                _activeDesignerUndoHandler = null;

                if (_activeDesigner != null)
                {
                    _activeDesignerUndoHandler = UpdateUndoHeaders;
                    _activeDesigner.UndoStack.Changed += _activeDesignerUndoHandler;
                }
                UpdateUndoHeaders();
                SaveFormCommand.RaiseCanExecutedChanged();

                ToggleBreakpointCommand.RaiseCanExecutedChanged();
                RunToCursorCommand.RaiseCanExecutedChanged();
                SetNextStatementCommand.RaiseCanExecutedChanged();
                UpdateRemoveDocumentMenu();

                // Whether Find has anything to search is a property of the active document, so this is
                // the only moment at which the answer can change.
                FindInCodeCommand.RaiseCanExecutedChanged();
                ReplaceInCodeCommand.RaiseCanExecutedChanged();
                FindNextInCodeCommand.RaiseCanExecutedChanged();
            });

        // The Save/Remove "<form>" headers depend on the focused form, not just the project.
        FocusedProjectUtil.ObservePropertyChanged(x => x.FocusedForm)
            .Subscribe(_ =>
            {
                RaiseDynamicMenuHeaders();
                SaveFormCommand.RaiseCanExecutedChanged();
                SaveFormAsCommand.RaiseCanExecutedChanged();
                CommandManager.InvalidateRequerySuggested();
            });

        settingsService.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ISettingsService.ErrorTrapping))
                projectRunnerService.ErrorTrapping = settingsService.ErrorTrapping;
            if (e.PropertyName == nameof(ISettingsService.LoadUnsignedAddins))
                OnPropertyChanged(nameof(WindowTitle));
        };

        // Re-localize every code-built header live when the language changes.
        localization.LanguageChanged += () =>
        {
            RaiseDynamicMenuHeaders();
            UpdateUndoHeaders();
            UpdateRunState();
        };

        // Options → Language → Customize commits-and-closes the modal dialog, then publishes this event so
        // the Translation Editor tab opens on the now-unblocked dock. MainViewViewModel is an app-lifetime
        // singleton, so the subscription never needs disposing.
        eventBus.Subscribe<OpenTranslationEditorEvent>(_ => OpenTranslationEditor());
        // A message from somewhere that doesn't hold the status bar, such as a save that left files unwritten (#5920).
        eventBus.Subscribe<StatusMessageEvent>(e => StatusBar.SetTemporaryMessage(e.Message, TimeSpan.FromSeconds(10)));
        eventBus.Subscribe<OpenProtocolInspectorEvent>(e => OpenProtocolInspector(e.ConnectionId));
    }

    [Notify] private string undoHeader = "_Undo";
    [Notify] private string redoHeader = "_Redo";

    private FormEditViewModel? _activeDesigner;
    private System.Action? _activeDesignerUndoHandler;

    private void UpdateUndoHeaders()
    {
        UndoHeader = _activeDesigner is { CanUndo: true } d
            ? string.Format(localization.GetString("Str.Menu.Edit.UndoFormat"), d.UndoStack.GetUndoDisplayName(localization))
            : localization.GetString("Str.Menu.Edit.Undo");
        RedoHeader = _activeDesigner is { CanRedo: true } d2
            ? string.Format(localization.GetString("Str.Menu.Edit.RedoFormat"), d2.UndoStack.GetRedoDisplayName(localization))
            : localization.GetString("Str.Menu.Edit.Redo");
    }

    public void OnInitialized() => StartAsync().ListenErrors();

    /// <summary>
    /// Offers back the unsaved work of a run that ended without a clean exit (hexide-io/HexIDE#499), then opens what
    /// the start asks for. A project named on the command line opens either way. The new-project prompt is not shown
    /// when a project was just restored, since there is one to work in. A project that was asked for and isn't there is
    /// named first (#8545): an old shortcut otherwise looked as though HexIDE ignored it.
    /// </summary>
    private async Task StartAsync()
    {
        var restored = recoveryOffers is not null && await recoveryOffers.OfferAtStartAsync();
        if (Static.StartupProjectHook is { } hook)
        {
            await hook(projectService, projectManager);
            return;
        }
        if (Static.StartupProjectNotThere is { } notThere && await notThere() is { } path)
            await windowManager.MessageBox(localization.GetString("Str.NewProject.Msg.FileNotFound") + "\n\n" + path,
                localization.GetString("Str.NewProject.Msg.OpenProjectTitle"), MessageBoxButtons.Ok, MessageBoxIcon.Warning);
        if (settingsService.PromptForProjectOnStartup && !restored)
            await projectService.CreateNewProject();
    }

    public void Exit()
    {
        // Close the window rather than calling Shutdown(), so File > Exit goes through the same
        // Closing handler as the title-bar X — one interception point for the save-changes prompt.
        (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow?.Close();
    }

    public void NYI()
    {
        windowManager.MessageBox(localization.GetString("Str.Shell.NotImplemented"), null, MessageBoxButtons.Ok, MessageBoxIcon.Information);
    }

    private void MakeProjectGroup() => projectService.MakeProjectGroup().ListenErrors();

    private void SaveActiveForm(bool saveAs)
    {
        if (!saveAs && documentDockService.ActiveDocument is ArchiveDocumentViewModel archive)
        {
            archive.SaveAsync().ListenErrors();
            return;
        }
        if (!saveAs && documentDockService.ActiveDocument is ProjectFileDocumentViewModel file)
        {
            file.SaveAsync().ListenErrors();
            return;
        }
        // Use the document's save path so form code keeps format-on-save.
        if (documentDockService.ActiveDocument is FormEditViewModel designer)
        {
            if (saveAs) designer.SaveFormAs();
            else designer.SaveForm();
        }
        else if (documentDockService.ActiveDocument is CodeEditorViewModel code)
        {
            if (saveAs) code.SaveFormAs();
            else code.SaveForm();
        }
    }

    public void SaveProject() => projectService.SaveAllProjects(false).ListenErrors();

    public void SaveProjectAs() => projectService.SaveAllProjects(true).ListenErrors();

    public void OpenProject() => projectService.OpenProject().ListenErrors();

    private void RefreshRecentProjects()
    {
        RecentProjects.Clear();
        var recent = recentProjectsService.GetRecent();
        for (var i = 0; i < recent.Count; i++)
        {
            var path = recent[i];
            var index = i + 1;
            var header = $"_{index} {path}";
            var cmd = new DelegateCommand(() => OpenRecentProject(path));
            RecentProjects.Add(new RecentProjectItemViewModel(header, cmd));
        }
        OnPropertyChanged(nameof(HasRecentProjects));
    }

    private void OpenRecentProject(string path)
        => OpenRecentProjectAsync(path).ListenErrors();

    private async Task OpenRecentProjectAsync(string path)
    {
        await projectService.UnloadAllProjects();
        await projectService.OpenProject(path);
    }

    /// <summary>
    /// Edit ▸ Find, Edit ▸ Replace and F3 — enabled only while a document Find can actually search is
    /// active.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Commands rather than the plain methods these were, purely so they can be <em>disabled</em>. VB6
    /// greyed Find out when no code window was active, and that is the fidelity-correct answer for the
    /// form designer, the Object Browser, the Translation Editor and the Language &amp; Debug Servers
    /// document alike: better than offering a dialog that opens, accepts a search term and does nothing
    /// with it (hexide-io/HexIDE#363).
    /// </para>
    /// <para>
    /// Not the whole answer, because the dialog is modeless: one opened over a code window survives a
    /// switch to a tab that has no text, and its own buttons stay live. That path is covered inside
    /// <c>FindReplaceViewModel</c>, which says so rather than returning.
    /// </para>
    /// </remarks>
    public DelegateCommand FindInCodeCommand { get; }

    public DelegateCommand ReplaceInCodeCommand { get; }

    public DelegateCommand FindNextInCodeCommand { get; }

    public DelegateCommand MakeProjectCommand { get; }

    public DelegateCommand RemoveProjectCommand { get; }

    public DelegateCommand MakeProjectGroupCommand { get; }

    public void MakeProject() => projectService.MakeProject().ListenErrors();

    public void OpenOptions() => OpenOptionsAt(null);

    public void OpenAddInManager() => OpenOptionsAt("Str.Options.Node.AddIns");

    /// <summary>Opens Options on the page of the add-in in this package folder, or on Add-Ins when it has none (#8628).</summary>
    internal void OpenAddInOptions(string packageFolder) => OpenOptionsAt("Str.Options.Node.AddIns", packageFolder);

    private void OpenOptionsAt(string? initialNodeKey, string? initialAddin = null) => windowManager.ShowDialog(new OptionsViewModel(settingsService, themeService, keymapService, languageSwitch, addinRegistry, addinOptionsService, developerModeService, localization, eventBus, initialNodeKey, windowManager,
        projectService.ConfirmAddinWithdrawal, LanguageServers.ChatToolsCandidates, LookPage, initialAddin));

    // The window manager has the service that dresses its dialogs, and Options is one of them (#7491).
    private IOptionsPage? LookPage() => windowManager is WindowManager { Looks: { } looks } && LookPageViewModel.HasChoice(settingsService, looks)
        ? new LookPageViewModel(settingsService, looks, localization) : null;

    public void About()
    {
        const string upstreamNotice = "© 2026 The HexIDE Authors. Not affiliated with, endorsed by, or sponsored by Microsoft.";
        var brand = Distribution.Current;
        var languages = BrandText.LanguageChain(localization);
        var credits = new List<string>();
        foreach (var credit in brand.LocalizedCredits)
            credits.Add(credit.Resolve(languages));
        windowManager.ShowAbout(new AboutDialogOptions()
        {
            Copyright = brand.IsStock ? upstreamNotice : brand.Copyright ?? "",
            // A branded About still says what it is built on, and carries HexIDE's own notice (#2042).
            Provenance = brand.IsStock ? "" : string.Format(localization.GetString("Str.Dialog.About.Provenance"), BuildInfo.Display, upstreamNotice),
            Title = brand.IsStock ? $"{brand.Name} {BuildInfo.Display}" : brand.Name,
            SubTitle = brand.LocalizedTagline?.Resolve(languages) ?? localization.GetString("Str.Dialog.About.Tagline"),
            AdditionalCredits = credits,
            Icon = BrandAssets.Logo
        }).ListenErrors();
    }

    public async Task NewProject()
    {
        await projectService.CreateNewProject(replaceExisting: true);
    }

    public async Task AddProject(IProjectTemplate? projectTemplate)
    {
        if (projectTemplate == null)
            await projectService.CreateNewProject();
        else
            await projectService.CreateNewProject(projectTemplate);
    }

    private void DebuggingNotImplementedYet() =>
        windowManager.MessageBox("Debugging is not yet implemented. Maybe one day?", icon: MessageBoxIcon.Information).ListenErrors();

    // F8 (Step Into): from idle, start + break at the first statement; while paused, step one statement; while
    // running, break at the next. StepIntoProject handles all three states, so this is safe to invoke any time.
    public void StepInto() => projectRunnerService.StepIntoProject();
    public void StepOver() => projectRunnerService.StepOverProject();
    public void StepOut() => projectRunnerService.StepOutProject();
    // Run To Cursor (Ctrl+F8): run (starting the project if idle, else continuing) until the active editor's caret
    // line, then break — a one-shot temp breakpoint.
    public void RunToCursor()
    {
        if (documentDockService.ActiveDocument is HexIDE.Forms.ViewModels.CodeEditorViewModel code)
        {
            var line = code.Document.GetLineByOffset(code.CaretOffset).LineNumber;
            projectRunnerService.RunToCursorProject(code.Identity, line);
        }
    }

    // Debug → Add Watch: open the Add Watch dialog (new, empty). Edit Watch (Ctrl+W): re-open it for the Watches
    // window's selected row. Quick Watch (Shift+F9): show what the selection, or the name at the caret, is worth. Adding a
    // watch from either opens the Watches window, as in VB6 (measured, #8481).
    public void AddWatch() => ShowWatchesAfter(Watches.OpenAddWatchDialog()).ListenErrors();
    public void EditWatch() => Watches.EditSelected().ListenErrors();

    public void QuickWatch()
    {
        var expression = documentDockService.ActiveDocument is HexIDE.Forms.ViewModels.CodeEditorViewModel code
            ? code.SelectionLength > 0 ? code.Document.GetText(code.SelectionStart, code.SelectionLength)
                : Debugging.WatchedName.At(code.Document.Text, code.CaretOffset)
            : null;
        ShowWatchesAfter(Watches.QuickWatch(expression)).ListenErrors();
    }

    private async Task ShowWatchesAfter(Task<bool> adding)
    {
        if (await adding)
            OpenWatchesTool();
    }

    // Toggle a breakpoint on the active code editor's caret line (1-based), through the editor so a read-only line
    // is refused (#273 task 3.12). The gutter margin repaints itself via IBreakpointService.BreakpointsChanged, and
    // a live run picks it up immediately (ProjectRunnerService pushes it).
    public void ToggleBreakpoint()
    {
        if (documentDockService.ActiveDocument is HexIDE.Forms.ViewModels.CodeEditorViewModel code)
        {
            var line = code.Document.GetLineByOffset(code.CaretOffset).LineNumber;
            code.ToggleBreakpoint(line);
        }
    }

    public void ClearAllBreakpoints()
    {
        if (ExternalDebugger?.IsActive == true) ExternalDebugger.ClearAllBreakpoints();
        else breakpointService.ClearAll();
    }

    private bool RefuseExternalCommand()
    {
        if (ExternalDebugger?.IsActive != true) return false;
        windowManager.MessageBox(localization.GetString("Str.Debug.External.Unsupported"), icon: MessageBoxIcon.Information).ListenErrors();
        return true;
    }

    private string WithErrorLocation(string message, ProjectDefinition? project, ErrorLocation? location)
    {
        if (location is not { } at || TryRevealError(project, at))
            return message;
        return message + "\n" + string.Format(localization.GetString("Str.ProjectRunner.CompileErrorLocation"), at.Module, at.Line);
    }

    private bool TryRevealError(ProjectDefinition? project, ErrorLocation at)
    {
        if (project is null || !projectManager.LoadedProjects.Contains(project))
            return false;

        var document = project.Forms.Select(DocumentIdentity.For).Concat(project.Modules.Select(DocumentIdentity.For))
            .FirstOrDefault(doc => doc.IsNamed(at.Module));
        if (document is null)
            return false;

        if (document.Form is { } form)
            editorService.EditCode(form);
        else
            editorService.EditCode(document.Module);

        return ActiveCodeDocument is { } editor && editor.Identity == document
            && HexIDE.Automation.CaretPlacement.Place(editor, at.Line, 1);
    }

    // Bring the code editor for the module the interpreter just broke in to the front (creating/activating its tab).
    private void RevealBreak(string module)
    {
        // The project that is running, which is not always the startup one — RunProject takes a project, and
        // a group's other project may hold a module of the same name.
        var project = projectRunnerService.RunningProject ?? projectManager.StartupProject;
        // A program ends with its project (#8483), and an add-in's debugger may take a moment over it. The code of a project that isn't
        // open is never opened: what's typed there, nothing asks about on closing, and neither Save Project nor the crash backup has
        // it (#8983).
        if (project is null || !projectManager.LoadedProjects.Contains(project))
            return;
        var form = project.Forms.FirstOrDefault(f => string.Equals(f.Name, module, StringComparison.OrdinalIgnoreCase));
        if (form is not null)
        {
            editorService.EditCode(form);
            return;
        }
        var mod = project.Modules.FirstOrDefault(m => string.Equals(m.Name, module, StringComparison.OrdinalIgnoreCase));
        if (mod is not null)
            editorService.EditCode(mod);
    }

    // Set Next Statement (Ctrl+F9): move the execution point to the active editor's caret line without running the
    // statements in between. TOP-LEVEL-body granularity only — a nested target (inside an If/For/Do/Select block), or
    // a move while paused inside such a block, is refused with a message. This is an INTERPRETER limit, not VB6's:
    // the top-level body is a pc-addressable loop, but nested blocks run via recursive C# descent that can't be
    // jumped into without a linearized CFG (a parked rewrite). See docs/debugger-vb6-divergences.md.
    public void SetNextStatement()
    {
        if (ExternalDebugger?.IsActive == true)
        {
            if (!ExternalDebugger.SupportsSetNextStatement)
                windowManager.MessageBox(localization.GetString("Str.Debug.External.Unsupported"), icon: MessageBoxIcon.Information).ListenErrors();
            else if (documentDockService.ActiveDocument is HexIDE.Forms.ViewModels.CodeEditorViewModel externalCode)
                ExternalDebugger.SetNextStatementAsync(externalCode.GetDocumentUriPublic(),
                    externalCode.Document.GetLineByOffset(externalCode.CaretOffset).LineNumber).ListenErrors();
            return;
        }
        if (documentDockService.ActiveDocument is HexIDE.Forms.ViewModels.CodeEditorViewModel code)
        {
            var line = code.Document.GetLineByOffset(code.CaretOffset).LineNumber;
            // The definition's own name, not a tail read off a URI: a module named Utilities saved as
            // util.bas answers to "Utilities", and the file stem would name nothing the controller knows.
            // The controller takes a bare name; another project in a group may have the same module.
            if (projectRunnerService.RunningProject is not { } running || !code.Identity.IsIn(running)
                || projectRunnerService.SetNextStatementProject(code.Identity, line) is { Moved: false, EditRefused: false })
                windowManager.MessageBox(localization.GetString("Str.Debug.SetNextStatement.Refused"),
                    icon: MessageBoxIcon.Information).ListenErrors();
        }
    }

    // Show Next Statement (Debug menu): bring the paused module's current-statement line into view — RevealBreak
    // opens/activates that editor, which scrolls to and paints the amber current-statement bar (it reads the
    // controller's CurrentStop on open). A no-op when not paused.
    public void ShowNextStatement()
    {
        if (ExternalDebugger?.IsActive == true)
        {
            if (ExternalDebugger.CurrentLocation is { } location)
                editorService.NavigateTo(location.Uri, location.Line, 1);
            return;
        }
        if (debugController.CurrentStop is { HasStatement: true } stop)
            RevealBreak(stop.Module);
    }

    private async Task StartExternalDebugAsync()
    {
        if (ExternalDebugger is null || projectRunnerService.IsRunning) return;
        var paths = await windowManager.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = localization.GetString("Str.Menu.Run.StartExternal"),
            AllowMultiple = false,
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("JSON") { Patterns = ["*.json"] }],
        });
        if (paths?.FirstOrDefault() is not { } file || projectRunnerService.IsRunning) return;
        // It asks first, about the command and about code from outside this computer, in one question (#1209, #1121, #6987).
        await ExternalDebugger.StartFromFileAsync(file, () =>
        {
            if (projectRunnerService.IsRunning) return false;
            OpenImmediateTool();
            return true;
        });
    }

    private static void OpenBrandLink(string? url)
    {
        if (url is not null)
            TopLevel.GetTopLevel(Static.MainView)!.Launcher.LaunchUriAsync(new Uri(url)).ListenErrors();
    }

    public Task OpenGithubRepo()
    {
        TopLevel.GetTopLevel(Static.MainView)!.Launcher.LaunchUriAsync(new Uri(Distribution.Current.RepositoryUrl ?? DistributionIdentity.StockRepositoryUrl)).ListenErrors();
        return Task.CompletedTask;
    }

    private async Task AddFormAsync()
    {
        if (FocusedProjectUtil.FocusedOrStartupProject is not { } p) return;
        var name = projectService.NextFreeFormName(p);
        var form = await projectService.AddNewForm(p, name);
        editorService.EditForm(form);
    }

    private async Task AddModuleAsync(ModuleKind kind)
    {
        if (FocusedProjectUtil.FocusedOrStartupProject is not { } p) return;
        var name = projectService.NextFreeModuleName(p, kind);
        var module = await projectService.AddNewModule(p, name, kind);
        editorService.EditCode(module);
    }

    private async Task AddUserControlAsync()
    {
        if (FocusedProjectUtil.FocusedOrStartupProject is not { } p) return;
        var name = projectService.NextFreeModuleName(p, ModuleKind.UserControl);
        var module = await projectService.AddNewUserControl(p, name);
        editorService.EditForm(module.FormPart);
    }

    private async Task AddPropertyPageAsync()
    {
        if (FocusedProjectUtil.FocusedOrStartupProject is not { } p) return;
        var name = projectService.NextFreeModuleName(p, ModuleKind.PropertyPage);
        var module = await projectService.AddNewPropertyPage(p, name);
        editorService.EditForm(module.FormPart);
    }

    /// <summary>
    /// Add File — adopts files that already exist on disk, rather than authoring new ones like the rest of
    /// the Add family.
    ///
    /// <para>
    /// Multi-select is on because VB6's own Add File dialog allowed it, and because the common shape of
    /// this gesture is "pull in the three files I already wrote", not one at a time.
    /// </para>
    /// </summary>
    private async Task AddFileAsync()
    {
        if (FocusedProjectUtil.FocusedOrStartupProject is not { } p) return;
        var files = await windowManager.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = localization.GetString("Str.AddItem.AddFile"),
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType(localization.GetString("Str.FilePicker.MemberFiles"))
                {
                    Patterns = ["*." + ProjectFormats.Of(p).FormExtension,
                        .. Enum.GetValues<ModuleKind>().Select(kind => "*." + ProjectFormats.Of(p).MemberExtension(kind)).Distinct()],
                },
                new FilePickerFileType(localization.GetString("Str.FilePicker.AllFiles")) { Patterns = ["*.*"] },
            ],
        });

        if (files == null) return;

        foreach (var path in files)
            await AddOneExistingFileAsync(p, path);
    }

    /// <summary>
    /// Adds one picked file and opens it in whichever editor suits what it turned out to be.
    ///
    /// <para>
    /// Classification is by extension, and everything unrecognised joins as a related document. That is the
    /// conservative direction on purpose: a related document is read and written verbatim, so mis-filing a
    /// VB6 file as one costs the developer a designer they have to add again — while mis-filing prose as
    /// source hands it to the header writer, which is the corruption in hexide-io/HexIDE#245.
    /// </para>
    /// </summary>
    private async Task AddOneExistingFileAsync(ProjectDefinition project, string path)
    {
        // Already carried? Open it instead of adding a second node for the same file. VB6 refused the add
        // outright; opening reads the gesture as what the developer evidently wants, and cannot produce two
        // tabs writing to one path.
        if (TryOpenAlreadyCarried(project, path)) return;

        var kind = ProjectFileClassifier.Classify(path, ProjectFormats.Of(project));

        if (kind == ProjectFileKind.Form)
        {
            // A .frm that will not parse adds nothing at all, rather than a tree node with no form behind it.
            var adopted = await projectService.AddExistingForm(project, path);
            if (adopted.Document is { } form)
            {
                editorService.EditForm(form);
                await ReportReadByteForByte(adopted.UnreadableInCodePage, path);
            }
            else
                await ReportRefusedAdoption(adopted.Refusal, adopted.Name, path);
            return;
        }

        if (kind.AsModuleKind() is { } moduleKind)
        {
            var adopted = await projectService.AddExistingModule(project, path, moduleKind);
            if (adopted.Document is not { } module)
            {
                await ReportRefusedAdoption(adopted.Refusal, adopted.Name, path);
                return;
            }
            // A UserControl or PropertyPage opens in its designer, matching Add User Control; a .bas or
            // .cls has no designer half, so it opens as code.
            if (module.FormPart is { } formPart)
                editorService.EditForm(formPart);
            else
                editorService.EditCode(module);
            await ReportReadByteForByte(adopted.UnreadableInCodePage, path);
            return;
        }

        editorService.EditRelatedDocument(await projectService.AddExistingRelatedDocument(project, path));
    }

    /// <summary>
    /// Tells the developer a file joined the project read byte for byte, because this computer's code page
    /// could not read it. It saves back unchanged; the warning is about what they see in it.
    /// </summary>
    private async Task ReportReadByteForByte(int? unreadableInCodePage, string path)
    {
        if (unreadableInCodePage is not { } codePage)
            return;
        await windowManager.MessageBox(
            string.Format(localization.GetString("Str.Dialog.SourceEncoding.ReadByteForByte"),
                Path.GetFileName(path), codePage),
            icon: MessageBoxIcon.Warning);
    }

    /// <summary>
    /// Tells the developer why one of the files they picked did not join the project.
    /// </summary>
    /// <remarks>
    /// Named, both the file and the name it asked for, because Add File is multi-select: a refusal that
    /// says only "a file was refused" leaves the developer to work out which of five it meant. A file that
    /// could not be read stays a log line, as it was — it is a malformed file rather than a decision the
    /// developer can revisit by choosing a different name.
    /// </remarks>
    private async Task ReportRefusedAdoption(AdoptionRefusal refusal, string? name, string path)
    {
        if (refusal == AdoptionRefusal.CouldNotRead || name is null)
        {
            Log.Warning("Add File: {Path} could not be read as the kind it was classified as; not added", path);
            return;
        }

        var key = refusal == AdoptionRefusal.NameTaken
            ? "Str.Naming.Msg.AdoptedNameTaken"
            : "Str.Naming.Msg.AdoptedNameNotValid";
        await windowManager.MessageBox(
            string.Format(localization.GetString(key), name, Path.GetFileName(path)),
            icon: MessageBoxIcon.Warning);
    }

    private bool TryOpenAlreadyCarried(ProjectDefinition project, string path)
    {
        var share = HexIDE.IO.LocalPath.ShareOf(project.AbsolutePath is { } own
            ? Path.GetDirectoryName(HexIDE.IO.LocalPath.FullPath(own)) : null);
        foreach (var form in project.Forms)
            if (SamePath(form.AbsolutePath, path, share))
            {
                editorService.EditForm(form);
                return true;
            }

        foreach (var module in project.Modules)
            if (SamePath(module.AbsolutePath, path, share))
            {
                if (module.FormPart is { } formPart) editorService.EditForm(formPart);
                else editorService.EditCode(module);
                return true;
            }

        foreach (var document in project.RelatedDocuments)
            if (SamePath(document.AbsolutePath, path, share))
            {
                editorService.EditRelatedDocument(document);
                return true;
            }

        return false;
    }

    /// <summary>
    /// Whether two paths name the same file. Case-folded on Windows only, matching the rule
    /// <c>LspDocumentUri</c> applies to <c>file:</c> URIs — the filesystem decides this, not the IDE, and
    /// assuming either answer everywhere is how a file gets carried twice or refused wrongly.
    /// </summary>
    /// <remarks>
    /// Made full by their text, with short names expanded only where the walk keeps a path on this computer or the project's
    /// share (<see cref="HexIDE.IO.LocalPath.Comparable"/>). Every carried member is compared on every Add File, and a member's
    /// folder can have become a link to another computer since its project loaded, which GetFullPath reads through (#6908).
    /// </remarks>
    internal static bool SamePath(string? carried, string picked, string? share) =>
        carried != null
     && string.Equals(
            HexIDE.IO.LocalPath.Comparable(carried, share),
            HexIDE.IO.LocalPath.Comparable(picked, share),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private T? FindDock<T>(Func<T, bool> action) where T : class, IDockable => FindDock<T>(Layout, action);

    private T? FindDock<T>(IDockable dockable, Func<T, bool> predicate) where T : class, IDockable
    {
        if (dockable is T t && predicate(t))
            return t;
        if (dockable is IDock dock && dock.VisibleDockables != null)
        {
            foreach (var visible in dock.VisibleDockables)
                if (FindDock<T>(visible, predicate) is { } ret)
                    return ret;
        }

        if (dockable is IRootDock root && root.Windows != null)
            foreach (var window in root.Windows)
                if (window.Layout is { } floating && FindDock<T>(floating, predicate) is { } found)
                    return found;

        return null;
    }

    private void UpdateDesignerRunState()
    {
        var running = projectRunnerService.RunningProject is not null;
        if (running && dockFactory.SuspendedLayout is null)
        {
            dockFactory.SuspendedLayout = dockFactory.CaptureManifest(Layout);
            if (documentDockService is DocumentDockService documents)
            {
                DesignersSuspending?.Invoke();
                documents.SuspendDesigners();
            }
            foreach (var tool in new Tool[] { ToolBox, Properties, FormLayout })
                if (IsToolInLayout(tool))
                {
                    runHiddenTools.Add(tool);
                    CloseTool(tool);
                }
        }
        else if (!running && dockFactory.SuspendedLayout is not null)
        {
            dockFactory.ShowingUnasked = true;
            try
            {
                foreach (var tool in runHiddenTools) OpenOrActivateTool(tool, true);
            }
            finally { dockFactory.ShowingUnasked = false; }
            runHiddenTools.Clear();
            if (documentDockService is DocumentDockService documents) documents.RestoreDesigners();
            dockFactory.SuspendedLayout = null;
            RunFocusReturning?.Invoke();
        }
        ViewObjectCommand.RaiseCanExecutedChanged();
        OpenPropertiesCommand.RaiseCanExecutedChanged();
        OpenFormLayoutCommand.RaiseCanExecutedChanged();
        OpenToolBoxCommand.RaiseCanExecutedChanged();
        CommandManager.InvalidateRequerySuggested();
    }
    private void OpenOrActivateTool(Tool tool, bool right)
    {
        if (projectRunnerService.RunningProject is not null && (ReferenceEquals(tool, ToolBox)
            || ReferenceEquals(tool, Properties) || ReferenceEquals(tool, FormLayout))) return;
        var opened = FindDock<IDockable>(x => ReferenceEquals(x, tool));
        if (opened != null)
        {
            dockFactory.FocusDockable((IDock)opened.Owner!, opened, reactivating: opened.Owner is IDocumentDock);
            if (opened is AddinToolWindowViewModel { ForDocuments: true }) ((IDock)opened.Owner!).ActiveDockable = opened;
            return;
        }

        // Place the tool back in its home region at its slot (fixes the reopen-to-end bug);
        // add-ins without saved placement fall back to the right column.
        dockFactory.PlaceTool(Layout, tool, right, documentDockService.FocusedArea);
    }

    /// <summary>Schedule an eager, debounced save — coalesces a burst of layout changes into one write.
    /// Called from the view on any dock pointer gesture (splitter resize, drag-dock) and from the factory
    /// on programmatic open/close.</summary>
    public void ScheduleLayoutSave()
    {
        _layoutSaveTimer.Stop();
        _layoutSaveTimer.Start();
    }

    private bool CanSaveLayout()
    {
        if (dockFactory.DocumentDock is not { } document) return false;
        document.GetVisibleBounds(out _, out _, out _, out var height);
        return height >= Math.Max(DockFactory.MinimumDocumentHeight,
            double.IsFinite(document.MinHeight) ? document.MinHeight : 0);
    }

    private void FlushLayoutSaveDebounced()
    {
        _layoutSaveTimer.Stop();
        if (!CanSaveLayout()) return;
        var (json, generation) = (LayoutManifestJson.Serialize(dockFactory.CaptureManifest(Layout)), ++_layoutGeneration);
        if (json == _lastSavedLayoutJson) return; // nothing actually changed since the last write
        _lastSavedLayoutJson = json;
        QueueLayoutWrite(() => WriteLayoutSnapshot(json, generation)); // atomic write off the UI thread
    }

    /// <summary>Capture and persist the current dock layout synchronously (called on window close).
    /// Keeps the last valid layout if the document area is below its minimum.</summary>
    public void SaveLayout()
    {
        foreach (var project in projectManager.LoadedProjects)
            editorService.SaveOpenDocuments(project);
        _layoutSaveTimer.Stop();
        if (!CanSaveLayout()) return;
        var (json, generation) = (LayoutManifestJson.Serialize(dockFactory.CaptureManifest(Layout)), ++_layoutGeneration);
        _lastSavedLayoutJson = json;
        WriteLayoutSnapshot(json, generation);
    }

    private void WriteLayoutSnapshot(string json, long generation)
    {
        lock (_layoutWriteLock)
        {
            if (generation <= _lastWrittenLayoutGeneration) return;
            windowStateService.SaveLayoutManifestJson(json);
            _lastWrittenLayoutGeneration = generation;
        }
    }

    private void RegisterAddinTool(AddinToolWindowViewModel tool)
    {
        if (tool.ForDocuments) AddinWindowMoving?.Invoke();
        dockFactory.RegisterAddinTool(Layout, tool, documentDockService.FocusedArea);
        try { NamedLayouts.Migrate(manifest => DockFactory.MoveToDocuments(DockFactory.MigrateAddinKey(manifest, tool), tool)); }
        catch (Exception ex) { Log.Warning(ex, "Failed to migrate named panel layouts"); }
    }

    public NamedLayoutService NamedLayouts { get; }

    public async Task SaveNamedLayoutAsync()
    {
        var name = await windowManager.InputBox(localization.GetString("Str.Layout.NamePrompt"),
            localization.GetString("Str.Layout.Layouts").Replace("_", ""), "");
        if (name is null) return;
        await ChangeNamedLayouts(() => NamedLayouts.Save(name, dockFactory.CaptureManifest(Layout)));
    }

    public async Task RenameNamedLayoutAsync(string name)
    {
        var replacement = await windowManager.InputBox(localization.GetString("Str.Layout.NamePrompt"),
            localization.GetString("Str.Layout.Layouts").Replace("_", ""), name);
        if (replacement is null) return;
        await ChangeNamedLayouts(() => NamedLayouts.Rename(name, replacement));
    }

    public Task DeleteNamedLayoutAsync(string name) => ChangeNamedLayouts(() =>
    {
        NamedLayouts.Delete(name);
        return true;
    });

    private async Task ChangeNamedLayouts(Func<bool> change)
    {
        try
        {
            if (!change())
                await windowManager.MessageBox(localization.GetString("Str.Layout.InvalidName"));
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to save named panel layouts");
            await windowManager.MessageBox(localization.GetString("Str.Layout.SaveFailed"));
        }
    }

    public void SwitchNamedLayout(string name)
    {
        if (NamedLayouts.Get(name) is { } manifest) ApplyPanelLayout(manifest);
    }

    public void FullEditorLayout() => ApplyPanelLayout(LayoutManifest.FullEditor);

    private string? _panelLayoutNotice;

    private void ApplyPanelLayout(LayoutManifest manifest)
    {
        _layoutSaveTimer.Stop();
        ShowLayout(dockFactory.ApplyLayout(manifest, documentDockService.ActiveTab));
        SaveLayout();
        ReportSkippedPanelWindows();
    }

    private void ShowLayout(IRootDock fresh)
    {
        dockFactory.InitLayout(fresh);
        Layout = fresh;
        // The area in use may have gone, and its tab with it into another.
        (documentDockService as DocumentDockService)?.UpdateActiveDocument();
    }

    private void ReportSkippedPanelWindows()
    {
        if (dockFactory.SkippedTools.Count > 0)
        {
            _panelLayoutNotice = string.Format(localization.GetString("Str.Layout.Skipped"),
                string.Join(", ", dockFactory.SkippedTools.Select(t => t.Key)));
            StatusBar.SetMessage(_panelLayoutNotice);
        }
        else if (_panelLayoutNotice is not null)
        {
            StatusBar.TryReplaceMessage(_panelLayoutNotice, null);
            _panelLayoutNotice = null;
        }
    }

    /// <summary>Discard the saved layout and rebuild the default arrangement live, keeping open documents.</summary>
    public void ResetWindowLayout()
    {
        _layoutSaveTimer.Stop();
        // Let any active write finish and invalidate queued snapshots before the manifest is deleted.
        lock (_layoutWriteLock)
            _lastWrittenLayoutGeneration = ++_layoutGeneration;
        ShowLayout(dockFactory.ResetLayout(Layout, documentDockService.ActiveTab));
        _lastSavedLayoutJson = LayoutManifestJson.Serialize(dockFactory.CaptureManifest(Layout));
        ReportSkippedPanelWindows();
    }

    public void OpenImmediateTool() => OpenOrActivateTool(Immediate, false);

    // Where a line has come that nobody would look for there. The keyboard stays where it is.
    internal void ShowImmediateTool()
    {
        dockFactory.ShowingUnasked = true;
        try
        {
            if (FindDock<IDock>(dock => dock.VisibleDockables?.Contains(Immediate) == true) is { } tabs)
                tabs.ActiveDockable = Immediate;
            else
                OpenImmediateTool();
        }
        finally { dockFactory.ShowingUnasked = false; }
        RunFocusReturning?.Invoke();
    }
    public void OpenLocalsTool() => OpenOrActivateTool(Locals, false);
    public void OpenWatchesTool() => OpenOrActivateTool(Watches, false);
    public void OpenRecentEditsTool() => OpenOrActivateTool(RecentEdits, false);

    public void OpenCallStackTool() => OpenOrActivateTool(CallStack, false);
    public void OpenColorPaletteTool() => OpenOrActivateTool(ColorPalette, false);
    private void OpenOrActivateToolDocument(IDockable tool)
    {
        if (documentDockService.TryActivateAny(tab => ReferenceEquals(tab, tool))) return;
        var docDock = documentDockService.FocusedArea;
        if (docDock is null) return;

        docDock.VisibleDockables ??= dockFactory.CreateList<IDockable>();
        docDock.VisibleDockables.Add(tool);
        dockFactory.InitDockable(tool, docDock);
        dockFactory.FocusDockable(docDock, tool);
        docDock.ActiveDockable = tool;
        ScheduleLayoutSave();
    }

    public void OpenObjectBrowserTool() => OpenOrActivateToolDocument(ObjectBrowser);
    /// <summary>Opens the language-server view, or brings it forward if it is already open.</summary>
    public ICommand OpenLanguageServersCommand { get; private set; } = null!;

    public ICommand OpenDiagnosticsCommand { get; }

    public void OpenDiagnostics()
    {
        Diagnostics.Refresh();
        OpenOrActivateTool(Diagnostics, false);
    }

    /// <summary>Opens the protocol inspector, or brings it forward if it is already open.</summary>
    /// <remarks>
    /// <b>It never opens itself.</b> A window that appears uninvited is one people learn to close
    /// reflexively, and this one has to be trusted when it does appear. It is reached from the menu and
    /// from the connection list, which is where trouble is reported.
    /// </remarks>
    public ICommand OpenProtocolInspectorCommand { get; private set; } = null!;

    private HexIDE.Automation.AutomationMenuState automationMenu = null!;

    /// <summary>Whether this launch opted in to automation, which is when Tools → Stop Automation shows (#6942).</summary>
    public bool IsAutomationOptedIn => automationMenu.IsOptedIn;

    /// <summary>Tools → Stop Automation: the status bar's Stop, from the keyboard, enabled while the pipe listens (#6942).</summary>
    public ICommand StopAutomationCommand => automationMenu.StopCommand;

    /// <summary>Follows <paramref name="launch"/>'s automation: <see cref="AutomationLaunch.Current"/> in the IDE, another in a test.</summary>
    internal void UseAutomationLaunch(HexIDE.Automation.Pipe.AutomationLaunch launch)
    {
        automationMenu?.Dispose();
        automationMenu = new HexIDE.Automation.AutomationMenuState(launch, () =>
        {
            OnPropertyChanged(nameof(IsAutomationOptedIn));
            OnPropertyChanged(nameof(StopAutomationCommand));
        });
        OnPropertyChanged(nameof(IsAutomationOptedIn));
        OnPropertyChanged(nameof(StopAutomationCommand));
    }

    public void OpenProtocolInspector() => OpenProtocolInspector(null);

    /// <param name="connectionId">
    /// One server to filter to, or null for the whole interleaved timeline.
    /// </param>
    /// <remarks>
    /// The filter is applied BEFORE the tab is shown, so a reader arriving from one server's row never sees
    /// the merged view flick past on the way to the one they asked for — and never has to wonder whether
    /// what they are looking at is filtered yet.
    /// </remarks>
    public void OpenProtocolInspector(string? connectionId)
    {
        if (connectionId is { Length: > 0 }) ProtocolInspector.ShowOnly(connectionId);

        // Re-read on every open rather than only on construction. The capture has been recording since
        // the session began, so a tab opened an hour in must not show what was there an hour ago.
        ProtocolInspector.Refresh();

        OpenOrActivateToolDocument(ProtocolInspector);
    }

    public void OpenLanguageServers() => OpenOrActivateToolDocument(LanguageServers);

    public void OpenTranslationEditor() => OpenOrActivateToolDocument(TranslationEditor);
    public void OpenProjectExplorerTool() => OpenOrActivateTool(ProjectExplorer, true);
    public void OpenPropertiesTool() => OpenOrActivateTool(Properties, true);
    public void OpenFormLayoutTool() => OpenOrActivateTool(FormLayout, true);
    public void OpenToolBox() => OpenOrActivateTool(ToolBox, true);

    public record ToolWindowInfo(string Name, bool Visible);

    public IReadOnlyList<ToolWindowInfo> GetToolWindows()
    {
        var result = new List<ToolWindowInfo>
        {
            new("Toolbox",      IsToolInLayout(ToolBox)),
            new("Properties",   IsToolInLayout(Properties)),
            new("ProjectGroup", IsToolInLayout(ProjectExplorer)),
            new("FormLayout",   IsToolInLayout(FormLayout)),
            new("Immediate",    IsToolInLayout(Immediate)),
            new("Locals",       IsToolInLayout(Locals)),
            new("Watches",      IsToolInLayout(Watches)),
            new("CallStack",    IsToolInLayout(CallStack)),
        };
        result.AddRange(_addinToolWindowService.Tools
            .Select(t => new ToolWindowInfo(t.Title, IsToolInLayout(t))));
        return result;
    }

    /// <summary>The built-in tool windows, by the names get_tool_windows reports and set_tool_window_visible takes.</summary>
    internal static readonly string[] ToolWindowNames =
        ["Toolbox", "Properties", "ProjectGroup", "FormLayout", "Immediate", "Locals", "Watches", "CallStack"];

    /// <summary>
    /// A built-in tool window's name from however a caller spells it: the name in <see cref="ToolWindowNames"/>,
    /// or the View menu's ("Immediate Window", "Watch Window", "Project Explorer", "Call Stack..."), without
    /// regard to case or spaces. Null when it names none of them.
    /// </summary>
    /// <remarks>
    /// The menu's names were refused for six of the eight panels, so a caller who read the name off the menu,
    /// or off a snapshot of it, was told the panel did not exist (#586).
    /// </remarks>
    internal static string? CanonicalToolWindowName(string name)
    {
        var key = name.Trim().TrimEnd('.').Trim().ToLowerInvariant();
        if (key.EndsWith(" window", StringComparison.Ordinal))
            key = key[..^" window".Length];
        return key.Replace(" ", "") switch
        {
            "toolbox"                                         => "Toolbox",
            "properties"                                      => "Properties",
            "projectgroup" or "project" or "projectexplorer"  => "ProjectGroup",
            "formlayout"                                      => "FormLayout",
            "immediate"                                       => "Immediate",
            "locals"                                          => "Locals",
            "watches" or "watch"                              => "Watches",
            "callstack"                                       => "CallStack",
            _                                                 => null,
        };
    }

    /// <summary>
    /// Shows or hides the tool window <paramref name="name"/> names, as its View menu item and its tab's close button do.
    /// The error, or a note saying what it is now and naming any other tool window that opened or closed with it.
    /// </summary>
    public (string? Error, string? Note) SetToolWindowVisible(string name, bool visible)
    {
        var canonical = CanonicalToolWindowName(name);
        var (tool, right) = canonical switch
        {
            "Toolbox"      => ((Tool?)ToolBox,        true),
            "Properties"   => (Properties,             true),
            "ProjectGroup" => (ProjectExplorer,        true),
            "FormLayout"   => (FormLayout,             true),
            "Immediate"    => (Immediate,              false),
            "Locals"       => (Locals,                 false),
            "Watches"      => (Watches,                false),
            "CallStack"    => (CallStack,              false),
            _              => (null,                   false)
        };

        var title = canonical;
        if (tool is null)
        {
            var addinTool = _addinToolWindowService.Tools.FirstOrDefault(t =>
                string.Equals(t.Title, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.Id, name, StringComparison.OrdinalIgnoreCase));
            if (addinTool is not null) { tool = addinTool; right = true; title = addinTool.Title; }
        }

        if (tool is null)
        {
            var addins = _addinToolWindowService.Tools.Select(t => t.Title).ToList();
            return ($"Unknown tool window '{name}'. Built in: {string.Join(", ", ToolWindowNames)}"
                   + (addins.Count > 0 ? $". From add-ins: {string.Join(", ", addins)}" : "")
                   + ". The View menu's names, such as 'Immediate Window' or 'Project Explorer', work too.", null);
        }

        var before = GetToolWindows();
        var inLayout = IsToolInLayout(tool);

        if (visible && !inLayout)
            OpenOrActivateTool(tool, right);
        else if (!visible && inLayout)
            CloseTool(tool);

        if (IsToolInLayout(tool) != visible)
            return ($"{title} could not be {(visible ? "shown" : "hidden")}: it is still {(visible ? "hidden" : "shown")}.", null);
        var others = GetToolWindows()
            .Where(t => t.Name != title && before.Any(b => b.Name == t.Name && b.Visible != t.Visible))
            .Select(t => $"{t.Name} {(t.Visible ? "opened" : "closed")} with it")
            .ToList();
        return (null, $"{title} is now {(visible ? "shown" : "hidden")}{(inLayout == visible ? ", as it was already" : "")}"
                      + (others.Count > 0 ? $"; {string.Join(", ", others)}" : "") + ".");
    }

    internal bool IsToolInLayout(Tool tool) => IsInLayout(tool);

    internal bool IsInLayout(IDockable pane) => FindDock<IDockable>(x => ReferenceEquals(x, pane)) is not null;

    // The tool alone, as its tab's close button closes it: its dock goes only when it is left empty. Closing the dock
    // instead hid every tool tabbed beside it, once drags could put several in one (#2362).
    private void CloseTool(Tool tool) => dockFactory.CloseDockable(tool);
}
