using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Utils;

namespace HexIDE.Forms.ViewModels;

/// <summary>An item of the Run menu's lists: a choice of what F5 runs, or a launch to start once.</summary>
public sealed class RunMenuItemViewModel(string header, ICommand command, bool isChecked = false)
{
    public string Header { get; } = header;
    public ICommand Command { get; } = command;
    public bool IsChecked { get; } = isChecked;
    /// <summary>What tells an add-in's launch or toolchain from another that shows the same text: a launch's key, or a toolchain's owner and id in the same form.</summary>
    internal string? Id { get; init; }
}

/// <summary>
/// The Run menu's part in the launches add-ins contribute: F5 Runs, which sets what F5 runs for the startup project,
/// and Start Once With, which runs a launch once.
/// </summary>
/// <remarks>
/// Built when the Run menu opens (<see cref="Refresh"/>), so a launch is asked whether it runs the project then, and not
/// when a project loads or the startup project changes. F5 Runs is shown while a launch runs the project, or while the
/// project has a choice, a gone launch's included, so the user can always set it back.
/// </remarks>
public sealed class RunWithMenuViewModel : INotifyPropertyChanged
{
    private readonly DebugLaunchService launches;
    private readonly IRunChoiceStore choices;
    private readonly IProjectManager projects;
    private readonly IProjectRunnerService runner;
    private readonly ILocalizationService localization;
    private readonly ContributedProjects contributed;
    private readonly IVb6ToolchainService builder;
    private readonly IRunEngine runEngine;

    public RunWithMenuViewModel(DebugLaunchService launches, IRunChoiceStore choices, IProjectManager projects,
        IProjectRunnerService runner, ILocalizationService localization, ContributedProjects contributed, IVb6ToolchainService builder,
        IRunEngine runEngine)
    {
        this.launches = launches;
        this.choices = choices;
        this.projects = projects;
        this.runner = runner;
        this.localization = localization;
        this.contributed = contributed;
        this.builder = builder;
        this.runEngine = runEngine;
        builder.IsBuildingChanged += RequeryStarts;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The F5 choices for the startup project, with the IDE first when offered.</summary>
    public ObservableCollection<RunMenuItemViewModel> Choices { get; } = [];

    /// <summary>Each launch that runs the startup project, to start once.</summary>
    public ObservableCollection<RunMenuItemViewModel> Starts { get; } = [];

    /// <summary>Whether F5 Runs is shown: a launch runs the startup project, or the project has a choice.</summary>
    public bool HasChoices => Choices.Count > 0;

    /// <summary>Whether Start Once With is shown: a launch runs the startup project.</summary>
    public bool HasLaunches => Starts.Count > 0;

    /// <summary>Builds the lists for the startup project as it is now; called as the Run menu opens.</summary>
    public void Refresh()
    {
        Choices.Clear();
        Starts.Clear();
        if (projects.StartupProject is { } project)
        {
            var offered = launches.For(project);
            var makeAndStart = choices.GetMakeAndStart(project);
            var toolchains = contributed.Toolchains;
            var registered = toolchains.For(project);
            var allLaunches = launches.Launches;
            var names = new RunnerNames(allLaunches, registered, localization);
            var buildOptions = MakeAndStartToolchains.MenuEntries(registered, localization, allLaunches);
            if (offered.Count > 0 || buildOptions.Length > 0 || choices.HasChoice(project))
            {
                var engineRuns = runEngine.Runs(project);
                var chosen = makeAndStart is null ? launches.ChoiceFor(project, choices, engineRuns, offered.Contains, out _) : null;
                var inIdeChosen = chosen is null && makeAndStart is null;
                if (engineRuns || (choices.HasChoice(project) && inIdeChosen))
                    Choices.Add(new RunMenuItemViewModel(localization.GetString("Str.Menu.Run.RunWith.Interpreter"),
                        new DelegateCommand(() => choices.Set(project, null)), inIdeChosen));
                foreach (var launch in offered)
                {
                    var header = names.HeaderOf(launch);
                    Choices.Add(new RunMenuItemViewModel(header,
                        new DelegateCommand(() => choices.Set(project, launch.Key)), chosen == launch.Key) { Id = launch.Key });
                    Starts.Add(new RunMenuItemViewModel(header,
                        new DelegateCommand(() => Start(launch, project), () => !runner.IsRunning)) { Id = launch.Key });
                }

                // A choice whose launch is gone, or no longer runs the project: shown, checked and disabled.
                if (chosen is not null && offered.All(launch => launch.Key != chosen))
                    Choices.Add(new RunMenuItemViewModel(
                        string.Format(localization.GetString("Str.Menu.Run.RunWith.Unavailable"), ContributedDebugLaunch.TitleOf(chosen)),
                        new DelegateCommand(() => { }, () => false), isChecked: true));

                var chosenToolchain = makeAndStart is { } stored ? MakeAndStartToolchains.Find(toolchains, registered, stored) : null;
                var chosenToolchainShown = false;
                foreach (var (toolchain, header) in buildOptions)
                {
                    var owner = toolchains.OwnerIdOf(toolchain)!;
                    var installed = toolchain.Availability == ToolchainAvailability.Installed;
                    var isChosen = ReferenceEquals(toolchain, chosenToolchain);
                    if (!isChosen || installed)
                    {
                        Choices.Add(new RunMenuItemViewModel(header,
                            new DelegateCommand(() => choices.SetMakeAndStart(project, owner, toolchain.Id), () => installed), isChosen)
                        { Id = ContributedDebugLaunch.KeyOf(owner, toolchain.Id) });
                        chosenToolchainShown |= isChosen;
                    }
                    Starts.Add(new RunMenuItemViewModel(header,
                        new DelegateCommand(() =>
                        {
                            if (ReferenceEquals(projects.StartupProject, project)) runner.StartMakeAndStart(toolchain, project);
                        }, () => installed && !runner.IsRunning && !builder.IsBuilding))
                    { Id = ContributedDebugLaunch.KeyOf(owner, toolchain.Id) });
                }

                if (makeAndStart is { } missing && !chosenToolchainShown)
                    Choices.Add(new RunMenuItemViewModel(
                        string.Format(localization.GetString("Str.Menu.Run.RunWith.Unavailable"),
                            MakeAndStartToolchains.Caption(localization, chosenToolchain, missing.Toolchain)),
                        new DelegateCommand(() => { }, () => false), isChecked: true));
            }
        }
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasChoices)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasLaunches)));
    }

    private void RequeryStarts()
    {
        foreach (var start in Starts)
            if (start.Command is DelegateCommand command)
                command.RaiseCanExecutedChanged();
    }

    // For the project the menu was built for, if it is still the startup project: the menu may be older than a change.
    private void Start(ContributedDebugLaunch launch, ProjectDefinition project)
    {
        if (!ReferenceEquals(projects.StartupProject, project)) return;
        runner.StartContributedLaunch(launch, project);
    }
}
