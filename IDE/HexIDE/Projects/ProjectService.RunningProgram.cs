using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Utils;

namespace HexIDE.Projects;

public partial class ProjectService
{
    // Set while something goes on that may end the program, as the developer has agreed or because HexIDE closes. A step of it that opens the project again, as
    // saving the text of its project file does, doesn't ask a second time.
    private bool programMayEnd;

    private IProjectRunnerService? ProgramOf(IEnumerable<ProjectDefinition> projects) =>
        runner?.Invoke() is { } program && projects.Any(program.Runs) ? program : null;

    /// <summary>
    /// Asks before a command takes away the project of the program that runs or is stopped, with the question typing asks (#8483).
    /// It comes before any other, and ends nothing by itself: the program ends once its project goes, so a Cancel at a later
    /// question leaves it as it was.
    /// </summary>
    /// <param name="leaving">The projects the command closes, opens again, or takes a member out of.</param>
    /// <returns>What to dispose of when the command is through, or null where nothing was asked.</returns>
    /// <exception cref="OperationCanceledException">Cancel.</exception>
    private async Task<IDisposable?> AskToEndProgram(IEnumerable<ProjectDefinition> leaving)
    {
        if (programMayEnd || ProgramOf(leaving) is null)
            return null;
        if (!await AgreesToEnd())
            throw new OperationCanceledException();
        return LetProgramEnd();
    }

    private async Task<bool> AgreesToEnd() =>
        await windowManager.TaskModalMessageBox(localization.GetString("Str.ProjectRunner.EditWhileRunningConfirm"),
            buttons: MessageBoxButtons.OkCancel, icon: MessageBoxIcon.Warning) == MessageBoxResult.Ok;

    public async Task<bool> EndProgramToChange(ProjectDefinition project)
    {
        if (ProgramOf([project]) is null)
            return true;
        if (!await AgreesToEnd())
            return false;
        ProgramOf([project])?.EndProject();   // it can have ended by itself meanwhile
        return true;
    }

    // Closing HexIDE does this without asking, so that nothing saved on the way asks either.
    private IDisposable LetProgramEnd()
    {
        programMayEnd = true;
        return new ActionDisposable(() => programMayEnd = false);
    }
}
