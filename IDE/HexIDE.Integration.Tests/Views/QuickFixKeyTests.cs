using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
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
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Views;

/// <summary>Ctrl+. opens the quick fixes at the caret, for a problem anywhere on its line.</summary>
public class QuickFixKeyTests : IDisposable
{
    private readonly ILspClient client = Substitute.For<ILspClient>();
    private readonly IWindowManager messages = Substitute.For<IWindowManager>();
    private readonly ModuleDefinition module;
    private readonly CodeEditorViewModel vm;
    private readonly CodeEditorView view;
    private readonly Window window;
    private readonly TextEditor editor;
    private readonly TextBox elsewhere = new();
    private readonly string uri;
    private readonly string before;
    private readonly Diagnostic problem;
    private int asked;

    public QuickFixKeyTests()
    {
        client.IsRunning.Returns(true);
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        settings.AutoListMembers.Returns(true);
        var localization = new LocalizationService();
        localization.Apply("en");
        vm = new CodeEditorViewModel(messages, Substitute.For<IEditorService>(), Substitute.For<IProjectService>(),
            Substitute.For<IEventBus>(), client, settings, Substitute.For<IStatusBarService>(), new BookmarkService(),
            new BreakpointService(), Substitute.For<IDebugController>(), new RunScope(), localization);
        module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "Module1", ModuleKind.StandardModule)
        {
            AbsolutePath = Path.Combine(Path.GetTempPath(), "HexIDE-quick-fix-key", "Module1.bas")
        };
        module.UpdateCode("Option Explicit\r\nPublic Sub Greet()\r\n    Greet\r\nEnd Sub\r\n");
        vm.Initialize(module);
        view = new CodeEditorView { DataContext = vm };
        var both = new DockPanel();
        DockPanel.SetDock(elsewhere, Avalonia.Controls.Dock.Top);
        both.Children.Add(elsewhere);
        both.Children.Add(view);
        window = new Window { Content = both, Width = 900, Height = 500 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        editor = view.FindControl<TextEditor>("TextEditor")!;
        editor.TextArea.Focus();
        uri = vm.GetDocumentUriPublic();
        before = vm.Document.Text;

        var at = vm.Document.GetLocation(OffsetOf("    Greet\r") + 4);
        problem = new(new(new(at.Line - 1, at.Column - 1), new(at.Line - 1, at.Column + 4)), "problem");
        client.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(client, new PublishDiagnosticsParams(uri, [problem]));
        CaretTo("    Greet\r");   // on its line, and not in it
    }

    public void Dispose()
    {
        window.Close();
        vm.Dispose();
        Dispatcher.UIThread.RunJobs();
        GC.SuppressFinalize(this);
    }

    private int OffsetOf(string text) => vm.Document.Text.IndexOf(text, StringComparison.Ordinal);

    private void CaretTo(string text)
    {
        editor.CaretOffset = OffsetOf(text);
        Dispatcher.UIThread.RunJobs();
    }

    private static OfferedCodeAction Fix(string title, string server = "one", string? disabled = null, WorkspaceEdit? edit = null) =>
        new(server, title, disabled, edit, null, ServerDisplayName: "Server_" + server);

    private void Answers(Func<Task<OfferedCodeAction[]>> answer) =>
        client.RequestCodeActionsAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            asked++;
            return answer();
        });

    private void Offers(params OfferedCodeAction[] fixes) => Answers(() => Task.FromResult(fixes));

    private void PressKey()
    {
        window.KeyPress(Key.OemPeriod, RawInputModifiers.Control, PhysicalKey.Period, null);
        Dispatcher.UIThread.RunJobs();
    }

    private MenuFlyout? List => FlyoutBase.GetAttachedFlyout(view.FindControl<Border>("QuickFixAnchor")!) is MenuFlyout { IsOpen: true } open ? open : null;

    // One that can't be chosen is in brackets.
    private string[]? Items => List?.Items.Cast<MenuItem>().Select(item => item.IsEnabled ? (string)item.Header! : $"({item.Header})").ToArray();

    [AvaloniaFact]
    public async Task The_key_opens_the_fixes_for_the_problem_on_the_line_and_types_nothing()
    {
        Offers(Fix("Not now", disabled: "save first"), Fix("Rename my_var"), Fix("Other"));

        PressKey();

        Items.Should().Equal("(Not now — save first)", "Rename my__var", "Other");
        window.FocusManager!.GetFocusedElement().Should().BeSameAs(List!.Items[1], "Enter takes the first that can be applied");
        vm.Document.Text.Should().Be(before);
        await client.Received(1).RequestCodeActionsAsync(uri, problem.Range,
            Arg.Is<Diagnostic[]>(problems => problems.Length == 1 && ReferenceEquals(problems[0], problem)), Arg.Any<CancellationToken>());
    }

    [AvaloniaFact]
    public void With_several_servers_each_ones_name_stands_above_its_fixes()
    {
        Offers(Fix("A", "one"), Fix("B", "two"), Fix("C", "one"));

        PressKey();

        Items.Should().Equal("(Server__one)", "A", "C", "(Server__two)", "B");
        window.FocusManager!.GetFocusedElement().Should().BeSameAs(List!.Items[1]);
    }

    [AvaloniaTheory]
    [InlineData("no problem on the line", 0)]
    [InlineData("the server has no fix for it", 1)]
    [InlineData("no server", 0)]
    public void Without_a_fix_it_says_so(string why, int requests)
    {
        Offers();
        if (why == "no problem on the line") CaretTo("End Sub");
        if (why == "no server")
            client.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(client, new PublishDiagnosticsParams(uri, []));

        PressKey();

        Items.Should().Equal("(_No applicable actions.)");
        asked.Should().Be(requests);

        List!.Hide();
        Dispatcher.UIThread.RunJobs();
        editor.TextArea.IsKeyboardFocusWithin.Should().BeTrue();
        PressKey();
        Items.Should().NotBeNull("it answers the next time as well");
    }

    // The keyboard is still in the code then, and the message isn't in its way.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_next_key_takes_the_message_away_and_typing_goes_on(bool escape)
    {
        Offers();
        PressKey();
        Items.Should().Equal("(_No applicable actions.)");

        if (escape) window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        else
        {
            window.KeyPress(Key.X, RawInputModifiers.None, PhysicalKey.X, "x");
            window.KeyTextInput("x");
        }
        Dispatcher.UIThread.RunJobs();

        List.Should().BeNull();
        vm.Document.Text.Should().Be(escape ? before : before.Replace("    Greet\r", "x    Greet\r"));
        editor.TextArea.IsKeyboardFocusWithin.Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_open_member_list_makes_way(bool fixes)
    {
        client.RequestCompletionAsync(uri, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns([new CompletionItem("MsgBox", CompletionItemKind.Function), new CompletionItem("Mid", CompletionItemKind.Function)]);
        Offers(fixes ? [Fix("Fix it")] : []);
        CompletionWindow[] Members() => [.. CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>()];
        window.KeyPress(Key.Space, RawInputModifiers.Control, PhysicalKey.Space, null);
        (await Within(() => Members().Length == 1)).Should().BeTrue();

        PressKey();

        Members().Should().BeEmpty();
        Items.Should().Equal(fixes ? "Fix it" : "(_No applicable actions.)");
        vm.Document.Text.Should().Be(before);
    }

    [AvaloniaFact]
    public void A_server_that_fails_says_why()
    {
        Answers(() => Task.FromException<OfferedCodeAction[]>(new InvalidOperationException("broken")));
        PressKey();
        Items.Should().Equal("(broken)");
    }

    [AvaloniaFact]
    public async Task Pressed_again_before_the_answer_it_asks_once()
    {
        var answer = new TaskCompletionSource<OfferedCodeAction[]>();
        Answers(() => answer.Task);

        PressKey();
        PressKey();
        asked.Should().Be(1);
        answer.SetResult([Fix("Fix it")]);
        (await Within(() => List is not null)).Should().BeTrue();

        Items.Should().Equal("Fix it");
    }

    [AvaloniaTheory]
    [InlineData("typed")]
    [InlineData("moved")]
    [InlineData("went to another control")]
    [InlineData("closed the tab")]
    public async Task An_answer_for_somebody_who_isnt_waiting_any_more_opens_nothing(string what)
    {
        var answer = new TaskCompletionSource<OfferedCodeAction[]>();
        Answers(() => answer.Task);
        PressKey();
        switch (what)
        {
            case "typed": vm.Document.Insert(vm.Document.TextLength, "' x"); break;
            case "moved": CaretTo("End Sub"); break;
            case "closed the tab": window.Content = null; break;
            default: elsewhere.Focus(); break;
        }

        answer.SetResult([Fix("Fix it")]);
        for (var i = 0; i < 10; i++)
        {
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
        }

        List.Should().BeNull();
    }

    [AvaloniaFact]
    public async Task A_member_list_opened_while_the_server_took_its_time_stays()
    {
        client.RequestCompletionAsync(uri, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns([new CompletionItem("MsgBox", CompletionItemKind.Function), new CompletionItem("Mid", CompletionItemKind.Function)]);
        CompletionWindow[] Members() => [.. CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>()];
        var answer = new TaskCompletionSource<OfferedCodeAction[]>();
        Answers(() => answer.Task);
        PressKey();
        window.KeyPress(Key.Space, RawInputModifiers.Control, PhysicalKey.Space, null);
        (await Within(() => Members().Length == 1)).Should().BeTrue();

        answer.SetResult([Fix("Fix it")]);
        for (var i = 0; i < 10; i++)
        {
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
        }

        List.Should().BeNull();
        Members().Should().ContainSingle();
    }

    // The server takes its time over the first line, and the key was pressed on another one meanwhile.
    [AvaloniaFact]
    public async Task The_last_place_asked_for_is_the_one_that_opens()
    {
        var first = new TaskCompletionSource<OfferedCodeAction[]>();
        Answers(() => asked == 1 ? first.Task : Task.FromResult(new[] { Fix("Second") }));
        PressKey();
        CaretTo("Greet\r");

        PressKey();
        Items.Should().Equal("Second");
        first.SetResult([Fix("First")]);
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();

        Items.Should().Equal("Second");
    }

    [AvaloniaFact]
    public void Choosing_one_applies_it_as_one_undo_step_and_the_caret_is_back_in_the_code()
    {
        Offers(Fix("Fix it", edit: new WorkspaceEdit(new() { [uri] = [new TextEdit(problem.Range, "Welcome")] })));
        PressKey();

        ((MenuItem)List!.Items[0]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        List?.Hide();
        Dispatcher.UIThread.RunJobs();

        vm.Document.Text.Should().Be(before.Replace("    Greet\r", "    Welcome\r"));
        editor.TextArea.IsKeyboardFocusWithin.Should().BeTrue();
        vm.Document.UndoStack.Undo();
        vm.Document.Text.Should().Be(before);
    }

    // Where nothing may be written, the fix that was chosen says so, as from the context menu.
    [AvaloniaFact]
    public void In_a_read_only_window_the_list_opens_and_a_chosen_fix_is_refused_in_words()
    {
        module.MarkUnfaithfulToSave(UnfaithfulSaveCause.RefusedByFormat, "test");
        Offers(Fix("Fix it", edit: new WorkspaceEdit(new() { [uri] = [new TextEdit(problem.Range, "Welcome")] })));

        PressKey();
        Items.Should().Equal("Fix it");
        ((MenuItem)List!.Items[0]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        vm.Document.Text.Should().Be(before);
        messages.ReceivedCalls().Should().ContainSingle(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox));
    }

    private static async Task<bool> Within(Func<bool> done)
    {
        for (var waited = Stopwatch.StartNew(); waited.Elapsed < TimeSpan.FromSeconds(10) && !done();)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        return done();
    }
}
