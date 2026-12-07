using HexIDE.Forms.ViewModels;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// The write gate a test gives a carried file's editor that it builds itself. The IDE's editor service sets the real one,
/// <c>ProjectService.MayWriteCarriedFile</c>, and an editor with none writes nothing (#6015). So a test that saves through
/// an editor it built says by name what it relies on.
/// </summary>
internal static class CarriedFileWriteGates
{
    /// <summary>Lets every write through and judges nothing. For a test about the editor, not about where a file may go.</summary>
    public static Func<RelatedDocumentDefinition, string, Task<bool>> AllowsEveryWrite { get; } = (_, _) => Task.FromResult(true);

    /// <summary>Gives <paramref name="editor"/> <see cref="AllowsEveryWrite"/>, and returns it.</summary>
    public static RelatedDocumentEditorViewModel WritingAnywhere(this RelatedDocumentEditorViewModel editor)
    {
        editor.WriteGate = AllowsEveryWrite;
        return editor;
    }
}
