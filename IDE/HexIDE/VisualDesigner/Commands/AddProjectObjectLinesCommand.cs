using System.Collections.Generic;
using System.Linq;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.VisualDesigner.Commands;

internal sealed class AddProjectObjectLinesCommand(ProjectDefinition project,
    IReadOnlyList<(string Guid, string File, string Line)> lines, string description, DesignerUndoName displayName) : IDesignerCommand
{
    private readonly List<(string Guid, string Line)> added = [];

    public string Description { get; } = description;
    public DesignerUndoName DisplayName { get; } = displayName;

    public void Execute(FormEditViewModel vm)
    {
        added.Clear();
        foreach (var (guid, _, line) in lines)
        {
            // A user can reference the library in Components between Undo and Redo.
            if (project.ObjectReferences.Any(reference => reference.Names(guid)))
                continue;
            project.AddObjectLine(line);
            added.Add((guid, line));
        }
    }

    public void Undo(FormEditViewModel vm)
    {
        // The batch undoes the paste and its header lines first, so a form still naming the library uses it otherwise, as
        // one drawn from the toolbox since does. Components refuses to drop a library in use, and so does this (#6130).
        foreach (var (guid, line) in added)
            if (project.UnknownPreSectionLines.Contains((ProjectDefinition.AfterFormsHint, line))
                && !project.Forms.Any(form => form.ObjectReferences.Any(reference => reference.Names(guid))))
                project.RemoveObjectReference(guid);
    }
}
