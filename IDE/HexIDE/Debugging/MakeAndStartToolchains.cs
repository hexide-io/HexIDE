using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;

namespace HexIDE.Debugging;

internal static class MakeAndStartToolchains
{
    // A registered toolchain can still supply the caption for a choice that no longer qualifies.
    internal static IProjectToolchain? Find(ProjectToolchains toolchains, IReadOnlyList<IProjectToolchain> registered,
        (string Owner, string Toolchain) choice) =>
        registered.FirstOrDefault(toolchain => toolchain.Id == choice.Toolchain && toolchains.OwnerIdOf(toolchain) == choice.Owner);

    internal static bool CanMakeAndStart(IProjectToolchain toolchain) =>
        toolchain.CanStartWhatItMade && !ProjectToolchains.BuildsPackagedCopy(toolchain);

    internal static bool IsInstalled(IProjectToolchain toolchain) =>
        CanMakeAndStart(toolchain) && toolchain.Availability == ToolchainAvailability.Installed;

    internal static string Header(ILocalizationService localization, string captionKey) =>
        string.Format(localization.GetString("Str.Menu.Run.RunWith.MakeAndStart"), localization.GetString(captionKey));

    /// <summary>
    /// The toolchains Start Once With lists, with their headers. <paramref name="launches"/> is every launch registered, not
    /// those that claim the project: a suffix keeps clear of them all, so the menu and run_project's reply name a toolchain
    /// alike without asking an add-in again, which can answer differently each time (#7638).
    /// </summary>
    internal static (IProjectToolchain Toolchain, string Header)[] MenuEntries(
        IReadOnlyList<IProjectToolchain> registered, ILocalizationService localization,
        IReadOnlyList<ContributedDebugLaunch> launches)
    {
        var names = new RunnerNames(launches, registered, localization);
        return ToolchainMenuHeaders.Disambiguate(
            registered.Where(CanMakeAndStart).Select(toolchain => (toolchain, Header(localization, toolchain.CaptionKey))),
            localization, "Str.Menu.Run.RunWith.Unavailable",
            launches.SelectMany(launch => new[] { RunnerQuestion.NameOf(launch, localization), names.HeaderOf(launch) })
                .Append(RunnerQuestion.NameOf(null, localization)));
    }

    internal static string Caption(ILocalizationService localization, IProjectToolchain? toolchain, string id) =>
        toolchain is null ? id : localization.GetString(toolchain.CaptionKey);
}
