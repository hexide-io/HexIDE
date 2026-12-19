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
    /// <summary>
    /// Whether <paramref name="project"/>'s type has a toolchain that can start what it made, and it's installed here.
    /// </summary>
    bool IsAvailableFor(ProjectDefinition? project);

    Task<bool> MakeWithVb6Async(ProjectDefinition project);
    Task<bool> MakeInPlaceAsync(ProjectDefinition project, IProjectToolchain toolchain);
    Task RunWithVb6Async(ProjectDefinition project);
}
