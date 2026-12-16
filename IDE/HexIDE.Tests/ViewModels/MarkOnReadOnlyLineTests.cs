using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Tests.Projects;

namespace HexIDE.Tests.ViewModels;

/// <summary>
/// No new breakpoint or bookmark on a line in a read-only region (hexide-io/HexIDE#273 task 3.12).
/// F9, Debug ▸ Toggle Breakpoint, Ctrl+F2 and both gutters all toggle through the two methods tested here.
/// <c>MarkGutterOnReadOnlyLineTests</c> tests the gutters' wiring against a rendered editor.
/// <c>CodeWindowTextTests</c> tests which lines the VB6 format makes read-only (#7156).
/// </summary>
public class MarkOnReadOnlyLineTests : IDisposable
{
    private readonly List<CodeEditorViewModel> made = [];
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly IStatusBarService statusBar = Substitute.For<IStatusBarService>();
    private readonly BreakpointService breakpoints = new();
    private readonly BookmarkService bookmarks = new();
    private readonly StandInFormat format = new() { Regions = StandInFormat.HeaderRegions };
    private readonly ProjectDefinition project;

    public MarkOnReadOnlyLineTests()
    {
        project = new ProjectDefinition(VBProjectType.EXE, "P") { Format = format };
        localization.GetString("Str.CodeEditor.Msg.NoMarkOnReadOnlyText").Returns("no mark on line {0}");
    }

    public void Dispose()
    {
        foreach (var vm in made) vm.Dispose();
        GC.SuppressFinalize(this);
    }

    // Header: line 1. Code: Option Explicit on 2, the Sub on 4.
    private const string FormCode =
        "Option Explicit\r\n" +
        "\r\n" +
        "Private Sub Command1_Click()\r\n" +
        "    Command1.Enabled = False\r\n" +
        "End Sub\r\n";

    private const string TotalDeclaration = "Public Function Total() As Currency";
    private const string LockedLine = "    ' Read-only text";

    private const string ClassCode =
        "Option Explicit\r\n" +
        "\r\n" +
        TotalDeclaration + "\r\n" +
        LockedLine + "\r\n" +
        "    Total = 0\r\n" +
        "End Function\r\n";

    private sealed class HeaderAndFirstCodeLineReader : IReadOnlyRegionReader
    {
        public IReadOnlyList<TextRegion> Regions(string text, int prefixLength)
        {
            var end = text.IndexOf('\n', prefixLength);
            return [new TextRegion(0, end < 0 ? prefixLength : end + 1)];
        }
    }

    private sealed class HangingLineReader : IReadOnlyRegionReader
    {
        public IReadOnlyList<TextRegion> Regions(string text, int prefixLength)
        {
            var header = new TextRegion(0, prefixLength);
            var declaration = text.IndexOf(TotalDeclaration, StringComparison.Ordinal);
            var start = text.IndexOf(LockedLine, StringComparison.Ordinal);
            if (declaration < 0 || start < 0)
                return [header];
            var end = text.IndexOf('\n', start) + 1;
            return [header, new TextRegion(start, end, Anchor: declaration + TotalDeclaration.Length)];
        }
    }

    private CodeEditorViewModel NewEditor()
    {
        var eventBus = Substitute.For<IEventBus>();
        eventBus.Subscribe<CreateOrNavigateToSubEvent>(Arg.Any<Action<CreateOrNavigateToSubEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<ApplyAllUnsavedChangesEvent>(Arg.Any<Action<ApplyAllUnsavedChangesEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<FormUnloadedEvent>(Arg.Any<Action<FormUnloadedEvent>>()).Returns(Substitute.For<IDisposable>());
        var vm = new CodeEditorViewModel(
            Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), eventBus, Substitute.For<ILspClient>(),
            Substitute.For<ISettingsService>(), statusBar, bookmarks, breakpoints,
            Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
            Substitute.For<IRunScope>(), localization);
        made.Add(vm);
        return vm;
    }

    private CodeEditorViewModel OpenForm()
    {
        var form = StandInForms.CreateForm(project, "frmOrders");
        form.UpdateCode(FormCode);
        return NewEditor().Initialize(form);
    }

    private CodeEditorViewModel OpenClass()
    {
        var module = new ModuleDefinition(project, "Order", ModuleKind.ClassModule);
        module.UpdateCode(ClassCode);
        return NewEditor().Initialize(module);
    }

    private static int LineOf(CodeEditorViewModel vm, string text) =>
        vm.Document.GetLineByOffset(vm.Document.Text.IndexOf(text, StringComparison.Ordinal)).LineNumber;

    // ── Breakpoints ─────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void PressingF9OnAHeaderLineSetsNoBreakpointAndSaysWhy()
    {
        // The interpreter-debugger delta's scenario.
        var vm = OpenForm();

        vm.ToggleBreakpoint(1).Should().BeFalse();

        breakpoints.GetBreakpoints(vm.Identity).Should().BeEmpty();
        statusBar.Received(1).SetTemporaryMessage("no mark on line 1", Arg.Any<TimeSpan>());
    }

    [AvaloniaFact]
    public void AHeaderCanExtendPastThePrefixIntoTheFirstCodeLine()
    {
        // The header straddles the model's split: its last line is the first of the form's Code. A test made
        // against the prefix alone would let it through.
        format.Regions = StandInFormat.HeaderRegions with { Reader = new HeaderAndFirstCodeLineReader() };
        var vm = OpenForm();

        vm.ToggleBreakpoint(LineOf(vm, "Option Explicit")).Should().BeFalse();

        breakpoints.GetBreakpoints(vm.Identity).Should().BeEmpty();
    }

    [AvaloniaFact]
    public void ALineOfCodeTakesABreakpointAndGivesItBack()
    {
        var vm = OpenForm();
        var line = LineOf(vm, "Command1.Enabled");

        vm.ToggleBreakpoint(line).Should().BeTrue();
        breakpoints.GetBreakpoints(vm.Identity).Should().Equal(line);

        vm.ToggleBreakpoint(line).Should().BeTrue();
        breakpoints.GetBreakpoints(vm.Identity).Should().BeEmpty();
        statusBar.DidNotReceiveWithAnyArgs().SetTemporaryMessage(default!, default);
    }

    [AvaloniaFact]
    public void ADeclarationTakesABreakpointAndItsHangingLineDoesNot()
    {
        // The trap 3.11 left. Asking the edit question about this line refuses it, because its line break is the
        // one the read-only region hangs from.
        format.Regions = StandInFormat.HeaderRegions with { Reader = new HangingLineReader() };
        var vm = OpenClass();
        var declaration = LineOf(vm, "Public Function Total");

        vm.ToggleBreakpoint(declaration).Should().BeTrue();
        vm.ToggleBreakpoint(declaration + 1).Should().BeFalse("that line belongs to the hanging region");

        breakpoints.GetBreakpoints(vm.Identity).Should().Equal(declaration);
    }

    [AvaloniaFact]
    public void ABreakpointAlreadyOnAHeaderLineCanBeRemoved()
    {
        // A whole-text replacement or a reload can still leave one there
        // (debugger-vb6-divergences D24). Refusing to take it away would leave a mark nothing in the window can clear.
        var vm = OpenForm();
        breakpoints.SetDocument(vm.Identity, [1]);

        vm.ToggleBreakpoint(1).Should().BeTrue();

        breakpoints.GetBreakpoints(vm.Identity).Should().BeEmpty();
    }

    [AvaloniaFact]
    public void ABreakpointInAFormTheIdeCannotSaveFaithfully()
    {
        // The code-editor delta's scenario: being read-only as a whole is not a read-only region.
        var vm = OpenForm();
        vm.FormDefinition!.MarkUnfaithfulToSave(UnfaithfulSaveCause.NestedContainers, "a menu was flattened");
        vm.IsReadOnly.Should().BeTrue("the fixture must actually be held read-only");
        var line = LineOf(vm, "Command1.Enabled");

        vm.ToggleBreakpoint(line).Should().BeTrue();

        breakpoints.GetBreakpoints(vm.Identity).Should().Equal([line], "it is set");
    }

    // ── Bookmarks ───────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void TogglingABookmarkOnAHeaderLineSetsNone()
    {
        // The bookmarks delta's scenario.
        var vm = OpenForm();

        vm.ToggleBookmark(1).Should().BeFalse();

        bookmarks.GetBookmarks(vm.Identity).Should().BeEmpty();
        statusBar.Received(1).SetTemporaryMessage("no mark on line 1", Arg.Any<TimeSpan>());
    }

    [AvaloniaFact]
    public void ABookmarkIsTakenOneBasedAndStoredZeroBased()
    {
        var vm = OpenForm();
        var line = LineOf(vm, "Command1.Enabled");

        vm.ToggleBookmark(line).Should().BeTrue();

        bookmarks.GetBookmarks(vm.Identity).Should().Equal(line - 1);
    }

    [AvaloniaFact]
    public void ABookmarkAlreadyOnAHeaderLineCanBeRemoved()
    {
        var vm = OpenForm();
        bookmarks.SetBookmarks(vm.Identity, [0]);

        vm.ToggleBookmark(1).Should().BeTrue();

        bookmarks.GetBookmarks(vm.Identity).Should().BeEmpty();
    }

    // ── Numbering ───────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void TheWindowNumbersItsBufferAsTheModelNumbersTheFile()
    {
        // One numbering whichever side answers: the automation tools ask the open window, the sidecar the model.
        var vm = OpenForm();

        vm.CodeWindowText.Text.Should().Be(DocumentContent.TextOf(vm.Identity, null).Text);
        vm.CodeWindowText.HeaderLineCount.Should().Be(DocumentContent.TextOf(vm.Identity, null).HeaderLineCount).And.Be(1);
    }
}
