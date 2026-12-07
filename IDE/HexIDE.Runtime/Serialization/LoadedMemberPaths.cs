using System.Runtime.CompilerServices;

namespace HexIDE.Runtime.Serialization;

/// <summary>
/// The path a project file wrote for a member the loader read: the written text, where it resolved, and the folder it
/// was resolved from. Saving writes a rooted path back as it was written only while the member still resolves to the
/// file it was loaded from (#5896). The table belongs to the Basic provider, so Core's form, module and related-document
/// types carry no settable path for it (#5810 row 7).
/// </summary>
/// <remarks>
/// A member with no entry, whether new or not loaded by this provider, saves its path relative to the project file, as
/// a new member does. No other entry can stand in for it: the table is keyed by the member object itself, and none of
/// the three types is copied, cloned or a record.
/// </remarks>
internal static class LoadedMemberPaths
{
    private static readonly ConditionalWeakTable<object, Entry> Paths = new();

    internal static void Remember(object member, string written, string resolved, string directory) =>
        Paths.AddOrUpdate(member, new Entry(written, resolved, directory));

    internal static (string Written, string Resolved, string Directory)? Of(object member) =>
        Paths.TryGetValue(member, out var entry) ? (entry.Written, entry.Resolved, entry.Directory) : null;

    private sealed record Entry(string Written, string Resolved, string Directory);
}
