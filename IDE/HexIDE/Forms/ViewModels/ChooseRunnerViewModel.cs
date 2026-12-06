using System;
using System.Collections.Generic;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Utils;
using PropertyChanged.SourceGenerator;

namespace HexIDE.Forms.ViewModels;

/// <summary>One of the runners the first F5 offers: the interpreter when <see cref="Launch"/> is null.</summary>
internal sealed record RunnerItem(string Header, ContributedDebugLaunch? Launch);

/// <summary>
/// The first F5's question in a project two runners can run: which F5 uses from now on (#5917). The runners are named as
/// Run &gt; F5 Runs names them, with the interpreter first and chosen to begin with, as it is what F5 ran until now.
/// </summary>
internal sealed partial class ChooseRunnerViewModel : IDialog
{
    public ChooseRunnerViewModel(string projectName, IReadOnlyList<ContributedDebugLaunch> launches, ILocalizationService localization)
    {
        Title = localization.GetString("Str.Debug.ChooseRunner.Title");
        Prompt = string.Format(localization.GetString("Str.Debug.ChooseRunner.Prompt"), projectName);
        var runners = new List<RunnerItem> { new(localization.GetString("Str.Menu.Run.RunWith.Interpreter"), null) };
        foreach (var launch in launches)
            runners.Add(new RunnerItem(string.Format(localization.GetString("Str.Menu.Run.RunWith.Launch"), launch.Title, launch.Origin), launch));
        Runners = runners;
        selectedRunner = runners[0];
        RunCommand = new DelegateCommand(() => CloseRequested?.Invoke(true));
        CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(false));
    }

    public string Title { get; }
    public string Prompt { get; }
    public IReadOnlyList<RunnerItem> Runners { get; }
    public bool CanResize => false;
    public event Action<bool>? CloseRequested;
    public DelegateCommand RunCommand { get; }
    public DelegateCommand CancelCommand { get; }

    [Notify] private RunnerItem selectedRunner;
}
