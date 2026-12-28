using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using HexIDE.Forms.ViewModels;
using HexIDE.IO;
using Serilog;

namespace HexIDE.IDE;

/// <summary>
/// Surfaces externally-changed files that have unsaved edits via a single consolidated conflict dialog,
/// deferred until the HexIDE window is active (so the user is never yanked out of another app — VS2026
/// behaviour). Conflicts that arrive while the window is backgrounded (or while a dialog is already
/// showing) are queued and coalesced by member, so each project's copy of a shared file is asked about (#8741); the latest
/// disk state for one wins.
/// <para>All members run on the UI thread.</para>
/// </summary>
public sealed class ConflictGate
{
    private readonly IWindowManager windowManager;
    private readonly Func<IReadOnlyList<WatchedFileTarget>, Task> onReloadAll;
    private readonly Func<IReadOnlyList<WatchedFileTarget>, Task> onKeepAll;
    private readonly Func<Window?> mainWindow;

    private readonly Dictionary<object, WatchedFileTarget> pending = new();
    private readonly List<CarriedFileQuestion> questions = [];
    private bool showing;

    /// <summary>Whether a target that waited here has had its answer elsewhere meanwhile, and isn't asked about any more (#8538).</summary>
    internal Func<WatchedFileTarget, bool> IsAnswered { get; init; } = _ => false;

    /// <summary>Told which targets the dialog that opens now is about.</summary>
    internal Action<IReadOnlyList<WatchedFileTarget>> Asking { get; init; } = _ => { };

    /// <summary>Told that the dialog was closed with neither choice made (#8635).</summary>
    internal Action LeftUndecided { get; init; } = () => { };

    /// <summary>Whether something is to be said once every question has its answer, which can change it (#8587).</summary>
    internal Func<bool> HasMoreToSay { get; init; } = () => false;

    /// <summary>Says it, and leaves nothing more to say.</summary>
    internal Func<Task> SayIt { get; init; } = () => Task.CompletedTask;

    private bool subscribedToActivated;

    public ConflictGate(
        IWindowManager windowManager,
        Func<IReadOnlyList<WatchedFileTarget>, Task> onReloadAll,
        Func<IReadOnlyList<WatchedFileTarget>, Task> onKeepAll)
        : this(windowManager, onReloadAll, onKeepAll, MainWindow)
    {
    }

    internal ConflictGate(
        IWindowManager windowManager,
        Func<IReadOnlyList<WatchedFileTarget>, Task> onReloadAll,
        Func<IReadOnlyList<WatchedFileTarget>, Task> onKeepAll,
        Func<Window?> mainWindow)
    {
        this.windowManager = windowManager;
        this.onReloadAll = onReloadAll;
        this.onKeepAll = onKeepAll;
        this.mainWindow = mainWindow;
    }

    /// <summary>
    /// Queues conflicted targets, none included, and shows the dialog, or what's to be said, if the window is active and none is open.
    /// </summary>
    public void Enqueue(IReadOnlyList<WatchedFileTarget> conflicts)
    {
        foreach (var c in conflicts)
            pending[(object?)c.Form ?? (object?)c.Module ?? c.SourcePath.ToUpperInvariant()] = c; // the newest target wins
        TryShow();
    }

    /// <summary>
    /// Asks a carried file's question in the same dialog, and gives its answer (#8288). It's shown by a post, so files that changed
    /// together are asked about together.
    /// </summary>
    internal Task<CarriedFileQuestion.Answer> AskAsync(CarriedFileQuestion question)
    {
        questions.Add(question);
        Dispatcher.UIThread.Post(TryShow);
        return question.Answered;
    }

    private void TryShow()
    {
        if (showing || pending.Count == 0 && questions.Count == 0 && !HasMoreToSay())
            return;

        if (!MainWindowActive())
        {
            EnsureActivatedHook();
            Log.Debug("FileWatcher: {Count} conflict(s) deferred until the window is active", pending.Count + questions.Count);
            return;
        }

        var batch = pending.Values.Where(target => !IsAnswered(target)).ToList();
        pending.Clear();
        // A question that has nothing left to ask is answered by that, and its editor can then have another to put here.
        var waiting = questions.ToList();
        questions.Clear();
        var asked = waiting.Where(question => question.Show()).ToList();
        if (batch.Count + asked.Count == 0)
        {
            // Said once neither kind of question is left. One that was just put here has posted its own way back.
            if (questions.Count > 0 || !HasMoreToSay())
                return;
            showing = true;
            _ = SayAndGoOnAsync();
            return;
        }
        showing = true;
        Log.Information("FileWatcher: showing conflict dialog for {Count} file(s)", batch.Count + asked.Count);
        _ = ShowAndHandleAsync(batch, asked);
    }

    private async Task ShowAndHandleAsync(List<WatchedFileTarget> batch, List<CarriedFileQuestion> asked)
    {
        try
        {
            var vm = new FileConflictViewModel();
            foreach (var t in batch)
                vm.Add(DisplayName(t));
            // Two projects can carry one file, and each has its own edit to it.
            foreach (var question in asked.DistinctBy(question => question.Path, HostFilePath.Comparer))
                vm.Add(question.Name);

            Asking(batch);
            var decided = await windowManager.ShowDialog(vm);

            Log.Information("FileWatcher: conflict closed — {Choice} for {Count} file(s)",
                !decided ? "undecided" : vm.ReloadChosen ? "reload-all" : "keep-all", batch.Count + asked.Count);

            foreach (var question in asked)
                question.Give(!decided ? CarriedFileQuestion.Answer.None
                    : vm.ReloadChosen ? CarriedFileQuestion.Answer.Reload : CarriedFileQuestion.Answer.Keep);
            if (batch.Count == 0)
                return;
            if (!decided)
                LeftUndecided();
            else if (vm.ReloadChosen)
                await onReloadAll(batch);
            else
                await onKeepAll(batch);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "FileWatcher: conflict dialog handling failed");
        }
        finally
        {
            foreach (var question in asked)
                question.Give(CarriedFileQuestion.Answer.None);   // where the dialog failed: nothing waits for good
            showing = false;
            TryShow(); // flush anything queued while the dialog was open
        }
    }

    private async Task SayAndGoOnAsync()
    {
        try
        {
            await SayIt();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "FileWatcher: saying what came of a change failed");
        }
        finally
        {
            showing = false;
            TryShow();
        }
    }

    private static string DisplayName(WatchedFileTarget t) =>
        (t.Form?.Name ?? t.Module?.Name ?? Path.GetFileName(t.SourcePath)) + (t.SharingProject is { } project ? $" ({project})" : "");

    private static Window? MainWindow() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    // No desktop window (single-view / headless) → treat as active so the dialog shows immediately.
    // A minimized window counts as inactive even though Avalonia keeps IsActive == true for it.
    private bool MainWindowActive()
    {
        if (mainWindow() is not { } w)
            return true;
        return w.WindowState != WindowState.Minimized && w.IsActive;
    }

    private void EnsureActivatedHook()
    {
        if (subscribedToActivated)
            return;
        var window = mainWindow();
        if (window is null)
            return;
        window.Activated += OnMainWindowActivated;
        subscribedToActivated = true;
    }

    // Avalonia before 12.1.6 raised Activated before setting IsActive (#2881); 12.1.6 sets it first
    // (AvaloniaUI/Avalonia#22716). Posting TryShow keeps the check right in either order.
    private void OnMainWindowActivated(object? sender, EventArgs e) => Dispatcher.UIThread.Post(TryShow);
}
