using HexIDE.Tests.Infrastructure;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HexIDE.Events;
using HexIDE.Projects;
using System.Threading.Tasks;
using AvaloniaEdit.Document;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Serialization;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;
using LspRange = HexIDE.Lsp.Messages.Range;

namespace HexIDE.Tests.ViewModels;

public partial class FindReplaceViewModelTests : IDisposable
{
    public void Dispose()
    {
        foreach (var editor in _findOpen) editor.Dispose();
        RunningProgram.WrittenHandlers = _writtenHandlersBefore;
        GC.SuppressFinalize(this);
    }

    private readonly Action<string>? _writtenHandlersBefore = RunningProgram.WrittenHandlers;
    private readonly IProjectManager _findProjects = Substitute.For<IProjectManager>();
    private readonly IEditorService _findEditors = Substitute.For<IEditorService>();
    private ProjectDefinition? _selectedFindProject;
    private readonly List<BaseEditorWindowViewModel> _findOpen = [];
    private readonly List<ProjectDefinition> _findLoaded = [];

    private FindProjectDocuments ProjectDocuments() => new(_documentDockService, _findProjects,
        _findEditors, () => _selectedFindProject);

    private FindReplaceViewModel ProjectFind()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        localization.GetString("Str.FindReplace.Msg.RegionSearchedOneReplacement")
            .Returns("The specified region has been searched. 1 replacement was made.");
        localization.GetString("Str.FindReplace.Msg.RegionSearchedReplacements")
            .Returns("The specified region has been searched. {0} replacements were made.");
        localization.GetString("Str.FindReplace.Msg.ReplacementsWithFilesLeftOut").Returns("{0} replaced; {1} files left out.");
        localization.GetString("Str.FindReplace.Msg.ScopeCurrentProject").Returns("Current Project ({0})");
        _documentDockService.OpenDocuments.Returns(_findOpen);
        _windowManager.MessageBox(Arg.Any<string>(), Arg.Any<string>(), MessageBoxButtons.YesNo,
            MessageBoxIcon.Question).Returns(MessageBoxResult.Yes);
        return new(_windowManager, _documentDockService, localization, ProjectDocuments()) { SearchText = "needle" };
    }

    private ProjectDefinition SearchProject(string name)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, name);
        _findLoaded.Add(project);
        _findProjects.LoadedProjects.Returns(_findLoaded);
        _findProjects.StartupProject ??= project;
        return project;
    }

    private ModuleDefinition SearchModule(ProjectDefinition project, string name, string text)
    {
        var module = new ModuleDefinition(project, name, ModuleKind.StandardModule);
        module.UpdateCode(text);
        project.AddModule(module);
        _findEditors.When(service => service.EditCode(module)).Do(_ =>
        {
            var opened = _findOpen.OfType<CodeEditorViewModel>().FirstOrDefault(editor => editor.ModuleDefinition == module);
            if (opened is null)
            {
                opened = CreateMockEditor("").Initialize(module);
                _findOpen.Add(opened);
            }
            SetActiveEditor(opened);
        });
        return module;
    }

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    [Vb6Format]
    [Fact(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    public async Task Irregular5974_Project_find_skips_a_fifo_related_document()
    {
        var directory = Directory.CreateTempSubdirectory("hexide-find-fifo-").FullName;
        try
        {
            var project = SearchProject("P");
            project.AddRelatedDocument(new RelatedDocumentDefinition(project, "pipe.md", Path.Join(directory, "pipe.md")));
            ProjectFind();
            await using var fifo = await UnixFifo.Create(project.RelatedDocuments.Single().AbsolutePath!);
            await fifo.Run(() =>
            {
                ProjectDocuments().GetDocuments(allProjects: true).Should().BeEmpty();
                return Task.CompletedTask;
            });
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [AvaloniaFact]
    public async Task FindNextCommand_exposes_the_search_completion()
    {
        var symbols = new TaskCompletionSource<DocumentSymbol[]>();
        var document = new SearchRangeDocument("needle") { PendingSymbols = symbols.Task };
        SetActiveEditor(document);
        var sut = ProjectFind();
        sut.Scope = FindScope.CurrentModule;

        sut.FindNextCommand.Execute(null);
        sut.FindNextCommand.ExecutionTask.Should().NotBeNull();
        sut.FindNextCommand.ExecutionTask!.IsCompleted.Should().BeFalse();
        document.SelectionLength.Should().Be(0);
        symbols.SetResult([]);
        await sut.FindNextCommand.ExecutionTask;
        document.Document.GetText(document.SelectionStart, document.SelectionLength).Should().Be("needle");
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task ProjectScope_UsesUnsavedBufferWithoutFlushing()
    {
        var project = SearchProject("P");
        var module = SearchModule(project, "M", "deleted");
        using var editor = CreateMockEditor("").Initialize(module);
        editor.Document.Text += "needle";
        _findOpen.Add(editor);
        using var active = CreateMockEditor("").Initialize(SearchModule(project, "Active", "nothing"));
        _findOpen.Add(active);
        SetActiveEditor(active);
        var sut = ProjectFind();

        await sut.FindNextAsync();

        editor.Document.GetText(editor.SelectionStart, editor.SelectionLength).Should().Be("needle");
        module.Code.Should().Be("deleted");
        _findEditors.DidNotReceive().EditCode(Arg.Any<ModuleDefinition>());
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task ProjectScope_DoesNotFindTextDeletedFromUnsavedBuffer()
    {
        var project = SearchProject("P");
        var module = SearchModule(project, "M", "needle");
        using var editor = CreateMockEditor("").Initialize(module);
        editor.Document.Text = editor.Document.Text.Replace("needle", "gone");
        _findOpen.Add(editor);
        SetActiveEditor(editor);
        var closed = SearchModule(project, "Closed", "needle");
        var sut = ProjectFind();

        await sut.FindNextAsync();

        editor.SelectionLength.Should().Be(0);
        _findEditors.Received(1).EditCode(closed);
        var opened = _findOpen.OfType<CodeEditorViewModel>().Single(other => other.ModuleDefinition == closed);
        opened.SelectionLength.Should().Be(6);
        module.Code.Should().Be("needle");
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProjectScope_OpensClosedModuleAtMatch(bool up)
    {
        var project = SearchProject("P");
        var activeModule = SearchModule(project, "Active", "nothing");
        var closed = SearchModule(project, "Closed", "needle middle needle");
        using var active = CreateMockEditor("").Initialize(activeModule);
        _findOpen.Add(active);
        SetActiveEditor(active);
        var sut = ProjectFind();
        sut.Direction = up ? FindDirection.Up : FindDirection.Down;

        await sut.FindNextAsync();

        var opened = _findOpen.OfType<CodeEditorViewModel>().Single(editor => editor.ModuleDefinition == closed);
        opened.Document.GetText(opened.SelectionStart, opened.SelectionLength).Should().Be("needle");
        opened.SelectionStart.Should().Be(up ? opened.Document.Text.LastIndexOf("needle", StringComparison.Ordinal)
            : opened.Document.Text.IndexOf("needle", StringComparison.Ordinal));
        _findEditors.Received(1).EditCode(closed);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task ProjectScope_DoesNotOpenNonMatchingFilesOrSearchTheirHeaders()
    {
        var project = SearchProject("P");
        var module = SearchModule(project, "needle", "nothing");
        var sut = ProjectFind();

        await sut.FindNextAsync();

        _findOpen.Should().BeEmpty();
        _findEditors.DidNotReceive().EditCode(module);
        await _windowManager.Received().MessageBox(Arg.Is<string>(text => text.Contains("ReadOnlyTextOnly")),
            Arg.Any<string>(), MessageBoxButtons.Ok, MessageBoxIcon.Information);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task ProjectScope_TargetsActiveDocumentsProjectRatherThanStartup()
    {
        var startup = SearchProject("Startup");
        SearchModule(startup, "Excluded", "needle");
        var focused = SearchProject("Focused");
        var module = SearchModule(focused, "Active", "nothing");
        using var editor = CreateMockEditor("").Initialize(module);
        _findOpen.Add(editor);
        SetActiveEditor(editor);
        _selectedFindProject = startup;
        var sut = ProjectFind();

        await sut.FindNextAsync();

        sut.ScopeItems.Should().Contain("Current Project (Focused)");
        _findEditors.DidNotReceive().EditCode(Arg.Any<ModuleDefinition>());
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProjectScope_TargetsFormOrDesignerThenExplorerThenStartup(bool designerActive)
    {
        var startup = SearchProject("Startup");
        var selected = SearchProject("Selected");
        var focused = SearchProject("Focused");
        var form = new FormDefinition(focused, StandInFormClass.Instance, "Form1");
        using BaseEditorWindowViewModel editor = designerActive
            ? new FormEditViewModel(null!, Substitute.For<IEventBus>(), Substitute.For<IProjectService>(),
                _findEditors, _windowManager, Substitute.For<ISettingsService>(),
                Substitute.For<ILocalizationService>()).Initialize(form)
            : CreateMockEditor("").Initialize(form);
        SetActiveEditor(editor);
        _selectedFindProject = selected;
        var documents = ProjectDocuments();
        documents.CurrentProject.Should().Be(focused);
        _documentDockService.ActiveDocument.Returns((BaseEditorWindowViewModel?)null);
        documents.CurrentProject.Should().Be(selected);
        _selectedFindProject = null;
        documents.CurrentProject.Should().Be(startup);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task AllProjects_SearchesSiblingAndAppearsOnlyForGroup()
    {
        var first = SearchProject("First");
        SearchModule(first, "Empty", "nothing");
        var second = SearchProject("Second");
        var module = SearchModule(second, "Hit", "needle");
        var sut = ProjectFind();
        sut.ScopeItems.Should().HaveCount(5);
        _findProjects.CurrentGroup.Returns(new ProjectGroupDefinition("Group"));
        sut.RefreshScopes();
        sut.ScopeItems.Should().HaveCount(6);
        sut.Scope = FindScope.AllProjects;

        await sut.FindNextAsync();

        _findEditors.Received().EditCode(module);
        _findProjects.CurrentGroup.Returns((ProjectGroupDefinition?)null);
        sut.RefreshScopes();
        sut.Scope.Should().Be(FindScope.CurrentProject);
    }

    // #6167, docs/vb6-fidelity-oracle/find-next-where-the-next-search-starts.md, A3 to A5.
    // VB6 leaves the second match in Module3 when searching Up with a shorter replacement (A4).
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(FindDirection.Down, "X")]
    [InlineData(FindDirection.Up, "X")]
    [InlineData(FindDirection.Up, "cd")]
    public async Task ReplaceAll_CurrentProject_AlsoReplacesTheFarSideMatchWhenSearchingUp(
        FindDirection direction, string replacement)
    {
        var project = SearchProject("P");
        var first = SearchModule(project, "Module1", "t = \"ab\"");
        var second = SearchModule(project, "Module2", "u = \"ab\"");
        var third = SearchModule(project, "Module3", "s = \"abab\"");
        _findEditors.EditCode(third);
        var active = _findOpen.OfType<CodeEditorViewModel>().Single();
        active.CaretOffset = active.Document.Text.IndexOf("abab", StringComparison.Ordinal) + 2;
        var sut = ProjectFind();
        sut.ShowReplace = true;
        sut.Scope = FindScope.CurrentProject;
        sut.Direction = direction;
        sut.SearchText = "ab";
        sut.ReplaceText = replacement;

        await sut.ReplaceAllAsync();

        active.BufferBody.Should().Be($"s = \"{replacement}{replacement}\"");
        _findOpen.OfType<CodeEditorViewModel>().Single(editor => editor.ModuleDefinition == first)
            .BufferBody.Should().Be($"t = \"{replacement}\"");
        _findOpen.OfType<CodeEditorViewModel>().Single(editor => editor.ModuleDefinition == second)
            .BufferBody.Should().Be($"u = \"{replacement}\"");
        await _windowManager.Received(1).MessageBox("The specified region has been searched. 4 replacements were made.",
            null, MessageBoxButtons.Ok, MessageBoxIcon.Information);
        await _windowManager.Received(1).MessageBox("Str.FindReplace.Msg.ConfirmAcrossFiles", sut.Title,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        _windowManager.ReceivedCalls().Should().HaveCount(2);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task ReplaceAll_AllProjects_ReportsOneReplacementInASiblingProject()
    {
        var first = SearchProject("First");
        SearchModule(first, "Empty", "nothing");
        var second = SearchProject("Second");
        var module = SearchModule(second, "Hit", "needle");
        _findProjects.CurrentGroup.Returns(new ProjectGroupDefinition("Group"));
        var sut = ProjectFind();
        sut.Scope = FindScope.AllProjects;
        sut.ReplaceText = "changed";

        await sut.ReplaceAllAsync();

        _findOpen.OfType<CodeEditorViewModel>().Single(editor => editor.ModuleDefinition == module)
            .BufferBody.Should().Be("changed");
        await _windowManager.Received(1).MessageBox("The specified region has been searched. 1 replacement was made.",
            null, MessageBoxButtons.Ok, MessageBoxIcon.Information);
        _windowManager.ReceivedCalls().Should().ContainSingle();
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CrossFileReplaceAll_ConfirmsBeforeAnyOpenOrEdit(bool accept)
    {
        var project = SearchProject("P");
        var first = SearchModule(project, "First", "needle");
        var second = SearchModule(project, "Second", "needle");
        var sut = ProjectFind();
        sut.ReplaceText = "changed";
        var answer = new TaskCompletionSource<MessageBoxResult>();
        _windowManager.MessageBox(Arg.Any<string>(), Arg.Any<string>(), MessageBoxButtons.YesNo,
            MessageBoxIcon.Question).Returns(answer.Task);

        var replacing = sut.ReplaceAllAsync();

        _findOpen.Should().BeEmpty();
        first.Code.Should().Be("needle");
        second.Code.Should().Be("needle");
        _ = _windowManager.Received(1).MessageBox(Arg.Any<string>(), Arg.Any<string>(),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        answer.SetResult(accept ? MessageBoxResult.Yes : MessageBoxResult.No);
        await replacing;
        _findOpen.Should().HaveCount(accept ? 2 : 0);
        if (accept)
            _findOpen.OfType<CodeEditorViewModel>().Should().OnlyContain(editor => editor.Document.Text.Contains("changed"));
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task CrossFileReplaceAll_LeavesOutUnsaveableForms(bool opened, bool activeForm)
    {
        var project = SearchProject("P");
        var module = SearchModule(project, "M", "needle needle");
        var form = new FormDefinition(project, StandInFormClass.Instance, "needle");
        form.UpdateCode("needle");
        form.MarkUnfaithfulToSave(UnfaithfulSaveCause.NestedContainers, "flattened menu");
        project.AddForm(form);
        // A held form with no match has nothing to leave out, so it isn't counted.
        var quiet = new FormDefinition(project, StandInFormClass.Instance, "Quiet");
        quiet.UpdateCode("nothing to find");
        quiet.MarkUnfaithfulToSave(UnfaithfulSaveCause.NestedContainers, "flattened menu");
        project.AddForm(quiet);
        using var held = CreateMockEditor("").Initialize(form);
        held.Document.Insert(held.Document.TextLength, "' history");
        held.Document.UndoStack.Undo();
        var before = held.Document.Text;
        _findEditors.When(service => service.EditCode(form)).Do(_ =>
        {
            _findOpen.Add(held);
            SetActiveEditor(held);
        });
        using var writable = CreateMockEditor("").Initialize(module);
        _findOpen.Add(writable);
        if (opened) _findOpen.Add(held);
        SetActiveEditor(activeForm ? held : writable);
        var sut = ProjectFind();
        sut.ReplaceText = "changed";

        await sut.ReplaceAllAsync();

        writable.BufferBody.Should().Be("changed changed");
        held.Document.Text.Should().Be(before);
        held.Document.UndoStack.CanUndo.Should().BeFalse();
        held.Document.UndoStack.CanRedo.Should().BeTrue();
        held.Document.UndoStack.Redo();
        held.Document.Text.Should().Be(before + "' history");
        form.Code.Should().Be("needle");
        _findEditors.DidNotReceive().EditCode(form);
        await _windowManager.Received(1).MessageBox("2 replaced; 1 files left out.",
            null, MessageBoxButtons.Ok, MessageBoxIcon.Information);
        await _windowManager.DidNotReceive().MessageBox(Arg.Any<string>(), Arg.Any<string>(),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProjectFindStillSearchesUnsaveableForms(bool opened)
    {
        var project = SearchProject("P");
        var form = new FormDefinition(project, StandInFormClass.Instance, "F");
        form.UpdateCode("needle");
        form.MarkUnfaithfulToSave(UnfaithfulSaveCause.NestedContainers, "flattened menu");
        project.AddForm(form);
        using var held = CreateMockEditor("").Initialize(form);
        if (opened) _findOpen.Add(held);
        _findEditors.When(service => service.EditCode(form)).Do(_ =>
        {
            _findOpen.Add(held);
            SetActiveEditor(held);
        });
        SetActiveEditor(held);
        var sut = ProjectFind();

        await sut.FindNextAsync();

        held.Document.GetText(held.SelectionStart, held.SelectionLength).Should().Be("needle");
    }

    [AvaloniaTheory]
    [InlineData(FindScope.CurrentProcedure)]
    [InlineData(FindScope.CurrentModule)]
    public async Task StructuralScope_UsesServerRangeAndFallsBackToDocument(FindScope scope)
    {
        var document = new SearchRangeDocument("needle\nneedle\nneedle");
        SetActiveEditor(document);
        var sut = ProjectFind();
        sut.Scope = scope;
        var range = new LspRange(new Position(1, 0), new Position(1, 6));
        document.Symbols = [new DocumentSymbol("Container", SymbolKind.Namespace,
            new(new(0, 0), new(2, 6)), range, Children: [new("Member",
                scope == FindScope.CurrentProcedure ? SymbolKind.Function : SymbolKind.Module, range, range)])];
        document.CaretOffset = 8;

        await sut.FindNextAsync();

        document.SelectionStart.Should().Be(7);
        document.SelectionLength.Should().Be(6);
        document.Symbols = [];
        document.CaretOffset = 0;
        document.SelectionLength = 0;
        await sut.FindNextAsync();
        document.SelectionStart.Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectedText_KeepsOriginalRangeAcrossFindAndReplacement(bool pattern)
    {
        var document = new SearchRangeDocument("needle needle needle needle");
        SetActiveEditor(document);
        document.SelectionStart = 7;
        document.SelectionLength = 13;
        document.CaretOffset = 7;
        var sut = ProjectFind();
        sut.Scope = FindScope.SelectedText;
        sut.UsePatternMatching = pattern;
        sut.ReplaceText = "x";

        await sut.FindNextAsync();
        await sut.FindNextAsync();
        await sut.ReplaceAllAsync();

        document.Document.Text.Should().Be("needle x x needle");
    }

    [AvaloniaFact]
    public async Task SelectedText_ReplaceOneDoesNotFindTextMovedInFromOutsideTheSelection()
    {
        var document = new SearchRangeDocument("needle needle needle");
        SetActiveEditor(document);
        document.SelectionStart = 7;
        document.SelectionLength = 7;
        document.CaretOffset = 7;
        var sut = ProjectFind();
        sut.Scope = FindScope.SelectedText;
        sut.ReplaceText = "";

        await sut.FindNextAsync();
        await sut.ReplaceOneAsync();

        document.Document.Text.Should().Be("needle  needle");
        document.SelectionLength.Should().Be(0);
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task ProjectScope_OpensAClosedFormAtItsCodeMatch()
    {
        var project = SearchProject("P");
        var form = new FormDefinition(project, StandInFormClass.Instance, "Form1");
        form.UpdateCode("needle");
        project.AddForm(form);
        _findEditors.When(service => service.EditCode(form)).Do(_ =>
        {
            var editor = CreateMockEditor("").Initialize(form);
            _findOpen.Add(editor);
            SetActiveEditor(editor);
        });
        var sut = ProjectFind();

        await sut.FindNextAsync();

        var opened = _findOpen.OfType<CodeEditorViewModel>().Single();
        opened.FormDefinition.Should().Be(form);
        opened.Document.GetText(opened.SelectionStart, opened.SelectionLength).Should().Be("needle");
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProjectScope_OpensClosedCarriedFileWithTheSameOffsetsAsItsSnapshot(bool bom)
    {
        var project = SearchProject("P");
        var path = Path.Combine(AppContext.BaseDirectory, "find-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllText(path, "needle", new UTF8Encoding(bom));
            var related = new RelatedDocumentDefinition(project, "notes.txt", path);
            project.AddRelatedDocument(related);
            _findEditors.When(service => service.EditRelatedDocument(related)).Do(_ =>
            {
                var editor = CreateCarriedFileEditor("").Initialize(related);
                _findOpen.Add(editor);
                SetActiveEditor(editor);
            });
            var sut = ProjectFind();

            await sut.FindNextAsync();

            var opened = _findOpen.OfType<RelatedDocumentEditorViewModel>().Single();
            opened.SelectionStart.Should().Be(0);
            opened.Document.GetText(opened.SelectionStart, opened.SelectionLength).Should().Be("needle");
        }
        finally { File.Delete(path); }
    }

    private sealed class SearchRangeDocument(string text) : BaseEditorWindowViewModel, ISearchableDocument
    {
        public TextDocument Document { get; } = new(text);
        public int CaretOffset { get; set; }
        public int SelectionStart { get; set; }
        public int SelectionLength { get; set; }
        public DocumentSymbol[] Symbols { get; set; } = [];
        public Task<DocumentSymbol[]>? PendingSymbols { get; set; }
        public Task<DocumentSymbol[]> RequestSearchSymbolsAsync() => PendingSymbols ?? Task.FromResult(Symbols);
        public override object? Icon => null;
        protected override string ComputeTitle() => "Test";
    }
}
