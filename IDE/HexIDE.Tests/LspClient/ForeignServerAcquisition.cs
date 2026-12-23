using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

// NB: namespace deliberately avoids a `Lsp` segment — see VBLspClientTests.
namespace HexIDE.Tests.LspClient;

/// <summary>
/// How the digest pinning a download was arrived at.
///
/// <para>
/// Recorded per server because it is not the same for all of them, and the difference is the difference
/// between provenance and trust-on-first-use. It should not be smoothed over by a manifest that lists
/// only the hex.
/// </para>
/// </summary>
internal enum DigestProvenance
{
    /// <summary>
    /// Taken from a checksum file the publisher released beside the asset. Attests that the bytes are
    /// the ones the publisher intended.
    /// </summary>
    Publisher,

    /// <summary>
    /// Computed here from a download, because the publisher releases none.
    ///
    /// <para>
    /// This pins <em>what was tested against</em>: it still catches a corrupted transfer, a replaced
    /// asset, or an unannounced rebuild under the same tag. It does <b>not</b> attest provenance — if the
    /// release were already compromised when it was first fetched, this records the compromise faithfully.
    /// Trust on first use, and worth naming as such rather than letting a hex string imply more.
    /// </para>
    /// </summary>
    ComputedHere,

    /// <summary>
    /// Pinned by an npm lockfile rather than by a single digest, because the server is a package with
    /// dependencies rather than one self-contained file.
    ///
    /// <para>
    /// Stronger than either of the others in one respect and weaker in none: the lockfile carries a
    /// publisher-attested integrity hash for <em>every</em> package in the tree, and <c>npm ci</c> refuses
    /// to install anything that does not match. It is the registry's own mechanism rather than one
    /// invented here.
    /// </para>
    /// </summary>
    Lockfile,

    /// <summary>Recorded in the GitHub release's asset metadata, rather than a separate checksum file.</summary>
    ReleaseAssetDigest,
    /// <summary>The Go checksum database attests the module source. The binary is built locally.</summary>
    GoChecksumDatabase,
}

/// <summary>One published archive for one platform.</summary>
/// <param name="Rid">Which platform this is for, in .NET runtime-identifier shape.</param>
/// <param name="FileName">The asset name, appended to the release URL.</param>
/// <param name="Sha256">Compared case-insensitively — publishers are not consistent about case.</param>
/// <param name="Subdirectory">
/// Where inside this particular archive the executable sits, when that differs per asset rather than per
/// server. Empty means "use whatever the server declared", which covers every case but one.
/// <para>
/// ruff is that case: each of its tarballs extracts into a directory named after the asset
/// (<c>ruff-x86_64-unknown-linux-musl/ruff</c>), while its Windows zip is flat. The server-level
/// <see cref="ForeignServerSource.ExecutableSubdirectory"/> is formatted with the <em>version</em>, so it
/// can say "the same nested path on every platform" and cannot say "a different one per platform, and none
/// on Windows". Measured against all five 0.16.7 assets rather than inferred from one.
/// </para>
/// </param>
internal sealed record ForeignAsset(
    string Rid, string FileName, string Sha256, string Subdirectory = "");

/// <summary>
/// A language server the foreign-backend tests can drive, and how to obtain it.
/// </summary>
/// <param name="Key">Short name; also the cache directory and the environment-variable suffix.</param>
/// <param name="ExecutableName">The file inside the archive, without a platform extension.</param>
/// <param name="ReleaseUrlFormat">Format string taking the version and the asset name.</param>
/// <param name="ExecutableSubdirectory">
/// Where inside the archive the executable sits, relative to the extraction directory, with <c>{0}</c> for
/// the version. Empty for an archive that is just the binary — which the first three are.
/// <para>
/// clangd is not: it ships <c>bin/</c> beside a <c>lib/clang/&lt;major&gt;/include</c> tree that it locates
/// relative to its own path, so the binary cannot be lifted out. Flattening it appears to work — a fixture
/// with no <c>#include</c> does not care that the resource directory is missing — and breaks on the first
/// one that includes anything, which is the worst way for this to fail.
/// </para>
/// </param>
internal sealed record ForeignServerSource(
    string Key,
    string Version,
    string ExecutableName,
    string ReleaseUrlFormat,
    DigestProvenance Provenance,
    ForeignAsset[] Assets,
    string ExecutableSubdirectory = "")
{
    public bool IsPowerShellModule { get; init; }
    public string? GoModuleChecksum { get; init; }
    public string? ChecksumMismatch { get; set; }
}

/// <summary>
/// Fetches the pinned third-party language servers the foreign-backend tests need, into a gitignored
/// cache inside the repository.
///
/// <para>
/// <b>Why fetched rather than committed.</b> Each is several megabytes per platform against a repository
/// whose whole history is a fraction of that, and every version bump would add the same again,
/// permanently, because binaries do not delta. A pinned URL plus a checksum buys the same determinism for
/// a one-line diff. For one of these servers it is also a licensing requirement rather than a preference:
/// see <c>docs/foreign-language-servers.md</c>.
/// </para>
///
/// <para>
/// <b>The checksum is not decoration.</b> This downloads an executable and then runs it. A mismatch
/// aborts rather than falling back, because the one failure worth refusing outright is executing
/// something other than what was pinned.
/// </para>
///
/// <para>
/// <b>On adding a third.</b> The value of these tests is independence — a client and server written by
/// one hand agree with each other rather than with the specification — and the first two capture most of
/// it. A further server should earn its place by exercising a protocol <em>shape</em> neither of these
/// does, not by being another server. The shapes currently unexercised by anything real are the
/// <c>pipe</c> and <c>websocket</c> transports, and a server that defers its analysis to save.
/// </para>
/// </summary>
internal static class ForeignServerAcquisition
{
    /// <summary>Set to a falsy value to keep a machine off the network; the tests then skip, visibly.</summary>
    public const string OptOutVariable = "HEXIDE_FOREIGN_LSP_DOWNLOAD";

    /// <summary>
    /// A Markdown linter. Publishes a checksum beside every asset, so its digests are attested.
    /// </summary>
    public static readonly ForeignServerSource Markdown = new(
        Key: "markdown",
        Version: "0.2.79",
        ExecutableName: "rumdl",
        ReleaseUrlFormat: "https://github.com/rvben/rumdl/releases/download/v{0}/{1}",
        Provenance: DigestProvenance.Publisher,
        Assets:
        [
            new("win-x64", "rumdl-v0.2.79-x86_64-pc-windows-msvc.zip",
                "07D12118C143976FADAAF7D053AC6BE328798CE3B59B3F774572AC946B123672"),
            // Deliberate x64 emulation on Windows on Arm (#3139); same archive and digest provenance.
            new("win-arm64", "rumdl-v0.2.79-x86_64-pc-windows-msvc.zip",
                "07D12118C143976FADAAF7D053AC6BE328798CE3B59B3F774572AC946B123672"),
            new("linux-x64", "rumdl-v0.2.79-x86_64-unknown-linux-musl.tar.gz",
                "a85ae77c6880616118e10dda1e36292df59815bcfbf767201736ff6971213cf3"),
            new("linux-arm64", "rumdl-v0.2.79-aarch64-unknown-linux-musl.tar.gz",
                "f2ccb236a6b62b9980711a2f54c1e0d8d91ceaea5d7313d0b1a615237b3130bf"),
            new("osx-x64", "rumdl-v0.2.79-x86_64-apple-darwin.tar.gz",
                "09cca63968f9a3f35faab71ac8d09bda1a96ba4e0e38cac54bfb7b544523075f"),
            new("osx-arm64", "rumdl-v0.2.79-aarch64-apple-darwin.tar.gz",
                "8c0ecf93a61bf612df5f6c6f22813d066a6f51a5680f3c12da49b93ed892aebb"),
        ]);

    /// <summary>
    /// A LaTeX server, and the reason for a second one.
    ///
    /// <para>
    /// It is by a different author under a different licence, which is the point: the first foreign server
    /// established that HexIDE can talk to something it did not write, and a second establishes that it
    /// was not accidentally shaped around that one server's habits. It also claims <c>.cls</c>, which is a
    /// VB6 class module and a LaTeX class file both — so the collision this project reasons about becomes
    /// something the suite can actually exercise rather than argue from.
    /// </para>
    ///
    /// <para>
    /// Its digests are <b>computed here</b>, because it publishes none. The Linux build is the musl one,
    /// which runs on any distribution rather than only where its glibc matches.
    /// </para>
    /// </summary>
    public static readonly ForeignServerSource Latex = new(
        Key: "latex",
        Version: "5.26.0",
        ExecutableName: "texlab",
        ReleaseUrlFormat: "https://github.com/latex-lsp/texlab/releases/download/v{0}/{1}",
        Provenance: DigestProvenance.ComputedHere,
        Assets:
        [
            new("win-x64", "texlab-x86_64-windows.zip",
                "cb028d44c3d2b85d36a2ed52d41a0ff43a341b1f04c500c56c4524c4eb72b316"),
            // Deliberate x64 emulation on Windows on Arm (#3139); same archive and digest provenance.
            new("win-arm64", "texlab-x86_64-windows.zip",
                "cb028d44c3d2b85d36a2ed52d41a0ff43a341b1f04c500c56c4524c4eb72b316"),
            new("linux-x64", "texlab-x86_64-alpine.tar.gz",
                "66ed15ef745076a2d50594a13badbb9e8d54dd4eda2e2bbcf2bf9f8d97d27896"),
            new("linux-arm64", "texlab-aarch64-linux.tar.gz",
                "a85cdfcd22454b8d8550f4b0f0620c45ab51760f302fac7a12bc18a890f70f8c"),
            new("osx-x64", "texlab-x86_64-macos.tar.gz",
                "6091611f756b28e1a57612b130c196df4b0bb6e22dde5cf5d890578513397daf"),
            new("osx-arm64", "texlab-aarch64-macos.tar.gz",
                "af7972ffd230711ba04ada9b69cc32ce9111d9196ba69538062872faefdbee56"),
        ]);

    /// <summary>
    /// A C/C++ server, and the reason a fourth was worth adding.
    ///
    /// <para>
    /// It is on a <b>fourth framework</b> — LLVM's own hand-rolled transport in clang-tools-extra, not
    /// tower-lsp, lsp-server or vscode-languageserver-node — which is the bar this suite sets. And it is
    /// the only server here that answers <c>textDocument/declaration</c> <b>differently</b> from
    /// <c>textDocument/definition</c>: C++ separates a header's declaration from its definition, so the
    /// two requests return different lines and the difference can be asserted rather than assumed.
    /// </para>
    ///
    /// <para>
    /// Its digests are <b>computed here</b>, because it publishes no checksum file. The macOS asset is a
    /// universal binary, so one file and one digest serve both Mac RIDs rather than a special case. There
    /// is <b>no Linux arm64 build</b> — clangd publishes x86-64 only — so that platform finds nothing and
    /// its tests skip; that is correct, but it would go red on an arm64 Linux runner under
    /// <c>HEXIDE_REQUIRE_FOREIGN_LSP=1</c>. CI is x64, so it does not bite today.
    /// </para>
    ///
    /// <para>
    /// The Linux build is glibc rather than musl, because clangd offers no musl build — so the "musl where
    /// offered" rule yields nothing here. Measured: it needs no more than <c>GLIBC_2.18</c> and links only
    /// libc/libm/libdl/libpthread/librt, so CI's 2.39 and the container's are far above the floor. It will
    /// not run on Alpine.
    /// </para>
    /// </summary>
    public static readonly ForeignServerSource Cpp = new(
        Key: "cpp",
        Version: "22.1.6",
        ExecutableName: "clangd",
        // No `v` on the tag, unlike the other two.
        ReleaseUrlFormat: "https://github.com/clangd/clangd/releases/download/{0}/{1}",
        Provenance: DigestProvenance.ComputedHere,
        Assets:
        [
            new("win-x64", "clangd-windows-22.1.6.zip",
                "ce54f16e0b4fd76d450eeda9664420b195360b73febcfe40e661108fa57f2ce1"),
            // Deliberate x64 emulation on Windows on Arm (#3139); same archive and digest provenance.
            new("win-arm64", "clangd-windows-22.1.6.zip",
                "ce54f16e0b4fd76d450eeda9664420b195360b73febcfe40e661108fa57f2ce1"),
            new("linux-x64", "clangd-linux-22.1.6.zip",
                "a9c77443af2e447ed467e84771848d3a6ac1c56f84bcfcde717e66318de77cfa"),
            // One universal binary, so the same file and digest twice rather than a special case.
            new("osx-x64", "clangd-mac-22.1.6.zip",
                "631aef462556cbd74e0ebaae1778a38d1997d0ba3371652ca54f82652a179e7d"),
            new("osx-arm64", "clangd-mac-22.1.6.zip",
                "631aef462556cbd74e0ebaae1778a38d1997d0ba3371652ca54f82652a179e7d"),
        ],
        ExecutableSubdirectory: "clangd_{0}/bin");

    /// <summary>
    /// A Python linter, and the only server here that will not say a word unless it is asked.
    ///
    /// <para>
    /// <b>It earns its place on protocol shape, not on framework.</b> It is on <c>lsp-server</c>, the same
    /// crate texlab uses, so it adds no framework diversity at all — and that is stated rather than glossed,
    /// because the bar the other four cleared was the framework one. This one is here because it delivers
    /// diagnostics by the <b>pull</b> model: it advertises <c>diagnosticProvider</c> and answers
    /// <c>textDocument/diagnostic</c>, and it publishes <em>nothing</em> unbidden. Measured against 0.16.7,
    /// not assumed.
    /// </para>
    ///
    /// <para>
    /// <b>Which is exactly why it, and not <c>gopls</c>.</b> A server that pulls and never pushes makes a
    /// client that does not ask fail <em>loudly</em> — no diagnostics at all, for a file that plainly has a
    /// problem. gopls also pulls, but only when switched on by a setting, so the same broken client would
    /// see a working push path and never learn. Between two servers that exercise a path, the one that fails
    /// loudly when it is unsupported is worth more than the one that degrades politely.
    /// </para>
    ///
    /// <para>
    /// Its digests are <b>publisher-attested</b>: a <c>.sha256</c> is released beside every asset. Each
    /// tarball extracts into a directory named after itself while the Windows zip is flat, which is what
    /// <see cref="ForeignAsset.Subdirectory"/> exists for.
    /// </para>
    /// </summary>
    public static readonly ForeignServerSource Python = new(
        Key: "python",
        Version: "0.16.7",
        ExecutableName: "ruff",
        // No `v` on the tag, as with clangd.
        ReleaseUrlFormat: "https://github.com/astral-sh/ruff/releases/download/{0}/{1}",
        Provenance: DigestProvenance.Publisher,
        Assets:
        [
            new("win-x64", "ruff-x86_64-pc-windows-msvc.zip",
                "a099e761fb841fc33d44031aa37e16a3d154922fd3da284396e58ae687973e45"),
            // Deliberate x64 emulation on Windows on Arm (#3139); same archive and digest provenance.
            new("win-arm64", "ruff-x86_64-pc-windows-msvc.zip",
                "a099e761fb841fc33d44031aa37e16a3d154922fd3da284396e58ae687973e45"),
            new("linux-x64", "ruff-x86_64-unknown-linux-musl.tar.gz",
                "8d28939cf5cabe54a2f8f7cbfab52c643436d1bc70474198181db9e48f504411",
                Subdirectory: "ruff-x86_64-unknown-linux-musl"),
            new("linux-arm64", "ruff-aarch64-unknown-linux-musl.tar.gz",
                "dd669efe4ac74ffd5842b26147c36cdd6c93b9cf0d10d5e53c12ec5b44f540bd",
                Subdirectory: "ruff-aarch64-unknown-linux-musl"),
            new("osx-x64", "ruff-x86_64-apple-darwin.tar.gz",
                "6f3b98ec349f470b7efde5294d44e5171613ddaac3c251a918a7946b303d3ec2",
                Subdirectory: "ruff-x86_64-apple-darwin"),
            new("osx-arm64", "ruff-aarch64-apple-darwin.tar.gz",
                "80221a5e0b1ae29262a74496f2ad1380c1ab52b3edd8cee13ec76d8acff406ca",
                Subdirectory: "ruff-aarch64-apple-darwin"),
        ]);

    /// <summary>
    /// The reference implementation's servers, hosted on Node.
    ///
    /// <para>
    /// <b>Worth a runtime dependency, which the others are not.</b> <c>vscode-languageserver-node</c> is
    /// the library the specification is written around, and where the prose is ambiguous its behaviour is
    /// what server authors treat as correct. Testing against it is testing against the de facto normative
    /// reading, which no amount of Rust servers substitutes for.
    /// </para>
    ///
    /// <para>
    /// It cannot be fetched the way the others are: the published package will not run from its own
    /// tarball — verified, it fails on a missing dependency — so the tree is reproduced with
    /// <c>npm ci</c> against a committed lockfile. That lockfile is a text manifest, not a binary, so it
    /// lives in the repository while the installed tree does not.
    /// </para>
    /// </summary>
    // On Windows on Arm this uses setup-node's Node runtime and the same npm lockfile, with no native archive.
    public static readonly ForeignServerSource Json = new(
        Key: "node",
        Version: "4.10.0",
        ExecutableName: "vscode-json-language-server",
        ReleaseUrlFormat: "",          // installed by npm, not downloaded
        Provenance: DigestProvenance.Lockfile,
        Assets: []);

    private const string GoModule = "golang.org/x/tools/gopls";

    /// <summary>
    /// gopls publishes module tags. The h1 digest comes from sum.golang.org's record for v0.25.0,
    /// verified by the Go tool, and pins the source rather than an executable archive (#6948).
    /// </summary>
    public static readonly ForeignServerSource Go = new(
        Key: "gopls",
        Version: "v0.25.0",
        ExecutableName: "gopls",
        ReleaseUrlFormat: "",
        Provenance: DigestProvenance.GoChecksumDatabase,
        Assets: [])
    {
        GoModuleChecksum = "h1:BF5h3/yaq+++w+mMRlp1Iggdt7sgCRrCIXoWAcgises=",
    };

    /// <summary>Where the lockfile that pins the Node tree lives, relative to the repository root.</summary>
    public const string NodeManifestDirectory = "tools/node-lsp";

    // The v4.7.0 GitHub release asset (458036418) publishes this digest in its API metadata.
    // One module archive serves all platforms, including Windows on Arm, via their local PowerShell 7.
    public static readonly ForeignServerSource PowerShell = new(
        Key: "powershell",
        Version: "4.7.0",
        ExecutableName: "Start-EditorServices.ps1",
        ReleaseUrlFormat: "https://github.com/PowerShell/PowerShellEditorServices/releases/download/v{0}/{1}",
        Provenance: DigestProvenance.ReleaseAssetDigest,
        Assets:
        [
            new("any", "PowerShellEditorServices.zip",
                "5084f0326cc88539e9d880b08f6c52ce5be4672bb8ecee8921e35f8895a6b9d7"),
        ],
        ExecutableSubdirectory: "PowerShellEditorServices")
    {
        IsPowerShellModule = true,
    };

    private static readonly string[] NodeManifests = ["package.json", "package-lock.json"];

    /// <summary>
    /// Installs the Node servers, if Node is present, and answers with the entry-point script.
    ///
    /// <para>
    /// The manifests are copied into <c>artifacts/</c> and installed there rather than beside the
    /// lockfile, so <c>node_modules</c> can never appear in the tree even briefly.
    /// </para>
    /// </summary>
    public static string? EnsureNodeServerAvailable()
    {
        lock (Gate)
        {
            if (Attempted.TryGetValue("node-script", out var already)) return already;
            var path = AcquireNodeServer();
            Attempted["node-script"] = path;
            return path;
        }
    }

    private static string? AcquireNodeServer()
    {
        if (RepositoryRoot() is not { } root) return null;

        var manifestDirectory = Path.Combine(root, NodeManifestDirectory.Replace('/', Path.DirectorySeparatorChar));
        var install = Path.Combine(CacheRoot(), "node", Json.Version);
        var modules = Path.Combine(install, "node_modules");
        var entryPoint = Path.Combine(
            modules, "vscode-langservers-extracted", "bin", Json.ExecutableName);

        try
        {
            if (File.Exists(entryPoint) && NodeManifestsMatch(manifestDirectory, install)) return entryPoint;
            if (Environment.GetEnvironmentVariable(OptOutVariable) is "0" or "false" or "off") return null;
            if (FindNode() is null) return null;

            if (Directory.Exists(modules)) Directory.Delete(modules, recursive: true);
            Directory.CreateDirectory(install);
            foreach (var manifest in NodeManifests)
            {
                var source = Path.Combine(manifestDirectory, manifest);
                if (!File.Exists(source)) return null;
                File.Copy(source, Path.Combine(install, manifest), overwrite: true);
            }

            // `ci`, never `install`: it installs exactly the locked tree and refuses if the lockfile and
            // the manifest disagree, which is the whole reason the lockfile is committed. No package's install script
            // runs: nothing fetched for a test executes before a test starts it (#8111).
            const string arguments = "ci --ignore-scripts --no-audit --no-fund";
            var npm = new System.Diagnostics.ProcessStartInfo
            {
                FileName = OperatingSystem.IsWindows() ? "cmd.exe" : "npm",
                Arguments = OperatingSystem.IsWindows() ? $"/c npm {arguments}" : arguments,
                WorkingDirectory = install,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var process = System.Diagnostics.Process.Start(npm);
            if (process is null) return null;
            if (process.WaitForExit(milliseconds: 300_000) && process.ExitCode == 0)
                return File.Exists(entryPoint) ? entryPoint : null;

            // A failed install can leave the entry point behind. Invalidate the cache so the next run retries.
            File.Delete(Path.Combine(install, "package-lock.json"));
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            return null;
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception
                                    or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static bool NodeManifestsMatch(string manifestDirectory, string install)
    {
        foreach (var manifest in NodeManifests)
        {
            var source = Path.Combine(manifestDirectory, manifest);
            var cached = Path.Combine(install, manifest);
            if (!File.Exists(source) || !File.Exists(cached)
                || !File.ReadAllBytes(source).AsSpan().SequenceEqual(File.ReadAllBytes(cached)))
                return false;
        }
        return true;
    }

    /// <summary>The Node executable, or null when it is not installed.</summary>
    public static string? FindNode()
    {
        var exeName = OperatingSystem.IsWindows() ? "node.exe" : "node";
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "")
                     .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim('"'), exeName);
                if (File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException) { /* a malformed PATH entry is not this helper's problem */ }
        }
        return null;
    }

    private static string? RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !(Directory.Exists(Path.Combine(dir.FullName, "IDE"))
                             && Directory.Exists(Path.Combine(dir.FullName, "LspServer"))))
            dir = dir.Parent;
        return dir?.FullName;
    }

    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, string?> Attempted = [];

    /// <summary>
    /// The cached executable for one server, downloading it once if needed, or null when it cannot be
    /// obtained.
    ///
    /// <para>
    /// Attempted at most once per server per process and guarded, because xunit runs classes in parallel
    /// and two collections racing to write one file is a flake that would look like a corrupt download.
    /// </para>
    /// </summary>
    public static string? EnsureAvailable(ForeignServerSource server)
    {
        lock (Gate)
        {
            if (Attempted.TryGetValue(server.Key, out var already)) return already;
            var path = Acquire(server);
            Attempted[server.Key] = path;
            return path;
        }
    }

    internal static string? Acquire(ForeignServerSource server, HttpClient? client = null)
    {
        if (server.Provenance == DigestProvenance.GoChecksumDatabase) return AcquireGoServer(server);

        if (AssetForThisPlatform(server) is not { } asset) return null;

        var exeName = OperatingSystem.IsWindows() && !server.IsPowerShellModule
            ? server.ExecutableName + ".exe" : server.ExecutableName;
        var directory = Path.Combine(CacheRoot(), server.Key, server.Version, asset.Rid);

        // An asset may override the server's layout, because one publisher nests differently per platform;
        // see the note on ForeignAsset.Subdirectory. Path.Combine drops an empty segment, so a flat archive
        // is unaffected by either.
        var nested = asset.Subdirectory is { Length: > 0 }
            ? asset.Subdirectory
            : string.Format(server.ExecutableSubdirectory, server.Version);
        var extractedDirectory = server.IsPowerShellModule ? Path.Combine(directory, "module") : directory;
        var executable = Path.Combine(
            extractedDirectory, nested.Replace('/', Path.DirectorySeparatorChar), exeName);

        // The common case: already fetched by an earlier run, or restored from the CI cache.
        if (File.Exists(executable)) return executable;

        if (client is null && Environment.GetEnvironmentVariable(OptOutVariable) is ("0" or "false" or "off")) return null;

        try
        {
            Directory.CreateDirectory(directory);
            var archive = DownloadVerified(server, asset, directory, client);
            if (archive is null) return null;
            if (server.IsPowerShellModule)
                ExtractModule(archive, extractedDirectory);
            else
                Extract(archive, directory);
            File.Delete(archive);

            if (!File.Exists(executable)) return null;
            if (!server.IsPowerShellModule) MakeExecutable(executable);
            return executable;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException)
        {
            // Offline, or a transient failure. The caller skips visibly and says why; it must never
            // silently pass, which is the whole point of ForeignServerFactAttribute.
            return null;
        }
    }

    private static string? AcquireGoServer(ForeignServerSource server)
    {
        if (ForeignServer.FindOnPath("go") is not { } go || server.GoModuleChecksum is not { } checksum)
            return null;

        // A cache hit must match the source pin as well as the version. Hash the h1 text to get a
        // directory name that is safe on every platform.
        var pin = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(checksum)));
        var directory = Path.Combine(CacheRoot(), server.Key, server.Version,
            System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier, pin);
        var name = OperatingSystem.IsWindows() ? server.ExecutableName + ".exe" : server.ExecutableName;
        var executable = Path.Combine(directory, name);
        if (File.Exists(executable)) return executable;
        if (Environment.GetEnvironmentVariable(OptOutVariable) is "0" or "false" or "off") return null;

        // Keep build caches out of the cache CI uploads. Stage GOBIN beside the final file so another
        // test process can only see the executable after verification and a successful install.
        var buildCache = Path.Combine(Path.GetDirectoryName(CacheRoot())!, "gopls-build");
        var staging = Path.Combine(directory, Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(staging);
            var command = new ProcessStartInfo(go)
            {
                WorkingDirectory = staging,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            command.Environment["GOBIN"] = staging;
            command.Environment["GOFLAGS"] = "-mod=mod";
            command.Environment["GOTOOLCHAIN"] = "local";
            command.Environment["GOENV"] = "off";
            command.Environment["GOSUMDB"] = "sum.golang.org";
            command.Environment["GONOSUMDB"] = "none";
            command.Environment["GOWORK"] = "off";
            command.Environment["GO111MODULE"] = "on";
            // Go stores the checksum database's signed tree head under GOPATH, outside GOMODCACHE.
            command.Environment["GOPATH"] = buildCache;
            command.Environment["GOMODCACHE"] = Path.Combine(buildCache, "modules");
            command.Environment["GOCACHE"] = Path.Combine(buildCache, "objects");
            var versionedModule = $"{GoModule}@{server.Version}";
            var download = RunGo(command, "mod", "download", "-json", versionedModule);
            if (download is null) return null;
            using var receipt = JsonDocument.Parse(download);
            var actual = receipt.RootElement.ValueKind == JsonValueKind.Object
                && receipt.RootElement.TryGetProperty("Sum", out var sum) && sum.ValueKind == JsonValueKind.String
                ? sum.GetString()
                : null;
            if (!string.Equals(actual, checksum, StringComparison.Ordinal))
            {
                server.ChecksumMismatch = $"Checksum mismatch for {versionedModule}: expected {checksum}, "
                    + $"got {actual ?? "no checksum"}. Refusing to build or run it.";
                return null;
            }

            if (RunGo(command, "install", versionedModule) is null) return null;
            try { File.Move(Path.Combine(staging, name), executable); }
            catch (IOException) when (File.Exists(executable)) { /* Another process published the same pin. */ }
            return executable;
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception
                                    or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
        finally
        {
            try { Directory.Delete(staging, recursive: true); }
            catch (IOException) { /* A staging directory is never a cache hit. */ }
            catch (UnauthorizedAccessException) { /* The directory can be removed with the cache. */ }
        }
    }

    private static string? RunGo(ProcessStartInfo command, params string[] arguments)
    {
        command.ArgumentList.Clear();
        foreach (var argument in arguments) command.ArgumentList.Add(argument);
        using var process = Process.Start(command);
        if (process is null) return null;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(600_000))
        {
            process.Kill(entireProcessTree: true);
            return null;
        }
        stderr.GetAwaiter().GetResult();
        return process.ExitCode == 0 ? stdout.GetAwaiter().GetResult() : null;
    }

    private static ForeignAsset? AssetForThisPlatform(ForeignServerSource server)
    {
        var os =
            OperatingSystem.IsWindows() ? "win" :
            OperatingSystem.IsLinux() ? "linux" :
            OperatingSystem.IsMacOS() ? "osx" : null;
        if (os is null) return null;

        var arch = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture switch
        {
            System.Runtime.InteropServices.Architecture.X64 => "x64",
            System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
            _ => null,
        };
        if (arch is null) return null;

        return Array.Find(server.Assets, a => a.Rid == $"{os}-{arch}")
            ?? Array.Find(server.Assets, a => a.Rid == "any");
    }

    private static string? DownloadVerified(
        ForeignServerSource server, ForeignAsset asset, string directory, HttpClient? client)
    {
        var url = string.Format(server.ReleaseUrlFormat, server.Version, asset.FileName);
        var path = Path.Combine(directory, asset.FileName);
        using var ownedClient = client is null ? new HttpClient { Timeout = Timeout.InfiniteTimeSpan } : null;
        DownloadRetry.ToFile(client ?? ownedClient!, url, path, TimeSpan.FromMinutes(5));
        return VerifyDownload(server, asset, path);
    }

    internal static string? VerifyDownload(ForeignServerSource server, ForeignAsset asset, string path)
    {
        string actual;
        using (var stream = File.OpenRead(path))
            actual = Convert.ToHexString(SHA256.HashData(stream));

        if (!actual.Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            // Discovery must not throw: xunit v3 discards the test. An ordinary Fact reports this
            // even when foreign servers are optional; see RequiredServersTests.
            server.ChecksumMismatch =
                $"Checksum mismatch for {asset.FileName}: expected {asset.Sha256}, got {actual}. "
              + "Refusing to run it.";
            File.Delete(path);
            return null;
        }

        return path;
    }

    private static void Extract(string archive, string directory)
    {
        if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ZipFile.ExtractToDirectory(archive, directory, overwriteFiles: true);
            return;
        }

        using var file = File.OpenRead(archive);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        TarFile.ExtractToDirectory(gzip, directory, overwriteFiles: true);
    }

    private static void ExtractModule(string archive, string directory)
    {
        // Publish only the complete module. A failed extraction can leave the start script
        // present before the files it loads, which would otherwise look like a cache hit.
        var staging = directory + "-" + Guid.NewGuid().ToString("N");
        try
        {
            Extract(archive, staging);
            Directory.Move(staging, directory);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static void MakeExecutable(string path)
    {
        if (OperatingSystem.IsWindows()) return;

        // Tar carries the mode, but only if the extractor applied it — and a zip does not carry one at all.
        // Setting it unconditionally on Unix is cheaper than discovering the difference as "permission
        // denied" from a process start.
        File.SetUnixFileMode(
            path,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
          | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
          | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
    }

    /// <summary>
    /// Where downloads live: under the repository's <c>artifacts/</c>, so one fetch serves every suite and
    /// both platforms — the Windows and WSL runs share a working tree.
    ///
    /// <para>
    /// <b>Deliberately not inside a source directory.</b> This used to sit at
    /// <c>IDE/HexIDE.Tests/tools/</c>, which on disk is <c>Tools/</c> — an existing directory holding
    /// tracked test source — and was ignored by a lowercase rule that matched only because git on Windows
    /// is case-insensitive. Downloaded binaries do not belong among source files under any casing, and
    /// <c>artifacts/</c> is already ignored and is what it means.
    /// </para>
    /// </summary>
    internal static string CacheRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !(Directory.Exists(Path.Combine(dir.FullName, "IDE"))
                             && Directory.Exists(Path.Combine(dir.FullName, "LspServer"))))
            dir = dir.Parent;

        // Falling back to the temp directory rather than failing: an unusual layout should cost a slower
        // cache, not the tests.
        return dir is null
            ? Path.Combine(Path.GetTempPath(), "hexide-foreign-lsp")
            : Path.Combine(dir.FullName, "artifacts", "foreign-lsp");
    }
}
