using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using HexIDE.IDE;

namespace HexIDE.Desktop;

/// <summary>
/// One command-line option: how it is spelled, whether it takes a value, and what it does.
/// </summary>
/// <param name="Name">The flag without its prefix. Matched as both <c>--name</c> and <c>/name</c>.</param>
/// <param name="ValueName">The value's name for the help text, or null when the flag takes none.</param>
/// <param name="Summary">One line, as it appears in <c>--help</c>.</param>
/// <param name="Apply">
/// Consumes the flag. Receives the value when <paramref name="ValueName"/> is set, and returns whether it
/// took one, so the parser can skip it.
/// </param>
/// <param name="Aliases">
/// Other spellings that mean the same flag, written in full including their prefix.
/// </param>
internal sealed record CommandLineOption(
    string Name,
    string? ValueName,
    string Summary,
    Func<string?, bool> Apply,
    string[]? Aliases = null)
{
    public bool TakesValue => ValueName is not null;

    public IReadOnlyList<string> AllAliases => Aliases ?? [];
}

internal static class ServerOptions
{
    public static string? Platform { get; private set; }

    public static int? Port { get; private set; }
    public static bool NewProject { get; private set; }
    public static bool NewProjectUnsaved { get; private set; }
    public static string? ProjectPath { get; private set; }

    /// <summary>An argument that is no option and names no file, in full. Whether it was meant as a project isn't known here.</summary>
    public static string? MissingPath { get; private set; }
    public static string? Profile { get; private set; }
    public static string? ProfileArgumentError { get; private set; }

    /// <summary><c>--user-data-dir</c>: the directory this session keeps per-user files in, already made
    /// absolute against the directory HexIDE was started from. Null when the flag was not given.</summary>
    public static string? UserDataDirectory { get; private set; }

    /// <summary><c>--user-data-dir</c> was given with nothing after it that could be a directory.</summary>
    /// <remarks>
    /// <b>One of the few flags here that refuse to start rather than being skipped</b>, with
    /// <see cref="ServerPortInvalid"/>, <see cref="SessionMissing"/> and <see cref="AnsiCodePageInvalid"/>. Every other malformed
    /// argument is ignored and the IDE starts normally, which is harmless when the flag was a convenience.
    /// This one is asked for precisely to keep a session away from the user's real settings, so ignoring it
    /// would quietly do the one thing it was given to prevent: a demo or an automation run writing into
    /// the live configuration.
    /// </remarks>
    public static bool UserDataDirectoryMissing { get; private set; }

    /// <summary>
    /// <c>--server-port</c> was given with something that is not a port (the text, or empty when nothing
    /// followed); null when the flag was absent or valid.
    /// </summary>
    /// <remarks>
    /// Refused for the reason a port already in use is (hexide-io/HexIDE#53): the flag is asked for so that a
    /// client can reach this IDE, and skipping it opens one that looks normal and serves nothing.
    /// </remarks>
    public static string? ServerPortInvalid { get; private set; }

    /// <summary><c>--session</c>: the agent session this IDE serves automation to, or null to serve every
    /// caller.</summary>
    public static string? Session { get; private set; }

    /// <summary><c>--session</c> was given with nothing after it that could be a session's name.</summary>
    /// <remarks>
    /// Refused rather than skipped, as <see cref="UserDataDirectoryMissing"/> is: the flag is given so that no other
    /// session's client is served, and ignoring it would serve every one of them (hexide-io/HexIDE#1306).
    /// </remarks>
    public static bool SessionMissing { get; private set; }

    /// <summary>
    /// Where HexIDE was started from, captured before startup moves the working directory to the
    /// executable's folder, and what every path argument is relative to.
    /// </summary>
    private static string _invocationDirectory = Environment.CurrentDirectory;

    /// <summary><c>--developer-mode</c>: enable session developer mode (unlocks the Developer options
    /// node + the dev-gated capabilities, and shows the title-bar suffix).</summary>
    public static bool DeveloperMode { get; private set; }

    /// <summary><c>--no-vb6</c>: start with VB6's project type unregistered. Debug builds only.</summary>
    public static bool NoVb6 { get; private set; }

    /// <summary><c>--no-provider</c>: start without composing the Basic provider. Debug builds only.</summary>
    public static bool NoProvider { get; private set; }

    /// <summary><c>--look none</c>: start in the core look, whatever look is chosen (#7491).</summary>
    /// <remarks>
    /// <b>In every build.</b> It's the way out of a look that fails after its first drawing, and unlike <c>--profile none</c> it keeps
    /// the settings, so the look can be turned off in Options for good.
    /// </remarks>
    public static bool NoLook { get; private set; }

    /// <summary>
    /// <c>--look</c> was given with anything but <c>none</c> (the text, or empty when nothing followed); null when the flag was
    /// absent or valid.
    /// </summary>
    /// <remarks>
    /// Refused rather than skipped, as <see cref="ServerPortInvalid"/> is: somebody who can't use the IDE with its look would get that
    /// look again.
    /// </remarks>
    public static string? LookInvalid { get; private set; }

    /// <summary><c>--capture-lsp</c>: arm the protocol capture for every connection before any of them is
    /// made, so a conversation is recorded in full from the first handshake.</summary>
    /// <remarks>
    /// <b>Not a debug-only flag, unlike <c>--developer-mode</c> beside it.</b> The capture ships in
    /// distributed builds because its audience is somebody writing a language server against a HexIDE they
    /// downloaded, so a flag that was inert in Release would put the feature out of reach of exactly the
    /// people it is for.
    /// </remarks>
    public static bool CaptureLsp { get; private set; }

    /// <summary>
    /// <c>--automation</c>: claim this session's automation pipe for the launch, so agents can drive the IDE through
    /// <c>HexIDE.McpBridge</c> (#6844; design: openspec/changes/2026-12-12-automation-as-an-addin, §3).
    /// </summary>
    /// <remarks>
    /// <b>Not a debug-only flag.</b> It is the opt-in that Release automation turns on, and nothing else can: installing the
    /// automation add-in starts nothing. A launch flag also can't be flipped by another program for a later launch, as a
    /// setting in the user's profile could.
    /// </remarks>
    public static bool Automation { get; private set; }

    /// <summary><c>--help</c>: print the usage banner and exit without starting the IDE.</summary>
    public static bool HelpRequested { get; private set; }

    /// <summary><c>--ansi-code-page</c>: the code page to treat as this machine's ANSI one. Null when the flag
    /// was not given.</summary>
    public static int? AnsiCodePage { get; private set; }

    /// <summary>
    /// <c>--ansi-code-page</c> was given with something that is not a code page this platform can read (the
    /// text, or empty when nothing followed); null when the flag was absent or valid.
    /// </summary>
    /// <remarks>
    /// Refused rather than skipped, for the reason <see cref="ServerPortInvalid"/> is: the flag is given in
    /// order to see how a file reads on another machine, and ignoring it would show how it reads on this one
    /// while looking as though it had worked.
    /// </remarks>
    public static string? AnsiCodePageInvalid { get; private set; }

    /// <summary><c>--dpi-unaware</c>: run the IDE DPI-unaware on Windows, so it renders at scale 1 whatever the
    /// display's scaling, and a layout can be checked as a 100% display shows it (hexide-io/HexIDE#3083).</summary>
    /// <remarks>
    /// <b>Scale 1 only, and Windows only.</b> Avalonia's Win32 platform offers no other scale override: its options
    /// give unaware, system-aware or per-monitor-aware, and <c>AVALONIA_GLOBAL_SCALE_FACTOR</c> is read by the X11
    /// platform alone. Elsewhere the flag is refused rather than skipped, as <see cref="AnsiCodePageInvalid"/> is: it
    /// is given to see the IDE at scale 1, and ignoring it would show another scale while looking as though it had worked.
    /// </remarks>
    public static bool DpiUnaware { get; private set; }

    /// <summary>
    /// Every option the IDE accepts, in the order <c>--help</c> lists them.
    /// </summary>
    /// <remarks>
    /// <b>One list, read by both the parser and the help text.</b> They were two before, and the help text
    /// did not exist; the moment it did, a flag added to one and not the other would have produced a
    /// program that documents itself incorrectly — which is worse than one that documents itself not at
    /// all, because the reader has no reason to doubt it. Adding a flag here is what makes it parse AND
    /// appear in <c>--help</c>; <c>CommandLineDocumentationTests</c> then fails the build until
    /// <c>docs/command-line.md</c> mentions it too.
    /// </remarks>
    /// <remarks>
    /// <b>A summary has a width budget, and it is not a matter of taste.</b> The mark sits beside the
    /// option list only while the widest rendered row fits, with the mark's 24 cells and the gutter's 2
    /// in front of it, inside a 120-column console — the default width of both Windows consoles and
    /// Windows Terminal. So no row may exceed 94 visible columns. A row is
    /// <c>2 + the value column + 2 + the summary</c>, and the value column is the longest
    /// <c>--name &lt;value&gt;</c> spelling in the list, so a wider value name costs every row at once.
    /// <c>CommandLineDocumentationTests</c> computes this exactly as <see cref="HelpText"/> does and fails
    /// the build naming the offending option — the alternative being a green build that has silently
    /// demoted every default-sized window to the stacked layout.
    /// </remarks>
    public static IReadOnlyList<CommandLineOption> Options { get; } =
    [
        // /? is what a Windows user tries first and -h is what everyone else does. Neither cost anything,
        // and without them both land in the parser's silent-ignore arm — so asking for help would START
        // THE IDE, which is the worst answer available.
        new("help", null,
            "Print this message and exit. Also -h and /?.",
            _ => { HelpRequested = true; return false; },
            Aliases: ["-h", "/?", "-?"]),

        new("platform", "<name>",
            new HexIDE.Localization.LocalizationService().GetStringFrom("en", "Str.Startup.PlatformSummary"),
            value =>
            {
                if (value is null || value.StartsWith('-') || value.StartsWith('/')) return false;
                Platform = value;
                return true;
            }),

        new("newproject", null,
            "Create a Standard EXE and save it in a temporary directory.",
            _ => { NewProject = true; return false; }),

        new("newproject-unsaved", null,
            "Create a Standard EXE without saving; skip the startup dialog.",
            _ => { NewProjectUnsaved = true; return false; }),

        // "from its first handshake" is the whole flag, not decoration. Envelopes are recorded for every
        // connection already and bodies can be armed at any time from the inspector; arming BEFORE the
        // first connection exists is the one thing only this flag can do.
        new("capture-lsp", null,
            "Record every language-server conversation from its first handshake.",
            _ => { CaptureLsp = true; return false; }),

        // The opt-in for automation in every build (#6844). With it, the IDE claims its session's pipe and answers the
        // bridge; a connection reaches the automation add-in only while that add-in holds the grant.
        new("automation", null,
            "Let agents drive this IDE through HexIDE.McpBridge, this launch.",
            _ => { Automation = true; return false; }),

        // A value beginning `--` is another flag, not a directory: `--user-data-dir --newproject` must not
        // create a profile called --newproject. Only `--`, because `/` begins every absolute Unix path.
        new("user-data-dir", "<path>",
            "Keep settings and other per-user files in this directory instead.",
            value =>
            {
                if (string.IsNullOrWhiteSpace(value) || value.StartsWith("--", StringComparison.Ordinal))
                {
                    UserDataDirectoryMissing = true;
                    return false;
                }

                UserDataDirectory = Path.GetFullPath(value, _invocationDirectory);
                return true;
            }),

        new("profile", "<value>",
            new HexIDE.Localization.LocalizationService().GetStringFrom("en", "Str.Profiles.HelpSummary"),
            value =>
            {
                if (Profile != null || !IsProfileValue(value))
                {
                    ProfileArgumentError ??= "Str.Profiles.SelectorRequired";
                    return false;
                }
                Profile = value;
                return true;
            }),

        new("look", "none",
            "Start in the standard look this once; settings are kept.",
            value =>
            {
                // A value beginning `--` is the next flag, and is left for it.
                if (value is not null && value.StartsWith("--", StringComparison.Ordinal))
                    value = null;
                if (value == "none")
                    NoLook = true;
                else
                    LookInvalid = value ?? "";
                return value is not null;
            }),

        new("server-port", "<port>",
            "Start the automation server on this port. Debug builds only.",
            value =>
            {
                // A value beginning `--` is the next flag, not a port, and is left for it.
                if (value is not null && value.StartsWith("--", StringComparison.Ordinal))
                    value = null;
                if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var port)
                    && port is >= 1 and <= 65535)
                    Port = port;
                else
                    ServerPortInvalid = value ?? "";
                return value is not null;
            }),

        // A value beginning `-` or `/` is the next flag, not a name. Unlike --user-data-dir, whose value may be a Unix
        // path, a session's name never begins with `/`, and `/newproject` is a spelling this parser accepts.
        new("session", "<name>",
            "Serve automation only to this named agent session.",
            value =>
            {
                if (string.IsNullOrWhiteSpace(value) || value.TrimStart().StartsWith('-') || value.TrimStart().StartsWith('/'))
                {
                    SessionMissing = true;
                    return false;
                }

                Session = value.Trim();
                return true;
            }),

        new("no-vb6", null,
            new HexIDE.Localization.LocalizationService().GetStringFrom("en", "Str.Startup.NoVb6Summary"),
            _ => { NoVb6 = true; return false; }),

        new("no-provider", null,
            new HexIDE.Localization.LocalizationService().GetStringFrom("en", "Str.Startup.NoProviderSummary"),
            _ => { NoProvider = true; return false; }),

        new("developer-mode", null,
            "Turn on session developer mode. Debug builds only.",
            _ => { DeveloperMode = true; return false; }),

        // <n>, not <codepage>: the value column is the longest spelling in the list, and anything wider than
        // --user-data-dir <path> pushes the longest summary past the 94-column budget.
        new("ansi-code-page", "<n>",
            "Read sources as if the ANSI code page were n. Debug builds only.",
            value =>
            {
                if (value is not null && value.StartsWith("--", StringComparison.Ordinal))
                    value = null;
                // 65001 is refused with the rest: the provider has no table for it, and what VB6 does on a
                // Windows set to UTF-8 is itself an open question.
                if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var codePage)
                    && Vb6TextEncoding.HasTable(codePage))
                    AnsiCodePage = codePage;
                else
                    AnsiCodePageInvalid = value ?? "";
                return value is not null;
            }),

        new("dpi-unaware", null,
            "Render at scale 1 on a scaled Windows display. Debug builds only.",
            _ => { DpiUnaware = true; return false; }),
    ];

    /// <param name="args">The command line.</param>
    /// <param name="invocationDirectory">
    /// The working directory HexIDE was started in, read before anything changes it. Relative paths on the
    /// command line are relative to this, as they are for every other program run from that shell.
    /// </param>
    public static void ParseArgs(string[] args, string invocationDirectory)
    {
        _invocationDirectory = invocationDirectory;
        if (args.Any(arg => arg.Equals("--personality", StringComparison.OrdinalIgnoreCase) ||
                            arg.Equals("/personality", StringComparison.OrdinalIgnoreCase)))
            ProfileArgumentError = "Str.Profiles.PersonalityRemoved";

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];

            if (Match(arg) is { } option)
            {
                var value = option.TakesValue && i + 1 < args.Length ? args[i + 1] : null;
                if (option.Apply(value) && value is not null) i++;
            }
            else if (!arg.StartsWith('-'))
            {
                if (File.Exists(Path.Combine(_invocationDirectory, arg)))
                    ProjectPath = Path.GetFullPath(arg, _invocationDirectory);
                else if (arg.Length > 0)
                    MissingPath = Path.GetFullPath(arg, _invocationDirectory);
            }
        }
    }

    /// <summary>
    /// The usage text, rendered from <see cref="Options"/> so it cannot fall behind them, laid out for the
    /// console it is going to.
    /// </summary>
    /// <remarks>
    /// Two independent choices, made from <paramref name="target"/>: which mark (colour where the console
    /// can show it, ASCII otherwise), and which layout (the mark beside the text where the rows fit, above
    /// it where they would wrap). Beside keeps the whole of <c>--help</c> on one 24-row screen; stacked
    /// costs a couple of rows more than the text alone, which is the right trade against slicing the mark
    /// into bands — note that between about 94 and 120 columns the option lines do not themselves wrap,
    /// so those rows are a real cost rather than a free one.
    /// </remarks>
    public static string HelpText(ConsoleTarget target)
    {
        var identity = Distribution.Current;
        return HelpText(target, identity,
            InvocationName(Environment.ProcessPath, OperatingSystem.IsWindows(), identity.IsStock ? "HexIDE" : identity.Name));
    }

    // With no process path, a brand falls back to its own name: a branded --help must never name HexIDE (#4175 review).
    internal static string InvocationName(string? processPath, bool isWindows, string fallback)
    {
        var name = Path.GetFileName(processPath);
        if (string.IsNullOrEmpty(name))
            return fallback;
        return isWindows && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    internal static string HelpText(ConsoleTarget target, DistributionIdentity identity, string invocation)
    {
        var width = Options.Max(o => Spelling(o).Length);
        var heading = identity.IsStock
            ? "HexIDE - an open, cross-platform IDE for Visual Basic 6 & VBA."
            : identity.Tagline is { } tagline ? $"{identity.Name} - {tagline}" : identity.Name;

        var projectFile = new HexIDE.Localization.LocalizationService().GetStringFrom("en", "Str.Startup.ProjectFileArgument");
        string[] text =
        [
            "",
            heading,
            "",
            "Usage:",
            $"  {invocation} [options] [<{projectFile}>]",
            "",
            "Options:",
            .. Options.Select(o => $"  {Spelling(o).PadRight(width)}  {o.Summary}"),
        ];

        // HexIDE's mark is HexIDE's. A distribution's help is the text alone.
        IReadOnlyList<string> body = text;
        if (identity.IsStock)
        {
            var mark = target.Colour ? HelpMark.Colour() : HelpMark.Mono();
            body = ConsoleLayout.FitsBeside(target.Width, HelpMark.Width, text)
                ? ConsoleLayout.Beside(mark, text, HelpMark.Width)
                : ConsoleLayout.Stacked(mark, text);
        }

        string[] tail =
        [
            "",
            "Both prefixes work: --newproject and /newproject are the same flag, matched",
            $"case-insensitively. An argument {identity.Name} does not recognise is ignored without",
            "complaint, so a flag that appears to do nothing may simply be misspelled.",
            .. identity.IsStock ? (string[])["", "Full reference: docs/command-line.md"] : [],
        ];

        return string.Join(Environment.NewLine, [.. body, .. tail]);
    }

    private static bool IsProfileValue(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.StartsWith('-') &&
        Match(value) == null && !value.Equals("/personality", StringComparison.OrdinalIgnoreCase);

    internal static HexIDE.Profiles.ProfileSnapshot? ResolveProfile(string invocationDirectory, string userDataDirectory)
    {
        var (selector, directory) = SelectProfile(Profile, invocationDirectory, Distribution.Current, AppContext.BaseDirectory);
        return new HexIDE.Profiles.ProfileResolver(UserDataDirectory ?? userDataDirectory, directory).Resolve(selector);
    }

    /// <summary>
    /// What to resolve, and what a relative path in it is relative to. A <c>--profile</c> on the command line beats the
    /// installation's default and is relative to where it was typed; the default is relative to the installation.
    /// </summary>
    internal static (string? Selector, string Directory) SelectProfile(string? explicitSelector, string invocationDirectory,
        DistributionIdentity distribution, string installationDirectory) =>
        explicitSelector == null && distribution.DefaultProfile is { } installationDefault
            ? (installationDefault, installationDirectory)
            : (explicitSelector, invocationDirectory);

    private static string Spelling(CommandLineOption option) =>
        option.TakesValue ? $"--{option.Name} {option.ValueName}" : $"--{option.Name}";

    private static CommandLineOption? Match(string arg) =>
        Options.FirstOrDefault(o => IsFlag(arg, o));

    private static bool IsFlag(string arg, CommandLineOption option) =>
        arg.Equals($"--{option.Name}", StringComparison.OrdinalIgnoreCase) ||
        arg.Equals($"/{option.Name}", StringComparison.OrdinalIgnoreCase) ||
        option.AllAliases.Any(alias => arg.Equals(alias, StringComparison.OrdinalIgnoreCase));
}
