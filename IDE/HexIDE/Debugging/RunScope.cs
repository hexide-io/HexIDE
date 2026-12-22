using HexIDE.IDE;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace HexIDE.Debugging;

/// <summary>
/// Which project the current run belongs to.
///
/// <para>
/// The interpreter's debug controller reports a pause by bare module name, and rightly so: a run is one
/// project, and its gate knows nothing of the IDE's documents. But a code editor receiving that name has to
/// decide whether the pause is in <em>its</em> document, and with two projects of a group each holding a
/// <c>Module1</c> the name alone cannot answer. So the editor asks this which project is running, and matches
/// on the document's identity rather than on its name.
/// </para>
/// </summary>
/// <remarks>
/// <para>
/// A service of its own rather than a property on the project runner, and a value rather than an event, for
/// two reasons that both come from where it is read.
/// </para>
/// <para>
/// An editor cannot depend on the runner: the runner is reached through the editor factory, so the
/// dependency would close a cycle. It is the same reason the reset prompt is routed through the event bus.
/// </para>
/// <para>
/// And an event alone would not do, because the editor that most needs this is the one opened <em>by</em> a
/// break — the run started before that view model existed, so it never saw the notification. A value can be
/// asked at the moment it matters; a notification can only be heard while you are listening.
/// </para>
/// </remarks>
public interface IRunScope
{
    /// <summary>The project currently running, or null when nothing is.</summary>
    ProjectDefinition? RunningProject { get; }

    /// <inheritdoc cref="IRunEngine.RefusesBreakpoint"/>
    bool RefusesBreakpoint(ProjectDefinition project, string text, int line);

    /// <summary>
    /// Records a document's current code while a run is active: the document is named as changed while
    /// <paramref name="code"/> differs from its code when the run started, and dropped when they match again.
    /// A document with no starting code, added during the run, stays named once reported. The last report
    /// wins, whether it came from the code window's buffer or the model.
    /// A resume that takes a document's edits advances the comparison to the text the engine took.
    /// </summary>
    void RecordEdit(DocumentIdentity document, string code);
}

/// <inheritdoc cref="IRunScope"/>
public sealed class RunScope : IRunScope
{
    private readonly IRunEngine? runEngine;
    private ProjectDefinition? runningProject;
    internal event Action? InBoxRunChanged;

    public RunScope()
    {
    }

    internal RunScope(IRunEngine runEngine) => this.runEngine = runEngine;

    public bool RefusesBreakpoint(ProjectDefinition project, string text, int line) =>
        runEngine?.RefusesBreakpoint(project, text, line) ?? false;

    /// <summary>Set by the project runner as a run starts and ends. Nothing else writes it.</summary>
    public ProjectDefinition? RunningProject
    {
        get => runningProject;
        set
        {
            if (ReferenceEquals(runningProject, value)) return;
            runningProject = value;
            InBoxRunChanged?.Invoke();
        }
    }

    private readonly Dictionary<DocumentIdentity, string> startingCode = [];
    private readonly Dictionary<DocumentIdentity, string> changed = [];
    private readonly Dictionary<DocumentIdentity, string> changedAtStop = [];
    private string? editableModuleAtStop;
    private KeyValuePair<DocumentIdentity, string>[] offeredEdits = [];
    private readonly List<Action> unsubscribe = [];
    private bool active;
    private bool appliedEdits;

    internal void Begin(IEnumerable<ProjectDefinition> projects)
    {
        End();
        active = true;
        foreach (var project in projects)
        {
            foreach (var form in project.Forms) Watch(form, DocumentIdentity.For(form));
            foreach (var module in project.Modules) Watch(module, DocumentIdentity.For(module));
        }
    }

    private void Watch(INotifyPropertyChanged model, DocumentIdentity document)
    {
        string CurrentCode() => document.Module?.Code ?? document.Form!.Code;
        startingCode[document] = CurrentCode();

        void Changed(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "Code") RecordEdit(document, CurrentCode());
        }
        model.PropertyChanged += Changed;
        unsubscribe.Add(() => model.PropertyChanged -= Changed);
    }

    public void RecordEdit(DocumentIdentity document, string code)
    {
        if (!active) return;
        if (startingCode.TryGetValue(document, out var start) && string.Equals(start, code, StringComparison.Ordinal))
            changed.Remove(document);
        else
            changed[document] = code;
    }

    internal void RememberStop(StoppedInfo stop)
    {
        changedAtStop.Clear();
        // A refusal can clear the current range without leaving this stop or changing which module it can take.
        editableModuleAtStop = stop.EditableLines is not null ? stop.Module : null;
        if (stop.TakesEditsOnResume)
            foreach (var entry in changed)
                changedAtStop.Add(entry.Key, entry.Value);
    }

    /// <summary>
    /// Records what was already changed when an external session stopped, so that a resume saves only what was edited at
    /// this stop (#7616). An edit made while the program ran is undone or ends the run at the reset prompt.
    /// </summary>
    internal void RememberExternalStop()
    {
        changedAtStop.Clear();
        editableModuleAtStop = null;
        foreach (var entry in changed)
            changedAtStop.Add(entry.Key, entry.Value);
    }

    /// <summary>
    /// The documents edited since the stop <see cref="RememberExternalStop"/> recorded, each with its code now: what an external
    /// session's resume saves. Judged by the code, not by whether the file is saved, so an edit saved by hand is still in it.
    /// </summary>
    internal IReadOnlyList<KeyValuePair<DocumentIdentity, string>> EditedSinceStop() =>
        [.. changed.Where(entry => !changedAtStop.TryGetValue(entry.Key, out var before) || before != entry.Value)];

    /// <summary>
    /// The edits an external session's resume carries, saved for it: <see cref="FinishResume"/> then advances the comparison to
    /// them once the adapter has taken the resume, or leaves them changed when it refused.
    /// </summary>
    internal void OfferSavedEdits(IReadOnlyList<KeyValuePair<DocumentIdentity, string>> edits) => offeredEdits = [.. edits];

    internal IEnumerable<DocumentIdentity> OfferEdits(ProjectDefinition project, StoppedInfo stop)
    {
        offeredEdits = changed.Where(entry => entry.Key.IsIn(project) &&
            (stop.TakesEditsOnResume
                ? !changedAtStop.TryGetValue(entry.Key, out var before) || before != entry.Value
                : editableModuleAtStop is { } module && entry.Key.IsNamed(module))).ToArray();
        return offeredEdits.Select(entry => entry.Key);
    }

    internal void FinishResume(bool applied)
    {
        var offered = offeredEdits;
        offeredEdits = [];
        if (!applied) return;
        foreach (var (document, code) in offered)
        {
            appliedEdits = true;
            var current = changed.GetValueOrDefault(document, startingCode.GetValueOrDefault(document, code));
            startingCode[document] = code;
            changedAtStop.Remove(document);
            RecordEdit(document, current);
        }
    }

    internal void End()
    {
        active = false;
        appliedEdits = false;
        foreach (var detach in unsubscribe) detach();
        unsubscribe.Clear();
        startingCode.Clear();
        changed.Clear();
        changedAtStop.Clear();
        editableModuleAtStop = null;
        offeredEdits = [];
    }

    /// <param name="paused">Whether the program is stopped.</param>
    /// <param name="edit">Whether the note is for an edit just made.</param>
    /// <param name="stop">The in-box engine's stop, when it is the one stopped.</param>
    /// <param name="savesOnResume">An external session stopped whose launch applies saved edits (#7616).</param>
    internal string? Note(bool paused, bool edit, StoppedInfo? stop = null, bool savesOnResume = false)
    {
        if (!active || (!edit && changed.Count == 0)) return null;
        var takesEdits = paused && (savesOnResume || stop is { TakesEditsOnResume: true });
        // Breakpoints are stale while running too, not only while paused: one set on the new text's line 42 never
        // fired, because the running code's line 42 is another procedure (#3191).
        var note = savesOnResume && paused
            ? " The project is paused. The debug adapter applies the saved sources when it resumes, so the next resume first saves"
                + " the modules edited at this stop, as Save does. A module from outside this computer that hasn't been allowed to"
                + " run is asked about first, and the resume waits for that answer; it is never answered through automation."
                + " A No, or a save that can't complete, leaves the program paused and says why in Immediate. "
            : stop is { TakesEditsOnResume: true } && paused
            ? " The project is paused. The engine takes edits made at this stop on resume. "
            : stop is { EditableLines: { } lines } at
            ? $" The project is paused at a compile error in {at.Module}."
                + $" A change to lines {lines.First} to {lines.Last} of {at.Module} only"
                + (lines.LineCountMayChange ? "" : ", whose line count stays the same,")
                + " is compiled when the run continues."
                // The range is the halt's. Only where the line count may change can it move before the next halt.
                + (lines.LineCountMayChange ? " Lines added or removed there move the end of that range." : "")
                + " If the runtime refuses it, as it does a change that alters code"
                + " outside those lines, the run stays paused and reports why it refused the edit."
                + " Any other change takes effect at the next run: stop_project ends this run, then start it again the same way. "
            : " The project is " + (paused ? "paused" : "running")
                + (appliedEdits ? ". It keeps its loaded code; " : ". It keeps the code it started with; ")
                + (edit ? "this change takes" : "a change made during the run takes")
                + " effect at the next run: stop_project ends this run, then start it again the same way. ";
        if (!takesEdits)
            note += (paused ? "The break location and breakpoints keep" : "Breakpoints keep")
                + " the running code's line numbers, so they may not match the new text until the next run.";
        if (changed.Count > 0)
            note += " Documents changed since the run started: "
                + string.Join(", ", changed.Keys.Select(d => d.Project.Name + "." + d.Name).OrderBy(n => n, StringComparer.Ordinal)) + ".";
        return note;
    }
}
