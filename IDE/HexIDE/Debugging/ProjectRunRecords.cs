using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HexIDE.IDE;
using Serilog;

namespace HexIDE.Debugging;

/// <summary>
/// What HexIDE remembers about running a project, for this user (#5922): what F5 runs (<see cref="RunWith"/>) and the
/// program Run with VB6 last made (<see cref="LastRunExe"/>). Kept by the project file's full path, so the same project
/// saved somewhere else starts again.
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
    public string? RunWith(string projectFile) => Read(projectFile)?.RunWith;

    /// <summary>Remembers what F5 runs for the project at <paramref name="projectFile"/>; empty is the interpreter.</summary>
    public void SetRunWith(string projectFile, string runWith) => Change(projectFile, record => record.RunWith = runWith);

    internal string? MakeWith(string projectFile) => Read(projectFile)?.MakeWith;

    internal void SetMakeWith(string projectFile, string toolchain) => Change(projectFile, record => record.MakeWith = toolchain);

    /// <summary>The program Run with VB6 last made and started for the project at <paramref name="projectFile"/>.</summary>
    public LastRunExe? LastRunExe(string projectFile) => Read(projectFile)?.LastRunExe;

    /// <summary>Remembers the program Run with VB6 has just made and started.</summary>
    public void RecordLastRunExe(string projectFile, LastRunExe exe) => Change(projectFile, record => record.LastRunExe = exe);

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
            return File.Exists(file) ? JsonSerializer.Deserialize<Record>(File.ReadAllText(file), s_json) : null;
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

        [JsonPropertyName("makeWith")]
        public string? MakeWith { get; set; }

        [JsonPropertyName("lastRunExe")]
        public LastRunExe? LastRunExe { get; set; }

        /// <summary>What a later build added, written back as it was read.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }
}

/// <summary>The program Run with VB6 last made and started: its file name and the SHA-256 of its bytes.</summary>
public sealed record LastRunExe(
    [property: JsonPropertyName("fileName")] string FileName,
    [property: JsonPropertyName("hash")] string Hash);
