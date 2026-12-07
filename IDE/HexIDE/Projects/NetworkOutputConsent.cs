using System.Security.Cryptography;
using System.Text;
using HexIDE.Addins;
using HexIDE.Localization;

namespace HexIDE.Projects;

/// <summary>What the developer agreed a project's program may do in a folder on another computer (#5930).</summary>
internal enum NetworkOutputUse
{
    /// <summary>Make writes the program there.</summary>
    Make,

    /// <summary>Run with VB6 makes the program there and starts it from there.</summary>
    Run,
}

/// <summary>
/// The folders on another computer where the developer agreed a project's program may be made, or made and started from
/// (#5930), keyed by the project file, the folder and the use. A project's <c>Path32</c> can name one, and a download can
/// carry that project, so Make and Run with VB6 ask before anything touches the folder.
/// </summary>
/// <remarks>
/// <para>
/// Kept in the user's profile, which <c>--user-data-dir</c> moves, and never in the project's user sidecar or its project
/// file, which a download can carry with the answer already in them (#5922). A No isn't kept, so the next Make asks again.
/// </para>
/// <para>
/// A Yes to Run covers Make, since Run makes the program first. A Yes to Make doesn't cover Run: whoever controls the folder
/// can replace the program after it's made, so starting it from there is asked about on its own.
/// </para>
/// </remarks>
public sealed class NetworkOutputConsent
{
    private readonly Lazy<ConsentStore>? store;
    private readonly HashSet<string> granted = new(StringComparer.Ordinal);

    /// <summary>Held for this process only. What a service made without one gets, which only a test makes, so no test reads
    /// or writes the profile of whoever runs it.</summary>
    internal NetworkOutputConsent() { }

    /// <summary>Held in <paramref name="store"/>, made when first asked, so a redirected profile is the one used.</summary>
    internal NetworkOutputConsent(Func<ConsentStore> store) => this.store = new Lazy<ConsentStore>(store);

    /// <summary>Held in the profile, in <c>network-output-consent.json</c>. What the IDE gives Make and Run with VB6.</summary>
    internal static NetworkOutputConsent InProfile() =>
        new(() => new ConsentStore(Path.Combine(UserDataPath.Directory, "network-output-consent.json")));

    /// <summary>
    /// Whether <paramref name="folder"/>, where <paramref name="projectFile"/>'s program would go, is outside this computer's
    /// own drives and the share the project was opened from: the folder itself, or a link on the way to it, names another
    /// computer. Judged by the walk, which touches nothing past the step that leaves, so asking contacts nobody.
    /// </summary>
    internal static bool IsOtherComputers(string projectFile, string folder) =>
        !HexIDE.IO.ProjectPathReach.MayRead(HexIDE.IO.LocalPath.FullPath(folder),
            Path.GetDirectoryName(HexIDE.IO.LocalPath.FullPath(projectFile)));

    internal static string Key(string projectFile, string folder, NetworkOutputUse use)
    {
        // Both made full by text alone: expanding a short name in the folder would contact its host (#6120).
        var project = HexIDE.IO.LocalPath.FullPath(projectFile);
        var target = Path.TrimEndingDirectorySeparator(HexIDE.IO.LocalPath.FullPath(folder));
        if (OperatingSystem.IsWindows())
        {
            project = project.ToUpperInvariant();
            target = target.ToUpperInvariant();
        }
        var kind = use == NetworkOutputUse.Run ? "network-output-run" : "network-output-make";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\0", kind, project, target))));
    }

    /// <summary>Whether <paramref name="use"/> was agreed for this project and folder. A Yes to Run allows Make too.</summary>
    internal bool Allows(string projectFile, string folder, NetworkOutputUse use) =>
        Has(Key(projectFile, folder, NetworkOutputUse.Run))
        || use == NetworkOutputUse.Make && Has(Key(projectFile, folder, NetworkOutputUse.Make));

    internal void Grant(string projectFile, string folder, NetworkOutputUse use)
    {
        var key = Key(projectFile, folder, use);
        if (!granted.Add(key) && store is null)
            return;
        store?.Value.RecordWorkspace(use == NetworkOutputUse.Run ? "network-output-run" : "network-output-make",
            HexIDE.IO.LocalPath.FullPath(projectFile), key, HexIDE.IO.LocalPath.FullPath(folder));
    }

    /// <summary>
    /// Whether <paramref name="use"/> may go ahead for the program at <paramref name="exePath"/>: its folder stays on this
    /// computer or the project's share, or it was agreed before, or the developer agrees now. Asked before anything touches
    /// the folder, so a No leaves it untouched. A Yes is kept in the profile.
    /// </summary>
    internal async Task<bool> MayUseAsync(IWindowManager windows, ILocalizationService strings, ProjectDefinition project,
        string exePath, NetworkOutputUse use)
    {
        if (project.AbsolutePath is not { } projectFile || Path.GetDirectoryName(exePath) is not { } folder
            || !IsOtherComputers(projectFile, folder) || Allows(projectFile, folder, use))
            return true;
        var prompt = use == NetworkOutputUse.Run ? "Str.Dialog.NetworkOutput.Run" : "Str.Dialog.NetworkOutput.Make";
        if (await windows.MessageBox(string.Format(strings.GetString(prompt), project.Name, folder),
                buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Warning,
                layout: MessageBoxLayout.SecondButtonDefault) != MessageBoxResult.Yes)
            return false;
        Grant(projectFile, folder, use);
        return true;
    }

    private bool Has(string key) => granted.Contains(key) || store?.Value.GetDecision(key) == ConsentDecisions.Allow;
}
