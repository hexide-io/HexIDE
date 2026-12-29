using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;
using HexIDE.Automation;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Language;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A member's attribute run follows the line it describes, through the code window's own keys, its clipboard and
/// automation (hexide-io/HexIDE#273 tasks 4.5 and 4.5a): a line break at the end of a described line goes after the
/// run, and a deletion of that line takes the run with it, each as one undo step.
/// </summary>
/// <remarks>
/// Against a rendered editor, because the keys are taken by three different handlers, measured headlessly before
/// this was built: Delete, Ctrl+X and Ctrl+V by the code window's commands before the text area sees them, Enter by
/// its tunnel handler, and Backspace, Ctrl+D and Shift+Enter by AvaloniaEdit's own bindings after it. The rules
/// themselves are asked of the view model in the unit tests of the same name.
/// </remarks>
public class MemberRunFollowsItsLineTests : IDisposable
{
    private readonly List<Window> windows = [];
    private readonly IWindowManager windowManager = Substitute.For<IWindowManager>();
    private readonly List<CodeEditorViewModel> made = [];

    public void Dispose()
    {
        foreach (var w in windows) w.Close();
        foreach (var vm in made) vm.Dispose();
        GC.SuppressFinalize(this);
    }

    // A procedure with VB6's two-line run and a body, and one after it with none.
    private const string Procedure =
        "Option Explicit\r\n" +
        "\r\n" +
        "Public Sub Go()\r\n" +
        "Attribute Go.VB_Description = \"Goes\"\r\n" +
        "Attribute Go.VB_UserMemId = 0\r\n" +
        "    Debug.Print 1\r\n" +
        "End Sub\r\n" +
        "\r\n" +
        "Public Sub Halt()\r\n" +
        "End Sub\r\n";

    private const string RunText =
        "Attribute Go.VB_Description = \"Goes\"\r\n" +
        "Attribute Go.VB_UserMemId = 0\r\n";

    // A described procedure with nothing between its run and its End Sub.
    private const string Empty =
        "Option Explicit\r\n" +
        "\r\n" +
        "Public Sub Go()\r\n" +
        "Attribute Go.VB_Description = \"Goes\"\r\n" +
        "End Sub\r\n";

    [AvaloniaTheory]
    [InlineData("enter")]
    [InlineData("shift")]
    [InlineData("paste")]
    [InlineData("type")]
    public async Task ALineBreakBeforeATrailingCommentKeepsTheRunWithItsDeclaration(string writer)
    {
        var vm = Open(Procedure.Replace("Public Sub Go()", "Public Sub Go() ' does X"));
        var editor = Show(vm);
        var before = vm.Document.Text;
        PutCaret(editor, before.IndexOf("' does X", StringComparison.Ordinal));
        var inserted = writer is "paste" or "type" ? "A\r\nB" : "\r\n";
        if (writer == "paste")
        {
            await SetClipboard(editor, "A\nB");
            PressCommand(editor, HexIDE.ApplicationCommands.PasteCommand);
            await UntilChanged(vm, before);
        }
        else if (writer == "type")
            UiAutomationDriver.TypeText(editor, "A\nB").Success.Should().BeTrue();
        else
            Press(editor, Key.Enter, writer == "shift" ? KeyModifiers.Shift : KeyModifiers.None);

        var head = inserted.StartsWith("A", StringComparison.Ordinal) ? "A" : "";
        var tail = head.Length > 0 ? "B" : "";
        vm.Document.Text.Should().Be(before.Replace("' does X", head)
            .Replace("VB_UserMemId = 0\r\n", "VB_UserMemId = 0\r\n" + tail + "' does X\r\n"));
        editor.CaretOffset.Should().Be(vm.Document.Text.IndexOf("' does X", StringComparison.Ordinal));
        vm.HangingRegionsNow.Should().ContainSingle(r => r.Name == "Go");
        RunFold(editor, "Public Sub Go()")!.IsFolded.Should().BeTrue();
        editor.Undo();
        Dispatcher.UIThread.RunJobs();
        vm.Document.Text.Should().Be(before);
    }

    [AvaloniaTheory]
    [InlineData("    public sub Go() ' does X", "X", "Go", "    ")]
    [InlineData("Public Sub Go(Optional s As String = \"it's\") ' does X", "' does X", "Go", "")]
    [InlineData("Public Count As Long ' how many", "' how many", "Count", "")]
    [InlineData("Public Sub Go( _\r\n    ByVal x As Long) ' does X", "' does X", "Go", "    ")]
    public void EnterSplitsACommentTailWithoutRecasingOrClosing(string declaration, string tail, string member, string indent)
    {
        var attribute = member == "Count" ? "VB_VarDescription" : "VB_Description";
        var vm = Open($"Option Explicit\r\n{declaration}\r\nAttribute {member}.{attribute} = \"Goes\"\r\n");
        var editor = Show(vm);
        var before = vm.Document.Text;
        PutCaret(editor, before.IndexOf(tail, StringComparison.Ordinal));

        Press(editor, Key.Enter);

        vm.Document.Text.Should().Be(before.Replace(tail, "")
            .Replace("\"Goes\"\r\n", "\"Goes\"\r\n" + indent + tail + "\r\n"));
        editor.CaretOffset.Should().Be(vm.Document.Text.IndexOf(tail, StringComparison.Ordinal));
        vm.HangingRegionsNow.Should().ContainSingle(r => r.Name == member);
    }

    [AvaloniaFact]
    public async Task InsertFileBeforeATrailingCommentLeavesTheFoldAndCaretBeforeTheMovedTail()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"hexide-insert-{Guid.NewGuid():N}.txt");
        await System.IO.File.WriteAllTextAsync(path, "A\nB", TestContext.Current.CancellationToken);
        try
        {
            windowManager.OpenFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerOpenOptions>())
                .Returns(Task.FromResult<IReadOnlyList<string>?>([path]));
            var vm = Open(Procedure.Replace("Public Sub Go()", "Public Sub Go() ' does X"));
            var editor = Show(vm);

            await vm.InsertFileAsync(vm.Document.Text.IndexOf("' does X", StringComparison.Ordinal), 0);
            Dispatcher.UIThread.RunJobs();

            vm.Document.Text.Should().Contain("Public Sub Go() A\r\nAttribute")
                .And.Contain("VB_UserMemId = 0\r\nB' does X\r\n");
            editor.CaretOffset.Should().Be(vm.Document.Text.IndexOf("' does X", StringComparison.Ordinal));
            RunFold(editor, "Public Sub Go()")!.IsFolded.Should().BeTrue();
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [AvaloniaFact]
    public void AnAddInsLineBreakBeforeATrailingCommentLeavesTheEditorUntouched()
    {
        var vm = Open(Procedure.Replace("Public Sub Go()", "Public Sub Go() ' does X"));
        var editor = Show(vm);
        var before = vm.Document.Text;

        vm.ApplyEdits([new TextChange(before.IndexOf("' does X", StringComparison.Ordinal), 0, "\n")])
            .Should().NotBeNull();

        vm.Document.Text.Should().Be(before);
        RunFold(editor, "Public Sub Go()")!.IsFolded.Should().BeTrue();
    }

    private CodeEditorViewModel Open(string code, int tabWidth = 4, ModuleKind kind = ModuleKind.StandardModule)
    {
        var eventBus = Substitute.For<IEventBus>();
        eventBus.Subscribe<CreateOrNavigateToSubEvent>(Arg.Any<Action<CreateOrNavigateToSubEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<ApplyAllUnsavedChangesEvent>(Arg.Any<Action<ApplyAllUnsavedChangesEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<FormUnloadedEvent>(Arg.Any<Action<FormUnloadedEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<DocumentSavedEvent>(Arg.Any<Action<DocumentSavedEvent>>()).Returns(Substitute.For<IDisposable>());
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(tabWidth);
        var lsp = Substitute.For<ILspClient>();
        lsp.IsRunning.Returns(false);
        lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<DocumentSymbol>());

        var vm = new CodeEditorViewModel(
            windowManager, Substitute.For<IEditorService>(), Substitute.For<IProjectService>(),
            eventBus, lsp, settings, Substitute.For<IStatusBarService>(), new BookmarkService(), new BreakpointService(),
            Substitute.For<IDebugController>(), new RunScope(), new LocalizationService());
        made.Add(vm);
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var module = new ModuleDefinition(project, "Module1", kind);
        module.UpdateCode(code);
        return vm.Initialize(module);
    }

    [AvaloniaTheory]
    [InlineData("Option Explicit\r\n", "Option Explicit", "\r\n")]
    [InlineData("Option Explicit\n", "Option Explicit", "\n")]
    [InlineData("Option Explicit", "Option Explicit", "\r\n")]
    [InlineData("    Debug.Print 1\r\n", "    Debug.", "\r\n    ")]
    [InlineData("    x = _\r\n", "    x = _", "\r\n    ")]
    [InlineData("Public Sub Test()\r\n", "Public Sub Test()", "\r\n    \r\nEnd Sub")]
    public void Enter_uses_the_document_newline(string text, string beforeCaret, string inserted)
    {
        var vm = Open(text);
        var editor = Show(vm);
        // Include a header-free, single-line buffer to exercise the CRLF fallback.
        editor.Document.Text = text;
        editor.CaretOffset = beforeCaret.Length;
        Press(editor, Key.Enter);
        editor.Document.Text.Should().Be(text.Insert(beforeCaret.Length, inserted));
        editor.CaretOffset.Should().Be(beforeCaret.Length + (inserted.Contains("End Sub", StringComparison.Ordinal)
            ? "\r\n    ".Length : inserted.Length));
    }

    [AvaloniaTheory]
    [InlineData("\r\n", "\n")]
    [InlineData("\n", "\r\n")]
    public void Automation_typing_uses_the_document_newline(string newline, string incomingNewline)
    {
        var vm = Open("Option Explicit" + newline);
        var editor = Show(vm);
        editor.Document.Text = editor.Document.Text.ReplaceLineEndings(newline);
        editor.CaretOffset = editor.Document.TextLength;
        var before = editor.Document.Text;
        UiAutomationDriver.TypeText(editor, "' first" + incomingNewline + "' second" + incomingNewline)
            .Success.Should().BeTrue();
        editor.Document.Text.Should().Be(before + "' first" + newline + "' second" + newline);
        editor.CaretOffset.Should().Be(editor.Document.TextLength);
    }

    [AvaloniaTheory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void Enter_over_the_whole_buffer_keeps_its_line_ending(string newline)
    {
        var vm = Open("Option Explicit" + newline);
        var editor = Show(vm);
        editor.Document.Text = "Option Explicit" + newline;
        editor.SelectAll();
        Press(editor, Key.Enter);
        editor.Document.Text.Should().Be(newline);
        editor.CaretOffset.Should().Be(newline.Length);
    }

    // #8291: clearing a module left the caret in front of its protected header, where nothing typed went in.
    [AvaloniaTheory]
    [InlineData("delete")]
    [InlineData("backspace")]
    [InlineData("cut")]
    public async Task After_select_all_and_a_deletion_typing_goes_in_below_the_header(string how)
    {
        var vm = Open("Option Explicit\r\n\r\nPublic Sub Go()\r\nEnd Sub\r\n");
        var editor = Show(vm);
        var before = vm.Document.Text;
        var header = "Attribute VB_Name = \"Module1\"\r\n";
        before.Should().StartWith(header, "the premise: the code sits below a protected header");
        editor.SelectAll();

        Delete(editor, how);
        vm.Document.Text.Should().Be(header);
        editor.CaretOffset.Should().Be(header.Length);
        if (how == "cut")
            (await Clipboard(editor)).Should().Be(before[header.Length..].ReplaceLineEndings(), "the clipboard gets this machine's line endings");
        TypeText(editor, "x");
        vm.Document.Text.Should().Be(header + "x");

        editor.Undo();
        editor.Undo();
        Dispatcher.UIThread.RunJobs();
        vm.Document.Text.Should().Be(before);
        TypeText(editor, "y");
        vm.Document.Text.Should().Contain("y", "typing after the Undo goes in too");
    }

    // The same in the middle of the code: the selection starts in one member's run and ends in the code below it.
    [AvaloniaTheory]
    [InlineData("delete")]
    [InlineData("backspace")]
    [InlineData("cut")]
    public void A_deletion_that_starts_in_a_members_run_leaves_the_caret_after_it(string how)
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        const string body = "    Debug.Print 1\r\n";
        var end = before.IndexOf(body, StringComparison.Ordinal) + body.Length;
        editor.TextArea.Selection = AvaloniaEdit.Editing.Selection.Create(editor.TextArea,
            before.IndexOf("Go.VB_Description", StringComparison.Ordinal), end);

        Delete(editor, how);
        TypeText(editor, "x");

        vm.Document.Text.Should().Be(before.Replace(body, "x"));
    }

    // Nothing that can be deleted is selected, so nothing goes: neither the header nor the character after it.
    [AvaloniaTheory]
    [InlineData("delete")]
    [InlineData("backspace")]
    [InlineData("cut")]
    public void A_deletion_of_the_header_alone_changes_nothing(string how)
    {
        var vm = Open("Option Explicit\r\n");
        var editor = Show(vm);
        var before = vm.Document.Text;
        editor.Select(0, before.IndexOf("Option Explicit", StringComparison.Ordinal));

        Delete(editor, how);

        vm.Document.Text.Should().Be(before);
    }

    private static void Delete(TextEditor editor, string how)
    {
        if (how == "delete")
            PressCommand(editor, HexIDE.ApplicationCommands.DeleteCommand);
        else if (how == "cut")
            PressCommand(editor, HexIDE.ApplicationCommands.CutCommand);
        else
            Press(editor, Key.Back);
    }

    private TextEditor Show(CodeEditorViewModel vm)
    {
        var window = new Window { Width = 1200, Height = 800 };
        windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var view = new CodeEditorView { DataContext = vm };
        window.Content = view;
        Dispatcher.UIThread.RunJobs();
        var editor = view.FindControl<TextEditor>("TextEditor")!;
        editor.TextArea.Focus();
        Dispatcher.UIThread.RunJobs();
        return editor;
    }

    /// <summary>A key as the input system delivers it: raised on the focused text area, which tunnels from the window.</summary>
    private static void Press(TextEditor editor, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        editor.TextArea.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// The key the IDE binds to <paramref name="command"/> on this platform: Ctrl+X on Windows and Linux, Cmd+X on
    /// macOS, where Ctrl+X cuts nothing (CI's macOS run, #273).
    /// </summary>
    private static void PressCommand(TextEditor editor, Avalonia.Labs.Input.RoutedCommand command)
    {
        var gesture = command.Gestures[0];
        Press(editor, gesture.Key, gesture.KeyModifiers);
    }

    private static void TypeText(TextEditor editor, string text)
    {
        editor.TextArea.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text });
        Dispatcher.UIThread.RunJobs();
    }

    private static DocumentLine LineWith(TextEditor editor, string text)
    {
        var at = editor.Document.Text.IndexOf(text, StringComparison.Ordinal);
        at.Should().BeGreaterThanOrEqualTo(0, $"the premise: the text has {text}");
        return editor.Document.GetLineByOffset(at);
    }

    private static FoldingManager Folding(TextEditor editor) =>
        (FoldingManager)editor.TextArea.TextView.GetService(typeof(FoldingManager))!;

    private static FoldingSection? RunFold(TextEditor editor, string declaration) =>
        Folding(editor).GetFoldingsAt(LineWith(editor, declaration).EndOffset).SingleOrDefault();

    private static void PutCaret(TextEditor editor, int offset)
    {
        editor.TextArea.Caret.Offset = offset;
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task<string?> Clipboard(TextEditor editor)
    {
        var text = await TopLevel.GetTopLevel(editor)!.Clipboard!.TryGetTextAsync();
        Dispatcher.UIThread.RunJobs();
        return text;
    }

    private static async Task SetClipboard(TextEditor editor, string text)
    {
        await TopLevel.GetTopLevel(editor)!.Clipboard!.SetTextAsync(text);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Lets an asynchronous paste land: the clipboard is read after the key that asked has been handled.</summary>
    private static async Task UntilChanged(CodeEditorViewModel vm, string before)
    {
        for (var i = 0; i < 50 && vm.Document.Text == before; i++)
        {
            await Task.Delay(10, CancellationToken.None);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static HangingRegion RunOf(CodeEditorViewModel vm, string member) =>
        vm.HangingRegionsNow.Single(r => r.Name == member);

    /// <summary>Every attribute run of the buffer as the VB6 reader judges it, the orphans the code window never sees included.</summary>
    private static IReadOnlyList<MemberRun> VerdictsOf(CodeEditorViewModel vm) =>
        ReadOnlyRegions.MemberRuns(vm.Document.Text, vm.BufferPrefixLength);

    private static MemberRun VerdictOf(CodeEditorViewModel vm, string member) =>
        VerdictsOf(vm).Single(r => r.Member?.Name == member);

    // ── The delta's scenario, and task 4.7's deletion case ──────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData(2)]
    [InlineData(8)]
    public void AutoCloserUsesTheEditorsTabWidth(int tabWidth)
    {
        var vm = Open("    If True Then", tabWidth);
        var editor = Show(vm);
        var before = vm.Document.Text;
        PutCaret(editor, vm.Document.TextLength);

        Press(editor, Key.Enter);

        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(
            before.ReplaceLineEndings("\n") + "\n" + new string(' ', 4 + tabWidth) + "\n    End If");
        editor.TextArea.Caret.Column.Should().Be(5 + tabWidth);
    }

    [AvaloniaTheory]
    [InlineData("Sub Foo()", "End Sub")]
    [InlineData("Function Foo() As Long", "End Function")]
    [InlineData("Property Get Foo() As Long", "End Property")]
    [InlineData("If True Then", "End If")]
    [InlineData("Select Case x", "End Select")]
    [InlineData("For i = 1 To 2", "Next i")]
    [InlineData("Do", "Loop While x")]
    [InlineData("Do Until x", "Loop Until x")]
    [InlineData("While x", "Wend")]
    [InlineData("With x", "End With")]
    [InlineData("Type Foo", "End Type")]
    [InlineData("Enum Foo", "End Enum")]
    [InlineData("#If True Then", "#End If")]
    [InlineData("If True Then", "End If ' comment")]
    public void EnterDoesNotDuplicateAnExistingCloser(string opener, string closer)
    {
        var vm = Open(opener + "\n    ' body comment\n    x = 1\n" + closer);
        var editor = Show(vm);
        var line = LineWith(editor, opener);
        var before = vm.Document.Text;
        PutCaret(editor, line.EndOffset);

        Press(editor, Key.Enter);

        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(
            before.Insert(line.EndOffset, "\n").ReplaceLineEndings("\n"));
        editor.Undo();
        vm.Document.Text.Should().Be(before);
    }

    [AvaloniaTheory]
    [InlineData("If True Then\nEnd If\nEnd If", false)]
    [InlineData("If True Then\nEnd If", true)]
    [InlineData("End Sub\nSub Other()\nEnd If\nEnd Sub", true)]
    [InlineData("End IfSomething", true)]
    [InlineData("' body _\nEnd If", false)]
    [InlineData("' End If\nDebug.Print \"End If\"", true)]
    [InlineData("If True _\n Then\nEnd If\nEnd If", false)]
    public void EnterMatchesNestingAndStopsAtTheProcedureBoundary(string tail, bool insertsCloser)
    {
        var vm = Open("Sub Foo()\nIf True Then\n" + tail);
        var editor = Show(vm);
        var line = LineWith(editor, "If True Then");
        PutCaret(editor, line.EndOffset);
        var before = vm.Document.Text;

        Press(editor, Key.Enter);

        var inserted = insertsCloser ? "\n    \nEnd If" : "\n";
        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(
            before.Insert(line.EndOffset, inserted).ReplaceLineEndings("\n"));
    }

    [AvaloniaFact]
    public void EnterDoesNotDuplicateAModuleConditionalAroundAProcedure()
    {
        var vm = Open("#If True Then\nSub Foo()\nEnd Sub\n#End If");
        var editor = Show(vm);
        var offset = LineWith(editor, "#If True Then").EndOffset;
        var before = vm.Document.Text;
        PutCaret(editor, offset);

        Press(editor, Key.Enter);

        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(
            before.Insert(offset, "\n").ReplaceLineEndings("\n"));
    }

    [AvaloniaFact]
    public void DeletingADescribedProcedure()
    {
        // The code-editor delta's scenario: WHEN the developer selects a procedure including its declaration line and
        // deletes it, THEN its attribute lines go with it, and none is left behind.
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var from = LineWith(editor, "Public Sub Go()").Offset;
        var end = before.IndexOf("End Sub\r\n", StringComparison.Ordinal) + "End Sub\r\n".Length;
        editor.Select(from, end - from);

        Press(editor, Key.Delete);

        vm.Document.Text.Should().Be(before.Remove(from, end - from));
        vm.Document.Text.Should().NotContain("Attribute Go.", "none of its attribute lines is left behind");
        VerdictsOf(vm).Should().BeEmpty("no attribute line is left, orphaned or not");
        vm.HangingRegionsNow.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void DeletingADescribedProceduresDeclarationLineAloneTakesItsAttributeLinesWithIt()
    {
        // Task 4.7's deletion case: the declaration line alone, by Ctrl+D. Before 4.5a the library deleted the line and
        // the provider carved the run out of the deletion, so the run was left under the line above, an orphan.
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var declaration = LineWith(editor, "Public Sub Go()");
        PutCaret(editor, declaration.Offset + 3);

        Press(editor, Key.D, KeyModifiers.Control);

        vm.Document.Text.Should().Be(before.Replace("Public Sub Go()\r\n" + RunText, string.Empty));
        VerdictsOf(vm).Should().BeEmpty("no attribute line is left behind, orphaned or not");
        vm.HangingRegionsNow.Should().BeEmpty();

        editor.Undo();
        Dispatcher.UIThread.RunJobs();
        vm.Document.Text.Should().Be(before, "one undo step brings both back, where VB6 brings back the line alone (C5)");
        VerdictOf(vm, "Go").Kind.Should().Be(MemberRunKind.Procedure);
        RunFold(editor, "Public Sub Go()")!.IsFolded.Should().BeTrue("the run comes back as it was left");
    }

    // ── Deleting the described line (4.5a) ──────────────────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData(Key.Back)]
    [InlineData(Key.Delete)]
    public void DeletingADescribedDeclarationsTextLeavesItsRowAndTakesItsRun(Key key)
    {
        // The line's text without its line break: what is left is the row, empty, as with no run there.
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var declaration = LineWith(editor, "Public Sub Go()");
        editor.Select(declaration.Offset, declaration.Length);

        Press(editor, key);

        vm.Document.Text.Should().Be(before.Replace("Public Sub Go()\r\n" + RunText, "\r\n"));
        editor.Undo();
        Dispatcher.UIThread.RunJobs();
        vm.Document.Text.Should().Be(before);
    }

    [AvaloniaFact]
    public void DeletingADescribedVariablesLineTakesItsRun()
    {
        var vm = Open(
            "Option Explicit\r\n" +
            "Public Count As Long\r\n" +
            "Attribute Count.VB_VarDescription = \"How many\"\r\n" +
            "Public Total As Long\r\n");
        var editor = Show(vm);
        PutCaret(editor, LineWith(editor, "Public Count").Offset);

        Press(editor, Key.D, KeyModifiers.Control);

        vm.Document.Text.Should().EndWith("Option Explicit\r\nPublic Total As Long\r\n");
    }

    [AvaloniaFact]
    public void CtrlDOnALineNoRunHangsFromIsTheLibrarysOwn()
    {
        // The control: nothing to widen, so the window leaves the key to AvaloniaEdit, which deletes the line.
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        PutCaret(editor, LineWith(editor, "    Debug.Print 1").Offset);

        Press(editor, Key.D, KeyModifiers.Control);

        vm.Document.Text.Should().Be(before.Replace("    Debug.Print 1\r\n", string.Empty));
    }

    [AvaloniaFact]
    public async Task CuttingADescribedDeclarationsLinePutsItsRunOnTheClipboardToo()
    {
        // With nothing selected a cut takes the caret's line, and that line takes its run. VB6 put only the visible
        // text on the clipboard, so a pasted procedure arrived undescribed (C6); here it arrives described.
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var lineStart = LineWith(editor, "Public Sub Go()").Offset;
        PutCaret(editor, lineStart + 2);

        PressCommand(editor, HexIDE.ApplicationCommands.CutCommand);

        var cut = "Public Sub Go()\r\n" + RunText;
        vm.Document.Text.Should().Be(before.Replace(cut, string.Empty));
        var clipped = await Clipboard(editor);
        clipped.Should().NotBeNull();
        clipped!.ReplaceLineEndings().Should().Be(cut.ReplaceLineEndings(),
            "the clipboard is written in the platform's newline, as AvaloniaEdit writes every copy");

        PutCaret(editor, lineStart);
        PressCommand(editor, HexIDE.ApplicationCommands.PasteCommand);
        await UntilChanged(vm, before.Replace(cut, string.Empty));

        vm.Document.Text.Should().Be(before, "pasted back, the run is under its declaration again");
        VerdictOf(vm, "Go").Kind.Should().Be(MemberRunKind.Procedure);
    }

    [AvaloniaFact]
    public async Task CuttingADescribedEventAndPastingAtAnotherEventsAnchorKeepsBothRuns()
    {
        const string opened = "Public Event Opened()\r\nAttribute Opened.VB_Description = \"Opens\"\r\n";
        const string closed = "Public Event Closed()\r\nAttribute Closed.VB_Description = \"Closes\"\r\n";
        var vm = Open("Option Explicit\r\n" + opened + closed);
        var editor = Show(vm);
        PutCaret(editor, LineWith(editor, "Public Event Opened()").Offset + 2);

        PressCommand(editor, HexIDE.ApplicationCommands.CutCommand);
        var afterCut = vm.Document.Text;
        PutCaret(editor, LineWith(editor, "Public Event Closed()").EndOffset);
        PressCommand(editor, HexIDE.ApplicationCommands.PasteCommand);
        await UntilChanged(vm, afterCut);

        vm.Document.Text.Should().EndWith("Option Explicit\r\n" + closed + opened);
        VerdictsOf(vm).Select(r => r.Member?.Name).Should().Equal("Closed", "Opened");
        // The last pasted line is still the developer's until the caret leaves it (#3819).
        PutCaret(editor, LineWith(editor, "Public Event Closed()").Offset);
        vm.HangingRegionsNow.Select(r => r.Name).Should().Equal("Closed", "Opened");
        editor.Undo();
        vm.Document.Text.Should().Be(afterCut);
    }

    [AvaloniaFact]
    public async Task CuttingASelectedDescribedDeclarationTakesItsRunToo()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var declaration = LineWith(editor, "Public Sub Go()");
        editor.Select(declaration.Offset, declaration.Length);

        PressCommand(editor, HexIDE.ApplicationCommands.CutCommand);

        vm.Document.Text.Should().Be(before.Replace("Public Sub Go()\r\n" + RunText, "\r\n"));
        (await Clipboard(editor))!.ReplaceLineEndings().Should().Be(
            ("Public Sub Go()\r\n" + RunText.TrimEnd('\r', '\n')).ReplaceLineEndings());
    }

    [AvaloniaFact]
    public void RetypingOverASelectedDeclarationKeepsTheRunForWhatTheNewLineDeclares()
    {
        // A replacement, not a deletion: the run stays and describes whatever the new line declares, which is what VB6
        // does with it (IDE probe C8).
        var vm = Open(Procedure);
        var editor = Show(vm);
        var declaration = LineWith(editor, "Public Sub Go()");
        editor.Select(declaration.Offset, declaration.Length);

        TypeText(editor, "Public Sub Leave()");

        vm.Document.Text.Should().Contain("Public Sub Leave()\r\n" + RunText);
        VerdictOf(vm, "Leave").Kind.Should().Be(MemberRunKind.Procedure);
    }

    [AvaloniaFact]
    public void PressKeyJudgesADeletionAsThePersonsKeyDoes()
    {
        // press_key used to refuse Ctrl+D on a described declaration, because the line's break is where the run's
        // region starts. A person's key now deletes both, so press_key does; what the key could not do it still refuses.
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var declaration = LineWith(editor, "Public Sub Go()");

        var run = RunOf(vm, "Go");
        editor.Select(declaration.Offset + 7, run.Region.Start + 5 - declaration.Offset - 7);
        var start = declaration.Offset + 7;
        var length = declaration.EndOffset - start;
        var partial = UiAutomationDriver.PressKey(editor, "Back", null);
        partial.Success.Should().BeTrue(partial.Error);
        vm.Document.Text.Should().Be(before.Remove(start, length),
            "the provider carves out the run and deletes the editable part (#1055)");
        editor.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(before, "one undo restores the partial deletion");

        editor.TextArea.ClearSelection();
        PutCaret(editor, vm.Document.Text.IndexOf("Public Sub Go()", StringComparison.Ordinal) + 3);
        var gesture = AvaloniaEditCommands.DeleteLine.Gesture!;
        var pressed = UiAutomationDriver.PressKey(editor, gesture.Key.ToString(), gesture.KeyModifiers.ToString());

        pressed.Success.Should().BeTrue(pressed.Error);
        vm.Document.Text.Should().Be(before.Replace("Public Sub Go()\r\n" + RunText, string.Empty));
    }

    [AvaloniaFact]
    public void PressKeyCtrlDJudgesTheLinesTheSelectionTouches()
    {
        // From part-way along the declaration into the run: what Ctrl+D deletes is both lines, which takes the run
        // whole, and not the selection, which would carve it.
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var declaration = LineWith(editor, "Public Sub Go()");
        var run = RunOf(vm, "Go");
        editor.Select(declaration.Offset + 7, run.Region.Start + 5 - declaration.Offset - 7);

        var pressed = UiAutomationDriver.PressKey(editor, "D", "Ctrl");

        pressed.Success.Should().BeTrue(pressed.Error);
        vm.Document.Text.Should().Be(before.Replace("Public Sub Go()\r\n" + RunText, string.Empty));
    }

    [AvaloniaFact]
    public void ALineBreakTypedOverASelectedDeclarationIsAReplacementAndLeavesTheRunAnOrphan()
    {
        // Only the keys that delete widen the selection. Shift+Enter over the declaration's text replaces it with a line
        // break, which goes after the run; the run is not taken, and is left under the emptied line, which declares
        // nothing, as an orphan kept as it was.
        var vm = Open(Procedure);
        var editor = Show(vm);
        var declaration = LineWith(editor, "Public Sub Go()");
        editor.Select(declaration.Offset, declaration.Length);

        Press(editor, Key.Enter, KeyModifiers.Shift);

        vm.Document.Text.Should().Contain("Option Explicit\r\n\r\n\r\n" + RunText + "\r\n    Debug.Print 1");
        VerdictsOf(vm).Should().ContainSingle().Which.Kind.Should().Be(MemberRunKind.Orphan);
        vm.HangingRegionsNow.Should().BeEmpty("the code window never sees an orphan");
    }

    // ── Enter and type_text over a selection write over it, as typing does (#1040) ─────────────────────────────

    private const string Foo = "Option Explicit\r\n\r\nPrivate Sub Foo()\r\n    Debug.Print 1, 2\r\nEnd Sub\r\n";

    // Selects ", 2", with the caret at the end of the line or before the comma, as Shift+End or Shift+Left leaves it.
    private static void SelectTwo(TextEditor editor, bool caretAtEnd)
    {
        var line = LineWith(editor, "    Debug.Print 1, 2");
        var (from, to) = (line.EndOffset - 3, line.EndOffset);
        editor.TextArea.Caret.Offset = caretAtEnd ? to : from;
        editor.TextArea.Selection = AvaloniaEdit.Editing.Selection.Create(editor.TextArea, caretAtEnd ? from : to, caretAtEnd ? to : from);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void EnterOverASelectionReplacesItAsOneChange(bool caretAtEnd)
    {
        // It used to put the line break at the caret, one end of the selection, and leave the selection's text: under
        // the line with the caret at its end, or split off onto a line of its own with the caret before it.
        var vm = Open(Foo);
        var editor = Show(vm);
        var before = vm.Document.Text;
        SelectTwo(editor, caretAtEnd);

        Press(editor, Key.Enter);

        // Compared as lines: a plain Enter writes "\n" whatever the file's line breaks, with or without a selection (#530).
        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(before.Replace("1, 2\r\n", "1\r\n    \r\n").ReplaceLineEndings("\n"));
        editor.TextArea.Caret.Offset.Should().Be(LineWith(editor, "End Sub").Offset - 2, "on the new line, indented");
        editor.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(before, "one change, which one undo takes back");
    }

    [AvaloniaFact]
    public void EnterOverASelectedDescribedDeclarationIsTheReplacementShiftEnterMakes()
    {
        var shifted = Open(Procedure);
        var shiftedEditor = Show(shifted);
        var declaration = LineWith(shiftedEditor, "Public Sub Go()");
        shiftedEditor.Select(declaration.Offset, declaration.Length);
        Press(shiftedEditor, Key.Enter, KeyModifiers.Shift);

        var vm = Open(Procedure);
        var editor = Show(vm);
        declaration = LineWith(editor, "Public Sub Go()");
        editor.Select(declaration.Offset, declaration.Length);
        Press(editor, Key.Enter);

        vm.Document.Text.ReplaceLineEndings("\n").Should().Be(shifted.Document.Text.ReplaceLineEndings("\n"),
            "typing over a selection does not take the run, as a delete does");
    }

    [AvaloniaFact]
    public void EnterOverASelectionReachingARunWritesNothing()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var declaration = LineWith(editor, "Public Sub Go()");
        editor.Select(declaration.Offset, LineWith(editor, "Attribute Go.VB_UserMemId").Offset + 5 - declaration.Offset);

        Press(editor, Key.Enter);

        // Refused whole, where a typed key writes over what the read-only sections let it: #1055 is that alignment.
        vm.Document.Text.Should().Be(before, "the run is the IDE's to change, and Enter writes over the whole selection or nothing");
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void TypeTextOverASelectionReplacesItAndSaysHowMuch(bool caretAtEnd)
    {
        var vm = Open(Foo);
        var editor = Show(vm);
        var before = vm.Document.Text;
        SelectTwo(editor, caretAtEnd);

        var outcome = UiAutomationDriver.TypeText(editor, ", 3");

        outcome.Success.Should().BeTrue(outcome.Error);
        outcome.Detail.Should().Be("typed 3 char(s) into TextEditor, replacing the 3 selected char(s)");
        vm.Document.Text.Should().Be(before.Replace("1, 2", "1, 3"));
        editor.TextArea.Selection.IsEmpty.Should().BeTrue();
        editor.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(before, "one change, which one undo takes back");
    }

    [AvaloniaFact]
    public void TypeTextOverASelectionReachingARunReplacesOnlyTheEditablePart()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var declaration = LineWith(editor, "Public Sub Go()");
        editor.Select(declaration.Offset, LineWith(editor, "Attribute Go.VB_UserMemId").Offset + 5 - declaration.Offset);

        var start = declaration.Offset;
        var length = declaration.Length;
        var outcome = UiAutomationDriver.TypeText(editor, "x");

        outcome.Success.Should().BeTrue(outcome.Error);
        outcome.Detail.Should().Contain("the Attribute lines describing Go");
        vm.Document.Text.Should().Be(before.Remove(start, length).Insert(start, "x"));
        editor.SelectionLength.Should().Be(0);
        editor.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(before, "one undo restores the replacement");
    }

    [AvaloniaFact]
    public void TypeTextPastARunNamesTheFormatsRegion()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        editor.CaretOffset = LineWith(editor, "Public Sub Go()").EndOffset;

        var outcome = UiAutomationDriver.TypeText(editor, " \r\nx");

        outcome.Success.Should().BeTrue(outcome.Error);
        outcome.Detail.Should().Contain("The edit ended on the line above the Attribute lines describing Go");
    }

    [AvaloniaTheory]
    [InlineData("Cut")]
    [InlineData("DeleteLine")]
    [InlineData("Indent")]
    [InlineData("Outdent")]
    [InlineData("Delete")]
    public void ARefusedCommandInsideAnAttributeLineGivesNoBackspaceAdvice(string command)
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var line = LineWith(editor, "Attribute Go.VB_UserMemId");
        RunFold(editor, "Public Sub Go()")!.IsFolded = false;
        editor.Select(line.Offset + 4, line.Length - 4);
        var gesture = command switch
        {
            "Cut" => HexIDE.ApplicationCommands.CutCommand.Gestures.First(),
            "DeleteLine" => AvaloniaEditCommands.DeleteLine.Gesture!,
            "Indent" => new KeyGesture(Key.Tab),
            "Outdent" => new KeyGesture(Key.Tab, KeyModifiers.Shift),
            _ => new KeyGesture(Key.Delete),
        };

        var outcome = UiAutomationDriver.PressKey(editor, gesture.Key.ToString(),
            gesture.KeyModifiers == KeyModifiers.None ? null : gesture.KeyModifiers.ToString());

        outcome.Success.Should().BeFalse();
        vm.Document.Text.Should().Be(before);
        outcome.Error.Should().NotContain("text before the caret")
            .And.NotContain("line above that read-only text");
        if (command != "Delete")
            outcome.Error.Should().Contain("This text is read-only: only the IDE changes it.")
                .And.NotContain("Select less");
    }

    [AvaloniaFact]
    public void BackspaceAfterARunOffersTheAnchoredLineHint()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        var runEnd = LineWith(editor, "Attribute Go.VB_UserMemId");
        PutCaret(editor, runEnd.Offset + runEnd.TotalLength);

        var outcome = UiAutomationDriver.PressKey(editor, "Back", null);

        outcome.Success.Should().BeFalse();
        outcome.Error.Should().Contain("the Attribute lines describing Go")
            .And.Contain("Deleting the whole of the line above that read-only text");
    }

    [AvaloniaFact]
    public void TypeTextPastARunLeavesNoSelectionForTheNextWriteToGoOver()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        var declaration = LineWith(editor, "Public Sub Go()");
        editor.Select(declaration.EndOffset - 2, 2);

        var typed = UiAutomationDriver.TypeText(editor, "(a)\n    Dim z");
        typed.Success.Should().BeTrue(typed.Error);
        editor.TextArea.Selection.IsEmpty.Should().BeTrue("the replaced text's selection does not carry over onto its replacement");
        var next = UiAutomationDriver.TypeText(editor, "Q");

        next.Detail.Should().NotContain("replacing");
        vm.Document.Text.Should().Contain("Public Sub Go(a)\r\n" + RunText + "    Dim zQ\r\n");
    }

    // A box from a column of "Option Explicit" to the end of "Public Sub Go()": from column 8, "Explicit", nothing, "Sub Go()".
    private static void SelectBox(TextEditor editor, int column = 8)
    {
        var (top, bottom) = (LineWith(editor, "Option Explicit"), LineWith(editor, "Public Sub Go()"));
        editor.TextArea.Caret.Offset = bottom.EndOffset;
        editor.TextArea.Selection = new AvaloniaEdit.Editing.RectangleSelection(editor.TextArea,
            new TextViewPosition(top.LineNumber, column), new TextViewPosition(bottom.LineNumber, bottom.Length + 1));
    }

    [AvaloniaFact]
    public void TypeTextOverABoxSelectionWritesOverTheBoxAndNothingOutsideIt()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);

        SelectBox(editor);
        var typed = UiAutomationDriver.TypeText(editor, "x");

        typed.Success.Should().BeTrue(typed.Error);
        typed.Detail.Should().Contain("box selection");
        // Matched, not spelled out: a box is a span of the view's x, so which characters it covers on each line depends on
        // the font, which is not monospaced on every headless host.
        vm.Document.Text.Should().MatchRegex(
            @"\r\nOption [^\r\n]*x[^\r\n]*\r\n[^\r\n]*\r\nPublic [^\r\n]*x\r\n" + System.Text.RegularExpressions.Regex.Escape(RunText),
            "only the box is written over, so the declaration keeps what is left of it, and its run");
        vm.Document.Text.Should().NotContain("Go()", "the box reaches the end of the declaration's line");
    }

    /// <summary>
    /// Ends the test process if what it guards is still running after <paramref name="seconds"/>. A hang on the UI thread
    /// cannot be timed out by the test framework, and every test after it would queue behind it for as long as CI lets
    /// the run go on (#1251).
    /// </summary>
    private static Timer Watchdog(string what, int seconds = 30) =>
        new(_ => Environment.FailFast($"{what} was still running after {seconds} s: the UI thread hung (#1251)."),
            null, TimeSpan.FromSeconds(seconds), Timeout.InfiniteTimeSpan);

    // AvaloniaEdit's box replacement loops for ever in the text view's height tree when the run is folded under the box's
    // last line, so a person's key hung the IDE. Measured on this box (#1251): one character hangs it, while "()" and
    // "zz" do not, so each case writes "x", and with the window's guard removed each hangs.
    private static void ShouldHaveWrittenXOverTheBoxAndKeptTheFold(CodeEditorViewModel vm, TextEditor editor)
    {
        vm.Document.Text.Should().MatchRegex(
            @"\r\nOption Explicx\r\n[^\r\n]*\r\nPublic [^\r\n]*x\r\n" + System.Text.RegularExpressions.Regex.Escape(RunText),
            "the box is written over, and the run stays under its declaration");
        RunFold(editor, "Public ")!.IsFolded.Should().BeTrue("the fold is closed again once written");
    }

    [AvaloniaFact]
    public void TypingOverABoxSelectionEndingOnAFoldedDeclarationWritesAndKeepsTheFold()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        RunFold(editor, "Public Sub Go()")!.IsFolded.Should().BeTrue("the premise: a run is folded as it opens");

        SelectBox(editor, column: 14);
        using (Watchdog("Typing over the box"))
            TypeText(editor, "x");

        ShouldHaveWrittenXOverTheBoxAndKeptTheFold(vm, editor);
    }

    [AvaloniaFact]
    public async Task PastingOverABoxSelectionEndingOnAFoldedDeclarationWritesAndKeepsTheFold()
    {
        // Ctrl+V took the library's paste, which replaced the box with the fold closed (#1251).
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        RunFold(editor, "Public Sub Go()")!.IsFolded.Should().BeTrue("the premise: a run is folded as it opens");
        await SetClipboard(editor, "x");

        SelectBox(editor, column: 14);
        using (Watchdog("A paste over the box"))
        {
            PressCommand(editor, HexIDE.ApplicationCommands.PasteCommand);
            await UntilChanged(vm, before);
        }

        ShouldHaveWrittenXOverTheBoxAndKeptTheFold(vm, editor);
        editor.Undo();
        Dispatcher.UIThread.RunJobs();
        vm.Document.Text.Should().Be(before, "one change, which one undo takes back");
    }

    // Lines down and columns right, from the end of a described member's name. Which of them looped was not every one (#8598).
    public static TheoryData<int, int> Boxes
    {
        get
        {
            var data = new TheoryData<int, int>();
            foreach (var down in new[] { -2, 1, 2, 3, 4 })
                foreach (var right in new[] { 0, 2, 4 })
                    data.Add(down, right);
            data.Add(0, 2);
            return data;
        }
    }

    // As a person makes one, by the commands of the box keys: Alt+Shift and the arrows, or Ctrl+Shift on a Mac.
    private static void PressBox(TextEditor editor, int down, int right)
    {
        void Do(AvaloniaEdit.RoutedCommand command)
        {
            command.Execute(null, editor.TextArea);
            Dispatcher.UIThread.RunJobs();
        }

        for (var i = 0; i < Math.Abs(down); i++)
            Do(down > 0 ? AvaloniaEdit.Editing.RectangleSelection.BoxSelectDownByLine : AvaloniaEdit.Editing.RectangleSelection.BoxSelectUpByLine);
        for (var i = 0; i < right; i++) Do(AvaloniaEdit.Editing.RectangleSelection.BoxSelectRightByCharacter);
        var box = editor.TextArea.Selection.Should().BeOfType<AvaloniaEdit.Editing.RectangleSelection>("the premise").Subject;
        var lines = box.Segments.Count();
        lines.Should().Be(Math.Abs(down) + 1, "the premise: an open completion list would have taken the arrow keys");
    }

    private static void Undo(TextEditor editor)
    {
        Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<CodeEditorView>(editor)!.Undo.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void AfterGo(TextEditor editor) =>
        PutCaret(editor, editor.Document.Text.IndexOf("Public Sub Go", StringComparison.Ordinal) + "Public Sub Go".Length);

    [AvaloniaTheory]
    [MemberData(nameof(Boxes))]
    public void UndoUnderABoxOverAClosedFoldTakesTheTypingBack(int down, int right)
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        AfterGo(editor);
        TypeText(editor, "x");
        RunFold(editor, "Public Sub Go")!.IsFolded.Should().BeTrue("the premise");
        PressBox(editor, down, right);

        using (Watchdog("Undo under the box"))
        {
            Undo(editor);
            vm.Document.Text.Should().Be(before);
            RunFold(editor, "Public Sub Go")!.IsFolded.Should().BeTrue();
            // The window works on.
            AfterGo(editor);
            TypeText(editor, "y");
        }
        vm.Document.Text.Should().Be(before.Replace("Public Sub Go", "Public Sub Goy"));
    }

    [AvaloniaTheory]
    [MemberData(nameof(Boxes))]
    public void AChangeInTheOtherHalfUnderABoxOverAClosedFoldIsMade(int down, int right)
    {
        foreach (var undo in new[] { true, false })
        {
            var vm = Open(Procedure);
            var view = Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<CodeEditorView>(Show(vm))!;
            view.ToggleSplit();
            Dispatcher.UIThread.RunJobs();
            var halves = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<TextEditor>().ToArray();
            halves.Should().HaveCount(2, "the premise");
            var before = vm.Document.Text;
            halves[0].TextArea.Focus();
            AfterGo(halves[0]);
            TypeText(halves[0], "x");
            halves[1].TextArea.Focus();
            AfterGo(halves[1]);
            Press(halves[1], Key.Right);
            PressBox(halves[1], down, right);
            halves[0].TextArea.Focus();

            using (Watchdog(undo ? "Undo in the other half" : "Typing in the other half"))
            {
                if (undo) Undo(halves[0]);
                else TypeText(halves[0], "y");
            }

            vm.Document.Text.Should().Be(undo ? before : before.Replace("Public Sub Go", "Public Sub Goxy"));
        }
    }

    // A header HexIDE writes, as after a rename, and a file read again from disk.
    [AvaloniaTheory]
    [MemberData(nameof(Boxes))]
    public void AChangeFromOutsideUnderABoxOverAClosedFoldIsMade(int down, int right)
    {
        foreach (var reload in new[] { true, false })
        {
            var vm = Open(Procedure);
            var editor = Show(vm);
            AfterGo(editor);
            PressBox(editor, down, right);
            var changed = reload
                ? vm.Document.Text.Replace("Debug.Print 1", "Debug.Print 2").Replace("Option Explicit", "Option Explicit\r\n\r\nPublic n")
                : vm.Document.Text.Replace("VB_Name = \"Module1\"", "VB_Name = \"Renamed\"");
            changed.Should().NotBe(vm.Document.Text, "the premise");

            using (Watchdog("A change from outside"))
            {
                if (reload) vm.Document.Text = changed;
                else vm.Document.Replace(vm.Document.Text.IndexOf("Module1", StringComparison.Ordinal), "Module1".Length, "Renamed");
                Dispatcher.UIThread.RunJobs();
            }

            vm.Document.Text.Should().Be(changed);
        }
    }

    // The fold opens or closes while the box is there, by its margin box or by Toggle Outlining, and then the text changes.
    [AvaloniaTheory]
    [InlineData(0, true, true)]
    [InlineData(0, true, false)]
    [InlineData(0, false, true)]
    [InlineData(0, false, false)]
    [InlineData(2, true, true)]
    [InlineData(2, true, false)]
    [InlineData(2, false, true)]
    [InlineData(2, false, false)]
    [InlineData(4, true, true)]
    [InlineData(4, true, false)]
    [InlineData(4, false, true)]
    [InlineData(4, false, false)]
    public void ABoxWhoseFoldOpensOrClosesUnderItTakesTheNextChange(int down, bool closes, bool byCommand)
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        var view = Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<CodeEditorView>(editor)!;
        var before = vm.Document.Text;
        AfterGo(editor);
        TypeText(editor, "x");
        RunFold(editor, "Public Sub Go")!.IsFolded = !closes;
        Dispatcher.UIThread.RunJobs();
        PressBox(editor, down, 2);

        using (Watchdog("A fold toggled under the box"))
        {
            if (byCommand) view.ToggleFold();
            else RunFold(editor, "Public Sub Go")!.IsFolded = closes;
            Dispatcher.UIThread.RunJobs();
            Undo(editor);
        }

        vm.Document.Text.Should().Be(before);
    }

    // An indent writes a line at a time. The box has to outlast it, or the next Tab goes in at the caret.
    [AvaloniaTheory]
    [InlineData(1, 3)]
    [InlineData(1, 0)]
    [InlineData(2, 3)]
    [InlineData(2, 0)]
    [InlineData(4, 3)]
    [InlineData(-2, 3)]
    public void TabAgainAndShiftTabKeepTheBoxOverAClosedFold(int down, int right)
    {
        (string Text, int Lines, string Boxed) After(bool described, params KeyModifiers[] tabs)
        {
            var vm = Open(described ? Procedure : Procedure.Replace(RunText, ""));
            var editor = Show(vm);
            PutCaret(editor, LineWith(editor, "Public Sub Go").Offset + 2);
            PressBox(editor, down, right);
            using (Watchdog("Tab over the box"))
                foreach (var modifiers in tabs) Press(editor, Key.Tab, modifiers);
            var box = editor.TextArea.Selection.Should().BeOfType<AvaloniaEdit.Editing.RectangleSelection>("the box stays").Subject;
            var (lines, boxed) = (box.Segments.Count(), box.GetText());
            // And what's typed next goes over the box, not into the folded lines.
            using (Watchdog("Typing after Tab"))
                if (right > 0) TypeText(editor, "z");
            if (described)
            {
                vm.Document.Text.Should().Contain(RunText);
                RunFold(editor, "Sub Go")?.IsFolded.Should().BeTrue();
            }
            return (vm.Document.Text.Replace(RunText, ""), lines, boxed);
        }

        foreach (var tabs in new KeyModifiers[][]
                 {
                     [KeyModifiers.None], [KeyModifiers.None, KeyModifiers.None], [KeyModifiers.None, KeyModifiers.None, KeyModifiers.Shift],
                 })
            After(described: true, tabs).Should().Be(After(described: false, tabs), "as with no folded lines in between");
    }

    private const string Variables = "Public First As Long\r\nPublic Second As Long\r\nPublic Third As Long\r\n";

    private const string DescribedVariables =
        "Public First As Long\r\nAttribute First.VB_VarDescription = \"One\"\r\n"
        + "Public Second As Long\r\nAttribute Second.VB_VarDescription = \"Two\"\r\nPublic Third As Long\r\n";

    // Only the first key went to the lines that show. The box left behind had the folded lines in it, and once a letter has broken
    // the declaration, nothing folds or protects them any more (#8632). Each is held against the same keys with no such lines there.
    [AvaloniaTheory]
    [InlineData("a", "b")]
    [InlineData("P", "r", "i", "v", "a", "t", "e")]
    [InlineData("Back", "Back", "Back")]
    [InlineData("Delete", "Delete", "Delete")]
    [InlineData("a", "b", "Back", "Back", "c")]
    [InlineData("Ctrl+Back", "a", "b", "Ctrl+Back")]
    [InlineData("a", "Tab", "b")]
    [InlineData("a", "undo", "b", "c")]
    [InlineData("a", "paste", "b")]
    [InlineData("a", "paste 2", "b")]
    [InlineData("paste 9")]
    [InlineData("cut", "a", "b")]
    [InlineData("a", "b", "Enter")]
    public async Task EveryKeyOverABoxLeavesTheAttributeLinesAlone(params string[] keys)
    {
        async Task<string> After(string code, string first, int column, int down, int right)
        {
            var vm = Open(code);
            var editor = Show(vm);
            PutCaret(editor, LineWith(editor, first).Offset + column);
            PressBox(editor, down, right);
            foreach (var key in keys)
                using (Watchdog($"{key} of {string.Join(' ', keys)}, {down} down, {right} right, from column {column}"))
                {
                    if (key == "undo") Undo(editor);
                    else if (key == "cut" || key.StartsWith("paste", StringComparison.Ordinal))
                    {
                        await SetClipboard(editor, key.Length < 6 ? "zz" : string.Join("\r\n", Enumerable.Range(1, key[^1] - '0').Select(i => "z" + i)));
                        PressCommand(editor, key == "cut" ? HexIDE.ApplicationCommands.CutCommand : HexIDE.ApplicationCommands.PasteCommand);
                        for (var i = 0; i < 5; i++) { await Task.Delay(1); Dispatcher.UIThread.RunJobs(); }
                    }
                    else if (key.Length == 1) TypeText(editor, key);
                    else if (key == "Ctrl+Back") Press(editor, Key.Back, OperatingSystem.IsMacOS() ? KeyModifiers.Alt : KeyModifiers.Control);
                    else Press(editor, Enum.Parse<Key>(key));
                    Dispatcher.UIThread.RunJobs();
                }
            return vm.Document.Text;
        }

        var wrong = new List<string>();
        // 19 lists of keys over 42 boxes passed on 2026-12-27. That takes four minutes, so these stand for them.
        foreach (var (with, without, first, column, down, right) in new[]
                 {
                     (Procedure, Procedure.Replace(RunText, ""), "Public Sub Go", 2, 2, 3),
                     (Procedure, Procedure.Replace(RunText, ""), "Public Sub Go", 11, 6, keys[0] == "cut" ? 2 : 0),
                     (DescribedVariables, Variables, "Public First", 0, 2, 6),
                 })
        {
            var described = await After(with, first, column, down, right);
            var here = $"{down} down, {right} right, from column {column} of {first}: ";
            if (!described.Split("\r\n").Where(IsAttribute).SequenceEqual(with.Split("\r\n").Where(IsAttribute)))
                wrong.Add(here + described.Replace("\r\n", " / "));
            var rest = string.Join("\r\n", described.Split("\r\n").Where(line => !IsAttribute(line)));
            var plain = await After(without, first, column, down, right);
            if (rest != plain) wrong.Add(here + rest.Replace("\r\n", " / ") + "  INSTEAD OF  " + plain.Replace("\r\n", " / "));
        }
        string.Join("\n", wrong).Should().BeEmpty();
    }

    private static bool IsAttribute(string line) => line.Contains("VB_", StringComparison.Ordinal) && !line.Contains("VB_Name", StringComparison.Ordinal);

    // Opened by hand, the lines show and are in the box. They're protected for the first letter, and were written to by the second.
    [AvaloniaFact]
    public void AttributeLinesThatShowUnderABoxOverCodeAreLeftAloneToo()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        RunFold(editor, "Public Sub Go")!.IsFolded = false;
        Dispatcher.UIThread.RunJobs();
        PutCaret(editor, LineWith(editor, "Public Sub Go").Offset + 2);
        PressBox(editor, down: 3, right: 3);

        using (Watchdog("Typing over the box"))
            foreach (var letter in "abc") TypeText(editor, letter.ToString());

        vm.Document.Text.Should().Contain(RunText);
        LineWith(editor, "abc").LineNumber.Should().Be(LineWith(editor, "Attribute Go.VB_Description").LineNumber - 1);
    }

    // A box drawn over them anew, once their declaration is broken: nothing protects them then from the first key on.
    [AvaloniaTheory]
    [InlineData("Back")]
    [InlineData("Delete")]
    [InlineData("a")]
    [InlineData("cut")]
    [InlineData("paste")]
    public async Task OrphanedAttributeLinesUnderABoxOverCodeAreLeftAlone(string key)
    {
        var vm = Open("Dim First\r\n" + RunText + "Dim Second\r\n");
        var editor = Show(vm);
        vm.Document.Replace(LineWith(editor, "Dim First").Offset, 3, "Pri");
        Dispatcher.UIThread.RunJobs();
        PutCaret(editor, LineWith(editor, "Pri First").Offset);
        PressBox(editor, down: 3, right: 3);

        await SetClipboard(editor, "zz");
        using (Watchdog($"{key} over the box"))
        {
            if (key == "a") TypeText(editor, key);
            else if (key == "cut") PressCommand(editor, HexIDE.ApplicationCommands.CutCommand);
            else if (key == "paste") PressCommand(editor, HexIDE.ApplicationCommands.PasteCommand);
            else Press(editor, Enum.Parse<Key>(key));
            for (var i = 0; i < 5; i++) { await Task.Delay(1); Dispatcher.UIThread.RunJobs(); }
        }

        var written = key == "paste" ? "zz" : key == "a" ? "a" : "";
        vm.Document.Text.Should().EndWith($"{written} First\r\n{RunText}{written} Second\r\n");
    }

    // The editor puts the lines that are left over into the box's last line, and that one isn't written to.
    [AvaloniaTheory]
    [InlineData(6, "one\r\ntwo\r\nthree Sub Go")]
    [InlineData(0, "one\r\ntwo\r\nthreePublic Sub Go")]
    public async Task APasteOfMoreLinesThanABoxThatEndsOnAnAttributeLineLosesNone(int width, string expected)
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        RunFold(editor, "Public Sub Go")!.IsFolded = false;
        Dispatcher.UIThread.RunJobs();
        PutCaret(editor, LineWith(editor, "Public Sub Go").Offset);
        PressBox(editor, down: 1, right: width);

        await SetClipboard(editor, "one\r\ntwo\r\nthree");
        using (Watchdog("The paste over the box"))
        {
            PressCommand(editor, HexIDE.ApplicationCommands.PasteCommand);
            for (var i = 0; i < 5; i++) { await Task.Delay(1); Dispatcher.UIThread.RunJobs(); }
        }

        vm.Document.Text.Should().Contain(expected).And.Contain(RunText);
        Undo(editor);
        vm.Document.Text.Should().Contain("Public Sub Go").And.NotContain("one", "it was one paste");
    }

    [AvaloniaFact]
    public void TypeTextOverABoxAndAgainWritesOnTheSameLines()
    {
        var vm = Open(DescribedVariables);
        var editor = Show(vm);
        PutCaret(editor, LineWith(editor, "Public First").Offset);
        PressBox(editor, down: 2, right: 6);

        using (Watchdog("type_text over the box"))
            foreach (var text in new[] { "Pri", "vate" })
                UiAutomationDriver.TypeText(editor, text).Detail.Should().Contain("over a box selection, on each of its lines");

        vm.Document.Text.Should().EndWith(DescribedVariables.Replace("Public", "Private"));
        foreach (var name in new[] { "Private First", "Private Second" })
            RunFold(editor, name)!.IsFolded.Should().BeTrue($"{name}'s line is folded again, as after typing at the caret");
    }

    // Lines the person had opened show again, once there is a declaration again. The others don't, nor one they've shut since.
    [AvaloniaTheory]
    [InlineData("Public", "Private", true)]
    [InlineData("Public", "Private", false)]
    [InlineData("Long", "Byte", true)]
    public void AttributeLinesOpenedByHandAreOpenAfterABoxIsTypedOver(string word, string by, bool open)
    {
        var vm = Open(DescribedVariables);
        var editor = Show(vm);
        RunFold(editor, "Public First")!.IsFolded = false;
        vm.Document.Insert(LineWith(editor, "Public Third").EndOffset, " ");
        RunFold(editor, "Public First")!.IsFolded = !open;
        Dispatcher.UIThread.RunJobs();
        var line = LineWith(editor, "Public First");
        PutCaret(editor, line.Offset + vm.Document.GetText(line).IndexOf(word, StringComparison.Ordinal));
        PressBox(editor, down: open ? 3 : 2, right: word.Length);

        using (Watchdog("Typing over the box"))
            foreach (var letter in by) TypeText(editor, letter.ToString());

        RunFold(editor, "First As")!.IsFolded.Should().Be(!open);
        RunFold(editor, "Second As")!.IsFolded.Should().BeTrue("nobody opened that one");
    }

    // The lines left over would come between the last declaration and its attribute line. They go past it, as from the caret (#1039).
    [AvaloniaFact]
    public async Task ThePastedLinesABoxHasNoRoomForGoPastTheLastDeclarationsAttributeLines()
    {
        var vm = Open(DescribedVariables);
        var editor = Show(vm);
        PutCaret(editor, LineWith(editor, "Public Second").EndOffset);
        PressBox(editor, down: -1, right: 0);

        await SetClipboard(editor, "1\r\n2\r\nx\r\ny");
        using (Watchdog("The paste over the box"))
        {
            PressCommand(editor, HexIDE.ApplicationCommands.PasteCommand);
            for (var i = 0; i < 5; i++) { await Task.Delay(1); Dispatcher.UIThread.RunJobs(); }
        }

        vm.Document.Text.Should().Contain("Attribute Second.VB_VarDescription = ^Two^\r\nx\r\ny\r\nPublic Third As Long\r\n".Replace('^', '"'));
        vm.Document.Text.Should().Contain("2\r\nAttribute Second.");
        Undo(editor);
        vm.Document.Text.Should().EndWith(DescribedVariables, "it was one paste");
    }

    // They're left alone for the box's sake only. At the caret an orphaned one can be written to straight afterwards.
    [AvaloniaFact]
    public void AfterABoxIsTypedOverAnOrphanedAttributeLineCanBeWrittenToAtTheCaret()
    {
        var vm = Open("Option Explicit\r\n\r\n" + RunText);
        var editor = Show(vm);
        PutCaret(editor, LineWith(editor, "Option Explicit").Offset);
        PressBox(editor, down: 1, right: 0);
        using (Watchdog("Typing over the box"))
            TypeText(editor, "x");
        vm.Document.Text.Should().Contain("xOption Explicit").And.Contain(RunText);

        editor.TextArea.ClearSelection();
        PutCaret(editor, LineWith(editor, "Attribute Go.VB_Description").Offset);
        TypeText(editor, "y");

        vm.Document.Text.Should().Contain("yAttribute Go.VB_Description");
    }

    // What a write leaves of a box on one line is the caret: a comment pasted there is indented as at any other caret.
    [AvaloniaFact]
    public void AfterABoxOnOneLineIsTypedOverAPasteGoesInAsAtTheCaret()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        PutCaret(editor, LineWith(editor, "Debug.Print 1").Offset + 4);
        PressBox(editor, down: 0, right: "Debug".Length);

        using (Watchdog("Typing over the box"))
            TypeText(editor, "x");
        Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<CodeEditorView>(editor)!.InsertAsComment("one\r\ntwo");

        vm.Document.Text.Should().Contain("    x'one\r\n    'two\r\n    .Print 1\r\n");
    }

    [AvaloniaFact]
    public async Task AfterABoxOnOneLineIsTypedOverAPasteOfSeveralLinesGoesPastTheAttributeLines()
    {
        var vm = Open(DescribedVariables);
        var editor = Show(vm);
        PutCaret(editor, LineWith(editor, "Public First").EndOffset - "Long".Length);
        PressBox(editor, down: 0, right: "Long".Length);
        await SetClipboard(editor, "yte\r\nx");

        using (Watchdog("Typing and pasting over the box"))
        {
            TypeText(editor, "B");
            PressCommand(editor, HexIDE.ApplicationCommands.PasteCommand);
            for (var i = 0; i < 5; i++) { await Task.Delay(1); Dispatcher.UIThread.RunJobs(); }
        }

        vm.Document.Text.Should().Contain("Public First As Byte\r\nAttribute First.VB_VarDescription = ^One^\r\nx\r\nPublic Second".Replace('^', '"'));
    }

    // Left behind without a declaration, such lines are a person's to tidy up, with a box as well.
    [AvaloniaFact]
    public void ABoxOverNothingButOrphanedAttributeLinesWritesToThem()
    {
        var vm = Open("Option Explicit\r\n\r\n" + RunText);
        var editor = Show(vm);
        PutCaret(editor, LineWith(editor, "Attribute Go.VB_Description").Offset);
        PressBox(editor, down: 1, right: 3);

        using (Watchdog("Typing over the box"))
            foreach (var letter in "xy") TypeText(editor, letter.ToString());

        vm.Document.Text.Should().NotContain("Attribute Go");
        vm.Document.Text.Split("\r\n").Count(line => line.StartsWith("xy", StringComparison.Ordinal)).Should().Be(2);
    }

    // Edits HexIDE makes itself: a formatting pass writes several at once, and an event's procedure goes in at the end.
    [AvaloniaTheory]
    [MemberData(nameof(Boxes))]
    public void HexIDEsOwnEditsUnderABoxOverAClosedFoldArriveWhole(int down, int right)
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        AfterGo(editor);
        PressBox(editor, down, right);
        TextEdit At(string text, string replacement)
        {
            var line = LineWith(editor, text);
            var column = editor.Document.GetText(line.Offset, line.Length).IndexOf(text, StringComparison.Ordinal);
            return new TextEdit(new HexIDE.Lsp.Messages.Range(new Position(line.LineNumber - 1, column),
                new Position(line.LineNumber - 1, column + text.Length)), replacement);
        }
        var expected = vm.Document.Text.Replace("Option Explicit", "Option  Explicit").Replace("    Debug.Print 1", "  Debug.Print 1")
            .Replace("Public Sub Halt()", "Public Sub Halt( )");

        using (Watchdog("HexIDE's own edits"))
        {
            vm.ApplyFormatting([At("Option Explicit", "Option  Explicit"), At("    Debug.Print 1", "  Debug.Print 1"), At("Public Sub Halt()", "Public Sub Halt( )")]);
            Dispatcher.UIThread.RunJobs();
            vm.Document.Text.Should().Be(expected);
            AfterGo(editor);
            PressBox(editor, down, right);
            vm.Document.Insert(vm.Document.TextLength, "\r\nPrivate Sub Made()\r\nEnd Sub\r\n");
            Dispatcher.UIThread.RunJobs();
        }

        vm.Document.Text.Should().Be(expected + "\r\nPrivate Sub Made()\r\nEnd Sub\r\n");
        editor.TextArea.Selection.IsEmpty.Should().BeTrue("the box goes, and the caret stays");
    }

    // The box reaches down to the next member's folded lines, or near them. Its own writing moves the text below it.
    [AvaloniaTheory]
    [InlineData("type")]
    [InlineData("Delete")]
    [InlineData("Back")]
    [InlineData("Tab")]
    [InlineData("undo")]
    [InlineData("elsewhere")]
    public void ABoxNearAnotherClosedFoldIsSafeToo(string how)
    {
        const string stay = "Attribute Stay.VB_Description = \"Stays\"\r\nAttribute Stay.VB_HelpID = 1\r\n";
        foreach (var gap in new[] { "", "\r\n", "\r\n\r\n" })
            foreach (var down in new[] { 0, 1, 2, 3, 4, 5 })
                foreach (var (column, right) in new[] { (3, 1), (14, 1), (15, 3), (40, 1) })
                {
                    var vm = Open("Public Sub Go()\r\n" + RunText + "    Debug.Print 1, 2, 3\r\nEnd Sub\r\n" + gap
                        + "Public Function Stay() As Long ' and a remark\r\n" + stay + "    Stay = 1\r\nEnd Function\r\n");
                    var editor = Show(vm);
                    var line = LineWith(editor, "Public Sub Go");
                    if (how == "undo") vm.Document.Insert(vm.Document.TextLength, "' end\r\n");
                    PutCaret(editor, line.Offset + Math.Min(column - 1, line.Length));
                    PressBox(editor, down, right);
                    var count = vm.Document.LineCount;
                    using (Watchdog($"{how}, {down} down, {right} right, from column {column}"))
                    {
                        if (how == "type") TypeText(editor, "k");
                        else if (how == "undo") { Undo(editor); count--; }
                        else if (how == "elsewhere") { vm.Document.Insert(vm.Document.TextLength, "' end\r\n"); count++; }
                        else Press(editor, Enum.Parse<Key>(how));
                        Dispatcher.UIThread.RunJobs();
                    }
                    vm.Document.LineCount.Should().Be(count);
                    vm.Document.Text.Should().Contain(RunText).And.Contain(stay);
                    // A letter over a declaration can leave it none, and its lines then aren't folded.
                    foreach (var name in new[] { "Public Sub Go()", "Public Function Stay()" })
                        if (vm.Document.Text.Contains("\n" + name, StringComparison.Ordinal))
                            RunFold(editor, name)!.IsFolded.Should().BeTrue($"{name}'s lines are folded again");
                }
    }

    // Scrolled out of view, the lines under the box have no visual lines, and a rename froze there (#8598).
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHeaderWrittenUnderABoxScrolledOutOfViewIsMade(bool split)
    {
        var vm = Open(Procedure + string.Concat(Enumerable.Range(1, 200).Select(i => $"' line {i}\r\n")));
        var editor = Show(vm);
        if (split)
        {
            Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<CodeEditorView>(editor)!.ToggleSplit();
            Dispatcher.UIThread.RunJobs();
        }
        AfterGo(editor);
        PressBox(editor, 2, 2);
        editor.ScrollToEnd();
        Dispatcher.UIThread.RunJobs();
        editor.TextArea.TextView.VisualLines.Should().NotContain(line => line.FirstDocumentLine.LineNumber < 20, "the premise");
        var renamed = vm.Document.Text.Replace("VB_Name = \"Module1\"", "VB_Name = \"Renamed\"");

        using (Watchdog("A rename with the box out of view"))
        {
            vm.Document.Replace(vm.Document.Text.IndexOf("Module1", StringComparison.Ordinal), "Module1".Length, "Renamed");
            Dispatcher.UIThread.RunJobs();
            editor.ScrollToHome();
            Dispatcher.UIThread.RunJobs();
        }

        vm.Document.Text.Should().Be(renamed);
    }

    // A reload replaces the whole text, so a box anywhere in it moved onto the folded header. It ended HexIDE (#8598).
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AReloadUnderABoxOverOpenLinesIsMade(bool split)
    {
        foreach (var at in new[] { "Option Explicit", "    Debug.Print 1", "End Sub", "Public Sub Halt" })
            foreach (var down in new[] { 0, 1, 2 })
            {
                var vm = Open(Procedure);
                var editor = Show(vm);
                if (split)
                {
                    Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<CodeEditorView>(editor)!.ToggleSplit();
                    Dispatcher.UIThread.RunJobs();
                }
                PutCaret(editor, LineWith(editor, at).Offset + 2);
                PressBox(editor, at == "Option Explicit" ? Math.Min(down, 1) : down, 2);
                var changed = vm.Document.Text.Replace("Debug.Print 1", "Debug.Print 2");

                using (Watchdog($"A reload under a box at {at}, {down} down"))
                {
                    vm.Document.Text = changed;
                    Dispatcher.UIThread.RunJobs();
                }

                vm.Document.Text.Should().Be(changed);
            }
    }

    // Random changes under random boxes, in one window or in either half: none may loop or throw. The code changes anywhere, and the
    // header as HexIDE itself changes it, whole: by a designer or a rename, or by a reload. A class has the longer header.
    [AvaloniaTheory]
    [InlineData(1, false, ModuleKind.ClassModule)]
    [InlineData(2, false, ModuleKind.StandardModule)]
    [InlineData(3, true, ModuleKind.ClassModule)]
    [InlineData(4, true, ModuleKind.StandardModule)]
    public void RandomChangesUnderRandomBoxesAreMade(int seed, bool split, ModuleKind kind)
    {
        var random = new Random(seed);
        var code = string.Concat(Enumerable.Range(0, 4).Select(i => Procedure.Replace("Option Explicit\r\n", "").Replace("Go", "Go" + i).Replace("Halt", "Halt" + i)));
        var vm = Open(code, kind: kind);
        var view = Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<CodeEditorView>(Show(vm))!;
        if (split) view.ToggleSplit();
        Dispatcher.UIThread.RunJobs();
        var halves = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<TextEditor>().ToArray();
        var document = vm.Document;
        var body = vm.BufferBody;
        var prefix = document.Text[..^body.Length];
        for (var i = 0; i < 150; i++)
        {
            foreach (var half in halves)
            {
                var line = random.Next(1, document.LineCount + 1);
                half.TextArea.Caret.Offset = document.GetLineByNumber(line).Offset;
                half.TextArea.Selection = new AvaloniaEdit.Editing.RectangleSelection(half.TextArea, new TextViewPosition(line, random.Next(1, 30)),
                    new TextViewPosition(Math.Min(document.LineCount, line + random.Next(0, 7)), random.Next(1, 30)));
            }
            var from = random.Next(document.TextLength - vm.BufferBody.Length, document.TextLength);
            var length = random.Next(3) switch { 0 => 0, 1 => Math.Min(random.Next(20), document.TextLength - from), _ => random.Next(document.TextLength - from) };
            var text = random.Next(4) switch { 0 => "", 1 => "x", 2 => "\r\n    y = 1\r\n", _ => document.GetText(from, Math.Min(length, 200)) };
            using (Watchdog($"Step {i} of seed {seed}: {length} characters at {from}"))
            {
                if (random.Next(8) == 0)
                    vm.ReloadFrom(prefix, body.Replace("Debug.Print 1", $"Debug.Print {i}"));
                else if (random.Next(4) == 0)
                    vm.RefreshPrefix(prefix.Replace("Module1", new string('M', random.Next(1, 40)))
                        .Replace("BEGIN\r\n", "BEGIN\r\n" + string.Concat(Enumerable.Repeat("  Persistable = 0\r\n", random.Next(15)))));
                else
                    document.Replace(from, length, text);
                if (random.Next(2) == 0) Dispatcher.UIThread.RunJobs();
                if (random.Next(3) == 0) Undo(halves[random.Next(halves.Length)]);
                if (vm.BufferBody.Length < body.Length / 2) vm.ReloadFrom(prefix, body);
                if (random.Next(2) == 0) Dispatcher.UIThread.RunJobs();
            }
        }
        Dispatcher.UIThread.RunJobs();
    }

    // Only a box over a closed fold is let go: elsewhere it follows the change, as it always did.
    [AvaloniaFact]
    public void ABoxOverOpenLinesStaysThroughAChangeElsewhere()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        PutCaret(editor, LineWith(editor, "End Sub").Offset);
        PressBox(editor, 2, 4);
        var boxed = editor.TextArea.Selection.GetText();

        vm.Document.Insert(vm.Document.Text.IndexOf("Debug.Print 1", StringComparison.Ordinal), "x = 1: ");
        Dispatcher.UIThread.RunJobs();

        editor.TextArea.Selection.Should().BeOfType<AvaloniaEdit.Editing.RectangleSelection>();
        editor.TextArea.Selection.GetText().Should().Be(boxed);
        RunFold(editor, "Public Sub Go")!.IsFolded.Should().BeTrue("the fold is closed, but not under the box");
    }

    // The box's own writing: over a closed fold it does what it does over the same lines with the fold open.
    [AvaloniaTheory]
    [InlineData("type")]
    [InlineData("Delete")]
    [InlineData("Back")]
    [InlineData("Tab")]
    [InlineData("Shift+Tab")]
    [InlineData("Enter")]
    public void ABoxsOwnWritingOverAClosedFoldIsAsWithTheFoldOpen(string how)
    {
        string Written(bool folded)
        {
            var vm = Open(Procedure);
            var editor = Show(vm);
            RunFold(editor, "Public Sub Go")!.IsFolded = folded;
            SelectBox(editor, column: 14);
            using (Watchdog($"{how} over the box"))
            {
                if (how == "type") TypeText(editor, "zz");
                else if (how == "Shift+Tab") Press(editor, Key.Tab, KeyModifiers.Shift);
                else Press(editor, Enum.Parse<Key>(how));
            }
            return vm.Document.Text;
        }

        var open = Written(folded: false);
        Written(folded: true).Should().Be(open);
        if (how != "Shift+Tab") open.Should().NotContain("Option Explicit\r\n\r\nPublic Sub Go()\r\n", "the premise: it writes");
    }

    [AvaloniaFact]
    public void EnterOverABoxSelectionTakesTheBoxsText()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);

        var before = vm.Document.Text;
        SelectBox(editor);
        Press(editor, Key.Enter);

        // It used to put the line break at the caret and leave the box's text.
        vm.Document.Text.Should().NotContain("Explicit").And.NotContain("Sub Go()").And.Contain("\r\nOption \r\n");
        editor.TextArea.Selection.IsEmpty.Should().BeTrue();
        editor.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(before, "one change, which one undo takes back");
    }

    [AvaloniaTheory]
    [InlineData("public sub Go() 'x", " 'x")]
    [InlineData("public function Go() as long", " as long")]
    public void EnterOverTheTailOfADescribedDeclarationClosesItsBlockAsEnterAtItsEndDoes(string declaration, string tail)
    {
        static string Module(string line) => $"Option Explicit\r\n\r\n{line}\r\nAttribute Go.VB_Description = \"Goes\"\r\n";
        var plain = Open(Module(declaration[..^tail.Length]));
        var plainEditor = Show(plain);
        PutCaret(plainEditor, LineWith(plainEditor, "Go()").EndOffset);
        Press(plainEditor, Key.Enter);

        var vm = Open(Module(declaration));
        var editor = Show(vm);
        var line = LineWith(editor, "Go()");
        editor.Select(line.EndOffset - tail.Length, tail.Length);
        Press(editor, Key.Enter);

        vm.Document.Text.Should().Be(plain.Document.Text, "the line it leaves is re-cased and its block closed");
        vm.Document.Text.Should().Contain("End ");
    }

    [AvaloniaFact]
    public void TypeTextOverATextBoxSelectionReplacesIt()
    {
        var box = new TextBox { Text = "Debug.Print 1, 2", Width = 300 };
        var window = new Window { Width = 400, Height = 100, Content = box };
        windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        box.SelectionStart = 16;
        box.SelectionEnd = 13;
        var texts = new List<string?>();
        box.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) texts.Add(box.Text); };

        var outcome = UiAutomationDriver.TypeText(box, ", 3");

        outcome.Success.Should().BeTrue(outcome.Error);
        outcome.Detail.Should().EndWith(", replacing the 3 selected char(s)");
        box.Text.Should().Be("Debug.Print 1, 3");
        box.CaretIndex.Should().Be(16);
        texts.Should().Equal(["Debug.Print 1, 3"], "one change, so what is bound to the box sees no text in between");
    }

    [AvaloniaTheory]
    [InlineData(Key.Back)]
    [InlineData(Key.Delete)]
    public void AWordDeleteOverASelectedDescribedDeclarationTakesItsRun(Key key)
    {
        // Ctrl+Backspace and Ctrl+Delete delete a selection as Backspace does, through the library's own word deletes,
        // so the window widens it the same way (#273 task 4.5a review).
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var declaration = LineWith(editor, "Public Sub Go()");
        editor.Select(declaration.Offset, declaration.Length);

        Press(editor, key, KeyModifiers.Control);

        vm.Document.Text.Should().Be(before.Replace("Public Sub Go()\r\n" + RunText, "\r\n"));
    }

    [AvaloniaTheory]
    [InlineData("Back", null)]
    [InlineData("Delete", null)]
    [InlineData("X", "Ctrl")]
    public void PressKeyLetsADeletionOfAWholeDescribedLineThrough(string key, string? modifiers)
    {
        // The whole line, its line break included, reaches into the run's region, so judged as text written over it
        // the key would be refused. Judged as the deletion it is, it takes the run with the line, as a person's key does
        // (#273 task 4.5a review).
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var declaration = LineWith(editor, "Public Sub Go()");
        editor.Select(declaration.Offset, declaration.TotalLength);

        // Cut is Cmd+X on macOS, where the IDE binds it as the platform does (ApplicationCommands).
        var pressed = UiAutomationDriver.PressKey(editor, key, modifiers == "Ctrl" && OperatingSystem.IsMacOS() ? "Cmd" : modifiers);

        pressed.Success.Should().BeTrue(pressed.Error);
        vm.Document.Text.Should().Be(before.Replace("Public Sub Go()\r\n" + RunText, string.Empty));
    }

    // ── A line break at the end of a described line (4.5) ───────────────────────────────────────────────────

    [AvaloniaFact]
    public void EnterAtTheEndOfAContinuedDescribedDeclarationRecasesAndReadsAllOfIt()
    {
        // Every physical line of the declaration is committed, from DescribedStart, and read for the closer: the last
        // line alone declares nothing and wants none.
        var vm = Open("Option Explicit\r\n\r\npublic sub Go( _\r\n    ByVal x As Long)\r\nAttribute Go.VB_Description = \"Goes\"\r\n");
        var editor = Show(vm);
        var before = vm.Document.Text;
        PutCaret(editor, LineWith(editor, "    ByVal x As Long)").EndOffset);

        Press(editor, Key.Enter);

        // The closer's indent is the caret's line's, a continuation line's here, as it is with no run (not pinned).
        vm.Document.Text.Should().StartWith(before.Replace("public sub Go(", "Public Sub Go("));
        vm.Document.Text[before.Length..].Should().MatchRegex(@"^ *\r\n *End Sub\r\n$");
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void EnterAtTheEndOfADescribedDeclarationMakesALineOfItsOwnAfterTheRun(bool folded)
    {
        var vm = Open(Empty);
        var editor = Show(vm);
        var before = vm.Document.Text;
        RunFold(editor, "Public Sub Go()")!.IsFolded = folded;
        PutCaret(editor, LineWith(editor, "Public Sub Go()").EndOffset);

        Press(editor, Key.Enter);

        vm.Document.Text.Should().Be(before.Replace("\"Goes\"\r\nEnd Sub", "\"Goes\"\r\n\r\nEnd Sub"),
            "the closer is looked for past the run, and End Sub is there");
        editor.TextArea.Caret.Offset.Should().Be(LineWith(editor, "End Sub").Offset - 2, "on the new line");
        VerdictOf(vm, "Go").Kind.Should().Be(MemberRunKind.Procedure);
        var fold = RunFold(editor, "Public Sub Go()")!;
        fold.IsFolded.Should().Be(folded);
        fold.EndOffset.Should().Be(RunOf(vm, "Go").LastContentEnd,
            "text written at a fold's end is left outside it, measured, so the new line is not hidden in the box");
    }

    [AvaloniaFact]
    public void EnterReadsADescribedDeclarationFromWhereTheReaderStartsItForTheCloser()
    {
        // The line above ends in a name ending in an underscore, which VbAutoCloseProvider's looser rule takes for a
        // continuation. Read from DescribedStart, the declaration is Public Sub Go() alone, which wants End Sub.
        var vm = Open("Option Explicit\r\nPrivate y_\r\nPublic Sub Go()\r\nAttribute Go.VB_Description = \"Goes\"\r\n");
        var editor = Show(vm);
        var before = vm.Document.Text;
        PutCaret(editor, LineWith(editor, "Public Sub Go()").EndOffset);

        Press(editor, Key.Enter);

        vm.Document.Text.Should().Be(before + "    \r\nEnd Sub\r\n");
    }

    [AvaloniaFact]
    public void EnterAtTheEndOfADescribedDeclarationWithNoCloserPutsTheCloserAfterTheRun()
    {
        // A run that ends the file, with no line break after its last line: the closer still goes after it.
        var vm = Open("Option Explicit\r\n\r\nPublic Sub Go()\r\nAttribute Go.VB_Description = \"Goes\"");
        var editor = Show(vm);
        var before = vm.Document.Text;
        PutCaret(editor, LineWith(editor, "Public Sub Go()").EndOffset);

        Press(editor, Key.Enter);

        vm.Document.Text.Should().Be(before + "\r\n    \r\nEnd Sub");
        editor.TextArea.Caret.Offset.Should().Be(before.Length + "\r\n    ".Length, "on the body line, after its indent");
    }

    [AvaloniaFact]
    public void EnterRecasesTheDescribedDeclarationAndOneUndoTakesBothBack()
    {
        var vm = Open(
            "Option Explicit\r\n\r\npublic sub go()\r\nAttribute go.VB_Description = \"Goes\"\r\nend sub\r\n");
        var editor = Show(vm);
        var before = vm.Document.Text;
        PutCaret(editor, LineWith(editor, "public sub go()").EndOffset);

        Press(editor, Key.Enter);

        vm.Document.Text.Should().Contain("Public Sub go()\r\nAttribute go.VB_Description = \"Goes\"\r\n\r\nend sub");
        editor.Undo();
        Dispatcher.UIThread.RunJobs();
        vm.Document.Text.Should().Be(before, "the re-casing and the line break are one step");
    }

    [AvaloniaFact]
    public void EnterAtTheEndOfADeclarationEndingInANameEndingInAnUnderscoreIsNotAContinuation()
    {
        // 4.1's continuation rule, an underscore after whitespace: Total_ is a name, so the line is the declaration the
        // run describes, and the line break goes after the run. VbAutoCloseProvider.IsContinuationLine's looser rule
        // took it for a continuation and broke the line at the caret, under the declaration and above its run.
        var vm = Open("Option Explicit\r\nPublic Total_\r\nAttribute Total_.VB_VarDescription = \"x\"\r\nPublic Other As Long\r\n");
        var editor = Show(vm);
        PutCaret(editor, LineWith(editor, "Public Total_").EndOffset);

        Press(editor, Key.Enter);

        vm.Document.Text.Should().EndWith(
            "Public Total_\r\nAttribute Total_.VB_VarDescription = \"x\"\r\n\r\nPublic Other As Long\r\n");
    }

    [AvaloniaFact]
    public void ShiftEnterAtTheEndOfADescribedDeclarationMakesALineAfterTheRunIndentedLikeTheDeclaration()
    {
        var vm = Open(
            "Option Explicit\r\n\r\n    Public Property Get Total() As Long\r\n" +
            "Attribute Total.VB_Description = \"The total\"\r\n    End Property\r\n");
        var editor = Show(vm);
        var before = vm.Document.Text;
        PutCaret(editor, LineWith(editor, "Public Property Get Total").EndOffset);

        Press(editor, Key.Enter, KeyModifiers.Shift);

        vm.Document.Text.Should().Be(before.Replace("\"The total\"\r\n", "\"The total\"\r\n    \r\n"));
        editor.TextArea.Caret.Offset.Should().Be(before.IndexOf("    End Property", StringComparison.Ordinal) + 4,
            "at the end of the new line's indent, where the old next line started");
    }

    [AvaloniaFact]
    public void ShiftEnterAtTheEndOfAContinuedDescribedDeclarationIndentsLikeItsLastLine()
    {
        // The library indents a new line like the line above it, which with no run there is the declaration's last
        // physical line, the continuation, and not its first (#273 task 4.5 review).
        var vm = Open("Option Explicit\r\n\r\nPublic Sub Go( _\r\n    ByVal x As Long)\r\nAttribute Go.VB_Description = \"Goes\"\r\nEnd Sub\r\n");
        var editor = Show(vm);
        var before = vm.Document.Text;
        PutCaret(editor, LineWith(editor, "    ByVal x As Long)").EndOffset);

        Press(editor, Key.Enter, KeyModifiers.Shift);

        vm.Document.Text.Should().Be(before.Replace("\"Goes\"\r\n", "\"Goes\"\r\n    \r\n"));
    }

    [AvaloniaFact]
    public async Task APasteOfSeveralLinesAtTheEndOfADescribedDeclarationPutsAllButTheFirstAfterTheRun()
    {
        // As if the run were not there: the first line joins the declaration, the rest follow the run, and every line
        // break is written in the module's newline, and a tab as spaces, as the library's own paste writes them.
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        await SetClipboard(editor, " ' first\n\tDebug.Print 0");
        PutCaret(editor, LineWith(editor, "Public Sub Go()").EndOffset);

        PressCommand(editor, HexIDE.ApplicationCommands.PasteCommand);
        await UntilChanged(vm, before);

        vm.Document.Text.Should().Be(before
            .Replace("Public Sub Go()\r\n", "Public Sub Go() ' first\r\n")
            .Replace("VB_UserMemId = 0\r\n", "VB_UserMemId = 0\r\n    Debug.Print 0\r\n"));
        editor.TextArea.Caret.Offset.Should().Be(LineWith(editor, "    Debug.Print 0").EndOffset);
        editor.Undo();
        Dispatcher.UIThread.RunJobs();
        vm.Document.Text.Should().Be(before);
    }

    [AvaloniaFact]
    public async Task APasteOfACommentAndAWholeDeclarationKeepsTheRunUnderTheDeclaration()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var line = LineWith(editor, "Public Sub Go()");
        await SetClipboard(editor, "' note\nPublic Sub Go()");
        PutCaret(editor, line.EndOffset);
        editor.TextArea.Selection = AvaloniaEdit.Editing.Selection.Create(editor.TextArea, line.Offset, line.EndOffset);

        PressCommand(editor, HexIDE.ApplicationCommands.PasteCommand);
        await UntilChanged(vm, before);

        vm.Document.Text.ReplaceLineEndings("\n").Should().Contain("' note\nPublic Sub Go()\nAttribute Go.VB_Description");
        editor.TextArea.Caret.Offset.Should().Be(LineWith(editor, "Public Sub Go()").EndOffset);
        editor.Undo();
        Dispatcher.UIThread.RunJobs();
        vm.Document.Text.Should().Be(before);
    }

    [AvaloniaFact]
    public async Task APasteWithNoLineBreakAtTheEndOfADescribedDeclarationJoinsIt()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        await SetClipboard(editor, " ' goes");
        PutCaret(editor, LineWith(editor, "Public Sub Go()").EndOffset);

        PressCommand(editor, HexIDE.ApplicationCommands.PasteCommand);
        await UntilChanged(vm, before);

        vm.Document.Text.Should().Be(before.Replace("Public Sub Go()\r\n", "Public Sub Go() ' goes\r\n"));
    }

    [AvaloniaFact]
    public async Task APasteTheWindowLeavesToTheLibrarysRuleIsStillWrittenInTheModulesNewline()
    {
        // A selection ending at an anchor that crosses another member's run is carved, so the window does not place the
        // paste and writes it where the carving leaves it, as the library's paste would; and in the module's newline, as
        // the library's paste would too (#273 task 4.5 review).
        var vm = Open(
            "Option Explicit\r\n" +
            "Public Count As Long\r\n" +
            "Attribute Count.VB_VarDescription = \"How many\"\r\n" +
            "\r\n" +
            "Public Sub Go()\r\n" + RunText + "End Sub\r\n");
        var editor = Show(vm);
        var before = vm.Document.Text;
        var from = before.IndexOf("Count As Long", StringComparison.Ordinal);
        editor.Select(from, RunOf(vm, "Go").Anchor - from);
        await SetClipboard(editor, "A\nB");

        PressCommand(editor, HexIDE.ApplicationCommands.PasteCommand);
        await UntilChanged(vm, before);

        vm.Document.Text.Should().Contain("A\r\nB").And.Contain("Attribute Count.VB_VarDescription",
            "the run the selection crossed is carved out of what the paste replaced");
        vm.Document.Text.Replace("\r\n", string.Empty, StringComparison.Ordinal).Should().NotContain("\n",
            "no line break is written as the clipboard had it");
    }

    [AvaloniaFact]
    public void TypeTextOfSeveralLinesAtTheEndOfADescribedDeclarationPutsThemAfterTheRunAndSaysSo()
    {
        var vm = Open(Procedure);
        var editor = Show(vm);
        var before = vm.Document.Text;
        PutCaret(editor, LineWith(editor, "Public Sub Go()").EndOffset);

        const string sent = "\n    Debug.Print 0";
        var typed = UiAutomationDriver.TypeText(editor, sent);

        typed.Success.Should().BeTrue(typed.Error);
        typed.Detail.Should().Contain("Go").And.Contain("after").And.Contain($"offset {editor.TextArea.Caret.Offset}");
        typed.Detail.Should().StartWith($"typed {sent.Length} char(s)",
            "the count is of what was sent, as the reply everywhere else counts it, though its LF was written as CRLF");
        vm.Document.Text.Should().Be(before.Replace("VB_UserMemId = 0\r\n", "VB_UserMemId = 0\r\n    Debug.Print 0\r\n"));
    }

    [AvaloniaFact]
    public void PressKeyEnterAtTheEndOfADescribedDeclarationDoesWhatAPersonsEnterDoes()
    {
        var vm = Open(Empty);
        var editor = Show(vm);
        var before = vm.Document.Text;
        PutCaret(editor, LineWith(editor, "Public Sub Go()").EndOffset);

        UiAutomationDriver.PressKey(editor, "Enter", null).Success.Should().BeTrue();

        vm.Document.Text.Should().Be(before.Replace("\"Goes\"\r\nEnd Sub", "\"Goes\"\r\n\r\nEnd Sub"));
    }
}
