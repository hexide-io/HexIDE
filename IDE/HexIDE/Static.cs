using System;
using Avalonia.Controls.ApplicationLifetimes;
using HexIDE.IDE;
using HexIDE.Projects;

namespace HexIDE;

public class Static
{
    public static bool IsBrowser = OperatingSystem.IsBrowser();

    internal static bool IsNotMacOS = !OperatingSystem.IsMacOS();

    internal static HexIDE.Profiles.ProfileSnapshot? Profile { get; set; }

    // Set before constructing services; a null snapshot alone also occurs in browser/design-time hosts.
    internal static bool IsRecoveryMode { get; set; }

    /// <summary>Session developer mode — set once at startup from the <c>--developer-mode</c> CLI flag;
    /// never persisted. Surfaced to consumers via <see cref="IDE.IDeveloperModeService"/>.</summary>
    public static bool DeveloperMode { get; set; }

    /// <summary>Skip VB6's project type, templates and member format registrations; only a Debug build sets this at startup.</summary>
    public static bool WithoutVb6 { get; set; }

    /// <summary>
    /// Arm the protocol capture for every language-server connection — set once at startup from the
    /// <c>--capture-lsp</c> CLI flag; never persisted.
    /// </summary>
    /// <remarks>
    /// Read in <c>DISetup</c> when the conversation log is constructed, which is the only place early
    /// enough: servers start on the first document of a language they claim, and the desktop startup hook
    /// runs well after that. Deliberately not gated on <c>DEBUG</c> — the capture ships and the automation
    /// server does not.
    /// </remarks>
    public static bool CaptureLsp { get; set; }

    /// <summary>
    /// The <c>lsp-servers.json</c> the session's configuration is read from in place of the user's own, or null for theirs.
    /// A test seam only, which nothing at startup sets: a test composes the IDE over a file of its own (#6215).
    /// </summary>
    internal static string? LanguageServerConfigPath { get; set; }

    /// <summary>
    /// Suppresses the save-changes prompt on the next window close, discarding unsaved work. Set only by
    /// automation (the <c>shutdown_ide</c> MCP tool), which would otherwise wedge on a modal dialog.
    /// Never set from a user-driven path.
    /// </summary>
    public static bool ForceCloseWithoutPrompt { get; set; }

    public static bool ForceSingleView => false;

    public static bool SupportsWindowing { get; } = OperatingSystem.IsWindows() ||
                                             OperatingSystem.IsLinux() ||
                                             OperatingSystem.IsMacOS();

    public static bool SingleView { get; set; }

    public static MainView MainView { get; set; } = null!;

    public static MainViewViewModel RootViewModel { get; set; } = null!;

    public static Action<DISetup, IClassicDesktopStyleApplicationLifetime>? DesktopStartupHook { get; set; }

    public static Func<IProjectService, IProjectManager, Task>? StartupProjectHook { get; set; }

    /// <summary>The path of the project HexIDE was started with, where there's no such file, or null for none (#8545).</summary>
    public static Func<Task<string?>>? StartupProjectNotThere { get; set; }
}
