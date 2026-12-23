using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Serialization;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.TypeLibrary;
using HexIDE.Utils;
using Dock.Model.Mvvm.Controls;
using PropertyChanged.SourceGenerator;
using R3;
using Serilog;

namespace HexIDE.Tools.ObjectBrowser;

public partial class ObjectBrowserToolViewModel : Document
{
    private readonly IProjectManager projectManager;
    private readonly ILspClient lspClient;
    private readonly IEditorService editorService;
    private readonly ITypeLibraryService typeLibraryService;
    private readonly ILanguageConnectionRegistry connections;
    private readonly ILocalizationService localization;

    private readonly Dictionary<ProjectDefinition, OBLibraryViewModel> projectToLibrary = new();
    private readonly Dictionary<ProjectDefinition, List<OBLibraryViewModel>> projectReferences = new();
    private OBLibraryViewModel? vbaLibrary;
    private OBLibraryViewModel? vbLibrary;
    // Each registered class's row, by the class: two owners' classes can share a short name, as Label and Acme.Label do.
    private readonly Dictionary<IComponentClass, OBClassViewModel> vbClasses = new(ReferenceEqualityComparer.Instance);
    private readonly OBLibraryViewModel allLibraries;

    private OBLibraryViewModel? libraryBeforeReload;
    private bool removingLibrary;

    public ObservableCollection<OBLibraryViewModel> Libraries { get; } = new();

    [Notify] [AlsoNotify(nameof(MembersHeader))]
    private OBClassViewModel? selectedClass;

    [Notify] [AlsoNotify(nameof(DescriptionSignature), nameof(DescriptionMembership), nameof(DescriptionText))]
    private OBMemberViewModel? selectedMember;

    [Notify] private OBLibraryViewModel? selectedLibrary;
    [Notify] private string searchText = string.Empty;
    [Notify] private bool isLoadingMembers;

    public ObservableCollection<OBClassViewModel> FilteredClasses { get; } = new();
    public ObservableCollection<OBMemberViewModel> FilteredMembers { get; } = new();

    /// <summary>What every running server that offers it found for the last search, merged.</summary>
    public ObservableCollection<OBSearchResultViewModel> SearchResults { get; } = new();

    [Notify] private OBSearchResultViewModel? selectedSearchResult;

    /// <summary>Whether the search-results pane is showing at all — it is not, until a search is run.</summary>
    [Notify] private bool isShowingSearchResults;

    [Notify] private bool isSearchingWorkspace;

    /// <summary>
    /// Why the results list looks the way it does, in words.
    /// </summary>
    /// <remarks>
    /// <b>The point of this line is that an empty list has four causes and only one of them is "not
    /// there".</b> Servers here start lazily — a server starts when a document of its language is opened,
    /// because that is the first moment the language is known to be present — so a search run before
    /// anything is open reaches nobody. Showing "no matches" for that would be a confident wrong answer to
    /// the one question the user asked.
    /// </remarks>
    [Notify] private string searchStatus = string.Empty;

    public string MembersHeader => selectedClass != null
        ? string.Format(localization.GetString("Str.Tool.ObjectBrowser.MembersOf"), selectedClass.Name)
        : localization.GetString("Str.Tool.ObjectBrowser.Panel.Members");

    public string DescriptionSignature => selectedMember?.Signature ?? string.Empty;

    public string DescriptionMembership => selectedMember != null && selectedClass != null
        ? string.Format(localization.GetString("Str.Tool.ObjectBrowser.MemberOf"), selectedClass.LibraryName, selectedClass.Name)
        : string.Empty;

    public string DescriptionText => selectedMember?.Description ?? string.Empty;

    public DelegateCommand SearchCommand { get; }
    public DelegateCommand ClearSearchCommand { get; }
    public DelegateCommand GoToSearchResultCommand { get; }
    public DelegateCommand GoToDefinitionCommand { get; }
    public DelegateCommand BackCommand { get; }
    public DelegateCommand ForwardCommand { get; }
    public DelegateCommand CloseCommand { get; }

    private record NavEntry(OBLibraryViewModel? Library, OBClassViewModel? Class, OBMemberViewModel? Member);
    private readonly List<NavEntry> _navHistory = [];
    private int _navIndex = -1;
    private bool _isNavigatingHistory;

    // Taken when the window is built, on the UI thread. Asked for on a transport thread while a headless test's setup
    // has it cleared, Dispatcher.UIThread makes that thread the UI thread, and CheckAccess then says yes there (#2530).
    private readonly Dispatcher uiThread = Dispatcher.UIThread;

    // The control libraries' classes come from the registry, as they do for the toolbox (#3601).
    private readonly IComponentRegistry componentRegistry;

    /// <summary>
    /// Where a module's declarations come from when no language server answers: the helpers registered for <c>vb6</c>, the
    /// language of every VB-family project's members (#5403). Without it, or with nothing registered, such a module lists none.
    /// </summary>
    internal ILanguageEditing? LanguageEditing { get; init; }

    public ObjectBrowserToolViewModel(IProjectManager projectManager, ILspClient lspClient,
        IEditorService editorService, IComponentRegistry componentRegistry,
        ITypeLibraryService typeLibraryService, IFocusedProjectUtil focusedProjectUtil,
        ILocalizationService localization, ILanguageConnectionRegistry connections)
    {
        localization.BindTitle(this, "Str.Tool.ObjectBrowser.Title");
        CanClose = true;
        CanFloat = false;

        this.projectManager = projectManager;
        this.lspClient = lspClient;
        this.editorService = editorService;
        this.componentRegistry = componentRegistry;
        this.typeLibraryService = typeLibraryService;
        this.connections = connections;
        this.localization = localization;
        allLibraries = new OBLibraryViewModel(localization.GetString("Str.Tool.ObjectBrowser.AllLibraries"));
        localization.LanguageChanged += OnLanguageChanged;

        SearchCommand = new DelegateCommand(Search);
        ClearSearchCommand = new DelegateCommand(() =>
        {
            SearchText = string.Empty;
            RebuildFilteredClasses();
            ClearSearchResults();
        });
        GoToSearchResultCommand = new DelegateCommand(GoToSearchResult, () => SelectedSearchResult != null);
        GoToDefinitionCommand = new DelegateCommand(GoToDefinition, () => SelectedClass?.CanNavigate ?? false);
        BackCommand = new DelegateCommand(GoBack, () => _navIndex > 0);
        ForwardCommand = new DelegateCommand(GoForward, () => _navIndex < _navHistory.Count - 1);
        CloseCommand = new DelegateCommand(Close);

        connections.ConnectionsChanged += OnConnectionsChanged;
        projectManager.ReloadStarted += OnReloadStarted;
        projectManager.ReloadFinished += OnReloadFinished;
        projectManager.ProjectLoaded += OnProjectLoaded;
        projectManager.ProjectUnloaded += OnProjectUnloaded;
        focusedProjectUtil.ObservePropertyChanged(x => x.FocusedOrStartupProject)
            .Subscribe(_ => ReorderLibraries());

        this.ObservePropertyChanged(x => x.SelectedLibrary).Subscribe(_ =>
        {
            if (!removingLibrary) libraryBeforeReload = null;
            if (SelectedLibrary is { IsLoaded: false })
            {
                if (SelectedLibrary == vbaLibrary)
                    LoadVbaLibraryAsync(SelectedLibrary).ListenErrors();
                else
                    LoadReferenceLibraryAsync(SelectedLibrary).ListenErrors();
            }
            else if (SelectedLibrary == allLibraries
                     && vbaLibrary is { IsLoaded: false })
            {
                // Load VBA eagerly when "All Libraries" is selected so built-ins appear.
                LoadVbaLibraryAsync(vbaLibrary).ListenErrors();
            }
            RebuildFilteredClasses();
        });
        this.ObservePropertyChanged(x => x.SelectedClass).Subscribe(_ => OnClassSelectionChanged());
        this.ObservePropertyChanged(x => x.SelectedMember).Subscribe(_ => UpdateCurrentHistoryMember());
        this.ObservePropertyChanged(x => x.SelectedSearchResult)
            .Subscribe(_ => GoToSearchResultCommand.RaiseCanExecutedChanged());

        Libraries.Add(allLibraries);

        foreach (var project in projectManager.LoadedProjects)
            AddProjectLibrary(project);

        AddVbLibrary(componentRegistry);
        AddVbaLibraryStub();

        SelectedLibrary = allLibraries;
    }

    // LocalizationService.Apply swaps Application.Resources, so LanguageChanged always arrives on the UI thread, and this
    // handles it in place, as every other subscriber does. Posting it when raised elsewhere left a run whose test thread
    // didn't own the dispatcher reading the old names (#4382).
    private void OnLanguageChanged()
    {
        allLibraries.Name = localization.GetString("Str.Tool.ObjectBrowser.AllLibraries");
        foreach (var library in Libraries)
        foreach (var cls in library.Classes)
        {
            if (cls.NameKey is { } classKey)
                cls.Name = localization.GetString(classKey);
            foreach (var member in cls.Members)
            {
                if (member.NameKey is { } nameKey)
                    member.Name = localization.GetString(nameKey);
                if (member.DescriptionKey is { } descriptionKey)
                    member.Description = localization.GetString(descriptionKey);
            }
        }
        SearchStatus = string.Empty;
        OnPropertyChanged(nameof(MembersHeader));
        OnPropertyChanged(nameof(DescriptionText));
        OnPropertyChanged(nameof(DescriptionMembership));
    }

    // The registry's classes, which arrive as their owners register them (#5594): the IDE builds this before the Basic
    // provider registers its controls, so the library follows the registry rather than reading it once.
    private void AddVbLibrary(IComponentRegistry componentRegistry)
    {
        var lib = vbLibrary = new OBLibraryViewModel("VB");
        foreach (var component in componentRegistry.Components)
            lib.Classes.Add(vbClasses[component] = VbClass(component));
        lib.Classes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        Libraries.Add(lib);
        ReorderLibraries();
        componentRegistry.ComponentRegistered += OnComponentRegistered;
        componentRegistry.ComponentUnregistered += OnComponentUnregistered;
    }

    private void OnComponentRegistered(IComponentClass component)
    {
        if (vbLibrary is not { } lib)
            return;
        var cls = vbClasses[component] = VbClass(component);
        var at = 0;
        while (at < lib.Classes.Count && string.Compare(lib.Classes[at].Name, cls.Name, StringComparison.OrdinalIgnoreCase) <= 0)
            at++;
        lib.Classes.Insert(at, cls);
        if (ReferenceEquals(SelectedLibrary, lib) || SelectedLibrary == allLibraries)
            RebuildFilteredClasses();
    }

    private void OnComponentUnregistered(IComponentClass component)
    {
        if (vbLibrary is not { } lib)
            return;
        if (!vbClasses.Remove(component, out var gone))
            return;
        lib.Classes.Remove(gone);
        if (ReferenceEquals(SelectedLibrary, lib) || SelectedLibrary == allLibraries)
            RebuildFilteredClasses();
    }

    private OBClassViewModel VbClass(IComponentClass component)
    {
        var cls = new OBClassViewModel(component.ClassName, OBClassKind.ClassModule, "VB");
        if (component is IComponentMemberTable table && table.MembersIn(null) is { Count: > 0 } members)
        {
            foreach (var member in members)
                cls.Members.Add(CreateMember(member));
        }
        else
        {
            foreach (var prop in component.Properties)
                cls.Members.Add(new OBMemberViewModel(prop.Name, OBMemberKind.Property, $"Property {prop.Name}"));
            foreach (var evt in component.Events)
                cls.Members.Add(new OBMemberViewModel(evt.Name, OBMemberKind.Event, $"Event {evt.Name}"));
        }
        return cls;
    }

    private void AddVbaLibraryStub()
    {
        vbaLibrary = new OBLibraryViewModel("VBA") { IsLoaded = false };
        Libraries.Add(vbaLibrary);
        ReorderLibraries();
    }

    private void OnConnectionsChanged(object? sender, EventArgs e)
    {
        // Registry notifications can arrive from a transport thread.
        if (uiThread.CheckAccess()) Retry();
        else uiThread.Post(Retry);

        void Retry()
        {
            if (vbaLibrary is { IsLoaded: false } lib && lib.Classes.Any(c => c.IsStatus))
                LoadVbaLibraryAsync(lib).ListenErrors();
        }
    }

    private const string VbaLibraryName = "VBA";

    private AddinObjectBrowserLibraryService? addinLibraries;

    /// <summary>
    /// The libraries add-ins list (#6215). VBA's built-in functions come through it from the Basic provider, which asks its
    /// own language server. Without it, or with nothing registered as VBA, the library says no provider offers them.
    /// </summary>
    internal AddinObjectBrowserLibraryService? AddinLibraries
    {
        get => addinLibraries;
        init
        {
            addinLibraries = value;
            if (value is null) return;
            value.Changed += OnAddinLibraryChanged;
            // The constructor's eager load ran before this was set, and found no owner.
            if (vbaLibrary is { IsLoaded: false } lib) LoadVbaLibraryAsync(lib).ListenErrors();
        }
    }

    /// <summary>
    /// How long the Object Browser waits for an add-in's member list before saying it didn't arrive (#6215). The add-in's
    /// task is abandoned, not awaited, so a list that never comes can't hold the library loading.
    /// </summary>
    internal TimeSpan LibraryWait { get; init; } = TimeSpan.FromSeconds(15);

    // Raised on the thread that registered or took the library out (#6215). Views are touched only on the UI thread.
    private void OnAddinLibraryChanged(string name)
    {
        if (!string.Equals(name, VbaLibraryName, StringComparison.Ordinal)) return;
        if (uiThread.CheckAccess()) Reload();
        else uiThread.Post(Reload);

        void Reload()
        {
            if (vbaLibrary is not { } lib) return;
            lib.IsLoaded = false;
            if (ReferenceEquals(SelectedLibrary, lib) || SelectedLibrary == allLibraries || lib.Classes.Any(c => c.IsStatus))
                LoadVbaLibraryAsync(lib).ListenErrors();
        }
    }

    private async Task LoadVbaLibraryAsync(OBLibraryViewModel lib)
    {
        if (lib.IsLoaded) return;
        if (addinLibraries is not { } libraries || !libraries.Has(VbaLibraryName))
        {
            ShowVbaStatus(lib, "Str.Tool.ObjectBrowser.Vba.NoProvider");
            return;
        }
        IsLoadingMembers = true;
        using var abandon = new CancellationTokenSource();
        try
        {
            IReadOnlyList<LibraryMember>? members;
            try
            {
                // Bounded whether or not the add-in honours the cancellation; a task that does finish later is ignored.
                members = await libraries.MembersAsync(VbaLibraryName, abandon.Token).WaitAsync(LibraryWait);
            }
            catch (TimeoutException)
            {
                abandon.Cancel();
                Log.Warning("ObjectBrowser: the VBA library's members didn't arrive within {Wait}", LibraryWait);
                ShowVbaStatus(lib, "Str.Tool.ObjectBrowser.Vba.NoAnswer");
                return;
            }
            catch (Exception ex)
            {
                // The owner's failure is the library's error, shown as text; the service has logged it with its owner.
                ShowVbaStatus(lib, "Str.Tool.ObjectBrowser.Vba.Failed", ex.Message);
                return;
            }

            if (members is null)
            {
                // The owner can't say now, as when its server hasn't started; it's asked again when the library is next chosen.
                ShowVbaStatus(lib, "Str.Tool.ObjectBrowser.Vba.NoServer");
                return;
            }

            lib.Classes.Clear();
            lib.IsLoaded = true;
            if (members.Count == 0)
            {
                lib.Classes.Add(new OBClassViewModel(localization.GetString("Str.Tool.ObjectBrowser.Vba.Empty"), OBClassKind.Module, VbaLibraryName)
                    { IsStatus = true, NameKey = "Str.Tool.ObjectBrowser.Vba.Empty" });
            }
            else
            {
                var globalsClass = new OBClassViewModel(localization.GetString("Str.Tool.ObjectBrowser.Vba.Globals"), OBClassKind.Module, VbaLibraryName)
                    { NameKey = "Str.Tool.ObjectBrowser.Vba.Globals" };
                foreach (var member in members)
                    globalsClass.Members.Add(new OBMemberViewModel(member.Name, OBMemberKind.Method, member.Signature, member.Documentation));
                lib.Classes.Add(globalsClass);
            }

            if (ReferenceEquals(SelectedLibrary, lib) || SelectedLibrary == allLibraries)
                RebuildFilteredClasses();
        }
        finally { IsLoadingMembers = false; }
    }

    // A status in place of the library's classes. One with a detail keeps it as text, so it isn't re-read on a language switch.
    private void ShowVbaStatus(OBLibraryViewModel lib, string key, string? detail = null)
    {
        lib.Classes.Clear();
        var text = detail is null ? localization.GetString(key) : string.Format(localization.GetString(key), detail);
        lib.Classes.Add(new OBClassViewModel(text, OBClassKind.Module, VbaLibraryName)
            { IsStatus = true, NameKey = detail is null ? key : null });
        if (ReferenceEquals(SelectedLibrary, lib) || SelectedLibrary == allLibraries)
            RebuildFilteredClasses();
    }

    private void OnReloadStarted()
    {
        libraryBeforeReload = SelectedLibrary is { } lib
            && (lib.Reference != null || projectToLibrary.ContainsValue(lib)) ? lib : null;
    }

    private void OnReloadFinished()
    {
        var previous = libraryBeforeReload;
        libraryBeforeReload = null;
        if (previous == null || Libraries.Contains(previous)) return;
        var candidates = previous.Reference != null
            ? Libraries.Where(l => l.Reference != null)
            : projectToLibrary.Values;
        SelectedLibrary = candidates.FirstOrDefault(l =>
            l.Name.Equals(previous.Name, StringComparison.OrdinalIgnoreCase)) ?? allLibraries;
    }

    private void RemoveLibrary(OBLibraryViewModel library)
    {
        // Move the selection before the bound ComboBox removes its selected item.
        removingLibrary = true;
        try
        {
            if (SelectedLibrary == library) SelectedLibrary = allLibraries;
            PruneHistory(c => library.Classes.Contains(c));
            Libraries.Remove(library);
        }
        finally { removingLibrary = false; }
    }

    private void OnProjectLoaded(ProjectDefinition project) => AddProjectLibrary(project);

    private void OnProjectUnloaded(ProjectDefinition project)
    {
        if (!projectToLibrary.TryGetValue(project, out var lib)) return;
        project.FormAdded -= OnFormAdded;
        project.FormDeleted -= OnFormDeleted;
        project.ModuleAdded -= OnModuleAdded;
        project.ModuleDeleted -= OnModuleDeleted;
        project.PropertyChanged -= OnProjectChanged;
        project.ObjectReferencesChanged -= RefreshReferenceLibraries;
        foreach (var referenceLibrary in projectReferences[project])
        {
            RemoveLibrary(referenceLibrary);
        }
        projectReferences.Remove(project);
        foreach (var form in project.Forms) form.PropertyChanged -= OnMemberChanged;
        foreach (var module in project.Modules) module.PropertyChanged -= OnMemberChanged;
        RemoveLibrary(lib);
        projectToLibrary.Remove(project);
        ReorderLibraries();
    }

    private void AddProjectLibrary(ProjectDefinition project)
    {
        if (projectToLibrary.ContainsKey(project)) return;
        project.FormAdded += OnFormAdded;
        project.FormDeleted += OnFormDeleted;
        project.ModuleAdded += OnModuleAdded;
        project.ModuleDeleted += OnModuleDeleted;
        project.PropertyChanged += OnProjectChanged;
        project.ObjectReferencesChanged += RefreshReferenceLibraries;
        var lib = new OBLibraryViewModel(project.Name);

        foreach (var form in project.Forms)
        {
            form.PropertyChanged += OnMemberChanged;
            lib.Classes.Add(new OBClassViewModel(form.Name, OBClassKind.Form, project.Name, formDefinition: form));
        }

        foreach (var module in project.Modules)
        {
            module.PropertyChanged += OnMemberChanged;
            var kind = module.Kind == ModuleKind.ClassModule ? OBClassKind.ClassModule : OBClassKind.Module;
            lib.Classes.Add(new OBClassViewModel(module.Name, kind, project.Name, moduleDefinition: module));
        }

        lib.Classes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        projectToLibrary[project] = lib;
        Libraries.Add(lib);

        projectReferences[project] = new();
        RefreshReferenceLibraries(project);
    }

    private void RefreshReferenceLibraries(ProjectDefinition project)
    {
        var references = project.References.ToList();
        // The registered libraries (#5599), in the project's order (#2265, #5610).
        foreach (var library in ControlLibraryReferences.ReferencedBy(project, componentRegistry.Libraries, componentRegistry.Libraries))
            if (library.Pinned() is var named && !references.Any(named.IsNamedIn))
                references.Add(new VbReference(named.Guid, named.Version, 0, null, named.Name));

        var components = project.ObjectReferences.Concat(project.Forms.SelectMany(f => f.ObjectReferences)).ToList();
        foreach (var component in components.Where(c => !componentRegistry.Libraries.Any(l => l.Pinned().IsNamedIn(c))))
            if (!references.Any(r => component.Names(r.Guid)))
                references.Add(new VbReference(component.Guid, component.Version, component.Lcid, null,
                    Vb6ProjectPaths.FileNameWithoutExtensionOf(component.File)));

        var owned = projectReferences[project];
        foreach (var stale in owned.Where(l => !references.Contains(l.Reference!)).ToList())
        {
            RemoveLibrary(stale);
            owned.Remove(stale);
        }
        foreach (var reference in references)
        {
            if (string.IsNullOrEmpty(reference.LibPath) && string.IsNullOrEmpty(reference.Name)) continue;
            if (owned.Any(l => l.Reference == reference)) continue;
            var refName = !string.IsNullOrEmpty(reference.Name)
                ? reference.Name!
                : Vb6ProjectPaths.FileNameWithoutExtensionOf(reference.LibPath!);
            var lib = new OBLibraryViewModel(refName, reference);
            owned.Add(lib);
            Libraries.Add(lib);
            if (components.Any(c => c.Names(reference.Guid))
                && !componentRegistry.Libraries.Any(l => l.Pinned().IsNamedIn(reference)))
                LoadReferenceLibraryAsync(lib, useMetadataName: true).ListenErrors();
        }
        ReorderLibraries();
    }

    private void OnFormAdded(ProjectDefinition project, FormDefinition form)
    {
        form.PropertyChanged += OnMemberChanged;
        projectToLibrary[project].Classes.Add(new OBClassViewModel(form.Name, OBClassKind.Form,
            project.Name, formDefinition: form));
        RefreshProjectClasses(project);
        RefreshReferenceLibraries(project);
    }

    private void OnModuleAdded(ProjectDefinition project, ModuleDefinition module)
    {
        module.PropertyChanged += OnMemberChanged;
        var kind = module.Kind == ModuleKind.ClassModule ? OBClassKind.ClassModule : OBClassKind.Module;
        projectToLibrary[project].Classes.Add(new OBClassViewModel(module.Name, kind,
            project.Name, moduleDefinition: module));
        RefreshProjectClasses(project);
    }

    private void OnFormDeleted(ProjectDefinition project, FormDefinition form)
    {
        form.PropertyChanged -= OnMemberChanged;
        RemoveProjectClass(project, c => ReferenceEquals(c.FormDefinition, form));
        RefreshReferenceLibraries(project);
    }

    private void OnModuleDeleted(ProjectDefinition project, ModuleDefinition module)
    {
        module.PropertyChanged -= OnMemberChanged;
        RemoveProjectClass(project, c => ReferenceEquals(c.ModuleDefinition, module));
    }

    private void RemoveProjectClass(ProjectDefinition project, Predicate<OBClassViewModel> matches)
    {
        PruneHistory(matches);
        projectToLibrary[project].Classes.RemoveAll(matches);
        RebuildFilteredClasses();
    }

    private void PruneHistory(Predicate<OBClassViewModel> matches)
    {
        for (int i = _navHistory.Count - 1; i >= 0; i--)
        {
            if (_navHistory[i].Class is not { } cls || !matches(cls)) continue;
            _navHistory.RemoveAt(i);
            if (i <= _navIndex) _navIndex--;
        }
        BackCommand.RaiseCanExecutedChanged();
        ForwardCommand.RaiseCanExecutedChanged();
    }

    private void OnMemberChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.PropertyName) && e.PropertyName != nameof(FormDefinition.Name)) return;
        if (sender is FormDefinition form) RefreshProjectClasses(form.Owner);
        else if (sender is ModuleDefinition module) RefreshProjectClasses(module.Owner);
    }

    private void OnProjectChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is ProjectDefinition changed && e.PropertyName == nameof(ProjectDefinition.References))
        {
            RefreshReferenceLibraries(changed);
            return;
        }
        if (!string.IsNullOrEmpty(e.PropertyName) && e.PropertyName != nameof(ProjectDefinition.Name)) return;
        if (sender is not ProjectDefinition project) return;
        projectToLibrary[project].Name = project.Name;
        RefreshProjectClasses(project);
        ReorderLibraries();
    }

    private void RefreshProjectClasses(ProjectDefinition project)
    {
        var lib = projectToLibrary[project];
        foreach (var cls in lib.Classes)
        {
            cls.Name = cls.FormDefinition?.Name ?? cls.ModuleDefinition!.Name;
            cls.LibraryName = project.Name;
        }
        lib.Classes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        RebuildFilteredClasses();
        OnPropertyChanged(nameof(DescriptionMembership));
        OnPropertyChanged(nameof(MembersHeader));
    }

    private void ReorderLibraries()
    {
        var desired = Libraries
            .OrderBy(l => l == allLibraries ? 0 : 1)
            .ThenBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        for (int i = 0; i < desired.Count; i++)
        {
            int current = Libraries.IndexOf(desired[i]);
            if (current != i) Libraries.Move(current, i);
        }

        RebuildFilteredClasses();
    }

    private void RebuildFilteredClasses()
    {
        FilteredClasses.Clear();

        IEnumerable<OBClassViewModel> source;
        if (SelectedLibrary == null || SelectedLibrary == allLibraries)
        {
            var all = new List<OBClassViewModel>();
            foreach (var lib in Libraries)
            {
                if (lib == allLibraries) continue;
                all.AddRange(lib.Classes.Where(c => !c.IsStatus));
            }
            source = all;
        }
        else
        {
            source = SelectedLibrary.Classes;
        }

        var filter = searchText.Trim();
        foreach (var cls in source)
        {
            if (filter.Length == 0 || cls.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                FilteredClasses.Add(cls);
        }

        if (SelectedClass != null && !FilteredClasses.Contains(SelectedClass))
            SelectedClass = null;
    }

    private int memberRequestVersion;

    private void OnClassSelectionChanged()
    {
        memberRequestVersion++;
        IsLoadingMembers = false;
        FilteredMembers.Clear();
        SelectedMember = null;
        GoToDefinitionCommand.RaiseCanExecutedChanged();
        PushHistoryForClassChange();

        if (SelectedClass == null) return;

        if (!SelectedClass.CanNavigate && SelectedClass.Members.Count > 0)
        {
            PopulateFilteredMembers(SelectedClass);
            return;
        }

        if (SelectedClass.CanNavigate)
            LoadMembersAsync(SelectedClass, memberRequestVersion).ListenErrors();
    }

    private async Task LoadMembersAsync(OBClassViewModel classVm, int requestVersion)
    {
        IsLoadingMembers = true;
        try
        {
            var uri = classVm.ModuleDefinition != null
                ? DocumentWireName.For(classVm.ModuleDefinition)
                : DocumentWireName.For(classVm.FormDefinition!);

            var symbols = lspClient.IsRunning
                ? await lspClient.RequestDocumentSymbolsAsync(uri, CancellationToken.None) : [];
            if (symbols.Length == 0)
            {
                // Keep navigation in whole-file coordinates, as for server symbols and code windows.
                var text = classVm.ModuleDefinition is { } module
                    ? ProjectFormats.Of(module.Owner, module).CodePrefix(module) + module.Code
                    : ProjectFormats.Of(classVm.FormDefinition!.Owner).CodePrefix(classVm.FormDefinition) + classVm.FormDefinition.Code;
                symbols = [.. LanguageEditing?.DeclarationsFor(DocumentLanguage.Vb6).Declarations(text) ?? []];
            }
            if (requestVersion != memberRequestVersion) return;

            classVm.Members.Clear();

            // Flattened: a server may report the module as one symbol holding its members, and the browser
            // lists members rather than the container. Skipping the container itself would need to know
            // which symbol it is, and a member list that includes the module reads worse than one that
            // does not — so the container is dropped only when it is the sole root with children.
            var members = symbols.Length == 1 && symbols[0].Children is { Length: > 0 }
                ? symbols[0].Children!.SelectMany(s => s.Flatten())
                : symbols.SelectMany(s => s.Flatten());

            foreach (var sym in members)
            {
                var (kind, signature) = MapSymbol(sym);
                classVm.Members.Add(new OBMemberViewModel(sym.Name, kind, signature,
                    declarationPosition: sym.SelectionRange.Start));
            }

            if ((classVm.FormDefinition ?? classVm.ModuleDefinition?.FormPart) is { } form)
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var component in form.Components.Skip(1))
                {
                    var name = component.GetPropertyOrDefault(VBProperties.NameProperty);
                    if (name is { Length: > 0 } && names.Add(name))
                        classVm.Members.Add(new OBMemberViewModel(name, OBMemberKind.Property,
                            $"WithEvents {name} As {component.BaseClass.ClassName}"));
                }
                // Code names, as the in-box classes list them (#4029): VB6 lists Name, not the Properties window's (Name).
                foreach (var prop in form.Components[0].BaseClass.Properties)
                {
                    var propertyName = prop == VBProperties.NameProperty ? "Name" : prop.Name;
                    if (prop.Category == PropertyCategory.Internal || propertyName.Contains('(') || propertyName.Contains(')'))
                        continue;
                    classVm.Members.Add(new OBMemberViewModel(propertyName, OBMemberKind.Property, $"Property {propertyName}"));
                }
                classVm.Members.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            }

            if (ReferenceEquals(SelectedClass, classVm))
                PopulateFilteredMembers(classVm);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "ObjectBrowser: failed to load members for {ClassName}", classVm.Name);
        }
        finally
        {
            if (requestVersion == memberRequestVersion) IsLoadingMembers = false;
        }
    }

    private void PopulateFilteredMembers(OBClassViewModel classVm)
    {
        FilteredMembers.Clear();
        var filter = searchText.Trim();
        foreach (var m in classVm.Members)
        {
            if (filter.Length == 0 || m.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                FilteredMembers.Add(m);
        }
    }

    /// <summary>
    /// A protocol symbol kind as the Object Browser's much smaller vocabulary.
    /// </summary>
    /// <remarks>
    /// <b>The default arm is the dangerous one and it is now reached only by kinds that really are
    /// method-like.</b> Before the enum carried all twenty-six kinds, a <c>Module</c> (2), <c>Variable</c>
    /// (13) or <c>Event</c> (24) fell through and was rendered as a method — a wrong label rather than a
    /// missing one, and nothing anywhere would have reported it.
    ///
    /// <para>
    /// A signature is prefixed only where VB6 has a keyword for the thing. <c>Sub</c> versus
    /// <c>Function</c> is not decidable from <c>SymbolKind</c> alone — the protocol's <c>Method</c> covers
    /// both — so the bare name is the honest rendering, and <c>Detail</c> is preferred whenever a server
    /// bothered to send one.
    /// </para>
    /// </remarks>
    private static (OBMemberKind kind, string signature) MapSymbol(DocumentSymbol sym) =>
        (KindOf(sym.Kind), Signature(sym, KeywordFor(sym.Kind)));

    /// <summary>Which of the browser's four member kinds a protocol symbol kind is.</summary>
    /// <remarks>
    /// Shared with the workspace-search list, whose hits belong to no loaded class and so cannot go through
    /// <see cref="MapSymbol"/>. Two lists in one window disagreeing about what a property looks like would
    /// read as a rendering fault rather than as two code paths.
    /// </remarks>
    internal static OBMemberKind KindOf(SymbolKind kind) => kind switch
    {
        SymbolKind.Property                         => OBMemberKind.Property,
        SymbolKind.Event                            => OBMemberKind.Method,
        SymbolKind.Enum or SymbolKind.EnumMember or SymbolKind.Constant
            or SymbolKind.Struct or SymbolKind.Object
            or SymbolKind.Class or SymbolKind.Interface
            or SymbolKind.Module or SymbolKind.File  => OBMemberKind.Constant,
        SymbolKind.Variable or SymbolKind.Field      => OBMemberKind.Property,
        _                                            => OBMemberKind.Method,
    };

    /// <summary>The VB6 keyword for a symbol kind, or null where VB6 has no word for the thing.</summary>
    private static string? KeywordFor(SymbolKind kind) => kind switch
    {
        SymbolKind.Property                     => "Property",
        SymbolKind.Event                        => "Event",
        SymbolKind.Enum                         => "Enum",
        SymbolKind.Struct or SymbolKind.Object  => "Type",
        SymbolKind.Variable or SymbolKind.Field => "Dim",
        _                                       => null,
    };

    /// <summary>What a server said the member looks like, or a keyword and its name when it said nothing.</summary>
    private static string Signature(DocumentSymbol sym, string? keyword) =>
        !string.IsNullOrWhiteSpace(sym.Detail) ? $"{sym.Name} {sym.Detail}"
        : keyword is null ? sym.Name
        : $"{keyword} {sym.Name}";

    private async Task LoadReferenceLibraryAsync(OBLibraryViewModel lib, bool useMetadataName = false)
    {
        if (lib.IsLoaded || lib.Reference == null) return;
        lib.IsLoaded = true;
        IsLoadingMembers = true;
        try
        {
            var info = await typeLibraryService.GetTypeLibInfoAsync(lib.Reference);
            if (useMetadataName && info != null)
                lib.Name = info.Name;

            if (info == null)
            {
                var library = componentRegistry.Libraries.FirstOrDefault(l => l.Pinned().IsNamedIn(lib.Reference));
                if (library != null)
                {
                    // What the library declares, or else the controls it registered (#5610).
                    var types = library is IControlLibraryContents contents ? contents.Types
                        : [.. componentRegistry.LibraryControls.Where(control => ReferenceEquals(control.Library, library))
                            .Select(control => new LibraryType(control.ControlName, control.Class, []))];
                    foreach (var type in types)
                    {
                        var classVm = new OBClassViewModel(type.Name, OBClassKind.ClassModule, lib.Name);
                        var component = type.Component;
                        // A class with a table lists what it has in this library, even nothing, which shows as
                        // unavailable rather than as its properties: a library's in-box classes all keep one (#5610).
                        if (component is IComponentMemberTable table)
                        {
                            foreach (var member in table.MembersIn(library))
                                classVm.Members.Add(CreateMember(member));
                        }
                        else if (component != null)
                        {
                            foreach (var prop in component.Properties)
                            {
                                var propertyName = prop == VBProperties.NameProperty ? "Name" : prop.Name;
                                if (prop.Category == PropertyCategory.Internal || propertyName.Contains('(') || propertyName.Contains(')'))
                                    continue;
                                classVm.Members.Add(new OBMemberViewModel(propertyName, OBMemberKind.Property, $"Property {propertyName}"));
                            }
                            foreach (var evt in component.Events)
                                classVm.Members.Add(new OBMemberViewModel(evt.Name, OBMemberKind.Event, $"Event {evt.Name}"));
                        }
                        else
                        {
                            foreach (var member in type.DeclaredMembers)
                                classVm.Members.Add(new OBMemberViewModel(member, OBMemberKind.Method, member));
                        }
                        if (classVm.Members.Count == 0)
                            classVm.Members.Add(new OBMemberViewModel(
                                localization.GetString("Str.Tool.ObjectBrowser.MembersUnavailable"), OBMemberKind.Status, "")
                                { NameKey = "Str.Tool.ObjectBrowser.MembersUnavailable" });
                        lib.Classes.Add(classVm);
                    }
                }
                if (lib.Classes.Count == 0)
                    lib.Classes.Add(new OBClassViewModel(
                        localization.GetString("Str.Tool.ObjectBrowser.TypeMetadataUnavailable"), OBClassKind.Module, lib.Name)
                        { NameKey = "Str.Tool.ObjectBrowser.TypeMetadataUnavailable" });
            }
            else
            {
                foreach (var type in info.Types)
                {
                    var classVm = new OBClassViewModel(type.Name, MapTypeKind(type.Kind), info.Name);
                    foreach (var member in type.Members)
                        classVm.Members.Add(new OBMemberViewModel(
                            member.Name, MapMemberKind(member.Kind),
                            member.Signature, member.Documentation));
                    // The type library has VB6's members; HexIDE's own come from the control's table.
                    var control = componentRegistry.LibraryControls.FirstOrDefault(c =>
                        c.ControlName.Equals(type.Name, StringComparison.OrdinalIgnoreCase)
                        && c.Library.Pinned().IsNamedIn(lib.Reference));
                    if (control is { Class: IComponentMemberTable table })
                    {
                        foreach (var member in table.MembersIn(control.Library).Where(m => m.HexIdeOnly))
                            classVm.Members.Add(CreateMember(member));
                    }
                    lib.Classes.Add(classVm);
                }
            }
            lib.Classes.Sort((a, b) =>
                string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

            if (useMetadataName)
                ReorderLibraries();
            else if (ReferenceEquals(SelectedLibrary, lib) || SelectedLibrary == allLibraries)
                RebuildFilteredClasses();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "ObjectBrowser: failed to load reference library {Name}", lib.Name);
            lib.IsLoaded = true;
        }
        finally { IsLoadingMembers = false; }
    }

    // A member from a class's table (#5610), with HexIDE's note on one no VB6 library has.
    private OBMemberViewModel CreateMember(ComponentMember member) => new(member.Name,
        member.Kind switch
        {
            ComponentMemberKind.Property => OBMemberKind.Property,
            ComponentMemberKind.Event => OBMemberKind.Event,
            _ => OBMemberKind.Method,
        }, $"{member.Kind} {member.Name}",
        member.HexIdeOnly ? localization.GetString("Str.MemberOrigin.HexIde") : null)
        {
            DescriptionKey = member.HexIdeOnly ? "Str.MemberOrigin.HexIde" : null
        };

    private static OBClassKind MapTypeKind(TypeKind kind) => kind switch
    {
        TypeKind.Enum   => OBClassKind.Enum,
        TypeKind.Module => OBClassKind.Module,
        _               => OBClassKind.ClassModule
    };

    private static OBMemberKind MapMemberKind(MemberKind kind) => kind switch
    {
        MemberKind.PropertyGet or MemberKind.PropertyLet or MemberKind.PropertySet => OBMemberKind.Property,
        MemberKind.Event    => OBMemberKind.Event,
        MemberKind.Constant => OBMemberKind.Constant,
        _                   => OBMemberKind.Method
    };

    private void PushHistoryForClassChange()
    {
        if (_isNavigatingHistory || SelectedClass == null) return;
        if (_navIndex < _navHistory.Count - 1)
            _navHistory.RemoveRange(_navIndex + 1, _navHistory.Count - _navIndex - 1);
        _navHistory.Add(new NavEntry(SelectedLibrary, SelectedClass, null));
        if (_navHistory.Count > 50)
            _navHistory.RemoveAt(0);
        else
            _navIndex++;
        BackCommand.RaiseCanExecutedChanged();
        ForwardCommand.RaiseCanExecutedChanged();
    }

    private void UpdateCurrentHistoryMember()
    {
        if (_isNavigatingHistory || _navIndex < 0) return;
        _navHistory[_navIndex] = _navHistory[_navIndex] with { Member = SelectedMember };
    }

    private void GoBack()
    {
        if (_navIndex <= 0) return;
        _navIndex--;
        _isNavigatingHistory = true;
        try { ApplyNavEntry(_navHistory[_navIndex]); }
        finally { _isNavigatingHistory = false; BackCommand.RaiseCanExecutedChanged(); ForwardCommand.RaiseCanExecutedChanged(); }
    }

    private void GoForward()
    {
        if (_navIndex >= _navHistory.Count - 1) return;
        _navIndex++;
        _isNavigatingHistory = true;
        try { ApplyNavEntry(_navHistory[_navIndex]); }
        finally { _isNavigatingHistory = false; BackCommand.RaiseCanExecutedChanged(); ForwardCommand.RaiseCanExecutedChanged(); }
    }

    private void ApplyNavEntry(NavEntry entry)
    {
        SearchText = string.Empty;
        ClearSearchResults();
        SelectedLibrary = entry.Library;
        RebuildFilteredClasses();
        SelectedClass = entry.Class;
        SelectedMember = entry.Member;
    }

    // Workspace-wide search ────────────────────────────────────────────────────────────

    /// <summary>
    /// Filters what the browser already holds, and asks every capable server what it can find beyond it.
    /// </summary>
    /// <remarks>
    /// The two halves answer different questions and both are wanted. The local filter narrows the type
    /// libraries and project modules the browser has loaded; <c>workspace/symbol</c> reaches procedures and
    /// variables inside files, which the browser never holds and cannot filter for.
    /// </remarks>
    private void Search()
    {
        RebuildFilteredClasses();
        SearchWorkspaceAsync(SearchText.Trim()).ListenErrors();
    }

    private CancellationTokenSource? searchInFlight;

    /// <summary>
    /// Internal rather than private so a test can await it.
    /// </summary>
    /// <remarks>
    /// The command that calls this is fire-and-forget, which is right for a UI and useless for a test:
    /// polling for a status line to settle asserts on a race rather than on behaviour.
    /// </remarks>
    internal async Task SearchWorkspaceAsync(string query)
    {
        // A second search started while the first is outstanding must not have its results arrive after it
        // and overwrite the newer ones — the list would then show an older query with no sign of it.
        searchInFlight?.Cancel();
        searchInFlight?.Dispose();
        var cts = new CancellationTokenSource();
        searchInFlight = cts;

        SearchResults.Clear();
        SelectedSearchResult = null;

        if (query.Length == 0)
        {
            ClearSearchResults();
            return;
        }

        IsShowingSearchResults = true;

        // Both refusals are stated rather than silent, because an empty list cannot say which happened.
        if (!lspClient.IsRunning)
        {
            SearchStatus = localization.GetString("Str.Tool.ObjectBrowser.Search.NoServer");
            return;
        }

        if (!AnyRunningServerOffersWorkspaceSearch())
        {
            SearchStatus = localization.GetString("Str.Tool.ObjectBrowser.Search.NoProvider");
            return;
        }

        IsSearchingWorkspace = true;
        try
        {
            var symbols = await lspClient.RequestWorkspaceSymbolsAsync(query, cts.Token);
            if (cts.IsCancellationRequested) return;

            // Ordered here rather than left in arrival order: the results are several servers' answers
            // concatenated, so arrival order is registration order, which means nothing to a reader.
            foreach (var symbol in symbols
                         .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                         .ThenBy(s => s.Location.Uri, StringComparer.OrdinalIgnoreCase)
                         .ThenBy(s => s.Location.Range.Start.Line))
            {
                SearchResults.Add(new OBSearchResultViewModel(symbol, KindOf(symbol.Kind)));
            }

            SearchStatus = SearchResults.Count == 0
                ? string.Format(localization.GetString("Str.Tool.ObjectBrowser.Search.NoMatches"), query)
                : string.Format(localization.GetString("Str.Tool.ObjectBrowser.Search.Matches"), SearchResults.Count);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Warning(ex, "ObjectBrowser: workspace symbol search for {Query} failed", query);
            SearchStatus = localization.GetString("Str.Tool.ObjectBrowser.Search.Failed");
        }
        finally
        {
            if (ReferenceEquals(searchInFlight, cts)) IsSearchingWorkspace = false;
        }
    }

    /// <summary>
    /// Whether anything that is up right now claims <c>workspaceSymbolProvider</c>.
    /// </summary>
    /// <remarks>
    /// Read from the connection registry rather than from the router, which reports null capabilities on
    /// purpose — "what did the server advertise" has no single answer across several of them. Present
    /// and not <c>false</c> is the test, because most capabilities are <c>boolean | XxxOptions</c> and a
    /// conformant server may send either.
    /// </remarks>
    private bool AnyRunningServerOffersWorkspaceSearch() =>
        (connections.Connections ?? []).Any(c =>
            c.State == LanguageConnectionState.Running
            && c.Capabilities is { } caps
            && caps.TryGetProperty("workspaceSymbolProvider", out var value)
            && value.ValueKind is not (JsonValueKind.False or JsonValueKind.Null or JsonValueKind.Undefined));

    private void ClearSearchResults()
    {
        SearchResults.Clear();
        SelectedSearchResult = null;
        IsShowingSearchResults = false;
        IsSearchingWorkspace = false;
        SearchStatus = string.Empty;
    }

    /// <summary>
    /// Opens a search hit where the server said it was.
    /// </summary>
    /// <remarks>
    /// By URI and position, not through the browser's own class list: a hit is very often a procedure
    /// inside a module, which the browser has no view-model for at all. A URI nothing loaded answers to is
    /// a no-op — a server may know about a file the IDE has not opened.
    /// </remarks>
    private void GoToSearchResult()
    {
        if (SelectedSearchResult is not { } hit) return;
        if (!editorService.NavigateTo(hit.Uri, hit.Line, hit.Column))
            Log.Debug("ObjectBrowser: nothing loaded answers to {Uri}", hit.Uri);
    }

    private void GoToDefinition()
    {
        if (SelectedClass == null) return;
        if (SelectedClass.CanNavigate && SelectedMember?.DeclarationPosition is { } position)
        {
            var uri = SelectedClass.ModuleDefinition != null
                ? DocumentWireName.For(SelectedClass.ModuleDefinition)
                : DocumentWireName.For(SelectedClass.FormDefinition!);
            editorService.NavigateTo(uri, position.Line + 1, position.Character + 1);
            return;
        }
        if (SelectedClass.ModuleDefinition != null)
            editorService.EditCode(SelectedClass.ModuleDefinition);
        else if (SelectedClass.FormDefinition != null)
            editorService.EditCode(SelectedClass.FormDefinition);
    }

    private void Close()
    {
        if (Factory is { } factory && Owner != null)
            factory.CloseDockable(this);
    }
}
