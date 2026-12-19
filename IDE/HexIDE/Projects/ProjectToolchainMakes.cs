using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Projects;

/// <summary>Routes File > Make and Make With to the build input the selected toolchain declares (#7448).</summary>
internal sealed class ProjectToolchainMakes(ContributedProjects contributed, IMakeChoiceStore choices,
    IProjectService projectService, IVb6ToolchainService inPlace, IWindowManager windows, ILocalizationService localization)
{
    internal IReadOnlyList<IProjectToolchain> Offered(ProjectDefinition project) => contributed.Toolchains.For(project);

    internal Task MakeAsync(ProjectDefinition project)
    {
        var offered = Offered(project);
        var kept = choices.Get(project);
        if (kept is null)
            return offered.FirstOrDefault() is { } first ? MakeOnceAsync(project, first) : Task.CompletedTask;

        return offered.FirstOrDefault(toolchain => toolchain.Id == kept) is { } chosen
            ? MakeOnceAsync(project, chosen)
            : RefuseAsync(project, kept, "Str.Menu.File.MakeWith.NoLongerOffered", "is no longer offered for this project");
    }

    internal Task MakeOnceAsync(ProjectDefinition project, IProjectToolchain toolchain)
    {
        var availability = toolchain.Availability;
        if (availability != ToolchainAvailability.Installed)
        {
            var caption = localization.GetString(toolchain.CaptionKey);
            return availability == ToolchainAvailability.UnsupportedPlatform
                ? RefuseAsync(project, caption, "Str.Menu.File.MakeWith.UnsupportedPlatform", "does not support this platform")
                : RefuseAsync(project, caption, "Str.Menu.File.MakeWith.NotInstalled", "is not installed");
        }

        return ProjectToolchains.BuildsPackagedCopy(toolchain)
            ? projectService.MakeProject(project, toolchain: toolchain)
            : inPlace.MakeInPlaceAsync(project, toolchain);
    }

    private Task RefuseAsync(ProjectDefinition project, string caption, string key, string reason)
    {
        MakeOutcomes.Begin().NotMade($"Cannot make {project.Name} with {caption} because it {reason}. "
            + "Choose a toolchain under File > Make With", true);
        return windows.MessageBox(string.Format(localization.GetString(key), project.Name, caption), icon: MessageBoxIcon.Warning);
    }
}
