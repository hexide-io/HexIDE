using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Utils;
using PropertyChanged.SourceGenerator;
using Serilog;

namespace HexIDE.Printing;

/// <summary>
/// The documents a run printed, as the IDE saves, checks and lists them in a bar above its status bar (#7107, the Printer
/// design's decision 3, task 3.6). The program host hands the run's engine this folder and passes on each report.
/// </summary>
/// <remarks>
/// <para>The folder is <c>Printouts</c> in the person's documents folder, pinned once a run, at its first <c>EndDoc</c>, and
/// refused if it's a link. A run that never prints makes and holds nothing. A second ask in the same run gets the same
/// answer, so an engine that asks again can't make the IDE let go of what it holds.</para>
/// <para>A folder chosen in Options (task 3.6b) must be on this computer's own drives, which is asked of its path alone,
/// touching nothing, at the run's start (#5920's rule). Only a local one has its identity read then, and is checked against
/// HexIDE's profile folders and pinned at the first <c>EndDoc</c>, so a run that never prints contacts no other computer,
/// whatever a settings file names. It's used as chosen, a link included, but must still be the folder it was at the start.
/// One that didn't exist then mustn't be a link at the first <c>EndDoc</c>.</para>
/// <para>A report names a file and nothing more, and is untrusted: <see cref="PrintedDocumentList"/> checks it, and Open and
/// Show in folder hand over the path the IDE rebuilt. The list, and the folder it holds, stay until the next run prints,
/// or until every entry is dismissed once the run has ended.</para>
/// <para>The bar is part of the IDE's own window, so showing it activates nothing: a running form gets no
/// <c>Deactivate</c> from it.</para>
/// </remarks>
public sealed partial class PrintedDocumentsViewModel : ObservableObject
{
    /// <summary>The folder's name in the documents folder. The runtime's made programs use the same name.</summary>
    internal const string DefaultFolderName = "Printouts";

    private static readonly TimeSpan StatusTime = TimeSpan.FromSeconds(10);

    private readonly object gate = new();
    private readonly ILocalizationService localization;
    private readonly IStatusBarService statusBar;
    private readonly ISettingsService settings;
    private PrintedDocumentList? list;
    private Choice? chosen;
    private bool askedThisRun;
    private bool runEnded = true;
    private string? latestThisRun;

    [Notify] private string? refusal;

    public PrintedDocumentsViewModel(ILocalizationService localization, IStatusBarService statusBar,
        ISettingsService settings)
    {
        this.localization = localization;
        this.statusBar = statusBar;
        this.settings = settings;
        DismissAllCommand = new DelegateCommand(DismissAll);
        Documents.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsVisible));
            OnPropertyChanged(nameof(HasDocuments));
        };
    }

    /// <summary>The person's documents folder; a test points it elsewhere.</summary>
    internal Func<string?> DocumentsFolder { get; init; } =
        () => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    /// <summary>Makes the list for a pinned folder; a test records the launches instead of starting anything.</summary>
    internal Func<PinnedFolder, PrintedDocumentList> MakeList { get; init; } =
        folder => new PrintedDocumentList(folder, message => Log.Warning("{PrintedDocuments}", message));

    /// <summary>Reads a chosen folder's identity at the run's start; a test records what was read.</summary>
    internal Func<string, FileIdentity?> IdentifyFolder { get; init; } = PinnedFolder.Identify;

    /// <summary>The listed documents, the latest first.</summary>
    public ObservableCollection<PrintedDocumentEntry> Documents { get; } = [];

    public bool IsVisible => Documents.Count > 0 || Refusal is not null;

    /// <summary>Whether anything is listed: the heading names saved documents, so a refusal alone shows without it.</summary>
    public bool HasDocuments => Documents.Count > 0;

    /// <summary>Whether a printed-documents folder is pinned and held now.</summary>
    internal bool HoldsFolder
    {
        get
        {
            lock (gate)
                return list is not null;
        }
    }

    public ICommand DismissAllCommand { get; }

    /// <summary>What the status bar says once the run has ended, if the run printed.</summary>
    internal string? StatusAfterRun
    {
        get
        {
            lock (gate)
                return latestThisRun is { } name ? Format("Str.StatusBar.DocumentPrinted", name) : null;
        }
    }

    /// <summary>A run has started: its first <c>EndDoc</c> pins the folder again. The last run's list stays until then.</summary>
    internal void RunStarted()
    {
        var choice = Choose(settings.PrintedDocumentsFolder, identify: true);
        lock (gate)
        {
            askedThisRun = false;
            runEnded = false;
            latestThisRun = null;
            chosen = choice;
        }
    }

    // The folder chosen in Options, as the run takes it. Whether it's local is asked of the path alone, before anything
    // touches it; a local one's identity is read when the run starts, so a folder swapped before the first EndDoc is refused.
    private Choice? Choose(string? folder, bool identify)
    {
        if (string.IsNullOrWhiteSpace(folder))
            return null;
        if (!Path.IsPathFullyQualified(folder) || !HexIDE.IO.LocalPath.IsLocal(folder))
            return new Choice(folder, Local: false, AtStart: null, Unreadable: null);
        if (!identify)
            return new Choice(folder, Local: true, AtStart: null, Unreadable: null);
        try
        {
            return new Choice(folder, Local: true, IdentifyFolder(folder), Unreadable: null);
        }
        catch (PrintedDocumentsFolderException ex)
        {
            return new Choice(folder, Local: true, AtStart: null, ex.Message);
        }
    }

    private sealed record Choice(string Folder, bool Local, FileIdentity? AtStart, string? Unreadable);

    /// <summary>The run has ended: the folder is let go now if nothing is listed, otherwise once everything is dismissed.</summary>
    internal void RunEnded()
    {
        lock (gate)
            runEnded = true;
        OnUi(ReleaseIfDone);
    }

    /// <summary>
    /// The folder for this run's printed documents, as <see cref="IProgramHost.PrintedDocumentsFolder"/> answers it. The
    /// first ask in a run pins it and replaces the last run's list; a refused folder is null, and the bar says so.
    /// </summary>
    internal string? FolderForRun()
    {
        PrintedDocumentList? previous;
        string? path = null;
        string? refused = null;
        lock (gate)
        {
            if (askedThisRun)
                return list?.FolderPath;
            askedThisRun = true;
            previous = list;
            list = null;
            // A run that wasn't started through the main window takes the setting now, unread, and so as strictly as a
            // folder that didn't exist at the start.
            var choice = chosen ?? Choose(settings.PrintedDocumentsFolder, identify: false);
            string? folder;
            if (choice is not null)
                folder = choice.Folder;
            else
            {
                var documents = DocumentsFolder();
                folder = string.IsNullOrEmpty(documents) ? null : Path.Join(documents, DefaultFolderName);
            }
            try
            {
                if (folder is null)
                    throw new PrintedDocumentsFolderException("There's no documents folder for printed documents");
                // Asked again here, of the path alone, before the profile check walks it: a folder above the chosen one could
                // have been swapped for a link to a share since the run started, and that walk would contact the share
                // (measured, #7357). LocalPath follows a link as text, and asks its target nothing until it's known local.
                if (choice is { Local: false } || choice is not null && !HexIDE.IO.LocalPath.IsLocal(choice.Folder))
                {
                    Log.Warning("A running program's printing was refused: the folder chosen in Options, {Folder}, isn't "
                                + "on this computer's own drives", choice.Folder);
                    refused = Format("Str.PrintedDocuments.FolderNotLocal", choice.Folder);
                }
                else if (choice is { Unreadable: { } unreadable })
                    throw new PrintedDocumentsFolderException(unreadable);
                else if (choice is not null
                         && ProfileFolder.Refusal(choice.Folder, ProfileFolder.PrintedDocuments) is { } inProfile)
                    throw new PrintedDocumentsFolderException(inProfile);
                else
                {
                    list = MakeList(choice is not null
                        ? PinnedFolder.PinChosen(choice.Folder, choice.AtStart)
                        : PinnedFolder.Pin(folder, refuseLink: true));
                    path = list.FolderPath;
                }
            }
            catch (PrintedDocumentsFolderException ex)
            {
                Log.Warning(ex, "A running program's printing was refused: {Reason}", ex.Message);
                refused = Format("Str.PrintedDocuments.FolderRefused", folder ?? DefaultFolderName);
            }
        }
        OnUi(() =>
        {
            Documents.Clear();
            Refusal = refused;
            previous?.Dispose();
        });
        return path;
    }

    /// <summary>
    /// A document the run's engine reports, as <see cref="IProgramHost.DocumentPrinted"/> passes it on. It's listed only
    /// if this run's list accepts it; anything else is ignored and logged.
    /// </summary>
    internal void Printed(PrintedDocumentReport report)
    {
        PrintedDocumentList? current;
        lock (gate)
            current = list;
        if (current is null)
        {
            Log.Warning("Ignored printed document {Name}: no printed-documents folder is held for this run",
                PrintedDocumentNames.Quoted(report.Name));
            return;
        }
        if (current.Accept(report.Name) is not { } document)
            return;
        var details = report.Copies > 1
            ? Format("Str.PrintedDocuments.PagesCopies", report.Pages, report.Copies)
            : Format("Str.PrintedDocuments.Pages", report.Pages);
        var entry = new PrintedDocumentEntry(this, current, document, details);
        lock (gate)
            latestThisRun = document.Name;
        OnUi(() =>
        {
            lock (gate)
                if (!ReferenceEquals(list, current))
                    return;   // the next run replaced this list, and released the document with it
            Documents.Insert(0, entry);
            statusBar.SetTemporaryMessage(Format("Str.StatusBar.DocumentPrinted", document.Name), StatusTime);
        });
    }

    internal void Open(PrintedDocumentEntry entry)
    {
        if (!entry.List.Open(entry.Document))
            statusBar.SetTemporaryMessage(Format("Str.PrintedDocuments.NotOpened", entry.Name), StatusTime);
    }

    internal void ShowInFolder(PrintedDocumentEntry entry)
    {
        if (!entry.List.ShowInFolder(entry.Document))
            statusBar.SetTemporaryMessage(Format("Str.PrintedDocuments.NotShown", entry.Name), StatusTime);
    }

    internal void Dismiss(PrintedDocumentEntry entry)
    {
        entry.List.Dismiss(entry.Document);
        Documents.Remove(entry);
        ReleaseIfDone();
    }

    private void DismissAll()
    {
        foreach (var entry in Documents)
            entry.List.Dismiss(entry.Document);
        Documents.Clear();
        Refusal = null;
        ReleaseIfDone();
    }

    // On the UI thread. Once the run has ended and nothing is listed, the folder is let go, so a run that printed doesn't
    // stop the documents folder being renamed after its last entry is dismissed.
    private void ReleaseIfDone()
    {
        PrintedDocumentList? released = null;
        lock (gate)
        {
            if (runEnded && Documents.Count == 0 && list is not null)
            {
                released = list;
                list = null;
            }
        }
        released?.Dispose();
        OnPropertyChanged(nameof(IsVisible));
    }

    private void OnRefusalChanged(string? oldValue, string? newValue) => OnPropertyChanged(nameof(IsVisible));

    private string Format(string key, params object?[] args) => string.Format(localization.GetString(key), args);

    private static void OnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
            action();
        else
            Dispatcher.UIThread.Post(action);
    }
}

/// <summary>One listed document: its checked name, its pages and copies, and what the bar can do with it.</summary>
public sealed class PrintedDocumentEntry
{
    internal PrintedDocumentEntry(PrintedDocumentsViewModel owner, PrintedDocumentList list, PrintedDocument document,
        string details)
    {
        List = list;
        Document = document;
        Details = details;
        OpenCommand = new DelegateCommand(() => owner.Open(this));
        ShowInFolderCommand = new DelegateCommand(() => owner.ShowInFolder(this));
        DismissCommand = new DelegateCommand(() => owner.Dismiss(this));
    }

    internal PrintedDocumentList List { get; }

    internal PrintedDocument Document { get; }

    /// <summary>The file's name, as the list checked it.</summary>
    public string Name => Document.Name;

    public string Details { get; }

    public ICommand OpenCommand { get; }

    public ICommand ShowInFolderCommand { get; }

    public ICommand DismissCommand { get; }
}
