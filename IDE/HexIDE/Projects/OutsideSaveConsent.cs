using System.Security.Cryptography;
using System.Text;
using HexIDE.Addins;

namespace HexIDE.Projects;

/// <summary>
/// The files outside a project's folder that the developer agreed its save may write (#5920), keyed by the project file and
/// the file written. A new file outside asks again, and so does the same project saved somewhere else.
/// </summary>
/// <remarks>
/// Kept in the user's profile, which <c>--user-data-dir</c> moves, and never in the project's user sidecar or its project
/// file. Those sit beside the project, and a download can carry them, so a crafted project could arrive with consent
/// already given. A No isn't kept, so the next save asks again and an edit never stops saving in silence.
/// </remarks>
public sealed class OutsideSaveConsent
{
    private readonly Lazy<ConsentStore>? store;
    private readonly HashSet<string> granted = new(StringComparer.Ordinal);

    /// <summary>Held for this process only. A <see cref="ProjectService"/> made without one, which only a test makes, has
    /// this, so no test reads or writes the profile of whoever runs it.</summary>
    internal OutsideSaveConsent() { }

    /// <summary>Held in <paramref name="store"/>, made when first asked, so a redirected profile is the one used.</summary>
    internal OutsideSaveConsent(Func<ConsentStore> store) => this.store = new Lazy<ConsentStore>(store);

    /// <summary>Held in the profile, in <c>save-outside-consent.json</c>. What the IDE gives its <see cref="ProjectService"/>.</summary>
    internal static OutsideSaveConsent InProfile() =>
        new(() => new ConsentStore(Path.Combine(UserDataPath.Directory, "save-outside-consent.json")));

    internal static string Key(string projectFile, string target)
    {
        var project = Path.GetFullPath(projectFile);
        // The target is where a write would land, and for one that leaves this computer it is a link's target as written,
        // a network path. Made full by text, expanded only where the walk keeps it local: expanding a short name in it would
        // contact that host (#6120).
        var file = HexIDE.IO.LocalPath.Comparable(target);
        if (OperatingSystem.IsWindows())
        {
            project = project.ToUpperInvariant();
            file = file.ToUpperInvariant();
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\0", "save-outside", project, file))));
    }

    internal bool Allows(string projectFile, string target)
    {
        var key = Key(projectFile, target);
        return granted.Contains(key) || store?.Value.GetDecision(key) == ConsentDecisions.Allow;
    }

    internal void Grant(string projectFile, string target)
    {
        var key = Key(projectFile, target);
        if (!granted.Add(key) && store is null)
            return;
        store?.Value.RecordWorkspace(Kind, Path.GetFullPath(projectFile), key, HexIDE.IO.LocalPath.Comparable(target));
    }

    /// <summary>
    /// The IDE's own, kept in the profile. The project service asks it, and Options lists and forgets its grants, so a
    /// grant forgotten there asks again at the next save, with no restart (#5984). A second instance over the same file
    /// would keep its own copy, allow what was forgotten, and write it back at its next grant.
    /// </summary>
    internal static OutsideSaveConsent Profile { get; } = InProfile();

    /// <summary>
    /// The grants kept in the profile, each with the project or group file it was given for and the file it may write, as
    /// the consent file holds them. A grant held for this process only isn't listed: only a test holds one.
    /// </summary>
    internal IReadOnlyList<KeptConsent> Kept() =>
        store is null
            ? []
            : store.Value.Records
                .Where(record => record.Id == Kind && record.Decision == ConsentDecisions.Allow)
                .Select(record => new KeptConsent(KeptConsentKind.Save, record.WorkspaceRoot ?? "", record.ArtifactPath ?? "",
                    [record.ManifestHash]))
                .OrderBy(kept => kept.Owner, StringComparer.OrdinalIgnoreCase)
                .ThenBy(kept => kept.Target, StringComparer.OrdinalIgnoreCase)
                .ToList();

    /// <summary>Forgets the grants <paramref name="keys"/> name, for this process and in the profile, so the next save that
    /// would write there asks again (#5984).</summary>
    internal void Forget(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            granted.Remove(key);
            store?.Value.Revoke(key);
        }
    }

    private const string Kind = "save-outside";
}
