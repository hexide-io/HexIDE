using HexIDE.Forms.ViewModels;

namespace HexIDE.Printing;

internal sealed record PrintContext(DocumentIdentity? Module, ProjectDefinition? Project, CodeEditorViewModel? Editor,
    bool PreferProject = false)
{
    internal bool HasProject => Project is { } project && (project.Modules.Count > 0 || project.Forms.Count > 0);
    internal bool CanPrint => Module is not null || HasProject;

    internal PrintSnapshot? CaptureSelection(PrintSnapshotCapture capture)
    {
        if (Module is null || Editor is not { SelectionLength: > 0, IsRectangularSelection: false } editor
            || !Module.Equals(editor.OpenDocument))
            return null;

        try
        {
            return capture.Selection(Module, new PrintSelection(editor.SelectionStart, editor.SelectionLength));
        }
        catch (PrintSnapshotException e) when (e.Failure is PrintSnapshotFailure.EmptySelection or PrintSnapshotFailure.InvalidSelection)
        {
            return null;
        }
    }
}
