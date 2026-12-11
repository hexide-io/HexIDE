using System.Threading.Tasks;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;

namespace HexIDE.Tests.ViewModels;

public partial class FindReplaceViewModelTests
{
    private const string SelectedTextSource = """
        Sub Main
            s = "ab"
            s = "Ab"
            s = "aB"
            s = "AB"
        End Sub
        """;

    // #6199: SP6, rows S1 (the dialog stays open) and S2 (reopened) in
    // docs/vb6-fidelity-oracle/find-next-where-the-next-search-starts.md.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectedText_FindNextUsesTheNewSelection(bool reopen)
    {
        var document = new SearchRangeDocument(SelectedTextSource);
        SetActiveEditor(document);
        var sut = CreateSut();
        sut.Scope = FindScope.SelectedText;
        sut.Direction = FindDirection.Down;
        sut.SearchText = "ab";
        SelectSearchSpan(document, 2, 4);

        await sut.FindNextAsync();
        document.Document.GetText(document.SelectionStart, document.SelectionLength).Should().Be("ab");

        SelectSearchSpan(document, 4, 6);
        if (reopen) sut.ResetSearch();

        await sut.FindNextAsync();
        document.Document.GetText(document.SelectionStart, document.SelectionLength).Should().Be("aB");

        await sut.FindNextAsync();
        document.Document.GetText(document.SelectionStart, document.SelectionLength).Should().Be("AB");
    }

    // #6199: SP6, row S3 in docs/vb6-fidelity-oracle/find-next-where-the-next-search-starts.md.
    [AvaloniaFact]
    public async Task SelectedText_ReplaceAllUsesTheNewSelection()
    {
        const string report = "The specified region has been searched. 2 replacements were made.";
        var document = new SearchRangeDocument(SelectedTextSource);
        SetActiveEditor(document);
        var sut = CreateSut();
        sut.ShowReplace = true;
        sut.Scope = FindScope.SelectedText;
        sut.Direction = FindDirection.Down;
        sut.SearchText = "ab";
        sut.ReplaceText = "cd";
        SelectSearchSpan(document, 2, 4);

        await sut.ReplaceAllAsync();
        await _windowManager.Received(1).MessageBox(report, null, MessageBoxButtons.Ok, MessageBoxIcon.Information);
        document.Document.Text.ReplaceLineEndings().Should().Be("""
            Sub Main
                s = "cd"
                s = "cd"
                s = "aB"
                s = "AB"
            End Sub
            """.ReplaceLineEndings());

        SelectSearchSpan(document, 4, 6);

        await sut.ReplaceAllAsync();
        await _windowManager.Received(2).MessageBox(report, null, MessageBoxButtons.Ok, MessageBoxIcon.Information);
        document.Document.Text.ReplaceLineEndings().Should().Be("""
            Sub Main
                s = "cd"
                s = "cd"
                s = "cd"
                s = "cd"
            End Sub
            """.ReplaceLineEndings());
    }

    private static void SelectSearchSpan(SearchRangeDocument document, int startLine, int endLine)
    {
        document.SelectionStart = document.Document.GetLineByNumber(startLine).Offset + 4;
        document.CaretOffset = document.Document.GetLineByNumber(endLine).Offset + 4;
        document.SelectionLength = document.CaretOffset - document.SelectionStart;
    }

    // SP6, rows P1 and P2 in docs/vb6-fidelity-oracle/find-next-where-the-next-search-starts.md.
    [StandInProjectFormat]
    [AvaloniaTheory]
    [InlineData(FindDirection.Down, false)]
    [InlineData(FindDirection.Up, false)]
    [InlineData(FindDirection.Down, true)]
    [InlineData(FindDirection.Up, true)]
    public async Task ProjectScope_FollowsProjectOrderAndEndsAtTheSearchStart(FindDirection direction, bool pattern)
    {
        var project = SearchProject("P");
        var first = SearchModule(project, "Module1", "t = \"ab\"");
        var second = SearchModule(project, "Module2", "u = \"ab\"");
        var third = SearchModule(project, "Module3", "s = \"abab\"");
        var origin = CreateMockEditor("").Initialize(third);
        _findOpen.Add(origin);
        SetActiveEditor(origin);
        ActivateFindEditorOnSelection();
        var firstOffset = origin.Document.Text.IndexOf("abab", StringComparison.Ordinal);
        origin.CaretOffset = firstOffset + 2;
        var sut = ProjectFind();
        sut.Direction = direction;
        sut.SearchText = pattern ? "a?" : "ab";
        sut.UsePatternMatching = pattern;
        var down = direction == FindDirection.Down;

        await sut.FindNextAsync();
        ActiveEditor.Should().BeSameAs(origin);
        AssertAbSelected(origin, firstOffset + (down ? 2 : 0));

        await sut.FindNextAsync();
        ActiveEditor.ModuleDefinition.Should().BeSameAs(down ? first : second);
        AssertAbSelected(ActiveEditor, ActiveEditor.Document.Text.IndexOf("ab", StringComparison.Ordinal));

        await sut.FindNextAsync();
        ActiveEditor.ModuleDefinition.Should().BeSameAs(down ? second : first);
        AssertAbSelected(ActiveEditor, ActiveEditor.Document.Text.IndexOf("ab", StringComparison.Ordinal));

        await sut.FindNextAsync();
        ActiveEditor.Should().BeSameAs(origin);
        AssertAbSelected(origin, firstOffset + (down ? 0 : 2));
        _ = _windowManager.DidNotReceiveWithAnyArgs().MessageBox(default!, default, default, default);

        await sut.FindNextAsync();
        ActiveEditor.Should().BeSameAs(origin);
        AssertAbSelected(origin, firstOffset + (down ? 0 : 2));
        AssertScopeSearched();

        await sut.FindNextAsync();
        AssertAbSelected(origin, firstOffset + (down ? 2 : 0));
        _ = _windowManager.ReceivedWithAnyArgs(1).MessageBox(default!, default, default, default);
    }

    // SP6, rows 17, U1 and U2 in docs/vb6-fidelity-oracle/find-next-where-the-next-search-starts.md.
    [AvaloniaTheory]
    [InlineData(FindDirection.Down, true, false)]
    [InlineData(FindDirection.Up, true, false)]
    [InlineData(FindDirection.Up, false, false)]
    [InlineData(FindDirection.Down, true, true)]
    [InlineData(FindDirection.Up, true, true)]
    [InlineData(FindDirection.Up, false, true)]
    public async Task SelectedText_StartsAtItsDirectionalEdgeAndSearchesItOnce(
        FindDirection direction, bool caretAtEnd, bool pattern)
    {
        const string selection = "s = \"abab\"\nt = \"ab\"";
        var document = new SearchRangeDocument("ab\n" + selection + "\nab")
        {
            SelectionStart = 3,
            SelectionLength = selection.Length,
            CaretOffset = caretAtEnd ? 3 + selection.Length : 3
        };
        SetActiveEditor(document);
        var sut = ProjectFind();
        sut.Scope = FindScope.SelectedText;
        sut.Direction = direction;
        sut.SearchText = pattern ? "a?" : "ab";
        sut.UsePatternMatching = pattern;
        var offsets = direction == FindDirection.Down ? new[] { 8, 10, 19 } : new[] { 19, 10, 8 };

        foreach (var offset in offsets)
        {
            await sut.FindNextAsync();
            AssertAbSelected(document, offset);
            _ = _windowManager.DidNotReceiveWithAnyArgs().MessageBox(default!, default, default, default);
        }

        await sut.FindNextAsync();
        AssertAbSelected(document, offsets[^1]);
        AssertScopeSearched();
    }

    // A new search resumes past a selected match, as one going on does. Down starts at the selection's end
    // (find-next-where-the-next-search-starts.md, the first Readings), and Up resumes before it (#5308), whichever
    // end holds the caret. The search start is still the caret.
    [StandInProjectFormat]
    [AvaloniaTheory]
    [InlineData(FindDirection.Down, 3, 6)]
    [InlineData(FindDirection.Up, 5, 0)]
    public async Task ProjectScope_ANewSearchResumesPastTheSelectedMatch(FindDirection direction, int caret, int expected)
    {
        var editor = CreateMockEditor("").Initialize(SearchModule(SearchProject("P"), "Module1", "s = \"ab ab ab\""));
        _findOpen.Add(editor);
        SetActiveEditor(editor);
        var at = editor.Document.Text.IndexOf("ab ab ab", StringComparison.Ordinal);
        editor.CaretOffset = at + caret;
        editor.SelectionStart = at + 3;
        editor.SelectionLength = 2;
        var sut = ProjectFind();
        sut.Scope = FindScope.CurrentProject;
        sut.Direction = direction;
        sut.SearchText = "ab";

        await sut.FindNextAsync();

        AssertAbSelected(editor, at + expected);
    }

    [StandInProjectFormat]
    [AvaloniaTheory]
    [InlineData(FindScope.AllOpenDocuments)]
    [InlineData(FindScope.AllProjects)]
    public async Task MultiDocumentScope_ContinuesAfterOpeningOrActivatingAnotherEditor(FindScope scope)
    {
        var firstProject = SearchProject("First");
        var secondProject = SearchProject("Second");
        var start = CreateMockEditor("").Initialize(SearchModule(firstProject, "Start", "ab"));
        _findOpen.Add(start);
        var otherModule = SearchModule(secondProject, "Other", "ab");
        if (scope == FindScope.AllOpenDocuments)
            _findOpen.Add(CreateMockEditor("").Initialize(otherModule));
        SetActiveEditor(start);
        ActivateFindEditorOnSelection();
        var sut = ProjectFind();
        sut.Scope = scope;
        sut.SearchText = "ab";

        await sut.FindNextAsync();
        ActiveEditor.Should().BeSameAs(start);
        await sut.FindNextAsync();
        ActiveEditor.ModuleDefinition.Should().BeSameAs(otherModule);
        var other = ActiveEditor;
        await sut.FindNextAsync();

        ActiveEditor.Should().BeSameAs(other);
        AssertScopeSearched();
    }

    [StandInProjectFormat]
    [AvaloniaFact]
    public async Task ProjectScope_FindingInADifferentEditorStartsAtThatEditorsCaret()
    {
        var project = SearchProject("P");
        var first = CreateMockEditor("").Initialize(SearchModule(project, "Module1", "ab"));
        var second = CreateMockEditor("").Initialize(SearchModule(project, "Module2", "abab"));
        _findOpen.AddRange([first, second]);
        SetActiveEditor(first);
        ActivateFindEditorOnSelection();
        var sut = ProjectFind();
        sut.SearchText = "ab";
        await sut.FindNextAsync();
        SetActiveEditor(second);
        var offset = second.Document.Text.IndexOf("abab", StringComparison.Ordinal);
        second.CaretOffset = offset + 2;

        await sut.FindNextAsync();
        AssertAbSelected(second, offset + 2);
        await sut.FindNextAsync();
        ActiveEditor.Should().BeSameAs(first);
        await sut.FindNextAsync();
        ActiveEditor.Should().BeSameAs(second);
        AssertAbSelected(second, offset);
        await sut.FindNextAsync();
        AssertScopeSearched();
    }

    [AvaloniaFact]
    public async Task SelectedText_ReplaceOneReportsCompletionAfterTheLastMatch()
    {
        var document = new SearchRangeDocument("ab ab") { SelectionLength = 5, CaretOffset = 5 };
        SetActiveEditor(document);
        var sut = ProjectFind();
        sut.Scope = FindScope.SelectedText;
        sut.SearchText = "ab";
        sut.ReplaceText = "X";

        await sut.FindNextAsync();
        await sut.FindNextAsync();
        AssertAbSelected(document, 3);
        await sut.ReplaceOneAsync();

        document.Document.Text.Should().Be("ab X");
        document.SelectionLength.Should().Be(0);
        AssertScopeSearched();
    }

    private void ActivateFindEditorOnSelection()
    {
        _documentDockService.TryActivate<BaseEditorWindowViewModel>(Arg.Any<Func<BaseEditorWindowViewModel, bool>>())
            .Returns(call =>
            {
                SetActiveEditor(_findOpen.Single(call.Arg<Func<BaseEditorWindowViewModel, bool>>()));
                return true;
            });
    }

    private static void AssertAbSelected(ISearchableDocument document, int offset)
    {
        document.SelectionStart.Should().Be(offset);
        document.SelectionLength.Should().Be(2);
        document.Document.GetText(offset, 2).Should().Be("ab");
    }

    private void AssertScopeSearched()
    {
        _windowManager.Received(1).MessageBox("Str.FindReplace.Msg.RegionSearched", null,
            MessageBoxButtons.Ok, MessageBoxIcon.Warning);
        _windowManager.ReceivedWithAnyArgs(1).MessageBox(default!, default, default, default);
    }
}
