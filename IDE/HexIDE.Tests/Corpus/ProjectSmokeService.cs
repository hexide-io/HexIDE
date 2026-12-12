using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using HexIDE.IDE;
using HexIDE.Tests.Projects;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Corpus;

internal static class ProjectSmokeService
{
    public static Task<Func<Task<string?>>> Open(string path) => Open(path, false);

    /// <summary>
    /// <see cref="Open(string)"/> for a project inside <paramref name="copy"/>, the harness's scratch copy of its corpus root.
    /// Its save refuses only a member outside that copy, so a member in a sibling folder, as <c>..\Shared\Util.bas</c>, is
    /// saved there as VB6 would save it, and nothing outside the copy is written (#5845).
    /// </summary>
    public static Task<Func<Task<string?>>> OpenInCopy(string path, string copy) => Open(path, false, boundary: copy);

    public static async Task<SmokeStage> Make(string path, string? runtimeDirectory = null)
    {
        try
        {
            var make = await Open(path, true, runtimeDirectory);
            var refusal = await make();
            return refusal is null ? new("made") : new("refused", refusal);
        }
        catch (Exception exception)
        {
            return SmokeStage.FromException(exception);
        }
    }

    private static async Task<Func<Task<string?>>> Open(string path, bool making, string? runtimeDirectory = null, string? boundary = null)
    {
        var loaded = new List<ProjectDefinition>();
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(_ => loaded);
        manager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(ci => loaded.Add(ci.Arg<ProjectDefinition>()));
        var windows = Substitute.For<IWindowManager>();
        var messages = new List<string>();
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>())
            .Returns(ci => { messages.Add(ci.ArgAt<string>(0)); return Task.FromResult(MessageBoxResult.Ok); });
        // A project with members in a sibling folder (#5845) saves them outside its own folder, which asks first (#5920).
        // This works on a scratch copy of the project, so writing there is safe, and the copy is the only place it saves.
        windows.MessageBox(Arg.Is<string>(text => text.StartsWith("Str.Dialog.SaveOutside.Prompt", StringComparison.Ordinal)),
                Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(), Arg.Any<Avalonia.Controls.Window?>(),
                Arg.Any<MessageBoxLayout>())
            .Returns(ci => { messages.Add(ci.ArgAt<string>(0)); return Task.FromResult(MessageBoxResult.Yes); });
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(ci => ci.Arg<string>() + " {0}");
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var service = new ProjectService(() => throw new InvalidOperationException("Unexpected project dialog"),
            windows, Substitute.For<IEventBus>(), manager, Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(), localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
        service.WithMaker(runtimeDirectory ?? MadeProgramFactAttribute.MakeRuntime);
        var output = Path.Join(Path.GetDirectoryName(path)!, "smoke-output", OperatingSystem.IsWindows() ? "Program.exe" : "Program");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(output);
        await service.OpenProject(path);
        if (loaded.Count != 1) throw new InvalidOperationException("Open did not load one project: " + string.Join("; ", messages));
        var project = loaded.Single();
        messages.Clear();
        return async () =>
        {
            if (making)
            {
                messages.Clear();
                try { await service.MakeProject(project); }
                catch (OperationCanceledException exception)
                {
                    return "refused: " + string.Join("; ", messages.Append(exception.Message));
                }
                if (!File.Exists(output) || !File.Exists(Path.ChangeExtension(output, "dll")))
                    throw new IOException("Make returned without its runner and project archive.");
                return null;
            }
            // A member that resolves outside the copy, by climbing past it or by an absolute path, isn't a copy, and saving
            // would then write someone's file. Within the copy, a member anywhere is a copy (#5845); without one, only the
            // project's own directory is known to be safe.
            var directory = boundary ?? Path.GetDirectoryName(path)!;
            var place = boundary is null ? "the project directory" : "the copied corpus root";
            foreach (var member in project.Forms.Select(form => form.AbsolutePath).Concat(project.Modules.Select(module => module.AbsolutePath)))
            {
                if (member is null) return "refused: member has no disk path";
                var relative = Path.GetRelativePath(directory, member);
                if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    return $"refused: member is outside {place}: " + member;
            }
            var reasons = project.Forms.Concat(project.Modules.Where(module => module.FormPart is not null)
                .Select(module => module.FormPart!)).Where(form => !form.CanSaveFaithfully)
                .Select(form => form.Name + ": " + form.UnfaithfulSaveReason).ToArray();
            // Exercise the writer for every member in the copy, with the project save's qualifier rules (#6711).
            await service.SaveProject(project, saveAs: false, writeUnchangedMembers: true);
            return messages.Count == 0 ? null : "refused: " + string.Join("; ", reasons.Concat(messages));
        };
    }
}
