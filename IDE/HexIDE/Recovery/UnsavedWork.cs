namespace HexIDE.Recovery;

/// <summary>
/// One loaded project's unsaved work for crash recovery: rendered saves and pending project-file text (hexide-io/HexIDE#499).
/// </summary>
/// <param name="Name">The project's name.</param>
/// <param name="Path">The project file's path, or null for a project that has never been saved.</param>
/// <param name="ProjectFileHash">
/// The hash of the project file as this run last read or wrote it, which is what a moved project is matched by when
/// nothing is left at <paramref name="Path"/>. Null when the project has no file.
/// </param>
/// <param name="Encoding">The project file's code page, which a restore writes it in, as a save would.</param>
/// <param name="ProjectFile">The project file's text, when a save would change it; otherwise null.</param>
/// <param name="Documents">Every form and module the project holds, unsaved or not, so a never-saved project can be rebuilt whole.</param>
/// <param name="RenderedAt">
/// Where <paramref name="ProjectFile"/>'s text was rendered: <paramref name="Path"/>, or for a project with no file, a
/// private folder of its own. The text names each member relative to it, so a restore puts the files back there.
/// </param>
/// <param name="Scratch">
/// The project is in a scratch folder the IDE made, as <c>--newproject</c>'s is. Nobody opens a project from there, so
/// its work is offered at start, as a never-saved project's is.
/// </param>
/// <param name="ProjectFileEdit">The project-file tab's pending text, kept separately from rendered settings.</param>
/// <param name="ListedBy">
/// The full path of the group file that listed the project, whose folder a save of the project file is judged against
/// (#6030). Null when no group file did, and in a backup an older build wrote.
/// </param>
/// <param name="CarriedFiles">
/// The unsaved text of each file the project carries, such as a README, that has any (#8296). Null in a backup an older
/// build wrote.
/// </param>
/// <param name="ProjectFileEditBase">
/// The hash of the project file's version that <paramref name="ProjectFileEdit"/> was typed over, which a save of it compares the
/// file with (#8868). Null when there's no such text, and in a backup an older build wrote.
/// </param>
/// <param name="Startup">
/// What the project starts with (#8864): a form's name, as <paramref name="Documents"/> has it, or <c>Sub Main</c> where somebody
/// chose that. Null when nobody chose anything, and in a backup an older build wrote.
/// </param>
public sealed record UnsavedProject(
    string Name,
    string? Path,
    string? ProjectFileHash,
    Vb6TextEncoding Encoding,
    UnsavedFile? ProjectFile,
    IReadOnlyList<UnsavedDocument> Documents,
    string RenderedAt = "",
    bool Scratch = false,
    UnsavedFile? ProjectFileEdit = null,
    string? ListedBy = null,
    IReadOnlyList<UnsavedText>? CarriedFiles = null,
    string? ProjectFileEditBase = null,
    string? Startup = null);

/// <summary>The text of a carried file's editor, which is the only place its unsaved typing is (#8296).</summary>
/// <param name="Path">The file it was read from, which is how a restore finds the carried file again.</param>
/// <param name="Content">The editor's text, under the file's name.</param>
/// <param name="DiskHash">
/// The hash of the file as the editor last read it, wrote it or kept over it, so a restore can say when it has changed since.
/// </param>
public sealed record UnsavedText(string Path, UnsavedFile Content, string? DiskHash);

/// <summary>A form or module in an <see cref="UnsavedProject"/>.</summary>
/// <param name="Name">Its name within the project, which a restore gives it again.</param>
/// <param name="Kind"><c>Form</c>, or the <see cref="ModuleKind"/> of a module.</param>
/// <param name="Path">Its file, which is how a restore finds it again, or null when it has none yet.</param>
/// <param name="Encoding">The code page a save writes it in.</param>
/// <param name="Content">What a save would write, or null when it has nothing unsaved.</param>
/// <param name="DiskHash">
/// The hash of its file as this run last read or wrote it, so a restore can say when the file has changed since.
/// Null when it has no file.
/// </param>
/// <param name="ReadByteForByte">Whether the source read fell back to byte for byte, or null when unknown.</param>
/// <param name="Marked">
/// Whether its code was to keep a download mark when the backup was taken (#7619), so a restore that puts the code back
/// from <paramref name="Content"/> treats it as downloaded until it is allowed to run. Null when the backup doesn't say, as
/// one an older build wrote doesn't, and when whoever built this record didn't name it: code put back with no file of its
/// own is then taken as marked, and code with a file goes by that file's own mark.
/// </param>
/// <param name="CompanionDiskBaseline">The companion as this run last read or wrote it, or null when unknown.</param>
/// <param name="ListedAs">
/// The file its project on disk still lists for it, when it has been saved as another one since (#8688). Null otherwise, and in a
/// backup an older build wrote.
/// </param>
public sealed record UnsavedDocument(
    string Name, string Kind, string? Path, Vb6TextEncoding Encoding, UnsavedFile? Content, string? DiskHash = null,
    bool? ReadByteForByte = null, bool? Marked = null, CompanionBaseline? CompanionDiskBaseline = null, string? ListedAs = null);

/// <summary>
/// A form or module whose file a restore has read and not used yet (#8688).
/// </summary>
/// <param name="Name">The name it will have.</param>
/// <param name="Put">
/// Puts it into the project, or into the member it was read for, without waiting for anything, and answers with that member. Null
/// when the project refuses it.
/// </param>
public sealed record ReadMember(string Name, Func<object?> Put);

/// <summary>A designer's companion on disk. Its name is kept even when the backup clears the companion.</summary>
public sealed record CompanionBaseline(string FileName, string Hash);

/// <summary>
/// A file as a save would write it: its text under the file name it would have, and its binary companion when it has
/// one. A form's text cites its companion by that name.
/// </summary>
public sealed record UnsavedFile(string FileName, string Text, string? CompanionFileName = null, byte[]? Companion = null);
