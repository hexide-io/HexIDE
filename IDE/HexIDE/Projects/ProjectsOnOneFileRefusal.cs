namespace HexIDE.Projects;

/// <summary>
/// Nothing was written: two projects of one save were to go to the same file, and the second would have replaced the first (#8945).
/// </summary>
/// <remarks>
/// <see cref="Exception.Message"/> is the sentence an automation caller receives; a person sees the localized warning
/// instead.
/// </remarks>
public sealed class ProjectsOnOneFileRefusal(string first, string second, string file)
    : OperationCanceledException($"{first} and {second} would both be written to {file}, so nothing was written.")
{
    /// <summary>One of the projects, by name.</summary>
    public string First { get; } = first;

    /// <summary>The other one, by name.</summary>
    public string Second { get; } = second;

    /// <summary>The file both would have gone to, by file name.</summary>
    public string File { get; } = file;
}
