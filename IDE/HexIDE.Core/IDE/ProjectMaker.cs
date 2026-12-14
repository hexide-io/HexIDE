using HexIDE.Lsp.Messages;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.IDE;

/// <summary>
/// What makes programs of one project type (#3411 slice 2.8, #5621): File > Make, Make Project Group, and the type's own
/// toolchain where it has one, which for VB6's type is Make with VB6 and Run > Start with VB6. The owner whose grant names
/// the type gives it with the type, as <see cref="HexIDE.Addins.AddinProjectType.Maker"/>, and with none given, none of
/// them is offered.
/// </summary>
/// <remarks>
/// <para>
/// <b>Given with its type</b> (#6188), through <see cref="HexIDE.Addins.IHexIdeHost.RegisterProjectType"/>, which refuses
/// the whole type when the owner's grant doesn't name it for making. The type decides which projects it makes. It has one
/// implementation, the Basic provider's, for VB6's type.
/// </para>
/// <para>
/// <b>The IDE keeps what a user meets:</b> every dialog, the picker, the refusals, writing the sources through the type's
/// format, and what a make reports. A maker answers questions and does the making, and a member that throws is contained:
/// a make reports failure, and a question gets the answer it would with no maker.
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
    /// Makes <paramref name="program"/>, and the files <see cref="WrittenBeside"/> names, from the project's sources. The IDE
    /// has written them into <paramref name="sources"/>, with the project's members pointing there, and the project file
    /// as <paramref name="projectFile"/>. It throws when it can't.
    /// </summary>
    void Make(ProjectDefinition project, string sources, string projectFile, string program);

    /// <summary>Its type's own toolchain, or null when the type has none.</summary>
    IProjectToolchain? Toolchain { get; }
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
/// A project type's own toolchain (#5621): for VB6's, <c>VB6.EXE /make</c>. The IDE asks the user, shows the compiler's
/// diagnostics, and starts what it made; the toolchain finds its compiler and runs it.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is VB6's toolchain's shape</b> (#6188). The IDE captions its menu items from its own keys, Make with VB6 and Start
/// with VB6, whatever the type, so a toolchain can't word its own. It takes another shape when a second type's owner is
/// granted a maker, which already needs a change to HexIDE's grants.
/// </para>
/// <para>
/// When that shape gives an owner its own captions, they come from the language-pack keys that owner's grant names, never
/// from the IDE's own, so no maker can label itself as HexIDE.
/// </para>
/// </remarks>
public interface IProjectToolchain
{
    /// <summary>
    /// Whether the compiler is installed. Where it is comes from the user's machine, never from a project: for VB6, the
    /// <c>VB6_EXE</c> variable, then VB6's install folders.
    /// </summary>
    bool IsInstalled { get; }

    /// <summary>
    /// Builds <paramref name="project"/> from <paramref name="projectFile"/> into <paramref name="program"/>, or returns
    /// null when the build was stopped for running too long. <paramref name="keepRecovery"/> is told the path of a copy of
    /// the previous program the build kept, when it couldn't put it back.
    /// </summary>
    /// <param name="projectFile">
    /// The project file the compiler reads: the project's own, or a copy the IDE wrote beside it holding work not yet saved
    /// (#749). The project's members keep pointing at their own files, so the build never moves them, and a save made while
    /// it runs goes where it always goes.
    /// </param>
    Task<ToolchainBuild?> BuildAsync(ProjectDefinition project, string projectFile, string program, Action<string> keepRecovery);

    /// <summary>The diagnostics a build's output reports, each with the document it's in.</summary>
    IReadOnlyList<(string Uri, Diagnostic Diagnostic)> Diagnostics(string output, ProjectDefinition project);
}

/// <summary>What one build reported.</summary>
/// <param name="ExitCode">Zero when the compiler produced a program.</param>
/// <param name="Output">What it wrote, joined for <see cref="IProjectToolchain.Diagnostics"/>.</param>
public sealed record ToolchainBuild(int ExitCode, string Output);
