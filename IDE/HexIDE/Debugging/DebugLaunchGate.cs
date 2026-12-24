using HexIDE.Dap;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;

namespace HexIDE.Debugging;

/// <summary>What stands between a launch file and the program it names (#1209).</summary>
internal interface IDebugLaunchGate
{
    /// <summary>
    /// Whether <paramref name="launchFile"/> may start what <paramref name="configuration"/> holds, asking the person when
    /// they haven't agreed to it. The caller starts that same object, never the file read again.
    /// </summary>
    Task<bool> MayStartAsync(string launchFile, DapLaunchConfiguration configuration);

    /// <summary>The command being asked about, while the question is up, for automation to report; null otherwise.</summary>
    AdapterCommand? Asking { get; }
}

/// <summary>
/// Asks before Run > Start External Debug Session starts a program: about the command, when the person hasn't agreed to
/// exactly this one for this launch file, and about code from outside this computer, in the launch file or the loaded
/// projects, that hasn't been allowed (#1121, #6987). When both apply it is one question, and one Yes answers both.
/// </summary>
internal sealed class DebugLaunchGate(CodeTrust trust, IProjectManager projects, AdapterCommandConsent consent,
    IWindowManager windows, ILocalizationService localization) : IDebugLaunchGate
{
    public AdapterCommand? Asking { get; private set; }

    /// <summary>Where a Yes is kept. For the composition's test.</summary>
    internal AdapterCommandConsent Consent => consent;

    public async Task<bool> MayStartAsync(string launchFile, DapLaunchConfiguration configuration)
    {
        // One question at a time, so a second start doesn't stack a second box over the first.
        if (Asking is not null || trust.Asking is not null)
            return false;
        var command = AdapterCommand.Of(launchFile, configuration);
        var untrusted = Untrusted(launchFile);
        var standing = consent.StandingOf(command);
        if (standing == AdapterCommandStanding.Agreed)
            return untrusted.Count == 0 || await trust.AskAsync(Path.GetFileName(launchFile), untrusted);

        Asking = command;
        try
        {
            var changed = standing == AdapterCommandStanding.Changed;
            var agreed = untrusted.Count == 0
                ? await ShowAsync(new AdapterLaunchViewModel(command, changed, null, localization))
                : await trust.AskAsync(untrusted, code => ShowAsync(new AdapterLaunchViewModel(command, changed, code, localization)));
            if (!agreed)
            {
                Serilog.Log.Information("Not started: {Executable}, named by {LaunchFile}, was not agreed to",
                    command.Executable, command.LaunchFile);
                return false;
            }
            consent.Agree(command);
            return true;
        }
        finally
        {
            Asking = null;
        }
    }

    private async Task<bool> ShowAsync(AdapterLaunchViewModel question)
    {
        try
        {
            await windows.ShowDialog(question);
            return question.Agreed;
        }
        catch (Exception exception)
        {
            // A question that wasn't shown can't have been agreed to.
            Serilog.Log.Warning(exception, "The question before a debug adapter's start could not be shown");
            return false;
        }
    }

    // The launch file names the program it starts, and that program is usually a backend running the loaded projects' code,
    // so both are asked about (#6987).
    private List<UntrustedFile> Untrusted(string launchFile)
    {
        var files = new List<UntrustedFile>();
        if (trust.Unapproved(launchFile) is { } launch)
            files.Add(launch);
        foreach (var project in projects.LoadedProjects)
            foreach (var file in trust.Unapproved(project))
                if (!files.Any(listed => HostFilePath.Comparer.Equals(listed.Path, file.Path)))
                    files.Add(file);
        return files;
    }
}
