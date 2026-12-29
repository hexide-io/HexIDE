using HexIDE.Runtime.Debugging;

namespace HexIDE.IDE;

/// <summary>
/// Factory-default values for the user-facing <see cref="ISettingsService"/> options.
/// Single source of truth: <see cref="SettingsService"/>'s field initializers and JSON
/// defaults derive from these constants, and the Tools&#8594;Options "Restore Defaults" /
/// "Reset All" actions read them when previewing a reset.
/// <para>
/// Window geometry is intentionally excluded — it is window state, not a user option
/// (see <see cref="WindowData.Default"/>).
/// </para>
/// </summary>
public static class SettingsDefaults
{
    // ── Editor ──────────────────────────────────────────────────
    /// <summary>
    /// Fonts by their own names, the first one that's installed. Few Linux machines have Courier New, and "Monospace" finds a font only where it stands alone: in a list the text
    /// is drawn in the ordinary proportional font (#8479).
    /// </summary>
    public static readonly string EditorFontFamily = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? "Courier New,Monospace" : "Courier New,Liberation Mono,DejaVu Sans Mono,Noto Sans Mono,Ubuntu Mono";
    public const double EditorFontSize = 13;
    public const bool RequireVariableDeclaration = false;
    public const bool AutoListMembers = true;
    public const bool ListMembersAsYouType = true;
    public const bool LinkedEditing = false;
    public const bool AutoQuickInfo = true;
    public const bool AutoIndent = true;
    public const int TabWidth = 4;
    // Off, as VB6 saves only what was edited: formatting re-indents the rest of the file on the first save (#8260).
    public const bool FormatOnSave = false;
    public const bool ShowIndentGuides = true;

    public const bool IsMinimapVisible = true;
    public const bool RDCoreWin64OnlySetOnWindows = false;
    public const bool ShowInlayHints = true;
    public const bool ShowInlineValues = true;
    public const bool ShowCodeLenses = true;
    public const bool ShowQuickFixBulb = true;
    public const bool ColorBracketsByDepth = true;
    public const bool IsStickyScrollEnabled = true;
    public const int StickyScrollDepth = 3;

    // ── Form designer grid ──────────────────────────────────────
    public const bool ShowGrid = true;
    public const int GridWidth = 8;
    public const int GridHeight = 8;
    public const bool AlignToGrid = true;

    // ── Environment ─────────────────────────────────────────────
    public const bool PromptForProjectOnStartup = true;

    /// <summary>
    /// Start the automation pipe in every launch, as <c>--automation</c> does for one (#6844; Jen, q-3658-optin). <b>Off by
    /// default</b>, in every build: any program running as the user can change it for the next launch.
    /// </summary>
    public const bool StartAutomation = false;
    public const string ActiveTheme = "Classic";
    /// <summary>Empty is the core look (#7491).</summary>
    public const string ActiveLook = "";
    public const string ActiveKeymap = "Default";
    /// <summary>"system" follows the OS UI culture each launch; a specific pack id (e.g. "en") pins it.</summary>
    public const string ActiveLanguage = "system";

    /// <summary>Permits loading add-in packages with a missing/invalid signature — but only takes
    /// effect when the session is in developer mode (<c>--developer-mode</c>). Off by default. Editable
    /// only via the dev-mode-gated Developer options page. See <c>IDeveloperModeService</c>.</summary>
    public const bool LoadUnsignedAddins = false;

    /// <summary>Watch loaded component files and reload them when changed outside the IDE. On by default.</summary>
    public const bool ReloadFilesChangedOutsideIde = true;
    public const ErrorTrapping ErrorTrapping = ErrorTrapping.BreakInClassModule;

    // ── Toolbar visibility ──────────────────────────────────────
    public const bool IsStandardToolbarVisible = true;
    public const bool IsEditToolbarVisible = false;
    public const bool IsDebugToolbarVisible = false;
    public const bool IsFormEditorToolbarVisible = false;
    public const string? RevocationListUrl = "https://hexide.io/revocations.json";

    // ── Printing ────────────────────────────────────────────────
    /// <summary>Null: <c>Printouts</c> in the Documents folder (#7107).</summary>
    public const string? PrintedDocumentsFolder = null;
}
