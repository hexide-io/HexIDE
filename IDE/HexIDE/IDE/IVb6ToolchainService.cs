using System.Threading.Tasks;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.IDE;

/// <summary>
/// Make with VB6 and Run > Start with VB6, as a user meets them: the dialogs, the trust prompt, the compiler's diagnostics
/// in the editor, and starting what was made. The build itself is the project type's first toolchain that can start what it
/// made and is installed here, which its provider registers (#5621, #6812).
/// </summary>
public interface IVb6ToolchainService
{
    bool IsBuilding { get; }
    event Action? IsBuildingChanged;

    /// <summary>
    /// Whether <paramref name="project"/>'s type has a toolchain that can start what it made, and it's installed here.
    /// </summary>
    bool IsAvailableFor(ProjectDefinition? project);

    Task<bool> MakeWithVb6Async(ProjectDefinition project);
    Task<bool> MakeInPlaceAsync(ProjectDefinition project, IProjectToolchain toolchain);
    Task RunWithVb6Async(ProjectDefinition project);

    /// <summary>Whether the service handled the request, was busy, or found the toolchain unavailable.</summary>
    Task<MakeAndStartOutcome> MakeAndStartAsync(ProjectDefinition project, IProjectToolchain toolchain);
}

public enum MakeAndStartOutcome
{
    /// <summary>The service handled the request, including any build result or refusal it reported itself.</summary>
    Accepted,
    /// <summary>Another build held the guard. The service posted its busy status.</summary>
    Busy,
    /// <summary>The selected toolchain was unavailable when it was time to build.</summary>
    Unavailable,
}
