using System.Security.Cryptography;
using System.Text;
using HexIDE.Addins;
using HexIDE.IO;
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
/// <para>
/// It also keeps the folders on this computer, outside a project's own and its group's, where the developer agreed its program
/// may be made (<see cref="GrantOutside"/>), which <see cref="ProgramPlaces"/> asks about. One Yes there covers Make and Run.
/// </para>
/// <para>
/// And the files on another computer that a build of the project may open (<see cref="GrantRead"/>), one by one (#7806).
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

    /// <summary>
    /// The folder on another computer that <paramref name="projectFile"/>'s <paramref name="program"/> would use, or null when it
    /// uses none: the program's own folder, or, when the program's name is a link, the folder that leads to.
    /// </summary>
    internal static string? OtherComputersFolder(string projectFile, string program)
    {
        if (Path.GetDirectoryName(program) is not { } folder)
            return null;
        if (IsOtherComputers(projectFile, folder))
            return folder;
        var own = Path.GetDirectoryName(HexIDE.IO.LocalPath.FullPath(projectFile));
        var full = HexIDE.IO.LocalPath.FullPath(program);
        return HexIDE.IO.ProjectPathReach.MayRead(full, own)
            ? null
            : Path.GetDirectoryName(ConfinedPath.Landing(own ?? folder, full) ?? full) ?? folder;
    }

    /// <summary>Whether <paramref name="program"/>'s folder on another computer was agreed for making it.</summary>
    internal bool AllowsProgram(string projectFile, string program) =>
        OtherComputersFolder(projectFile, program) is not { } folder || Allows(projectFile, folder, NetworkOutputUse.Make);

    internal static string Key(string projectFile, string folder, NetworkOutputUse use) =>
        Key(projectFile, folder, use == NetworkOutputUse.Run ? RunKind : MakeKind);

    private static string Key(string projectFile, string folder, string kind)
    {
        // Both made full by text alone: expanding a short name in the folder would contact its host (#6120).
        var project = HexIDE.IO.LocalPath.FullPath(projectFile);
        var target = Path.TrimEndingDirectorySeparator(HexIDE.IO.LocalPath.FullPath(folder));
        if (OperatingSystem.IsWindows())
        {
            project = project.ToUpperInvariant();
            target = target.ToUpperInvariant();
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\0", kind, project, target))));
    }

    /// <summary>Whether <paramref name="use"/> was agreed for this project and folder. A Yes to Run allows Make too.</summary>
    internal bool Allows(string projectFile, string folder, NetworkOutputUse use) =>
        Has(Key(projectFile, folder, NetworkOutputUse.Run))
        || use == NetworkOutputUse.Make && Has(Key(projectFile, folder, NetworkOutputUse.Make));

    internal void Grant(string projectFile, string folder, NetworkOutputUse use) =>
        Grant(projectFile, folder, use == NetworkOutputUse.Run ? RunKind : MakeKind);

    private void Grant(string projectFile, string folder, string kind)
    {
        var key = Key(projectFile, folder, kind);
        if (!granted.Add(key) && store is null)
            return;
        store?.Value.RecordWorkspace(kind, HexIDE.IO.LocalPath.FullPath(projectFile), key, HexIDE.IO.LocalPath.FullPath(folder));
    }

    /// <summary>Whether <paramref name="projectFile"/>'s program may be made in <paramref name="folder"/>, a folder on this
    /// computer outside the project's own and its group's.</summary>
    internal bool AllowsOutside(string projectFile, string folder) => Has(Key(projectFile, folder, OutsideKind));

    /// <summary>Keeps a Yes to making <paramref name="projectFile"/>'s program in <paramref name="folder"/>, which is where a write
    /// there lands, so a link pointed somewhere else later asks again. It covers Make and Run: only this computer's own
    /// programs can change what is made there.</summary>
    internal void GrantOutside(string projectFile, string folder) => Grant(projectFile, folder, OutsideKind);

    /// <summary>Where <paramref name="file"/> leads, which a build of <paramref name="projectFile"/> would open: a link's target, which
    /// nothing touches, or the file itself. What the question shows and a Yes is kept for (#7806).</summary>
    internal static string Leads(string projectFile, string file)
    {
        // Off Windows, VB6 can't run and nothing opens such a path. The host would read it as a folder of its own, with one slash.
        if (!OperatingSystem.IsWindows() && file.StartsWith("//", StringComparison.Ordinal))
            return file;
        try
        {
            var full = HexIDE.IO.LocalPath.FullPath(projectFile);
            return ConfinedPath.Landing(Path.GetDirectoryName(full) ?? full, file) ?? file;
        }
        catch (ArgumentException)
        {
            return file; // text no path can be, such as one holding a NUL
        }
    }

    /// <summary>Whether a build of <paramref name="projectFile"/> may open <paramref name="file"/>, which is on another computer.</summary>
    internal bool AllowsRead(string projectFile, string file) => Has(Key(projectFile, file, ReadKind));

    /// <summary>Keeps a Yes to a build of <paramref name="projectFile"/> opening <paramref name="file"/>, given by where it leads, so
    /// a link pointed somewhere else later asks again.</summary>
    internal void GrantRead(string projectFile, string file) => Grant(projectFile, file, ReadKind);

    /// <summary>
    /// Whether <paramref name="use"/> may go ahead for the program at <paramref name="exePath"/>: it stays on this
    /// computer or the project's share, or it was agreed before, or the developer agrees now. Asked before anything touches
    /// the folder, so a No leaves it untouched. A Yes is kept in the profile. A <paramref name="make"/> given says it waits
    /// while the question is open, so automation isn't left with no answer (#7715).
    /// </summary>
    internal Task<bool> MayUseAsync(IWindowManager windows, ILocalizationService strings, ProjectDefinition project,
        string exePath, NetworkOutputUse use, MakeOutcomes.Make? make = null) =>
        project.AbsolutePath is { } projectFile
            ? MayUseAsync(windows, strings, project.Name, projectFile, exePath, use, make)
            : Task.FromResult(true);

    internal async Task<bool> MayUseAsync(IWindowManager windows, ILocalizationService strings, string projectName,
        string projectFile, string exePath, NetworkOutputUse use, MakeOutcomes.Make? make)
    {
        if (OtherComputersFolder(projectFile, exePath) is not { } folder || Allows(projectFile, folder, use))
            return true;
        var prompt = use == NetworkOutputUse.Run ? "Str.Dialog.NetworkOutput.Run" : "Str.Dialog.NetworkOutput.Make";
        make?.AskingFolder(folder);
        // Both are the project's own text, so they're cleaned: a character that reverses or hides text can't make the folder
        // read as another one, and a line break can't start a line of its own.
        if (await windows.MessageBox(string.Format(strings.GetString(prompt),
                    CodeTrust.Shown(projectName, CodeTrust.MostOfAName), CodeTrust.ShownPath(folder)),
                buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Warning,
                layout: MessageBoxLayout.SecondButtonDefault | MessageBoxLayout.SecurityPrompt) != MessageBoxResult.Yes)
            return false;
        make?.Reached(MakeOutcomes.Stage.Started);
        Grant(projectFile, folder, use);
        return true;
    }

    private bool Has(string key) => granted.Contains(key) || store?.Value.GetDecision(key) == ConsentDecisions.Allow;

    /// <summary>
    /// The IDE's own, kept in the profile. Make and Run with VB6 ask it, and Options lists and forgets its grants, so a
    /// grant forgotten there asks again at the next Make or Run, with no restart (#6486). A second instance over the same
    /// file would keep its own copy, allow what was forgotten, and write it back at its next grant.
    /// </summary>
    internal static NetworkOutputConsent Profile { get; } = InProfile();

    /// <summary>
    /// The grants kept in the profile, one for each project and folder, as the consent file holds them. A Yes to Run covers
    /// Make, so a folder with both is listed once, as Run, and forgetting it forgets both. A folder outside on this computer
    /// covers both too, so it's listed as Run. A grant held for this process only isn't listed: only a test holds one.
    /// </summary>
    internal IReadOnlyList<KeptConsent> Kept()
    {
        if (store is null)
            return [];
        // Grouped by the paths' text alone, made comparable as Key makes them: nothing here asks where a folder leads.
        string Comparable(string path) =>
            OperatingSystem.IsWindows() ? Path.TrimEndingDirectorySeparator(path).ToUpperInvariant() : Path.TrimEndingDirectorySeparator(path);
        return store.Value.Records
            .Where(record => record.Decision == ConsentDecisions.Allow && record.Id is RunKind or MakeKind or OutsideKind or ReadKind)
            .GroupBy(record => (Project: Comparable(record.WorkspaceRoot ?? ""), Folder: Comparable(record.ArtifactPath ?? ""),
                Read: record.Id == ReadKind))
            .Select(uses => new KeptConsent(
                uses.Key.Read ? KeptConsentKind.Read
                    : uses.Any(record => record.Id is RunKind or OutsideKind) ? KeptConsentKind.Run : KeptConsentKind.Make,
                uses.First().WorkspaceRoot ?? "", uses.First().ArtifactPath ?? "",
                uses.Select(record => record.ManifestHash).ToList()))
            .OrderBy(kept => kept.Owner, StringComparer.OrdinalIgnoreCase)
            .ThenBy(kept => kept.Target, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Forgets the grants <paramref name="keys"/> name, for this process and in the profile, so the next Make or
    /// Run there asks again (#6486).</summary>
    internal void Forget(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            granted.Remove(key);
            store?.Value.Revoke(key);
        }
    }

    private const string RunKind = "network-output-run";
    private const string MakeKind = "network-output-make";
    private const string OutsideKind = "outside-output";
    private const string ReadKind = "network-build-read";
}
