using HexIDE.Projects;

namespace HexIDE.Runtime.ProjectElements;

/// <summary>
/// A path a project's or group's file names that its load refused, because it names another computer, a device or a file
/// stream (#5920).
/// </summary>
/// <param name="Written">The path as the file wrote it, which is what a person is shown.</param>
/// <param name="Where">
/// Where it leads, by text alone, never resolved through a link (#6120). A path naming another computer leads there from any
/// folder, so a project file's or a group file's is kept as it is written, in this host's separators, and one answer covers
/// every file that writes it (#7618, #7632). Any other is joined to the file's folder: two files that write the same
/// relative text from different folders name different places, so an answer about one is never an answer about the other
/// (#7484). <see cref="Of"/> makes it so.
/// </param>
public sealed record RefusedPath(string Written, string Where)
{
    /// <summary>
    /// The refused path <paramref name="written"/>, kept against where it leads. A path starting with two separators, in any
    /// mix, names another computer or a device from whatever folder wrote it, so it's kept as written, in this host's
    /// separators. Anything else is kept as <paramref name="joined"/>, the text the load joined to that folder. Neither is
    /// resolved (#6120): <c>..</c> and a <c>\\?\</c> or <c>\\.\</c> prefix stay as written, and each spelling is asked about
    /// separately.
    /// </summary>
    /// <param name="written">The path as the file wrote it.</param>
    /// <param name="joined">The path the load joined to the file's folder, by text alone.</param>
    public static RefusedPath Of(string written, string joined) =>
        new(written, written.Length >= 2 && written[0] is '\\' or '/' && written[1] is '\\' or '/'
            ? Vb6ProjectPaths.ToHostPath(written)
            : joined);
}
