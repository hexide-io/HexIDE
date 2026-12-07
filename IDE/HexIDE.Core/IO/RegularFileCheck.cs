namespace HexIDE.IO;

/// <summary>
/// <see cref="RegularFile.IsKnownIrregular"/> for the Basic provider, which reaches Core only through its public surface
/// (#5810 row 8). <see cref="RegularFile"/> itself stays internal: its native calls are a <c>LibraryImport</c> partial,
/// and a public class would bring the generated half under Core's add-in API baseline. This class holds no state.
/// </summary>
public static class RegularFileCheck
{
    /// <summary>
    /// Whether <paramref name="path"/> is known to be something other than a regular file, such as a Unix device or pipe
    /// (#5964), so it must not be opened. Unknown, and on Windows, answers false.
    /// </summary>
    public static bool IsKnownIrregular(string path) => RegularFile.IsKnownIrregular(path);
}
