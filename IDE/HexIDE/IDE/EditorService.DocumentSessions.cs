using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HexIDE.Forms.ViewModels;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;
using Serilog;

namespace HexIDE.IDE;

public partial class EditorService
{
    internal DocumentSessionStore DocumentSessions { private get; set; } = new();
    private static readonly StringComparer SessionPathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    // Where the caret stood in a project's code windows and its carried files, by file, as it was closed. Opening it again, as after a switch of git branch,
    // puts each back where its text is now, or the next key would go in at the top (#8586). The texts go once that's over.
    private readonly Dictionary<string, (string Text, int Offset)> carets = new(SessionPathComparer);

    public void ForgetPlaces() => carets.Clear();

    public void SaveOpenDocuments(ProjectDefinition project)
    {
        foreach (var tab in documentDockService.OpenDocuments)
        {
            if (tab is CodeEditorViewModel { OpenDocument: { AbsolutePath: { Length: > 0 } path } document } code && document.Project == project)
                carets[path] = (code.Document.Text, code.CaretOffset);
            else if (tab is RelatedDocumentEditorViewModel { RelatedDocument: { AbsolutePath: { Length: > 0 } file } related } carried && related.Owner == project)
                carets[file] = (carried.Document.Text, carried.CaretOffset);
        }
        var documents = documentDockService.AllTabs.OfType<BaseEditorWindowViewModel>()
            .Select(tab => StateFor(tab, project)).OfType<OpenDocumentState>().ToArray();
        DocumentSessions.Save(project.AbsolutePath, documents);
    }

    private OpenDocumentState? StateFor(BaseEditorWindowViewModel tab, ProjectDefinition project)
    {
        (string? kind, string? path) = tab switch
        {
            CodeEditorViewModel { OpenDocument: { } document } when document.Project == project =>
                ("code", document.AbsolutePath),
            FormEditViewModel { FormDefinition: { } form } when form.Owner == project =>
                ("designer", form.AbsolutePath),
            RelatedDocumentEditorViewModel { RelatedDocument: { } related } when related.Owner == project =>
                ("related", related.AbsolutePath),
            ProjectDocumentViewModel view when view.Project == project => ("project", project.AbsolutePath),
            _ => (null, null)
        };
        return kind is null || string.IsNullOrEmpty(path) ? null
            : new(kind, path, ReferenceEquals(tab, documentDockService.ActiveTab));
    }

    public void RestoreOpenDocuments(ProjectDefinition project)
    {
        OpenDocumentState? active = null;
        var folder = project.AbsolutePath is { } own ? Path.GetDirectoryName(HexIDE.IO.LocalPath.FullPath(own)) : null;
        foreach (var entry in DocumentSessions.Load(project.AbsolutePath))
        {
            // A saved path can lead through a folder that has since become a link to another computer, and File.Exists
            // follows the link. Judge it by its links first (#6908).
            if (entry is null || string.IsNullOrEmpty(entry.Path)
                || !HexIDE.IO.ProjectPathReach.MayRead(HexIDE.IO.LocalPath.FullPath(entry.Path), folder)
                || !File.Exists(entry.Path)) continue;
            try
            {
                var form = project.Forms.FirstOrDefault(f => SessionPathComparer.Equals(f.AbsolutePath, entry.Path));
                var module = project.Modules.FirstOrDefault(m => SessionPathComparer.Equals(m.AbsolutePath, entry.Path));
                switch (entry.Kind)
                {
                    case "code":
                        if (module is not null) EditCode(module);
                        else if (form is not null) EditCode(form);
                        break;
                    case "designer":
                        EditForm(form ?? module?.FormPart);
                        break;
                    case "related":
                        EditRelatedDocument(project.RelatedDocuments.FirstOrDefault(d => SessionPathComparer.Equals(d.AbsolutePath, entry.Path)));
                        break;
                    case "project" when SessionPathComparer.Equals(project.AbsolutePath, entry.Path):
                        EditProject(project);
                        break;
                }
                if (entry.Active) active = entry;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not reopen {Document}", entry.Path);
            }
        }
        foreach (var tab in documentDockService.OpenDocuments)
        {
            if (tab is CodeEditorViewModel { OpenDocument: { AbsolutePath: { Length: > 0 } path } document } code && document.Project == project
                && carets.Remove(path, out var was))
                code.CaretOffset = CaretPlace.In(was.Text, code.Document.Text, was.Offset);
            else if (tab is RelatedDocumentEditorViewModel { RelatedDocument: { AbsolutePath: { Length: > 0 } file } related } carried && related.Owner == project
                && carets.Remove(file, out var stood))
                carried.CaretOffset = CaretPlace.In(stood.Text, carried.Document.Text, stood.Offset);
        }
        if (active is not null)
            documentDockService.TryActivateAny(tab => tab is BaseEditorWindowViewModel editor
                && StateFor(editor, project) is { } state && state.Kind == active.Kind
                && SessionPathComparer.Equals(state.Path, active.Path));
    }
}
