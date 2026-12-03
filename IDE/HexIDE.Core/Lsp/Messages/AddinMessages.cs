using System.Text.Json.Serialization;

namespace HexIDE.Lsp.Messages;

public record Position(
    [property: JsonPropertyName("line")] int Line,
    [property: JsonPropertyName("character")] int Character);

public record Range(
    [property: JsonPropertyName("start")] Position Start,
    [property: JsonPropertyName("end")] Position End);

/// <summary>A location inside a resource, such as a line inside a text file.</summary>
public record Location(
    [property: JsonPropertyName("uri")]   string Uri,
    [property: JsonPropertyName("range")] Range Range);

/// <summary>A text edit applicable to a document.</summary>
public record TextEdit(
    [property: JsonPropertyName("range")]   Range Range,
    [property: JsonPropertyName("newText")] string NewText);

/// <summary>
/// A workspace edit represents changes to many resources managed in the workspace.
/// The <c>Changes</c> dictionary maps document URIs to arrays of TextEdits.
/// </summary>
public record WorkspaceEdit(
    [property: JsonPropertyName("changes")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, TextEdit[]>? Changes = null,
    [property: JsonPropertyName("documentChanges")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TextDocumentEdit[]? DocumentChanges = null);

/// <summary>A text document edit, or an unsupported resource operation identified by Kind.</summary>
public record TextDocumentEdit(
    [property: JsonPropertyName("textDocument")] OptionalVersionedTextDocumentIdentifier? TextDocument = null,
    [property: JsonPropertyName("edits")] TextEdit[]? Edits = null,
    [property: JsonPropertyName("kind")] string? Kind = null,
    [property: JsonPropertyName("uri")] string? Uri = null,
    [property: JsonPropertyName("oldUri")] string? OldUri = null);

public record OptionalVersionedTextDocumentIdentifier(
    [property: JsonPropertyName("uri")] string Uri,
    [property: JsonPropertyName("version")] int? Version);

public record ApplyWorkspaceEditResult(
    [property: JsonPropertyName("applied")] bool Applied,
    [property: JsonPropertyName("failureReason")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FailureReason = null);

/// <summary>
/// What a symbol is, as the protocol numbers it.
/// </summary>
/// <remarks>
/// <b>All twenty-six, not the five VB6 happens to produce.</b> This is deserialized from whatever a server
/// sends, and a value with no member is not a compile error — it lands in the enum as an undefined number
/// and every <c>switch</c> falls to its default arm. So a partial enum does not fail loudly on an
/// unexpected kind, it silently relabels it: a <c>Module</c> arriving as <c>2</c> was rendered as a method.
/// The names are the protocol's, including the ones no VB6 server will ever send.
/// </remarks>
public enum SymbolKind
{
    File = 1,
    Module = 2,
    Namespace = 3,
    Package = 4,
    Class = 5,
    Method = 6,
    Property = 7,
    Field = 8,
    Constructor = 9,
    Enum = 10,
    Interface = 11,
    Function = 12,
    Variable = 13,
    Constant = 14,
    String = 15,
    Number = 16,
    Boolean = 17,
    Array = 18,
    Object = 19,
    Key = 20,
    Null = 21,
    EnumMember = 22,
    Struct = 23,
    Event = 24,
    Operator = 25,
    TypeParameter = 26,
}

/// <summary>
/// One symbol in a document's structure, with the symbols nested inside it.
/// </summary>
/// <remarks>
/// <b><c>Children</c> is the half of this the protocol is actually built around.</b>
/// <c>textDocument/documentSymbol</c> answers with a <em>tree</em> — a class holding its methods, a module
/// holding its procedures — and a client modelling only the top level receives that tree and keeps its
/// root. Against a server that reports one module symbol containing every procedure, dropping children is
/// the difference between a full outline and a list of one.
///
/// <para>
/// <b><c>Range</c> and <c>SelectionRange</c> are non-nullable, and that is a guarantee the reader makes
/// rather than one the wire gives.</b> The protocol's other legal answer to this request,
/// <c>SymbolInformation[]</c>, carries a <c>location</c> and no ranges at all — so a client that
/// deserializes straight into this shape gets nulls in fields nothing checks.
/// <c>VBLspClient.RequestDocumentSymbolsAsync</c> normalises both answers before anything sees them, which
/// is what lets every consumer here treat a symbol as a plain value. An add-in's declaration reader answers in this shape
/// too, and the IDE copies its answer, dropping a symbol with no name or a missing range, before anything sees it (#6179).
/// </para>
/// </remarks>
public record DocumentSymbol(
    [property: JsonPropertyName("name")]           string Name,
    [property: JsonPropertyName("kind")]           SymbolKind Kind,
    [property: JsonPropertyName("range")]          Range Range,
    [property: JsonPropertyName("selectionRange")] Range SelectionRange,
    [property: JsonPropertyName("detail")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Detail = null,
    [property: JsonPropertyName("children")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DocumentSymbol[]? Children = null)
{
    /// <summary>
    /// This symbol and every symbol beneath it, depth first.
    /// </summary>
    /// <remarks>
    /// Offered rather than flattening at the seam: the procedure list needs a flat list while the outline
    /// keeps the tree, and only one of those can be reconstructed from the other.
    ///
    /// <para>
    /// The depth cap guards the walk, not the wire. Measured: a reply is bounded first by
    /// <c>System.Text.Json</c>'s own <c>MaxDepth</c> of 64 while it is parsed, and a symbol level costs two
    /// JSON levels, so nothing deeper than ~31 symbols ever reaches this. What the cap is actually for is
    /// a tree built in memory — by a test, or by a future caller — where an unbounded walk is a stack
    /// overflow rather than an exception: unrecoverable, and attributable to nothing.
    /// </para>
    /// </remarks>
    public IEnumerable<DocumentSymbol> Flatten(int maxDepth = 64)
    {
        yield return this;
        if (maxDepth <= 0 || Children is null) yield break;
        foreach (var child in Children)
            foreach (var descendant in child.Flatten(maxDepth - 1))
                yield return descendant;
    }
}

public enum DiagnosticSeverity
{
    Error = 1,
    Warning = 2,
    Information = 3,
    Hint = 4
}

/// <summary>
/// One problem a server reports about a document.
/// </summary>
/// <remarks>
/// <b><c>Code</c> is a <c>JsonElement?</c> because the protocol defines it as <c>integer | string</c></b>,
/// which is the same reason every server capability here is one: modelling one of the two arms makes a
/// conformant server throw on the way in, and this type is deserialized straight from a
/// <c>publishDiagnostics</c> notification where a throw is swallowed. Read it through
/// <see cref="CodeText"/> rather than by inspecting the element at each use.
///
/// <para>
/// Tags 1 and 2 and well-formed related locations are retained on both inbound paths (#453).
/// Tags style editor text and list messages; related locations are clickable in diagnostic tips.
/// Opaque <c>data</c> is retained unchanged for the server's code-action tokens.
/// </para>
/// </remarks>
public record Diagnostic(
    [property: JsonPropertyName("range")] Range Range,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("severity")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DiagnosticSeverity? Severity = null,
    [property: JsonPropertyName("source")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Source = null,
    [property: JsonPropertyName("code")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] System.Text.Json.JsonElement? Code = null,
    [property: JsonPropertyName("codeDescription")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CodeDescription? CodeDescription = null,
    [property: JsonPropertyName("tags")]
    [property: JsonConverter(typeof(DiagnosticTagsConverter))]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[]? Tags = null,
    [property: JsonPropertyName("relatedInformation")]
    [property: JsonConverter(typeof(DiagnosticRelatedInformationConverter))]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DiagnosticRelatedInformation[]? RelatedInformation = null,
    [property: JsonPropertyName("data")]
    [property: JsonConverter(typeof(DiagnosticDataConverter))]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] System.Text.Json.JsonElement? Data = null)
{
    /// <summary>
    /// The code as text — <c>F401</c>, <c>MD012</c>, <c>VBC00001</c> — or null when the server sent none.
    /// </summary>
    /// <remarks>
    /// A number is rendered as the digits it arrived as, so a server using integer codes is as usable as
    /// one using strings. Anything else a server puts here — an object, an array — reads as no code rather
    /// than as text nobody can act on.
    /// </remarks>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? CodeText => Code switch
    {
        { ValueKind: System.Text.Json.JsonValueKind.String } text => text.GetString(),
        { ValueKind: System.Text.Json.JsonValueKind.Number } number => number.ToString(),
        _ => null,
    };
}

/// <summary>Where a diagnostic's code is documented.</summary>
public record CodeDescription(
    [property: JsonPropertyName("href")] string? Href = null);

public record DiagnosticRelatedInformation(
    [property: JsonPropertyName("location")] Location Location,
    [property: JsonPropertyName("message")] string Message);
