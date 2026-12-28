using System.Text.Json;
using System.Text.Json.Serialization;

namespace HexIDE.Dap;

/// <summary>An explicitly selected file, never auto-executed when a workspace opens.</summary>
public sealed record DapLaunchConfiguration
{
    public required string Executable { get; init; }
    public string[] Arguments { get; init; } = [];
    public string? WorkingDirectory { get; init; }
    public Dictionary<string, string?> Environment { get; init; } = [];
    public required string AdapterId { get; init; }
    public required JsonElement Launch { get; init; }
    public DapSourceBreakpoints[] Breakpoints { get; init; } = [];

    /// <summary>
    /// The launch file's <c>appliesSavedEditsOnResume</c>, or an add-in's
    /// <see cref="HexIDE.Addins.AddinLaunchConfiguration.AppliesSavedEditsOnResume"/>: the adapter applies the saved sources
    /// when the program resumes, so HexIDE saves the modules edited since the stop before each resume (#7616).
    /// </summary>
    public bool AppliesSavedEditsOnResume { get; init; }

    /// <summary>
    /// The launch file's <c>exceptionFilters</c>, or an add-in's <see cref="HexIDE.Addins.AddinLaunchConfiguration.ExceptionFilters"/>:
    /// which of the adapter's filters go with the Error Trapping choices in Options (#8925).
    /// </summary>
    public HexIDE.Addins.AddinExceptionFilters? ExceptionFilters { get; init; }

    public static async Task<DapLaunchConfiguration> ReadAsync(string file, CancellationToken token = default)
    {
        // Every path here is made full by text. GetFullPath would expand a short name by asking the disk, through any link on
        // the way, and the person is asked about these before anything touches them (#1209, #6131).
        var directory = Path.GetDirectoryName(HexIDE.IO.LocalPath.FullPath(file))!;
        var text = await File.ReadAllTextAsync(file, token).ConfigureAwait(false);
        using var document = JsonDocument.Parse(text);
        if (document.RootElement.ValueKind == JsonValueKind.Object &&
            document.RootElement.EnumerateObject().FirstOrDefault(property =>
                property.Name.Equals("breakpoints", StringComparison.OrdinalIgnoreCase)).Value is { ValueKind: JsonValueKind.Array } breakpoints)
        {
            var entry = 0;
            foreach (var breakpoint in breakpoints.EnumerateArray())
            {
                ++entry;
                if (breakpoint.ValueKind != JsonValueKind.Object) continue;
                foreach (var property in breakpoint.EnumerateObject())
                    if ((property.Name.Equals("condition", StringComparison.OrdinalIgnoreCase) ||
                        property.Name.Equals("hitCondition", StringComparison.OrdinalIgnoreCase) ||
                        property.Name.Equals("logMessage", StringComparison.OrdinalIgnoreCase)) && property.Value.ValueKind != JsonValueKind.String)
                        throw new DapBreakpointConditionException(file, entry, property.Name);
            }
        }
        var configuration = JsonSerializer.Deserialize<DapLaunchConfiguration>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        }) ?? throw new InvalidDataException("Debug launch configuration must be an object.");
        ArgumentException.ThrowIfNullOrWhiteSpace(configuration.Executable);
        ArgumentException.ThrowIfNullOrWhiteSpace(configuration.AdapterId);
        if (configuration.Launch.ValueKind != JsonValueKind.Object || configuration.Arguments is null ||
            configuration.Environment is null || configuration.Breakpoints is null || configuration.Arguments.Any(argument => argument is null))
            throw new InvalidDataException("Invalid debug launch arguments, environment or breakpoints.");
        var sources = configuration.Breakpoints.Select(source =>
        {
            if (source is null || string.IsNullOrWhiteSpace(source.Path) || source.Lines is null || source.Lines.Any(line => line < 1))
                throw new InvalidDataException("Source breakpoints require a path and positive one-based lines.");
            return source with { Path = HexIDE.IO.LocalPath.FullPath(source.Path, directory) };
        }).ToArray();
        return configuration with
        {
            Executable = HexIDE.IO.LocalPath.FullPath(configuration.Executable, directory),
            WorkingDirectory = HexIDE.IO.LocalPath.FullPath(configuration.WorkingDirectory ?? ".", directory),
            Breakpoints = sources,
            ExceptionFilters = Checked(configuration.ExceptionFilters),
        };
    }

    /// <summary>
    /// A configuration an add-in made for a run, checked as a file's is but with no file to resolve its paths against:
    /// the executable and working directory are fully qualified, or it is refused. It carries no breakpoints; the
    /// session is given the IDE's.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// The executable or adapter id is missing, a path is not fully qualified, or the launch arguments are not an object.
    /// </exception>
    public static DapLaunchConfiguration FromContributed(HexIDE.Addins.AddinLaunchConfiguration contributed)
    {
        ArgumentNullException.ThrowIfNull(contributed);
        if (string.IsNullOrWhiteSpace(contributed.Executable) || string.IsNullOrWhiteSpace(contributed.AdapterId))
            throw new InvalidDataException("A debug launch configuration needs an executable and an adapter id.");
        if (!Path.IsPathFullyQualified(contributed.Executable))
            throw new InvalidDataException($"The debug adapter's executable is not a full path: {contributed.Executable}");
        if (contributed.WorkingDirectory is { } directory && !Path.IsPathFullyQualified(directory))
            throw new InvalidDataException($"The debug adapter's working directory is not a full path: {directory}");
        if (contributed.Launch.ValueKind != JsonValueKind.Object || contributed.Arguments is null ||
            contributed.Environment is null || contributed.Arguments.Any(argument => argument is null))
            throw new InvalidDataException("Invalid debug launch arguments or environment.");
        return new DapLaunchConfiguration
        {
            Executable = Path.GetFullPath(contributed.Executable),
            Arguments = [.. contributed.Arguments],
            WorkingDirectory = Path.GetFullPath(contributed.WorkingDirectory ?? Path.GetDirectoryName(contributed.Executable)!),
            Environment = new Dictionary<string, string?>(contributed.Environment),
            AdapterId = contributed.AdapterId,
            Launch = contributed.Launch.Clone(),
            AppliesSavedEditsOnResume = contributed.AppliesSavedEditsOnResume,
            ExceptionFilters = Checked(contributed.ExceptionFilters),
        };
    }

    // Copied, as an add-in could change its lists while the session runs.
    private static HexIDE.Addins.AddinExceptionFilters? Checked(HexIDE.Addins.AddinExceptionFilters? filters) => filters is null ? null
        : new() { All = Named(filters.All), Unhandled = Named(filters.Unhandled) };

    private static string[]? Named(IReadOnlyList<string>? filters) => filters?.Any(string.IsNullOrWhiteSpace) == true
        ? throw new InvalidDataException("An exception filter needs a name.") : filters?.ToArray();

    public DapProcessOptions ProcessOptions(DapCapture capture) => new(Executable)
    {
        Arguments = Arguments, WorkingDirectory = WorkingDirectory, Environment = Environment, Capture = capture,
        ShutdownTimeout = TimeSpan.FromSeconds(5),
    };
}

public sealed class DapBreakpointConditionException(string file, int entry, string option) : Exception
{
    public string File { get; } = file;
    public int Entry { get; } = entry;
    public string Option { get; } = option;
}
