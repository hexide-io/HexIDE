using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using HexIDE.Dap;
using HexIDE.Tests.LspClient;

namespace HexIDE.Tests.DebugAdapter;

internal sealed record ForeignAdapterAsset(string Url, string Sha256, string EntryPoint);
internal sealed record ForeignAdapterResolution(DapProcessOptions? Options, string? Unavailable, bool ChecksumMismatch = false, bool NoBuildForPlatform = false);

internal static class ForeignAdapterAcquisition
{
    internal const string DebugpyVersion = "1.8.22";
    internal const string NetcoredbgVersion = "3.2.0-1092";
    private const string MockDebugCommit = "02e388deba274c8a80598940587d7af07e1a607e";
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, ForeignAdapterResolution> Resolved = [];

    // 0.52.0 at 02e388de. ComputedHere: GitHub publishes no digest for the source archive.
    // Lockfile: the verified archive also pins package-lock.json, whose integrity hashes npm ci checks.
    private static readonly ForeignAdapterAsset MockDebugAsset = new(
        $"https://codeload.github.com/microsoft/vscode-mock-debug/tar.gz/{MockDebugCommit}",
        "a8a314196345c3627d04ed52e05ffb11010374c568687aacdda9b89ebf6f26a7", "out/debugAdapter.js");

    // Publisher-attested: PyPI's version JSON and GitHub's release asset digests, respectively.
    internal static ForeignAdapterAsset Asset(string adapter, string rid) => adapter == "debugpy"
        ? new("https://files.pythonhosted.org/packages/56/3d/c7dc9f35bc9e22cdb53679f844bee40fd5cff871862f60595869a433400d/debugpy-1.8.22-py2.py3-none-any.whl",
            "a9e9d3550e15ca479c59333e90845029190531f0cacfedab3b815a57bd913947", "debugpy/adapter/__main__.py")
        : rid switch
        {
            "linux-x64" => Netcoredbg("netcoredbg-linux-amd64.tar.gz", "080eb3b2d2152465f599d3b33d1ee6e747794e11cc0a3773ec689f5e5f2c5afa", "netcoredbg/netcoredbg"),
            "linux-arm64" => Netcoredbg("netcoredbg-linux-arm64.tar.gz", "065ff49badec8a695dbea2de6ab6a330c774a191e426a217ab8cc05250627ccb", "netcoredbg/netcoredbg"),
            "win-x64" => Netcoredbg("netcoredbg-win64.zip", "3c410a45fa502415203a94fcb88654af65bf8e3dac158a5527a722e7a6b9274a", "netcoredbg/netcoredbg.exe"),
            "osx-arm64" => Netcoredbg("netcoredbg-osx-arm64.zip", "f4fa33b3ff874910cc184b4bb3b9c56d0abdf5c6521cee0b144d7c6e4a6e59ea", "netcoredbg/netcoredbg"),
            _ => throw new PlatformNotSupportedException($"No pinned netcoredbg asset for {rid}."),
        };

    private static ForeignAdapterAsset Netcoredbg(string file, string digest, string entry) =>
        new($"https://github.com/Samsung/netcoredbg/releases/download/{NetcoredbgVersion}/{file}", digest, entry);

    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !(Directory.Exists(Path.Combine(directory.FullName, "IDE"))
                                      && Directory.Exists(Path.Combine(directory.FullName, "LspServer"))))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the repository.");
    }

    internal static ForeignAdapterResolution Resolve(string adapter)
    {
        lock (Gate)
        {
            if (Resolved.TryGetValue(adapter, out var result)) return result;
            try { result = Acquire(adapter); }
            catch (InvalidDataException error) { result = new(null, error.Message, true); }
            catch (Exception error)
            { result = new(null, $"{adapter}: {error.GetType().Name}: {error.Message}"); }
            return Resolved[adapter] = result;
        }
    }

    private static ForeignAdapterResolution Acquire(string adapter)
    {
        if (adapter == "mock-debug") return AcquireMockDebug();
        if (adapter == "netcoredbg" && OperatingSystem.IsWindows() && RuntimeInformation.OSArchitecture == Architecture.Arm64)
            return new(null, "netcoredbg publishes no Windows Arm build, and its x64 build crashes with an access violation launching an Arm program (#3548).",
                NoBuildForPlatform: true);
        // 3.2.0-1092's release has osx-arm64 and no Intel macOS asset, and an Intel Mac can't run an arm64 build. Found by
        // the first macos-15-intel run (#5564).
        if (adapter == "netcoredbg" && OperatingSystem.IsMacOS() && RuntimeInformation.OSArchitecture == Architecture.X64)
            return new(null, $"netcoredbg {NetcoredbgVersion} publishes no Intel macOS build, and an Intel Mac can't run its arm64 one (#5564).",
                NoBuildForPlatform: true);
        var pythonSearch = adapter == "debugpy" ? FindPython() : default;
        var python = pythonSearch.Path;
        if (adapter == "debugpy" && python is null) return new(null, pythonSearch.Unavailable);
        var os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        var arch = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
        var asset = Asset(adapter, $"{os}-{arch}");
        var version = adapter == "debugpy" ? DebugpyVersion : NetcoredbgVersion;
        var directory = Path.Combine(RepositoryRoot(), "artifacts", "foreign-dap", adapter, version, $"{os}-{arch}");
        var archive = Path.Combine(directory, Path.GetFileName(new Uri(asset.Url).AbsolutePath));
        if (!File.Exists(archive))
        {
            if (Environment.GetEnvironmentVariable("HEXIDE_FOREIGN_LSP_DOWNLOAD") is "0" or "false" or "off")
                return new(null, $"{adapter} {version} is not cached; HEXIDE_FOREIGN_LSP_DOWNLOAD disables acquisition.");
            Directory.CreateDirectory(directory);
            using var http = new HttpClient();
            DownloadVerified(http, asset.Url, asset.Sha256, archive);
        }
        // Recheck even a cached archive before extraction/execution. An interrupted extraction is never reused.
        Verify(archive, asset.Sha256);
        var extracted = Path.Combine(directory, "extracted");
        if (Directory.Exists(extracted)) Directory.Delete(extracted, recursive: true);
        Directory.CreateDirectory(extracted);
        if (archive.EndsWith(".tar.gz", StringComparison.Ordinal)) ExtractTarGz(archive, extracted);
        else ZipFile.ExtractToDirectory(archive, extracted);
        var entry = Path.Combine(extracted, asset.EntryPoint.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(entry)) throw new IOException($"Pinned {adapter} archive lacks {asset.EntryPoint}.");
        if (adapter == "debugpy")
            return new(new(python!)
            {
                Arguments = [entry],
                Environment = new Dictionary<string, string?>
                {
                    ["PYTHONPATH"] = extracted, ["PYTHONNOUSERSITE"] = "1", ["PYTHONDONTWRITEBYTECODE"] = "1",
                    ["PYDEVD_DISABLE_FILE_VALIDATION"] = "1",
                },
                ShutdownTimeout = TimeSpan.FromSeconds(10),
            }, null);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(entry, File.GetUnixFileMode(entry) | UnixFileMode.UserExecute);
        return new(new(entry) { Arguments = ["--interpreter=vscode"], ShutdownTimeout = TimeSpan.FromSeconds(10) }, null);
    }

    private static ForeignAdapterResolution AcquireMockDebug()
    {
        var directory = Path.Combine(RepositoryRoot(), "artifacts", "foreign-dap", "mock-debug", MockDebugCommit);
        var archive = Path.Combine(directory, "source.tar.gz");
        var downloadsDisabled = Environment.GetEnvironmentVariable("HEXIDE_FOREIGN_LSP_DOWNLOAD") is "0" or "false" or "off";
        if (!File.Exists(archive))
        {
            if (downloadsDisabled)
                return new(null, $"mock-debug 0.52.0 at {MockDebugCommit} is not cached; HEXIDE_FOREIGN_LSP_DOWNLOAD disables acquisition.");
            Directory.CreateDirectory(directory);
            using var http = new HttpClient();
            DownloadVerified(http, MockDebugAsset.Url, MockDebugAsset.Sha256, archive);
        }

        Verify(archive, MockDebugAsset.Sha256);
        var node = ForeignServerAcquisition.FindNode();
        if (node is null) return new(null, "mock-debug requires Node on PATH (CI installs 22).");
        var extracted = Path.Combine(directory, "extracted");
        var entry = Path.Combine(extracted, MockDebugAsset.EntryPoint);
        if (!File.Exists(entry))
        {
            if (downloadsDisabled)
                return new(null, "mock-debug is not built; HEXIDE_FOREIGN_LSP_DOWNLOAD disables npm acquisition.");
            var staging = Path.Combine(directory, $"build-{Guid.NewGuid():N}.partial");
            Directory.CreateDirectory(staging);
            try
            {
                ExtractTarGz(archive, staging);
                var source = Path.Combine(staging, $"vscode-mock-debug-{MockDebugCommit}");
                // Keep lifecycle scripts off: keytar's prebuild installer fetches a binary outside the lockfile.
                const string install = "ci --ignore-scripts --no-audit --no-fund";
                RunBuildTool(OperatingSystem.IsWindows() ? "cmd.exe" : "npm",
                    OperatingSystem.IsWindows() ? $"/c npm {install}" : install, source, TimeSpan.FromMinutes(5));
                RunBuildTool(node, "node_modules/typescript/bin/tsc -p .", source, TimeSpan.FromMinutes(5));
                if (!File.Exists(Path.Combine(source, MockDebugAsset.EntryPoint)))
                    throw new IOException($"mock-debug build did not produce {MockDebugAsset.EntryPoint}.");
                try { Directory.Move(source, extracted); }
                catch (IOException) when (File.Exists(entry)) { /* Another test process promoted a complete build. */ }
            }
            finally { Directory.Delete(staging, recursive: true); }
        }
        return new(new(node) { Arguments = [entry], ShutdownTimeout = TimeSpan.FromSeconds(10) }, null);
    }

    private static void ExtractTarGz(string archive, string extracted)
    {
        using var file = File.OpenRead(archive);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        TarFile.ExtractToDirectory(gzip, extracted, overwriteFiles: true);
    }

    internal static void RunBuildTool(string executable, string arguments, string directory, TimeSpan timeout)
    {
        using var process = Process.Start(new ProcessStartInfo(executable, arguments)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        }) ?? throw new IOException($"Could not start {executable}.");
        using var standardOutput = process.StandardOutput;
        using var standardError = process.StandardError;
        var output = new StringBuilder();
        var error = new StringBuilder();
        var stdout = ReadBuildToolOutput(standardOutput, output);
        var stderr = ReadBuildToolOutput(standardError, error);
        if (!process.WaitForExit(timeout))
        {
            process.Kill(entireProcessTree: true);
            Exception? readFailure = null;
            try { Task.WhenAll(stdout, stderr).WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult(); }
            catch (Exception exception) when (exception is TimeoutException or IOException) { readFailure = exception; }
            throw new IOException($"{executable} {arguments} did not finish within {timeout}.\n{Snapshot(output)}\n{Snapshot(error)}", readFailure);
        }
        stdout.GetAwaiter().GetResult();
        stderr.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
            throw new IOException($"{executable} {arguments} exited with code {process.ExitCode}.\n{output}\n{error}");

        static string Snapshot(StringBuilder captured)
        {
            lock (captured) return captured.ToString();
        }
    }

    // Keep text as it arrives so a pipe still open after the kill doesn't hide its earlier output.
    private static async Task ReadBuildToolOutput(StreamReader reader, StringBuilder captured)
    {
        var buffer = new char[4096];
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) != 0)
        {
            lock (captured) captured.Append(buffer, 0, count);
        }
    }

    internal static void DownloadVerified(HttpClient http, string url, string sha256, string archive)
    {
        var partial = archive + ".partial";
        try
        {
            DownloadRetry.ToFile(http, url, partial, TimeSpan.FromSeconds(60));
            Verify(partial, sha256);
            File.Move(partial, archive, overwrite: true);
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }

    internal static void Verify(string file, string expected)
    {
        using var stream = File.OpenRead(file);
        var actual = Convert.ToHexString(SHA256.HashData(stream));
        if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Checksum mismatch for {Path.GetFileName(file)}: expected {expected}, got {actual}. Refusing to run it.");
    }

    private static (string? Path, string? Unavailable) FindPython() =>
        FindPython((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator), File.Exists, ProbePython);

    internal static (string? Path, string? Unavailable) FindPython(IEnumerable<string> directories,
        Func<string, bool> exists, Func<string, (bool Exited, int ExitCode, string Output)> probe)
    {
        var paths = directories.ToArray();
        var names = OperatingSystem.IsWindows() ? new[] { "python.exe", "python3.exe" } : ["python3", "python"];
        var rejected = new List<string>();
        foreach (var name in names)
        foreach (var directory in paths)
        {
            var candidate = Path.Combine(directory.Trim('"'), name);
            if (!exists(candidate)) continue;
            string reason;
            try
            {
                var result = probe(candidate);
                if (!result.Exited) reason = "no exit within 5 s";
                else if (result.ExitCode != 0) reason = $"exit code {result.ExitCode}";
                else if (result.Output.StartsWith("Python 3.", StringComparison.Ordinal)) return (candidate, null);
                else
                {
                    var firstLine = result.Output.ReplaceLineEndings("\n").Split('\n')[0];
                    reason = $"printed \"{firstLine[..Math.Min(firstLine.Length, 200)]}\"";
                }
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException)
            { reason = $"failed to start: {error.GetType().Name}: {error.Message}"; }
            rejected.Add($"{Path.GetFullPath(candidate)}: {reason}");
        }
        const string unavailable = "debugpy requires Python 3 on PATH (CI installs 3.14).";
        return (null, unavailable + (rejected.Count == 0
            ? $" No {names[0]} or {names[1]} on PATH."
            : " Tried: " + string.Join("; ", rejected)));
    }

    private static (bool Exited, int ExitCode, string Output) ProbePython(string candidate)
    {
        using var process = Process.Start(new ProcessStartInfo(candidate, "--version")
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true });
        if (process is null) throw new IOException("Process.Start returned null.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(5000)) { process.Kill(entireProcessTree: true); return (false, 0, ""); }
        var output = stdout.GetAwaiter().GetResult();
        var error = stderr.GetAwaiter().GetResult();
        return (true, process.ExitCode, output.Length == 0 ? error : output);
    }
}
