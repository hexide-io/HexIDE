namespace HexIDE.Projects;

/// <summary>
/// A Save As would write a form or module over the file of another one of its project (#8584). It ends the save before anything
/// is written, as VB6 does with "already exists in project".
/// </summary>
/// <remarks>
/// <see cref="Exception.Message"/> is the sentence an automation caller receives; a person sees the localized warning
/// instead.
/// </remarks>
public sealed class MemberOverAnotherRefusal(string member, string file, string other)
    : OperationCanceledException($"{member} would be written over {file}, the file of {other} in the same project, so nothing was written.")
{
    /// <summary>The form or module that was to be saved, by name.</summary>
    public string Member { get; } = member;

    /// <summary>The file it would have gone over, by file name.</summary>
    public string File { get; } = file;

    /// <summary>The form or module that has that file, by name.</summary>
    public string Other { get; } = other;
}
