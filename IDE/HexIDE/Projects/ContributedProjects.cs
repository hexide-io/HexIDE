using System.Text.RegularExpressions;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Utils;
using Serilog;

namespace HexIDE.Projects;

/// <summary>A project type an add-in contributed, with the add-in that did.</summary>
/// <param name="Type">The type, its file names copied when it was contributed.</param>
/// <param name="AddinId">The add-in's manifest id, which stays the same.</param>
/// <param name="Origin">The add-in's title, for display.</param>
public sealed record ContributedProjectType(AddinProjectType Type, string AddinId, string Origin)
{
    /// <summary>
    /// Who registered it, which disabling and consent go by: <see cref="AddinId"/>, except for a type a grant reserves, whose
    /// identity is the reserved type's while its owner stays the one who registered it (#5625).
    /// </summary>
    public string OwnerId { get; init; } = AddinId;

    private readonly CancellationTokenSource _withdrawn = new();

    /// <summary>Cancelled once the type is taken out, as when its add-in is unloaded; an open in progress is called off.</summary>
    public CancellationToken Withdrawn => _withdrawn.Token;

    internal void Withdraw() => _withdrawn.Cancel();

    internal Func<string, IProjectFileFormat?>? FindFormFormat { get; init; }

    internal IFormFileReader? Forms => Type.FormFormat is { } id ? FindFormFormat?.Invoke(id) : Type.Forms;

    /// <summary>
    /// What a project of this type offers: its forms written where its type can render them, and its own file, with
    /// membership and references where that file carries them, where its type has a writer. Never Components, Make or Run.
    /// A type with a format of its own, which only HexIDE's first-party types have, offers everything, as a .vbp always has.
    /// </summary>
    public ProjectOffers Offers => Type.Format is not null ? ProjectOffers.Everything : ProjectOffers.Nothing with
    {
        SetsProperties = Type.ProjectFile is { } properties && properties.Carries.HasFlag(ProjectFileParts.Properties),
        SetsReferences = Type.ProjectFile is { } references && references.Carries.HasFlag(ProjectFileParts.References),
        WritesForms = Forms is IFormFileFormat,
        WritesProjectFile = Type.ProjectFile is not null,
        ChangesMembership = Type.ProjectFile is { } writer && writer.Carries.HasFlag(ProjectFileParts.Members),
    };
}

/// <summary>
/// Renders a contributed project's own file through its type's writer, for as long as the type is there, and only for the
/// path the project was opened from (#3698). An add-in that has gone is never asked again, and one that throws has rendered
/// nothing.
/// </summary>
internal sealed class ContributedProjectFile(ContributedProjectType type, string openedFrom) : IProjectFileWriter
{
    /// <summary>The type whose writer this is, and so the add-in that writes this project's file.</summary>
    internal ContributedProjectType Type => type;

    /// <summary>The project file the type read, which is the only place it's written.</summary>
    internal string OpenedFrom { get; } = Path.GetFullPath(openedFrom);

    internal bool HasOmittedMembers { get; set; }

    public ProjectFileParts Carries => type.Type.ProjectFile?.Carries ?? ProjectFileParts.None;

    public System.Text.Encoding Encoding => type.Type.ProjectFile?.Encoding ?? new System.Text.UTF8Encoding(false);

    public string RenderProject(ProjectDefinition project, string path, Func<object, string?>? pathOf)
    {
        if (HasOmittedMembers)
            throw Refused(project.Name, "members were left out at open");
        if (type.Withdrawn.IsCancellationRequested)
            throw Refused(project.Name, "it's no longer loaded");
        if (type.Type.ProjectFile is not { } writer)
            throw Refused(project.Name, "its project type has nothing that writes its project file");
        if (!IsWhereItLives(path))
            throw Refused(project.Name, "HexIDE writes its project file only where it was opened");
        try
        {
            return writer.RenderProject(project, path, pathOf);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "{Origin} could not render {Project}'s project file", type.Origin, project.Name);
            throw new RenderRefusal(project.Name, type.Origin, ex.Message, ex.Message);
        }
    }

    /// <summary>Whether <paramref name="path"/> is the project file the type read.</summary>
    internal bool IsWhereItLives(string path)
    {
        try
        {
            return HostFilePath.Equals(Path.GetFullPath(path), OpenedFrom);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    internal RenderRefusal Refused(string project, string reason)
    {
        Log.Warning("Not writing {Project}'s project file: {Origin} can't render it, as {Reason}", project, type.Origin, reason);
        return new RenderRefusal(project, type.Origin, reason);
    }
}

/// <summary>
/// Reads and renders a contributed project's forms through its type's format, for as long as the type is there. An add-in
/// that has gone is never asked again. One that throws, or gives back a form with no root, has failed to read that form and
/// nothing else, and one that throws while rendering has rendered nothing.
/// </summary>
/// <remarks>
/// <para>
/// Where the type only reads, every form it reads is marked read-only, whichever of open, reload and crash recovery asked, as
/// a reload takes its verdict from the read. Nothing else can write it: rendering what an add-in read as a VB6 file would
/// change the file silently.
/// </para>
/// <para>
/// A render is checked before anything is written: it ends with the code it was given, which is how the code window finds
/// the header. A companion goes beside its file, and never on the file itself, another of the project's members or the
/// project's own file, so a format that names one wrongly can't write over anything the project holds. That holds when a
/// companion is read too.
/// </para>
/// </remarks>
internal sealed class ContributedFormFormat(ContributedProjectType type, ILocalizationService localization)
    : IFormFileFormat, IQuotedDesignerText, IUnreadableDesignerProperties
{
    /// <summary>The type whose format this is, and so the add-in that reads and writes these forms.</summary>
    internal ContributedProjectType Type => type;

    /// <summary>The project whose forms these are, whose files a companion may never be. Set once it is built.</summary>
    internal ProjectDefinition? Project { get; set; }

    public FormDefinition? ReadForm(ProjectDefinition project, string text, byte[]? companion, IDeserializeErrorSink problems) =>
        Read(text, problems, forms => forms.ReadForm(project, text, companion, problems));

    public FormDefinition? ReadForm(ProjectDefinition project, string text, byte[]? companion, Vb6TextEncoding encoding,
        bool byteForByte, IDeserializeErrorSink problems) =>
        Read(text, problems, forms => forms.ReadForm(project, text, companion, encoding, byteForByte, problems));

    public FormDefinition? ReadDesignerPart(ProjectDefinition project, string text, byte[]? companion, IDeserializeErrorSink problems) =>
        Read(text, problems, forms => forms.ReadDesignerPart(project, text, companion, problems));

    public FormDefinition? ReadDesignerPart(ProjectDefinition project, string text, byte[]? companion, Vb6TextEncoding encoding,
        bool byteForByte, IDeserializeErrorSink problems) =>
        Read(text, problems, forms => forms.ReadDesignerPart(project, text, companion, encoding, byteForByte, problems));

    FormDefinition? IFormFileReader.ReadDesignerPart(ModuleDefinition module, string text, byte[]? companion,
        IDeserializeErrorSink problems) => Read(text, problems, forms => forms.ReadDesignerPart(module, text, companion, problems));

    FormDefinition? IFormFileReader.ReadDesignerPart(ModuleDefinition module, string text, byte[]? companion,
        Vb6TextEncoding encoding, bool byteForByte, IDeserializeErrorSink problems) =>
        Read(text, problems, forms => forms.ReadDesignerPart(module, text, companion, encoding, byteForByte, problems));

    private FormDefinition? Read(string text, IDeserializeErrorSink problems, Func<IFormFileReader, FormDefinition?> read)
    {
        if (type.Withdrawn.IsCancellationRequested)
        {
            problems.LogError($"{type.Origin} is no longer loaded, so nothing can read this form.");
            return null;
        }
        if (type.Forms is not { } forms)
        {
            problems.LogError(type.Type.FormFormat is { } id
                ? string.Format(localization.GetString("Str.ContributedProject.UnknownFormFormat"), id)
                : $"{type.Origin} lists this as a form, but its project type has nothing that reads forms.");
            return null;
        }

        FormDefinition? form;
        try
        {
            form = read(forms);
            // The name is the root's, and every view of the form asks for it.
            _ = form?.Name;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "{Origin} could not read a form", type.Origin);
            problems.LogError($"{type.Origin}: {ex.Message}");
            return null;
        }

        if (forms is not IFormFileFormat)
            form?.MarkUnfaithfulToSave(UnfaithfulSaveCause.ReadByAddin, $"{type.Origin} read this form, and its project type has nothing that writes one");
        // What the file has in front of the code, so that the code window and automation have the whole file before anything is rendered: without
        // it the whole file went in below the design (#8929). An add-in that gives the code otherwise than the file has it gets its header with
        // the first render.
        if (form is { DesignerText: null } && text.EndsWith(form.Code, StringComparison.Ordinal))
            form.RecordDesignerText(HexIDE.Language.CodeBufferText.DesignerHalfOf(text, form.Code));
        return form;
    }

    public RenderedFile RenderForm(FormDefinition form, string fileName) =>
        Render(form.Name, form.Code, forms => forms.RenderForm(form, fileName));

    public RenderedFile RenderDesignerFile(ModuleDefinition module, string fileName) =>
        Render(module.Name, module.Code, forms => forms.RenderDesignerFile(module, fileName));

    IReadOnlyList<string> IQuotedDesignerText.UnwritableQuotedProperties(FormDefinition form, string fileName) =>
        Ask<IReadOnlyList<string>>(form.Name, forms => forms is IQuotedDesignerText writer
            ? writer.UnwritableQuotedProperties(form, fileName)
            : []);

    IReadOnlyCollection<string> IUnreadableDesignerProperties.UnreadableProperties(ComponentInstance instance)
    {
        if (type.Withdrawn.IsCancellationRequested || type.Forms is not IUnreadableDesignerProperties reader)
            return [];
        try
        {
            var name = instance.GetPropertyOrDefault(VBProperties.NameProperty) ?? "";
            return Ask(name, reader, format => format.UnreadableProperties(instance));
        }
        catch (RenderRefusal)
        {
            return [];
        }
    }

    public string RenderDesignerHeader(FormDefinition form, string fileName) =>
        Ask(form.Name, forms => forms.RenderDesignerHeader(form, fileName));

    private RenderedFile Render(string document, string code, Func<IFormFileFormat, RenderedFile> render)
    {
        var rendered = Ask(document, render);
        if (rendered.Text is not { } text || !text.EndsWith(code, StringComparison.Ordinal))
            throw Refused(document, "what it rendered doesn't end with the code it was given, so the header can't be told from it");
        // Where a companion may go is checked with the file's whole path, which only the IDE's side has: ProjectService.
        return rendered;
    }

    // Never asks a type that has gone: turning the add-in off, or withdrawing its consent, is what stops it running.
    private T Ask<T>(string document, Func<IFormFileFormat, T> ask)
    {
        if (type.Withdrawn.IsCancellationRequested)
            throw Refused(document, "it's no longer loaded");
        if (type.Forms is not IFormFileFormat format)
            throw Refused(document, "its project type has nothing that writes forms");
        return Ask(document, format, ask);
    }

    private T Ask<TFormat, T>(string document, TFormat format, Func<TFormat, T> ask)
    {
        try
        {
            return ask(format);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "{Origin} could not render {Document}", type.Origin, document);
            throw new RenderRefusal(document, type.Origin, ex.Message, ex.Message);
        }
    }

    internal RenderRefusal Refused(string document, string reason)
    {
        Log.Warning("Not writing {Document}: {Origin} can't render it, as {Reason}", document, type.Origin, reason);
        return new RenderRefusal(document, type.Origin, reason);
    }

    public string? CompanionPath(string path)
    {
        if (type.Withdrawn.IsCancellationRequested)
            return null;
        string? companion;
        try
        {
            companion = type.Forms?.CompanionPath(path);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "{Origin} could not name a form's companion", type.Origin);
            return null;
        }
        if (companion is null || IsBeside(path, companion, ContributedProjects.ShareOf(Project)) && !IsTheProjects(companion) && IsItsOwn(path, companion))
            return companion;
        Log.Warning("{Origin} names {Companion} as the companion of {Path}, which isn't beside it, or is one of the project's own "
                    + "files or another's companion, so it's neither read nor written", type.Origin, companion, path);
        return null;
    }

    private readonly Dictionary<string, string> companionOwners = new(HostFilePath.Comparer);

    // A companion goes with the file that had it first, while that's in the project. Two that shared one wrote over each other, and
    // over a change that another program had made to it and only one of them had read (#8931).
    private bool IsItsOwn(string path, string companion)
    {
        var share = ContributedProjects.ShareOf(Project);
        var (own, named) = (LocalPath.Comparable(path, share), LocalPath.Comparable(companion, share));
        lock (companionOwners)
        {
            if (companionOwners.TryGetValue(named, out var owner) && !HostFilePath.Comparer.Equals(owner, own) && IsTheProjects(owner))
                return false;
            companionOwners[named] = own;
            return true;
        }
    }

    // In the same folder as the file, and not the file itself. Compared by text, expanded only where the walk keeps a path
    // on this computer or on the share the project was opened from: the add-in names the companion before anything has
    // judged it, and expanding a short name would go through a link on the way to a network host (#6120).
    private static bool IsBeside(string path, string companion, string? share)
    {
        try
        {
            var (file, other) = (LocalPath.Comparable(path, share), LocalPath.Comparable(companion, share));
            return !HostFilePath.Comparer.Equals(file, other)
                   && HostFilePath.Comparer.Equals(Path.GetDirectoryName(file) ?? "", Path.GetDirectoryName(other) ?? "");
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    // The project's own file, or any member it holds, whatever its kind: a companion written there would overwrite it.
    private bool IsTheProjects(string companion)
    {
        if (Project is not { } project)
            return false;
        string full;
        string? share;
        try
        {
            share = ContributedProjects.ShareOf(project);
            full = LocalPath.Comparable(companion, share);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return true;
        }
        return project.Forms.Select(form => form.AbsolutePath)
            .Concat(project.Modules.Select(module => module.AbsolutePath))
            .Concat(project.RelatedDocuments.Select(document => document.AbsolutePath))
            .Append(project.AbsolutePath)
            .OfType<string>()
            .Any(own => HostFilePath.Comparer.Equals(LocalPath.Comparable(own, share), full));
    }
}

/// <summary>
/// The project types add-ins contribute (<see cref="IHexIdeHost.RegisterProjectType"/>), and the reading of a project file
/// of one into a <see cref="ProjectDefinition"/> whose membership the add-in's program owns.
/// </summary>
public sealed partial class ContributedProjects
{
    /// <summary>
    /// The files HexIDE's own readers read, which a type may take only if it's the reader reserving them. Known from the
    /// start, so a type registered before VB6's is refused its files as one registered after it is (#3411 slice 10b).
    /// </summary>
    internal IReadOnlyList<ProjectFileReservation> Reserved { get; init; } = [ArchiveProjectService.Reservation, ArchiveProjectService.OfficeReservation];

    /// <summary>Who may register what: HexIDE's own table, which reserves VB6's project type to the Basic provider (#5625).</summary>
    internal IReadOnlyList<RegistrationGrant> Grants { get; init; } = RegistrationGrants.All;

    /// <summary>Every file a reader is reserved, its readers' and the grants' together, for what an unread file is called.</summary>
    internal IReadOnlyList<ProjectFileReservation> Reservations =>
        [.. Reserved, .. Grants.SelectMany(grant => grant.ProjectTypes)
            .Select(type => new ProjectFileReservation(type.Id, type.Title, [.. type.Patterns]))];

    private readonly object _gate = new();
    private readonly List<ContributedProjectType> _types = [];

    /// <summary>
    /// What makes programs of each type (#5621): File > Make, Make Project Group and the type's own toolchain are offered
    /// for a project only while a maker for its type is registered here.
    /// </summary>
    internal ProjectMakers Makers { get; init; } = new();

    /// <summary>
    /// What builds each type's projects (#6812): File > Make builds with a type's first, and its other makes with the first
    /// that can start what it made. A type's toolchains go when it does.
    /// </summary>
    internal ProjectToolchains Toolchains { get; init; } = new();

    /// <summary>
    /// Registers <paramref name="toolchain"/> for <paramref name="type"/>, a type's id as its projects carry it, on behalf of
    /// <paramref name="origin"/>, which must be the owner that registered that type (#6812).
    /// </summary>
    /// <exception cref="InvalidOperationException">See <see cref="ProjectToolchains.Register"/>.</exception>
    internal IDisposable RegisterToolchain(string type, IProjectToolchain toolchain, AddinOrigin origin)
    {
        string? owner;
        lock (_gate)
            owner = _types.FirstOrDefault(known => string.Equals(known.AddinId, type, StringComparison.Ordinal))?.OwnerId;
        return Toolchains.Register(toolchain, type, origin, owner);
    }

    /// <summary>Raised when a type is contributed or taken out.</summary>
    public event Action? TypesChanged;

    /// <summary>Raised once a type has been taken out, on the thread that took it out, before <see cref="TypesChanged"/>.</summary>
    public event Action<ContributedProjectType>? TypeWithdrawn;

    /// <summary>
    /// Reads a member's file as it is added. The file system's read, except under test, where the test decides when each
    /// read completes and so in what order the add-in's reports finish.
    /// </summary>
    internal Func<string, Task<byte[]>> ReadFile { get; set; } = path => RegularFile.ReadAllBytesAsync(path);

    /// <summary>Every contributed type, in the order they were contributed.</summary>
    public IReadOnlyList<ContributedProjectType> Types
    {
        get
        {
            lock (_gate) return [.. _types];
        }
    }

    internal ContributedProjectType? Vb6Type
    {
        get
        {
            lock (_gate) return _types.FirstOrDefault(t => t.AddinId == Vb6ProjectType.Id);
        }
    }

    // The formats registered for the kinds of member a project holds (#3411 slice 10b-3).
    private readonly List<(IReadOnlySet<ModuleKind> Modules, bool Forms, IProjectFileFormat Format, string? FormFormat)> memberFormats = [];

    // The formats a reserved type carries for the members of projects another type opens, added with its type (#5625).
    private IDisposable AddMembers(ReservedProjectType reserved, IProjectFileFormat format)
    {
        var entry = (Modules: reserved.MemberKinds, Forms: reserved.Forms, Format: format, FormFormat: reserved.FormFormat);
        lock (_gate) memberFormats.Add(entry);
        return new HexIDE.Utils.ActionDisposable(() =>
        {
            lock (_gate) memberFormats.Remove(entry);
        });
    }

    /// <summary>
    /// The format that reads every member of <paramref name="project"/> by its kind, for a project whose own type gives no
    /// format: an add-in type that opens its projects itself. An <c>.rdproj</c> of VB6 modules, classes and forms, a VBA
    /// document module among them, gets VB6's. Null when no one registered format reads all its members, and its modules are then
    /// plain text (#7798).
    /// </summary>
    internal IProjectFileFormat? FormatForMembers(ProjectDefinition project) => memberFormats.FirstOrDefault(entry =>
        (entry.Forms || project.Forms.Count == 0) && project.Modules.All(module => entry.Modules.Contains(module.Kind))).Format;

    /// <summary>The type whose add-in opened <paramref name="project"/>, or null where HexIDE's own format reads it whole.</summary>
    internal static ContributedProjectType? TypeThatOpened(ProjectDefinition project) => (project.FormFormat as ContributedFormFormat)?.Type;

    /// <summary>
    /// Reads a module of a project <paramref name="type"/> opened. It's a VB6 file only where something says so: its text begins as one
    /// does, or it has a VB6 module's extension and its type names VB6's form format. An extension alone says nothing, since
    /// <c>.cls</c> is also Apex's, OpenEdge's and LaTeX's (#7797).
    /// </summary>
    internal ContributedModuleText ReadModule(ContributedProjectType type, string path, byte[] bytes, Vb6TextEncoding? lastReadIn,
        Vb6TextEncoding hostAnsi) => ContributedModuleText.Read(bytes, IsVb6File(type, path, bytes), lastReadIn, hostAnsi);

    private bool IsVb6File(ContributedProjectType type, string path, byte[] bytes)
    {
        lock (_gate)
            return memberFormats.Count > 0
                && (ContributedModuleText.BeginsWithVb6Header(bytes)
                    || memberFormats.Any(entry => entry.FormFormat is not null && entry.FormFormat == type.Type.FormFormat
                        && entry.Modules.Any(kind => path.EndsWith("." + entry.Format.MemberExtension(kind), StringComparison.OrdinalIgnoreCase))));
    }

    /// <summary>
    /// Whether a new module of <paramref name="project"/> can be made as VB6's: its type names VB6's form format, it has no modules
    /// yet, or one of them is a VB6 file. Otherwise nothing says what a new file of its language looks like (#7797).
    /// </summary>
    internal bool MakesNewModules(ProjectDefinition project)
    {
        if (TypeThatOpened(project) is not { } type) return true;
        lock (_gate)
            // One opened with no VB6 type keeps the plain format, which can't name a new file.
            return memberFormats.Count > 0 && project.Format is not PlainModuleFormat
                && (memberFormats.Any(entry => entry.FormFormat is not null && entry.FormFormat == type.Type.FormFormat)
                    || project.Modules.Count == 0 || project.Modules.Any(module => !module.IsPlainText));
    }

    internal IProjectFileFormat? FindFormFormat(string id) => memberFormats.FirstOrDefault(entry =>
        entry.Forms && string.Equals(entry.FormFormat, id, StringComparison.Ordinal)).Format;

    /// <summary>
    /// The type a grant reserves that <paramref name="type"/> registers as: <paramref name="origin"/>'s grant holds it and
    /// <paramref name="type"/> names exactly its files. Null for any other type (#5625).
    /// </summary>
    internal ReservedProjectType? Reserves(AddinProjectType type, AddinOrigin origin) =>
        Reserves([.. type.FileNames ?? []], [.. type.GroupFileNames ?? []], origin);

    private ReservedProjectType? Reserves(IReadOnlyList<string> names, IReadOnlyList<string> groupNames, AddinOrigin origin) =>
        RegistrationGrants.For(origin, Grants)?.ProjectTypes.FirstOrDefault(r =>
            SameNames(r.FileNames, names) && SameNames(r.GroupFileNames, groupNames));

    /// <summary>Adds an add-in's project type.</summary>
    /// <returns>What takes it out again.</returns>
    internal IDisposable Register(AddinProjectType type, AddinOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(type.Title, nameof(type));
        ArgumentException.ThrowIfNullOrWhiteSpace(origin.Id);
        if (type.OpenAsync is null && type.Format is null || type.FileNames is not { Count: > 0 })
            throw new ArgumentException("A project type needs the files it reads and what reads them.", nameof(type));
        if (type.GroupFileNames is { Count: > 0 } && type.Format is null)
            throw new ArgumentException("A project type reads group files only through a format of its own.", nameof(type));
        if (type.Forms is not null && type.FormFormat is not null)
            throw new ArgumentException("A project type cannot supply both Forms and FormFormat.", nameof(type));
        // Copied, so the names checked below are the names read: a list the add-in changes later changes neither.
        IReadOnlyList<string> names = [.. type.FileNames];
        IReadOnlyList<string> groupNames = [.. type.GroupFileNames];
        foreach (var name in names.Concat(groupNames))
            if (!IsFileNameOrPattern(name))
                throw new ArgumentException($"'{name}' is neither a file name nor a pattern of the form '*.ext'.", nameof(type));

        // A type its owner's grant reserves, registered with exactly the reserved files, takes the reserved identity: the
        // owner's grant, not a first-party signature, admits its format. The alias is identity only: disabling, consent and
        // launches still go by the owner. A partial or larger set takes nothing, and is refused below (#5625).
        var reserved = Reserves(names, groupNames, origin);
        if (reserved is not null && type.Format is null)
            throw new ArgumentException($"{reserved.Title} is read through a format of its own.", nameof(type));
        var reservations = Grants.SelectMany(grant => grant.ProjectTypes).ToList();
        // Nobody else takes a reserved identity, whatever its files: not even an add-in whose own id is that identity.
        if (reserved is null
            && reservations.FirstOrDefault(r => string.Equals(r.Id, origin.Id, StringComparison.OrdinalIgnoreCase)) is { } named)
        {
            Log.Warning("Project types: refused {Title} from {Owner} ({OwnerId}): {IdentityId} is {Identity}'s, which a grant reserves",
                type.Title, origin.Title, origin.Id, named.Id, named.Title);
            throw new InvalidOperationException(
                $"{origin.Title} contributes a project type as {named.Title}, which only the registration its grant reserves may.");
        }
        // A file a grant reserves is taken only by that reservation, registered whole by its owner, whatever the order things
        // load in.
        foreach (var name in names.Concat(groupNames))
            if (reservations.FirstOrDefault(r => !ReferenceEquals(r, reserved) && r.Patterns.Any(own => Overlaps(own, name))) is { } taken)
            {
                Log.Warning("Project types: refused {Title} from {Owner} ({OwnerId}): '{Name}' is {Identity}'s ({IdentityId})",
                    type.Title, origin.Title, origin.Id, name, taken.Title, taken.Id);
                throw new InvalidOperationException(
                    $"{origin.Title} contributes a project type for '{name}', which {taken.Title} reads.");
            }
        // A format opens its project's files itself, so HexIDE couldn't keep a downloaded project from reaching another computer,
        // nor tell the code-trust question what it refused. Only HexIDE's own types may bring one, and that's settled (#4132).
        if (type.Format is not null && !origin.IsFirstParty && reserved is null)
        {
            Log.Warning("Refused the project type {Title} from {Addin}: it has a format of its own, which only a first-party type may have",
                type.Title, origin.Id);
            throw new InvalidOperationException(
                $"{origin.Title} contributes a project type with a format of its own, which only HexIDE's own project types may have.");
        }
        // Its maker, under the grant for the type's own id, before the type is added: a refusal refuses the type whole, with
        // nothing registered and none of the maker's code run (#6188). The type kept here holds no maker, so the IDE reaches
        // it only through the registry's containment.
        var maker = type.Maker is { } given ? Makers.Register(given, reserved?.Id ?? origin.Id, origin) : null;
        var contributed = new ContributedProjectType(type with { FileNames = names, GroupFileNames = groupNames, Maker = null },
            reserved?.Id ?? origin.Id, reserved?.Title ?? origin.Title) { FindFormFormat = FindFormFormat, OwnerId = origin.Id };
        try
        {
            lock (_gate)
            {
                foreach (var name in names.Concat(groupNames))
                {
                    // A reservation is its reader's, and only a first-party type of that reader's id may take it.
                    if (Reserved.FirstOrDefault(r => r.Patterns.Any(own => Overlaps(own, name))
                            && !(origin.IsFirstParty && string.Equals(r.Owner, origin.Id, StringComparison.Ordinal))) is { } held)
                        throw new InvalidOperationException(
                            $"{origin.Title} contributes a project type for '{name}', which {held.Title} reads.");
                    if (_types.Any(known => known.Type.FileNames.Concat(known.Type.GroupFileNames).Any(other => Overlaps(other, name))))
                        throw new InvalidOperationException(
                            $"{origin.Title} contributes a project type for '{name}', which another project type reads already.");
                }
                _types.Add(contributed);
            }
        }
        catch
        {
            maker?.Dispose();
            throw;
        }
        var members = reserved is not null ? AddMembers(reserved, type.Format!) : null;
        if (reserved is not null)
            Log.Information("Project types: {Owner} ({OwnerId}) registered {Title} as {Identity} ({IdentityId})",
                origin.Title, origin.Id, type.Title, reserved.Title, reserved.Id);
        TypesChanged?.Invoke();

        var handle = new ActionDisposable(() =>
        {
            bool removed;
            lock (_gate) removed = _types.Remove(contributed);
            if (!removed) return;
            maker?.Dispose();
            // A toolchain is offered only for a type its owner registers (#6812), so it goes when the type does.
            Toolchains.WithdrawType(contributed.AddinId);
            members?.Dispose();
            contributed.Withdraw();
            TypeWithdrawn?.Invoke(contributed);
            TypesChanged?.Invoke();
        });
        // An add-in whose initialisation fails has its type taken out with its other contributions.
        AddinInitializationScope.Record(handle.Dispose);
        return handle;
    }

    /// <summary>The contributed type that reads this file, or null when none does.</summary>
    public ContributedProjectType? Find(string path)
    {
        var fileName = Path.GetFileName(path);
        lock (_gate)
            return _types.FirstOrDefault(known => known.Type.FileNames.Any(name => Matches(name, fileName)));
    }

    /// <summary>
    /// The files Open Project offers, in its order: the projects and groups of each type that reads its projects whole, VB6's
    /// first, then the archives', then the projects of each type an add-in reads (#3411 slice 10b).
    /// </summary>
    public IReadOnlyList<string> OpenablePatterns
    {
        get
        {
            var types = Types;
            return
            [
                .. types.Where(t => t.Type.Format is not null).SelectMany(t => t.Type.FileNames.Concat(t.Type.GroupFileNames)),
                .. ArchiveProjectService.FilePatterns,
                .. types.Where(t => t.Type.Format is null).SelectMany(t => t.Type.FileNames),
            ];
        }
    }

    /// <summary>The type whose format reads this project group file, or null when none does.</summary>
    public ContributedProjectType? FindGroup(string path)
    {
        var fileName = Path.GetFileName(path);
        lock (_gate)
            return _types.FirstOrDefault(known => known.Type.GroupFileNames.Any(name => Matches(name, fileName)));
    }

    private static bool IsFileNameOrPattern(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.IndexOfAny(Path.GetInvalidFileNameChars().Where(c => c != '*').ToArray()) < 0 &&
        (!name.Contains('*') || PatternForm().IsMatch(name));

    [GeneratedRegex(@"^\*\.[^*.]+$")]
    private static partial Regex PatternForm();

    internal static bool Matches(string nameOrPattern, string fileName) =>
        nameOrPattern.StartsWith("*.", StringComparison.Ordinal)
            ? fileName.EndsWith(nameOrPattern[1..], StringComparison.OrdinalIgnoreCase)
              && fileName.Length > nameOrPattern.Length - 1
            : string.Equals(nameOrPattern, fileName, StringComparison.OrdinalIgnoreCase);

    // Whether some file is read by both: a name either one matches, or two patterns of one extension.
    // The same files, in any order and any case: a reserved type is taken only whole (#5625).
    private static bool SameNames(IReadOnlyList<string> reserved, IReadOnlyList<string> named) =>
        named is not null && reserved.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(named);

    private static bool Overlaps(string a, string b) =>
        Matches(a, b.TrimStart('*')) || Matches(b, a.TrimStart('*')) || string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Builds the project for what the add-in read, its modules loaded from their files as a .vbp's are. A member that
    /// cannot be read, or whose name another member has, is left out and named in the returned problems.
    /// </summary>
    internal async Task<(ProjectDefinition Project, IReadOnlyList<string> Problems, IReadOnlyList<MissingControl> MissingControls)> BuildAsync(
        string path, AddinProjectContent content, ContributedProjectType type, Vb6TextEncoding hostAnsi,
        Action<string, byte[]>? fileRead, ILocalizationService localization)
    {
        var format = new ContributedFormFormat(type, localization);
        var project = new ProjectDefinition(VBProjectType.EXE, content.Name)
        {
            ContributedBy = type.AddinId,
            Offers = type.Offers,
            ContributorTitle = type.Origin,
            FormFormat = format,
            ProjectFileWriter = type.Type.ProjectFile is not null ? new ContributedProjectFile(type, path) : null,
        };
        // Its file is written in what its writer names. Without one it's never written, so its encoding says nothing.
        if (type.Type.ProjectFile is { } writer)
            project.TextEncoding = EncodingOf(writer.Encoding);
        format.Project = project;
        project.AbsolutePath = path;
        project.ItemLinesDirectory = Path.GetDirectoryName(path)!;
        project.ListedFolders = [.. content.Folders];
        project.ReferencesRead = true;
        project.SetReferences(content.References.Select(ToVbReference));

        var problems = new List<string>();
        var missingControls = new List<MissingControl>();
        foreach (var component in content.Components)
        {
            var guid = $"{{{component.Guid.ToString().ToUpperInvariant()}}}";
            if (IsOnOneObjectLine(component))
                project.AddObjectLine($"Object={guid}#{component.Major:x}.{component.Minor:x}#0; {component.FileName}");
            else
                problems.Add(string.Format(localization.GetString("Str.ContributedProject.ComponentRefused"), guid));
        }
        var omitted = false;
        // UserControls first, as a .vbp's are: a form can hold them, so its read has to find them there. In order otherwise.
        foreach (var member in content.Members.OrderBy(member => member.Kind != AddinMemberKind.UserControl))
        {
            try
            {
                await AddMemberAsync(project, member, hostAnsi, fileRead, localization, problems, missingControls);
            }
            catch (MemberLeftOutException ex)
            {
                omitted = true;
                problems.Add(ex.Message);
                // One left out for where it leads, not for its name, is evidence a language server waits on (#7484).
                if (ex is not MemberNameTakenException)
                    project.RecordRefusedMember(member.Path, member.Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                omitted = true;
                problems.Add(ex is NotARegularFileException
                    ? string.Format(localization.GetString("Str.ContributedProject.NotARegularFile"), member.Path)
                    : $"{member.Path}: {ex.Message}");
            }
        }
        if (omitted)
        {
            project.Offers = project.Offers with
            {
                WritesProjectFile = false, ChangesMembership = false, SetsReferences = false, SetsProperties = false,
            };
            if (project.ProjectFileWriter is ContributedProjectFile writerWithOmissions)
                writerWithOmissions.HasOmittedMembers = true;
        }
        // Its members are read and written by the format registered for their kind: VB6's, for an .rdproj of VB6 files
        // (#3411 slice 10b-3), except each module that isn't one. Its forms and its file stay its type's.
        project.Format = FormatForMembers(project) ?? PlainModuleFormat.Instance;
        return (project, problems, missingControls);
    }

    /// <summary>
    /// Adds a member as a .vbp's is loaded. One already in the project at the same path is not added again.
    /// </summary>
    /// <param name="readProblems">Told what a form that did load had wrong with it.</param>
    /// <param name="missingControls">Told which controls of such a form HexIDE doesn't have.</param>
    /// <returns>The module, form or other file added, or null when the project had it already.</returns>
    /// <exception cref="MemberNameTakenException">
    /// Another member has its name, which VB6 refuses as <c>Name conflicts with existing module</c>: it is left out.
    /// </exception>
    /// <exception cref="MemberLeftOutException">The project may not reach it (<see cref="MayOpen"/>): it is left out.</exception>
    internal async Task<object?> AddMemberAsync(ProjectDefinition project, AddinProjectMember member, Vb6TextEncoding hostAnsi,
        Action<string, byte[]>? fileRead, ILocalizationService localization, ICollection<string>? readProblems = null,
        ICollection<MissingControl>? missingControls = null)
    {
        if (!Path.IsPathFullyQualified(member.Path))
            throw new ArgumentException($"'{member.Path}' is not a full path.");
        // Before anything touches it, whatever its kind: even asking whether a network path exists contacts the host.
        if (!MayOpen(project, member.Path))
            throw new MemberLeftOutException(Refusal(localization, member.Path));
        // A member's save would write over the project's own file.
        if (IsTheProjectFile(project, member.Path))
            throw new ArgumentException($"'{member.Path}' is the project's own file, so it can't be one of its members.");
        if (MemberAt(project, member.Path) is not null)
            return null;
        if (member.Kind == AddinMemberKind.Other)
        {
            var document = new RelatedDocumentDefinition(project, Path.GetFileName(member.Path), member.Path);
            project.AddRelatedDocument(document);
            return document;
        }
        if (member.Kind is AddinMemberKind.Form or AddinMemberKind.UserControl or AddinMemberKind.PropertyPage)
            return await AddDesignerFileAsync(project, member, hostAnsi, fileRead, localization, readProblems, missingControls);

        // A document module is kept as a class module with its header as it came: it is the host document's code,
        // for reading and editing, and nothing runs or instantiates it.
        var kind = member.Kind == AddinMemberKind.StandardModule ? ModuleKind.StandardModule : ModuleKind.ClassModule;
        var bytes = await ReadFile(member.Path);
        var read = ReadModule(TypeThatOpened(project)!, member.Path, bytes, null, hostAnsi);
        var name = (read.IsPlainText ? null : NameOf(read.Text)) ?? Path.GetFileNameWithoutExtension(member.Path);
        if (ProjectNaming.IsNameTaken(project, name))
            throw new MemberNameTakenException(string.Format(localization.GetString("Str.ContributedProject.NameTaken"),
                Path.GetFileName(member.Path), name, project.Name));
        fileRead?.Invoke(member.Path, bytes);
        var format = read.IsPlainText ? PlainModuleFormat.Instance : FormatForMembers(project) ?? PlainModuleFormat.Instance;
        var designerAsModule = format.IsDesignerFile(read.Text);
        var (header, body) = designerAsModule ? ("", read.Text) : format.SplitModule(read.Text, kind);
        var module = new ModuleDefinition(project, name, kind)
        {
            AbsolutePath = member.Path,
            TextEncoding = read.Encoding,
            IsPlainText = format is PlainModuleFormat,
        };
        if (read.IsPlainText && read.ByteForByte)
            readProblems?.Add(string.Format(localization.GetString("Str.Dialog.SourceEncoding.ReadByteForByte"),
                Path.GetFileName(member.Path), hostAnsi.CodePage));
        if (read.IsUtf16) MarkUtf16(module, localization);
        if (designerAsModule)
            module.MarkUnfaithfulToSave(UnfaithfulSaveCause.DesignerFileAsModule,
                $"{project.ContributorTitle} listed '{member.Path}' as a code module, but it is a designer file.");
        module.RecordOriginalHeader(header);
        module.UpdateCode(body);
        project.AddModule(module);
        return module;
    }

    // The line is one line, and its file is looked for by that name, so it can't be a second line, a folder or another computer (#7797).
    private static bool IsOnOneObjectLine(AddinProjectComponent component) =>
        component is { Major: >= 0 and <= ushort.MaxValue, Minor: >= 0 and <= ushort.MaxValue }
        && ConfinedPath.IsFileName(component.FileName)
        && !component.FileName.Any(c => char.IsControl(c) || c is '"' or '\u2028' or '\u2029');

    /// <summary>Makes a module HexIDE can show and not write read-only, with the reason (#7797).</summary>
    internal static void MarkUtf16(ModuleDefinition module, ILocalizationService localization) =>
        module.MarkUnfaithfulToSave(UnfaithfulSaveCause.RefusedByFormat, string.Format(
            localization.GetString("Str.ContributedProject.Utf16ReadOnly"), Path.GetFileName(module.AbsolutePath) ?? module.Name));

    /// <summary>Why a module can't be edited or saved, in the user's language.</summary>
    internal static string ReadOnlyReason(ModuleDefinition module, ILocalizationService localization) =>
        module.UnfaithfulSaveCauses == UnfaithfulSaveCause.RefusedByFormat && module.UnfaithfulSaveReason is { } reason
            ? reason
            : string.Format(localization.GetString("Str.ContributedProject.DesignerModuleReadOnly"),
                Path.GetFileName(module.AbsolutePath) ?? module.Name, module.Owner.ContributorTitle ?? module.Owner.Name);

    // Reads the text before the companion, as a .vbp's forms are: the text says how the companion divides.
    private async Task<object> AddDesignerFileAsync(ProjectDefinition project, AddinProjectMember member, Vb6TextEncoding hostAnsi,
        Action<string, byte[]>? fileRead, ILocalizationService localization, ICollection<string>? readProblems,
        ICollection<MissingControl>? missingControls)
    {
        var path = member.Path;
        // Set on every project a contributed type opened, the only ones that reach here.
        var reader = project.FormFormat!;
        var bytes = await ReadFile(path);
        var read = Vb6TextFile.ReadDocument(bytes, null, hostAnsi);
        var companionPath = reader.CompanionPath(path);
        // Its format names it beside the file, but it can be a link (#5946). One the project may not reach is read as absent,
        // and the load says so.
        if (companionPath is not null && !MayOpen(project, companionPath))
        {
            readProblems?.Add(Refusal(localization, companionPath));
            project.RecordRefusedMember(companionPath, companionPath);
            companionPath = null;
        }
        var companion = companionPath is not null && File.Exists(companionPath) ? await ReadFile(companionPath) : null;

        var problems = new ProjectService.DeserializeErrorSink(localization);
        var designer = member.Kind == AddinMemberKind.Form
            ? reader.ReadForm(project, read.Text, companion, problems)
            : reader.ReadDesignerPart(project, read.Text, companion, problems);
        if (designer is null)
            throw new ArgumentException(problems.Errors.Count > 0 ? string.Join(" ", problems.Errors) : "It couldn't be read as a form.");
        if (ProjectNaming.IsNameTaken(project, designer.Name))
            throw new MemberNameTakenException(string.Format(localization.GetString("Str.ContributedProject.NameTaken"),
                Path.GetFileName(path), designer.Name, project.Name));

        fileRead?.Invoke(path, bytes);
        if (companion is not null)
            fileRead?.Invoke(companionPath!, companion);
        foreach (var problem in problems.Errors)
            readProblems?.Add($"{path}: {problem}");
        foreach (var control in problems.MissingControls)
            missingControls?.Add(control);
        designer.AbsolutePath = path;
        if (member.Kind == AddinMemberKind.Form)
        {
            designer.TextEncoding = read.Encoding;
            project.AddForm(designer);
            return designer;
        }

        var kind = member.Kind == AddinMemberKind.UserControl ? ModuleKind.UserControl : ModuleKind.PropertyPage;
        var module = new ModuleDefinition(project, designer.Name, kind) { AbsolutePath = path, TextEncoding = read.Encoding };
        module.UpdateFormPart(designer);
        module.UpdateCode(designer.Code);
        project.AddModule(module);
        return module;
    }

    /// <summary>
    /// The share <paramref name="project"/> was opened from, such as <c>\\host\share</c>, or null for one on a local drive or
    /// with no file. Its own paths have reached it already, so the guards below may expand a short name there, as they may
    /// on this computer: a project on a share would otherwise have two spellings of one file pass as two (#6120).
    /// </summary>
    internal static string? ShareOf(ProjectDefinition? project) =>
        LocalPath.ShareOf(project?.AbsolutePath is { } own ? Path.GetDirectoryName(own) : null);

    /// <summary>Whether <paramref name="path"/> is <paramref name="project"/>'s own file, which no member may be.</summary>
    internal static bool IsTheProjectFile(ProjectDefinition project, string path)
    {
        if (project.AbsolutePath is not { } own)
            return false;
        try
        {
            // By text, expanded only where the walk keeps it on this computer or the project's share: an add-in's path,
            // asked before it is judged (#6120).
            var share = ShareOf(project);
            return HostFilePath.Comparer.Equals(LocalPath.Comparable(path, share), LocalPath.Comparable(own, share));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return true;
        }
    }

    // The encoding an add-in's writer names, as the IDE's own files name theirs: its code page, and a BOM where UTF-8 has one.
    private static Vb6TextEncoding EncodingOf(System.Text.Encoding encoding) =>
        new(encoding.CodePage, encoding.CodePage == 65001 && encoding.GetPreamble().Length > 0);

    /// <summary>The module, form or other file of <paramref name="project"/> at <paramref name="path"/>, or null.</summary>
    /// <remarks>
    /// <paramref name="path"/> is an add-in's, so it is compared by text, expanded only where the walk keeps it on this
    /// computer or the project's share (#6120).
    /// </remarks>
    internal static object? MemberAt(ProjectDefinition project, string path)
    {
        string full;
        string? share;
        try
        {
            share = ShareOf(project);
            full = LocalPath.Comparable(path, share);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
        bool Is(string? at) => at is not null && HostFilePath.Comparer.Equals(LocalPath.Comparable(at, share), full);
        return (object?)project.Modules.FirstOrDefault(module => Is(module.AbsolutePath))
               ?? (object?)project.Forms.FirstOrDefault(form => Is(form.AbsolutePath))
               ?? project.RelatedDocuments.FirstOrDefault(document => Is(document.AbsolutePath));
    }

    /// <summary>
    /// Whether a file an add-in's project names may be opened (#5959), by the rule a .vbp's member lines follow (#5943):
    /// <see cref="ProjectPathReach.MayOpen"/>, with the project file's folder as the owner. An add-in builds these paths from
    /// a project file that may have come with a download, and opening one on a share has Windows offer that host the user's
    /// credentials. Nothing is touched to decide, beyond reading the links on the way to a local path.
    /// </summary>
    internal static bool MayOpen(ProjectDefinition project, string path)
    {
        try
        {
            // By text alone, here and in the relative path below, which makes both full first (#6115).
            var full = LocalPath.FullPath(path);
            var owner = project.AbsolutePath is { } own ? Path.GetDirectoryName(own) ?? "" : "";
            // An add-in hands over full paths, with no text as a project file wrote them. One on the project folder's own
            // root is judged relative to that folder, as a .vbp's line would be written, so the root of a share the project
            // is on is left to the same-share rule. Any other is judged as given: outside Windows, GetFullPath reads
            // "//host/share" as "/host/share", which LocalPath refuses to trust (#5932).
            var written = owner.Length > 0 && SameRoot(path, full, owner) ? LocalPath.RelativePath(owner, full) : path;
            return ProjectPathReach.MayOpen(written, full, owner);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    // Whether a path, as given and in full, is on the folder's root. One given with two leading separators is on the root
    // only of a folder that has them too: elsewhere than Windows its full form has lost them.
    private static bool SameRoot(string path, string full, string folder) =>
        TwoSeparators(path) == TwoSeparators(folder)
        && string.Equals(Path.GetPathRoot(full), Path.GetPathRoot(folder), StringComparison.OrdinalIgnoreCase);

    private static bool TwoSeparators(string path) => path.Length >= 2 && path[0] is '\\' or '/' && path[1] is '\\' or '/';

    private static string Refusal(ILocalizationService localization, string path) =>
        string.Format(localization.GetString("Str.ContributedProject.MemberRefused"), path);

    /// <summary>A member left out, with why, for the user: the project may not reach it, or another has its name.</summary>
    internal class MemberLeftOutException(string message) : Exception(message);

    /// <summary>A member left out because another has its name; the message says which, for the user.</summary>
    internal sealed class MemberNameTakenException(string message) : MemberLeftOutException(message);

    // The module's Attribute VB_Name, which names it; the project file does not.
    private static string? NameOf(string source) => VbName().Match(source) is { Success: true } match ? match.Groups[1].Value : null;

    [GeneratedRegex(@"^\s*Attribute\s+VB_Name\s*=\s*""([^""]+)""", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex VbName();

    internal static VbReference ToVbReference(AddinProjectReference reference) => new(
        reference.Guid is { } guid ? "{" + guid.ToString().ToUpperInvariant() + "}" : "",
        reference.Major is { } major ? $"{major:x}.{reference.Minor ?? 0:x}" : "",
        0, reference.Path, reference.Name);
}
