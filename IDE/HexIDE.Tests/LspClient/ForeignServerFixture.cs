using System.Runtime.CompilerServices;
using System.Diagnostics;
using HexIDE.Lsp;
using Microsoft.Extensions.Logging;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

/// <summary>
/// Locates a real, third-party language server for the foreign-backend tests.
///
/// <para>
/// These tests exist because a client and a server written by the same hand converge on their shared
/// assumptions rather than on the specification — they work together and are wrong in matching ways.
/// HexIDE's own server advertised no capabilities while HexIDE's own client called every method
/// unconditionally, and each was "correct" only because the other was wrong to match. Three defects hid in
/// that gap and surfaced within hours of driving a server we did not write. So the value here is precisely
/// that the far end does not accommodate us.
/// </para>
///
/// <para>
/// There are five. Four are by different authors on four different LSP frameworks, because one server
/// establishes that HexIDE can talk to something foreign, a second establishes that it was not
/// accidentally shaped around that one server's habits, and one of them is the reference implementation
/// itself — the library the specification is written around, whose reading of an ambiguous passage is the
/// one server authors treat as correct.
/// </para>
///
/// <para>
/// The fifth is on a framework already represented here and earns its place on a different axis: it is the
/// only one that delivers diagnostics by the <b>pull</b> model. Four servers all publishing unbidden is how
/// a client that never asks stayed unremarkable for as long as it did.
/// </para>
/// </summary>
internal sealed class ForeignServer
{
    /// <summary>A Markdown linter. Claims <c>.md</c>; publishes diagnostics on open, change and save.</summary>
    public static readonly ForeignServer Markdown = new(
        ForeignServerAcquisition.Markdown,
        pathVariable: "HEXIDE_MARKDOWN_LSP",
        onPath: "rumdl",
        serverArguments: "server",
        languageId: "markdown",
        extensions: [".md", ".markdown"]);

    /// <summary>
    /// A LaTeX server.
    ///
    /// <para>
    /// Its extensions include <c>.cls</c>, which is a LaTeX class file and a VB6 class module both. That
    /// collision is the reason routing does not read a lone <c>.cls</c> claim as "serves VB6", and having
    /// a real LaTeX server here means that rule is exercised rather than argued about.
    /// </para>
    /// </summary>
    public static readonly ForeignServer Latex = new(
        ForeignServerAcquisition.Latex,
        pathVariable: "HEXIDE_LATEX_LSP",
        onPath: "texlab",
        serverArguments: "",
        languageId: "latex",
        extensions: [".tex", ".cls", ".sty", ".bib"]);

    /// <summary>
    /// A C/C++ server, on LLVM's own LSP layer — a fourth framework, and the only server here that
    /// distinguishes <c>declaration</c> from <c>definition</c>.
    /// </summary>
    /// <remarks>
    /// The arguments are not decoration. <c>--log=error</c> silences a per-request info log that would
    /// otherwise pour into the drained stderr pipe; <c>--background-index=false</c> and
    /// <c>--pch-storage=memory</c> keep a test run from indexing in the background or writing a
    /// <c>.cache/clangd</c> directory onto the machine. Measured: with these, stderr is empty and the
    /// answers are identical.
    /// </remarks>
    public static readonly ForeignServer Cpp = new(
        ForeignServerAcquisition.Cpp,
        pathVariable: "HEXIDE_CPP_LSP",
        onPath: "clangd",
        serverArguments: "--log=error --background-index=false --pch-storage=memory",
        languageId: "cpp",
        extensions: [".c", ".cc", ".cpp", ".cxx", ".h", ".hh", ".hpp", ".hxx"]);

    /// <summary>
    /// A Python linter, and the server that made the <b>pull</b> model impossible to ignore.
    ///
    /// <para>
    /// It advertises <c>diagnosticProvider</c> and then says nothing at all until it is asked — so a client
    /// that does not ask gets silence for a file that visibly has a problem, rather than a quieter version
    /// of working. That is why HexIDE could go four servers deep without noticing that it never asked
    /// (hexide-io/HexIDE#284).
    /// </para>
    ///
    /// <para>
    /// It is <b>not</b> the only one here that advertises a provider, which this comment used to say.
    /// Measured 2026-09-20: rumdl and the reference JSON server advertise one too, and rumdl publishes as
    /// well — the client takes its answer and records the publication as dropped, because two whole-document
    /// sets under one owner leave the marks depending on which arrived last. What is distinctive here is
    /// the <em>silence</em>: this is the one that gives nothing at all to a client that does not ask.
    /// </para>
    /// </summary>
    public static readonly ForeignServer Python = new(
        ForeignServerAcquisition.Python,
        pathVariable: "HEXIDE_PYTHON_LSP",
        onPath: "ruff",
        serverArguments: "server",
        languageId: "python",
        extensions: [".py", ".pyi"]);

    /// <summary>
    /// The reference implementation's JSON server, hosted on Node.
    ///
    /// <para>
    /// The one server here worth a runtime dependency. <c>vscode-languageserver-node</c> is the library
    /// the specification is written around, so where the prose is ambiguous its behaviour is what server
    /// authors treat as correct — testing against it is testing against the de facto normative reading,
    /// which no number of servers built on other frameworks substitutes for.
    /// </para>
    ///
    /// <para>
    /// Unlike the others it is not a self-contained binary: it is launched as <c>node &lt;script&gt;
    /// --stdio</c>, so where they answer <c>Find()</c> with themselves, this one answers with Node.
    /// </para>
    /// </summary>
    public static readonly ForeignServer Json = new(
        ForeignServerAcquisition.Json,
        pathVariable: "HEXIDE_JSON_LSP",
        onPath: "vscode-json-language-server",
        serverArguments: "--stdio",
        languageId: "json",
        extensions: [".json", ".jsonc"],
        hostedOnNode: true);

    public static readonly ForeignServer PowerShell = new(
        ForeignServerAcquisition.PowerShell,
        pathVariable: "HEXIDE_POWERSHELL_LSP",
        onPath: "PowerShell Editor Services",
        serverArguments: "",
        languageId: "powershell",
        extensions: [".ps1", ".psm1", ".psd1"]);

    internal static string? FindPowerShell() => FindOnPath("pwsh");

    internal static NamedPipeLspTransport CreatePowerShellPipe(
        string directory, string pipeName, ILoggerFactory logging)
    {
        var launch = new NamedPipeLaunch(Path.GetFullPath(FindPowerShell()!), "", directory,
            ArgumentList:
            [
                "-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "RemoteSigned",
                "-File", Path.GetFullPath(PowerShell.Find()!),
                "-LanguageServiceOnly", "-LanguageServicePipeName", "{pipe}",
                "-LogLevel", "Error",
                "-SessionDetailsPath", Path.Combine(directory, "session.json"),
                "-LogPath", Path.Combine(directory, "logs"),
            ],
            Environment: new Dictionary<string, string>
            {
                ["POWERSHELL_TELEMETRY_OPTOUT"] = "1",
                ["PSModuleAnalysisCachePath"] = Path.Combine(directory, "ModuleAnalysisCache"),
            });
        return new NamedPipeLspTransport(pipeName, NamedPipeRole.Connect,
            logging.CreateLogger<NamedPipeLspTransport>(), launch);
    }

    // Keep below the macOS pipe-name budget (#694). PowerShell and .NET use the same bare name.
    internal static string PowerShellPipeName() => $"hexide-{Guid.NewGuid():N}"[..19];

    /// <summary>The Go team's server, built from its verified module by the Go toolchain.</summary>
    public static readonly ForeignServer Go = new(
        ForeignServerAcquisition.Go,
        pathVariable: "HEXIDE_GO_LSP",
        onPath: "gopls",
        serverArguments: "serve",
        languageId: "go",
        extensions: [".go"]);

    internal ForeignServer(
        ForeignServerSource source,
        string pathVariable,
        string onPath,
        string serverArguments,
        string languageId,
        string[] extensions,
        bool hostedOnNode = false)
    {
        Source = source;
        HostedOnNode = hostedOnNode;
        PathVariable = pathVariable;
        OnPath = onPath;
        ServerArguments = serverArguments;
        LanguageId = languageId;
        Extensions = extensions;
    }

    public ForeignServerSource Source { get; }

    /// <summary>Point this at an executable to use your own build instead of the pinned download.</summary>
    public string PathVariable { get; }

    /// <summary>The name to look for on <c>PATH</c>.</summary>
    public string OnPath { get; }

    /// <summary>The launch arguments that put this server into language-server mode over stdio.</summary>
    public string ServerArguments { get; }

    /// <summary>
    /// What this server calls its language, and which files it claims. Declared here rather than taken
    /// from a HexIDE constant precisely because these are the SERVER's claims — the point of the routing
    /// design is that HexIDE holds no global opinion about what a file is.
    /// </summary>
    public string LanguageId { get; }

    public string[] Extensions { get; }

    /// <summary>True when this server is a script Node runs rather than an executable of its own.</summary>
    public bool HostedOnNode { get; }

    /// <summary>
    /// What to pass the executable <see cref="Find"/> returned.
    ///
    /// <para>
    /// For a Node-hosted server that is the script followed by its own arguments, because the executable
    /// is Node itself. Quoted, since the installed path runs through <c>artifacts/</c> and a developer's
    /// checkout may well sit under a directory with a space in it.
    /// </para>
    /// </summary>
    public string LaunchArguments =>
        HostedOnNode && ForeignServerAcquisition.EnsureNodeServerAvailable() is { } script
            ? $"\"{script}\" {ServerArguments}".Trim()
            : ServerArguments;

    public const string NoPathVariable = "HEXIDE_FOREIGN_LSP_NO_PATH";

    /// <summary>
    /// The executable, or null when none is available. Checked in order: an explicitly configured path,
    /// the name on PATH (unless HEXIDE_FOREIGN_LSP_NO_PATH is set), then the pinned download.
    ///
    /// <para>
    /// The download comes last on purpose. A developer who has pointed at their own build, or has one
    /// installed, means it — this should not silently prefer a different version to the one they chose.
    /// </para>
    /// </summary>
    public string? Find() => Resolve().Path;

    internal (string? Path, string Origin) Resolve()
    {
        if (Source.IsPowerShellModule && FindPowerShell() is null)
            return (null, "PowerShell 7 (pwsh) is missing from PATH");

        var resolved = Resolve(Environment.GetEnvironmentVariable, FindOnPath,
            () => HostedOnNode
                ? ForeignServerAcquisition.EnsureNodeServerAvailable() is null
                    ? null : ForeignServerAcquisition.FindNode()
                : ForeignServerAcquisition.EnsureAvailable(Source));
        // Even a prebuilt gopls invokes Go to load a module.
        return Source.Provenance == DigestProvenance.GoChecksumDatabase && FindOnPath("go") is null
            ? (null, resolved.Origin)
            : resolved;
    }

    internal (string? Path, string Origin) Resolve(
        Func<string, string?> environment, Func<string, string?> onPath, Func<string?> pinned)
    {
        if (environment(PathVariable) is { Length: > 0 } configured)
            return (File.Exists(configured) ? configured : null, $"variable {PathVariable}");

        // Node is a harness runtime, not a PATH copy of the JSON server. Keep its existing lookup.
        if (!HostedOnNode && !Source.IsPowerShellModule && environment(NoPathVariable) is not ("1" or "true" or "yes")
            && onPath(OnPath) is { } installed)
            return (installed, "PATH");

        return (pinned(), Source.Provenance == DigestProvenance.GoChecksumDatabase ? "pinned build" : "pinned download");
    }

    /// <summary>
    /// Demands that these tests actually run. Set in CI, where a skip would mean the foreign-server proof
    /// quietly stopped happening and nobody noticed.
    /// </summary>
    public const string RequiredVariable = "HEXIDE_REQUIRE_FOREIGN_LSP";

    public static bool IsRequired =>
        Environment.GetEnvironmentVariable(RequiredVariable) is "1" or "true" or "yes";

    internal static string? FindOnPath(string command)
    {
        var exeName = OperatingSystem.IsWindows() ? command + ".exe" : command;
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim('"'), exeName);
                if (File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException)
            {
                // A malformed PATH entry is not this helper's problem — skip it and keep looking.
            }
        }
        return null;
    }
}

/// <summary>
/// A <see cref="FactAttribute"/> that skips — <b>visibly</b> — when a named foreign server is unavailable.
///
/// <para>
/// Deliberately a skip rather than an early <c>return</c>. A test that returns early passes, and a passing
/// test that asserted nothing is the exact failure this project keeps warning about: verification that
/// fails <em>open</em> produces a confident green meaning nothing. A skip says so in the runner output.
/// </para>
/// </summary>
public sealed class ForeignServerFactAttribute : FactAttribute
{
    /// <param name="server">
    /// Which server this test needs — <c>markdown</c>, <c>latex</c>, <c>json</c>, <c>cpp</c> or
    /// <c>python</c>. A string rather than the type itself because attribute arguments must be compile-time
    /// constants.
    /// </param>
    /// <param name="sourceFilePath">Supplied by the compiler; see the note on the source-information pair below.</param>
    /// <param name="sourceLineNumber">Supplied by the compiler; see the note on the source-information pair below.</param>
    public ForeignServerFactAttribute(
        string server = "markdown",
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
            : base(sourceFilePath, sourceLineNumber)
    {
        var needed = server switch
        {
            "go" => ForeignServer.Go,
            "latex" => ForeignServer.Latex,
            "cpp" => ForeignServer.Cpp,
            "json" => ForeignServer.Json,
            "python" => ForeignServer.Python,
            "powershell" => ForeignServer.PowerShell,
            _ => ForeignServer.Markdown,
        };

        if (needed.Find() is not null) return;

        // Always a skip, never a throw — and that is a correctness requirement under xunit v3, not a
        // preference. This used to throw when HEXIDE_REQUIRE_FOREIGN_LSP was set, which xunit v2 surfaced
        // as a loud test failure. v3 discards a test whose attribute constructor throws, so the same
        // configuration produced a GREEN run with fourteen tests silently absent — measured during the v3
        // migration: 978 passed, 0 failed, 0 skipped, against a normal 992. That is precisely the
        // fail-open this variable exists to prevent, so the enforcement moved somewhere discovery cannot
        // swallow it: see RequiredServersTests.
        Skip = SkipReason(server, needed);
    }

    internal static string SkipReason(string server, ForeignServer needed)
    {
        if (needed.Source.ChecksumMismatch is not null)
            return $"The '{server}' language server is unavailable because the download did not match its pinned checksum. "
                 + "See RequiredServersTests for the expected and actual digests.";

        if (needed == ForeignServer.PowerShell)
            return ForeignServer.FindPowerShell() is null
                ? "PowerShell Editor Services requires PowerShell 7 (pwsh) on PATH."
                : "PowerShell Editor Services is unavailable. Enable the pinned download or set "
                  + "HEXIDE_POWERSHELL_LSP to your Start-EditorServices.ps1.";

        if (needed == ForeignServer.Go)
            return $"No usable gopls. Go must be on PATH to build gopls and load its workspace. "
                 + $"Set {needed.PathVariable} or put gopls on PATH to use your own build.";

        return $"No '{server}' language server available. It is normally downloaded on demand; set "
             + $"{needed.PathVariable} to an executable, or put `{needed.OnPath}` on PATH, to choose your "
             + "own. Offline machines skip these.";
    }
}
