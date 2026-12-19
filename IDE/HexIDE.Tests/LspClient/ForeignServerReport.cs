using System.Diagnostics;
using System.Text.Json;

namespace HexIDE.Tests.LspClient;

internal static class ForeignServerReport
{
    public const string ReportVariable = "HEXIDE_FOREIGN_LSP_REPORT";

    public static void Write(ForeignServer server, string reportPath)
    {
        var (path, origin) = server.Resolve();
        if (server == ForeignServer.PowerShell)
        {
            var runtime = ForeignServer.FindPowerShell();
            var runtimeVersion = runtime is null ? "unavailable" : ReadVersion(runtime);
            var release = origin == "pinned download" && path is not null ? server.Source.Version : "unverified";
            File.AppendAllText(reportPath, $"PowerShell Editor Services: {origin}; script={path ?? "unavailable"}; "
                + $"release={release}; pwsh={runtime ?? "unavailable"} ({runtimeVersion}){Environment.NewLine}");
            return;
        }

        var version = path is null ? "unavailable" : server.HostedOnNode && origin == "pinned download"
            ? ReadPackageVersion(ForeignServerAcquisition.EnsureNodeServerAvailable()!)
            : ReadVersion(path, server == ForeignServer.Go ? "version" : "--version");
        var script = server.HostedOnNode && origin == "pinned download"
            ? $"; script={ForeignServerAcquisition.EnsureNodeServerAvailable()}" : "";
        File.AppendAllText(reportPath,
            $"{server.OnPath}: {origin}; executable={path ?? "unavailable"}{script}; version={version}{Environment.NewLine}");
    }

    internal static string ReadPackageVersion(string script)
    {
        var package = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(script))!, "package.json");
        using var json = JsonDocument.Parse(File.ReadAllText(package));
        return json.RootElement.GetProperty("version").GetString()!;
    }

    internal static string ReadVersion(string executable) => ReadVersion(executable, "--version");

    private static string ReadVersion(string executable, string argument)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(executable, argument)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            });
            if (process is null) return "unavailable (could not start)";
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(10_000))
            {
                process.Kill(entireProcessTree: true);
                return $"unavailable ({argument} timed out)";
            }
            var output = (stdout.GetAwaiter().GetResult() + " " + stderr.GetAwaiter().GetResult()).Trim();
            return output.Length == 0 ? $"unavailable ({argument} exited {process.ExitCode})"
                : string.Join(" ", output.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception)
        {
            return $"unavailable ({e.Message})";
        }
    }
}
