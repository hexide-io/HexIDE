using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using HexIDE.Dap;
using HexIDE.IO;

namespace HexIDE.Debugging;

/// <summary>Where a path in a launch file leads, as the walk that touches nothing past this computer reads it.</summary>
internal enum PathLead
{
    /// <summary>It stays on this computer.</summary>
    Here,

    /// <summary>It, or a link on the way, names another computer.</summary>
    Elsewhere,

    /// <summary>A folder or a link on the way can't be read.</summary>
    Unknown,
}

/// <summary>
/// The command a launch file starts, as the person is asked about it and as their Yes is kept (#1209): the program, its
/// arguments in order, the folder it runs in, and each environment variable the file sets or removes.
/// </summary>
/// <remarks>
/// Made by text and by <see cref="LocalPath.Follow"/> alone, so it contacts no other computer, whatever the file names.
/// </remarks>
internal sealed class AdapterCommand
{
    private AdapterCommand(string launchFile, DapLaunchConfiguration configuration)
    {
        LaunchFile = LocalPath.FullPath(launchFile);
        Executable = configuration.Executable;
        Arguments = [.. configuration.Arguments];
        WorkingDirectory = configuration.WorkingDirectory ?? Path.GetDirectoryName(LaunchFile)!;
        Environment = [.. configuration.Environment];
        (ExecutableLead, var program) = Lead(Executable);
        (WorkingDirectoryLead, var folder) = Lead(WorkingDirectory);
        Key = KeyOf(program, folder);
    }

    public static AdapterCommand Of(string launchFile, DapLaunchConfiguration configuration) => new(launchFile, configuration);

    /// <summary>The launch file's full path, which a Yes is kept for.</summary>
    public string LaunchFile { get; }

    public string Executable { get; }

    public IReadOnlyList<string> Arguments { get; }

    public string WorkingDirectory { get; }

    /// <summary>In the file's order. A null value removes the variable.</summary>
    public IReadOnlyList<KeyValuePair<string, string?>> Environment { get; }

    public PathLead ExecutableLead { get; }

    public PathLead WorkingDirectoryLead { get; }

    /// <summary>
    /// A hash of the launch file's path and of everything the person is shown, with where the program and the folder lead, so
    /// any difference is another key. The values of environment variables are in it and nowhere else: they can be secrets, so
    /// only this is kept.
    /// </summary>
    public string Key { get; }

    /// <summary>The variables' names, which is all a log or an automation reply may give of them.</summary>
    public IEnumerable<string> EnvironmentNames => Environment.Select(variable => variable.Key);

    private static (PathLead Lead, string Lands) Lead(string path) => LocalPath.Follow(path, null) switch
    {
        null => (PathLead.Unknown, "?"),
        { Stays: true } here => (PathLead.Here, here.Path),
        { } elsewhere => (PathLead.Elsewhere, elsewhere.Path),
    };

    private string KeyOf(string program, string folder)
    {
        var text = new StringBuilder();
        Add("debug-adapter");
        Add(OperatingSystem.IsWindows() ? LaunchFile.ToUpperInvariant() : LaunchFile);
        Add(Executable);
        Add(program);
        Add(Arguments.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var argument in Arguments)
            Add(argument);
        Add(WorkingDirectory);
        Add(folder);
        Add(Environment.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var (name, value) in Environment)
        {
            Add(name);
            Add(value);
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.Unicode.GetBytes(text.ToString())));

        // Each part with its length before it, so no text in one can read as the start of the next, and a removed variable
        // isn't an empty one.
        void Add(string? part) =>
            text.Append(part is null ? "-" : part.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(part);
    }
}
