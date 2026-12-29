using System;
using System.ComponentModel;
using System.Windows.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Utils;

namespace HexIDE.Tools.LanguageServers;

/// <summary>
/// The status bar's word that a language server for the file in front couldn't start (#8539). The Language Servers window has
/// always said why, but a person had to know to look there: the file opened, the status bar said Ready, and there was no help.
/// </summary>
/// <remarks>
/// It stays for as long as that file is in front, and isn't one of the bar's passing messages: a server that failed isn't tried
/// again, so it's as true after ten minutes as after one. Files the server doesn't serve don't show it.
/// </remarks>
public sealed class LanguageServerNotice : ObservableObject
{
    private readonly ILanguageConnectionRegistry _registry;
    private readonly IDocumentDockService _documents;
    private readonly ILocalizationService _localization;

    // Taken here, on the UI thread, and not in the handlers: see LanguageServersToolViewModel, which does the same (#2530).
    private readonly Dispatcher _uiThread = Dispatcher.UIThread;
    private LanguageServerConnection? _failed;

    public LanguageServerNotice(ILanguageConnectionRegistry registry, IDocumentDockService documents, ILocalizationService localization,
        Action<string> showServer)
    {
        _registry = registry;
        _documents = documents;
        _localization = localization;
        ShowServerCommand = new DelegateCommand(() => { if (_failed is { } server) showServer(server.Id); });
        // The registry raises its event from transport threads.
        registry.ConnectionsChanged += (_, _) => OnUiThread(Refresh);
        documents.PropertyChanged += OnDocumentsChanged;
        localization.LanguageChanged += () => OnUiThread(() => OnPropertyChanged(nameof(Text)));
        Refresh();
    }

    /// <summary>Whether there is a server to speak of.</summary>
    public bool IsShown => _failed is not null;

    /// <summary>What the bar says, or empty.</summary>
    public string Text => _failed is { } server
        ? string.Format(_localization.GetString("Str.StatusBar.LanguageServerFailed"), LanguageServerMessageReporter.Flatten(server.DisplayName))
        : "";

    /// <summary>Opens the Language Servers window at the server.</summary>
    public ICommand ShowServerCommand { get; }

    private void OnDocumentsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(IDocumentDockService.ActiveDocument)) OnUiThread(Refresh);
    }

    private void OnUiThread(Action action)
    {
        if (_uiThread.CheckAccess()) action();
        else _uiThread.Post(action);
    }

    private void Refresh()
    {
        var failed = FailedFor(_documents.ActiveDocument);
        if (failed?.Id == _failed?.Id && failed?.DisplayName == _failed?.DisplayName) return;
        _failed = failed;
        OnPropertyChanged(nameof(IsShown));
        OnPropertyChanged(nameof(Text));
    }

    // The first in the order the registry picks in, where more than one failed.
    private LanguageServerConnection? FailedFor(BaseEditorWindowViewModel? document) =>
        ExtensionOf(document) is not { } extension ? null
            : _registry.Connections
                .Where(c => c.State == LanguageConnectionState.Failed && c.Kind == LanguageConnectionKind.LanguageServer
                    && c.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                .OrderByDescending(c => c.Priority).ThenBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

    // From the document itself, since a file whose only server failed was never opened with one.
    private static string? ExtensionOf(BaseEditorWindowViewModel? document) => document switch
    {
        // An editor that has no document yet has no address to ask for.
        CodeEditorViewModel { OpenDocument: not null } code => DocumentLanguage.ExtensionOf(code.GetDocumentUriPublic()),
        RelatedDocumentEditorViewModel carried => Path.GetExtension(carried.RelatedDocument?.AbsolutePath) is { Length: > 1 } extension ? extension : null,
        ArchiveDocumentViewModel entry => DocumentLanguage.ExtensionOf(entry.DocumentUri),
        _ => null,
    };
}
