using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Forms.ViewModels;
using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Printing;
using HexIDE.Tests.Projects;

namespace HexIDE.Tests.Printing;

public class PrintSnapshotTests
{
    private static ModuleDefinition AddModule(ProjectDefinition project, string name, string code)
    {
        var module = TestHelpers.CreateModule(project, name);
        project.Format ??= new StandInFormat { Prefix = "" };
        module.UpdateCode(code);
        project.AddModule(module);
        return module;
    }

    [AvaloniaFact]
    public void ProjectCapturesUnsavedEditorTextWithoutFlushing()
    {
        var module = AddModule(TestHelpers.CreateProject(), "M", "saved");
        var service = Substitute.For<IEditorService>();
        using var editor = new CodeEditorViewModel(Substitute.For<IWindowManager>(), service,
            Substitute.For<IProjectService>(), Substitute.For<IEventBus>(), Substitute.For<ILspClient>(),
            Substitute.For<ISettingsService>(), Substitute.For<IStatusBarService>(), Substitute.For<IBookmarkService>(),
            Substitute.For<IBreakpointService>(), Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
            Substitute.For<IRunScope>(), Substitute.For<ILocalizationService>()).Initialize(module);
        editor.ReplaceBody("unsaved\r\n' 日本語 😀");
        service.FindOpenCode(DocumentIdentity.For(module)).Returns(editor);

        var snapshot = new PrintSnapshotCapture(service).Project(module.Owner);
        editor.ReplaceBody("later");
        module.Name = "Renamed";

        var captured = snapshot.Modules.Should().ContainSingle().Subject;
        captured.Name.Should().Be("M");
        captured.Lines.Select(line => line.Text).Should().Equal("unsaved", "' 日本語 😀");
        module.Code.Should().Be("saved");
        editor.BufferBody.Should().Be("later");
    }

    [AvaloniaFact]
    public void ProjectKeepsModelOrderAndOmitsCarriedFilesAndFormLayout()
    {
        var project = TestHelpers.CreateProject();
        project.Format = new StandInFormat { Regions = StandInFormat.HeaderRegions };
        AddModule(project, "Zulu", "first");
        AddModule(project, "Alpha", "second");
        var form = new FormDefinition(project, StandInFormClass.Instance, "FormZ");
        form.UpdateCode("' form code");
        project.AddForm(form);
        project.AddRelatedDocument(new RelatedDocumentDefinition(project, "notes.txt", null));
        var outside = AddModule(TestHelpers.CreateProject(), "Outside", "other project");

        var snapshot = new PrintSnapshotCapture(Substitute.For<IEditorService>()).Project(project);

        snapshot.Modules.Select(module => module.Name).Should().Equal("FormZ", "Zulu", "Alpha");
        snapshot.Modules.SelectMany(module => module.Lines.Select(line => line.Text)).Should()
            .Equal("' form code", "first", "second");
        outside.Code.Should().Be("other project");
    }

    [AvaloniaFact]
    public void ClosedClassPrintsOnlyItsEditableCodeAtTheOriginalPosition()
    {
        var module = TestHelpers.CreateModule(kind: ModuleKind.ClassModule);
        module.Owner.Format = new StandInFormat { Regions = StandInFormat.HeaderRegions };
        module.UpdateCode("Option Explicit");
        var document = DocumentIdentity.For(module);
        var source = DocumentContent.TextOf(document, null);

        var snapshot = new PrintSnapshotCapture(Substitute.For<IEditorService>()).Module(document);

        source.PrefixLength.Should().BeGreaterThan(0);
        snapshot.Modules.Single().Lines.Should().ContainSingle().Which.Should().Be(
            new PrintSourceLine("Option Explicit", source.HeaderLineCount + 1, source.PrefixLength));
    }

    [AvaloniaTheory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void SelectionKeepsOriginalCoordinatesAcrossHiddenAttributes(string newline)
    {
        var text = """
            Sub Foo()
            Attribute Foo.VB_Description = "hidden"
                x = 123
            End Sub
            """.ReplaceLineEndings(newline);
        // #7369: from the start of the Attribute line to the start of the assignment, anchored at the end of Sub Foo().
        var region = new TextRegion(text.IndexOf("Attribute", StringComparison.Ordinal),
            text.IndexOf("    x", StringComparison.Ordinal), OpenEnded: false,
            Anchor: text.IndexOf("Foo()", StringComparison.Ordinal) + "Foo()".Length);
        var reader = new LiteralRegionReader([region]);
        var project = TestHelpers.CreateProject();
        project.Format = new StandInFormat
        {
            Prefix = "",
            Regions = new FormatRegions(reader, StandInFormat.HeaderRegions.Writer, StandInFormat.HeaderRegions.Rules)
        };
        var module = AddModule(project, "M", text);
        var start = text.IndexOf("Foo()", StringComparison.Ordinal);
        var stop = text.IndexOf("123", StringComparison.Ordinal) + 2;

        var snapshot = new PrintSnapshotCapture(Substitute.For<IEditorService>())
            .Selection(DocumentIdentity.For(module), new PrintSelection(start, stop - start));

        snapshot.Modules.Single().Lines.Should().Equal(new PrintSourceLine("Foo()", 1, start, "Sub "),
            new PrintSourceLine("    x = 12", 3, text.IndexOf("    x", StringComparison.Ordinal)));
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void MissingContextIsRefused(int scope)
    {
        var capture = new PrintSnapshotCapture(Substitute.For<IEditorService>());
        Action act = () => _ = scope switch
        {
            0 => capture.Module(null),
            1 => capture.Project(null),
            _ => capture.Selection(null, new PrintSelection(0, 1))
        };

        act.Should().Throw<PrintSnapshotException>().Which.Failure.Should().Be(PrintSnapshotFailure.MissingContext);
    }

    [AvaloniaTheory]
    [InlineData(0, 1, true, (int)PrintSnapshotFailure.RectangularSelection)]
    [InlineData(0, 0, false, (int)PrintSnapshotFailure.EmptySelection)]
    [InlineData(-1, 1, false, (int)PrintSnapshotFailure.InvalidSelection)]
    [InlineData(1, int.MaxValue, false, (int)PrintSnapshotFailure.InvalidSelection)]
    public void InvalidSelectionIsRefused(int start, int length, bool rectangular, int failure)
    {
        var module = AddModule(TestHelpers.CreateProject(), "M", "text");
        var capture = new PrintSnapshotCapture(Substitute.For<IEditorService>());

        Action act = () => capture.Selection(DocumentIdentity.For(module), new PrintSelection(start, length, rectangular));

        act.Should().Throw<PrintSnapshotException>().Which.Failure.Should().Be((PrintSnapshotFailure)failure);
    }

    // #7163, #7152: the snapshot split lines through AvaloniaEdit's TextDocument, which refuses any thread but the
    // dispatcher's, so a capture failed whenever the dispatcher belonged to another thread. Here it does: the test
    // runs on the dispatcher and the capture on a pool thread.
    [AvaloniaFact]
    public async Task CaptureRunsOffTheDispatchersThread()
    {
        var module = AddModule(TestHelpers.CreateProject(), "M", "one\r\ntwo\rthree\nfour");
        var capture = new PrintSnapshotCapture(Substitute.For<IEditorService>());
        var document = DocumentIdentity.For(module);

        var snapshot = await Task.Run(() => capture.Module(document));

        snapshot.Modules.Single().Lines.Select(line => line.Text).Should().Equal("one", "two", "three", "four");
    }

    private sealed class LiteralRegionReader(IReadOnlyList<TextRegion> regions) : IReadOnlyRegionReader
    {
        public IReadOnlyList<TextRegion> Regions(string text, int prefixLength) => regions;
    }
}
