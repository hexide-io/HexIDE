using System.IO;

namespace HexIDE.IDE;

/// <summary>
/// Thrown by a format's read of a project file that holds no project, or two halves of one (#8508). Nothing has been written,
/// and the file is as it was.
/// </summary>
/// <param name="path">The project file.</param>
/// <param name="mergeMarkLine">The line, counted from 1, of the first mark that git left of an unfinished merge; null where no line
/// of a project could be read at all.</param>
public sealed class UnreadableProjectFileException(string path, int? mergeMarkLine) : Exception(
    mergeMarkLine is { } line
        ? $"{Path.GetFileName(path)} can't be opened: line {line} is a mark that git leaves when a merge isn't finished."
        : $"{Path.GetFileName(path)} can't be opened: there's no line in it that belongs to a project.")
{
    public string FileName { get; } = Path.GetFileName(path);
    public int? MergeMarkLine { get; } = mergeMarkLine;
}
