using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows.Input;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Utils;

namespace HexIDE.Forms.ViewModels;

internal sealed record MakeMenuItemViewModel(string Header, ICommand Command, bool IsChecked = false)
{
    /// <summary>A toolchain's owner and id, which tell it from another that shows the same text.</summary>
    internal string? Id { get; init; }
}

/// <summary>The File menu's Make With and Make Uses lists, rebuilt for the focused project when the menu opens.</summary>
internal sealed class MakeWithMenuViewModel(ProjectToolchainMakes makes, IMakeChoiceStore choices, IFocusedProjectUtil focus,
    ILocalizationService localization) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<MakeMenuItemViewModel> Makes { get; } = [];
    public ObservableCollection<MakeMenuItemViewModel> Choices { get; } = [];
    public bool HasMakes => Makes.Count > 0;
    public bool HasChoices => Choices.Count > 0;

    internal void Refresh()
    {
        Makes.Clear();
        Choices.Clear();
        if (focus.FocusedOrStartupProject is { Offers.Makes: true } project)
        {
            var offered = makes.Offered(project);
            var kept = choices.Get(project);
            var chosen = kept is { } choice ? makes.FindChoice(offered, choice) : offered.FirstOrDefault();
            var bitnesses = offered.Select(toolchain => Is32Bit(toolchain, project)).ToArray();
            var showBitness = bitnesses.Contains(true) && bitnesses.Contains(false);
            var entries = offered.Select((toolchain, index) =>
            {
                var header = localization.GetString(toolchain.CaptionKey);
                if (showBitness && bitnesses[index] is { } is32Bit)
                {
                    var bits = is32Bit ? localization.GetString("Str.Menu.File.MakeWith.Bits32")
                        : localization.GetString("Str.Menu.File.MakeWith.Bits64");
                    header = string.Format(localization.GetString("Str.Menu.File.MakeWith.Bitness"), header, bits);
                }
                return (toolchain, header);
            });

            foreach (var (toolchain, header) in ToolchainMenuHeaders.Disambiguate(entries, localization,
                         "Str.Menu.File.MakeWith.Unavailable"))
            {
                var id = ContributedDebugLaunch.KeyOf(ProjectToolchains.OwnerOf(toolchain)?.Id ?? "", toolchain.Id);
                Makes.Add(new MakeMenuItemViewModel(header, new DelegateCommand(() =>
                    ReferenceEquals(focus.FocusedOrStartupProject, project) ? makes.MakeOnceAsync(project, toolchain) : Task.CompletedTask))
                { Id = id });
                Choices.Add(new MakeMenuItemViewModel(header, new DelegateCommand(() =>
                {
                    if (ReferenceEquals(focus.FocusedOrStartupProject, project))
                        makes.Choose(project, toolchain);
                }), ReferenceEquals(chosen, toolchain)) { Id = id });
            }

            if (kept is { } unavailable && chosen is null)
                Choices.Add(new MakeMenuItemViewModel(
                    string.Format(localization.GetString("Str.Menu.File.MakeWith.Unavailable"), unavailable.Toolchain),
                    new DelegateCommand(() => { }, () => false), IsChecked: true));
        }
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasMakes)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasChoices)));
    }

    private static bool? Is32Bit(IProjectToolchain toolchain, ProjectDefinition project)
    {
        try
        {
            return toolchain.TargetArchitecture(project) is Architecture.X86 or Architecture.Arm or Architecture.Armv6;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
