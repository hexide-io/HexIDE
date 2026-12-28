using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Collections.Generic;
using HexIDE.Runtime.Debugging;

namespace HexIDE.IDE;

public record EditorTokenColors(
    [property: JsonPropertyName("foreground")] string? Foreground = null,
    [property: JsonPropertyName("background")] string? Background = null);

public record WindowData(string State, int X, int Y, int Width, int Height)
{
    public static WindowData Default => new("Maximized", 100, 100, 1280, 800);
}

/// <summary>
/// Persistent IDE settings (Tools > Options).
/// Implementations store values between sessions (e.g. JSON file).
/// Raises <see cref="PropertyChanged"/> so consumers can react to changes.
/// </summary>
public interface ISettingsService : INotifyPropertyChanged
{
    // ── Editor tab ──────────────────────────────────────────────

    /// <summary>
    /// When true, new modules/forms start with <c>Option Explicit</c>.
    /// </summary>
    bool RequireVariableDeclaration { get; set; }

    /// <summary>
    /// Show IntelliSense completion list automatically.
    /// </summary>
    bool AutoListMembers { get; set; }

    /// <summary>Allow a typed letter to open a completion list.</summary>
    bool ListMembersAsYouType { get; set; }
    bool LinkedEditing { get; set; }

    /// <summary>
    /// Show hover / Quick Info tooltips automatically.
    /// </summary>
    bool AutoQuickInfo { get; set; }

    /// <summary>
    /// Automatically indent new lines to match the previous line.
    /// </summary>
    bool AutoIndent { get; set; }

    /// <summary>
    /// Number of spaces per indentation level (1–32).
    /// </summary>
    int TabWidth { get; set; }
    string EditorFontFamily { get; set; }
    double EditorFontSize { get; set; }

    /// <summary>Per-theme lexical colours. Getters and setters use detached snapshots.</summary>
    Dictionary<string, Dictionary<string, EditorTokenColors>> EditorColorOverrides { get; set; }

    /// <summary>
    /// Per language server, by its id: whether AI Chat may use the tools it offers, as <c>on</c>, <c>ask</c> or <c>off</c>,
    /// over what the server's own entry says (#4257). A server with no value here follows its entry. Getters and setters use
    /// detached snapshots.
    /// </summary>
    [SecurityGrant]
    Dictionary<string, string> ServerChatTools { get; set; }

    /// <summary>Remove a theme's overrides, or just one token's overrides.</summary>
    void ResetEditorColors(string theme, string? token = null);

    /// <summary>
    /// Apply LSP formatting (keyword casing + indentation) on Ctrl+S. Off unless it's chosen, because it changes lines nobody
    /// edited (#8260).
    /// </summary>
    bool FormatOnSave { get; set; }

    // ── General tab ─────────────────────────────────────────────

    /// <summary>
    /// Show the dot grid on the form designer canvas.
    /// </summary>
    bool ShowGrid { get; set; }

    /// <summary>
    /// Horizontal grid spacing in pixels.
    /// </summary>
    int GridWidth { get; set; }

    /// <summary>
    /// Vertical grid spacing in pixels.
    /// </summary>
    int GridHeight { get; set; }

    /// <summary>
    /// Snap control edges to the grid when moving/resizing.
    /// </summary>
    bool AlignToGrid { get; set; }

    // ── Environment tab ─────────────────────────────────────────

    /// <summary>
    /// Show the New Project dialog when the IDE starts.
    /// </summary>
    bool PromptForProjectOnStartup { get; set; }

    /// <summary>
    /// Start automation when the IDE starts, as <c>--automation</c> does for one launch (#6844). Off by default. HexIDE.Desktop
    /// reads it once, at startup, and never again in that session: a change takes effect at the next launch.
    /// </summary>
    [SecurityGrant(true)]
    bool StartAutomation { get; set; }

    /// <summary>
    /// Name of the active IDE chrome theme (e.g. "Classic", "Dark").
    /// </summary>
    string ActiveTheme { get; set; }

    /// <summary>
    /// Id of the look the IDE's chrome starts with (e.g. <c>"hexide.basic/retro"</c>), or empty for the core look (#7491). Read
    /// once, at start-up. An id nothing installed and trusted offers selects nothing, and the core look is used.
    /// </summary>
    string ActiveLook { get; set; }

    /// <summary>
    /// Name of the active keyboard shortcut pack (e.g. "Default", "VB6").
    /// </summary>
    string ActiveKeymap { get; set; }

    /// <summary>
    /// Id of the active IDE-chrome language pack. <c>"system"</c> (the default) follows the OS UI
    /// culture each launch; a specific pack id (e.g. <c>"en"</c>) pins that language. A pack-selector
    /// string only — deliberately decoupled from thread culture (see <c>LocalizationService</c>), so it
    /// never disturbs the invariant-culture lock that keeps VB6 number parsing stable.
    /// </summary>
    string ActiveLanguage { get; set; }

    /// <summary>
    /// Permits loading add-in packages whose signature is missing or invalid. <b>Gated by developer
    /// mode</b>: it has no effect unless the session was launched with <c>--developer-mode</c>
    /// (see <c>IDeveloperModeService</c>). Off by default; editable only via the Developer options page.
    /// </summary>
    [SecurityGrant(true)]
    bool LoadUnsignedAddins { get; set; }

    /// <summary>
    /// When true (the default), the IDE watches loaded component files (<c>.frm/.ctl/.pag/.bas/.cls</c>)
    /// and reloads them when they change on disk outside the IDE — silently when there are no unsaved
    /// edits, or via a conflict dialog when there are. When false, the file watcher is inert.
    /// </summary>
    bool ReloadFilesChangedOutsideIde { get; set; }

    /// <summary>Which handled errors halt in the IDE debugger.</summary>
    ErrorTrapping ErrorTrapping { get; set; }

    // ── Toolbar visibility ──────────────────────────────────────────

    /// <summary>Standard toolbar (VB6 default: visible).</summary>
    bool IsStandardToolbarVisible { get; set; }

    /// <summary>Edit toolbar (VB6 default: hidden).</summary>
    bool IsEditToolbarVisible { get; set; }

    /// <summary>Debug toolbar (VB6 default: hidden).</summary>
    bool IsDebugToolbarVisible { get; set; }

    /// <summary>Form Editor toolbar (VB6 default: hidden).</summary>
    bool IsFormEditorToolbarVisible { get; set; }

    // ── Editor extras ───────────────────────────────────────────────

    /// <summary>Show the code-editor minimap (default: visible).</summary>
    bool IsMinimapVisible { get; set; }
    bool RDCoreWin64OnlySetOnWindows { get; set; }
    bool ShowInlayHints { get; set; }
    bool ShowInlineValues { get; set; }
    bool ShowCodeLenses { get; set; }

    /// <summary>Ask the language servers about the line the caret rests on, and show a lightbulb where one has a quick fix.</summary>
    bool ShowQuickFixBulb { get; set; }
    bool ColorBracketsByDepth { get; set; }

    bool ShowIndentGuides { get; set; }

    /// <summary>Pin enclosing block headers above the code while scrolling.</summary>
    bool IsStickyScrollEnabled { get; set; }

    /// <summary>Maximum pinned headers, from outermost inward (1–10).</summary>
    int StickyScrollDepth { get; set; }

    // ── Window state ────────────────────────────────────────────

    /// <summary>
    /// Window position, size, and state for the next launch.
    /// </summary>
    WindowData Window { get; set; }

    /// <summary>
    /// The user's own settings for a server, or null. A profile's aren't among them.
    /// </summary>
    JsonElement? GetLanguageServerSettings(string id);

    /// <summary>
    /// The profile's settings for a server, as far as its add-in names them by the JSON Pointers in <paramref name="named"/>.
    /// Null when the profile has none for it.
    /// </summary>
    ProfileServerSettings? GetProfileLanguageServerSettings(string id, IReadOnlyCollection<string> named);
    bool HasLanguageServerSettings(string id);
    /// <summary>Stores a user object and raises PropertyChanged for LanguageServerSettings.</summary>
    void SetLanguageServerSettings(string id, JsonElement settings);
    void RemoveLanguageServerSettings(string id);

    // ── Language server ─────────────────────────────────────────


    /// <summary>
    /// URL of a HexIDE-root-signed add-in revocation list. With any add-in package installed, first-party included
    /// (#5572), it is fetched at startup and then hourly while HexIDE runs, read afresh each time (#5577)
    /// (the list at <c>&lt;url&gt;</c>, its signature at <c>&lt;url&gt;.sig</c>) with a short timeout and
    /// merged by freshest-validly-signed-wins. Defaults to https://hexide.io/revocations.json;
    /// null resets to that default; empty = bundled floor + cache only, no fetch.
    /// </summary>
    [SecurityGrant]
    string? RevocationListUrl { get; set; }

    /// <summary>
    /// The folder a program run in the IDE saves its printed documents in, or null for <c>Printouts</c> in the Documents
    /// folder (#7107). It must be on this computer's own drives: a network folder is refused at the run's first
    /// <c>EndDoc</c>, before anything touches it, since even checking one contacts the computer it names. So is a folder
    /// in HexIDE's profile folder. Nothing here is checked when the setting is stored or loaded.
    /// </summary>
    string? PrintedDocumentsFolder { get; set; }

    // ── Persistence ─────────────────────────────────────────────

    /// <summary>
    /// Persists the current values to disk.
    /// </summary>
    void Save();

    /// <summary>
    /// Reloads values from disk, discarding in-memory changes.
    /// </summary>
    void Load();
}
