using System.Text.Json;
using HexIDE.Addins;
using HexIDE.Dap;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Utils;
using Microsoft.Extensions.Logging;

namespace HexIDE.Debugging;

/// <summary>A launch an add-in contributed, under the name of the add-in that did.</summary>
/// <param name="Key">
/// What a project's choice of it is remembered as: the add-in's id and the launch's title, which stay the same from one
/// session to the next, as the instance does not, and as the add-in's title need not. See <see cref="KeyOf"/>.
/// </param>
/// <param name="Origin">The add-in's title, for display.</param>
public sealed record ContributedDebugLaunch(string Key, string Origin, AddinDebugLaunch Launch)
{
    public string Title => Launch.Title;

    /// <summary>The id of the add-in that contributed it.</summary>
    internal string OriginId { get; init; } = "";

    /// <summary>
    /// Throws when the add-in may not start what it contributed now, as when it is disabled or its consent is revoked; null
    /// for a launch no add-in's trust stands behind, as one a test registers.
    /// </summary>
    internal Action? CheckTrust { get; init; }

    /// <summary>
    /// The key of an add-in's launch: its id, <c>/</c> and the launch's title. Nothing stops an id or a title holding a
    /// <c>/</c>, so the id's own is written <c>%2F</c> (and its <c>%</c>, <c>%25</c>): the first <c>/</c> always ends the id,
    /// and no two add-ins' launches share a key (#7702).
    /// </summary>
    internal static string KeyOf(string originId, string title) =>
        originId.Replace("%", "%25", StringComparison.Ordinal).Replace("/", "%2F", StringComparison.Ordinal) + "/" + title;

    /// <summary>The add-in's id and the launch's title a key names, or null for text that is no key.</summary>
    internal static (string OriginId, string Title)? Named(string key) => key.IndexOf('/') is var at and >= 0
        ? (key[..at].Replace("%2F", "/", StringComparison.Ordinal).Replace("%25", "%", StringComparison.Ordinal), key[(at + 1)..])
        : null;

    /// <summary>The launch title a remembered key names, to say which launch a choice was when it is gone.</summary>
    public static string TitleOf(string key) => Named(key)?.Title ?? key;
}

/// <summary>
/// The launches add-ins contribute for the External Debug Session, and the start of one for a project.
/// </summary>
/// <remarks>
/// Nothing here runs on its own: a launch is asked for its configuration only when a run of it starts, from F5 when the
/// project defaults to it or its user chose it, or from its own Run menu command.
/// </remarks>
public sealed class DebugLaunchService(ExternalDebugService debugger, ILogger<DebugLaunchService>? logger = null)
{
    private readonly string? _defaultRunner;
    private readonly object _gate = new();
    private readonly List<ContributedDebugLaunch> _launches = [];

    internal DebugLaunchService(ExternalDebugService debugger, string? defaultRunner, ILogger<DebugLaunchService>? logger)
        : this(debugger, logger) => _defaultRunner = defaultRunner;

    /// <summary>Raised when a launch is contributed or taken out.</summary>
    public event Action? LaunchesChanged;

    /// <summary>Every contributed launch, in the order they were contributed.</summary>
    public IReadOnlyList<ContributedDebugLaunch> Launches
    {
        get
        {
            lock (_gate) return [.. _launches];
        }
    }

    internal IDisposable Register(AddinDebugLaunch launch, AddinOrigin origin, Action? checkTrust = null) =>
        Register(launch, origin.Id, origin.Title, checkTrust);

    /// <summary>Adds an add-in's launch.</summary>
    /// <param name="originId">The add-in's id, which keys the remembered choice of the launch.</param>
    /// <param name="origin">The add-in's title, which names the launch in the Run menu.</param>
    /// <returns>What takes it out again, and ends the session it started, if that's running (#3198).</returns>
    /// <exception cref="ArgumentException">It has no title, or nothing makes its configuration.</exception>
    /// <exception cref="InvalidOperationException">The add-in contributed a launch with that title already.</exception>
    public IDisposable Register(AddinDebugLaunch launch, string originId, string origin) => Register(launch, originId, origin, null);

    private IDisposable Register(AddinDebugLaunch launch, string originId, string origin, Action? checkTrust)
    {
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentException.ThrowIfNullOrWhiteSpace(launch.Title, nameof(launch));
        ArgumentException.ThrowIfNullOrWhiteSpace(originId);
        ArgumentException.ThrowIfNullOrWhiteSpace(origin);
        if (launch.CreateConfigurationAsync is null || launch.Claims is null)
            throw new ArgumentException("A launch needs what makes its configuration, and what says which projects it runs.", nameof(launch));
        if (launch.StopAtStartArguments is { } arguments)
        {
            if (arguments.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("A launch's StopAtStartArguments are a JSON object.", nameof(launch));
            // The add-in can dispose the document it comes from.
            launch = launch with { StopAtStartArguments = arguments.Clone() };
        }

        var contributed = new ContributedDebugLaunch(ContributedDebugLaunch.KeyOf(originId, launch.Title), origin, launch)
        {
            OriginId = originId, CheckTrust = checkTrust,
        };
        lock (_gate)
        {
            if (_launches.Any(known => known.Key == contributed.Key))
                throw new InvalidOperationException($"{origin} contributes a launch called '{launch.Title}' already.");
            _launches.Add(contributed);
        }
        LaunchesChanged?.Invoke();

        var handle = new ActionDisposable(() =>
        {
            bool removed;
            lock (_gate) removed = _launches.Remove(contributed);
            if (!removed) return;
            try { debugger.EndIfStartedBy(contributed); }
            finally { LaunchesChanged?.Invoke(); }
        });
        // An add-in whose initialisation fails has its launch taken out with its other contributions.
        AddinInitializationScope.Record(handle.Dispose);
        return handle;
    }

    /// <summary>The launch a project's remembered choice names, or null when no launch has that name now.</summary>
    public ContributedDebugLaunch? Find(string key)
    {
        lock (_gate) return _launches.FirstOrDefault(known => known.Key == key);
    }

    /// <summary>The effective F5 choice, without persisting a default as the user's choice.</summary>
    public string? ChoiceFor(ProjectDefinition project, IRunChoiceStore choices, bool engineRuns) =>
        ChoiceFor(project, choices, engineRuns, AskOnce(project), out _);

    /// <summary>
    /// Asks each launch whether it runs this project the first time its answer is wanted, and never again: what one F5 decides
    /// by, however many questions it puts to them.
    /// </summary>
    internal Predicate<ContributedDebugLaunch> AskOnce(ProjectDefinition project)
    {
        var described = AddinProjectService.Describe(project);
        var answers = new Dictionary<ContributedDebugLaunch, bool>(ReferenceEqualityComparer.Instance);
        return launch => answers.TryGetValue(launch, out var kept) ? kept : answers[launch] = Claims(launch, described);
    }

    internal string? ChoiceFor(ProjectDefinition project, IRunChoiceStore choices, bool engineRuns,
        Predicate<ContributedDebugLaunch> claims, out string? unavailableProfileRunner)
    {
        unavailableProfileRunner = null;
        if (choices.HasChoice(project))
            return choices.GetMakeAndStart(project) is null ? choices.Get(project) : null;
        return ProfileRunnerFor(claims, out unavailableProfileRunner) ??
            (project.Offers.Runs && engineRuns ? null : DefaultFor(project, Launches, claims)?.Key);
    }

    private string? ProfileRunnerFor(Predicate<ContributedDebugLaunch> claims, out string? unavailableProfileRunner)
    {
        unavailableProfileRunner = null;
        if (_defaultRunner is { } key)
        {
            if (Find(key) is { } launch && claims(launch)) return key;
            unavailableProfileRunner = key;
        }
        return null;
    }

    /// <summary>
    /// The launches the first F5 asks the user to choose between, beside the interpreter when it runs the project (#5917),
    /// or on their own when two or more launches run it (#6238); null when F5 asks nothing. It asks nothing of a project
    /// with a stored choice or a project the profile's runner runs (#5918).
    /// </summary>
    /// <param name="unavailableProfileRunner">The profile's runner, when it names one that doesn't run the project.</param>
    internal IReadOnlyList<ContributedDebugLaunch>? RunnersToAsk(ProjectDefinition project, IRunChoiceStore choices, bool engineRuns,
        out string? unavailableProfileRunner, IReadOnlyList<ContributedDebugLaunch>? offered = null)
    {
        unavailableProfileRunner = null;
        // Before any launch is asked: a stored choice is F5's state at every requery, which keeps add-in code out of it.
        if (choices.HasChoice(project)) return null;
        offered ??= For(project);
        if (offered.Count < (engineRuns ? 1 : 2) || ProfileRunnerFor(offered.Contains, out unavailableProfileRunner) is not null)
            return null;
        if (!engineRuns && DefaultFor(project, offered, static _ => true) is { } own && !ReferenceEquals(own, offered[0]))
            return [own, .. offered.Where(launch => !ReferenceEquals(launch, own))];
        return offered;
    }

    private static ContributedDebugLaunch? DefaultFor(ProjectDefinition project, IReadOnlyList<ContributedDebugLaunch> launches,
        Predicate<ContributedDebugLaunch> claims)
    {
        if (project.ContributedBy is not { } origin) return null;
        // Several launches from the project's add-in: the first registered that claims the project is its default. By the whole
        // id, so no launch of an add-in whose id only starts with this one is asked (#7702).
        return launches.FirstOrDefault(launch => string.Equals(launch.OriginId, origin, StringComparison.Ordinal) && claims(launch));
    }

    /// <summary>The launches that say they can run this project.</summary>
    public IReadOnlyList<ContributedDebugLaunch> For(ProjectDefinition project)
    {
        var described = AddinProjectService.Describe(project);
        return [.. Launches.Where(launch => Claims(launch, described))];
    }

    /// <summary>Whether this launch says it can run this project. One whose answer throws cannot.</summary>
    public bool Claims(ContributedDebugLaunch launch, ProjectDefinition project) =>
        Claims(launch, AddinProjectService.Describe(project));

    private bool Claims(ContributedDebugLaunch launch, AddinProjectInfo project)
    {
        try
        {
            return launch.Launch.Claims(project);
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "{Origin}'s launch '{Title}' could not say whether it runs {Project}.",
                launch.Origin, launch.Title, project.ProjectName);
            return false;
        }
    }

    // Each of the added members, in place of one with the same name.
    private static JsonElement With(JsonElement launch, JsonElement added)
    {
        var members = new Dictionary<string, JsonElement>();
        foreach (var member in launch.EnumerateObject().Concat(added.EnumerateObject())) members[member.Name] = member.Value;
        return JsonSerializer.SerializeToElement(members);
    }

    /// <summary>
    /// Starts an External Debug Session for the project with this launch's configuration, made now. A configuration
    /// that fails to be made, or is refused, ends the start as a launch file that fails does.
    /// </summary>
    /// <remarks>
    /// A launch taken out since it was chosen is refused.
    /// The add-in's trust is checked before it is asked for the configuration, and again once it has made it, before
    /// anything is started: an add-in disabled or revoked meanwhile starts nothing, and the start fails naming it. From when
    /// it starts, the session ends if the launch is taken out.
    /// </remarks>
    /// <param name="stopAtStart">Whether the program is to stop where its code begins, for a launch that has the arguments for it (#8927).</param>
    public Task StartAsync(ContributedDebugLaunch launch, ProjectDefinition project, bool stopAtStart = false)
    {
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(project);
        var described = AddinProjectService.Describe(project);
        return debugger.StartAsync(launch, async token =>
        {
            // In here, once the session knows its launch: one taken out before this is refused, and one taken out after it ends
            // the session. A question asked before the start can hold a launch that has gone since (#3198).
            bool offered;
            lock (_gate) offered = _launches.Any(known => ReferenceEquals(known, launch));
            if (!offered) throw new InvalidOperationException(debugger.RefusalOf(launch));
            launch.CheckTrust?.Invoke();
            var made = await launch.Launch.CreateConfigurationAsync(described, token);
            launch.CheckTrust?.Invoke();
            var configuration = DapLaunchConfiguration.FromContributed(made);
            return stopAtStart && launch.Launch.StopAtStartArguments is { } arguments
                ? configuration with { Launch = With(configuration.Launch, arguments) } : configuration;
        }, stopAtStart);
    }
}
