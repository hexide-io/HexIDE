using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.IDE;

/// <summary>
/// How a form's file becomes the IDE's model of it. Opening a project, reloading a changed file and restoring crash-recovery
/// data all come here, and recovery has only a saved text and companion, so what is read needn't be a file on disk.
/// </summary>
public interface IFormFileReader
{
    /// <summary>A form, from its file's text and companion, which are read together: the text says how the companion divides.</summary>
    /// <returns>The form, or null when the text can't be read as one, which goes to <paramref name="problems"/>.</returns>
    FormDefinition? ReadForm(ProjectDefinition project, string text, byte[]? companion, IDeserializeErrorSink problems);

    /// <summary>Read a form with the encoding and byte-for-byte fallback status of its source read.</summary>
    FormDefinition? ReadForm(ProjectDefinition project, string text, byte[]? companion, Vb6TextEncoding encoding,
        bool byteForByte, IDeserializeErrorSink problems) => ReadForm(project, text, companion, problems);

    /// <summary>The designer half of a UserControl's or PropertyPage's file, read as <see cref="ReadForm"/> reads a form.</summary>
    FormDefinition? ReadDesignerPart(ProjectDefinition project, string text, byte[]? companion, IDeserializeErrorSink problems);

    /// <summary>Read a designer half with the encoding and byte-for-byte fallback status of its source read.</summary>
    FormDefinition? ReadDesignerPart(ProjectDefinition project, string text, byte[]? companion, Vb6TextEncoding encoding,
        bool byteForByte, IDeserializeErrorSink problems) => ReadDesignerPart(project, text, companion, problems);

    /// <summary>Reread an existing module's designer when its identity matters to the format.</summary>
    FormDefinition? ReadDesignerPart(ModuleDefinition module, string text, byte[]? companion, IDeserializeErrorSink problems) =>
        ReadDesignerPart(module.Owner, text, companion, problems);

    /// <summary>Reread an existing module's designer with the encoding and byte-for-byte fallback status of its source read.</summary>
    FormDefinition? ReadDesignerPart(ModuleDefinition module, string text, byte[]? companion, Vb6TextEncoding encoding,
        bool byteForByte, IDeserializeErrorSink problems) => ReadDesignerPart(module, text, companion, problems);

    /// <summary>The companion file that goes with this form's file, or null when a form of this kind has none.</summary>
    /// <remarks>
    /// Beside the form's file, and its alone: one that's a file of the project's, or the companion of another form in it, is neither read
    /// nor written.
    /// </remarks>
    string? CompanionPath(string path);
}
