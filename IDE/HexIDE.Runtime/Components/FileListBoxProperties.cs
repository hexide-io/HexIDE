namespace HexIDE.Runtime.Components;

internal static class FileListBoxProperties
{
    // The FileListBox's filters and pattern as shown in VB6 SP6's Properties window (#164).
    internal static readonly PropertyClass<bool> ArchiveProperty = new("Archive", "Whether files with the Archive attribute are listed.", PropertyCategory.Behavior, true);
    internal static readonly PropertyClass<bool> HiddenProperty = new("Hidden", "Whether hidden files are listed.", PropertyCategory.Behavior, false);
    internal static readonly PropertyClass<bool> NormalProperty = new("Normal", "Whether files with the Normal attribute are listed.", PropertyCategory.Behavior, true);
    internal static readonly PropertyClass<string> PatternProperty = new("Pattern", "The file name patterns used to filter the list.", PropertyCategory.Behavior, "*.*");
    internal static readonly PropertyClass<bool> ReadOnlyProperty = new("ReadOnly", "Whether read-only files are listed.", PropertyCategory.Behavior, true);
    internal static readonly PropertyClass<bool> SystemProperty = new("System", "Whether system files are listed.", PropertyCategory.Behavior, false);
}
