using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Language;

/// <summary>
/// Which of a module's lines its conditional compilation leaves out, for the code window and the archive view to grey.
/// It only answers a question about the text: nothing here runs the module, and the module's text is not changed.
/// </summary>
public interface IConditionalCodeReader
{
    /// <summary>
    /// The lines <paramref name="source"/>'s <c>#If</c>s leave out, less any in a block whose branch cannot be decided.
    /// None when a directive cannot be read.
    /// </summary>
    IReadOnlyList<LineRange> InactiveLines(string source, ConditionalConstants constants);

    /// <summary>
    /// As <see cref="InactiveLines(string, ConditionalConstants)"/>, stopping once <paramref name="stop"/> says the caller has
    /// given up waiting (#6180). The code window asks this one.
    /// </summary>
    /// <remarks>
    /// The answer isn't used by then, whatever it is, and throwing <see cref="OperationCanceledException"/> is the usual way out.
    /// A reader that can take long on some text should implement this: HexIDE can't stop a call itself, so one that goes on
    /// keeps a thread and a processor busy. The default ignores it.
    /// </remarks>
    IReadOnlyList<LineRange> InactiveLines(string source, ConditionalConstants constants, CancellationToken stop) =>
        InactiveLines(source, constants);

    /// <summary>The target id a project's modules start on in the code window, or null for the reader's default.</summary>
    string? DefaultTarget(ProjectDefinition project) => null;

    /// <summary>
    /// Whether the project's language server reports the lines its <c>#If</c>s leave out, so the code window greys none
    /// of its modules from this reader. False, the default, keeps the reader's greying.
    /// </summary>
    bool ServerGreys(ProjectDefinition project) => false;
}

/// <summary>What a module's <c>#If</c>s can name besides its own <c>#Const</c>s.</summary>
/// <remarks>
/// These are the VB family's inputs: Integer-valued project arguments, VBA's <c>Win64</c>, and twinBASIC's rules for a call
/// and for Null in a condition. A reader for another language may ignore any of them. This takes another shape when a second
/// family's owner is granted language editing, which already needs a change to HexIDE's grants (#6179).
/// </remarks>
/// <param name="Arguments">The project's Conditional Compilation Arguments, by name in any case.</param>
public sealed record ConditionalConstants(IReadOnlyDictionary<string, short> Arguments)
{
    /// <summary>No project arguments.</summary>
    public static readonly IReadOnlyDictionary<string, short> NoArguments = new Dictionary<string, short>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The compiler's built-in constants, or null for the ones the reader's own compiler defines. Each value is an
    /// <see cref="int"/> or a <see cref="string"/>, or null for a constant that compiler defines and the project does not record.
    /// </summary>
    public IReadOnlyDictionary<string, object?>? BuiltIns { get; init; }

    /// <summary>The selected target id, or null for the reader's own compiler. Explicit <see cref="BuiltIns"/> take precedence.</summary>
    public string? Target { get; init; }

    /// <summary>The IDE's setting for a target whose <c>Win64</c> it decides.</summary>
    public bool Win64OnlySetOnWindows { get; init; }

    /// <summary>A function call in an <c>#If</c> reads as 0, whatever it names, rather than being called.</summary>
    public bool CallsReadZero { get; init; }

    /// <summary>A condition that comes to Null leaves its branches undetermined, so nothing is greyed on a guess.</summary>
    public bool NullIsUndetermined { get; init; }
}
