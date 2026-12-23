using System.Text.RegularExpressions;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// The one temporary folder a test run keeps its files in, deleted when the process exits (#7602). Windows can still hold a
/// file in it then, so the next run of the same project deletes what earlier runs left more than a day ago.
/// </summary>
internal static class TestRunDirectory
{
    private const string Prefix = "hexide-test-run-";

    internal static string Root { get; } = CreateRoot();

    private static string CreateRoot()
    {
        var project = typeof(TestRunDirectory).Assembly.GetName().Name!;
        // Only Windows keeps a file that is open from being deleted. A Unix temp folder can be shared, and nothing here should
        // walk another user's folders.
        if (OperatingSystem.IsWindows())
            Sweep(Path.GetTempPath(), project);

        // Tests load assemblies from this folder. Its name can't be guessed, and on Unix only this user can open it, so no
        // other user can put a file there first.
        var root = Directory.CreateTempSubdirectory($"{Prefix}{project}-{Environment.ProcessId}-");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Delete(root);
        return root.FullName;
    }

    internal static void Sweep(string temp, string project)
    {
        var run = new Regex($@"^{Regex.Escape(Prefix + project)}-\d+-[\w.]+$");
        var cutoff = DateTime.UtcNow.AddDays(-1);
        foreach (var directory in new DirectoryInfo(temp).EnumerateDirectories($"{Prefix}{project}-*"))
        {
            if (run.IsMatch(directory.Name) && (directory.Attributes & FileAttributes.ReparsePoint) == 0
                && directory.LastWriteTimeUtc < cutoff)
                Delete(directory);
        }
    }

    // Best effort: another run, or Windows itself, may still hold a file.
    private static void Delete(DirectoryInfo directory)
    {
        try { directory.Delete(recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
