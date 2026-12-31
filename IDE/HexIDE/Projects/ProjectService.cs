using HexIDE.Office;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using AvaloniaEdit.Utils;
using HexIDE.Addins;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using Serilog;

namespace HexIDE.Projects;

public partial class ProjectService : IProjectService
{
    private readonly Func<NewProjectViewModel> newProjectVm;
    private readonly IWindowManager windowManager;
    private readonly IEventBus eventBus;
    private readonly IProjectManager projectManager;
    private readonly IRecentProjectsService recentProjects;
    private readonly IReferenceLibraryService referenceLibraryService;
    private readonly IUserSidecarService sidecar;
    private readonly IFileBaselineStore baselineStore;
    private readonly ILocalizationService localization;
    private readonly IHeaderRefresher headerRefresher;
    private readonly ArchiveProjectService? archives;
    private readonly Func<ILspClient>? lspClient;
    private readonly ContributedProjects contributed;
    private readonly IComponentRegistry componentRegistry;
    private readonly IDocumentDockService? documents;
    private readonly HexIDE.Addins.AddinProjectTemplateService? templates;

    public ProjectService(Func<NewProjectViewModel> newProjectVm,
        IWindowManager windowManager,
        IEventBus eventBus,
        IProjectManager projectManager,
        IRecentProjectsService recentProjects,
        IReferenceLibraryService referenceLibraryService,
        IUserSidecarService sidecar,
        IFileBaselineStore baselineStore,
        ILocalizationService localization,
        IHeaderRefresher headerRefresher,
        IComponentRegistry componentRegistry,
        ArchiveProjectService? archives = null,
        Func<ILspClient>? lspClient = null,
        ContributedProjects? contributed = null,
        IDocumentDockService? documents = null,
        HexIDE.Addins.AddinProjectTemplateService? templates = null,
        CodeTrust? trust = null,
        OutsideSaveConsent? outsideSaves = null,
        NetworkOutputConsent? networkOutput = null,
        BuildGuard? builds = null,
        HexIDE.Debugging.ProjectRunRecords? runRecords = null,
        Func<IProjectRunnerService>? runner = null)
    {
        this.runner = runner;
        // What each make wrote, so making it again asks nothing; for this process only in a test that gives none.
        this.runRecords = runRecords ?? new HexIDE.Debugging.ProjectRunRecords();
        this.templates = templates;
        // The IDE's one guard, shared with the builds that build in place. A test that makes its own has a guard of its own.
        this.builds = builds ?? new BuildGuard();
        this.trust = trust;
        // Made without one only by a test, which then keeps consent for its own run and never touches a real profile.
        this.outsideSaves = outsideSaves ?? new OutsideSaveConsent();
        this.networkOutput = networkOutput ?? new NetworkOutputConsent();
        places = new ProgramPlaces(this.networkOutput, windowManager, localization, projectManager);
        this.documents = documents;
        if (documents is DocumentDockService dock) dock.SharedCodeClosing = SaveSharedCodeOnClose;
        // A ProjectService made without the IDE's project types, which only a test makes, has what DefaultTypes makes.
        this.contributed = contributed ?? DefaultTypes();
        this.contributed.TypeWithdrawn += OnTypeWithdrawn;
        this.componentRegistry = componentRegistry;
        this.newProjectVm = newProjectVm;
        this.windowManager = windowManager;
        this.eventBus = eventBus;
        this.projectManager = projectManager;
        this.recentProjects = recentProjects;
        this.referenceLibraryService = referenceLibraryService;
        this.sidecar = sidecar;
        this.baselineStore = baselineStore;
        this.localization = localization;
        this.headerRefresher = headerRefresher;
        this.archives = archives;
        this.lspClient = lspClient;
    }

    /// <summary>
    /// The code page a file without a byte-order mark is read in. The host's, except under test: on a
    /// Western host every byte decodes, so a file the code page cannot read is only reachable by setting it.
    /// </summary>
    internal Vb6TextEncoding HostAnsi { get; set; } = Vb6TextEncoding.Source;

    private readonly CodeTrust? trust;
    private readonly OutsideSaveConsent outsideSaves;
    private readonly NetworkOutputConsent networkOutput;
    private readonly ProgramPlaces places;
    private readonly HexIDE.Debugging.ProjectRunRecords runRecords;
    private readonly BuildGuard builds;

    /// <summary>The consents this service asks, which Options forgets in place (#5984, #6486). For the composition's test.</summary>
    internal OutsideSaveConsent OutsideSaves => outsideSaves;

    /// <inheritdoc cref="OutsideSaves"/>
    internal NetworkOutputConsent NetworkOutput => networkOutput;

    // A file saved under a new name holds the code that came with the old one's mark, for this session (#1121). A member
    // crash recovery put back with no file holds code that came with its backup's (#7619).
    private void Saved(string? from, string to, object? member = null)
    {
        if (from is not null)
            trust?.Moved(from, to);
        else if (member is not null)
            trust?.Moved(member, to);
    }

    /// <summary>
    /// What reading a file of a project records: its bytes, for the save-changes prompt and the file watcher, and its
    /// download mark, which a save keeps until the code is allowed to run (#1121, #7511). Every read goes through here, a
    /// companion's too, though CodeTrust
    /// only asks about the files whose code runs (#4432).
    /// </summary>
    private void RecordRead(string path, byte[] bytes)
    {
        baselineStore.Record(path, bytes);
        trust?.Observe(path);
    }

    private Task<(string Text, byte[] Bytes, Vb6TextEncoding Encoding, bool ByteForByte)> ReadSourceAsync(
        string path, Vb6TextEncoding? lastReadIn = null) =>
        Vb6TextFile.ReadDocumentAsync(path, lastReadIn, HostAnsi);

    private string ReadByteForByteMessage(string file) =>
        string.Format(localization.GetString("Str.Dialog.SourceEncoding.ReadByteForByte"), file, HostAnsi.CodePage);

    /// <summary>
    /// One notice for every member a load read byte for byte, shown on its own rather than among the load's
    /// errors: these members loaded, and listing them under a failure heading hid real errors past its cap.
    /// </summary>
    private Task ReportReadByteForByte(IReadOnlyList<string> files, Notice? say = null)
    {
        say ??= (message, icon) => windowManager.MessageBox(message, icon: icon);
        return files.Count switch
        {
            0 => Task.CompletedTask,
            1 => say(ReadByteForByteMessage(files[0])),
            _ => say(string.Format(localization.GetString("Str.Dialog.SourceEncoding.ReadByteForByte.Many"),
                string.Join("\n", files.Select(f => $"  • {f}")), HostAnsi.CodePage)),
        };
    }

    // What opening a project had to say the last time, by its file. One that's opened again by itself, as at each switch of git branch,
    // says only what's new (#8586).
    private readonly Dictionary<string, HashSet<string>> saidOnOpening = new(HostFilePath.Comparer);
    private bool openingAgainByItself;

    private delegate Task Notice(string message, MessageBoxIcon icon = MessageBoxIcon.Warning);

    private Notice NoticesFor(string projectPath)
    {
        var before = openingAgainByItself ? saidOnOpening.GetValueOrDefault(projectPath) : null;
        var said = saidOnOpening[projectPath] = [];
        return async (message, icon) =>
        {
            said.Add(message);
            if (before?.Contains(message) == true)
                Log.Information("{Path} was opened again, and there's still this to say: {Message}", projectPath, message);
            else
                await windowManager.MessageBox(message, icon: icon);
        };
    }

    /// <summary>
    /// A file joining the project that a kept line already names, because it failed to load, takes that
    /// line's place: kept as well, the project file would name it twice.
    /// </summary>
    private static void ForgetKeptLineFor(ProjectDefinition project, string absolutePath) =>
        ForgetKeptLines(project, line => KeptLineNames(project, line, absolutePath));

    private static void ForgetKeptLines(ProjectDefinition project, Func<string, bool> forget)
    {
        for (var i = project.PreservedItemLines.Count - 1; i >= 0; i--)
        {
            if (!forget(project.PreservedItemLines[i]))
                continue;
            project.PreservedItemLines.RemoveAt(i);
            // Slots follow the remaining lines' list indexes, not the removed line's position.
            for (var j = i; j < project.PreservedItemLines.Count; j++)
            {
                if (project.PreservedItemLineSlots.TryGetValue(j + 1, out var slot))
                    project.PreservedItemLineSlots[j] = slot;
                else
                    project.PreservedItemLineSlots.Remove(j);
            }
            project.PreservedItemLineSlots.Remove(project.PreservedItemLines.Count);
        }
    }

    /// <summary>
    /// Whether a line the project file keeps for a member names the file at <paramref name="absolutePath"/>, as the
    /// host's file system compares names. A project with no file of its own has no kept lines to resolve.
    /// </summary>
    private static bool KeptLineNames(ProjectDefinition project, string line, string absolutePath) =>
        // Relative to the folder the line was read in, which a Save As to another folder does not change (#737).
        (project.ItemLinesDirectory ?? (project.AbsolutePath is { } projectPath ? Path.GetDirectoryName(projectPath) : null))
            is { } linesDirectory
        && KeptLinePath(line) is { } relative
        // By text, and expanded only once the walk keeps each one local: a kept line is often one the reach check refused, and
        // expanding a short name would go through a link on the way to a network host (#6120).
        && string.Equals(
            LocalPath.ExpandedIfLocal(LocalPath.FullPath(Path.Join(linesDirectory, ToLocalRelativePath(relative))),
                LocalPath.ShareOf(linesDirectory)),
            LocalPath.ExpandedIfLocal(LocalPath.FullPath(absolutePath), LocalPath.ShareOf(linesDirectory)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>
    /// The file a kept member line names, or null for a line that names no member file. A UserDocument names one, but
    /// is never loaded, so no member joining the project takes its place.
    /// </summary>
    private static string? KeptLinePath(string line) =>
        Vb6ProjectPaths.ItemLineFile(line) is { } file
        && (file.Key.Equals(Vb6ProjectPaths.FormKey, StringComparison.OrdinalIgnoreCase)
            || file.Key.Equals(Vb6ProjectPaths.ModuleKey, StringComparison.OrdinalIgnoreCase)
            || file.Key.Equals(Vb6ProjectPaths.ClassKey, StringComparison.OrdinalIgnoreCase)
            || file.Key.Equals(Vb6ProjectPaths.UserControlKey, StringComparison.OrdinalIgnoreCase)
            || file.Key.Equals(Vb6ProjectPaths.PropertyPageKey, StringComparison.OrdinalIgnoreCase))
            ? line.Substring(file.Start, file.Length)
            : null;

    // VB6's type, which makes every new project from its templates.
    /// <summary>
    /// The project types a ProjectService made without them reads with: none in the product, which always passes its own.
    /// The test assemblies set it to VB6's type, as the Basic provider registers it (#5625).
    /// </summary>
    internal static Func<ContributedProjects> DefaultTypes { get; set; } = () => new ContributedProjects();

    private ContributedProjectType? Vb6Type => contributed.Vb6Type;

    // The format a template makes its project for: VB6's, which RecordTemplateHeaders gives the project. A template is told
    // it up front, because RecordTemplateHeaders runs only once the template has returned it (#3411 slice 2.4f-2).
    private IProjectFileFormat? TemplateFormat => Vb6Type?.Type.Format;

    // A project read or made by a type with a format of its own: that format reads and writes it from here on, and the type
    // is who it belongs to (#3411 slice 10b).
    private static void Adopt(ProjectDefinition project, ContributedProjectType? type, IProjectFileFormat own)
    {
        project.Format = own;
        if (type is null)
            return;
        project.ContributedBy = type.AddinId;
        project.ContributorTitle = type.Origin;
    }

    private async Task<IAddinProjectTemplate?> ChooseNewProject(bool replaceExisting)
    {
        var vm = newProjectVm();
        vm.FileBrowser.OfferProjects(contributed.OpenablePatterns);
        if (!await windowManager.ShowDialog(vm))
            return null;

        // Dialog confirmed — check which tab produced the result
        if (vm.ResultFilePath != null)
        {
            // "Existing" or "Recent" tab selected a .vbp file
            if (replaceExisting)
                await UnloadAllProjects();
            await OpenProject(vm.ResultFilePath);
            return null;
        }

        return vm.SelectedTemplate?.Template;
    }

    public async Task CreateNewProject(bool replaceExisting = false)
    {
        Log.Debug("ProjectService: CreateNewProject — showing dialog");
        var template = await ChooseNewProject(replaceExisting);
        if (template == null)
        {
            Log.Debug("ProjectService: CreateNewProject — no template selected (cancelled or file opened)");
            return;
        }

        if (replaceExisting)
            await UnloadAllProjects();

        var name = ProjectNaming.NextFreeProjectName(projectManager.LoadedProjects);
        Log.Debug("ProjectService: Creating project '{ProjectName}' from template {Template}", name, template.Name);
        projectManager.NewProject(template, name, RecordTemplateHeaders, TemplateFormat);
        EnsureGroupIfMultiple();
    }

    // A service made without the IDE's templates, which only a test makes, takes VB6's, as the composition registers them.
    public async Task CreateDefaultProject()
    {
        var template = Vb6Type is null
            ? null
            : templates is null ? Vb6ProjectType.StandardExe : templates.FirstPartyTemplate("standard-exe");
        if (template is null)
        {
            await windowManager.MessageBox(
                string.Format(localization.GetString("Str.NewProject.Msg.NoStandardExe"), HexIDE.IDE.Distribution.DisplayName),
                HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Information);
            return;
        }
        await CreateNewProject(template);
    }

    public async Task CreateNewProject(IProjectTemplate template)
    {
        if (template.Supported == false)
        {
            await windowManager.MessageBox($"Your {HexIDE.IDE.Distribution.DisplayName} version doesn't support " + template.Name, HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Information);
            return;
        }

        var name = ProjectNaming.NextFreeProjectName(projectManager.LoadedProjects);

        projectManager.NewProject(template, name, RecordTemplateHeaders, TemplateFormat);
        EnsureGroupIfMultiple();
    }

    private void RecordTemplateHeaders(ProjectDefinition project)
    {
        // A template's project is VB6's: its templates are the ones that make them (#3411 slice 10b-2).
        if (project.Format is null && Vb6Type is { Type.Format: { } vb6 } type)
            Adopt(project, type, vb6);
        // Only through HexIDE's own format. A project whose forms an add-in renders keeps its header for the first save,
        // so creating the project never runs the add-in's code at a new time (#885, #3666).
        if (project.FormFormat is not null)
            return;
        foreach (var form in project.Forms)
            form.RecordDesignerText(CodeBufferText.DesignerHalfOf(
                RenderForm(form, MemberFile(form)).Text, form.Code));
        foreach (var module in project.Modules)
            DesignerPartOf(module)?.RecordDesignerText(CodeBufferText.DesignerHalfOf(
                RenderModule(module, MemberFile(module)).Text, module.Code));
    }

    private void EnsureGroupIfMultiple()
    {
        if (projectManager.LoadedProjects.Count > 1 && projectManager.CurrentGroup == null)
            projectManager.CurrentGroup = new ProjectGroupDefinition("Group1");
    }

    public Task UnloadAllProjects(bool closingIde = false) => UnloadAllProjects(closingIde, null);

    /// <param name="lastLook">Called once nothing more is asked, just before anything is closed. It throws where nothing may be.</param>
    private async Task UnloadAllProjects(bool closingIde, Action? lastLook)
    {
        using var ending = closingIde ? LetProgramEnd() : await AskToEndProgram(projectManager.LoadedProjects);
        await ResolveProjectFileTabs();
        // A group can hold no projects, and goes as any other does.
        if (projectManager.LoadedProjects.Count == 0 && projectManager.CurrentGroup is null)
        {
            if (archives != null) await archives.Close();
            return;
        }

        await AskAboutUnsaved(async () =>
        {
            await ResolveProjectFileTabs();
            return projectManager.LoadedProjects;
        });

        lastLook?.Invoke();
        if (archives != null) await archives.Close();
        projectManager.UnloadAllProjects();
    }

    // Asks about what's unsaved in the projects that are about to close, and looks again until nothing is left that nobody was asked about as it is now. Saving can
    // take as long as a language server takes to start again, with no dialog up, so more can be typed meanwhile. What was to be saved and is still unsaved is asked
    // about once more, whatever the reason: a save can leave a file out, and a form that gets a new file leaves its project's unsaved.
    private async Task AskAboutUnsaved(Func<Task<IReadOnlyList<ProjectDefinition>>> closing)
    {
        // What isn't to be saved, as it was then. A project whose member got a file in that save is asked about again: nobody knew of that file when they gave it up,
        // and it would be in no project.
        var givenUp = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        while (true)
        {
            var projects = await closing();
            // Flush open editor buffers into the model before deciding what is dirty.
            eventBus.Publish(new ApplyAllUnsavedChangesEvent());

            var changed = new SaveChangesViewModel();
            // A second Exit can have closed them while the first one asked or saved.
            foreach (var project in projects.Where(projectManager.LoadedProjects.Contains))
            {
                if (IsDirty(project) && !IsGivenUp(project))
                    changed.Add(project);
                foreach (var form in project.Forms)
                    if (IsDirty(form) && !IsGivenUp(form))
                        changed.Add(form);
                // Modules are half a VB6 project — omitting them here discarded .bas/.cls/.ctl edits silently.
                foreach (var module in project.Modules)
                    if (IsDirty(module) && !IsGivenUp(module))
                        changed.Add(module);
                foreach (var carried in UnsavedCarried(project))
                    if (!IsGivenUp(carried))
                        changed.Add(carried);
            }

            // Nothing was edited — opening a project, looking at it and closing must not raise a dialog.
            if (changed.ChangedFiles.Count == 0)
                return;
            changed.SelectedFiles.AddRange(changed.ChangedFiles);
            if (!await windowManager.ShowDialog(changed))
                throw new OperationCanceledException();
            // Nothing waits after a No, so nothing can have been typed since.
            if (!changed.SaveChanges)
                return;
            foreach (var file in changed.ChangedFiles.Except(changed.SelectedFiles))
                if ((file.Form ?? file.Module ?? file.Carried ?? (object?)file.Project) is { } unsaved)
                    givenUp[unsaved] = AsItIs(unsaved);
            await SaveSelected(changed);
        }

        bool IsGivenUp(object unsaved) => givenUp.TryGetValue(unsaved, out var then) && then == AsItIs(unsaved);

        string AsItIs(object unsaved) => unsaved is ProjectDefinition project
            ? string.Join('|', project.Forms.Concat<object>(project.Modules).Select(MemberPath)) : StateOf(unsaved);
    }

    // The files a project carries keep an unsaved edit nowhere but in their editors, which close with the project (#8285).
    private IEnumerable<RelatedDocumentEditorViewModel> UnsavedCarried(ProjectDefinition project) =>
        documents?.OpenDocuments.OfType<RelatedDocumentEditorViewModel>()
            .Where(editor => editor.IsDirty && editor.RelatedDocument?.Owner == project).ToArray() ?? [];

    public async Task RemoveDocument(DocumentIdentity document)
    {
        if (!DocumentLookup.DocumentsOf(document.Project).Contains(document))
            return;
        if (!document.Project.Offers.ChangesMembership)
        {
            await windowManager.MessageBox(
                string.Format(localization.GetString("Str.ContributedProject.MembershipReadOnly"), document.Project.Name,
                    document.Project.ContributorTitle),
                icon: MessageBoxIcon.Information);
            return;
        }

        using var ending = await AskToEndProgram([document.Project]);
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());
        var changed = new SaveChangesViewModel();
        if (document.Form is { } form && IsDirty(form)) changed.Add(form);
        if (document.Module is { } module && IsDirty(module)) changed.Add(module);
        if (changed.ChangedFiles.Count > 0)
        {
            changed.SelectedFiles.AddRange(changed.ChangedFiles);
            if (!await windowManager.ShowDialog(changed))
                throw new OperationCanceledException();
            if (changed.SaveChanges && changed.SelectedFiles.Count > 0)
            {
                var saved = document.Form is { } toSave
                    ? await SaveForm(toSave, false)
                    : await SaveModule(document.Module!, false);
                if (!saved) return;
            }
        }

        // Its project stays, so nothing else ends the program.
        if (ProgramOf([document.Project]) is { } program)
            program.EndProject();
        TakeOut(document);
    }

    /// <inheritdoc/>
    public void TakeOut(DocumentIdentity document)
    {
        if (document.Form is { } removedForm)
        {
            eventBus.Publish(new FormUnloadedEvent(removedForm));
            document.Project.DeleteForm(removedForm);
        }
        else if (document.Module is { } removedModule)
        {
            eventBus.Publish(new ModuleUnloadedEvent(removedModule));
            document.Project.DeleteModule(removedModule);
        }
    }

    public async Task UnloadProject(ProjectDefinition project)
    {
        using var ending = await AskToEndProgram([project]);
        await AskAboutUnsaved(async () => [project = await ResolveProjectFileTab(project)]);
        projectManager.UnloadProject(project);
    }

    public async Task OpenProject()
    {
        if (OperatingSystem.IsBrowser())
        {
            await windowManager.MessageBox("Opening projects is not supported in browser.", icon: MessageBoxIcon.Information);
            throw new OperationCanceledException();
        }

        // Every registered type's files, each type with its own filter as well, and each as it was contributed: a whole file
        // name such as ".rdproj" is offered as that name, so the picker shows no Ledger.rdproj that the type would not read.
        // A type that reads its projects whole, VB6's, offers its groups and its projects apart, as the dialog always has
        // (#3411 slice 10b).
        var whole = contributed.Types.Where(type => type.Type.Format is not null).ToList();
        var types = contributed.Types.Where(type => type.Type.Format is null).ToList();
        static IReadOnlyList<string> Picked(ContributedProjectType type) => type.Type.FileNames;
        IEnumerable<FilePickerFileType> Apart(ContributedProjectType type) => type.Type.GroupFileNames.Count > 0
            ? [new(localization.GetString("Str.FilePicker.ProjectGroup")) { Patterns = type.Type.GroupFileNames }, new(localization.GetString("Str.FilePicker.Project")) { Patterns = Picked(type) }]
            : [new(type.Type.Title) { Patterns = Picked(type) }];
        var files = await windowManager.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = localization.GetString("Str.FilePicker.OpenProject"),
            FileTypeFilter =
            [
                new(localization.GetString("Str.FilePicker.ProjectFiles")) { Patterns = contributed.OpenablePatterns },
                .. whole.SelectMany(Apart),
                .. types.Select(type => new FilePickerFileType(type.Type.Title) { Patterns = Picked(type) }),
                new(localization.GetString("Str.FilePicker.AllFiles"))     { Patterns = ["*.*"] }
            ],
            AllowMultiple = false
        });

        if (files == null || files.Count != 1)
            throw new OperationCanceledException();

        using var reload = projectManager.BeginReload();

        // Archive projects coexist with the current workspace, as on the direct/recent open path.
        if (!ArchiveProjectService.Covers(files[0]))
            await UnloadAllProjects();

        await OpenProject(files[0]);
    }

    public async Task OpenProject(string projectPath)
    {
        if (archives is not null && ArchiveProjectService.Covers(projectPath))
        {
            try
            {
                await archives.Open(projectPath);
            }
            catch (OfficeProjectMissingException)
            {
                await windowManager.MessageBox(string.Format(localization.GetString("Str.Office.NoProject"), Path.GetFileName(projectPath)), icon: MessageBoxIcon.Information);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OfficeFileException)
            {
                Log.Error(ex, "Error opening archive project {ProjectPath}", projectPath);
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.Archive.OpenErrorFormat"), Path.GetFileName(projectPath), ex.Message),
                    icon: MessageBoxIcon.Error);
            }
            return;
        }
        if (contributed.FindGroup(projectPath) is { Type.Format: { } groupFormat })
        {
            await OpenGroupFromPath(projectPath, groupFormat);
            return;
        }
        await OpenProjectFile(projectPath);
    }

    // Every project file is read through here, whether Open Project, the recent list or a group names it, by the project type
    // that claims it: VB6's for a .vbp, as for any add-in's (#3411 slice 10b). A type with a format of its own reads the
    // project whole; any other reads it through its add-in. A file no loaded type reads, such as an add-in's whose add-in is
    // not loaded, is refused: read as another type's it would open as junk, and a later save would write over it.
    private async Task OpenProjectFile(string projectPath, ReadAhead? ahead = null)
    {
        if (contributed.Find(projectPath) is not { } type)
        {
            await windowManager.MessageBox(
                UnreadProjectMessage(projectPath),
                icon: MessageBoxIcon.Information);
            return;
        }
        if (type.Type.Format is { } own)
        {
            try
            {
                await LoadProjectFromDisk(projectPath, type, own, ahead);
            }
            catch (UnreadableProjectFileException unreadable)
            {
                await SayUnreadable(unreadable);
                throw new OperationCanceledException(unreadable.Message, unreadable);
            }
        }
        else
            await OpenContributed(type, projectPath);
    }

    private Task SayUnreadable(UnreadableProjectFileException unreadable)
    {
        Log.Warning("{Reason}", unreadable.Message);
        return windowManager.MessageBox(unreadable.MergeMarkLine is { } line
                ? string.Format(localization.GetString("Str.ProjectLoad.UnfinishedMerge"), unreadable.FileName, line)
                : string.Format(localization.GetString("Str.ProjectLoad.NoProject"), unreadable.FileName),
            icon: MessageBoxIcon.Warning);
    }

    private string UnreadProjectMessage(string path)
    {
        var types = contributed.Types;
        var missing = contributed.Reservations.FirstOrDefault(reservation => reservation.Covers(path)
            && (reservation.Owner == ArchiveProjectService.Reservation.Owner
                ? archives is null
                : !types.Any(type => type.AddinId == reservation.Owner)));
        if (missing is null && Vb6ProjectType.Members.Covers(path)
            && !types.Any(type => type.AddinId == Vb6ProjectType.Id))
            missing = Vb6ProjectType.Members;
        var file = Path.GetFileName(path);
        if (missing is not null)
            return string.Format(localization.GetString("Str.ContributedProject.ProviderNotLoaded"), file, missing.Title);

        var patterns = types.SelectMany(type => type.Type.FileNames.Concat(type.Type.GroupFileNames));
        if (archives is not null)
            patterns = patterns.Concat(ArchiveProjectService.Reservation.Patterns);
        var names = string.Join(", ", patterns.Select(pattern => pattern.StartsWith("*.", StringComparison.Ordinal) ? pattern[1..] : pattern));
        return names.Length == 0
            ? string.Format(localization.GetString("Str.ContributedProject.NoTypeLoaded"), file)
            : string.Format(localization.GetString("Str.ContributedProject.NoLoadedReader"), file, names);
    }

    // A project file an add-in reads: its content becomes a ProjectDefinition, loaded as a .vbp's is from there on, with
    // its membership the add-in's to change.
    private async Task OpenContributed(ContributedProjectType type, string projectPath)
    {
        Log.Information("ProjectService: Opening {ProjectPath} as {Type}, from {Origin}", projectPath, type.Type.Title, type.Origin);
        if (projectManager.LoadedProjects.Any(p => p.AbsolutePath != null && HexIDE.IO.HostFilePath.Equals(projectPath, p.AbsolutePath)))
        {
            await windowManager.MessageBox(string.Format(localization.GetString("Str.Project.AlreadyOpen"), Path.GetFileName(projectPath)), icon: MessageBoxIcon.Information);
            throw new OperationCanceledException();
        }

        // The bytes HexIDE saw before the add-in read the file, so a change made between the two is taken for one made outside.
        byte[]? projectFileBytes = null;
        if (type.Type.ProjectFile is not null)
        {
            try
            {
                projectFileBytes = await contributed!.ReadFile(projectPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning(ex, "Couldn't read {ProjectPath} for its baseline, so a save will ask before writing it", projectPath);
            }
        }

        var changes = new ContributedProjectChanges(this);
        var attached = false;
        AddinProjectContent content;
        ProjectDefinition project;
        IReadOnlyList<string> problems;
        IReadOnlyList<MissingControl> missingControls;
        try
        {
            try
            {
                // Called off if the type is taken out meanwhile, as when its add-in is unloaded.
                content = await type.Type.OpenAsync!(projectPath, changes, type.Withdrawn);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log.Error(ex, "{Origin} could not read {ProjectPath}", type.Origin, projectPath);
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.ContributedProject.OpenError"), Path.GetFileName(projectPath), type.Origin, ex.Message),
                    icon: MessageBoxIcon.Error);
                return;
            }

            (project, problems, missingControls) = await contributed!.BuildAsync(projectPath, content, type, HostAnsi,
                RecordRead, localization);
            if (projectFileBytes is not null)
                RecordRead(projectPath, projectFileBytes);
            projectManager.AddProject(project);
            EnsureGroupIfMultiple();
            recentProjects.Add(projectPath);
            await sidecar.LoadAsync(project);
            SnapshotRenderBaselines(project);
            changes.Attach(project);
            attached = true;
        }
        finally
        {
            // An open that failed tells the add-in so, and nothing it reports is kept for a project that never was.
            if (!attached)
                changes.Close();
        }

        // The box can leave some out, and says that the log has them all.
        if (problems.Count > 0)
            Log.Warning("{ProjectPath} was opened with problems: {Problems}", projectPath, problems);
        if (ProjectLoadReport.Text(localization, problems, missingControls) is { } report)
            await windowManager.MessageBox(report, icon: ReportIcon(problems));

        eventBus.Publish(new ProjectOpenedEvent(project));
    }

    // What an add-in reports about a project it opened, applied on the UI thread through the same membership changes a
    // .vbp's go through, so every view of the project follows. Each is applied once the one reported before it is, as an
    // add awaits its file and a remove of the same member must find it added. Reports before the project exists wait for
    // it; those after it closed, or after its open failed, are dropped.
    private sealed class ContributedProjectChanges(ProjectService owner) : IAddinProjectChanges
    {
        private readonly List<Func<ProjectDefinition, Task>> _early = [];
        private readonly CancellationTokenSource _closed = new();
        private ProjectDefinition? _project;
        private Task _applied = Task.CompletedTask;

        public CancellationToken Closed => _closed.Token;

        public void Attach(ProjectDefinition project)
        {
            _project = project;
            owner.projectManager.ProjectUnloaded += OnUnloaded;
            foreach (var change in _early) Enqueue(change);
            _early.Clear();
        }

        // On the UI thread, as every report is handled. The add-in's callbacks on Closed run off it, so one that throws
        // can't stop the unload, or the exit, that closed the project; it is logged.
        public void Close()
        {
            if (_closed.IsCancellationRequested) return;
            owner.projectManager.ProjectUnloaded -= OnUnloaded;
            _early.Clear();
            _ = _closed.CancelAsync().ContinueWith(
                cancelled => Log.Warning(cancelled.Exception, "An add-in's handler of a closed project failed"),
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }

        private void OnUnloaded(ProjectDefinition project)
        {
            if (project == _project) Close();
        }

        public void MemberAdded(AddinProjectMember member) => Post(project => owner.AddContributedMember(project, member));

        public void MemberRemoved(string path) => Post(project => owner.RemoveContributedMember(project, path));

        public void MemberMoved(string oldPath, string newPath) => Post(project =>
        {
            owner.MoveContributedMember(project, oldPath, newPath);
            return Task.CompletedTask;
        });

        public void ReferencesChanged(IReadOnlyList<AddinProjectReference> references)
        {
            var copy = references.ToArray();
            Post(project =>
            {
                project.ReferencesRead = true;
                project.SetReferences(copy.Select(ContributedProjects.ToVbReference));
                return Task.CompletedTask;
            });
        }

        private void Post(Func<ProjectDefinition, Task> change) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_closed.IsCancellationRequested) return;
            if (_project is null) _early.Add(change);
            else Enqueue(change);
        });

        private void Enqueue(Func<ProjectDefinition, Task> change)
        {
            var previous = _applied;
            _applied = After(previous);

            async Task After(Task before)
            {
                await before;
                await Apply(change);
            }
        }

        // Never throws, so a change that fails leaves the next one to be applied.
        private async Task Apply(Func<ProjectDefinition, Task> change)
        {
            if (_closed.IsCancellationRequested || _project is not { } project || !owner.projectManager.LoadedProjects.Contains(project))
                return;
            try
            {
                await change(project);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "A change {Origin} reported to {Project} could not be applied", project.ContributedBy, project.Name);
            }
        }
    }

    private async Task AddContributedMember(ProjectDefinition project, AddinProjectMember member)
    {
        object? added;
        try
        {
            added = await contributed!.AddMemberAsync(project, member, HostAnsi, RecordRead, localization);
        }
        catch (ContributedProjects.MemberLeftOutException ex)
        {
            // The add-in lists it, so one left out for where it leads is evidence a language server waits on (#7484).
            if (ex is not ContributedProjects.MemberNameTakenException)
                project.RecordRefusedMember(member.Path, member.Path);
            await windowManager.MessageBox(ex.Message, icon: MessageBoxIcon.Warning);
            return;
        }
        // Only a member this added: one the project had already keeps its baseline, and with it any unsaved edits.
        if (added is ModuleDefinition module)
            SnapshotRenderBaseline(module);
        else if (added is FormDefinition form)
            SnapshotRenderBaseline(form);
    }

    private async Task RemoveContributedMember(ProjectDefinition project, string path)
    {
        switch (ContributedProjects.MemberAt(project, path))
        {
            case ModuleDefinition module:
                // Unloaded as Remove unloads a .vbp's module: its window closes and the language server lets it go.
                if (!await KeepEditsOfRemoved(module))
                    break;
                eventBus.Publish(new ModuleUnloadedEvent(module));
                project.DeleteModule(module);
                break;
            case FormDefinition form:
                if (!await KeepEditsOfRemoved(form))
                    break;
                eventBus.Publish(new FormUnloadedEvent(form));
                project.DeleteForm(form);
                break;
            case RelatedDocumentDefinition document:
                project.DeleteRelatedDocument(document);
                break;
        }
    }

    // A removed member's program has taken it out already, so the one question left is whether edits not yet saved are kept. False
    // where they should be and weren't: the member then stays, since nothing else has them. A render that's refused throws, with the
    // user told, and ends the removal the same way.
    private async Task<bool> KeepEditsOfRemoved(object member)
    {
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());
        if (!MemberDirty(member)
            || await windowManager.MessageBox(
                string.Format(localization.GetString("Str.ContributedProject.RemovedWithChanges"), MemberName(member), MemberProject(member).Name),
                buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Question) != MessageBoxResult.Yes)
            return true;
        return member is FormDefinition form ? await SaveForm(form, saveAs: false) : await SaveModule((ModuleDefinition)member, saveAs: false);
    }

    private void MoveContributedMember(ProjectDefinition project, string oldPath, string newPath)
    {
        if (ContributedProjects.IsTheProjectFile(project, newPath))
        {
            Log.Warning("{Origin} reported a member of {Project} moved to its own project file, {Path}, which was ignored",
                project.ContributorTitle, project.Name, newPath);
            return;
        }
        // Where it moved to is read and written from then on, so it's judged as a new member's path is (#5959).
        if (!ContributedProjects.MayOpen(project, newPath))
        {
            Log.Warning("{Origin} reported a member of {Project} moved to {Path}, which names another computer, a device or a "
                        + "file stream, so the move was ignored", project.ContributorTitle, project.Name, newPath);
            return;
        }
        switch (ContributedProjects.MemberAt(project, oldPath))
        {
            case ModuleDefinition { AbsolutePath: { } from } module:
                // Its file moved with the code in it as it was, so what HexIDE last read and wrote there moves too: edits
                // not yet saved stay unsaved, and the file isn't taken for one changed outside HexIDE.
                MoveBaselines(from, newPath);
                if (DesignerPartOf(module) is { } designerPart)
                {
                    MoveCompanionBaselines(project, from, newPath);
                    designerPart.AbsolutePath = newPath;
                }
                module.AbsolutePath = newPath;
                eventBus.Publish(new ModuleMovedEvent(module));
                break;
            case FormDefinition { AbsolutePath: { } from } form:
                MoveBaselines(from, newPath);
                MoveCompanionBaselines(project, from, newPath);
                form.AbsolutePath = newPath;
                eventBus.Publish(new FormMovedEvent(form));
                break;
            case RelatedDocumentDefinition document:
                document.AbsolutePath = newPath;
                document.Name = Path.GetFileName(newPath);
                break;
        }
    }

    private void MoveCompanionBaselines(ProjectDefinition project, string from, string to)
    {
        if (project.FormFormat?.CompanionPath(from) is { } companionFrom && project.FormFormat.CompanionPath(to) is { } companionTo)
            MoveBaselines(companionFrom, companionTo);
    }

    private void MoveBaselines(string from, string to)
    {
        // Code saved under a new name is still the code that came with the old one's mark, for this session (#1121).
        trust?.Moved(from, to);
        if (renderBaselines.Remove(from, out var rendered))
            renderBaselines[to] = rendered;
        if (baselineStore.TryGet(from) is { } onDisk)
        {
            baselineStore.Remove(from);
            baselineStore.Record(to, onDisk);
        }
    }

    /// <summary>Called with each project a group opens, just before it is opened; for tests (#5920).</summary>
    internal Action<string>? OpeningGroupProject { get; set; }

    /// <summary>Whether a project a group names may be opened: <see cref="ProjectPathReach.MayOpen"/> (#5920).</summary>
    internal static bool MayOpenFromGroup(string written, string resolved, string groupDir) =>
        ProjectPathReach.MayOpen(written, resolved, groupDir);

    private async Task OpenGroupFromPath(string groupPath, IProjectFileFormat groupFormat)
    {
        Log.Information("ProjectService: Opening group {GroupPath}", groupPath);
        var groupDir = Path.GetDirectoryName(groupPath)!;
        var groupName = Path.GetFileNameWithoutExtension(groupPath);

        var (groupText, groupBytes, groupEncoding, groupByteForByte) = await ReadSourceAsync(groupPath);
        if (groupByteForByte)
            await windowManager.MessageBox(ReadByteForByteMessage(Path.GetFileName(groupPath)), icon: MessageBoxIcon.Warning);
        var serializedGroup = groupFormat.ReadGroup(groupText);

        // A downloaded group chooses these paths, and Path.Combine takes a rooted one as it is: Project=\\host\share\x.vbp
        // had Windows connect to that host, offering the user's credentials, as the group opened (#5920). So each is
        // judged before anything touches it. A refused project's line is kept, so a save leaves the group's file naming it.
        var refused = new List<string>();
        var refusedWhere = new List<string>();
        // The same goes for one whose file can't be read as a project, which said so itself (#8508).
        var unreadable = new List<string>();
        foreach (var relPath in serializedGroup.ProjectRelativePaths)
        {
            // By text alone until it is judged: GetFullPath expanding a short name would go through any link on the way to
            // a network host (#6115). Once passed, it may, and the project opens under the same path as before.
            var absPath = LocalPath.FullPath(Path.Combine(groupDir, ToLocalRelativePath(relPath)));
            if (!MayOpenFromGroup(relPath, absPath, groupDir))
            {
                Log.Warning("ProjectService: refused group project {Path} in {GroupPath}", relPath, groupPath);
                refused.Add(relPath);
                refusedWhere.Add(RefusedPath.Of(relPath, absPath).Where);
                continue;
            }
            absPath = Path.GetFullPath(absPath);
            OpeningGroupProject?.Invoke(absPath);
            Listed(absPath, groupPath);
            try
            {
                await OpenProjectFile(absPath);
            }
            catch (OperationCanceledException e) when (e.InnerException is UnreadableProjectFileException)
            {
                unreadable.Add(relPath);
            }
        }
        if (refused.Count > 0)
            await windowManager.MessageBox(
                string.Format(localization.GetString("Str.Dialog.ProjectGroup.ProjectsRefused"),
                    string.Join(Environment.NewLine, refused.Select(path => "  • " + path))),
                icon: MessageBoxIcon.Warning);

        if (serializedGroup.StartupProjectRelativePath != null)
        {
            // Judged as each listed project is, before anything expands it (#6115). One that is refused names no project.
            var startupRel = serializedGroup.StartupProjectRelativePath;
            var startupFull = LocalPath.FullPath(Path.Combine(groupDir, ToLocalRelativePath(startupRel)));
            var startupAbs = MayOpenFromGroup(startupRel, startupFull, groupDir) ? Path.GetFullPath(startupFull) : null;
            projectManager.StartupProject = startupAbs is null ? null : projectManager.LoadedProjects
                .FirstOrDefault(p => string.Equals(
                    p.AbsolutePath, startupAbs, StringComparison.OrdinalIgnoreCase));
        }

        var group = new ProjectGroupDefinition(groupName) { AbsolutePath = groupPath, TextEncoding = groupEncoding };
        group.UnknownLines.AddRange(serializedGroup.UnknownLines);
        for (var i = 0; i < refused.Count; i++)
            group.RecordRefusedProject(refused[i], refusedWhere[i]);
        // In VB6's own words, which only a .vbg has: another format's group file gets no line it didn't write.
        if (Path.GetExtension(groupPath).Equals(".vbg", StringComparison.OrdinalIgnoreCase))
            group.UnknownLines.AddRange(refused.Concat(unreadable).Select(path =>
                (path.Equals(serializedGroup.StartupProjectRelativePath, StringComparison.OrdinalIgnoreCase)
                    ? "StartupProject=" : "Project=") + path));
        projectManager.CurrentGroup = group;
        RememberGroup(group, groupPath, groupBytes);
        recentProjects.Add(groupPath);
    }

    // VB6 stores project-relative paths with Windows separators (e.g. Form=Forms\Main.frm). On non-Windows
    // a backslash is a literal filename char, so a multi-folder project would resolve to a bogus path and
    // silently drop the file. Normalize to the platform separator for FILESYSTEM resolution only — the raw
    // value is still preserved verbatim on save (VB6 .vbp fidelity) and in the missing-file line.
    //
    // Delegates rather than repeating the rule. This used to be its own copy, and the serialization layer
    // grew a second, narrower answer to the same question — which is how ProjectDeserializer came to call
    // System.IO.Path.GetFileName on a raw RelatedDoc= value and name a document after its directory on
    // Linux. One rule, one place.
    internal static string ToLocalRelativePath(string relativePath) =>
        Vb6ProjectPaths.ToHostPath(relativePath);

    // A project as it was read, before it's opened, with each file as it was then.
    private sealed record ReadAhead(ProjectFileRead Result, DeserializeErrorSink Problems, IReadOnlyList<(string Path, byte[] Bytes)> Files);

    private async Task<ReadAhead> ReadAheadAsync(IProjectFileFormat format, string path)
    {
        var problems = new DeserializeErrorSink(localization);
        var files = new List<(string, byte[])>();
        var result = await format.ReadProjectAsync(path, HostAnsi, (file, bytes) => files.Add((file, bytes)), problems);
        return new(result, problems, files);
    }

    // Nothing is awaited before the project is in the workspace where it has been read already. Whoever closed it for that has
    // relied on it: no key and no save finds the project missing (#8586).
    private async Task LoadProjectFromDisk(string projectPath, ContributedProjectType type, IProjectFileFormat own, ReadAhead? ahead)
    {
        Log.Information("ProjectService: Opening project {ProjectPath}", projectPath);
        if (projectManager.LoadedProjects.Any(p => p.AbsolutePath != null && HexIDE.IO.HostFilePath.Equals(projectPath, p.AbsolutePath)))
        {
            await windowManager.MessageBox(string.Format(localization.GetString("Str.Project.AlreadyOpen"), Path.GetFileName(projectPath)), icon: MessageBoxIcon.Information);
            throw new OperationCanceledException();
        }
        // The load itself is shared with the Standalone host a made program runs in (#1062). What the IDE adds is its own
        // record of what it read, which the save-changes prompt and the file watcher compare against.
        ahead ??= await ReadAheadAsync(own, projectPath);
        var errorSink = ahead.Problems;
        foreach (var (file, bytes) in ahead.Files)
            RecordRead(file, bytes);
        var (project, skippedDocuments, readByteForByteList, projectFileBytes) = ahead.Result;
        // The project file too, as a save records it: crash recovery matches a moved project by it (#499).
        RecordRead(projectPath, projectFileBytes);
        var readByteForByte = readByteForByteList.ToList();

        Adopt(project, type, own);
        projectManager.AddProject(project);
        EnsureGroupIfMultiple();
        recentProjects.Add(projectPath);
        await sidecar.LoadAsync(project);

        // Establish the "nothing edited yet" point for the save-changes prompt.
        SnapshotRenderBaselines(project);
        // After the baselines, so that a form whose VB_Name is made to agree comes up edited: its file still disagrees.
        var conflictingNames = ReconcileDesignerNames(project);

        var say = NoticesFor(projectPath);
        if (skippedDocuments.Count > 0)
        {
            var files = string.Join("\n", skippedDocuments.Select(p => $"  • {p}"));
            await say(string.Format(localization.GetString("Str.ProjectLoad.ActiveXDocuments"), files));
        }

        if (ProjectLoadReport.Text(localization, [.. errorSink.Kept, .. errorSink.Errors], errorSink.MissingControls,
                // A project of another type, which an add-in opened, is none VB6 can build.
                type.AddinId == Vb6ProjectType.Id ? localization.GetString("Str.ProjectLoad.StillBuilds") : null) is { } report)
            await say(report, ReportIcon([.. errorSink.Kept, .. errorSink.Errors]));

        await ReportReadByteForByte(readByteForByte, say);
        if (conflictingNames.Count > 0)
            await say(string.Join("\n\n", conflictingNames));

        eventBus.Publish(new ProjectOpenedEvent(project));
    }

    /// <summary>
    /// Makes the <c>Attribute VB_Name</c> of each form, UserControl and PropertyPage agree with its <c>Begin</c> line
    /// where the two differ, even in case alone, and returns a notice for each, in VB6's words (#1407, #1411).
    /// </summary>
    /// <remarks>
    /// VB6 names each of these by its <c>Begin</c> line, as the loader now does too. It says so as the project opens, and
    /// its next save writes <c>VB_Name</c> to match (measured for a form and a UserControl: the oracle's "A form whose two
    /// names disagree"). The rewrite is to the model, which no code window shows yet, so the document comes up edited,
    /// and the next save writes it. A UserControl's or PropertyPage's attribute run is in its module's code, which is
    /// what its save writes.
    /// </remarks>
    private List<string> ReconcileDesignerNames(ProjectDefinition project)
    {
        var notices = new List<string>();
        var writer = RegionWriterOf(project);
        foreach (var form in project.Forms)
            if (Reconcile(form.Name, form.Code, form.UpdateCode, form.AbsolutePath))
                RememberAsOpened(form, form.AbsolutePath, path => RenderForm(form, path));
        foreach (var module in project.Modules)
            if (module.Kind is ModuleKind.UserControl or ModuleKind.PropertyPage && module.FormPart is not null)
                if (Reconcile(module.Name, module.Code, module.UpdateCode, module.AbsolutePath))
                    RememberAsOpened(module, module.AbsolutePath, path => RenderModule(module, path));
        return notices;

        bool Reconcile(string name, string code, Action<string> update, string? path)
        {
            if (name.Length == 0 || writer?.NameRewrite(code, 0, name) is not { } change)
                return false;
            update(TextChanges.Apply(code, [change]));
            notices.Add(string.Format(localization.GetString("Str.Dialog.ConflictingNames"), path ?? name, name));
            return true;
        }
    }

    internal class DeserializeErrorSink(ILocalizationService localization) : IDeserializeErrorSink
    {
        private readonly List<string> errors = new();
        private readonly List<MissingControl> missingControls = new();

        public void LogError(string error)
        {
            Log.Warning("[Deserialize] {Error}", error);
            errors.Add(error);
        }

        public void LogError(string key, string fallback, params object[] arguments)
        {
            var error = string.Format(localization.GetString(key), arguments);
            // Not something that couldn't be read: the control's lines were, and its file keeps them (#8706).
            if (key == "Str.ProjectLoad.UnknownControl" && arguments is [string type, string name, string document])
            {
                Log.Information("[Deserialize] {Document}: {Error}", document, error);
                missingControls.Add(new(document, name, type));
                return;
            }
            if (key is "Str.ProjectLoad.MemberNotFound" or "Str.ProjectLoad.ModuleFailed" or "Str.ProjectLoad.FormFailedWithReason"
                && arguments is [string file, ..])
                notRead.Add(file);
            LogError(error);
        }

        public void LogKept(string key, string fallback, params object[] arguments)
        {
            var kept = string.Format(localization.GetString(key), arguments);
            Log.Warning("[Deserialize] {Kept}", kept);
            this.kept.Add(kept);
        }

        private readonly List<string> kept = new();
        private readonly List<string> notRead = new();

        /// <summary>The forms and modules, by the file the project names, that weren't there or couldn't be read. One can be back at once.</summary>
        public IReadOnlyList<string> NotRead => notRead;

        /// <summary>What couldn't be read, or not as its file has it.</summary>
        public IReadOnlyList<string> Errors => errors;

        /// <summary>The controls HexIDE doesn't have, which their files keep as they were.</summary>
        public IReadOnlyList<MissingControl> MissingControls => missingControls;

        /// <summary>What couldn't be read and is kept: worth saying, and no reason to refuse the file.</summary>
        public IReadOnlyList<string> Kept => kept;
    }

    private static MessageBoxIcon ReportIcon(IReadOnlyList<string> unread) =>
        unread.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information;

    /// <summary>
    /// Names refused during the current save, so a batch reports once rather than per file.
    ///
    /// Names rather than forms: a UserControl is refused as a <see cref="ModuleDefinition"/>, which is not a
    /// <see cref="FormDefinition"/>, and both belong in the same report.
    /// </summary>
    private readonly List<string> refusedThisSave = new();

    /// <summary>
    /// Those of <see cref="refusedThisSave"/> an add-in read and can't write, with what the add-in said where it said
    /// anything. The reason is a different one: VB6 and its files have nothing to do with why they aren't written.
    /// </summary>
    private readonly Dictionary<string, string?> refusedAsReadByAddin = new();
    private readonly Dictionary<string, string> refusedDesignerModules = new();

    /// <summary>Those that couldn't be written out when they had just been read, with what was thrown then: there's no other word on why (#9238).</summary>
    private readonly Dictionary<string, string> refusedWithReason = new();

    /// <summary>
    /// Bank a refusal for the current save. Only ever called by an entry point that is followed by a drain
    /// — never by the write helpers themselves, or a path with no drain of its own would leave the entry
    /// sitting there to surface during the next unrelated save, naming a file that was not in that batch.
    /// </summary>
    private void RecordRefusal(string name)
    {
        if (!refusedThisSave.Contains(name))
            refusedThisSave.Add(name);
    }

    /// <summary>
    /// Save one form on its own. A refusal is reported at the moment it happens, where a batch reports
    /// every refusal in one dialog.
    /// </summary>
    /// <param name="interactive">
    /// False for an automation caller: no refusal is shown as a dialog, an unfaithful refusal comes back as
    /// <see langword="false"/>, and an encoding refusal as the <see cref="SourceEncodingRefusal"/>, which
    /// names the character. A dialog would hold the caller's reply until a person dismissed it. The picker
    /// is not suppressed for pathless documents or Save As. Existing scratch files are persisted in place;
    /// see <see cref="ScriptedFileDialogs.WouldShowPicker"/>.
    /// </param>
    public async Task<bool> SaveForm(FormDefinition form, bool saveAs, bool interactive = true, SaveRewriteReport? rewrites = null)
    {
        try
        {
            // Returned so a non-interactive caller can tell a refusal from a save. The MCP write tools reported
            // success unconditionally, which told an agent a file had been written when it had not — and an
            // agent, unlike a developer, has no dialog to read and will build on the answer.
            return (await WithSaveRefusals(() => SaveFiles([(form, saveAs)], ownCommand: true, rewrites: rewrites, userSave: interactive, interactive: interactive), interactive)).Count > 0;
        }
        finally
        {
            // Without this a lone refusal did not merely go unreported: the entry SURVIVED in refusedThisSave
            // and surfaced during the next unrelated Save Project, naming a file that was not in that batch.
            await ReportRefusedSaves(interactive);
        }
    }

    /// <summary>
    /// Runs a save, and reports a refusal that ends it before anything is written: to a person as a warning, to
    /// an automation caller only by the exception, which is rethrown either way. Two kinds end one: a character
    /// the code page cannot hold (<see cref="SourceEncodingRefusal"/>), and a project file that would leave out a
    /// member with no file (<see cref="UnsavedMemberRefusal"/>). Any other failure is reported too, a write the system refuses
    /// or a fault of the IDE's own, though it can come after other files were written.
    /// </summary>
    /// <param name="refusing">Told why instead of a failure's message, by a caller that reports one itself.</param>
    /// <remarks>
    /// Wrapped around each operation once, at its entry point, rather than around each file it writes. An
    /// operation checks every file before writing any, so one refusal ends it; and by the time the warning
    /// shows, everything the operation moved in the model has been put back.
    /// Rethrown rather than turned into false: a close-time save that carried on would unload the project and
    /// discard the edit the developer had just asked to keep.
    /// </remarks>
    private async Task<T> WithSaveRefusals<T>(Func<Task<T>> operation, bool interactive = true,
        Action<string, bool>? refusing = null)
    {
        savesUnderWay++;
        try
        {
            return await operation();
        }
        // The words of these say that nothing was written, which isn't so once a save has written its first files (#8945). Saving the
        // rest again brings those words, with the reason, and then they're true.
        catch (Exception refusal) when (refusal.Data[SavedSoFar] is string && refusal is SourceEncodingRefusal or RenderRefusal
            or MemberOverProjectFileRefusal or MemberOverAnotherRefusal or OuterLineResizeRefusal or QuotedTextRefusal or ProjectGroupKindRefusal)
        {
            var what = refusal.Data[SavedSoFar] + "\n\n" + refusal switch
            {
                SourceEncodingRefusal encoding => encoding.Document,
                RenderRefusal render => render.Document + (render.AddinWords is { Length: > 0 } words ? "\n" + words : ""),
                MemberOverProjectFileRefusal member => member.Member,
                MemberOverAnotherRefusal member => member.Member,
                OuterLineResizeRefusal resize => resize.Forms,
                QuotedTextRefusal quoted => quoted.Places,
                ProjectGroupKindRefusal kind => kind.Group,
                _ => "",
            };
            // Not the refusal itself, as its message quotes a line of the source.
            Log.Warning("Not everything was saved: {Reason}", what);
            refusing?.Invoke($"not everything was written. {what}", interactive);
            if (interactive)
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.Dialog.Save.WriteFailed"), what),
                    HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            throw;
        }
        catch (SharedFileSaveRefusal refusal)
        {
            Log.Warning("Not saving: {Reason}", refusal.Message);
            refusing?.Invoke(refusal.Message, interactive);
            throw;
        }
        catch (OutsideSaveRefusal refusal)
        {
            Log.Warning("Not saving: {Reason}", refusal.Message);
            refusing?.Invoke(refusal.Message, interactive);
            throw;
        }
        catch (ProjectGroupKindRefusal refusal)
        {
            Log.Warning("Cannot save group {Group}: VB6 would open {Members} as code modules", refusal.Group, refusal.Members);
            refusing?.Invoke(refusal.Message, interactive);
            if (interactive)
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.Dialog.ProjectGroup.OtherKindRefused"),
                        refusal.Group, string.Join(", ", refusal.Members)),
                    HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            throw;
        }
        catch (SourceEncodingRefusal refusal)
        {
            Log.Warning("Cannot save {Document} in code page {CodePage}: it holds {CodePoint}",
                refusal.Document, refusal.CodePage, refusal.CodePoint);
            refusing?.Invoke($"{refusal.Document} holds {refusal.CodePoint}, which code page {refusal.CodePage} can't "
                             + "hold, so nothing was written", interactive);
            // Says that nothing was written, rather than that one document was not: the operation checked every
            // file before writing any. The line is quoted because the character may not be in anything the
            // person just edited: a form is written whole, and a project file names its members by file.
            if (interactive)
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.Dialog.SourceEncoding.NothingWritten"),
                        refusal.Document, refusal.CodePage, refusal.Character, refusal.CodePoint,
                        refusal.Line.Length > 0 ? refusal.Line : refusal.Character),
                    HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            throw;
        }
        catch (RenderRefusal refusal)
        {
            Log.Warning("Not saving: {Addin} didn't render {Document}, as {Reason}", refusal.Addin, refusal.Document, refusal.Reason);
            refusing?.Invoke($"{refusal.Addin} couldn't render {refusal.Document}, so nothing was written", interactive);
            // What the add-in said is shown as it said it, below a sentence of the IDE's own.
            if (interactive)
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.ContributedProject.RenderRefused"), refusal.Document, refusal.Addin)
                    + (refusal.AddinWords is { Length: > 0 } words ? "\n\n" + words : ""),
                    HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            throw;
        }
        catch (MarkSaveRefusal refusal)
        {
            Log.Warning("Not saving {Path}: its download mark couldn't be kept on it, as {Reason}", refusal.Path, refusal.Reason);
            refusing?.Invoke(refusal.Message, interactive);
            // The document stays as it was, unsaved, so nothing is lost; Save As elsewhere is the way on.
            if (interactive)
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.Dialog.Save.MarkRefused"), System.IO.Path.GetFileName(refusal.Path),
                        refusal.Reason),
                    HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            throw;
        }
        catch (MemberOverProjectFileRefusal refusal)
        {
            Log.Warning("Not saving: {Member} would be written over its project's own file, {File}", refusal.Member, refusal.ProjectFile);
            refusing?.Invoke(refusal.Message, interactive);
            if (interactive)
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.ContributedProject.MemberOverProjectFile"), refusal.Member, refusal.ProjectFile),
                    HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            throw;
        }
        catch (MemberOverAnotherRefusal refusal)
        {
            Log.Warning("Not saving: {Member} would be written over {File}, the file of {Other}", refusal.Member, refusal.File, refusal.Other);
            refusing?.Invoke(refusal.Message, interactive);
            if (interactive)
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.Dialog.Save.OverAnotherMember"), refusal.Member, refusal.File, refusal.Other),
                    HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            throw;
        }
        catch (ProjectsOnOneFileRefusal refusal)
        {
            Log.Warning("Not saving: {First} and {Second} would both be written to {File}", refusal.First, refusal.Second, refusal.File);
            refusing?.Invoke(refusal.Message, interactive);
            if (interactive)
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.Dialog.Save.ProjectsOnOneFile"), refusal.First, refusal.Second, refusal.File),
                    HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            throw;
        }
        catch (OuterLineResizeRefusal refusal)
        {
            Log.Warning("Not saving: {Reason}", refusal.Message);
            refusing?.Invoke(refusal.Message, interactive);
            if (interactive)
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.Dialog.Save.OuterLineResizeRefused"), refusal.Forms),
                    HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            throw;
        }
        catch (QuotedTextRefusal refusal)
        {
            Log.Warning("Not saving: {Reason}", refusal.Message);
            refusing?.Invoke(refusal.Message, interactive);
            if (interactive)
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.Dialog.Save.QuotedTextRefused"), refusal.Places),
                    HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            throw;
        }
        catch (UnsavedMemberRefusal refusal)
        {
            Log.Warning("Not saving {Project}: its project file would leave out {Members}, which have no file",
                refusal.Project, refusal.Members);
            refusing?.Invoke($"{refusal.Project}'s project file would leave out {string.Join(", ", refusal.Members)}, "
                             + (refusal.Data[SavedSoFar] is string written ? $"which have no file, so it wasn't written. {written}"
                                 : "which have no file, so nothing was written"), interactive);
            if (interactive)
                await windowManager.MessageBox(
                    // A shared file that's declined in a later round brings this one, so it has words of its own for that (#8945).
                    (refusal.Data[SavedSoFar] is string saved ? saved + "\n\n" : "")
                    + string.Format(localization.GetString(refusal.Data.Contains(SavedSoFar)
                            ? "Str.Dialog.UnsavedMembers.ProjectFileLeft" : "Str.Dialog.UnsavedMembers.NothingWritten"),
                        refusal.Project, string.Join("\n", refusal.Members.Select(m => $"  • {m}"))),
                    HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            throw;
        }
        // A read-only file, one another program holds open, a folder without write rights, a full disk (#8465). It doesn't
        // say that nothing was written: an operation on several files may have written the first. A caller with a report of
        // its own (a Make, a VB6 build) has always said a failed write there, so it isn't said twice.
        // And any fault of the IDE's own: a form with a property its writer couldn't write made Save do nothing at all (#8541).
        catch (Exception failure) when (failure is not OperationCanceledException
                                        && refusing is null && !failure.Data.Contains(FailureSaid))
        {
            var words = FailedWriteWords(failure);
            // Last in the box, as what comes before it also offers Save As, which doesn't help here.
            var companion = failure.Data[CompanionLeft] is string left
                ? "\n\n" + string.Format(localization.GetString("Str.Dialog.Save.CompanionNotPutBack"), left) : "";
            Log.Warning(failure, "Not everything was saved: {Reason}", words + companion);
            if (interactive)
            {
                // One save can run inside another, as a project file's tab saves the members it is about to reload.
                Note(failure, FailureSaid, true);
                await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.Dialog.Save.WriteFailed"), words) + companion,
                    HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
            }
            throw;
        }
        finally
        {
            savesUnderWay--;
        }
    }

    private const string FailedFile = "HexIDE.FailedFile";
    private const string FailureSaid = "HexIDE.FailureSaid";
    private const string SavedSoFar = "HexIDE.SavedSoFar";
    private const string CompanionLeft = "HexIDE.CompanionLeft";

    /// <summary>
    /// Runs one file's render, write or delete, and has a failure carry the file's path, the innermost one where they nest.
    /// Its own words often don't name it: replacing a read-only file fails with "Access to the path is denied." and no more.
    /// Its type and its words stay as they were, so whoever else catches it sees what it always saw.
    /// </summary>
    private static void NamingTheFile(string path, Action write)
    {
        try
        {
            write();
        }
        catch (Exception failure) when (!failure.Data.Contains(FailedFile))
        {
            Note(failure, FailedFile, path);
            throw;
        }
    }

    // The runtime's own ready-made exceptions, such as the one for no memory, take no notes.
    private static void Note(Exception failure, string key, object value)
    {
        if (!failure.Data.IsReadOnly)
            failure.Data[key] = value;
    }

    /// <summary>What stopped a save, in the failure's own words, below the file's path where they don't give it.</summary>
    private static string FailedWriteWords(Exception failure)
    {
        // The temporary file beside it is no name a person knows.
        var words = TemporaryName().Replace(failure.Message, "");
        return failure.Data[FailedFile] is string path && !words.Contains(path, StringComparison.OrdinalIgnoreCase)
            ? path + "\n" + words
            : words;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\.[0-9a-f]{32}\.tmp")]
    private static partial System.Text.RegularExpressions.Regex TemporaryName();

    /// <inheritdoc cref="WithSaveRefusals{T}"/>
    private Task WithSaveRefusals(Func<Task> operation, bool interactive = true, Action<string, bool>? refusing = null) =>
        WithSaveRefusals(async () =>
        {
            await operation();
            return true;
        }, interactive, refusing);

    // ── Saving: every file chosen and checked before any is written ─────────────────────────────────

    /// <summary>One file an operation writes, and where.</summary>
    /// <param name="Chosen">The developer picked <paramref name="Path"/> during this operation.</param>
    private readonly record struct Destination(object Document, string Path, bool Chosen = false);

    /// <summary>
    /// Saves forms, modules, projects and the group as one operation, in the order given. Every destination
    /// is chosen, and every file checked against its code page, before the first is written. So a refusal,
    /// or a picker dismissed part-way, leaves every file as it was.
    /// </summary>
    /// <param name="ownCommand">
    /// The one document in <paramref name="files"/> is written by its own Save or Save As command
    /// (<see cref="SaveForm"/>, <see cref="SaveModule"/>), not as a member of a project's or the group's save. Such
    /// a write rewrites the document's attribute qualifiers whether or not it has unsaved changes, as VB6's does;
    /// see <see cref="RewrittenQualifiers"/>.
    /// </param>
    /// <param name="userSave">False for internal persistence: an existing scratch path remains its destination.</param>
    /// <returns>What was written. A document HexIDE cannot reproduce is left out, and banked for the
    /// caller's <see cref="ReportRefusedSaves"/>.</returns>
    /// <remarks>
    /// The check and the write agree for four reasons, and each must keep holding:
    /// <list type="bullet">
    /// <item>both render through the same helper per kind (<see cref="RenderForm"/>, <see cref="RenderModule"/>,
    /// the project and group serializers);</item>
    /// <item>editor buffers are flushed into the model once, here, and not again by a writer;</item>
    /// <item>which documents may be written is decided again after the last picker. A picker is an await, and
    /// the file watcher reloads a document changed on disk while one is open, so a document that passed the
    /// faithful-save gate before a later picker may no longer pass it;</item>
    /// <item>nothing awaits from that decision to the last write, so the model cannot change in between. Another program
    /// can change a file in between, though: each is looked at again as it's replaced, and at one that changed the save
    /// stops, and asks and decides again for the rest (#8945).</item>
    /// </list>
    /// If one stops holding, each writer's own encode still refuses, but files written before it stay written.
    /// </remarks>
    private async Task<IReadOnlyList<Destination>> SaveFiles(
        IReadOnlyList<(object Document, bool SaveAs)> files, bool announceSave = true, bool ownCommand = false, SaveRewriteReport? rewrites = null, bool userSave = true, bool interactive = true,
        bool writeUnchangedMembers = false, IReadOnlyCollection<object>? evenUnchanged = null)
    {
        // A UserControl's or PropertyPage's designer half is one file with its module, and the file the project names is
        // the module's. Saved as a form, a new one has no path (#500) and asked for a .frm, and wrote the edit there
        // beside a .ctl that was never written (#474). So whatever is handed in, its module is saved.
        files = [.. files
            .Select(file => file.Document is FormDefinition { OwningModule: { } module } && DesignerPartOf(module) is not null
                ? (module, file.SaveAs)
                : file)
            .DistinctBy(file => file.Document, ReferenceEqualityComparer.Instance)];

        if (files.Any(file => file.Document is ProjectGroupDefinition group && GroupType(group.AbsolutePath) is null))
        {
            await windowManager.MessageBox(localization.GetString("Str.FilePicker.NoGroupWriter"), icon: MessageBoxIcon.Warning);
            throw new OperationCanceledException();
        }

        eventBus.Publish(new ApplyAllUnsavedChangesEvent());
        declinedOutside.Clear();
        leftOnDisk.Clear();

        var leaveUnchangedMembers = announceSave && !ownCommand && !writeUnchangedMembers;
        bool MayLeave(Destination member) => evenUnchanged?.Contains(member.Document) != true && CanLeaveUnchangedMember(member);
        var destinations = new List<Destination>();
        // What each picked file held when it was picked.
        var picked = new Dictionary<string, string?>(StringComparer.Ordinal);
        string? previousDirectory = null;
        foreach (var (document, saveAs) in files)
        {
            // DestinationOf normally banks a refusal before asking for a path. Keep a clean member's existing path
            // as a candidate until the pickers finish, when it can be left on disk without banking a refusal.
            if (leaveUnchangedMembers && !saveAs && !IsWritable(document) && MemberPath(document) is { } path)
            {
                var existing = new Destination(document, path);
                if (MayLeave(existing))
                {
                    destinations.Add(existing);
                    continue;
                }
            }
            if (await DestinationOf(document, saveAs, userSave, previousDirectory) is { } destination)
            {
                destinations.Add(destination);
                if (destination.Chosen)
                {
                    previousDirectory = Path.GetDirectoryName(destination.Path);
                    foreach (var file in FilesReplacedBy(destination, destinations))
                        picked.TryAdd(file, Held(file));
                }
            }
        }

        // Before the questions below, which take a file that two members have for one that two projects share (#8584).
        EnsureNoMemberOverAnother(destinations);
        EnsureNoProjectOverAnother(destinations);

        // What each file held when its change was asked about in this save. An answer holds for that version only.
        var kept = new Answers();
        // A question, as a picker is, so before the decision below that nothing awaits after.
        await ResolveOutsideChanges(destinations, kept);
        // Loading an outer-line form derives its client size. A project save leaves the original pair alone
        // until the form is edited or saved by its own command (#6229, oracle PR #6712). The same rule applies
        // to other unchanged forms and modules at their existing paths (#6711).
        if (leaveUnchangedMembers)
            destinations.RemoveAll(MayLeave);
        // After those are left, so a save reads from disk only the files it's about to write.
        if (announceSave)
            await ResolveChangedMembers(destinations, interactive, kept);
        // Before the shared-file questions, so a member declined here isn't asked about again there (#5920). A save that
        // isn't announced is Make's copy of the sources into a folder of its own choosing (MakeProjectInternal), never the
        // developer's file, so it is neither asked about nor held back.
        if (announceSave)
        {
            await AskOutsideFolderSaves(destinations, interactive);
            destinations.RemoveAll(destination => DeclinedOutside(destination.Document));
        }
        await ResolveSharedSaves(destinations, interactive, kept);
        var created = new List<string>();
        var open = projectManager.LoadedProjects.ToList();
        try
        {
            for (string? stoppedAt = null; (stoppedAt = await WriteUntilOneChanged(stoppedAt)) is not null;)
                destinations.RemoveAll(kept.Saved.Contains);
        }
        catch (Exception end) when (kept.Saved.Count > 0)
        {
            Note(end, SavedSoFar, AlreadySaved(kept.Saved));
            if (announceSave)
                eventBus.Publish(new StatusMessageEvent(AlreadySaved(kept.Saved)));
            // Reload of a project's file closes the project and opens it again, and then its old self isn't the one to finish. Whatever
            // becomes of this, the person is told of what ended the save.
            try { await FinishSaved(kept.Saved, created, IsStillOpen); }
            catch (Exception e) { Log.Warning(e, "What follows the save of the files before it ended didn't finish"); }
            throw;
        }
        await FinishSaved(kept.Saved, created, IsStillOpen);
        // Last, after what the save says of its own. Somebody who chose Keep, or watches no files, would otherwise work on without
        // knowing that the project file lists other modules now (#8586).
        if (announceSave && leftOnDisk.Count > 0)
            eventBus.Publish(new StatusMessageEvent(string.Format(localization.GetString("Str.StatusBar.ProjectFileLeft"),
                string.Join(", ", leftOnDisk.Select(Path.GetFileName)))));
        return kept.Saved;

        bool IsStillOpen(Destination destination) =>
            (destination.Document as ProjectDefinition ?? (destination.Document is ProjectGroupDefinition ? null : MemberProject(destination.Document)))
                is not { } project || !open.Contains(project) || projectManager.LoadedProjects.Contains(project);

        // Asks, checks and writes, up to a file that another program changed after the questions (#8945), which it gives back.
        async Task<string?> WriteUntilOneChanged(string? stoppedAt)
        {
            // A link can lead elsewhere by now, and the answer was about the file it led to then (#8756).
            if (announceSave)
            {
                await AskOutsideFolderSaves(destinations, interactive);
                destinations.RemoveAll(destination => DeclinedOutside(destination.Document));
            }
            // Again, since a file can have changed while one of those questions was open, until a round asks nothing. That round
            // awaits nothing either.
            Dictionary<string, string?> held;
            do held = HeldNow(destinations, picked, kept);
            while (await AskAgain());

            async Task<bool> AskAgain()
            {
                var asked = await ResolveOutsideChanges(destinations, kept);
                if (announceSave)
                    asked |= await ResolveChangedMembers(destinations, interactive, kept);
                return asked | await ResolveSharedSaves(destinations, interactive, kept);
            }

            // A reload during a question can also leave a member clean at its original path.
            if (leaveUnchangedMembers)
                destinations.RemoveAll(MayLeave);
            // The gate in DestinationOf keeps a picker from asking about a file that will not be written; this one
            // keeps a reload during a later picker from slipping a file past it (see the remarks).
            destinations.RemoveAll(destination => RefusesUnfaithful(destination.Document));
            // And no member is written outside its project's folder without consent, whether or not it was asked about.
            Dictionary<string, Noted>? leads = null;
            if (announceSave)
            {
                leads = LeadsOf(destinations);
                DropUnapprovedOutside(destinations, leads);
            }

            foreach (var destination in destinations)
            {
                var designer = destination.Document switch
                {
                    FormDefinition form => form,
                    ModuleDefinition module => DesignerPartOf(module),
                    _ => null
                };
                if (designer is not null)
                    RefuseLoadedFormOverwrite(designer, destination.Path);
            }

            EnsureEveryMemberListed(destinations);
            EnsureNoMemberOverItsProjectFile(destinations);
            EnsureNoMemberOverAnother(destinations);
            EnsureHeldOuterAxesUnchanged(destinations);
            EnsureQuotedTextCanBeSaved(destinations);
            EnsureEncodable(destinations);
            // No question about a change covers a picked file, unless another open project has it too. One that holds something else by
            // now, or that wasn't there, is another program's. One that can't be read any more ends the save with that reason instead.
            foreach (var path in destinations.Where(destination => destination.Chosen)
                         .SelectMany(destination => FilesReplacedBy(destination, destinations)))
                if (Held(path) is { } now and not Unreadable && now != held[path])
                    throw RefusalOf(path);
            // Nor any other the questions left out, though the save stopped at it. No test reaches this: by reading, each file of a save
            // the developer starts is picked or has a question. It's here so that being wrong about that costs a message, not a file.
            var unasked = stoppedAt is not null && held.TryGetValue(stoppedAt, out var holds) && holds is not null
                && holds != (kept.TryGetValue(stoppedAt, out var answered) ? answered : baselineStore.TryGet(stoppedAt)?.Hash);
            if (unasked)
                held[stoppedAt!] = null;   // then only what it holds already may be written there
            var changed = WriteBatch(destinations, held, leads, kept.Saved, created, announceSave, ownCommand, rewrites);
            return unasked && changed == stoppedAt ? throw RefusalOf(changed!) : changed;
        }
    }

    // The project files that this save found changed on disk, and left as they are.
    private readonly HashSet<string> leftOnDisk = new(HostFilePath.Comparer);

    private bool CanLeaveUnchangedMember(Destination destination)
    {
        if (MemberPath(destination.Document) is not { } own)
            return false;

        var project = MemberProject(destination.Document);
        var folder = ChosenFilesDirectory(project);
        // A path can have become a link since load. Judge where it leads before asking if the file exists (#5998).
        if (!ProjectPathReach.MayRead(LocalPath.FullPath(destination.Path), folder)
            || !IsItsOwnFile(own, destination.Path) || IsScratchFile(project, own)
            || !File.Exists(destination.Path) || MemberDirty(destination.Document))
            return false;

        // A designer's last render can still reproduce its companion if that file has been deleted.
        return destination.Document is ModuleDefinition module && DesignerPartOf(module) is null
            || CompanionPathOf(project, own) is not { } companion || !renderBaselines.ContainsKey(companion)
            || (ProjectPathReach.MayRead(LocalPath.FullPath(companion), folder) && File.Exists(companion));
    }

    /// <summary>
    /// Where <paramref name="document"/> will be written, asking the developer when it has nowhere yet or
    /// <paramref name="saveAs"/> is set. Null when HexIDE cannot reproduce it, which is banked as a refusal, and for a
    /// contributed project's own file, which HexIDE never writes.
    /// </summary>
    /// <exception cref="OperationCanceledException">A picker was dismissed.</exception>
    private async Task<Destination?> DestinationOf(object document, bool saveAs, bool userSave, string? previousDirectory)
    {
        switch (document)
        {
            case FormDefinition form:
                // Writing this form would not reproduce it. Refusing is the honest move: the original stays intact
                // and the developer finds out now rather than the next time they open the project in VB6.
                //
                // Save As is refused TOO, and refused HERE — above the file picker, so the developer is not asked
                // for a destination that will never be written.
                //
                // It used to be exempt, on the reasoning that "the original file is not at risk". True of the
                // original, and silent about the copy. WriteCompanionBinary can only protect a companion that
                // already EXISTS, so at a new path the blobs are dropped — and the copy then reopens as FAITHFUL,
                // because the citations that flagged it are the very thing that went missing. A refusal we can
                // recover from becomes a file that looks clean and is not, which is the one outcome
                // docs/serialization-outcomes.md says is never acceptable. (#143)
                if (RefusesUnfaithful(form))
                    return null;
                if (form.LoadedWithErrors && form.AbsolutePath is not null)
                {
                    if (!userSave && !saveAs)
                        throw LoadedFormRefusal(form);
                    var directory = IsScratchFile(form.Owner, form.AbsolutePath)
                        ? PickerDirectory(form.Owner, previousDirectory) : null;
                    string chosen;
                    while (true)
                    {
                        chosen = await ChooseFormPath(form, directory);
                        if (!WouldOverwriteLoadedForm(form, chosen))
                            break;
                        await windowManager.MessageBox(
                            string.Format(localization.GetString("Str.Dialog.SaveLoadedForm.ChooseNewFile"), form.Name),
                            icon: MessageBoxIcon.Warning);
                    }
                    return new Destination(form, chosen, Chosen: true);
                }
                return form.AbsolutePath is { } formPath && !saveAs && (!userSave || !IsScratchFile(form.Owner, formPath))
                    ? new Destination(form, formPath)
                    : new Destination(form, await ChooseFormPath(form, form.AbsolutePath is null || IsScratchFile(form.Owner, form.AbsolutePath) ? PickerDirectory(form.Owner, previousDirectory) : null), Chosen: true);

            case ModuleDefinition module:
                // Above the picker, as for a form. This used to sit below it, so Save As on an unfaithful
                // UserControl asked where to put the file and then declined to write it (#147). A brand-new
                // module has no designer half yet, or a fresh one with no unfaithful causes.
                if (RefusesUnfaithful(module))
                    return null;
                if (DesignerPartOf(module) is { LoadedWithErrors: true } designerPart && module.AbsolutePath is { } existingPath)
                {
                    if (!userSave && !saveAs)
                    {
                        // Make temporarily points the module at its staging copy.
                        RefuseLoadedFormOverwrite(designerPart, existingPath);
                    }
                    else
                    {
                        var directory = IsScratchFile(module.Owner, existingPath)
                            ? PickerDirectory(module.Owner, previousDirectory) : null;
                        while (true)
                        {
                            var chosen = await ChooseModulePath(module, directory);
                            if (!WouldOverwriteLoadedForm(designerPart, chosen))
                                return new Destination(module, chosen, Chosen: true);
                            await windowManager.MessageBox(
                                string.Format(localization.GetString("Str.Dialog.SaveLoadedForm.ChooseNewFile"), module.Name),
                                icon: MessageBoxIcon.Warning);
                        }
                    }
                }
                return module.AbsolutePath is { } modulePath && !saveAs && (!userSave || !IsScratchFile(module.Owner, modulePath))
                    ? new Destination(module, modulePath)
                    : new Destination(module, await ChooseModulePath(module, module.AbsolutePath is null || IsScratchFile(module.Owner, module.AbsolutePath) ? PickerDirectory(module.Owner, previousDirectory) : null), Chosen: true);

            // A project whose type doesn't write its file has none to save here: no picker asks where it goes, no check
            // renders it, and Save As puts it nowhere new or in the recent list. Its modules are saved as ever.
            case ProjectDefinition { Offers.WritesProjectFile: false }:
                return null;

            // An add-in's project file is written where it was opened and nowhere else, so Save Project As saves it in place.
            case ProjectDefinition { ProjectFileWriter: ContributedProjectFile own } project:
                return new Destination(project, own.OpenedFrom);

            case ProjectDefinition project:
                return project.AbsolutePath is { } projectPath && !saveAs && (!userSave || !IsScratchFile(project, projectPath))
                    ? new Destination(project, projectPath)
                    : new Destination(project, await ChooseProjectPath(project, project.AbsolutePath is null || IsScratchFile(project, project.AbsolutePath) ? previousDirectory : null), Chosen: true);

            case ProjectGroupDefinition group:
                return group.AbsolutePath is { } groupPath && !saveAs
                    ? new Destination(group, groupPath)
                    : new Destination(group, await ChooseGroupPath(group), Chosen: true);

            default:
                throw new ArgumentException($"HexIDE does not save a {document?.GetType().Name ?? "null"}.", nameof(document));
        }
    }

    // A file written for --newproject still has no user-chosen home (#2678). Use the recorded
    // scratch directory, not a TEMP/name heuristic that could catch a project the user saved there.
    private static bool IsScratchFile(ProjectDefinition project, string? path)
    {
        if (path is null || project.WorkingDirectory is not { } scratch)
            return false;
        var relative = LocalPath.RelativePath(LocalPath.Comparable(scratch), LocalPath.Comparable(path));
        return !Path.IsPathRooted(relative) && relative != ".."
            && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /// <summary>The designer half a UserControl or PropertyPage is written from; null for any other module.</summary>
    private static FormDefinition? DesignerPartOf(ModuleDefinition module) =>
        module.Kind is ModuleKind.UserControl or ModuleKind.PropertyPage ? module.FormPart : null;

    /// <summary>Whether a save may write <paramref name="document"/>: the writers' own faithful-save gates.</summary>
    private static bool IsWritable(object document) => document switch
    {
        FormDefinition form => form.CanSaveFaithfully,
        ModuleDefinition module => module.CanSaveFaithfully && DesignerPartOf(module) is not { CanSaveFaithfully: false },
        _ => true
    };

    /// <summary>
    /// Whether HexIDE must refuse to write <paramref name="document"/> because it cannot reproduce it. A
    /// refusal is logged and banked for the caller's <see cref="ReportRefusedSaves"/>.
    /// </summary>
    private bool RefusesUnfaithful(object document)
    {
        switch (document)
        {
            case FormDefinition { CanSaveFaithfully: false } form:
                Log.Warning("Refusing to save {Form}: {Reason}", form.Name, form.UnfaithfulSaveReason);
                RecordRefusal(form.Name);
                RecordWhy(form.Name, form);
                return true;
            case ModuleDefinition { CanSaveFaithfully: false } module:
                Log.Warning("Refusing to write {Module}: {Reason}", module.Name, module.UnfaithfulSaveReason);
                RecordRefusal(module.Name);
                refusedDesignerModules[module.Name] = ContributedProjects.ReadOnlyReason(module, localization);
                return true;
            case ModuleDefinition module when DesignerPartOf(module) is { CanSaveFaithfully: false } designerPart:
                Log.Warning("Refusing to write {Module}: {Reason}", module.Name, designerPart.UnfaithfulSaveReason);
                RecordRefusal(module.Name);
                RecordWhy(module.Name, designerPart);
                return true;
            default:
                return false;
        }
    }

    private void RecordWhy(string name, FormDefinition designer)
    {
        if (designer.CouldNotBeWritten is { } reason)
            refusedWithReason[name] = reason;
        if (designer.UnfaithfulSaveCauses.HasFlag(UnfaithfulSaveCause.RefusedByFormat))
            refusedAsReadByAddin[name] = designer.UnfaithfulSaveReason;
        else if (designer.UnfaithfulSaveCauses.HasFlag(UnfaithfulSaveCause.ReadByAddin))
            refusedAsReadByAddin[name] = null;
    }

    private static string? PickerDirectory(ProjectDefinition owner, string? previousDirectory) =>
        owner.AbsolutePath is { } path && !IsScratchFile(owner, path)
            ? Path.GetDirectoryName(path)
            : previousDirectory;

    private async Task<string> ChooseFormPath(FormDefinition form, string? directory)
    {
        var ext = ProjectFormats.Of(form.Owner).FormExtension;
        return await ChooseSavePath(new FilePickerSaveOptions
        {
            DefaultExtension = ext,
            SuggestedFileName = Suggest(MemberFile(form.Name, ext)),
            FileTypeChoices = [new(localization.GetString("Str.FilePicker.FormFiles")) { Patterns = [$"*.{ext}"] },
                new(localization.GetString("Str.FilePicker.AllFiles")) { Patterns = ["*.*"] }]
        }, directory, form);
    }

    private async Task<string> ChooseModulePath(ModuleDefinition module, string? directory)
    {
        var ext = ExtensionOf(module);
        return await ChooseSavePath(new FilePickerSaveOptions
        {
            DefaultExtension = ext,
            SuggestedFileName = Suggest(MemberFile(module)),
            FileTypeChoices = [new(localization.GetString("Str.FilePicker.ModuleFiles")) { Patterns = [$"*.{ext}"] },
                new(localization.GetString("Str.FilePicker.AllFiles")) { Patterns = ["*.*"] }]
        }, directory, module);
    }

    private async Task<string> ChooseSavePath(FilePickerSaveOptions options, string? directory = null, object? document = null, MakeOutcomes.Make? make = null)
    {
        options.ShowOverwritePrompt = false;
        while (true)
        {
            make?.Reached(MakeOutcomes.Stage.AtPicker);
            var path = await windowManager.SaveFilePickerAsync(options, directory)
                ?? throw new OperationCanceledException();
            var existing = File.Exists(path) ? path : document switch
            {
                FormDefinition form when RenderForm(form, path).Companion is { Length: > 0 } => CompanionPathOf(form.Owner, path),
                ModuleDefinition module when DesignerPartOf(module) is not null
                    && RenderModule(module, path).Companion is { Length: > 0 } => CompanionPathOf(module.Owner, path),
                _ => null,
            };
            if (existing is null || !File.Exists(existing))
                return path;
            make?.Asking(existing);
            if (await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.FilePicker.ReplaceExisting"), Path.GetFileName(existing)),
                    buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Warning,
                    layout: MessageBoxLayout.SecondButtonDefault) == MessageBoxResult.Yes)
                return path;
            options.SuggestedFileName = Path.GetFileName(path);
            directory = Path.GetDirectoryName(path);
        }
    }

    private ContributedProjectType? TypeOf(ProjectDefinition project)
    {
        var owner = project.ContributedBy;
        return contributed.Types.FirstOrDefault(type => type.AddinId == owner
                && ReferenceEquals(type.Type.Format, project.Format))
            ?? contributed.Types.FirstOrDefault(type => type.AddinId == owner)
            ?? (owner is null ? Vb6Type : null);
    }

    private ContributedProjectType? GroupType(string? path) =>
        path is not null ? contributed.FindGroup(path) ?? Vb6Type
            : projectManager.LoadedProjects.Select(TypeOf).FirstOrDefault(type => type?.Type.GroupFileNames.Count > 0) ?? Vb6Type;

    private static (string? Extension, string Name) PickerName(string pattern, string name) =>
        pattern.StartsWith("*.", StringComparison.Ordinal) ? (pattern[2..], name + pattern[1..]) : (null, pattern);

    private async Task<string> ChooseProjectPath(ProjectDefinition project, string? directory)
    {
        var patterns = TypeOf(project)!.Type.FileNames;
        var (extension, name) = PickerName(patterns[0], project.Name);
        return await ChooseSavePath(new FilePickerSaveOptions
        {
            DefaultExtension = extension,
            SuggestedFileName = Suggest(name),
            FileTypeChoices = [new(localization.GetString("Str.FilePicker.ProjectFiles")) { Patterns = patterns },
                new(localization.GetString("Str.FilePicker.AllFiles")) { Patterns = ["*.*"] }]
        }, directory);
    }

    private async Task<string> ChooseGroupPath(ProjectGroupDefinition group)
    {
        var patterns = GroupType(group.AbsolutePath)!.Type.GroupFileNames;
        var (extension, name) = PickerName(patterns[0], group.Name);
        return await ChooseSavePath(new FilePickerSaveOptions
        {
            Title = localization.GetString("Str.FilePicker.SaveProjectGroupAs"),
            DefaultExtension = extension,
            FileTypeChoices = [new(localization.GetString("Str.FilePicker.ProjectGroup")) { Patterns = patterns }],
            SuggestedFileName = Suggest(name)
        });
    }

    /// <summary>
    /// Refuses, with an <see cref="UnsavedMemberRefusal"/> for the first project in order, unless every project
    /// file in <paramref name="destinations"/> can list all of its forms and modules: each has a file already, or
    /// is written by this operation. Writes nothing.
    /// </summary>
    /// <remarks>
    /// The save-changes prompt can tick a project without a member that has never been saved, and the project
    /// file then left the member out, as the serializer skips one with no path. Where the member was the startup
    /// form, the file kept its <c>Startup=</c> line, which vb6.exe builds in silence into a program that starts at
    /// <c>Sub Main</c> (hexide-io/HexIDE#497). VB6's own save of a project is all or nothing, and so is this.
    /// </remarks>
    /// <summary>
    /// Refuses before anything is written where a form or module would be saved over its own project's file, which a Save As
    /// can choose and nothing else may.
    /// </summary>
    private static void EnsureNoMemberOverItsProjectFile(IReadOnlyList<Destination> destinations)
    {
        foreach (var destination in destinations)
            if (destination.Document switch
                {
                    FormDefinition form => form.Owner,
                    ModuleDefinition module => module.Owner,
                    _ => null,
                } is { } project
                && ContributedProjects.IsTheProjectFile(project, destination.Path))
                throw new MemberOverProjectFileRefusal(MemberName(destination.Document), Path.GetFileName(destination.Path));
    }

    /// <summary>
    /// Refuses before anything is written where a Save As chose a file that another form or module of the project has, or one that
    /// this save writes for another. VB6 refuses the first too, once its own question about an existing file is answered
    /// (measured, #8584).
    /// </summary>
    /// <remarks>
    /// Only a file somebody chose: a project that lists one file twice can still be saved as it is. A designer's companion counts,
    /// since <c>Form1</c> saved as <c>Form2.txt</c> would write its pictures over those of <c>Form2.frm</c>.
    /// </remarks>
    private void EnsureNoMemberOverAnother(IReadOnlyList<Destination> destinations)
    {
        foreach (var destination in destinations)
        {
            if (!destination.Chosen || destination.Document is not (FormDefinition or ModuleDefinition)
                || IsItsOwnFile(MemberPath(destination.Document), destination.Path))
                continue;
            var project = MemberProject(destination.Document);
            var files = FilesAt(destination.Document, destination.Path);
            foreach (var other in project.Forms.Concat<object>(project.Modules).Where(member => !ReferenceEquals(member, destination.Document)))
            {
                var theirs = destinations.Where(d => ReferenceEquals(d.Document, other)).Select(d => (string?)d.Path)
                    .Append(MemberPath(other)).OfType<string>().SelectMany(path => FilesAt(other, path)).ToList();
                if (files.FirstOrDefault(file => theirs.Exists(taken => IsItsOwnFile(taken, file))) is { } over)
                    throw new MemberOverAnotherRefusal(MemberName(destination.Document), Path.GetFileName(over), MemberName(other));
            }

            string[] FilesAt(object member, string path) =>
                (member is FormDefinition || member is ModuleDefinition module && DesignerPartOf(module) is not null)
                && CompanionPathOf(project, path) is { } companion ? [path, companion] : [path];
        }
    }

    // Two projects of a group can be given one new name, one picker after the other, and the second would then replace the first (#8945).
    private static void EnsureNoProjectOverAnother(IReadOnlyList<Destination> destinations)
    {
        var projects = destinations.Where(destination => destination.Document is ProjectDefinition).ToList();
        foreach (var picked in projects.Where(destination => destination.Chosen))
            if (projects.FindAll(project => IsItsOwnFile(project.Path, picked.Path)) is { Count: > 1 } both)
                throw new ProjectsOnOneFileRefusal(((ProjectDefinition)both[0].Document).Name, ((ProjectDefinition)both[1].Document).Name,
                    Path.GetFileName(picked.Path));
    }

    private static string MemberName(object document) => document switch
    {
        FormDefinition form => form.Name,
        ModuleDefinition module => module.Name,
        _ => document.ToString() ?? "",
    };

    // Whether HexIDE checks a project's file for a change made outside it before writing it: every file it writes, whoever's
    // writer renders it (#4053).
    private static bool ChecksOutsideChanges(ProjectDefinition project) => project.Offers.WritesProjectFile;

    /// <summary>
    /// Where a project file about to be written changed on disk since HexIDE last read or wrote it: left as it is where HexIDE
    /// has no change of its own to write there, and otherwise the user is asked, as the module conflict dialog asks, whether
    /// to reload it, overwrite it, or cancel the save.
    /// </summary>
    /// <exception cref="OperationCanceledException">Cancel, or Reload, which reopens the project and saves nothing.</exception>
    /// <returns>Whether anything was asked.</returns>
    private async Task<bool> ResolveOutsideChanges(List<Destination> destinations, Answers kept)
    {
        var asked = false;
        foreach (var destination in destinations.ToArray())
        {
            if (destination.Document is ProjectGroupDefinition group)
            {
                asked |= await ResolveOutsideGroupChange(group, destination, destinations, kept);
                continue;
            }
            // One that leads outside this computer's own drives is refused just after, and isn't read: reading it through a
            // link to another computer would contact that computer (#5983, as #5998 for members).
            if (destination.Document is not ProjectDefinition project || !ChecksOutsideChanges(project)
                || destination.Chosen || !IsItsOwnFile(project.AbsolutePath, destination.Path)
                || NotLocal(destination, destinations)
                || !File.Exists(destination.Path) || !ChangedOutside(destination.Path, kept))
                continue;
            if (!IsDirty(project))
            {
                Log.Information("{Path} changed outside HexIDE, and HexIDE has nothing to write there, so it's left as it is",
                    destination.Path);
                leftOnDisk.Add(destination.Path);
                destinations.Remove(destination);
                await LeaveDeletedMembers(destinations, project, destination.Path);
                continue;
            }
            var now = OnDisk(destination.Path);
            asked = true;
            if (await ChooseProjectFileReload(destination.Path, kept.Saved))
            {
                await ReopenFromDisk(project, destination.Path);
                throw new OperationCanceledException();
            }
            kept[destination.Path] = now;
        }
        return asked;
    }

    /// <summary>
    /// Takes out of a save the project's members that have gone from the disk with their lines in the project file, as after a
    /// switch to a git branch that deleted them (#8586). The save leaves that file as it is, so what it wrote for them would
    /// belong to nothing. One the file still names is written: HexIDE may hold the last copy. So is one with an unsaved edit.
    /// </summary>
    private async Task LeaveDeletedMembers(List<Destination> destinations, ProjectDefinition project, string projectFile)
    {
        var folder = ChosenFilesDirectory(project);
        var gone = destinations.Where(destination => destination.Document is FormDefinition or ModuleDefinition && !destination.Chosen
            && ReferenceEquals(MemberProject(destination.Document), project)
            && ProjectPathReach.MayRead(LocalPath.FullPath(destination.Path), folder) && !File.Exists(destination.Path)
            && !MemberDirty(destination.Document)).ToList();
        if (gone.Count == 0)
            return;
        ProjectDefinition onDisk;
        try
        {
            // A file that isn't there isn't loaded, and its line is among the kept ones.
            onDisk = (await FormatOf(project).ReadProjectAsync(projectFile, HostAnsi, null, new DeserializeErrorSink(localization))).Project;
        }
        catch (Exception e) when (e is UnreadableProjectFileException or IOException or UnauthorizedAccessException)
        {
            Log.Information(e, "{Path} can't be read, so the members it may still name are written", projectFile);
            return;
        }
        foreach (var member in gone.Where(member => !onDisk.PreservedItemLines.Any(line => KeptLineNames(onDisk, line, member.Path))))
        {
            Log.Information("{Path} is gone, and so is its line in {Project}, so it isn't written back", member.Path, projectFile);
            destinations.Remove(member);
        }
    }

    private async Task<bool> ChooseProjectFileReload(string path, IReadOnlyList<Destination> saved)
    {
        var conflict = ConflictQuestion(saved);
        conflict.Add(Path.GetFileName(path));
        if (!await windowManager.ShowDialog(conflict))
            throw new OperationCanceledException();
        return conflict.ReloadChosen;
    }

    // Unknown counts as changed: without the bytes HexIDE last saw, it can't tell.
    private bool ChangedOutside(string path, Dictionary<string, string?> kept) =>
        (kept.TryGetValue(path, out var asked) ? asked : baselineStore.TryGet(path)?.Hash ?? "unknown") != OnDisk(path);

    // The hash of a file's bytes. One that can't be read says so, which no known version does: it counts as changed, but once it
    // has been asked about, not again.
    private static string OnDisk(string path)
    {
        try { return FileHasher.Hash(RegularFile.ReadAllBytes(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Unreadable; }
    }

    private const string Unreadable = "unreadable";

    // Reload, for a project file: its members' unsaved edits are asked about as closing asks, and the project's own changes,
    // which the user chose to lose, aren't, nor are those of the members given up in the same question. Then it's opened again
    // from the file as it now is. Gives back the files that were saved and that the project no longer has.
    private async Task<IReadOnlyList<string>> ReopenFromDisk(ProjectDefinition project, string path, Action? beforeReopen = null,
        IReadOnlyDictionary<object, string>? givenUp = null, IReadOnlyCollection<object>? keptBack = null, ReadAhead? ahead = null,
        Func<bool>? mayClose = null)
    {
        // Text about to be written over the file has been read already, and an add-in reads its own.
        var readFirst = beforeReopen is null && project.ProjectFileWriter is null;
        // What was asked about, as it was then. Anything typed since is asked about in its turn.
        var settled = new Dictionary<object, string>(givenUp ?? new Dictionary<object, string>(), ReferenceEqualityComparer.Instance);
        var busy = BusySinceNow();
        var behind = new HashSet<object>(keptBack ?? project.Forms.Cast<object>().Concat(project.Modules).Where(WasKeptBack), ReferenceEqualityComparer.Instance);
        IDisposable? ending = null;
        var savedOutside = new List<string>();
        try
        {
            // The project is closed only once it has been read again: another program can write the file while something is asked, and
            // git's marks in it, or no file at all, would leave no project open. What was read before a question is out of date after it.
            while (true)
            {
                if (readFirst)
                    ahead ??= await ReadAgain(project, path, busy);
                if (mayClose?.Invoke() == false || !projectManager.LoadedProjects.Contains(project))
                    throw new OperationCanceledException();
                if (readFirst && busy())
                {
                    ahead = null;
                    continue;
                }
                if (!await AskedAnything())
                    break;
                // Saving the text in the file's own tab has opened the project again from it.
                if (!projectManager.LoadedProjects.Contains(project))
                    return [];
                ahead = null;
                if (!readFirst)
                    break;
            }
            // The file's own tab stays open with the others, and shows it as it is now. One that is being saved sees to itself.
            if (ProjectFileTab(project) is { Applying: false } fileTab)
            {
                var (text, version) = (fileTab.Document.Text, fileTab.BaseHash);
                await fileTab.DuringApply(OpenAgain);
                // Typed there while opening had something to say or a file to read: over the version that was there before.
                if (projectManager.LoadedProjects.FirstOrDefault(p => p.AbsolutePath is { } own && HostFilePath.Equals(own, path)) is { } reopened)
                    fileTab.Rebind(reopened, keepEdits: fileTab.Document.Text != text, typedOver: version);
            }
            else
                await OpenAgain();
            return savedOutside;
        }
        finally
        {
            ending?.Dispose();
        }

        bool IsSettled(object asked) => settled.TryGetValue(asked, out var then) && then == StateOf(asked) || IsUntouchedButForNames(asked) && !behind.Contains(asked);

        async Task<bool> AskedAnything()
        {
            var asked = false;
            if (ending is null && await AskToEndProgram([project]) is { } ended)
                (ending, asked) = (ended, true);
            if (ProjectFileTab(project) is { Applying: false, IsModified: true } tab && !IsSettled(tab))
            {
                asked = true;
                if (!await ConfirmProjectFileClose(tab))
                    throw new OperationCanceledException();
                if (!projectManager.LoadedProjects.Contains(project))
                    return true;
                settled[tab] = StateOf(tab);
            }
            eventBus.Publish(new ApplyAllUnsavedChangesEvent());
            var onDisk = ahead?.Result.Project;
            var changed = new SaveChangesViewModel();
            // One the file no longer names is offered too, and says so: its text is in no other place (#8586). The same goes for a
            // copy that a save of another project's left behind.
            foreach (var form in project.Forms.Where(form => (IsDirty(form) || behind.Contains(form)) && !IsSettled(form)))
                changed.ChangedFiles.Add(new ChangedFileViewModel(form, InTheList(form.Name, form.AbsolutePath)));
            foreach (var module in project.Modules.Where(module => (IsDirty(module) || behind.Contains(module)) && !IsSettled(module)))
                changed.ChangedFiles.Add(new ChangedFileViewModel(module, InTheList(module.Name, module.AbsolutePath)));
            foreach (var carried in UnsavedCarried(project).Where(carried => !IsSettled(carried)))
                changed.Add(carried);
            if (changed.ChangedFiles.Count == 0)
                return asked;
            changed.SelectedFiles.AddRange(changed.ChangedFiles);
            if (!await windowManager.ShowDialog(changed))
                throw new OperationCanceledException();
            // The answer is about what they hold now. Saving them can take a while, as a language server is told of each.
            var members = changed.ChangedFiles.Select(file => (object?)file.Form ?? file.Module).OfType<object>().ToList();
            var answered = members.Concat(UnsavedCarried(project)).ToDictionary(given => given, StateOf, ReferenceEqualityComparer.Instance);
            if (changed.SaveChanges)
            {
                await SaveSelected(changed, behind);
                behind.RemoveWhere(member => !WasKeptBack(member));
                if (onDisk is not null)
                    savedOutside.AddRange(changed.SelectedFiles.Select(file => (object?)file.Form ?? file.Module).OfType<object>()
                        .Where(member => !MemberDirty(member)).Select(MemberPath).OfType<string>().Where(file => !Names(onDisk, file)));
            }
            // Asked about once. It's asked about again only if it's typed into while the others are saved or the project is read once more.
            foreach (var (given, state) in answered)
                settled[given] = state;
            return true;

            string InTheList(string name, string? file) => onDisk is null || Names(onDisk, file) ? name
                : string.Format(localization.GetString("Str.Dialog.SaveChanges.NotInProject"), name);
        }

        async Task<bool> OpenAgain()
        {
            // In its place: a project in a group keeps its position, and its startup, and the group stays (#4009).
            using (projectManager.BeginReload(inPlace: true))
            using (projectManager.HoldPlace(project))
            {
                beforeReopen?.Invoke();
                projectManager.UnloadProject(project);
                if (ahead is null)
                    await OpenProject(path);
                else
                    await OpenProjectFile(path, ahead);
            }
            return true;
        }
    }

    // Where it leads is judged each time: a question can have stood for hours, and its folder can have become a link to another computer.
    private async Task<ReadAhead> ReadAgain(ProjectDefinition project, string path, Func<bool> busy)
    {
        var known = baselineStore.TryGet(path)?.Hash;
        try
        {
            return await OnceItsFilesAreThere<ReadAhead>(() => MayStillRead(path) ? projectManager.LoadedProjects.Contains(project)
                : throw new FileNotFoundException($"{path} leads to another computer.", path), async () =>
            {
                var read = await ReadAheadAsync(FormatOf(project), path);
                // A save that this gave way to has written HexIDE's own project there, so there's nothing left to reload.
                if (baselineStore.TryGet(path)?.Hash is var now && now != known && now == FileHasher.Hash(read.Result.ProjectFileBytes))
                    return null;
                return (read, StillToCome(project, path, read));
            }, busy) ?? throw new OperationCanceledException();
        }
        catch (UnreadableProjectFileException unreadable)
        {
            await SayUnreadable(unreadable);
            throw new OperationCanceledException(unreadable.Message, unreadable);
        }
    }

    // Whether a file that was read before still leads nowhere but this computer, or the share its project is on.
    private static bool MayStillRead(string path)
    {
        var full = LocalPath.FullPath(path);
        return ProjectPathReach.MayRead(full, Path.GetDirectoryName(full));
    }

    private static void EnsureEveryMemberListed(IReadOnlyList<Destination> destinations)
    {
        var written = destinations.Select(d => d.Document).ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var destination in destinations)
            if (destination.Document is ProjectDefinition project
                && UnlistedMembers(project, member => written.Contains(member)) is { Count: > 0 } unlisted)
                throw new UnsavedMemberRefusal(project.Name, unlisted);
    }

    /// <summary>
    /// The forms and modules a project file would leave out if written now, by name: those with no file, unless
    /// <paramref name="writtenWithIt"/> says they get one in the same operation.
    /// </summary>
    private static List<string> UnlistedMembers(ProjectDefinition project, Func<object, bool> writtenWithIt) =>
    [
        .. project.Forms.Where(form => form.AbsolutePath is null && !writtenWithIt(form)).Select(form => form.Name),
        .. project.Modules.Where(module => module.AbsolutePath is null && !writtenWithIt(module))
            .Select(module => module.Name),
    ];

    private static void EnsureHeldOuterAxesUnchanged(IEnumerable<Destination> destinations)
    {
        var resized = destinations.Select(destination => destination.Document switch
            {
                FormDefinition form => form,
                ModuleDefinition module => DesignerPartOf(module),
                _ => null
            }).OfType<FormDefinition>().Where(form => form.HasChangedHeldOuterAxis()).ToArray();
        if (resized.Length > 0)
        {
            var names = resized.GroupBy(form => form.Name, StringComparer.OrdinalIgnoreCase)
                .SelectMany(group => group.Count() == 1 ? [group.Key] : group.Select(form => $"{form.Owner.Name}.{form.Name}"));
            throw new OuterLineResizeRefusal(string.Join(", ", names));
        }
    }

    private void EnsureQuotedTextCanBeSaved(IEnumerable<Destination> destinations)
    {
        var refused = new List<(FormDefinition Form, IReadOnlyList<string> Places)>();
        foreach (var destination in destinations)
        {
            var designer = destination.Document switch
            {
                FormDefinition form => form,
                ModuleDefinition module => DesignerPartOf(module),
                _ => null
            };
            if (designer is not null && FormFormatOf(designer.Owner) is IQuotedDesignerText writer)
                NamingTheFile(destination.Path, () =>
                {
                    if (writer.UnwritableQuotedProperties(designer, Path.GetFileName(destination.Path)) is { Count: > 0 } places)
                        refused.Add((designer, places));
                });
        }

        if (refused.Count > 0)
        {
            var names = refused.GroupBy(item => item.Form.Name, StringComparer.OrdinalIgnoreCase)
                .SelectMany(group => group.Count() == 1
                    ? group.First().Places
                    : group.SelectMany(item => item.Places.Select(place => $"{item.Form.Owner.Name}.{place}")));
            throw new QuotedTextRefusal(string.Join(", ", names));
        }
    }

    /// <summary>
    /// Refuses, with a <see cref="SourceEncodingRefusal"/> for the first file in order, unless every file
    /// in <paramref name="destinations"/> can be written in its own code page. Writes nothing and changes
    /// nothing in the model.
    /// </summary>
    /// <remarks>
    /// Each file is rendered as it will be written, at its destination: a form cites its companion by file
    /// name, and a project or group file names its members by where they are going, not where they are now.
    /// Every caller has already refused a document HexIDE cannot reproduce, so none reaches this.
    /// </remarks>
    private void EnsureEncodable(IReadOnlyList<Destination> destinations)
    {
        var going = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        foreach (var destination in destinations)
            going[destination.Document] = destination.Path;
        string? PathOf(object member) => going.GetValueOrDefault(member);

        foreach (var destination in destinations)
            if (destination.Document is ProjectGroupDefinition group)
                EnsureGroupKinds(group, PathOf);

        foreach (var destination in destinations.Where(d => d.Chosen))
            if (HolderOf(destination.Document) is ProjectGroupDefinition { AbsolutePath: { } } holder)
                EnsureGroupKinds(holder, PathOf);

        foreach (var destination in destinations)
            NamingTheFile(destination.Path, () => EnsureEncodable(destination));

        void EnsureEncodable(Destination destination)
        {
            var (document, text, encoding) = destination.Document switch
            {
                FormDefinition form => (form.Name, RenderForm(form, destination.Path).Text, form.TextEncoding),
                ModuleDefinition module => (module.Name, RenderModule(module, destination.Path).Text, module.TextEncoding),
                ProjectDefinition project => (project.Name,
                    RenderProjectFile(project, destination.Path, PathOf), project.TextEncoding),
                ProjectGroupDefinition group => (group.Name, RenderGroup(group, destination.Path, PathOf), group.TextEncoding),
                _ => throw new ArgumentException($"{HexIDE.IDE.Distribution.DisplayName} does not save a {destination.Document.GetType().Name}.")
            };
            Vb6TextFile.EncodeDocument(document, text, encoding);
        }

        // A file given a new name is named in turn by the file that holds it: a form or module by its project
        // file, a project by the group file. When that file is not part of this operation it is rendered with
        // the new name too, so a Save As to a name the holder's code page cannot hold is refused now, in the
        // holder's name, rather than written and then refusing every later save of the holder.
        foreach (var holder in destinations.Where(d => d.Chosen).Select(d => HolderOf(d.Document)).OfType<object>()
                     .Distinct(ReferenceEqualityComparer.Instance))
            if (!going.ContainsKey(holder))
                EnsureHolderEncodable(holder, PathOf);
    }

    private void EnsureGroupKinds(ProjectGroupDefinition group, Func<object, string?> pathOf)
    {
        var members = projectManager.LoadedProjects
            .Select(project => (Project: project, Path: pathOf(project) ?? project.AbsolutePath))
            .Where(member => member.Path is { } path && !path.EndsWith(".vbp", StringComparison.OrdinalIgnoreCase))
            .Select(member => $"{member.Project.Name} ({Vb6ProjectPaths.FileNameOf(member.Path!)})").ToList();
        if (members.Count > 0)
            throw new ProjectGroupKindRefusal(group.Name, members);
    }

    /// <summary>The project a form or module is in, or the open group for a project.</summary>
    private object? HolderOf(object document) => document switch
    {
        FormDefinition form => form.Owner,
        ModuleDefinition module => module.Owner,
        ProjectDefinition => projectManager.CurrentGroup,
        _ => null
    };

    /// <summary>
    /// Refuses when <paramref name="holder"/>'s file, rendered with its members where
    /// <paramref name="pathOf"/> puts them, cannot be written in its code page but could be as it stands.
    /// </summary>
    private void EnsureHolderEncodable(object holder, Func<object, string?> pathOf)
    {
        string name;
        Vb6TextEncoding encoding;
        Func<Func<object, string?>?, string> render;
        switch (holder)
        {
            // A project file that's never written can't fail to hold a name.
            case ProjectDefinition { Offers.WritesProjectFile: false }:
                return;
            case ProjectDefinition { AbsolutePath: { } projectPath } project:
                (name, encoding) = (project.Name, project.TextEncoding);
                render = of => RenderProjectFile(project, projectPath, of);
                break;
            case ProjectGroupDefinition { AbsolutePath: { } groupPath } group:
                (name, encoding) = (group.Name, group.TextEncoding);
                render = of => RenderGroup(group, groupPath, of);
                break;
            default:
                // No file yet, so nothing names the new place. Its first save checks it whole.
                return;
        }

        try
        {
            Vb6TextFile.EncodeDocument(name, render(pathOf), encoding);
        }
        catch (SourceEncodingRefusal) when (!Encodes(render(null), encoding))
        {
            // Not this operation's doing: the holder cannot be written as it stands either, and its own save
            // refuses that. A Save Form As is not stopped for a project file it does not write.
        }
    }

    private static bool Encodes(string text, Vb6TextEncoding encoding)
    {
        try
        {
            Vb6TextFile.Encode(text, encoding);
            return true;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    /// <param name="held">What the files held when the questions about them were settled (<see cref="HeldNow"/>).</param>
    /// <param name="leads">Where they led when that was judged (<see cref="LeadsOf"/>), or null where nothing judges it, as for Make's copies.</param>
    /// <param name="written">Given each file as it is written, so a caller has those before a failure too.</param>
    /// <param name="created">Given the address of each one that is new, for <see cref="AnnounceCreated"/>.</param>
    /// <returns>The file it stopped at, since another program changed it meanwhile, or null when all are written.</returns>
    private string? WriteBatch(IEnumerable<Destination> destinations, Dictionary<string, string?> held,
        Dictionary<string, Noted>? leads, List<Destination> written, List<string> created, bool announceSave, bool ownCommand = false, SaveRewriteReport? rewrites = null)
    {
        (agreed, leadsTo) = (held, leads);
        try
        {
            foreach (var destination in destinations)
            {
                // Before anything asks what's there: it can have become a link to another computer while the files before it were written.
                var (_, isThere, stillLeadsThere) = Behind(destination.Path);
                stillLeadsThere();
                var existed = isThere();
                var wrote = false;
                NamingTheFile(destination.Path, () => wrote = Write(destination, announceSave, ownCommand, rewrites));
                if (wrote)
                {
                    written.Add(destination);
                    if (announceSave && !existed && lspClient is not null)
                        created.Add(new Uri(Path.GetFullPath(destination.Path)).AbsoluteUri);
                }
            }
            return null;
        }
        catch (ChangedMeanwhile change)
        {
            Log.Information("{Path} changed while this save wrote the files before it, so it's asked about again", change.Path);
            return change.Path;
        }
        finally
        {
            (agreed, leadsTo) = (null, null);
        }
    }

    /// <summary>
    /// Writes one file an operation has already checked, and announces a form or module. False when a form's
    /// own gate refused it, which <see cref="SaveFiles"/> rules out by deciding just before.
    /// </summary>
    /// <param name="ownCommand">As <see cref="SaveFiles"/>'s.</param>
    private bool Write(Destination destination, bool announceSave, bool ownCommand = false, SaveRewriteReport? rewrites = null)
    {
        switch (destination.Document)
        {
            case FormDefinition form:
                // On success only. A refusal is the opposite of a save, and telling a server a document was
                // written when it was not would have it re-read a file that still holds the previous content.
                if (!SerializeFormToFile(form, destination.Path, adoptHeader: announceSave, ownCommand, rewrites))
                    return false;
                if (announceSave)
                    eventBus.Publish(new DocumentSavedEvent(form, null));
                return true;
            case ModuleDefinition module:
                WriteModule(module, destination.Path, adoptHeader: announceSave, ownCommand, rewrites);
                if (announceSave)
                    eventBus.Publish(new DocumentSavedEvent(module.FormPart, module));
                return true;
            case ProjectDefinition project:
                SerializeOnlyProjectToFile(project, destination.Path);
                if (project.Offers.WritesProjectFile && announceSave)
                    eventBus.Publish(new ProjectFileSavedEvent(project));
                return true;
            case ProjectGroupDefinition group:
                var content = RenderGroup(group, destination.Path, pathOf: null);
                var encoded = Vb6TextFile.EncodeDocument(group.Name, content, group.TextEncoding);
                NotingLineEnds(group, Vb6Type?.Type.Format, group.AbsolutePath, destination.Path, encoded, null,
                    () => AtomicWriteText(destination.Path, content, encoded));
                group.AbsolutePath = destination.Path;
                // The group file now lists each loaded project, so each is judged against it after the group goes (#5983).
                foreach (var listed in projectManager.LoadedProjects)
                    if (listed.AbsolutePath is { } listedPath)
                        Listed(listedPath, destination.Path);
                if (destination.Chosen) group.Name = Path.GetFileNameWithoutExtension(destination.Path);
                if (announceSave) eventBus.Publish(new ProjectFileSavedEvent(group));
                Log.Information("ProjectService: Saved group {Path}", group.AbsolutePath);
                return true;
            default:
                throw new ArgumentException($"{HexIDE.IDE.Distribution.DisplayName} does not save a {destination.Document.GetType().Name}.");
        }
    }

    private RenderedFile RenderForm(FormDefinition form, string path) =>
        CompanionHasSomewhere(form.Owner, form.Name, path, FormFormatOf(form.Owner).RenderForm(form, Path.GetFileName(path)));

    // What reads and renders this project's forms. Every read and render of one comes through here, so a project an add-in
    // opened never has a form read or written as a VB6 file.
    private IFormFileFormat FormFormatOf(ProjectDefinition project) => project.FormFormat ?? FormatOf(project);

    // Only VB6's own format, as its project type registered it, is known to decode a companion in the code page the source
    // was read in. Any other format, a project's own form format included, records no outcome, as opening a contributed
    // project records none (#7554).
    private bool? MemberReadOutcome(ProjectDefinition project, bool byteForByte) =>
        project.FormFormat is null && Vb6Type?.Type.Format is { } vb6 && ReferenceEquals(project.Format, vb6) ? byteForByte : null;

    // The format a project's file and members go through: its own, set by whatever opened or made it (#4053), or the IDE's
    // for a project nothing opened. A group, and a file not yet opened, still go through the IDE's until #3411's slice 10b.
    private IProjectFileFormat FormatOf(ProjectDefinition project) => ProjectFormats.Of(project);

    // A module that isn't a VB6 file is served as plain text, whatever its project's format is (#7797).
    private IProjectFileFormat FormatOf(ProjectDefinition project, ModuleDefinition module) => ProjectFormats.Of(project, module);

    // The writer of that format's read-only regions (#4053).
    private IReadOnlyRegionWriter? RegionWriterOf(ProjectDefinition project) => ProjectFormats.WriterOf(project);

    /// <summary>
    /// A module's file as it would be written at <paramref name="path"/>: a UserControl's or PropertyPage's through the format
    /// its project's forms are read with, and any other through its project's format.
    /// </summary>
    private RenderedFile RenderModule(ModuleDefinition module, string path) =>
        DesignerPartOf(module) is not null
            ? CompanionHasSomewhere(module.Owner, module.Name, path, FormFormatOf(module.Owner).RenderDesignerFile(module, Path.GetFileName(path)))
            : FormatOf(module.Owner, module).RenderModule(module, Path.GetFileName(path));

    // An add-in's render with a companion needs somewhere that companion may go: beside the file, and on none of the project's
    // own files. Checked here, with the whole path, so a save that would put it anywhere else stops before it writes anything.
    private RenderedFile CompanionHasSomewhere(ProjectDefinition project, string document, string path, RenderedFile rendered) =>
        project.FormFormat is ContributedFormFormat contributed && rendered.Companion is { Length: > 0 } && CompanionPathOf(project, path) is null
            ? throw contributed.Refused(document, "it rendered a companion, and named nowhere it may go: beside the file, none of the project's own files, "
                + "and no other form's companion")
            : rendered;

    /// <summary>Where a designer file's companion goes, as the format that reads the file names it; null where it has none.</summary>
    private string? CompanionPathOf(ProjectDefinition project, string sourcePath) => FormFormatOf(project).CompanionPath(sourcePath);

    // Through the format of the type that reads group files of this name: VB6's for a .vbg (#3411 slice 10b).
    private string RenderGroup(ProjectGroupDefinition group, string path, Func<object, string?>? pathOf) =>
        (GroupType(path)?.Type.Format
            ?? throw new InvalidOperationException("No registered project type writes project groups."))
            .RenderGroup(path, projectManager.LoadedProjects, projectManager.StartupProject, group.UnknownLines, pathOf);

    public Task<bool> ReloadFormFromDisk(FormDefinition form) => ReloadFormFromDisk(form, new DeserializeErrorSink(localization));

    private async Task<bool> ReloadFormFromDisk(FormDefinition form, DeserializeErrorSink errorSink)
    {
        var before = AsItIs(form);
        if (await ReadFormAgain(form, errorSink) is not { } read || AsItIs(form) != before)
            return false;
        read.Put();
        return true;
    }

    // Reads the form's file, or from movedTo where that is another one now. Nothing changes until what it answers is put in place.
    private async Task<(string Name, Action Put)?> ReadFormAgain(FormDefinition form, DeserializeErrorSink errorSink, string? movedTo = null)
    {
        var path = movedTo ?? form.AbsolutePath;
        // Judged as its companion is below: a reload can follow a dialog, the conflict question or the shared-copy one,
        // and the member's folder can become a link to another computer while it is open; File.Exists goes through it (#7147).
        if (path is null || !ProjectPathReach.Exists(path, ChosenFilesDirectory(form.Owner)))
            return null;

        var project = form.Owner;
        var reader = FormFormatOf(project);

        // The designer file is read FIRST: its cited offsets are what partition the companion, so the
        // companion cannot be parsed without it. See FrxDeserializer.
        var (source, sourceBytes, sourceEncoding, byteForByte) = await ReadSourceAsync(path, movedTo is null ? form.TextEncoding : null);
        if (byteForByte)
        {
            Log.Warning("Reload: {Path} could not be read in code page {CodePage}; read byte for byte", path, HostAnsi.CodePage);
            await ReportReadByteForByte([Path.GetFileName(path)]);
        }

        var companion = await ReadCompanion(path, reader, ChosenFilesDirectory(project));
        var fresh = reader.ReadForm(project, source, companion?.Bytes, sourceEncoding, byteForByte, errorSink);
        if (fresh is null)
            return null;
        return (fresh.Name, () =>
        {
            // An ordinary reload leaves the path alone: a Save As can have changed it while the old file was read.
            if (movedTo is not null)
            {
                KeepListing(form, project, form.AbsolutePath, path);
                form.AbsolutePath = path;
            }
            // Only now. A file the form wasn't taken from isn't the one it was last read from, and a save has to ask before it
            // writes over it (#8538).
            RecordRead(path, sourceBytes);
            if (companion is { } readCompanion)
                RecordRead(readCompanion.Path, readCompanion.Bytes);

            form.TextEncoding = sourceEncoding;
            form.ReadByteForByte = MemberReadOutcome(project, byteForByte);
            form.UpdateCode(fresh.Code);
            form.UpdateComponents(fresh.Components);
            // The verdict comes from the file too. Adopting only code and components left the banner describing
            // the version that was on disk when the form was first opened.
            form.AdoptFidelityState(fresh);
            SnapshotRenderBaseline(form);
        });
    }

    // A module's text as the kind of file it is, where an add-in's type opened its project; null for any other, and for a designer's
    // file, which its type's own forms read.
    private ContributedModuleText? ReadContributed(ProjectDefinition project, ModuleKind kind, string path, byte[] bytes,
        Vb6TextEncoding? lastReadIn) =>
        kind is ModuleKind.StandardModule or ModuleKind.ClassModule && ContributedProjects.TypeThatOpened(project) is { } type
            ? contributed.ReadModule(type, path, bytes, lastReadIn, HostAnsi)
            : null;

    // Asked before its file is read and once more after that: what was typed in between, nobody has given up (#9081).
    private string AsItIs(object member)
    {
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());
        return StateOf(member);
    }

    public Task<bool> ReloadModuleFromDisk(ModuleDefinition module) => ReloadModuleFromDisk(module, new DeserializeErrorSink(localization));

    private async Task<bool> ReloadModuleFromDisk(ModuleDefinition module, DeserializeErrorSink errorSink)
    {
        var before = AsItIs(module);
        if (await ReadModuleAgain(module, errorSink) is not { } put || AsItIs(module) != before)
            return false;
        put();
        return true;
    }

    // As ReadFormAgain.
    private async Task<Action?> ReadModuleAgain(ModuleDefinition module, DeserializeErrorSink errorSink, string? movedTo = null)
    {
        var path = movedTo ?? module.AbsolutePath;
        // Judged as ReloadFormFromDisk judges a form (#7147).
        if (path is null || !ProjectPathReach.Exists(path, ChosenFilesDirectory(module.Owner)))
            return null;

        var lastReadIn = movedTo is null ? module.TextEncoding : null;
        var (source, sourceBytes, sourceEncoding, byteForByte) = await ReadSourceAsync(path, lastReadIn);
        var contributedText = ReadContributed(module.Owner, module.Kind, path, sourceBytes, lastReadIn);
        if (contributedText is not null)
            (source, sourceEncoding, byteForByte) = (contributedText.Text, contributedText.Encoding, contributedText.ByteForByte);
        if (byteForByte)
        {
            Log.Warning("Reload: {Path} could not be read in code page {CodePage}; read byte for byte", path, HostAnsi.CodePage);
            await ReportReadByteForByte([Path.GetFileName(path)]);
        }
        // A designer the reader refuses leaves the member as it was. Its code taken alone would hold the whole new file.
        var designer = module.Kind is ModuleKind.UserControl or ModuleKind.PropertyPage;
        FormDefinition? fresh = null;
        (string Path, byte[] Bytes)? companion = null;
        if (designer)
        {
            var reader = FormFormatOf(module.Owner);
            companion = await ReadCompanion(path, reader, ChosenFilesDirectory(module.Owner));
            fresh = reader.ReadDesignerPart(module, source, companion?.Bytes, sourceEncoding, byteForByte, errorSink);
            if (fresh is null && module.FormPart is not null)
                return null;
        }
        return () =>
        {
            if (movedTo is not null)
            {
                KeepListing(module, module.Owner, module.AbsolutePath, path);
                module.AbsolutePath = path;
                if (module.FormPart is { } part)
                    part.AbsolutePath = path;
            }
            if (companion is { } readCompanion)
                RecordRead(readCompanion.Path, readCompanion.Bytes);
            // Only now, as for a form (#8538).
            RecordRead(path, sourceBytes);
            // Decided again with the new text, and kept until the next read (#7797).
            if (contributedText is not null)
            {
                var couldBeSaved = module.CanSaveFaithfully;
                module.IsPlainText = contributedText.IsPlainText;
                module.ForgetRefusalByFormat();
                if (contributedText.IsUtf16) ContributedProjects.MarkUtf16(module, localization);
                if (module.CanSaveFaithfully != couldBeSaved) eventBus.Publish(new ModuleReadOnlyChangedEvent(module));
            }
            var (preservedHeader, reloadedBody) = FormatOf(module.Owner, module).SplitModule(source, module.Kind);

            module.TextEncoding = sourceEncoding;
            // A designer's outcome speaks for its companion text, so it is recorded only once its half is replaced below (#6953).
            module.ReadByteForByte = designer ? null : MemberReadOutcome(module.Owner, byteForByte);
            module.RecordOriginalHeader(preservedHeader);

            module.UpdateCode(reloadedBody);

            if (fresh != null)
            {
                module.ReadByteForByte = MemberReadOutcome(module.Owner, byteForByte);
                // StripHeader above is a no-op for these kinds, so Code still holds the whole file.
                module.UpdateCode(fresh.Code);
                if (module.FormPart is { } existing)
                {
                    // Update the existing FormPart in place so an open designer's reference stays valid
                    // (the designer's FormEditViewModel.FormDefinition points at this instance).
                    existing.UpdateCode(fresh.Code);
                    existing.UpdateComponents(fresh.Components);
                    existing.AdoptFidelityState(fresh);
                }
                else
                {
                    fresh.AbsolutePath = path;
                    module.UpdateFormPart(fresh);
                }
            }

            // In a restore the backup says the name, and the file's isn't waited for (#8587).
            TakeNameInFile(module, movedTo is not null ? null : designer ? module.FormPart?.Name
                : FormatOf(module.Owner, module).ModuleNameFor(module.Name, preservedHeader));
        };
    }

    public async Task MakeProject()
    {
        if (archives?.IsActive == true) return;
        if (projectManager.StartupProject == null)
        {
            await windowManager.MessageBox(localization.GetString("Str.MakeProject.NoStartup"), icon: MessageBoxIcon.Information);
            return;
        }

        await MakeProject(projectManager.StartupProject);
    }

    public async Task EditProjectProperties(ProjectDefinition project)
    {
        if (await RefusedSettings(project, project.Offers.SetsProperties, "Str.ContributedProject.PropertiesReadOnly"))
            return;
        var vm = new ProjectPropertiesViewModel(project, proposed =>
            !ProjectNaming.IsValidName(proposed)
                ? string.Format(localization.GetString("Str.Naming.Msg.NotAVb6Name"), proposed)
            : ProjectNaming.IsProjectNameTaken(projectManager.LoadedProjects, proposed, project)
                ? string.Format(localization.GetString("Str.Naming.Msg.ProjectNameTaken"), proposed)
            : null, localization, generalPropertiesOnly: !project.Offers.SetsTypeAndStartup);
        if (!await windowManager.ShowDialog(vm))
            return;

        vm.Apply(project);
    }

    public async Task EditProjectReferences(ProjectDefinition project)
    {
        if (await RefusedSettings(project, project.Offers.SetsReferences, "Str.ContributedProject.ReferencesReadOnly"))
            return;
        var vm = new ReferencesViewModel(project, referenceLibraryService, windowManager, localization);
        if (!await windowManager.ShowDialog(vm))
            return;
        vm.Apply(project);
    }

    // A setting the project's type doesn't offer is kept where HexIDE never writes it: a change made here would be lost
    // on close, unprompted, or overwritten by the add-in's next report.
    private async Task<bool> RefusedSettings(ProjectDefinition project, bool offered, string refusalKey)
    {
        if (offered)
            return false;
        await windowManager.MessageBox(
            string.Format(localization.GetString(refusalKey), project.Name, project.ContributorTitle),
            icon: MessageBoxIcon.Information);
        return true;
    }

    public async Task EditProjectComponents(ProjectDefinition project)
    {
        if (await RefusedSettings(project, project.Offers.SetsComponents, "Str.ContributedProject.ComponentsReadOnly"))
            return;
        var vm = new ComponentsViewModel(project, componentRegistry, windowManager, localization);
        await windowManager.ShowDialog(vm);
    }

    public async Task MakeProjectGroup()
    {
        // Only what something loaded can make is offered, as File > Make is offered only for such a project (#5621).
        var dialog = new MakeProjectGroupViewModel([.. projectManager.LoadedProjects.Where(contributed.Makers.Makes)]);
        if (!await windowManager.ShowDialog(dialog))
            return;

        var selected = dialog.Projects.Where(dialog.SelectedProjects.Contains).Select(item => item.Project).ToList();
        // Begun before the question below, so an automation caller sees it asked. The first project's Make goes on with it.
        MakeOutcomes.Make? begun = MakeOutcomes.Begin();
        MakeOutcomes.Make Next()
        {
            var next = begun ?? MakeOutcomes.Begin();
            begun = null;
            return next;
        }

        // With the default options no save dialog shows where a program goes. So where all of them go is settled in one
        // question, before the first is built, and each is judged again as it's about to be written.
        var agreed = new ProgramPlaces.Agreed();
        if (dialog.UseDefaultBuildOptions && !builds.IsHeld
            && await places.MayWriteAsync(ProgramsOf(selected), agreed, begun) is var answer and not ProgramPlaces.Answer.Yes)
        {
            begun.NotMade(Declined(answer), false);
            return;
        }

        foreach (var project in selected)
        {
            var directory = string.IsNullOrEmpty(project.AbsolutePath) ? null : Path.GetDirectoryName(project.AbsolutePath);
            // VB6's unsaved-project case is unmeasured; keep HexIDE's picker when there is no project folder.
            var useDefault = dialog.UseDefaultBuildOptions && directory is not null;
            string? exePath = null;
            // Where the program goes with no picker is the type's to say, so its maker's (#5621). One withdrawn since the
            // dialog opened reaches Make, which refuses it.
            if (contributed.Makers.For(project) is { } maker)
            {
                (string Field, string Value)? refused = null;
                try
                {
                    if (maker.RefusedProgramType(project)?.Reason == MakeRefusalReason.NoProgram)
                    {
                        await ReportProjectMakesNoProgram(project, Next());
                        continue;
                    }
                    if (useDefault)
                    {
                        refused = maker.RefusedProgramName(project);
                        exePath = refused is null ? maker.ProgramPath(project) : null;
                    }
                }
                catch (Exception e)
                {
                    // A maker that throws is a failed Make, and ends the group as one does.
                    Log.Warning(e, "The maker for {Type} projects threw while preparing to make {Project}", project.ContributedBy, project.Name);
                    Next().NotMade($"Make failed: {e.Message}", true);
                    await windowManager.MessageBox(string.Format(localization.GetString("Str.MakeProject.Failed"), e.Message),
                        icon: MessageBoxIcon.Error);
                    return;
                }
                // The program's name comes from the project, and no picker shows where it would go, so one that isn't a
                // plain file name ends the group as a failure does (#5622).
                if (refused is { } name)
                {
                    Next().NotMade(
                        $"{project.Name}'s program would be written outside its folder: {name.Field} is '{name.Value}', "
                        + "which isn't a file name, so nothing was written", true);
                    await windowManager.MessageBox(string.Format(localization.GetString("Str.Naming.Msg.NotAFileName"),
                        project.Name, name.Field, name.Value), icon: MessageBoxIcon.Information);
                    return;
                }
            }
            try
            {
                await MakeProjectAsync(project, exePath, directory, null, exePath is null ? null : agreed, Next());
            }
            catch (Exception)
            {
                // Make already reports a failure or refusal. Cancel and failure both end the group build.
                return;
            }
        }
    }

    /// <summary>The programs a group make would write with its default options. One its own Make refuses is left out, and that
    /// Make says why at its turn.</summary>
    private List<ProgramPlaces.Program> ProgramsOf(IEnumerable<ProjectDefinition> projects)
    {
        var programs = new List<ProgramPlaces.Program>();
        foreach (var project in projects)
        {
            try
            {
                if (project.AbsolutePath is not { } projectFile || contributed.Makers.For(project) is not { } maker
                    || maker.RefusedProgramType(project)?.Reason == MakeRefusalReason.NoProgram
                    || maker.RefusedProgramName(project) is not null)
                    continue;
                var program = maker.ProgramPath(project);
                if (maker.Unavailable(program) is null)
                    programs.Add(ProgramOf(project, projectFile, program, maker.WrittenBeside(program),
                        contributed.Toolchains.PackagingToolchainFor(project)));
            }
            catch (Exception e)
            {
                Log.Debug(e, "Where {Project}'s program goes couldn't be found before the group was made", project.Name);
            }
        }
        return programs;
    }

    private ProgramPlaces.Program ProgramOf(ProjectDefinition project, string projectFile, string program,
        IEnumerable<string> beside, IProjectToolchain? toolchain)
    {
        var owner = toolchain is null ? null : contributed.Toolchains.OwnerIdOf(toolchain);
        var id = toolchain?.Id;
        return new ProgramPlaces.Program(project.Name, projectFile, [program, .. beside],
            file => owner is not null && id is not null && runRecords.IsLastMade(projectFile, file, owner, id));
    }

    // Why a make whose program's place was declined wrote nothing, for its outcome.
    private static string Declined(ProgramPlaces.Answer answer) =>
        answer == ProgramPlaces.Answer.NoToOtherComputer
            ? "a program would be written to a folder on another computer, and the developer said No, so nothing was written"
            : "the developer said No to where the project file puts a program, or to replacing what is there, so nothing was written";

    public Task MakeProject(ProjectDefinition projectDefinition, string? exePath = null, string? startIn = null,
        IProjectToolchain? toolchain = null)
    {
        if (toolchain is not null && !ProjectToolchains.BuildsPackagedCopy(toolchain))
            throw new ArgumentException("The selected toolchain cannot build a packaged copy of the project.", nameof(toolchain));

        // Begun before the first await, so an automation caller that ran the menu command knows a Make started (#2671).
        // A path given here was shown by no save dialog, so where it leads is asked about as a group's is.
        return MakeProjectAsync(projectDefinition, exePath, startIn, toolchain, exePath is null ? null : new ProgramPlaces.Agreed(),
            MakeOutcomes.Begin());
    }

    /// <param name="agreed">What was agreed about where the program goes, when no save dialog shows it; null when one will.</param>
    private async Task MakeProjectAsync(ProjectDefinition projectDefinition, string? exePath, string? startIn,
        IProjectToolchain? toolchain, ProgramPlaces.Agreed? agreed, MakeOutcomes.Make make)
    {
        // One build at a time (#7549). A Make while another build runs could write over the program that build is about to
        // start, which it would then start and record as its own. Refused as a cancel is, so a group build ends here too.
        if (!builds.TryEnter())
        {
            make.NotMade($"another build is running, so {projectDefinition.Name} wasn't made and nothing was written", false);
            eventBus.Publish(new StatusMessageEvent(localization.GetString("Str.StatusBar.BuildInProgress")));
            throw new OperationCanceledException();
        }
        try
        {
            // The warning every other save shows. The refusal is an OperationCanceledException, so it then leaves
            // through the cancellation arm below. A form or the project file used to reach the fatal-error box
            // instead, with .NET's message in place of the document and the code page.
            await WithSaveRefusals(() => MakeProjectInternal(projectDefinition, make, exePath, startIn, toolchain, agreed), refusing: make.NotMade);
        }
        catch (OperationCanceledException)
        {
            // Every refusal said why already, so only a dismissed picker reaches this unexplained.
            make.NotMade("the save dialog was cancelled, so nothing was written", false);
            throw;
        }
        catch (Exception e)
        {
            make.NotMade($"Make failed: {e.Message}", true);
            await windowManager.MessageBox(string.Format(localization.GetString("Str.MakeProject.Failed"), e.Message), icon: MessageBoxIcon.Error);
            throw;
        }
        finally
        {
            builds.Exit();
        }
    }

    private Task ReportProjectMakesNoProgram(ProjectDefinition project, MakeOutcomes.Make make)
    {
        make.NotMade($"{project.Name} builds a library or component and produces no runnable program, so nothing was written", true);
        // Named only where Make with VB6 is offered: a toolchain that can start what it made, installed here (#6812).
        if (contributed.Toolchains.StartingToolchainFor(project) is not { } toolchain)
            return windowManager.MessageBox(
                string.Format(localization.GetString("Str.MakeProject.NoProgramWithoutToolchain"), project.Name),
                icon: MessageBoxIcon.Information);

        var menuPath = ToolchainMenuHeaders.MakeWithPath(contributed.Toolchains, project, toolchain, localization);
        return windowManager.MessageBox(string.Format(localization.GetString("Str.MakeProject.NoProgram"), project.Name, menuPath),
            icon: MessageBoxIcon.Information);
    }

    private async Task MakeProjectInternal(ProjectDefinition projectDefinition, MakeOutcomes.Make make, string? exePath,
        string? startIn, IProjectToolchain? toolchain, ProgramPlaces.Agreed? agreed)
    {
        // Make writes the project's own file into the package, which for a project an add-in read would be a .vbp
        // in place of the file the add-in owns.
        if (!projectDefinition.Offers.Makes)
        {
            make.NotMade($"{projectDefinition.Name} is opened by the {projectDefinition.ContributedBy} add-in, so {HexIDE.IDE.Distribution.DisplayName} doesn't make it", true);
            await windowManager.MessageBox(string.Format(localization.GetString("Str.ContributedProject.NotMade"),
                projectDefinition.Name, projectDefinition.ContributorTitle), icon: MessageBoxIcon.Information);
            throw new OperationCanceledException();
        }

        // What makes the program is the type's maker, registered by its provider (#5621). With none, File > Make is greyed,
        // as F5 is with no run engine, so only a direct call reaches this, and it's logged as F5's is.
        if (contributed.Makers.For(projectDefinition) is not { } maker)
        {
            var type = projectDefinition.ContributedBy ?? Vb6ProjectType.Id;
            Serilog.Log.Warning("{Project} was not made: nothing loaded makes {Type} projects", projectDefinition.Name, type);
            make.NotMade($"nothing loaded makes {type} projects, so {projectDefinition.Name} wasn't made", false);
            throw new OperationCanceledException();
        }

        if (maker.RefusedProgramType(projectDefinition)?.Reason == MakeRefusalReason.NoProgram)
        {
            await ReportProjectMakesNoProgram(projectDefinition, make);
            throw new OperationCanceledException();
        }

        if (OperatingSystem.IsBrowser())
        {
            make.NotMade("a program can't be made in the browser", true);
            await windowManager.MessageBox(localization.GetString("Str.MakeProject.Browser"), icon: MessageBoxIcon.Information);
            throw new OperationCanceledException();
        }

        // What builds it is the type's first toolchain that builds from the copy this packages, registered by its provider
        // (#6812): for VB6's, HexIDE's runner. One that builds the project in place is never handed this request, since it
        // skips that make's checks of the program's name and folder. With none, the make fails as a build that throws does.
        var typeId = projectDefinition.ContributedBy ?? Vb6ProjectType.Id;
        toolchain ??= contributed.Toolchains.PackagingToolchainFor(projectDefinition)
            ?? throw new InvalidOperationException(contributed.Toolchains.For(projectDefinition).Count == 0
                ? $"nothing loaded builds {typeId} projects, so {projectDefinition.Name} wasn't made."
                : $"nothing loaded builds {typeId} projects from a copy File > Make packages, so {projectDefinition.Name} wasn't made.");

        // A build that may run the project's code asks about code from outside this computer first, as F5 does, and a No
        // makes nothing (#6812). Asked before anything is written. HexIDE's runner runs none, so it's never asked for it.
        if (ProjectToolchains.RunsCode(toolchain) && !await TrustedToBuildAsync(projectDefinition, make))
            throw new OperationCanceledException();

        eventBus.Publish(new ApplyAllUnsavedChangesEvent());

        // Named now and created only once there is something to put in it.
        var tempPath = Path.Join(Path.GetTempPath(), "hexide-make-" + Guid.NewGuid().ToString("N"));

        // A form or module HexIDE cannot reproduce is refused before the picker too, as Save As refuses it, and
        // every one is named at once. The write loop below still refuses one that becomes unfaithful while the
        // picker is open.
        //
        // First, though, a member whose name would put its file outside the folder being packaged: the name is the file's,
        // and a project from elsewhere chooses it (#5622). The write loop below confines each file too.
        if (MemberFileOutside(projectDefinition, tempPath) is { } outside)
        {
            make.NotMade($"{outside}'s file would be written outside the folder Make packages, so nothing was written", true);
            await windowManager.MessageBox(string.Format(localization.GetString("Str.Naming.Msg.NotAFileName"),
                projectDefinition.Name, "VB_Name", outside), icon: MessageBoxIcon.Information);
            throw new OperationCanceledException();
        }

        if (projectDefinition.Forms.Cast<object>().Concat(projectDefinition.Modules).Where(RefusesUnfaithful).ToList()
            is { Count: > 0 })
        {
            make.NotMade(Unfaithful(), true);
            await ReportRefusedSaves();
            throw new OperationCanceledException();
        }

        // Every file the package will hold is checked against its code page BEFORE the developer is asked
        // where to put the program, for the reason the faithful-save gate sits above the Save As picker: the
        // question is wasted if the answer will never be used. No source file's content depends on where the
        // program goes. Above the standalone-runtime check too, which also makes this reachable in a test.
        //
        // Each is checked in its OWN encoding, which is what the loop below writes it in. The project file's
        // own name is not in its text, so the name the program will give it is not needed yet.
        IReadOnlyList<Destination> SourcesToPackage() =>
        [
            .. projectDefinition.Forms.Select(form =>
                new Destination(form, Path.Join(tempPath, MemberFile(form)))),
            .. projectDefinition.Modules.Select(module =>
                new Destination(module, Path.Join(tempPath, MemberFile(module)))),
            new Destination(projectDefinition, Path.Join(tempPath, projectDefinition.Name + ".vbp"))
        ];
        var sources = SourcesToPackage();
        EnsureQuotedTextCanBeSaved(sources);
        EnsureEncodable(sources);

        if (exePath is null)
        {
            make.Reached(MakeOutcomes.Stage.AtPicker);
            exePath = await ChooseSavePath(new FilePickerSaveOptions()
            {
                // Null, not empty, where a program has no extension: an empty one leaves its dot behind the name (#8765).
                DefaultExtension = OperatingSystem.IsWindows() ? "exe" : null,
                SuggestedFileName = Suggest(projectDefinition.Name + (OperatingSystem.IsWindows() ? ".exe" : "")),
                FileTypeChoices = OperatingSystem.IsWindows() ? [new("Windows EXE") { Patterns = ["*.exe"] }] : [new(localization.GetString("Str.FilePicker.AllFiles")) { Patterns = ["*.*"] }]
            }, directory: startIn, make: make);
        }

        if (exePath == null)
            throw new OperationCanceledException();

        make.Reached(MakeOutcomes.Stage.Writing);
        // The maker says why this machine can't make the program, as one of the reasons the IDE words itself: for VB6's,
        // that there's no standalone runner for the platform, or none beside the IDE.
        if (maker.Unavailable(exePath) is { } unavailable)
        {
            var (whyNot, text) = unavailable.Reason switch
            {
                MakeRefusalReason.RuntimeNotFound => (
                    $"the standalone runner, {unavailable.Runner}, isn't in {unavailable.Folder}, so nothing was written to {exePath}, "
                    + "which the save dialog gave",
                    string.Format(localization.GetString("Str.MakeProject.RuntimeNotFound"), unavailable.Folder, unavailable.Runner)),
                MakeRefusalReason.ProgramIsArchive => (
                    $"{exePath} would be its own archive, so nothing was written",
                    string.Format(localization.GetString("Str.MakeProject.ProgramIsArchive"), exePath)),
                _ => (HexIDE.IDE.Distribution.DisplayName + " has no standalone runner for this platform, so nothing was written",
                    localization.GetString("Str.MakeProject.UnsupportedPlatform")),
            };
            make.NotMade(whyNot, true);
            await windowManager.MessageBox(text, icon: MessageBoxIcon.Information);
            throw new OperationCanceledException();
        }

        // The picker only confirms the program; what the maker writes beside it is asked about here (#2504), such as VB6's
        // archive of the project.
        var beside = maker.WrittenBeside(exePath);
        // No save dialog showed the path, so where the program and what goes beside it land is judged, and asked about unless
        // it was agreed and nothing has changed since.
        ProgramPlaces.Program? placed = null;
        if (agreed is not null && projectDefinition.AbsolutePath is { } ownFile)
        {
            placed = ProgramOf(projectDefinition, ownFile, exePath, beside, toolchain);
            if (await places.MayWriteAsync([placed], agreed, make) is var answer and not ProgramPlaces.Answer.Yes)
            {
                make.NotMade(Declined(answer), false);
                throw new OperationCanceledException();
            }
            make.Reached(MakeOutcomes.Stage.Writing);
        }
        // Not before the question about where it goes: that can be another computer.
        if (beside.Prepend(exePath).FirstOrDefault(ProgramInUse.IsOpen) is { } open)
        {
            make.NotMade($"{open} is still open, so it can't be replaced and nothing was written", true);
            await windowManager.MessageBox(string.Format(localization.GetString("Str.MakeProject.ProgramIsOpen"), open),
                icon: MessageBoxIcon.Information);
            throw new OperationCanceledException();
        }
        // Nobody needs asking about what this project's last Make wrote there, if it's still as it was (#8772).
        bool Ours(string file) => projectDefinition.AbsolutePath is { } of && contributed.Toolchains.OwnerIdOf(toolchain) is { } owner
            && runRecords.IsLastMade(of, file, owner, toolchain.Id);
        foreach (var other in placed is null ? beside.Where(file => File.Exists(file) && !Ours(file)) : [])
        {
            // Make waits on the question, and an automation caller is told so (#2718). A No used to leave through the
            // cancelled-picker arm, and was reported as a save dialog cancelled.
            make.Asking(other);
            if (await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.Tool.ProtocolInspector.ReplaceFiles"), other),
                    buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Warning,
                    layout: MessageBoxLayout.SecondButtonDefault) != MessageBoxResult.Yes)
            {
                make.NotMade($"replacing {other}, which was already there, was declined, so nothing was written", false);
                throw new OperationCanceledException();
            }
            make.Reached(MakeOutcomes.Stage.Writing);
        }

        var exeFileName = Path.GetFileNameWithoutExtension(exePath);

        // Recheck after the picker and replacement questions, before staging any of the project's sources.
        EnsureQuotedTextCanBeSaved(SourcesToPackage());
        FilePermissions.CreateOwnFolder(tempPath);

        var originalAbsolutePath = projectDefinition.AbsolutePath;
        var originalFormPaths = projectDefinition.Forms.Select(x => (x, x.AbsolutePath)).ToList();
        // Modules are repointed and restored exactly as forms are. They used not to be written at ALL, and
        // because the .vbp records every item by AbsolutePath, leaving them on their original paths made
        // ProjectSerializer emit each one relative to the TEMP directory — producing lines like
        // `Module1; ..\..\..\Users\me\Projects\Real\Module1.bas`. So the package both omitted every .bas,
        // .cls, .ctl and .pag and published the layout of the developer's source tree. (#149)
        var originalModulePaths = projectDefinition.Modules.Select(x => (x, x.AbsolutePath)).ToList();
        var originalDesignerPaths = projectDefinition.Modules.Select(DesignerPartOf).OfType<FormDefinition>()
            .Select(x => (x, x.AbsolutePath)).ToList();

        // try/finally because the restore below is not bookkeeping — it is the only thing putting the model
        // back after every form has been repointed into a temp directory. Any escape between here and there
        // leaves the whole project pointing at %TEMP%, and the next ordinary Ctrl+S writes there. That was
        // survivable while this block could not fail; a refused form makes it an early exit. (#148)
        var refused = new List<string>();
        var replaced = false;
        foreach (var (member, original) in originalFormPaths.Select(own => ((object)own.x, own.AbsolutePath))
                     .Concat(originalModulePaths.Select(own => ((object)own.x, own.AbsolutePath))))
            ownPaths[member] = original;
        try
        {
            foreach (var form in projectDefinition.Forms)
                if (!SerializeFormToFile(form, Confined(tempPath, MemberFile(form)),
                        adoptHeader: false))
                    refused.Add(form.Name);

            // Modules too. SaveModuleCore rather than SaveModule, because this is a batch: a refusal is
            // banked and reported once below, with the forms', rather than one dialog per module.
            //
            // The path is assigned first so the picker is never reached — a Make must not stop to ask where
            // to put a file, and a module that has never been saved still belongs in the package.
            foreach (var module in projectDefinition.Modules)
            {
                module.AbsolutePath = Confined(tempPath, MemberFile(module));
                // announceSave: false — this writes a COPY into a temporary directory and restores every
                // AbsolutePath in the finally below. The developer's files are untouched, so announcing a
                // save here would report one that never happened, and point a server at a path that is
                // about to be deleted. (Forms take SerializeFormToFile directly and never reach the save
                // core, so only this half needs saying.)
                if (!await SaveModuleCore(module, saveAs: false, announceSave: false))
                    refused.Add(module.Name);
            }

            // Abort the whole Make rather than package a project whose .vbp names a form that was never
            // written. Omitting the form silently produces an archive that fails on open, at a remove from
            // the cause; refusing costs nothing, because the source project has not been touched.
            if (refused.Count > 0)
            {
                foreach (var name in refused)
                    RecordRefusal(name);
                make.NotMade(Unfaithful(), true);
                await ReportRefusedSaves();
                throw new OperationCanceledException();
            }

            var projectFile = Path.Join(tempPath, Path.ChangeExtension(exeFileName, "vbp"));
            SerializeOnlyProjectToFile(projectDefinition, projectFile, includeRelatedDocuments: false);

            // The toolchain builds the program from the written sources while the members still point at them, which the
            // finally below undoes. One that throws, fails, or runs too long fails the Make, which is never reported as
            // made (#5621, #6812).
            // Judged once more, with nothing asked while the members point at the copies: a folder can have become a link, or a
            // file come, since the answer. The finally below puts the members back before anything is shown.
            if (placed is not null && places.ChangedSince(agreed!, placed) is { } changed)
                throw new InvalidOperationException(string.Format(localization.GetString("Str.Dialog.ProgramPlace.Changed"),
                    CodeTrust.Shown(changed, most: 1024)));
            replaced = File.Exists(exePath);
            var built = await toolchain.BuildAsync(new ToolchainBuildRequest(projectDefinition, projectFile, exePath, tempPath,
                kept => Log.Warning("Make kept {Project}'s previous program as {Recovery}", projectDefinition.Name, kept)));
            if (built is null)
                throw new InvalidOperationException("the build ran too long and was stopped.");
            if (!built.Succeeded)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(built.Output) ? "the build failed." : built.Output);
        }
        finally
        {
            // vvv this is a bad design. TODO a better way to handle paths
            projectDefinition.AbsolutePath = originalAbsolutePath;
            foreach (var (form, original) in originalFormPaths)
                form.AbsolutePath = original;
            foreach (var (module, original) in originalModulePaths)
                module.AbsolutePath = original;
            foreach (var (designer, original) in originalDesignerPaths)
                designer.AbsolutePath = original;
            ownPaths.Clear();

            try { Directory.Delete(tempPath, true); } catch { /* best effort — the temp dir is disposable */ }
        }

        // Kept so that making it again replaces its own files unasked. Off the UI thread, since the program is hashed whole.
        if (projectDefinition.AbsolutePath is { } madeFor && contributed.Toolchains.OwnerIdOf(toolchain) is { } owner)
        {
            string[] written = [exePath, .. beside];
            var id = toolchain.Id;
            await Task.Run(() => runRecords.RecordMade(madeFor, written, owner, id));
        }
        make.Made(exePath, beside.Count > 0 ? beside[0] : exePath, replaced);
    }

    /// <summary>
    /// The file a member is written to when its name chooses one. A name Windows keeps for a device, such as <c>CON</c>, is
    /// one VB6 makes a program with, so its file is <c>_CON.bas</c> rather than refused (#5629). No VB name starts with "_",
    /// so no other member has that file.
    /// </summary>
    private static string MemberFile(string name, string extension) =>
        (ConfinedPath.IsDeviceName(name) ? "_" : "") + name + "." + extension;

    private static string MemberFile(FormDefinition form) => MemberFile(form.Name, ProjectFormats.Of(form.Owner).FormExtension);

    private static string MemberFile(ModuleDefinition module) =>
        module is { IsPlainText: true, AbsolutePath: { } path } ? Path.GetFileName(path) : MemberFile(module.Name, ExtensionOf(module));

    // A plain module's file has the extension it came with, since nothing else says what its language's files are called (#7797).
    private static string ExtensionOf(ModuleDefinition module) =>
        module is { IsPlainText: true, AbsolutePath: { } path } ? Path.GetExtension(path).TrimStart('.')
            : ProjectFormats.Of(module.Owner, module).MemberExtension(module.Kind);

    /// <summary>
    /// The name of the first form or module of <paramref name="project"/> whose file, named after it, would land outside
    /// <paramref name="folder"/>, or null when none would (#5622).
    /// </summary>
    private static string? MemberFileOutside(ProjectDefinition project, string folder) =>
        project.Forms.Select(form => (form.Name, File: MemberFile(form)))
            .Concat(project.Modules.Select(module =>
                (module.Name, File: MemberFile(module))))
            .Where(member => ConfinedPath.Join(folder, member.File) is null)
            .Select(member => member.Name)
            .FirstOrDefault();

    /// <summary><paramref name="fileName"/> in <paramref name="folder"/>, or a throw when it would land anywhere else (#5622).</summary>
    private static string Confined(string folder, string fileName) =>
        ConfinedPath.Join(folder, fileName)
        ?? throw new InvalidOperationException($"'{fileName}' isn't a file name, so it would be written outside {folder}.");

    /// <summary>A name for a picker to suggest: <paramref name="fileName"/> when it's a plain file name, and none otherwise (#5622).</summary>
    private static string? Suggest(string fileName) => ConfinedPath.IsFileName(fileName) ? fileName : null;

    /// <summary>Why a Make refused the forms and modules banked for <see cref="ReportRefusedSaves"/>, for its outcome.</summary>
    private string Unfaithful() =>
        $"{HexIDE.IDE.Distribution.DisplayName} can't write {string.Join(", ", refusedThisSave.Select(name =>
            refusedWithReason.TryGetValue(name, out var why) ? $"{name} ({why})" : name))} as they were read, so nothing was written";

    /// <summary>
    /// Whether <paramref name="project"/> holds no code from outside this computer that hasn't been allowed, or the developer
    /// allowed it now (#6812). With no code trust to ask, which only a test makes, it fails closed.
    /// </summary>
    private async Task<bool> TrustedToBuildAsync(ProjectDefinition project, MakeOutcomes.Make make)
    {
        if (trust is null)
        {
            Log.Warning("{Project} was not made: its toolchain's build may run its code, and there's no code trust to ask", project.Name);
            make.NotMade($"{project.Name}'s build may run its code, and nothing could ask whether to trust it, so nothing was written", false);
            return false;
        }
        if (trust.Unapproved(project) is not { Count: > 0 } files)
            return true;
        // The question isn't asked over one already open, so nobody declined this build.
        if (trust.Asking is not null)
        {
            make.NotMade(CodeTrust.AlreadyAsking, false);
            return false;
        }
        make.AskingTrust(files);
        if (await trust.AskAsync(project.Name, files, CodeUse.Build))
        {
            make.Reached(MakeOutcomes.Stage.Started);
            return true;
        }
        make.NotMade($"{project.Name} holds code from outside this computer that its build may run, and the developer said No, "
                     + "so nothing was written", false);
        return false;
    }

    /// <summary>Whether a maker is registered for <paramref name="project"/>'s type, so File > Make offers it (#5621).</summary>
    public bool CanMake(ProjectDefinition? project) => contributed.Makers.Makes(project);

    /// <summary>Raised, on the UI thread, when a maker or a toolchain is registered or withdrawn (#5621, #6812).</summary>
    public event Action? MakersChanged
    {
        add
        {
            contributed.Makers.Changed += value;
            contributed.Toolchains.Changed += value;
        }
        remove
        {
            contributed.Makers.Changed -= value;
            contributed.Toolchains.Changed -= value;
        }
    }

    /// <summary>The makers registered for each project type (#5621), which the IDE's toolchain flow asks too.</summary>
    internal ProjectMakers Makers => contributed.Makers;

    /// <summary>The toolchains registered for each project type (#6812), which File > Make and the VB6 commands build with.</summary>
    internal ProjectToolchains Toolchains => contributed.Toolchains;

    public Task SaveProject(ProjectDefinition project, bool saveAs) =>
        SaveProject(project, saveAs, writeUnchangedMembers: false);

    internal async Task SaveProject(ProjectDefinition project, bool saveAs, bool writeUnchangedMembers)
    {
        project = await ResolveProjectFileTab(project);
        // try/finally so the drain runs even when the batch is abandoned part-way. A dismissed picker throws
        // OperationCanceledException, which skipped the report and left every refusal banked — to surface
        // during the next unrelated save, naming files that were not in it. That is the leak #145 fixed for
        // the lone path and left open here.
        try
        {
            await WithSaveRefusals(() => SaveFiles([.. FilesOf(project, saveAs)], writeUnchangedMembers: writeUnchangedMembers));
        }
        finally
        {
            await ReportRefusedSaves();
        }
        await SaveCarried([project]);
    }

    // Each by itself, once the project is saved: one that can't be, such as a text that its encoding can't hold, says why and stays unsaved, and is no reason to hold
    // up a module (#8779).
    private async Task SaveCarried(IEnumerable<ProjectDefinition> projects)
    {
        foreach (var carried in projects.SelectMany(UnsavedCarried).ToList())
            await carried.SaveBeforeClosingAsync();
    }

    /// <summary>A project's files in the order Save Project writes them: forms, modules, then the project file.</summary>
    private static IEnumerable<(object Document, bool SaveAs)> FilesOf(ProjectDefinition project, bool saveAs) =>
    [
        .. project.Forms.Select(form => ((object)form, false)),
        .. project.Modules.Select(module => ((object)module, false)),
        (project, saveAs)
    ];

    public Task SaveProjectToDirectory(ProjectDefinition project, string directory) => WithSaveRefusals(async () =>
    {
        project = await ResolveProjectFileTab(project);
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());

        // Refused before anything is written, and reported here rather than banked. This method has no drain
        // of its own, so a refusal added to the shared list would sit there and surface during the next
        // unrelated Save Project, naming a file that was not part of it. Throwing keeps the report attached
        // to the operation that caused it, and stops a .vbp being written that names forms which are not
        // beside it. (#148)
        var refused = project.Forms.Where(form => !IsWritable(form)).Select(form => form.Name)
            .Concat(project.Modules.Where(module => !IsWritable(module)).Select(module => module.Name))
            .ToList();
        if (refused.Count > 0)
            throw new InvalidOperationException(
                $"Cannot write this project to {directory}: {HexIDE.IDE.Distribution.DisplayName} cannot reproduce "
              + $"{string.Join(", ", refused)}, so nothing was written.");

        // Each file is named after its member, or the project, and a project from elsewhere chooses those names (#5622).
        var outside = new List<string>();
        if (MemberFileOutside(project, directory) is { } member)
            outside.Add(member);
        if (ConfinedPath.Join(directory, project.Name + ".vbp") is null)
            outside.Add(project.Name);
        if (outside.Count > 0)
            throw new InvalidOperationException(
                $"Cannot write this project to {directory}: the files of {string.Join(", ", outside)} would be written "
              + "outside it, because those names aren't file names, so nothing was written.");

        // Modules as well. Writing the forms and the .vbp but not the modules produced a directory whose
        // project file named .bas, .cls and .ctl files that were not in it — and, because every item is
        // recorded by AbsolutePath, named them by a path back to wherever they had been. (#149)
        //
        // Each file is repointed as it is written, and permanently, unlike Make's: this is "write the project
        // to this directory", so the project genuinely lives there afterwards.
        List<Destination> files =
        [
            .. project.Forms.Select(form => new Destination(form, Path.Join(directory, MemberFile(form)))),
            .. project.Modules.Select(module =>
                new Destination(module, Path.Join(directory, MemberFile(module)))),
            new Destination(project, Path.Join(directory, project.Name + ".vbp"))
        ];
        EnsureQuotedTextCanBeSaved(files);
        EnsureEncodable(files);
        // Before the question about replacing them, which is all that covers them.
        var held = HeldNow([.. files.Select(file => file with { Chosen = true })], new Answers(), new Answers());
        var leads = LeadsOf(files);
        // This HexIDE-only operation has no picker to ask about existing destinations (#2504).
        // Ask once, including companions, before any write or permanent path change.
        var outputs = new List<string>();
        foreach (var file in files)
        {
            outputs.Add(file.Path);
            var designer = file.Document switch
            {
                FormDefinition form => form,
                ModuleDefinition module => DesignerPartOf(module),
                _ => null
            };
            if (designer is null)
                continue;
            var (_, companion) = file.Document is ModuleDefinition moduleDocument
                ? RenderModule(moduleDocument, file.Path)
                : RenderForm(designer, file.Path);
            if ((companion is { Length: > 0 } || designer.CitedCompanionBlobCount > 0) && CompanionPathOf(project, file.Path) is { } companionPath)
                outputs.Add(companionPath);
        }
        var existing = outputs.Where(path => leads[path].IsThere(path)).Select(path => Shown(leads[path].File)).Distinct().ToArray();
        if (existing.Length > 0
            && await windowManager.MessageBox(
                string.Format(localization.GetString("Str.Tool.ProtocolInspector.ReplaceFiles"),
                    string.Join(Environment.NewLine, existing)),
                buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Warning,
                layout: MessageBoxLayout.SecondButtonDefault) != MessageBoxResult.Yes)
            throw new OperationCanceledException();
        var kept = new Answers();
        while (await ResolveSharedSaves(files, interactive: true, kept)) { }
        EnsureHeldOuterAxesUnchanged(files);
        EnsureQuotedTextCanBeSaved(files);
        // HexIDE's own folder for a project with no home yet, or one the developer picked.
        if (directory == project.WorkingDirectory)
            FilePermissions.CreateOwnFolder(directory);
        else
            Directory.CreateDirectory(directory);
        // Not each member's own Save: a member written to a file other than its own has its attribute qualifiers
        // rewritten for that reason alone, as VB6's Save As writes them, and one written back to its own file is a
        // project save's member like any other (RewrittenQualifiers, #273 task 4.4).
        var created = new List<string>();
        string? changed;
        try { changed = WriteBatch(files, held, leads, kept.Saved, created, announceSave: true); }
        finally { await AnnounceCreated(created); }
        foreach (var file in kept.Saved)
            if (MemberPath(file.Document) is not null)
                await UpdateSharedCopies(file);
        if (changed is not null)
            throw RefusalOf(changed);
        if (lspClient is not null)
            await lspClient().WorkspaceChangedAsync();
        lineEndsChanged.Clear();   // --make's own route, with nobody to tell
    });

    public string NextFreeFormName(ProjectDefinition project) =>
        ProjectNaming.NextFreeName(project, "Form", name => IsFileInTheWay(project, name + "." + ProjectFormats.Of(project).FormExtension));

    public string NextFreeModuleName(ProjectDefinition project, ModuleKind kind) =>
        ProjectNaming.NextFreeName(project, ModulePrefix(kind),
            name => IsFileInTheWay(project, name + "." + ProjectFormats.Of(project).MemberExtension(kind)));

    /// <summary>
    /// Whether something is already where a new member's file, <paramref name="fileName"/> in the project's folder,
    /// would go: a file, the binary file beside it, or a line the project file keeps for a member that did not load
    /// and that names it. False for a project whose folder is not chosen yet.
    /// </summary>
    /// <remarks>
    /// The name a new member is given is the file name its first save suggests, so a name whose file is taken would
    /// suggest a stranger's file (#738). Only the suggestion is protected here: nothing is written as a member is
    /// added (#500), and the save's own picker is where a developer, or an automation caller's armed answer, decides
    /// where the file goes.
    /// </remarks>
    private bool IsFileInTheWay(ProjectDefinition project, string fileName)
    {
        // Not ProjectFilesDirectory, which chooses a scratch folder for a project with none: there is nothing in a
        // folder not chosen yet, and asking for a name must not choose one.
        if (ChosenFilesDirectory(project) is not { } dir)
            return false;

        var path = Path.Join(dir, fileName);
        // Only the designer kinds have a binary file. VB6's format names a .frx companion for a .bas or a .cls too.
        return File.Exists(path)
            || Path.GetExtension(fileName).ToLowerInvariant() is ".frm" or ".ctl" or ".pag"
               && CompanionPathOf(project, path) is { } companion && File.Exists(companion)
            || project.PreservedItemLines.Any(line => KeptLineNames(project, line, path));
    }

    // Where a project's type doesn't offer membership, every add is refused here, whichever route reaches it: a member
    // HexIDE added would be one the project file never lists, which the next save writes all the same. A caller with
    // someone to tell is told why; an automation caller is given the reason in the exception.
    private async Task RefuseMembershipChange(ProjectDefinition project, bool interactive)
    {
        if (project.Offers.ChangesMembership)
            return;
        var reason = string.Format(localization.GetString("Str.ContributedProject.MembershipReadOnly"), project.Name,
            project.ContributorTitle);
        if (!interactive)
            throw new InvalidOperationException(reason);
        await windowManager.MessageBox(reason, icon: MessageBoxIcon.Information);
        throw new OperationCanceledException();
    }

    public async Task<FormDefinition> AddNewForm(ProjectDefinition project, string name, bool interactive = true)
    {
        await RefuseMembershipChange(project, interactive);
        var rootClass = await NewRootClass(project, "VB.Form", interactive);
        return await AddNewFormCore(project, name, rootClass, interactive);
    }

    // The class the project's format gives a new root of this type (#3411 slice 2.4f-2). A format that can't make one, or
    // that answers with a class that isn't a root, refuses the add, before anything changes. A caller with someone to tell
    // is told why; an automation caller is given the reason in the exception.
    private async Task<IComponentClass> NewRootClass(ProjectDefinition project, string typeName, bool interactive)
    {
        var rootClass = ProjectFormats.Of(project).NewRootClass(typeName);
        if (rootClass?.PinnedRole() == ComponentRole.Form)
            return rootClass;
        Log.Warning("Not adding a {TypeName} to {Project}: its format gives {Class} as the class of a new one", typeName,
            project.Name, rootClass?.GetType().FullName ?? "none");
        var reason = string.Format(localization.GetString("Str.Project.Msg.FormatCannotMake"), project.Name, typeName);
        if (!interactive)
            throw new InvalidOperationException(reason);
        await windowManager.MessageBox(reason, icon: MessageBoxIcon.Information);
        throw new OperationCanceledException();
    }

    private Task<FormDefinition> AddNewFormCore(ProjectDefinition project, string name, IComponentClass rootClass,
        bool interactive) =>
        WithSaveRefusals(() =>
        {
            var form = FormDefinition.NewForm(project, rootClass, name);
            form.TextEncoding = HostAnsi;
            EnsureNewMemberEncodable(project, form, name + "." + ProjectFormats.Of(project).FormExtension);
            // No file until the project is saved, as in VB6 (#489, #500). The header its first save will write is
            // rendered now and held, so the code window shows what the file will say, and the next refresh has the
            // header it replaces to compare against, as the project template does (#885).
            form.RecordDesignerText(CodeBufferText.DesignerHalfOf(RenderForm(form, name + "." + ProjectFormats.Of(project).FormExtension).Text, form.Code));
            project.AddForm(form);
            return Task.FromResult(form);
        }, interactive);

    public async Task<ModuleDefinition> AddNewModule(ProjectDefinition project, string name, ModuleKind kind,
        bool interactive = true)
    {
        await RefuseMembershipChange(project, interactive);
        if (!contributed.MakesNewModules(project))
        {
            var reason = string.Format(localization.GetString("Str.ContributedProject.NoNewModule"), project.Name);
            if (!interactive)
                throw new InvalidOperationException(reason);
            await windowManager.MessageBox(reason, icon: MessageBoxIcon.Information);
            throw new OperationCanceledException();
        }
        return await WithSaveRefusals(() => Task.FromResult(
            AddNewModuleToProject(project, new ModuleDefinition(project, name, kind) { TextEncoding = HostAnsi })), interactive);
    }

    public Task<ModuleDefinition> AddNewUserControl(ProjectDefinition project, string name, bool interactive = true) =>
        AddNewDesignerModule(project, name, ModuleKind.UserControl, interactive);

    public Task<ModuleDefinition> AddNewPropertyPage(ProjectDefinition project, string name, bool interactive = true) =>
        AddNewDesignerModule(project, name, ModuleKind.PropertyPage, interactive);

    private async Task<ModuleDefinition> AddNewDesignerModule(
        ProjectDefinition project, string name, ModuleKind kind, bool interactive)
    {
        await RefuseMembershipChange(project, interactive);
        var rootClass = await NewRootClass(project, kind == ModuleKind.UserControl ? "VB.UserControl" : "VB.PropertyPage",
            interactive);
        return await AddNewDesignerModuleCore(project, name, kind, rootClass, interactive);
    }

    private Task<ModuleDefinition> AddNewDesignerModuleCore(
        ProjectDefinition project, string name, ModuleKind kind, IComponentClass rootClass, bool interactive) =>
        WithSaveRefusals(() =>
        {
            // As VB6 makes one, designer half and Attribute lines alike (#1538).
            var module = ModuleDefinition.NewDesigner(project, name, kind, rootClass);
            module.TextEncoding = HostAnsi;
            return Task.FromResult(AddNewModuleToProject(project, module));
        }, interactive);

    /// <summary>
    /// Adds a module just created to the project. Its file is written by the project's next save, as VB6 writes it
    /// (#489, #500): nothing reaches disk here, and no folder is chosen.
    /// </summary>
    private ModuleDefinition AddNewModuleToProject(ProjectDefinition project, ModuleDefinition module)
    {
        var fileName = MemberFile(module);
        EnsureNewMemberEncodable(project, module, fileName);
        // The header the code window will show, rendered as the first save will write it and held from now, as a
        // new form's and a template member's are (#885). Without it a brand-new UserControl or PropertyPage opens
        // with no designer block.
        DesignerPartOf(module)?.RecordDesignerText(
            CodeBufferText.DesignerHalfOf(RenderModule(module, fileName).Text, module.Code));
        project.AddModule(module);
        return module;
    }

    /// <summary>
    /// Refuses a new member whose name its code page cannot hold, before a folder is chosen, a directory
    /// created or anything added, so a refused name leaves nothing behind.
    /// </summary>
    /// <param name="fileName">The file the member will be written to. Its own text depends on nothing else
    /// about where that is.</param>
    private void EnsureNewMemberEncodable(ProjectDefinition project, object member, string fileName)
    {
        // Rendered whole, in the encoding it will be written in: the name reaches the Begin line, the
        // Attribute VB_Name line and a new form's Caption.
        EnsureEncodable([new Destination(member, fileName)]);
        // The next Save Project names it in the project file too, as `Module=Name; Name.bas` or
        // `Form=Name.frm`, in the project's code page. That file is the one that cannot hold it then, so the
        // refusal names the project.
        Vb6TextFile.EncodeDocument(project.Name, fileName, project.TextEncoding);
    }

    /// <summary>
    /// Whether a name a file asked for can be used in a project, and why not when it cannot.
    /// </summary>
    /// <remarks>
    /// Checked at adoption rather than left for the build. VB6 refuses a project whose form and module
    /// share a name with <c>Name conflicts with existing module, project, or object library</c> and does
    /// not say which two conflicted; refusing here can, and does.
    /// </remarks>
    private static AdoptionRefusal CheckAdoptedName(ProjectDefinition project, string name) =>
        !ProjectNaming.IsValidName(name) ? AdoptionRefusal.NameNotValid
        : ProjectNaming.IsNameTaken(project, name) ? AdoptionRefusal.NameTaken
        : AdoptionRefusal.None;

    public async Task<Adopted<FormDefinition>> AddExistingForm(ProjectDefinition project, string absolutePath) =>
        (await ReadExistingForm(project, absolutePath)).Adopt(true);

    // Reads the file. Nothing changes until it's adopted, which refuses a name that isn't free if asked to.
    private async Task<(string? Name, Func<bool, Adopted<FormDefinition>> Adopt)> ReadExistingForm(ProjectDefinition project, string absolutePath)
    {
        await RefuseMembershipChange(project, interactive: true);
        var (source, bytes, sourceEncoding, byteForByte) = await ReadSourceAsync(absolutePath);

        // Form text before companion: the .frm's cited offsets partition the .frx.
        var reader = FormFormatOf(project);
        var companion = await ReadCompanion(absolutePath, reader, ChosenFilesDirectory(project));
        var form = reader.ReadForm(project, source, companion?.Bytes, sourceEncoding, byteForByte, new DeserializeErrorSink(localization));
        if (form == null)
            return (null, _ => Adopted<FormDefinition>.Unreadable());

        var name = form.Name;
        return (name, nameMustBeFree =>
        {
            // The form's own name, off its designer line, checked before anything is recorded: a refused form
            // must leave the project and the baseline store exactly as it found them.
            if (nameMustBeFree && CheckAdoptedName(project, name) is var refusal && refusal != AdoptionRefusal.None)
                return Adopted<FormDefinition>.Refused(refusal, name);

            // Recorded only once the parse succeeded. A baseline for a form that was never added would leave
            // the dirty check answering about a file the project does not carry.
            RecordRead(absolutePath, bytes);
            if (companion is { } readCompanion)
                RecordRead(readCompanion.Path, readCompanion.Bytes);
            form.AbsolutePath = absolutePath;
            form.TextEncoding = sourceEncoding;
            form.ReadByteForByte = MemberReadOutcome(project, byteForByte);
            project.AddForm(form);
            SnapshotRenderBaseline(form);
            ForgetKeptLineFor(project, absolutePath);
            return Adopted<FormDefinition>.Added(form, name, byteForByte ? HostAnsi.CodePage : null);
        });
    }

    public async Task<Adopted<ModuleDefinition>> AddExistingModule(
        ProjectDefinition project, string absolutePath, ModuleKind kind) =>
        (await ReadExistingModule(project, absolutePath, kind)).Adopt(true);

    // As ReadExistingForm.
    private async Task<(string Name, Func<bool, Adopted<ModuleDefinition>> Adopt)> ReadExistingModule(
        ProjectDefinition project, string absolutePath, ModuleKind kind)
    {
        await RefuseMembershipChange(project, interactive: true);
        var (source, bytes, sourceEncoding, byteForByte) = await ReadSourceAsync(absolutePath);
        var contributedText = ReadContributed(project, kind, absolutePath, bytes, lastReadIn: null);
        if (contributedText is not null)
            (source, sourceEncoding, byteForByte) = (contributedText.Text, contributedText.Encoding, contributedText.ByteForByte);
        var format = contributedText is { IsPlainText: true } ? PlainModuleFormat.Instance : FormatOf(project);

        // .bas/.cls: strip the VB6 header so Code is the body only (a no-op for .ctl/.pag).
        var (preservedHeader, body) = format.SplitModule(source, kind);
        var name = format.ModuleNameFor(Path.GetFileNameWithoutExtension(absolutePath), preservedHeader);

        // .ctl and .pag carry a designer half, and this is the same call the load path makes — which is
        // what stops an adopted UserControl being text-only while a loaded one opens in the designer.
        FormDefinition? formPart = null;
        (string Path, byte[] Bytes)? companion = null;
        if (kind is ModuleKind.UserControl or ModuleKind.PropertyPage)
        {
            var reader = FormFormatOf(project);
            companion = await ReadCompanion(absolutePath, reader, ChosenFilesDirectory(project));
            formPart = reader.ReadDesignerPart(project, source, companion?.Bytes, sourceEncoding, byteForByte, new DeserializeErrorSink(localization));
        }

        return (name, nameMustBeFree =>
        {
            // Before the baseline is recorded, so a refused file leaves no trace: a baseline for a module the
            // project does not carry would have the dirty check answering about a stranger.
            if (nameMustBeFree && CheckAdoptedName(project, name) is var refusal && refusal != AdoptionRefusal.None)
                return Adopted<ModuleDefinition>.Refused(refusal, name);

            RecordRead(absolutePath, bytes);
            var module = new ModuleDefinition(project, name, kind)
            {
                AbsolutePath = absolutePath,
                TextEncoding = sourceEncoding,
                ReadByteForByte = MemberReadOutcome(project, byteForByte),
                IsPlainText = contributedText is { IsPlainText: true },
            };
            if (contributedText is { IsUtf16: true }) ContributedProjects.MarkUtf16(module, localization);
            module.RecordOriginalHeader(preservedHeader);
            module.UpdateCode(body);
            if (companion is { } readCompanion)
                RecordRead(readCompanion.Path, readCompanion.Bytes);
            if (formPart != null)
            {
                formPart.AbsolutePath = absolutePath;
                module.UpdateFormPart(formPart);
                // SplitHeader is a no-op for .ctl/.pag, so Code still holds the whole file — replace it
                // with the body only, or the next save emits the Begin..End header twice.
                module.UpdateCode(formPart.Code);
            }

            project.AddModule(module);
            SnapshotRenderBaseline(module);
            ForgetKeptLineFor(project, absolutePath);
            return Adopted<ModuleDefinition>.Added(module, name, byteForByte ? HostAnsi.CodePage : null);
        });
    }

    public async Task<RelatedDocumentDefinition> AddExistingRelatedDocument(
        ProjectDefinition project, string absolutePath)
    {
        await RefuseMembershipChange(project, interactive: true);
        // No OriginalItemLine. This document is joining the project now, so there is no line to preserve
        // and RelatedDoc= is exactly what should be written. The preserved-line case belongs to entries
        // RECLASSIFIED on read, where rewriting would edit the .vbp on the strength of an inference.
        var document = new RelatedDocumentDefinition(project, Path.GetFileName(absolutePath), absolutePath);
        project.AddRelatedDocument(document);
        return document;
    }

    /// <summary>
    /// Where this project's files live right now — its own directory once saved, and a private scratch
    /// directory before that.
    ///
    /// <para>
    /// <b>The scratch directory is unique per project instance, and that is the whole point.</b> It used
    /// to be <c>%TEMP%/hexide_{Name}</c>, and every new Standard EXE is named <c>Project1</c>, so every
    /// first project of every session shared one folder. That was not a theoretical collision: a
    /// development machine held eleven files from four days of unrelated sessions in a single directory.
    /// Adding a <c>Module1</c> where a previous session had left one destroyed it silently; Save As
    /// copied whatever else happened to be lying there; two IDE instances wrote to the same place at
    /// once. None of it announced itself (hexide-io/HexIDE#260).
    /// </para>
    ///
    /// <para>
    /// Assigned once per project and remembered, because callers ask repeatedly and every answer has to
    /// name the same place — a freshly-generated directory per call would scatter one project's files
    /// across many.
    /// </para>
    /// </summary>
    public static string ProjectFilesDirectory(ProjectDefinition project)
    {
        if (ChosenFilesDirectory(project) is { } chosen)
            return chosen;
        if (project.WorkingDirectory is { Length: > 0 } existing)
            return existing;

        // The suffix is what makes it private. The name is kept in front of it so a user who goes looking
        // in TEMP can still tell which directory belongs to what.
        var scratch = Path.Combine(
            Path.GetTempPath(),
            $"hexide_{SanitiseForPath(project.Name)}_{Guid.NewGuid():N}");

        project.WorkingDirectory = scratch;
        return scratch;
    }

    /// <summary>
    /// The project file's folder once saved. Scratch file storage is not a folder the developer chose,
    /// and must not become a language server's workspace root (#1382).
    /// </summary>
    internal static string? ChosenFilesDirectory(ProjectDefinition project) =>
        project.AbsolutePath is { } p ? Path.GetDirectoryName(p)! : null;

    /// <summary>
    /// Makes a project name safe to embed in a directory name.
    ///
    /// <para>
    /// A project name is user text and reaches here unfiltered; a name containing a separator would
    /// otherwise place the scratch directory somewhere other than TEMP, which is the failure this method
    /// exists to prevent rather than a theoretical one.
    /// </para>
    /// </summary>
    private static string SanitiseForPath(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string([.. name.Select(c => invalid.Contains(c) ? '_' : c)]).Trim();
        if (cleaned.Length == 0) return "project";

        // Truncated because the name is user text and the whole path still has to fit: the GUID that
        // follows it is what guarantees uniqueness, so losing the tail of a long name costs nothing.
        return cleaned.Length <= 48 ? cleaned : cleaned[..48];
    }

    /// <summary>Saves everything the user left ticked in the save-changes prompt.</summary>
    /// <param name="keptBack">Copies that an earlier answer left behind the file they share. They have no edit since, and are written all the same.</param>
    private async Task SaveSelected(SaveChangesViewModel changedFilesVm, IReadOnlyCollection<object>? keptBack = null)
    {
        // try/finally for the same reason as SaveProject: a dismissed picker anywhere in this batch used to
        // skip the drain and leave refusals banked for the next unrelated save.
        try
        {
            await WithSaveRefusals(() => SaveFiles(
            [
                .. changedFilesVm.SelectedFiles.Where(f => f.Form != null).Select(f => ((object)f.Form!, false)),
                .. changedFilesVm.SelectedFiles.Where(f => f.Module != null).Select(f => ((object)f.Module!, false)),
                .. changedFilesVm.SelectedFiles.Where(f => f.Project != null).Select(f => ((object)f.Project!, false))
            ], evenUnchanged: keptBack));
            // A close or reload follows this save. A declined shared save must not become an implicit discard, and nor
            // must a member the developer declined to write outside its project's folder (#5920), or a project outside its
            // group's (#5983).
            foreach (var file in changedFilesVm.SelectedFiles)
            {
                var member = (object?)file.Form ?? file.Module;
                if (member is not null && MemberPath(member) is { } path
                    && SharedCopies(path).Count > 1 && (MemberDirty(member) || keptBack?.Contains(member) == true && WasKeptBack(member)))
                    throw new OperationCanceledException();
                if ((member ?? file.Project) is { } saved && DeclinedOutside(saved))
                    throw new OperationCanceledException();
                // Nor one that HexIDE can't reproduce, which the save left out and the message below names (#8837).
                if (member is not null && !IsWritable(member))
                    throw new OperationCanceledException();
            }
            // Nor must a carried file that couldn't be written, which has said why.
            foreach (var file in changedFilesVm.SelectedFiles)
                if (file.Carried is { } carried && !await carried.SaveBeforeClosingAsync())
                    throw new OperationCanceledException();
        }
        finally
        {
            await ReportRefusedSaves(leaving: true);
        }
    }

    /// <summary>
    /// Tells the developer which forms were not written, and why, once per save rather than per file.
    /// Silence here would be the worst of both worlds — the file is protected but the user believes their
    /// edit was persisted.
    /// </summary>
    /// <param name="interactive">False for an automation caller, which learns of each refusal from the
    /// save's result instead. The list is still cleared, so the next save does not report it.</param>
    /// <param name="leaving">True where a close follows the save. Changed line ends are only a notice, which nobody should have
    /// to press OK on to get out, so they wait for another save (#8336).</param>
    private async Task ReportRefusedSaves(bool interactive = true, bool leaving = false)
    {
        if (interactive && !leaving)
            await SayLineEndsChanged();
        lineEndsChanged.Clear();
        if (refusedThisSave.Count == 0)
            return;

        // Told apart, because they're refused for different reasons, and a save of a group can reach both.
        var byAddin = refusedThisSave.Where(refusedAsReadByAddin.ContainsKey).ToList();
        var others = refusedThisSave.Except(byAddin).Except(refusedDesignerModules.Keys).ToList();
        refusedThisSave.Clear();
        var addinWords = new Dictionary<string, string?>(refusedAsReadByAddin);
        refusedAsReadByAddin.Clear();
        var reasons = new Dictionary<string, string>(refusedWithReason);
        refusedWithReason.Clear();

        var moduleWords = refusedDesignerModules.Values.ToList();
        refusedDesignerModules.Clear();
        if (interactive && moduleWords.Count > 0)
            await windowManager.MessageBox(string.Join("\n\n", moduleWords),
                HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);

        if (interactive && byAddin.Count > 0)
            await windowManager.MessageBox(
                localization.GetString("Str.ContributedProject.FormReadOnly") + "\n\n" + string.Join("\n", byAddin.Select(n =>
                    addinWords[n] is { Length: > 0 } words ? $"  • {n}: {words}" : $"  • {n}")),
                HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
        if (others.Count == 0)
            return;

        var names = string.Join("\n", others.Select(n => reasons.TryGetValue(n, out var reason) ? $"  • {n}: {reason}" : $"  • {n}"));
        var singular = others.Count == 1;

        // The body is a whole localized sentence rather than an English frame with a reason injected into
        // it. The earlier version read "These forms were not saved, because it contains…" — the reason is
        // phrased for one form and the frame for many — and worse, that reason was a hardcoded English
        // literal from FormDeserializer appearing verbatim in a user-facing dialog in every language.
        // UnfaithfulSaveReason stays as-is for the log, which is developer-facing.
        var body = localization.GetString(singular
            ? "Str.Dialog.UnfaithfulSave.Body.One"
            : "Str.Dialog.UnfaithfulSave.Body.Many");

        if (interactive)
            await windowManager.MessageBox(
                string.Format(body, names),
                HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning);
    }

    public async Task SaveAllProjects(bool saveAs)
    {
        await ResolveProjectFileTabs();
        var files = projectManager.LoadedProjects.SelectMany(project => FilesOf(project, saveAs)).ToList();
        if (projectManager.CurrentGroup is { } group)
            files.Add((group, saveAs));
        var written = await SaveAll(files);
        await SaveCarried(projectManager.LoadedProjects);
        var savedInPlace = saveAs
            ? written.Select(destination => destination.Document).OfType<ProjectDefinition>()
                .Where(project => !project.Offers.MovesProjectFile).ToList()
            : [];
        if (savedInPlace.Count > 0)
            await windowManager.MessageBox(string.Join("\n", savedInPlace.Select(project =>
                string.Format(localization.GetString("Str.ContributedProject.SavedInPlace"), project.Name, project.ContributorTitle))),
                icon: MessageBoxIcon.Information);
    }

    /// <summary>
    /// Every project at once, as one operation: one refusal leaves every project and the group as they
    /// were, and the refusals HexIDE cannot reproduce are reported in one dialog rather than one per project.
    /// </summary>
    private async Task<IReadOnlyList<Destination>> SaveAll(IReadOnlyList<(object Document, bool SaveAs)> files)
    {
        try
        {
            return await WithSaveRefusals(() => SaveFiles(files));
        }
        finally
        {
            await ReportRefusedSaves();
        }
    }

    private static InvalidOperationException LoadedFormRefusal(FormDefinition form) =>
        new($"Refusing to overwrite {form.Name}: it loaded with errors; save it to a new file.");

    private static void RefuseLoadedFormOverwrite(FormDefinition form, string path)
    {
        if (WouldOverwriteLoadedForm(form, path))
            throw LoadedFormRefusal(form);
    }

    private static bool WouldOverwriteLoadedForm(FormDefinition form, string path) =>
        form.LoadedWithErrors && form.AbsolutePath is { } own
        && (IsItsOwnFile(own, path) || ResolvesToOwnFile(own, path));

    // Only the loaded-with-errors guard compares where links lead. A companion beside a file link can belong to a
    // different document, so WriteCompanionBinary needs the name comparison alone (#6109).
    private static bool ResolvesToOwnFile(string own, string path)
    {
        var share = LocalPath.ShareOf(Path.GetDirectoryName(own));
        return LocalPath.Follow(LocalPath.FullPath(own), share) is { Stays: true } original
            && LocalPath.Follow(LocalPath.FullPath(path), share) is { Stays: true } chosen
            && HostFilePath.IsOneFile(LocalPath.ExpandedIfLocal(original.Path, share), LocalPath.ExpandedIfLocal(chosen.Path, share));
    }

    /// <summary>
    /// Write a form's two halves — the designer text and its companion binary — or write neither.
    ///
    /// Returns false when the form was refused, in which case nothing was written and nothing on the model
    /// was repointed. Reporting is the caller's: a lone save says so immediately, a batch collects.
    /// </summary>
    /// <param name="adoptHeader">
    /// False for a write that is a COPY rather than the developer's file. Make packages every form into a
    /// temporary directory under a name built from the form's own name, so the header it renders cites a
    /// companion that may not be the one the real file cites -- and adopting it would leave that in the
    /// model and in the open code window after the temp directory has been deleted. The path repointing
    /// beside it is already undone in a finally for the same reason; this is the half that could not be.
    /// </param>
    /// <param name="ownCommand">As <see cref="SaveFiles"/>'s: the form is written by its own Save or Save As.</param>
    // internal rather than private so the adoptHeader contract can be asserted directly; the Make
    // path that depends on it cannot be driven from a test (it needs the published standalone runtime).
    internal bool SerializeFormToFile(FormDefinition form, string formPath, bool adoptHeader = true, bool ownCommand = false, SaveRewriteReport? rewrites = null)
    {
        RefuseLoadedFormOverwrite(form, formPath);

        // ONE ruler, asked ONCE, before either half is written. (#148)
        //
        // The text write used to be unconditional while the companion write carried a refusal of its own,
        // decided on a different measure. When that refusal fired, the .frm went to disk citing freshly
        // renumbered offsets beside a companion that still held the OLD partition — FrxSerializer assigns
        // each record's offset by where it lands, so every citation moves the moment the record set does.
        // The damaged pair then reopened as FAITHFUL, because the citations that would have flagged it are
        // precisely what the renumbering overwrote.
        //
        // The two measures could never agree. This one is answered at LOAD, from the file, by counting what
        // the .frm cites against what reached the model. The other walked the PRODUCED companion as flat
        // length-prefixed records — a reader whose own documentation says it is wrong for List and ItemData,
        // and which called VB6's own ODBC Log In unsavable while it reproduced byte for byte.
        //
        // Whether HexIDE can reproduce a file is a question about the file, so it is answered where the file
        // is read. The save path's only remaining job is to keep the two halves in step.
        if (!form.CanSaveFaithfully)
        {
            Log.Warning("Refusing to write {Form}: {Reason}", form.Name, form.UnfaithfulSaveReason);
            return false;
        }

        if (form.HasChangedHeldOuterAxis())
            throw new OuterLineResizeRefusal(form.Name);
        EnsureQuotedTextCanBeSaved([new Destination(form, formPath)]);

        // Before the render, because the qualifiers have to reach the file (#273 task 4.4). A copy leaves the
        // model alone, as it leaves the header. Before the repointing below, too, which is what lets the rewrite
        // tell a write to the form's own file from a write somewhere else.
        if (adoptHeader
            && RewrittenQualifiers(form, formPath, ownCommand, FormatOf(form.Owner).CodePrefix(form), form.Code, rewrites) is { } requalified)
            form.UpdateCode(requalified);

        var (frmText, frxContent) = RenderForm(form, formPath);

        // Encoded before either half of the pair changes. An operation has checked this already; this is the
        // backstop for a path that did not.
        var encodedText = Vb6TextFile.EncodeDocument(form.Name, frmText, form.TextEncoding);

        // COMPANION FIRST, and the order is load-bearing.
        //
        // These are two File.Move calls; nothing makes the pair atomic, so an interruption between them
        // always leaves one half of the new save on disk. The order decides WHICH half, and the two
        // outcomes are not equally bad.
        //
        //   text first     -> new .frm beside the old companion. Its renumbered citations still land inside
        //                     the larger, stale file, so they all resolve — to the wrong records. The pair
        //                     reopens as faithful. That is outcome 3: silent, and it launders.
        //   companion first-> old .frm beside the new companion. Its citations were written for the old
        //                     partition, so a shortfall leaves an offset past the end and the load gate
        //                     refuses the form. That is outcome 0: loud, and recoverable.
        //
        // Neither is correct, but a crash should fail towards the one the developer is told about.
        //
        // The companion goes in once the text is on disk beside its place, so the two moves follow each other directly. Both files are
        // looked at before the first of them: a new companion beside another program's text would be the silent outcome above (#8945).
        NotingLineEnds(form.Owner, FormFormatOf(form.Owner), form.AbsolutePath, formPath, encodedText, rewrites,
            () => AtomicWriteText(formPath, frmText, encodedText, markFrom: form.AbsolutePath, markOf: form,
                companionFirst: look => WriteCompanionBinary(formPath, frxContent, form, look)));
        if (adoptHeader)
        {
            RememberCopy(form, formPath, frmText, frxContent);
            KeepListing(form, form.Owner, form.AbsolutePath, formPath);
        }
        Saved(form.AbsolutePath, formPath, form);
        form.AbsolutePath = formPath;
        if (adoptHeader)
        {
            form.LoadedWithErrors = false;
            form.HasOuterRectangleOnDisk = false;
        }
        if (adoptHeader && frxContent is not { Length: > 0 })
            form.RecordCitedCompanionBlobCount(0);

        // The second refresh trigger (#273 task 3.3a). The header the buffer shows becomes the header this
        // save wrote, which is NOT always the one it was opened with: the serializer is a reproduction
        // rather than a byte-faithful copy, and a Save As or a first save to a name of the developer's
        // choosing also rewrites every .frx citation in it. Below the write and above the announcement, so
        // a server reading the buffer and a server reading the file agree about what line one is -- the
        // announcement flushes a pending didChange before its didSave, so the order holds on the wire too.
        if (adoptHeader)
            headerRefresher.Saved(DocumentIdentity.For(form), CodeBufferText.DesignerHalfOf(frmText, form.Code));
        return true;
    }

    /// <summary>
    /// The code a save writes for <paramref name="document"/>, with every procedure's attribute run, and every
    /// run a rename of a one-name variable line left, naming its member as declared; or null when the save
    /// writes the code as it stands (#273 task 4.4).
    /// </summary>
    /// <param name="document">The form or module being saved, for <see cref="IsDirty(FormDefinition)"/>.</param>
    /// <param name="path">Where the save writes it, compared with where it lives now.</param>
    /// <param name="ownCommand">The document is written by its own Save or Save As (<see cref="SaveFiles"/>).</param>
    /// <param name="prefix">What the code window composes in front of <paramref name="code"/>.</param>
    /// <param name="code">The document's code, which the flush at the start of the save has just written.</param>
    /// <remarks>
    /// <para>
    /// <b>Whenever VB6 would write the module, and only then.</b> VB6 writes a module's runs afresh every time it
    /// writes the module, changed or not, and its Save Project does not write a module it holds as unchanged
    /// (oracle, "Member attributes", the third IDE session's Q1 to Q3). HexIDE's Save Project and group save
    /// leave an unchanged member at its existing file alone (#6711), so a loaded <c>Attribute Gone.VB_Description</c>
    /// under <c>Total</c> survives as it does in VB6. The rewrite is gated on the writes VB6 makes: a document with
    /// unsaved changes, a document written by its own Save or Save As whatever its state, and a document written
    /// to a file other than its own, which <c>SaveProjectToDirectory</c> does and VB6 does only by a Save As.
    /// The dirty check is asked last, and only when a rewrite is due, because it renders the document.
    /// </para>
    /// <para>
    /// <b>After the code page check and before the write, and that order is safe.</b> <c>EnsureEncodable</c>
    /// rendered the code as it stood; this changes it after. A rewrite only ever writes a name the same file
    /// already declares, so it adds no character the file did not hold, and what encoded before still encodes.
    /// </para>
    /// </remarks>
    private string? RewrittenQualifiers(object document, string path, bool ownCommand, string prefix, string code, SaveRewriteReport? rewrites)
    {
        var whole = prefix + code;
        var owner = document switch { FormDefinition form => form.Owner, ModuleDefinition module => module.Owner, _ => null };
        if (owner is null || ProjectFormats.WriterOf(owner, document as ModuleDefinition) is not { } writer)
            return null;
        var changes = writer.SaveRewrites(whole, prefix.Length);
        if (changes.Count == 0)
            return null;
        var written = document switch
        {
            FormDefinition form => ownCommand || !IsItsOwnFile(form.AbsolutePath, path) || IsDirty(form),
            ModuleDefinition module => ownCommand || !IsItsOwnFile(module.AbsolutePath, path) || IsDirty(module),
            _ => throw new ArgumentException($"HexIDE does not rewrite a {document.GetType().Name}.", nameof(document)),
        };
        if (written)
            rewrites?.Record(whole, changes, writer);
        return written ? TextChanges.Apply(whole, changes)[prefix.Length..] : null;
    }

    /// <summary>
    /// Whether <paramref name="path"/> is the file a document already lives at, <paramref name="own"/>, as the host's
    /// file system compares names: without case on Windows, and elsewhere where the disk says that both names are one file. Never for a document with no file yet.
    /// </summary>
    internal static bool IsItsOwnFile(string? own, string path)
    {
        if (own is null)
            return false;
        var share = LocalPath.ShareOf(Path.GetDirectoryName(own));
        return HostFilePath.IsOneFile(LocalPath.Comparable(own, share), LocalPath.Comparable(path, share));
    }

    /// <summary>
    /// Write, replace, or remove a companion binary (.frx/.ctx/.pgx) beside <paramref name="sourcePath"/>.
    ///
    /// Only ever called for a form the caller has already decided it can reproduce, so regenerating the
    /// companion is safe by then: the records going out are the records that came in. This used to carry a
    /// SECOND refusal of its own, on a different measure from the caller's, which is what let a .frm be
    /// written beside a companion that was not — see <see cref="SerializeFormToFile"/> (#148).
    ///
    /// Only a previously cited companion beside the form's own current file is ours to delete.
    /// </summary>
    /// <param name="lookAtSource">Looks at the file it belongs to, just before the companion changes.</param>
    /// <returns>What gives the companion back what it held, or null where nothing was written or deleted. See
    /// <see cref="PuttingBack"/>.</returns>
    private Func<string?>? WriteCompanionBinary(string sourcePath, byte[]? content, FormDefinition form, Action lookAtSource)
    {
        // Every format names one for a file whose render has one: an add-in's that doesn't has had its render refused.
        if (CompanionPathOf(form.Owner, sourcePath) is not { } companionPath)
            return null;

        if (content is { Length: > 0 })
        {
            var putBack = PuttingBack(companionPath, Path.GetDirectoryName(sourcePath), content);
            var moving = false;
            try
            {
                AtomicWriteBytes(companionPath, content, () =>
                {
                    lookAtSource();
                    moving = true;
                });
            }
            // Not where a look stopped it. Nothing was replaced then, and what is there is another program's (#8945).
            catch when (moving)
            {
                // A file server can report this as failed and have done it. What putBack returns is for a companion that was replaced.
                putBack();
                throw;
            }
            return putBack;
        }

        if (!File.Exists(companionPath))
            return null;

        // A different destination's companion is not ours to delete, even after replacing its designer file (#4505).
        if (!IsItsOwnFile(form.AbsolutePath, sourcePath))
            return null;

        // Producing no blobs means "delete it" only if this form had blobs to lose. A companion NOTHING
        // cites is read by falling back to a flat walk, so it yields records the model never captured and
        // never cites back — and a form that cited nothing on the way in produces nothing on the way out,
        // every single save. Treating that as "the developer cleared the last picture" deletes a file whose
        // bytes exist nowhere else, on an ordinary save of a form that never referenced it.
        //
        // The old blob-count refusal happened to block this, for the wrong reason. Removing it made the
        // deletion reachable, so the guard is now stated in terms of what the form actually cited.
        if (form.CitedCompanionBlobCount == 0)
        {
            Log.Warning("Leaving {Companion} untouched — {Source} cites no companion content, so this file "
                      + "is not one this save produced or can account for.",
                        Path.GetFileName(companionPath), Path.GetFileName(sourcePath));
            return null;
        }

        var restore = PuttingBack(companionPath, Path.GetDirectoryName(sourcePath), null);
        Behind(companionPath).StillLeadsThere();
        LastLook(companionPath, null);
        try
        {
            NamingTheFile(companionPath, () =>
            {
                WriteAccess.ThrowIfDenied(companionPath);
                File.Delete(companionPath);
            });
        }
        catch
        {
            restore();
            throw;
        }
        baselineStore.Remove(companionPath);
        renderBaselines.Remove(companionPath);
        return restore;
    }

    /// <summary>
    /// What gives a companion back what it holds now, for when the file it belongs to can't be written after all (#9013). That file
    /// names each picture and longer text by its place in the companion, so beside a newer one they are as good as lost.
    /// </summary>
    /// <param name="folder">The folder it's in. One that leads from there to another computer isn't read, and stays as written.</param>
    /// <param name="written">What the save is about to write there, or null where it deletes the companion.</param>
    /// <returns>It gives back the companion's path where the two files no longer fit each other, and null otherwise.</returns>
    private Func<string?> PuttingBack(string companionPath, string? folder, byte[]? written)
    {
        // Such a one can still be replaced. That save goes on as it always did, and only one that fails has to say so.
        if (!CompanionReachable(companionPath, folder))
            return () => companionPath;
        byte[]? before;
        FilePermissions.Kept permissions;
        try
        {
            permissions = FilePermissions.Of(companionPath);
            before = BytesIfThere(companionPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning(e, "{Companion} can't be read, so it can't be given back if the file it belongs to can't be written", companionPath);
            return () => companionPath;
        }
        var (known, rendered) = (baselineStore.TryGet(companionPath), renderBaselines.GetValueOrDefault(companionPath));
        return () =>
        {
            // An edit of the code alone writes the same bytes again.
            var same = Equal(before, written);
            for (var tries = 1; !same; tries++)
            {
                try
                {
                    var now = BytesIfThere(companionPath);
                    // As it was already, where an earlier try worked and was reported as failed. And another program's version, written
                    // there since, isn't the save's to undo. One that's gone is no version of anybody's.
                    if (Equal(now, before) || now is not null && !Equal(now, written))
                        break;
                    // Deleting one that was a link has left the file it led to alone, and its bytes belong where the link was.
                    var file = written is null ? companionPath : Behind(companionPath).File;
                    if (before is null) File.Delete(file);
                    else AtomicFileWriter.PutBack(file, before, permissions);
                    lspClient?.Invoke().NotifyWatchedFile(companionPath, before is null ? 3 : written is null ? 1 : 2);
                    break;
                }
                catch (Exception e) when (tries < 5 && e is IOException or UnauthorizedAccessException)
                {
                    // Programs that sync, index or scan open a new file for a moment.
                    Thread.Sleep(200);
                }
                catch (Exception e)
                {
                    // Whatever it is, the failure that brought it here stays the one that's thrown.
                    Log.Error(e, "{Companion} no longer fits the file it belongs to, and couldn't be given back what it held", companionPath);
                    // Where there was none, the file it belongs to names nothing in it.
                    return before is null ? null : companionPath;
                }
            }
            if (known is null) baselineStore.Remove(companionPath);
            else baselineStore.Record(companionPath, known);
            if (rendered is null) renderBaselines.Remove(companionPath);
            else renderBaselines[companionPath] = rendered;
            return null;
        };

        static bool Equal(byte[]? one, byte[]? other) => one is null ? other is null : other is not null && one.AsSpan().SequenceEqual(other);

        // Null only where the file is known not to be there, or is a link that leads nowhere: File.Exists also says no when the folder
        // can't be reached.
        static byte[]? BytesIfThere(string path)
        {
            try { return RegularFile.ReadAllBytes(path); }
            catch (FileNotFoundException) { return null; }
        }
    }

    /// <summary>
    /// Whether a designer file's companion may be read (#5946). Its name follows its member's, but the file can be a link,
    /// and reading one to a share has Windows connect to the host, offering the signed-in account's credentials. Asking
    /// whether it exists reads only the link, which stays local. One that leads neither somewhere local nor to the share
    /// its project was opened from, <paramref name="ownerFolder"/>, is read as absent, so a form citing records in it can't
    /// be saved, as with any missing companion.
    /// </summary>
    internal static bool CompanionReachable(string companionPath, string? ownerFolder)
    {
        if (ProjectPathReach.MayRead(LocalPath.FullPath(companionPath), ownerFolder))
            return true;
        Log.Warning("ProjectService: not reading {Path}, which leads to another computer", companionPath);
        return false;
    }

    /// <summary>
    /// Reads the companion binary beside a designer file, if it has one. Always route companion
    /// reads through here — hardcoding ".frx" silently drops UserControl and PropertyPage resources, and the save
    /// path then deletes the companion it never read. It records nothing: each caller records the companion with
    /// <see cref="RecordRead"/> once the file it belongs to has been accepted, so a refused file leaves no baseline (#4476).
    /// </summary>
    private async Task<(string Path, byte[] Bytes)?> ReadCompanion(string sourceFilePath, IFormFileReader reader, string? ownerFolder)
    {
        if (reader.CompanionPath(sourceFilePath) is not { } companionPath || !CompanionReachable(companionPath, ownerFolder)
            || !File.Exists(companionPath))
            return null;

        return (companionPath, await RegularFile.ReadAllBytesAsync(companionPath));
    }

    // Instance (not static) so each atomic write records a baseline. Recording the just-written
    // content immediately — well before the resulting FileSystemWatcher event is processed (it is
    // debounced) — is the primary self-write-suppression mechanism for the file watcher: the watcher
    // re-hashes the file, sees it matches the baseline, and ignores the IDE's own save.
    //
    // Takes the encoded bytes rather than encoding them itself, so no write can encode without naming its
    // document (Vb6TextFile.EncodeDocument) and every refusal names it.
    //
    // markFrom names the file whose code this is, the same file for a save and the old one for a Save As, so a file from
    // outside this computer keeps its mark until its code is allowed to run (#7511). markOf is the member whose code it is,
    // for code crash recovery put back with no file of its own (#7619).
    //
    // companionFirst writes the file beside it, once this one is complete on disk and only has to be moved into place. What it returns
    // undoes that where the move fails, since the file is read-only or open in another program (#9013). It's given the look at this
    // file, to repeat just before the companion's own move (#8945).
    private void AtomicWriteText(string targetPath, string content, byte[] bytes, string? markFrom = null, object? markOf = null,
        Func<Action, Func<string?>?>? companionFirst = null)
    {
        var (file, isThere, stillLeadsThere) = Behind(targetPath);
        var existed = isThere();
        void Look()
        {
            stillLeadsThere();
            LastLook(targetPath, bytes);
        }
        Func<string?>? undo = null;
        var hadIt = false;
        try
        {
            NamingTheFile(targetPath, () =>
            {
                WriteAccess.ThrowIfDenied(targetPath);
                AtomicFileWriter.WriteAllBytes(file, bytes, KeepMark(markFrom, markOf, targetPath), () =>
                {
                    Look();
                    hadIt = companionFirst is not null && HasIt();
                    undo = companionFirst?.Invoke(Look);
                });
            });
        }
        catch (Exception failure)
        {
            if (undo is null)
                throw;
            if (!hadIt && HasIt())
                // A file server can report a move as failed that it has made after all, and then the two fit each other already.
                baselineStore.Record(targetPath, bytes);
            else if (undo() is { } left && existed && !hadIt)
                // With the same text, or with none before, no file is left that names the wrong places.
                Note(failure, CompanionLeft, left);
            throw;
        }
        bool HasIt()
        {
            try
            {
                return CompanionReachable(targetPath, Path.GetDirectoryName(targetPath)) && File.Exists(targetPath)
                    && RegularFile.ReadAllBytes(targetPath).AsSpan().SequenceEqual(bytes);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }
        lspClient?.Invoke().NotifyWatchedFile(targetPath, existed ? 2 : 1);
        baselineStore.Record(targetPath, bytes);
        renderBaselines[targetPath] = FileHasher.Hash(content);
    }

    /// <summary>
    /// What puts <paramref name="from"/>'s mark on the temporary file a save writes for <paramref name="target"/>, before it
    /// replaces anything, while CodeTrust says the mark is to be kept (#7511); null when there is none to keep. Without it, a
    /// save would write a new file with no mark, and the next session would run the downloaded code without asking.
    /// </summary>
    /// <remarks>
    /// A volume that can't hold a mark at all, as FAT32 and exFAT can't, gets the file without one and a warning in the log,
    /// as a copy there would. Any other failure refuses the save, and the file is left as it was (<see cref="MarkSaveRefusal"/>).
    /// </remarks>
    private Action<string>? KeepMark(string? from, object? member, string target)
    {
        if (trust is null || (from is not null ? trust.MarkToKeep(from) : member is not null ? trust.MarkToKeep(member) : null)
            is not { } mark)
            return null;
        return temporary =>
        {
            bool written;
            try
            {
                written = trust.WriteMark(temporary, mark);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new MarkSaveRefusal(target, e.Message);
            }
            if (!written)
                Log.Warning("{Path} came from outside this computer, but its volume can't hold a download mark, so the saved file "
                    + "carries none", target);
        };
    }

    /// <summary>A save refused because the file's download mark couldn't be kept on it (#7511).</summary>
    private sealed class MarkSaveRefusal(string path, string reason)
        : InvalidOperationException($"{path} wasn't saved: its download mark couldn't be kept on it ({reason})")
    {
        public string Path { get; } = path;
        public string Reason { get; } = reason;
    }

    private void AtomicWriteBytes(string targetPath, byte[] content, Action lookAtSource)
    {
        var (file, isThere, stillLeadsThere) = Behind(targetPath);
        var existed = isThere();
        NamingTheFile(targetPath, () =>
        {
            WriteAccess.ThrowIfDenied(targetPath);
            AtomicFileWriter.WriteAllBytes(file, content, null, () =>
            {
                stillLeadsThere();
                LastLook(targetPath, content);
                lookAtSource();
            });
        });
        lspClient?.Invoke().NotifyWatchedFile(targetPath, existed ? 2 : 1);
        baselineStore.Record(targetPath, content);
        renderBaselines[targetPath] = FileHasher.Hash(content);
    }

    /// <summary>What VB6 numbers a new module of this kind after: <c>Module1</c>, <c>Class1</c> and so on.</summary>
    private static string ModulePrefix(ModuleKind kind) => kind switch
    {
        ModuleKind.ClassModule  => "Class",
        ModuleKind.UserControl  => "UserControl",
        ModuleKind.PropertyPage => "PropertyPage",
        _                       => "Module"
    };

    /// <summary>
    /// Save one module on its own. A refusal is reported at the moment it happens — mirroring
    /// <see cref="SaveForm"/>, and for the same reason: without a drain the entry survives in
    /// <c>refusedThisSave</c> and surfaces during the next unrelated save, naming a file that was not in
    /// that batch. Returns false when the module was refused and nothing was written.
    /// </summary>
    /// <inheritdoc cref="SaveForm" path="/param[@name='interactive']"/>
    public async Task<bool> SaveModule(ModuleDefinition module, bool saveAs, bool interactive = true, SaveRewriteReport? rewrites = null)
    {
        try
        {
            return await WithSaveRefusals(() => SaveModuleCore(module, saveAs, rewrites: rewrites, userSave: interactive, interactive: interactive), interactive);
        }
        finally
        {
            await ReportRefusedSaves(interactive);
        }
    }

    /// <summary>
    /// Writes a module and, if it was written, says so, banking a refusal rather than reporting it: Make
    /// reports every refusal in one dialog.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>internal</c> rather than private so a test can reach the <paramref name="announceSave"/> flag.
    /// Its only production caller that passes <see langword="false"/> is Make EXE, which cannot be driven
    /// without a published standalone runtime — so without this the one exclusion in "which writes count
    /// as a save" would have no test at all, which mutation testing confirmed.
    /// </para>
    /// <para>
    /// The module is written on its own, so the write is its own Save or Save As (<see cref="SaveFiles"/>'s
    /// <c>ownCommand</c>). Make's copy, which passes <paramref name="announceSave"/> false, rewrites nothing either
    /// way, because a write that adopts no header rewrites no qualifier.
    /// </para>
    /// </remarks>
    internal async Task<bool> SaveModuleCore(ModuleDefinition module, bool saveAs, bool announceSave = true, SaveRewriteReport? rewrites = null, bool userSave = true, bool interactive = true) =>
        (await SaveFiles([(module, saveAs)], announceSave, ownCommand: true, rewrites: rewrites, userSave: userSave && announceSave, interactive: interactive)).Count > 0;

    /// <summary>Writes a module the caller has decided HexIDE can reproduce, and repoints it there.</summary>
    /// <param name="ownCommand">As <see cref="SaveFiles"/>'s: the module is written by its own Save or Save As.</param>
    private void WriteModule(ModuleDefinition module, string modulePath, bool adoptHeader, bool ownCommand, SaveRewriteReport? rewrites = null)
    {
        var designerPart = DesignerPartOf(module);
        if (designerPart is not null)
        {
            RefuseLoadedFormOverwrite(designerPart, modulePath);
            if (designerPart.HasChangedHeldOuterAxis())
                throw new OuterLineResizeRefusal(designerPart.Name);
            EnsureQuotedTextCanBeSaved([new Destination(module, modulePath)]);
        }

        // Any save of a Control project's PropertyPage exposes it (#1661, oracle PR #5244).
        // Change the model before rendering, leaving absent attributes and all other header text alone.
        if (adoptHeader && module.Kind == ModuleKind.PropertyPage && module.Owner.ProjectType == VBProjectType.Control)
        {
            var exposure = System.Text.RegularExpressions.Regex.Match(ProjectFormats.Of(module.Owner, module).AttributeBlock(module.Code),
                @"(?:\A|(?<=[\r\n]))Attribute VB_Exposed = False(?=[\r\n]|\z)");
            if (exposure.Success)
                module.UpdateCode(module.Code.Remove(exposure.Index, exposure.Length)
                    .Insert(exposure.Index, "Attribute VB_Exposed = True"));
        }

        // As SerializeFormToFile: before the render and the repointing, and not for a copy (#273 task 4.4).
        if (adoptHeader
            && RewrittenQualifiers(module, modulePath, ownCommand, FormatOf(module.Owner, module).CodePrefix(module), module.Code, rewrites) is { } requalified)
            module.UpdateCode(requalified);

        var (text, companion) = RenderModule(module, modulePath);
        // Encoded before anything is written, and the module repointed only once everything is.
        var encodedText = Vb6TextFile.EncodeDocument(module.Name, text, module.TextEncoding);
        // Companion first — see SerializeFormToFile for why the order is the difference between a crash
        // leaving a laundered file and a crash leaving a refused one.
        NotingLineEnds(module.Owner, designerPart is not null ? FormFormatOf(module.Owner) : FormatOf(module.Owner, module),
            module.AbsolutePath, modulePath, encodedText, rewrites,
            () => AtomicWriteText(modulePath, text, encodedText, markFrom: module.AbsolutePath, markOf: module,
                companionFirst: designerPart is null ? null : look => WriteCompanionBinary(modulePath, companion, designerPart, look)));
        if (adoptHeader)
        {
            RememberCopy(module, modulePath, text, companion);
            KeepListing(module, module.Owner, module.AbsolutePath, modulePath);
        }
        Saved(module.AbsolutePath, modulePath, module);
        module.AbsolutePath = modulePath;
        // Both halves are the one file, as every load gives them (#474).
        if (designerPart is not null)
        {
            designerPart.AbsolutePath = modulePath;
            if (adoptHeader)
            {
                designerPart.LoadedWithErrors = false;
                if (companion is not { Length: > 0 })
                    designerPart.RecordCitedCompanionBlobCount(0);
            }
        }

        // As SerializeFormToFile: the .ctl/.pag half of the same refresh trigger (#273 task 3.3a). The code here is
        // the MODULE's, which is the pairing this path writes and the one the code window composes from. Gated
        // for the same reason announceSave exists -- Make writes a copy into a temporary directory and restores
        // every path afterwards, so neither the save nor the header it rendered there is the developer's. A .bas
        // or .cls adopts the header the save put before its body as well.
        if (adoptHeader)
            headerRefresher.Saved(DocumentIdentity.For(module),
                designerPart is not null ? CodeBufferText.DesignerHalfOf(text, module.Code)
                    : text.EndsWith(module.Code, StringComparison.Ordinal) ? text[..(text.Length - module.Code.Length)] : null);
    }

    private void SerializeOnlyProjectToFile(ProjectDefinition definition, string projectPath, bool includeRelatedDocuments = true)
    {
        // Its modules are saved, and never the file a type doesn't write, whatever route reaches here.
        if (!definition.Offers.WritesProjectFile)
            return;

        // The second check, at the write, for a route that reaches it without SaveFiles: that refuses before
        // anything is written (EnsureEveryMemberListed), and by here every member it wrote has its path. Not in
        // the serializer, which also renders for the dirty check, where a project holding a form with no file
        // yet is ordinary.
        if (UnlistedMembers(definition, writtenWithIt: _ => false) is { Count: > 0 } unlisted)
            throw new InvalidOperationException(
                $"{definition.Name}'s project file would leave out {string.Join(", ", unlisted)}, which "
              + "have no file, so it was not written.");
        // An add-in's writer refuses any path but the one its project was opened from, here at the write, whichever route
        // reaches it.
        var serialized = RenderProjectFile(definition, projectPath, includeRelatedDocuments: includeRelatedDocuments);
        var encoded = Vb6TextFile.EncodeDocument(definition.Name, serialized, definition.TextEncoding);
        NotingLineEnds(definition, FormatOf(definition), definition.AbsolutePath, projectPath, encoded, null,
            () => AtomicWriteText(projectPath, serialized, encoded, markFrom: definition.AbsolutePath));
        // A kept line names its file from the folder it was read in. A project the loader did not read has that folder
        // pinned here, before its own path moves, or the next save would read its kept lines from the new one (#737).
        if (definition.AbsolutePath is { } previous)
            definition.ItemLinesDirectory ??= Path.GetDirectoryName(previous);
        Saved(definition.AbsolutePath, projectPath);
        definition.AbsolutePath = projectPath;
    }

    // ── Dirty detection ───────────────────────────────────────────────────────────────────────
    // "Dirty" means saving would change what is on disk. Each item is rendered through the very
    // serializer its save path uses, then compared against the baseline recorded at load/save — so the
    // check cannot drift from what a save would actually write. There is deliberately no per-model
    // IsDirty flag: that would need setting at every mutation site and would rot silently.
    //
    // Callers must publish ApplyAllUnsavedChangesEvent first, so open editor buffers are flushed into
    // the model before anything is rendered.

    private bool IsDirty(ProjectDefinition project)
    {
        // Its file is never written, so it is never edited.
        if (!project.Offers.WritesProjectFile)
            return false;

        var path = project.AbsolutePath;
        if (path is null || IsScratchFile(project, path))
            return true; // never saved

        // A member with no file changes the project file for certain, since the next save lists it, and the render
        // below cannot show that: the serializer skips a member with no path. The Project Explorer's Add Form adds
        // one, and a project counted clean then stayed out of the close prompt, so the form it listed was saved
        // and the project file never named it (#1359).
        if (UnlistedMembers(project, writtenWithIt: _ => false).Count > 0)
            return true;

        try
        {
            return Answered(project, project, !BaselineMatches(path, RenderProjectFile(project, path)));
        }
        catch (RenderRefusal)
        {
            return CountsAsChanged(project, project);
        }
        catch (Exception failure)
        {
            return CantTell(project, project.Name, failure);
        }
    }

    // One that can't be rendered can't be compared, and it was rendered when it was opened, so it has changed since. Counted as
    // changed, it's asked about before it closes. The failure itself went up instead, and Exit and Close did nothing (#8541).
    // It's asked often, and by crash recovery every few seconds, so each fault of a document is logged once.
    private bool CantTell(object document, string name, Exception failure)
    {
        if (!cantRender.TryGetValue(document, out var logged) || logged != failure.Message)
            Log.Warning(failure, "{Document} can't be rendered, so it counts as changed, and crash recovery keeps only the copy from before, if there is one", name);
        cantRender.AddOrUpdate(document, failure.Message);
        return true;
    }

    private readonly ConditionalWeakTable<object, string> cantRender = new();

    public bool HasUnsavedChanges(ProjectDefinition project) => IsDirty(project);

    public string? FirstUnsavedProjectName()
    {
        // The same check UnloadAllProjects makes before its save prompt.
        eventBus.Publish(new ApplyAllUnsavedChangesEvent());
        foreach (var project in projectManager.LoadedProjects)
            if (HasAnythingUnsaved(project))
                return project.Name;
        // A twinBASIC source is in its container's project, which isn't among the loaded ones (#8286).
        return documents?.OpenDocuments.OfType<ArchiveDocumentViewModel>()
            .FirstOrDefault(source => source is { CanHoldUnsavedChanges: true, IsModified: true }) is { } unsaved
            ? Path.GetFileNameWithoutExtension(unsaved.Entry.Identity.ContainerPath) : null;
    }
    public bool HasUnsavedChanges(FormDefinition form) => IsDirty(form);
    public bool HasUnsavedChanges(ModuleDefinition module) => IsDirty(module);

    /// <inheritdoc/>
    /// <remarks>
    /// <para>
    /// <b>Dirty means what it means to the save prompt,</b> and each unsaved file is rendered by the helper its save
    /// uses, so a backup holds exactly what a save would have written. A file with no path yet is named as
    /// <c>Name.ext</c>, and a form's text cites its companion by that name.
    /// </para>
    /// <para>
    /// <b>Only what has run ahead is flushed.</b> This runs every few seconds, and an unconditional flush would
    /// rebuild every open designer each time (<see cref="ApplyAllUnsavedChangesEvent.OnlyWhereAhead"/>).
    /// </para>
    /// <para>
    /// <b>A member with no file is named in the project file's text where a save would put it, beside the project
    /// file,</b> or the serializer leaves it out (#1359). A project that was never saved has no folder, so its text
    /// is rendered as though it were in the temporary directory. Only the relative paths of members that have files
    /// depend on that, and a restore takes those from <see cref="UnsavedDocument.Path"/> instead.
    /// </para>
    /// </remarks>
    public IReadOnlyList<HexIDE.Recovery.UnsavedProject> CaptureUnsavedWork()
    {
        eventBus.Publish(new ApplyAllUnsavedChangesEvent { OnlyWhereAhead = true });
        notCopied.Clear();

        var captured = new List<HexIDE.Recovery.UnsavedProject>();
        foreach (var project in projectManager.LoadedProjects)
        {
            var documents = new List<HexIDE.Recovery.UnsavedDocument>();
            foreach (var form in project.Forms)
            {
                var fileName = form.AbsolutePath is { } path ? Path.GetFileName(path) : MemberFile(form);
                // Before the copy: judging an add-in's form anew lets go of the last one.
                var readFrom = VersionBeforeTheKept(form);
                documents.Add(new(form.Name, "Form", form.AbsolutePath, form.TextEncoding,
                    CopyOf(form, form.Owner, fileName, () => IsDirty(form), () => RenderForm(form, fileName)),
                    readFrom?.File ?? DiskHashOf(form.AbsolutePath), form.ReadByteForByte, KeepsMark(form, form.AbsolutePath),
                    CompanionDiskBaselineOf(form, form.Owner, form.AbsolutePath, readFrom), ListedAs(form, project)));
            }
            foreach (var module in project.Modules)
            {
                var fileName = module.AbsolutePath is { } path
                    ? Path.GetFileName(path)
                    : MemberFile(module);
                var readFrom = VersionBeforeTheKept(module);
                documents.Add(new(module.Name, module.Kind.ToString(), module.AbsolutePath, module.TextEncoding,
                    CopyOf(module, module.Owner, fileName, () => IsDirty(module), () => RenderModule(module, fileName)),
                    readFrom?.File ?? DiskHashOf(module.AbsolutePath), module.ReadByteForByte, KeepsMark(module, module.AbsolutePath),
                    DesignerPartOf(module) is not null ? CompanionDiskBaselineOf(module, module.Owner, module.AbsolutePath, readFrom) : null,
                    ListedAs(module, project)));
            }

            // A project with no file has no project-file tab to capture.
            var editedTab = project.AbsolutePath is null ? null : this.documents?.OpenDocuments.OfType<ProjectFileDocumentViewModel>()
                .FirstOrDefault(tab => tab.Source.Owner == project && tab.IsModified);
            var projectFileEdit = editedTab is null ? null
                : new HexIDE.Recovery.UnsavedFile(Path.GetFileName(project.AbsolutePath!), editedTab.Document.Text);
            // A carried file's editor is the only place its unsaved text is (#8296).
            var carried = this.documents?.OpenDocuments.OfType<RelatedDocumentEditorViewModel>()
                .Where(tab => tab.RelatedDocument?.Owner == project).Select(tab => tab.UnsavedText())
                .OfType<HexIDE.Recovery.UnsavedText>().ToList() ?? [];

            // An add-in's project file that has gone keeps the copy its last capture took, as its forms do.
            var projectDirty = IsDirty(project) || StrandedProjectFile(project);
            if (projectFileEdit is null && !projectDirty && carried.Count == 0 && documents.All(document => document.Content is null))
                continue;

            var projectPath = project.AbsolutePath ?? NotionalProjectPath(project);
            var directory = Path.GetDirectoryName(projectPath) ?? "";
            string? PathOf(object member) => member switch
            {
                FormDefinition { AbsolutePath: null } form => Path.Combine(directory, MemberFile(form)),
                ModuleDefinition { AbsolutePath: null } module =>
                    Path.Combine(directory, MemberFile(module)),
                _ => null,
            };

            captured.Add(new(project.Name, project.AbsolutePath,
                project.AbsolutePath is { } projectFile ? baselineStore.TryGet(projectFile)?.Hash : null,
                project.TextEncoding,
                CopyOf(project, project, Path.GetFileName(projectPath), () => projectDirty,
                    () => new RenderedFile(RenderProjectFile(project, projectPath, PathOf), null)),
                documents,
                projectPath,
                IsInScratchFolder(project), projectFileEdit,
                project.AbsolutePath is not null && GroupFileFor([], project) is { } groupFile
                    ? LocalPath.Comparable(groupFile, LocalPath.ShareOf(Path.GetDirectoryName(LocalPath.FullPath(groupFile)))) : null,
                carried, editedTab?.BaseHash,
                project.StartupForm?.Name ?? (project is { StartsAtSubMain: true, SubMainIsImplied: false } ? Vb6ProjectPaths.SubMainStartup : null)));
        }
        return captured;
    }

    private string? DiskHashOf(string? path) => path is null ? null : baselineStore.TryGet(path)?.Hash;

    // An add-in's format names the companion, so once the add-in has gone the name its last capture had is used, as the
    // document's own copy is (CopyOf). Its hash is still the one recorded when the file was last read or written (#7739).
    private HexIDE.Recovery.CompanionBaseline? CompanionDiskBaselineOf(object document, ProjectDefinition project, string? path,
        (string? File, string? Companion)? readFrom)
    {
        if (path is null)
            return null;
        var companion = CompanionPathOf(project, path);
        if (companion is not null)
            lastCompanions.AddOrUpdate(document, new LastCompanion(path, companion));
        else if (lastCompanions.TryGetValue(document, out var last) && last.Path == path)
            companion = last.Companion;
        return companion is not null && (readFrom?.Companion ?? DiskHashOf(companion)) is { } hash ? new(Path.GetFileName(companion), hash) : null;
    }

    private readonly ConditionalWeakTable<object, LastCompanion> lastCompanions = new();

    private sealed record LastCompanion(string Path, string Companion);

    /// <summary>Whether <paramref name="project"/>'s file is in the scratch folder the IDE made for it, as <c>--newproject</c> saves it.</summary>
    private static bool IsInScratchFolder(ProjectDefinition project) =>
        project.AbsolutePath is { } saved && project.WorkingDirectory is { Length: > 0 } scratch
        && string.Equals(Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(saved) ?? ""),
            Path.TrimEndingDirectorySeparator(scratch), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A private place, kept for the session, to render a never-saved project's file against: its members are named
    /// relative to it, so a restore that puts the files back there finds each of them again.
    /// </summary>
    /// <remarks>
    /// One per project instance, as <see cref="ProjectFilesDirectory"/> is, and for its reason: two never-saved
    /// projects are both called Project1. Not that directory itself, whose assignment the language layer would hear as
    /// a new working directory.
    /// </remarks>
    private static string NotionalProjectPath(ProjectDefinition project) =>
        NotionalProjectPaths.GetValue(project, p => Path.Combine(Path.GetTempPath(),
            $"hexide_recovered_{Guid.NewGuid():N}", SanitiseForPath(p.Name) + ".vbp"));

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ProjectDefinition, string>
        NotionalProjectPaths = new();

    /// <summary>What crash recovery keeps of a form or module: what a save would write now, or null when nothing is unsaved.</summary>
    /// <remarks>
    /// A document that can't be rendered, because its add-in has gone or because rendering it throws, keeps the copy its last capture
    /// took, rather than dropping out of the backup: a crash then keeps the edits up to that capture. It's named in
    /// <see cref="NotCopied"/>, since that copy lacks what has been changed since.
    /// </remarks>
    private HexIDE.Recovery.UnsavedFile? CopyOf(object document, ProjectDefinition project, string fileName, Func<bool> edited,
        Func<RenderedFile> render)
    {
        try
        {
            var copy = edited() ? Unsaved(project, fileName, render()) : null;
            if (KeepsLastRender(document, project))
                lastRenders.AddOrUpdate(document, new LastRender(copy is not null, copy));
            // Saved, or as it was again: then there's nothing to fall back on either.
            if (copy is null) lastCopies.Remove(document);
            else lastCopies.AddOrUpdate(document, new LastCopy(copy, RenderBaselineOf(document)));
            return copy;
        }
        catch (RenderRefusal)
        {
            notCopied.Add((project, fileName));
            return lastRenders.TryGetValue(document, out var last) ? last.Copy : null;
        }
        // It ended the whole capture, so no other file had a copy either (#8541).
        catch (Exception failure)
        {
            CantTell(document, fileName, failure);
            notCopied.Add((project, fileName));
            return lastCopies.TryGetValue(document, out var before) && before.Baseline == RenderBaselineOf(document) ? before.Copy : null;
        }
    }

    // What the last capture that could render it took of a document, which is all there is once a fault keeps it from being rendered.
    // It's of no use once the document has been saved or read again, which changes the baseline it was taken over.
    private readonly ConditionalWeakTable<object, LastCopy> lastCopies = new();
    private readonly List<(ProjectDefinition Project, string File)> notCopied = [];

    private sealed record LastCopy(HexIDE.Recovery.UnsavedFile Copy, string? Baseline);

    private string? RenderBaselineOf(object document) => document switch
    {
        FormDefinition form => form.AbsolutePath,
        ModuleDefinition module => module.AbsolutePath,
        ProjectDefinition project => project.AbsolutePath,
        _ => null,
    } is { } path && renderBaselines.TryGetValue(path, out var hash) ? hash : null;

    /// <inheritdoc/>
    public IReadOnlyList<(ProjectDefinition Project, string File)> NotCopied => notCopied;

    private HexIDE.Recovery.UnsavedFile Unsaved(ProjectDefinition project, string fileName, RenderedFile rendered) =>
        rendered.Companion is { Length: > 0 } companion && CompanionPathOf(project, fileName) is { } companionPath
            ? new(fileName, rendered.Text, Path.GetFileName(companionPath), companion)
            : new(fileName, rendered.Text);

    /// <summary>
    /// What an add-in's form or designer file last rendered to, for when its format can't render it: whether it was edited, by
    /// the last render that answered, and the copy crash recovery last took of it.
    /// </summary>
    private readonly ConditionalWeakTable<object, LastRender> lastRenders = new();

    private sealed record LastRender(bool Edited, HexIDE.Recovery.UnsavedFile? Copy);

    // A fresh answer, kept for an add-in's format. An edit since the last capture keeps that capture's copy: it is the newest
    // one there is.
    private bool Answered(object document, ProjectDefinition project, bool edited)
    {
        if (KeepsLastRender(document, project))
            lastRenders.AddOrUpdate(document, new LastRender(edited,
                edited && lastRenders.TryGetValue(document, out var last) ? last.Copy : null));
        return edited;
    }

    // An add-in renders it: a form of a project its type opened, or that project's own file where its type writes one.
    private static bool KeepsLastRender(object document, ProjectDefinition project) =>
        document is ProjectDefinition ? project.ProjectFileWriter is ContributedProjectFile : project.FormFormat is not null;

    // An add-in's project file with unsaved changes when its add-in went, which nobody was asked about.
    private bool StrandedProjectFile(ProjectDefinition project) =>
        IsRendererGone(project, project) && LastAnswer(project);

    private bool LastAnswer(object document) =>
        !letGo.TryGetValue(document, out _) && lastRenders.TryGetValue(document, out var last) && last.Edited;

    // An add-in that's still there refused to render what it rendered before, so the document has changed since, as in CantTell.
    // The last answer stood here too, and HexIDE quit without asking about a form whose only change was one its format can't
    // write (#8920). It does stand once the add-in has gone, which says nothing about the document. One that was never
    // rendered was refused as it opened, and nothing can edit or write it since.
    private bool CountsAsChanged(object document, ProjectDefinition project)
    {
        if (IsRendererGone(document, project) || !lastRenders.TryGetValue(document, out var last))
            return LastAnswer(document);
        // Kept as the answer, so that the document is named if the add-in goes now without anybody being asked.
        if (!last.Edited)
            lastRenders.AddOrUpdate(document, last with { Edited = true });
        return true;
    }

    private static bool IsRendererGone(object document, ProjectDefinition project) => document is ProjectDefinition
        ? project.ProjectFileWriter is ContributedProjectFile { Type.Withdrawn.IsCancellationRequested: true }
        : project.FormFormat is ContributedFormFormat { Type.Withdrawn.IsCancellationRequested: true };

    /// <summary>Forms and designer files whose unsaved edits the user let go as their add-in was taken out.</summary>
    private readonly ConditionalWeakTable<object, object> letGo = new();

    /// <inheritdoc/>
    public async Task<bool> ConfirmAddinWithdrawal(string addinId)
    {
        ContributedProjectType? type = null;
        var unsaved = new List<(object Document, string Name)>();
        foreach (var project in projectManager.LoadedProjects)
        {
            if (project.FormFormat is not ContributedFormFormat format
                // Who registered it, not the identity a grant gave it: disabling goes by the owner (#5625).
                || !string.Equals(format.Type.OwnerId, addinId, StringComparison.OrdinalIgnoreCase))
                continue;
            type = format.Type;
            unsaved.AddRange(project.Forms.Where(IsDirty).Select(form => ((object)form, form.Name)));
            unsaved.AddRange(project.Modules.Where(module => DesignerPartOf(module) is not null && IsDirty(module))
                .Select(module => ((object)module, module.Name)));
            if (project.ProjectFileWriter is ContributedProjectFile && IsDirty(project))
                unsaved.Add((project, project.Name));
        }
        if (type is null || unsaved.Count == 0)
            return true;

        var answer = await windowManager.MessageBox(
            string.Format(localization.GetString("Str.ContributedProject.WithdrawWithChanges"), type.Origin,
                string.Join("\n", unsaved.Select(member => $"  • {member.Name}"))),
            HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
        switch (answer)
        {
            case MessageBoxResult.Yes:
                // While its consent stands, because the user chose this. One that isn't written keeps the add-in, or its
                // edit would go with it.
                try
                {
                    foreach (var (document, _) in unsaved)
                        if (!await (document switch
                            {
                                FormDefinition form => SaveForm(form, saveAs: false),
                                ModuleDefinition module => SaveModule(module, saveAs: false),
                                _ => SaveProjectFile((ProjectDefinition)document),
                            }))
                            return false;
                }
                catch (Exception ex) when (ex is RenderRefusal or SourceEncodingRefusal or UnsavedMemberRefusal or OperationCanceledException)
                {
                    return false;
                }
                return true;
            case MessageBoxResult.No:
                foreach (var (document, _) in unsaved)
                    letGo.AddOrUpdate(document, document);
                return true;
            default:
                return false;
        }
    }

    // A project file is saved with its project, so the project is saved, and then it's written if nothing is left unsaved.
    private async Task<bool> SaveProjectFile(ProjectDefinition project)
    {
        await SaveProject(project, saveAs: false);
        return !IsDirty(project);
    }

    // What an add-in wrote can't be written once it has gone: each of its forms goes read-only, and what shows one is told.
    // Where nobody was asked first, an edit stays in crash recovery's last copy, and the user is told the rest wasn't kept.
    private void OnTypeWithdrawn(ContributedProjectType type)
    {
        var stranded = new List<string>();
        foreach (var project in projectManager.LoadedProjects)
        {
            if (project.FormFormat is not ContributedFormFormat format || !ReferenceEquals(format.Type, type))
                continue;
            if (project.ProjectFileWriter is ContributedProjectFile)
            {
                // Nothing writes its file now, so nothing may change what that file would say.
                if (LastAnswer(project)) stranded.Add(project.Name);
                project.Offers = project.Offers with
                {
                    WritesProjectFile = false, ChangesMembership = false, SetsReferences = false, SetsProperties = false,
                };
            }
            foreach (var form in project.Forms)
            {
                if (LastAnswer(form)) stranded.Add(form.Name);
                NoLongerWritable(form, type);
            }
            foreach (var module in project.Modules)
            {
                if (DesignerPartOf(module) is not { } designerPart) continue;
                if (LastAnswer(module)) stranded.Add(module.Name);
                NoLongerWritable(designerPart, type);
            }
        }
        if (stranded.Count == 0)
            return;
        Log.Warning("{Origin} went with unsaved changes to {Documents}", type.Origin, stranded);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => windowManager.MessageBox(
                string.Format(localization.GetString("Str.ContributedProject.WithdrawnWithChanges"), type.Origin,
                    string.Join("\n", stranded.Select(name => $"  • {name}"))),
                HexIDE.IDE.Distribution.DisplayName, MessageBoxButtons.Ok, MessageBoxIcon.Warning)
            .ListenErrors());
    }

    private void NoLongerWritable(FormDefinition designer, ContributedProjectType type)
    {
        designer.MarkUnfaithfulToSave(UnfaithfulSaveCause.ReadByAddin, $"{type.Origin} is no longer loaded, so nothing can write this");
        eventBus.Publish(new FormReadOnlyChangedEvent(designer));
    }

    // Each member's own file while File > Make points it at a copy. A tab can look at any moment, and compared with the copy,
    // which holds what was just written, unsaved work looked saved (#8799).
    private readonly Dictionary<object, string?> ownPaths = new(ReferenceEqualityComparer.Instance);

    private string? OwnPath(object member) => ownPaths.TryGetValue(member, out var own) ? own : MemberPath(member);

    private bool IsDirty(FormDefinition form) => !IsNeverRendered(form) && (WasKeptOver(form) || IsEdited(form));

    private bool IsDirty(ModuleDefinition module) => !IsNeverRendered(DesignerPartOf(module)) && (WasKeptOver(module) || IsEdited(module));

    // Nothing can render it, so there's nothing to compare. One that couldn't be written as it was read counts as changed once it has been
    // changed (IsEdited can't tell then).
    private static bool IsNeverRendered(FormDefinition? designer) =>
        designer is { Owner.Offers.WritesForms: false } or { IsUnwritableAndUnchanged: true };

    // Whether a save would write something else than what the member was last read from or written as.
    private bool IsEdited(FormDefinition form)
    {
        var path = OwnPath(form);
        if (path is null || IsScratchFile(form.Owner, path))
            return true;

        try
        {
            var (text, binary) = RenderForm(form, path);
            return Answered(form, form.Owner, SharedCopies(path).Count > 1
                ? !CopyMatches(form, text, binary)
                : !BaselineMatches(path, text) || CompanionWouldChange(form.Owner, path, binary));
        }
        catch (RenderRefusal)
        {
            return CountsAsChanged(form, form.Owner);
        }
        catch (Exception failure)
        {
            return CantTell(form, form.Name, failure);
        }
    }

    private bool IsEdited(ModuleDefinition module)
    {
        var path = OwnPath(module);
        if (path is null || IsScratchFile(module.Owner, path))
            return true;

        try
        {
            var (text, binary) = RenderModule(module, path);
            var edited = SharedCopies(path).Count > 1
                ? !CopyMatches(module, text, binary)
                : !BaselineMatches(path, text) || (DesignerPartOf(module) is not null && CompanionWouldChange(module.Owner, path, binary));
            return DesignerPartOf(module) is null ? edited : Answered(module, module.Owner, edited);
        }
        catch (RenderRefusal)
        {
            return CountsAsChanged(module, module.Owner);
        }
        catch (Exception failure)
        {
            return CantTell(module, module.Name, failure);
        }
    }

    /// <summary>
    /// Hash of what each file rendered to when it was last loaded or saved. Deliberately NOT the
    /// <see cref="IFileBaselineStore"/>, which holds the bytes actually on disk and answers a different
    /// question ("did the file change underneath us?", for the file watcher).
    ///
    /// Comparing a fresh render against the on-disk bytes would conflate "the user edited something" with
    /// "our serializer does not reproduce this file byte-for-byte" — and any serializer infidelity would
    /// then mark an untouched project dirty and prompt on every single close. Comparing render-to-render
    /// asks only whether the model changed, which is the question the save prompt is actually asking.
    /// </summary>
    /// <remarks>Two files whose names differ in capitals alone have an entry each where the disk tells them apart. With one for both, a save of either made the other count as unsaved.</remarks>
    private readonly Dictionary<string, string> renderBaselines = new(HostFilePath.OneFile);

    private bool BaselineMatches(string path, string rendered) =>
        renderBaselines.TryGetValue(path, out var known) && known == FileHasher.Hash(rendered);

    /// <summary>True when a save would write, change, or delete the companion binary (.frx/.ctx/.pgx).</summary>
    private bool CompanionWouldChange(ProjectDefinition project, string sourcePath, byte[]? binary)
    {
        if (CompanionPathOf(project, sourcePath) is not { } companionPath)
            return false;
        if (binary is { Length: > 0 })
            return !renderBaselines.TryGetValue(companionPath, out var known)
                   || known != FileHasher.Hash(binary);

        return renderBaselines.ContainsKey(companionPath); // had one, and a save would now delete it
    }

    /// <summary>
    /// Records what every file in <paramref name="project"/> renders to right now, establishing the
    /// "unedited" point. Called once after a project finishes loading; saves keep themselves current via
    /// <see cref="AtomicWriteText"/> / <see cref="AtomicWriteBytes"/>, which write the rendered content.
    /// </summary>
    private void SnapshotRenderBaselines(ProjectDefinition project)
    {
        // One that's never written is never edited, so there's nothing to compare (IsDirty).
        if (project is { AbsolutePath: { } projectPath, Offers.WritesProjectFile: true })
        {
            try
            {
                renderBaselines[projectPath] = FileHasher.Hash(RenderProjectFile(project, projectPath));
            }
            catch (RenderRefusal refusal)
            {
                Log.Warning("{Project}'s project file won't be written this session: {Reason}", project.Name, refusal.Reason);
                projectFilesRefusedAtOpen.AddOrUpdate(project, refusal);
            }
            // It counts as changed then, and a save says why it can't be written (CantTell).
            catch (Exception failure)
            {
                Log.Warning(failure, "{Project}'s project file can't be rendered", project.Name);
            }
        }

        foreach (var form in project.Forms)
            SnapshotRenderBaseline(form);

        foreach (var module in project.Modules)
            SnapshotRenderBaseline(module);
    }

    /// <summary>
    /// Re-establishes the "unedited" point for a single form. Called after a load and after
    /// <see cref="ReloadFormFromDisk"/> adopts external content — without it the render baseline would
    /// still describe the pre-reload model, so an untouched form would report itself as edited.
    /// </summary>
    /// <remarks>
    /// Nothing that one form throws here goes further. It ended the opening of its project, and what comes last there never came: the offer
    /// to restore unsaved work after a crash, the notes and the tabs. Every file behind it counted as unsaved, too (#9238).
    /// </remarks>
    private void SnapshotRenderBaseline(FormDefinition form)
    {
        if (form.AbsolutePath is not { } path || !form.Owner.Offers.WritesForms)
            return;
        try
        {
            var (text, binary) = RenderForm(form, path);
            RecordRender(form.Owner, path, text, binary);
            RememberCopy(form, path, text, binary);
            Answered(form, form.Owner, edited: false);
        }
        catch (RenderRefusal refusal)
        {
            RefusedAtRead(form, form, refusal);
        }
        catch (Exception failure)
        {
            FailedAtRead(form, form, form.Name, failure);
        }
    }

    // A format that can't render what it has just read can't save it, so the form opens read-only, as if its reader had said
    // so. Its words go with it where it gave any, and the IDE's own go to the log. What it rendered before a reload says nothing
    // about what was read since, and would have the form count as changed.
    private void RefusedAtRead(object document, FormDefinition designer, RenderRefusal refusal)
    {
        lastRenders.Remove(document);
        keptOver.Remove(document);
        designer.MarkUnfaithfulToSave(UnfaithfulSaveCause.RefusedByFormat, refusal.AddinWords ?? "");
    }

    // The same for a form of VB6's own format. No save could write it either, so it opens read-only, and a save of the project leaves it
    // out and writes the others.
    private void FailedAtRead(object document, FormDefinition designer, string name, Exception failure)
    {
        Log.Warning(failure, "{Document} can't be written as it was read, so it's read-only", name);
        keptOver.Remove(document);
        designer.MarkCouldNotBeWritten(failure.Message);
    }

    /// <inheritdoc cref="SnapshotRenderBaseline(FormDefinition)"/>
    private void SnapshotRenderBaseline(ModuleDefinition module)
    {
        if (module.AbsolutePath is not { } path || (DesignerPartOf(module) is not null && !module.Owner.Offers.WritesForms))
            return;

        RenderedFile rendered;
        try
        {
            rendered = RenderModule(module, path);
        }
        catch (RenderRefusal refusal) when (DesignerPartOf(module) is { } designerPart)
        {
            RefusedAtRead(module, designerPart, refusal);
            return;
        }
        catch (Exception failure)
        {
            // A module without a designer is its text, so nothing is known that throws here. It would count as changed (CantTell).
            if (DesignerPartOf(module) is { } designer)
                FailedAtRead(module, designer, module.Name, failure);
            else
                Log.Warning(failure, "{Document} can't be rendered", module.Name);
            return;
        }
        RememberCopy(module, path, rendered.Text, rendered.Companion);
        if (DesignerPartOf(module) is not null)
        {
            RecordRender(module.Owner, path, rendered.Text, rendered.Companion);
            Answered(module, module.Owner, edited: false);
        }
        else
            renderBaselines[path] = FileHasher.Hash(rendered.Text);
    }

    private void RecordRender(ProjectDefinition project, string path, string text, byte[]? binary)
    {
        renderBaselines[path] = FileHasher.Hash(text);
        if (CompanionPathOf(project, path) is not { } companionPath)
            return;
        if (binary is { Length: > 0 })
            renderBaselines[companionPath] = FileHasher.Hash(binary);
        else
            renderBaselines.Remove(companionPath);
    }
}
