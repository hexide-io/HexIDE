using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HexIDE.Printing;

/// <summary>
/// How a checked printed document is opened, or shown in its folder (#7107, the Printer design's decision 3, steps 6 and
/// 7). The path is always the absolute path the IDE rebuilt, handed over as one argument and never through a shell's
/// command line. Being absolute, it starts with the folder, so it can never be read as an option.
/// </summary>
internal static partial class DocumentLauncher
{
    internal enum Platform { Windows, MacOS, Linux }

    internal static Platform Current =>
        OperatingSystem.IsWindows() ? Platform.Windows : OperatingSystem.IsMacOS() ? Platform.MacOS : Platform.Linux;

    /// <summary>
    /// The process that opens <paramref name="path"/>, or with <paramref name="show"/> shows it in its folder. Null for
    /// showing a file on Windows, which is <see cref="ShowSelected"/>'s call rather than a process.
    /// </summary>
    internal static ProcessStartInfo? StartInfo(string path, bool show, Platform platform) => (platform, show) switch
    {
        // ShellExecuteEx with the open verb, the path as the file and no parameters.
        (Platform.Windows, false) => new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" },
        (Platform.Windows, true) => null,
        (Platform.MacOS, false) => new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false, ArgumentList = { path } },
        (Platform.MacOS, true) => new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false, ArgumentList = { "-R", path } },
        // xdg-open can't select a file in its folder, so showing opens the folder.
        (_, false) => new ProcessStartInfo(XdgOpen()) { UseShellExecute = false, ArgumentList = { path } },
        (_, true) => new ProcessStartInfo(XdgOpen())
        {
            UseShellExecute = false, ArgumentList = { Path.GetDirectoryName(path) ?? path },
        },
    };

    /// <summary>
    /// <c>xdg-open</c>'s absolute path from the absolute folders on <c>PATH</c>. Given a bare name, .NET looks in the
    /// application's folder and the current folder before <c>PATH</c>, and a running program can change the current
    /// folder and write a file there. With none found, <c>/usr/bin/xdg-open</c>, which then fails to start if it isn't there.
    /// </summary>
    internal static string XdgOpen(string? searchPath = null)
    {
        foreach (var folder in (searchPath ?? Environment.GetEnvironmentVariable("PATH") ?? "").Split(':'))
        {
            if (!Path.IsPathFullyQualified(folder))
                continue;
            var candidate = Path.Join(folder, "xdg-open");
            if (File.Exists(candidate))
                return candidate;
        }
        return "/usr/bin/xdg-open";
    }

    /// <summary>Starts <paramref name="info"/>. False when it couldn't be started.</summary>
    internal static bool Start(ProcessStartInfo info)
    {
        try
        {
            Process.Start(info)?.Dispose();
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException
                                       or PlatformNotSupportedException)
        {
            Trace.TraceWarning("Couldn't start {0} for a printed document: {1}", info.FileName, ex.Message);
            return false;
        }
    }

    /// <summary>
    /// Opens Explorer on the file's folder with the file selected, through <c>SHOpenFolderAndSelectItems</c>, on a thread
    /// of its own with COM initialized, whatever thread asks. False when the shell refused.
    /// </summary>
    internal static bool ShowSelected(string path)
    {
        var shown = false;
        var thread = new Thread(() =>
        {
            var item = ILCreateFromPath(path);
            if (item == IntPtr.Zero)
                return;
            try { shown = SHOpenFolderAndSelectItems(item, 0, IntPtr.Zero, 0) == 0; }
            finally { ILFree(item); }
        }) { IsBackground = true, Name = "Show a printed document" };
        if (OperatingSystem.IsWindows())
            thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return shown;
    }

    [LibraryImport("shell32.dll", EntryPoint = "ILCreateFromPathW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr ILCreateFromPath(string path);

    [LibraryImport("shell32.dll", EntryPoint = "SHOpenFolderAndSelectItems")]
    private static partial int SHOpenFolderAndSelectItems(IntPtr folder, uint count, IntPtr items, uint flags);

    [LibraryImport("shell32.dll", EntryPoint = "ILFree")]
    private static partial void ILFree(IntPtr item);
}
