using HexIDE.Addins;
using HexIDE.IO;

namespace HexIDE.Debugging;

/// <summary>What the person has said about the command a launch file starts.</summary>
internal enum AdapterCommandStanding
{
    /// <summary>They agreed to exactly this command, for this launch file.</summary>
    Agreed,

    /// <summary>They haven't agreed to any command for this launch file.</summary>
    New,

    /// <summary>They agreed to another command for this launch file.</summary>
    Changed,
}

/// <summary>
/// The command each launch file was last agreed to start (#1209). One is kept for a file, so going back to a command agreed
/// to earlier asks again too.
/// </summary>
/// <remarks>
/// Kept in the user's profile, which <c>--user-data-dir</c> moves, and never beside the launch file or the project, which a
/// download can carry with the answer already in them (#5922). What is kept is the launch file's path, the program's path and
/// a hash of the rest (<see cref="AdapterCommand.Key"/>), so an environment variable's value is never written. A No isn't
/// kept, so the next start asks again.
/// </remarks>
internal sealed class AdapterCommandConsent
{
    private const string Kind = "debug-adapter";
    private readonly Lazy<ConsentStore> store;

    internal AdapterCommandConsent(Func<ConsentStore> store) => this.store = new Lazy<ConsentStore>(store);

    /// <summary>
    /// The IDE's own, kept in the profile in <c>debug-adapter-consent.json</c>. One instance: a second over the same file
    /// would keep its own copy, and write back what the other had replaced.
    /// </summary>
    internal static AdapterCommandConsent Profile { get; } =
        new(() => new ConsentStore(Path.Combine(HexIDE.IDE.UserDataPath.Directory, "debug-adapter-consent.json")));

    public AdapterCommandStanding StandingOf(AdapterCommand command)
    {
        var kept = KeptFor(command.LaunchFile);
        return kept.Count == 0 ? AdapterCommandStanding.New
            : kept.Any(record => record.ManifestHash == command.Key && record.Decision == ConsentDecisions.Allow)
                ? AdapterCommandStanding.Agreed
                : AdapterCommandStanding.Changed;
    }

    public void Agree(AdapterCommand command)
    {
        foreach (var replaced in KeptFor(command.LaunchFile))
            store.Value.Revoke(replaced.ManifestHash);
        store.Value.RecordWorkspace(Kind, command.LaunchFile, command.Key, command.Executable);
    }

    private List<AddinConsentRecord> KeptFor(string launchFile) =>
        store.Value.Records.Where(record => record.Id == Kind && record.WorkspaceRoot is { } file
            && HostFilePath.Comparer.Equals(file, launchFile)).ToList();
}
