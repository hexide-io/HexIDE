using NativeMenuBar = HexIDE.Automation.NativeMenuBar;
using DesignerClassCalls = HexIDE.VisualDesigner.DesignerClassCalls;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Automation;
using HexIDE.Conversations;
using HexIDE.Dap;
using HexIDE.Debugging;
using HexIDE.Lsp;
using HexIDE.Redaction;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.IDE;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.TwinBasic;
using ModelContextProtocol.Server;
using Microsoft.AspNetCore.Http;

namespace HexIDE.Desktop.Server;

[McpServerToolType]
internal sealed class HexIdeTools(IdeContext ctx, IHttpContextAccessor? httpContextAccessor = null)
{
    internal Func<(PixelSize Bounds, double Scaling)?> PrimaryScreen { get; init; } = DesignerClassCalls.PrimaryScreen;
    internal TimeSpan LaunchReplyWait { get; set; } = RunReplyWait;

    [McpServerTool(Name = "get_project_info")]
    [Description("Returns the startup project's name, path, and lists of forms, modules and carried files (RelatedDoc entries), and in 'projects' the same for every loaded project, each with 'isStartup'. With a project group open the top-level fields describe only the startup project, so read 'projects' for the rest; 'note' says when the top-level fields are not the whole picture, including when nothing is loaded or no startup project is set. It also names projects with no chosen home, even when a working-copy path exists: Save Project asks where to put them. Each project reports its own projectFile. Open archive projects are also in projects, with their container path and entries (folders and hidden entries included): /-separated, percent-escaped name segments, matched exactly by open_file. entryUris pairs each path with its opaque URI. Office documents also appear as read-only containers; their VBA modules reach language servers by export extension as project members. Project-backed .twin sources are editable; other archive entries are read-only. Available twinBASIC text previews reach servers claiming their extensions under opaque archive-entry: URIs; use the container path as project to disambiguate.")]
    public async Task<ProjectInfoResult> GetProjectInfoAsync(CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            // Every loaded project, because this is the tool every other description sends a caller to for
            // names, and with a group open it used to list only the startup project's. With no startup
            // project set it answered three empty lists and nothing else, which cannot be told apart from a
            // project with nothing in it. (#581)
            var startup = ctx.ProjectManager.StartupProject;
            var loaded = ctx.ProjectManager.LoadedProjects;
            var projects = loaded.Select(p => new ProjectSummary(
                    p.Name,
                    p.AbsolutePath,
                    ReferenceEquals(p, startup),
                    p.Forms.Select(f => f.Name).ToArray(),
                    p.Modules.Select(m => m.Name).ToArray(),
                    p.RelatedDocuments.Select(d => d.Name).ToArray(),
                    // The project's own file only once it has a chosen home: a working copy is not its file.
                    p.AbsolutePath is { } file && !IsWorkingCopy(p, file) ? file : null))
                .Concat((ctx.Archives?.Projects ?? []).Select(p => new ProjectSummary(
                    p.Name, p.ContainerPath, false, [], [], [], p.ContainerPath,
                    ArchiveToolPaths.Entries(p.Root).Select(ArchiveToolPaths.PathOf).ToArray(),
                    ArchiveToolPaths.Entries(p.Root).Select(e => new ArchiveEntrySummary(
                        ArchiveToolPaths.PathOf(e), e.DocumentUri)).ToArray())))
                .ToArray();

            var note = loaded.Count switch
            {
                0 => "No project is loaded.",
                _ when startup is null =>
                    $"{loaded.Count} project{(loaded.Count == 1 ? " is" : "s are")} loaded but none is the startup project, "
                    + "so the top-level fields are empty. 'projects' lists what is loaded.",
                1 => null,
                _ => $"{loaded.Count} projects are loaded. The top-level fields describe the startup project, "
                     + $"{startup.Name}; 'projects' lists all of them.",
            };

            if (ctx.Archives?.Projects.Count is > 0)
                note = $"{ctx.Archives.Projects.Count} archive project(s) are open; 'projects' lists their container paths "
                    + "and entries with their opaque language-server URIs. "
                    + (loaded.Count == 0 ? "The top-level startup-project fields are empty." : note);

            foreach (var project in loaded.Where(p => p.AbsolutePath is null || IsWorkingCopy(p, p.AbsolutePath)))
                note += $" {project.Name} has no chosen home yet. Save Project asks where to put its new documents and project file; any temporary files are working copies.";
            note = note?.TrimStart();

            return startup is null
                ? new ProjectInfoResult(null, null, [], [], [], projects, note)
                : new ProjectInfoResult(
                    startup.Name,
                    startup.AbsolutePath,
                    startup.Forms.Select(f => f.Name).ToArray(),
                    startup.Modules.Select(m => m.Name).ToArray(),
                    startup.RelatedDocuments.Select(d => d.Name).ToArray(),
                    projects,
                    note);
        });
    }

    [McpServerTool(Name = "get_open_editors")]
    [Description("Returns the open EDITOR windows — code windows and designers — and which of them is active. It "
               + "does not list tool documents (the Object Browser, the connection list, the protocol inspector), "
               + "although they are tabs in the same strip, and 'activeWindow' is null while one of those is in "
               + "front, because no editor is then active. get_document_tabs answers the other question: every tab, "
               + "with its type and which one is active. The 'note' says which case an empty or null answer is. 'editors' and 'activeEditor' give title, type, project, document and isModified (whether it has unsaved changes); openWindows and activeWindow retain display titles.")]
    public async Task<OpenEditorsResult> GetOpenEditorsAsync(CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var docs = ctx.DocumentDockService.OpenDocuments;
            var windows = docs.Select(d => d.Title).ToArray();
            var active = ctx.DocumentDockService.ActiveDocument?.Title;

            // A null activeWindow means "no EDITOR is active", which is not the same as "no tab is active", and
            // nothing said so: a caller comparing this with get_document_tabs saw a tab there and nothing here. (#684)
            var front = ctx.DocumentDockService.ActiveTab;
            var note = windows.Length == 0
                ? "No editor is open" + (front is not null
                    ? $"; the tab in front is '{front.Title}', which is not an editor."
                    : " and no tab is in front.")
                : active is not null
                    ? null
                    : front is not null
                        ? $"No editor is active: the tab in front is '{front.Title}', which is not an editor. "
                          + "get_document_tabs lists it."
                        : "No editor is active, and no tab is in front.";
            return new OpenEditorsResult(windows, active, note,
                docs.Select(TabInfo).ToArray(),
                ctx.DocumentDockService.ActiveDocument is { } editor ? TabInfo(editor) : null);
        });
    }

    [McpServerTool(Name = "get_diagnostics")]
    [DescribesEnum(typeof(HexIDE.Lsp.Messages.DiagnosticSeverity))]
    [Description("Returns current diagnostics, from every attached language server and from the VB6 "
               + "compiler, merged. Each carries 'source' (which of them reported it) and, where the "
               + "server sent them, 'code' (the rule that fired), 'href' (where that rule is documented) and 'tags'. "
               + "'uri' is the name the language server knows the document by: its file: URI, or "
               + "untitled:<project>/<name>.<ext> while it has no file. 'project' and 'document' name it as the IDE "
               + "does, and are absent when the uri names no loaded form, module, class or carried file. In a group, the owner is "
               + "the startup project if it lists the file, else the first loaded project that does. "
               + "A shared file appears under that owner only; switching startup recomputes it. 'severity' is Error, Warning, "
               + "Information or Hint, as the server reported it, or Unknown when the server sent none. "
               + "'line' and 'column' are 1-based, and the line is counted from the top of the file with its header "
               + "included, as the code window numbers it; a VB6 compiler error is converted to that numbering. "
               + "A server starts on the first open document of its language and analyses open documents; "
               + "one that offers workspace diagnostics also reports closed ones, listed here like the rest. "
               + "'analysed' lists, by uri, the documents whose diagnostics are in, clean ones included, and 'note' says "
               + "why the list is empty or what has not been analysed yet: no server started, or a document "
               + "opened or edited and still being analysed.")]
    public async Task<DiagnosticsResult> GetDiagnosticsAsync(CancellationToken ct = default)
    {
        var published = ctx.Diagnostics.GetAll();

        // The IDE's name for each document beside the server's, read on the UI thread, where the model lives.
        // A caller asking about Form1 should not have to know how the IDE spells Form1 to a server (#273).
        var named = await Dispatcher.UIThread.InvokeAsync(() => published
            .Select(p => p.Uri)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(uri => uri, uri => NamedDocuments.ForDiagnostic(ctx.ProjectManager.LoadedProjects, ctx.ProjectManager.StartupProject, uri),
                StringComparer.Ordinal));

        var items = published
            .SelectMany(p => p.Diagnostics.Select(d => new DiagnosticItem(
                p.Uri,
                d.Message,
                d.Severity?.ToString() ?? "Unknown",
                d.Range.Start.Line + 1,
                d.Range.Start.Character + 1,
                d.CodeText,
                d.Source,
                d.CodeDescription?.Href,
                named[p.Uri].Project,
                named[p.Uri].Name,
                d.Tags)))
            .ToArray();
        var analysed = published.Select(p => p.Uri).Order(StringComparer.Ordinal).ToArray();

        // An empty list meant clean code, no server started, or an analysis not yet back, and read the same
        // for all three; an edit checked with set_file_content then get_diagnostics came back clean. (#664)
        // An open document with nothing yet, or edited since its latest diagnostics: what is held for it
        // describes older text, so a clean reply for it is not an answer.
        var pending = await Dispatcher.UIThread.InvokeAsync(() => ctx.DocumentDockService.OpenDocuments
            .OfType<CodeEditorViewModel>()
            .Where(e => e.AwaitingDiagnostics)
            .Select(e => DocumentWireName.For(e.Identity))
            .Concat(ctx.DocumentDockService.OpenDocuments.OfType<RelatedDocumentEditorViewModel>()
                .Where(e => e.AwaitingDiagnostics)
                .Select(e => e.DocumentUri)
                .OfType<string>()
                .Where(ctx.LspClient.HasRunningClaimant))
            .Distinct(LspDocumentUri.Comparer)
            .Order(StringComparer.Ordinal)
            .ToArray());
        var serverStarted = ctx.Capture.ConnectionIds.Any();

        string? note;
        if (!serverStarted)
            note = "No language-server connection is recorded. Opening a document can start a server "
                   + "that claims its language: open_file a form or module, then ask again."
                   + (items.Length > 0 ? " The VB6 compiler can report diagnostics without a language-server connection." : "");
        else if (pending.Length > 0)
            note = $"Not analysed yet in its current form: {string.Join(", ", pending)}. No diagnostics have "
                   + $"arrived for {(pending.Length == 1 ? "it" : "them")} since {(pending.Length == 1 ? "it was" : "they were")} "
                   + "opened or last edited, so any listed describe older text, most likely because the analysis is "
                   + "still running; ask again in a moment. list_lsp_messages shows whether anything came back.";
        else if (items.Length > 0)
            note = null;
        else if (analysed.Length > 0)
            note = $"No diagnostics: {(analysed.Length == 1 ? "the analysed document is" : $"all {analysed.Length} analysed documents are")} "
                   + "clean. Closed modules are included when a server offers workspace diagnostics.";
        else
            note = "No diagnostics are held for any document, open or closed. open_file a form or module, "
                   + "or if one was just opened or saved, ask again in a moment.";

        if (items.Any(item => item.Tags is { Length: > 0 }))
        {
            const string tagsNote = "'tags' are LSP's diagnostic tags as the server sent them: 1 Unnecessary, 2 Deprecated. "
                + "The Diagnostics window doesn't list a Hint tagged 1; the code window fades its lines instead.";
            note = note is null ? tagsNote : note + " " + tagsNote;
        }

        return new DiagnosticsResult(items, analysed, note);
    }

    [McpServerTool(Name = "get_file_content")]
    [Description("Returns the current text of a named form, module or carried file: the open editor's text if it is open, otherwise the IDE's copy (for a carried file, the file on disk). For a form, module or class that is its WHOLE FILE, open or not: a form's VERSION line and designer block, a class's header and the leading Attribute lines come first, then the code. So line 1 is the file's first line, as set_breakpoints, set_bookmarks, get_diagnostics and the debugger tools count it, and an editor offset (interact set_property CaretOffset, or the offset a type_text or press_key refusal gives) indexes this text. set_file_content takes it back as it is, or the code alone. New forms hold their header from creation, before their first save. Searches every loaded project, without regard to case; pass `project` when a group holds two documents of one name, and without it an ambiguous name is refused and the reply lists them. The reply's 'project' and 'document' name what was read, as the IDE spells them. hasUnsavedChanges means the document has edits not yet saved, including code and designer changes. A save can still normalise a file the IDE did not write, for example by adding a missing module name line. A document with no file yet always has unsaved changes.")]
    public async Task<FileContentResult> GetFileContentAsync(string name, string? project = null, CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            // COMPUTED, where it used to report only which source the text came from: true for any open
            // editor, false for everything else, so a caller deciding what to save saved every open document
            // and skipped every edited closed one. (#481) Asked without flushing anything, because a read
            // must not change the model it reports on -- so the three places an edit can live are each
            // compared directly: the editor buffer against the model, the designer's control list against
            // the model's, and the model against what was last loaded or saved.
            var found = Find(name, project, carried: true);
            if (found.Document is { } document)
            {
                // The WHOLE file, header included, open or not (#273 task 3.18): the text every line number
                // and every editor offset counts in, and the text set_file_content takes back. The dirtiness
                // below is a different question with a different answer, and the two are deliberately read
                // from different things: the editor's code section against the model's Code. The whole buffer
                // never equals Code, so comparing what this returns would call every open document edited.
                var editor = CodeEditorOf(document);
                var text = HexIDE.IDE.DocumentContent.Read(document, editor);
                var codeAhead = HexIDE.IDE.DocumentContent.CodeAheadOfModel(document, editor);
                if (document.Form is { } form)
                {
                    var unsaved = codeAhead
                                  || DesignerOf(form) is { HasComponentsNotInModel: true }
                                  || ctx.ProjectService.HasUnsavedChanges(form);
                    return new FileContentResult(text, unsaved, null, document.Project.Name, document.Name);
                }

                var module = document.Module!;
                var moduleUnsaved = codeAhead
                                    || (module.FormPart is { } part && DesignerOf(part) is { HasComponentsNotInModel: true })
                                    || ctx.ProjectService.HasUnsavedChanges(module);
                return new FileContentResult(text, moduleUnsaved, null, document.Project.Name, document.Name);
            }

            // A carried file is read as its editor holds it, or else as it is on disk. It used to be refused
            // as a name that did not exist, straight after open_file had opened it. (#572)
            if (found.Carried is { } carried)
            {
                var (text, error) = CarriedTextOf(carried);
                return new FileContentResult(text, CarriedEditorOf(carried)?.IsDirty ?? false, error, carried.Owner.Name, carried.Name);
            }

            return new FileContentResult(null, false, found.Error);
        });
    }

    private HexIDE.VisualDesigner.FormEditViewModel? DesignerOf(FormDefinition form) =>
        ctx.DocumentDockService.OpenDocuments
            .OfType<HexIDE.VisualDesigner.FormEditViewModel>()
            .FirstOrDefault(d => d.FormDefinition == form);

    [McpServerTool(Name = "set_file_content")]
    [Description("Replaces the VB6 source of the form, module or class 'name' and saves to disk; `project` picks one where a group holds two of that name. Two parts of the file are the IDE's, and content that changes either is refused with nothing changed. The header (a form's or UserControl's VERSION line and designer block, a class's header, the leading Attribute lines) changes from the designer and the Properties window, so a changed control or Instancing is not applied by sending it here. A member's Attribute lines, the run under a procedure's or variable's declaration that gives its description or dispatch id, may move or be renamed with it and go with its declaration; the reply names each member whose lines are otherwise changed, added or dropped. Omitted leading Attribute lines are kept, as the reply says. A project started with --newproject has a form working copy in the temp folder, written without a picker. Pathless writes need a folder and answer_next_file_dialog; the refusal gives the save route. The reply's 'note' names the file written and the range the document's lines are now numbered in, from the top of the file with the header included, as get_file_content returns it and set_breakpoints counts, and whether an editor is open (only open files get diagnostics). The save writes the whole file, so text set earlier and not yet saved, such as a form's captions, counts too: when the document's code page cannot hold a character anywhere in it, nothing is written and no dialog is shown, the code stays in the IDE, and the reply names the document, the code page, the character and the line that holds it. Refuses writes outside the project's folder or through links, including armed destinations. Before replacing source or companion bytes, preserves a recovery file; the reply names it and how to restore it.")]
    public async Task<MutateResult> SetFileContentAsync(
        [Description("A form, module or class, as get_project_info lists them, found in every loaded project without "
                     + "regard to case. A name two documents share is refused, and the reply lists them.")]
        string name,
        [Description("What get_file_content returns, edited: the whole file with its header and every member's Attribute lines as the document has them. For VB6's own files the code alone is accepted too, and the document's own header is kept in front of it. A form of an add-in's own format takes only the whole file, header unchanged.")]
        string content,
        [Description("The project the document is in, as get_project_info names it, for a group that holds two "
                     + "documents of one name; omit it otherwise.")]
        string? project = null,
        CancellationToken ct = default)
    {
        if (ProjectWriteSafety.NameRefusal(name) is { } nameRefusal)
            return new MutateResult(false, nameRefusal);
        using var writeAttempt = new ProjectWriteSafety.WriteAttempt();
        string recoveryNote = "";
        string? restoredHeader = null;
        string? editNote = null;
        DocumentIdentity? target = null;
        NamedDocument found = default;
        var (form, module, error) = await Dispatcher.UIThread.InvokeAsync<(FormDefinition?, ModuleDefinition?, string?)>(() =>
        {
            // Kept for the reply, which names whatever the name reached, a carried file included: with a carried
            // Notes in two projects, the refusal below has to say which one it found.
            found = Find(name, project, carried: true);
            if (found.Carried is { } carried)
                return (null, null,
                    $"'{carried.Name}' is a carried file, and set_file_content writes only forms and modules. "
                    + "open_file opens it for editing in the IDE.");
            if (found.Document is not { } document)
                return (null, null, found.Error);
            target = document;
            if (document.Module is { CanSaveFaithfully: false } || document.Form is { CanSaveFaithfully: false })
                return (null, null, CodeEditorViewModel.ReadOnlyWriteRefusal);
            if (ProjectWriteSafety.Prepare(document, out recoveryNote, writeAttempt) is { } safetyRefusal)
                return (null, null, safetyRefusal);

            // Refused BEFORE the edit. This used to apply the code and only then find there was no file to
            // write, so the reply said the change failed while the editor held it. (#538)
            if (document.Form is { } pickerForm && HexIDE.IDE.ScriptedFileDialogs.WouldShowPicker(pickerForm.AbsolutePath))
                return (null, null, $"Form '{pickerForm.Name}' {ProjectWriteSafety.PickerRefusal(document)}");
            if (document.Module is { } pickerModule && HexIDE.IDE.ScriptedFileDialogs.WouldShowPicker(pickerModule.AbsolutePath))
                return (null, null, $"Module '{pickerModule.Name}' {ProjectWriteSafety.PickerRefusal(document)}");

            // Through the guarded path (#273 tasks 3.9, 3.18 and 4.5b), which is the one place that decides what
            // incoming content may touch, for every kind alike. It accepts what get_file_content returns, the
            // whole file with its header unchanged, and the code alone with the header kept. A header that
            // DIFFERS is refused, because the header changes only from the IDE's model, and so is a change to a
            // member's attribute lines other than moving or renaming them with it or deleting them with its
            // declaration, with each member named.
            //
            // A whole .frm used to be refused here before the guard saw it (#338), on the ground that its
            // designer block describes controls this tool does not apply. The header comparison answers that
            // better: a designer block exactly as the form has it applies nothing, and one that differs is
            // refused with the reason. The separate refusal had to go in the same change as the read, or this
            // tool would have refused exactly what get_file_content now returns.
            var replaced = HexIDE.IDE.DocumentContent.Write(document, CodeEditorOf(document), content);
            if (replaced.Refusal is { } refusal)
                return (null, null, refusal);

            // Report what the caller left out, rather than whether the guard restored any text:
            // a prefix is always restored when code is sent alone.
            if (HexIDE.IDE.DocumentContent.LeftOutLeadingRegion(document, content) is { } omitted)
            {
                restoredHeader = HexIDE.IDE.ProjectFormats.RulesOf(document.Project, document.Module)?.DescribeRegions(omitted.Text.Text, omitted.Text.PrefixLength, [omitted.Region])
                    ?? "read-only text";
            }
            editNote = ctx.ProjectRunnerService.CodeEditNote(edit: true);
            return (document.Form, document.Module, null);
        });

        if (error is not null)
            return Naming(new MutateResult(false, error), found);

        // Before the save, which may take an armed cancel: that is the route the refusal above offers, and its
        // outcome is the document kept without a file, not a failure (#755).
        var cancel = HexIDE.IDE.ScriptedFileDialogs.WatchForCancel(form is not null ? form.AbsolutePath : module?.AbsolutePath);
        try
        {
            // The result is honoured rather than assumed. A refusal used to come back as
            // MutateResult(true, null) — success for a file that was not written — and an agent, unlike a
            // developer, has no dialog to read and will build on that answer. (#147)
            // ON THE UI THREAD, and that is the whole of #334 rather than a tidiness point. A save first
            // publishes ApplyAllUnsavedChangesEvent to flush open editor buffers into the model; the
            // handler reads AvaloniaEdit's Document.Text, which throws "Call from invalid thread" off it.
            // EventBus logs that and carries on, so the flush silently does nothing and the PREVIOUS text
            // is serialized -- a file with a fresh timestamp, stale contents, and a success returned to a
            // caller who cannot see the log. Awaiting the save here left this method on a pool thread.
            var rewrites = new HexIDE.Projects.SaveRewriteReport();
            var (written, refused) = await SaveQuietlyAsync(() => form is not null
                ? ctx.ProjectService.SaveForm(form, false, interactive: false, rewrites: rewrites)
                : module is not null ? ctx.ProjectService.SaveModule(module, false, interactive: false, rewrites: rewrites) : Task.FromResult(false));
            writeAttempt.Written = written;
            if (refused is not null)
                // Not "the new code was refused": the character can be anywhere in the file. The message quotes its line.
                return Naming(new MutateResult(false, cancel.After($"The new code is in the IDE, but the file was not written. {refused.Message}"), editNote?.TrimStart()), target);
            return Naming(written
                ? new MutateResult(true, null, cancel.After(await Dispatcher.UIThread.InvokeAsync(() => WrittenNote(target!)) + recoveryNote + editNote + rewrites.Note
                    + (restoredHeader is not null
                        ? $" Kept {restoredHeader}, which the content left out. Call get_file_content first and edit what it returns, which includes it."
                        : "")))
                : new MutateResult(false, cancel.After("HexIDE cannot reproduce this file faithfully, so it was not "
                                        + "written and the copy on disk is unchanged."), editNote?.TrimStart()), target);
        }
        catch (OperationCanceledException) when (cancel.Cancelled || cancel.Refused)
        {
            var kind = form is not null ? "Form" : "Module";
            var kept = $"The new code is in the IDE. {kind} '{form?.Name ?? module!.Name}' still has no file: "
                       + $"{cancel.HowAnswered}, so nothing was written. To write it, arm answer_next_file_dialog with a "
                       + "path and call set_file_content again." + editNote;
            // An armed cancel was asked for; several paths for a save were not, so that one did not do what was asked.
            return Naming(cancel.Refused ? new MutateResult(false, cancel.After(kept)) : new MutateResult(true, null, kept), target);
        }
        catch (Exception ex)
        {
            // The edit is already in the IDE by now; a bare exception message would read as though it were not.
            return Naming(new MutateResult(false, cancel.After($"The new code is in the IDE but was not written: {ToolFailures.WithoutProfile(ex.Message)}" + writeAttempt.FailureNote)), target);
        }
    }

    // One of the language's own that the designer lacks isn't a misspelling, and a caller told "not found" tries others (#8567).
    private static string NoSuchProperty(ComponentInstance control, string property)
    {
        if (control.BaseClass is ILanguageProperties language && language.HasLanguageProperty(property))
            return $"'{property}' is a property of {control.VBTypeName}, but the designer can't set it: HexIDE doesn't offer it there yet, or "
                + "only a running program has it. Nothing was changed. Try setting it in code that runs as the form loads.";
        var near = NearestName.Of(property, control.BaseClass.Properties.Select(known => known.Name.Trim('(', ')')));
        return $"Property '{property}' not found on {control.VBTypeName}" + (near is null ? "" : $". Did you mean '{near}'?");
    }

    private static bool IsWorkingCopy(ProjectDefinition project, string? path)
    {
        if (path is null || project.WorkingDirectory is not { } scratch)
            return false;
        var relative = Path.GetRelativePath(scratch, path);
        return !Path.IsPathRooted(relative) && relative != ".."
            && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static string WriteLocationNote(ProjectDefinition project, string? path) =>
        IsWorkingCopy(project, path)
            ? $"Wrote the working copy to {path}. It still has unsaved changes; Save Project asks where to put this document and, if needed, the project file."
            : $"Wrote the file to {path}.";

    /// <summary>What set_file_content wrote, and whether get_diagnostics will see it. (#670)</summary>
    /// <remarks>
    /// <para>
    /// The range is the one set_breakpoints accepts and its refusals state, counted from the top of the file
    /// with the header included, so a caller can take it straight there. MarkLineRules counts it the same way.
    /// </para>
    /// <para>
    /// Read AFTER the save, and the order matters. A form's save re-renders its designer block and adopts the
    /// result as the header, which can change height for a file VB6 wrote. A range taken before the save would
    /// disagree with the next get_file_content in exactly the case a caller cannot predict. The path is read afterwards for the same reason: a first save through an armed
    /// file dialog is where a document gets one.
    /// </para>
    /// </remarks>
    private string WrittenNote(DocumentIdentity document)
    {
        var editor = CodeEditorOf(document);
        var lines = HexIDE.IDE.DocumentContent.TextOf(document, editor).LineCount;
        return WriteLocationNote(document.Project, document.AbsolutePath) + $" Its lines are numbered 1..{lines}, from the top of "
               + "the file with the header included, as get_file_content returns it. "
               + (editor is not null
                   ? "Its editor shows the new text; get_diagnostics has diagnostics for it once the server has "
                     + "analysed the change."
                   : "It is not open in a code editor: open_file it, then get_diagnostics. "
                     + "Any diagnostics listed for it may describe its text before this write.");
    }

    /// <summary>
    /// Runs a save that shows no dialog, and hands back an encoding refusal as a value. A dialog would hold
    /// the reply until a person dismissed it, and the refusal's message, which names the document, the code
    /// page and the character, is the reply.
    /// </summary>
    /// <remarks>
    /// Caught on the UI thread rather than after the hop back: the refusal derives from
    /// <see cref="OperationCanceledException"/>, and an exception of that kind need not leave
    /// <c>Dispatcher.InvokeAsync</c> as itself.
    /// </remarks>
    private static Task<(bool Written, OperationCanceledException? Refused)> SaveQuietlyAsync(Func<Task<bool>> save) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                return (await save(), (OperationCanceledException?)null);
            }
            catch (OperationCanceledException refusal) when (refusal is SourceEncodingRefusal
                or HexIDE.Projects.OuterLineResizeRefusal or HexIDE.Projects.QuotedTextRefusal)
            {
                return (false, refusal);
            }
        });

    private static readonly HashSet<string> KnownFileTypes = ["form", "module", "classmodule", "usercontrol", "propertypage"];

    [McpServerTool(Name = "add_file")]
    [Description("Adds a new form or module to the startup project, or to the loaded project `project` names (without regard to case), with 'project' and 'document' naming what was added. Nothing is written to disk, as in VB6: the new document has no file, and 'path' is null, until the project is saved. Save Project then asks where to put each new form and module, and the project file if it has none, in that order (forms, then modules, then the project file); a caller answers each picker with answer_next_file_dialog, armed beforehand. type must be 'Form', 'Module', 'ClassModule', 'UserControl', or 'PropertyPage'. name must be a VB6 name (a letter, then letters, digits and underscores) not already used by a form, module or class in the project; anything else is refused, as is a name the new file's code page, or the project file's, cannot hold.")]
    public async Task<AddFileResult> AddFileAsync(string name, string type, string? project = null, CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            // The startup project unless the caller names another, which with a group open is the only way to add
            // to the rest of it. The reply names the project either way, so where the file went is never a guess.
            var loaded = ctx.ProjectManager.LoadedProjects;
            var into = project is null
                ? ctx.ProjectManager.StartupProject
                : loaded.FirstOrDefault(p => string.Equals(p.Name, project, StringComparison.OrdinalIgnoreCase));
            if (into is null)
                return new AddFileResult(false, null, loaded.Count == 0
                    ? "No project loaded"
                    : project is not null
                        ? $"No loaded project named '{project}'. Loaded: {string.Join(", ", loaded.Select(p => p.Name))}"
                        : $"No startup project is set. Pass `project` to say which to add to: {string.Join(", ", loaded.Select(p => p.Name))}");

            if (!KnownFileTypes.Contains(type.ToLowerInvariant()))
                return new AddFileResult(false, null, $"Unknown type '{type}' — must be 'Form', 'Module', 'ClassModule', 'UserControl', or 'PropertyPage'");

            // The rules every other way of naming a document already applies. This tool was the one route to a
            // document VB6 cannot load, such as "My Module" (#596).
            if (!ProjectNaming.IsValidName(name))
                return new AddFileResult(false, null,
                    $"'{name}' is not a valid name. A name starts with a letter and continues with letters, digits and underscores. Nothing was added.");
            if (ProjectNaming.IsNameTaken(into, name))
                return new AddFileResult(false, null,
                    $"'{name}' is already the name of a form, module or class in {into.Name}. VB6 gives them one namespace, so two cannot share a name. Nothing was added.");

            // A null path reads as "something went wrong" unless the reply says it is the expected state: a new
            // document has no file until the project is saved, as in VB6 (#500), and the save asks where.
            string Note(DocumentIdentity added) =>
                $"{added.Name} has no file yet, as in VB6: Save Project writes it, asking where with a file dialog "
                + "(answer it with answer_next_file_dialog, armed first), and the project file lists it from then.";

            try
            {
                var added = type.ToLowerInvariant() switch
                {
                    "form" => DocumentIdentity.For(await ctx.ProjectService.AddNewForm(into, name, interactive: false)),
                    "module" => DocumentIdentity.For(await ctx.ProjectService.AddNewModule(into, name, ModuleKind.StandardModule, interactive: false)),
                    "classmodule" => DocumentIdentity.For(await ctx.ProjectService.AddNewModule(into, name, ModuleKind.ClassModule, interactive: false)),
                    "usercontrol" => DocumentIdentity.For(await ctx.ProjectService.AddNewUserControl(into, name, interactive: false)),
                    "propertypage" => DocumentIdentity.For(await ctx.ProjectService.AddNewPropertyPage(into, name, interactive: false)),
                    _ => throw new System.Diagnostics.UnreachableException(),
                };
                return new AddFileResult(true, added.AbsolutePath, null, Note(added), added.Project.Name, added.Name);
            }
            // Caught here, on the UI thread, for the reason SaveQuietlyAsync gives.
            catch (SourceEncodingRefusal refusal)
            {
                return new AddFileResult(false, null, $"'{name}' was not added: {refusal.Message}");
            }
            catch (Exception ex)
            {
                return new AddFileResult(false, null, ToolFailures.WithoutProfile(ex.Message));
            }
        });
    }

    [McpServerTool(Name = "get_form_controls")]
    [Description("Returns all controls on a form or UserControl with their key design-time properties (name, type, position, size, caption, text, visible, enabled, and a control array element's index, which name(index) takes); with 'controlName', that one control with every property it has, in the text set_control_property takes where it takes one. Position and size in that summary are in PIXELS, left/top relative to the control's container; a .frm stores twips, 15 to a pixel. The 'properties' rows give Left, Top, Width and Height as the Properties window does instead, in twips or the container's ScaleMode, each naming its unit. Searches every loaded project, without regard to case; pass `project` when a group holds two documents of one name, and without it an ambiguous name is refused and the reply lists them. The reply's 'project' and 'document' name the form, as the IDE spells them; visible, enabled, caption and text are left out where the control's class has no such property. Carried controls appear with carried: true, their name, block type, position and size, and a note: HexIDE draws but does not model them, so they cannot be moved, sized or set. controlName also finds these rows, with the same note and no properties. Within each container, rows are in z-order, bottom first; zOrder is 0 at the bottom. A container's rows come right after its own row. Compare zOrder only for rows with the same container (absent means the form). The form itself and menus omit zOrder. An open designer supplies live draw order; otherwise the model supplies it. SSTab children give tab (0 to Tabs - 1); zOrder spans the whole SSTab. Off-page children are shifted left by 75,000 twips (5,000 summary pixels). With controlName an SSTab gives its selected Tab and Tabs count; set_control_property with Tab switches pages.")]
    public async Task<FormControlsResult> GetFormControlsAsync(
        string formName,
        string? project = null,
        [Description("One control's name, or the form's own, without regard to case; a control array's element as "
                     + "name(index). The reply then lists that control alone, with 'properties' holding every property "
                     + "the Properties window shows for it, by the name there, with its value as text: an enum as "
                     + "\"1 - Opaque\", a colour as its literal, a number with '.', a font as \"Tahoma, 9.75 pt, bold\"; a "
                     + "picture as a summary. Left, Top, Width and Height are as VB6's Properties window shows them, "
                     + "not the summary's pixels: in the container's ScaleMode, twips on a form unless it says otherwise, "
                     + "twips inside a Frame, and a form's own Width and Height with its frame; the row's 'note' names the "
                     + "unit. 'settable' says whether set_control_property takes that text back; a "
                     + "picture is loaded with its row's ... button in the Properties window (arm answer_next_file_dialog first), and '(None)' clears one. Properties the file holds that the IDE does not model "
                     + "are read-only rows with the file's text. If the IDE couldn't read a property from the form's companion file, "
                     + "its read-only row gives the file's text when carried, or the Properties window's '(binary)' text, with a note explaining why. "
                     + "A control array named without an index is its first element, and the reply's 'note' says so.")]
        string? controlName = null,
        CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var named = FindDesigner(formName, project);
            if (named is not { Form: { } form, Document: { } document })
                return new FormControlsResult(named.Error, []);

            // When the form is open in the designer, read live VM state (FormDefinition.Components
            // is only synced on save via ApplyAllUnsavedChangesEvent and won't reflect unsaved additions).
            var designerVm = ctx.DocumentDockService.OpenDocuments
                .OfType<HexIDE.VisualDesigner.FormEditViewModel>()
                .FirstOrDefault(d => d.FormDefinition == form);
            var components = designerVm is not null
                ? designerVm.AllComponents.Select(v => v.Instance).ToList()
                : form.Components.ToList();
            const string carriedNote = "HexIDE draws this carried control but does not model it; it cannot be moved, sized or set.";
            ControlInfo Info(ComponentInstance c)
            {
                var name    = c.GetPropertyOrDefault(VBProperties.NameProperty) ?? "";
                var isLine = c.BaseClass.PinnedRole() == ComponentRole.Line;
                var (left, top, width, height) = isLine ? (0d, 0d, 0d, 0d) : (
                    c.GetPropertyOrDefault(VBProperties.LeftProperty), c.GetPropertyOrDefault(VBProperties.TopProperty),
                    c.GetPropertyOrDefault(VBProperties.WidthProperty), c.GetPropertyOrDefault(VBProperties.HeightProperty));
                bool? visible = c.BaseClass.PropertiesByName.ContainsKey("Visible")
                    ? c.GetPropertyOrDefault(VBProperties.VisibleProperty) : null;
                bool? enabled = c.BaseClass.PropertiesByName.ContainsKey("Enabled")
                    ? c.GetPropertyOrDefault(VBProperties.EnabledProperty) : null;

                string? caption = c.BaseClass.PropertiesByName.ContainsKey("Caption")
                    ? c.GetPropertyOrDefault(VBProperties.CaptionProperty) : null;
                string? text = c.BaseClass.PropertiesByName.ContainsKey("Text")
                    ? c.GetPropertyOrDefault(VBProperties.TextProperty) : null;

                var typeName = c.BaseClass.PinnedRole() == ComponentRole.Form
                    ? form.RootVBTypeName
                    : c.VBTypeName;

                var container = c.Container is { } parent && parent.BaseClass.PinnedRole() != ComponentRole.Form
                    ? parent.GetPropertyOrDefault(VBProperties.NameProperty)
                    : null;

                return new ControlInfo(
                    name,
                    typeName,
                    left, top, width, height,
                    visible, enabled,
                    caption, text,
                    container,
                    PropertyText.ArrayIndexOf(c),
                    Note: isLine ? "A Line has no Left, Top, Width or Height, so these read 0. "
                        + "Its position is X1, Y1, X2 and Y2. Pass controlName to get_form_controls to read them." : null,
                    Tab: c.Container is { } paged ? DesignerClassCalls.PageOf(paged, PropertyText.AddressedName(c)) : null);
            }

            var root = components.Single(c => c.BaseClass.PinnedRole() == ComponentRole.Form);
            ComponentInstance Parent(ComponentInstance c) => c.Container ?? root;
            var summaries = components.ToDictionary(c => c, Info);
            var rows = new List<ControlInfo> { summaries[root] };
            var carried = new List<ControlInfo>();
            var visited = new HashSet<ComponentInstance> { root };
            void ListChildren(ComponentInstance parent)
            {
                var children = components.Where(c => c != root && c.BaseClass.PinnedRole() != ComponentRole.Menu
                    && ReferenceEquals(Parent(c), parent)).ToList();
                var blocks = parent.PreservedChildSubtrees;
                var written = (parent == root
                    ? HexIDE.IDE.ProjectFormats.Of(form.Owner).RootChildren(components, root)
                    : parent.ContainedControls).ToList();
                var before = CarriedOrder.ChildrenBefore(written.Count, blocks);
                var siblings = new List<(ComponentInstance? Instance, ControlInfo Row, int Order)>();
                for (var i = 0; i < children.Count; i++)
                {
                    var child = children[i];
                    // File order is top first; live Components and DrawIndex are bottom first.
                    var fileIndex = written.IndexOf(child);
                    var drawn = designerVm?.Components.FirstOrDefault(c => ReferenceEquals(c.Instance, child));
                    var order = designerVm is null ? -(fileIndex + before.Count(n => n <= fileIndex))
                        : drawn?.DrawIndex ?? int.MaxValue;
                    var row = summaries[child];
                    if (designerVm is not null && drawn is null)
                    {
                        const string undrawnNote = "The designer does not draw this component.";
                        row = row with { Note = row.Note is null ? undrawnNote : row.Note + " " + undrawnNote };
                    }
                    siblings.Add((child, row, order));
                }
                var boxes = designerVm?.UnmodelledControls
                    .Where(c => ReferenceEquals(c.Container?.Instance ?? root, parent)).ToList();
                var boxIndex = 0;
                for (var i = 0; i < blocks.Count; i++)
                {
                    if (HexIDE.Runtime.Serialization.UnmodelledControl.Read(blocks[i].Text) is not { } control)
                        continue;
                    var twipsPerPixel = HexIDE.Runtime.BuiltinTypes.VBScaleModeExtensions.PixelToTwips;
                    var row = new ControlInfo(control.Name, control.TypeName,
                        control.Left / twipsPerPixel, control.Top / twipsPerPixel,
                        control.Width / twipsPerPixel, control.Height / twipsPerPixel,
                        null, null, null, null,
                        parent == root ? null : parent.GetPropertyOrDefault(VBProperties.NameProperty),
                        Carried: true, Note: carriedNote,
                        Tab: DesignerClassCalls.PageOf(parent, control.Name));
                    var order = boxes is null ? -(before[i] + i) : boxes[boxIndex++].DrawIndex;
                    siblings.Add((null, row, order));
                }
                var zOrder = 0;
                foreach (var sibling in siblings.OrderBy(c => c.Order))
                {
                    var row = sibling.Row with { ZOrder = zOrder++ };
                    rows.Add(row);
                    if (sibling.Instance is { } child)
                    {
                        summaries[child] = row;
                        if (visited.Add(child))
                            ListChildren(child);
                    }
                    else
                        carried.Add(row);
                }
            }
            ListChildren(root);
            // Menus are not drawn; the Menu Editor's tree owns their live order.
            void ListMenu(ComponentInstance menu)
            {
                if (!visited.Add(menu))
                    return;
                if (summaries.TryGetValue(menu, out var row))
                    rows.Add(row);
                if (menu.GetPropertyOrDefault(HexIDE.VisualDesigner.MenuPropertyNames.SubItemsProperty) is { } items)
                    foreach (var item in items)
                        ListMenu(item);
            }
            if (designerVm is not null)
                foreach (var menu in designerVm.TopLevelMenu)
                    ListMenu(menu.Instance);
            // Retain any unplaced model entries rather than silently lose them.
            rows.AddRange(components.Where(c => !visited.Contains(c)).Select(c => summaries[c]));

            // One control, with every row the Properties window shows for it (#923): set_control_property sent
            // callers here for a control's properties, and only eight were listed.
            if (controlName is not null)
            {
                // Keep a bare control-array name's existing first-element lookup independent of draw order.
                var matches = PropertyText.Named(components, controlName);
                if (matches.Count == 0)
                {
                    var carriedControl = carried.FirstOrDefault(c => c.Name.Equals(controlName, StringComparison.OrdinalIgnoreCase));
                    if (carriedControl is not null)
                        return new FormControlsResult(null, [carriedControl], document.Project.Name, document.Name,
                            Note: carriedNote);
                    return new FormControlsResult(
                        $"No control named '{controlName}' on {document.Display}; its controls are "
                        + string.Join(", ", components.Select(c => c.GetPropertyOrDefault(VBProperties.NameProperty))
                            .Concat(carried.Select(c => c.Name)).Distinct(StringComparer.OrdinalIgnoreCase)),
                        [], document.Project.Name, document.Name);
                }
                var control = matches[0];
                // A control array's elements share the name; say so rather than answer for one of them silently.
                var note = matches.Count == 1 ? null
                    : $"'{controlName}' names a control array of {matches.Count}; this is its first, Index "
                      + $"{PropertyText.ArrayIndexOf(control)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"}. "
                      + $"Name one as {controlName}(n) for another.";
                // A position's row is in the unit the Properties window shows, from the positions service (#5758), or the
                // model's pixels with no unit where it can't say. The row keeps the number, not the window's spelling of it
                // (#6414), since VB6 wasn't measured here.
                var properties = PropertyText.Rows(control, (property, pixels) => DesignerClassCalls.IsPosition(property)
                    && DesignerClassCalls.ShownPosition(form, control, property, pixels) is { } shown
                    ? (shown.Value, shown.Unit)
                    : null);
                var unreadable = UnreadablePropertyNames(document, control);
                // A container with pages shows the page the designer shows, and how many there are (#5742). A page row
                // the format couldn't read keeps the file's row, marked below.
                if (DesignerClassCalls.ShownPage(control) is { } shownPage && DesignerClassCalls.PageCount(control) is { } pageCount)
                {
                    PropertyRow[] pageRows =
                    [
                        new("Tab", PropertyText.Display(shownPage), true,
                            "Selected designer page; set_control_property switches it without an undo entry."),
                        new("Tabs", PropertyText.Display(pageCount), false, "Saved page count."),
                    ];
                    properties = [.. properties.Where(p => p.Name is not ("Tab" or "Tabs") || unreadable.Contains(p.Name)),
                        .. pageRows.Where(p => !unreadable.Contains(p.Name))];
                    properties = [.. properties.OrderBy(p => p.Name)];
                }
                if (unreadable.Count != 0)
                {
                    var binary = ctx.Localization.GetString("Str.Tool.Properties.Binary");
                    for (var i = 0; i < properties.Length; i++)
                    {
                        var row = properties[i];
                        if (!unreadable.Contains(row.Name))
                            continue;
                        var carriedText = !row.Settable && control.UnknownRawProperties.Any(raw =>
                            raw.Name.Equals(row.Name, StringComparison.OrdinalIgnoreCase));
                        properties[i] = row with
                        {
                            Value = carriedText ? row.Value : binary, Settable = false,
                            Note = UnreadableNoteFor(control, row.Name, binary),
                        };
                    }
                    // A name no row shows, as on an MDI form, whose designer isn't implemented, gets a row of its own, so
                    // the whole-form note's pointer to it holds.
                    var unlisted = unreadable.Where(name => !properties.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                        .Select(name => new PropertyRow(name, binary, false, UnreadableNoteFor(control, name, binary))).ToArray();
                    if (unlisted.Length != 0)
                        properties = [.. properties.Concat(unlisted).OrderBy(p => p.Name)];
                }
                return new FormControlsResult(null, [summaries.TryGetValue(control, out var summary) ? summary : Info(control)], document.Project.Name, document.Name,
                    properties, note);
            }
            var result = new FormControlsResult(null, rows.ToArray(), document.Project.Name, document.Name);
            var affected = components.SelectMany(control => UnreadablePropertyNames(document, control)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .Select(name => $"{PropertyText.AddressedName(control)}.{name}")).ToArray();
            if (affected.Length == 0)
                return result;

            var companionNote = $"{HexIDE.IDE.Distribution.DisplayName} couldn't read these properties from the form's companion file: "
                + $"{string.Join(", ", affected)}. Any corresponding caption or text in this summary is the model's value. "
                + "Pass controlName for the property's read-only row.";
            return result with { Note = result.Note is null ? companionNote : result.Note + " " + companionNote };
        });
    }

    private static HashSet<string> UnreadablePropertyNames(DocumentIdentity document, ComponentInstance control) =>
        ((document.Project.FormFormat ?? ProjectFormats.Find(document.Project)) as IUnreadableDesignerProperties)?
            .UnreadableProperties(control).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];

    private static string UnreadablePropertyNote(string binary) =>
        $"{HexIDE.IDE.Distribution.DisplayName} couldn't read this property from the form's companion file, "
        + $"so the Properties window shows {binary} and it can't be set here.";

    // The Properties window lists only what the control's class shows there; an MDI form's designer isn't implemented.
    private static string UnreadableNoteFor(ComponentInstance control, string name, string binary) =>
        PropertyText.InWindowOrder(control.BaseClass).Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ? UnreadablePropertyNote(binary)
            : $"{HexIDE.IDE.Distribution.DisplayName} couldn't read this property from the form's companion file, "
              + "and the Properties window doesn't list it, so it can't be set here.";

    [McpServerTool(Name = "set_control_property")]
    [Description("Refused during an in-box run; use stop_project first. Sets a form or UserControl control property and saves it. SSTab Tab selects a page (0 to Tabs - 1) without undo; a page naming an unmodelled control is refused unchanged. Searches loaded projects without regard to case; pass `project` for duplicate document names, otherwise ambiguity is refused and the reply lists them. 'value' uses Properties window notation; its description lists the forms. get_form_controls lists controls and, with 'controlName', each property and value. Properties match without regard to case, ignoring parentheses: 'Name' reaches '(Name)'. Names must be valid VB6 names, unique by name and Index; a form's must also be free among the project's forms and modules. An unindexed control joins an array of its type at highest Index + 1 without asking. Creating an array from two unindexed controls of one type is refused: set the holder's Index to 0 first, then rename the other. Refused renames change nothing. The save writes the whole file, including earlier unsaved text. If its code page cannot hold a character, the value changes in the IDE but nothing is written and no dialog appears; the reply names the document, code page, character and line. A project started with --newproject has a form working copy in the temp folder, written without a picker. Pathless writes need a folder and answer_next_file_dialog; the refusal gives the save route. The reply's note gives the stored value; project and document name the form as the IDE spells them. Refuses writes outside the project's folder or through links, including armed destinations. Before replacing source or companion bytes, preserves a recovery file; the reply names it and how to restore it. Refuses properties the IDE could not read from the form's companion file.")]
    public async Task<MutateResult> SetControlPropertyAsync(
        string formName,
        [Description("The control: its name, or for an element of a control array name(index), such as lblTitle(1), "
                     + "with the 'index' get_form_controls lists for it. A bare array name with several elements is refused, naming the indexes, "
                     + "since the save would write to a guess.")]
        string controlName, string property,
        [Description("The value as the Properties window shows it: text, a number with '.' for decimals, True or False, "
                     + "a colour literal such as &H00C0FFC0&, or an enum by number, by name, or as '1 - Opaque'. A Font "
                     + "as get_form_controls shows it, such as 'Tahoma, 9.75 pt, bold, charset 0': a part not given is "
                     + "kept, but style words given are the whole style ('regular' clears it), and a new face without a "
                     + "charset takes the one VB6 gives it, 2 for Wingdings, Webdings, Symbol and Marlett, 255 for "
                     + "Terminal, Modern, Roman and Script, otherwise 0. A face whose name ends in a number or a style "
                     + "word, such as 'Wingdings 2', is a face when the control has it or it is installed here. A refused "
                     + "value's reply says why where it can, and lists what that property takes. Left, Top, Width and "
                     + "Height are in the unit the Properties window shows them in, which get_form_controls' row for "
                     + "each names: twips, or the container's ScaleMode. Not the pixels of get_form_controls' summary "
                     + "or of move_control. '(None)' clears a picture. Index takes an integer from 0 to 32767 to create "
                     + "or move an array element; empty clears its only element. Duplicate indexes and clearing with "
                     + "same-name siblings are refused.")]
        string value, string? project = null,
        CancellationToken ct = default)
    {
        if (ProjectWriteSafety.NameRefusal(formName) is { } nameRefusal)
            return new MutateResult(false, nameRefusal);
        // What the property holds after the set, which is not always what was sent: "0 - Transparent" stores 0. (#655)
        using var writeAttempt = new ProjectWriteSafety.WriteAttempt();
        string recoveryNote = "";
        string? stored = null;
        DocumentIdentity? target = null;
        var (form, ownerModule, error) = await Dispatcher.UIThread.InvokeAsync<(FormDefinition?, ModuleDefinition?, string?)>(() =>
        {
            if (DesignerRunRefusal() is { } runRefusal) return (null, null, runRefusal);
            // In every loaded project, as every other tool that takes a document's name looks (#273). This one
            // looked in the startup project only, so a form in a group's other project was "not found", and the
            // replies quoted the caller's spelling of the form rather than the form's.
            var named = FindDesigner(formName, project);
            if (named is not { Form: { } form, Document: { } document })
                return (null, null, named.Error);
            target = document;

            // A UserControl's or PropertyPage's identity is its module, which holds the file the save writes.
            var ownerModule = document.Module;

            // When the form is open in the designer, use live VM state (form.Components is only
            // synced on save and won't reflect unsaved additions from add_control).
            var designerVm = ctx.DocumentDockService.OpenDocuments
                .OfType<HexIDE.VisualDesigner.FormEditViewModel>()
                .FirstOrDefault(d => d.FormDefinition == form);
            var components = designerVm is not null
                ? (IEnumerable<ComponentInstance>)designerVm.AllComponents.Select(v => v.Instance).ToList()
                : form.Components;

            // An element as name(index), as get_form_controls takes it. A bare array name wrote to its first element,
            // saved, and replied as if the caller's element was set, so it is refused, naming the indexes (#1252).
            var control = PropertyText.NamedOne(components, controlName, out var ambiguous);
            if (ambiguous is not null)
                return (null, null, $"Nothing was changed: {ambiguous}"
                    + (string.Equals(property.Trim('(', ')'), "Name", StringComparison.OrdinalIgnoreCase)
                        ? ". Renaming an element keeps its Index. Address it as name(index); it can rejoin an array where its Index is free"
                        : ""));
            if (control is null)
                return (null, null, $"No control named '{controlName}' on {document.Display}");

            // A property the format couldn't read from the companion file is refused before anything that writes, the
            // page switch included, and whether or not the class lists it.
            if (UnreadablePropertyNames(document, control).FirstOrDefault(name => string.Equals(name.Trim('(', ')'),
                    property.Trim('(', ')'), StringComparison.OrdinalIgnoreCase)) is { } unreadableName)
            {
                var listed = PropertyText.InWindowOrder(control.BaseClass)
                    .FirstOrDefault(p => p.Name.Equals(unreadableName, StringComparison.OrdinalIgnoreCase));
                return (null, null, $"Cannot set '{PropertyText.AddressedName(control)}.{listed?.Name ?? unreadableName}'. "
                    + UnreadableNoteFor(control, unreadableName, ctx.Localization.GetString("Str.Tool.Properties.Binary"))
                    + " Nothing was changed.");
            }

            // A container with pages switches the page the designer shows (#5742). Its class is asked first whether it
            // can, and a class that can't answer is refused rather than switched without its check.
            if (DesignerClassCalls.HasPages(control.BaseClass)
                && property.Equals("Tab", StringComparison.OrdinalIgnoreCase))
            {
                if (!DesignerClassCalls.PageSwitchRefusal(control, out var pageRefusal))
                    return (null, null, $"{PropertyText.AddressedName(control)}'s class failed checking whether its page "
                        + "can be switched, so it isn't switched here. Nothing was changed.");
                // The class's own words, quoted and attributed, so a reply never passes them off as the IDE's (#5747 review).
                if (pageRefusal is not null)
                    return (null, null, $"{PropertyText.AddressedName(control)}'s class refuses to switch its page. "
                        + $"Nothing was changed. It says: \"{DesignerClassCalls.Quotable(pageRefusal)}\"");
                if (DesignerClassCalls.PageCount(control) is not { } pageCount)
                    return (null, null, $"{PropertyText.AddressedName(control)}'s class failed giving its page count, so "
                        + "its page isn't switched here. Nothing was changed.");
                var last = pageCount - 1;
                if (!int.TryParse(value, System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out var page) || page < 0 || page > last)
                    return (null, null, $"Tab takes a whole-number page index from 0 to {last}. Nothing was changed.");
                if (HexIDE.IDE.ScriptedFileDialogs.WouldShowPicker(document.AbsolutePath))
                    return (null, null, $"{document.Display} {ProjectWriteSafety.PickerRefusal(document)}");
                if (ProjectWriteSafety.Prepare(document, out recoveryNote, writeAttempt) is { } tabSafetyRefusal)
                    return (null, null, tabSafetyRefusal);
                if (!DesignerClassCalls.ShowPage(control, page,
                        components.Where(c => ReferenceEquals(c.Container, control)).ToList()))
                    return (null, null, $"{PropertyText.AddressedName(control)}'s class failed switching its page, so "
                        + "the form wasn't saved. The IDE's log has the reason.");
                if (designerVm is not null)
                    designerVm.CommitLayout();
                else
                {
                    form.NotifyRootPropertiesChanged();
                    ctx.EventBus.Publish(new HexIDE.Events.FormLayoutChangedEvent(form));
                }
                stored = $"{PropertyText.AddressedName(control)}.Tab is now {page}.";
                return (form, ownerModule, null);
            }

            // As the Properties window shows them, case and the parentheses of '(Name)' aside: a caller writes
            // 'Name', and was told the property did not exist. (#494)
            var propClass = control.BaseClass.PropertiesByName.GetValueOrDefault(property)
                ?? PropertyText.InWindowOrder(control.BaseClass).FirstOrDefault(p => string.Equals(
                       p.Name.Trim('(', ')'), property.Trim('(', ')'), StringComparison.OrdinalIgnoreCase));
            if (propClass is null)
                return (null, null, NoSuchProperty(control, property));

            if (propClass == VBProperties.DesignIndexProperty)
            {
                if (HexIDE.VisualDesigner.ControlArrayIndex.RefusalFor(control, value, components) is { } indexRefusal)
                    return (null, null, indexRefusal.English);
            }

            // Any spelling the Properties window shows for a value; colours and enums were refused outright. (#641)
            // With the value it holds, so a font given in part keeps the rest (#952).
            // A face named here is a face, whatever its name ends in: Wingdings 2 read as Wingdings at size 2 (#1311).
            if (!PropertyText.TryParse(propClass, value, out var parsed, out var why, control.GetBoxedPropertyOrDefault(propClass),
                    RunningProgram.Current.CanNameFont))
                return (null, null, $"Cannot set '{propClass.Name}' to '{value}': {(why is null ? "it" : why + ". It")} "
                                    + $"takes {PropertyText.Accepted(propClass)}");

            if (DesignerSizeValidation.Refuses(propClass, parsed))
                return (null, null, NegativeDesignerSizeRefusal(control));

            double? positionBound = null;
            // A position is in the units its row shows: its container's ScaleMode, and a form's own size with its frame, in
            // twips (#1636). The model holds pixels, and the positions service converts (#5758).
            if (DesignerClassCalls.IsPosition(propClass) && parsed is double shownPosition)
            {
                var (pixels, positionRefusal, clampedTo) = DesignerClassCalls.BoundedPositionPixels(
                    form, control, propClass, shownPosition, PrimaryScreen);
                if (pixels is not { } positionPixels)
                {
                    var reason = positionRefusal switch
                    {
                        DesignerClassCalls.PositionRefusal.Overflow =>
                            "Overflow, as VB6's Properties window refuses it. Nothing was changed.",
                        DesignerClassCalls.PositionRefusal.InvalidValue =>
                            "Invalid property value, as VB6's Properties window refuses it. Nothing was changed.",
                        DesignerClassCalls.PositionRefusal.ConversionFailed =>
                            "its units couldn't be worked out, so nothing was changed. If the designer's scale rules failed, "
                            + "the IDE's log has the reason.",
                        _ => "no position can hold it. Nothing was changed.",
                    };
                    return (null, null, $"Cannot set '{propClass.Name}' to '{value}': {reason}");
                }
                parsed = positionPixels;
                positionBound = clampedTo;
            }

            // Refused BEFORE the property is set, for the same reason as set_file_content. (#538)
            if (HexIDE.IDE.ScriptedFileDialogs.WouldShowPicker(ownerModule is not null ? ownerModule.AbsolutePath : form.AbsolutePath))
                return (null, null,
                    $"{(ownerModule is not null ? "UserControl" : "Form")} '{document.Name}' {ProjectWriteSafety.PickerRefusal(document)}");

            var before = control.GetBoxedPropertyOrDefault(propClass);
            var held = control.GetBoxedPropertyOrUnset(propClass);
            // A renamed element leaves its array, keeping its Index, so the reply says so and how it joins back (#1276).
            var leaves = propClass == VBProperties.NameProperty && PropertyText.ArrayIndexOf(control) is { } leaving
                ? (Index: leaving, Others: PropertyText.Named(components, (string)before!).Count - 1)
                : ((int Index, int Others)?)null;

            if (propClass == VBProperties.NameProperty
                && HexIDE.VisualDesigner.ComponentNaming.ArrayCreationHolder(control, parsed as string, components) is { } holder)
                return (null, null, $"'{controlName}' was not renamed: creating a control array needs confirmation in the Properties window. "
                    + $"With set_control_property, set '{holder.GetPropertyOrDefault(VBProperties.NameProperty)}' Index to 0 first, then rename '{controlName}' to '{parsed}'; it joins with Index 1.");

            // A rename passes the Properties window's rules on every route. With the designer open its handler
            // enforces them as the value is set, and throws; without it nothing would, so they are asked here.
            if (propClass == VBProperties.NameProperty && designerVm is null
                && HexIDE.VisualDesigner.ComponentNaming.RefusalFor(control, before as string, parsed as string,
                       form.Components, form, control.BaseClass.PinnedRole() == ComponentRole.Form, ctx.Localization) is { } refusal)
                return (null, null, $"'{controlName}' was not renamed: {refusal}");
            if (ProjectWriteSafety.Prepare(document, out recoveryNote, writeAttempt) is { } safetyRefusal)
                return (null, null, safetyRefusal);
            try
            {
                if (designerVm is null && propClass == VBProperties.NameProperty && parsed is string proposed
                    && HexIDE.VisualDesigner.ComponentNaming.JoiningIndex(control, proposed, components) is { } joiningIndex)
                    control.SetUntypedProperty(VBProperties.DesignIndexProperty,
                        joiningIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
                control.SetUntypedProperty(propClass, parsed);
            }
            catch (Avalonia.Data.DataValidationException ex)
            {
                return (null, null, $"'{controlName}' was not {(propClass == VBProperties.NameProperty ? "renamed" : "changed")}: {ex.Message}");
            }

            // With what VB6's designer changes along with it, applied with a designer open or not (#1428).
            var consequences = designerVm is not null
                ? designerVm.PushSetPropertyCommand(control, propClass, held, parsed)
                : !Equals(before, parsed) || DesignerClassCalls.IsFormLeftOrTop(control, propClass)
                    ? control.BaseClass.ApplyDesignerConsequences(control, propClass)
                    : [];

            // The third path that bypasses the designer's undo stack (#273 task 3.3). With a designer open
            // the push above commits, flushes and announces; with none there is nothing to push to, so the
            // model is changed and nothing tells the code window its header may have moved -- including
            // when the property set was the form's own (Name).
            //
            // It overlaps the save below almost entirely, and is not redundant with it: the save can be
            // refused (an unfaithful form), can have nowhere to go (a UserControl with no path), or can
            // throw. In those cases this is the only thing that keeps the buffer honest.
            if (designerVm is null)
            {
                form.NotifyRootPropertiesChanged();
                ctx.EventBus.Publish(new HexIDE.Events.FormLayoutChangedEvent(form));
            }

            // Read back AFTER the announcement, so the reply quotes the value as it now stands rather than
            // as it stood a notification ago -- a rename in particular is only visible once the model has
            // raised it.
            stored = $"{PropertyText.AddressedName(control)}.{propClass.Name.Trim('(', ')')} is now "
                     + (DesignerClassCalls.IsPosition(propClass) && control.GetBoxedPropertyOrDefault(propClass) is double now
                        && DesignerClassCalls.ShownPosition(form, control, propClass, now) is { } shownNow
                         ? PropertyText.Display(shownNow.Value) + " " + shownNow.Unit
                         : PropertyText.Display(control.GetBoxedPropertyOrDefault(propClass)))
                     + (positionBound is { } bound ? $": clamped to {PropertyText.Display(bound)} pixels, the VB6 designer's bound." : ".");
            if (propClass == VBProperties.DesignIndexProperty)
                stored = PropertyText.ArrayIndexOf(control) is { } nowIndex
                    ? $"'{control.GetPropertyOrDefault(VBProperties.NameProperty)}' is now element {nowIndex} "
                      + $"of array '{control.GetPropertyOrDefault(VBProperties.NameProperty)}'; address it as {PropertyText.AddressedName(control)}."
                    : $"'{PropertyText.AddressedName(control)}' is now a plain control (Index cleared).";
            foreach (var change in consequences)
            {
                if (change.Property.Category == PropertyCategory.Internal)
                    continue;
                stored += $" Its {change.Property.Name} is now {PropertyText.Display(change.After)}, was "
                          + $"{PropertyText.Display(change.Before)}, as VB6's designer changes it with {propClass.Name.Trim('(', ')')}.";
            }
            if (leaves is { Others: > 0 } left && !string.Equals(before as string, parsed as string, StringComparison.OrdinalIgnoreCase))
                stored += $" It was {before}({left.Index}), and has left that array, whose other {left.Others} "
                          + $"element{(left.Others == 1 ? "" : "s")} keep the name. It keeps Index {left.Index}, so naming it "
                          + $"{before} again joins it back.";
            if (leaves is { } joining && PropertyText.Named(components, (string)parsed!).Count > 1
                && !string.Equals(before as string, parsed as string, StringComparison.OrdinalIgnoreCase))
                stored += $" It is now element {joining.Index} of the {parsed} array.";
            return (form, ownerModule, null);
        });

        // Named whatever came of the call, once the name found the document: read when the reply is built, so a
        // rename of the form itself reports the name it now has.
        if (error is not null)
            return Naming(new MutateResult(false, error), target);

        // Before the save: an armed cancel keeps the document without a file, as the refusal offers (#755).
        var cancel = HexIDE.IDE.ScriptedFileDialogs.WatchForCancel(ownerModule is not null ? ownerModule.AbsolutePath : form!.AbsolutePath);
        try
        {
            // Same UI-thread requirement as the other write tool, and for the same reason. (#334)
            var rewrites = new HexIDE.Projects.SaveRewriteReport();
            var (written, refused) = await SaveQuietlyAsync(() => ownerModule is not null
                ? ctx.ProjectService.SaveModule(ownerModule, false, interactive: false, rewrites: rewrites)
                : ctx.ProjectService.SaveForm(form!, false, interactive: false, rewrites: rewrites));
            writeAttempt.Written = written;
            if (refused is not null)
                return Naming(new MutateResult(false, cancel.After($"'{property}' is set in the IDE, but the file was not written. {refused.Message}")), target);
            // See the note on the other write tool: a refusal must not come back as success. (#147)
            return Naming(written
                ? new MutateResult(true, null, cancel.After(stored + " " + WriteLocationNote(target!.Project, target.AbsolutePath) + recoveryNote + rewrites.Note))
                : new MutateResult(false, cancel.After($"'{property}' is set in the IDE. HexIDE cannot reproduce this file faithfully, so it was not "
                                        + "written and the copy on disk is unchanged.")), target);
        }
        catch (OperationCanceledException) when (cancel.Cancelled || cancel.Refused)
        {
            var kept = $"'{property}' is set in the IDE. {(ownerModule is not null ? "UserControl" : "Form")} '{target!.Name}' "
                       + $"still has no file: {cancel.HowAnswered}, so nothing was written. To write it, arm "
                       + "answer_next_file_dialog with a path and set a property again.";
            return Naming(cancel.Refused ? new MutateResult(false, cancel.After(kept)) : new MutateResult(true, null, kept), target);
        }
        catch (Exception ex)
        {
            // The property is already set in the IDE by now; a bare exception message would read as though it
            // were not.
            return Naming(new MutateResult(false, cancel.After($"'{property}' is set in the IDE but was not written: {ToolFailures.WithoutProfile(ex.Message)}" + writeAttempt.FailureNote)), target);
        }
    }

    [McpServerTool(Name = "open_file")]
    [Description("Opens a form, module or carried file by name in the IDE code editor. Use get_project_info to list available names. Searches every loaded project, without regard to case; pass `project` when a group holds two documents of one name, and without it an ambiguous name is refused and the reply lists them. The reply's 'project' and 'document' name what was opened, as the IDE spells them. A carried file is also found by its filename (`Module=Notes; Notes.md` is named Notes). The editor gets keyboard focus, as opening it by hand gives it; in a split code window that is the pane last used, which is the one 'line' moves. The reply's 'area' is the document area (0 for the first, 1 for the next, in layout order). New tabs open in the area last used; an existing tab stays in its area. The reply's 'note' names the tab now active and how many are open. Pass 'line', and 'column' if wanted, to put the caret there, as the code window numbers them, so type_text and press_key act at that point with no offset to work out; the note always gives the caret's line, column and offset, even without 'line'. In the header or an Attribute line it also names the nearest editable place. Also opens archive entries by the exact paths get_project_info lists: /-separated, percent-escaped segments. Pass project as the container path, filename or stored project name. Office documents also appear as read-only containers; their VBA modules reach language servers by export extension as project members. Project-backed .twin sources are editable; other archive entries are read-only. Available twinBASIC text previews reach servers claiming their extensions under opaque archive-entry: URIs; a line needs an available text preview. Also opens a project file by filename; VB6 .vbp tabs are editable, group and add-in files read-only. project selects its owner by name or path.")]
    public async Task<MutateResult> OpenFileAsync(
        string name, string? project = null,
        [Description("Where to put the caret: a 1-based line, counted from the top of the file with its header included, "
                     + "as the code window, get_file_content and set_breakpoints count it. A line "
                     + "or column off the text is refused, and nothing is opened.")]
        int? line = null,
        [Description("The 1-based column on 'line', 1 by default, counted in characters as the status bar counts them, so a "
                     + "tab is one; one past the line's last character is its end.")]
        int? column = null,
        CancellationToken ct = default)
    {
        if (column is not null && line is null)
            return new MutateResult(false, "'column' needs 'line'; nothing was opened");
        DocumentIdentity? placedIn = null;
        RelatedDocumentDefinition? placedInCarried = null;
        ArchiveDocumentViewModel? placedInArchive = null;
        ProjectFileDocumentViewModel? placedInProjectFile = null;
        var opened = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            // Carried files are the only project members with no other route in: the Project Explorer opens
            // one on a DOUBLE-CLICK, which no interaction tool could produce when this was written, and Add
            // File goes through a native dialog. Without them here a whole editor type is undrivable, which is
            // what blocked verifying #255 against the running IDE. See docs/mcp-server-gaps.md.
            var projectFile = OpenProjectFile(name, project, line, column, out placedInProjectFile);
            if (projectFile != null) return projectFile;
            var archive = OpenArchive(name, project, line, column, out placedInArchive);
            if (archive != null) return archive;
            var archives = ctx.Archives?.Projects ?? [];
            var found = Find(name, project, carried: true);
            if (found.Document is { } document)
            {
                // Checked against the text get_file_content returns before anything opens, so a refusal changes nothing.
                if (line is { } wanted && HexIDE.Automation.CaretPlacement.Refusal(
                        HexIDE.IDE.DocumentContent.TextOf(document, CodeEditorOf(document)).Text, wanted, column ?? 1) is { } refusal)
                    return Naming(new MutateResult(false, $"Nothing was opened: in {document.Display}, {refusal}"), document);
                if (document.Form is { } form)
                    ctx.EditorService.EditCode(form);
                else
                    ctx.EditorService.EditCode(document.Module);
                if (line is { } at)
                {
                    if (CodeEditorOf(document) is not { } editor || !HexIDE.Automation.CaretPlacement.Place(editor, at, column ?? 1))
                        return Naming(new MutateResult(false,
                            $"{document.Display} was opened, but its code window could not be found to put the caret in"), document);
                }
                placedIn = document;
                return Naming(new MutateResult(true, null, TabStateNote(), Area: ctx.DocumentDockService.ActiveTab is { } tab ? ctx.DocumentDockService.AreaOf(tab) : null), document);
            }
            if (found.Carried is { } carried)
            {
                // Placed as in a code window, against the text get_file_content returns (#2403). It was refused, opening
                // nothing, which left a caller to walk the caret there a key at a time.
                if (line is { } wanted)
                {
                    var (text, missing) = CarriedTextOf(carried);
                    if (text is null)
                        return Naming(new MutateResult(false, $"Nothing was opened: {missing}"), found);
                    if (HexIDE.Automation.CaretPlacement.Refusal(text, wanted, column ?? 1) is { } refusal)
                        return Naming(new MutateResult(false, $"Nothing was opened: in {carried.Name}, {refusal}"), found);
                }
                ctx.EditorService.EditRelatedDocument(carried);
                if (line is { } at)
                {
                    if (CarriedEditorOf(carried) is not { } editor || !HexIDE.Automation.CaretPlacement.Place(editor, at, column ?? 1))
                        return Naming(new MutateResult(false,
                            $"{carried.Name} was opened, but its editor could not be found to put the caret in"), found);
                }
                placedInCarried = carried;
                return Naming(new MutateResult(true, null, TabStateNote(), Area: ctx.DocumentDockService.ActiveTab is { } tab ? ctx.DocumentDockService.AreaOf(tab) : null), found);
            }
            var inventory = ArchiveToolPaths.MissInventory(archives);
            var archiveOnly = archives.Count > 0 && (ctx.ProjectManager.LoadedProjects.Count == 0
                || (project != null && archives.Any(p => ArchiveToolPaths.ProjectMatches(p, project))
                    && !ctx.ProjectManager.LoadedProjects.Any(p => string.Equals(p.Name, project, StringComparison.OrdinalIgnoreCase))));
            return new MutateResult(false,
                (archiveOnly ? "No matching archive entry." : found.Error)
                + inventory + ProjectFileInventory() + " Use get_project_info to list available names and archive entries.");
        });

        var focused = await FocusingTheActiveTabAsync(opened);
        if ((placedIn is null && placedInCarried is null && placedInArchive is null && placedInProjectFile is null) || !focused.Success)
            return focused;
        // Read back, not echoed (#700 review): once focus and the view's first layout have run, as the view opens a fold
        // around a caret navigated into it and the editor moves one it could not show.
        var where = await Dispatcher.UIThread.InvokeAsync(
            () =>
            {
                var editor = placedIn is { } placed ? CodeEditorOf(placed)
                    : placedInArchive ?? (ISearchableDocument?)placedInProjectFile ?? (ISearchableDocument?)CarriedEditorOf(placedInCarried!);
                if (editor is null) return null;
                var at = editor.Document.GetLocation(editor.CaretOffset);
                return placedInArchive != null || placedInProjectFile != null
                    ? $"The caret is at line {at.Line}, column {at.Column}: offset {editor.CaretOffset} in the "
                        + (placedInProjectFile is { IsReadOnlyDocument: false } ? "project file's text."
                            : placedInArchive is { IsReadOnlyDocument: false } ? "source's text." : "read-only preview.")
                    : HexIDE.Automation.CaretPlacement.Where(editor, line ?? at.Line, line is null ? at.Column : column ?? 1);
            },
            DispatcherPriority.Background);
        return where is null ? focused : focused with { Note = $"{focused.Note} {where}" };
    }

    private IEnumerable<HexIDE.IDE.ProjectFileSource> ProjectFiles()
    {
        foreach (var project in ctx.ProjectManager.LoadedProjects)
            if (HexIDE.IDE.ProjectFileSource.ChosenPath(project) != null)
                yield return new HexIDE.IDE.ProjectFileSource(project);
        if (ctx.ProjectManager.CurrentGroup is { AbsolutePath: not null } group)
            yield return new HexIDE.IDE.ProjectFileSource(group);
    }

    private static string ProjectFileOwnerName(HexIDE.IDE.ProjectFileSource file) => file.Owner switch
    {
        ProjectDefinition project => project.Name,
        ProjectGroupDefinition group => group.Name,
        _ => "",
    };

    private string ProjectFileInventory()
    {
        var paths = ProjectFiles().Select(f => f.Path).ToArray();
        return paths.Length == 0 ? " No chosen project files are available."
            : " Project files: " + string.Join(", ", paths) + ".";
    }

    private MutateResult? OpenProjectFile(string name, string? project, int? line, int? column,
        out ProjectFileDocumentViewModel? opened)
    {
        opened = null;
        var matches = ProjectFiles().Where(f =>
            string.Equals(Path.GetFileName(f.Path), name, StringComparison.OrdinalIgnoreCase)
            && (project == null || new[] { ProjectFileOwnerName(f), f.Path, Path.GetFileName(f.Path) }
                .Any(p => string.Equals(p, project, StringComparison.OrdinalIgnoreCase)))).ToArray();
        if (matches.Length == 0) return null;
        if (matches.Length > 1)
            return new MutateResult(false, "Ambiguous project file; pass project as its path: "
                + string.Join(", ", matches.Select(f => f.Path)));
        var source = matches[0];
        if (line is { } wanted)
        {
            using var preview = new ProjectFileDocumentViewModel(source, null);
            if (preview.LoadError is { } error) return new MutateResult(false, "Nothing was opened: " + error);
            if (HexIDE.Automation.CaretPlacement.Refusal(preview.Document.Text, wanted, column ?? 1) is { } refusal)
                return new MutateResult(false, "Nothing was opened: " + refusal);
        }
        ctx.EditorService.EditProjectFile(source);
        var editor = ctx.DocumentDockService.OpenDocuments.OfType<ProjectFileDocumentViewModel>()
            .FirstOrDefault(vm => vm.Source.Owner == source.Owner);
        opened = editor;
        if (line is { } at && editor != null) HexIDE.Automation.CaretPlacement.Place(editor, at, column ?? 1);
        return new MutateResult(true, null, TabStateNote() + (editor is { IsReadOnlyDocument: false }
                ? " Project file opened for editing; Save applies the text to the project." : " Project file opened read-only.")
            + (editor?.LoadError is { } loadError ? " Could not read the file: " + loadError : ""),
            Project: ProjectFileOwnerName(source), Document: Path.GetFileName(source.Path),
            Area: ctx.DocumentDockService.ActiveTab is { } tab ? ctx.DocumentDockService.AreaOf(tab) : null);
    }

    private MutateResult? OpenArchive(string name, string? project, int? line, int? column,
        out ArchiveDocumentViewModel? placedInArchive)
    {
        placedInArchive = null;
        var archives = ctx.Archives?.Projects ?? [];
        var entries = archives.Where(p => ArchiveToolPaths.ProjectMatches(p, project))
            .SelectMany(p => ArchiveToolPaths.Entries(p.Root))
            .Where(e => string.Equals(ArchiveToolPaths.PathOf(e), name, StringComparison.Ordinal))
            .ToArray();
        if (entries.Length > 1)
            return new MutateResult(false, $"'{name}' names more than one document: "
                + string.Join(", ", entries.Select(e => e.Identity.ContainerPath))
                + ". Pass `project` with a container path to say which archive.");
        if (entries.Length == 1)
        {
            var entry = entries[0];
            if (line is { } wanted)
            {
                var preview = entry.ReadText();
                if (preview?.Status != ArchiveTextStatus.Available)
                    return new MutateResult(false, $"Nothing was opened: {ArchiveToolPaths.PathOf(entry)} has no text preview "
                        + $"({preview?.Status.ToString() ?? "folder"}). Omit 'line' to inspect its metadata.");
                if (CaretPlacement.Refusal(preview.Text!, wanted, column ?? 1) is { } refusal)
                    return new MutateResult(false, $"Nothing was opened: in {ArchiveToolPaths.PathOf(entry)}, {refusal}");
            }
            ctx.Archives!.OpenDocument(entry);
            placedInArchive = ctx.DocumentDockService.OpenDocuments.OfType<ArchiveDocumentViewModel>()
                .FirstOrDefault(tab => tab.Entry.Identity.Equals(entry.Identity));
            if (placedInArchive == null)
                return new MutateResult(false, $"{ArchiveToolPaths.PathOf(entry)}'s archive inspector could not be found.");
            if (line is { } at) CaretPlacement.Place(placedInArchive, at, column ?? 1);
            return new MutateResult(true, null,
                TabStateNote() + (entry.Archive is null
                    ? $" This VBA module is read-only. Language servers know it as {entry.Name}{entry.LanguageServerExtension}, the name VBA's Export File gives it. Office may run compiled p-code that differs from the stored source."
                    : entry.ReadText()?.Status is ArchiveTextStatus.Linked
                    ? " This is a linked file: the project holds only its path, not its text, and HexIDE doesn't open linked files yet. Its tab is empty and read-only, and names the path."
                    : entry.ReadText()?.Status is ArchiveTextStatus.UnknownFlags
                    ? " The project marks this entry in a way HexIDE doesn't know, so its tab is empty and read-only."
                    : (placedInArchive.IsReadOnlyDocument ? " This archive entry is read-only." : " This .twin source is editable; Save writes its container.") + " A text preview goes to the language servers that claim its extension, and a twinBASIC source only to those that also declare the language twinbasic."),
                Project: entry.Identity.ContainerPath, Document: ArchiveToolPaths.PathOf(entry),
                Area: ctx.DocumentDockService.ActiveTab is { } tab ? ctx.DocumentDockService.AreaOf(tab) : null);
        }
        return null;
    }

    [McpServerTool(Name = "view_designer")]
    [Description("Refused during an in-box run; use stop_project first. Opens a form or UserControl by name in the visual designer, bringing it to the front. Useful before take_snapshot to ensure the designer surface is visible. Use get_project_info to list available names. Searches every loaded project, without regard to case; pass `project` when a group holds two documents of one name, and without it an ambiguous name is refused and the reply lists them. The reply's 'project' and 'document' name what was opened, as the IDE spells them. The designer gets keyboard focus, as opening it by hand gives it. The reply's 'area' is the document area (0 for the first, 1 for the next, in layout order). New tabs open in the area last used; an existing tab stays in its area. The reply's 'note' names the tab now active and how many are open.")]
    public async Task<MutateResult> ViewDesignerAsync(string name, string? project = null, CancellationToken ct = default)
    {
        return await FocusingTheActiveTabAsync(await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (DesignerRunRefusal() is { } runRefusal) return new MutateResult(false, runRefusal);
            var named = FindDesigner(name, project);
            if (named.Form is not { } form)
                return new MutateResult(false, named.Error);
            ctx.EditorService.EditForm(form);
            if (form.RootVBTypeName == "VB.MDIForm")
                return Naming(new MutateResult(false, "The MDI form designer is not implemented (#5313)."), named.Document);
            return Naming(new MutateResult(true, null, TabStateNote(), Area: ctx.DocumentDockService.ActiveTab is { } tab ? ctx.DocumentDockService.AreaOf(tab) : null), named.Document);
        }));
    }

    /// <summary>
    /// Gives the active tab's editor or designer keyboard focus, as opening or clicking it by hand does, and
    /// says so in the reply's note.
    /// </summary>
    /// <remarks>
    /// Most built-in menu items are routed commands that act on the focused control, so an item belonging to
    /// a document was refused after open_file until something else had put focus there. (#678) Retried
    /// briefly because a newly opened document's view does not exist until the next layout pass. A tool tab
    /// is left alone: it has no single control a click would focus.
    /// </remarks>
    private async Task<MutateResult> FocusingTheActiveTabAsync(MutateResult activated)
    {
        if (!activated.Success) return activated;

        // Not while a dialog is open over the IDE. Someone may be typing into it, and pulling focus behind it
        // would take their keystrokes or leave it unfocused; a person could not move focus there either.
        var dialog = await Dispatcher.UIThread.InvokeAsync(OpenDialogTitle);
        if (dialog is not null)
            return activated with
            {
                Note = activated.Note + $" A dialog is open ('{dialog}'), so keyboard focus was left in it; a menu "
                       + "item that acts on this document may be refused until the dialog is closed.",
            };

        for (var attempt = 0; attempt < 10; attempt++)
        {
            var focused = await Dispatcher.UIThread.InvokeAsync(FocusActiveTab, DispatcherPriority.Background);
            if (focused is { } done)
                return done == FocusOutcome.NotAnEditor ? activated : activated with
                {
                    Note = activated.Note + (done == FocusOutcome.Focused
                        ? " Keyboard focus is in it."
                        : " Keyboard focus could not be put in it, so a menu item that acts on it may be refused "
                          + "until press_key reaches it."),
                };
            await Task.Delay(50);
        }
        return activated with
        {
            Note = activated.Note + " Keyboard focus could not be put in it, so a menu item that acts on it may be "
                   + "refused until press_key reaches it.",
        };
    }

    private enum FocusOutcome { Focused, Refused, NotAnEditor }

    /// <summary>The title of a dialog open over the IDE, or null when there is none.</summary>
    /// <remarks>
    /// A dialog is shown with an owner, which is how <see cref="HexIDE.IDE.ForegroundWindow"/> tells it apart; a
    /// running program's form has none, so it does not count here.
    /// </remarks>
    private static string? OpenDialogTitle()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime
            { MainWindow: { } main } lifetime)
            return null;
        var front = HexIDE.IDE.ForegroundWindow.Pick(main, lifetime.Windows);
        return front != main && front.Owner is not null ? front.Title ?? "untitled" : null;
    }

    /// <summary>
    /// Puts focus in the active tab's own editor or designer surface, or says why not; null when its view is
    /// not built yet.
    /// </summary>
    private FocusOutcome? FocusActiveTab()
    {
        var tab = ctx.DocumentDockService.ActiveTab;
        if (tab is not (BaseEditorWindowViewModel or HexIDE.VisualDesigner.FormEditViewModel)) return FocusOutcome.NotAnEditor;
        if ((Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
            is not { } window) return FocusOutcome.Refused;

        var own = window.GetVisualDescendants().OfType<Control>()
            .Where(c => ReferenceEquals(c.DataContext, tab) && c.IsEffectivelyVisible && c.IsEffectivelyEnabled)
            .ToList();
        // The surface a click lands on: an editor's text area, or the form itself in a designer, which is
        // what FormEditView makes focusable and what a click on the canvas focuses. A split code window has a text
        // area per pane, and the one to focus is the one navigation moved (#3618), which needn't be the first.
        var moved = own.OfType<HexIDE.Forms.Views.CodeEditorView>().FirstOrDefault()?.ActiveTextArea;
        var surface = own.FirstOrDefault(c => ReferenceEquals(c, moved))
                      ?? own.FirstOrDefault(c => c is AvaloniaEdit.Editing.TextArea)
                      ?? own.FirstOrDefault(c => c.Name == "FormContainer");
        return surface is null ? null : surface.Focus() ? FocusOutcome.Focused : FocusOutcome.Refused;
    }

    [McpServerTool(Name = "run_project")]
    [Description("Follows F5's startup choice. With an installed make-and-start choice and no named runner, it refuses and gives the menu path. Where F5 would ask which runner, it lists them and starts nothing, and 'runner' picks one for this start only. The reply names the runner. Returns an error if no project is loaded, if it is already running, if a modal dialog is open, or if no run engine runs it (the error says what can). In the IDE, it also reports a start that never becomes a run: a syntax error in the startup form or in any standard or class module (the error names the module; many inside a procedure's body instead let the run start: the note lists each such procedure, which raises its error when first called, in the error dialog, whose Debug pauses on its declaration line), no startup form, a Sub Main project with no usable or with two Sub Mains, a startup form that cannot be built, or a declaration that cannot be loaded — in those cases nothing is running, the IDE has opened a runtime-error dialog, and get_last_runtime_error returns the same text. step_into, step_over, step_out and run_to_cursor report a failed start from idle the same way. The reply's 'note' says, after up to 2 s, whether it paused, is running, or ended. For runs in the IDE, a pause names the module and the line, counted from the top of the file as the code window numbers it. The note also names any run-time error it raised, including reaching a construct HexIDE does not implement, which ends the run, and says how much Debug.Print wrote, which 'printed' holds. A failed breakpoint condition still pauses; note names the condition and evaluation error, excluded from printed. For an add-in launch, the note can also say it is still starting (its debugger hasn't answered within the 2 s), and the reply says if no session became active; get_debug_state reports its state afterwards.")]
    public Task<MutateResult> RunProjectAsync(CancellationToken ct,
        [Description("Optional name from the reply's available runners, ignoring case unless that matches two, or the id a refusal gives. Applies to this start only. Omit it or leave it blank to follow F5's choice.")] string? runner = null) =>
        Dispatcher.UIThread.InvokeAsync(() => RunProjectOnUiAsync(runner, ct));

    private async Task<MutateResult> RunProjectOnUiAsync(string? runner, CancellationToken ct)
    {
        var service = ctx.ProjectRunnerService;
        if (service.GetStartupRunners() is not { } startup)
            return new MutateResult(false, WhyNoStart("No project loaded"));
        if (DialogInTheWay() is { } inTheWay)
            return new MutateResult(false, inTheWay);

        var (project, runners, asks) = startup;
        ContributedDebugLaunch? launch;
        string? unavailableRunner = null;
        if (!string.IsNullOrWhiteSpace(runner))
        {
            // A launch's id, or a name as written; without regard to case only when neither fits. Two launches may differ only in
            // case, or share a name outright, and a first match would then start another adapter than the one named.
            var named = runners.Where(candidate => candidate.Name == runner || candidate.Launch?.Key == runner).ToArray();
            if (named.Length == 0)
                named = runners.Where(candidate => string.Equals(candidate.Name, runner, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (named.Length == 0)
                return RefuseRunner($"'{runner}' is not an offered runner for this project.");
            if (named.Length > 1)
                return new MutateResult(false, $"'{runner}' fits {named.Length} offered runners, so it doesn't say which. Pass one's id as 'runner': "
                    + string.Join("; ", named.Select(candidate => $"'{candidate.Launch?.Key ?? candidate.Name}' for {candidate.Name}"))
                    + ". Nothing was started.");
            launch = named[0].Launch;
        }
        else
        {
            if (asks)
            {
                var refusal = RefuseRunner("This project runs more than one way, and F5 would ask which.");
                // The refusal has listed the runners, so the guidance follows the same launches and doesn't list them again (#7705).
                return service.StartupWithNoEngine is { } none
                    ? refusal with { Error = $"{refusal.Error} {NoRunEngine.ExplainListed(
                        none with { Launches = [.. runners.Select(candidate => candidate.Launch).OfType<ContributedDebugLaunch>()] }, ctx.Localization)}" }
                    : refusal;
            }
            if (service.GetDefaultMakeAndStart(project) is { } makeAndStart)
            {
                if (makeAndStart.InstalledHeader is { } header)
                    return RefuseRunner(service.CanStartDefaultProject
                        ? $"F5 makes and starts '{project.Name}' with '{makeAndStart.Caption}'. "
                          + "The step tools and get_debug_state can't follow that program. "
                          + $"To make and start it, call invoke_menu_item with path '{NoRunEngine.MakeAndStartMenuPath(ctx.Localization, header)}'."
                        // Only a build in progress holds F5 back here, and then the menu path is disabled too (#7614).
                        : $"F5 makes and starts '{project.Name}' with '{makeAndStart.Caption}', but a build is already running, "
                          + "so F5 can't start it now. Wait for the build to finish, then call run_project again.");
                launch = null;
                unavailableRunner = makeAndStart.Caption;
            }
            else
            {
                (launch, var unavailableKey) = service.GetDefaultRunner(project);
                if (unavailableKey is not null)
                    unavailableRunner = ContributedDebugLaunch.TitleOf(unavailableKey);
            }
        }

        var unavailable = unavailableRunner is null ? ""
            : $" F5's chosen runner '{unavailableRunner}' was unavailable for this project.";
        if (launch is not null)
        {
            ctx.RootViewModel.RuntimeErrors.Clear();
            return await StartAndAwaitLaunchAsync(project, launch,
                runners.FirstOrDefault(candidate => candidate.Launch?.Key == launch.Key).Name ?? RunnerQuestion.NameOf(launch, ctx.Localization), unavailable, ct);
        }

        var (refused, outcome) = await StartAndAwaitStopAsync(async () =>
        {
            // The start runs in a later UI job than the choice, so the startup project may have changed in between.
            if (ctx.ProjectManager.StartupProject is { } current && !ReferenceEquals(current, project))
                return new MutateResult(false, $"The startup project changed from '{project.Name}' to '{current.Name}' "
                    + "before the start. Nothing was started; call run_project again." + unavailable);
            if (!service.CanRunStartupProject)
                return new MutateResult(false, WhyNoStart("No project loaded") + unavailable);
            // So get_last_runtime_error answers "did THIS run raise" rather than "has anything ever".
            // The sequence survives, so a caller holding an older one can still tell something happened.
            ctx.RootViewModel.RuntimeErrors.Clear();
            return await StartFailureAsync(() => service.StartWithRunner(project, null), ct) is { } failed
                ? failed.Success ? failed with { Note = failed.Note + unavailable } : failed with { Error = failed.Error + unavailable }
                : null;
        }, RunReplyWait, ct);
        if (refused is not null)
            return refused;

        var reply = WithPrinted(new MutateResult(true, null, (outcome.Stop is { } at
            ? PausedAt(at)
            : outcome.Running ? $"Running; no pause within {RunReplyWait.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} s." : "The program ran and ended.")
            + RaisedNote(outcome) + DeferredNote(service.DeferredUntilFirstCall)));
        return reply with { Note = reply.Note + " Ran in the IDE." + unavailable };

        MutateResult RefuseRunner(string reason) => new(false, reason + (runners.Count == 0 ? " This project offers no runners."
            : $" Available runners: {string.Join("; ", runners.Select(candidate => candidate.Name))}. Pass one as 'runner'.")
            + " Nothing was started.");
    }

    /// <summary>
    /// The procedures the program was started without (#7297), so a halt at one's first call isn't a surprise. At most ten,
    /// then how many more. Nothing when there are none. Any registered engine can send the list, and the program is already
    /// running, so a null entry is skipped, and each string is put on one line and cut short.
    /// </summary>
    internal static string DeferredNote(IReadOnlyList<DeferredProcedure> sent)
    {
        var deferred = sent.Where(procedure => procedure is not null).ToArray();
        if (deferred.Length == 0)
            return "";
        var listed = deferred.Take(MostDeferredListed).Select(procedure =>
            $"{Words(procedure.Location.Module)}.{Words(procedure.Member)}, line {procedure.Location.Line} ({Words(procedure.Text)})");
        var more = deferred.Length - MostDeferredListed;
        return (deferred.Length == 1 ? " 1 procedure doesn't compile, and stops the program when it's first called: "
                : $" {deferred.Length} procedures don't compile, and each stops the program when it's first called: ")
            + string.Join("; ", listed) + (more > 0 ? $"; and {more} more" : "") + ".";

        static string Words(string? text)
        {
            var line = System.Text.RegularExpressions.Regex.Replace(text ?? "", @"\s+", " ").Trim();
            return line.Length <= 120 ? line : line[..120] + "…";
        }
    }

    private const int MostDeferredListed = 10;

    private async Task<MutateResult> StartAndAwaitLaunchAsync(ProjectDefinition project, ContributedDebugLaunch launch,
        string name, string unavailable, CancellationToken ct)
    {
        var external = ctx.RootViewModel.ExternalDebugger;
        if (external is null)
            return new MutateResult(false, $"'{name}' could not start because external debugging is unavailable." + unavailable);

        var stopped = new TaskCompletionSource<DapSessionState>(TaskCreationOptions.RunContinuationsAsynchronously);
        var wasActive = false;
        string? failure = null;
        void Changed()
        {
            wasActive |= external.IsActive;
            // Ended is settled only once the session has closed: an adapter can say so and then refuse the launch (#7683).
            if (wasActive && (external.State is DapSessionState.Stopped or DapSessionState.Faulted
                || external.State == DapSessionState.Ended && !external.IsActive))
                stopped.TrySetResult(external.State);
        }
        void Failed(string message) { failure = message; Changed(); }
        external.Changed += Changed;
        external.Failed += Failed;
        try
        {
            if (await StartFailureAsync(() => ctx.ProjectRunnerService.StartWithRunner(project, launch), ct) is { } refused)
                return refused with { Error = refused.Error + unavailable };
            Changed();
            var completed = await Task.WhenAny(stopped.Task, Task.Delay(LaunchReplyWait, ct));
            ct.ThrowIfCancellationRequested();
            var status = " Use get_debug_state for its current state." + unavailable;
            if (!wasActive)
                return new MutateResult(false, $"'{name}' did not become active within the wait." + status);
            var state = completed == stopped.Task ? await stopped.Task : external.State;
            if (state == DapSessionState.Faulted)
            {
                // The adapter's fault can reach the state reader before startup raises Failed.
                var message = failure ?? external.SessionFaultMessage ?? "The debug session faulted.";
                return new MutateResult(false, $"'{name}' failed to run. {message}" + status);
            }

            var observed = state switch
            {
                DapSessionState.Stopped => "paused",
                DapSessionState.Ended => "ended",
                DapSessionState.Running => "started and is running",
                _ => "is still starting",
            };
            return new MutateResult(true, null, $"'{name}' {observed}." + status);
        }
        finally
        {
            external.Changed -= Changed;
            external.Failed -= Failed;
        }
    }


    /// <summary>
    /// Runs a call that may start the project, and answers the failure if the start never became a run.
    /// </summary>
    /// <remarks>
    /// A startup form is built synchronously inside the start call, so a form that cannot be built has been
    /// reported by the time the call returns. Every tool that can start a run from idle used to answer success
    /// regardless, while nothing ran and the error reached only the log (#590). A Sub Main project's
    /// declarations are loaded synchronously in the same way, and a failure there is reported the same way
    /// (#754), and so is a syntax error found before the run begins (#759). An engine that launches a process first answers
    /// later, so this waits for the start to settle, up to <see cref="StartReplyWait"/>.
    /// </remarks>
    private async Task<MutateResult?> StartFailureAsync(Action start, CancellationToken ct)
    {
        // The question before a debug launch is a modal dialog, so a person couldn't start anything over it (#1209).
        if (AskingToStartAdapter is { } waiting)
            return new MutateResult(false, "Not started: " + AskingToStartAdapterReply(waiting));
        string? failure = null;
        void OnFailed(string message) => failure = message;
        ctx.ProjectRunnerService.StartFailed += OnFailed;
        try
        {
            start();
            if (ctx.ProjectRunnerService.Starting is { IsCompleted: false } starting)
            {
                await Task.WhenAny(starting, Task.Delay(StartReplyWait, ct));
                ct.ThrowIfCancellationRequested();
                if (!starting.IsCompleted)
                    return new MutateResult(true, null, "The program is still starting after "
                        + $"{StartReplyWait.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} s. get_debug_state says "
                        + "whether it runs, get_last_runtime_error why it didn't start, and stop_project gives the start up.");
            }
        }
        finally
        {
            ctx.ProjectRunnerService.StartFailed -= OnFailed;
        }
        if (failure is null && ctx.ProjectRunnerService.AskingToRun is { Count: > 0 } asking)
            return new MutateResult(false, ctx.RootViewModel.ExternalDebugger is { IsAskingBeforeResume: true }
                ? AskingToResumeReply(asking) : AskingToRunReply(asking));
        return failure is null
            ? null
            : new MutateResult(false, HexIDE.IDE.MessageText.StartFailedReply(failure));
    }

    /// <summary>
    /// What a start that stopped to ask answers (#1121): a security prompt is open, what it names, and that the answer is
    /// the person's. It describes the prompt and doesn't say how to answer it: a consent prompt mustn't coach an automated
    /// caller towards approving downloaded code on the person's behalf (#1121 review).
    /// </summary>
    internal static string AskingToRunReply(IReadOnlyList<HexIDE.IDE.UntrustedFile> asking) =>
        "Not started: a security prompt is open, asking the person whether to run code that came from outside this computer ("
        + NamedWithOrigins(asking)
        + "). Whether to run it is their security decision. The run starts by itself if they allow it; if they decline, "
        + "nothing runs, and the next start asks again.";

    /// <summary>The most environment variables a reply names; the rest are counted.</summary>
    private const int MostVariablesNamed = 10;

    /// <summary>The most of a program's path a reply gives. Its name comes last, so a path is cut later than a name is.</summary>
    private const int MostOfAProgramPath = 260;

    /// <summary>The command Start External Debug Session is asking the person about, or null when it isn't.</summary>
    private HexIDE.Debugging.AdapterCommand? AskingToStartAdapter => ctx.RootViewModel.ExternalDebugger?.Gate?.Asking;

    /// <summary>
    /// What a tool says while the person is asked whether a launch file may start the program it names (#1209). Like
    /// <see cref="AskingToRunReply"/>, it describes the prompt and doesn't say how to answer it. The environment's values can be
    /// secrets and so can an argument, so it gives the variables' names and the number of arguments. The launch file can come
    /// from anywhere, so what it wrote is put on one line and cut short, and at most ten variables are named.
    /// </summary>
    internal static string AskingToStartAdapterReply(HexIDE.Debugging.AdapterCommand asking)
    {
        var names = asking.EnvironmentNames.ToArray();
        var more = names.Length - MostVariablesNamed;
        return "a security prompt is open, asking the person whether the launch file "
            + CodeTrust.Shown(System.IO.Path.GetFileName(asking.LaunchFile), CodeTrust.MostOfAName)
            + " may start " + CodeTrust.Shown(asking.Executable, MostOfAProgramPath)
            + $" (arguments: {asking.Arguments.Count}; environment variables: {names.Length}"
            + (names.Length == 0 ? "" : ", " + string.Join(", ", names.Take(MostVariablesNamed).Select(name => CodeTrust.Shown(name, CodeTrust.MostOfAName))))
            + (more > 0 ? $" and {more} more" : "") + "). Whether to start it is their security decision. The session starts by itself if they allow it; if they decline, "
            + "nothing starts, and the next start asks again.";
    }

    /// <summary>
    /// What Start External Debug Session came to, for the reply of the call that chose it: its question comes after the file
    /// is picked and read, so it opens once the command has returned (#1209).
    /// </summary>
    private async Task<string> ExternalStartNoteAsync(CancellationToken ct)
    {
        for (var waited = System.Diagnostics.Stopwatch.StartNew(); waited.Elapsed < StepReplyWait; await Task.Delay(50, ct))
            if (await Dispatcher.UIThread.InvokeAsync(() =>
                    AskingToStartAdapter is { } asking ? " Not started yet: " + AskingToStartAdapterReply(asking)
                    : ctx.RootViewModel.ExternalDebugger is { IsActive: true } ? " The external debug session has started; get_debug_state reports it."
                    : null) is { } note)
                return note;
        return "";
    }

    /// <summary>The most files a reply names from a security prompt, which lists them all (#8048).</summary>
    internal const int MostNamedFiles = 5;

    /// <summary>
    /// The files a security prompt names, for a reply that says it's open: how many when there are more than
    /// <see cref="MostNamedFiles"/>, and the first of them. A project of a thousand downloaded files gave all of them in every reply.
    /// </summary>
    internal static string NamedWithOrigins(IReadOnlyList<HexIDE.IDE.UntrustedFile> files) =>
        files.Count <= MostNamedFiles
            ? string.Join(", ", files.Select(NamedWithOrigin))
            : $"{files.Count} files, all listed in the prompt; the first {MostNamedFiles} are "
              + string.Join(", ", files.Take(MostNamedFiles).Select(NamedWithOrigin));

    /// <summary>A file a security prompt names, with where it came from, as the prompt says it.</summary>
    internal static string NamedWithOrigin(HexIDE.IDE.UntrustedFile file) =>
        System.IO.Path.GetFileName(file.Path) + ", " + file.Origin switch
        {
            HexIDE.IDE.CodeOrigin.OfficeDocument => "from an Office document",
            HexIDE.IDE.CodeOrigin.OffThisComputer => "not checked because it leads outside this computer",
            HexIDE.IDE.CodeOrigin.Refused => "not opened because it names another computer, a device or a file stream",
            _ => "marked as downloaded",
        };

    /// <summary>
    /// What a resume answers while the gate before it asks (#7616): the edited modules a launch that applies saved edits would
    /// save hold code from outside this computer. Like <see cref="AskingToRunReply"/>, it describes the prompt and doesn't
    /// say how to answer it.
    /// </summary>
    internal static string AskingToResumeReply(IReadOnlyList<HexIDE.IDE.UntrustedFile> asking) =>
        "Not resumed: a security prompt is open, asking the person whether to run code that came from outside this computer ("
        + NamedWithOrigins(asking)
        + "), which this resume would save for the debug adapter to apply. Whether to run it is their security decision. If "
        + "they allow it, the edited modules are saved and the program resumes by itself; if they decline, nothing is saved, "
        + "the program stays paused, and Immediate says why.";

    /// <summary>
    /// Why the startup project can't start, for a tool that found it can't. The reason used to be inferred from the
    /// answer being no, so a project no engine runs was reported as already running, or as not loaded (#3514).
    /// </summary>
    private string WhyNoStart(string noProject) =>
        ctx.ProjectManager.StartupProject is null ? noProject
        : ctx.ProjectRunnerService.IsRunning ? "Project is already running"
        : NoEngineNote() ?? "The startup project can't be started now. If a project archive has the focus, open_file or "
          + "activate_document_tab on one of the project's documents moves it.";

    /// <summary>
    /// What a tool that needs a run engine says when none runs the startup project, or null when one does or something
    /// is running. On the UI thread: it asks each launch whether it runs the project.
    /// </summary>
    private string? NoEngineNote() =>
        ctx.ProjectRunnerService.StartupWithNoEngine is { } none ? NoRunEngine.Explain(none, ctx.Localization) : null;

    /// <summary>A refusal for having nothing running, which says so when nothing could be (#3514).</summary>
    private string NothingRunning(string refusal) => NoEngineNote() is { } none ? $"{refusal}. {none}" : refusal;

    [McpServerTool(Name = "get_last_runtime_error")]
    [Description("Returns the last runtime error the running program raised, WITH ITS TEXT, and keeps it after the error dialog has been dismissed. That includes a compile error met while it ran, and the reason a start never became a run; a line such an error names counts from the top of the file, header included, as the code window numbers it. Use it after any run that might raise: stop_project closes the error dialog and shutdown_ide every dialog, so a run whose form silently did nothing is otherwise indistinguishable from a run whose error dialog was dismissed a moment earlier. run_project clears the message first, so a result here belongs to the most recent run. 'sequence' only ever increases and is not cleared — compare it across runs to tell 'no error' from 'the same error again', which message text cannot do. 'module' and 'line' say where it was raised, the line counted as the code window numbers it, when a statement raised it or parsing found a compile error with a line before the run began; errors without a location have neither. For an external debug session's error, the message is the debugger's own and 'module' is the source file's path. 'at' is when it was raised, in UTC like every other stamp the tools return. Returns raised:false when the current run has raised nothing. 'parserDetail' holds the parser's explanation and position and is omitted for errors from other sources.")]
    public async Task<RuntimeErrorResult> GetLastRuntimeErrorAsync(CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var last = ctx.RootViewModel.RuntimeErrors.Last;
            return last is null
                ? new RuntimeErrorResult(false, null, null, ctx.RootViewModel.RuntimeErrors.Sequence, Note: NoEngineNote())
                : new RuntimeErrorResult(true, last.Value.Message,
                                         last.Value.At.ToString("o"), last.Value.Sequence,
                                         last.Value.Where?.Module, last.Value.Where?.Line, ParserDetail: last.Value.ParserDetail);
        });
    }

    [McpServerTool(Name = "stop_project")]
    [Description("Stops the currently running VB6 project in the IDE, and closes a run-time error dialog a run has left open, also when that run has ended already. Any other dialog stays. The reply's 'note' says whether the IDE is back in design mode, and how much Debug.Print wrote since the run began or a reply last reported it, which 'printed' holds. For an external debug session, output is not captured by this tool; read the Immediate window instead.")]
    public async Task<MutateResult> StopProjectAsync(CancellationToken ct)
    {
        var answered = 0;
        var reply = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (!ctx.ProjectRunnerService.CanEndProject)
                return CloseErrorDialogs() is { } left
                    ? new MutateResult(true, null, $"No program was running, as its run had ended already. {left}")
                    : new MutateResult(false, NothingRunning("No project is currently running"));
            var isExternal = ctx.RootViewModel.ExternalDebugger?.IsActive == true;
            ctx.ProjectRunnerService.EndProject();
            if (isExternal)
                return new MutateResult(true, null,
                    "Stop requested for the external session; get_debug_state reports when it has ended. " +
                    "External session output is not captured by this tool; read the Immediate window instead.");
            var closed = CloseErrorDialogs();
            return WithPrinted(new MutateResult(true, null, (ctx.ProjectRunnerService.IsRunning
                ? "Stop requested; the program has not ended yet. get_debug_state says when it has."
                : "Stopped; the IDE is back in design mode.") + (closed is null ? "" : " " + closed)));
        });
        // The answer goes on to whoever showed the dialog, which ends a program that runs by then. So it's let through before the
        // reply, or it could end the next one.
        if (answered > 0)
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        return reply;

        // Answered with End, as a person would, once the program has ended: nothing is left for it to end (#8490).
        string? CloseErrorDialogs()
        {
            foreach (var (_, answers) in OpenDialogs.RuntimeErrors(OpenDialogNote.Windows().Windows))
            {
                answers.End();
                answered++;
            }
            return answered switch
            {
                0 => null,
                1 => "Its run-time error dialog was still open, and is closed now.",
                _ => $"{answered} run-time error dialogs were still open, and are closed now.",
            };
        }
    }

    /// <summary>
    /// Why no program starts now: a modal dialog is open, behind which a person couldn't press F5 (#8490). Null when none is, or
    /// when a program is running, whose own dialog it can be.
    /// </summary>
    private string? DialogInTheWay()
    {
        if (ctx.ProjectRunnerService.IsRunning)
            return null;
        var windows = OpenDialogNote.Windows().Windows;
        if (OpenDialogs.Among(windows).LastOrDefault() is not { } dialog)
            return null;
        OpenDialogs.NamedInReply(dialog);
        return $"{OpenDialogs.DescriptionOf(dialog)}, a modal dialog, is open, and a person couldn't start a program behind it. Nothing was started. "
            + (OpenDialogs.RuntimeErrors(windows).Any(error => error.Window == dialog)
                ? "A run that has ended left it open: stop_project closes it."
                : OpenDialogs.HowToAnswer(dialog, "Answer it first") + ".");
    }

    [McpServerTool(Name = "get_window_state")]
    [Description("Returns a window's state (Maximized/Normal/Minimized) and the reported position and client size in every state: the IDE's own window unless 'window' names another, such as a running form. x and y are in screen pixels and width and height in device-independent pixels, as set_window_state takes them; 'outer' (the whole window, on Windows with its invisible resize border), 'frame' (as drawn) and 'client' give each edge on the screen in device-independent pixels, with 'scale' beside them, and 'units' says so in the reply. On native Wayland, which has no window positions, the position fields are left out and 'note' says why. 'isActive' reports platform activation. 'name' is what to pass as 'window' to reach the same window again.")]
    public async Task<WindowStateResult> GetWindowStateAsync(
        [Description(WindowStateParameter)] string? window = null, CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var (target, name, error) = ResolveStateWindow(window);
            return target is null ? new WindowStateResult("Unknown", 0, 0, 0, 0, null, error) : WindowStateOf(target, name!);
        });
    }

    [McpServerTool(Name = "get_process_windows")]
    [Description("Describes the top-level windows of a program that a VB6 program run in this IDE started with Shell, which "
                 + "no other tool reaches: pass the process ID Shell returned as 'pid'. The processes it started in turn are "
                 + "included, since a launcher can hand off to another program and exit. Each window gives 'processId', "
                 + "'title', 'state' (Normal, Minimized, Maximized or Hidden), 'visible', 'bounds' ([left, top, width, height] in "
                 + "screen pixels), 'isForeground' and 'className'. Omit 'pid' to list what has been started, each with the "
                 + "window style Shell was given and whether it still runs. Only processes started with Shell can be read, so "
                 + "no other program's window is reachable, and nothing is sent to any window. The note says when the process "
                 + "has exited, when its ID has passed to another process, and when it has no window yet. Windows only.")]
    public Task<ProcessWindowsResult> GetProcessWindowsAsync(
        [Description("The process ID Shell returned. Omit it to list the processes started with Shell.")] int? pid = null,
        CancellationToken ct = default) =>
        ProcessWindowsTool.DescribeAsync(pid, ct);

    private const string WindowStateParameter =
        "Which window. Omitted, or \"ide\", is the IDE's own, as before this parameter existed. A running form's name such "
        + "as \"Form2\", or a window's title, reaches that window, minimized ones included, and \"auto\" picks as "
        + "dump_visual_tree does. Use Form1#2 for the second visible match in opening order; exact names win. An unknown name is refused with the open windows listed.";

    // The window get_window_state and set_window_state act on: the IDE's own when 'window' is omitted, as it was before the
    // parameter existed, though the tree tools default to "auto" (#2357). Named as a caller passes it to reach it again.
    private static (Avalonia.Controls.Window? Window, string? Name, string? Error) ResolveStateWindow(string? window)
    {
        var (target, _, error) = ResolveActiveWindow(string.IsNullOrWhiteSpace(window) ? "ide" : window, ideByDefault: true);
        if (target is null)
            // Another program's window was what the first caller looked for here (#2591).
            return (null, null, error + " A window of another program, one a running program started with Shell, is read "
                                + "with get_process_windows.");
        return (target, StateNameOf(target), null);
    }

    // A window as the window-state tools name it, which is what a caller passes as 'window' to reach it again.
    private static string StateNameOf(Avalonia.Controls.Window target)
    {
        var main = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        return target == main ? "ide"
            : RunningProgram.Current.Form(target)?.Name is { Length: > 0 } form ? form
            : DescribeWindow(target);
    }

    internal static WindowStateResult WindowStateOf(Avalonia.Controls.Window window, string name)
    {
        var state = window.WindowState switch
        {
            Avalonia.Controls.WindowState.Maximized => "Maximized",
            Avalonia.Controls.WindowState.Minimized => "Minimized",
            _ => "Normal"
        };
        var pos  = window.Position;
        var size = window.ClientSize;
        // The window's whole rectangle, the frame a person sees and the client area, all in device-independent pixels on
        // the screen, beside the scale that turns them into screen pixels. x and y alone gave the platform's position in
        // screen pixels, which on Windows includes an invisible resize border, and width and height gave the client in
        // device-independent pixels, with nothing to say so or which edge each measured (#2454). They are kept, as
        // set_window_state takes them.
        var scale = window.DesktopScaling;
        var outer = HexIDE.Automation.NativeWindowFrame.OuterRect(window) is { } o ? WindowRect.Of(o, scale) : null;
        var frame = HexIDE.Automation.NativeWindowFrame.VisibleFrame(window) is { } f ? WindowRect.Of(f, scale) : null;
        // Native Wayland has no position to give: Position is always 0,0, and client's origin would be the title bar's depth
        // reported as a place on the screen (#3576).
        var positioned = !HexIDE.Automation.NativeWayland.Hosts(window);
        var client = positioned && window.IsVisible && window.WindowState != Avalonia.Controls.WindowState.Minimized
            ? WindowRect.Of(window.PointToScreen(new Avalonia.Point(0, 0)), size, scale) : null;
        return new WindowStateResult(state, positioned ? pos.X : null, positioned ? pos.Y : null, (int)size.Width, (int)size.Height, name,
            Scale: Math.Round(scale, 3), Outer: outer, Frame: frame, Client: client, Units: WindowStateUnits,
            Note: ServerOptions.DpiUnaware ? DpiUnawareNote : positioned ? null : NoPositionNote, IsActive: window.IsActive);
    }

    /// <summary>What get_window_state says on native Wayland, where the numbers it leaves out don't exist (#3576).</summary>
    internal const string NoPositionNote =
        "On native Wayland the compositor places every window and doesn't tell the program where, so x, y, outer, frame and "
        + "client are left out rather than given as 0,0, which would read as a measurement. width, height and state are read "
        + "as usual. inspect_element's boundingRect and take_snapshot are relative to the window itself, so neither needs a "
        + "screen position.";

    /// <summary>
    /// Why <paramref name="x"/> and <paramref name="y"/> can't be honoured on <paramref name="target"/>; null when they can.
    /// Accepted, a move waited out its 1 s and then read as a window manager that was slow to confirm (#3576).
    /// </summary>
    internal static string? PositionRefusal(Avalonia.Controls.Window target, string name, int? x, int? y) =>
        (x is not null || y is not null) && HexIDE.Automation.NativeWayland.Hosts(target)
            ? $"On native Wayland only the compositor can place a window, so '{name}' can't be moved, however long you wait. "
              + "Leave out x and y; state, width and height work without them. Nothing was changed."
            : null;

    /// <summary>Why the scale is 1 on a scaled display, for an IDE started with --dpi-unaware (#3083).</summary>
    internal const string DpiUnawareNote =
        "This IDE was started with --dpi-unaware, so Windows tells it the display is at 96 DPI: scale is 1 whatever the "
        + "display's own scaling, and every number here is in pixels Windows has scaled to match. On the screen, Windows "
        + "stretches the window to the display's scaling, so it looks blurred there; take_snapshot draws it as a display at "
        + "100% would show it.";

    /// <summary>What every get_window_state reply says of its numbers, since two of them are in one unit and two in another.</summary>
    internal const string WindowStateUnits =
        "x and y: the window's position as the platform reports it, in screen pixels, the top left of outer. width and "
        + "height: the client area in device-independent pixels. set_window_state takes all four as these. outer, frame "
        + "and client are in device-independent pixels on the screen (twips divided by 15); multiply by scale for screen "
        + "pixels. outer is the window's whole rectangle, which on Windows includes an invisible resize border; frame is "
        + "the window as drawn, title bar and border included; client is the area inside. None is given for a window "
        + "that is hidden or minimized, and Windows puts a minimized window's x and y at -32000. outer and frame are "
        + "also left out where the platform reports no frame. On native Wayland, which has no window positions, x, y and "
        + "client are left out too.";

    /// <summary>
    /// Why a person couldn't make <paramref name="target"/> the state or size asked for: it has no minimize or maximize box,
    /// or a border that can't be dragged. Null when they could. Only a window other than the IDE's own is held to this.
    /// </summary>
    internal static string? WindowBoxRefusal(Avalonia.Controls.Window target, string name,
        Avalonia.Controls.WindowState state, bool resizes) => state switch
    {
        Avalonia.Controls.WindowState.Minimized when !target.CanMinimize =>
            $"'{name}' has no minimize box, so a person can't minimize it. On a running form, MinButton, ControlBox and "
            + "BorderStyle decide whether it has one; the program can still set its WindowState. Nothing was changed.",
        Avalonia.Controls.WindowState.Maximized when !target.CanMaximize =>
            $"'{name}' has no maximize box, so a person can't maximize it. On a running form, MaxButton, ControlBox and "
            + "BorderStyle decide whether it has one; the program can still set its WindowState. Nothing was changed.",
        Avalonia.Controls.WindowState.Normal when resizes && !target.CanResize =>
            $"'{name}' has a fixed border, so a person can't resize it; width and height are refused. x and y alone move "
            + "it. Nothing was changed.",
        _ => null,
    };

    [McpServerTool(Name = "set_window_state")]
    [Description("Changes a window's 'state' (Maximized, Normal, Minimized), or activates it with 'activate': true. Both are optional; pass at least one. Omitted 'state' leaves it unchanged. 'window' defaults to the IDE; a name reaches a floating tool, dialog or running form. Activation only switches between HexIDE windows while one is already active; on Windows the foreground must also belong to this process. It never takes foreground from another application. A blocking modal dialog is refused and named, including over the IDE. Waits up to 1 s for activation; 'window' reports the target's isActive and 'previouslyActive' names the window active before and its current isActive. An unconfirmed activation reports success false, with a reason. The reply includes state, position and size as get_window_state does. Another window changes as its caption boxes or frame would, so a running form's Resize runs and the reply waits for the program as interact does. Missing boxes, a fixed border for a resize, and disabled windows are refused. Waits up to 1 s for state and 1 s for geometry; unconfirmed requests report success false and how to re-read, or explain that an X11 display has no window manager. With state Normal, 'x', 'y', 'width' and 'height' apply after restore; omitted values stay as they are. x/y are screen pixels; width/height are client DIPs and must be positive. Geometry requires Normal (explicit or current). A position on no screen is refused with screen bounds, as x/y are on native Wayland, where only the compositor places windows. Arguments and activation eligibility are checked before anything changes. A timed-out request may still apply later.")]
    public async Task<WindowStateChangeResult> SetWindowStateAsync(
        string? state = null,
        // Defaults, not just nullable types: a nullable parameter with no default is required in the schema,
        // so the "optional" the description promised was refused on the wire. (#582)
        int? x = null, int? y = null, int? width = null, int? height = null,
        [Description(WindowStateParameter)] string? window = null,
        bool activate = false,
        CancellationToken ct = default)
    {
        UiAutomationDriver.ProgramWatch? watch = null;
        Avalonia.Controls.Window? acted = null;
        string? actedName = null;
        Avalonia.Controls.Window? previouslyActive = null;
        WindowActivationState? Previous() => previouslyActive is null ? null
            : new(StateNameOf(previouslyActive), previouslyActive.IsActive);
        var result = await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var (resolved, name, resolveError) = ResolveStateWindow(window);
            if (resolved is null)
                return new WindowStateChangeResult(false, resolveError, null);
            var main = resolved == (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

            if (state is null && !activate)
                return new WindowStateChangeResult(false, "Pass 'state' (Maximized, Normal or Minimized), or activate: true. Nothing was changed.", null);
            var target = state?.ToLowerInvariant() switch
            {
                null => resolved.WindowState,
                "maximized" => Avalonia.Controls.WindowState.Maximized,
                "minimized" => Avalonia.Controls.WindowState.Minimized,
                "normal"    => Avalonia.Controls.WindowState.Normal,
                _ => (Avalonia.Controls.WindowState?)null
            };

            if (target is null)
                return new WindowStateChangeResult(false, $"Unknown state '{state}' — use Maximized, Normal, or Minimized", null);

            if (activate)
            {
                previouslyActive = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                    ?.Windows.FirstOrDefault(w => w.IsVisible && w.IsActive);
                if (previouslyActive is null)
                    return new WindowStateChangeResult(false,
                        $"No HexIDE window is active, so activating '{name}' would take the foreground from another application, which this tool doesn't do.", null);
                // Avalonia keeps a window active while the desktop is locked, when Windows has no foreground window at all.
                if (!WindowActivation.OwnsForeground(resolved))
                    return new WindowStateChangeResult(false,
                        $"'{StateNameOf(previouslyActive)}' is active among HexIDE's windows, but the foreground window isn't HexIDE's: "
                        + $"another application holds it, or none does, as while the desktop is locked. Activating '{name}' would take "
                        + "the foreground, which this tool doesn't do.", null);
                if (UiAutomationDriver.WindowRefusal(resolved, "set_window_state", name) is { } blocked)
                    return new WindowStateChangeResult(false, blocked, null);
            }

            // Everything is checked before anything changes. A negative size used to throw out of the tool, which
            // reached the caller as a bare "An error occurred invoking"; x without y was dropped with success; and
            // a position on no screen was accepted, which lost the IDE window where nobody could reach it. (#602)
            var geometry = x is not null || y is not null || width is not null || height is not null;
            if (geometry && target != Avalonia.Controls.WindowState.Normal)
                return new WindowStateChangeResult(false,
                    $"x, y, width and height apply only to Normal, not {target}. Nothing was changed.", null);
            if (width is <= 0 || height is <= 0)
                return new WindowStateChangeResult(false,
                    $"width and height must be positive; got {(width is <= 0 ? $"width {width}" : $"height {height}")}. Nothing was changed.", null);
            if (PositionRefusal(resolved, name!, x, y) is { } noMove)
                return new WindowStateChangeResult(false, noMove, null);
            // Another window is changed as a person changes it, so what a person couldn't do is refused (#2357). The IDE's
            // own is set as it always was.
            if (!main && ((state is not null || geometry
                              ? WindowBoxRefusal(resolved, name!, target.Value, width is not null || height is not null) : null)
                          ?? UiAutomationDriver.WindowRefusal(resolved, "set_window_state", name)) is { } refusal)
                return new WindowStateChangeResult(false, refusal, null);

            // Validate before sending even the restore: an asynchronous backend cannot undo it reliably.
            if (geometry)
            {
                var position = new Avalonia.PixelPoint(x ?? resolved.Position.X, y ?? resolved.Position.Y);
                var size = Avalonia.PixelSize.FromSize(
                    new Avalonia.Size(width ?? resolved.ClientSize.Width, height ?? resolved.ClientSize.Height),
                    resolved.RenderScaling);
                var frame = new Avalonia.PixelRect(position, size);
                var screens = resolved.Screens.All;
                if (screens.Count > 0 && !screens.Any(s => s.WorkingArea.Intersects(frame)))
                    return new WindowStateChangeResult(false,
                        $"({position.X},{position.Y}) would put the window on no screen. Screens: "
                        + string.Join("; ", screens.Select(s => $"{s.WorkingArea.X},{s.WorkingArea.Y} {s.WorkingArea.Width}×{s.WorkingArea.Height}"))
                        + ". Nothing was changed.", null);
            }

            // Read before the change, as interact's is: what the program does with it, its Resize, runs after (#2357).
            if (!main)
                watch = UiAutomationDriver.WatchProgram(resolved, () => ctx.DebugController.CurrentStop);
            (acted, actedName) = (resolved, name);
            var applied = state is null && !geometry
                || await HexIDE.Automation.WindowChange.ApplyAsync(resolved, target.Value, x, y, width, height, ct);
            if (!applied)
            {
                var (error, note) = Unconfirmed(target.Value, X11WindowManager.IsRunning());
                return new WindowStateChangeResult(false, error, WindowStateOf(resolved, name!), note, Previous());
            }
            if (activate)
            {
                // State confirmation can yield to real input: check foreground ownership again before activating.
                if (Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime
                    || !lifetime.Windows.Any(w => w.IsVisible && w.IsActive) || !WindowActivation.OwnsForeground(resolved))
                    return new WindowStateChangeResult(false,
                        "HexIDE lost activation before the activation request; no activation was requested. Re-read with get_window_state.",
                        WindowStateOf(resolved, name!), PreviouslyActive: Previous());
                resolved.Activate();
                if (!await WindowChange.WaitAsync(() => resolved.IsActive, ct))
                    return new WindowStateChangeResult(false,
                        "The platform did not confirm activation within 1 s. Re-read with get_window_state; the request may still apply later.",
                        WindowStateOf(resolved, name!), PreviouslyActive: Previous());
            }
            return new WindowStateChangeResult(true, null, WindowStateOf(resolved, name!), WindowSizeNote(resolved, width, height), Previous());
        });
        if (watch is null || acted is null)
            return result;

        // Waited off the UI thread, as interact's is, then read again: the program's Resize may move or size the form.
        var waited = await UiAutomationDriver.WaitForProgramAsync(watch, new InteractOutcome(true, "window", "", null), ct: ct);
        var after = await Dispatcher.UIThread.InvokeAsync(() => (Window: WindowStateOf(acted, actedName!), Previous: Previous()));
        var programNote = waited.Detail is { Length: > 0 } detail ? ProgramNote(detail) : null;
        return result with
        {
            Window = after.Window,
            PreviouslyActive = after.Previous,
            Note = result.Note is null ? programNote : programNote is null ? result.Note : result.Note + " " + programNote,
        };
    }

    private static string? WindowSizeNote(Avalonia.Controls.Window window, int? width, int? height) =>
        width is not null && Math.Abs(width.Value - window.ClientSize.Width) > 1 / window.RenderScaling
        || height is not null && Math.Abs(height.Value - window.ClientSize.Height) > 1 / window.RenderScaling
            ? $"Requested client size {width?.ToString() ?? "unchanged"}×{height?.ToString() ?? "unchanged"}; "
              + $"the screen allowed {window.ClientSize.Width:0.#}×{window.ClientSize.Height:0.#}. "
              + "x/y/width/height can't exceed the screen's working area. Ask for a size that fits the working area."
            : null;

    // The program wait's parenthesised addition to a reply, as a sentence of its own for a note.
    internal static string ProgramNote(string detail)
    {
        var text = detail.Trim();
        if (text.StartsWith('(') && text.EndsWith(')'))
            text = text[1..^1];
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..] + ".";
    }

    /// <summary>
    /// set_window_state's error and note for a change nothing confirmed in time. With no window manager on an X11 display,
    /// nothing ever applies a minimize or a maximize, and saying the window manager had not confirmed sent the caller to
    /// re-read and retry (#2185). A restore with a position and size is the X server's own work, so it keeps the usual text.
    /// </summary>
    internal static (string Error, string Note) Unconfirmed(Avalonia.Controls.WindowState target, bool? windowManagerRunning) =>
        windowManagerRunning is false && target is not Avalonia.Controls.WindowState.Normal
            ? ($"No window manager is running on this display, so nothing will apply {target}.",
               "This X11 display's root window has no _NET_SUPPORTING_WM_CHECK, which a window manager sets, so minimize and "
               + "maximize can't happen here, however long you wait. Normal with x, y, width and height is applied by the X server "
               + "itself, and still works. The window field reports what is observed.")
            : ("The window manager has not confirmed the requested change.",
               "The window manager did not confirm the requested state or geometry within 1 s of that request; the window field "
               + "reports what is observed. Re-read with get_window_state.");

    [McpServerTool(Name = "get_tool_windows")]
    [Description("Returns the list of all registered tool panels with their current visibility.")]
    public async Task<ToolWindowsResult> GetToolWindowsAsync(CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var tools = ctx.RootViewModel.GetToolWindows()
                .Select(t => new ToolWindowInfo(t.Name, t.Visible))
                .ToArray();
            return new ToolWindowsResult(tools);
        });
    }

    [McpServerTool(Name = "set_tool_window_visible")]
    [Description("Shows or hides a named tool panel. Valid names: Toolbox, Properties, ProjectGroup, FormLayout, Immediate, Locals, Watches, CallStack, or an add-in tool window's title. The View menu's names for the same panels, such as 'Immediate Window' or 'Project Explorer', are accepted too, without regard to case. Hiding a window closes it alone, as its tab's close button does, not the other windows tabbed with it. The reply's 'note' says whether the window is now shown or hidden, by the name get_tool_windows gives it, and names any other window that opened or closed with it.")]
    public async Task<MutateResult> SetToolWindowVisibleAsync(string name, bool visible, CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var (error, note) = ctx.RootViewModel.SetToolWindowVisible(name, visible);
            return error is null ? new MutateResult(true, null, note) : new MutateResult(false, error);
        });
    }

    [McpServerTool(Name = "get_undo_state")]
    [Description("The reply identifies an active source editor or designer by project and document. Returns the current undo/redo state of the active document: what kind it is, whether Undo and Redo are available, and, for a form designer, the step each would act on as the Edit menu names it in English. 'activeEditorKind' is FormDesigner, CodeEditor, Other (a document with no undo of its own, such as the Object Browser; canUndo and canRedo are then false) or None (no document is open). A code editor's steps have no names, so its descriptions are null; invoke_menu_item(\"Edit/Undo\") undoes there, and invoke_designer_undo is for a designer only.")]
    public async Task<UndoStateResult> GetUndoStateAsync(CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            // The tab in front, not ActiveDocument, which is null while a tool such as the Object Browser is
            // in front and so reported that as no document open.
            var active = ctx.DocumentDockService.ActiveTab;
            if (active is HexIDE.VisualDesigner.FormEditViewModel designer)
                return new UndoStateResult(
                    "FormDesigner",
                    designer.CanUndo,
                    designer.CanRedo,
                    designer.UndoStack.UndoDescription,
                    designer.UndoStack.RedoDescription,
                    designer.OpenDocument?.Project.Name, designer.OpenDocument?.Name);

            // A code editor has undo of its own, and this said it could never undo; the kind was also the
            // document's .NET type name, a set no description could list. (#672)
            if (active is CodeEditorViewModel code)
                return new UndoStateResult(
                    "CodeEditor", code.Document.UndoStack.CanUndo, code.Document.UndoStack.CanRedo, null, null,
                    code.OpenDocument?.Project.Name, code.OpenDocument?.Name);

            return new UndoStateResult(active is null ? "None" : "Other", false, false, null, null);
        });
    }

    /// <summary>
    /// What Undo and Redo would now do, as the Edit menu names them in English. The undo tools replied {"success":true} and
    /// nothing else, so a caller had to call get_undo_state to learn which step had gone and which was next (#655).
    /// </summary>
    private static string UndoStackNote(HexIDE.VisualDesigner.FormEditViewModel designer) =>
        (designer.UndoStack.UndoDescription is { } undo ? $"Next undo: '{undo}'" : "Nothing left to undo")
        + "; " + (designer.UndoStack.RedoDescription is { } redo ? $"next redo: '{redo}'." : "nothing to redo.");

    [McpServerTool(Name = "invoke_designer_undo")]
    [Description("Refused during an in-box run; use stop_project first. Invokes Undo on the active form designer. The reply's project and document identify it. Returns an error if no form designer is active or nothing is on the undo stack. The reply's 'note' names the step undone and what Undo and Redo would do next.")]
    public async Task<MutateResult> InvokeDesignerUndoAsync(CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (DesignerRunRefusal() is { } runRefusal) return new MutateResult(false, runRefusal);
            if (ctx.DocumentDockService.ActiveDocument is not HexIDE.VisualDesigner.FormEditViewModel designer)
                return new MutateResult(false, "Active window is not a form designer");
            if (!designer.CanUndo)
                return Naming(new MutateResult(false, "Nothing to undo"), designer.OpenDocument);
            var undone = designer.UndoStack.UndoDescription;
            designer.UndoStack.Undo();
            return Naming(new MutateResult(true, null, $"Undid '{undone}'. " + UndoStackNote(designer)), designer.OpenDocument);
        });
    }

    [McpServerTool(Name = "invoke_designer_redo")]
    [Description("Refused during an in-box run; use stop_project first. Invokes Redo on the active form designer. The reply's project and document identify it. Returns an error if no form designer is active or nothing is on the redo stack. The reply's 'note' names the step redone and what Undo and Redo would do next.")]
    public async Task<MutateResult> InvokeDesignerRedoAsync(CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (DesignerRunRefusal() is { } runRefusal) return new MutateResult(false, runRefusal);
            if (ctx.DocumentDockService.ActiveDocument is not HexIDE.VisualDesigner.FormEditViewModel designer)
                return new MutateResult(false, "Active window is not a form designer");
            if (!designer.CanRedo)
                return Naming(new MutateResult(false, "Nothing to redo"), designer.OpenDocument);
            var redone = designer.UndoStack.RedoDescription;
            designer.UndoStack.Redo();
            return Naming(new MutateResult(true, null, $"Redid '{redone}'. " + UndoStackNote(designer)), designer.OpenDocument);
        });
    }

    private string? DesignerRunRefusal() => ctx.ProjectRunnerService.RunningProject is not null
        ? "A project is running. The designer is shut until it ends; use stop_project to end the run."
        : null;

    // Assignment refusal: oracle PR #4069. Saved-size recovery: VB6 IDE measurements in #4179 / PR #4350.
    // The reply names the issue rather than linking a page that may not be installed.
    private const string NegativeDesignerSizeReason = "Invalid property value: Width and Height can't be negative. "
        + "VB6 reports a load error and reads a negative saved control size as 0 (measured, #4179).";

    private static string NegativeDesignerSizeRefusal(ComponentInstance control) =>
        NegativeDesignerSizeReason + $" Nothing was changed. {PropertyText.AddressedName(control)} remains at "
        + $"Left {PropertyText.Display(control.GetPropertyOrDefault(VBProperties.LeftProperty))}, "
        + $"Top {PropertyText.Display(control.GetPropertyOrDefault(VBProperties.TopProperty))}, "
        + $"Width {PropertyText.Display(control.GetPropertyOrDefault(VBProperties.WidthProperty))}, "
        + $"Height {PropertyText.Display(control.GetPropertyOrDefault(VBProperties.HeightProperty))}, in pixels relative to its container.";

    [McpServerTool(Name = "move_control")]
    [Description("Refused during an in-box run; use stop_project first. Moves or resizes a control on a form designer canvas by simulating a drag transaction. " +
        "Calls BeginDrag on the active designer, updates only the supplied position/size values on the ViewModel, " +
        "then calls EndDrag — so the operation lands as a single undo step on the designer undo stack. " +
        "The form must already be open in the visual designer (call view_designer first). " +
        "Use the form's own name as controlName to resize the form itself. " +
        "A Line is refused, and callers can use set_control_property to set its endpoints. " +
        "Each of `left`, `top`, `width` and `height` is optional; if all are omitted, EndDrag is still called (tests the no-change path). " +
        "All four are in PIXELS, as the designer draws: a .frm and VB6's Properties window use twips, 15 to a pixel, so a VB6 value in twips must be divided by 15 here. " +
        "left/top are CONTAINER-RELATIVE, as get_form_controls and the .frm have them: for a control inside a " +
        "Frame or PictureBox they are measured from that container, not from the form. A VB6 control " +
        "array shares one name across its elements (Options Dialog.frm has four picOptions): name an element as " +
        "picOptions(2), and a bare array name is refused, naming the indexes. The form is named in any loaded project, without regard to case; pass `project` when a group holds two documents of one name, and without it an ambiguous name is refused and the reply lists them. " +
        "The reply's 'note' gives the control's position and size as they now are, and says when it now lies outside its container, and 'project' and 'document' name the form as the IDE spells them.")]
    public async Task<MutateResult> MoveControlAsync(
        string formName,
        string controlName,
        double? left = null,
        double? top = null,
        double? width = null,
        double? height = null,
        string? project = null,
        CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (DesignerRunRefusal() is { } runRefusal) return new MutateResult(false, runRefusal);
            // The name resolves to a document first, in every loaded project, and only then to the designer
            // open on it (#273). Matching open designers by name took the first of two forms of one name in a
            // group, which may not be the one the caller meant, and named a module "not open in the designer"
            // when it has no designer at all.
            var named = FindDesigner(formName, project);
            if (named is not { Form: { } form, Document: { } document })
                return new MutateResult(false, named.Error);

            var designer = DesignerOf(form);
            if (designer is null)
                return Naming(new MutateResult(false,
                    $"{document.Display} is not open in the visual designer — call view_designer first"), document);

            // As set_control_property resolves it (#1252 review): only the first element could be reached, and a
            // bare array name moved that one, which the next save wrote to disk.
            var instance = PropertyText.NamedOne(designer.AllComponents.Select(c => c.Instance), controlName, out var ambiguous);
            if (ambiguous is not null)
                return Naming(new MutateResult(false, $"Nothing was moved: {ambiguous}"), document);
            var target = designer.AllComponents.FirstOrDefault(c => ReferenceEquals(c.Instance, instance));

            if (target is null)
                return Naming(new MutateResult(false,
                    $"No control named '{controlName}' on {document.Display}"), document);

            if (target.Instance.BaseClass.PinnedRole() == ComponentRole.Line)
            {
                var properties = PropertyText.Rows(target.Instance);
                var endpoints = string.Join(", ", new[] { "X1", "Y1", "X2", "Y2" }.Select(name =>
                    $"{name} = {properties.FirstOrDefault(p => p.Name == name)?.Value ?? "(unavailable)"}"));
                return Naming(new MutateResult(false,
                    "Nothing was moved. A Line has no Left, Top, Width or Height and is placed by its endpoints. "
                    + $"{PropertyText.AddressedName(target.Instance)} has {endpoints} in its container's scale, "
                    + "as get_form_controls with controlName gives them. Use set_control_property to set the endpoints."), document);
            }

            if (DesignerSizeValidation.Refuses(width, height))
                return Naming(new MutateResult(false, NegativeDesignerSizeRefusal(target.Instance)), document);

            designer.BeginDrag([target]);

            // Written to the MODEL, not through the view-model. The view-model's Left/Top are canvas
            // coordinates — they add the accumulated origin of every container above — while
            // get_form_controls and set_control_property both read and write the model's container-relative
            // values. Going through the view-model here would make move_control the only tool on the other
            // side of that boundary, so a control inside a Frame would move to a different place than the
            // number implies. Width and Height mean the same thing in either space.
            if (left.HasValue)   target.Instance.SetProperty(VBProperties.LeftProperty, left.Value);
            if (top.HasValue)    target.Instance.SetProperty(VBProperties.TopProperty, top.Value);
            if (width.HasValue)  target.Instance.SetProperty(VBProperties.WidthProperty, width.Value);
            if (height.HasValue) target.Instance.SetProperty(VBProperties.HeightProperty, height.Value);

            designer.EndDrag();

            var i = target.Instance;
            return Naming(new MutateResult(true, null,
                $"{PropertyText.AddressedName(target.Instance)} is at Left {PropertyText.Display(i.GetPropertyOrDefault(VBProperties.LeftProperty))}, "
                + $"Top {PropertyText.Display(i.GetPropertyOrDefault(VBProperties.TopProperty))}, "
                + $"Width {PropertyText.Display(i.GetPropertyOrDefault(VBProperties.WidthProperty))}, "
                + $"Height {PropertyText.Display(i.GetPropertyOrDefault(VBProperties.HeightProperty))}, "
                + "in pixels relative to its container, as get_form_controls reports them."
                + (ReferenceEquals(target, designer.Form) ? "" : OutsideContainerNote(target))), document);
        });
    }

    [McpServerTool(Name = "add_control")]
    [Description("Refused during an in-box run; use stop_project first. Places a control of the given type on a named form's designer canvas at the given position and size, and writes the form to disk. x, y, width and height are in PIXELS, as the designer draws and get_form_controls reports: a .frm and VB6's Properties window use twips, 15 to a pixel, so VB6's default CommandButton (1215 × 495 twips) is 81 × 33 here. The reply's 'note' gives where the control landed, and says when it lies outside the form. The form must be open in the visual designer (call view_designer first if needed). The form is named in any loaded project, without regard to case; pass `project` when a group holds two documents of one name, and without it an ambiguous name is refused and the reply lists them. Returns the auto-generated control name (e.g. 'Command1'), with 'project' and 'document' naming the form as the IDE spells them. A project started with --newproject has a form working copy in the temp folder, written without a picker. Pathless writes need a folder and answer_next_file_dialog; the refusal gives the save route. Placements past VB6's 24-level nesting limit are refused. Two refusals come AFTER the control is placed, and each comes back as success:false naming the control, which is then in the designer but not on disk: HexIDE cannot reproduce the form faithfully, or the form's code page cannot hold a character in text written earlier and not yet saved. The second shows no dialog, and the reply names the document, the code page, the character and the line that holds it; once that text is changed, set_control_property or set_file_content writes the form, the new control included. Refuses writes outside the project's folder or through links, including armed destinations. Before replacing source or companion bytes, preserves a recovery file; the reply names it and how to restore it.")]
    public async Task<AddControlResult> AddControlAsync(
        string formName,
        [Description("A class as get_toolbox_items lists it, such as CommandButton or VB.CommandButton. An in-box control is offered only while the project references its library, which Project > Components sets, and once for each such library: its type name picks the library, as ComctlLib.ProgressBar does, and a bare ProgressBar takes the first.")] string type,
        [Description("Pixels from the form's left. Where x and y fall inside a Frame or PictureBox, the control goes into the innermost one, as one drawn from that point does, and is held within it; x and y are still measured from the form, and the reply gives its place inside the container.")] double x,
        double y, double width, double height,
        string? project = null,
        CancellationToken ct = default)
    {
        if (ProjectWriteSafety.NameRefusal(formName) is { } nameRefusal)
            return new AddControlResult(false, null, nameRefusal);
        using var writeAttempt = new ProjectWriteSafety.WriteAttempt();
        string recoveryNote = "";
        var spawned = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (DesignerRunRefusal() is { } runRefusal) return new AddControlResult(false, null, runRefusal);
            // The name resolves to a document first, in every loaded project, and only then to the designer
            // open on it, as move_control does and for the same reasons (#273).
            var named = FindDesigner(formName, project);
            if (named is not { Form: { } form, Document: { } document })
                return new AddControlResult(false, null, named.Error);

            var designer = DesignerOf(form);
            if (designer is null)
                return new AddControlResult(false, null,
                    $"{document.Display} is not open in the visual designer — call view_designer first",
                    Project: document.Project.Name, Document: document.Name);

            if (DesignerSizeValidation.Refuses(width, height))
                return new AddControlResult(false, null, NegativeDesignerSizeReason + " No control was created; the designer is unchanged.",
                    Project: document.Project.Name, Document: document.Name);

            // A type name picks its button first, so ComctlLib.ProgressBar reaches COMCTL32.OCX's where both libraries are
            // referenced; a bare class name takes the first button of that class (#1103).
            var tools = designer.ToolsBoxToolViewModel.Components.Where(c => c.BaseClass is not null).ToList();
            var tool = tools.FirstOrDefault(c =>
                           string.Equals(c.VBTypeName, type, StringComparison.OrdinalIgnoreCase) ||
                           string.Equals("VB." + type, c.VBTypeName, StringComparison.OrdinalIgnoreCase))
                       ?? tools.FirstOrDefault(c => string.Equals(c.BaseClass!.Name, type, StringComparison.OrdinalIgnoreCase));
            var componentClass = tool?.BaseClass;

            if (componentClass is null)
            {
                var known = string.Join(", ", tools.Select(c => c.VBTypeName!.Replace("VB.", "")));
                // An in-box control is in the toolbox only while the project references its library, as in VB6.
                var offering = designer.ToolsBoxToolViewModel.LibrariesOffering(type);
                var files = offering.Select(c => c.Library.Pinned().File).ToList();
                var why = offering.Count == 0
                    ? ""
                    : $" {offering[0].ControlName} comes from {string.Join(" or ", files)}, and {document.Project.Name} "
                      + (files.Count == 1 ? "doesn't reference it" : files.Count == 2 ? "references neither" : "references none of them")
                      + ": check one in Project > Components first, as in VB6.";
                return new AddControlResult(false, null,
                    $"Unknown control type '{type}'. Known types: {known}.{why}",
                    Project: document.Project.Name, Document: document.Name);
            }

            // REFUSED before anything is placed, rather than placed and then blocked. This tool saves the
            // form, and a form with no file saves through a native picker outside the control tree. An armed answer makes the
            // save safe to attempt, including an armed cancel, which keeps the form without a file. (#514)
            //
            // A UserControl or PropertyPage is saved through its MODULE, which holds the .ctl/.pag path; the
            // designer half it draws on has no path of its own (#474). Asking about that half refused a
            // document that has a file, and saving through it would have written a stray .frm.
            var owner = document.Module;
            if (HexIDE.IDE.ScriptedFileDialogs.WouldShowPicker(owner?.AbsolutePath ?? form.AbsolutePath))
                return new AddControlResult(false, null,
                    $"{(owner is not null ? owner.Kind.ToString() : "Form")} '{document.Name}' {ProjectWriteSafety.PickerRefusal(document)}",
                    Project: document.Project.Name, Document: document.Name);

            if (ProjectWriteSafety.Prepare(document, out recoveryNote, writeAttempt) is { } safetyRefusal)
                return new AddControlResult(false, null, safetyRefusal,
                    Project: document.Project.Name, Document: document.Name);

            // As a drag begun at its top-left: inside a Frame or PictureBox, it goes into the innermost one there (#2039).
            var (placed, refusal) = designer.TrySpawnControlAt(componentClass, new Avalonia.Rect(x, y, width, height),
                new Avalonia.Point(x, y), tool!.Library);
            if (placed is null)
                return new AddControlResult(false, null, refusal, Project: document.Project.Name, Document: document.Name);

            // Where it landed, and whether that is on the form at all: twips passed as pixels put a control
            // fifteen times too far out, and the reply used to be plain success. (#675)
            var note = $"{placed.Name} is at Left {PropertyText.Display(placed.RelativeLeft)}, Top {PropertyText.Display(placed.RelativeTop)}, "
                  + $"Width {PropertyText.Display(placed.Width)}, Height {PropertyText.Display(placed.Height)}, in pixels"
                  + (placed.Instance.Container is not { } drawnIn || drawnIn.BaseClass.PinnedRole() == ComponentRole.Form
                      ? "."
                      : $". It is inside {placed.ContainerName}, as a control drawn there is, so Left and Top are measured from {placed.ContainerName}.")
                  + OutsideContainerNote(placed);
            return new AddControlResult(true, placed.Name, null, form, note, document.Project.Name, document.Name);
        });

        if (!spawned.Success || spawned.Form is null)
            return spawned with { Form = null };

        // PERSISTED, because until this it was not: nine controls were added through this tool and all nine
        // were lost when the IDE crashed, with the .frm on disk still holding a bare form. Its sibling
        // set_control_property saved on every call, so the pair disagreed about whether a designer edit was
        // durable, and the one that did not save is the one that creates things.
        //
        // On the UI thread: a save first publishes ApplyAllUnsavedChangesEvent, whose handler reads
        // AvaloniaEdit's Document.Text and throws off it, leaving the previous content to be written and
        // reported as success. (#334)
        // Before the save: an armed cancel is the route add_control's description offers for keeping the form
        // without a file, so a save it cancels is that outcome, not a failed save (#755).
        var cancel = HexIDE.IDE.ScriptedFileDialogs.WatchForCancel(
            OwnerModuleOf(spawned.Form)?.AbsolutePath ?? spawned.Form.AbsolutePath);
        try
        {
            // Through the owning module for a UserControl or PropertyPage, as set_control_property does. (#539)
            var rewrites = new HexIDE.Projects.SaveRewriteReport();
            var (written, refused) = await SaveQuietlyAsync(() =>
                OwnerModuleOf(spawned.Form) is { } owner
                    ? ctx.ProjectService.SaveModule(owner, false, interactive: false, rewrites: rewrites)
                    : ctx.ProjectService.SaveForm(spawned.Form, false, interactive: false, rewrites: rewrites));
            // The character is in text written earlier and never saved, since a new control brings none of its
            // own: the message quotes the line that holds it, which no read tool might otherwise show.
            writeAttempt.Written = written;
            if (refused is not null)
                return spawned with
                {
                    Success = false, Form = null, Note = null,
                    Error = cancel.After($"'{spawned.ControlName}' was added to the designer, but the file was NOT written. {refused.Message}"
                            + (refused is SourceEncodingRefusal
                                ? $" Once that text is changed, set_control_property or set_file_content writes the file, '{spawned.ControlName}' included."
                                : "")),
                };

            // A refusal must not come back as success. (#147) The control is real and in the designer --
            // saying otherwise would be its own wrong answer -- but the file on disk does not have it, and
            // a caller who is told "saved" will not find out until something else reads that file.
            return written
                ? spawned with { Form = null, Note = cancel.After(spawned.Note + " " + WriteLocationNote(spawned.Form.Owner, OwnerModuleOf(spawned.Form)?.AbsolutePath ?? spawned.Form.AbsolutePath) + recoveryNote + rewrites.Note) }
                : spawned with
                {
                    Success = false, Form = null, Note = null,
                    Error = cancel.After($"'{spawned.ControlName}' was added to the designer but NOT written: HexIDE cannot reproduce "
                            + "this form faithfully, so the copy on disk is unchanged. Undo the add or the designer "
                            + $"and the file will stay out of step."),
                };
        }
        catch (OperationCanceledException) when (cancel.Cancelled || cancel.Refused)
        {
            var kept = $"{spawned.Form.Name} still has no file: {cancel.HowAnswered}, so nothing "
                       + "was written. To write it, arm answer_next_file_dialog with a path and save the form, or make "
                       + "any other change that saves it, such as set_control_property.";
            return cancel.Refused
                ? spawned with { Success = false, Form = null, Note = null, Error = cancel.After($"'{spawned.ControlName}' was added to the designer, but {kept}") }
                : spawned with { Form = null, Note = spawned.Note is null ? kept : spawned.Note + " " + kept };
        }
        catch (Exception ex)
        {
            return spawned with
            {
                Success = false, Form = null, Note = null,
                Error = cancel.After($"'{spawned.ControlName}' was added to the designer but the save failed: {ToolFailures.WithoutProfile(ex.Message)}" + writeAttempt.FailureNote),
            };
        }
    }

    /// <summary>A sentence for a control that no longer lies inside its container, or "" when it does.</summary>
    private static string OutsideContainerNote(HexIDE.VisualDesigner.ComponentInstanceViewModel control)
    {
        if (control.LiesWithinContainer) return "";
        var bounds = control.ContainerBounds;
        // Twips passed as pixels start a control far off its container. One that starts inside and only runs past an
        // edge is what VB6's own designer draws at a container's edge (#2039), so the twips hint would mislead there.
        var startsOutside = control.Left >= bounds.Right || control.Top >= bounds.Bottom
                            || control.Left + control.Width <= bounds.Left || control.Top + control.Height <= bounds.Top;
        return $" It lies at least partly outside {control.ContainerName}, whose client area is "
               + $"{PropertyText.Display(bounds.Width)} × {PropertyText.Display(bounds.Height)} pixels, so part or all "
               + "of it will not be seen at run time."
               + (startsOutside ? " If these numbers came from a .frm or from VB6, they are twips: divide by 15." : "");
    }

    /// <summary>
    /// Why a tool that needs a paused program cannot answer, and what gets the caller there. The two cases
    /// need different moves and the refusal used to name neither, though get_debug_state tells them apart. (#683)
    /// </summary>
    private string NotPausedRefusal(string what) =>
        ctx.ProjectRunnerService.IsRunning
            ? $"The project is running, not paused, so {what}. break_program pauses it where it is, or "
              + "set_breakpoints on a line it will reach and it stops there."
            : NoEngineNote() is { } none
                ? $"No project is running, so {what}. {none}"
                : $"No project is running, so {what}. set_breakpoints on the line you want, then run_project; "
                  + "step_into starts it and breaks on the first statement.";

    /// <summary>The UserControl or PropertyPage module whose designer half this is, or null for a form.</summary>
    private ModuleDefinition? OwnerModuleOf(FormDefinition? form) =>
        form is null
            ? null
            : ctx.ProjectManager.LoadedProjects.SelectMany(p => p.Modules).FirstOrDefault(m => m.FormPart == form);

    [McpServerTool(Name = "invoke_format_command")]
    [Description("Refused during an in-box run; use stop_project first. Invokes a Format menu command on the active form designer, named by project and document in the reply, which lands as one undo step. " +
        "Commands: AlignLefts, AlignRights, AlignTops, AlignBottoms, AlignCentersH, AlignCentersV, " +
        "MakeSameWidth, MakeSameHeight, MakeSameSize, MakeHorizontalSpacingEqual, IncreaseHorizontalSpacing, " +
        "DecreaseHorizontalSpacing, RemoveHorizontalSpacing, MakeVerticalSpacingEqual, IncreaseVerticalSpacing, " +
        "DecreaseVerticalSpacing, RemoveVerticalSpacing, SizeToGrid, CenterHorizontally, CenterVertically. Align*, MakeSame* and spacing commands require 2 selected controls; SizeToGrid and Center* require 1. Below the minimum the reply refuses the command and explains how to select more with interact. The reply's 'note' says whether a step landed and names the selection it acted on; a command with nothing to act on changes nothing and says so.")]
    public async Task<MutateResult> InvokeFormatCommandAsync(string command, CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (DesignerRunRefusal() is { } runRefusal) return new MutateResult(false, runRefusal);
            if (ctx.DocumentDockService.ActiveDocument is not HexIDE.VisualDesigner.FormEditViewModel designer)
                return new MutateResult(false, "Active window is not a form designer");

            // One table for dispatch and for the refusal, so the names a refusal lists are the names that work.
            // The refusal used to send the caller back to the description, for a name one letter away. (#586)
            var entry = FormatCommands.FirstOrDefault(c => string.Equals(c.Name, command, StringComparison.OrdinalIgnoreCase));
            if (entry.Of is null)
            {
                var near = command.Length == 0 ? [] : FormatCommands
                    .Where(c => c.Name.StartsWith(command, StringComparison.OrdinalIgnoreCase)).Select(c => c.Name).ToList();
                return Naming(new MutateResult(false,
                    $"Unknown command '{command}'."
                    + (near.Count > 0 ? $" Did you mean {string.Join(" or ", near.Select(n => $"'{n}'"))}?" : "")
                    + $" Commands: {string.Join(", ", FormatCommands.Select(c => c.Name))}."), designer.OpenDocument);
            }

            var selected = designer.SelectedComponents.Count > 0
                ? designer.SelectedComponents.Select(c => c.Name).ToList()
                : designer.SelectedComponent is { } one ? [one.Name] : [];
            var selection = selected.Count == 0
                ? "no control is selected"
                : $"the selection is {string.Join(", ", selected)}"
                  + (designer.SelectedComponent is { } primary && selected.Count > 1 ? $", aligned to {primary.Name}" : "");
            var rule = $"'{entry.Name}' requires at least {entry.MinimumSelection} selected control"
                + (entry.MinimumSelection == 1 ? "" : "s");
            if (selected.Count < entry.MinimumSelection)
                return Naming(new MutateResult(false, $"{rule}; {selection}. Use interact with action 'select' on a control, "
                    + "then 'add_to_selection' on each additional control."), designer.OpenDocument);

            // A command with nothing to act on returns without a word, and so does one whose controls already
            // satisfy it, so whether a step landed is the only reliable sign that anything moved. (#655)
            var landed = false;
            void OnChanged() => landed = true;
            designer.UndoStack.Changed += OnChanged;
            try { entry.Of(designer)(); }
            finally { designer.UndoStack.Changed -= OnChanged; }

            return Naming(new MutateResult(true, null, landed
                ? $"Applied '{designer.UndoStack.UndoDescription}' as one undo step; {selection}."
                : $"Nothing changed, and no undo step was added: {selection}. {rule}; "
                  + "a selection that already satisfies the command is left as it is."), designer.OpenDocument);
        });
    }

    [McpServerTool(Name = "get_bookmarks")]
    [Description("Returns the bookmarked line numbers for a form or module, named by its own VB6 name in any loaded project (case does not matter). Lines are 1-based, as the gutter and every other line tool count them, and counted from the top of the file with its header included (a form's designer block, a class's header and the Attribute lines), as the code window numbers them. Pass `project` when a group holds two documents of one name; without it an ambiguous name is refused and the reply lists them. Empty array if none. A reply that lists lines gives them in its 'note' too, with their numbering. The reply's 'project' and 'document' name it as the IDE spells them, and 'uri' is the name a language server knows it by: its file: URI, or untitled:<project>/<name>.<ext> while it has no file, as get_diagnostics reports it.")]
    public async Task<BookmarksResult> GetBookmarksAsync(string name, string? project = null, CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var lookup = ResolveDocument(name, project);
            if (lookup.Document is not { } document)
                return new BookmarksResult(null, null, null, [], lookup.Error);

            var lines = HexIDE.IDE.MarkLineRules.BookmarksShown(ctx.BookmarkService.GetBookmarks(document));
            // The numbering said in the reply, as set_bookmarks says it: a session still holding this tool's description
            // from before #1245 reads lines counted from 0, and nothing else here would set it right (#1261).
            return new BookmarksResult(document.Project.Name, document.Name, DocumentWireName.For(document), lines, null,
                HexIDE.IDE.MarkLineRules.BookmarksNote(document.Display, lines));
        });
    }

    [McpServerTool(Name = "set_bookmarks")]
    [Description("Replaces all bookmarks for a form or module with the supplied 1-based line numbers, as the gutter and every other line tool count them, counted from the top of the file with its header included (a form's designer block, a class's header and the Attribute lines), as the code window numbers them. Named by its own VB6 name in any loaded project (case does not matter); pass `project` to say which when a group holds two of one name. Pass an empty array to clear them. A line the document does not have is refused, and so is a new bookmark on a line of the header or of a member's Attribute lines, which never run; then nothing is changed, and the reply says where the code starts. The note reports what the document holds afterwards, and 'project' and 'document' name it as the IDE spells them.")]
    public async Task<MutateResult> SetBookmarksAsync(string name, int[] lines, string? project = null, CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var lookup = ResolveDocument(name, project);
            if (lookup.Document is not { } document)
                return new MutateResult(false, lookup.Error);

            // Counted from 1 here and from 0 in the store (#571); MarkLineRules converts both ways.
            var (outside, toStore) = HexIDE.IDE.MarkLineRules.BookmarkRequest(
                HexIDE.IDE.DocumentContent.TextOf(document, CodeEditorOf(document)), document.Display, lines,
                ctx.BookmarkService.GetBookmarks(document));
            if (outside is not null)
                return Naming(new MutateResult(false, outside), document);

            ctx.BookmarkService.SetBookmarks(document, toStore);
            return Naming(new MutateResult(true, null, Held(document, HexIDE.IDE.MarkLineRules.BookmarksShown(ctx.BookmarkService.GetBookmarks(document)), "bookmark")), document);
        });
    }

    // ---- Debugger ----

    [McpServerTool(Name = "get_breakpoints")]
    [Description("Returns the breakpoint line numbers for a form or module, named by its own VB6 name in any loaded project (case does not matter). Lines are 1-based and counted from the top of the file with its header included (a form's designer block, a class's header and the Attribute lines), as the code window numbers them. Pass `project` when a group holds two documents of one name; without it an ambiguous name is refused and the reply lists them. Empty array if none. The optional conditions map gives each conditional line's expression, keyed by line number; it is absent when all breakpoints are unconditional. The note names conditional lines. A condition is a VB expression evaluated in the line's procedure each time it is reached, pausing when True. The reply's 'project' and 'document' name it as the IDE spells them, and 'uri' is the name a language server knows it by: its file: URI, or untitled:<project>/<name>.<ext> while it has no file, as get_diagnostics reports it. In an external debug session it reads the session's breakpoints, which set_breakpoints edits, and the note says what the adapter verified, moved or refused.")]
    public async Task<BreakpointsResult> GetBreakpointsAsync(string name, string? project = null, CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var lookup = ResolveDocument(name, project);
            if (lookup.Document is not { } document)
                return new BreakpointsResult(null, null, null, [], lookup.Error);

            // An external session's breakpoints are the editor's set for it, the one set_breakpoints edits (#4305).
            if (ctx.RootViewModel.ExternalDebugger is { IsActive: true } external && document.AbsolutePath is not null)
            {
                var uri = DocumentWireName.For(document);
                var points = external.GetBreakpoints(uri);
                var requested = points.Select(point => point.RequestedLine).ToArray();
                var externalConditions = requested
                    .Select(line => (Line: line, Condition: external.GetCondition(uri, line)))
                    .Where(pair => pair.Condition is not null)
                    .ToDictionary(pair => pair.Line, pair => pair.Condition!);
                return new BreakpointsResult(document.Project.Name, document.Name, uri, requested, null,
                    externalConditions.Count == 0 ? null : externalConditions, ExternalBreakpointNote(points));
            }

            var lines = ctx.BreakpointService.GetBreakpoints(document);
            var conditions = BreakpointConditions(document, lines);
            return new BreakpointsResult(document.Project.Name, document.Name, DocumentWireName.For(document),
                [.. lines], null, conditions, ConditionalLinesNote(conditions));
        });
    }

    [McpServerTool(Name = "set_breakpoints")]
    [Description("Replaces all breakpoints for a form or module with the supplied 1-based line numbers, counted from the top of the file with its header included (a form's designer block, a class's header and the Attribute lines), as the code window numbers them. Named by its own VB6 name in any loaded project (case does not matter); pass `project` to say which when a group holds two of one name. Pass an empty array to clear them. Optional `conditions` maps line numbers to expressions, e.g. {\"6\":\"i = 3\"} with lines [6]. Omitted keys keep existing conditions; explicit blank expressions clear them. Conditions are VB expressions evaluated in the line's procedure each time it is reached, pausing when True. A condition key absent from lines is refused with nothing changed. A line the document does not have is refused, and so is a new breakpoint on a line of the header or of a member's Attribute lines, which never run; then nothing is changed, and the reply says where the code starts. Takes effect immediately if that project is the one running. The note names conditions set or cleared and reports what the document holds afterwards, and 'project' and 'document' name it as the IDE spells them. In an external debug session it edits the session's breakpoints as the editor does, and the note reports what the adapter verified, moved or refused; condition syntax is the adapter's, and conditions it doesn't support are reported.")]
    public async Task<MutateResult> SetBreakpointsAsync(string name, int[] lines, string? project = null,
        [Description("Optional map from breakpoint line number to condition expression; keys must also appear in lines. Omitted keys keep old conditions; explicit blank expressions clear them.")] Dictionary<int, string>? conditions = null,
        CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var lookup = ResolveDocument(name, project);
            if (lookup.Document is not { } document)
                return new MutateResult(false, lookup.Error);

            if (OutsideDocument(document, lines, first: 1, "breakpoint", ctx.BreakpointService.GetBreakpoints(document)) is { } outside)
                return Naming(new MutateResult(false, outside, ctx.ProjectRunnerService.CodeEditNote()?.TrimStart()), document);

            if (conditions is not null)
            {
                var missing = conditions.Keys.Where(line => !lines.Contains(line)).Order().ToArray();
                if (missing.Length > 0)
                    return Naming(new MutateResult(false,
                        $"Condition line(s) {string.Join(", ", missing)}: not a breakpoint in lines. Nothing changed."), document);
            }

            if (ctx.RootViewModel.ExternalDebugger is { IsActive: true } external)
            {
                if (document.AbsolutePath is null)
                    return Naming(new MutateResult(false, "The document must be saved before setting external breakpoints."), document);
                var uri = DocumentWireName.For(document);
                var failures = new List<string>();
                void Failed(string message) => failures.Add(message);
                external.Failed += Failed;
                try { await external.ReplaceBreakpointsAsync(uri, lines, conditions); }
                catch (Exception exception) { return Naming(new MutateResult(false, exception.Message), document); }
                finally { external.Failed -= Failed; }
                if (!external.CanEditBreakpoints) return Naming(new MutateResult(false, "External session ended before breakpoint replacement completed."), document);
                var points = external.GetBreakpoints(uri);
                var externalNote = ExternalBreakpointNote(points);
                if (!external.SupportsConditionalBreakpoints && lines.Any(line => external.GetCondition(uri, line) is not null))
                    externalNote += " The adapter does not support conditions; these breakpoints are unconditional in this session.";
                if (ctx.ProjectRunnerService.CodeEditNote()?.Trim() is { } codeEditNote)
                    externalNote += " " + codeEditNote;
                return Naming(new MutateResult(failures.Count == 0, failures.Count == 0 ? null : string.Join(" ", failures), externalNote), document);
            }

            var changes = new List<string>();
            ctx.BreakpointService.SetDocument(document, lines);
            if (conditions is not null)
                foreach (var (line, condition) in conditions.OrderBy(pair => pair.Key))
                {
                    var old = ctx.BreakpointService.GetCondition(document, line);
                    ctx.BreakpointService.SetCondition(document, line, condition);
                    if (string.IsNullOrWhiteSpace(condition))
                    {
                        // A blank for a line that had no condition changes nothing, so it is not reported as a clear.
                        if (old is not null) changes.Add($"Cleared line {line}'s condition \"{old}\".");
                    }
                    else
                        changes.Add($"Set line {line}'s condition \"{condition}\".");
                }
            var held = ctx.BreakpointService.GetBreakpoints(document);
            var note = string.Join(" ", new[] { Held(document, held, "breakpoint"),
                ConditionalLinesNote(BreakpointConditions(document, held)), string.Join(" ", changes),
                ctx.ProjectRunnerService.CodeEditNote()?.Trim() }.Where(part => !string.IsNullOrEmpty(part)));
            return Naming(new MutateResult(true, null, note), document);
        });
    }

    private Dictionary<int, string>? BreakpointConditions(DocumentIdentity document, IReadOnlyList<int> lines)
    {
        var conditions = new Dictionary<int, string>();
        foreach (var line in lines)
            if (ctx.BreakpointService.GetCondition(document, line) is { } condition)
                conditions[line] = condition;
        return conditions.Count == 0 ? null : conditions;
    }

    private static string? ConditionalLinesNote(Dictionary<int, string>? conditions) =>
        conditions is null ? null : $"Conditional breakpoint lines: {string.Join(", ", conditions.Keys)}.";

    [McpServerTool(Name = "clear_all_breakpoints")]
    [Description("Removes every breakpoint the IDE holds, in EVERY loaded project rather than only the startup one. With a group open that is more than it sounds; to clear one document, call set_breakpoints with an empty array. The reply's 'note' says how many breakpoints were cleared, in how many documents. In an external debug session it clears the session's breakpoints through the adapter instead.")]
    public async Task<MutateResult> ClearAllBreakpointsAsync(CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (ctx.RootViewModel.ExternalDebugger is { IsActive: true } external)
            {
                var failures = new List<string>();
                void Failed(string message) => failures.Add(message);
                external.Failed += Failed;
                try
                {
                    await external.ClearAllBreakpointsAsync();
                    if (!external.CanEditBreakpoints) return new MutateResult(false, "External session ended before breakpoint clearing completed.");
                    return failures.Count == 0
                        ? new MutateResult(true, null, "External breakpoint set is empty.")
                        : new MutateResult(false, string.Join(" ", failures), "The adapter refused to clear its breakpoints; unverified rows remain in the editor.");
                }
                catch (Exception exception) { return new MutateResult(false, exception.Message); }
                finally { external.Failed -= Failed; }
            }
            var before = ctx.BreakpointService.All();
            var lines = before.Values.Sum(l => l.Count);
            ctx.BreakpointService.ClearAll();
            return new MutateResult(true, null, lines == 0
                ? "There were no breakpoints to clear."
                : $"Cleared {lines} breakpoint{(lines == 1 ? "" : "s")} in {before.Count} document{(before.Count == 1 ? "" : "s")}.");
        });
    }

    [McpServerTool(Name = "break_program")]
    [Description("Pauses the running project immediately while idle, otherwise at the next executed statement (VB6 Break / Ctrl+Break). External sessions send the command to the debug adapter and report its next stop (source file path and line), running or ended after up to 2 s; adapter refusals report the message and whether inspection was kept. Error if not running or already paused. The reply's 'note' gives where it paused (the module and the line, counted from the top of the file as the code window numbers it) or says there is no current statement when paused between events.")]
    public async Task<MutateResult> BreakProgramAsync(CancellationToken ct)
    {
        var (refused, outcome) = await StartAndAwaitStopAsync(() =>
        {
            if (!ctx.ProjectRunnerService.CanBreakProject)
                return Answered(new MutateResult(false, ctx.ProjectRunnerService.IsRunning ? "Already paused" : NothingRunning("No project is running")));
            ctx.ProjectRunnerService.BreakCurrentProject();
            return Answered(null);
        }, StepReplyWait, ct, externalControl: true);
        if (refused is not null)
            return refused;

        return WithPrinted(new MutateResult(true, null, (outcome.Stop is { } at
            ? PausedAt(at)
            : outcome.Running
                ? "Break requested, and no statement has run since: the program is waiting for an event, and pauses "
                  + "at the next statement that runs."
                : "The program ended.") + RaisedNote(outcome)));
    }

    [McpServerTool(Name = "continue_program")]
    [Description("Resumes a paused project (VB6 Continue / F5 in break mode). External sessions send the command to the debug adapter and report its next stop (source file path and line), running or ended after up to 2 s; adapter refusals report the message and whether inspection was kept. Error if not currently paused. The reply's 'note' says, after up to 2 s, whether it paused again (with the module and the line, counted from the top of the file as the code window numbers it), is running, or ended. A failed breakpoint condition still pauses; note names the condition and evaluation error, excluded from printed.")]
    public async Task<MutateResult> ContinueProgramAsync(CancellationToken ct)
    {
        var (refused, outcome) = await StartAndAwaitStopAsync(() =>
        {
            if (!ctx.ProjectRunnerService.CanContinueProject)
                return Answered(new MutateResult(false, NoEngineNote() is { } none ? $"No project is running. {none}" : "Project is not paused"));
            ctx.ProjectRunnerService.ContinueProject();
            return Answered(null);
        }, RunReplyWait, ct, externalControl: true);
        if (refused is not null)
            return refused;

        return WithPrinted(new MutateResult(true, null, (outcome.Stop is { } at
            ? PausedAt(at)
            : outcome.Running ? $"Running; no pause within {RunReplyWait.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} s." : "The program ended.")
            + FinishedNote(outcome) + RaisedNote(outcome)));
    }

    // The handlers paused or held when the program was continued that ran to their end, which "Running" alone left to be
    // inferred (#2720).
    private static string FinishedNote(RunOutcome outcome) =>
        outcome.Finished is { Count: > 0 } finished
            ? $" {string.Join(", ", finished.Take(finished.Count - 1))}{(finished.Count > 1 ? " and " : "")}{finished[^1]} finished."
            : "";

    /// <summary>How long a reply waits for a start that takes time, as one that launches a process does, before saying so.</summary>
    internal TimeSpan StartReplyWait { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How long a step's reply waits for the pause it causes before saying the program is still going.</summary>
    private static readonly TimeSpan StepReplyWait = TimeSpan.FromSeconds(2);

    /// <summary>How long a run or continue waits for a pause (a breakpoint, a Stop) before saying it is running.</summary>
    private static readonly TimeSpan RunReplyWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// What a run-control tool's start led to: the pause it caused, if one came within the wait; whether the
    /// program is still running; and a run-time error raised since, as its message reads on one line.
    /// </summary>
    private readonly record struct RunOutcome(StoppedInfo? Stop, bool Running, string? NewError,
        IReadOnlyList<string>? Finished = null);

    /// <summary>
    /// Runs <paramref name="startOnUi"/> on the UI thread and waits up to <paramref name="wait"/> for the pause it
    /// causes. The run-control tools replied before anything had happened, so a caller could not tell a run that
    /// hit a breakpoint from one that was running or one that had already failed (#655).
    /// </summary>
    /// <remarks>
    /// Subscribed to <c>Stopped</c> before the start, so a pause that lands at once is not missed; and it waits for
    /// THAT pause rather than reading the state, which straight after a step still shows the previous one.
    /// <paramref name="startOnUi"/> returns a refusal, or null once it has started something.
    /// </remarks>
    private async Task<(MutateResult? Refused, RunOutcome Outcome)> StartAndAwaitStopAsync(
        Func<Task<MutateResult?>> startOnUi, TimeSpan wait, CancellationToken ct, bool externalControl = false)
    {
        var externalReply = await Dispatcher.UIThread.InvokeAsync<Task<MutateResult>?>(() =>
            ctx.RootViewModel.ExternalDebugger is { IsActive: true } external
                ? externalControl
                    ? AwaitExternalStopAsync(external, startOnUi, wait, ct)
                    : Task.FromResult(new MutateResult(false, ctx.Localization.GetString("Str.Debug.External.Unsupported")))
                : null);
        if (externalReply is not null)
            return (await externalReply, default);

        var response = new TaskCompletionSource<(StoppedInfo? Stop, ResumeRefusal? Refusal)>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnStopped(StoppedInfo info) => response.TrySetResult((info, null));
        void OnResumeRefused(ResumeRefusal refusal) => response.TrySetResult((null, refusal));
        int? errorBefore = null;
        IProgramActivity? pump = null;
        IReadOnlyCollection<object> liveBefore = [];
        bool subscribed = false;

        try
        {
            var refused = await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (ctx.RootViewModel.ExternalDebugger?.IsActive == true)
                    return new MutateResult(false, ctx.Localization.GetString("Str.Debug.External.Unsupported"));
                errorBefore = ctx.RootViewModel.RuntimeErrors.Last?.Sequence;
                pump = UiAutomationDriver.RunningPump();
                liveBefore = [.. pump?.Live ?? []];
                ctx.DebugController.Stopped += OnStopped;
                ctx.DebugController.ResumeRefused += OnResumeRefused;
                subscribed = true;
                return await startOnUi();
            });
            if (refused is not null)
                return (refused, default);

            var (stop, rejection) = await Task.WhenAny(response.Task, Task.Delay(wait, ct)) == response.Task
                ? await response.Task
                : default;
            if (rejection is not null)
            {
                var location = string.IsNullOrEmpty(rejection.Module) ? "" : " at " + rejection.Module;
                if (rejection.Line > 0)
                    location += (location.Length == 0 ? " at line " : " line ") + rejection.Line;
                return (new MutateResult(false, rejection.Reason, $"The program is still paused{location}."), default);
            }
            var (running, error, finished) = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                var last = ctx.RootViewModel.RuntimeErrors.Last;
                return (ctx.ProjectRunnerService.IsRunning,
                        last is { } raised && raised.Sequence != errorBefore
                            ? System.Text.RegularExpressions.Regex.Replace(raised.Message, @"\s+", " ").Trim()
                              + (raised.Where is { } where ? $" (in {where.Module}, line {where.Line})" : "")
                            : null,
                        pump?.FinishedSince(liveBefore));
            });
            return (null, new RunOutcome(stop, running, error, finished));
        }
        finally
        {
            if (subscribed)
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    ctx.DebugController.Stopped -= OnStopped;
                    ctx.DebugController.ResumeRefused -= OnResumeRefused;
                });
        }
    }

    /// <summary>What a call that starts nothing itself answers at once.</summary>
    private static Task<MutateResult?> Answered(MutateResult? result) => Task.FromResult(result);

    // Subscribe before the menu route starts: an adapter can stop before its command reply arrives.
    private static async Task<MutateResult> AwaitExternalStopAsync(HexIDE.Debugging.ExternalDebugService external,
        Func<Task<MutateResult?>> start, TimeSpan wait, CancellationToken ct, Func<string>? stoppedNote = null)
    {
        var before = external.Stop;
        var inspection = external.Frames;
        string? failure = null;
        string? held = null;
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed()
        {
            if (!external.IsActive || external.State is HexIDE.Dap.DapSessionState.Ended or HexIDE.Dap.DapSessionState.Faulted
                || held is not null || external.IsAskingBeforeResume
                || !external.IsBusy && !external.RunToCursorPending && (failure is not null ||
                external.Stop is not null && external.Stop != before && external.Frames.Count > 0 &&
                (external.Stop.Reason != "exception" || external.Error is not null)))
                completed.TrySetResult();
        }
        void Failed(string message) { failure = message; Changed(); }
        // A launch that applies saved edits (#7616): a resume its gate held sends nothing, and one waiting on the developer's
        // answer is reported while it waits, not after the reply's wait has run out.
        void Notice(string line, bool wasHeld) { if (wasHeld) { held = line; Changed(); } }
        external.Changed += Changed;
        external.Failed += Failed;
        external.EditsRefused += Failed;
        external.ResumeNotice += Notice;
        try
        {
            if (await start() is { } refused) return refused;
            Changed();
            await Task.WhenAny(completed.Task, Task.Delay(wait, ct));
            ct.ThrowIfCancellationRequested();
            if (held is not null)
                return new MutateResult(false, held, "Still paused where it was: the resume was held, and nothing was sent"
                    + " to the debug adapter. Immediate has the same line.");
            if (external.IsAskingBeforeResume)
                return new MutateResult(false, "Not resumed yet: a security prompt is open, asking the person whether to run code"
                    + " that came from outside this computer.", "Still paused. This session's launch applies saved edits, so the"
                    + " resume first saves the modules edited at this stop, and some came from outside this computer. Whether to"
                    + " run it is their security decision. If they allow it, the modules are saved and the program resumes by"
                    + " itself; if they decline, nothing is saved and it stays paused. get_debug_state says which.");
            var frame = external.Frames.FirstOrDefault();
            var location = frame.ValueKind == System.Text.Json.JsonValueKind.Object &&
                frame.TryGetProperty("source", out var source) && source.ValueKind == System.Text.Json.JsonValueKind.Object && source.TryGetProperty("path", out var path) &&
                frame.TryGetProperty("line", out var line)
                    ? $"{path.GetString()} line {line.GetInt32()}" : null;
            var state = !external.IsActive || external.State is HexIDE.Dap.DapSessionState.Ended or HexIDE.Dap.DapSessionState.Faulted
                ? "The program ended."
                : external.Stop is not null && (external.Stop != before || failure is not null)
                    ? location is not null
                        ? $"Paused at {location} ({external.Stop.Reason})." + (external.Error is { } error ? $" The debugger said: {error.Text}" : "")
                        : "Paused; the adapter supplied no source location."
                    : $"Running; no pause within {wait.TotalSeconds:0} s.";
            return failure is null ? new MutateResult(true, null, state +
                (external.Stop is not null && external.Stop != before ? stoppedNote?.Invoke() : ""))
                : new MutateResult(false, failure, state + (external.Stop is not null && before is not null && ReferenceEquals(external.Frames, inspection)
                    ? " The stopped inspection was kept." : " Inspection follows the adapter's current state."));
        }
        finally
        {
            external.Changed -= Changed;
            external.Failed -= Failed;
            external.EditsRefused -= Failed;
            external.ResumeNotice -= Notice;
        }
    }

    private string PausedAt(StoppedInfo at) => at.HasStatement
        ? $"Paused at {ctx.ProjectRunnerService.RunningProject?.Name}/{at.Module} line {at.Line} ({at.Reason})." + ConditionFailureNote(at)
        : "Paused with no current statement (Pause).";

    private static string ConditionFailureNote(StoppedInfo? at) => at is { ConditionError: { } error } stop
        ? $" Breakpoint condition '{stop.ConditionExpression}' on line {stop.Line} couldn't be evaluated: {error}." : "";

    /// <summary>A successful run, step, break or stop reply with what the program printed since its run began or a reply
    /// last reported it, in 'printed', and its note saying how much or that there was none (#2531).</summary>
    private static MutateResult WithPrinted(MutateResult result)
    {
        var (printed, note) = ProgramPrinted.Report(ProgramPrinted.Shared.Take());
        return result with { Note = result.Note + note, Printed = printed };
    }

    private static string RaisedNote(RunOutcome outcome) =>
        outcome.NewError is { } error ? $" It raised {error}; get_last_runtime_error has it." : "";

    // A step with nothing running, which a contributed launch starts. Its reply is a step's where the program stopped, and run_project's
    // where it hasn't come to that.
    private async Task<MutateResult> StepFromStartAsync(HexIDE.Debugging.ExternalDebugService external, string name, Action start,
        CancellationToken ct)
    {
        MutateResult? refused = null;
        var began = false;
        var reply = await AwaitExternalStopAsync(external, async () =>
        {
            refused = await StartFailureAsync(start, ct);
            began = external.IsActive;
            return refused;
        }, LaunchReplyWait, ct);
        if (refused is not null || external.Stop is not null) return reply;
        // The adapter's fault can reach the state before the start reports it.
        var failure = reply.Error
            ?? (external.State == DapSessionState.Faulted ? external.SessionFaultMessage ?? "The debug session faulted." : null);
        if (failure is not null)
            return new MutateResult(false, $"'{name}' failed to run. {failure}");
        if (external.IsActive && external.State == DapSessionState.Starting)
            return new MutateResult(true, null, $"'{name}' is still starting. get_debug_state says where it is.");
        return began ? reply : new MutateResult(false, $"'{name}' hasn't started yet. get_debug_state says when it has.");
    }

    /// <summary>Starts a step and replies with where it paused.</summary>
    /// <remarks>
    /// A statement that takes longer than <see cref="StepReplyWait"/> is reported as still running, which is also
    /// what stepping out of an outermost event handler looks like: the program then waits for the next event.
    /// </remarks>
    private async Task<MutateResult> StepAndReportAsync(Func<bool> can, Action start, CancellationToken ct)
    {
        var outside = await Dispatcher.UIThread.InvokeAsync<Task<MutateResult>?>(() =>
        {
            var service = ctx.ProjectRunnerService;
            if (service.IsRunning) return null;
            if (service.GetStartupRunners() is { Asks: true })
                return Task.FromResult(new MutateResult(false, "This project runs more than one way, and F8 would ask which. Choose one "
                    + "under Run/F5 Runs with invoke_menu_item, then step again. Nothing was started."));
            var (launch, refusal) = service.StepFromIdle;
            if (refusal is not null)
                return Task.FromResult(new MutateResult(false, refusal));
            if (launch is null || ctx.RootViewModel.ExternalDebugger is not { } external) return null;
            ctx.RootViewModel.RuntimeErrors.Clear();
            return StepFromStartAsync(external, RunnerQuestion.NameOf(launch, ctx.Localization), start, ct);
        });
        if (outside is not null)
            return await outside;

        var (refused, outcome) = await StartAndAwaitStopAsync(
            async () => can() ? DialogInTheWay() is { } inTheWay ? new MutateResult(false, inTheWay) : await StartFailureAsync(start, ct) : new MutateResult(false,
                ctx.RootViewModel.ExternalDebugger?.IsActive == true
                    ? "The external session must be paused and the adapter ready before stepping."
                    : WhyNoStart("No project to step — load a project first")),
            StepReplyWait, ct, externalControl: true);
        if (refused is not null)
            return refused;

        return WithPrinted(new MutateResult(true, null, (outcome.Stop is { } at
            ? PausedAt(at)
            : outcome.Running
                ? $"Still running {StepReplyWait.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} s after the step began: the statement has not "
                  + "finished, or the program is waiting for its next event. get_debug_state says where it breaks."
                : "The program ended before it reached another statement.") + RaisedNote(outcome)));
    }

    [McpServerTool(Name = "step_into")]
    [Description("Step Into (F8): from design mode, starts the project and breaks at the first executed statement; a debugger an add-in brings starts it when F5 would, if it can stop there; while paused, executes the next statement and breaks (descending into any called Sub/Function); while running, breaks at the next statement. From idle break mode, or after stepping off an outermost handler, it waits for the next event and stops at its declaration before any statement. External sessions send the command to the debug adapter and report its next stop (source file path and line), running or ended after up to 2 s; adapter refusals report the message and whether inspection was kept. The reply's 'note' says where it paused (module, line counted from the top of the file as the code window numbers it, and reason) or, when no pause comes within 2 s, whether the program is still running or has ended. A failed breakpoint condition still pauses; note names the condition and evaluation error, excluded from printed.")]
    public Task<MutateResult> StepIntoAsync(CancellationToken ct) =>
        StepAndReportAsync(() => ctx.ProjectRunnerService.CanStepIntoProject, () => ctx.ProjectRunnerService.StepIntoProject(), ct);

    [McpServerTool(Name = "step_over")]
    [Description("Step Over (Shift+F8): while paused, executes the next statement and breaks in the SAME frame — a called Sub/Function runs to completion without descending (unlike step_into). On a non-call statement it behaves like step_into. From idle, starts the project and breaks at the first statement. The reply's 'note' says where it paused (module, line counted from the top of the file as the code window numbers it, and reason) or, when no pause comes within 2 s, whether the program is still running or has ended. External sessions send the command to the debug adapter and report its next stop (source file path and line), running or ended after up to 2 s; adapter refusals report the message and whether inspection was kept. A failed breakpoint condition still pauses; note names the condition and evaluation error, excluded from printed.")]
    public Task<MutateResult> StepOverAsync(CancellationToken ct) =>
        StepAndReportAsync(() => ctx.ProjectRunnerService.CanStepOverProject, () => ctx.ProjectRunnerService.StepOverProject(), ct);

    [McpServerTool(Name = "step_out")]
    [Description("Step Out (Ctrl+Shift+F8): while paused, runs the rest of the current procedure and breaks at the statement in the CALLER after it returns. External sessions send the command to the debug adapter and report its next stop (source file path and line), running or ended after up to 2 s; adapter refusals report the message and whether inspection was kept. Stepping out of the outermost frame runs that event/procedure to completion. From idle it starts the project (like Step Into); while running it requests a pause. The reply's 'note' says where it paused (module, line counted from the top of the file as the code window numbers it, and reason) or, when no pause comes within 2 s, whether the program is still running or has ended. A failed breakpoint condition still pauses; note names the condition and evaluation error, excluded from printed.")]
    public Task<MutateResult> StepOutAsync(CancellationToken ct) =>
        StepAndReportAsync(() => ctx.ProjectRunnerService.CanStepOutProject, () => ctx.ProjectRunnerService.StepOutProject(), ct);

    [McpServerTool(Name = "run_to_cursor")]
    [Description("Run To Cursor (Ctrl+F8): run until (module, 1-based line, counted from the top of the file with its header included (a form's designer block, a class's header and the Attribute lines), as the code window numbers them) then break — a one-shot temporary breakpoint. While paused it continues to the target; while running it arms the target; from idle it starts the project and runs to the target (a real breakpoint hit first stays paused there; continue proceeds toward the target). The reply's 'note' says where it paused or, within 2 s, that it has not got there yet, and 'project' and 'document' name the target's document as the IDE spells them. Pass `project` when a group holds two documents of one name; without it an ambiguous name is refused and the reply lists them. A stopped external session requires a saved target document: it adds a temporary adapter breakpoint and continues, removing the temporary line at the next stop (wherever it stops), session end or failure. An unverified or moved target is refused without continuing; the reply gives the adapter reason. External replies report the actual top frame file and line, running or ended, and say when the stop was before the target. A failed breakpoint condition still pauses; note names the condition and evaluation error, excluded from printed.")]
    public async Task<MutateResult> RunToCursorAsync(string module, int line, string? project = null, CancellationToken ct = default)
    {
        DocumentIdentity? externalDocument = null;
        var externalReply = await Dispatcher.UIThread.InvokeAsync<Task<MutateResult>?>(() =>
        {
            if (ctx.RootViewModel.ExternalDebugger is not { IsActive: true } external) return null;
            return AwaitExternalStopAsync(external, () =>
            {
                if (!ctx.ProjectRunnerService.CanRunToCursor)
                    return Answered(new MutateResult(false, "The external session must be paused and the adapter ready before Run To Cursor."));
                var lookup = ResolveDocument(module, project);
                if (lookup.Document is not { } document) return Answered(new MutateResult(false, lookup.Error));
                externalDocument = document;
                if (OutsideDocument(document, [line], first: 1, "line") is { } outside)
                    return Answered(Naming(new MutateResult(false, outside), document));
                if (document.AbsolutePath is null)
                    return Answered(Naming(new MutateResult(false, "The target document must be saved so the adapter can address its source file."), document));
                ctx.ProjectRunnerService.RunToCursorProject(document, line);
                return Answered(null);
            }, StepReplyWait, ct, () => external.CurrentLocation is { } at &&
                (at.Line != line || !HexIDE.Debugging.SourcePaths.SameSourcePath(at.Uri, externalDocument?.AbsolutePath))
                    ? $" Stopped before reaching the cursor target ({externalDocument?.Display} line {line}); the temporary breakpoint was removed."
                    : "");
        });
        if (externalReply is not null) return Naming(await externalReply, externalDocument);
        string? target = null;
        DocumentIdentity? named = null;
        var (refused, outcome) = await StartAndAwaitStopAsync(async () =>
        {
            if (!ctx.ProjectRunnerService.CanRunToCursor)
                return Naming(new MutateResult(false, WhyNoStart("No project to run — load a project first")), named);

            var lookup = ResolveDocument(module, project);
            if (lookup.Document is not { } document)
                return new MutateResult(false, lookup.Error);
            named = document;

            // A line the module does not have can never be reached, so the run would be a plain run under a
            // note naming a target that does not exist. Refused before anything starts, as set_breakpoints
            // refuses one (#569, #591).
            if (OutsideDocument(document, [line], first: 1, "line") is { } outside)
                return Naming(new MutateResult(false, outside), document);

            if (DialogInTheWay() is { } inTheWay)
                return Naming(new MutateResult(false, inTheWay), document);

            target = $"{document.Display} line {line}";
            return await StartFailureAsync(() => ctx.ProjectRunnerService.RunToCursorProject(document, line), ct);
        }, StepReplyWait, ct);
        if (refused is not null)
            return Naming(refused, named);

        return WithPrinted(Naming(new MutateResult(true, null, (outcome.Stop is { } at
            ? PausedAt(at)
            : outcome.Running
                ? $"Running to {target}; not reached within {StepReplyWait.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} s. get_debug_state says when it is."
                : $"The program ended without reaching {target}.") + RaisedNote(outcome)), named));
    }

    [McpServerTool(Name = "set_next_statement")]
    [Description("Set Next Statement (Ctrl+F9): move the execution point to (module, 1-based line, counted from the top of the file with its header included (a form's designer block, a class's header and the Attribute lines), as the code window numbers them) WITHOUT running the statements in between — the next step_into/continue executes from there. External sessions send the command to the debug adapter and report its next stop (source file path and line), running or ended after up to 2 s; adapter refusals report the message and whether inspection was kept. External Set Next Statement requires gotoTargets support and a saved target document; pass the module name, not the source path returned by get_debug_state. For the interpreter, only while paused, and only to a TOP-LEVEL statement of the currently paused procedure (a target nested inside an If/For/Do/Select block, or a move while paused inside such a block, is refused — a tree-walker limit, not VB6's). Returns an error result if refused. The reply's 'note' names the new next statement, and 'project' and 'document' name its document as the IDE spells them. Pass `project` when a group holds two documents of one name; without it an ambiguous name is refused and the reply lists them.")]
    public async Task<MutateResult> SetNextStatementAsync(string module, int line, string? project = null, CancellationToken ct = default)
    {
        DocumentIdentity? externalDocument = null;
        var externalReply = await Dispatcher.UIThread.InvokeAsync<Task<MutateResult>?>(() =>
        {
            if (ctx.RootViewModel.ExternalDebugger is not { IsActive: true } external)
                return null;
            if (!external.SupportsSetNextStatement)
                return Task.FromResult(new MutateResult(false, ctx.Localization.GetString("Str.Debug.External.Unsupported")));
            return AwaitExternalStopAsync(external, () =>
            {
                if (!ctx.ProjectRunnerService.CanContinueProject)
                    return Answered(new MutateResult(false, "Project is not paused or the adapter is busy"));
                var lookup = ResolveDocument(module, project);
                if (lookup.Document is not { } document)
                    return Answered(new MutateResult(false, lookup.Error));
                externalDocument = document;
                if (OutsideDocument(document, [line], first: 1, "line") is { } outside)
                    return Answered(Naming(new MutateResult(false, outside), document));
                if (document.AbsolutePath is not { } path)
                    return Answered(Naming(new MutateResult(false, "The target document must be saved so the adapter can address its source file."), document));
                _ = external.SetNextStatementAsync(new Uri(System.IO.Path.GetFullPath(path)).AbsoluteUri, line);
                return Answered(null);
            }, StepReplyWait, ct);
        });
        if (externalReply is not null) return Naming(await externalReply, externalDocument);
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            // An external session is not the interpreter's run, so the check below would answer "No project is
            // running" straight after get_debug_state said Paused (#2966).
            if (ctx.RootViewModel.ExternalDebugger?.IsActive == true)
                return Naming(new MutateResult(false, ctx.Localization.GetString("Str.Debug.External.Unsupported")), externalDocument);
            var lookup = ResolveDocument(module, project);
            if (lookup.Document is not { } document)
                return new MutateResult(false, lookup.Error);
            if (OutsideDocument(document, [line], first: 1, "line") is { } outside)
                return Naming(new MutateResult(false, outside), document);

            // Scoped to the run, because the controller is told a bare name and a group's other project may
            // hold a module called the same thing — which would move the execution point of the running
            // project to a line of a document that is not executing.
            if (ctx.ProjectRunnerService.RunningProject is not { } running)
                return Naming(new MutateResult(false, NothingRunning("No project is running")), document);
            if (!document.IsIn(running))
                return Naming(new MutateResult(false,
                    $"{document.Display} is not in the running project ('{running.Name}')"), document);

            var (moved, editRefused) = ctx.ProjectRunnerService.SetNextStatementProject(document, line);
            return Naming(moved
                ? new MutateResult(true, null, $"Next statement is {document.Display} line {line}.")
                : new MutateResult(false, editRefused ? "The engine refused the edit. See Immediate for its reason."
                    : "Refused — must be paused, and the target must be a top-level statement of the paused procedure (not nested in a block)"), document);
        });
    }

    [McpServerTool(Name = "get_debug_state")]
    [DescribesEnum(typeof(DebugState))]
    [DescribesEnum(typeof(StopReason))]
    [DescribesEnum(typeof(HexIDE.Dap.DapSessionState), "Created", "Stopped")]
    [Description("Returns the current or most recent session's debug state. Interpreter states: Running/Paused/Stopped. External states: Starting/Running/Paused (adapter Stopped)/Ended/Faulted; running is true only for Starting, Running or Paused, even during adapter cleanup. When paused, module and 1-based line locate the break, counted from the file top, header included, as the code window numbers it. Interpreter module is a module name and project names its running project. External module is the adapter's source file path, project is absent; set_next_statement takes a module name, not that path. stopReason is Breakpoint (breakpoint or Run To Cursor), Watch (a break watch), Step (step completed), StopStatement (VB6 Stop), Assertion (failed Debug.Assert), Pause (requested break), or RuntimeError (an unhandled error, or a compile error met during the run, Debug chosen). External reasons map breakpoint/function breakpoint to Breakpoint, data breakpoint to Watch, step/goto to Step, pause to Pause, exception to RuntimeError; unknown reasons give null. adapterStopReason retains the external adapter's raw reason. Both reasons are null unless Paused. At an external stop on an error, 'error' is what the debugger says of it, once it has said it. Idle Break has null module and line; note says there is no current statement. 'note' says when no run engine runs the startup project. A failed breakpoint condition still pauses; note names the condition and evaluation error, excluded from printed.")]
    public async Task<DebugStateResult> GetDebugStateAsync(CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (AskingToStartAdapter is { } asking)
                return new DebugStateResult(false, nameof(DebugState.Stopped), null, null, null,
                    Note: "Start External Debug Session hasn't started anything yet: " + AskingToStartAdapterReply(asking));
            if (ctx.RootViewModel.ExternalDebugger is { HasSessionResult: true } external)
            {
                var paused = external.State == HexIDE.Dap.DapSessionState.Stopped;
                var reason = paused ? external.Stop?.Reason : null;
                var mapped = reason switch
                {
                    "breakpoint" or "function breakpoint" => StopReason.Breakpoint,
                    "data breakpoint" => StopReason.Watch,
                    "step" or "goto" => StopReason.Step,
                    "pause" => StopReason.Pause,
                    "exception" => StopReason.RuntimeError,
                    _ => (StopReason?)null,
                };
                var frame = paused ? external.Frames.FirstOrDefault() : default;
                return new DebugStateResult(
                    external.State is HexIDE.Dap.DapSessionState.Starting or HexIDE.Dap.DapSessionState.Running
                        or HexIDE.Dap.DapSessionState.Stopped,
                    paused ? "Paused" : external.State.ToString(), mapped?.ToString(),
                    frame.ValueKind == System.Text.Json.JsonValueKind.Object && frame.TryGetProperty("source", out var source)
                        && source.TryGetProperty("path", out var path) ? path.GetString() : null,
                    frame.ValueKind == System.Text.Json.JsonValueKind.Object ? frame.GetProperty("line").GetInt32() : null,
                    AdapterStopReason: reason, Error: external.Error?.Text, Note: ctx.ProjectRunnerService.CodeEditNote()?.TrimStart());
            }
            var stop = ctx.DebugController.CurrentStop;
            // A controller that has no session reads Running until its first run ends: it starts there so the
            // headless interpreter path needs no Reset(). That is the controller's business, not the IDE's, and
            // reporting it gave {"running":false,"state":"Running"} on every freshly launched IDE (#590).
            var state = ctx.DebugController.IsSessionActive ? ctx.DebugController.State : DebugState.Stopped;
            return new DebugStateResult(
                ctx.ProjectRunnerService.IsRunning,
                state.ToString(),
                stop?.Reason.ToString(),
                stop is { HasStatement: true } location ? location.Module : null,
                stop is { HasStatement: true } position ? position.Line : null,
                // The module is a bare name, and a group may hold two of it: the running project says which.
                stop is null ? null : ctx.ProjectRunnerService.RunningProject?.Name,
                // The note is written to follow another sentence; standing alone, it starts with no space.
                Note: !ctx.ProjectRunnerService.Starting.IsCompleted ? "The program is still starting."
                    : stop is { HasStatement: false } ? "Paused with no current statement." + ctx.ProjectRunnerService.CodeEditNote()
                    : stop is { ConditionError: not null }
                    ? ConditionFailureNote(stop).TrimStart() + ctx.ProjectRunnerService.CodeEditNote()
                    : ctx.ProjectRunnerService.CodeEditNote()?.TrimStart() ?? NoEngineNote());
        });
    }

    [McpServerTool(Name = "get_locals")]
    [Description("Returns the paused frame's Locals as a tree (Expression/Value/Type), depth-capped. Valid only while paused (get_debug_state.state == Paused) — otherwise Success is false. 'project' is the running project holding the context's module. 'context' is the Module.Procedure header; each row has hasChildren and, down to `maxDepth`, nested children (arrays/UDTs/objects expand; a class instance's Me/fields appear under a Me/module root). A row with 'repeats' opens an object already open above it, such as a Timer's Parent under Me, so its children are left out. In a stopped external debug session it reads the selected adapter frame: 'context' is the frame's name and 'project' is absent. While one runs, the reply says how to stop it.")]
    public async Task<LocalsResult> GetLocalsAsync(int maxDepth = 3, CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (ctx.RootViewModel.ExternalDebugger is { IsActive: true } external)
            {
                if (ExternalInspectionRefusal(external) is { } refusal)
                    return new LocalsResult(false, refusal, null, null);
                var stop = external.Stop!;
                var version = external.WatchVersion;
                var remoteBudget = new[] { MaxLocalsNodes };
                var remoteRows = new List<LocalsRow>();
                try
                {
                    foreach (var variable in external.Variables)
                    {
                        if (remoteBudget[0]-- <= 0) break;
                        remoteRows.Add(await MapExternalLocal(external, stop, variable, Math.Clamp(maxDepth, 1, 8), remoteBudget, []));
                    }
                    if (!external.IsCurrent(stop) || external.WatchVersion != version)
                        return new LocalsResult(false, "External frame changed; call get_locals again while stopped.", null, null);
                    return new LocalsResult(true, null, external.SelectedFrame?.GetProperty("name").GetString(), remoteRows.ToArray(),
                        Note: "External context is the adapter frame name; no interpreter project or Module.Procedure context is supplied.");
                }
                catch (Exception exception) { return new LocalsResult(false, exception.Message, null, null); }
            }
            var scope = ctx.DebugController.GetLocals();
            if (scope is null)
                return new LocalsResult(false, NotPausedRefusal("there are no locals to read"), null, null);
            int cap = Math.Clamp(maxDepth, 1, 8);
            int[] budget = { MaxLocalsNodes };   // total-node budget across the whole eager projection
            var rows = scope.Locals.Select(n => MapLocalsNode(n, cap, 1, budget)).ToArray();
            return new LocalsResult(true, null, scope.Context, rows, ctx.ProjectRunnerService.RunningProject?.Name);
        });
    }

    private static string? ExternalInspectionRefusal(HexIDE.Debugging.ExternalDebugService external)
        => external.Stop is null || !external.IsCurrent(external.Stop)
            ? "The external session is running or starting; use break_program or a breakpoint to stop it before inspecting."
            : !external.CanEvaluate ? "External inspection is not ready; wait for the stopped frame to load and retry." : null;

    private static string ExternalBreakpointNote(IReadOnlyList<HexIDE.Debugging.ExternalBreakpoint> points)
        => points.Count == 0 ? "External breakpoint set is empty." : string.Join(" ", points.Select(point =>
            $"Requested line {point.RequestedLine}: " + (point.Pending ? "pending" : point.Verified ? "verified" : "unverified") +
            (point.Line is { } line ? $", adapter line {line}" : "") +
            (point.Message.Length > 0 ? $", {point.Message}" : "") + "."));

    private static async Task<LocalsRow> MapExternalLocal(HexIDE.Debugging.ExternalDebugService external,
        HexIDE.Dap.DapStop stop, HexIDE.Debugging.ExternalVariable variable, int depth, int[] budget, HashSet<int> ancestors)
    {
        var repeats = variable.Reference != 0 && ancestors.Contains(variable.Reference);
        LocalsRow[]? children = null;
        if (variable.Reference != 0 && !repeats && depth > 1 && budget[0] > 0)
        {
            var branch = new HashSet<int>(ancestors) { variable.Reference };
            var rows = new List<LocalsRow>();
            foreach (var child in await external.LoadVariablesAsync(stop, variable.Reference))
            {
                if (budget[0]-- <= 0) break;
                rows.Add(await MapExternalLocal(external, stop, child, depth - 1, budget, branch));
            }
            children = rows.ToArray();
        }
        return new LocalsRow(variable.Name, variable.Value, variable.Type, variable.Reference != 0, children, repeats);
    }

    // Bound the eager depth-projection: even with the per-array element cap + depth cap, a pathologically wide
    // nested tree could realize a lot of nodes on the UI thread. Stop after this many.
    private const int MaxLocalsNodes = 5000;

    // Depth-bounded projection of the lazy DebugNode tree into serializable rows. Children below max_depth are
    // omitted (hasChildren still signals they exist); a truncated array tail becomes a "… N more" row.
    private static LocalsRow MapLocalsNode(DebugNode node, int maxDepth, int depth, int[] budget)
    {
        LocalsRow[]? children = null;
        if (node.HasChildren && !node.Repeats && depth < maxDepth && budget[0] > 0)
        {
            var kids = new List<LocalsRow>();
            foreach (var c in node.Expand())
            {
                if (budget[0]-- <= 0)
                    break;
                kids.Add(MapLocalsNode(c, maxDepth, depth + 1, budget));
            }
            children = kids.ToArray();
        }
        string expression = node.TruncatedRemaining > 0 ? $"… {node.TruncatedRemaining} more" : node.Name;
        return new LocalsRow(expression, node.Value, node.TypeName, node.HasChildren, children, node.Repeats);
    }

    [McpServerTool(Name = "get_call_stack")]
    [Description("Returns the call stack at the current break — the chain of running procedure activations, current/deepest frame first, each with proc, module, and 1-based line counted from the top of the file, header included, as the code window and set_breakpoints number it. Consecutive frames with identical proc, module and line collapse into one row with count (1 for a single frame). totalFrames is the full depth before collapsing. `maxFrames` limits collapsed rows, default 200; a note reports omitted rows and how to ask for more. 'project' is the running project, which holds every frame's module. Valid only while paused (get_debug_state.state == Paused) — otherwise Success is false with an empty list. In a stopped external debug session the frames carry the adapter's names and source paths, one row each, and fields the adapter leaves out are absent, 'project' included. While one runs, the reply says how to stop it.")]
    public async Task<CallStackResult> GetCallStackAsync(
        [Description("Maximum collapsed rows to return, deepest first. Positive integer; default 200. Increase it to see rows omitted by the limit.")] int maxFrames = 200,
        CancellationToken ct = default)
    {
        if (maxFrames <= 0)
            return new CallStackResult(false, "maxFrames must be a positive integer.", []);
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (ctx.RootViewModel.ExternalDebugger is { IsActive: true } external)
            {
                if (ExternalInspectionRefusal(external) is { } refusal)
                    return new CallStackResult(false, refusal, []);
                var remoteRows = external.Frames.Take(maxFrames).Select(frame => new CallStackFrameRow(
                    frame.GetProperty("name").GetString() ?? "",
                    frame.TryGetProperty("source", out var source) && source.ValueKind == System.Text.Json.JsonValueKind.Object && source.TryGetProperty("path", out var path) ? path.GetString() : null,
                    frame.TryGetProperty("line", out var line) ? line.GetInt32() : null)).ToArray();
                return new CallStackResult(true, null, remoteRows, TotalFrames: external.Frames.Count,
                    Note: "External frames use adapter procedure names and source paths; project is unavailable. " +
                        (external.Frames.Count > remoteRows.Length ? $"{external.Frames.Count - remoteRows.Length} rows omitted; increase maxFrames to {external.Frames.Count}." : ""));
            }
            if (ctx.DebugController.State != HexIDE.Runtime.Debugging.DebugState.Paused)
                return new CallStackResult(
                    false, NotPausedRefusal("there is no call stack to read"), System.Array.Empty<CallStackFrameRow>());
            var stack = ctx.DebugController.GetCallStack();
            var frames = new List<CallStackFrameRow>();
            int rows = 0;
            for (int i = 0; i < stack.Count;)
            {
                var frame = stack[i];
                int end = i + 1;
                while (end < stack.Count && stack[end] == frame)
                    end++;
                if (frames.Count < maxFrames)
                    frames.Add(new CallStackFrameRow(frame.ProcName, frame.Module, frame.Line, end - i));
                rows++;
                i = end;
            }
            var note = rows > frames.Count
                ? $"{rows - frames.Count} rows omitted after collapsing consecutive identical frames. Call get_call_stack with maxFrames: {rows} to include all rows."
                : null;
            return new CallStackResult(true, null, frames.ToArray(), ctx.ProjectRunnerService.RunningProject?.Name,
                stack.Count, note);
        });
    }

    [McpServerTool(Name = "add_watch")]
    [DescribesEnum(typeof(HexIDE.Debugging.WatchType))]
    [Description("Adds a watch expression to the Watches window. `watchType` is one of Expression (default; display the value), BreakWhenTrue (breaks once when the expression becomes true, and again only after it has been false), or BreakWhenChanged (breaks when its value changes); all three show their value while paused. Matched without regard to case. Any other value is refused and nothing is added, rather than quietly becoming an Expression watch. Returns the full watch list, after adding or not. 'project' names the running project in which expressions are evaluated; context is the stored Module.Procedure header, or (All Procedures). In an external debug session only Expression watches can be added, to the session's Watch window, and their values need a stopped frame.")]
    public async Task<WatchesResult> AddWatchAsync(string expression, string? watchType = null, CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var external = ctx.RootViewModel.ExternalDebugger;
            // An unrecognised value is REFUSED. It used to become Expression, so a misspelt BreakWhenTrue gave a
            // watch that never breaks, reported as though the call had done what was asked. (#546) Null and
            // empty still mean the documented default.
            HexIDE.Debugging.WatchType? type = watchType?.Trim().ToLowerInvariant() switch
            {
                null or "" or "expression"                               => HexIDE.Debugging.WatchType.Expression,
                "breakwhentrue" or "break_when_true" or "true"          => HexIDE.Debugging.WatchType.BreakWhenTrue,
                "breakwhenchanged" or "break_when_changed" or "changed" => HexIDE.Debugging.WatchType.BreakWhenChanged,
                _ => null,
            };
            if (type is not { } watchKind)
                return (await BuildWatchesResult()) with
                {
                    Success = false,
                    Error = $"'{watchType}' is not a watch type, so no watch was added. Use Expression (the default), " +
                            "BreakWhenTrue or BreakWhenChanged.",
                };

            if (external is { IsActive: true })
            {
                if (watchKind != HexIDE.Debugging.WatchType.Expression)
                    return (await BuildWatchesResult()) with
                    {
                        Success = false,
                        Error = "External sessions support Expression watches only; no watch was added.",
                    };
                var contextName = external.SelectedFrame?.GetProperty("name").GetString() ?? HexIDE.Debugging.WatchExpression.AllProceduresContext;
                ctx.RootViewModel.Watches.ExternalService.Add(new HexIDE.Debugging.WatchExpression(expression, watchKind, contextName));
                var added = await BuildWatchesResult();
                return added with { Note = $"Added external Expression watch '{expression}'. " + added.Note };
            }
            // The paused frame as a watch context names it: Class1.X(Get) inside an accessor, which the scoped match needs (#4401).
            var context = ctx.DebugController.GetLocals()?.WatchContext ?? HexIDE.Debugging.WatchExpression.AllProceduresContext;
            ctx.RootViewModel.Watches.Service.Add(new HexIDE.Debugging.WatchExpression(expression, watchKind, context));
            return await BuildWatchesResult();
        });
    }

    [McpServerTool(Name = "get_watches")]
    [DescribesEnum(typeof(HexIDE.Debugging.WatchType))]
    [Description("Returns every watch (expression, watch type, stored Module.Procedure context or (All Procedures)) and its current value/type. 'project' names the running project in which expressions are evaluated, absent when no project is running. Values are live only while paused (get_debug_state.state == Paused); otherwise value is '<Out of context>'. 'watchType' is Expression (display only), BreakWhenTrue or BreakWhenChanged, matching the three choices in the Add Watch dialog. In an external debug session it evaluates the session's Watch window in the selected adapter frame: 'context' is the frame's name and 'project' is absent. While one runs, the reply says how to stop it.")]
    public async Task<WatchesResult> GetWatchesAsync(CancellationToken ct = default)
        => await Dispatcher.UIThread.InvokeAsync(BuildWatchesResult);

    // Snapshot the watch list, evaluating each against the paused frame (live only while Paused).
    private async Task<WatchesResult> BuildWatchesResult()
    {
        if (ctx.RootViewModel.ExternalDebugger is { IsActive: true } external)
        {
            if (ExternalInspectionRefusal(external) is { } refusal)
                return new WatchesResult(false, refusal,
                    ctx.RootViewModel.Watches.ExternalService.Watches.Select(watch => new WatchRow(
                        watch.Expression, watch.Type.ToString(), watch.Context, "<Out of context>", "", false)).ToArray(),
                    Note: "Watch definitions are retained in the external Watch window; the returned rows have no live values.");
            var remoteRows = new List<WatchRow>();
            var stop = external.Stop!;
            var frame = external.SelectedFrame!.Value;
            foreach (var watch in ctx.RootViewModel.Watches.ExternalService.Watches.ToArray())
            {
                try
                {
                    var value = await external.EvaluateWatchAsync(stop, frame.GetProperty("id").GetInt32(), watch.Expression);
                    remoteRows.Add(new WatchRow(watch.Expression, watch.Type.ToString(), frame.GetProperty("name").GetString() ?? "",
                        value.Value, value.Type, true));
                }
                catch (Exception exception)
                {
                    if (!external.IsCurrent(stop) || external.SelectedFrame?.GetProperty("id").GetInt32() != frame.GetProperty("id").GetInt32())
                        return new WatchesResult(false, "External frame changed; call get_watches again while stopped.", []);
                    remoteRows.Add(new WatchRow(watch.Expression, watch.Type.ToString(), frame.GetProperty("name").GetString() ?? "", exception.Message, "", false));
                }
            }
            return new WatchesResult(true, null, remoteRows.ToArray(), Note: "External watches evaluate in the selected adapter frame; context is its name, and project is unavailable.");
        }
        var rows = new List<WatchRow>();
        foreach (var row in ctx.RootViewModel.Watches.BuildInterpreterRows())
        {
            var w = row.Watch;
            var result = await ctx.DebugController.EvaluateScopedWatchAsync(w.Expression, w.Context);
            rows.Add(new WatchRow(
                w.Expression, w.Type.ToString(), w.Context,
                result?.Display ?? "<Out of context>", result?.TypeName ?? "", result?.Ok ?? false));
        }
        return new WatchesResult(true, null, rows.ToArray(), ctx.ProjectRunnerService.RunningProject?.Name, NoEngineNote());
    }

    [McpServerTool(Name = "evaluate")]
    [Description("Runs an Immediate-window line against the paused frame. A leading ?/Print/Debug.Print EVALUATES and returns what the VB6 Immediate window prints for it, Print formatting and all: \"?count\" gives \" 42 \", a number with a space where its sign would go and one after, and \"?a; b\" or \"?a, b\" prints the list as Debug.Print does. A bare expression returns the value alone (\"count\" gives \"42\"); use it, or add_watch and get_watches, to compare values. A BARE assignment or Set (e.g. \"count = 7\", \"Set obj = Nothing\") is EXECUTED and mutates the paused frame (returns empty) — whereas \"?count = 7\" compares. User Sub/Function calls are still rejected (they would deadlock the paused gate). Valid only while paused (get_debug_state.state == Paused). Returns the formatted result / empty (for a statement) / a VB6-style error message. In an external debug session the line goes to the adapter's Immediate (REPL) evaluation, using the adapter's syntax. The result contains printed output followed by response text; an adapter refusal returns success: false with its message as error. While one runs, the reply says how to stop it.")]
    public async Task<EvaluateResult> EvaluateAsync(string expression, CancellationToken ct = default)
    {
        var externalReply = await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (ctx.RootViewModel.ExternalDebugger is not { IsActive: true } external) return null;
            if (ExternalInspectionRefusal(external) is { } refusal) return new EvaluateResult(false, refusal, null);
            try
            {
                var value = await external.EvaluateAsync(expression);
                return value.Expired ? new EvaluateResult(false, "External frame changed; evaluate again while stopped.", null)
                    : value.Error is { } error ? new EvaluateResult(false, error, null)
                    : new EvaluateResult(true, null, value.PrintedOutput + value.Text);
            }
            catch (Exception exception) { return new EvaluateResult(false, exception.Message, null); }
        });
        if (externalReply is not null) return externalReply;
        string? result = await Dispatcher.UIThread.InvokeAsync(() => ctx.DebugController.EvaluateAsync(expression));
        return result is null
            ? new EvaluateResult(false, await Dispatcher.UIThread.InvokeAsync(() => NotPausedRefusal("there is no frame to evaluate against")), null)
            : new EvaluateResult(true, null, result);
    }

    [McpServerTool(Name = "get_toolbox_items")]
    [Description("Returns the names of all controls currently in the Toolbox, in order, each with the type name a control placed from it takes. Includes both built-in controls and any add-in registered controls. An in-box control, such as the ProgressBar, is there once for each of its libraries the project references, which Project > Components sets: MSComctlLib.ProgressBar from MSCOMCTL.OCX, ComctlLib.ProgressBar from COMCTL32.OCX.")]
    public async Task<ToolboxItemsResult> GetToolboxItemsAsync(CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var items = ctx.ToolBoxViewModel.Components
                .Select(c => new ToolboxItem(c.Name, c.VBTypeName))
                .ToArray();
            return new ToolboxItemsResult(items);
        });
    }

    [McpServerTool(Name = "get_new_project_templates")]
    [Description("Returns the list of project templates that would appear in the New Project dialog. Each template source is profile or addin.")]
    public Task<NewProjectTemplatesResult> GetNewProjectTemplatesAsync(CancellationToken ct)
    {
        var profile = ctx.ProfileService.AvailableProjectTypes
            .Select(t => new TemplateInfo(t.Name, t.Supported, "profile"))
            .ToArray();
        var addin = ctx.AddinProjectTemplateService.Templates
            .Select(t => new TemplateInfo(t.Name, t.Supported, "addin"))
            .ToArray();
        return Task.FromResult(new NewProjectTemplatesResult([.. profile, .. addin]));
    }

    [McpServerTool(Name = "shutdown_ide")]
    [Description("Shuts down the HexIDE application cleanly, triggering all shutdown handlers. " +
                 "With `force` set to true (the default), stops a running project, closes open dialogs, skips the " +
                 "save-changes prompt and DISCARDS unsaved edits. Floating IDE tools stay floating. " +
                 "With force=false, follows the user's close: ends a run the IDE hosts before the save prompt. " +
                 "An external debug session (a debug adapter's) ends when the close goes ahead, after the prompt if one shows. " +
                 "Cancel keeps the IDE open. The reply says what was torn down and arrives before exit. " +
                 "Poll /health until it stops answering to confirm exit when no save prompt is waiting. " +
                 "The reply lists discardedDocuments " +
                 "as project/document names (a project's settings use the project name), empty when none were discarded. " +
                 "With force=false and unsaved work, the note names it and directs you to dump_visual_tree then interact to answer the prompt.")]
    public async Task<ShutdownResult> ShutdownIdeAsync(bool force = true, CancellationToken ct = default)
    {
        var response = httpContextAccessor?.HttpContext?.Response
            ?? throw new InvalidOperationException("Shutdown requires an HTTP response to finish before closing the IDE.");

        // Tear down synchronously so the reply says what happened. The main window stays open until the
        // response completes: merely posting its close can still end the process before the reply is sent.
        var (projectStopped, dialogsClosed, externalSessionLeftRunning, unsaved) = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            ctx.EventBus.Publish(new HexIDE.Events.ApplyAllUnsavedChangesEvent());
            var documents = new List<string>();
            foreach (var project in ctx.ProjectManager.LoadedProjects)
            {
                if (ctx.ProjectService.HasUnsavedChanges(project))
                    documents.Add(project.Name);
                foreach (var form in project.Forms)
                    if (ctx.ProjectService.HasUnsavedChanges(form))
                        documents.Add($"{project.Name}/{form.Name}");
                foreach (var module in project.Modules)
                    if (ctx.ProjectService.HasUnsavedChanges(module))
                        documents.Add($"{project.Name}/{module.Name}");
                // The text of the project's own file, edited as text, is asked about by name too (#8286).
                foreach (var file in ctx.DocumentDockService.OpenDocuments.OfType<ProjectFileDocumentViewModel>())
                    if (file.IsModified && file.Source.Owner == project)
                        documents.Add($"{project.Name}/{file.Title}");
                // A carried file's edit is only in its editor (#8285).
                foreach (var carried in ctx.DocumentDockService.OpenDocuments.OfType<RelatedDocumentEditorViewModel>())
                    if (carried is { IsDirty: true, RelatedDocument: { } document } && document.Owner == project)
                        documents.Add($"{project.Name}/{document.Name}");
            }
            // A twinBASIC source edited in its container is a document too (#5143); the VB6 projects above don't hold it.
            foreach (var archive in ctx.DocumentDockService.OpenDocuments.OfType<ArchiveDocumentViewModel>())
                if (archive is { CanHoldUnsavedChanges: true, IsModified: true })
                    documents.Add($"{archive.Entry.Identity.ContainerPath}{ArchiveToolPaths.PathOf(archive.Entry)}");
            var prepared = IdeShutdown.Prepare(ctx, force);
            return (prepared.ProjectStopped, prepared.DialogsClosed, prepared.ExternalSessionLeftRunning, documents.ToArray());
        });

        response.OnCompleted(() =>
        {
            Dispatcher.UIThread.Post(IdeShutdown.CloseMainWindow);
            return Task.CompletedTask;
        });

        var note = !force && unsaved.Length > 0
            ? $"A save-changes prompt will open and wait for: {string.Join(", ", unsaved)}. " +
              "Use dump_visual_tree {window: \"auto\"}, then interact on Yes, No or Cancel. Cancel keeps the IDE running."
            : (force ? unsaved.Length > 0
                ? "Discarded unsaved changes to: " + string.Join(", ", unsaved) + ". "
                : "Discarded no unsaved changes. " : "") +
              "Shutdown requested. Poll /health until it stops answering to confirm the process exited.";
        if (externalSessionLeftRunning)
            note += " An external debug session is still running: it stops when the close goes ahead, after the save prompt if one shows, and a Cancel keeps it.";
        return new ShutdownResult(true, projectStopped, dialogsClosed, note, force ? unsaved : []);
    }

    private static readonly (string Name, int MinimumSelection, Func<HexIDE.VisualDesigner.FormEditViewModel, Action> Of)[] FormatCommands =
    [
        ("AlignLefts", 2, d => d.AlignLefts),
        ("AlignRights", 2, d => d.AlignRights),
        ("AlignTops", 2, d => d.AlignTops),
        ("AlignBottoms", 2, d => d.AlignBottoms),
        ("AlignCentersH", 2, d => d.AlignCentersH),
        ("AlignCentersV", 2, d => d.AlignCentersV),
        ("MakeSameWidth", 2, d => d.MakeSameWidth),
        ("MakeSameHeight", 2, d => d.MakeSameHeight),
        ("MakeSameSize", 2, d => d.MakeSameSize),
        ("MakeHorizontalSpacingEqual", 2, d => d.MakeHorizontalSpacingEqual),
        ("IncreaseHorizontalSpacing", 2, d => d.IncreaseHorizontalSpacing),
        ("DecreaseHorizontalSpacing", 2, d => d.DecreaseHorizontalSpacing),
        ("RemoveHorizontalSpacing", 2, d => d.RemoveHorizontalSpacing),
        ("MakeVerticalSpacingEqual", 2, d => d.MakeVerticalSpacingEqual),
        ("IncreaseVerticalSpacing", 2, d => d.IncreaseVerticalSpacing),
        ("DecreaseVerticalSpacing", 2, d => d.DecreaseVerticalSpacing),
        ("RemoveVerticalSpacing", 2, d => d.RemoveVerticalSpacing),
        ("SizeToGrid", 1, d => d.SizeToGrid),
        ("CenterHorizontally", 1, d => d.CenterHorizontally),
        ("CenterVertically", 1, d => d.CenterVertically),
    ];

    // Named as LocalizationService names them when developer mode lists them.
    private static readonly (string Id, string? DisplayName)[] PseudoLanguages =
        [("pseudo", "Pseudo (LTR)"), ("pseudo-rtl", "Pseudo (RTL)")];

    [McpServerTool(Name = "set_ide_language")]
    [Description("Switches the IDE chrome language by pack id ('en', 'pseudo', 'pseudo-rtl', or an installed pack id), driving the exact live-apply + countdown-revert confirmation gate the Options dropdown uses. Returns immediately; the gate stays open and auto-reverts after its countdown. Keep on the gate also saves the language for later starts, as OK in Options does (in --profile none it lasts only this session); Revert or the countdown saves nothing. Asking for the language already in use opens no gate and saves it. While a gate is open, another call is refused and names the language it is waiting on. Call take_snapshot right after to capture the gate, or wait for it to time out to see the reverted chrome.")]
    public async Task<MutateResult> SetIdeLanguageAsync(string id, CancellationToken ct)
    {
        // Checked first against what the Language page offers, languages and their regions. An unknown id used
        // to be applied anyway, which falls back to English, and answered success: the caller asked for one
        // language, got another, and was told it had worked. (#585)
        //
        // The two pseudo-locales are accepted whether or not the Language page lists them. It lists them only
        // in developer mode, but switching to one is how unkeyed strings are found (CLAUDE.md, localization
        // step 5), and this server is DEBUG-only: refusing them outside developer mode broke that loop.
        var languages = ctx.LanguageSwitch.AvailableLanguages;
        var ids = languages.Select(l => l.Id).Concat(PseudoLanguages.Select(p => p.Id))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var known = ids
            .Concat(languages.SelectMany(l => ctx.LanguageSwitch.RegionsFor(l.Id).Select(r => r.Id)));
        var match = known.FirstOrDefault(k => string.Equals(k, id, StringComparison.OrdinalIgnoreCase));
        if (match is null)
            return new MutateResult(false,
                $"No language pack '{id}'. Languages: {string.Join(", ", ids)}. "
                + "A region of one of them, such as 'fr-CA', is accepted too.");

        // Checked and started in one step on the UI thread, so nothing can open a gate in between. The switch
        // marks its gate pending before its first await, then returns here at once, leaving the modal gate
        // open for take_snapshot to capture (awaiting it would block until the gate resolved).
        var (pending, previous) = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (ctx.LanguageSwitch.PendingLanguage is { } open) return (open, (string?)null);
            var before = ctx.LanguageSwitch.ActiveLanguage;
            _ = SaveIfKeptAsync(ctx.LanguageSwitch.SwitchWithGateAsync(match), match);
            return ((string?)null, before);
        });
        if (pending is not null)
            return new MutateResult(false,
                $"The confirmation gate for '{pending}' is still open, so nothing was changed. A second gate would "
                + "revert to '" + pending + "', which nobody confirmed. Answer the open one with interact (find its "
                + "Keep and Revert buttons with dump_visual_tree), or wait for its countdown, then call again.");

        var shown = languages.FirstOrDefault(l => l.Id == match)?.DisplayName
                    ?? PseudoLanguages.FirstOrDefault(p => p.Id == match).DisplayName
                    ?? languages.Select(l => (Language: l, Region: ctx.LanguageSwitch.RegionsFor(l.Id).FirstOrDefault(r => r.Id == match)))
                        .Where(x => x.Region is not null)
                        .Select(x => $"{x.Language.DisplayName} ({x.Region!.DisplayName})")
                        .FirstOrDefault()
                    ?? match;
        if (string.Equals(previous, match, StringComparison.OrdinalIgnoreCase))
            return new MutateResult(true, null,
                $"{shown} ('{match}') is already the IDE's language, so no confirmation gate was opened. "
                + (Static.IsRecoveryMode ? "This language change lasts only this session." : "It is saved for later starts."));
        return new MutateResult(true, null,
            $"Switching to {shown} ('{match}'). A confirmation gate is open: "
            + (Static.IsRecoveryMode ? "This language change lasts only this session." + " "
                : $"Keep saves {shown} for later starts, as OK in Options does, and ")
            + $"Revert or its countdown goes back to '{previous}' and saves nothing. "
            + "take_snapshot captures it. Another switch is refused until it closes.");
    }

    // The Options page saves its language only when the dialog closes with OK, so a gate this tool opens, which no
    // Options dialog stands behind, kept its language for the session and lost it at the next start (#2268). Saved
    // here and not in the switch service, because there Cancel in Options still takes back a kept language.
    private async Task SaveIfKeptAsync(Task<bool> switching, string id)
    {
        try
        {
            if (!await switching) return;
            ctx.Settings.ActiveLanguage = id;
            ctx.Settings.Save();
        }
        catch (Exception e)
        {
            Serilog.Log.Warning(e, "set_ide_language: '{Id}' was kept but could not be saved", id);
        }
    }

    /// <summary>What a capture's file is, since each call writes a new one (#756, said here since #2565).</summary>
    internal const string SnapshotPathNote =
        "Each call writes a new file. Earlier captures stay at their paths, and nothing deletes them.";

    /// <summary>
    /// How inspect_element's window-relative boundingRect, in device-independent units, maps into this capture and its
    /// inline copy, with this capture's own numbers (#2565). The description used to give the formulas, and a caller had to
    /// put the reply's fields into them.
    /// </summary>
    internal static string SnapshotUnits(double scale, int offsetX, int offsetY, double? inlineScale)
    {
        static string N(double value) => Math.Round(value, 3).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var units = "inspect_element's boundingRect is relative to the window, in device-independent units. In this image, "
                    + $"x = x * {N(scale)} + {offsetX} and y = y * {N(scale)} + {offsetY}.";
        return inlineScale is { } s
            ? units + $" In the inline copy, x = x * {N(s)} + {N(offsetX * s / scale)} and y = y * {N(s)} + {N(offsetY * s / scale)}."
            : units;
    }

    [McpServerTool(Name = "take_snapshot")]
    [Description("Captures the window's client area, without its title bar or frame, as a PNG, or with 'includeFrame' the whole window as Windows renders it, even where another window covers it. 'captureArea' says which in the reply; 'title' is the actual window title, including the IDE's. 'activeDialog' is retained for compatibility (null for the IDE). Returns the file path so the caller can read the image, with its size in pixels ('width', 'height') and its 'scale', the pixels per device-independent unit; 'pathNote' says how long the file is kept. Open popups can extend the image left or above the window: 'windowOffsetX' and 'windowOffsetY' give the window origin in full-image pixels (otherwise zero), and 'units' maps inspect_element's window-relative 'boundingRect' into the image, and into the inline copy. If another non-tool window is open (a dialog, the Find window, or a running program's form) it is captured in preference to the IDE's own, whether or not it is on top; otherwise the main window is captured. 'window' selects which top-level window to address, as its description says: under \"auto\" (default) a running program's form, INCLUDING while it is paused at a breakpoint, is usually picked over the IDE; pass \"ide\" for the IDE itself, or a window's title or a running form's name for that window. The path is on the IDE's machine: a client attached from another machine, through a tunnel, passes 'inline' true to get the image itself as well, in a copy fitted to 1568 pixels described by 'inlineWidth', 'inlineHeight' and 'inlineScale'. The 'note' says what the image leaves out, such as a popup on no screen or too far from the window, and when a render target drew it because the compositor gave none within 5 s.")]
    public async Task<SnapshotResult> TakeSnapshotAsync(
        [Description(WindowParameter)] string? window = null,
        // The tool holds an inline copy, which InlineSnapshot attaches after the reply (#957).
        [Description("True to return the PNG itself as image content after the reply, as well as its path, for a client "
                     + "that cannot open a file on the IDE's machine. The copy is fitted to 1568 pixels on its longest side, and "
                     + "'inlineWidth', 'inlineHeight' and 'inlineScale', its pixels per device-independent unit, describe it. "
                     + "Default false: an image costs a few thousand tokens of context.")]
        bool inline = false,
        [Description("'includeFrame' true captures the whole window, title bar and frame included, as Windows renders it, "
                     + "even where another window covers it, with its open popups drawn over it. Windows only; refused, with no "
                     + "client-only fallback, for a window hidden or minimized. Should Windows render nothing, the frame is "
                     + "copied from the screen and the 'note' says how much of it other windows cover, since that part shows "
                     + "them. Default false renders the client area and its popups, even if occluded, and refuses a minimized window, whose last frame is stale.")]
        bool includeFrame = false,
        CancellationToken ct = default)
    {
        if (NativeMenuBar.IsScope(window)) return new SnapshotResult(null, NativeMenuBar.Unsupported, null, CaptureArea: null);
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            // Through the shared resolver, so 'window' means the same thing here as in every other tool.
            // Any other window, a dialog, Find or a running form, is captured in preference to the IDE's own (#1264),
            // whether or not it is on top; see ForegroundWindow.Pick for which wins among several.
            var (active, label, error) = ResolveActiveWindow(window);
            if (active is null)
                return new SnapshotResult(null, error, null, CaptureArea: null);

            var activeDialog = label == "MainWindow" ? null : label;

            // A dropped-down menu, a combo's list, a flyout: each is realised in its own top-level root,
            // so rendering the window alone gives a menu bar with no menu. The composer draws them in
            // their real positions — gap 12 in docs/mcp-server-gaps.md.
            // Drawn by the compositor, as the screen is: a render target above 100% scaling left out text drawn after a
            // popped clip (#2293). With includeFrame, Windows draws the window, frame and all, even where another window covers
            // it: a copy of the screen showed whatever was on top, with the reply of a clean capture (#2182).
            HexIDE.Automation.SnapshotComposer.Snapshot? snapshot;
            if (includeFrame)
            {
                (snapshot, var frameError) = await HexIDE.Automation.SnapshotComposer.CaptureFrameAsync(active);
                if (snapshot is null)
                    return new SnapshotResult(null, frameError, activeDialog, Title: active.Title, CaptureArea: null);
            }
            // A minimized window is refused as the frame capture refuses it: the compositor still held its last frame, which
            // came back as a capture of the window as it is (#2416).
            else if (active.WindowState == Avalonia.Controls.WindowState.Minimized)
                return new SnapshotResult(null, HexIDE.Automation.SnapshotComposer.MinimizedRefusal(StateNameOf(active)),
                    activeDialog, Title: active.Title, CaptureArea: null);
            else
                snapshot = await HexIDE.Automation.SnapshotComposer.CaptureAsync(active);
            using var captured = snapshot;
            if (snapshot is null)
                return new SnapshotResult(null, "Window has no size", activeDialog, Title: active.Title, CaptureArea: null);
            var (bitmap, windowOffset, leftOut) = (snapshot.Image, snapshot.WindowOffset, snapshot.LeftOut);

            // A file per capture, so the path an earlier call returned still holds its image (#756).
            var path = HexIDE.Automation.SnapshotComposer.NewCapturePath(System.IO.Path.GetTempPath(), DateTime.UtcNow);
            bitmap.Save(path, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);

            // The window origin includes any space left for a popup above or to its left (#648).
            var result = new SnapshotResult(path, null, activeDialog,
                bitmap.PixelSize.Width, bitmap.PixelSize.Height, active.DesktopScaling,
                WindowOffsetX: windowOffset.X, WindowOffsetY: windowOffset.Y,
                Note: string.Join(" ", new[] { snapshot.Frame, LeftOutNote(leftOut), snapshot.Fallback }.OfType<string>()) is { Length: > 0 } note ? note : null,
                Title: active.Title,
                Units: SnapshotUnits(active.DesktopScaling, windowOffset.X, windowOffset.Y, null),
                PathNote: SnapshotPathNote);
            if (includeFrame)
                result = result with { CaptureArea = FrameCaptureArea };
            if (!inline)
                return result;

            // Encoded here, from the image in hand, and attached by InlineSnapshot: nothing is read back (#957).
            var (width, height) = InlineSnapshot.Fit(bitmap.PixelSize.Width, bitmap.PixelSize.Height);
            // A render target cannot be scaled directly, so a larger image is encoded and decoded again at the fitted width.
            using var png = new System.IO.MemoryStream();
            bitmap.Save(png, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            if (width != bitmap.PixelSize.Width)
            {
                png.Position = 0;
                using var fitted = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(
                    png, width, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
                height = fitted.PixelSize.Height;
                png.SetLength(0);
                fitted.Save(png, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            }
            InlineSnapshot.Hold(path, png.ToArray());
            var inlineScale = active.DesktopScaling * width / bitmap.PixelSize.Width;
            return result with
            {
                InlineWidth = width,
                InlineHeight = height,
                InlineScale = inlineScale,
                Units = SnapshotUnits(active.DesktopScaling, windowOffset.X, windowOffset.Y, inlineScale),
            };
        });
    }

    /// <summary>The 'window' parameter as the tree tools describe it, in the parameter's own schema entry.</summary>
    // The reply's wait for a running program (#1232), shared by the tools that act on its forms.
    // A frame capture's 'captureArea' (#1595, #2182).
    private const string FrameCaptureArea = "The whole window, title bar and frame included, as Windows renders it, even "
        + "where another window covers it; open popups are drawn over it unless the note says otherwise.";

    // What a caller needs before the call: that the reply waits, and what counts as the program waiting for input. Why a
    // reply stopped short, and which forms the program opened, its own note says when it happens (#2511, #2567).
    private const string ProgramWaitNote =
        "On a running VB6 program's form or its MsgBox, the reply waits up to 3 s for what the action set off; a loop "
        + "already at DoEvents, or a Timer's, counts as waiting for input. A note says why when it stops sooner.";

    /// <summary>
    /// Waits for what an action on a running program's form set off, then says what the program printed, as the run and
    /// stop replies do (#2657). Callers read the program's output after a click as often as after a run, and found it only
    /// by dumping for the Immediate window and diffing it by hand. Nothing changes for an action that isn't on a running
    /// program's form.
    /// </summary>
    private static async Task<InteractOutcome> WaitForProgramAsync(
        UiAutomationDriver.ProgramWatch? watch, InteractOutcome outcome, CancellationToken ct)
    {
        var waited = await UiAutomationDriver.WaitForProgramAsync(watch, outcome, ct: ct);
        if (watch is null || !waited.Success)
            return waited;
        return WithPrinted(waited, ProgramPrinted.Shared.Take());
    }

    /// <summary>An action's reply with what the program printed, <paramref name="taken"/>, in 'printed' and its detail
    /// saying how much or that it wrote nothing.</summary>
    internal static InteractOutcome WithPrinted(InteractOutcome outcome, string taken)
    {
        var (printed, note) = ProgramPrinted.Report(taken);
        return outcome with { Detail = outcome.Detail + ";" + note, Printed = printed };
    }

    private const string WindowParameter =
        "Which top-level window the path is resolved against: \"auto\" (default) is any visible window other than the "
        + "IDE's own, whether or not it is on top: a dialog, the Find window, or a running VB6 program's form, INCLUDING "
        + "while it is paused at a breakpoint; among several, a dialog wins, then the one with focus, then the one opened "
        + "last, else the IDE's own. Floating IDE tools are skipped by auto; use their stable layout key (such as \"immediate\") or window title. \"ide\" reaches the IDE's own window; a window's title, or a running form's name such as \"Form2\", reaches that "
        + "window, or of two stacked under one name the one on top, which is how a form behind another form of the program is reached. An unknown name is refused with "
        + "the open windows listed, each form by its name and title: ask for an unknown name to discover them; the name is the stable handle. Use Form1#2 for the second visible match in opening order; exact names win. \"menubar\" reaches the macOS menu bar in dump_visual_tree, inspect_element and interact only.";

    [McpServerTool(Name = "dump_visual_tree")]
    [Description("Returns the active window's live control tree to address controls (see 'window'). Uses the UIA 'control view': None-type wrappers without focus, AutomationId, an automation Name of their own or non-scroll capability are collapsed; x:Name alone keeps no wrapper. Adorners are under their control. Overflow never inserts a path segment. Context menus and flyouts have a ContextMenu or Flyout segment under their owner; owner paths stay stable. Each node carries its addressing 'path' (feed it back as a target), ControlType, Name, AutomationId, ClassName, the DataContext ViewModel type, supported interaction providers and isEnabled. Providers and their interact actions: invoke → invoke, selection and selectionItem → select and remove_from_selection, multiSelectItem → add_to_selection and remove_from_selection, value → set_value, toggle → toggle, expandCollapse → expand/collapse (also a context menu or flyout the control owns), rangeValue → set_range_value, scroll → scroll. Only usable actions are reported: a list that fits has no scroll; a progress bar has no rangeValue. Range capability keeps a node even with unusable bounds. A .NET type used as a name is reported as 'typeNameAsName' instead; it cannot name a path. Nodes may carry 'isHidden' and 'isOffscreen'; 'flagsNote' says what each means when a node has one. A long ListBox makes rows only for what is in view and a focused row, so its dump lists those; interact 'select' with a value scrolls to the rest. Top-level 'focusedPath' names the keyboard focus anywhere in the window, or 'focusReason' says why there is none. Scope a dump with 'root', or search with 'match'; 'maxDepth' and 'interactiveOnly' say what is kept and when a node is 'truncated'. A tree over about 40,000 characters is cut to fit, keeping the active document, and the 'note', written first, says what was cut.")]
    public async Task<VisualTreeResult> DumpVisualTreeAsync(
        [Description("A path to dump only that subtree; omit for the whole window. For deeply nested or large areas, "
                     + "scope the dump this way. Tool parts use stable AutomationIds such as TitleBar[Tool.locals]/Pane[Tool.locals]; tool document tabs use TabItem[Tool.languageServers]. name is x:Name when set; label is the peer text when different. A segment accepts either.")]
        string? root = null,
        [Description("How many levels to walk, counted in control-view levels rather than raw visuals; at least 1. "
                     + "Default 20. A node whose children lie below the cut-off carries \"truncated\": true and an "
                     + "empty children list: dump again with its path as root to see them. Without \"truncated\", an "
                     + "empty list means the walk reached everything below, but under interactiveOnly the parts that "
                     + "are not interactive, such as a button's caption, are left out; pass interactiveOnly false to "
                     + "see them.")]
        int maxDepth = 20,
        [Description("Default true: keeps only nodes that are interactive or have an interactive descendant, and every "
                     + "control a running program names, a Label among them. Pass "
                     + "false to also see unnamed text and parts, the IDE's and a running form's; on a large form the default "
                     + "keeps nearly everything, so scope it with 'root'. A node cut off by maxDepth is kept, "
                     + "marked \"truncated\", since what lies below it was not looked at; it may turn out to hold "
                     + "nothing interactive. A node truncated to fit a large tree into the reply, as the 'note' says, "
                     + "does hold something.")]
        bool interactiveOnly = true,
        [Description(WindowParameter)]
        string? window = null,
        [Description("Text to find instead of the tree: returns, as 'matches', the nodes whose Name, label, AutomationId, ClassName, "
                     + "ControlType or typeNameAsName contains it, ignoring case, or whose DataContext type does where "
                     + "that context starts (not on every node below that inherits it); each with its path and without "
                     + "its subtree, up to 50. Use it to find a path to start from: 'TextEditor' finds the text editors "
                     + "on screen, the selected code tab's and the Immediate window's among them, and 'PropertiesTool' "
                     + "the Properties window. Only what is in the tree is found, so not a document in a tab that is not "
                     + "selected, or a dialog page that is not selected. Every node is searched, interactive or not, to "
                     + "'maxDepth' below 'root'; the reply's "
                     + "'note' says how many matched and what was not searched.")]
        string? match = null,
        CancellationToken ct = default)
    {
        // Below 1 the start node itself is the cut-off, so it comes back truncated with nothing walked, and the
        // advice to dump again from its path would give the same reply forever.
        if (maxDepth < 1)
            return new VisualTreeResult($"maxDepth must be at least 1; it was {maxDepth}", null, null);
        if (match is not null && string.IsNullOrWhiteSpace(match))
            return new VisualTreeResult("'match' is empty, which every node would match; omit it for the whole tree.", null, null);

        string? activeDocumentPath = null;
        var result = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (NativeMenuBar.IsScope(window))
            {
                var bar = new NativeMenuBar();
                var (tree, menuError) = bar.Dump(root, maxDepth, match is null && interactiveOnly);
                if (tree is null) return new VisualTreeResult(menuError, "menubar", null);
                if (match is null) return new VisualTreeResult(null, "menubar", tree, Note: bar.Note);
                var (items, menuTotal, menuUnsearched) = UiAutomationDriver.Find(tree, match, MatchLimit);
                return new VisualTreeResult(null, "menubar", null, [.. items], bar.Note + MatchNote(match, menuTotal, menuUnsearched));
            }
            var (active, label, error) = ResolveActiveWindow(window);
            if (active is null)
                return new VisualTreeResult(error, null, null);

            Control start = active;
            var basePath = "Window";
            if (root is not null)
            {
                var (resolved, resolveError) = ResolveIn(active, window, root);
                if (resolved is null)
                    return new VisualTreeResult(resolveError, label, null);
                start = resolved;
                basePath = root;
            }

            var focus = UiAutomationDriver.FocusIn(active);
            if (match is null)
            {
                activeDocumentPath = ActiveDocumentPath(start, basePath, ctx.DocumentDockService.ActiveTab);
                var tree = UiAutomationDriver.Dump(start, basePath, maxDepth, interactiveOnly);
                return new VisualTreeResult(null, label, tree,
                    Note: tree is { Children.Length: 0, Truncated: not true } ? EmptyTreeNote(start, basePath, root, interactiveOnly) : null,
                    FocusedPath: focus.FocusedPath, FocusReason: focus.FocusReason);
            }

            // Every node, interactive or not: a Label or a pane is as much an answer as a button.
            var (matches, total, unsearched) = UiAutomationDriver.Find(
                UiAutomationDriver.Dump(start, basePath, maxDepth, interactiveOnly: false), match, MatchLimit);
            var options = active.GetVisualDescendants().OfType<Control>().Prepend(active)
                .Select(c => c.DataContext).OfType<OptionsViewModel>().FirstOrDefault();
            return new VisualTreeResult(null, label, null, [.. matches], MatchNote(match, total, unsearched,
                    label == "MainWindow" ? ctx.DocumentDockService : null, options?.RootNodes, options?.SelectedNode),
                focus.FocusedPath, focus.FocusReason);
        });
        // Off the UI thread: the tree is plain data by now, and sizing a large one takes a few serializations.
        if (result is { Root: { } tree, Matches: null })
        {
            var (fitted, fitNote) = FitToReply(tree, activeDocumentPath);
            result = result with
            {
                Root = fitted,
                Note = fitNote is null ? result.Note : fitNote + (NativeMenuBar.IsScope(window) ? " " + result.Note : "")
            };
        }
        var shown = result.Root is { } root2 ? [root2] : result.Matches ?? [];
        return result with
        {
            FlagsNote = NativeMenuBar.IsScope(window) && FlagsNote(shown) is not null
                ? "isHidden true marks a native item with IsVisible false, or a top-level item without a submenu, which macOS doesn't draw. Native menu interaction refuses hidden items."
                : FlagsNote(shown),
            Note = ScriptedFileDialogs.WithNativePickerNote(result.Note)
        };
    }

    /// <summary>
    /// What <c>isHidden</c> and <c>isOffscreen</c> mean, for the flags the reply's nodes carry, or null when none carries
    /// either. Moved here from the description, which had no room for it (#2566), so it is read where the flags are.
    /// </summary>
    internal static string? FlagsNote(IEnumerable<UiNode> nodes)
    {
        bool hidden = false, offscreen = false;
        var pending = new Stack<UiNode>(nodes);
        while (pending.Count > 0 && !(hidden && offscreen))
        {
            var node = pending.Pop();
            hidden |= node.IsHidden == true;
            offscreen |= node.IsOffscreen;
            foreach (var child in node.Children)
                pending.Push(child);
        }
        var parts = new List<string>();
        if (hidden)
            parts.Add("isHidden true marks a control that is in the tree but does not show, and is absent on one that "
                      + "shows; interact refuses all but invoke_command and set_property on it.");
        if (offscreen)
            // A row cut off in part reads false, which a first-contact caller took the old wording to deny (#2566).
            parts.Add("isOffscreen true means a control is clipped or scrolled out of view, and one only partly cut off "
                      + "reads false; it says nothing about whether it shows: scroll it into view, or 'select' an item by "
                      + "its text.");
        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    /// <summary>
    /// Why a dump's tree came back empty (#2725): the window or node holds nothing showing, or <c>interactiveOnly</c> left out
    /// everything below it. An empty <c>children</c> list alone could mean either, and a caller had to guess. A node the walk
    /// cut off is <c>truncated</c> instead, and isn't this.
    /// </summary>
    internal static string EmptyTreeNote(Control start, string basePath, string? root, bool interactiveOnly)
    {
        var where = root is null ? "This window" : $"'{root}'";
        // One level unfiltered is enough to tell: anything showing below would be there. A hidden node, such as a form's
        // empty menu bar, is nothing a caller can see or use.
        var parts = interactiveOnly
            ? UiAutomationDriver.Dump(start, basePath, 1, interactiveOnly: false).Children.Count(c => c.IsHidden != true)
            : 0;
        return parts > 0
            ? $"{where} has nothing interactive below it, so interactiveOnly left out {parts} part{(parts == 1 ? "" : "s")} "
              + "that show, such as text: pass interactiveOnly false to see them."
            : $"{where} holds no controls. Anything drawn on it, such as a picture, what Print or Line drew, or a list's "
              + "drawn items, is not a control: take_snapshot shows it.";
    }

    // Enough to choose from; past it the caller is told to narrow the text or the root, not handed the whole tree again.
    private const int MatchLimit = 50;

    /// <summary>
    /// The most characters a dump's tree is given. Claude Code (2.1.310, read from its code) saves an MCP tool's text reply
    /// over 50,000 characters to a file for the model to read in chunks, counting characters, not tokens. So the first
    /// call a caller makes, the whole IDE window at 66,000 to 84,000 characters, gave nothing it could read in the reply
    /// (#1982). This leaves 10,000 for the rest of the reply: the note, focusedPath and any modalDialog.
    /// </summary>
    internal const int TreeCharacterBudget = 40_000;

    /// <summary>
    /// The tree as it is when it fits <see cref="TreeCharacterBudget"/>; otherwise omit hidden nodes' children first,
    /// then cut other branches at the most levels down that fit, or at one, keeping the active document.
    /// The note says what was cut and how to see the rest.
    /// </summary>
    internal static (UiNode Tree, string? Note) FitToReply(UiNode tree, string? activeDocumentPath = null)
    {
        var full = SizeOf(tree);
        if (full <= TreeCharacterBudget)
            return (tree, null);

        static string N(int n) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        // Keep the requested root's children so dumping again from a hidden node still makes progress.
        var showing = tree with { Children = [.. tree.Children.Select(c => CutHidden(c, activeDocumentPath))] };
        var hiddenCut = SizeOf(showing) != full;
        var hiddenNote = hiddenCut ? "First, children below hidden nodes were omitted. " : "";
        if (hiddenCut)
            tree = showing;
        if (SizeOf(tree) <= TreeCharacterBudget)
            return (tree, $"This tree is about {N(full)} characters, more than some clients take inline in a reply. "
                          + hiddenNote + "A node marked \"truncated\" holds more: dump again with its path as 'root' to see below it, "
                          + "or use 'match' to find a control by its name or type.");

        var documentNote = activeDocumentPath is null ? "" : "The active document subtree was kept to the requested depth. ";
        var deepest = DepthOf(tree);
        // Only one level below it, so there is no level to cut: it is its children that are many.
        if (deepest <= 1)
            return (tree, hiddenNote + $"The tree is about {N(full)} characters, more than some clients take inline in a reply, though it "
                          + "goes only one level down, since this node has many children: scope it with 'root', or use "
                          + "'match' to find a control by its name or type.");

        // A tree's size grows with every level kept, so the most levels that fit are found by halving.
        var (low, high) = (1, deepest - 1);
        var (cut, size) = (CutAt(tree, 1, activeDocumentPath), 0);
        size = SizeOf(cut);
        while (low < high)
        {
            var mid = (low + high + 1) / 2;
            var candidate = CutAt(tree, mid, activeDocumentPath);
            var candidateSize = SizeOf(candidate);
            if (candidateSize <= TreeCharacterBudget)
                (low, cut, size) = (mid, candidate, candidateSize);
            else
                high = mid - 1;
        }

        var note = hiddenNote + documentNote + $"This tree is about {N(full)} characters, more than some clients take inline in a reply, so "
                   + (activeDocumentPath is null ? "it was cut " : "other branches were cut ") + $"{low} level{(low == 1 ? "" : "s")} down, about {N(size)} characters. A node marked \"truncated\" "
                   + "holds more: dump again with its path as 'root' to see below it, or use 'match' to find a control by "
                   + "its name or type.";
        if (size > TreeCharacterBudget)
            note += activeDocumentPath is null
                ? " It is still over the limit one level down, since this node has many children: scope it with 'root'."
                : " It is still over the limit with other branches cut one level down and the active document kept: scope it with 'root'.";
        return (cut, note);
    }

    internal static string? ActiveDocumentPath(Control start, string basePath, object? document)
    {
        if (document is null)
            return null;
        var view = start.GetVisualDescendants().OfType<UserControl>().FirstOrDefault(c =>
            c.IsEffectivelyVisible && ReferenceEquals(c.DataContext, document));
        return view is null ? null : UiAutomationDriver.PathWithin(start, basePath, view);
    }

    // Inside the active document too: what is hidden there shows no more than anywhere else, and the designer's own hidden
    // draw preview and rubber band are in every form's tree (#2231). The document's own node is never cut.
    private static UiNode CutHidden(UiNode node, string? documentPath) => node.IsHidden == true && node.Path != documentPath
        ? CutAt(node, 0)
        : node with { Children = [.. node.Children.Select(c => CutHidden(c, documentPath))] };

    private static int SizeOf(UiNode tree) => System.Text.Json.JsonSerializer.Serialize(tree, ReplyJson.Options).Length;

    private static int DepthOf(UiNode node) => node.Children.Length == 0 ? 0 : 1 + node.Children.Max(DepthOf);

    // Keeps 'levels' levels below the node, and marks a node whose children are cut away truncated. Not the same as a
    // dump with that maxDepth under interactiveOnly, which also keeps a node at the cut-off whose children it never
    // looked at: here they were looked at, so a branch with nothing interactive is already gone (#1982 review).
    private static UiNode CutAt(UiNode node, int levels, string? documentPath = null)
    {
        if (node.Path == documentPath)
            return node;
        var ancestor = documentPath?.StartsWith(node.Path + "/", StringComparison.Ordinal) == true;
        return levels <= 0 && !ancestor
            ? node with { Children = [], Truncated = node.Children.Length > 0 || node.Truncated == true ? true : null }
            : node with { Children = [.. node.Children.Select(c => CutAt(c, Math.Max(0, levels - 1), documentPath))] };
    }

    internal static string MatchNote(string match, int total, int unsearched,
        IDocumentDockService? dock = null,
        IEnumerable<OptionsNodeViewModel>? pages = null,
        OptionsNodeViewModel? selectedPage = null)
    {
        var note = total switch
        {
            0 => $"Nothing matches '{match}'. Name, label, AutomationId, ClassName, ControlType, typeNameAsName and the "
                 + "DataContext type are searched, as text that contains it, ignoring case.",
            1 => $"1 node matches '{match}'.",
            _ when total > MatchLimit => $"{total} nodes match '{match}'; the first {MatchLimit}, in tree order, are listed. "
                                         + "Narrow 'match', or scope with 'root'.",
            _ => $"{total} nodes match '{match}'.",
        };
        if (unsearched > 0)
            note += $" {unsearched} {(unsearched == 1 ? "branch" : "branches")} stopped at maxDepth and {(unsearched == 1 ? "was" : "were")} "
              + "not searched: raise maxDepth, or search again from a truncated node's path as 'root'.";
        var shownTabs = dock?.ShownTabs ?? [];
        var tabs = dock?.AllTabs.Where(t => !shownTabs.Contains(t)).Select(t => t.Title ?? "").ToArray() ?? [];
        if (tabs.Length > 0)
            note += $" {tabs.Length} open tab(s) are not selected, and what they hold is not in the tree: "
                    + string.Join(", ", tabs.Select(t => $"'{t}'")) + ". activate_document_tab brings one to the front.";

        IEnumerable<string> UnselectedPages(IEnumerable<OptionsNodeViewModel> nodes,
            string prefix = "")
        {
            foreach (var node in nodes)
            {
                var title = prefix + node.Title;
                if (node.Page is not null && !ReferenceEquals(node, selectedPage))
                    yield return title;
                foreach (var child in UnselectedPages(node.Children, title + " > "))
                    yield return child;
            }
        }
        var omittedPages = UnselectedPages(pages ?? []).ToArray();
        if (omittedPages.Length > 0)
            note += $" {omittedPages.Length} page(s) are not selected, and what they hold is not in the tree: "
                    + string.Join(", ", omittedPages.Select(p => $"'{p}'"))
                    + ". Use dump_visual_tree to find the category tree, then interact 'expand' on its category "
                    + "and 'select' on a page to search its contents.";
        return note;
    }

    [McpServerTool(Name = "inspect_element")]
    [DescribesEnum(typeof(Avalonia.Automation.ExpandCollapseState))]
    [DescribesEnum(typeof(WindowDecorations))]
    [DescribesEnum(typeof(WindowState))]
    [DescribesEnum(typeof(HexIDE.Automation.PointerSource))]
    [Description("Inspects 'target' (dump_visual_tree path, same 'window'): identity, providers, 'isFocused', 'isKeyboardFocusable', and 'boundingRect' (x/y/width/height in DIPs from client top-left, including popups; boundingRectNote if unavailable; map with take_snapshot's scale/offsets). Reports value with 'isReadOnly' (with a value provider), toggle state, 'expandCollapseState' (Collapsed, Expanded, PartiallyExpanded, LeafNode, with an expand/collapse provider), 'selectionItems', what is selected, not the list's items; 'items' gives texts for select (off-screen too; dropdowns while open); 'itemCount', how many items, hidden too, a scroll bar/slider's 'range' (value, minimum, maximum, isReadOnly), and 'pointer': runtime mousePointer number/name, what it 'shows', 'setBy' (Own, Override as Screen.MousePointer sets, Style) on 'setOn'; absent if none is set. 'frame': canResize, windowDecorations (None, BorderOnly, Full), canMinimize, canMaximize, showInTaskbar, windowState (Normal, Minimized, Maximized, FullScreen). 'owner': Avalonia's owner as {name, title}, name its 'window' value (as Form1#2), or null. On Windows, nativeOwner is GW_OWNER's, likewise or {title, className} if foreign; null if none. They can differ; Windows stacks and minimizes by the OS owner, which VB6 fidelity follows. nativeStyle and nativeExStyle are the HWND's GWL_STYLE/GWL_EXSTYLE masks, or nativeStyleNote says why not. Lists DataContext public commands, Command-bound methods and properties for interact's reflection actions, with readable values. An inherited DataContext lists only its resolved Command; 'dataContextNote' says what was left out and why, and 'dataContextOwner' gives the owner's path. An editor's Document reads as a line count; the Immediate window's editor gives its text as 'value'. 'isHidden' is true for a control in the tree that does not show, and absent when it does.")]
    public async Task<InspectResult> InspectElementAsync(
        [Description("A path from dump_visual_tree, including ContextMenu/Flyout segments for attached popups. Pass the same 'window' as the dump it came from.")]
        string target, [Description(WindowParameter)] string? window = null, CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (NativeMenuBar.IsScope(window))
            {
                var (element, menuError) = new NativeMenuBar().Inspect(target);
                return new InspectResult(menuError, "menubar", element);
            }
            var (active, label, error) = ResolveActiveWindow(window);
            if (active is null)
                return new InspectResult(error, null, null);

            var (control, resolveError) = ResolveIn(active, window, target);
            if (control is null)
                return new InspectResult(resolveError, label, null);

            return new InspectResult(null, label, UiAutomationDriver.Inspect(control, target, active));
        });
    }

    [McpServerTool(Name = "interact")]
    [Description("Drives 'target' (a dump_visual_tree path) through UI Automation. 'action' lists the verbs; 'value' describes their arguments. Provider actions require their reported provider; choose invoke_command/set_property explicitly for reflection. click needs no provider: it moves there unless already there (MouseMove before MouseDown), then presses, releasing 50 ms later as separate input so the press handler runs first. It waits up to 1 s for a drawn frame to hit-test; its reply names the button, the keys held, press coordinates and landing, and, with to, release coordinates and recipient (capturer or hit-tested control); a point where nothing takes the pointer is refused, and nothing is pressed. A click that leaves its window inactive names the window still active and points to set_window_state with activate true. Code replies name line/column, project/document, breakpoint/bookmark, or a covering header/control and covered line. Every verb except invoke_command/set_property refuses a disabled target, naming a disabling container or blocking dialog to answer first, and one not showing (\"isHidden\": true in dump_visual_tree), as no person could reach it; those two reach its view model or its own Command. toggle, expand, collapse, set_value and set_property reply with the state read back. set_value on a non-editable ComboBox selects item text ignoring case; a miss names items. Other read-only values are refused. Document saves wait up to 2 s and report completion or still running, and any answer still armed. Find controls with dump_visual_tree/inspect_element. While a VB6 program runs or is paused 'auto' usually picks its form: pass 'window' \"ide\" to act on the IDE. " + ProgramWaitNote)]
    public async Task<InteractOutcome> InteractAsync(
        [Description("A path from dump_visual_tree, including ContextMenu/Flyout segments for attached popups.")]
        string target,
        [Description("One of: invoke (click a Button or menu item); select (pick a ComboBox or ListBox item, a DataGrid row or a tree node; with 'value', a row out of view is scrolled to first; with 'value' on a closed ComboBox, opens the list first and closes it after selecting or a miss; an already-open list closes on selection as a click does); add_to_selection / remove_from_selection (add a multi-select list item or remove a list/tree item without replacing the selection; the reply names the primary, on a designer the last control added); double_click (raise DoubleTapped, selecting the target first as a real double-click does, or commit a completion item; how the Project Explorer opens an item); click (press and release a pointer on the target as a real click does, so a running form raises MouseDown, Click and MouseUp; the only verb that presses; to drags, and hold stops before letting go; any control, a Label or a form's area included); release (let go of that held button); set_value (set a TextBox's text, or a fixed ComboBox's item; a box bound to a property is committed as Enter would); toggle (flip a CheckBox); expand / collapse (a dropdown, tree node, expander or menu, or else the context menu or flyout the control owns); set_range_value (set a Slider or ScrollBar, as dragging its thumb would); scroll (moves the target's own scroller or bars, so an editor or a DataGrid works, else the nearest container that scrolls that way); wheel (turn the mouse wheel over the target as a person does, so its own wheel handling runs; the reply says what moved); invoke_command and set_property (reflection: use the DataContext members inspect_element lists, or value Command for the target's resolved command); close (the target's window, as its close box does; a Yes/No or Abort/Retry/Ignore MsgBox or the run-time error dialog refuses, a form's QueryUnload may; not the IDE's main window).")]
        string action,
        [Description("For set_value: text; set_range_value: number; scroll (up, down, left or right for a page; line_up, line_down, line_left or line_right for a line; home or end for the top or bottom) and the reflection actions (invoke_command: Command runs the target’s resolved Command with its CommandParameter, checking CanExecute; otherwise the name of an ICommand property, or of a method XAML binds as a Command with no CommandParameter, refused when its Can<name>(object) returns false; set_property: \"PropertyName=NewValue\"). For select, the item text to match; omit it when 'target' already points at the item. For wheel: up, down, left or right, then notches (default 1) and an optional x,y, as 'down 3'. Optional for click: a point 'x,y' relative to the target's top-left ('.' for decimals; the centre when omitted), a button, left, right or middle (left when omitted), any of shift, ctrl and alt to hold, and double for two clicks, in any order and separated by spaces, as in '10,5 right double' or 'double'; append to x,y or to <path>:x,y to drag (paste a dump_visual_tree path, including spaces); release coordinates are relative to that control, or the target without a path; to cannot accompany double; add hold to a drag to stop before its release, with the button still down at the to point until action release. While it is held, every reply's heldButton says where, a snapshot or a dump shows the drag in progress, click, double_click and hover are refused, and keys still go. For release: x,y relative to the target, or <path>:x,y, moves the held button there first; with no value it lets go where it is held. Code windows, text and margins also take 1-based line:N or line:N,col:M for click/double_click; off-screen lines scroll into view; invalid lines report the line count. With no call for 120 s a hold is abandoned; heldButton says how, and the next reply what it did.")]
        string? value = null,
        [Description(WindowParameter)]
        string? window = null,
        CancellationToken ct = default)
    {
        if (NativeMenuBar.IsScope(window))
        {
            UiAutomationDriver.ProgramWatch? menuWatch = null;
            var barNote = "";
            // Read before the action so a refusal it reaches can be reported in this reply (#7358).
            var menuRefusalsBefore = ScriptedFileDialogs.RefusalsTaken;
            var native = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (ScriptedFileDialogs.NativePickerNote is { } picker)
                    return new InteractOutcome(false, "native-menu", null, picker);
                var bar = new NativeMenuBar();
                barNote = bar.Note;
                // A running form's menu Click runs in its program, after the action returns: wait for it, as a
                // window's interact does, so the state read back is the program's (#5066's Kronos check).
                menuWatch = UiAutomationDriver.WatchProgram(bar.BarWindow, () => ctx.DebugController.CurrentStop);
                return bar.Interact(target, action);
            });
            if (!native.Success)
                return native;
            native = await WaitForProgramAsync(menuWatch, native, ct);
            var state = await Dispatcher.UIThread.InvokeAsync(() => new NativeMenuBar().StateOf(target));
            var said = native.Detail ?? "";
            var detail = said + (said.EndsWith('.') ? " " : ". ") + state + " " + barNote.TrimEnd();
            return native with { Detail = WithFileDialogRefusal(detail, menuRefusalsBefore) };
        }
        using var documentSave = UiSaveFeedback.BeginDocumentSave();
        // Read before the action so a refusal it reaches can be reported in this reply (#7358).
        var refusalsBefore = ScriptedFileDialogs.RefusalsTaken;
        if (ScriptedFileDialogs.NativePickerNote is { } blocking)
            return new InteractOutcome(false, "peer", null, blocking);
        Control? acted = null;
        UiAutomationDriver.ProgramWatch? watch = null;
        // A Make asking whether to replace its archive: an action that answers the box is told what Make did then (#2718).
        var asking = HexIDE.Projects.MakeOutcomes.Latest is { Current: HexIDE.Projects.MakeOutcomes.Stage.Asking } make ? make : null;
        var outcome = await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (ScriptedFileDialogs.NativePickerNote is { } blockingNow)
                return new InteractOutcome(false, "peer", null, blockingNow);
            var (active, _, error) = ResolveActiveWindow(window);
            if (active is null)
                return new InteractOutcome(false, "peer", null, error);

            var (control, resolveError) = ResolveIn(active, window, target);
            if (control is null)
                return new InteractOutcome(false, "peer", null, resolveError);

            acted = control;
            // Read before the action: a MsgBox it answers closes, and loses what ties it to the program (#1232).
            watch = UiAutomationDriver.WatchProgram(active, () => ctx.DebugController.CurrentStop);
            // A click waits for its window's next frame, which a window opened a moment ago has yet to draw (#1065).
            return await UiAutomationDriver.InteractAsync(control, action, value);
        });

        // A click's release is its own input, raised once what the press set off has run.
        outcome = await UiAutomationDriver.FinishAsync(outcome);
        outcome = outcome with { Detail = await documentSave.AfterAsync(outcome.Detail, ct) };

        // A committed value is only known to have held once the source has reacted, and a refusal reacts from a
        // posted callback; this hop runs after it. (#625)
        if (outcome is { Success: true, Committed: true } && acted is not null && value is not null)
        {
            var refused = await Dispatcher.UIThread.InvokeAsync(
                () => UiAutomationDriver.RefusedCommit(acted, value), DispatcherPriority.Background);
            if (refused is not null)
                outcome = UiAutomationDriver.WithRefusal(outcome, refused);
        }
        // A running form's handler gives up the thread part way through, so the reply waits for it (#1232).
        outcome = await WaitForProgramAsync(watch, outcome, ct);
        // Whether a close closed is known only now: a form's close box asks the program, which unloads it first (#829).
        if (acted is not null && UiAutomationDriver.IsVerb(action, "close"))
            outcome = await Dispatcher.UIThread.InvokeAsync(() => UiAutomationDriver.AfterClose(acted, outcome, watch));
        if (outcome.Success && await MakeReply.AfterAnswerAsync(asking, ct) is { } made)
            outcome = outcome with { Detail = outcome.Detail is null ? made : outcome.Detail.TrimEnd('.') + ". " + made };
        outcome = outcome with { Detail = WithFileDialogRefusal(outcome.Detail, refusalsBefore) };
        return outcome with { Detail = ScriptedFileDialogs.WithNativePickerNote(outcome.Detail) };
    }

    private static string? WithFileDialogRefusal(string? text, long refusalsBefore)
    {
        var refusal = ScriptedFileDialogs.TakeUnreportedRefusal(refusalsBefore);
        if (refusal.Length == 0) return text;
        if (string.IsNullOrWhiteSpace(text)) return refusal.TrimStart();
        var said = text.TrimEnd();
        return (said.EndsWith('.') ? said : said + ".") + refusal;
    }

    [McpServerTool(Name = "type_text")]
    [Description("Types text into the control at 'target' (a path from dump_visual_tree) by inserting at the caret via the control's own API, replacing a selection as typing does (the reply says how many characters it replaced), reported as mechanism \"document\" because it is an edit and not key events ('mode' \"keyboard\" sends key events instead, as a person types, Shift's own key around a capital). Keyboard mode delivers protected edits: when the code window writes nothing, the reply says 'refused by the code window', reports the caret and quotes any status bar message that key set, or says it gave no message. In document mode a read-only or disabled surface is refused, as a person's typing would be — works on the code editor (AvaloniaEdit), which has no value provider for 'interact set_value'. See 'target' for descendant surface selection and refusals. See 'text' for line breaks. Use press_key for Enter/Tab/commands. In document mode, a code-window selection reaching the file's header or a member's Attribute lines, which only the IDE changes, has only its editable parts replaced, and the reply says what stayed; with nothing editable, or the caret in such a region, it is refused, naming the region and giving an editable offset into the whole file (get_file_content). At the end of a declaration whose Attribute lines follow it, or before or inside its trailing comment, the text from its first line break on goes after those lines, followed by any remaining comment text; the caret precedes that moved comment, with its line breaks written as the file's, as a person's paste does there; the reply says so and gives the caret's new offset. 'window' selects the top-level window. " + ProgramWaitNote)]
    public async Task<InteractOutcome> TypeTextAsync(
        [Description("A path from dump_visual_tree. A target that is not showing is refused. If the target is not itself a text surface, a descendant editor/textbox is used (AvaloniaEdit is preferred over incidental textboxes); the reply gives the path of the surface that took the text. A target holding more than one showing surface of the chosen kind is refused, with their paths listed. In the default mode a dropdown that is not editable is refused with a pointer to select.")]
        string target,
        [Description("The text to type. In the default mode, text over several lines is inserted verbatim: include \\n "
                     + "for each line break. It is exact, reliable, and not altered by live auto-indent or IntelliSense. "
                     + "For a typing cadence, call this once per line.")]
        string text,
        [Description(WindowParameter)] string? window = null,
        [Description("\"document\" (the default) inserts the text at the caret in one edit, exact and untouched by "
                     + "auto-indent, completion or auto-close. \"keyboard\" types it as a person does, a key at a time, to "
                     + "the focused control: KeyDown, TextInput and KeyUp per character, \\n as Enter and \\t as Tab, with "
                     + "key bindings tried first, so what typing drives runs. In a code window that is the completion "
                     + "request a letter makes, parameter info on ( and , on-type formatting, and auto-indent and the End a line break adds; "
                     + "after each key the language server's answer is waited for, up to 2 s. The text that lands may "
                     + "differ from what was sent, so read it back. A Tab that moves focus sends the rest to where focus "
                     + "went. The typing stops after sending a key the code window refuses; the reply reports the caret "
                     + "and any status bar message that key set, says which key was sent and what was not sent. It also stops "
                     + "when a dialog opens, over this window or another. Nothing is typed while a modal dialog is open "
                     + "over the window, as a person's keys would go to it. A control with no text box that takes focus, "
                     + "such as a running form's RichTextBox, is sent the keys too, and the reply says if it took none of "
                     + "their text. Its mechanism is \"keyboard\".")]
        string? mode = null,
        CancellationToken ct = default)
    {
        if (NativeMenuBar.IsScope(window)) return new InteractOutcome(false, "native-menu", null, NativeMenuBar.Unsupported);
        var keyboard = (mode ?? "document").Trim().ToLowerInvariant() switch
        {
            "document" or "" => false,
            "keyboard" => true,
            _ => (bool?)null,
        };
        if (keyboard is null)
            return new InteractOutcome(false, UiAutomationDriver.TypedMechanism, null,
                $"unknown mode '{mode}': use \"document\" or \"keyboard\"; nothing was typed");
        var mechanism = keyboard.Value ? UiAutomationDriver.KeyboardMechanism : UiAutomationDriver.TypedMechanism;

        UiAutomationDriver.ProgramWatch? watch = null;
        var outcome = await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var (active, _, error) = ResolveActiveWindow(window);
            if (active is null)
                return new InteractOutcome(false, mechanism, null, error);

            var (control, resolveError) = ResolveIn(active, window, target);
            if (control is null)
                return new InteractOutcome(false, mechanism, null, resolveError);

            // Read before the action: a MsgBox it answers closes, and loses what ties it to the program (#1232).
            watch = UiAutomationDriver.WatchProgram(active, () => ctx.DebugController.CurrentStop);
            return keyboard.Value
                ? await UiAutomationDriver.TypeKeysAsync(control, text, target, ct)
                : TypeDocumentText(control, text, target);
        });
        return await WaitForProgramAsync(watch, outcome, ct);
    }

    internal InteractOutcome TypeDocumentText(Control control, string text, string target)
    {
        var typed = UiAutomationDriver.TypeText(control, text, target);
        var surface = UiAutomationDriver.FindTextSurface(control);
        var document = surface switch
        {
            AvaloniaEdit.TextEditor editor => editor.Document,
            AvaloniaEdit.Editing.TextArea textArea => textArea.Document,
            _ => null,
        };
        if (typed.Success && surface?.DataContext is CodeEditorViewModel code
            && ReferenceEquals(code.Document, document)
            && ctx.ProjectRunnerService.CodeEditNote(edit: true) is { } note)
            // The detail is a phrase with no full stop of its own ("typed 24 char(s) into TextEditor").
            typed = typed with { Detail = typed.Detail + "." + note };
        return typed;
    }

    [McpServerTool(Name = "hover")]
    [Description("Moves the pointer onto the control at 'target' (a path from dump_visual_tree) through the window's input, watches for a tip, and reports its text: a declared ToolTip.Tip, such as a toolbar button's, and a tip a control raises from its own pointer handler, such as LSP quick-info and the debugger's Auto Data Tips in the code editor. A tip that is a control reads as its visible text blocks, joined with ' / '. The move is hit-tested as a real one is: when something else is drawn at the point the reply says what it landed on, and reports its tip; a disabled target shows a tip only with ToolTip.ShowOnDisabled, and the reply says it is disabled. When nothing is drawn at the point, or Avalonia's input cannot be reached, the move is raised on the control instead, which opens only the second kind, and the reply says so. Without 'x' and 'y' a code editor is hovered at its CARET, to hover an identifier; see 'x'. 'dwellMs' sets the watch length. See 'window' and 'modifiers'. When no tip opens, the reply adds the 'declared tip' of the control under the hovered point or its nearest ancestor that sets one, as a person would see there. The pointer then leaves the window, closing the tip, unless 'stay' keeps it there for a snapshot: 'tipBounds' places an opened tip in the window as inspect_element's boundingRect does, and 'detail' gives its offset from the point hovered. The cursor and pointer-over stay the hover's until the real mouse changes position; stay ignores known same-position restatements. " + ProgramWaitNote + " The reply reports Debug.Print output in 'printed', since the run began or the last reply that reported it, or says nothing was printed.")]
    public async Task<InteractOutcome> HoverAsync(
        [Description("A path from dump_visual_tree. A target that is not a code editor but contains one is hovered at "
                     + "that editor, the first showing under it, and the reply then names the editor and gives its path, "
                     + "as dump_visual_tree would print it.")]
        string target,
        [Description("With 'y', the point to hover, relative to the target's own top-left. Omit both and the point is "
                     + "the CARET for a code editor, so position it first with interact set_property CaretOffset, an "
                     + "offset into the whole file get_file_content returns, which is how you hover a particular "
                     + "identifier; and the centre of anything else.")]
        double? x = null,
        [Description("With 'x', the point to hover, relative to the target's own top-left; see 'x' for what omitting "
                     + "both does.")]
        double? y = null,
        [Description("How long to watch for a tip, in milliseconds: default 1500, from 0 to 10000. It must exceed the "
                     + "400ms quick-info dwell plus the language server's round trip.")]
        int dwellMs = 1500,
        [Description(WindowParameter)] string? window = null,
        [Description("True leaves the pointer on the point when the watch ends, for a snapshot: what it landed on keeps "
                     + "its pointer-over look, such as a flat toolbar button's hot image, and an opened tip stays open. "
                     + "The reply says whether it reads as under the pointer, as inspect_element's isPointerOver does. It "
                     + "lasts until the next click, drag or hover, in that window or another, or the real mouse's next move over it. "
                     + "Default false: the pointer leaves the window.")]
        bool stay = false,
        [Description("Join optional modifier keys with '+'. Use Ctrl (or Control), Shift, Alt, and Meta (also Cmd or Win). "
                     + "For a document link's hover look use Cmd on a Mac or Ctrl elsewhere. "
                     + "The keys travel on the move as a person's held keys would. No key is pressed or released.")]
        string? modifiers = null,
        CancellationToken ct = default)
    {
        if (!UiAutomationDriver.TryParseModifiers(modifiers, out var keys, out var modifierError))
            return new InteractOutcome(false, "pointer", null, modifierError);
        if (NativeMenuBar.IsScope(window)) return new InteractOutcome(false, "native-menu", null, NativeMenuBar.Unsupported);
        if (dwellMs is < 0 or > MaxHoverDwellMs)
            return new InteractOutcome(false, "pointer", null,
                $"dwellMs must be between 0 and {MaxHoverDwellMs}; it was {dwellMs}");

        UiAutomationDriver.HoverLanding? landing = null;
        UiAutomationDriver.ProgramWatch? program = null;

        // The move is hit-tested against what the window last drew, as click's press is: a window opened a moment ago has
        // drawn nothing, so its next frame is waited for first (#1265).
        var resolved = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var (active, _, error) = ResolveActiveWindow(window);
            if (active is null) return (null, error);
            var (control, resolveError) = ResolveIn(active, window, target);
            return (control, resolveError);
        });
        if (resolved.Item1 is not { } found)
            return new InteractOutcome(false, "pointer", null, resolved.Item2);
        await Dispatcher.UIThread.InvokeAsync(() => UiAutomationDriver.NextFrameDrawnAsync(found, UiAutomationDriver.ClickFrameWait));
        // Everything the capture holds by now is before this hover, so a quick-info request above it is this hover's (#2574).
        var watermark = await ctx.Capture.DrainAsync();

        var raised = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            program = UiAutomationDriver.WatchProgram(TopLevel.GetTopLevel(found) as Window, () => ctx.DebugController.CurrentStop);
            var outcome = UiAutomationDriver.Hover(found, x, y, target, keys, out var landed);
            landing = landed;
            // Protect the tooltip dwell too: opening its popup can restate the resting real mouse (#2666).
            if (stay && outcome.Success && landed is { ThroughWindowInput: true } protectedAt)
                UiAutomationDriver.StayHover(protectedAt.Receiver);
            return outcome;
        });

        if (!raised.Success || landing is not { } at) return raised;
        var sinceMove = System.Diagnostics.Stopwatch.StartNew();
        var hovered = at.Receiver;
        // The real mouse, or another hover running at the same time, takes the tip, and only the window's input says so (#2376).
        var watch = at.ThroughWindowInput
            ? await Dispatcher.UIThread.InvokeAsync(() =>
                TopLevel.GetTopLevel(hovered) is { } top && at.Receiver.TranslatePoint(at.Point, top) is { } point
                    ? new UiAutomationDriver.ForeignPointerWatch(top, point) : null)
            : null;
        string? moved = null;

        // POLLED. A tip opens after a dwell, and the move raised on the control in the fallback never set the pointer
        // over anything, so Avalonia closed the editor's tip again shortly after it opened: looking once when the dwell
        // expired reported "no tip" for a tip a human plainly saw on screen.
        //
        // Waited off the UI thread throughout: every tip this exists to surface comes from an async
        // continuation -- a 400ms dwell, then an await -- so holding the dispatcher would stop the very
        // thing being waited for and then report, accurately, that nothing happened.
        string? tip = null;
        string? declared = null;
        var enabled = true;
        // How long after the move the poll first saw a tip open (#2949), and the delay the control declares when none did.
        long? openedAfter = null;
        var showDelay = 0;
        // Where the tip was while it was open, beside the point hovered, both in the window: it closes when the hover ends,
        // so this is the only time its placement can be read (#1303).
        (Rect Bounds, Point Hovered)? placed = null;
        // What 'stay' adds to the reply, once the watch has run to its end (#2562).
        string? stayed = null;
        string? placementNote = null;
        // In a code window, why no tip opened (#2574).
        string? quickInfo = null;
        try
        {
            var deadline = Environment.TickCount64 + dwellMs;
            // A tip that is a control is open a moment before its text blocks have their text, so one read that soon found
            // none: a tip read as having no text keeps the poll going, and is reported only if no text comes (#2336).
            string? textless = null;
            while (tip is null && Environment.TickCount64 < deadline)
            {
                await Task.Delay(50, ct);
                Control? tipOwner = null;
                (tip, placed) = await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (DescribeOpenToolTip(hovered) is not { } open)
                        return ((string?)null, placed);
                    tipOwner = open.Owner;
                    var window = TopLevel.GetTopLevel(hovered);
                    return (open.Text,
                        window is not null && UiAutomationDriver.OpenTipBounds(open.Owner, window) is { } bounds
                            && at.Receiver.TranslatePoint(at.Point, window) is { } point
                            ? (bounds, point) : placed);
                });
                if (tip is not null)
                    openedAfter ??= sinceMove.ElapsedMilliseconds;
                if (tipOwner is not null && placed is null)
                {
                    var positioned = await Dispatcher.UIThread.InvokeAsync(() =>
                        UiAutomationDriver.WaitForTipPlacementAsync(tipOwner, ct));
                    if (!positioned)
                        placementNote = "; the compositor has not placed the tip yet, so its position is unknown; hover again to read it";
                    else
                        placed = await Dispatcher.UIThread.InvokeAsync(() =>
                            TopLevel.GetTopLevel(hovered) is { } window
                            && UiAutomationDriver.OpenTipBounds(tipOwner, window) is { } bounds
                            && at.Receiver.TranslatePoint(at.Point, window) is { } point
                                ? ((Rect Bounds, Point Hovered)?)(bounds, point) : null);
                }
                if (tip is not null && tip.EndsWith(UiAutomationDriver.NoTextToRead, StringComparison.Ordinal))
                    (textless, tip) = (tip, null);
            }
            tip ??= textless;

            // Nothing OPENED. Say so plainly -- and then, separately, say what the control declares, because the
            // caller's real question is usually "has this button the right tooltip?" and that is answerable from the
            // attached property even when Avalonia will not show it. The two are reported under different words on
            // purpose: "tip:" means a popup was observed open, "declared tip:" means only that the text is set.
            // Collapsing them would turn a limitation into a passing assertion.
            if (tip is null)
            {
                (declared, enabled, showDelay) = await Dispatcher.UIThread.InvokeAsync(() =>
                    (UiAutomationDriver.DeclaredToolTipAt(at.Receiver, at.Point), at.Receiver.IsEffectivelyEnabled,
                     UiAutomationDriver.DeclaredToolTipOwnerAt(at.Receiver, at.Point) is { } owner ? ToolTip.GetShowDelay(owner) : 0));
                // Read before the pointer leaves, which cancels a request still waiting and would report it as cancelled.
                quickInfo = await QuickInfoNoteAsync(at, watermark, dwellMs);
            }
        }
        finally
        {
            if (watch is not null)
                moved = await Dispatcher.UIThread.InvokeAsync(() => watch.Moved);
            // The pointer then leaves, closing the tip, so the next action finds the window with nothing over it: a tip
            // left open covered what a click was aimed at, and the click's press, raised on the control, never closed it.
            // With 'stay' it remains for a snapshot, and the next click, drag or hover ends it before acting (#2562). Its
            // state is read a moment later, with the watch still running, so the reply says what settled and what took it.
            var staying = stay && at.ThroughWindowInput && !ct.IsCancellationRequested;
            if (staying)
                await Task.Delay(UiAutomationDriver.StaySettle, CancellationToken.None);
            var settled = watch is null ? null : await Dispatcher.UIThread.InvokeAsync(() =>
            {
                var what = watch.Moved;
                watch.Dispose();
                return what;
            });
            if (staying)
                // Said already when no tip opened and the watch's account is the one the reply gives as what took it.
                stayed = await Dispatcher.UIThread.InvokeAsync(() =>
                    UiAutomationDriver.StayedNote(hovered, settled, saidAlready: tip is null && enabled && settled == moved));
            else if (at.ThroughWindowInput)
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (stay && TopLevel.GetTopLevel(hovered) is { } top)
                        UiAutomationDriver.EndStayingHover(top);
                    UiAutomationDriver.EndHover(hovered);
                });
            else if (stay)
                stayed = "; 'stay' left nothing under the pointer: the move was raised on the control, which sets nothing "
                         + "as under it";
        }

        if (stay && keys != Avalonia.Input.KeyModifiers.None)
            stayed += "; the modifiers were carried on that one move and no key is down";

        if (tip is not null)
            return await WaitForProgramAsync(program, placed is not { } where
                ? raised with { Detail = raised.Detail + "; tip: " + tip + TipOpenedAfter(openedAfter ?? 0) + placementNote + stayed }
                : raised with
                {
                    Detail = raised.Detail + "; tip: " + tip + " (" + TipPlacement(where.Bounds, where.Hovered) + ")"
                             + TipOpenedAfter(openedAfter ?? 0) + stayed,
                    TipBounds = [Round(where.Bounds.X), Round(where.Bounds.Y), Round(where.Bounds.Width), Round(where.Bounds.Height)],
                }, ct);

        // Said as a fact when input the hover did not send moved the pointer during the watch, whether or not a tip is
        // declared: quick info and Auto Data Tips declare none, and missed the same way (#2376). Not for a disabled target,
        // which opened none to take, and whose reply already says why.
        var took = enabled ? moved : null;
        var unopened = raised.Detail + "; no tip opened within " + dwellMs + "ms" + (took is null ? string.Empty : " (" + took + ")")
                       + (quickInfo is null ? string.Empty : "; " + quickInfo);
        return await WaitForProgramAsync(program, raised with
        {
            Detail = (declared is null
                ? unopened
                : unopened
                  + (took is not null ? string.Empty
                      : !at.ThroughWindowInput
                      ? " (the move was raised on the control, which Avalonia's ToolTipService never sees)"
                      : enabled ? " (" + ShowDelayNote(showDelay, dwellMs) + ")" : string.Empty)
                  + "; declared tip: " + declared) + stayed,
        }, ct);
    }

    /// <summary>How long after the move a tip was first seen open (#2949); the poll looks every 50 ms, so "about".</summary>
    internal static string TipOpenedAfter(long milliseconds) =>
        "; seen open about " + milliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture) + "ms after the move";

    /// <summary>
    /// What the delay a control declares says about a watch in which its tip did not open (#2949), so the next dwell
    /// can be chosen and not found by trying several.
    /// </summary>
    internal static string ShowDelayNote(int showDelayMs, int dwellMs)
    {
        var delay = "its ToolTip.ShowDelay is " + showDelayMs.ToString(System.Globalization.CultureInfo.InvariantCulture) + "ms";
        return showDelayMs >= dwellMs ? delay + ", longer than the watch: pass a dwellMs above that" : delay;
    }

    // The watch is bounded so a mistyped value cannot hold a call open for minutes. Refused rather than
    // clamped, because a clamped value left the reply quoting a dwell that never happened (#610).
    private const int MaxHoverDwellMs = 10_000;

    /// <summary>
    /// For a hover in a code window, what the editor asked for at the point and what became of it; null anywhere else.
    /// </summary>
    private async Task<string?> QuickInfoNoteAsync(UiAutomationDriver.HoverLanding at, long watermark, int dwellMs)
    {
        try
        {
            var route = await Dispatcher.UIThread.InvokeAsync(
                () => HexIDE.Forms.Views.CodeEditorView.RouteUnder(at.Receiver, at.Point));
            if (route is not { } where) return null;
            await ctx.Capture.DrainAsync();
            var asked = HoverQuickInfoNote.AskedSince(ctx.Capture.Snapshot(), watermark, DateTimeOffset.UtcNow);
            var extension = DocumentLanguage.ExtensionOf(where.DocumentUri);
            var registered = asked.Count > 0 ? [] : HoverQuickInfoNote.RegisteredFor(
                (ctx.LspClient as ILanguageConnectionRegistry)?.Connections ?? [], extension);
            return HoverQuickInfoNote.Describe(where, dwellMs, asked, registered, extension);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The account is an addition to the reply; the hover's own result stands without it.
            return "quick info: could not be read (" + ex.GetType().Name + ")";
        }
    }

    /// <summary>
    /// The text of a tooltip currently OPEN on a control, one of its ancestors, or one of its
    /// descendants; null when none is open.
    /// </summary>
    /// <remarks>
    /// <b>Reads the attached property rather than looking for a ToolTip in the window's visual tree, and the
    /// difference is the whole reason this works.</b> On the desktop a tooltip is realised in its own popup
    /// <c>TopLevel</c>, so it is NOT a visual descendant of the window that owns it — the same parenting that
    /// makes a context menu invisible to <c>take_snapshot</c> (see docs/mcp-server-gaps.md). A headless test
    /// does not show this, because headless popups are in-window overlays and a descendant walk finds them.
    ///
    /// <para>
    /// Ancestors are searched because the tip is set on whichever control owns it: the code editor attaches
    /// quick-info to its <c>TextEditor</c>, which may be above the element a caller addressed.
    /// </para>
    /// </remarks>
    /// <summary>Where a tip opened, from the point hovered: "its top-left 4 right of and 21 below the point hovered".</summary>
    internal static string TipPlacement(Rect tip, Point hovered)
    {
        var (dx, dy) = (Round(tip.X - hovered.X), Round(tip.Y - hovered.Y));
        static string N(double v) => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        return $"its top-left {N(Math.Abs(dx))} {(dx < 0 ? "left" : "right")} of and {N(Math.Abs(dy))} "
               + $"{(dy < 0 ? "above" : "below")} the point hovered";
    }

    private static double Round(double v) => Math.Round(v, 1);

    private static (string Text, Control Owner)? DescribeOpenToolTip(Control? from)
    {
        if (from is null) return null;

        // Ancestors AND descendants. The tip is set on whichever control owns it, which is rarely the one
        // a caller addressed: the code editor attaches quick-info to its TextEditor, several levels BELOW
        // the CodeEditorView a path resolves to. Walking only upwards finds nothing and reports no tip for
        // one that is plainly open.
        for (var c = from; c is not null; c = c.Parent as Control)
            if (TipOn(c) is { } fromAncestor) return (fromAncestor, c);

        foreach (var c in from.GetVisualDescendants().OfType<Control>())
            if (TipOn(c) is { } fromDescendant) return (fromDescendant, c);

        return null;
    }

    private static string? TipOn(Control c) =>
        ToolTip.GetIsOpen(c) && UiAutomationDriver.TipText(ToolTip.GetTip(c)) is { } text ? text : null;
    [McpServerTool(Name = "press_key")]
    [Description("Presses a key on 'target' through window input: access keys (Alt+letter), menus and key bindings see it. 'modifiers' surround the key; it types its character. 'window' selects the window. Retains focus inside target. Unmodified Escape stays in a focused attached menu or flyout placed on target's ancestor; the reply names its path. A window with nothing focused gets the key itself. Otherwise focuses the DEEPEST input surface under 'target' (a code editor's TextArea), else its first showing focusable descendant; if none, it fails. A focus move reports both paths and raises focus events. The mechanism is 'window-input', or 'routed-key' when focus or platform input was unavailable and KeyDown/KeyUp were raised on the surface instead, which skips access keys; refusals before delivery read 'keyboard'. In a code window, Delete/Back, Delete Line, Cut, Paste and Tab/Shift+Tab over a selection that takes in protected text (the header or a member's Attribute lines) edit its editable parts and say what was left. Keys also reach protected text. When it writes nothing there, the reply says 'refused by the code window', reports the caret and quotes any status bar message that key set, or says it gave no message; the header and Attribute lines stay protected. Deleting a declaration's whole line deletes its Attribute lines too, and is not refused. Navigation is never refused. Document saves wait up to 2 s and report completion or still running, and any answer still armed. Waits up to 2 s for completion, parameter info and on-type formatting, including applied edits, then reports the caret; a budget expiry says so. Refuses disabled controls or a blocking modal dialog. " + ProgramWaitNote)]
    public async Task<InteractOutcome> PressKeyAsync(
        [Description("A control's path from dump_visual_tree, including ContextMenu/Flyout segments for attached popups.")] string target,
        [Description("An Avalonia Key name: Enter, Tab, Back, Delete, Escape, Down, S, ... A chord written as one, such as 'Ctrl+H', is read as key 'H' with modifiers 'Ctrl', and the reply says so.")] string key,
        [Description("Optional. Join modifier keys with '+', as in 'Ctrl+Shift'. "
                     + "Use Ctrl (or Control), Shift, Alt, and Meta (also Cmd or Win). "
                     + "Meta is the ⌘ key on a Mac and the Windows (or Super) key elsewhere.")]
        string? modifiers = null,
        [Description(WindowParameter)] string? window = null,
        CancellationToken ct = default)
    {
        if (NativeMenuBar.IsScope(window)) return new InteractOutcome(false, "native-menu", null, NativeMenuBar.Unsupported);
        using var documentSave = UiSaveFeedback.BeginDocumentSave();
        // Read before the action so a refusal it reaches can be reported in this reply (#7358).
        var refusalsBefore = ScriptedFileDialogs.RefusalsTaken;
        UiAutomationDriver.ProgramWatch? watch = null;
        var outcome = await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var (active, _, error) = ResolveActiveWindow(window);
            if (active is null)
                return new InteractOutcome(false, "keyboard", null, error);

            var (control, resolveError) = ResolveIn(active, window, target);
            if (control is null)
                return new InteractOutcome(false, "keyboard", null, resolveError);

            // Read before the action: a MsgBox it answers closes, and loses what ties it to the program (#1232).
            watch = UiAutomationDriver.WatchProgram(active, () => ctx.DebugController.CurrentStop);
            return await UiAutomationDriver.PressKeyAsync(control, key, modifiers, target, ct);
        });
        outcome = outcome with { Detail = await documentSave.AfterAsync(outcome.Detail, ct) };
        outcome = await WaitForProgramAsync(watch, outcome, ct);
        return outcome with { Detail = WithFileDialogRefusal(outcome.Detail, refusalsBefore) };
    }

    // Active window for the automation tools: any visible window over the main window, modal or not, such as Find
    // (#1264) (mirrors take_snapshot) so dialogs are addressable with no extra parameter.
    private static (Window? window, string? label, string? error) ResolveActiveWindow(string? scope = null, bool ideByDefault = false)
    {
        var lifetime = Avalonia.Application.Current!.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        var mainWindow = lifetime?.MainWindow;
        if (mainWindow is null)
            return (null, null, "No main window");

        var (window, error) = HexIDE.IDE.ForegroundWindow.Pick(scope, mainWindow, lifetime!.Windows, ideByDefault);
        if (window is null)
            return (null, null, error);

        var label = window != mainWindow ? DescribeWindow(window) : "MainWindow";
        return (window, label, null);
    }

    /// <summary>
    /// <paramref name="path"/> resolved in <paramref name="active"/>, with a failure naming that window when "auto" picked
    /// one over the IDE's own. See <see cref="HexIDE.IDE.ForegroundWindow.Resolve"/>.
    /// </summary>
    private static (Control? control, string? error) ResolveIn(Window active, string? scope, string path)
    {
        if (path == "MenuBar" || path.StartsWith("MenuBar/", StringComparison.Ordinal))
            return (null, NativeMenuBar.WindowPathError);
        var main = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        var (control, error) = main is null
            ? UiAutomationDriver.Resolve(active, path)
            : HexIDE.IDE.ForegroundWindow.Resolve(path, scope, active, main, DescribeWindow(active));
        if (control is null && error is not null && NativeMenuBar.WindowPathHint(active, DescribeWindow(active), error) is { } hint)
            error += (error.EndsWith('.') ? " " : ". ") + hint;
        return (control, error);
    }

    /// <summary>
    /// A name the caller can act on. Title first, but it cannot be relied on: a VB6 `MsgBox` reaches the
    /// runtime with an empty caption (issue #131), and a blank label reads as "no dialog is open" — the
    /// exact confusion #61 existed to remove. Fall back to what the window is showing.
    /// </summary>
    private static string DescribeWindow(Avalonia.Controls.Window window)
    {
        if (!string.IsNullOrWhiteSpace(window.Title))
            return window.Title;
        return window.Content?.GetType().Name is { Length: > 0 } content ? content : "Dialog";
    }

    /// <summary>
    /// What a snapshot left out and why, or null when it drew every open popup: a popup reported on no screen, or so far
    /// from the window that both would not fit one image, which threw an unhandled "Positive number required" (#1960).
    /// </summary>
    internal static string? LeftOutNote(IReadOnlyList<HexIDE.Automation.SnapshotComposer.LeftOutPopup> leftOut) =>
        leftOut.Count == 0 ? null
            : $"Left out of this image: {string.Join("; ", leftOut.Select(p =>
                $"a {p.Kind} popup {(p.Located ? $"reported at screen pixels ({p.Rect.X}, {p.Rect.Y}), " : "")}{p.Rect.Width} × {p.Rect.Height}, {p.Reason}"))}. "
              + "The window and every other open popup are drawn, and dump_visual_tree still lists a left-out popup's controls.";

    /// <summary>A document tab's kind, as get_document_tabs reports it.</summary>
    private static string TabType(object tab) => tab switch
    {
        HexIDE.VisualDesigner.FormEditViewModel => "designer",
        ArchiveDocumentViewModel => "archive",
        BaseEditorWindowViewModel => "code",
        _ => "tool",
    };

    private DocumentTabInfo TabInfo(Dock.Model.Core.IDockable tab)
    {
        var editor = tab as BaseEditorWindowViewModel;
        var document = editor?.OpenDocument;
        var carried = (tab as RelatedDocumentEditorViewModel)?.RelatedDocument;
        var entry = (tab as ArchiveDocumentViewModel)?.Entry;
        // IsModified is what the tab's `*` is drawn from (#1797), and the title leaves the `*` out (#1945). A tool tab
        // or a read-only view holds nothing to save, so it reports nothing rather than a false that reads as "saved".
        return new DocumentTabInfo(tab.Title ?? "", TabType(tab),
            ReferenceEquals(tab, ctx.DocumentDockService.ActiveTab),
            entry?.Identity.ContainerPath ?? document?.Project.Name ?? carried?.Owner.Name,
            entry is not null ? ArchiveToolPaths.PathOf(entry) : document?.Name ?? carried?.Name,
            editor is { CanHoldUnsavedChanges: true } ? editor.IsModified : null, ctx.DocumentDockService.AreaOf(tab));
    }

    /// <summary>
    /// The document region after a tool changed it: the active tab and how many are open. The tab tools replied
    /// {"success":true} and nothing else, so a caller had to call get_document_tabs to learn what was now in
    /// front (#655).
    /// </summary>
    private string TabStateNote()
    {
        var count = ctx.DocumentDockService.AllTabs.Count();
        return ctx.DocumentDockService.ActiveTab is { } active
            ? $"Active tab: '{active.Title}' ({TabType(active)})"
              + ((active as BaseEditorWindowViewModel)?.OpenDocument is { } document ? $" [{document.Display}]" : "")
              + $"; {count} open."
            : $"No tab is active; {count} open.";
    }

    [McpServerTool(Name = "get_document_tabs")]
    [Description("Returns EVERY tab across all document areas, including splits, with area (0 for the first area, 1 for the next, in layout order; distinguishes equal titles), title, type, project, document, whether it is the active one, and isModified: whether the tab has unsaved changes. The tab marks those with a `*` that the title leaves out, so the title stays the one activate_document_tab and close_document_tab match. Project and document name a form, module or carried file's source; for an archive entry they are the container path and percent-escaped entry path returned by open_file. isModified is absent where nothing can be saved: a tool tab or a read-only view. Editable VB6 project-file tabs report it. It is per tab: a form's designer and code tabs each have one, and they can differ, so the form is unsaved if either is true. 'type' is 'designer' for a form or UserControl designer, 'code' for a source editor, 'archive' for a container entry, and 'tool' for a document that is not an editor at all — the Object Browser, the language-server connection list, the protocol inspector, an add-in's window. The IDE's own three are real tabs in the document region and used to be missing from this answer, which made an automation client believe a tab it could see on screen did not exist. get_open_editors answers the narrower question: the editors only, and which of them is active.")]
    public async Task<DocumentTabsResult> GetDocumentTabsAsync(CancellationToken ct)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            // The DOCK's tabs, not the editor service's list. The service tracks the editors it was asked
            // to open; the shell adds other documents to the same dock directly, and reporting only the
            // first set answers a different question from the one asked.
            var tabs = ctx.DocumentDockService.AllTabs
                .Select(TabInfo)
                .ToArray();
            return new DocumentTabsResult(tabs);
        });
    }

    [McpServerTool(Name = "activate_document_tab")]
    [Description("Brings a tab to the front, giving an editor keyboard focus. Pass `name` (a form, module or carried file's name) and optional `project`, matched without regard to case through the same lookup as open_file. An ambiguous document is refused with candidates. The document must already have an open tab. If both code and designer tabs are open, pass `type`: code or designer. Alternatively pass `title` from get_document_tabs, including for tool tabs (type tool) and archive entries (type 'archive'); a duplicate title is refused. A trailing unsaved `*` is accepted when no exact title matches; the note explains that the title omits it. A title no tab has is tried as a document name, used when one tab shows it. Pass either title or name, not both. The reply names the target's project and document when it has one, and its note identifies the active tab and count afterward.")]
    public async Task<MutateResult> ActivateDocumentTabAsync(string? title = null, string? name = null,
        string? project = null, string? type = null, CancellationToken ct = default)
    {
        return await FocusingTheActiveTabAsync(await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var lookup = name is null ? default : Find(name, project, carried: true);
            var (tab, error, matched) = FindTab(title, lookup, type, project, caption: true);
            if (tab is null)
                return Naming(new MutateResult(false, error), lookup);
            var found = ctx.DocumentDockService.TryActivateAny(d => ReferenceEquals(d, tab));
            return Naming(Naming(new MutateResult(found, null, matched + TabStateNote()), lookup),
                (tab as BaseEditorWindowViewModel)?.OpenDocument);
        }));
    }

    /// <summary>
    /// The tab a call names, or why it names none. <c>Matched</c> explains a title accepted as a document name
    /// or with its unsaved marker removed, and is null for an exact match.
    /// </summary>
    private (Dock.Model.Core.IDockable? Tab, string? Error, string? Matched) FindTab(
        string? title, NamedDocument lookup, string? type, string? project, bool caption = false)
    {
        if (title is not null && (lookup.Document is not null || lookup.Carried is not null || lookup.Error is not null || project is not null))
            return (null, "Pass either `title` or `name` with optional `project`, not both.", null);
        if (lookup.Error is not null)
            return (null, lookup.Error, null);
        if (title is null && lookup.Document is null && lookup.Carried is null)
            return (null, "Pass `name` with optional `project` for a document, or `title` for a tool tab. get_document_tabs lists both.", null);
        if (type is not null && type is not ("code" or "designer" or "archive" or "tool"))
            return (null, "Use `type`: code, designer, archive or tool, as get_document_tabs reports it.", null);
        var matches = ctx.DocumentDockService.AllTabs.Where(d =>
            (lookup.Document is { } document
                ? (d as BaseEditorWindowViewModel)?.OpenDocument == document
                : lookup.Carried is { } carried
                    ? (d as RelatedDocumentEditorViewModel)?.RelatedDocument == carried
                    : string.Equals(d.Title, title, StringComparison.OrdinalIgnoreCase))
            && (type is null || TabType(d) == type)).ToArray();
        string? matched = null;
        if (matches.Length == 0 && caption && title is not null && title.EndsWith('*'))
        {
            // Dock's ModifiedTemplate draws a separate "*" with spacing, rather than changing Title (#3930).
            var clean = title[..^1].TrimEnd();
            matches = ctx.DocumentDockService.AllTabs.Where(d =>
                string.Equals(d.Title, clean, StringComparison.OrdinalIgnoreCase)
                && (type is null || TabType(d) == type)).ToArray();
            matched = "The title leaves the unsaved marker out. ";
        }
        if (matches.Length == 0 && lookup.Document is null && lookup.Carried is null)
            return ByDocumentName(title!, type);
        return matches.Length switch
        {
            1 => (matches[0], null, matched),
            0 => (null, $"No open tab for {lookup.Document?.Display ?? $"{lookup.Project}/{lookup.Name}"}" + (type is null ? "." : $" of type '{type}'."), null),
            _ when matches.All(tab => TabType(tab) == "tool") => (null, "More than one tab matches. These are tool tabs. Use dump_visual_tree to locate the intended tab’s close button, then interact to invoke it. Tool tabs have no document name or project to distinguish them.", null),
            _ => (null, "More than one tab matches. Pass `name` and `project` to identify the document, and `type` (code or designer) to choose its tab. get_document_tabs lists them.", null),
        };
    }

    /// <summary>
    /// A title that is no tab's, taken as the name of a document the open tabs show (#3338).
    /// </summary>
    /// <remarks>
    /// A caller holds a document's name, as get_project_info lists it and open_file takes it, and a tab tool's
    /// <c>title</c> is the parameter it reaches for. A tab's title is built from that name, with the project before
    /// it and the view after, so "Var1" matched no tab titled "Probe2 - Var1 (Code)", and the first call was
    /// refused. Only a document exactly one tab shows is acted on. Several are refused, naming each and what picks
    /// one, since guessing between two tabs is no better than a refusal.
    /// </remarks>
    private (Dock.Model.Core.IDockable? Tab, string? Error, string? Matched) ByDocumentName(string title, string? type)
    {
        var showing = ctx.DocumentDockService.AllTabs
            .Select(d => (Tab: d, Document: (d as BaseEditorWindowViewModel)?.OpenDocument))
            .Where(t => t.Document is not null && string.Equals(t.Document.Name, title, StringComparison.OrdinalIgnoreCase)
                        && (type is null || TabType(t.Tab) == type))
            .ToArray();
        if (showing.Length == 0)
            return (null, NoSuchTab(title), null);
        if (showing.Length == 1)
            return (showing[0].Tab, null,
                $"No tab is titled '{title}', so it was taken as a document name: '{showing[0].Tab.Title}' is the one "
                + $"tab showing {showing[0].Document!.Display}. `name` is the parameter for a document. ");
        var documents = showing.Select(t => t.Document!).Distinct().ToArray();
        var picks = new List<string>();
        if (documents.Length > 1)
            picks.Add("`project` for the document");
        if (showing.Length > documents.Length)
            picks.Add("`type` (code or designer) for its tab");
        return (null, $"No tab is titled '{title}'. As a document name it fits {showing.Length} tabs: "
                      + string.Join(", ", showing.Select(t => $"'{t.Tab.Title}'"))
                      + $". Pass `name` \"{documents[0].Name}\" with {string.Join(" and ", picks)}.", null);
    }

    /// <summary>Says which tabs there are, rather than only that this one is not among them.</summary>
    /// <remarks>
    /// A bare "no tab called X" leaves a caller unable to tell a typo from a tab that never opened, and
    /// costs a second call to find out. The tabs are already in hand.
    /// </remarks>
    private string NoSuchTab(string title)
    {
        var open = ctx.DocumentDockService.AllTabs
            .Select(d => d.Title)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .ToArray();

        return open.Length == 0
            ? $"No document tab with title '{title}'. Nothing is open in the document region."
            : $"No document tab with title '{title}'. Open tabs: {string.Join(", ", open)}.";
    }

    [McpServerTool(Name = "close_document_tab")]
    [Description("Closes a tab; a save prompt can leave it open, which the note reports. Pass `name` (a form, module or carried file's name) and optional `project`, matched without regard to case through the same lookup as open_file. An ambiguous document is refused with candidates. If both code and designer tabs are open, pass `type`: code or designer. Alternatively pass `title` from get_document_tabs, including for tool tabs (type tool) and archive entries (type 'archive'); a duplicate title is refused, and a title no tab has is tried as a document name, used when one tab shows it. Pass either title or name, not both. The reply names the target's project and document when it has one, and its note identifies the active tab and count afterward.")]
    public async Task<MutateResult> CloseDocumentTabAsync(string? title = null, string? name = null,
        string? project = null, string? type = null, CancellationToken ct = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var lookup = name is null ? default : Find(name, project, carried: true);
            var (tab, error, matched) = FindTab(title, lookup, type, project);
            if (tab is null)
                return Naming(new MutateResult(false, error), lookup);
            var document = (tab as BaseEditorWindowViewModel)?.OpenDocument;
            var closed = ctx.DocumentDockService.TryCloseAny(d => ReferenceEquals(d, tab));
            if (!closed)
                return Naming(Naming(new MutateResult(false, "The tab could not be closed. " + TabStateNote()), lookup), document);
            var stillOpen = ctx.DocumentDockService.AllTabs.Any(d => ReferenceEquals(d, tab));
            return Naming(Naming(new MutateResult(true, null, matched + (stillOpen
                ? $"'{tab.Title}' is still open: closing it is waiting on an answer, most likely a save prompt, which "
                  + "dump_visual_tree shows. " + TabStateNote()
                : $"Closed '{tab.Title}'. " + TabStateNote())), lookup), document);
        });
    }

    [McpServerTool(Name = "invoke_menu_item")]
    [Description("Invokes a menu item by slash-separated path, e.g. 'Tools/Hello from TestAddin' or 'Add-Ins/TestAddin/Do Something'. Each segment is the text the menu displays, matched case-insensitively: 'Project/Add Module' reaches the item whose header is 'Add _Module' (the underscore marks the access key, wherever it falls), and a trailing '...' may be left off, so 'Tools/Options' reaches 'Options...'. A menu need not be open first: each submenu on the path gets its SubmenuOpened, as opening it does, so one filled then holds its items. An item whose header is a control is matched by its automation name, as dump_visual_tree names it. If a segment is not found, the error names the menu it looked in and every item that menu holds. Most built-in items are routed commands, which act on the control that has keyboard focus, as a real click does: one that belongs to a document (Tools/Add Procedure to a code window) needs focus in that document, which open_file, view_designer and activate_document_tab give it, as opening it by hand does; the refusal names what has focus instead. A checkable item with no command of its own, such as View/Minimap, is ticked or unticked, as a click does. Returns an error if the path cannot be resolved or the item cannot execute. The reply's 'note' names the item invoked, as its menu shows it. Document saves wait up to 2 s and report completion or still running, and any answer still armed. File/Make waits for its result: the program it wrote, with its size, or why it wrote none. The app menu is reached by its title as the first segment; running forms' native menus use interact with window: \"menubar\".")]
    public async Task<MutateResult> InvokeMenuItemAsync(string path, CancellationToken ct)
    {
        using var documentSave = UiSaveFeedback.BeginDocumentSave();
        // Read before the action so a refusal it reaches can be reported in this reply (#7358).
        var refusalsBefore = ScriptedFileDialogs.RefusalsTaken;
        if (ScriptedFileDialogs.NativePickerNote is { } blocking)
            return new MutateResult(false, blocking);
        var makes = HexIDE.Projects.MakeOutcomes.Started;
        var startsExternal = false;
        var invoked = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (ScriptedFileDialogs.NativePickerNote is { } blockingNow)
                return new MutateResult(false, blockingNow);
            var lifetime = Avalonia.Application.Current!.ApplicationLifetime
                as IClassicDesktopStyleApplicationLifetime;
            var window = lifetime?.MainWindow;
            if (window is null)
                return new MutateResult(false, "No main window");

            var appMenu = NativeMenu.GetMenu(Avalonia.Application.Current!);
            if (appMenu is not null && string.Equals(path.Split('/')[0], NativeMenuBar.AppTitle, StringComparison.OrdinalIgnoreCase))
            {
                var bar = new NativeMenuBar();
                var native = bar.InvokeApp(path);
                return new MutateResult(native.Success, native.Error,
                    native.Success ? native.Detail + ". " + bar.Note.TrimEnd() : native.Detail);
            }
            var menu = window.FindDescendantOfType<Menu>();
            if (menu is null)
                return new MutateResult(false, "No menu bar found in main window");

            // Through the resolved command rather than the MenuItem: an entry of a submenu bound to ItemsSource,
            // such as Recent Projects, has no MenuItem until that submenu is opened. (#544)
            var found = MenuPath.Resolve(menu.Items, path);
            if (found.Error is not null)
                return new MutateResult(false, found.Error + (appMenu is not null && found.Error.Contains("in the menu bar.", StringComparison.Ordinal)
                    ? ". App menu: " + NativeMenuBar.AppTitle : ""));

            // A checkable item such as View/Minimap has no command: a click moves its tick, which its binding carries
            // to the setting (#947).
            if (found.Command is null && found.Item is { HasSubMenu: false, ToggleType: not MenuItemToggleType.None } checkable)
            {
                if (!checkable.IsEffectivelyEnabled)
                    return new MutateResult(false, $"'{path}' cannot execute now: the item is disabled.");
                var ticked = UiAutomationDriver.ClickMenuItem(checkable);
                return new MutateResult(true, null, $"Invoked '{found.Header ?? path}'{ticked}.");
            }

            if (found.Command is not { } command)
                return new MutateResult(false, $"'{path}' is a submenu or has no command");

            if (!command.CanExecute(found.CommandParameter))
                return new MutateResult(false,
                    MenuCommandRefusal.Describe(found, path, () => FocusedElementName(window)));

            startsExternal = window.DataContext is MainViewViewModel root && ReferenceEquals(command, root.StartExternalDebugCommand);
            // The status bar says it to a person, so it's still invoked (#8927).
            var refusesStep = command == ApplicationCommands.StepIntoCommand || command == ApplicationCommands.StepOverCommand
                || command == ApplicationCommands.StepOutCommand ? ctx.ProjectRunnerService.StepFromIdle.Refusal : null;
            var note = UiSaveFeedback.Execute(command, found.CommandParameter, $"Invoked '{found.Header ?? path}'.");
            return refusesStep is null ? new MutateResult(true, null, note) : new MutateResult(false, refusesStep);
        });
        invoked = invoked with { Note = await documentSave.AfterAsync(invoked.Note, ct) };
        // Make runs on after its command returns, and said how it ended only in its own message box (#2671).
        if (invoked.Success && HexIDE.Projects.MakeOutcomes.Latest is { } make && make.Number > makes)
            invoked = invoked with { Note = invoked.Note + " " + await MakeReply.AwaitAsync(make, ct) };
        // The question before the launch opens after the command returns too (#1209).
        if (invoked.Success && startsExternal && ScriptedFileDialogs.NativePickerNote is null)
            invoked = invoked with { Note = invoked.Note + await ExternalStartNoteAsync(ct) };
        invoked = invoked with { Note = WithFileDialogRefusal(invoked.Note, refusalsBefore) };
        return invoked with { Note = ScriptedFileDialogs.WithNativePickerNote(invoked.Note) };
    }

    /// <summary>What has keyboard focus in <paramref name="window"/>, for a refusal that depends on it.</summary>
    private static string FocusedElementName(Window window)
    {
        if (TopLevel.GetTopLevel(window)?.FocusManager?.GetFocusedElement() is not Control focused)
            return "nothing has focus";
        // The nearest name up the tree: the focused control itself is usually an unnamed part of a template.
        var owner = focused.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => !string.IsNullOrEmpty(c.Name))?.Name;
        var context = focused.DataContext?.GetType().Name;
        return $"a {focused.GetType().Name}" + (owner is not null ? $" named '{owner}'" : "")
               + (context is not null ? $" showing {context}" : "");
    }

    /// <summary>
    /// The form, module or class a caller named, in any loaded project, or the reason it could not be named.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This replaces a helper that searched the startup project only and then built a key by interpolating
    /// the <em>caller's</em> spelling of the name (hexide-io/HexIDE#467). The stores compared their keys
    /// ordinally, so a client that wrote <c>form1</c> for <c>Form1</c> created a second entry the gutter
    /// never read, and the reply echoed that spelling back, which reads as confirmation. A name now
    /// resolves to a document before anything is keyed, and what comes back is the document's own name.
    /// </para>
    /// <para>
    /// The rule is <see cref="NamedDocuments"/>'s, in the IDE assembly, where <c>NamedDocumentsTests</c>
    /// test it.
    /// </para>
    /// </remarks>
    private NamedDocument ResolveDocument(string name, string? project) =>
        NamedDocuments.Resolve(ctx.ProjectManager.LoadedProjects, name, project);

    /// <summary>
    /// The project and document a reply names, as the IDE spells them, added to <paramref name="reply"/>.
    /// </summary>
    /// <remarks>
    /// A tool normalises the name it is given, since it matches without regard to case, so the reply has to
    /// carry the normalised form: the difference between the two is the whole of what a caller cannot otherwise
    /// see (#467). Read when the reply is built, so a rename the call made is the name reported.
    /// </remarks>
    private static MutateResult Naming(MutateResult reply, DocumentIdentity? document) =>
        document is null ? reply : reply with { Project = document.Project.Name, Document = document.Name };

    /// <summary>
    /// The project and document a lookup found, a carried file included, added to <paramref name="reply"/>; the
    /// reply unchanged when it found nothing.
    /// </summary>
    private static MutateResult Naming(MutateResult reply, NamedDocument found) =>
        found.Name is null ? reply : reply with { Project = found.Project, Document = found.Name };

    /// <summary>
    /// What a document holds after a mark was set on it, for the reply's note.
    /// </summary>
    /// <remarks>
    /// A reply that mutates reports the new state, and reports it when that state is empty: "cleared" is
    /// the answer a caller who passed an empty array is owed, and an empty note would read as a tool that
    /// did nothing.
    /// </remarks>
    private static string Held(DocumentIdentity document, IReadOnlyList<int> lines, string what) =>
        lines.Count == 0
            ? $"{document.Display} now has no {what}s."
            // The numbering said in the reply too, so a caller still holding a description from before #1245, when
            // bookmarks counted from 0, reads that it is one out.
            : $"{document.Display} now has {HexIDE.IDE.MarkLineRules.Marks(what, lines)}.";

    /// <summary>
    /// A name as the document tools resolve it: a form, module or class in any loaded project, else, where the
    /// tool takes one, a carried file. See <see cref="NamedDocuments.Find"/>.
    /// </summary>
    private NamedDocument Find(string name, string? project, bool carried) =>
        NamedDocuments.Find(ctx.ProjectManager.LoadedProjects, name, project, carried);

    /// <summary>
    /// A form, UserControl or property page to show or change in the designer, or why the name is not one. See
    /// <see cref="NamedDocuments.FindDesigner"/>.
    /// </summary>
    private NamedDesigner FindDesigner(string name, string? project) =>
        NamedDocuments.FindDesigner(ctx.ProjectManager.LoadedProjects, name, project);

    /// <summary>The code editor open on this document, if any, matched by identity rather than by name.</summary>
    private CodeEditorViewModel? CodeEditorOf(DocumentIdentity document) =>
        ctx.DocumentDockService.OpenDocuments.OfType<CodeEditorViewModel>().FirstOrDefault(e => e.Identity == document);

    private RelatedDocumentEditorViewModel? CarriedEditorOf(RelatedDocumentDefinition carried) =>
        ctx.DocumentDockService.OpenDocuments.OfType<RelatedDocumentEditorViewModel>().FirstOrDefault(e => e.RelatedDocument == carried);

    /// <summary>
    /// A carried file's text as its editor holds it, or else as it is on disk; or why there is none. The text
    /// get_file_content returns, so open_file's line is checked against the lines a caller read (#572, #2403).
    /// </summary>
    private (string? Text, string? Error) CarriedTextOf(RelatedDocumentDefinition carried)
    {
        if (CarriedEditorOf(carried) is { } open)
            return (open.Document.Text, null);
        if (carried.AbsolutePath is not { } path || !File.Exists(path))
            return (null, $"'{carried.Name}' is carried by {carried.Owner.Name}, but its file is not on disk"
                          + (carried.AbsolutePath is { } missing ? $" at {missing}" : "") + ".");
        var bytes = File.ReadAllBytes(path);
        var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        return (new System.Text.UTF8Encoding(false).GetString(bom ? bytes.AsSpan(3) : bytes.AsSpan()), null);
    }

    /// <summary>
    /// Why some of <paramref name="lines"/> cannot be marked in <paramref name="document"/>, or null when all can:
    /// a line it does not have, or a new mark on a read-only line. See <see cref="HexIDE.IDE.MarkLineRules.Refusal"/>.
    /// </summary>
    /// <remarks>
    /// Lines are counted as the code window counts them, from the top of the file with the header included: in
    /// the open window's buffer, else in the model's whole file. Counting the model's code section, as this did
    /// until #273 task 3.12, gave a different range depending on whether the window happened to be open.
    /// The text is <see cref="HexIDE.IDE.DocumentContent.TextOf"/>, the one set_file_content's reply counts and
    /// get_file_content returns, so the range this accepts and the range those state cannot drift apart.
    /// </remarks>
    private string? OutsideDocument(DocumentIdentity document, int[] lines, int first, string what, IReadOnlyCollection<int>? held = null)
    {
        var text = HexIDE.IDE.DocumentContent.TextOf(document, CodeEditorOf(document));
        return HexIDE.IDE.MarkLineRules.Refusal(text, document.Display, lines, held ?? [], first, what);
    }

    // ── The recorded language-server conversation ────────────────────────────
    //
    // Five thin wrappers. Everything they do lives in HexIDE.Core, in CaptureQueries and the ConversationLog it
    // reads, because the automation server is compiled out of distributed builds and the capture is not, so logic
    // the capture needs in order to be readable belongs on the other side of that line. That is a requirement
    // rather than taste. CaptureQueriesTests drive it there.

    [McpServerTool(Name = "list_lsp_messages")]
    [DescribesEnum(typeof(ConversationEntryKind))]
    [DescribesEnum(typeof(ConversationDirection))]
    [DescribesEnum(typeof(ConversationOutcome), "None")]
    [Description("Lists recorded language-server envelopes — time, direction, method, id, size, outcome and latency — without content. Envelopes are recorded always, armed or not; call it with no arguments for the whole timeline.\n\nIF THE ANSWER IS EMPTY, READ 'note': it says which reason applies. The commonest is that no server has started, because a server starts on the first document of a language it claims, so open a file first.\n\n'direction' is Sent, Received (including a line the server wrote to standard error or standard output) or Local (observed, not exchanged). 'kind' is Request, Response, ErrorResponse or Notification on the wire, plus six found nowhere else: Lifecycle (a process starting or stopping, and its exit code), StandardError (a line the server wrote there, verbatim, often its only word on a crash), StandardOutput (a line a named-pipe server wrote to stdout, verbatim), NeverSent (a message this client declined or could not serialize, and why), Unconsumed (a capability the server advertised that this client does not use) and Note (the capture's own remarks, such as a frame it could not decode). 'detail' carries their text. 'outcome', on a request, is Answered, Failed (an error object), Cancelled (by this client), Abandoned (the connection went away first) or TimedOut (the local request deadline expired); absent while it waits.\n\nA REQUEST'S REPLY IS ON THE REQUEST'S ROW, and sequence numbers have gaps that are not lost frames: the reply's 'rowsNote' explains both.\n\nNarrow with 'connectionId', 'method' and 'failuresOnly'; poll with 'afterSequence'. 'truncated' and 'matched' say what 'limit' left out. Nothing returns bodies in bulk: list, then get_lsp_message.")]
    public async Task<LspMessagesResult> ListLspMessagesAsync(
        [Description("One server's connection, as get_lsp_capture_state lists them; omit for every connection.")]
        string? connectionId = null,
        [Description("An exact method name, such as textDocument/hover; omit for every method.")]
        string? method = null,
        [Description("True for error responses, requests that failed, were cancelled or never came back, and rows marked 'fault': a message this client could not serialize or decode, a connection it could not make, a server that went away unasked or exited non-zero.")]
        bool failuresOnly = false,
        [Description("Only what was recorded, answered or ended after this sequence: pass the last reply's 'latestSequence' to poll for what is new.")]
        long? afterSequence = null,
        [Description("How many rows at most, the newest when more match; a poll keeps the earliest changes instead, and its latestSequence continues from them. A poll keeps requests ended together together, since one ending takes one sequence for all of them, so it can return more rows than this; 'truncated' says whether any were left out. Default 200.")]
        int? limit = null,
        CancellationToken ct = default)
    {
        var page = await CaptureQueries.ListAsync(ctx.Capture, new EnvelopeFilter(
            ConnectionId: string.IsNullOrWhiteSpace(connectionId) ? null : connectionId,
            Method: string.IsNullOrWhiteSpace(method) ? null : method,
            FailuresOnly: failuresOnly,
            AfterSequence: afterSequence,
            Limit: limit ?? 200));

        var rows = page.Entries.Select(e => new LspMessageRow(
            e.Sequence,
            e.ConnectionId,
            e.Timestamp.ToString("o"),
            e.Direction.ToString(),
            e.Kind.ToString(),
            e.Method,
            e.CorrelationId,
            e.SizeBytes,
            e.Outcome == ConversationOutcome.None ? null : e.Outcome.ToString(),
            e.Elapsed?.TotalMilliseconds,
            e.Detail,
            HasBody: ctx.Capture.Body(e.ConnectionId, e.Sequence) is not null,
            AnswerSizeBytes: e.AnswerSizeBytes,
            AnswerSequence: e.AnswerSequence,
            CompletedSequence: e.CompletedSequence,
            Fault: e.Fault ? true : null)).ToArray();

        var note = page.Reason is CaptureEmptyReason.NoConnections or CaptureEmptyReason.NoSuchConnection
            ? LspCaptureServerNote.Describe(CaptureServerRows(), page.Reason, connectionId)
            : null;

        // A cursor from an earlier run is still explained when the server note replaces the capture's own.
        if (note is not null && afterSequence is { } after && page.LatestSequence is { } latest && after > latest)
            note = CaptureQueries.StaleCursorNote(after, latest) + " " + note;

        return new LspMessagesResult(
            rows, page.Matched, page.Truncated, ctx.Capture.QueueDropped, note ?? page.Note, page.LatestSequence,
            RowsNote: rows.Length > 0 ? LspRowsNote : null);
    }

    /// <summary>
    /// What a page of rows needs explained, beside the rows (#2564): where a request's reply is, and why the sequence
    /// numbers have gaps, which beside a field called framesDropped read as data loss. The description used to say it.
    /// </summary>
    internal const string LspRowsNote =
        "A request's reply is on the request's own row: answerSizeBytes is its size, and answerSequence, present only "
        + "when its body was kept, is what get_lsp_message reads it by. Sequence numbers have gaps that are not lost "
        + "frames: a reply or an ending completes its request's row and uses up the sequence in completedSequence. "
        + "framesDropped is the only report of real loss.";

    [McpServerTool(Name = "get_lsp_message")]
    [Description("Returns one recorded message's body by its sequence number, as the bytes that crossed the wire. Get the sequence from list_lsp_messages; rows there carry 'hasBody', so you can tell before asking.\n\nTO READ A REPLY, pass the row's 'answerSequence' rather than its 'sequence' — a reply has no row of its own, because it completes its request's. The answer comes back with 'isAnswer' true and 'answerTo' naming the request; its 'method' is the request's method, since a response carries none on the wire.\n\nSEQUENCE NUMBERS ARE UNIQUE ACROSS THE WHOLE RECORD, not per connection — if you name the wrong connection for a real sequence, the reply says which connection it actually belongs to.\n\nBodies are kept only for a connection that has been armed (see arm_lsp_capture, or launch the IDE with --capture-lsp), except for every connection's handshake (initialize, its reply and initialized), which is always kept because it cannot be captured after the fact. When there is no body, 'unavailable' explains which of the possible reasons applies as far as the record knows — including when the record cannot tell them apart, which it says rather than guessing.\n\nA body longer than the per-frame limit comes back as a head and a tail with the true length stated. It is NOT valid JSON in that case, and pretending otherwise would be a lie about what was sent. Not redacted: this is the developer's own machine, and export is where redaction belongs.")]
    public async Task<LspMessageBodyResult> GetLspMessageAsync(
        string connectionId, long sequence, CancellationToken ct)
    {
        if (await CaptureQueries.FetchAsync(ctx.Capture, connectionId, sequence) is not { } view)
        {
            return new LspMessageBodyResult(
                sequence, connectionId, null, 0, null, null, false,
                await CaptureQueries.ExplainMissingBodyAsync(ctx.Capture, connectionId, sequence));
        }

        return new LspMessageBodyResult(
            view.Sequence, view.ConnectionId, view.Method, view.TrueLength,
            view.Head, view.Tail, view.Tail is not null, null, view.IsAnswer, view.AnswerTo);
    }

    [McpServerTool(Name = "arm_lsp_capture")]
    [DescribesEnum(typeof(LanguageConnectionState))]
    [Description("Arms or disarms retention of message BODIES for one language-server connection, or for every connection when `connectionId` is omitted. Pass `armed` false to disarm; it defaults to true. Envelopes are always recorded whatever this says; arming decides only whether CONTENT is kept, which is the entire privacy boundary — so if you only need to know what was sent and what came back, you do not need this at all.\n\nConnection ids come from list_lsp_messages or get_lsp_capture_state; the reply lists every connection it knows with its new state, so a misspelled id is visible rather than silent.\n\nArming is session-scoped and is lost when the IDE restarts — launch with --capture-lsp to arm before the first connection is made, which is what the rebuild-and-relaunch loop needs. It cannot reach a handshake that has already happened, so a server already running keeps only what follows.\n\nThe reply's 'servers' lists every configured language server with its 'state' (NotStarted, Starting, Running, Failed or Stopped) and its 'detail', as get_lsp_capture_state's does.")]
    public async Task<LspCaptureStateResult> ArmLspCaptureAsync(
        string? connectionId = null, bool armed = true, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            foreach (var id in ctx.Capture.ConnectionIds) ctx.Capture.Arm(id, armed);
        }
        else
        {
            ctx.Capture.Arm(connectionId, armed);
        }

        return await CaptureStateAsync();
    }

    [McpServerTool(Name = "get_lsp_capture_state")]
    [DescribesEnum(typeof(LanguageConnectionState))]
    [Description("Reports what is being recorded: every known language-server connection, whether its message bodies are being kept, how many envelopes it holds, and what it has had to discard. Read-only — ask this rather than arming something to find out what is armed. 'armsEveryConnection' is true when the IDE was launched with --capture-lsp, which arms connections as they appear rather than waiting to be asked.\n\n'servers' lists every configured language server, connected or not, with its 'state' (NotStarted, Starting, Running, Failed or Stopped) and its 'detail' (the last step's detail from the Language & Debug Servers window, or null).")]
    public async Task<LspCaptureStateResult> GetLspCaptureStateAsync(CancellationToken ct = default) =>
        await CaptureStateAsync();

    [McpServerTool(Name = "clear_lsp_capture")]
    [DescribesEnum(typeof(LanguageConnectionState))]
    [Description("Discards the recorded conversation for one connection, or for every connection when `connectionId` is omitted, and reports how many envelopes went. Whatever was armed stays armed: this throws away what has been watched, not the decision to watch. Use it between iterations so the next thing you exercise is the only thing in the record. It does not hand a connection a fresh opening allowance — a server that has been running for an hour is not new because its record is empty. Its reply's capture state includes 'servers', every configured language server with its 'state' (NotStarted, Starting, Running, Failed or Stopped) and its 'detail', as get_lsp_capture_state reports them.")]
    public async Task<LspCaptureClearedResult> ClearLspCaptureAsync(
        string? connectionId = null, CancellationToken ct = default)
    {
        var discarded = await ctx.Capture.ClearAsync(
            string.IsNullOrWhiteSpace(connectionId) ? null : connectionId);

        return new LspCaptureClearedResult(discarded, await CaptureStateAsync());
    }


    [McpServerTool(Name = "answer_next_file_dialog")]
    [Description("Pre-answers the next file dialog the IDE opens, so a Save As / Open / Export flow can be driven end to end. A native picker is outside the control tree. Tools report an open picker, but cannot answer it: close or cancel it in the operating system. Arm one answer per picker before the action: project saves ask in order for forms, modules, project, then group when needed. Save As and a scratch project (including --newproject) ask for every member and the project, even with working-copy paths; ordinary Save asks for files without paths.\n\nPass the absolute path the dialog should return as `path`. For an Open that lets a person select several files, pass them all as `paths` instead, one answer; a save, or an Open that takes one file, answers that as cancelled and a reply says so. A folder picker takes `path` naming an existing folder; a file picker answered with a folder, or a folder picker with anything else, answers as cancelled too. Omit both to answer as CANCELLED, which is a distinct path through most of these flows and the one least likely to have been exercised by hand. The answer is consumed by ONE dialog and is not sticky: arm it immediately before the action that opens the picker, or it will be spent by whichever dialog opens first. set_file_content, set_control_property and add_control say when their save took no answer and one armed before the call is still pending. So do invoke_menu_item for Save Project / Save Project As and interact on project-save toolbar buttons. Document saves through invoke_menu_item, press_key or interact wait up to 2 s and report completion or that the save is still running, with any answer still armed. A completed save that took no answer says this save opened no picker.\n\nNothing is created by arming: name a path in an existing directory.")]
    public Task<FileDialogAnsweredResult> AnswerNextFileDialogAsync(
        string? path = null, string[]? paths = null, CancellationToken ct = default)
    {
        // A refusal reached outside a save tool has no reply of its own, and the caller arms again next (#2408). A picker
        // already open can't take the answer, which the other tools that meet one also say (#3913).
        var earlier = HexIDE.IDE.ScriptedFileDialogs.TakeUnreportedRefusal();
        string Told(string note) => HexIDE.IDE.ScriptedFileDialogs.WithNativePickerNote(note + earlier)!;
        FileDialogAnsweredResult Refuse(string error) => new(false, null, HexIDE.IDE.ScriptedFileDialogs.Pending,
            Told("Nothing was armed."), Error: error);
        // An answer armed behind others goes to a later picker, so "the next file dialog" would misdirect it (#3913).
        static string Which(int place) => place <= 1 ? "The next file dialog" : $"The {Ordinal(place)} file dialog to open from now";
        static string Before(int place) => place switch
        {
            <= 1 => "",
            2 => " The answer armed before it is spent first.",
            _ => $" The {place - 1} answers armed before it are spent first.",
        };
        static string Ordinal(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch
        {
            1 => "st",
            2 => "nd",
            3 => "rd",
            _ => "th",
        });

        if (paths is not null)
        {
            if (!string.IsNullOrWhiteSpace(path))
                return Task.FromResult(Refuse("Pass path for one file or paths for several, not both."));
            if (paths.Length == 0 || paths.Any(string.IsNullOrWhiteSpace))
                return Task.FromResult(Refuse("paths must name at least one file, and none of them blank. To answer "
                                              + "as cancelled, omit both path and paths."));
            if (paths.Select(HexIDE.IDE.ScriptedFileDialogs.ProfileRefusal).FirstOrDefault(r => r is not null) is { } inProfile)
                return Task.FromResult(Refuse(inProfile + " (#6996)."));
            var many = HexIDE.IDE.ScriptedFileDialogs.AnswerNextWithMany(paths);
            return Task.FromResult(new FileDialogAnsweredResult(
                true, paths.Length == 1 ? paths[0] : null, HexIDE.IDE.ScriptedFileDialogs.Pending,
                Told((paths.Length == 1
                    ? $"{Which(many)} will return '{paths[0]}'."
                    : $"{Which(many)} will return these {paths.Length} files, in this order, as a person selecting "
                      + "them in an Open that allows several would. A save, or an Open that takes one file, cannot take "
                      + "them: it answers as cancelled, and a reply says so.")
                + Before(many) + " Nothing has been created there."),
                Paths: paths));
        }

        if (HexIDE.IDE.ScriptedFileDialogs.ProfileRefusal(path) is { } refused)
            return Task.FromResult(Refuse(refused + " (#6996)."));
        var place = HexIDE.IDE.ScriptedFileDialogs.AnswerNextWith(path);

        var cancels = string.IsNullOrWhiteSpace(path);
        return Task.FromResult(new FileDialogAnsweredResult(
            true,
            cancels ? null : path,
            HexIDE.IDE.ScriptedFileDialogs.Pending,
            Told(cancels
                ? $"{Which(place)} will answer as cancelled.{Before(place)}"
                : $"{Which(place)} will return '{path}'.{Before(place)} Nothing has been created there."),
            Paths: cancels ? null : [path!]));
    }

    [McpServerTool(Name = "clear_file_dialog_answers")]
    [Description("Discards every armed file-dialog answer. Use it after a step that did not open the dialog it was expected to, so a leftover answer cannot be spent by an unrelated save later on. Reports how many were discarded, which is also how you find out that a step you thought opened a picker did not.")]
    public Task<FileDialogAnsweredResult> ClearFileDialogAnswersAsync(CancellationToken ct = default)
    {
        var discarded = HexIDE.IDE.ScriptedFileDialogs.Clear();

        return Task.FromResult(new FileDialogAnsweredResult(
            true, null, 0,
            (discarded == 0
                ? "Nothing was armed."
                : $"Discarded {discarded} armed answer(s); the next file dialog will be shown for real.")
            + HexIDE.IDE.ScriptedFileDialogs.TakeUnreportedRefusal()
            + (ScriptedFileDialogs.NativePickerNote is { } open ? " " + open : "")));
    }

    [McpServerTool(Name = "set_lock_key")]
    [DescribesEnum(typeof(LockKey))]
    [DescribesEnum(typeof(LockKeySource))]
    [Description("Sets a lock key's toggle as programs running in HexIDE read it, so a StatusBar's key panels (Style 1 to 4) can be checked on and off. The machine's keyboard is untouched: press_key raises key events but can't change the toggle Windows keeps, which is what a StatusBar reads there. 'key' is CapsLock, NumLock, Insert or ScrollLock. 'state' is On, Off, or Keyboard, which returns the key to the keyboard's own toggle. Both are matched without regard to case. A state set here lasts until it is set to Keyboard or the IDE exits, and a StatusBar on screen repaints at once. Called with neither argument, nothing changes. Every reply lists all four keys, each with 'on' as a running program reads it and a 'source': Set (by this tool), Keyboard (the keyboard's toggle, on Windows), or Window (on another host, where each window follows the presses it has seen, so 'on' is null). Code that calls GetKeyState through a Declare reads the real keyboard, not this.")]
    public Task<LockKeysResult> SetLockKeyAsync(
        [Description("CapsLock, NumLock, Insert or ScrollLock.")] string? key = null,
        [Description("On, Off, or Keyboard to return the key to the keyboard's own toggle.")] string? state = null,
        CancellationToken ct = default)
    {
        static LockKeysResult Reply(bool success, string? error, string note) => new(success, error,
            Enum.GetValues<LockKey>().Select(k =>
            {
                var reading = RunningProgram.Current.ReadLockKey(k);
                return new LockKeyRow(k, reading.On, reading.Source);
            }).ToArray(), note);

        const string Vocabulary = "'key' is CapsLock, NumLock, Insert or ScrollLock, and 'state' is On, Off or Keyboard";
        if (key is null && state is null)
            return Task.FromResult(Reply(true, null, "Nothing was changed. These are the four keys as a running program reads them."));
        if (key is null || state is null)
            return Task.FromResult(Reply(false,
                $"Nothing was changed: {(key is null ? "'state' was given without 'key'" : "'key' was given without 'state'")}. "
                + $"Pass both, or neither to read the keys; {Vocabulary}.", "The keys are as before."));
        // By name only: TryParse would also take "1" as NumLock.
        if (!key.Trim().All(char.IsLetter)
            || !Enum.TryParse<LockKey>(key.Trim(), ignoreCase: true, out var lockKey))
            return Task.FromResult(Reply(false, $"Nothing was changed: '{key}' is not a lock key; {Vocabulary}.", "The keys are as before."));
        bool? on;
        switch (state.Trim().ToLowerInvariant())
        {
            case "on": on = true; break;
            case "off": on = false; break;
            case "keyboard": on = null; break;
            default:
                return Task.FromResult(Reply(false, $"Nothing was changed: '{state}' is not a state; {Vocabulary}.", "The keys are as before."));
        }

        // Through the automation context, not the running program, which any add-in can reach (#7001).
        ctx.ProgramAutomation.SetLockKey(lockKey, on);
        return Task.FromResult(Reply(true, null, on is { } set
            ? $"{lockKey} now reads {(set ? "on" : "off")} to a running program, whatever the keyboard says, until it is set to Keyboard or the IDE exits. The machine's own keyboard is unchanged."
            : $"{lockKey} now follows the keyboard again."));
    }

    internal string ConversationExportDirectory { get; set; } = System.IO.Path.GetTempPath();

    [McpServerTool(Name = "export_lsp_conversation")]
    [Description("Writes the recorded conversation to two files in a fresh temporary directory per call, preserving earlier exports, and returns their paths: one JSON-RPC message per line, plus a manifest carrying the envelope table with timings, the limits the record was taken under, and everything it had to discard. This is the form to attach to an issue or send to whoever wrote the server.\n\nALWAYS PSEUDONYMISED. Document names, paths, workspace folders and server launch configuration are replaced with stable, session-scoped fake names — consistently, so two spellings of one name stay distinguishable and a normalisation bug survives the redaction. That includes the name of a document with no file on disk, which goes on the wire as untitled:<project>/<document>: both segments are the developer's own words and both are replaced. Extensions and drive letters survive, so what a message was about is still legible. Use get_lsp_message instead if you need the real bytes for your own inspection on this machine; that one is raw and is not for sharing. The manifest states which of the two it is, because an export that does not say is worse than one that never redacted.\n\nEvery envelope gets a line, including those whose body was never kept, because a file that omitted them would read exactly like a shorter conversation. A truncated body is written as head, tail and true length rather than as something that parses — pretending otherwise would misdescribe what was sent. Omit `connectionId` for the whole interleaved timeline.")]
    public async Task<LspExportResult> ExportLspConversationAsync(
        string? connectionId = null, CancellationToken ct = default)
    {
        // ALWAYS redacting, and the opt-out is deliberately not a parameter here. The design records that
        // a non-pseudonymising mode should exist and that its surface is an open question needing "a big
        // red flag" wherever it lands; adding a boolean to this tool would settle that question quietly,
        // by accident, in the one place with no way to show a flag. The raw path already exists for
        // inspection — get_lsp_message — so nothing is unreachable, only unshareable.
        var redactor = new ConversationRedactor(ctx.Pseudonyms);

        // No `unobservable` map: what a transport cannot show is already IN the record, written once per
        // connection as a Note envelope when it connects, so it travels in the envelope table like
        // everything else rather than being reassembled here from a second source.
        var export = await ConversationExporter.ExportAsync(
            ctx.Capture, redactor, string.IsNullOrWhiteSpace(connectionId) ? null : connectionId);

        // A fresh directory per export, under ConversationExportDirectory, so an export never replaces an earlier one
        // (#2504). The writes are still staged and flushed (#2503).
        var directory = System.IO.Directory.CreateDirectory(System.IO.Path.Combine(
            ConversationExportDirectory, "hexide-lsp-export-" + Guid.NewGuid().ToString("N")));
        var stem = System.IO.Path.Combine(directory.FullName, "hexide_lsp_conversation");
        var messages = stem + ".jsonl";
        var manifest = stem + ".manifest.json";

        ct.ThrowIfCancellationRequested();
        AtomicFileWriter.WriteAllText(messages, export.Messages);
        ct.ThrowIfCancellationRequested();
        AtomicFileWriter.WriteAllText(manifest, export.Manifest);

        return new LspExportResult(
            messages, manifest, export.Lines, export.BodiesPresent, export.BodiesAbsent,
            export.BodiesReserialized, ctx.Pseudonyms.Assigned,
            export.Lines == 0
                ? "Nothing was recorded, so both files describe an empty conversation. Language servers "
                + "start on the first document of a language they claim — open a file and export again."
                : null);
    }

    /// <summary>What is being recorded right now, returned by both mutating capture tools.</summary>
    /// <remarks>
    /// Returned rather than left to a follow-up call because arming is invisible: a tool that answered
    /// only "done" would leave an agent unable to tell an armed connection from one whose id it had
    /// misspelled.
    /// </remarks>
    private async Task<LspCaptureStateResult> CaptureStateAsync()
    {
        var page = await CaptureQueries.ListAsync(ctx.Capture, new EnvelopeFilter(Limit: int.MaxValue));

        // The LOG's connections, not the record's. Deriving them from the envelopes present gives the
        // same answer right up until somebody clears, and then reports no connections at all while they
        // are alive and armed — measured, on the first real use of these tools.
        var connections = ctx.Capture.ConnectionIds
            .Order(StringComparer.Ordinal)
            .Select(id =>
            {
                var (envelopes, bodies, refused) = ctx.Capture.Losses(id);
                return new LspCaptureConnectionState(
                    id, ctx.Capture.IsArmed(id), page.Entries.Count(e => e.ConnectionId == id),
                    envelopes, bodies, refused);
            })
            .ToArray();

        return new LspCaptureStateResult(ctx.Capture.ArmsEveryConnection, connections, CaptureServerRows());
    }

    private LspCaptureServerRow[] CaptureServerRows() =>
        LspCaptureServerNote.Rows((ctx.LspClient as ILanguageConnectionRegistry)?.Connections ?? []);
}

internal record LspExportResult(
    string MessagesPath,
    string ManifestPath,
    int Lines,
    int BodiesPresent,
    // Lines standing in for an envelope whose body was never kept or has been evicted. Counted rather
    // than omitted: a file that dropped them would read exactly like a shorter conversation.
    int BodiesAbsent,
    // Whole bodies that had to be compacted onto one line, so a reader knows those are not byte-exact.
    int BodiesReserialized,
    // Distinct values given a pseudonym. The honest way to size the disclosure: how many real names the
    // reader is NOT getting.
    long PseudonymsAssigned,
    string? Note);

internal record LspMessagesResult(
    LspMessageRow[] Messages,
    // How many matched in total, so a limited answer is visibly limited rather than quietly short.
    int Matched,
    bool Truncated,
    // Frames the capture could not keep up with. Never silent: a record that dropped some reads exactly
    // like one that had fewer to drop.
    long FramesDropped,
    // Why an empty answer is empty. A bare zero cannot be told apart from "nothing happened", "nothing
    // was configured" and "the tool is broken" — which is the ambiguity this whole capability exists to
    // remove, and the tool that removes it is the worst place to reintroduce it.
    string? Note,
    // What to pass as afterSequence to poll for what is new. Not the highest row: a request answered since comes
    // back on its own, older row, and passing that would return it again every time (#961).
    long? LatestSequence,
    // Where a request's reply is and why sequences have gaps, with any rows (#2564).
    string? RowsNote = null);

internal record LspMessageRow(
    long Sequence,
    string ConnectionId,
    string At,
    string Direction,
    string Kind,
    string? Method,
    string? Id,
    int SizeBytes,
    string? Outcome,
    double? ElapsedMs,
    // A short note for the entries that are not messages: an exit code, a line of standard error, the
    // capability a never-sent entry was refused for.
    string? Detail,
    bool HasBody,
    // A request and its answer are ONE row, because a timeline read in order must not show every
    // exchange twice. So the reply's own numbers hang off the request: how big it was, and — when its
    // body was kept — the sequence to pass to get_lsp_message to read it.
    int? AnswerSizeBytes = null,
    long? AnswerSequence = null,
    // Where its outcome was recorded, kept or not: why an older row came back to a poll (#961 review).
    long? CompletedSequence = null,
    // True on a row that is a failure without being a request's outcome, which failuresOnly lists (#945).
    bool? Fault = null);

internal record LspMessageBodyResult(
    long Sequence,
    string ConnectionId,
    string? Method,
    int TrueLength,
    string? Head,
    string? Tail,
    bool Truncated,
    // Why there is nothing, in the terms a reader needs. Null when there is something.
    string? Unavailable,
    // True when this is the reply half. The method is the request's, because a response carries none of
    // its own on the wire, and answerTo names which request it belongs to.
    bool IsAnswer = false,
    long? AnswerTo = null);

internal record LspCaptureStateResult(
    bool ArmsEveryConnection,
    LspCaptureConnectionState[] Connections,
    LspCaptureServerRow[] Servers);

internal record LspCaptureConnectionState(
    string ConnectionId,
    bool Armed,
    int Envelopes,
    long EnvelopesDropped,
    long BodiesEvicted,
    long BodiesRefused);

internal record LspCaptureClearedResult(
    int EnvelopesDiscarded,
    LspCaptureStateResult State);

/// <param name="Project">The project holding the document read, by its own name; null when no document was found.</param>
/// <param name="Document">The document's own name, as the IDE spells it rather than as the call spelled it.</param>
internal record FileContentResult(
    string? Content, bool HasUnsavedChanges, string? Error, string? Project = null, string? Document = null);

/// <inheritdoc cref="FileContentResult"/>
internal record FormControlsResult(
    string? Error, ControlInfo[] Controls, string? Project = null, string? Document = null,
    // Every row the Properties window shows for the one control asked for by name (#923), else null.
    PropertyRow[]? Properties = null,
    // What the reply alone would not say, such as that the name is a control array's.
    string? Note = null);

internal record ControlInfo(
    string Name,
    string Type,
    double Left,
    double Top,
    double Width,
    double Height,
    bool? Visible,
    bool? Enabled,
    string? Caption,
    string? Text,
    // The control this one sits inside, or null when it is on the form itself. Left/Top are measured from
    // this container's client origin, exactly as the .frm records them, so the space is self-describing.
    string? Container,
    // A control array element's Index, which the elements' shared Name alone does not tell apart; null when it is
    // no element. name(index) addresses it in get_form_controls, set_control_property and move_control (#1252 review).
    int? Index = null,
    bool? Carried = null,
    string? Note = null,
    int? ZOrder = null,
    int? Tab = null);

/// <param name="Scale">Image pixels per device-independent unit, the unit inspect_element's boundingRect is in.</param>
internal record SnapshotResult(
    string? Path, string? Error, string? ActiveDialog, int? Width = null, int? Height = null, double? Scale = null,
    // The inline copy's own size and pixels per device-independent unit, when one was asked for (#957).
    int? InlineWidth = null, int? InlineHeight = null, double? InlineScale = null,
    int? WindowOffsetX = null, int? WindowOffsetY = null, string? Note = null,
    string? Title = null,
    // What the image holds, so absent when there is none: a refusal said it held a client area it never captured.
    string? CaptureArea = "Window client area, without its title bar or frame; open popups are included unless the note says otherwise.",
    // How boundingRect maps into the image, and how long the file is kept: present only with an image (#2565).
    string? Units = null, string? PathNote = null);

internal record ProjectInfoResult(
    string? ProjectName,
    string? ProjectPath,
    string[] Forms,
    string[] Modules,
    // Carried files — a `RelatedDoc=` in the .vbp. Listed because they are openable and, since they are
    // the file types a configured language server exists to serve, they are exactly what needs driving
    // when verifying one.
    string[] RelatedDocuments,
    ProjectSummary[] Projects,
    string? Note);

/// <summary>One loaded project, as get_project_info lists it.</summary>
internal record ProjectSummary(
    string Name,
    string? Path,
    bool IsStartup,
    string[] Forms,
    string[] Modules,
    string[] RelatedDocuments,
    string? ProjectFile = null,
    string[]? Entries = null,
    ArchiveEntrySummary[]? EntryUris = null);

internal record ArchiveEntrySummary(string Path, string Uri);

internal record OpenEditorsResult(
    string[] OpenWindows,
    string? ActiveWindow,
    string? Note = null,
    DocumentTabInfo[]? Editors = null,
    DocumentTabInfo? ActiveEditor = null);

internal record DiagnosticsResult(DiagnosticItem[] Diagnostics, string[] Analysed, string? Note);

/// <remarks>
/// <c>Source</c> names the server that reported it, and matters because <c>DiagnosticLedger</c> merges
/// every source into one set: without it a caller cannot tell which of two servers watching a document
/// said this. <c>Code</c> is the rule that fired, and <c>Href</c> where that rule is documented.
/// <c>Uri</c> is the server's name for the document; <c>Project</c> and <c>Document</c> are the IDE's, and
/// are absent when that name answers to nothing loaded.
/// </remarks>
internal record DiagnosticItem(
    string Uri,
    string Message,
    string Severity,
    int Line,
    int Column,
    string? Code = null,
    string? Source = null,
    string? Href = null,
    string? Project = null,
    string? Document = null,
    int[]? Tags = null);

/// <param name="Note">
/// Something the caller should know about a write that DID happen — not an error. A silent adjustment is
/// how a form lost its identity and reached a commit; saying so costs one line.
/// </param>
/// <param name="Project">
/// The project holding the document the call named, by its own name. Null for a tool that names no document,
/// and for a call whose name found none; null is left out of the reply.
/// </param>
/// <param name="Document">The document's own name, as the IDE spells it rather than as the call spelled it.</param>
internal record MutateResult(
    bool Success, string? Error, string? Note = null, string? Project = null, string? Document = null,
    string? Printed = null, int? Area = null);

/// <summary>
/// What <c>shutdown_ide</c> tore down on the way out. <see cref="Requested"/> is deliberately not
/// "succeeded": the reply has to be sent before the process exits, so no in-process result can honestly
/// claim it did. Poll <c>/health</c> for that when no save prompt is waiting.
/// </summary>
internal record ShutdownResult(bool Requested, bool ProjectStopped, int DialogsClosed, string Note, string[] DiscardedDocuments);

/// <param name="Project">The project the file was added to, by its own name.</param>
/// <param name="Document">The new document's name.</param>
internal record AddFileResult(
    bool Success, string? Path, string? Error, string? Note = null, string? Project = null, string? Document = null);

/// <summary>A window's state, as <c>get_window_state</c> reports it. <c>Name</c> is what reaches it as 'window' again;
/// <c>Error</c> says why no window was read.</summary>
internal record WindowStateResult(string State, int? X, int? Y, int Width, int Height, string? Name = null, string? Error = null,
    double? Scale = null, WindowRect? Outer = null, WindowRect? Frame = null, WindowRect? Client = null, string? Units = null,
    string? Note = null, bool IsActive = false);

/// <summary>A rectangle on the screen in device-independent pixels, to a tenth (#2454).</summary>
internal record WindowRect(double X, double Y, double Width, double Height)
{
    public static WindowRect Of(Avalonia.PixelRect pixels, double scale) =>
        new(Tenth(pixels.X / scale), Tenth(pixels.Y / scale), Tenth(pixels.Width / scale), Tenth(pixels.Height / scale));

    public static WindowRect Of(Avalonia.PixelPoint origin, Avalonia.Size size, double scale) =>
        new(Tenth(origin.X / scale), Tenth(origin.Y / scale), Tenth(size.Width), Tenth(size.Height));

    private static double Tenth(double value) => Math.Round(value, 1);
}

/// <summary>What <c>set_window_state</c> did: the window's state afterwards, as <c>get_window_state</c> reports it.</summary>
internal record WindowStateChangeResult(bool Success, string? Error, WindowStateResult? Window, string? Note = null,
    WindowActivationState? PreviouslyActive = null);

internal record WindowActivationState(string Name, bool IsActive);

internal record ToolWindowInfo(string Name, bool Visible);

internal record ToolWindowsResult(ToolWindowInfo[] Tools);

internal record DocumentTabsResult(DocumentTabInfo[] Tabs);

internal record DocumentTabInfo(string Title, string Type, bool IsActive, string? Project = null, string? Document = null,
    bool? IsModified = null, int Area = 0);

internal record UndoStateResult(
    string ActiveEditorKind,
    bool CanUndo,
    bool CanRedo,
    string? UndoDescription,
    string? RedoDescription,
    string? Project = null,
    string? Document = null);

/// <param name="Form">
/// Carried between the spawn and the save and blanked before returning -- internal plumbing, never
/// serialized to a caller. The two steps run on the UI thread and the save is awaited, so the form has to
/// survive the hop between them.
/// </param>
/// <param name="Project">The project holding the form, by its own name.</param>
/// <param name="Document">The form's own name, as the IDE spells it rather than as the call spelled it.</param>
internal record AddControlResult(bool Success, string? ControlName, string? Error,
    [property: System.Text.Json.Serialization.JsonIgnore] FormDefinition? Form = null, string? Note = null,
    string? Project = null, string? Document = null);

/// <param name="Project">The project holding the document, by name.</param>
/// <param name="Document">The document's own VB6 name, as the IDE spells it rather than as the call spelled it.</param>
/// <param name="Uri">The name a language server knows this document by.</param>
/// <param name="Note">The lines in a sentence with their numbering, as set_bookmarks gives them; none when there are none.</param>
internal record BookmarksResult(string? Project, string? Document, string? Uri, int[] Lines, string? Error, string? Note = null);

/// <param name="Project">The project holding the document, by name.</param>
/// <param name="Document">The document's own VB6 name, as the IDE spells it rather than as the call spelled it.</param>
/// <param name="Uri">The name a language server knows this document by.</param>
internal record BreakpointsResult(string? Project, string? Document, string? Uri, int[] Lines, string? Error,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<int, string>? Conditions = null, string? Note = null);

/// <param name="Project">
/// The running project, by name, while paused: <c>Module</c> is a bare name, and a group may hold two documents
/// of one name, so the pair is what says which.
/// </param>
internal record DebugStateResult(
    bool Running, string State, string? StopReason, string? Module, int? Line, string? Project = null,
    string? AdapterStopReason = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Error = null, string? Note = null);

internal record LocalsResult(bool Success, string? Error, string? Context, LocalsRow[]? Locals, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Project = null, string? Note = null);

/// <param name="Repeats">The row opens an object already open above it, such as a Timer's Parent under Me, so its
/// children, the same tree again, are left out (#2329). Absent otherwise.</param>
internal record LocalsRow(string Expression, string Value, string Type, bool HasChildren, LocalsRow[]? Children,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool Repeats = false);

internal record EvaluateResult(bool Success, string? Error, string? Result);

/// <param name="Project">
/// The running project, by name. A run is one project, so every frame's module is in it.
/// </param>
internal record CallStackResult(bool Success, string? Error, CallStackFrameRow[] Frames, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Project = null,
    int TotalFrames = 0, string? Note = null);

internal record CallStackFrameRow(string Proc,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Module,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? Line, int Count = 1);

/// <param name="Note">Says that no run engine runs the startup project, so the values stay out of context (#3514). Absent otherwise.</param>
internal record WatchesResult(bool Success, string? Error, WatchRow[] Watches, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Project = null, string? Note = null);

internal record WatchRow(string Expression, string WatchType, string Context, string Value, string Type, bool Ok);

internal record ToolboxItem(string Name, string? VBTypeName);

internal record ToolboxItemsResult(ToolboxItem[] Items);

internal record TemplateInfo(string Name, bool Supported, string Source);

internal record NewProjectTemplatesResult(TemplateInfo[] Templates);

internal record RuntimeErrorResult(bool Raised, string? Message, string? At, int Sequence, string? Module = null, int? Line = null,
    string? Note = null, string? ParserDetail = null);

/// <param name="Path">What the next dialog will return, or null when it will answer as cancelled or return several.</param>
/// <param name="Pending">How many answers are still armed, so a stale one is visible rather than latent.</param>
/// <param name="Paths">Every file the answer armed holds, in order: one for a path, several for an Open that allows
/// them (#2408). Null for a cancel.</param>
internal record FileDialogAnsweredResult(bool Success, string? Path, int Pending, string Note, string[]? Paths = null,
    string? Error = null);

/// <param name="Keys">All four lock keys after the call, whether or not it changed one.</param>
internal record LockKeysResult(bool Success, string? Error, LockKeyRow[] Keys, string Note);

/// <param name="On">The key's toggle as a running program reads it; null where each window follows its own presses.</param>
internal record LockKeyRow(LockKey Key, bool? On, LockKeySource Source);

// The note is written first: a client that cuts or previews a long reply keeps its start, and the note says how to
// narrow it (#1982 review).
internal record VisualTreeResult(string? Error, string? Window, UiNode? Root, UiNode[]? Matches = null,
    [property: System.Text.Json.Serialization.JsonPropertyOrder(-1)] string? Note = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.Never)]
    string? FocusedPath = null, string? FocusReason = null,
    // Ahead of the tree, so a caller reads what the flags mean before meeting them.
    [property: System.Text.Json.Serialization.JsonPropertyOrder(-1)] string? FlagsNote = null);

internal record InspectResult(string? Error, string? Window, UiNodeDetail? Element);
