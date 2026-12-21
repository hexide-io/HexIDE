using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Debugging;

/// <summary>
/// What F5 runs, per project: an explicit choice of the interpreter or a launch an add-in contributed, by its
/// <see cref="ContributedDebugLaunch.Key"/>. Kept in the user's profile by the project file's path
/// (<see cref="ProjectRunRecords"/>), never in the project's user sidecar, which a download can carry (#5922).
/// </summary>
public interface IRunChoiceStore
{
    /// <summary>The stored launch, or null for the interpreter or no choice; see <see cref="HasChoice"/>.</summary>
    string? Get(ProjectDefinition project);

    /// <summary>The stored make-and-start choice, if any.</summary>
    (string Owner, string Toolchain)? GetMakeAndStart(ProjectDefinition project);

    /// <summary>Whether the user chose anything, including the interpreter.</summary>
    bool HasChoice(ProjectDefinition project);

    /// <summary>Remembers what F5 runs for this project; null is the interpreter. Only the user's own choice is set here.</summary>
    void Set(ProjectDefinition project, string? launch);

    /// <summary>Chooses what F5 builds and starts for this project.</summary>
    void SetMakeAndStart(ProjectDefinition project, string owner, string toolchain);

    /// <summary>
    /// Keeps this session's choice under the project file's path as it is now, for a project just saved for the first time
    /// or saved somewhere else. The choice is the user's own, so it follows the project the user saved.
    /// </summary>
    void Keep(ProjectDefinition project);

    /// <summary>Forgets a project's choice for this session, as the project unloads. What the profile keeps stays.</summary>
    void ClearProject(ProjectDefinition project);

    /// <summary>Raised when a choice is set or cleared, with its project.</summary>
    event Action<ProjectDefinition>? ChoiceChanged;
}

public sealed class RunChoiceStore : IRunChoiceStore
{
    private readonly object _gate = new();
    private readonly ProjectRunRecords? _records;

    // By instance: two projects of one group can share a name, and one never saved has no path. A choice read from the
    // profile is held here too, so it stays the project's for the session wherever the project is saved.
    private readonly Dictionary<ProjectDefinition, (string? Launch, RunWithToolchain? Toolchain)> _choices =
        new(ReferenceEqualityComparer.Instance);

    /// <summary>Held for this process only, which is what a test makes.</summary>
    public RunChoiceStore() { }

    /// <summary>Kept in <paramref name="records"/>: the profile, in the IDE.</summary>
    internal RunChoiceStore(ProjectRunRecords records) => _records = records;

    public event Action<ProjectDefinition>? ChoiceChanged;

    public string? Get(ProjectDefinition project)
    {
        lock (_gate) return Choice(project, out var choice) && !string.IsNullOrEmpty(choice.Launch) ? choice.Launch : null;
    }

    public (string Owner, string Toolchain)? GetMakeAndStart(ProjectDefinition project)
    {
        lock (_gate)
            return Choice(project, out var choice) && choice.Toolchain is { } toolchain
                ? (toolchain.Owner, toolchain.Toolchain) : null;
    }

    public bool HasChoice(ProjectDefinition project)
    {
        lock (_gate) return Choice(project, out _);
    }

    // Called with _gate held. This session's choice, or else the one the profile keeps for the project's file.
    private bool Choice(ProjectDefinition project, out (string? Launch, RunWithToolchain? Toolchain) choice)
    {
        if (_choices.TryGetValue(project, out choice)) return true;
        if (_records is not null && project.AbsolutePath is { } path && _records.RunChoice(path) is var kept && kept != default)
        {
            _choices[project] = choice = kept;
            return true;
        }
        return false;
    }

    public void Set(ProjectDefinition project, string? launch) => Set(project, (launch ?? "", null));

    public void SetMakeAndStart(ProjectDefinition project, string owner, string toolchain) =>
        Set(project, (null, new RunWithToolchain(owner, toolchain)));

    private void Set(ProjectDefinition project, (string? Launch, RunWithToolchain? Toolchain) choice)
    {
        ArgumentNullException.ThrowIfNull(project);
        bool changed;
        lock (_gate)
        {
            changed = !Choice(project, out var before) || before != choice;
            _choices[project] = choice;
            if (project.AbsolutePath is { } path) Write(path, choice);
        }
        if (changed) ChoiceChanged?.Invoke(project);
    }

    public void Keep(ProjectDefinition project)
    {
        lock (_gate)
            if (_records is not null && project.AbsolutePath is { } path && _choices.TryGetValue(project, out var choice) &&
                _records.RunChoice(path) != choice)
                Write(path, choice);
    }

    // Called with _gate held. A project never saved has nowhere to be kept yet; Keep writes it once it has.
    private void Write(string path, (string? Launch, RunWithToolchain? Toolchain) choice)
    {
        if (choice.Toolchain is { } toolchain)
            _records?.SetRunWithToolchain(path, toolchain);
        else
            _records?.SetRunWith(path, choice.Launch ?? "");
    }

    public void ClearProject(ProjectDefinition project)
    {
        bool removed;
        lock (_gate) removed = _choices.Remove(project);
        if (removed) ChoiceChanged?.Invoke(project);
    }
}
