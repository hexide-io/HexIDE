using HexIDE.IDE;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Serialization;

/// <summary>
/// VB6's files: <c>.vbp</c>, <c>.vbg</c>, <c>.frm</c>, <c>.ctl</c>, <c>.pag</c>, <c>.bas</c> and <c>.cls</c>, and the
/// companion binaries that go with the designer files: the one place that names the readers and writers (#3564). The Basic
/// provider registers it with VB6's project type (#5625).
/// </summary>
public sealed class Vb6ProjectFileFormat : IProjectFileFormat, IQuotedDesignerText, IUnreadableDesignerProperties
{
    /// <summary>
    /// VB6's project type: <c>.vbp</c> projects and <c>.vbg</c> groups, exactly the files the Basic provider's grant reserves
    /// to it (#5625), read and rendered through <paramref name="format"/>, or through this format when it's null.
    /// </summary>
    public static HexIDE.Addins.AddinProjectType ProjectType(IProjectFileFormat? format = null) => new("Visual Basic 6.0 projects")
    {
        FileNames = ["*.vbp"],
        GroupFileNames = ["*.vbg"],
        Format = format ?? new Vb6ProjectFileFormat(),
    };

    public string FormExtension => "frm";

    /// <summary>The file extension VB6 gives a module of this kind.</summary>
    public string MemberExtension(ModuleKind kind) => kind switch
    {
        ModuleKind.ClassModule  => "cls",
        ModuleKind.UserControl  => "ctl",
        ModuleKind.PropertyPage => "pag",
        _                       => "bas"
    };

    /// <inheritdoc/>
    public FormatRegions Regions { get; } =
        new(new Vb6ReadOnlyRegionReader(), new Vb6ReadOnlyRegionWriter(), new Vb6ReadOnlyRegionRules());

    /// <summary>
    /// VB6's three designer roots, by the type name a designer file gives each, and null for any other name. Not
    /// <see cref="FormComponentClass.ForRoot"/>, which reads any other name as a form.
    /// </summary>
    public IComponentClass? NewRootClass(string typeName) => typeName switch
    {
        "VB.Form" => FormComponentClass.Instance,
        "VB.UserControl" => UserControlRootClass.Instance,
        "VB.PropertyPage" => PropertyPageRootClass.Instance,
        _ => null,
    };

    /// <inheritdoc/>
    public IComponentClass NewMenuClass => MenuComponentClass.Instance;

    /// <inheritdoc/>
    public RenderedFile RenderForm(FormDefinition form, string fileName) => RenderDesigner(form, form.Code, fileName);

    IReadOnlyList<string> IQuotedDesignerText.UnwritableQuotedProperties(FormDefinition form, string fileName) =>
        new FormSerializer().UnwritableQuotedProperties(form, fileName);

    IReadOnlyCollection<string> IUnreadableDesignerProperties.UnreadableProperties(ComponentInstance instance) =>
        FormDeserializer.UnreadableCompanionProperties(instance).Select(property => property.Key)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <inheritdoc/>
    /// <remarks>
    /// A UserControl or PropertyPage is a designer file with a companion. A <c>.bas</c> or <c>.cls</c> gets the canonical
    /// VB6 header (<see cref="ModuleFileFormat"/>) in front of its body, so vb6.exe can load it.
    /// </remarks>
    public RenderedFile RenderModule(ModuleDefinition module, string fileName)
    {
        if (module.Kind is ModuleKind.UserControl or ModuleKind.PropertyPage)
            return module.FormPart is { } designerPart
                ? RenderDesigner(designerPart, module.Code, fileName)
                : new(Vb6LineEndings.ToCrLf(module.Code), null);
        return new(ModuleFileFormat.ToFileContent(module.Code, module.Name, module.Kind, module.OriginalHeader), null);
    }

    private static RenderedFile RenderDesigner(FormDefinition form, string code, string fileName)
    {
        var (header, companion) = new FormSerializer().Serialize(form, "", fileName);
        // Ordinary headers are generated with CRLF. The MDI writer instead carries the header from the file it read.
        if (form.RootVBTypeName == "VB.MDIForm")
            header = Vb6LineEndings.ToCrLf(header);
        return new(header + code, companion);
    }

    /// <inheritdoc/>
    public string RenderDesignerHeader(FormDefinition form, string fileName) =>
        RenderDesigner(form, "", fileName).Text;

    /// <inheritdoc/>
    public string RenderProject(ProjectDefinition project, string projectPath, Func<object, string?>? pathOf = null,
        bool includeRelatedDocuments = true) =>
        new ProjectSerializer().Serialize(project, projectPath, pathOf, includeRelatedDocuments);

    /// <inheritdoc/>
    public string RenderGroup(string groupPath, IReadOnlyList<ProjectDefinition> projects, ProjectDefinition? startupProject,
        IReadOnlyList<string>? unknownLines, Func<object, string?>? pathOf) =>
        new GroupSerializer().Serialize(groupPath, projects, startupProject, unknownLines, pathOf);

    /// <inheritdoc/>
    public IReadOnlyList<ComponentInstance> RootChildren(IReadOnlyList<ComponentInstance> components, ComponentInstance root) =>
        FormSerializer.RootChildren(components, root);

    /// <inheritdoc/>
    public async Task<ProjectFileRead> ReadProjectAsync(string path, Vb6TextEncoding hostAnsi, Action<string, byte[]>? fileRead,
        IDeserializeErrorSink problems)
    {
        var read = await new ProjectLoader { HostAnsi = hostAnsi, FileRead = fileRead }.LoadAsync(path, problems);
        return new(read.Project, read.SkippedUserDocumentPaths, read.ReadByteForByte, read.ProjectFileBytes);
    }

    /// <inheritdoc/>
    public async Task<ProjectFileRead> ReadProjectTextAsync(string path, string text, Vb6TextEncoding encoding,
        Vb6TextEncoding hostAnsi, IDeserializeErrorSink problems)
    {
        var read = await new ProjectLoader { HostAnsi = hostAnsi }
            .LoadTextAsync(path, Vb6LineEndings.ToCrLf(text), encoding, problems);
        return new(read.Project, read.SkippedUserDocumentPaths, read.ReadByteForByte, read.ProjectFileBytes);
    }

    /// <inheritdoc/>
    public SerializedProjectGroup ReadGroup(string text) => new GroupDeserializer().Deserialize(text);

    /// <inheritdoc/>
    /// <remarks>A form can hold the project's UserControls, so they are known to the read.</remarks>
    public FormDefinition? ReadForm(ProjectDefinition project, string text, byte[]? companion, IDeserializeErrorSink problems) =>
        ReadForm(project, text, companion, problems, null);

    FormDefinition? IFormFileReader.ReadForm(ProjectDefinition project, string text, byte[]? companion, Vb6TextEncoding encoding,
        bool byteForByte, IDeserializeErrorSink problems) =>
        ReadForm(project, text, companion, problems, FormDeserializer.CompanionTextEncoding(encoding, byteForByte));

    private static FormDefinition? ReadForm(ProjectDefinition project, string text, byte[]? companion,
        IDeserializeErrorSink problems, Vb6TextEncoding? companionEncoding) =>
        new FormDeserializer().Deserialize(project, text, problems, Records(companion, text), ProjectLoader.BuildUserControlRegistry(project),
            normalizeTabIndexes: true, companionEncoding: companionEncoding);

    /// <inheritdoc/>
    public FormDefinition? ReadDesignerPart(ProjectDefinition project, string text, byte[]? companion, IDeserializeErrorSink problems) =>
        ReadDesignerPart(project, text, companion, problems, null);

    FormDefinition? IFormFileReader.ReadDesignerPart(ProjectDefinition project, string text, byte[]? companion,
        Vb6TextEncoding encoding, bool byteForByte, IDeserializeErrorSink problems) =>
        ReadDesignerPart(project, text, companion, problems, null, FormDeserializer.CompanionTextEncoding(encoding, byteForByte));

    FormDefinition? IFormFileReader.ReadDesignerPart(ModuleDefinition module, string text, byte[]? companion,
        IDeserializeErrorSink problems) => ReadDesignerPart(module.Owner, text, companion, problems, module);

    FormDefinition? IFormFileReader.ReadDesignerPart(ModuleDefinition module, string text, byte[]? companion,
        Vb6TextEncoding encoding, bool byteForByte, IDeserializeErrorSink problems) =>
        ReadDesignerPart(module.Owner, text, companion, problems, module, FormDeserializer.CompanionTextEncoding(encoding, byteForByte));

    private static FormDefinition? ReadDesignerPart(ProjectDefinition project, string text, byte[]? companion,
        IDeserializeErrorSink problems, ModuleDefinition? module, Vb6TextEncoding? companionEncoding = null)
    {
        var records = Records(companion, text);
        if (FormDeserializer.Parse(text, problems) is not { } parsed)
            return null;
        Dictionary<string, ComponentBaseClass>? extraComponents = null;
        UserControlExpansion.Limits? limits = null;
        if (parsed.RootType == "VB.UserControl" && module?.Kind != ModuleKind.PropertyPage)
        {
            var registry = ProjectLoader.BuildUserControlRegistry(project);
            var typeName = $"{project.Name}.{parsed.Root.Name}";
            extraComponents = new(StringComparer.OrdinalIgnoreCase);
            // A reload or recovery updates the existing definition in place. A dependency on it would close a cycle,
            // even if the edited file now has a different Begin name.
            foreach (var type in FormDeserializer.PlacedProjectControlTypes(parsed, registry.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase))
                if (registry[type] is UserControlComponentClass control && !control.ContainsDefinition(typeName, module?.FormPart))
                    extraComponents.Add(type, control);
            if (module?.FormPart is { } existing)
                limits = UserControlExpansion.LimitsForReread(project, existing);
        }
        return new FormDeserializer().Deserialize(project, parsed, text, problems, records, extraComponents,
            expansionLimits: limits, companionEncoding: companionEncoding);
    }

    // The designer file's cited offsets are what partition the companion into records.
    private static IReadOnlyDictionary<int, byte[]>? Records(byte[]? companion, string text) =>
        companion is null ? null : FrxDeserializer.Read(companion, text);

    /// <inheritdoc/>
    public (string Header, string Body) SplitModule(string text, ModuleKind kind) => ModuleFileFormat.SplitHeader(text, kind);

    /// <inheritdoc/>
    public string AttributeBlock(string code) => FormCodeText.AttributeBlock(code);

    /// <inheritdoc/>
    public string ModuleNameFor(string fallbackName, string? header) => ModuleFileFormat.ModuleNameFor(fallbackName, header);

    /// <inheritdoc/>
    public bool IsDesignerFile(string text) => ModuleFileFormat.IsDesignerFile(text);

    /// <inheritdoc/>
    public string CodePrefix(FormDefinition form) => FormCodeText.Prefix(form);

    /// <inheritdoc/>
    public string CodePrefix(ModuleDefinition module) => FormCodeText.Prefix(module);

    /// <inheritdoc/>
    public bool PrefixCarriesName(ModuleDefinition module) => ModuleFileFormat.HandlesHeader(module.Kind);

    /// <inheritdoc/>
    public string CompanionExtension(string path) => ProjectLoader.CompanionBinaryExtension(path);

    /// <inheritdoc/>
    public string MemberLine(ModuleKind kind, string name, string relativePath) => ProjectLoader.ItemLineFor(kind, name, relativePath);

    /// <inheritdoc/>
    public bool IsCompanionCitation(string value) => FrxDeserializer.IsFrxReference(value);
}
