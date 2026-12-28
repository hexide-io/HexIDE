using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Debugging;

/// <summary>Asks which runner F5 uses for a project two can run, the first time F5 starts it (#5917).</summary>
public sealed class RunnerQuestion(IWindowManager windows, ILocalizationService localization)
{
    /// <summary>A launch's title and its add-in's, or the interpreter's name. <see cref="RunnerNames"/> tells two alike apart.</summary>
    internal static string NameOf(ContributedDebugLaunch? launch, ILocalizationService localization) =>
        launch is null ? localization.GetString("Str.Menu.Run.RunWith.Interpreter")
            : string.Format(localization.GetString("Str.Menu.Run.RunWith.Launch"), launch.Title, launch.Origin);

    /// <summary>Whether the question is showing, so a second F5 meanwhile asks nothing more.</summary>
    public bool IsAsking { get; private set; }

    /// <summary>The runner chosen, its launch null for the interpreter; null when the question was cancelled or closed.</summary>
    internal async Task<RunnerItem?> AskAsync(string projectName, IReadOnlyList<ContributedDebugLaunch> launches, bool engineRuns,
        RunnerNames names)
    {
        IsAsking = true;
        try
        {
            var question = new ChooseRunnerViewModel(projectName, launches, engineRuns, localization, names);
            return await windows.ShowDialog(question) ? question.SelectedRunner : null;
        }
        finally
        {
            IsAsking = false;
        }
    }
}
