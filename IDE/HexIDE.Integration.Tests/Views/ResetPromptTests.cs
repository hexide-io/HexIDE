using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using HexIDE.Automation;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// Edit-and-Continue's reset prompt against the header the code window now holds
/// (hexide-io/HexIDE#273 task 3.13).
/// </summary>
/// <remarks>
/// Against a rendered editor, because the prompt is raised from the text area's own input path, and whether a
/// keystroke writes anything is decided there by the section provider and the Enter handler.
/// </remarks>
public class ResetPromptTests : IDisposable
{
    private readonly List<Window> windows = [];
    private readonly List<CodeEditorViewModel> made = [];
    private readonly IWindowManager windowManager = Substitute.For<IWindowManager>();
    private readonly IDebugController debugController = Substitute.For<IDebugController>();
    private readonly EventBus eventBus = new();
    private readonly ILspClient lsp = Substitute.For<ILspClient>();
    private readonly RunScope runScope = new();
    private readonly BreakpointService breakpoints = new();
    private InterpreterRunEngine? interpreter;
    private ProjectRunnerService? runner;
    private TaskCompletionSource<MessageBoxResult> answer = new();

    public ResetPromptTests()
    {
        // A run is in progress, so an edit asks whether to reset it, and the answer waits until a test gives it:
        // the prompt stays open for as long as the test needs, as a modal dialog would.
        debugController.IsSessionActive.Returns(true);
        windowManager.TaskModalMessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.OkCancel, Arg.Any<MessageBoxIcon>(), Arg.Any<Window?>())
            .Returns(_ => answer.Task);
    }

    public void Dispose()
    {
        if (runner is not null)
        {
            runner.EndProject();
            Dispatcher.UIThread.RunJobs();
            interpreter!.Dispose();
        }
        foreach (var w in windows) w.Close();
        foreach (var vm in made) vm.Dispose();
        GC.SuppressFinalize(this);
    }

    private sealed class NullSink : IDeserializeErrorSink
    {
        public static readonly NullSink Instance = new();
        public void LogError(string _) { }
    }

    private const string Frm =
        "VERSION 5.00\r\n" +
        "Begin VB.Form frmOrders \r\n" +
        "   Caption         =   \"Orders\"\r\n" +
        "   Begin VB.CommandButton cmdOK \r\n" +
        "      Caption         =   \"OK\"\r\n" +
        "   End\r\n" +
        "End\r\n" +
        "Attribute VB_Name = \"frmOrders\"\r\n" +
        "Attribute VB_PredeclaredId = True\r\n" +
        "Option Explicit\r\n" +
        "\r\n" +
        "Private Sub cmdOK_Click()\r\n" +
        "    Unload Me\r\n" +
        "End Sub\r\n";

    private CodeEditorViewModel OpenForm(bool startsWithOptionExplicit = false, bool completion = false,
        IDebugController? debugger = null, IStatusBarService? statusBar = null)
    {
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        settings.AutoListMembers.Returns(completion);
        settings.ListMembersAsYouType.Returns(completion);
        lsp.IsRunning.Returns(completion);
        lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<DocumentSymbol>());
        if (completion)
            lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [
                new CompletionItem("Unload", CompletionItemKind.Function),
                new CompletionItem("UnloadForm", CompletionItemKind.Function),
                new CompletionItem("zUnload", CompletionItemKind.Function),
            ]);

        var vm = new CodeEditorViewModel(
            windowManager, Substitute.For<IEditorService>(), Substitute.For<IProjectService>(),
            eventBus, lsp, settings, statusBar ?? Substitute.For<IStatusBarService>(), new BookmarkService(), breakpoints,
            debugger ?? debugController, runScope, Substitute.For<ILocalizationService>());
        made.Add(vm);
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, Frm, NullSink.Instance)!;
        if (startsWithOptionExplicit)
            form.UpdateCode(form.Code[form.Code.IndexOf("Option Explicit", StringComparison.Ordinal)..]);
        return vm.Initialize(form);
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

    /// <summary>Typed text as the input system delivers it: a TextInput event on the focused text area.</summary>
    private static void Type(TextEditor editor, string text)
    {
        editor.TextArea.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text });
        Dispatcher.UIThread.RunJobs();
    }

    private static void Press(TextEditor editor, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        editor.TextArea.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers,
        });
        Dispatcher.UIThread.RunJobs();
    }

    private void Answer(MessageBoxResult result)
    {
        answer.SetResult(result);
        Dispatcher.UIThread.RunJobs();
    }

    private int Prompts() =>
        windowManager.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IWindowManager.TaskModalMessageBox));

    private static int InHeader(CodeEditorViewModel vm) =>
        vm.Document.Text.IndexOf("\"Orders\"", StringComparison.Ordinal);

    private static int InCode(CodeEditorViewModel vm) =>
        vm.Document.Text.IndexOf("Unload Me", StringComparison.Ordinal);

    private StoppedInfo Halt(CodeEditorViewModel vm, bool mayChange = true)
    {
        runScope.RunningProject = vm.FormDefinition!.Owner;
        var line = vm.Document.GetLineByOffset(InCode(vm)).LineNumber;
        var stop = new StoppedInfo(StopReason.RuntimeError, vm.FormDefinition.Name, line - 1)
        {
            EditableLines = new EditableLineRange(line, line, mayChange),
        };
        StopAt(stop);
        return stop;
    }

    private void StopAt(StoppedInfo stop)
    {
        debugController.State.Returns(DebugState.Paused);
        debugController.CurrentStop.Returns(stop);
        debugController.Stopped += Raise.Event<Action<StoppedInfo>>(stop);
        Dispatcher.UIThread.RunJobs();
    }

    private void StopAtBreakpoint(CodeEditorViewModel vm)
    {
        var form = vm.FormDefinition!;
        runScope.RunningProject = form.Owner;
        StopAt(new StoppedInfo(StopReason.Breakpoint, form.Name, vm.Document.GetLineByOffset(InCode(vm)).LineNumber - 1));
    }

    private async Task StartInterpreterAtBreakpoint(CodeEditorViewModel vm, DebugController debugger)
    {
        var project = vm.FormDefinition!.Owner;
        project.StartsAtSubMain = true;
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Sub Main()\n    Debug.Print 1\nEnd Sub\n".ReplaceLineEndings("\r\n"));
        project.AddModule(module);
        breakpoints.Toggle(DocumentIdentity.For(module), 2);

        var localization = Substitute.For<ILocalizationService>();
        interpreter = new InterpreterRunEngine(TestRunners.Services(new ProgramHost(windowManager, localization)), debugger);
        runner = new ProjectRunnerService(eventBus, Substitute.For<IProjectManager>(), localization, debugger,
            breakpoints, new WatchService(), runScope, interpreter, null, null);
        var stopped = new TaskCompletionSource<StoppedInfo>();
        debugger.Stopped += stop => stopped.TrySetResult(stop);
        runner.RunProject(project);
        var breakpoint = await stopped.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        breakpoint.Reason.Should().Be(StopReason.Breakpoint);
        runner.IsRunning.Should().BeTrue();
    }

    private void AssertRunAfterAnswer(DebugController debugger, bool reset)
    {
        runner!.IsRunning.Should().Be(!reset);
        debugger.State.Should().Be(reset ? DebugState.Stopped : DebugState.Paused);
    }

    private void PressCompleteWord()
    {
        var complete = ApplicationCommands.CompleteWordCommand.Gestures.Single();
        windows[^1].KeyPress(complete.Key, (RawInputModifiers)complete.KeyModifiers, PhysicalKey.Space, null);
        windows[^1].KeyRelease(complete.Key, (RawInputModifiers)complete.KeyModifiers, PhysicalKey.Space, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static IEnumerable<CompletionWindow> CompletionLists(TextEditor editor) =>
        CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>();

    private TextEditor Split()
    {
        var view = (CodeEditorView)windows[^1].Content!;
        view.ToggleSplit();
        Dispatcher.UIThread.RunJobs();
        var pane = view.FindControl<Grid>("SplitHost")!.Children.OfType<CodeEditorView>().Single();
        return pane.FindControl<TextEditor>("TextEditor")!;
    }

    private void AcceptChoiceSnippet(TextEditor editor, int offset, string snippet = "${1|Hide,Show|}$0")
    {
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [
                new CompletionItem("Unload", CompletionItemKind.Snippet, InsertText: snippet, InsertTextFormat: 2),
                new CompletionItem("UnloadForm", CompletionItemKind.Function),
            ]);
        editor.CaretOffset = offset + "Unload".Length;
        PressCompleteWord();
        CompletionLists(editor).Should().ContainSingle();
        PressTab();
    }

    private void PressTab()
    {
        windows[^1].KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        windows[^1].KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private void AssertTabEditsNormally(TextEditor editor)
    {
        var before = editor.Document.Text;
        answer = new();
        PressTab();
        CompletionLists(editor).Count().Should().Be(0, "Tab should not reopen a snippet choice picker");
        editor.Document.Text.Should().NotBe(before, "Tab should insert indentation");
        Prompts().Should().Be(2);
        Answer(MessageBoxResult.Cancel);
        editor.Document.Text.Should().Be(before);
    }

    [AvaloniaTheory]
    [InlineData(MessageBoxResult.Cancel)]
    [InlineData(MessageBoxResult.Ok)]
    public async Task The_keystroke_that_opens_the_reset_prompt_leaves_no_completion_list(MessageBoxResult result)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        await StartInterpreterAtBreakpoint(vm, debugger);
        var before = vm.Document.Text;
        var offset = InCode(vm);
        editor.CaretOffset = offset;

        windows[^1].KeyTextInput("z");
        Dispatcher.UIThread.RunJobs();

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Be(before.Insert(offset, "z"));
        var openWhilePrompting = CompletionLists(editor).Count();
        Answer(result);

        var reset = result == MessageBoxResult.Ok;
        vm.Document.Text.Should().Be(reset ? before.Insert(offset, "z") : before);
        AssertRunAfterAnswer(debugger, reset);
        CompletionLists(editor).Should().BeEmpty("the edit opened a reset prompt (lists open while prompting: {0})", openWhilePrompting);
        openWhilePrompting.Should().Be(0);
    }

    // Both directions: the prompt opened in the primary pane cancels the second pane's request, and the other way round.
    [AvaloniaTheory]
    [InlineData(MessageBoxResult.Cancel, false, false)]
    [InlineData(MessageBoxResult.Ok, false, false)]
    [InlineData(MessageBoxResult.Cancel, true, false)]
    [InlineData(MessageBoxResult.Ok, true, false)]
    [InlineData(MessageBoxResult.Cancel, false, true)]
    [InlineData(MessageBoxResult.Ok, false, true)]
    [InlineData(MessageBoxResult.Cancel, true, true)]
    [InlineData(MessageBoxResult.Ok, true, true)]
    public async Task A_completion_reply_from_the_other_pane_is_dropped_after_the_prompt(MessageBoxResult result, bool multiple,
        bool requestInSecondPane)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var primary = Show(vm);
        var split = Split();
        var (first, second) = requestInSecondPane ? (split, primary) : (primary, split);
        await StartInterpreterAtBreakpoint(vm, debugger);
        var before = vm.Document.Text;
        var offset = InCode(vm);
        var reply = new TaskCompletionSource<CompletionItem[]>();
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(reply.Task);

        first.TextArea.Focus();
        first.CaretOffset = offset + "Unload".Length;
        PressCompleteWord();
        var pending = CodeEditorView.PendingKeyRequestsOf(first);
        pending.Should().NotBeNull();
        second.TextArea.Focus();
        second.CaretOffset = offset + "Unload ".Length;
        windows[^1].KeyTextInput("z");
        Dispatcher.UIThread.RunJobs();
        Prompts().Should().Be(1);
        var edited = before.Insert(offset + "Unload ".Length, "z");
        vm.Document.Text.Should().Be(edited);

        Answer(result);
        var reset = result == MessageBoxResult.Ok;
        AssertRunAfterAnswer(debugger, reset);
        vm.Document.Text.Should().Be(reset ? edited : before);
        var match = new CompletionItem("UnloadForm", CompletionItemKind.Function);
        reply.SetResult(multiple ? [match, new CompletionItem("UnloadOther", CompletionItemKind.Function)] : [match]);
        await pending!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        CompletionLists(first).Should().BeEmpty();
        CompletionLists(second).Should().BeEmpty();
        vm.Document.Text.Should().Be(reset ? edited : before, "the request belonged to the text before the prompt");
        Prompts().Should().Be(1);
    }

    [AvaloniaFact]
    public void The_other_pane_cannot_complete_while_the_prompt_is_open()
    {
        var vm = OpenForm(completion: true);
        var first = Show(vm);
        var second = Split();
        StopAtBreakpoint(vm);
        var offset = InCode(vm);
        first.TextArea.Focus();
        first.CaretOffset = offset + "Unload ".Length;
        windows[^1].KeyTextInput("z");
        Dispatcher.UIThread.RunJobs();
        Prompts().Should().Be(1);
        var edited = vm.Document.Text;

        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(
            [new CompletionItem("UnloadForm", CompletionItemKind.Function)]);
        second.TextArea.Focus();
        second.CaretOffset = offset + "Unload".Length;
        PressCompleteWord();
        var afterCompletion = vm.Document.Text;
        Answer(MessageBoxResult.Cancel);

        afterCompletion.Should().Be(edited, "the prompt in the first pane is still waiting for its answer");
    }

    private void StartInterpreterWithForm(CodeEditorViewModel vm, DebugController debugger)
    {
        var form = vm.FormDefinition!;
        var project = form.Owner;
        project.AddForm(form);
        var localization = Substitute.For<ILocalizationService>();
        interpreter = new InterpreterRunEngine(TestRunners.Services(new ProgramHost(windowManager, localization)), debugger);
        runner = new ProjectRunnerService(eventBus, Substitute.For<IProjectManager>(), localization, debugger,
            breakpoints, new WatchService(), runScope, interpreter, null, null);
        runner.RunProject(project);
        Dispatcher.UIThread.RunJobs();
        runner.IsRunning.Should().BeTrue();
        debugger.State.Should().Be(DebugState.Running);
    }

    private async Task CompleteWordAfterReply(TextEditor editor, params CompletionItem[] items)
    {
        var reply = new TaskCompletionSource<CompletionItem[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(reply.Task);

        PressCompleteWord();
        var pending = CodeEditorView.PendingKeyRequestsOf(editor);
        pending.Should().NotBeNull();
        _ = lsp.Received(1).RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>());
        Prompts().Should().Be(0);

        reply.SetResult(items);
        await pending!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [AvaloniaTheory]
    [InlineData(MessageBoxResult.Cancel, false, false)]
    [InlineData(MessageBoxResult.Ok, false, false)]
    [InlineData(MessageBoxResult.Cancel, true, false)]
    [InlineData(MessageBoxResult.Ok, true, false)]
    [InlineData(MessageBoxResult.Cancel, false, true)]
    [InlineData(MessageBoxResult.Ok, false, true)]
    public async Task Completing_a_single_match_while_running_asks_once(MessageBoxResult result, bool immediate, bool split)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        if (split) editor = Split();
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        var offset = InCode(vm) + "Unload".Length;
        editor.CaretOffset = offset;
        var match = new CompletionItem("UnloadForm", CompletionItemKind.Function);

        if (immediate)
        {
            lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns([match]);
            PressCompleteWord();
        }
        else
        {
            await CompleteWordAfterReply(editor, match);
        }

        var completed = before.Insert(offset, "Form");
        vm.Document.Text.Should().Be(before);
        Prompts().Should().Be(1);
        CompletionLists(editor).Should().BeEmpty();
        Answer(result);

        var reset = result == MessageBoxResult.Ok;
        vm.Document.Text.Should().Be(reset ? completed : before);
        editor.CaretOffset.Should().Be(reset ? offset + "Form".Length : offset);
        runner!.IsRunning.Should().Be(!reset);
        debugger.State.Should().Be(reset ? DebugState.Stopped : DebugState.Running);
        Prompts().Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(true, MessageBoxResult.Cancel)]
    [InlineData(true, MessageBoxResult.Ok)]
    [InlineData(false, MessageBoxResult.Cancel)]
    [InlineData(false, MessageBoxResult.Ok)]
    public async Task A_snippet_completion_asks_before_inserting_or_selecting_placeholders(bool single, MessageBoxResult result)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        var offset = InCode(vm);
        editor.CaretOffset = offset + "Unload".Length;
        vm.Document.UndoStack.ClearAll();

        await CommitAfterReply(editor, single, new CompletionItem("UnloadForm", CompletionItemKind.Snippet,
            InsertText: "${1:Unload${2:Form}} ${1}$0", InsertTextFormat: 2));

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Be(before);
        editor.CaretOffset.Should().Be(offset + "Unload".Length);
        editor.SelectedText.Should().BeEmpty();
        vm.Document.UndoStack.CanUndo.Should().BeFalse();
        Answer(result);

        var reset = result == MessageBoxResult.Ok;
        runner!.IsRunning.Should().Be(!reset);
        Prompts().Should().Be(1);
        if (reset)
        {
            vm.Document.Text.Should().Be(before.Remove(offset, "Unload".Length).Insert(offset, "UnloadForm UnloadForm"));
            editor.SelectedText.Should().Be("UnloadForm");
            return;
        }
        vm.Document.Text.Should().Be(before);
        editor.SelectedText.Should().BeEmpty();
        vm.Document.UndoStack.CanUndo.Should().BeFalse();
        answer = new();
        windows[^1].KeyTextInput("z");
        Dispatcher.UIThread.RunJobs();
        vm.Document.Text.Should().Be(before.Insert(offset + "Unload".Length, "z"));
        Answer(MessageBoxResult.Cancel);
    }

    [AvaloniaTheory]
    [InlineData(true, MessageBoxResult.Cancel)]
    [InlineData(true, MessageBoxResult.Ok)]
    [InlineData(false, MessageBoxResult.Cancel)]
    [InlineData(false, MessageBoxResult.Ok)]
    public async Task A_completion_at_a_deferred_halt_asks_before_any_of_its_edits(bool single, MessageBoxResult result)
    {
        var vm = OpenForm(completion: true);
        var editor = Show(vm);
        Halt(vm);
        using var resetRun = eventBus.Subscribe<EndProjectRequestedEvent>(_ =>
        {
            debugController.IsSessionActive.Returns(false);
            debugController.State.Returns(DebugState.Stopped);
            debugController.CurrentStop.Returns((StoppedInfo?)null);
            debugController.Continued += Raise.Event<Action>();
            runScope.RunningProject = null;
        });
        var before = vm.Document.Text;
        var body = vm.FormDefinition!.Code;
        var offset = InCode(vm) + "Unload".Length;
        editor.CaretOffset = offset;
        var declaration = before.IndexOf("Private Sub", StringComparison.Ordinal);
        var line = vm.Document.GetLineByOffset(declaration).LineNumber - 1;
        const string inserted = "Private count As Long\r\n";
        var atDeclaration = new HexIDE.Lsp.Messages.Range(new Position(line, 0), new Position(line, 0));
        var match = new CompletionItem("UnloadForm", CompletionItemKind.Function,
            AdditionalTextEdits: [new TextEdit(atDeclaration, inserted)]);

        await CommitAfterReply(editor, single, match);

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Be(before);
        vm.FormDefinition.Code.Should().Be(body);
        editor.CaretOffset.Should().Be(offset);
        Answer(result);

        var reset = result == MessageBoxResult.Ok;
        vm.Document.Text.Should().Be(reset ? before.Insert(offset, "Form").Insert(declaration, inserted) : before);
        vm.FormDefinition.Code.Should().Be(reset ? vm.BufferBody : body);
        editor.CaretOffset.Should().Be(reset ? offset + "Form".Length + inserted.Length : offset);
        debugController.State.Should().Be(reset ? DebugState.Stopped : DebugState.Paused);
        Prompts().Should().Be(1);
    }

    private const string LinkedSnippet = "${1:Unload} Me\r\nEnd Sub\r\n\r\nPrivate Sub Other()\r\n    $1$0";
    private const string NestedLinkedSnippet = "${1:${2:Unload}} Me\r\nEnd Sub\r\n\r\nPrivate Sub Other()\r\n    $1$0";

    [AvaloniaTheory]
    [InlineData(true, LinkedSnippet)]
    [InlineData(false, LinkedSnippet)]
    [InlineData(true, NestedLinkedSnippet)]
    [InlineData(false, NestedLinkedSnippet)]
    [InlineData(true, null)]
    [InlineData(false, null)]
    public async Task A_completion_at_a_deferred_halt_asks_before_writing_a_linked_range(bool single, string? snippet)
    {
        var vm = OpenForm(completion: true);
        debugController.IsSessionActive.Returns(false);
        if (snippet is null)
            LinkASecondUnload(vm);
        var editor = Show(vm);
        var offset = InCode(vm) + "Unload".Length;
        if (snippet is not null)
        {
            AcceptChoiceSnippet(editor, InCode(vm), snippet);
            editor.SelectedText.Should().Be("Unload");
        }
        debugController.IsSessionActive.Returns(true);
        Halt(vm);
        editor.CaretOffset = offset;
        editor.TextArea.ClearSelection();
        if (snippet is null)
            await UntilLinked(editor);
        var before = vm.Document.Text;
        before.Split("Unload Me", StringSplitOptions.None).Should().HaveCount(3);
        var body = vm.FormDefinition!.Code;
        vm.Document.UndoStack.ClearAll();

        await CommitAfterReply(editor, single, new CompletionItem("UnloadForm", CompletionItemKind.Function));

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Be(before);
        vm.FormDefinition.Code.Should().Be(body);
        editor.CaretOffset.Should().Be(offset);
        vm.Document.UndoStack.CanUndo.Should().BeFalse();
        Answer(MessageBoxResult.Cancel);
        vm.Document.Text.Should().Be(before);
        vm.FormDefinition.Code.Should().Be(body);
        editor.CaretOffset.Should().Be(offset);
        debugController.State.Should().Be(DebugState.Paused);
        Prompts().Should().Be(1);
    }

    private void LinkASecondUnload(CodeEditorViewModel vm)
    {
        vm.ReplaceBody(vm.BufferBody + "\r\nPrivate Sub Other()\r\n    Unload Me\r\nEnd Sub\r\n");
        vm.Settings.LinkedEditing.Returns(true);
        lsp.SupportsCapability(Arg.Any<string>(), "linkedEditingRangeProvider").Returns(true);
        var first = vm.Document.GetLocation(InCode(vm));
        var second = vm.Document.GetLocation(vm.Document.Text.LastIndexOf("Unload Me", StringComparison.Ordinal));
        lsp.RequestLinkedEditingRangesAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new LinkedEditingRanges([RangeAt(first), RangeAt(second)]));

        static HexIDE.Lsp.Messages.Range RangeAt(TextLocation word) =>
            new(new(word.Line - 1, word.Column - 1), new(word.Line - 1, word.Column - 1 + "Unload".Length));
    }

    private static async Task UntilLinked(TextEditor editor)
    {
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(10) && !Marked())
            await Task.Delay(10, TestContext.Current.CancellationToken);
        Marked().Should().BeTrue();

        bool Marked() => editor.TextArea.TextView.BackgroundRenderers
            .OfType<HexIDE.Controls.DocumentHighlightRenderer>().Any(renderer => renderer.Segments.Count() == 2);
    }

    // Both words were to change. The refresh ends their link, so changing the one alone isn't what OK agreed to.
    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task A_linked_completion_changes_both_words_or_neither(bool single, bool refresh)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        LinkASecondUnload(vm);
        var editor = Show(vm);
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        editor.CaretOffset = InCode(vm) + "Unload".Length;
        await UntilLinked(editor);

        await CommitAfterReply(editor, single, new CompletionItem("UnloadForm", CompletionItemKind.Function));

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Be(before);
        if (refresh)
            vm.RefreshPrefix(FormCodeText.Prefix(vm.FormDefinition!).Replace("\"Orders\"", "\"Orders and more\""));
        Answer(MessageBoxResult.Ok);

        vm.Document.Text.Should().Be(refresh ? before.Replace("\"Orders\"", "\"Orders and more\"") : before.Replace("Unload Me", "UnloadForm Me"));
        runner!.IsRunning.Should().BeFalse();
        Prompts().Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_completion_checks_read_only_protection_again_after_OK(bool single)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        var body = vm.FormDefinition!.Code;
        var prefix = vm.BufferPrefixLength;
        var offset = InCode(vm) + "Unload".Length;
        editor.CaretOffset = offset;
        vm.Document.UndoStack.ClearAll();

        await CommitAfterReply(editor, single, new CompletionItem("UnloadForm", CompletionItemKind.Function));

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Be(before);
        vm.FormDefinition.MarkUnfaithfulToSave(UnfaithfulSaveCause.UnreadableDuplicateProperty, "Test form is read-only.");
        eventBus.Publish(new FormReadOnlyChangedEvent(vm.FormDefinition));
        vm.IsReadOnly.Should().BeTrue();
        vm.BufferPrefixLength.Should().Be(prefix);
        Answer(MessageBoxResult.Ok);

        vm.Document.Text.Should().Be(before);
        vm.FormDefinition.Code.Should().Be(body);
        editor.CaretOffset.Should().Be(offset);
        vm.Document.UndoStack.CanUndo.Should().BeFalse();
        runner!.IsRunning.Should().BeFalse();
        Prompts().Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(true, MessageBoxResult.Cancel)]
    [InlineData(true, MessageBoxResult.Ok)]
    [InlineData(false, MessageBoxResult.Cancel)]
    [InlineData(false, MessageBoxResult.Ok)]
    public async Task A_completion_offsets_its_edits_from_the_code_after_a_header_refresh(bool single, MessageBoxResult result)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        var offset = InCode(vm) + "Unload".Length;
        editor.CaretOffset = offset;
        vm.Document.UndoStack.ClearAll();

        await CommitAfterReply(editor, single, new CompletionItem("UnloadForm", CompletionItemKind.Function));

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Be(before);
        vm.Document.UndoStack.CanUndo.Should().BeFalse();
        var prefix = FormCodeText.Prefix(vm.FormDefinition!).Replace("\"Orders\"", "\"Orders and more\"");
        vm.RefreshPrefix(prefix);
        Answer(result);

        var reset = result == MessageBoxResult.Ok;
        var expected = reset ? before.Insert(offset, "Form") : before;
        vm.Document.Text.Should().Be(expected.Replace("\"Orders\"", "\"Orders and more\""));
        editor.CaretOffset.Should().Be(offset + " and more".Length + (reset ? "Form".Length : 0));
        Prompts().Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_completion_is_discarded_if_the_code_changes_before_OK(bool single)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        editor.CaretOffset = InCode(vm) + "Unload".Length;

        await CommitAfterReply(editor, single, new CompletionItem("UnloadForm", CompletionItemKind.Function));

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Be(before);
        const string replacement = "Option Explicit\r\n";
        vm.ReplaceBody(replacement);
        Answer(MessageBoxResult.Ok);
        vm.BufferBody.Should().Be(replacement);
        runner!.IsRunning.Should().BeFalse();
        Prompts().Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(PhysicalKey.Enter, MessageBoxResult.Cancel)]
    [InlineData(PhysicalKey.Enter, MessageBoxResult.Ok)]
    [InlineData(PhysicalKey.Space, MessageBoxResult.Cancel)]
    [InlineData(PhysicalKey.Space, MessageBoxResult.Ok)]
    [InlineData(PhysicalKey.Tab, MessageBoxResult.Ok)]
    public async Task The_accepting_key_and_completion_ask_once_before_either_writes(PhysicalKey key, MessageBoxResult result)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        editor.CaretOffset = InCode(vm) + "Unload".Length;
        var before = vm.Document.Text;
        var offset = editor.CaretOffset;

        await CommitAfterReply(editor, single: false, new CompletionItem("UnloadForm", CompletionItemKind.Function), key);
        var completed = vm.Document.Text;
        var finalCaret = editor.CaretOffset;
        Prompts().Should().Be(0);
        switch (key)
        {
            case PhysicalKey.Enter:
                completed.Should().Be(before.Insert(offset, "Form\r\n    "));
                break;
            case PhysicalKey.Space:
                completed.Should().Be(before.Insert(offset, "Form "));
                break;
            case PhysicalKey.Tab:
                completed.Should().Be(before.Insert(offset, "Form"));
                break;
        }

        vm.ReplaceBody(before[vm.BufferPrefixLength..]);
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        editor.CaretOffset = offset;
        vm.Document.UndoStack.ClearAll();

        await CommitAfterReply(editor, single: false, new CompletionItem("UnloadForm", CompletionItemKind.Function), key);

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Be(before);
        editor.CaretOffset.Should().Be(offset);
        vm.Document.UndoStack.CanUndo.Should().BeFalse();
        Answer(result);

        var reset = result == MessageBoxResult.Ok;
        vm.Document.Text.Should().Be(reset ? completed : before);
        editor.CaretOffset.Should().Be(reset ? finalCaret : offset);
        if (!reset) vm.Document.UndoStack.CanUndo.Should().BeFalse();
        runner!.IsRunning.Should().Be(!reset);
        Prompts().Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Enter_checks_the_line_count_limit_for_the_whole_completion(bool mayChangeLineCount)
    {
        var vm = OpenForm(completion: true);
        var editor = Show(vm);
        Halt(vm, mayChangeLineCount);
        var before = vm.Document.Text;
        var offset = InCode(vm) + "Unload".Length;
        editor.CaretOffset = offset;

        await CommitAfterReply(editor, single: false, new CompletionItem("UnloadForm", CompletionItemKind.Function),
            PhysicalKey.Enter);

        if (mayChangeLineCount)
        {
            Prompts().Should().Be(0);
            vm.Document.Text.Should().Be(before.Insert(offset, "Form\r\n    "));
            return;
        }

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Be(before);
        editor.CaretOffset.Should().Be(offset);
        Answer(MessageBoxResult.Cancel);
        vm.Document.Text.Should().Be(before);
    }

    private async Task CommitAfterReply(TextEditor editor, bool single, CompletionItem match, PhysicalKey key = PhysicalKey.Tab)
    {
        lsp.ClearReceivedCalls();
        if (single)
        {
            await CompleteWordAfterReply(editor, match);
            return;
        }
        await CompleteWordAfterReply(editor, match, new CompletionItem("UnloadOther", CompletionItemKind.Function));
        CompletionLists(editor).Should().ContainSingle();
        PressCompletionKey(key);
    }

    private void PressCompletionKey(PhysicalKey key)
    {
        windows[^1].KeyPressQwerty(key, RawInputModifiers.None);
        if (key == PhysicalKey.Space) windows[^1].KeyTextInput(" ");
        windows[^1].KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaTheory]
    [InlineData(PhysicalKey.Enter, "\r\n    ")]
    [InlineData(PhysicalKey.Space, " ")]
    public async Task With_nothing_selected_the_accepting_key_is_an_ordinary_edit(PhysicalKey key, string added)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        var offset = InCode(vm) + "Unload".Length;
        editor.CaretOffset = offset;

        await CompleteWordAfterReply(editor, new CompletionItem("Other", CompletionItemKind.Function));
        var list = CompletionLists(editor).Should().ContainSingle().Which.CompletionList;
        list.SelectedItem.Should().BeNull();
        PressCompletionKey(key);

        Prompts().Should().Be(1);
        CompletionLists(editor).Should().BeEmpty();
        vm.Document.Text.Should().Be(before.Insert(offset, added));
        Answer(MessageBoxResult.Cancel);
        vm.Document.Text.Should().Be(before);
    }

    [AvaloniaFact]
    public void Enter_in_a_snippet_choice_picker_does_not_add_a_line_break()
    {
        debugController.IsSessionActive.Returns(false);
        var vm = OpenForm(completion: true);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var offset = InCode(vm);
        AcceptChoiceSnippet(editor, offset);
        CompletionLists(editor).Should().ContainSingle().Which.CompletionList.SelectItem("Show");

        PressCompletionKey(PhysicalKey.Enter);

        vm.Document.Text.Should().Be(before.Remove(offset, "Unload".Length).Insert(offset, "Show"));
        Prompts().Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData(MessageBoxResult.Cancel)]
    [InlineData(MessageBoxResult.Ok)]
    public async Task A_list_committed_in_the_second_pane_asks_before_editing(MessageBoxResult result)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        Show(vm);
        var editor = Split();
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        var offset = InCode(vm) + "Unload".Length;
        editor.CaretOffset = offset;

        await CommitAfterReply(editor, single: false, new CompletionItem("UnloadForm", CompletionItemKind.Function));

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Be(before);
        editor.CaretOffset.Should().Be(offset);
        Answer(result);

        var reset = result == MessageBoxResult.Ok;
        vm.Document.Text.Should().Be(reset ? before.Insert(offset, "Form") : before);
        editor.CaretOffset.Should().Be(reset ? offset + "Form".Length : offset);
        runner!.IsRunning.Should().Be(!reset);
        Prompts().Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pointer_and_automation_can_commit_a_list_item_without_a_prompt(bool automation)
    {
        debugController.IsSessionActive.Returns(false);
        var vm = OpenForm(completion: true);
        var editor = Show(vm);
        var before = vm.Document.Text;
        var offset = InCode(vm) + "Unload".Length;
        editor.CaretOffset = offset;
        await CompleteWordAfterReply(editor, new CompletionItem("UnloadForm", CompletionItemKind.Function),
            new CompletionItem("UnloadOther", CompletionItemKind.Function));
        var popup = CompletionLists(editor).Should().ContainSingle().Which;
        Dispatcher.UIThread.RunJobs();
        var item = popup.CompletionList.GetVisualDescendants().OfType<ListBoxItem>()
            .Single(container => container.Content is VbCompletionData { Text: "UnloadForm" });

        if (automation)
        {
            var outcome = UiAutomationDriver.Interact(item, "double_click", null);
            outcome.Success.Should().BeTrue(outcome.Error ?? "");
        }
        else
        {
            var root = TopLevel.GetTopLevel(item)!;
            var point = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), root)!.Value;
            for (var click = 0; click < 2; click++)
            {
                root.MouseDown(point, MouseButton.Left);
                root.MouseUp(point, MouseButton.Left);
                if (!popup.IsOpen) break;
            }
        }
        Dispatcher.UIThread.RunJobs();

        vm.Document.Text.Should().Be(before.Insert(offset, "Form"));
        CompletionLists(editor).Should().BeEmpty();
        Prompts().Should().Be(0);
    }

    [AvaloniaFact]
    public async Task A_related_document_completion_does_not_ask_to_reset()
    {
        var debugger = new DebugController();
        var vm = OpenForm(debugger: debugger);
        Show(vm);
        StartInterpreterWithForm(vm, debugger);
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "tot");
            var settings = Substitute.For<ISettingsService>();
            settings.AutoListMembers.Returns(true);
            lsp.IsRunning.Returns(true);
            lsp.SupportsCapability(Arg.Any<string>(), "completionProvider").Returns(true);
            using var model = new RelatedDocumentEditorViewModel(lsp, windowManager,
                Substitute.For<ILocalizationService>(), settings, editors: null).Initialize(
                new RelatedDocumentDefinition(vm.FormDefinition!.Owner, "carried.cpp", path));
            var view = new RelatedDocumentEditorView { DataContext = model };
            var window = new Window { Content = view, Width = 900, Height = 600 };
            windows.Add(window);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var editor = view.FindControl<TextEditor>("TextEditor")!;
            editor.CaretOffset = 3;
            editor.TextArea.Focus();

            await CompleteWordAfterReply(editor, new CompletionItem("total", CompletionItemKind.Variable),
                new CompletionItem("totalCount", CompletionItemKind.Variable));
            CompletionLists(editor).Should().ContainSingle();
            PressCompletionKey(PhysicalKey.Tab);

            editor.Text.Should().Be("total");
            Prompts().Should().Be(0);
            runner!.IsRunning.Should().BeTrue();
            window.Close();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Completing_a_single_match_without_a_reset_requirement_does_not_prompt(bool editableStop)
    {
        debugController.IsSessionActive.Returns(editableStop);
        var vm = OpenForm(completion: true);
        var editor = Show(vm);
        if (editableStop) Halt(vm);
        var before = vm.Document.Text;
        var offset = InCode(vm) + "Unload".Length;
        editor.CaretOffset = offset;
        var ownedTypedLine = false;
        vm.RegionOwnershipChanged += () => ownedTypedLine = true;

        await CompleteWordAfterReply(editor, new CompletionItem("UnloadForm", CompletionItemKind.Function));

        vm.Document.Text.Should().Be(before.Insert(offset, "Form"));
        Prompts().Should().Be(0);
        editor.CaretOffset = vm.Document.TextLength;
        ownedTypedLine.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Completing_with_two_matches_waits_until_one_is_accepted_to_prompt()
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        var offset = InCode(vm) + "Unload".Length;
        editor.CaretOffset = offset;

        await CompleteWordAfterReply(editor, new CompletionItem("UnloadForm", CompletionItemKind.Function),
            new CompletionItem("UnloadOther", CompletionItemKind.Function));

        CompletionLists(editor).Should().ContainSingle();
        vm.Document.Text.Should().Be(before);
        Prompts().Should().Be(0);
        windows[^1].KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        windows[^1].KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        vm.Document.Text.Should().Be(before);
        Prompts().Should().Be(1);
        Answer(MessageBoxResult.Cancel);
        vm.Document.Text.Should().Be(before);
    }

    [AvaloniaFact]
    public async Task A_refused_single_match_leaves_no_prompt_armed_for_an_IDE_edit()
    {
        var debugger = new DebugController();
        var statusBar = Substitute.For<IStatusBarService>();
        var vm = OpenForm(completion: true, debugger: debugger, statusBar: statusBar);
        var editor = Show(vm);
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        var offset = before.IndexOf("Caption", StringComparison.Ordinal);
        editor.CaretOffset = offset + "Caption".Length;
        vm.RefusesTyping(offset, "Caption".Length).Should().BeTrue();
        var prefix = FormCodeText.Prefix(vm.FormDefinition!).Replace("\"Orders\"", "\"Orders and more\"");
        var refused = new TaskCompletionSource<string>();
        // Run the header refresh right after the refusal, ahead of ordinary posted cleanup jobs.
        statusBar.When(s => s.SetTemporaryMessage(vm.ReadOnlyEditMessage, Arg.Any<TimeSpan>())).Do(_ =>
            Dispatcher.UIThread.Post(() =>
            {
                var afterCompletion = vm.Document.Text;
                vm.RefreshPrefix(prefix);
                refused.SetResult(afterCompletion);
            }, DispatcherPriority.Send));

        await CompleteWordAfterReply(editor, new CompletionItem("CaptionLonger", CompletionItemKind.Property));

        var after = await refused.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        after.Should().Be(before);
        vm.Document.Text.Should().Be(before.Replace("\"Orders\"", "\"Orders and more\""));
        Prompts().Should().Be(0);
    }

    [AvaloniaFact]
    public async Task A_refused_list_item_writes_nothing_and_asks_nothing()
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        var offset = before.IndexOf("Caption", StringComparison.Ordinal);
        editor.CaretOffset = offset + "Caption".Length;
        await CompleteWordAfterReply(editor, new CompletionItem("CaptionLonger", CompletionItemKind.Property),
            new CompletionItem("CaptionOther", CompletionItemKind.Property));
        CompletionLists(editor).Should().ContainSingle();

        PressCompletionKey(PhysicalKey.Enter);

        vm.Document.Text.Should().Be(before);
        CompletionLists(editor).Should().BeEmpty();
        Prompts().Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData(PhysicalKey.Enter)]
    [InlineData(PhysicalKey.Space)]
    public async Task A_refused_list_item_consumes_its_accepting_key_in_writable_code(PhysicalKey key)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        var offset = InCode(vm) + "Unload".Length;
        editor.CaretOffset = offset;
        vm.Document.UndoStack.ClearAll();
        var header = vm.Document.GetLocation(InHeader(vm));
        var protectedRange = new HexIDE.Lsp.Messages.Range(new(header.Line - 1, header.Column - 1),
            new(header.Line - 1, header.Column));
        var match = new CompletionItem("UnloadForm", CompletionItemKind.Function,
            AdditionalTextEdits: [new TextEdit(protectedRange, "x")]);
        vm.IsReadOnlyRegion(offset, 0).Should().BeFalse();
        vm.IsReadOnlyRegion(InHeader(vm), 1).Should().BeTrue();

        await CommitAfterReply(editor, single: false, match, key);

        vm.Document.Text.Should().Be(before);
        editor.CaretOffset.Should().Be(offset);
        vm.Document.UndoStack.CanUndo.Should().BeFalse();
        CompletionLists(editor).Should().BeEmpty();
        Prompts().Should().Be(0);

        PressCompletionKey(key);
        Prompts().Should().Be(1);
        Answer(MessageBoxResult.Cancel);
        vm.Document.Text.Should().Be(before);
    }

    // An item another server sends in a syntax that isn't taken here. The Space was gone, and the next word ran on.
    [AvaloniaTheory]
    [InlineData(PhysicalKey.Enter, "\r\n    ")]
    [InlineData(PhysicalKey.Space, " ")]
    public async Task With_nothing_running_a_refused_item_leaves_the_key_that_was_typed(PhysicalKey key, string typed)
    {
        var vm = OpenForm(completion: true, debugger: new DebugController());
        var editor = Show(vm);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        var offset = InCode(vm) + "Unload".Length;
        editor.CaretOffset = offset;

        await CommitAfterReply(editor, single: false, new CompletionItem("UnloadForm", CompletionItemKind.Snippet,
            InsertText: "${1/a/b/}", InsertTextFormat: 2), key);

        vm.Document.Text.Should().Be(before.Insert(offset, typed));
        Prompts().Should().Be(0);
    }

    [AvaloniaFact]
    public async Task An_empty_list_insertion_does_not_ask_to_reset()
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        StartInterpreterWithForm(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        editor.CaretOffset = InCode(vm) - 2;
        await CompleteWordAfterReply(editor,
            new CompletionItem("Empty", CompletionItemKind.Function, InsertText: ""));
        CompletionLists(editor).Should().ContainSingle();

        PressTab();

        vm.Document.Text.Should().Be(before);
        CompletionLists(editor).Should().BeEmpty();
        Prompts().Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData(MessageBoxResult.Cancel)]
    [InlineData(MessageBoxResult.Ok)]
    public async Task A_snippet_completion_that_opens_the_prompt_leaves_no_choice_picker(MessageBoxResult result)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        await StartInterpreterAtBreakpoint(vm, debugger);
        var before = vm.Document.Text;
        var offset = InCode(vm);
        AcceptChoiceSnippet(editor, offset);
        Prompts().Should().Be(1);
        var edited = before.Remove(offset, "Unload".Length).Insert(offset, "Hide");
        vm.Document.Text.Should().Be(before);
        var openWhilePrompting = CompletionLists(editor).Count();
        Answer(result);

        var reset = result == MessageBoxResult.Ok;
        AssertRunAfterAnswer(debugger, reset);
        vm.Document.Text.Should().Be(reset ? edited : before);
        CompletionLists(editor).Should().BeEmpty("the snippet opened a reset prompt (pickers open while prompting: {0})", openWhilePrompting);
        openWhilePrompting.Should().Be(0);
    }

    [AvaloniaFact]
    public void The_prompt_closes_a_snippet_choice_picker_that_was_already_open()
    {
        var vm = OpenForm(completion: true);
        var editor = Show(vm);
        debugController.IsSessionActive.Returns(false);
        var offset = InCode(vm);
        AcceptChoiceSnippet(editor, offset);
        CompletionLists(editor).Should().ContainSingle();
        debugController.IsSessionActive.Returns(true);
        var openWhenAsked = -1;
        windowManager.TaskModalMessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.OkCancel, Arg.Any<MessageBoxIcon>(), Arg.Any<Window?>())
            .Returns(_ =>
            {
                openWhenAsked = CompletionLists(editor).Count();
                return answer.Task;
            });

        windows[^1].KeyTextInput("x");
        Dispatcher.UIThread.RunJobs();
        Prompts().Should().Be(1);
        Answer(MessageBoxResult.Cancel);

        openWhenAsked.Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData("${1:${2|Hide,Show|}} $1$0")]
    [InlineData("${1:${2|Hide,Show|}}$0")]
    public async Task Cancel_ends_a_snippet_committed_at_the_breakpoint(string snippet)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        await StartInterpreterAtBreakpoint(vm, debugger);
        var before = vm.Document.Text;
        var offset = InCode(vm);
        AcceptChoiceSnippet(editor, offset, snippet);
        Prompts().Should().Be(1);
        Answer(MessageBoxResult.Cancel);

        AssertRunAfterAnswer(debugger, reset: false);
        vm.Document.Text.Should().Be(before);
        AssertTabEditsNormally(editor);
    }

    // Guard rows, the same on main: after OK the edit stands, so the snippet is still there to fill in, its links included.
    [AvaloniaTheory]
    [InlineData("Debug.Print Abs($0): Unload", "Debug.Print Abs(4): Unload")]
    [InlineData("Debug.Print ${1:x}+$1: Unload$0", "Debug.Print 4+4: Unload")]
    public async Task After_OK_a_snippet_committed_at_the_breakpoint_can_be_filled_in(string snippet, string filled)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        await StartInterpreterAtBreakpoint(vm, debugger);
        var before = vm.Document.Text;
        var offset = InCode(vm);
        AcceptChoiceSnippet(editor, offset, snippet);
        Prompts().Should().Be(1);
        Answer(MessageBoxResult.Ok);

        editor.TextArea.Focus();
        windows[^1].KeyTextInput("4");
        Dispatcher.UIThread.RunJobs();

        vm.Document.Text.Should().Be(before.Remove(offset, "Unload".Length).Insert(offset, filled));
    }

    [AvaloniaTheory]
    [InlineData(MessageBoxResult.Cancel, false)]
    [InlineData(MessageBoxResult.Ok, false)] // Guard row, the same on main: the link carries the edit to the other field.
    [InlineData(MessageBoxResult.Cancel, true)]
    [InlineData(MessageBoxResult.Ok, true)] // The same, with the snippet in the other pane from the edit.
    [InlineData(MessageBoxResult.None, false)] // The prompt closed with no button pressed counts as Cancel.
    public async Task Cancel_ends_a_snippet_that_was_active_before_the_run_and_OK_keeps_it(MessageBoxResult result, bool split)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var primary = Show(vm);
        var snippetEditor = split ? Split() : primary;
        snippetEditor.TextArea.Focus();
        var offset = InCode(vm);
        AcceptChoiceSnippet(snippetEditor, offset, "Debug.Print ${1|1,2|}+${2:${3:3}}+$1: Unload$0");
        var before = vm.Document.Text;
        before.Should().Contain("Debug.Print 1+3+1: Unload Me");
        await StartInterpreterAtBreakpoint(vm, debugger);
        snippetEditor.TextArea.Selection.GetText().Should().Be("1");

        var field = offset + "Debug.Print ".Length;
        if (split)
        {
            primary.TextArea.Focus();
            primary.Select(field, 1);
        }
        windows[^1].KeyTextInput("4");
        Dispatcher.UIThread.RunJobs();
        Prompts().Should().Be(1);
        Answer(result);

        var reset = result == MessageBoxResult.Ok;
        AssertRunAfterAnswer(debugger, reset);
        vm.Document.Text.Should().Be(reset ? before.Replace("1+3+1", "4+3+4", StringComparison.Ordinal) : before);
        if (reset) return;
        snippetEditor.TextArea.Focus();
        AssertTabEditsNormally(snippetEditor);
    }

    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task Cancelling_a_completion_ends_the_snippet_that_was_active_before_the_run(bool single, bool split)
    {
        var debugger = new DebugController();
        var vm = OpenForm(completion: true, debugger: debugger);
        var editor = Show(vm);
        if (split) editor = Split();
        editor.TextArea.Focus();
        AcceptChoiceSnippet(editor, InCode(vm), "${1:Unload} ${2:Here}$0");
        editor.SelectedText.Should().Be("Unload");
        await StartInterpreterAtBreakpoint(vm, debugger);
        editor.TextArea.Focus();
        var before = vm.Document.Text;
        var offset = before.IndexOf("Unload Here", StringComparison.Ordinal) + "Unload".Length;
        editor.CaretOffset = offset;

        await CommitAfterReply(editor, single, new CompletionItem("UnloadForm", CompletionItemKind.Function));

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Be(before);
        editor.CaretOffset.Should().Be(offset);
        Answer(MessageBoxResult.Cancel);
        vm.Document.Text.Should().Be(before);
        AssertRunAfterAnswer(debugger, reset: false);
        AssertTabEditsNormally(editor);
    }

    [AvaloniaFact]
    public async Task A_completion_reply_from_before_the_prompt_cannot_open_a_list_afterwards()
    {
        var vm = OpenForm(completion: true);
        var editor = Show(vm);
        StopAtBreakpoint(vm);
        var reply = new TaskCompletionSource<CompletionItem[]>();
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>()).Returns(reply.Task);
        editor.CaretOffset = InCode(vm) + 1;
        var complete = ApplicationCommands.CompleteWordCommand.Gestures.Single();
        Press(editor, complete.Key, complete.KeyModifiers);
        var pending = CodeEditorView.PendingKeyRequestsOf(editor);
        pending.Should().NotBeNull();

        Press(editor, Key.Back);
        Prompts().Should().Be(1);
        Answer(MessageBoxResult.Cancel);
        reply.SetResult([new CompletionItem("Unload", CompletionItemKind.Function), new CompletionItem("UnloadForm", CompletionItemKind.Function)]);
        await pending!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        CompletionLists(editor).Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_clipboard_edit_closes_an_open_completion_list_when_it_prompts(bool paste)
    {
        var vm = OpenForm(completion: true);
        var editor = Show(vm);
        StopAtBreakpoint(vm);
        await TopLevel.GetTopLevel(editor)!.Clipboard!.SetTextAsync("Pasted ");
        editor.CaretOffset = InCode(vm) + 1;
        var complete = ApplicationCommands.CompleteWordCommand.Gestures.Single();
        Press(editor, complete.Key, complete.KeyModifiers);
        CompletionLists(editor).Should().ContainSingle();
        var openWhenAsked = -1;
        windowManager.TaskModalMessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.OkCancel, Arg.Any<MessageBoxIcon>(), Arg.Any<Window?>())
            .Returns(_ =>
            {
                openWhenAsked = CompletionLists(editor).Count();
                return answer.Task;
            });
        var before = vm.Document.Text;
        var clipboard = (paste ? ApplicationCommands.PasteCommand : ApplicationCommands.CutCommand).Gestures[0];

        Press(editor, clipboard.Key, clipboard.KeyModifiers);
        for (var i = 0; i < 50 && vm.Document.Text == before; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        vm.Document.Text.Should().NotBe(before);
        Prompts().Should().Be(1);
        Answer(MessageBoxResult.Cancel);
        vm.Document.Text.Should().Be(before);
        openWhenAsked.Should().Be(0);
        CompletionLists(editor).Should().BeEmpty();
    }

    // ── Only an edit that lands asks ────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void TypingInCodeWhileRunningAsksToReset()
    {
        // The control: proves the run is in progress and the prompt reachable in this harness.
        var vm = OpenForm();
        var editor = Show(vm);
        editor.CaretOffset = InCode(vm);

        Type(editor, "x");

        Prompts().Should().Be(1);
        vm.Document.Text.Should().Contain("xUnload Me", "VB6 lets the edit appear while it asks");
    }

    // Asked over the editor's own window, which it holds. Over the active window, often the running form when a tool typed
    // the key, it left the code usable under it, and the next keys went in, to be reverted with the edit (#1290). VB6's
    // prompt holds the IDE and the running program together (measured, #1329), as the task-modal path now does (#1366).
    [AvaloniaFact]
    public void The_prompt_is_asked_over_the_editor_s_window()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        editor.CaretOffset = InCode(vm);

        Type(editor, "x");

        windowManager.Received(1).TaskModalMessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.OkCancel,
            Arg.Any<MessageBoxIcon>(), TopLevel.GetTopLevel(editor) as Window);
    }

    [AvaloniaFact]
    public void TypingInTheHeaderWhileRunningDoesNotAsk()
    {
        // The header refuses the keystroke, so nothing was edited and there is nothing to reset the run for.
        var vm = OpenForm();
        var editor = Show(vm);
        var before = vm.Document.Text;
        editor.CaretOffset = InHeader(vm);

        Type(editor, "x");

        vm.Document.Text.Should().Be(before, "the fixture must actually be refused");
        Prompts().Should().Be(0);
    }

    [AvaloniaFact]
    public void EnterInTheHeaderWhileRunningDoesNotAsk()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        var before = vm.Document.Text;
        editor.CaretOffset = InHeader(vm);

        Press(editor, Key.Enter);

        vm.Document.Text.Should().Be(before);
        Prompts().Should().Be(0);
    }

    [AvaloniaFact]
    public void BackspaceInCodeWhileRunningAsksToReset()
    {
        // The control for the key route: without it, the refusals below would pass for a key that never arrived.
        var vm = OpenForm();
        var editor = Show(vm);
        editor.CaretOffset = InCode(vm) + 1;

        Press(editor, Key.Back);

        vm.Document.Text.Should().Contain("nload Me").And.NotContain("Unload Me");
        Prompts().Should().Be(1);
    }

    [AvaloniaFact]
    public void TabInCodeWhileRunningAsksToReset()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        editor.CaretOffset = InCode(vm);

        var window = windows[0];
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        vm.Document.Text.Should().Contain("        Unload Me");
        Prompts().Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData(Key.D)]
    [InlineData(Key.Back)]
    [InlineData(Key.Delete)]
    public void LibraryDeletionWhileRunningAsksToReset(Key key)
    {
        var vm = OpenForm();
        var editor = Show(vm);
        var before = vm.Document.Text;
        editor.CaretOffset = InCode(vm) + (key == Key.Back ? "Unload".Length : 0);
        var gesture = key == Key.D
            ? AvaloniaEditCommands.DeleteLine.Gesture!
            : editor.TextArea.DefaultInputHandler.Editing.KeyBindings.First(b =>
                b.Command == (key == Key.Back ? EditingCommands.DeletePreviousWord : EditingCommands.DeleteNextWord)).Gesture!;

        Press(editor, gesture.Key, gesture.KeyModifiers);

        vm.Document.Text.Should().NotContain("Unload Me", "the deletion must actually land");
        Prompts().Should().Be(1);
        Answer(MessageBoxResult.No);
        vm.Document.Text.Should().Be(before);
    }

    [AvaloniaFact]
    public void DeleteLineInTheHeaderWhileRunningDoesNotAsk()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        var before = vm.Document.Text;
        editor.CaretOffset = InHeader(vm);
        var gesture = AvaloniaEditCommands.DeleteLine.Gesture!;

        Press(editor, gesture.Key, gesture.KeyModifiers);

        vm.Document.Text.Should().Be(before);
        Prompts().Should().Be(0);
    }

    [AvaloniaFact]
    public void BackspaceAtTheStartOfTheCodeWhileRunningDoesNotAsk()
    {
        // The first character of code: Backspace would delete the header's last line break, which is refused.
        var vm = OpenForm();
        var editor = Show(vm);
        var before = vm.Document.Text;
        editor.CaretOffset = vm.Document.Text.IndexOf("Option Explicit", StringComparison.Ordinal);

        Press(editor, Key.Back);

        vm.Document.Text.Should().Be(before);
        Prompts().Should().Be(0);
    }

    [AvaloniaFact]
    public async Task PastingInCodeWhileRunningAsksToReset()
    {
        // A paste can land after the key that asked for it has been handled, because the clipboard is read
        // asynchronously; asking only while that key is being handled would let it in without a prompt.
        var vm = OpenForm();
        var editor = Show(vm);
        var clipboard = TopLevel.GetTopLevel(editor)!.Clipboard!;
        await clipboard.SetTextAsync("Pasted ");
        Dispatcher.UIThread.RunJobs();
        editor.CaretOffset = InCode(vm);

        editor.TextArea.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent, Key = Key.V, KeyModifiers = HexIDE.ApplicationCommands.PasteCommand.Gestures[0].KeyModifiers,
        });
        for (var i = 0; i < 50 && !vm.Document.Text.Contains("Pasted ", StringComparison.Ordinal); i++)
        {
            await Task.Delay(10, CancellationToken.None);
            Dispatcher.UIThread.RunJobs();
        }

        vm.Document.Text.Should().Contain("Pasted Unload Me", "the paste must actually land for this to test anything");
        Prompts().Should().Be(1);
    }

    [AvaloniaFact]
    public async Task PastingInTheHeaderWhileRunningDoesNotAsk()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        var clipboard = TopLevel.GetTopLevel(editor)!.Clipboard!;
        await clipboard.SetTextAsync("Pasted ");
        Dispatcher.UIThread.RunJobs();
        var before = vm.Document.Text;
        editor.CaretOffset = InHeader(vm);

        editor.TextArea.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent, Key = Key.V, KeyModifiers = HexIDE.ApplicationCommands.PasteCommand.Gestures[0].KeyModifiers,
        });
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(10, CancellationToken.None);
            Dispatcher.UIThread.RunJobs();
        }

        vm.Document.Text.Should().Be(before);
        Prompts().Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void DeleteWithNoSelectionDeletesTheNextCharacter(bool viaCommand, bool running)
    {
        debugController.IsSessionActive.Returns(running);
        var vm = OpenForm();
        var editor = Show(vm);
        var before = vm.Document.Text;
        var offset = InCode(vm) + 2;
        editor.CaretOffset = offset;

        if (viaCommand)
        {
            ((CodeEditorView)windows[^1].Content!).Delete.Execute(null);
            Dispatcher.UIThread.RunJobs();
        }
        else
            Press(editor, Key.Delete);

        vm.Document.Text.Should().Be(before.Remove(offset, 1));
        editor.CaretOffset.Should().Be(offset);
        Prompts().Should().Be(running ? 1 : 0);
        if (running)
            Answer(MessageBoxResult.No);
        else
            editor.Undo();
        vm.Document.Text.Should().Be(before);
    }

    [AvaloniaFact]
    public void DeletingASelectionInCodeWhileRunningAsksToReset()
    {
        // Delete is bound to the code window's Delete command, which takes the key before the text area sees it,
        // so the command must arm the reset prompt itself.
        var vm = OpenForm();
        var editor = Show(vm);
        editor.Select(InCode(vm), "Unload ".Length);

        Press(editor, Key.Delete);

        vm.Document.Text.Should().NotContain("Unload Me", "the delete must actually land for this to test anything");
        Prompts().Should().Be(1);
    }

    [AvaloniaFact]
    public void DeletingASelectionInTheHeaderWhileRunningDoesNotAsk()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        var before = vm.Document.Text;
        editor.Select(InHeader(vm), "\"Orders\"".Length);

        Press(editor, Key.Delete);

        vm.Document.Text.Should().Be(before);
        Prompts().Should().Be(0);
    }

    [AvaloniaFact]
    public async Task CuttingCodeWhileRunningAsksToReset()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        editor.Select(InCode(vm), "Unload ".Length);

        editor.TextArea.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent, Key = Key.X, KeyModifiers = HexIDE.ApplicationCommands.CutCommand.Gestures[0].KeyModifiers,
        });
        for (var i = 0; i < 50 && vm.Document.Text.Contains("Unload Me", StringComparison.Ordinal); i++)
        {
            await Task.Delay(10, CancellationToken.None);
            Dispatcher.UIThread.RunJobs();
        }

        vm.Document.Text.Should().NotContain("Unload Me", "the cut must actually land for this to test anything");
        Prompts().Should().Be(1);
    }

    [AvaloniaFact]
    public async Task CuttingHeaderTextWhileRunningDoesNotAsk()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        var before = vm.Document.Text;
        editor.Select(InHeader(vm), "\"Orders\"".Length);

        editor.TextArea.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent, Key = Key.X, KeyModifiers = HexIDE.ApplicationCommands.CutCommand.Gestures[0].KeyModifiers,
        });
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(10, CancellationToken.None);
            Dispatcher.UIThread.RunJobs();
        }

        vm.Document.Text.Should().Be(before);
        Prompts().Should().Be(0);
    }

    [AvaloniaFact]
    public void ChangingAFormsLayoutWhilePaused()
    {
        // The code-editor delta's scenario: a designer change made while a run is paused shows no prompt. It reaches
        // the window the way a designer commit does, through the header refresher, which re-renders the form and
        // replaces the header in the open window.
        var vm = OpenForm();
        Show(vm);
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(new List<BaseEditorWindowViewModel> { vm });
        using var refresher = new HeaderRefresher(new EventBus(), dock, new BreakpointService(), new BookmarkService());
        var form = vm.FormDefinition!;
        var code = vm.BufferBody;

        form.Components.Single(c => c.BaseClass.VBTypeName == "VB.Form")
            .SetProperty(VBProperties.CaptionProperty, "Orders and more");
        refresher.LayoutChanged(form);
        Dispatcher.UIThread.RunJobs();

        vm.Document.Text.Should().Contain("\"Orders and more\"", "the premise: the change reached the window's header");
        vm.BufferBody.Should().Be(code);
        Prompts().Should().Be(0);
    }

    [AvaloniaFact]
    public void ARefusedKeystrokeDoesNotLeaveThePromptWaitingForTheNextChange()
    {
        // The keystroke arms the prompt and writes nothing. If it stayed armed, the next change of any kind would
        // ask to reset the run on its behalf, a designer change included.
        var vm = OpenForm();
        var editor = Show(vm);
        editor.CaretOffset = InHeader(vm);
        Type(editor, "x");

        vm.RefreshPrefix(FormCodeText.Prefix(vm.FormDefinition!).Replace("\"Orders\"", "\"Orders and more\""));
        Dispatcher.UIThread.RunJobs();

        Prompts().Should().Be(0);
    }

    // ── What "Cancel" puts back ─────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void CancelRevertsTheEdit()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        var before = vm.Document.Text;
        editor.CaretOffset = InCode(vm);

        Type(editor, "x");
        Answer(MessageBoxResult.Cancel);

        vm.Document.Text.Should().Be(before);
    }

    [AvaloniaFact]
    public void CancelLeavesWhatTheEditDidNotTouchWhereItWas()
    {
        // Only the span that differs is replaced. A whole-body replace would also restore the text, and would move
        // every anchor in the code, the folds and the caret among them, to the start of the replaced span.
        var vm = OpenForm();
        var editor = Show(vm);
        var endSub = vm.Document.Text.LastIndexOf("End Sub", StringComparison.Ordinal);
        var anchor = vm.Document.CreateAnchor(endSub);
        editor.CaretOffset = InCode(vm);

        Type(editor, "x");
        Answer(MessageBoxResult.Cancel);

        anchor.IsDeleted.Should().BeFalse();
        anchor.Offset.Should().Be(endSub, "the revert must not have replaced text the edit never touched");
    }

    [AvaloniaFact]
    public void OKKeepsTheEdit()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        editor.CaretOffset = InCode(vm);

        Type(editor, "x");
        Answer(MessageBoxResult.Ok);

        vm.Document.Text.Should().Contain("xUnload Me");
    }

    [AvaloniaFact]
    public void CancelAfterAHeaderRefreshKeepsTheNewHeaderAndRevertsOnlyTheEdit()
    {
        // The defect: the revert restored a whole-buffer snapshot holding the OLD header while the prefix held
        // the new one, and the split is by the prefix's length, so the next flush took the body from the
        // wrong offset. A designer commit or a save landing while the prompt is open does exactly that.
        var vm = OpenForm();
        var editor = Show(vm);
        var code = vm.BufferBody;
        editor.CaretOffset = InCode(vm);

        Type(editor, "x");
        var grown = FormCodeText.Prefix(vm.FormDefinition!).Replace("\"Orders\"", "\"Orders and more\"");
        vm.RefreshPrefix(grown);
        Answer(MessageBoxResult.Cancel);

        vm.Document.Text.Should().Be(grown + code, "the header the designer wrote stays, and the edit goes");
        vm.BufferBody.Should().Be(code, "the split must agree with the text, or the next flush cuts the code");
    }

    [AvaloniaFact]
    public void CancelAfterAHeaderRefreshPutsTheCaretBackOnTheSameCode()
    {
        // Measured live before this was fixed: the caret came back at its old offset, which a longer header had
        // moved to the line above.
        var vm = OpenForm();
        var editor = Show(vm);
        editor.CaretOffset = InCode(vm);

        Type(editor, "x");
        vm.RefreshPrefix(FormCodeText.Prefix(vm.FormDefinition!).Replace("\"Orders\"", "\"Orders and more\""));
        Answer(MessageBoxResult.Cancel);

        editor.CaretOffset.Should().Be(InCode(vm));
    }

    [AvaloniaFact]
    public void CancelAfterAHeaderThatShrankStillSplitsInTheRightPlace()
    {
        // The other direction: a header that got shorter, where a stale split takes header text into the body.
        var vm = OpenForm();
        var editor = Show(vm);
        var code = vm.BufferBody;
        editor.CaretOffset = InCode(vm);

        Type(editor, "x");
        var shrunk = FormCodeText.Prefix(vm.FormDefinition!).Replace("   Caption         =   \"Orders\"\r\n", "");
        vm.RefreshPrefix(shrunk);
        Answer(MessageBoxResult.Cancel);

        vm.Document.Text.Should().Be(shrunk + code);
        vm.BufferBody.Should().Be(code);
    }

    [AvaloniaFact]
    public void Typing_in_the_editable_lines_updates_the_definition_without_prompting()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        Halt(vm);
        editor.CaretOffset = InCode(vm);

        Type(editor, "x");

        Prompts().Should().Be(0);
        vm.FormDefinition!.Code.Should().Contain("xUnload Me").And.Be(vm.BufferBody);
    }

    [AvaloniaTheory]
    [InlineData("Private Sub cmdOK_Click")]
    [InlineData("End Sub")]
    public void Typing_on_the_declaration_or_end_line_prompts(string text)
    {
        var vm = OpenForm();
        var editor = Show(vm);
        Halt(vm);
        editor.CaretOffset = vm.Document.Text.IndexOf(text, StringComparison.Ordinal);

        Type(editor, "x");

        vm.Document.Text.Should().Contain("x" + text);
        Prompts().Should().Be(1);
        Answer(MessageBoxResult.Cancel);
    }

    [AvaloniaFact]
    public void Adding_a_line_prompts_when_the_line_count_is_fixed()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        Halt(vm, mayChange: false);
        editor.CaretOffset = InCode(vm);
        var lines = vm.Document.LineCount;

        Press(editor, Key.Enter);

        vm.Document.LineCount.Should().Be(lines + 1);
        Prompts().Should().Be(1);
        Answer(MessageBoxResult.Cancel);
    }

    [AvaloniaFact]
    public void Adding_a_line_moves_the_end_of_the_editable_range()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        var stop = Halt(vm);
        editor.CaretOffset = InCode(vm);
        var lines = vm.Document.LineCount;

        Press(editor, Key.Enter);
        vm.Document.LineCount.Should().Be(lines + 1);
        Prompts().Should().Be(0);
        vm.Document.GetLineByOffset(InCode(vm)).LineNumber.Should().Be(stop.EditableLines!.Value.Last + 1);
        editor.CaretOffset = InCode(vm);
        Type(editor, "x");

        Prompts().Should().Be(0);
        vm.FormDefinition!.Code.Should().Contain("xUnload Me").And.Be(vm.BufferBody);
    }

    [AvaloniaFact]
    public void Indenting_the_body_and_end_line_still_prompts()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        Halt(vm);
        var body = vm.Document.GetLineByOffset(InCode(vm));
        var end = body.NextLine!;
        editor.Select(body.Offset, end.EndOffset - body.Offset);
        var changedLines = new List<int>();
        void Changing(object? sender, DocumentChangeEventArgs e) =>
            changedLines.Add(vm.Document.GetLineByOffset(e.Offset).LineNumber);
        vm.Document.Changing += Changing;

        var window = windows[0];
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        vm.Document.Changing -= Changing;
        changedLines.Should().Equal(body.LineNumber, end.LineNumber);
        Prompts().Should().Be(1);
        Answer(MessageBoxResult.Cancel);
    }

    [AvaloniaTheory]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, false)]
    public async Task Clipboard_edits_respect_the_range(bool paste, bool mayChange, bool editEndLine)
    {
        var vm = OpenForm();
        var editor = Show(vm);
        Halt(vm, mayChange);
        var offset = editEndLine ? vm.Document.Text.IndexOf("End Sub", StringComparison.Ordinal) : InCode(vm);
        if (paste)
        {
            await TopLevel.GetTopLevel(editor)!.Clipboard!.SetTextAsync("Pasted ");
            editor.CaretOffset = offset;
        }
        else
            editor.Select(offset, "Unload ".Length);
        var before = vm.Document.Text;
        var gesture = (paste ? ApplicationCommands.PasteCommand : ApplicationCommands.CutCommand).Gestures[0];

        Press(editor, gesture.Key, gesture.KeyModifiers);
        for (var i = 0; i < 50 && vm.Document.Text == before; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        vm.Document.Text.Should().NotBe(before);
        var prompts = editEndLine || (paste && !mayChange) ? 1 : 0;
        Prompts().Should().Be(prompts);
        if (prompts != 0)
            Answer(MessageBoxResult.Cancel);
        vm.FormDefinition!.Code.Should().Be(vm.BufferBody);
    }

    [AvaloniaFact]
    public void Undo_and_redo_of_an_edit_update_the_definition_without_prompting()
    {
        var vm = OpenForm();
        var editor = Show(vm);
        Halt(vm);
        var before = vm.BufferBody;
        editor.CaretOffset = InCode(vm);
        Type(editor, "x");
        var typed = vm.BufferBody;
        vm.FormDefinition!.Code.Should().Be(typed);

        var undo = ApplicationCommands.UndoCommand.Gestures[0];
        Press(editor, undo.Key, undo.KeyModifiers);
        vm.BufferBody.Should().Be(before);
        vm.FormDefinition.Code.Should().Be(before);

        var redo = ApplicationCommands.RedoCommand.Gestures[0];
        Press(editor, redo.Key, redo.KeyModifiers);
        vm.BufferBody.Should().Be(typed);
        vm.FormDefinition.Code.Should().Be(typed);
        Prompts().Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cancel_restores_the_editable_range_after_a_change_across_its_boundary(bool split)
    {
        var vm = OpenForm();
        var editor = Show(vm);
        Halt(vm);
        var view = (CodeEditorView)windows[^1].Content!;
        if (split)
        {
            view.ToggleSplit();
            Dispatcher.UIThread.RunJobs();
        }
        var before = vm.BufferBody;
        var start = vm.Document.Text.IndexOf("cmdOK_Click", StringComparison.Ordinal);
        editor.Select(start, InCode(vm) - start + 1);
        Press(editor, Key.Delete);
        Prompts().Should().Be(1);

        Answer(MessageBoxResult.Cancel);
        vm.FormDefinition!.Code.Should().Be(before);
        if (split)
        {
            var pane = view.FindControl<Grid>("SplitHost")!.Children.OfType<CodeEditorView>().Single();
            editor = pane.FindControl<TextEditor>("TextEditor")!;
            editor.TextArea.Focus();
        }
        editor.CaretOffset = InCode(vm);
        Type(editor, "x");

        Prompts().Should().Be(1);
        vm.FormDefinition.Code.Should().Contain("xUnload Me").And.Be(vm.BufferBody);
    }

    [AvaloniaTheory]
    [InlineData("other document")]
    [InlineData("no range")]
    [InlineData("continued")]
    public void Leaving_an_editable_stop_restores_the_prompt(string next)
    {
        var vm = OpenForm();
        var editor = Show(vm);
        var stop = Halt(vm);
        if (next == "continued")
        {
            debugController.State.Returns(DebugState.Running);
            debugController.CurrentStop.Returns((StoppedInfo?)null);
            debugController.Continued += Raise.Event<Action>();
        }
        else
            StopAt(next == "no range" ? stop with { EditableLines = null } : stop with { Module = "Other" });
        editor.CaretOffset = InCode(vm);

        Type(editor, "x");

        vm.Document.Text.Should().Contain("xUnload Me");
        Prompts().Should().Be(1);
        Answer(MessageBoxResult.Cancel);
    }

    [AvaloniaFact]
    public void Replacing_content_without_a_view_updates_the_definition_at_the_halt()
    {
        var vm = OpenForm();
        Halt(vm);

        vm.ReplaceContent(vm.Document.Text.Replace("Unload Me", "' fixed")).Refusal.Should().BeNull();

        vm.FormDefinition!.Code.Should().Contain("' fixed").And.Be(vm.BufferBody);
    }

    [AvaloniaFact]
    public void Undo_of_a_header_write_does_not_publish_code_with_a_stale_prefix()
    {
        var vm = OpenForm(startsWithOptionExplicit: true);
        var editor = Show(vm);
        Halt(vm);
        var published = new List<string>();
        var form = vm.FormDefinition!;
        form.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FormDefinition.Code))
                published.Add(form.Code);
        };
        vm.RefreshPrefix(FormCodeText.Prefix(form).Replace("\"Orders\"", "\"Orders more\""));
        editor.CaretOffset = InCode(vm);
        Type(editor, "x");
        var undo = ApplicationCommands.UndoCommand.Gestures[0];

        Press(editor, undo.Key, undo.KeyModifiers);
        form.Code.Should().StartWith("Option Explicit").And.Be(vm.BufferBody);
        Press(editor, undo.Key, undo.KeyModifiers);
        form.Code.Should().StartWith("Option Explicit").And.Be(vm.BufferBody);

        published.Should().NotBeEmpty().And.OnlyContain(code => code.StartsWith("Option Explicit", StringComparison.Ordinal));
    }
}
