using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Projects;

/// <summary>Routes File > Make and Make With to the build input the selected toolchain declares (#7448).</summary>
/// <remarks>
/// <para>
/// <b>A kept toolchain that can't build is refused, never swapped for another</b>: not installed, unsupported here, or no
/// longer offered, File > Make says which and points to Make With (main-menu-model, "A project's toolchain for Make SHALL be
/// the user's choice").
/// </para>
/// <para>
/// <b>An in-place toolchain is refused here too when it isn't installed</b>, since that make assumes its tools are there.
/// A toolchain that builds from a packaged copy, picked with no choice kept or from Make With, goes to File > Make's own
/// make, which says what's missing more exactly: HexIDE's runner names the folder it looked in, as the README's "Making a
/// program" says it does.
/// </para>
/// </remarks>
internal sealed class ProjectToolchainMakes(ContributedProjects contributed, IMakeChoiceStore choices,
    IProjectService projectService, IVb6ToolchainService inPlace, IWindowManager windows, ILocalizationService localization)
{
    internal IReadOnlyList<IProjectToolchain> Offered(ProjectDefinition project) => contributed.Toolchains.For(project);

    internal IProjectToolchain? FindChoice(IReadOnlyList<IProjectToolchain> offered, (string? Owner, string Toolchain) choice) =>
        choice.Owner is null ? null : offered.FirstOrDefault(toolchain =>
            toolchain.Id == choice.Toolchain && contributed.Toolchains.OwnerIdOf(toolchain) == choice.Owner);

    internal void Choose(ProjectDefinition project, IProjectToolchain toolchain) =>
        choices.Set(project, contributed.Toolchains.OwnerIdOf(toolchain)!, toolchain.Id);

    internal Task MakeAsync(ProjectDefinition project)
    {
        var offered = Offered(project);
        if (choices.Get(project) is not { } kept)
            return offered.FirstOrDefault() is { } first ? MakeOnceAsync(project, first) : Task.CompletedTask;

        if (FindChoice(offered, kept) is not { } chosen)
            return RefuseAsync(project, kept.Toolchain, "Str.Menu.File.MakeWith.NoLongerOffered", "is no longer offered for this project");
        return RefuseUnavailableAsync(project, chosen) ?? Route(project, chosen);
    }

    internal Task MakeOnceAsync(ProjectDefinition project, IProjectToolchain toolchain) =>
        ProjectToolchains.BuildsPackagedCopy(toolchain)
            ? Route(project, toolchain)
            : RefuseUnavailableAsync(project, toolchain) ?? Route(project, toolchain);

    private Task Route(ProjectDefinition project, IProjectToolchain toolchain) =>
        ProjectToolchains.BuildsPackagedCopy(toolchain)
            ? projectService.MakeProject(project, toolchain: toolchain)
            : inPlace.MakeInPlaceAsync(project, toolchain);

    // The refusal for a toolchain that can't build here, or null when it can.
    private Task? RefuseUnavailableAsync(ProjectDefinition project, IProjectToolchain toolchain)
    {
        var availability = toolchain.Availability;
        if (availability == ToolchainAvailability.Installed)
            return null;
        var caption = localization.GetString(toolchain.CaptionKey);
        return availability == ToolchainAvailability.UnsupportedPlatform
            ? RefuseAsync(project, caption, "Str.Menu.File.MakeWith.UnsupportedPlatform", "does not support this platform")
            : RefuseAsync(project, caption, "Str.Menu.File.MakeWith.NotInstalled", "is not installed");
    }

    private Task RefuseAsync(ProjectDefinition project, string caption, string key, string reason)
    {
        MakeOutcomes.Begin().NotMade($"Cannot make {project.Name} with {caption} because it {reason}. "
            + "Choose a toolchain under File > Make With", true);
        return windows.MessageBox(string.Format(localization.GetString(key), project.Name, caption), icon: MessageBoxIcon.Warning);
    }
}
