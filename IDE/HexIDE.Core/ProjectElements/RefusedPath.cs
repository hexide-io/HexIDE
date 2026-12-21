namespace HexIDE.Runtime.ProjectElements;

/// <summary>
/// A path a project's or group's file names that its load refused, because it names another computer, a device or a file
/// stream (#5920).
/// </summary>
/// <param name="Written">The path as the file wrote it, which is what a person is shown.</param>
/// <param name="Where">
/// Where it leads, joined to the file's folder by text alone, never resolved through a link (#6120). Two files that write the
/// same relative text from different folders name different places, so an answer about one is never an answer about the
/// other (#7484).
/// </param>
public sealed record RefusedPath(string Written, string Where);
