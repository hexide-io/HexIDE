using HexIDE.Tests.Infrastructure;
using System.Linq;
using HexIDE.Controls;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Runtime.ProjectElements;
using LspRange = HexIDE.Lsp.Messages.Range;

namespace HexIDE.Tests.ViewModels;

/// <summary>
/// The editor for a file the project carries but does not compile, and its conversation with whatever
/// language server claims it.
///
/// <para>
/// This is what the configurable-server work was for. A carried file — a README, a changelog, a
/// <c>.sql</c> — is the one thing HexIDE opens that it has no opinion about: no grammar, no interpreter,
/// no designer. So it is exactly the file a server attached by configuration exists to serve, and until
/// now it was the one editor that never spoke to the language layer at all, which made the whole
/// configuration inert for precisely the file types it was built for.
/// </para>
/// </summary>
public class RelatedDocumentEditorViewModelTests : IDisposable
{
    private readonly ILspClient _lspClient = Substitute.For<ILspClient>();

    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), "hexide-reldoc-" + Guid.NewGuid().ToString("N"));

    private readonly List<RelatedDocumentEditorViewModel> _created = [];

    public RelatedDocumentEditorViewModelTests()
    {
        Directory.CreateDirectory(_dir);
        _lspClient.IsRunning.Returns(true);
    }

    public void Dispose()
    {
        foreach (var vm in _created) vm.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
        GC.SuppressFinalize(this);
    }

    /// <summary>A carried file that really exists, since the editor reads it on open.</summary>
    private RelatedDocumentDefinition Carried(string fileName, string content = "# hi\n")
    {
        var path = Path.Combine(_dir, fileName);
        File.WriteAllText(path, content);
        return new RelatedDocumentDefinition(TestHelpers.CreateProject("P"), fileName, path);
    }

    private RelatedDocumentEditorViewModel Open(RelatedDocumentDefinition document)
    {
        var vm = new RelatedDocumentEditorViewModel(_lspClient, Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(), Substitute.For<HexIDE.IDE.ISettingsService>(), editors: null).Initialize(document);
        _created.Add(vm);
        return vm;
    }

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    [AvaloniaFact(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    public async Task Irregular5974_Related_document_opens_empty_and_read_only()
    {
        var document = Carried("pipe.md");
        await using var fifo = await UnixFifo.Create(document.AbsolutePath!);
        await fifo.Run(() =>
        {
            var editor = Open(document);
            editor.LoadError.Should().Be(document.AbsolutePath);
            editor.Document.Text.Should().BeEmpty();
            return Task.CompletedTask;
        });
        OpenedUri().Should().BeNull();
    }

    [AvaloniaFact]
    public async Task ModifiedMarker_FollowsEditsRevertAndSave()
    {
        var vm = Open(Carried("note.txt", "original")).WritingAnywhere();
        vm.Document.Text = "edited";
        vm.IsModified.Should().BeTrue();
        vm.Document.Text = "original";
        vm.IsModified.Should().BeFalse();
        vm.Document.Text = "saved edit";
        await vm.SaveAsync();
        vm.IsModified.Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData("README.md", "# Title\n\nText\n")]
    [InlineData("notes.txt", "one line, no break")]
    [InlineData("empty.sql", "")]
    public void Undo_never_goes_back_past_the_text_the_file_opened_with(string file, string text)
    {
        var vm = Open(Carried(file, text));

        vm.Document.UndoStack.CanUndo.Should().BeFalse();
        vm.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(text);
        vm.IsModified.Should().BeFalse();

        vm.Document.Insert(0, "typed ");
        vm.IsModified.Should().BeTrue();
        vm.Document.UndoStack.Undo();
        vm.Document.UndoStack.CanUndo.Should().BeFalse();
        vm.Document.Text.Should().Be(text);
        vm.IsModified.Should().BeFalse();
    }

    // A carried file's editor writes it itself, so the editor service, which opens every one, has it ask the project
    // service first, as a member's save does (#6002). A No writes nothing and keeps the edit.
    [AvaloniaFact]
    public async Task An_editor_the_editor_service_opens_asks_before_each_write_and_a_no_writes_nothing()
    {
        var document = Carried("note.txt", "original");
        var path = document.AbsolutePath!;
        var projects = Substitute.For<HexIDE.Projects.IProjectService>();
        projects.MayWriteCarriedFile(Arg.Any<RelatedDocumentDefinition>(), Arg.Any<string>(), Arg.Any<bool>()).Returns(false, true);
        var dock = Substitute.For<IDocumentDockService>();
        RelatedDocumentEditorViewModel? opened = null;
        dock.When(d => d.OpenDocument(Arg.Any<BaseEditorWindowViewModel>(), Arg.Any<bool>()))
            .Do(call => opened = call.Arg<BaseEditorWindowViewModel>() as RelatedDocumentEditorViewModel);
        var editors = new EditorService(Substitute.For<IWindowManager>(), new HexIDE.Debugging.RunScope(), dock,
            () => throw new InvalidOperationException("not a code editor"),
            () => new RelatedDocumentEditorViewModel(_lspClient, Substitute.For<IWindowManager>(),
                Substitute.For<ILocalizationService>(), Substitute.For<ISettingsService>(), editors: null),
            () => throw new InvalidOperationException("not a project document"),
            () => throw new InvalidOperationException("not a designer"),
            () => Substitute.For<IProjectManager>(), Substitute.For<ILocalizationService>(), projects: () => projects)
        { CarriedFileRecoveryRoot = "in the profile" };

        editors.EditRelatedDocument(document);
        opened.Should().NotBeNull();
        _created.Add(opened!);
        opened!.RecoveryRoot.Should().Be("in the profile", "that's where its earlier versions go (#9021)");
        opened.RecoveryRoot = null;
        opened!.Document.Text = "edited";

        await opened.SaveAsync();
        File.ReadAllText(path).Should().Be("original", "the gate said no");
        opened.IsModified.Should().BeTrue("the edit is kept");

        await opened.SaveAsync();
        File.ReadAllText(path).Should().Be("edited");
        opened.IsModified.Should().BeFalse();
        await projects.Received(2).MayWriteCarriedFile(document, path, true);
    }

    // An editor built with no write gate has nothing to judge where its file leads, so Save writes nothing, keeps the edit,
    // and says why (#6015). Before, it skipped the check and wrote.
    [AvaloniaFact]
    public async Task An_editor_with_no_write_gate_writes_nothing_keeps_the_edit_and_says_why()
    {
        var document = Carried("note.txt", "original");
        var windows = Substitute.For<IWindowManager>();
        var vm = new RelatedDocumentEditorViewModel(_lspClient, windows, Strings(), Substitute.For<ISettingsService>(),
            editors: null).Initialize(document);
        _created.Add(vm);
        vm.WriteGate.Should().BeNull();
        vm.Document.Text = "edited";

        await vm.SaveAsync();

        File.ReadAllText(document.AbsolutePath!).Should().Be("original", "nothing decided the file may be written there");
        vm.IsModified.Should().BeTrue("the edit is kept");
        await windows.Received(1).MessageBox("no write gate | note.txt", Arg.Any<string?>(), MessageBoxButtons.Ok,
            MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
    }

    // The editor service gives an editor its gate only from the project service. One built without that service opens
    // editors that write nothing (#6015), rather than editors that write by no rule.
    [AvaloniaFact]
    public async Task An_editor_service_with_no_project_service_opens_editors_that_write_nothing()
    {
        var document = Carried("note.txt", "original");
        var dock = Substitute.For<IDocumentDockService>();
        RelatedDocumentEditorViewModel? opened = null;
        dock.When(d => d.OpenDocument(Arg.Any<BaseEditorWindowViewModel>(), Arg.Any<bool>()))
            .Do(call => opened = call.Arg<BaseEditorWindowViewModel>() as RelatedDocumentEditorViewModel);
        var windows = Substitute.For<IWindowManager>();
        var editors = new EditorService(Substitute.For<IWindowManager>(), new HexIDE.Debugging.RunScope(), dock,
            () => throw new InvalidOperationException("not a code editor"),
            () => new RelatedDocumentEditorViewModel(_lspClient, windows, Strings(), Substitute.For<ISettingsService>(),
                editors: null),
            () => throw new InvalidOperationException("not a project document"),
            () => throw new InvalidOperationException("not a designer"),
            () => Substitute.For<IProjectManager>(), Substitute.For<ILocalizationService>());

        editors.EditRelatedDocument(document);
        opened.Should().NotBeNull();
        _created.Add(opened!);
        opened!.Document.Text = "edited";

        await opened.SaveAsync();

        File.ReadAllText(document.AbsolutePath!).Should().Be("original");
        opened.IsModified.Should().BeTrue();
        await windows.Received(1).MessageBox("no write gate | note.txt", Arg.Any<string?>(), MessageBoxButtons.Ok,
            MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>());
    }

    private static ILocalizationService Strings()
    {
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString("Str.Dialog.CarriedFile.NoWriteGate").Returns("no write gate | {0}");
        return strings;
    }

    private string? OpenedUri()
    {
        foreach (var call in _lspClient.ReceivedCalls())
            if (call.GetMethodInfo().Name == nameof(ILspClient.OpenDocumentAsync))
                return (string?)call.GetArguments()[0];
        return null;
    }

    // ── Reaching the language layer at all ────────────────────────────────────────────────────────────

    [Fact]
    public async Task OpeningACarriedFileOffersItToTheLanguageLayer()
    {
        var document = Carried("README.md", "# hello\n");

        Open(document);

        await _lspClient.Received(1).OpenDocumentAsync(
            Arg.Any<string>(), "# hello\n", false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ItIsNamedByAFileUriCarryingItsExtension()
    {
        // The extension is the ENTIRE basis on which a server claims this file — routing keys on it, and
        // this editor's documents carry no scheme that names a language the way `vb6://` does. A URI that
        // loses the extension routes nowhere, and that failure is a document that opens with no language
        // features and no error at all.
        Open(Carried("README.md"));

        var uri = OpenedUri();

        uri.Should().StartWith("file:///");
        DocumentLanguage.ExtensionOf(uri).Should().Be(".md");
    }

    [Fact]
    public async Task ClosingTheEditorClosesTheDocument()
    {
        var vm = Open(Carried("README.md"));

        vm.Dispose();

        await _lspClient.Received(1).CloseDocumentAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ── When there is nothing to offer ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ADocumentWithNoPathIsNotOffered()
    {
        // A project that has never been saved has no directory yet (#260), so its carried files have no
        // path. Inventing one would have a server index a file that is not there.
        Open(new RelatedDocumentDefinition(TestHelpers.CreateProject("P"), "README.md", null));

        await _lspClient.DidNotReceive().OpenDocumentAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AFileThatCouldNotBeReadIsNotOffered()
    {
        // The editor opens empty and read-only rather than lying about the content. Offering that empty
        // buffer would have a server publish diagnostics about a document nobody has, drawn over a banner
        // saying the file could not be read.
        var missing = new RelatedDocumentDefinition(
            TestHelpers.CreateProject("P"), "gone.md", Path.Combine(_dir, "gone.md"));

        var vm = Open(missing);

        vm.LoadError.Should().NotBeNull();
        await _lspClient.DidNotReceive().OpenDocumentAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AnUnofferedDocumentStillOpensAsAnEditor()
    {
        // Not offering it to the language layer must not cost the developer the file. The editor is still
        // a working text editor for something no server will ever look at, which is most carried files.
        var vm = Open(new RelatedDocumentDefinition(TestHelpers.CreateProject("P"), "notes.txt", null));

        vm.Title.Should().Contain("notes.txt");
    }

    // ── Saving ────────────────────────────────────────────────────────────────────────────────────────
    //
    // Announcing a save is covered at the INTEGRATION level, not here. The announcement follows an
    // asynchronous file write, so the continuation lands wherever the synchronization context sends it —
    // the UI thread in the running IDE, an arbitrary pool thread in a plain unit test. Reading the editor
    // buffer from there throws "call from invalid thread", which is a fact about the test host rather
    // than about the code. See CarriedFileDiagnosticsIntegrationTests.

    // ── Folding ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task FoldingRangesAreAskedForAgainstTheDocumentsOwnFileUri()
    {
        // The whole reason a carried file can be folded by an ordinary language server: unlike the IDE's
        // forms and modules, it has a real file: URI that a server can match against something on disk.
        var document = Carried("Geometry.vba", "Public Sub Alpha()\nEnd Sub\n");
        var vm = Open(document);
        var expected = new[] { new FoldingRange(0, 1) };
        _lspClient.RequestFoldingRangesAsync(LspDocumentUri.ForFile(document.AbsolutePath!), Arg.Any<CancellationToken>())
            .Returns(expected);

        var result = await vm.RequestFoldingRangesAsync(TestContext.Current.CancellationToken);

        result.Should().BeSameAs(expected);
    }

    [Fact]
    public async Task ADocumentThatFailedToLoadIsNeverAskedAbout()
    {
        // THE CASE THE FIRST VERSION OF THIS TEST DESCRIBED AND DID NOT COVER. It constructed a null
        // path, which no server is asked about for the trivial reason that there is no path - while the
        // comment described a carried entry whose file has gone, which has a perfectly good path and a
        // load error. That one WAS asked about, for a `file:` URI nothing had ever sent `didOpen` for.
        //
        // LSP requires the open first. A conformant server answers such a request with an error and a
        // less forgiving one need not survive it, and our own client swallows the failure - so it would
        // have been invisible from this side.
        var vanished = Carried("gone.vba");
        File.Delete(Path.Combine(_dir, "gone.vba"));
        var vm = Open(new RelatedDocumentDefinition(
            TestHelpers.CreateProject("P"), "gone.vba", Path.Combine(_dir, "gone.vba")));

        vm.LoadError.Should().NotBeNull("the fixture is meant to produce a document that could not load");

        var result = await vm.RequestFoldingRangesAsync(TestContext.Current.CancellationToken);

        result.Should().BeEmpty();
        await _lspClient.DidNotReceive().RequestFoldingRangesAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());

        _ = vanished;
    }

    [Fact]
    public async Task ADocumentWithNoPathAtAllAsksForNothing()
    {
        var missing = new RelatedDocumentDefinition(TestHelpers.CreateProject("P"), "gone.vba", null);
        var vm = Open(missing);

        var result = await vm.RequestFoldingRangesAsync(TestContext.Current.CancellationToken);

        result.Should().BeEmpty();
        await _lspClient.DidNotReceive().RequestFoldingRangesAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheFoldingUriIsTheSameOneTheDocumentWasOpenedUnder()
    {
        // Open, change, close and fold must all name one document. They only do because every one of
        // them derives the URI from the path rather than composing it separately.
        var document = Carried("Notes.md", "# hi\n");
        var vm = Open(document);

        await vm.RequestFoldingRangesAsync(TestContext.Current.CancellationToken);

        var foldUri = _lspClient.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(ILspClient.RequestFoldingRangesAsync))
            .Select(call => (string)call.GetArguments()[0]!)
            .Single();

        foldUri.Should().Be(OpenedUri());
    }

    // ── Diagnostics ───────────────────────────────────────────────────────────────────────────────────
    //
    // Deliberately not tested here. Converting a published diagnostic into markers is the session's job
    // and has twenty-odd tests of its own, including the clamping; what this class adds is one forwarding
    // lambda. Driving it from here would mean pumping the Avalonia dispatcher, which only the thread that
    // initialised it may do — and a test that "passes" because the posted work never ran is worse than no
    // test, which is precisely what the negative case would have done. The end-to-end proof is §6.2: a
    // real foreign server, a real carried file, squiggles in the running IDE.

}

/// <summary>
/// The <c>file:</c> URI a document on disk is named by.
///
/// <para>
/// Its own fixture because the rules are the routing contract, not an implementation detail: the
/// extension decides which server sees the file, and the escaping decides whether that server's reply is
/// recognised as being about it.
/// </para>
/// </summary>
public class FileDocumentUriTests
{
    [Fact]
    public void TheExtensionSurvives()
    {
        var uri = LspDocumentUri.ForFile(Path.Combine(Path.GetTempPath(), "README.md"));

        DocumentLanguage.ExtensionOf(uri).Should().Be(".md");
    }

    [Fact]
    public void ASpaceInThePathIsEncodedAndStillMatchesTheLiteralForm()
    {
        // Percent-encoding is what Uri does to a space, and a server may hand back either spelling. The
        // comparison unescapes before matching, so both name the same document — which is the property
        // that stops a path with a space in it silently losing every diagnostic.
        var uri = LspDocumentUri.ForFile(Path.Combine(Path.GetTempPath(), "read me.md"));

        uri.Should().Contain("%20");
        LspDocumentUri.AreSame(uri, uri.Replace("%20", " ")).Should().BeTrue();
        DocumentLanguage.ExtensionOf(uri).Should().Be(".md");
    }

    [Fact]
    public void ItIsAWellFormedAbsoluteFileUri()
    {
        var uri = LspDocumentUri.ForFile(Path.Combine(Path.GetTempPath(), "notes.txt"));

        uri.Should().StartWith("file:///");
        Uri.TryCreate(uri, UriKind.Absolute, out var parsed).Should().BeTrue();
        parsed!.IsFile.Should().BeTrue();
    }

    [Fact]
    public void TheSamePathAlwaysProducesTheSameUri()
    {
        // Open, change and close must agree, and they only do because this is a function of the path.
        var path = Path.Combine(Path.GetTempPath(), "a", "..", "README.md");

        LspDocumentUri.ForFile(path).Should().Be(
            LspDocumentUri.ForFile(Path.Combine(Path.GetTempPath(), "README.md")),
            "a path is normalised before it becomes a URI, so two spellings of one file are one document");
    }
}
