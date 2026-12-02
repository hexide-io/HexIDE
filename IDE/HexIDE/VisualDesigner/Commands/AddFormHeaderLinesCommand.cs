using System.Collections.Generic;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.VisualDesigner.Commands;

internal class AddFormHeaderLinesCommand(
    FormDefinition form, IReadOnlyList<string> lines, string description, DesignerUndoName displayName) : IDesignerCommand
{
    public string Description { get; } = description;
    public DesignerUndoName DisplayName { get; } = displayName;

    public void Execute(FormEditViewModel vm) => form.HeaderLines.AddRange(lines);

    public void Undo(FormEditViewModel vm)
    {
        foreach (var line in lines)
            form.HeaderLines.Remove(line);
    }
}
