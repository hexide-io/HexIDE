namespace HexIDE.IO;

/// <summary>
/// Finds the recovery copies a writer made beside a file, listing the folder without following a link (#7215). A save
/// that pruned its copies through .NET's listing had each link in the folder asked where it leads, off Windows, and a
/// link to an automounted network path had that host contacted. A link named like a copy is not one the writer made, so
/// it is neither counted nor returned.
/// </summary>
internal static class RecoveryCopies
{
    /// <summary>
    /// The copies of <paramref name="path"/> beyond the newest <paramref name="kept"/>, newest first: the files beside it
    /// whose names are its own name, then <paramref name="marker"/>, then anything, then <paramref name="suffix"/>. Names
    /// are compared as written, ignoring case where the platform's paths do, which is how .NET matched the pattern
    /// <c>name + marker + "*" + suffix</c> for a name with no wildcard character in it. A name with one now matches only
    /// itself. Throws as <see cref="FolderEntries.List"/> does.
    /// </summary>
    internal static IEnumerable<FileInfo> Stale(string path, string marker, string suffix, int kept)
    {
        var directory = Path.GetDirectoryName(path);
        var prefix = Path.GetFileName(path) + marker;
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return FolderEntries.List(string.IsNullOrEmpty(directory) ? "." : directory)
            .Where(entry => !entry.IsDirectory && !entry.IsLink && Named(Path.GetFileName(entry.Path)))
            // Read after the listing, so only a file that isn't a link has its time read, by lstat alone.
            .Select(entry => new FileInfo(entry.Path))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Skip(kept)
            .ToList();

        bool Named(string name) =>
            name.Length >= prefix.Length + suffix.Length
            && name.StartsWith(prefix, comparison) && name.EndsWith(suffix, comparison);
    }
}
