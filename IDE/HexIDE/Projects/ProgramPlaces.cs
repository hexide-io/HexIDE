using HexIDE.Forms.ViewModels;
using HexIDE.IO;
using HexIDE.Localization;

namespace HexIDE.Projects;

/// <summary>Where a program would be written, against the folders its project may write to without asking.</summary>
internal enum ProgramPlace
{
    /// <summary>In the project's own folder, or in its group's. Of a folder too broad to be one project's, such as a drive's root
    /// or the person's home folder, only what is directly in it.</summary>
    Inside,

    /// <summary>Somewhere else on this computer, or on the share the project was opened from.</summary>
    Outside,

    /// <summary>On another computer, or somewhere that can't be followed. <see cref="NetworkOutputConsent"/> asks about it.</summary>
    OtherComputer,
}

/// <summary>
/// Asks before a program is made at a path no save dialog showed: Make Project Group with its default options, and a toolchain
/// that builds in place, such as VB6's, make it where the project file's <c>Path32</c> and <c>ExeName32</c> say.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two things are asked about, in one question:</b> a program written outside its project's folder and its group's, and a file
/// already there that HexIDE didn't make there itself. A group is asked about once, before its first build. A Yes to a folder
/// outside is kept in the profile (<see cref="NetworkOutputConsent.GrantOutside"/>); a Yes to replacing a file is for that
/// file as it was, and isn't kept. A program on another computer gets its own question instead (#5930), never both.
/// </para>
/// <para>
/// <b>Every path is judged as a file, by the walk, before anything asks whether it's there.</b> The program's own name can be a
/// link, and asking about a link to another computer contacts it. The places are judged again as each program is about to be
/// written, since a folder can become a link in between.
/// </para>
/// </remarks>
internal sealed class ProgramPlaces(NetworkOutputConsent consent, IWindowManager windows, ILocalizationService strings,
    IProjectManager projects)
{
    /// <summary>A program about to be made with no save dialog, and every file that writes: the program first, then what its
    /// maker writes beside it. The project's own file is held here because a make points the project at a copy meanwhile.</summary>
    /// <param name="IsHexIdes">Whether a file already there is the one this make last wrote there, which is replaced unasked.</param>
    internal sealed record Program(string ProjectName, string ProjectFile, IReadOnlyList<string> Files, Func<string, bool> IsHexIdes);

    /// <summary>What <see cref="MayWriteAsync"/> was answered.</summary>
    internal enum Answer { Yes, No, NoToOtherComputer }

    // A file as it was when it was agreed to: where a write lands, and what is there. Its length and time stand for its bytes,
    // which can be many gigabytes when a project names a file of the person's.
    private readonly record struct Seen(ProgramPlace Place, string Lands, long? Length, DateTime? Written);

    /// <summary>The files agreed to so far in one make or group make, each as it was then.</summary>
    internal sealed class Agreed
    {
        private readonly Dictionary<string, object> files = new(HostFilePath.Comparer);

        internal void Add(string file, object seen) => files[file] = seen;
        internal bool Holds(string file, object seen) => files.TryGetValue(file, out var then) && then.Equals(seen);
    }

    /// <summary>Whether a file is there; for tests, which record what is asked.</summary>
    internal Func<string, bool> FileExists { get; init; } = File.Exists;

    /// <summary>The person's home folder; a test has its own.</summary>
    internal string Home { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>
    /// Where a write to <paramref name="file"/> lands, and whether that is inside the folder of <paramref name="projectFile"/>
    /// or of the open group. Judged by the walk, which touches nothing past a step that leaves this computer.
    /// </summary>
    internal (ProgramPlace Place, string Lands) Judge(string projectFile, string file)
    {
        // By text alone until the walk has kept the path here: a short name expanded through a link contacts its host (#6120).
        var full = LocalPath.FullPath(file);
        var own = Path.GetDirectoryName(LocalPath.FullPath(projectFile)) ?? full;
        if (!ProjectPathReach.MayRead(full, own) || Landed(full, own) is not { } lands)
            return (ProgramPlace.OtherComputer, ConfinedPath.Landing(own, full) ?? full);
        return Holds(own, lands)
               || projects.CurrentGroup?.AbsolutePath is { } group
                  && Path.GetDirectoryName(LocalPath.FullPath(group)) is { } shared && Holds(shared, lands)
            ? (ProgramPlace.Inside, lands)
            : (ProgramPlace.Outside, lands);
    }

    // Whether a file that lands at lands is folder's own. A project or group file can sit in a drive's root or the person's home
    // folder, and most of what is below that isn't the project's, so only what is directly in it counts.
    private bool Holds(string folder, string lands) =>
        Landed(folder, folder) is { } own
        && (HostFilePath.Comparer.Equals(Trimmed(Path.GetDirectoryName(lands) ?? lands), Trimmed(own))
            || !IsBroad(own) && ConfinedPath.IsWithin(folder, lands));

    // A drive's or a share's root, or the home folder or one that holds it.
    private bool IsBroad(string folder) =>
        Path.GetDirectoryName(Trimmed(folder)) is null || Home.Length > 0 && ConfinedPath.IsWithin(folder, Home);

    private static string Trimmed(string folder) => Path.TrimEndingDirectorySeparator(folder);

    // Where a path lands with each link on the way followed, when that stays on this computer or on the share folder is on. Its
    // short names are expanded only once the walk has kept it there.
    private static string? Landed(string path, string folder) =>
        ConfinedPath.Resolve(LocalPath.FullPath(path), LocalPath.ShareOf(LocalPath.FullPath(folder))) is { Stays: true } walked
            ? Path.GetFullPath(walked.Path) : null;

    /// <summary>
    /// Whether <paramref name="programs"/> may be written: each stays inside its folders and replaces nothing of the person's,
    /// or was agreed to before, or the person agrees now. A <paramref name="make"/> given says it waits while a question is open.
    /// </summary>
    internal async Task<Answer> MayWriteAsync(IReadOnlyList<Program> programs, Agreed agreed, MakeOutcomes.Make? make)
    {
        // Another computer first, one folder at a time: nothing below may ask what is there until its use is agreed.
        foreach (var program in programs)
            foreach (var file in program.Files)
                if (!await consent.MayUseAsync(windows, strings, program.ProjectName, program.ProjectFile, file, NetworkOutputUse.Make, make))
                    return Answer.NoToOtherComputer;

        var all = new List<(string File, Seen Seen)>();
        var outside = new List<(string ProjectFile, string Folder, string Lands)>();
        var replaced = new List<(string Path, bool Outside)>();
        foreach (var program in programs)
        {
            foreach (var file in program.Files)
            {
                var seen = See(program.ProjectFile, file);
                all.Add((file, seen));
                var folder = Path.GetDirectoryName(seen.Lands) ?? seen.Lands;
                if (seen.Place == ProgramPlace.Outside && !consent.AllowsOutside(program.ProjectFile, folder)
                    && !outside.Any(asked => asked.ProjectFile == program.ProjectFile && HostFilePath.Comparer.Equals(asked.Folder, folder)))
                    outside.Add((program.ProjectFile, folder, seen.Lands));
                // Off the UI thread: the runner a make copies is tens of megabytes, and each is read whole to know it.
                if (seen.Length is not null && !agreed.Holds(file, seen) && !await Task.Run(() => program.IsHexIdes(file)))
                    replaced.Add((seen.Lands, seen.Place != ProgramPlace.Inside));
            }
        }

        if ((outside.Count > 0 || replaced.Count > 0)
            && !await AskAsync([.. outside.Select(place => place.Lands)], [.. replaced.Select(file => file.Path)],
                security: outside.Count > 0 || replaced.Any(file => file.Outside), make))
            return Answer.No;
        foreach (var (projectFile, folder, _) in outside)
            consent.GrantOutside(projectFile, folder);
        foreach (var (file, seen) in all)
            agreed.Add(file, seen);
        return Answer.Yes;
    }

    /// <summary>
    /// The first of <paramref name="program"/>'s files that isn't as it was agreed, or null: it would land somewhere else now, or
    /// what is there has come, gone or changed. Asked right before a write, and asks the person nothing.
    /// </summary>
    internal string? ChangedSince(Agreed agreed, Program program) =>
        program.Files.FirstOrDefault(file => !agreed.Holds(file, See(program.ProjectFile, file)));

    /// <summary>
    /// Asks whether to write programs to <paramref name="outside"/> and to replace <paramref name="replaced"/>, both full paths of
    /// where each lands. No is the default. It is a security prompt, which only a person answers, when anything lands outside.
    /// </summary>
    internal async Task<bool> AskAsync(IReadOnlyList<string> outside, IReadOnlyList<string> replaced, bool security, MakeOutcomes.Make? make)
    {
        if (security)
            make?.AskingPlaces([.. outside.Concat(replaced).Distinct(HostFilePath.Comparer)]);
        else
            make?.Asking(string.Join(", ", replaced));
        var yes = await windows.ShowDialog(new ProgramPlacesViewModel(outside, replaced, security, strings));
        if (yes)
            make?.Reached(MakeOutcomes.Stage.Started);
        return yes;
    }

    // Nothing asks what is at a path the walk says is another computer's, unless its use was agreed.
    private Seen See(string projectFile, string file)
    {
        var (place, lands) = Judge(projectFile, file);
        if (place == ProgramPlace.OtherComputer && !consent.AllowsProgram(projectFile, file) || !FileExists(file))
            return new Seen(place, lands, null, null);
        try
        {
            // Of the file it lands at: a link's own length and time say nothing about the file behind it.
            var info = new FileInfo(lands);
            return new Seen(place, lands, info.Length, info.LastWriteTimeUtc);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // There, and it can't be read: it is asked about, and never taken as HexIDE's own.
            return new Seen(place, lands, -1, null);
        }
    }
}
