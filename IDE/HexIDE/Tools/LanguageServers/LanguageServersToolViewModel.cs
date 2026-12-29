using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Threading;
using Dock.Model.Mvvm.Controls;
using HexIDE.Conversations;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Redaction;
using PropertyChanged.SourceGenerator;

namespace HexIDE.Tools.LanguageServers;

/// <summary>
/// One language and everything attached to it.
/// </summary>
/// <remarks>
/// Grouped by language rather than by protocol because that is the question people arrive with — "what have
/// I got for VB6, and is any of it working" — not "which of these speak LSP". It also makes one of the
/// failure modes structural instead of incidental: two servers claiming one language land adjacent, in
/// priority order, so "I cannot tell which one answered" is visible rather than deducible.
/// </remarks>
public sealed class LanguageServerGroupViewModel(string language, IReadOnlyList<LanguageServerRowViewModel> rows)
{
    /// <summary>The language id as configured. Not translated — it is an identifier the user wrote.</summary>
    public string Language { get; } = string.IsNullOrWhiteSpace(language) ? "(none)" : language;

    public IReadOnlyList<LanguageServerRowViewModel> Rows { get; } = rows;
}

/// <summary>
/// What is attached, what it claims, and whether it is working.
///
/// <para>
/// The registry has known all of this since it was written and nothing ever read it — before this,
/// <c>ILanguageConnectionRegistry</c> had exactly two references in the whole tree: the DI binding and the
/// class implementing it. Every failure mode on this seam presented identically, as nothing happening and
/// nothing saying why (hexide-io/HexIDE#259).
/// </para>
///
/// <para>
/// A <see cref="Document"/> rather than a docked <see cref="Tool"/>, and deliberately not an Options page:
/// Options is modal, and a surface you must close in order to open the file that provokes the failure you
/// are diagnosing is the wrong surface.
/// </para>
/// </summary>
public partial class LanguageServersToolViewModel : Document
{
    private readonly ILanguageConnectionRegistry _registry;
    private readonly ILocalizationService _localization;
    private readonly ConversationLog _capture;
    private readonly IEventBus _events;
    private readonly Pseudonymiser _pseudonyms;
    private readonly IProjectManager? _projects;
    private readonly HashSet<string> _pendingOutput = new(StringComparer.Ordinal);

    // Taken when the window is built, on the UI thread, rather than asked for by the handlers below. They run on
    // transport and RPC threads, and asking Dispatcher.UIThread there while it is cleared makes that thread the UI
    // thread. Avalonia.Headless clears it as each test is set up, so an earlier test's connection hung the run (#2530).
    private readonly Dispatcher _uiThread = Dispatcher.UIThread;

    internal event Action? LanguageChanged;

    public ObservableCollection<LanguageServerGroupViewModel> Groups { get; } = [];
    public ObservableCollection<LanguageServerConfigProblem> Problems { get; } = [];

    /// <summary>What is worth knowing but isn't a mistake, so it isn't listed as one (#8539): a command or an address that is new to
    /// HexIDE, its own server's on the first start among them, and a server somebody switched off.</summary>
    public ObservableCollection<LanguageServerConfigProblem> Notices { get; } = [];

    private readonly LanguageServerEditorStore? _editorStore;
    private readonly ILspWorkspace? _workspace;
    private readonly LanguageServerTrial? _trial;
    public ObservableCollection<LanguageServerDefinitionViewModel> Definitions { get; } = [];
    [Notify] private LanguageServerEditorViewModel? editor;

    [RelayCommand]
    private void AddServer() => OpenEditor(null, false);

    private void OpenEditor(string? id, bool customise)
    {
        if (_editorStore is null) return;
        try
        {
            Editor = new LanguageServerEditorViewModel(_editorStore, _localization, _workspace, id, customise, () =>
            {
                Editor = null;
                RefreshDefinitions();
                if (Wanted is not null) WantedChanged?.Invoke();
            });
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            RefreshDefinitions();
        }
    }

    private void RefreshDefinitions()
    {
        if (_editorStore is null) return;
        var existing = Definitions.ToDictionary(row => row.Id, StringComparer.Ordinal);
        Definitions.Clear();
        try
        {
            _editorStore.Load();
            var text = _editorStore.Read();
            var userIds = _editorStore.UserIds(text);
            foreach (var id in _editorStore.Defaults.Select(e => e.Id!).Concat(userIds).Distinct(StringComparer.Ordinal))
            {
                var user = userIds.Contains(id);
                if (existing.TryGetValue(id, out var row))
                {
                    row.UpdateSource(user);
                    Definitions.Add(row);
                }
                else
                {
                    Definitions.Add(new LanguageServerDefinitionViewModel(id, user,
                        new HexIDE.Utils.DelegateCommand(() => OpenEditor(id, !Definitions.Single(row => row.Id == id).IsUser)),
                        _localization, () => TestDefinitionAsync(id), _events));
                }
            }
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or System.IO.IOException
            or UnauthorizedAccessException or InvalidOperationException)
        {
            // The loader owns both the diagnostic wording and its location information.
            AddProblems(_editorStore.Load().Problems);
        }
    }

    public override bool OnClose()
    {
        if (!base.OnClose()) return false;
        foreach (var row in Definitions) row.ClearResult();
        return true;
    }

    private async Task<LanguageServerTrialResult?> TestDefinitionAsync(string id)
    {
        if (_editorStore is null || _trial is null || !Definitions.Any(row => row.Id == id)) return null;
        var entry = _editorStore.Load().Entries.FirstOrDefault(entry => entry.Id == id);
        return entry is null ? null : await _trial.RunAsync(entry);
    }

    [Notify] private bool hasProblems;
    [Notify] private bool hasNotices;
    [Notify] private bool hasNoServers;

    /// <summary>
    /// Whether a server that has not started yet will keep bodies from its first frame.
    /// </summary>
    /// <remarks>
    /// <b>The one arming question a per-row toggle cannot answer.</b> A server starts on the first document
    /// of a language it claims, so the connection a person most wants to arm — the one that has not run
    /// yet — has no row to tick. That is the same gap the launch flag fills, and the launch flag is no use
    /// to somebody already running.
    ///
    /// <para>
    /// It governs new connections only. Turning it on is not a claim about what has already been recorded,
    /// and turning it off must not disarm a server somebody armed deliberately.
    /// </para>
    /// </remarks>
    [Notify] private bool armsFutureServers;

    /// <summary>Opens the protocol inspector on everything, from the header.</summary>
    /// <remarks>
    /// Always present, unlike anything else on this window: the inspector never opens itself — a window
    /// that appears uninvited is one people learn to close reflexively — so it has to be one action from
    /// where trouble is reported, and this is where trouble is reported.
    /// </remarks>
    public System.Windows.Input.ICommand ShowAllMessagesCommand { get; }

    /// <summary>
    /// The language servers whose route lets them offer AI Chat tools, running or not, with what their entries say: what
    /// Options → AI Chat Tools lists for the person to choose over (#4257).
    /// </summary>
    internal IReadOnlyList<HexIDE.Lsp.ServerChatToolsCandidate> ChatToolsCandidates() =>
        _registry.Connections.Where(c => c.ChatTools is not null)
            .Select(c => new HexIDE.Lsp.ServerChatToolsCandidate(c.Id, c.DisplayName, c.Origin, c.ChatTools!.Value))
            .ToList();

    public LanguageServersToolViewModel(
        ILanguageConnectionRegistry registry, ILocalizationService localization, ConversationLog capture,
        IEventBus events, Pseudonymiser pseudonyms, IProjectManager? projects = null,
        LanguageServerEditorStore? editorStore = null, ILspWorkspace? workspace = null)
        : this(registry, localization, capture, events, pseudonyms, projects, editorStore, workspace, null)
    {
    }

    internal LanguageServersToolViewModel(
        ILanguageConnectionRegistry registry, ILocalizationService localization, ConversationLog capture,
        IEventBus events, Pseudonymiser pseudonyms, IProjectManager? projects,
        LanguageServerEditorStore? editorStore, ILspWorkspace? workspace, LanguageServerTrial? trial)
    {
        _registry = registry;
        _localization = localization;
        _capture = capture;
        _events = events;
        _pseudonyms = pseudonyms;
        _projects = projects;
        _editorStore = editorStore;
        _workspace = workspace;
        _trial = trial;

        ShowAllMessagesCommand = new HexIDE.Utils.DelegateCommand(
            () => _events.Publish(new OpenProtocolInspectorEvent()));

        localization.BindTitle(this, "Str.Tool.LanguageServers.Title");
        CanClose = true;
        CanFloat = false;

        armsFutureServers = capture.ArmsEveryConnection;

        _localization.LanguageChanged += OnLanguageChanged;
        _registry.ConnectionsChanged += OnConnectionsChanged;
        _capture.ArmingChanged += OnArmingChanged;
        _capture.Output.Changed += OnOutputChanged;
        Refresh();
        RefreshDefinitions();
    }

    /// <summary>
    /// Brings the toggles back in step when something other than this window armed a connection.
    /// </summary>
    /// <remarks>
    /// <b>Not a rebuild, unlike every other change this window reacts to.</b> A rebuild here would replace
    /// the checkbox under the pointer that was just clicked, and arming is the one thing on this window a
    /// person interacts with. The rows are told to re-read instead, which is safe precisely because the
    /// property reads through to the capture and holds no copy.
    /// </remarks>
    private void OnArmingChanged(object? sender, string? connectionId)
    {
        // Arming can come from the automation server's thread, and everything below touches a view.
        if (_uiThread.CheckAccess()) Apply();
        else _uiThread.Post(Apply);

        void Apply()
        {
            // Set before the rows, and a no-op when it already agrees, so this cannot loop back through
            // the property's own setter.
            ArmsFutureServers = _capture.ArmsEveryConnection;

            foreach (var group in Groups)
            {
                foreach (var row in group.Rows)
                {
                    if (connectionId is null || string.Equals(row.Id, connectionId, StringComparison.Ordinal))
                        row.ArmingChanged();
                }
            }
        }
    }

    private void OnOutputChanged(object? sender, string connectionId)
    {
        lock (_pendingOutput)
        {
            var alreadyQueued = _pendingOutput.Count > 0;
            _pendingOutput.Add(connectionId);
            if (alreadyQueued) return;
        }
        // A noisy server must not queue one dispatcher job for every line.
        _uiThread.Post(() =>
        {
            string[] changed;
            lock (_pendingOutput)
            {
                changed = [.. _pendingOutput];
                _pendingOutput.Clear();
            }
            foreach (var row in Groups.SelectMany(g => g.Rows))
                if (changed.Contains(row.Id)) row.OutputChanged();
        });
    }

    private void OnLanguageChanged()
    {
        if (_uiThread.CheckAccess()) Apply();
        else _uiThread.Post(Apply);

        void Apply()
        {
            foreach (var row in Groups.SelectMany(g => g.Rows)) row.LanguageChanged();
            RefreshProblems();
            Editor?.LanguageChanged();
            foreach (var row in Definitions) row.LanguageChanged();
            LanguageChanged?.Invoke();
        }
    }

    private void OnArmsFutureServersChanged() => _capture.ArmsEveryConnection = ArmsFutureServers;

    private void OnConnectionsChanged(object? sender, EventArgs e)
    {
        // The registry raises this from transport and RPC callbacks, which are not the UI thread.
        if (_uiThread.CheckAccess()) Refresh();
        else _uiThread.Post(Refresh);
    }

    /// <summary>
    /// Rebuilds every row. Wholesale rather than differentially, because a connection is a value: patching
    /// one in place is how a view ends up showing a state and a capability set that never coexisted, which
    /// is the exact defect the projection fix in #318 removed one layer down.
    /// </summary>
    private void Refresh()
    {
        Groups.Clear();

        var rows = _registry.Connections
            .Select(c => (Connection: c,
                          Row: new LanguageServerRowViewModel(c, _localization, _capture, _events, _registry)))
            .ToList();

        // Highest priority first within a language: that is the order the registry itself picks in, for the
        // features where exactly one server can answer, so the list reads as the ranking it actually is.
        foreach (var group in rows
            .GroupBy(r => r.Connection.LanguageId ?? "")
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            Groups.Add(new LanguageServerGroupViewModel(
                group.Key,
                group.OrderByDescending(r => r.Connection.Priority)
                     .ThenBy(r => r.Connection.Id, StringComparer.OrdinalIgnoreCase)
                     .Select(r => r.Row)
                     .ToList()));
        }

        RefreshProblems();
        HasNoServers = Groups.Count == 0;
    }

    private void RefreshProblems()
    {
        Problems.Clear();
        Notices.Clear();
        AddProblems(_registry.ConfigurationProblems);
    }

    private void AddProblems(IEnumerable<LanguageServerConfigProblem> problems)
    {
        foreach (var problem in problems) AddProblem(problem);
        HasProblems = Problems.Count > 0;
        HasNotices = Notices.Count > 0;
    }

    // Each once: the file is read when HexIDE starts and again for this window, and both name the same mistake (#8539).
    private void AddProblem(LanguageServerConfigProblem problem)
    {
        var key = problem.Code == "NoServers"
            ? "Str.Tool.LanguageServers.None"
            : $"Str.Tool.LanguageServers.Problem.{problem.Code}";
        var shown = problem.Code is null ? problem : problem with
        {
            Message = string.Format(CultureInfo.InvariantCulture, _localization.GetString(key), problem.Arguments),
        };
        // Some texts don't say which entry they're about, such as the one for a missing field.
        if (shown.EntryId is { Length: > 0 } id && !problem.Arguments.Contains(id) && !shown.Message.Contains($"'{id}'", StringComparison.Ordinal))
            shown = shown with { Message = $"{id}: {shown.Message}" };
        var list = shown.Kind is LanguageServerConfigProblemKind.UnseenCommand or LanguageServerConfigProblemKind.Disabled ? Notices : Problems;
        if (!list.Any(p => p.EntryId == shown.EntryId && p.Message == shown.Message)) list.Add(shown);
    }

    /// <summary>The status bar's word for a server that couldn't start (#8539).</summary>
    internal LanguageServerNotice NoticeFor(IDocumentDockService documents, Action<string> showServer) =>
        new(_registry, documents, _localization, showServer);

    /// <summary>The server whose card the window is to bring to the top, until a view has done so.</summary>
    internal string? Wanted { get; private set; }

    internal event Action? WantedChanged;

    /// <summary>Brings a server's card to the top of the window, as soon as the window shows.</summary>
    internal void ShowServer(string id)
    {
        Wanted = id;
        WantedChanged?.Invoke();
    }

    internal void Shown() => Wanted = null;

    /// <summary>
    /// The whole window as plain text — the deliverable for the case this exists to serve, which is telling
    /// whoever wrote a server what HexIDE observed, without them having to install HexIDE.
    /// </summary>
    /// <summary>
    /// The whole window as text, pseudonymised, ready for the clipboard.
    /// </summary>
    /// <remarks>
    /// A property rather than something composed inside a click handler, so what gets copied can be
    /// asserted on by a test and read by an automation client — neither of which can read a clipboard.
    /// Recomposed on every read: the window rebuilds wholesale on any registry event, and a cached report
    /// would describe whichever state it was built in.
    /// </remarks>
    public string ReportText => ToReportText(new ConversationRedactor(_pseudonyms));

    /// <param name="redactor">
    /// Required, with no default. This text exists to be sent to somebody who does not have HexIDE, so
    /// there is no caller for whom unredacted would be the right answer, and a defaulted parameter is how
    /// one appears later by accident.
    /// </param>
    public string ToReportText(ConversationRedactor redactor)
    {
        foreach (var project in _projects?.LoadedProjects ?? [])
        {
            if (project.WorkingDirectory is { Length: > 0 } directory) redactor.AddWorkspaceRoot(directory);
            if (project.AbsolutePath is { Length: > 0 } file && System.IO.Path.GetDirectoryName(file) is { } folder)
                redactor.AddWorkspaceRoot(folder);
        }
        foreach (var connection in _registry.Connections)
            if (connection.WorkspaceRootUri is { Length: > 0 } root) redactor.AddWorkspaceRoot(root);

        var lines = new List<string>();
        foreach (var group in Groups)
        {
            lines.Add(group.Language);
            foreach (var row in group.Rows)
            {
                lines.Add(row.ToReportText(redactor));
                lines.Add("");
            }
        }

        if (HasProblems || HasNotices)
        {
            lines.Add(_localization.GetString("Str.Tool.LanguageServers.Problems"));
            foreach (var p in Problems.Concat(Notices))
            {
                // A configuration problem quotes the file that caused it, which is a path on this machine.
                var message = redactor.Body(p.Message);
                var prefix = p.EntryId is { Length: > 0 } id && !message.StartsWith(id + ": ", StringComparison.Ordinal) ? id + ": " : "";
                lines.Add($"  [{p.Kind}] {prefix}{message}");
            }
        }

        return string.Join(Environment.NewLine, lines);
    }
}
