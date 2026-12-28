using HexIDE.Lsp.Messages;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.IDE;

/// <summary>
/// What answers File > Make's and Make Project Group's questions for one project type (#3411 slice 2.8, #5621): where a
/// program goes, why one can't be made, and what's written beside it. The owner whose grant names the type gives it with
/// the type, as <see cref="HexIDE.Addins.AddinProjectType.Maker"/>, and with none given, neither is offered. The building
/// itself is the type's toolchains' (<see cref="IProjectToolchain"/>, #6812), registered on their own.
/// </summary>
/// <remarks>
/// <para>
/// <b>Given with its type</b> (#6188), through <see cref="HexIDE.Addins.IHexIdeHost.RegisterProjectType"/>, which refuses
/// the whole type when the owner's grant doesn't name it for making. The type decides which projects it makes. It has one
/// implementation, the Basic provider's, for VB6's type.
/// </para>
/// <para>
/// <b>The IDE keeps what a user meets:</b> every dialog, the picker, the refusals, writing the sources through the type's
/// format, and what a make reports. A maker answers questions, and a member that throws is contained: a make reports
/// failure, and a question gets the answer it would with no maker.
/// </para>
/// </remarks>
public interface IProjectMaker
{
    /// <summary>
    /// Why this type makes no program for <paramref name="project"/>, or null when it makes one. Ask before choosing a
    /// program path for the IDE's Make or a toolchain run. The type's toolchain can still build a library or component.
    /// </summary>
    MakeRefusal? RefusedProgramType(ProjectDefinition project) => null;

    /// <summary>
    /// The field that would put a program made with no picker outside its folder, and what it holds, or null when its
    /// name is a plain file name (#5622).
    /// </summary>
    (string Field, string Value)? RefusedProgramName(ProjectDefinition project);

    /// <summary>Where a make with no picker puts the program. Ask <see cref="RefusedProgramName"/> first.</summary>
    string ProgramPath(ProjectDefinition project);

    /// <summary>Why this machine can't make <paramref name="program"/>, or null when it can.</summary>
    MakeRefusal? Unavailable(string program);

    /// <summary>The files a make of <paramref name="program"/> writes beside it, which the IDE asks about replacing.</summary>
    IReadOnlyList<string> WrittenBeside(string program);

    /// <summary>
    /// Makes <paramref name="program"/>, and the files <see cref="WrittenBeside"/> names, from the project's sources, which
    /// have been written into <paramref name="sources"/>, with the project's members pointing there, and the project file
    /// as <paramref name="projectFile"/>. It throws when it can't. The IDE never calls it: a toolchain of the type's owner
    /// may, as the Basic provider's runner does.
    /// </summary>
    void Make(ProjectDefinition project, string sources, string projectFile, string program);
}

/// <summary>
/// Why a make can't start: one of the reasons the IDE knows how to say, with what it names. The IDE words the box and the
/// make's outcome itself, from its own strings, so a maker never chooses what an IDE message says (#5621).
/// </summary>
public sealed record MakeRefusal(MakeRefusalReason Reason, string Folder = "", string Runner = "");

/// <summary>The reasons a maker can give for not making a program (#5621).</summary>
public enum MakeRefusalReason
{
    /// <summary>The maker has nothing to make a program with on this platform.</summary>
    UnsupportedPlatform,

    /// <summary>What it makes a program with, <see cref="MakeRefusal.Runner"/>, isn't in <see cref="MakeRefusal.Folder"/>.</summary>
    RuntimeNotFound,

    /// <summary>The project builds a library or component with no program to make or run.</summary>
    NoProgram,

    /// <summary>The program's path would also be its project archive's path.</summary>
    ProgramIsArchive,
}

/// <summary>
/// One way to build a project type's programs (#6812): HexIDE's own runner, or a compiler such as VB6's <c>VB6.EXE /make</c>.
/// A provider registers it on its own, through <see cref="HexIDE.Addins.IHexIdeHost.RegisterToolchain"/>, for a type it
/// registers itself. A type can have several, kept in the order they were registered.
/// </summary>
/// <remarks>
/// <para>
/// <b>It describes itself in terms the IDE words.</b> Its name is a key from its owner's own language pack, which its
/// owner's grant must cover, so no toolchain can label itself with the IDE's text. Whether it's installed is one of
/// <see cref="ToolchainAvailability"/>'s reasons, never free text.
/// </para>
/// <para>
/// <b>The IDE keeps what a user meets:</b> every dialog and consent, the diagnostics in the editor, and starting what was
/// made. The toolchain finds its tools on this machine, builds, and reads its own output into
/// <see cref="ToolchainResult.Diagnostics"/>, so the IDE parses no compiler's text.
/// </para>
/// <para>
/// <b>Where its tools are comes from the machine, never from a project</b>, and a step it runs comes from its provider's own
/// install, never from whatever is first on <c>PATH</c> (#6448).
/// </para>
/// <para>
/// <b>Contained.</b> A member that throws is logged naming its owner: a question gets the answer it would with no toolchain,
/// and a build fails.
/// </para>
/// </remarks>
public interface IProjectToolchain
{
    /// <summary>What tells it apart from the type's other toolchains: unique among one project type's toolchains.</summary>
    string Id { get; }

    /// <summary>
    /// The <c>Str.</c> key of its name, in its owner's own language pack. Registration refuses a key its owner's grant
    /// doesn't cover.
    /// </summary>
    string CaptionKey { get; }

    /// <summary>Whether it can build on this machine, or the reason it can't.</summary>
    ToolchainAvailability Availability { get; }

    /// <summary>The processor architecture of what it builds for <paramref name="project"/>.</summary>
    System.Runtime.InteropServices.Architecture TargetArchitecture(ProjectDefinition project);

    /// <summary>
    /// Whether building runs any of the project's code. The IDE asks before building code from outside this computer unless
    /// this is exactly <see cref="BuildRunsProjectCode.RunsNone"/>: a toolchain that doesn't say, or says anything else,
    /// counts as running it.
    /// </summary>
    BuildRunsProjectCode RunsProjectCode => BuildRunsProjectCode.Runs;

    /// <summary>Whether it can start the program it made. The IDE starts it, and asks first.</summary>
    bool CanStartWhatItMade => false;

    /// <summary>
    /// What it builds from. The IDE hands it the project in place unless this is exactly
    /// <see cref="ToolchainBuildInput.PackagedCopy"/>: a toolchain that doesn't say, or says anything else, builds in place,
    /// where the IDE checks the program's name and folder before building, because the project names them (#6812).
    /// </summary>
    ToolchainBuildInput BuildInput => ToolchainBuildInput.ProjectInPlace;

    /// <summary>
    /// What <paramref name="projectFile"/> passes to the compiler that could make the build write a file the IDE hasn't judged,
    /// such as a linker switch naming one, each line as written. The IDE shows them and asks before every build, and gives what was
    /// agreed to as <see cref="ToolchainBuildRequest.AgreedSwitches"/>. Leave out only what is known to name no file. When it can't
    /// tell, it throws, and nothing is built.
    /// </summary>
    IReadOnlyList<string> SwitchesToAgree(string projectFile) => [];

    /// <summary>
    /// The files on another computer that a build of <paramref name="projectFile"/> would open, asked of a toolchain that builds the
    /// project in place (<see cref="BuildInput"/>), which hands it paths the IDE hasn't opened. The IDE builds nothing while
    /// <see cref="ToolchainReads.Refused"/> holds any. It shows the person <see cref="ToolchainReads.ToAgree"/> and asks, keeps a Yes
    /// for that project and file, and gives the list as <see cref="ToolchainBuildRequest.AgreedReads"/>. Finding them must not touch
    /// any of them. When it can't tell, it throws, and nothing is built.
    /// </summary>
    ToolchainReads ReadsElsewhere(string projectFile) => ToolchainReads.None;

    /// <summary>
    /// Builds <see cref="ToolchainBuildRequest.Project"/> into <see cref="ToolchainBuildRequest.Program"/>, or returns null
    /// when the build was stopped for running too long. It throws when it can't build at all.
    /// </summary>
    Task<ToolchainResult?> BuildAsync(ToolchainBuildRequest request);
}

/// <summary>Whether a toolchain can build here, as one of the reasons the IDE words itself (#6812).</summary>
public enum ToolchainAvailability
{
    /// <summary>It can build on this machine.</summary>
    Installed,

    /// <summary>What it builds with isn't installed on this machine.</summary>
    NotInstalled,

    /// <summary>It can't build on this operating system or processor.</summary>
    UnsupportedPlatform,
}

/// <summary>
/// Whether building runs the project's code (#6812). Any value but <see cref="RunsNone"/>, one the IDE doesn't know
/// included, counts as <see cref="Runs"/>.
/// </summary>
public enum BuildRunsProjectCode
{
    /// <summary>Building may run the project's code, as a compiler that loads a project's controls may.</summary>
    Runs = 0,

    /// <summary>Building runs none of the project's code.</summary>
    RunsNone = 1,
}

/// <summary>
/// What a toolchain builds from (#6812). Any value but <see cref="PackagedCopy"/>, one the IDE doesn't know included, counts
/// as <see cref="ProjectInPlace"/>, the way the IDE checks more before building.
/// </summary>
public enum ToolchainBuildInput
{
    /// <summary>
    /// The project's own file, or a copy the IDE wrote holding work not yet saved (#749), building the program where the
    /// project names it. The IDE first checks that the project is saved, the program's name (#5622), a network folder (#5930)
    /// and a program it would replace. <see cref="ToolchainBuildRequest.Sources"/> is null.
    /// </summary>
    ProjectInPlace = 0,

    /// <summary>
    /// A copy of the project the IDE writes into a folder of its own (<see cref="ToolchainBuildRequest.Sources"/>), building
    /// the program where the developer chose in a save dialog, as File > Make does.
    /// </summary>
    PackagedCopy = 1,
}

/// <summary>
/// The files on another computer that a build would open, each by its full path as the project gives it (#7806). One reached through
/// a link is given by the link, and the IDE follows it.
/// </summary>
/// <param name="Refused">The project's code, which the IDE doesn't open from another computer, so it isn't built from one.</param>
/// <param name="ToAgree">Anything else, such as a library or a resource, which the person is asked about.</param>
public sealed record ToolchainReads(IReadOnlyList<string> Refused, IReadOnlyList<string> ToAgree)
{
    /// <summary>A build that opens nothing on another computer.</summary>
    public static ToolchainReads None { get; } = new([], []);
}

/// <summary>What a toolchain is asked to build (#6812).</summary>
/// <param name="Project">The project.</param>
/// <param name="ProjectFile">
/// The project file to build from: the project's own, or a copy the IDE wrote holding work not yet saved (#749). The
/// project's members keep pointing at their own files unless <paramref name="Sources"/> is given.
/// </param>
/// <param name="Program">Where the program goes.</param>
/// <param name="Sources">
/// The folder the IDE wrote the project's sources into, with the project's members pointing there, for a toolchain that
/// builds from <see cref="ToolchainBuildInput.PackagedCopy"/>; otherwise null.
/// </param>
/// <param name="KeepRecovery">Told the path of a copy of the previous program the build kept, when it couldn't put it back.</param>
public sealed record ToolchainBuildRequest(ProjectDefinition Project, string ProjectFile, string Program, string? Sources,
    Action<string> KeepRecovery)
{
    /// <summary>
    /// The switches the developer agreed to, as <see cref="IProjectToolchain.SwitchesToAgree"/> gave them. A toolchain that gives
    /// any refuses to build a project file that holds others.
    /// </summary>
    public IReadOnlyList<string> AgreedSwitches { get; init; } = [];

    /// <summary>
    /// The files on another computer that the person agreed the build may open, as <see cref="IProjectToolchain.ReadsElsewhere"/> gave
    /// them. A toolchain that gives any refuses to build a project file that names others.
    /// </summary>
    public IReadOnlyList<string> AgreedReads { get; init; } = [];

    /// <summary>
    /// When <see cref="ProjectFile"/> is a copy holding work not yet saved (#749), each file it names in place of a member's own:
    /// the copied file's full path, looked up without case, and the member's own file. A diagnostic in a copied file is that
    /// member's, so a toolchain reports it in the member's own document. Empty otherwise, and without a member that has no
    /// file of its own.
    /// </summary>
    public IReadOnlyDictionary<string, string> CopiedMembers { get; init; } =
        System.Collections.ObjectModel.ReadOnlyDictionary<string, string>.Empty;
}

/// <summary>What one build did (#6812).</summary>
/// <param name="Succeeded">Whether it made the program.</param>
/// <param name="Output">What it wrote, for the IDE to show when no diagnostic says why it failed.</param>
/// <param name="Diagnostics">What it reported, each in the document it's in.</param>
/// <param name="FilesWritten">The files it wrote.</param>
public sealed record ToolchainResult(bool Succeeded, string Output, IReadOnlyList<ToolchainDiagnostic> Diagnostics,
    IReadOnlyList<string> FilesWritten);

/// <summary>One diagnostic a build reported (#6812).</summary>
/// <param name="Uri">The document it's in, by its wire name.</param>
/// <param name="Diagnostic">Its range, severity and message.</param>
public sealed record ToolchainDiagnostic(string Uri, Diagnostic Diagnostic);
