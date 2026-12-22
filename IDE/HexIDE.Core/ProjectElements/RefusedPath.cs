namespace HexIDE.Runtime.ProjectElements;

/// <summary>
/// A path a project's or group's file names that its load refused, because it names another computer, a device or a file
/// stream (#5920).
/// </summary>
/// <param name="Written">The path as the file wrote it, which is what a person is shown.</param>
/// <param name="Where">
/// Where it leads, by text alone, never resolved through a link (#6120). A path naming another computer leads there from any
/// folder, so a project member's is kept as it is written, in this host's separators, and one answer covers every project
/// that writes it (#7618). Any other is joined to the file's folder: two files that write the same relative text from
/// different folders name different places, so an answer about one is never an answer about the other (#7484).
/// </param>
public sealed record RefusedPath(string Written, string Where);
