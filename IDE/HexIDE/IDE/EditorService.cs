using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using HexIDE.Forms.ViewModels;
using HexIDE.Lsp;
using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;
using Serilog;

namespace HexIDE.IDE;

public partial class EditorService : IEditorService
{
    private readonly IWindowManager windowManager;
    private readonly HexIDE.Debugging.IRunScope runScope;
    private readonly IDocumentDockService documentDockService;
    private readonly Func<CodeEditorViewModel> codeEditorViewModelFactory;
    private readonly Func<RelatedDocumentEditorViewModel> relatedDocumentEditorViewModelFactory;
    private readonly Func<ProjectDocumentViewModel> projectDocumentViewModelFactory;
    private readonly Func<FormEditViewModel> formEditViewModelFactory;
    private readonly Func<IProjectManager> projectManager;
    private readonly ILocalizationService localization;
    private readonly IEventBus? events;
    private readonly Func<IProjectService>? projects;
    private readonly Func<string, Task<bool>>? followExternalLink;
    private readonly IStatusBarService? linkStatus;

    /// <summary>Where a carried file's editor keeps the versions its saves replace. Null keeps them beside the file.</summary>
    internal string? CarriedFileRecoveryRoot { get; init; }

    /// <param name="projectManager">
    /// Resolved lazily, and that is load-bearing rather than stylistic: <c>ProjectManager</c> takes an
    /// <see cref="IEditorService"/> of its own, so asking for it directly here closes a construction cycle
    /// Pure.DI resolves at compile time and cannot break. The <c>Func</c> is the back edge — the same
    /// device, and the same reason, as the note on <c>ILspWorkspace</c> in <c>DISetup</c>.
    /// </param>
    public EditorService(IWindowManager windowManager, HexIDE.Debugging.IRunScope runScope, IDocumentDockService documentDockService,
        Func<CodeEditorViewModel> codeEditorViewModelFactory,
        Func<RelatedDocumentEditorViewModel> relatedDocumentEditorViewModelFactory,
        Func<ProjectDocumentViewModel> projectDocumentViewModelFactory,
        Func<FormEditViewModel> formEditViewModelFactory,
        Func<IProjectManager> projectManager, ILocalizationService localization, IEventBus? events = null,
        Func<IProjectService>? projects = null,
        Func<string, Task<bool>>? followExternalLink = null, IStatusBarService? linkStatus = null)
    {
        this.windowManager = windowManager;
        this.runScope = runScope;
        this.documentDockService = documentDockService;
        this.codeEditorViewModelFactory = codeEditorViewModelFactory;
        this.relatedDocumentEditorViewModelFactory = relatedDocumentEditorViewModelFactory;
        this.projectDocumentViewModelFactory = projectDocumentViewModelFactory;
        this.formEditViewModelFactory = formEditViewModelFactory;
        this.projectManager = projectManager;
        this.localization = localization;
        this.events = events;
        this.projects = projects;
        this.followExternalLink = followExternalLink;
        this.linkStatus = linkStatus;
    }

    public string? DocumentNameForUri(string uri)
    {
        foreach (var project in projectManager().LoadedProjects)
        {
            foreach (var module in project.Modules)
                if (Names(uri, DocumentIdentity.For(module), module.AbsolutePath)) return module.Name;
            foreach (var form in project.Forms)
                if (Names(uri, DocumentIdentity.For(form), form.AbsolutePath)) return form.Name;
            foreach (var carried in project.RelatedDocuments)
                if (Names(uri, null, carried.AbsolutePath)) return carried.Name;
        }
        return null;
    }

    public CodeEditorViewModel? OpenCodeForUri(string uri) => OpenCodeForUri(uri, true);

    public CodeEditorViewModel? OpenCodeForUri(string uri, bool takeFocus)
    {
        foreach (var project in projectManager().LoadedProjects)
        {
            foreach (var module in project.Modules)
            {
                if (!Names(uri, DocumentIdentity.For(module), module.AbsolutePath)) continue;
                EditCode(module, takeFocus);
                return documentDockService.OpenDocuments.OfType<CodeEditorViewModel>()
                    .FirstOrDefault(vm => vm.ModuleDefinition == module);
            }
            foreach (var form in project.Forms)
            {
                if (!Names(uri, DocumentIdentity.For(form), form.AbsolutePath)) continue;
                EditCode(form, takeFocus);
                return documentDockService.OpenDocuments.OfType<CodeEditorViewModel>()
                    .FirstOrDefault(vm => vm.FormDefinition == form || vm.ModuleDefinition?.FormPart == form);
            }
        }
        return null;
    }

    public DocumentIdentity? CodeDocumentForUri(string uri)
    {
        foreach (var project in projectManager().LoadedProjects)
        {
            foreach (var module in project.Modules)
                if (Names(uri, DocumentIdentity.For(module), module.AbsolutePath)) return DocumentIdentity.For(module);
            foreach (var form in project.Forms)
                if (Names(uri, DocumentIdentity.For(form), form.AbsolutePath)) return DocumentIdentity.For(form);
        }
        return null;
    }

    public CodeEditorViewModel? FindOpenCode(DocumentIdentity document) =>
        documentDockService.OpenDocuments.OfType<CodeEditorViewModel>()
            .FirstOrDefault(editor => editor.OpenDocument == document);

    public void RestoreCaret(DocumentIdentity document, int offset)
    {
        foreach (var editor in documentDockService.OpenDocuments)
            if (editor is CodeEditorViewModel code && document.Equals(code.OpenDocument))
                code.CaretOffset = Math.Clamp(offset, 0, code.Document.TextLength);
    }

    public void RestoreCaret(RelatedDocumentDefinition document, int offset)
    {
        foreach (var editor in documentDockService.OpenDocuments)
            if (editor is RelatedDocumentEditorViewModel related && related.RelatedDocument == document)
                related.CaretOffset = Math.Clamp(offset, 0, related.Document.TextLength);
    }

    /// <inheritdoc />
    public bool NavigateTo(string uri, int line, int column) => NavigateTo(uri, line, column, true);

    public string? ApplyWorkspaceEdit(WorkspaceEdit edit, Func<string, RenameDocumentSnapshot?> documentFor)
    {
        var source = documentDockService.ActiveTab as CodeEditorViewModel
            ?? documentDockService.OpenDocuments.OfType<CodeEditorViewModel>().FirstOrDefault();
        var changes = edit.DocumentChanges ?? edit.Changes?.Select(pair =>
            new TextDocumentEdit(new(pair.Key, null), pair.Value)).ToArray() ?? [];
        var codeChanges = new List<TextDocumentEdit>();
        var carried = new List<(RelatedDocumentEditorViewModel Editor, List<TextChange> Changes)>();
        foreach (var change in changes)
        {
            var related = change.Kind is null && change.TextDocument is { } target && change.Edits is not null
                ? documentDockService.OpenDocuments.OfType<RelatedDocumentEditorViewModel>()
                    .FirstOrDefault(editor => editor.RelatedDocument is { } document
                        && Names(target.Uri, null, document.AbsolutePath)) : null;
            if (related is null)
            {
                codeChanges.Add(change);
                continue;
            }
            if (change.Edits!.Length == 0) continue;
            var uri = change.TextDocument!.Uri;
            string Refuse(bool stale = false) => string.Format(localization.GetString(stale
                ? "Str.CodeEditor.QuickFix.ChangedTarget" : "Str.CodeEditor.QuickFix.Refused"), related.RelatedDocument!.Name);
            var local = LspDocumentSession.VersionsFor(related.LanguageClient, uri);
            var snapshot = documentFor(uri);
            if (snapshot is not null && (snapshot.Text != related.Document.Text
                    || (change.TextDocument.Version is null && snapshot.VersionChanged))
                || local is { } known && known.Current != known.Sent
                || change.TextDocument.Version is { } version && snapshot is { } sent && version != sent.Version
                || snapshot is null && related.IsModified)
                return Refuse(stale: true);
            if (carried.Any(item => item.Editor == related)) return Refuse();
            var resolved = new List<TextChange>();
            foreach (var textEdit in change.Edits)
            {
                bool Valid(Position position) => position.Line >= 0 && position.Line < related.Document.LineCount
                    && position.Character >= 0 && position.Character <= related.Document.GetLineByNumber(position.Line + 1).Length;
                if (textEdit.NewText is null || !Valid(textEdit.Range.Start) || !Valid(textEdit.Range.End)) return Refuse();
                int Offset(Position position) => related.Document.GetLineByNumber(position.Line + 1).Offset + position.Character;
                var start = Offset(textEdit.Range.Start);
                var end = Offset(textEdit.Range.End);
                if (end < start) return Refuse();
                resolved.Add(new(start, end - start, textEdit.NewText));
            }
            resolved = resolved.Select((item, index) => (item, index))
                .OrderByDescending(entry => entry.item.Offset).ThenByDescending(entry => entry.index)
                .Select(entry => entry.item).ToList();
            for (var i = 1; i < resolved.Count; i++)
                if (resolved[i].Offset + resolved[i].Length > resolved[i - 1].Offset) return Refuse();
            carried.Add((related, resolved));
        }

        // Validate every carried buffer before the code applier commits anything. It in turn validates
        // all code targets before writing; only then can the prepared carried edits be committed.
        if (carried.Count == 0)
            return source is null ? localization.GetString("Str.Lsp.NoWorkspaceEditor")
                : source.ApplyRename(edit, "", documentFor, codeAction: true, takeFocus: false);
        if (codeChanges.Count > 0)
        {
            if (source is null) return localization.GetString("Str.Lsp.NoWorkspaceEditor");
            if (source.ApplyRename(new(DocumentChanges: codeChanges.ToArray()), "", documentFor,
                    codeAction: true, takeFocus: false) is { } refusal) return refusal;
        }
        foreach (var (editor, edits) in carried)
        {
            using (editor.Document.RunUpdate())
                foreach (var change in edits)
                    editor.Document.Replace(change.Offset, change.Length, change.Text);
        }
        return null;
    }

    private static int? OneBased(string text) =>
        int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value)
        && value > 0 ? value : null;

    public async Task FollowDocumentLinkAsync(string target)
    {
        var uri = target;
        int line = 0, character = 0;
        if (Uri.TryCreate(target, UriKind.Absolute, out var parsed) && parsed.Fragment is { Length: > 0 } fragment)
        {
            uri = target[..target.IndexOf('#')];
            // #L<line>, #<line>, and either with ",<column>": one-based, as vscode-json-language-server writes a $ref's.
            var parts = (fragment.StartsWith("#L", StringComparison.Ordinal) ? fragment[2..] : fragment[1..]).Split(',', 2);
            if (OneBased(parts[0]) is { } oneBased)
            {
                line = oneBased - 1;
                if (parts.Length == 2 && OneBased(parts[1]) is { } column) character = column - 1;
            }
        }
        var position = new Position(line, character);
        if (ShowDocument(new(uri, TakeFocus: true, Selection: new(position, position)))) return;
        // Only a link that went nowhere is reported: one the external gate launched is open outside HexIDE.
        if (followExternalLink is not null && await followExternalLink(target)) return;
        linkStatus?.SetTemporaryMessage(string.Format(localization.GetString("Str.Lsp.LinkTargetNotOpen"), target),
            TimeSpan.FromSeconds(6));
    }

    public bool ShowDocument(ShowDocumentParams request)
    {
        if (request.External) return false;
        var start = request.Selection?.Start;
        if (!NavigateTo(request.Uri, (start?.Line ?? 0) + 1, (start?.Character ?? 0) + 1, request.TakeFocus))
            return false;
        if (request.Selection is not { } range) return true;
        // The editor NavigateTo opened: an exact spelling first, then one reached through a link (#5111).
        for (var pass = 0; pass < 2; pass++)
        {
            if (pass == 1 && !IsFileUri(request.Uri)) break;
            foreach (var open in documentDockService.OpenDocuments)
            {
                var matches = open switch
                {
                    CodeEditorViewModel code => code.OpenDocument is { } identity
                        && Matches(pass, request.Uri, identity, identity.AbsolutePath, identity.Project),
                    RelatedDocumentEditorViewModel related => related.RelatedDocument is { } document
                        && Matches(pass, request.Uri, null, document.AbsolutePath, document.Owner),
                    _ => false
                };
                if (!matches || open is not ISearchableDocument editor) continue;
                int Offset(Position position)
                {
                    var line = editor.Document.GetLineByNumber(Math.Clamp(position.Line, 0, editor.Document.LineCount - 1) + 1);
                    return line.Offset + Math.Clamp(position.Character, 0, line.Length);
                }
                var from = Offset(range.Start);
                var to = Math.Max(from, Offset(range.End));
                editor.SelectionLength = 0;
                editor.CaretOffset = from;
                editor.SelectionStart = from;
                editor.SelectionLength = to - from;
                return true;
            }
        }
        return true;
    }

    private bool NavigateTo(string uri, int line, int column, bool takeFocus)
    {
        if (string.IsNullOrWhiteSpace(uri)) return false;

        // Exact matches across all projects take priority over any linked spelling.
        for (var pass = 0; pass < 2; pass++)
        {
            if (pass == 1 && !IsFileUri(uri)) break;

            // Every loaded project, not just the startup one. A group's members live in different directories
            // and a definition can perfectly well be in a sibling project — see hexide-io/HexIDE#261.
            foreach (var project in projectManager().LoadedProjects)
            {
                foreach (var module in project.Modules)
                {
                    if (!Matches(pass, uri, DocumentIdentity.For(module), module.AbsolutePath, project)) continue;
                    EditCode(module, takeFocus);
                    PlaceCaret(vm => vm.ModuleDefinition == module, line, column);
                    return true;
                }

                foreach (var form in project.Forms)
                {
                    if (!Matches(pass, uri, DocumentIdentity.For(form), form.AbsolutePath, project)) continue;
                    EditCode(form, takeFocus);
                    // EditCode(form) redirects a UserControl or PropertyPage to its module, so the editor that
                    // opened may be keyed on the module rather than the form. Accept either.
                    PlaceCaret(
                        vm => vm.FormDefinition == form || vm.ModuleDefinition?.FormPart == form, line, column);
                    return true;
                }

                foreach (var carried in project.RelatedDocuments)
                {
                    if (!Matches(pass, uri, null, carried.AbsolutePath, project)) continue;
                    EditRelatedDocument(carried, takeFocus);
                    foreach (var open in documentDockService.OpenDocuments)
                    {
                        if (open is not RelatedDocumentEditorViewModel editor || editor.RelatedDocument != carried) continue;
                        if (line < 1 || line > editor.Document.LineCount) break;
                        var target = editor.Document.GetLineByNumber(line);
                        editor.NavigateToOffset(Math.Min(target.Offset + Math.Max(column - 1, 0), target.EndOffset));
                        break;
                    }
                    return true;
                }
            }
        }

        Log.Debug("EditorService: NavigateTo — nothing loaded answers to {Uri}", uri);
        return false;
    }

    // Pass 0 is the exact spelling. Pass 1, for a file: URI only, also matches through links (#5111).
    // The project's folder lets a member on the share it was opened from be matched through links too (#6908).
    private static bool Matches(int pass, string uri, DocumentIdentity? document, string? absolutePath, ProjectDefinition? project) =>
        pass == 0
            ? Names(uri, document, absolutePath)
            : !string.IsNullOrEmpty(absolutePath)
              && HexIDE.Debugging.SourcePaths.SameSourcePath(uri, absolutePath, FolderOf(project));

    private static string? FolderOf(ProjectDefinition? project) =>
        project?.AbsolutePath is { } path ? Path.GetDirectoryName(HexIDE.IO.LocalPath.FullPath(path)) : null;

    private static bool IsFileUri(string uri) => Uri.TryCreate(uri, UriKind.Absolute, out var source) && source.IsFile;

    /// <summary>
    /// Whether a URI names this document, by either of the two spellings the IDE uses.
    /// </summary>
    /// <remarks>
    /// Compared with <see cref="LspDocumentUri.AreSame"/> rather than <c>==</c>: a server is under no
    /// obligation to echo a URI back byte for byte, and a normalised drive letter is the measured case
    /// (hexide-io/HexIDE#236).
    ///
    /// <para>
    /// Both spellings are tried, and for a document that has a file they are the same string — the wire
    /// name <em>is</em> its <c>file:</c> URI since #273. They diverge only for a document with no file,
    /// which is named <c>untitled:</c> and has no <c>file:</c> spelling at all, and for a carried file,
    /// which has no identity here and so only has the second. Keeping both is what lets one method answer
    /// for all three.
    /// </para>
    /// </remarks>
    private static bool Names(string uri, DocumentIdentity? document, string? absolutePath)
    {
        if (document is not null && LspDocumentUri.AreSame(uri, DocumentWireName.For(document))) return true;
        if (string.IsNullOrEmpty(absolutePath)) return false;

        // A path that cannot be turned into a URI is not a match, and is not an error either: it is a
        // project entry naming something this filesystem cannot express.
        try { return LspDocumentUri.AreSame(uri, LspDocumentUri.ForFile(absolutePath)); }
        catch (ArgumentException) { return false; }
        catch (NotSupportedException) { return false; }
    }

    /// <summary>
    /// Puts the caret on the editor that just opened, if it can be found.
    /// </summary>
    /// <remarks>
    /// Deliberately does not decide <see cref="NavigateTo"/>'s answer. That answer means "the URI named
    /// something this project holds", which is what a caller can do anything about — a caret that could
    /// not be placed is an internal disappointment, and reporting it as "nothing answers to that URI"
    /// would send the caller down a fallback path for a document that is now open in front of the user.
    /// </remarks>
    private void PlaceCaret(Func<CodeEditorViewModel, bool> matches, int line, int column)
    {
        foreach (var open in documentDockService.OpenDocuments)
        {
            if (open is not CodeEditorViewModel editor || !matches(editor)) continue;

            // Clamped rather than trusted. The position came from a server reading a buffer it may no
            // longer agree with us about, and an offset past the end throws inside AvaloniaEdit.
            if (line < 1 || line > editor.Document.LineCount) return;
            var docLine = editor.Document.GetLineByNumber(line);
            editor.NavigateToOffset(Math.Min(docLine.Offset + Math.Max(column - 1, 0), docLine.EndOffset));
            return;
        }
    }

    public void EditForm(FormDefinition? form, ComponentInstance component)
    {
        if (form is null || runScope.RunningProject is not null) return;
        EditForm(form);
        var designer = documentDockService.OpenDocuments.OfType<FormEditViewModel>()
            .FirstOrDefault(vm => vm.FormDefinition == form);
        if (designer?.AllComponents.FirstOrDefault(vm => vm.Instance == component) is { } selected)
            designer.SelectedComponent = selected;
    }

    public void EditForm(FormDefinition? form)
    {
        if (form == null || runScope.RunningProject is not null) return;
        if (form.RootVBTypeName == "VB.MDIForm")
        {
            _ = windowManager.MessageBox(localization.GetString("Str.MDIForm.DesignerNotImplemented"));
            return;
        }
        Log.Debug("EditorService: EditForm({FormName})", form.Name);
        if (documentDockService.TryActivate<FormEditViewModel>(vm => vm.FormDefinition == form))
        {
            Log.Debug("EditorService: EditForm — existing editor activated");
            return;
        }
        Log.Debug("EditorService: EditForm — opening new form editor");
        documentDockService.OpenDocument(formEditViewModelFactory().Initialize(form));
    }

    /// <summary>
    /// Opens a file the project carries but does not compile, in the plain-text editor.
    ///
    /// <para>
    /// A separate door from <see cref="EditCode(ModuleDefinition)"/> on purpose: routing a README through
    /// the VB6 code editor would hand it to machinery that assumes a FormDefinition or ModuleDefinition,
    /// a VB6 language server and a faithfulness gate. None of those describe a text file.
    /// </para>
    /// </summary>
    public void EditRelatedDocument(RelatedDocumentDefinition? relatedDocument) => EditRelatedDocument(relatedDocument, true);

    private void EditRelatedDocument(RelatedDocumentDefinition? relatedDocument, bool takeFocus)
    {
        if (relatedDocument == null) return;

        Log.Debug("EditorService: EditRelatedDocument({Name})", relatedDocument.Name);
        if (documentDockService.TryActivate<RelatedDocumentEditorViewModel>(vm => vm.RelatedDocument == relatedDocument, takeFocus))
            return;

        var editor = relatedDocumentEditorViewModelFactory();
        // A carried file's editor writes it itself, so it asks the project service first, as a member's save does (#6002).
        if (projects is { } service)
            editor.WriteGate = (document, path) => service().MayWriteCarriedFile(document, path);
        editor.RecoveryRoot = CarriedFileRecoveryRoot;
        documentDockService.OpenDocument(editor.Initialize(relatedDocument), takeFocus);
    }

    /// <summary>
    /// Opens the read-only view of what a project contains.
    /// </summary>
    /// <remarks>
    /// Identified by the <see cref="ProjectDefinition"/> instance, not by its path: a project that has
    /// never been saved has no path at all, and Save As changes the path of one that has.
    /// </remarks>
    public void EditProject(ProjectDefinition? project)
    {
        if (project == null) return;

        Log.Debug("EditorService: EditProject({Name})", project.Name);
        if (documentDockService.TryActivate<ProjectDocumentViewModel>(vm => vm.Project == project))
            return;

        documentDockService.OpenDocument(projectDocumentViewModelFactory().Initialize(project));
    }

    public void EditProjectFile(ProjectFileSource source)
    {
        if (source.Path == null) return;
        if (documentDockService.TryActivate<ProjectFileDocumentViewModel>(vm => vm.Source.Owner == source.Owner))
            return;
        documentDockService.OpenDocument(new ProjectFileDocumentViewModel(source, events, projects?.Invoke()));
    }

    public void EditCode(FormDefinition? form) => EditCode(form, true);

    private void EditCode(FormDefinition? form, bool takeFocus)
    {
        if (form == null) return;

        // A UserControl or PropertyPage reaches here from its designer's View Code, because the designer
        // holds module.FormPart. Route it to the MODULE door instead, so one file has one tab and one
        // buffer. Opening it here would build a form-only editor whose flush writes formPart.Code, while
        // SaveModule writes module.Code — and whichever the developer did not type into is the one that
        // reaches disk. (#152)
        //
        // Safe only because the module door now adopts the designer half; before that it was the poorer
        // initializer and this redirect would have emptied the object/event combos and broken
        // double-click-a-control-to-write-a-handler.
        foreach (var module in form.Owner.Modules)
        {
            if (module.FormPart != form) continue;
            Log.Debug("EditorService: EditCode(form={FormName}) — routing to its module", form.Name);
            EditCode(module, takeFocus);
            return;
        }

        Log.Debug("EditorService: EditCode(form={FormName})", form.Name);
        if (projects?.Invoke() is ProjectService service && service.ActivateOtherSharedCode(form, documentDockService))
            return;
        if (documentDockService.TryActivate<CodeEditorViewModel>(vm => vm.FormDefinition == form, takeFocus))
        {
            Log.Debug("EditorService: EditCode — existing editor activated");
            return;
        }
        Log.Debug("EditorService: EditCode — opening new code editor");
        documentDockService.OpenDocument(codeEditorViewModelFactory().Initialize(form), takeFocus);
    }

    public void EditCode(ModuleDefinition? module) => EditCode(module, true);

    private void EditCode(ModuleDefinition? module, bool takeFocus)
    {
        if (module == null) return;
        Log.Debug("EditorService: EditCode(module={ModuleName})", module.Name);
        if (projects?.Invoke() is ProjectService service && service.ActivateOtherSharedCode(module, documentDockService))
            return;
        if (documentDockService.TryActivate<CodeEditorViewModel>(vm => vm.ModuleDefinition == module, takeFocus))
        {
            Log.Debug("EditorService: EditCode — existing editor activated");
            return;
        }
        Log.Debug("EditorService: EditCode — opening new code editor");
        documentDockService.OpenDocument(codeEditorViewModelFactory().Initialize(module), takeFocus);
    }
}
