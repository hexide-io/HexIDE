using System.Collections.Frozen;

namespace HexIDE.Runtime.ProjectElements;

/// <summary>
/// The reader of a project file's trailing <c>[HexIDE]</c> section, which <see cref="ProjectDefinition.ExtensionTail"/>
/// holds as read. The runtime's encoding records, bitness and target are read through it (#4245, #4821), and so are the
/// settings add-ins are given (#6223), so every reader finds the section the same way.
/// </summary>
internal static class HexIdeProjectSection
{
    /// <summary>The section's lines, in order. A section header is one that names it in any case.</summary>
    internal static IEnumerable<string> Lines(string? tail)
    {
        var inSection = false;
        using var reader = new StringReader(tail ?? "");
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('['))
                inSection = line.Equals("[HexIDE]", StringComparison.OrdinalIgnoreCase);
            else if (inSection)
                yield return line;
        }
    }

    /// <summary>
    /// Every key in the section with its value. A line is split at its first <c>=</c>, and both sides are trimmed, as the
    /// runtime reads its own keys. Keys compare case-insensitively, and a key written twice keeps its first value, as the
    /// runtime takes the first line it recognises. A line with no <c>=</c>, or nothing before it, is not a setting. The map
    /// is read-only, so one add-in cannot change what the next is told.
    /// </summary>
    internal static IReadOnlyDictionary<string, string> Settings(string? tail)
    {
        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in Lines(tail))
        {
            var separator = line.IndexOf('=');
            if (separator >= 0 && line[..separator].Trim() is { Length: > 0 } key)
                settings.TryAdd(key, line[(separator + 1)..].Trim());
        }
        return settings.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The project's settings as it was read when it loaded. Empty for a project not read from a .vbp, such as one an
    /// add-in contributes: only the .vbp loader sets <see cref="ProjectDefinition.ExtensionTail"/>.
    /// </summary>
    internal static IReadOnlyDictionary<string, string> Of(ProjectDefinition project) => Settings(project.ExtensionTail);
}
