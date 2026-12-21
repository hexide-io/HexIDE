using System.Runtime.CompilerServices;
using HexIDE.Debugging;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Projects;

/// <summary>The toolchain the user chose for File > Make, kept in their profile by project path (#5922, #7448).</summary>
internal interface IMakeChoiceStore
{
    (string? Owner, string Toolchain)? Get(ProjectDefinition project);
    void Set(ProjectDefinition project, string owner, string toolchain);
}

internal sealed class MakeChoiceStore(ProjectRunRecords records) : IMakeChoiceStore
{
    private sealed record Choice(string? Owner, string Toolchain);

    // A choice belongs to the open project in this session, including one that hasn't been saved yet.
    private readonly ConditionalWeakTable<ProjectDefinition, Choice> choices = new();
    private readonly object gate = new();

    public (string? Owner, string Toolchain)? Get(ProjectDefinition project)
    {
        lock (gate)
        {
            if (choices.TryGetValue(project, out var choice))
                return (choice.Owner, choice.Toolchain);
            if (project.AbsolutePath is not { } path || records.MakeWith(path) is not { } kept)
                return null;
            choices.Add(project, new Choice(kept.Owner, kept.Toolchain));
            return kept;
        }
    }

    public void Set(ProjectDefinition project, string owner, string toolchain)
    {
        lock (gate)
        {
            choices.AddOrUpdate(project, new Choice(owner, toolchain));
            if (project.AbsolutePath is { } path)
                records.SetMakeWith(path, owner, toolchain);
        }
    }

    // The user's choice follows a project saved for the first time or at a new path.
    internal void Keep(ProjectDefinition project)
    {
        lock (gate)
            if (choices.TryGetValue(project, out var choice) && project.AbsolutePath is { } path
                && records.MakeWith(path) != (choice.Owner, choice.Toolchain))
                records.SetMakeWith(path, choice.Owner, choice.Toolchain);
    }
}
