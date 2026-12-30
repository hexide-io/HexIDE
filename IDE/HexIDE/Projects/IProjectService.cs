using System.Threading.Tasks;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Projects;

public interface IProjectService
{
    /// <summary>Shows the project chooser, unloading existing projects only after confirmation when requested.</summary>
    Task CreateNewProject(bool replaceExisting = false);
    Task CreateNewProject(IProjectTemplate template);

    /// <summary>
    /// Makes a new project from the first first-party Standard EXE template registered, as <c>--newproject</c> does (#3411
    /// slice 10b). Today that's VB6's.
    /// </summary>
    Task CreateDefaultProject();
    /// <param name="closingIde">HexIDE itself closes, which ends a program without asking.</param>
    Task UnloadAllProjects(bool closingIde = false);

    /// <summary>
    /// Asks, with the question typing asks, before <paramref name="project"/>'s code changes under its program, running or stopped,
    /// and ends the program once the developer agrees (#8991). False on Cancel. True without a question where no program of its runs.
    /// </summary>
    Task<bool> EndProgramToChange(ProjectDefinition project);
    Task<bool> SaveProjectFileText(HexIDE.Forms.ViewModels.ProjectFileDocumentViewModel tab);
    Task<bool> ConfirmProjectFileClose(HexIDE.Forms.ViewModels.ProjectFileDocumentViewModel tab);
    Task UnloadProject(ProjectDefinition project);
    /// <summary>Removes a form or module from its project, offering to save unsaved changes first.</summary>
    Task RemoveDocument(DocumentIdentity document);

    /// <summary>Takes a form or module out of its project without asking about its changes, which the caller has looked at.</summary>
    void TakeOut(DocumentIdentity document);
    Task OpenProject();
    Task OpenProject(string path);
    Task SaveProject(ProjectDefinition project, bool saveAs);
    Task SaveProjectToDirectory(ProjectDefinition project, string directory);
    Task SaveAllProjects(bool saveAs);
    /// <summary>
    /// The name Add Form gives a new form: the first free <c>Form{n}</c> (<see cref="ProjectNaming.NextFreeName"/>)
    /// whose file, and the binary file beside it, are not already in the project's folder.
    /// </summary>
    /// <remarks>
    /// The name is the file name the form's first save suggests. So a name the project does not use can still be
    /// taken: by another project's file in a shared folder, or by a file the project file names for a member that did
    /// not load (hexide-io/HexIDE#738).
    /// </remarks>
    string NextFreeFormName(ProjectDefinition project);

    /// <summary>
    /// The name Add Module, Add Class Module, Add User Control and Add Property Page give a new module of
    /// <paramref name="kind"/>, as <see cref="NextFreeFormName"/> gives a form's.
    /// </summary>
    string NextFreeModuleName(ProjectDefinition project, ModuleKind kind);

    /// <summary>
    /// Adds a new form to <paramref name="project"/>, with no file: the project's next save writes it, asking where,
    /// as VB6 does (#489, #500). The same holds for the other three Add methods.
    /// </summary>
    /// <param name="interactive">As for <see cref="SaveForm"/>.</param>
    /// <exception cref="HexIDE.IDE.SourceEncodingRefusal">The new file's code page, or the project file's, cannot
    /// hold <paramref name="name"/>. Nothing was added.</exception>
    Task<FormDefinition> AddNewForm(ProjectDefinition project, string name, bool interactive = true);
    Task<ModuleDefinition> AddNewModule(ProjectDefinition project, string name, ModuleKind kind, bool interactive = true);
    Task<ModuleDefinition> AddNewUserControl(ProjectDefinition project, string name, bool interactive = true);
    Task<ModuleDefinition> AddNewPropertyPage(ProjectDefinition project, string name, bool interactive = true);

    /// <summary>
    /// Adds a <c>.frm</c> that already exists on disk.
    /// </summary>
    /// <remarks>
    /// Nothing is added when the file cannot be parsed — a form HexIDE cannot read is not one it should
    /// pretend to carry — and nothing is added when the name the file asks for is one this project already
    /// uses, or is not a VB6 name at all. The result says which, because Add File takes several files at
    /// once and "one of them was refused" is not an answer anybody can act on.
    /// </remarks>
    Task<Adopted<FormDefinition>> AddExistingForm(ProjectDefinition project, string absolutePath);

    /// <summary>
    /// Adds a module file that already exists on disk, as <paramref name="kind"/>.
    ///
    /// <para>
    /// The counterpart to <see cref="AddNewModule"/>: that one authors a file and then adds it, this one
    /// adopts a file the developer already has. It reads through the very same path project load uses, so
    /// an adopted module is indistinguishable from one that arrived in the <c>.vbp</c> — same preserved
    /// header, same on-disk baseline, same companion blob handling.
    /// </para>
    /// </summary>
    Task<Adopted<ModuleDefinition>> AddExistingModule(
        ProjectDefinition project, string absolutePath, ModuleKind kind);

    /// <summary>
    /// Adds a file the project will carry but never compile. Nothing is read or written — a related
    /// document is a path and a name, and the editor reads it on demand.
    /// </summary>
    Task<RelatedDocumentDefinition> AddExistingRelatedDocument(ProjectDefinition project, string absolutePath);
    /// <summary>
    /// Saves one form, asking where when it has no file yet or <paramref name="saveAs"/> is set. Returns false
    /// when HexIDE cannot reproduce it, and nothing was written.
    /// </summary>
    /// <param name="interactive">
    /// False for an automation caller. No refusal is shown as a dialog: it comes back as false, or as the
    /// <see cref="HexIDE.IDE.SourceEncodingRefusal"/> when the code page cannot hold the text, which names the
    /// character. A dialog would hold the caller's reply until a person dismissed it. The picker is NOT
    /// suppressed for pathless documents or Save As. Existing scratch files are persisted in place.
    /// A caller must not ask for a picker nobody will answer: check
    /// <see cref="HexIDE.IDE.ScriptedFileDialogs.WouldShowPicker"/> first.
    /// </param>
    /// <exception cref="HexIDE.IDE.SourceEncodingRefusal">The form's code page cannot hold its text. Nothing
    /// was written; a person has been shown the warning unless <paramref name="interactive"/> is false.</exception>
    Task<bool> SaveForm(FormDefinition form, bool saveAs, bool interactive = true, SaveRewriteReport? rewrites = null);

    /// <summary>Saves one module, as <see cref="SaveForm"/> saves a form.</summary>
    /// <param name="interactive">As for <see cref="SaveForm"/>.</param>
    Task<bool> SaveModule(ModuleDefinition module, bool saveAs, bool interactive = true, SaveRewriteReport? rewrites = null);

    /// <summary>
    /// Whether a carried file may be written at <paramref name="path"/>, judged as a member's save is (#6002): asked about
    /// outside its project's folder, and refused outside this computer's own drives. A refusal or a No is said in the
    /// status bar. Its editor asks this before every write, since nothing else writes a carried file.
    /// </summary>
    /// <param name="interactive">False for an automation caller, which is never asked: one that would need asking, or a
    /// file outside this computer's own drives, gets an <see cref="InvalidOperationException"/> and nothing is written.</param>
    Task<bool> MayWriteCarriedFile(RelatedDocumentDefinition document, string path, bool interactive = true);

    /// <summary>
    /// Re-reads <paramref name="form"/>'s <c>.frm</c> (and companion <c>.frx</c>) from disk and updates the
    /// existing in-memory model in place (code + components), refreshing the on-disk baseline. Returns
    /// false if the file is missing or fails to parse, or if the form was edited while it was read. Used by the file watcher to
    /// adopt external changes.
    /// </summary>
    Task<bool> ReloadFormFromDisk(FormDefinition form);

    /// <summary>
    /// Re-reads <paramref name="module"/>'s source from disk and updates the existing in-memory model in
    /// place (code, plus the FormPart for UserControl/PropertyPage), refreshing the on-disk baseline.
    /// Returns false if the file is missing, or if the module was edited while it was read. Used by the file watcher to adopt
    /// external changes.
    /// </summary>
    Task<bool> ReloadModuleFromDisk(ModuleDefinition module);

    /// <summary>
    /// Gives those of <paramref name="readAgain"/> the names in their files that couldn't have them when they were read and can
    /// now, since another module has given its name up (#8587). Returns the ones whose name still isn't free. They keep their own.
    /// </summary>
    Task<IReadOnlyCollection<ModuleDefinition>> TakeNamesSetFree(IReadOnlyCollection<ModuleDefinition> readAgain);

    /// <summary>
    /// <see cref="TakeNamesSetFree"/>, and then says which of <paramref name="readAgain"/> keep another name than their files
    /// have. For whoever has read files again, once nothing that could set a name free is still to come.
    /// </summary>
    Task SettleNames(IReadOnlyCollection<ModuleDefinition> readAgain);

    /// <summary>
    /// True when saving <paramref name="form"/> would change what is on disk — i.e. the in-memory model
    /// holds edits that have not been written. The form is rendered through the very serializer its save
    /// path uses and compared against the baseline recorded at load/save/reload, so the answer cannot
    /// drift from what a save would actually write.
    ///
    /// Used by the file watcher to classify a <b>not-open</b> form: a <c>.frm</c> is layout + code, so its
    /// disk bytes cannot be hashed against an editor buffer the way a <c>.bas</c> can.
    /// </summary>
    bool HasUnsavedChanges(FormDefinition form);

    /// <summary>The module counterpart: whether saving would change what was last loaded or saved.</summary>
    bool HasUnsavedChanges(ModuleDefinition module);

    /// <summary>
    /// Whether all that's unsaved in a form or module is the name that a UserControl on it took from its own file (#9259). Nobody has
    /// changed anything there, so its file is read again without a question when that has changed too.
    /// </summary>
    bool IsUntouchedButForNames(object member);

    /// <summary>
    /// Whether a save has asked about this form or module, Reload was the answer, and the reload is still to come or under way.
    /// The file watcher then neither asks about it nor reloads it (#8538).
    /// </summary>
    bool IsToBeReloaded(object member);

    /// <summary>
    /// Says that a form or module was kept as it is over another program's version of its file, or that the question about that was closed without an answer. It
    /// counts as unsaved until it's saved or read again, also once the edit that was kept is undone (#8852).
    /// </summary>
    void KeptOver(object member);

    /// <summary>
    /// Says what code the window of a form or module shows, with each change. Once an Undo has brought back what it was read from, an answer to keep it no longer counts.
    /// </summary>
    void CodeIsNow(object member, string code);

    /// <summary>
    /// The version of its file, and of its companion, that a form or module was last read from or written as: the hash of what each
    /// held, null for one that wasn't there. Each project's copy of a shared file has its own (#2756). Null for a member that has none.
    /// </summary>
    (string? File, string? Companion)? VersionReadFrom(object member);

    /// <summary>
    /// Whether a form or module was left behind when another project's copy of the same file was saved, by No to updating it. Its
    /// text is in no file any more, though it counts as saved (#8741).
    /// </summary>
    bool WasKeptBack(object member);

    /// <summary>
    /// Whether HexIDE is writing files: a save is under way, or a Make, during which a project's own paths name copies. What a
    /// project file on disk says then can't be taken over.
    /// </summary>
    bool IsWritingFiles { get; }

    /// <summary>
    /// Called when an open project's own file has changed on disk, as after a switch of git branch (#8586). With nothing unsaved
    /// the project is opened again from it, as Reload in a save's question does. Where only settings changed that the IDE passes
    /// through, they're taken over and everything stays open. It waits a few seconds for files the project file names.
    /// </summary>
    /// <param name="project">The open project.</param>
    /// <param name="busy">Whether the user is in the middle of something, such as a dialog.</param>
    /// <param name="keptBack">The forms and modules of which <see cref="WasKeptBack"/> before any project was opened again.</param>
    Task<ProjectFileChange> TakeProjectFileChange(ProjectDefinition project, Func<bool> busy, IReadOnlyCollection<object> keptBack);

    /// <summary>
    /// Opens a project again from its changed file, once the user has chosen that. What's unsaved is asked about first, as closing
    /// asks, except in <paramref name="givenUp"/>: the forms and modules that the question named, each as <see cref="AsTheyAre"/>
    /// said when it was answered. One that was typed into since is asked about. The ones in <paramref name="keptBack"/> are asked
    /// about as unsaved ones are. False where that was cancelled, or the file can't be read, and then everything is as it was.
    /// </summary>
    Task<bool> ReloadProjectFile(ProjectDefinition project, IReadOnlyDictionary<object, string> givenUp, IReadOnlyCollection<object> keptBack);

    /// <summary>What these forms and modules hold now, unsaved text and pictures included, to tell later whether they still do.</summary>
    IReadOnlyDictionary<object, string> AsTheyAre(IEnumerable<object> members);

    /// <summary>The project-file counterpart, using the save prompt's dirty check.</summary>
    bool HasUnsavedChanges(ProjectDefinition project);

    /// <summary>
    /// The name of the first loaded project with anything the save prompt on exit would offer to save, its project file,
    /// a form, a module or a carried file, after open editors are applied to the model as that prompt does; or null when
    /// there is none.
    /// </summary>
    string? FirstUnsavedProjectName();

    /// <summary>
    /// Asked before an add-in is turned off or its consent withdrawn, while its format can still write: whether any form,
    /// UserControl or PropertyPage it reads has unsaved changes, and if so what to do, as closing a project asks. Save writes
    /// them now, Don't Save lets them go, and Cancel keeps the add-in.
    /// </summary>
    /// <param name="addinId">The add-in's manifest id.</param>
    /// <returns>True when the add-in may be taken out: nothing was unsaved, they were saved, or the user let them go.</returns>
    Task<bool> ConfirmAddinWithdrawal(string addinId);

    /// <summary>
    /// Every loaded project that has something unsaved, with what a save would write for each of its unsaved files,
    /// for crash recovery's backup (hexide-io/HexIDE#499). Writes nothing. Call it on the UI thread: it first brings in
    /// whatever an open editor or designer holds ahead of its model, as a save does.
    /// </summary>
    IReadOnlyList<HexIDE.Recovery.UnsavedProject> CaptureUnsavedWork();

    /// <summary>
    /// The files that the last <see cref="CaptureUnsavedWork"/> couldn't write as they are now. It has the copy from before of each, or none.
    /// </summary>
    IReadOnlyList<(ProjectDefinition Project, string File)> NotCopied { get; }

    /// <summary>
    /// Puts recovered work into <paramref name="form"/>, as a reload from disk would, but leaves its baselines as they
    /// are, so it reads as unsaved and only a save writes it (hexide-io/HexIDE#499). False when the text can't be read.
    /// </summary>
    bool ApplyRecovered(FormDefinition form, HexIDE.Recovery.UnsavedFile content);

    /// <summary>The module counterpart of <see cref="ApplyRecovered(FormDefinition, HexIDE.Recovery.UnsavedFile)"/>.</summary>
    bool ApplyRecovered(ModuleDefinition module, HexIDE.Recovery.UnsavedFile content);

    /// <summary>Applies a recovered form using the snapshot's encoding and source read outcome.</summary>
    bool ApplyRecovered(FormDefinition form, HexIDE.Recovery.UnsavedDocument document);

    /// <summary>Applies a recovered module using the snapshot's encoding and source read outcome.</summary>
    bool ApplyRecovered(ModuleDefinition module, HexIDE.Recovery.UnsavedDocument document);

    /// <summary>Whether <paramref name="form"/> already renders as <paramref name="content"/>, so restoring it would change nothing.</summary>
    bool RecoveredMatches(FormDefinition form, HexIDE.Recovery.UnsavedFile content);

    /// <summary>The module counterpart of <see cref="RecoveredMatches(FormDefinition, HexIDE.Recovery.UnsavedFile)"/>.</summary>
    bool RecoveredMatches(ModuleDefinition module, HexIDE.Recovery.UnsavedFile content);

    /// <summary>
    /// Whether <paramref name="form"/> has unsaved changes that somebody made. Opening a form whose two names disagree changes it
    /// too (#1407), and as long as it's still as it was opened, there's nothing in it to lose (#8722).
    /// </summary>
    bool HasUnsavedWork(FormDefinition form);

    /// <summary>The module counterpart of <see cref="HasUnsavedWork(FormDefinition)"/>.</summary>
    bool HasUnsavedWork(ModuleDefinition module);

    /// <summary>
    /// Records, for a project about to be opened from its backup, that <paramref name="groupFile"/> listed the project file at
    /// <paramref name="projectFile"/>, so a save of it asks as it would have in the session that ended (#6030). A listing
    /// this session has seen for itself stands.
    /// </summary>
    void RecoveredListing(string projectFile, string groupFile);

    /// <summary>
    /// Reads the file that <paramref name="document"/> had been saved as when its backup was taken, for <paramref name="member"/>,
    /// which the project lists by the file it had before (#8688). Null when it isn't one. Nothing changes until it's put in place.
    /// </summary>
    Task<HexIDE.Recovery.ReadMember?> ReadMovedFile(DocumentIdentity member, HexIDE.Recovery.UnsavedDocument document);

    /// <summary>
    /// Reads the file of <paramref name="document"/>, which <paramref name="project"/> doesn't list. Null when it isn't one.
    /// Nothing changes until it's put in place.
    /// </summary>
    Task<HexIDE.Recovery.ReadMember?> ReadUnlistedFile(ProjectDefinition project, HexIDE.Recovery.UnsavedDocument document);

    /// <summary>Whether <paramref name="document"/>'s backed-up content can be read as what it is, or it has none.</summary>
    bool CanReadRecovered(ProjectDefinition project, HexIDE.Recovery.UnsavedDocument document);

    /// <summary>
    /// Adds a recovered form or module that <paramref name="project"/> doesn't have, with no file, and returns it. Null
    /// when it has no content, its name is taken, or its text can't be read.
    /// </summary>
    object? AddRecovered(ProjectDefinition project, HexIDE.Recovery.UnsavedDocument document);

    /// <summary>
    /// Rebuilds a project that had no file when its run ended, from its backup, as an unsaved project holding its
    /// documents, and loads it. Null when the backup can't be put back.
    /// </summary>
    /// <param name="backup">The project's backup.</param>
    /// <param name="unplaced">
    /// Takes the file name of each unsaved text that found no place in the project. While there is one, the backup is the only
    /// place that has it, and must be kept (#8639).
    /// </param>
    Task<ProjectDefinition?> RestoreUnsavedProject(HexIDE.Recovery.UnsavedProject backup, ICollection<string> unplaced);

    Task MakeProject();
    Task MakeProject(ProjectDefinition project, string? exePath = null, string? startIn = null, IProjectToolchain? toolchain = null);
    Task MakeProjectGroup();

    /// <summary>
    /// Whether a maker is registered for <paramref name="project"/>'s type (#5621). File > Make and Make Project Group are
    /// offered only for a project that has one, so with no provider installed neither is.
    /// </summary>
    bool CanMake(ProjectDefinition? project);

    /// <summary>Raised, on the UI thread, when a maker is registered or withdrawn, so what's offered can be asked again.</summary>
    event Action? MakersChanged;
    Task EditProjectProperties(ProjectDefinition project);
    Task EditProjectReferences(ProjectDefinition project);
    Task EditProjectComponents(ProjectDefinition project);
}
