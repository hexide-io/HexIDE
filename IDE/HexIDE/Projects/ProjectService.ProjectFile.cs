using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.IO;

namespace HexIDE.Projects;

public partial class ProjectService
{
    internal Task<bool> ApplyProjectFileText(ProjectDefinition project, string text, byte[] originalBytes,
        Func<Task<bool>> confirmReplacingModel) =>
        ApplyProjectFileText(project, text, originalBytes, _ => confirmReplacingModel());

    internal Task<bool> ApplyProjectFileText(ProjectDefinition project, string text, byte[] originalBytes,
        Func<IReadOnlyList<string>, Task<bool>> confirmReplacingModel) =>
        ApplyProjectFileText(project, text, FileHasher.Hash(originalBytes), confirmReplacingModel);

    // False means refusal or Reload; Cancel throws, as the other save paths do. The confirmation is given the names of what
    // the text takes out of the project.
    private Task<bool> ApplyProjectFileText(ProjectDefinition project, string text, string baseHash,
        Func<IReadOnlyList<string>, Task<bool>> confirmReplacingModel) => WithSaveRefusals(async () =>
    {
        if (project.FormFormat is not null || project.ProjectFileWriter is not null
            || ProjectFileSource.ChosenPath(project) is not { } path
            || !path.EndsWith(".vbp", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only a saved VB6 project file can apply project text.");

        // Before anything reads the file: a project a group lists outside the group's folder is written only with consent,
        // and one that leads outside this computer's own drives isn't read or written (#5983).
        if (!await MayWriteProjectFile(project, path))
            return false;

        var errors = new DeserializeErrorSink(localization);
        ProjectFileRead proposed;
        try
        {
            proposed = await FormatOf(project).ReadProjectTextAsync(path, text, project.TextEncoding, HostAnsi, errors);
        }
        catch (UnreadableProjectFileException unreadable)
        {
            await SayUnreadable(unreadable);
            return false;
        }
        // A control HexIDE doesn't have is no reason to refuse the text: the open project has it too, and keeps it (#8706).
        if (ProjectLoadReport.Text(localization, errors.Errors, []) is { } report)
        {
            await windowManager.MessageBox(report, icon: MessageBoxIcon.Warning);
            return false;
        }

        // Both ways from here open the project again.
        using var ending = await AskToEndProgram([project]);
        if (DiffersFromRead(path, baseHash) && await ChooseProjectFileReload(path, []))
        {
            await ReopenFromDisk(project, path);
            return false;
        }

        eventBus.Publish(new HexIDE.Events.ApplyAllUnsavedChangesEvent());
        if (IsDirty(project) && !await confirmReplacingModel(Leaving(project, proposed.Project)))
            throw new OperationCanceledException();

        // Reopen asks about the members before this callback can write. In particular, Cancel there
        // must not leave a new project file on disk beside the old, still-open project model.
        await ReopenFromDisk(project, path, () =>
        {
            // The reload question, the replace confirmation and the member questions were all awaited since the check
            // above, so where the write lands is judged again, with no question, just before it (#5983).
            leadsTo = LeadsOf([new Destination(project, path)]);
            try
            {
                if (!StillMayWrite(project, path))
                    throw new OperationCanceledException();
                var written = Vb6TextFile.Decode(proposed.ProjectFileBytes, proposed.Project.TextEncoding);
                AtomicWriteText(path, written, proposed.ProjectFileBytes, markFrom: path);
            }
            finally
            {
                leadsTo = null;
            }
        });
        return true;
    });

    /// <summary>
    /// What is in <paramref name="project"/> and not in the project its new text describes, by name: a form or module added
    /// since the file was read, most likely, or a file the project carries. One with no file yet can't be in any text. The file
    /// stands beside the name, because a module saved under another name since is still in the text under its old one.
    /// </summary>
    private static List<string> Leaving(ProjectDefinition project, ProjectDefinition proposed)
    {
        var kept = proposed.Forms.Select(form => form.AbsolutePath)
            .Concat(proposed.Modules.Select(module => module.AbsolutePath))
            .Concat(proposed.RelatedDocuments.Select(document => document.AbsolutePath))
            .OfType<string>().ToList();
        bool Leaves(string? path) => path is null || !kept.Any(other => HostFilePath.Equals(path, other));
        static string Shown(string name, string? path) =>
            path is null || Path.GetFileName(path) == name ? name : $"{name} ({Path.GetFileName(path)})";
        return
        [
            .. project.Forms.Where(form => Leaves(form.AbsolutePath)).Select(form => Shown(form.Name, form.AbsolutePath)),
            .. project.Modules.Where(module => Leaves(module.AbsolutePath)).Select(module => Shown(module.Name, module.AbsolutePath)),
            .. project.RelatedDocuments.Where(document => document.AbsolutePath is { } path && Leaves(path))
                .Select(document => Shown(document.Name, document.AbsolutePath)),
        ];
    }

    // The question spoke of settings alone, and a module added meanwhile left the project without a word (#8513).
    private async Task<bool> ConfirmReplacingModel(ProjectDefinition project, IReadOnlyList<string> leaving)
    {
        const int maxShown = 10;
        var question = string.Format(localization.GetString("Str.ProjectFile.ReplaceModel"), project.Name);
        if (leaving.Count > 0)
        {
            var names = leaving.Take(maxShown).ToList();
            if (leaving.Count > maxShown)
                names.Add(string.Format(localization.GetString("Str.ProjectLoad.MoreControls"), leaving.Count - maxShown));
            question = string.Format(localization.GetString("Str.ProjectFile.Leaving"), project.Name, string.Join("\n", names))
                + "\n\n" + question;
        }
        return await windowManager.MessageBox(question, buttons: MessageBoxButtons.OkCancel, icon: MessageBoxIcon.Warning)
            == MessageBoxResult.Ok;
    }

    public async Task<bool> SaveProjectFileText(ProjectFileDocumentViewModel tab)
    {
        if (tab.IsReadOnlyDocument || tab.Source.Owner is not ProjectDefinition project) return false;
        var path = tab.Source.Path;
        var (text, version) = (tab.Document.Text, tab.BaseHash);
        return await tab.DuringApply(async () =>
        {
            var applied = await ApplyProjectFileText(project, text, tab.BaseHash,
                leaving => ConfirmReplacingModel(project, leaving));
            // Reload also returns false. A reader refusal leaves the original project loaded and the edit intact.
            if (projectManager.LoadedProjects.FirstOrDefault(p => p.AbsolutePath == path) is { } reopened
                && !ReferenceEquals(project, reopened))
                tab.Rebind(reopened, keepEdits: tab.Document.Text != text, typedOver: applied ? null : version);   // typed while Reload waited
            return applied;
        });
    }

    public async Task<bool> ConfirmProjectFileClose(ProjectFileDocumentViewModel tab)
    {
        if (!tab.IsModified) return true;
        var changed = new SaveChangesViewModel();
        changed.ChangedFiles.Add(new ChangedFileViewModel((ProjectDefinition)tab.Source.Owner, tab.Title));
        changed.SelectedFiles.Add(changed.ChangedFiles[0]);
        if (!await windowManager.ShowDialog(changed)) return false;
        if (changed.SaveChanges && changed.SelectedFiles.Count > 0)
        {
            await tab.SaveAsync();
            return !tab.IsModified;
        }
        tab.Refresh();
        return true;
    }

    private ProjectFileDocumentViewModel? ProjectFileTab(ProjectDefinition project) =>
        documents?.OpenDocuments.OfType<ProjectFileDocumentViewModel>().FirstOrDefault(t => t.Source.Owner == project
            || t.Applying && t.Source.Path is { } path && project.AbsolutePath is { } projectPath
                && HexIDE.IO.HostFilePath.Equals(path, projectPath));

    private async Task<ProjectDefinition> ResolveProjectFileTab(ProjectDefinition project)
    {
        var tab = ProjectFileTab(project);
        if (tab is { Applying: true }) throw new OperationCanceledException();
        if (tab is not { IsModified: true }) return project;
        if (!await ConfirmProjectFileClose(tab)) throw new OperationCanceledException();
        return (ProjectDefinition)tab.Source.Owner;
    }

    private async Task ResolveProjectFileTabs()
    {
        var tabs = documents?.OpenDocuments.OfType<ProjectFileDocumentViewModel>().ToArray() ?? [];
        if (tabs.Any(tab => tab.Applying)) throw new OperationCanceledException();
        foreach (var tab in tabs)
            if (!await ConfirmProjectFileClose(tab)) throw new OperationCanceledException();
    }

    private static bool DiffersFromRead(string path, string baseHash)
    {
        try { return FileHasher.Hash(RegularFile.ReadAllBytes(path)) != baseHash; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>
    /// Renders a project's own file. Every render of one goes through here (#3698): its type's writer where it has one, and
    /// VB6's format otherwise. <c>ContributedProjectFileTests</c> fails the build if VB6's format renders a project file
    /// anywhere else, so a project an add-in opened never has its file written as a <c>.vbp</c>.
    /// </summary>
    /// <remarks>
    /// A writer that failed when the project opened left no baseline to compare with, so its file isn't written that session:
    /// each render after that is the same refusal, with the add-in's words.
    /// </remarks>
    private string RenderProjectFile(ProjectDefinition project, string path, Func<object, string?>? pathOf = null,
        bool includeRelatedDocuments = true)
    {
        if (project.ProjectFileWriter is not { } writer)
            return FormatOf(project).RenderProject(project, path, pathOf, includeRelatedDocuments);
        if (projectFilesRefusedAtOpen.TryGetValue(project, out var refusal))
            throw refusal;
        return writer.RenderProject(project, path, pathOf);
    }

    private readonly ConditionalWeakTable<ProjectDefinition, RenderRefusal> projectFilesRefusedAtOpen = new();
}
