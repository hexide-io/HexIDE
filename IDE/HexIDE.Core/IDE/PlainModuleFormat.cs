using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.IDE;

/// <summary>
/// How a module that isn't a VB6 file is read and written: as the user's own text, with no header, nothing read-only, and
/// nothing added (#7797). It serves each module <see cref="ModuleDefinition.IsPlainText"/> marks, and a whole contributed project
/// where no VB6 type is registered (#7798).
/// </summary>
/// <remarks>
/// Only a module's text. A contributed project's own file and its forms go through its type, so nothing asks this to read or write
/// either, and asking is a defect that throws. A form or designer such a type reads still shows its own designer text above its
/// code, read-only.
/// </remarks>
internal sealed class PlainModuleFormat : IProjectFileFormat
{
    internal static readonly PlainModuleFormat Instance = new();

    private PlainModuleFormat() { }

    /// <summary>Any file: nothing says what this project's files are called.</summary>
    public string FormExtension => "*";

    /// <summary>Any file: nothing says what this project's files are called.</summary>
    public string MemberExtension(ModuleKind kind) => "*";

    public (string Header, string Body) SplitModule(string text, ModuleKind kind) => ("", text);

    public RenderedFile RenderModule(ModuleDefinition module, string fileName) => new(module.Code, null);

    public string CodePrefix(ModuleDefinition module) => module.FormPart?.DesignerText ?? "";

    public bool PrefixCarriesName(ModuleDefinition module) => false;

    public string CodePrefix(FormDefinition form) => form.DesignerText ?? "";

    public IReadOnlyList<ComponentInstance> RootChildren(IReadOnlyList<ComponentInstance> components, ComponentInstance root) => components;

    public string CompanionExtension(string path) => throw NotAModule();

    public bool IsCompanionCitation(string value) => false;

    public string MemberLine(ModuleKind kind, string name, string relativePath) => throw NotAModule();

    public string RenderProject(ProjectDefinition project, string projectPath, Func<object, string?>? pathOf = null,
        bool includeRelatedDocuments = true) => throw NotAModule();

    public string RenderGroup(string groupPath, IReadOnlyList<ProjectDefinition> projects, ProjectDefinition? startupProject,
        IReadOnlyList<string>? unknownLines, Func<object, string?>? pathOf) => throw NotAModule();

    public Task<ProjectFileRead> ReadProjectAsync(string path, Vb6TextEncoding hostAnsi, Action<string, byte[]>? fileRead,
        IDeserializeErrorSink problems) => throw NotAModule();

    public Task<ProjectFileRead> ReadProjectTextAsync(string path, string text, Vb6TextEncoding encoding, Vb6TextEncoding hostAnsi,
        IDeserializeErrorSink problems) => throw NotAModule();

    public SerializedProjectGroup ReadGroup(string text) => throw NotAModule();

    public RenderedFile RenderForm(FormDefinition form, string fileName) => throw NotAModule();

    public string RenderDesignerHeader(FormDefinition form, string fileName) => throw NotAModule();

    public FormDefinition? ReadForm(ProjectDefinition project, string text, byte[]? companion, IDeserializeErrorSink problems) =>
        throw NotAModule();

    public FormDefinition? ReadDesignerPart(ProjectDefinition project, string text, byte[]? companion, IDeserializeErrorSink problems) =>
        throw NotAModule();

    private static InvalidOperationException NotAModule() =>
        new("Plain text is the format of a contributed project's modules, and says nothing of its forms, its file or its group.");

    /// <summary>Reads only what's in front of the code as read-only, which for a plain module is nothing.</summary>
    internal sealed class Prefix : Language.IReadOnlyRegionReader
    {
        internal static readonly Prefix Reader = new();

        private Prefix() { }

        public IReadOnlyList<Language.TextRegion> Regions(string text, int prefixLength) =>
            Math.Min(prefixLength, text.Length) is > 0 and var end ? [new(0, end)] : [];
    }
}
