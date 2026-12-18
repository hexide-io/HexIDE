using HexIDE.Language;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Tests.Projects;

/// <summary>A custom project file format that makes tests pass only through <see cref="IProjectFileFormat"/> (#3564).</summary>
internal sealed class StandInFormat : IProjectFileFormat
{
    public string FormExtension { get; set; } = "frm";
    public string? ClassExtension { get; set; }
    public string MemberExtension(ModuleKind kind) => kind == ModuleKind.ClassModule && ClassExtension is not null
        ? ClassExtension : kind switch
        {
            ModuleKind.ClassModule  => "cls",
            ModuleKind.UserControl  => "ctl",
            ModuleKind.PropertyPage => "pag",
            _                       => "bas"
        };
    public FormatRegions? Regions { get; set; }

    /// <summary>
    /// Regions that make the prefix a read-only header, with no writer and no rules: for a test of what the IDE does at a
    /// format's header, rather than of what one format's header says (#3663).
    /// </summary>
    public static FormatRegions HeaderRegions { get; } = new(new PrefixHeader(), new NoWriter(), new NoRules());

    private sealed class PrefixHeader : IReadOnlyRegionReader
    {
        public IReadOnlyList<TextRegion> Regions(string text, int prefixLength) =>
            prefixLength == 0 ? [] : [new TextRegion(0, prefixLength)];
    }

    private sealed class NoWriter : IReadOnlyRegionWriter;

    private sealed class NoRules : IReadOnlyRegionRules;

    public string? Prefix { get; set; }

    /// <summary>
    /// The prefix of every form in place of <see cref="Prefix"/>, for a test whose forms and modules have headers
    /// of different lengths (#3663).
    /// </summary>
    public string? FormPrefix { get; set; }

    public string CodePrefix(FormDefinition form) => FormPrefix ?? Prefix ?? $"prefix of {form.Name}: {Stamp}\r\n";
    public string CodePrefix(ModuleDefinition module) => Prefix ?? $"prefix of {module.Name}: {Stamp}\r\n";
    public bool CarriesName { get; set; } = true;
    public bool PrefixCarriesName(ModuleDefinition module) => CarriesName;

    public string Stamp { get; set; } = "one";
    public bool RendersCode { get; set; }
    public byte[]? Companion { get; set; }
    public string FormName { get; set; } = "Form1";
    public string? Citation { get; set; }
    public IReadOnlyList<string> Skipped { get; set; } = [];
    public SerializedProjectGroup Group { get; set; } = new(null, [], []);
    public List<(string Text, byte[]? Companion)> FormsRead { get; } = [];
    public List<(string Text, byte[]? Companion)> DesignerPartsRead { get; } = [];
    public string? ProposedText { get; private set; }

    public RenderedFile RenderForm(FormDefinition form, string fileName) =>
        new($"form {form.Name} as {fileName}: {Stamp}", Companion);

    public RenderedFile RenderModule(ModuleDefinition module, string fileName)
    {
        var text = $"module {module.Name} as {fileName}: {Stamp}";
        return new(RendersCode ? text + "\r\n" + module.Code : text, null);
    }

    public string RenderDesignerHeader(FormDefinition form, string fileName) => $"header as {fileName}: {Stamp}";

    public string RenderProject(ProjectDefinition project, string projectPath, Func<object, string?>? pathOf = null,
        bool includeRelatedDocuments = true) => $"project {project.Name}: {Stamp}";

    public string RenderGroup(string groupPath, IReadOnlyList<ProjectDefinition> projects, ProjectDefinition? startupProject,
        IReadOnlyList<string>? unknownLines, Func<object, string?>? pathOf) => $"group of {projects.Count}: {Stamp}";

    public IReadOnlyList<ComponentInstance> RootChildren(IReadOnlyList<ComponentInstance> components, ComponentInstance root) => [];

    public Task<ProjectFileRead> ReadProjectAsync(string path, Vb6TextEncoding hostAnsi, Action<string, byte[]>? fileRead,
        IDeserializeErrorSink problems)
    {
        var directory = Path.GetDirectoryName(path)!;
        var project = new ProjectDefinition(VBProjectType.EXE, "Test") { AbsolutePath = path, ItemLinesDirectory = directory };
        var form = new FormDefinition(project, StandInFormClass.Instance, "Form1") { AbsolutePath = Path.Join(directory, "Form1.frm") };
        project.AddForm(form);
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule) { AbsolutePath = Path.Join(directory, "Module1.bas") };
        project.AddModule(module);
        foreach (var member in new[] { form.AbsolutePath!, module.AbsolutePath! }.Where(File.Exists))
            fileRead?.Invoke(member, File.ReadAllBytes(member));
        return Task.FromResult(new ProjectFileRead(project, Skipped, [], File.ReadAllBytes(path)));
    }

    public Task<ProjectFileRead> ReadProjectTextAsync(string path, string text, Vb6TextEncoding encoding,
        Vb6TextEncoding hostAnsi, IDeserializeErrorSink problems)
    {
        ProposedText = text;
        return Task.FromResult(new ProjectFileRead(new(VBProjectType.EXE, "Proposed"), [], [],
            Vb6TextFile.EncodeDocument(path, text, encoding)));
    }

    public SerializedProjectGroup ReadGroup(string text) => Group;

    public FormDefinition? ReadForm(ProjectDefinition project, string text, byte[]? companion, IDeserializeErrorSink problems)
    {
        FormsRead.Add((text, companion));
        return Read(project, text);
    }

    public FormDefinition? ReadDesignerPart(ProjectDefinition project, string text, byte[]? companion, IDeserializeErrorSink problems)
    {
        DesignerPartsRead.Add((text, companion));
        return Read(project, text);
    }

    private FormDefinition Read(ProjectDefinition project, string text)
    {
        var form = new FormDefinition(project, StandInFormClass.Instance, FormName);
        form.UpdateCode("code of " + text);
        return form;
    }

    public (string Header, string Body) SplitModule(string text, ModuleKind kind) => ("header of " + text, "body of " + text);

    public string CompanionExtension(string path) => ".standin";

    public string MemberLine(ModuleKind kind, string name, string relativePath) => $"member {name}";

    public bool IsCompanionCitation(string value) => value == Citation;
}
