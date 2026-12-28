using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HexIDE.IDE;
using Serilog;

namespace HexIDE.Debugging;

/// <summary>
/// What HexIDE remembers about running a project, for this user (#5922): what F5 runs (<see cref="RunWith"/>) and the
/// program Run with VB6 last made (<see cref="LastRunExe"/>). It also remembers that a save has said it changes line ends
/// (#8336). Kept by the project file's full path, so the same project saved somewhere else starts again.
/// </summary>
/// <remarks>
/// <para>
/// Kept in the user's profile, which <c>--user-data-dir</c> moves, and never in the project's user sidecar or its project
/// file. Those sit beside the project, and a download can carry them, so a crafted project could arrive with F5 already
/// pointed at a launch the user never chose, or with Run with VB6 already owning a program it would then replace unasked.
/// The sidecar's old <c>runWith</c> and <c>lastRunExe</c> are left in it, unread.
/// </para>
/// <para>
/// One file per project, named by a hash of its normalised path, as <see cref="DocumentSessionStore"/> keeps open tabs: two
/// IDEs sharing a profile then can't overwrite each other's projects, and no path text reaches a file name.
/// </para>
/// </remarks>
public sealed class ProjectRunRecords
{
    private static readonly JsonSerializerOptions s_json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Func<string>? directory;
    private readonly Dictionary<string, Record> held = new(StringComparer.Ordinal);
    private readonly object gate = new();

    /// <summary>Held for this process only, which is what a test makes, so no test reads or writes the profile of whoever
    /// runs it.</summary>
    internal ProjectRunRecords() { }

    /// <summary>Held in <paramref name="directory"/>, one file per project.</summary>
    internal ProjectRunRecords(string directory) => this.directory = () => directory;

    private ProjectRunRecords(Func<string> directory) => this.directory = directory;

    /// <summary>Held in the profile's <c>project-run-records</c> folder, found when first asked, so a redirected profile is
    /// the one used. What the IDE uses.</summary>
    internal static ProjectRunRecords InProfile() =>
        new(() => Path.Combine(UserDataPath.Directory, "project-run-records"));

    /// <summary>What F5 runs for the project at <paramref name="projectFile"/>: a launch's key, empty for an explicit choice of
    /// the interpreter, or null when the user hasn't chosen.</summary>
    public string? RunWith(string projectFile) => RunChoice(projectFile).Launch;

    /// <summary>Remembers what F5 runs for the project at <paramref name="projectFile"/>; empty is the interpreter.</summary>
    public void SetRunWith(string projectFile, string runWith) => Change(projectFile, record =>
    {
        // As two values, so an id or a title that holds a "/" still names one launch (#7702). The interpreter is "".
        var launch = ContributedDebugLaunch.Named(runWith);
        record.RunWithLaunch = launch is { } named ? new RunWithLaunch(named.OriginId, named.Title) : null;
        record.RunWith = launch is null ? runWith : null;
        record.RunWithToolchain = null;
    });

    internal (string? Launch, RunWithToolchain? Toolchain) RunChoice(string projectFile)
    {
        // This build writes one of the three and clears the others. One from before #7702 leaves a launch it doesn't know as it
        // was, so beside either of the others the launch is the older choice, and is read last.
        var record = Read(projectFile);
        if (record?.RunWith is { } old)
        {
            // Kept before #7702 as one text, the id and the title with a "/" between. With a second "/" it could name either
            // of two add-ins' launches, so it counts as no choice, and F5 asks again rather than guess.
            var at = old.IndexOf('/');
            if (at < 0) return (old, null);
            return at == old.LastIndexOf('/') ? (ContributedDebugLaunch.KeyOf(old[..at], old[(at + 1)..]), null) : default;
        }
        if (record?.RunWithToolchain is { } toolchain)
            return !string.IsNullOrWhiteSpace(toolchain.Owner) && !string.IsNullOrWhiteSpace(toolchain.Toolchain)
                ? (null, toolchain) : default;
        return record?.RunWithLaunch is { } kept && !string.IsNullOrWhiteSpace(kept.Owner) && !string.IsNullOrWhiteSpace(kept.Title)
            ? (ContributedDebugLaunch.KeyOf(kept.Owner, kept.Title), null) : default;
    }

    internal void SetRunWithToolchain(string projectFile, RunWithToolchain toolchain) => Change(projectFile, record =>
    {
        record.RunWith = null;
        record.RunWithLaunch = null;
        record.RunWithToolchain = toolchain;
    });

    internal (string? Owner, string Toolchain)? MakeWith(string projectFile)
    {
        var record = Read(projectFile);
        return record?.MakeWith is { } toolchain ? (record.MakeWithOwner, toolchain) : null;
    }

    internal void SetMakeWith(string projectFile, string? owner, string toolchain) => Change(projectFile, record =>
    {
        record.MakeWithOwner = owner;
        record.MakeWith = toolchain;
    });

    /// <summary>The last program each toolchain made and started for the project at <paramref name="projectFile"/>.</summary>
    internal IReadOnlyList<LastRunExe> LastRunExes(string projectFile) =>
        Read(projectFile)?.LastRunExes ?? [];

    /// <summary>Remembers the program the toolchain has just made and started.</summary>
    internal void RecordLastRunExe(string projectFile, LastRunExe exe) => Change(projectFile, record =>
    {
        record.LastRunExes = [.. (record.LastRunExes ?? [])
            .Where(previous => previous.Owner != exe.Owner || previous.Toolchain != exe.Toolchain), exe];
    });

    /// <summary>
    /// Whether <paramref name="file"/> still holds what the toolchain last wrote there for the project at
    /// <paramref name="projectFile"/>, so making it again replaces nothing of anyone else's. It reads the file only when a
    /// record names it.
    /// </summary>
    internal bool IsLastMade(string projectFile, string file, string owner, string toolchain) =>
        (Read(projectFile)?.LastMade ?? []).FirstOrDefault(made => made.Owner == owner && made.Toolchain == toolchain
                && HexIDE.IO.HostFilePath.Comparer.Equals(made.Path, HexIDE.IO.LocalPath.FullPath(file))) is { } last
            && HashOf(file) == last.Hash;

    /// <summary>Remembers the files a make has just written for the project at <paramref name="projectFile"/>, in place of what it
    /// remembered at the same paths. Only the latest are kept.</summary>
    internal void RecordMade(string projectFile, IEnumerable<string> files, string owner, string toolchain)
    {
        var made = files.Select(file => (Path: HexIDE.IO.LocalPath.FullPath(file), Hash: HashOf(file)))
            .Where(file => file.Hash is not null)
            .Select(file => new MadeFile(file.Path, file.Hash!, owner, toolchain)).ToList();
        if (made.Count > 0)
            Change(projectFile, record => record.LastMade = [.. (record.LastMade ?? [])
                .Where(previous => !made.Any(file => HexIDE.IO.HostFilePath.Comparer.Equals(file.Path, previous.Path)))
                .Concat(made).TakeLast(MadeFilesKept)]);
    }

    /// <summary>Whether the developer has been told that a save gives this project's files CRLF line ends (#8336).</summary>
    internal bool SaidLineEnds(string projectFile) => Read(projectFile)?.SaidLineEnds == true;

    internal void RecordSaidLineEnds(string projectFile) => Change(projectFile, record => record.SaidLineEnds = true);

    private const int MadeFilesKept = 16;

    private static string? HashOf(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Could not hash the made file {Path}", file);
            return null;
        }
    }

    /// <summary>The project file's path as a key: full, and in one case on Windows, where its file system ignores case.</summary>
    internal static string Key(string projectFile)
    {
        var path = Path.GetFullPath(projectFile);
        if (OperatingSystem.IsWindows()) path = path.ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
    }

    private Record? Read(string projectFile)
    {
        var key = Key(projectFile);
        lock (gate)
            return directory is null ? held.GetValueOrDefault(key) : Load(FileFor(key), projectFile);
    }

    private void Change(string projectFile, Action<Record> change)
    {
        var key = Key(projectFile);
        lock (gate)
        {
            if (directory is null)
            {
                change(held.TryGetValue(key, out var kept) ? kept : held[key] = new Record());
                return;
            }
            // Read again as it is written, so what another IDE on this profile wrote meanwhile is kept.
            var file = FileFor(key);
            var record = Load(file, projectFile) ?? new Record();
            record.Project = Path.GetFullPath(projectFile);
            change(record);
            record.LegacyLastRunExe = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                AtomicFileWriter.WriteRecoverableText(file, JsonSerializer.Serialize(record, s_json));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning(ex, "Could not keep how {Project} runs", projectFile);
            }
        }
    }

    private string FileFor(string key) => Path.Combine(directory!(), key + ".json");

    private static Record? Load(string file, string projectFile)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var record = JsonSerializer.Deserialize<Record>(File.ReadAllText(file), s_json);
            if (record?.LastRunExes is { } exes)
                record.LastRunExes = [.. exes.Where(exe => exe is not null &&
                    !string.IsNullOrWhiteSpace(exe.FileName) && !string.IsNullOrWhiteSpace(exe.Hash) &&
                    !string.IsNullOrWhiteSpace(exe.Owner) && !string.IsNullOrWhiteSpace(exe.Toolchain))];
            if (record?.LastMade is { } made)
                record.LastMade = [.. made.Where(file => file is not null &&
                    !string.IsNullOrWhiteSpace(file.Path) && !string.IsNullOrWhiteSpace(file.Hash) &&
                    !string.IsNullOrWhiteSpace(file.Owner) && !string.IsNullOrWhiteSpace(file.Toolchain))];
            return record;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warning(ex, "Could not read how {Project} runs", projectFile);
            return null;
        }
    }

    private sealed class Record
    {
        /// <summary>The project file, for a person reading the folder; the file's name is what finds it.</summary>
        [JsonPropertyName("project")]
        public string? Project { get; set; }

        [JsonPropertyName("runWith")]
        public string? RunWith { get; set; }

        [JsonPropertyName("runWithLaunch")]
        public RunWithLaunch? RunWithLaunch { get; set; }

        [JsonPropertyName("runWithToolchain")]
        public RunWithToolchain? RunWithToolchain { get; set; }

        [JsonPropertyName("makeWith")]
        public string? MakeWith { get; set; }

        [JsonPropertyName("makeWithOwner")]
        public string? MakeWithOwner { get; set; }

        [JsonPropertyName("lastRunExe")]
        public LastRunExe? LegacyLastRunExe { get; set; }

        [JsonPropertyName("lastRunExes")]
        public IReadOnlyList<LastRunExe>? LastRunExes { get; set; }

        [JsonPropertyName("lastMade")]
        public IReadOnlyList<MadeFile>? LastMade { get; set; }

        [JsonPropertyName("saidLineEnds")]
        public bool? SaidLineEnds { get; set; }

        /// <summary>What a later build added, written back as it was read.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }
}

internal sealed record RunWithLaunch(
    [property: JsonPropertyName("owner")] string Owner,
    [property: JsonPropertyName("title")] string Title);

internal sealed record RunWithToolchain(
    [property: JsonPropertyName("owner")] string Owner,
    [property: JsonPropertyName("toolchain")] string Toolchain);

/// <summary>A file a make wrote: its full path, the SHA-256 of its bytes, and the toolchain that wrote it.</summary>
internal sealed record MadeFile(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("hash")] string Hash,
    [property: JsonPropertyName("owner")] string Owner,
    [property: JsonPropertyName("toolchain")] string Toolchain);

/// <summary>The program Run with VB6 last made and started: its file name and the SHA-256 of its bytes.</summary>
public sealed record LastRunExe(
    [property: JsonPropertyName("fileName")] string FileName,
    [property: JsonPropertyName("hash")] string Hash)
{
    [JsonPropertyName("owner")]
    public string? Owner { get; init; }

    [JsonPropertyName("toolchain")]
    public string? Toolchain { get; init; }
}
