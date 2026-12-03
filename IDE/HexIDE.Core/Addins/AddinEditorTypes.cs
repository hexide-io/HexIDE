namespace HexIDE.Addins;

public enum AddinDocumentKind { Form, Module, UserControl, Other }

public enum AddinDiagnosticSeverity { Error = 1, Warning = 2, Information = 3, Hint = 4 }

/// <param name="Content">
/// The document's whole file, as its code window holds it: a form's <c>VERSION</c> line and designer block, a
/// class's header and the <c>Attribute</c> lines that open the code come first, then the code. It is the text
/// every position on this surface counts in, so line N of it is line N to <see cref="AddinSelection"/>,
/// <see cref="AddinTextEdit"/>, <see cref="AddinDiagnostic"/> and <c>NavigateTo</c>. The header is the IDE's to
/// change: <c>TrySetContent</c> takes this text back with the header unchanged, or the code alone, and refuses a
/// header that differs. A member's <c>Attribute</c> lines, the run under its declaration, are the IDE's too:
/// <c>TryApplyEdits</c> refuses edits to them and sets of edits that add, extend or orphan a described run.
/// An empty range edit deleting a declaration's text also removes its Attribute run.
/// <c>TrySetContent</c> refuses a replacement that changes, adds or drops them, other than by moving or renaming them with their member or deleting them with its declaration,
/// and names the member (hexide-io/HexIDE#273 task 4.5b). Before hexide-io/HexIDE#273 this was the code alone,
/// starting at the form's <c>Attribute</c> lines or after the class's header. New forms hold their header from
/// creation, before their first save (#885).
/// </param>
/// <param name="Project">
/// The project holding this document, by name. Its existing positional signature is part of the SDK contract.
/// </param>
public record AddinDocument(string FileName, string FilePath, string Content, AddinDocumentKind Kind,
    string? Project = null);

/// <param name="Project">
/// The project holding this document, by name. Its existing positional signature is part of the SDK contract.
/// </param>
/// <remarks>
/// Positions are 1-based, and lines count from the top of the file with its header included (a form's designer
/// block, a class's header and its Attribute lines), as the code window numbers them.
/// </remarks>
public record AddinSelection(
    string FileName,
    string SelectedText,
    int StartLine, int StartColumn,
    int EndLine, int EndColumn,
    string? Project = null);

/// <summary>
/// A text replacement. All positions are 1-based, and lines count from the top of the file with its header
/// included, as the code window numbers them.
/// </summary>
public record AddinTextEdit(
    int StartLine, int StartColumn,
    int EndLine, int EndColumn,
    string NewText);

/// <param name="Project">
/// The project holding this document, by name. Its existing positional signature is part of the SDK contract.
/// </param>
public record AddinFileInfo(string FileName, string FilePath, AddinDocumentKind Kind, string? Project = null);

/// <summary>
/// What a call that changes a document, or moves to a place in one, came to: built by the IDE, read by add-ins.
/// </summary>
/// <param name="Succeeded">True when the call did what it asked.</param>
/// <param name="Reason">
/// Why it did not, in words a person or a model can act on, and null when it succeeded. Written in English
/// whatever language the IDE shows, as automation replies are, because an add-in may pass it to a model or log
/// it as well as show it.
/// </param>
/// <param name="HeaderKept">
/// True when a replacement carried none of the document's header, or only part of it, so the document's own
/// header was put in front of it. False for every other call.
/// </param>
/// <remarks>
/// Extend SDK records with init-only properties: positional additions replace the constructor and
/// <c>Deconstruct</c>, breaking compiled add-ins (#4566, #4567).
/// </remarks>
public record AddinEditResult(bool Succeeded, string? Reason = null, bool HeaderKept = false)
{
    /// <summary>
    /// The refusal a host gives when it implements only the members that answer true or false, and so cannot
    /// say why.
    /// </summary>
    public static AddinEditResult WithoutReason { get; } =
        new(false, "Refused. This host answers only whether a call succeeded, so it gives no reason.");
}

/// <summary>
/// The diagnostics held for one document, or why the name given did not find one document: built by the IDE,
/// read by add-ins.
/// </summary>
/// <param name="Diagnostics">
/// The document's diagnostics, which may be none. Always empty when the call was refused.
/// </param>
/// <param name="Reason">
/// Why the name did not find one document, in words a person or a model can act on, and null when it did. Written
/// in English whatever language the IDE shows, as <see cref="AddinEditResult.Reason"/> is.
/// </param>
/// <remarks>
/// An empty list with no reason is a document the IDE holds no diagnostics for. That is the distinction this
/// record exists to make: the list alone cannot tell a clean file from a name that found nothing.
/// Extend this record with init-only properties to preserve its constructor and <c>Deconstruct</c>.
/// </remarks>
public record AddinDiagnosticsResult(IReadOnlyList<AddinDiagnostic> Diagnostics, string? Reason = null)
{
    /// <summary>True when the name did not find one document, which <see cref="Reason"/> then explains.</summary>
    public bool Refused => Reason is not null;
}

/// <param name="StartupObject">
/// What the project starts at, as the .vbp's <c>Startup</c> says it: <c>"Sub Main"</c>, a form's name, or null for
/// neither. Its existing positional signature is part of the SDK contract.
/// </param>
public record AddinProjectInfo(string ProjectName, string ProjectPath, IReadOnlyList<AddinFileInfo> Files,
    string? StartupObject = null)
{
    /// <summary>
    /// The project file's <c>[HexIDE]</c> section as it was read when the project loaded: each key with its value, such as
    /// <c>Targets</c> and <c>RDCore</c>. Empty for a project not read from a .vbp, such as one an add-in contributes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The values are the project file's text, and untrusted.</b> Anyone who wrote the file chose them. HexIDE passes
    /// them on as they are, and doesn't act on them by way of this property. An add-in that does acts on its own judgement.
    /// </para>
    /// <para>
    /// Each line is split at its first <c>=</c>, and the key and value are trimmed. Keys compare case-insensitively.
    /// A key written more than once keeps its first value, and a line with no <c>=</c> is left out. Settings changed
    /// since the project loaded show only once it is opened again. The map is read-only.
    /// </para>
    /// </remarks>
    public IReadOnlyDictionary<string, string> HexIdeSection { get; init; } = EmptySection;

    private static readonly IReadOnlyDictionary<string, string> EmptySection =
        System.Collections.Frozen.FrozenDictionary<string, string>.Empty;
}

/// <remarks>
/// <c>Code</c> identifies the rule that fired, and <c>Source</c> the server that reported it (#426).
/// Preserve the existing positional signature; extend this record with init-only properties.
/// <para>
/// <c>Line</c> and <c>Column</c> are 1-based, and the line counts from the top of the file with its header
/// included, as the code window numbers it.
/// </para>
/// </remarks>
public record AddinDiagnostic(
    string FileName,
    int Line, int Column,
    string Message,
    AddinDiagnosticSeverity Severity,
    string? Code = null,
    string? Source = null,
    string? Project = null);

/// <summary>A document's whole file, or why it could not be read. Built by the IDE, read by add-ins.</summary>
/// <param name="Document">The document read, or null when refused.</param>
/// <param name="Reason">Why it could not be read, in English as <see cref="AddinEditResult.Reason"/> is.</param>
public record AddinDocumentResult(AddinDocument? Document, string? Reason = null);
