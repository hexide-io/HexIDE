using System.Runtime.InteropServices;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Making;

/// <summary>
/// HexIDE's own make as a toolchain (#6812): the provider's standalone runner made into the program, with the project's
/// sources archived beside it, as <see cref="Vb6ProjectMaker"/> makes it. The Basic provider registers it first for VB6's
/// projects, so File > Make builds with it.
/// </summary>
/// <remarks>
/// <para>
/// <b>It runs none of the project's code.</b> It copies a runner and archives the sources the IDE wrote; the program runs
/// them only when it's started, and starting it is asked about then. So making with it asks nothing about code from outside
/// this computer.
/// </para>
/// <para>
/// <b>What it says comes from the maker's own checks:</b> no runner for this platform is an unsupported platform, and none
/// beside the IDE isn't installed.
/// </para>
/// </remarks>
internal sealed class RunnerToolchain(Vb6ProjectMaker maker) : IProjectToolchain
{
    /// <summary>What tells it apart from the provider's other toolchain for VB6's projects, VB6's compiler.</summary>
    internal const string ToolchainId = "hexide.runner";

    /// <summary>Its name, in the provider's own language pack, under a key the provider's grant covers.</summary>
    internal const string Caption = "Str.MakeProject.RunnerToolchainCaption";

    public string Id => ToolchainId;

    public string CaptionKey => Caption;

    public ToolchainAvailability Availability => maker.RunnerUnavailable()?.Reason switch
    {
        null => ToolchainAvailability.Installed,
        MakeRefusalReason.UnsupportedPlatform => ToolchainAvailability.UnsupportedPlatform,
        _ => ToolchainAvailability.NotInstalled,
    };

    // The runner it copies is this build's own, so what it makes runs as this process does. #6805 makes it the project's.
    public Architecture TargetArchitecture(ProjectDefinition project) => RuntimeInformation.ProcessArchitecture;

    // It copies a runner and archives the sources: none of the project's code runs until the program is started.
    public BuildRunsProjectCode RunsProjectCode => BuildRunsProjectCode.RunsNone;

    // Make and start comes with Start Once With (#6812, slice 3).
    public bool CanStartWhatItMade => false;

    // It makes the program only from the sources the IDE packaged for it (BuildAsync throws without them).
    public ToolchainBuildInput BuildInput => ToolchainBuildInput.PackagedCopy;

    /// <summary>
    /// Makes the program from the sources the IDE wrote into <see cref="ToolchainBuildRequest.Sources"/>, and reports it and
    /// the archive beside it as written. It throws when it can't, as the maker does.
    /// </summary>
    /// <exception cref="ArgumentException">No sources were given: it makes a program only from sources the IDE wrote.</exception>
    public Task<ToolchainResult?> BuildAsync(ToolchainBuildRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Sources is not { } sources)
            throw new ArgumentException("HexIDE's runner makes a program only from the sources the IDE wrote for it, and none were given.",
                nameof(request));
        maker.Make(request.Project, sources, request.ProjectFile, request.Program);
        return Task.FromResult<ToolchainResult?>(
            new ToolchainResult(true, "", [], [request.Program, .. maker.WrittenBeside(request.Program)]));
    }
}
