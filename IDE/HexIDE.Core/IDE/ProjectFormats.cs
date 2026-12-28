using HexIDE.Language;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.IDE;

/// <summary>
/// The format a project's documents are read, written and guarded through: the project's own (#4053, #3411 slice 10b).
/// </summary>
/// <remarks>
/// <para>
/// Whatever opens or makes a project sets its format: the project type that read its file, or for a type that opens its
/// projects itself and gives no format of its own, the format of the type registered for its members' kind. An add-in's
/// <c>.rdproj</c> holds VB6 <c>.bas</c>, <c>.cls</c> and <c>.frm</c> files, so VB6's format serves it. Nothing injects a
/// format any more, so a project nothing set one on has none, and asking for it throws, naming the project.
/// </para>
/// <para>
/// <b>Ask about a module with the module.</b> A contributed project can hold VB6 files and others, so a module that isn't a VB6
/// file is served as plain text whatever its project's format is (#7797).
/// </para>
/// <para>
/// The read-only regions are the format's. A format that gives none guards nothing.
/// </para>
/// </remarks>
public static class ProjectFormats
{
    /// <summary>
    /// The format of a project nothing set one on, <b>for test fixtures only</b>, which build projects by hand. A test that
    /// needs it sets it and puts back what it found: in <c>HexIDE.Tests</c> each such test or class says so, so the provider
    /// test sort for #3411 sees it (#3663). <c>HexIDE.Integration.Tests</c> still sets it for every test from a module
    /// initializer. The product never sets it: there, a project with no format is a defect that throws.
    /// </summary>
    internal static IProjectFileFormat? TestFixturesOnlyFallback { get; set; }

    public static IProjectFileFormat Of(ProjectDefinition project) =>
        Find(project) ?? throw new InvalidOperationException(
            $"Project '{project.Name}' has no file format: nothing that opened or made it set one, and no registered project type "
            + "reads its members.");

    /// <summary>The format <paramref name="module"/> is read and written through, or its project's where that is null.</summary>
    internal static IProjectFileFormat Of(ProjectDefinition project, ModuleDefinition? module) =>
        module is { IsPlainText: true } ? PlainModuleFormat.Instance : Of(project);

    internal static IProjectFileFormat? Find(ProjectDefinition project) => project.Format ?? TestFixturesOnlyFallback;

    // The format of the project, or for no project, the test fixtures' fallback: in the product every code window shows a
    // document a project owns, and only a test's bare window has none.
    private static IProjectFileFormat? GuardOf(ProjectDefinition? project, ModuleDefinition? module) =>
        project is null ? TestFixturesOnlyFallback : Of(project, module);

    private static FormatRegions? RegionsOf(ProjectDefinition? project) => GuardOf(project, null)?.Regions;

    /// <summary>The reader of the project's format's read-only regions, or one that finds none.</summary>
    public static IReadOnlyRegionReader ReaderOf(ProjectDefinition? project) => ReaderOf(project, null);

    /// <summary>The reader of the read-only regions of <paramref name="module"/>, or of the project's other code where that is null.</summary>
    internal static IReadOnlyRegionReader ReaderOf(ProjectDefinition? project, ModuleDefinition? module) =>
        DesignAbove(project, module) ?? CodeReaderOf(project, module);

    // What the project's format says of the code alone, whatever stands in front of it.
    internal static IReadOnlyRegionReader CodeReaderOf(ProjectDefinition? project, ModuleDefinition? module) =>
        GuardOf(project, module) is not { } format ? NoReadOnlyRegions.Instance
        : format is PlainModuleFormat ? PlainModuleFormat.Prefix.Reader
        : format.Regions?.Reader ?? NoReadOnlyRegions.Instance;

    /// <summary>The rules of the project's format's read-only regions, or null where it has none.</summary>
    public static IReadOnlyRegionRules? RulesOf(ProjectDefinition? project) => RulesOf(project, null);

    /// <summary>The rules of <paramref name="module"/>'s read-only regions, or null where it has none.</summary>
    internal static IReadOnlyRegionRules? RulesOf(ProjectDefinition? project, ModuleDefinition? module) =>
        (IReadOnlyRegionRules?)DesignAbove(project, module) ?? CodeRulesOf(project, module);

    internal static IReadOnlyRegionRules? CodeRulesOf(ProjectDefinition? project, ModuleDefinition? module) =>
        GuardOf(project, module)?.Regions?.Rules;

    // A form or designer file that an add-in's format reads: its design is the add-in's, and only its code the project's format's.
    private static DesignAboveCode? DesignAbove(ProjectDefinition? project, ModuleDefinition? module) =>
        project?.FormFormat is not null && module is null or { FormPart: not null } ? new(project, module) : null;

    /// <summary>The writer of the project's format's read-only regions, or null where it has none.</summary>
    public static IReadOnlyRegionWriter? WriterOf(ProjectDefinition? project) => RegionsOf(project)?.Writer;

    /// <summary>The writer of <paramref name="module"/>'s read-only regions, or null where it has none.</summary>
    internal static IReadOnlyRegionWriter? WriterOf(ProjectDefinition? project, ModuleDefinition? module) =>
        GuardOf(project, module)?.Regions?.Writer;
}

/// <summary>A reader for a format that gives no read-only regions: it finds none.</summary>
public sealed class NoReadOnlyRegions : IReadOnlyRegionReader
{
    public static readonly NoReadOnlyRegions Instance = new();

    private NoReadOnlyRegions() { }

    public IReadOnlyList<TextRegion> Regions(string text, int prefixLength) => [];
}
