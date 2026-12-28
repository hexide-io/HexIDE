using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Printing;
using HexIDE.Projects;
using HexIDE.TwinBasic;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Utils;
using Dock.Model.Mvvm.Controls;
using PropertyChanged.SourceGenerator;
using R3;

namespace HexIDE.Tools;

public partial class ProjectToolViewModel : Tool
{
    private readonly IProjectManager projectManager;
    private readonly IEventBus eventBus;
    private readonly IProjectService projectService;
    private readonly IEditorService editorService;
    private readonly ILocalizationService localization;
    private readonly ArchiveProjectService? archives;
    private bool synchronizingArchiveFolder;
    public bool HasArchiveSelection => SelectedItem is ArchiveTreeNode;
    public bool HasSynchronizableArchiveSelection => SelectedItem is ArchiveTreeNode { CanSynchronizeFolder: true };
    public bool CanRenameArchive => CanEditArchive(ArchiveStructureOperation.Rename);
    public bool CanDeleteArchive => CanEditArchive(ArchiveStructureOperation.Delete);
    public bool CanAddArchiveFolder => CanEditArchive(ArchiveStructureOperation.NewFolder);
    private bool CanEditArchive(ArchiveStructureOperation operation) => SelectedItem is ArchiveTreeNode node
        && archives?.CanEditStructure(node.Entry, operation) == true;
    public Task RenameArchive() => EditArchive(ArchiveStructureOperation.Rename);
    public Task DeleteArchive() => EditArchive(ArchiveStructureOperation.Delete);
    public Task NewArchiveFolder() => EditArchive(ArchiveStructureOperation.NewFolder);
    private async Task EditArchive(ArchiveStructureOperation operation)
    {
        if (SelectedItem is not ArchiveTreeNode node || archives == null) return;
        var identity = await archives.EditStructure(node.Entry, operation);
        if (identity == null) return;
        var nodes = RootItems.OfType<ArchiveTreeNode>().SelectMany(WalkArchive).ToArray();
        if (operation == ArchiveStructureOperation.NewFolder
            && nodes.FirstOrDefault(n => n.Entry.Identity.Equals(node.Entry.Identity)) is { } parent)
            parent.IsExpanded = true;
        if (SelectedItem == null || SelectedItem is ArchiveTreeNode current && current.Entry.Identity.Equals(node.Entry.Identity))
            SelectedItem = nodes.FirstOrDefault(n => n.Entry.Identity.Equals(identity));
    }
    [Notify] private bool showHiddenArchiveEntries;
    private void OnShowHiddenArchiveEntriesChanged() => RebuildRootItems();
    private Dictionary<ProjectDefinition, ProjectViewModel> projectToViewModel = new();

    public ObservableCollection<ProjectViewModel> LoadedProjects { get; } = new();
    public ObservableCollection<object> RootItems { get; } = new();

    [Notify] [AlsoNotify(nameof(CanRenameArchive), nameof(CanDeleteArchive), nameof(CanAddArchiveFolder), nameof(HasArchiveSelection), nameof(HasSynchronizableArchiveSelection), nameof(SelectedForm), nameof(SelectedProject), nameof(SelectedFormOrFormPart), nameof(SelectedModule), nameof(ProjectPropertiesHeader), nameof(SaveFormHeader), nameof(SaveFormAsHeader), nameof(RemoveFormHeader), nameof(HasRemovableSelection))] private object? selectedItem;

    public FormViewModel? SelectedForm
    {
        get => selectedItem as FormViewModel;
        set => SelectedItem = value;
    }

    public ModuleViewModel? SelectedModule
    {
        get => selectedItem as ModuleViewModel;
        set => SelectedItem = value;
    }

    public ProjectViewModel? SelectedProject
    {
        get => selectedItem as ProjectViewModel;
        set => SelectedItem = value;
    }

    public bool SelectedFormOrFormPart =>
        SelectedForm != null || SelectedModule?.ModuleDefinition.FormPart != null;

    // Name-aware, localized context-menu headers (formerly AXAML StringFormat). Re-raised when the
    // selection changes (via selectedItem's AlsoNotify) and on LanguageChanged (see constructor).
    public string ProjectPropertiesHeader =>
        SelectedProject?.Name is { } n ? string.Format(localization.GetString("Str.Tool.Project.PropertiesFormat"), n) : "";
    public string SaveFormHeader =>
        SelectedForm?.Name is { } n ? string.Format(localization.GetString("Str.Tool.Project.SaveFormFormat"), n) : "";
    public string SaveFormAsHeader =>
        SelectedForm?.Name is { } n ? string.Format(localization.GetString("Str.Tool.Project.SaveFormAsFormat"), n) : "";
    // Not from a project whose type doesn't offer membership changes.
    public bool HasRemovableSelection =>
        SelectedForm is { FormDefinition.Owner.Offers.ChangesMembership: true }
        || SelectedModule is { ModuleDefinition.Owner.Offers.ChangesMembership: true };
    public string RemoveFormHeader =>
        (SelectedForm?.Name ?? SelectedModule?.Name) is { } n ? string.Format(localization.GetString("Str.Tool.Project.RemoveFormFormat"), n) : "";

    public DelegateCommand ViewObjectCommand { get; }

    public DelegateCommand ViewCodeCommand { get; }

    public DelegateCommand FormPropertiesCommand { get; }

    public DelegateCommand SaveFormCommand { get; }

    public DelegateCommand SaveFormAsCommand { get; }

    public DelegateCommand AddFormCommand { get; }
    public DelegateCommand AddModuleCommand { get; }
    public DelegateCommand AddClassModuleCommand { get; }
    public DelegateCommand AddUserControlCommand { get; }
    public DelegateCommand SynchronizeArchiveFolderCommand { get; }
    public DelegateCommand? PrintCommand { get; private set; }
    internal event Action? PrintContextChanged;

    internal PrintContext GetPrintContext(CodeEditorViewModel? activeEditor)
    {
        var module = SelectedItem switch
        {
            FormViewModel form => DocumentIdentity.For(form.FormDefinition),
            ModuleViewModel item => DocumentIdentity.For(item.ModuleDefinition),
            _ => null
        };
        var project = SelectedProject?.Definition ?? module?.Project;
        return project is not null && projectToViewModel.ContainsKey(project)
            ? new PrintContext(module, project, activeEditor, PreferProject: SelectedProject is not null)
            : new PrintContext(null, null, null);
    }

    internal void ConnectPrinting(PrintCodeService printing, Func<CodeEditorViewModel?> activeEditor)
    {
        PrintCommand = printing.CreatePrintCommand(() => GetPrintContext(activeEditor()));
        PrintContextChanged += PrintCommand.RaiseCanExecutedChanged;
    }

    private ProjectViewModel? GetSelectedProject()
    {
        if (SelectedProject != null)
            return SelectedProject;
        if (SelectedForm != null)
            return SelectedForm.Project;
        if (SelectedModule != null)
            return SelectedModule.Project;
        if (selectedItem is DirectoryViewModel directory)
            return directory.Project;
        return null;
    }

    private object? SelectedTreeOwner() => SelectedItem switch
    {
        ProjectGroupViewModel group => group.Group,
        ProjectFileViewModel file => file.Source.Owner,
        RelatedDocViewModel related => related.Project.Definition,
        PreservedItemViewModel preserved => preserved.Project.Definition,
        _ => GetSelectedProject()?.Definition,
    };

    public ProjectToolViewModel(HexIDE.Debugging.RunScope runScope, IProjectManager projectManager,
        IEventBus eventBus,
        IProjectService projectService,
        IEditorService editorService,
        ILocalizationService localization, ArchiveProjectService? archives = null)
    {
        this.projectManager = projectManager;
        this.eventBus = eventBus;
        this.projectService = projectService;
        this.editorService = editorService;
        this.localization = localization;
        this.archives = archives;
        if (archives != null) archives.Changed += RebuildRootItems;
        localization.LanguageChanged += () =>
        {
            RebuildRootItems();
            OnPropertyChanged(nameof(ProjectPropertiesHeader));
            OnPropertyChanged(nameof(SaveFormHeader));
            OnPropertyChanged(nameof(SaveFormAsHeader));
            OnPropertyChanged(nameof(RemoveFormHeader));
        };
        CanPin = false;
        CanClose = true;
        SynchronizeArchiveFolderCommand = new DelegateCommand(() => SynchronizeArchiveFolder().ListenErrors(),
            () => archives != null && HasSynchronizableArchiveSelection && !synchronizingArchiveFolder);

        ViewObjectCommand = new DelegateCommand(() =>
        {
            if (SelectedForm != null)
                editorService.EditForm(SelectedForm.FormDefinition);
            else if (SelectedModule != null)
                editorService.EditForm(SelectedModule.ModuleDefinition.FormPart);
        }, () => runScope.RunningProject is null && (SelectedForm != null || SelectedModule?.ModuleDefinition.FormPart != null));
        ViewCodeCommand = new DelegateCommand(() =>
        {
            if (SelectedForm != null)
                editorService.EditCode(SelectedForm.FormDefinition);
            else if (SelectedModule != null)
                editorService.EditCode(SelectedModule.ModuleDefinition);
            else if (SelectedItem is ProjectFileViewModel file) editorService.EditProjectFile(file.Source);
            else if (SelectedItem is ArchiveTreeNode node) archives?.OpenDocument(node.Entry);
        }, () => SelectedForm != null || SelectedModule != null || HasArchiveSelection || SelectedItem is ProjectFileViewModel);
        FormPropertiesCommand = new DelegateCommand(() =>
        {
            ViewObjectCommand.Execute(null);
            ((ICommand)ApplicationCommands.OpenPropertiesCommand).Execute(null);
        }, () => runScope.RunningProject is null && SelectedForm != null);
        runScope.InBoxRunChanged += () =>
        {
            ViewObjectCommand.RaiseCanExecutedChanged();
            FormPropertiesCommand.RaiseCanExecutedChanged();
        };
        SaveFormCommand = new DelegateCommand(() =>
        {
            if (SelectedForm != null)
                projectService.SaveForm(SelectedForm.FormDefinition, false).ListenErrors();
        }, () => SelectedForm != null);
        SaveFormAsCommand = new DelegateCommand(() =>
        {
            if (SelectedForm != null)
                projectService.SaveForm(SelectedForm.FormDefinition, true).ListenErrors();
        }, () => SelectedForm != null);
        AddFormCommand = new DelegateCommand(() => AddFormAsync(GetSelectedProject()!.Definition).ListenErrors(),
            () => GetSelectedProject() is { Definition.Offers.ChangesMembership: true });
        AddModuleCommand = new DelegateCommand(() => AddModuleAsync(GetSelectedProject()!.Definition, ModuleKind.StandardModule).ListenErrors(),
            () => GetSelectedProject() is { Definition.Offers.ChangesMembership: true });
        AddClassModuleCommand = new DelegateCommand(() => AddModuleAsync(GetSelectedProject()!.Definition, ModuleKind.ClassModule).ListenErrors(),
            () => GetSelectedProject() is { Definition.Offers.ChangesMembership: true });
        AddUserControlCommand = new DelegateCommand(() => AddUserControlAsync(GetSelectedProject()!.Definition).ListenErrors(),
            () => GetSelectedProject() is { Definition.Offers.ChangesMembership: true });

        projectManager.ProjectLoaded += OnProjectLoaded;
        projectManager.ProjectUnloaded += OnProjectUnloaded;
        foreach (var projDef in this.projectManager.LoadedProjects)
            OnProjectLoaded(projDef);

        projectManager.ObservePropertyChanged(x => x.StartupProject)
            .Subscribe(startupProj =>
            {
                foreach (var vm in LoadedProjects)
                    vm.IsStartupProject = vm.Definition == startupProj;
            });

        projectManager.ObservePropertyChanged(x => x.CurrentGroup)
            .Subscribe(_ => RebuildRootItems());
    }

    private void RebuildRootItems()
    {
        var previousGroup = RootItems.OfType<ProjectGroupViewModel>().FirstOrDefault();
        var currentGroup = projectManager.CurrentGroup;
        var selectionOwner = SelectedTreeOwner();
        if (selectionOwner is ProjectGroupDefinition selectedGroup && selectedGroup != currentGroup)
            SelectedItem = null;
        // A project that leaves the group for the root of the tree can keep its selected row.
        var retainedSelection = previousGroup is not null && previousGroup.Group != currentGroup
            && selectionOwner is ProjectDefinition owner && projectToViewModel.ContainsKey(owner) ? SelectedItem : null;
        var previous = RootItems.OfType<ArchiveTreeNode>().SelectMany(WalkArchive).ToDictionary(n => n.Entry.Identity);
        var selected = (SelectedItem as ArchiveTreeNode)?.Entry.Identity;
        foreach (var group in RootItems.OfType<ProjectGroupViewModel>())
        {
            group.PropertyChanged -= OnTitleSourceChanged;
            group.Dispose();
        }
        RootItems.Clear();
        if (currentGroup != null)
        {
            var group = new ProjectGroupViewModel(currentGroup, LoadedProjects,
                localization.GetString("Str.Tool.Project.TitleGroup"));
            if (previousGroup?.Group == group.Group)
                group.IsExpanded = previousGroup.IsExpanded;
            group.PropertyChanged += OnTitleSourceChanged;
            RootItems.Add(group);
        }
        else
            foreach (var p in LoadedProjects)
                RootItems.Add(p);
        if (archives != null)
            foreach (var project in archives.Projects)
            {
                var root = new ArchiveTreeNode(project.Root, ShowHiddenArchiveEntries,
                    project.FolderFormat() is not null
                        ? string.Format(localization.GetString("Str.TwinBasic.ProjectCaption"), project.Name)
                        : string.Format(localization.GetString(project.IsLocked ? "Str.Office.LockedCaption" : "Str.Office.ProjectCaption"), project.Name, System.IO.Path.GetFileName(project.ContainerPath)),
                    localization, project.NoticeKey is { } key ? localization.GetString(key) : null, project.FolderFormat() is not null);
                foreach (var node in WalkArchive(root))
                    if (previous.TryGetValue(node.Entry.Identity, out var old)) node.IsExpanded = old.IsExpanded;
                RootItems.Add(root);
            }
        RefreshTitle();
        if (selected != null)
            SelectedItem = RootItems.OfType<ArchiveTreeNode>().SelectMany(WalkArchive)
                .FirstOrDefault(n => n.Entry.Identity.Equals(selected));
        else if (retainedSelection is not null && SelectedItem is null)
            SelectedItem = retainedSelection;
    }

    private void OnTitleSourceChanged(object? sender, PropertyChangedEventArgs e) => RefreshTitle();

    private void RefreshTitle()
    {
        Title = projectManager.CurrentGroup is { } group
            ? string.Format(localization.GetString("Str.Tool.Project.TitleGroup"), group.Name)
            : LoadedProjects.FirstOrDefault() is { } project
                ? string.Format(localization.GetString("Str.Tool.Project.TitleProject"), project.Name)
                : localization.GetString("Str.Tool.Project.TitleEmpty");
    }

    private static IEnumerable<ArchiveTreeNode> WalkArchive(ArchiveTreeNode node)
    {
        yield return node;
        foreach (var child in node.Children)
            foreach (var descendant in WalkArchive(child)) yield return descendant;
    }

    private void OnSelectedItemChanged()
    {
        eventBus.Publish(new ModulePropertiesSelectedEvent(SelectedModule?.ModuleDefinition));
        archives?.SelectTreeEntry(HasArchiveSelection);
        ViewObjectCommand.RaiseCanExecutedChanged();
        ViewCodeCommand.RaiseCanExecutedChanged();
        FormPropertiesCommand.RaiseCanExecutedChanged();
        AddFormCommand.RaiseCanExecutedChanged();
        AddModuleCommand.RaiseCanExecutedChanged();
        AddClassModuleCommand.RaiseCanExecutedChanged();
        AddUserControlCommand.RaiseCanExecutedChanged();
        SynchronizeArchiveFolderCommand.RaiseCanExecutedChanged();
        PrintContextChanged?.Invoke();
    }

    private void OnProjectLoaded(ProjectDefinition obj)
    {
        var vm = new ProjectViewModel(this, obj);
        projectToViewModel[obj] = vm;
        // At the project's place in the manager's list, which a reloaded project keeps (#4009).
        var index = IndexOf(projectManager.LoadedProjects, obj);
        if (index >= 0 && index <= LoadedProjects.Count)
            KeepingSelectedProject(() => LoadedProjects.Insert(index, vm));
        else
            KeepingSelectedProject(() => LoadedProjects.Add(vm));
        vm.PropertyChanged += OnTitleSourceChanged;
        obj.FormAdded += OnPrintableMembershipChanged;
        obj.FormDeleted += OnPrintableMembershipChanged;
        obj.ModuleAdded += OnPrintableMembershipChanged;
        obj.ModuleDeleted += OnPrintableMembershipChanged;
        RefreshTitle();
        if (projectManager.CurrentGroup == null)
            RootItems.Add(vm);
        PrintContextChanged?.Invoke();
    }

    private void OnPrintableMembershipChanged<T>(ProjectDefinition project, T item) => PrintContextChanged?.Invoke();

    private static int IndexOf(IReadOnlyList<ProjectDefinition> projects, ProjectDefinition project)
    {
        for (var i = 0; i < projects.Count; i++)
            if (ReferenceEquals(projects[i], project))
                return i;
        return -1;
    }

    // A group fills its rows again whenever a project comes or goes, and the tree drops the selection of a row that was taken out.
    private void KeepingSelectedProject(Action change)
    {
        var selected = SelectedItem as ProjectViewModel;
        change();
        if (selected is not null && SelectedItem is null && LoadedProjects.Contains(selected))
            SelectedItem = selected;
    }

    private void OnProjectUnloaded(ProjectDefinition obj)
    {
        var vm = projectToViewModel[obj];
        if (ReferenceEquals(SelectedTreeOwner(), obj))
            SelectedItem = null;
        KeepingSelectedProject(() => LoadedProjects.Remove(vm));
        RootItems.Remove(vm);
        vm.PropertyChanged -= OnTitleSourceChanged;
        obj.FormAdded -= OnPrintableMembershipChanged;
        obj.FormDeleted -= OnPrintableMembershipChanged;
        obj.ModuleAdded -= OnPrintableMembershipChanged;
        obj.ModuleDeleted -= OnPrintableMembershipChanged;
        vm.Dispose();
        RefreshTitle();
        projectToViewModel.Remove(obj);
        PrintContextChanged?.Invoke();
    }

    public void OpenSelected()
    {
        if (selectedItem is ArchiveTreeNode archive && archive.Entry.IsDocument)
        {
            archives?.OpenDocument(archive.Entry);
        }
        else if (SelectedForm != null)
        {
            editorService.EditForm(SelectedForm.FormDefinition);
        }
        else if (SelectedModule != null)
        {
            if (SelectedModule.ModuleDefinition.FormPart != null)
                editorService.EditForm(SelectedModule.ModuleDefinition.FormPart);
            else
                editorService.EditCode(SelectedModule.ModuleDefinition);
        }
        else if (selectedItem is ProjectFileViewModel file)
        {
            editorService.EditProjectFile(file.Source);
        }
        else if (selectedItem is RelatedDocViewModel relatedDoc)
        {
            editorService.EditRelatedDocument(relatedDoc.Definition);
        }
        else if (SelectedProject != null)
        {
            // Takes the double-click away from expand/collapse, which is what VB6 did here and what the
            // fallthrough below still does for every other container. Deliberate: the chevron is what
            // expansion is for, and fidelity does not extend to spending the primary gesture on a
            // second way to do it. A group root keeps expand/collapse; its file has its own child node.
            editorService.EditProject(SelectedProject.Definition);
        }
        else if (selectedItem is IProjectTreeElement projectTreeElement)
        {
            projectTreeElement.IsExpanded = !projectTreeElement.IsExpanded;
        }
    }

    public void InspectArchive()
    {
        if (selectedItem is ArchiveTreeNode node) archives?.OpenDocument(node.Entry);
    }

    public void ReloadArchive()
    {
        if (selectedItem is ArchiveTreeNode node) archives?.Reload(node.Entry.Identity.ContainerPath).ListenErrors();
    }

    public void CloseArchive()
    {
        if (selectedItem is ArchiveTreeNode node) archives?.Close(node.Entry.Identity.ContainerPath).ListenErrors();
    }

    /// <summary>
    /// Add Form, as Project > Add Form does it: the next free name, the file written, the designer opened.
    /// </summary>
    /// <remarks>
    /// This was a second Add Form of its own, which put a form with no file into the model and opened nothing (#468).
    /// The name is the lowest unused across every kind, and passes over one whose file is already in the folder (#738).
    /// </remarks>
    private async Task AddFormAsync(ProjectDefinition project)
    {
        var form = await projectService.AddNewForm(project, projectService.NextFreeFormName(project));
        editorService.EditForm(form);
    }

    private async Task AddModuleAsync(ProjectDefinition project, ModuleKind kind)
    {
        var module = await projectService.AddNewModule(project, projectService.NextFreeModuleName(project, kind), kind);
        editorService.EditCode(module);
    }

    private async Task AddUserControlAsync(ProjectDefinition project)
    {
        var module = await projectService.AddNewUserControl(project, projectService.NextFreeModuleName(project, ModuleKind.UserControl));
        editorService.EditForm(module.FormPart);
    }

    public async Task SynchronizeArchiveFolder()
    {
        if (archives == null || synchronizingArchiveFolder || selectedItem is not ArchiveTreeNode { CanSynchronizeFolder: true } node) return;
        synchronizingArchiveFolder = true;
        SynchronizeArchiveFolderCommand.RaiseCanExecutedChanged();
        try { await archives.SynchronizeFolder(node.Entry.Identity.ContainerPath); }
        finally
        {
            synchronizingArchiveFolder = false;
            SynchronizeArchiveFolderCommand.RaiseCanExecutedChanged();
        }
    }

    public void SetAsStartUp()
    {
        if (SelectedProject == null)
            return;

        projectManager.StartupProject = SelectedProject.Definition;
    }

    public void EditProjectProperties()
    {
        if (SelectedProject == null)
            return;

        projectService.EditProjectProperties(SelectedProject.Definition).ListenErrors();
    }

    public void DeleteForm() => RemoveSelectedDocument().ListenErrors();

    public async Task RemoveSelectedDocument()
    {
        var selection = SelectedItem;
        var document = SelectedForm is { } form ? DocumentIdentity.For(form.FormDefinition)
            : SelectedModule is { } module ? DocumentIdentity.For(module.ModuleDefinition) : null;
        if (document == null) return;

        await projectService.RemoveDocument(document);
        if (SelectedItem == selection && !DocumentLookup.DocumentsOf(document.Project).Contains(document))
            SelectedItem = null;
    }
}
