using HexIDE.IDE;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.ProjectElements;

public partial class ProjectDefinition : INotifyPropertyChanged
{
    /// <summary>Source encoding retained through saves and path changes.</summary>
    public Vb6TextEncoding TextEncoding { get; set; } = Vb6TextEncoding.Source;

    /// <summary>The project's VBA7 target, independent of the engine or IDE profile (#4245).</summary>
    public VbaBitness VbaBitness { get; set; }

    private FormDefinition? startupForm;
    private bool startsAtSubMain;
    private bool subMainIsImplied;
    private string? absolutePath;
    private string name;
    private string description = "";
    private VBProjectType projectType;

    private List<FormDefinition> forms = new();
    private List<ModuleDefinition> modules = new();
    private List<RelatedDocumentDefinition> relatedDocuments = new();
    private List<VbReference> references = new();

    public ProjectDefinition(VBProjectType projectType, string name)
    {
        this.name = name;
        this.projectType = projectType;
    }

    public FormDefinition? StartupForm
    {
        get => startupForm;
        set
        {
            // The two are mutually exclusive: a project starts at a form OR at Sub Main, never both.
            if (value is not null) startsAtSubMain = subMainIsImplied = false;
            SetField(ref startupForm, value);
        }
    }

    /// <summary>
    /// True when the project's startup object is <c>Sub Main</c> rather than a form —
    /// <c>Startup="Sub Main"</c> in the .vbp, and the ordinary shape of a code-only Standard EXE.
    /// </summary>
    ///
    /// <remarks>
    /// The startup object is a user choice, not a property of the project type: VB6's Project Properties
    /// dialog lists <c>Sub Main</c> alongside every form. Modelling it as a nullable
    /// <see cref="StartupForm"/> alone left <c>Sub Main</c> with nowhere to live, so a project with no
    /// forms could not run at all (#210).
    ///
    /// <para>
    /// The third state VB6 allows — <c>Startup="(None)"</c> — needs no flag of its own: it is simply
    /// neither, which is what a project with no matching form and this false already means. In a Standard EXE with a
    /// <c>Sub Main</c>, VB6 starts there all the same: see <see cref="SubMainIsImplied"/>.
    /// </para>
    /// </remarks>
    public bool StartsAtSubMain
    {
        get => startsAtSubMain;
        set
        {
            if (value) startupForm = null;
            if (value != startsAtSubMain) subMainIsImplied = false;
            SetField(ref startsAtSubMain, value);
        }
    }

    /// <summary>
    /// Whether the project starts at <c>Sub Main</c> only because its file names nothing that can start, by a <c>Startup=</c>
    /// line that names no form of the project, or by none in a project with no form (#8012). Nobody chose it, so a save
    /// keeps the file's own line, or its lack of one, for as long as that still means <c>Sub Main</c>.
    /// </summary>
    /// <remarks>Setting it true makes <see cref="StartsAtSubMain"/> true. Choosing another startup object clears it.</remarks>
    public bool SubMainIsImplied
    {
        get => subMainIsImplied;
        set
        {
            if (value) StartsAtSubMain = true;
            subMainIsImplied = value;
        }
    }

    public string? AbsolutePath
    {
        get => absolutePath;
        set => SetField(ref absolutePath, value);
    }

    /// <summary>
    /// The manifest id of the add-in whose project type opened this project, VB6's own (<c>hexide.vb6</c>) included since
    /// #3411's slice 10b; null only for a project nothing opened, such as a test's. It says who the project belongs to, for
    /// messages, logs and selecting that add-in's default launch, and is never a question of whether HexIDE may change it:
    /// that's <see cref="Offers"/>.
    /// </summary>
    public string? ContributedBy { get; set; }

    /// <summary>
    /// What this project's type lets the IDE do with it. A project the IDE read itself offers everything. Set again when the
    /// type that opened it is withdrawn, which leaves it offering nothing.
    /// </summary>
    public ProjectOffers Offers { get; set; } = ProjectOffers.Everything;

    /// <summary>
    /// What reads and renders this project's forms, where that isn't the IDE's own format. Every read and render of one of
    /// its forms goes through this, so a project an add-in opened never has a form read or written as a VB6 file.
    /// </summary>
    public HexIDE.IDE.IFormFileFormat? FormFormat { get; init; }

    /// <summary>
    /// The format this project's file and its members are read and written with, set by whatever opened or made the project
    /// (#4053, #3411 slice 10). <see cref="FormFormat"/>, where set, still decides its forms. Null only for a project nothing
    /// opened, such as a test's, which the IDE's own format serves until #3411's slice 10b gives every project a format.
    /// </summary>
    public HexIDE.IDE.IProjectFileFormat? Format { get; set; }

    /// <summary>
    /// What renders this project's own file, where that isn't the IDE's own format. Every render of the project file goes
    /// through this, so a project an add-in opened never has its file written as a <c>.vbp</c>.
    /// </summary>
    public HexIDE.IDE.IProjectFileWriter? ProjectFileWriter { get; init; }

    /// <summary>The title of the add-in that opened this project, for display; null when <see cref="ContributedBy"/> is.</summary>
    public string? ContributorTitle { get; set; }

    /// <summary>
    /// The folders a contributed project lists, relative to its file's folder, which the Project Explorer shows even when
    /// they hold nothing. Empty for a .vbp, whose folders are those of its members.
    /// </summary>
    public IReadOnlyList<string> ListedFolders { get; set; } = [];

    /// <summary>
    /// Where a never-saved project's files actually live, unique to this project instance.
    ///
    /// <para>
    /// A project that has not been saved still writes real files the moment the user adds a form or a
    /// module — HexIDE diverges from VB6 there deliberately, so a crash does not take the work with it.
    /// The directory used to be keyed on the project NAME, and every new Standard EXE is called
    /// <c>Project1</c>, so every first project of every session shared one directory. Observed on a
    /// development machine: eleven files from four days of unrelated sessions in a single folder, with
    /// adding a <c>Module1</c> silently destroying a previous session's <c>Module1.bas</c>
    /// (hexide-io/HexIDE#260).
    /// </para>
    ///
    /// <para>
    /// Assigned once, lazily, and never reused. It is deliberately NOT the same question as
    /// <see cref="AbsolutePath"/>: having somewhere to put files and having been saved are different
    /// states, and conflating them is what produced a shared directory nobody chose.
    /// </para>
    /// </summary>
    public string? WorkingDirectory
    {
        get => workingDirectory;
        set => SetField(ref workingDirectory, value);
    }

    private string? workingDirectory;

    public string Name
    {
        get => name;
        set => SetField(ref name, value);
    }

    public string Description
    {
        get => description;
        set => SetField(ref description, value);
    }

    public VBProjectType ProjectType
    {
        get => projectType;
        set => SetField(ref projectType, value);
    }

    public IReadOnlyList<FormDefinition> Forms => forms;
    public IReadOnlyList<ModuleDefinition> Modules => modules;

    /// <summary>
    /// Files the project carries but does not compile. Separate from <see cref="Modules"/> on purpose —
    /// see <see cref="RelatedDocumentDefinition"/>: everything that iterates Modules would otherwise need a
    /// guard, and a missed guard damages a file the developer never edited.
    /// </summary>
    public IReadOnlyList<RelatedDocumentDefinition> RelatedDocuments => relatedDocuments;
    public IReadOnlyList<VbReference> References => references;

    /// <summary>Whether the project's reference list is known, even when it is empty.</summary>
    public bool ReferencesRead { get; set; }

    // Session state: References OK regroups saves even when its selection is unchanged (#2274).
    public bool ReferencesDialogAccepted { get; set; }

    // Recognised .vbp keys in read order. Empty for a new project, which uses the writer's default order.
    public List<string> KnownLineKeys { get; } = new();

    // Unknown key=value lines from the .vbp file (before any [Section] header), preserved verbatim.
    // PositionHint = count of recognised keys seen before each unknown line.
    public List<(int PositionHint, string RawLine)> UnknownPreSectionLines { get; } = new();

    /// <summary>
    /// Read a <c>key=value</c> line the project loader kept verbatim.
    /// </summary>
    /// <remarks>
    /// These keys are deliberately read from the preserved lines rather than promoted into the project
    /// model. Modelling a key means the writer owns emitting it, and the <c>.vbp</c> currently round-trips
    /// byte-for-byte against VB6's own files — not worth risking that gate to read a caption.
    /// </remarks>
    public string? PreSectionValue(string key)
    {
        foreach (var (_, raw) in UnknownPreSectionLines)
        {
            var line = raw.TrimStart();
            if (!line.StartsWith(key + "=", System.StringComparison.OrdinalIgnoreCase)) continue;

            var value = line[(key.Length + 1)..].Trim();

            // Quoted titles read back without either quote under F5 and compiled p-code (#2413).
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
                value = value[1..^1];
            else if (value.Length >= 1 && value[0] == '"')
                value = value[1..];

            return value;
        }
        return null;
    }

    /// <summary>The key of a project's Conditional Compilation Arguments in its <c>.vbp</c>.</summary>
    public const string ConditionalArgumentsKey = "CondComp";

    /// <summary>
    /// The project's Conditional Compilation Arguments, by name in any case, or null where vb6.exe refuses its
    /// <c>CondComp</c> line. No line, or an empty one, is no arguments.
    /// </summary>
    public IReadOnlyDictionary<string, short>? ConditionalArguments() =>
        HexIDE.Language.ConditionalCompilation.TryParseArguments(PreSectionValue(ConditionalArgumentsKey), out var arguments)
            ? arguments
            : null;

    /// <summary>
    /// The position hint of an <c>Object=</c> line the Components dialog added, which the writer resolves to just after the
    /// last <c>Form=</c> line: where VB6's Save Project put one (measured, #1103).
    /// </summary>
    public const int AfterFormsHint = -1;

    /// <summary>Reference a control library by its <c>.vbp</c> line, as the Components dialog does (#1103).</summary>
    public void AddObjectLine(string line)
    {
        UnknownPreSectionLines.Add((AfterFormsHint, line));
        ObjectReferencesChanged?.Invoke(this);
    }

    /// <summary>Drop every <c>Object=</c> line naming <paramref name="guid"/>. True where there was one.</summary>
    public bool RemoveObjectReference(string guid)
    {
        if (UnknownPreSectionLines.RemoveAll(l => ObjectReference.TryParse(l.RawLine, out var r) && r.Names(guid)) == 0)
            return false;
        ObjectReferencesChanged?.Invoke(this);
        return true;
    }

    /// <summary>Raised when the Components dialog adds or drops an <c>Object=</c> line, which the toolbox follows (#1103).</summary>
    public event Action<ProjectDefinition>? ObjectReferencesChanged;

    /// <summary>The control libraries the project's <c>Object=</c> lines name, in the order it lists them (#1082).</summary>
    public IEnumerable<ObjectReference> ObjectReferences =>
        UnknownPreSectionLines.Select(l => ObjectReference.TryParse(l.RawLine, out var r) ? r : (ObjectReference?)null)
            .Where(r => r is not null).Select(r => r!.Value);

    // Verbatim .vbp item lines (Form=/UserDocument=/...) for project items that were parsed but not
    // loaded into the live model — e.g. a UserDocument (.dob, unsupported) or a Form whose .frm file is
    // missing on disk. Carried so an open->save round-trip never drops the node, even on a host that
    // lacks the file or a non-Windows machine. Project Explorer surfaces these with missing/unsupported markers.
    public List<string> PreservedItemLines { get; } = new();

    // Indexed by the kept line's position in PreservedItemLines, never by its text or rebased path.
    public Dictionary<int, int> PreservedItemLineSlots { get; } = new();

    public void PreserveItemLine(string line, int slot)
    {
        PreservedItemLineSlots.Add(PreservedItemLines.Count, slot);
        PreservedItemLines.Add(line);
    }

    private readonly List<RefusedPath> refusedMembers = [];
    private System.Collections.ObjectModel.ReadOnlyCollection<RefusedPath>? refusedMembersView;

    /// <summary>
    /// The members the project's file names that its load refused, as the file wrote them: each named another computer, a
    /// device or a file stream, or led through a link off this computer (#5920). Their lines are kept among
    /// <see cref="PreservedItemLines"/>, beside members that are only missing.
    /// </summary>
    /// <remarks>
    /// The load never reached them, but a language server reading the project's file itself could, so they are evidence
    /// the project names places off this computer (#7484). Recorded as text only: nothing here touches them.
    /// </remarks>
    /// <para>
    /// Append-only: a security gate reads it (#7484), so nothing holding the project can take a refusal back.
    /// </para>
    public IReadOnlyList<RefusedPath> RefusedMembers => refusedMembersView ??= refusedMembers.AsReadOnly();

    /// <summary>Records a member the load refused, as the project's file wrote it and where that leads, joined by text alone.</summary>
    public void RecordRefusedMember(string written, string where)
    {
        refusedMembers.Add(new RefusedPath(written, where));
        // One recorded on a project already open holds it from here on, and a language server may have been told about it (#7906).
        OnPropertyChanged(nameof(RefusedMembers));
    }

    // The folder those lines, and each related document's original line, name their files relative to: the folder of
    // the project file they were read from. It stays put when the project file moves, so a Save As to another folder
    // writes each line relative to the new one rather than leaving it naming a file beside the new project file
    // (#737). Null for a project not read from a file; its lines are then taken relative to AbsolutePath's folder.
    public string? ItemLinesDirectory { get; set; }

    // The startup form's NAME as read from the .vbp. Retained even when the form itself couldn't be
    // loaded (missing .frm), so the Startup= line survives round-trip. StartupForm.Name takes precedence.
    public string? StartupFormName { get; set; }

    // Everything from the first [SectionName] line to EOF in the .vbp, preserved verbatim.
    public string? ExtensionTail { get; set; }

    public void AddReference(VbReference r)
    {
        if (!references.Contains(r))
            {
            references.Add(r);
            OnPropertyChanged(nameof(References));
        }
    }

    public void RemoveReference(VbReference r)
    {
        if (references.Remove(r)) OnPropertyChanged(nameof(References));
    }

    public void SetReferences(IEnumerable<VbReference> newReferences)
    {
        references.Clear();
        references.AddRange(newReferences);
        OnPropertyChanged(nameof(References));
    }

    public event Action<ProjectDefinition, FormDefinition>? FormAdded;
    public event Action<ProjectDefinition, FormDefinition>? FormDeleted;
    public event Action<ProjectDefinition, ModuleDefinition>? ModuleAdded;
    public event Action<ProjectDefinition, ModuleDefinition>? ModuleDeleted;
    public event Action<ProjectDefinition, RelatedDocumentDefinition>? RelatedDocumentAdded;
    public event Action<ProjectDefinition, RelatedDocumentDefinition>? RelatedDocumentDeleted;

    public void AddForm(FormDefinition form)
    {
        forms.Add(form);
        FormAdded?.Invoke(this, form);
        // The first form added becomes the startup — but only if the project does not already start
        // somewhere. Without the second condition, adding a form to a code-only project would silently
        // move its startup object off Sub Main, which is a change the user did not ask for and would only
        // discover on the next F5.
        if (startupForm is null && !startsAtSubMain)
            StartupForm = form;
    }

    public void DeleteForm(FormDefinition form)
    {
        forms.Remove(form);
        FormDeleted?.Invoke(this, form);
        if (startupForm == form)
        {
            startupForm = forms.FirstOrDefault();
        }
    }

    public void AddModule(ModuleDefinition module)
    {
        modules.Add(module);
        ModuleAdded?.Invoke(this, module);
    }

    public void DeleteModule(ModuleDefinition module)
    {
        modules.Remove(module);
        ModuleDeleted?.Invoke(this, module);
    }

    public void AddRelatedDocument(RelatedDocumentDefinition document)
    {
        // Note what is deliberately absent, compared with AddForm: no startup-object side effect. A related
        // document is never a startup object, so adding one must not touch how the project runs.
        relatedDocuments.Add(document);
        RelatedDocumentAdded?.Invoke(this, document);
    }

    public void DeleteRelatedDocument(RelatedDocumentDefinition document)
    {
        relatedDocuments.Remove(document);
        RelatedDocumentDeleted?.Invoke(this, document);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
