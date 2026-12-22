using System.ComponentModel;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Debugging;

/// <summary>
/// Whether the project's effective F5 launch says it runs the project, as F5's state shows it. The launch's own
/// answer, kept until what it was asked about changes, as F5's state is read at every requery, and so at every edit.
/// </summary>
/// <remarks>
/// The answer is asked again when the choice, the launch or the project is another, and when what the launch is told of
/// the project changes: its name, file or startup object, its references, or its members and their names and files. Its
/// [HexIDE] section needs no watch, as it is read only as the project loads (#6223). A start asks again whatever was
/// kept (<see cref="Ask"/>), so a kept answer never starts a launch that says no.
/// <para>
/// Nothing of a project or a launch is held once it is gone: what was kept is let go of when F5 no longer needs its
/// answer, when the kept launch is taken out, and when the project is unloaded, as a launch's
/// delegates are an add-in's, in a load context that is let go of when the add-in is.
/// </para>
/// </remarks>
internal sealed class ChosenLaunchAnswer
{
    private static readonly HashSet<string?> DescribedProperties =
    [
        nameof(ProjectDefinition.Name), nameof(ProjectDefinition.AbsolutePath), nameof(ProjectDefinition.StartupForm),
        nameof(ProjectDefinition.StartsAtSubMain), nameof(ProjectDefinition.References),
    ];

    private static readonly HashSet<string?> DescribedMemberProperties = [nameof(ModuleDefinition.Name), nameof(ModuleDefinition.AbsolutePath)];

    private readonly DebugLaunchService _launches;
    private readonly IRunChoiceStore _choices;
    private readonly object _gate = new();
    private readonly List<INotifyPropertyChanged> _members = [];
    // The profile's launch may decline the project, leaving a second launch to ask about as the project's default.
    private readonly Dictionary<ContributedDebugLaunch, bool> _answers = new(ReferenceEqualityComparer.Instance);
    private ProjectDefinition? _watched;
    private int _version;

    public ChosenLaunchAnswer(DebugLaunchService launches, IRunChoiceStore choices, IProjectManager projects)
    {
        _launches = launches;
        _choices = choices;
        launches.LaunchesChanged += LaunchesChanged;
        choices.ChoiceChanged += ChoiceChanged;
        projects.ProjectUnloaded += ProjectUnloaded;
    }

    /// <summary>Raised when a kept answer is let go of because the project changed, so F5's state is read again.</summary>
    public event Action? Forgotten;

    /// <summary>The project and launch whose answer is kept; null when none is. What a release lets go of, for tests to see.</summary>
    internal (ProjectDefinition Project, ContributedDebugLaunch Launch)? Holding
    {
        get
        {
            lock (_gate)
                return _watched is { } project && _answers.Keys.FirstOrDefault() is { } launch ? (project, launch) : null;
        }
    }

    /// <summary>The project whose changes are watched; null when none is. No behaviour shows a project still watched once released.</summary>
    internal ProjectDefinition? Watching
    {
        get
        {
            lock (_gate) return _watched;
        }
    }

    /// <summary>Whether F5 can start the chosen launch or ask the user to choose between two launches.</summary>
    public bool CanStart(ProjectDefinition project, bool canAsk)
    {
        var candidates = canAsk && !_choices.HasChoice(project) ? _launches.Launches : [];
        var canChoose = candidates.Count >= 2;
        return Resolve(project, fresh: false, out _, out _, keepUnchosenAnswers: canChoose) is not null ||
            (canChoose && candidates.Where(launch => Answer(project, launch, fresh: false)).Take(2).Count() == 2);
    }

    /// <summary>The chosen launch, while it is registered and says, asked now, that it runs the project; null otherwise.</summary>
    public ContributedDebugLaunch? Ask(ProjectDefinition project, out string? key, out string? unavailableProfileRunner) =>
        Resolve(project, fresh: true, out key, out unavailableProfileRunner);

    private ContributedDebugLaunch? Resolve(ProjectDefinition project, bool fresh, out string? key,
        out string? unavailableProfileRunner, bool keepUnchosenAnswers = false)
    {
        ContributedDebugLaunch? profile = null;
        bool profileClaims = false;
        key = _launches.ChoiceFor(project, _choices, CheckProfile, out unavailableProfileRunner);
        if (key is not null && _launches.Find(key) is { } launch)
        {
            var claims = ReferenceEquals(launch, profile) ? profileClaims : Answer(project, launch, fresh);
            return claims ? launch : null;
        }
        if (profile is null && !keepUnchosenAnswers) Release();
        return null;

        bool CheckProfile(ContributedDebugLaunch candidate)
        {
            profile = candidate;
            return profileClaims = Answer(project, candidate, fresh);
        }
    }

    private bool Answer(ProjectDefinition project, ContributedDebugLaunch launch, bool fresh)
    {
        int version;
        lock (_gate)
        {
            Watch(project);
            // The registration itself, not its value: a launch contributed again is another, which may answer otherwise.
            if (!fresh && _answers.TryGetValue(launch, out var kept)) return kept;
            version = _version;
        }
        // The launch is asked outside the lock, as it is the add-in's code; what changed meanwhile wins over its answer.
        var claims = _launches.Claims(launch, project);
        lock (_gate)
        {
            if (_version == version)
            {
                if (ReferenceEquals(_launches.Find(launch.Key), launch)) _answers[launch] = claims;
                else Release();
            }
        }
        return claims;
    }

    private void LaunchesChanged()
    {
        lock (_gate)
            if (_answers.Keys.Any(launch => !ReferenceEquals(_launches.Find(launch.Key), launch))) Release();
    }

    private void ChoiceChanged(ProjectDefinition project) => ProjectUnloaded(project);

    private void ProjectUnloaded(ProjectDefinition project)
    {
        lock (_gate)
            if (_watched != project) return;
        Release();
    }

    private void Release()
    {
        lock (_gate)
        {
            _version++;
            _answers.Clear();
            Unwatch();
        }
    }

    private void Watch(ProjectDefinition project)
    {
        if (_watched == project) return;
        Release();
        _watched = project;
        project.PropertyChanged += ProjectChanged;
        project.ObjectReferencesChanged += ReferencesChanged;
        project.ModuleAdded += MemberAdded;
        project.ModuleDeleted += MemberDeleted;
        project.FormAdded += MemberAdded;
        project.FormDeleted += MemberDeleted;
        foreach (var member in project.Modules.Cast<INotifyPropertyChanged>().Concat(project.Forms))
            WatchMember(member);
    }

    private void Unwatch()
    {
        if (_watched is not { } project) return;
        project.PropertyChanged -= ProjectChanged;
        project.ObjectReferencesChanged -= ReferencesChanged;
        project.ModuleAdded -= MemberAdded;
        project.ModuleDeleted -= MemberDeleted;
        project.FormAdded -= MemberAdded;
        project.FormDeleted -= MemberDeleted;
        foreach (var member in _members) member.PropertyChanged -= MemberChanged;
        _members.Clear();
        _watched = null;
    }

    private void WatchMember(INotifyPropertyChanged member)
    {
        member.PropertyChanged += MemberChanged;
        _members.Add(member);
    }

    private void ProjectChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (DescribedProperties.Contains(e.PropertyName)) Forget();
    }

    private void ReferencesChanged(ProjectDefinition _) => Forget();

    private void MemberChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (DescribedMemberProperties.Contains(e.PropertyName)) Forget();
    }

    private void MemberAdded<T>(ProjectDefinition _, T member) where T : INotifyPropertyChanged
    {
        lock (_gate) WatchMember(member);
        Forget();
    }

    private void MemberDeleted<T>(ProjectDefinition _, T member) where T : INotifyPropertyChanged
    {
        member.PropertyChanged -= MemberChanged;
        lock (_gate) _members.Remove(member);
        Forget();
    }

    private void Forget()
    {
        lock (_gate)
        {
            _version++;
            if (_answers.Count == 0) return;
            _answers.Clear();
        }
        Forgotten?.Invoke();
    }
}
