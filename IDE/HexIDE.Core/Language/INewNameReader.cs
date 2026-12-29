namespace HexIDE.Language;

/// <summary>
/// Where a name is being made up, as after VB's <c>Dim</c> (#8707). The completion list doesn't open by itself there, since nothing in it can be meant.
/// </summary>
public interface INewNameReader
{
    /// <summary>
    /// Whether the word of <paramref name="source"/> that begins at <paramref name="offset"/> is a new name. False where it's one that's looked for, and
    /// where it can still become a keyword, as <c>S</c> after <c>Private</c> can.
    /// </summary>
    bool IsNewName(string source, int offset);
}
