using System.Text;
using HexIDE.Automation;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Shared;

namespace HexIDE.Debugging;

/// <summary>
/// What each add-in's launch is called where one is picked: the Run menu, the first F5's question and run_project (#7720).
/// A launch whose name looks like another launch's, or like a toolchain's in the same menu, shows its add-in's id.
/// </summary>
internal sealed class RunnerNames
{
    private readonly ILocalizationService localization;
    private readonly HashSet<string> alike;

    /// <param name="launches">
    /// Every launch registered, not those the project offers: an add-in can answer differently each time it's asked, and the menu
    /// and a reply must name a launch alike.
    /// </param>
    /// <param name="toolchains">The toolchains registered for the project.</param>
    internal RunnerNames(IReadOnlyList<ContributedDebugLaunch> launches, IReadOnlyList<IProjectToolchain> toolchains,
        ILocalizationService localization)
    {
        this.localization = localization;
        alike = launches.Select(launch => RunnerQuestion.NameOf(launch, localization))
            .Concat(toolchains.Where(MakeAndStartToolchains.CanMakeAndStart)
                .Select(toolchain => MakeAndStartToolchains.Header(localization, toolchain.CaptionKey)))
            .SelectMany(name => Looks(name).Distinct())
            .GroupBy(look => look).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
    }

    /// <summary>The launch's name, as run_project takes it and the question shows it.</summary>
    internal string this[ContributedDebugLaunch launch] => NameOf(launch, CodeTrust.Shown(launch.OriginId));

    /// <summary>The launch's name as a menu header, where a single underscore would mark an access key.</summary>
    internal string HeaderOf(ContributedDebugLaunch launch) => NameOf(launch, CodeTrust.Shown(launch.OriginId).Replace("_", "__"));

    private string NameOf(ContributedDebugLaunch launch, string id) =>
        RunnerQuestion.NameOf(launch, localization) is var name && !Looks(name).Any(alike.Contains) ? name
            : string.Format(localization.GetString("Str.Menu.Run.RunWith.LaunchFromId"), launch.Title, launch.Origin, id);

    // A menu takes an access key out of what the question shows whole.
    private static IEnumerable<string> Looks(string name) => [Look(name), Look(MenuPath.StripAccessKey(name))];

    /// <summary>What a person has to go by: a name without its case, its spaces and what doesn't show.</summary>
    internal static string Look(string name)
    {
        var look = new StringBuilder(name.Length);
        foreach (var (rune, hidden) in HiddenText.Read(name))
            if (!hidden && !Rune.IsWhiteSpace(rune) && !Rune.IsControl(rune))
                look.Append(Rune.ToUpperInvariant(rune).ToString());
        return look.ToString();
    }
}
