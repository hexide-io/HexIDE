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
        store?.Value.RecordWorkspace("save-outside", Path.GetFullPath(projectFile), key, HexIDE.IO.LocalPath.Comparable(target));
    }
}
