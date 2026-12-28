using System.Diagnostics;
using Avalonia;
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
        var caret = new Position(problem.Range.Start.Line, 0);
        await client.Received(1).RequestCodeActionsAsync(uri, new HexIDE.Lsp.Messages.Range(caret, caret),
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

    // The list opens at the caret, and the mouse can lie just there without anybody having touched it (#8970).
    [AvaloniaTheory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(2, 1.5)]
    public void A_mouse_that_rests_where_the_list_opens_chooses_nothing(int under, double scaling)
    {
        window.SetRenderScaling(scaling);
        Offers(Replaces("One"), Replaces("Two"), Replaces("Three"));
        PressKey();
        var there = Middle(under);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Settle();
        List.Should().BeNull();
        window.MouseMove(there);
        Settle();

        PressKey();
        Settle();

        Middle(under).Should().Be(there, "the entry is under the mouse now");
        Chosen.Should().Be("One");
        window.MouseMove(there);   // Windows reports the place once more when a window opens under the mouse
        Settle();
        Chosen.Should().Be("One");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Settle();
        vm.Document.Text.Should().Be(before.Replace("    Greet\r", "    One\r"));
    }

    [AvaloniaFact]
    public void A_mouse_that_moves_chooses_what_it_is_over()
    {
        Offers(Replaces("One"), Replaces("Two"), Replaces("Three"));
        PressKey();
        var (second, third) = (Middle(1), Middle(2));

        window.MouseMove(second);
        window.MouseMove(second + new Point(3, 0));
        Settle();
        Chosen.Should().Be("Two");
        window.MouseMove(third);
        Settle();
        Chosen.Should().Be("Three");

        // The arrow keys go on from there, and the mouse has a say again as soon as it moves.
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Settle();
        Chosen.Should().Be("Two");
        window.MouseMove(third + new Point(3, 0));
        Settle();
        Chosen.Should().Be("Three");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Settle();
        vm.Document.Text.Should().Be(before.Replace("    Greet\r", "    Three\r"));
    }

    [AvaloniaFact]
    public void A_click_takes_the_entry_under_a_mouse_that_hasnt_moved()
    {
        Offers(Replaces("One"), Replaces("Two"));
        PressKey();
        var second = Middle(1);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.MouseMove(second);
        PressKey();
        Settle();

        window.MouseDown(second, MouseButton.Left);
        window.MouseUp(second, MouseButton.Left);
        Settle();

        vm.Document.Text.Should().Be(before.Replace("    Greet\r", "    Two\r"));
    }

    // The member list opens at the caret too. It takes a click to choose there, and no more than that.
    [AvaloniaFact]
    public async Task Nor_does_the_member_list_follow_a_mouse_that_rests_on_it()
    {
        client.RequestCompletionAsync(uri, Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns([new CompletionItem("GreetAll", CompletionItemKind.Function), new CompletionItem("GreetOne", CompletionItemKind.Function)]);
        CaretTo("\r\nEnd Sub");   // after the word Greet
        CompletionWindow[] Members() => [.. CodeEditorView.OpenPopupsOf(editor).OfType<CompletionWindow>()];
        async Task<ListBox> Open()
        {
            window.KeyPress(Key.Space, RawInputModifiers.Control, PhysicalKey.Space, null);
            (await Within(() => Members().Length == 1)).Should().BeTrue();
            Settle();
            return Members()[0].CompletionList.ListBox;
        }
        Point Second(ListBox list)
        {
            var entry = list.ContainerFromIndex(1)!;
            return entry.TranslatePoint(new Point(entry.Bounds.Width / 2, entry.Bounds.Height / 2), window)!.Value;
        }
        var there = Second(await Open());
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Settle();
        Members().Should().BeEmpty();
        window.MouseMove(there);
        Settle();

        var open = await Open();

        Second(open).Should().Be(there);
        open.ContainerFromIndex(1)!.IsPointerOver.Should().BeTrue();
        open.SelectedIndex.Should().Be(0);
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        Settle();
        vm.Document.Text.Should().Be(before.Replace("    Greet\r", "    GreetAll\r"));
    }

    // Pressed again just as the list comes up, or never let go: a menu takes Enter whatever is held with it.
    [AvaloniaTheory]
    [InlineData("still held")]
    [InlineData("let go and pressed again")]
    [InlineData("Alt let go first")]
    [InlineData("Alt let go first, with the keys repeating before")]
    public async Task The_Enter_that_opened_the_list_chooses_nothing(string how)
    {
        var answer = new TaskCompletionSource<OfferedCodeAction[]>();
        Answers(() => answer.Task);
        void Enter(RawInputModifiers with) => window.KeyPress(Key.Enter, with, PhysicalKey.Enter, null);
        void LetGo() => window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Enter(RawInputModifiers.Alt);
        Settle();
        if (how == "let go and pressed again") LetGo();
        answer.SetResult([Replaces("One")]);
        (await Within(() => List is not null)).Should().BeTrue();
        Settle();

        if (how != "Alt let go first")
            for (var i = 0; i < 3; i++) Enter(RawInputModifiers.Alt);
        if (how.StartsWith("Alt let go"))
            for (var i = 0; i < 3; i++) Enter(RawInputModifiers.None);
        Settle();

        vm.Document.Text.Should().Be(before);
        Items.Should().Equal("One");
        LetGo();
        Enter(RawInputModifiers.None);
        Settle();
        vm.Document.Text.Should().Be(before.Replace("    Greet\r", "    One\r"));
    }

    [AvaloniaFact]
    public async Task Once_the_keys_are_let_go_the_first_Enter_chooses()
    {
        var answer = new TaskCompletionSource<OfferedCodeAction[]>();
        Answers(() => answer.Task);
        window.KeyPress(Key.Enter, RawInputModifiers.Alt, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Enter, RawInputModifiers.Alt, PhysicalKey.Enter, null);
        answer.SetResult([Replaces("One")]);
        (await Within(() => List is not null)).Should().BeTrue();

        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Settle();

        vm.Document.Text.Should().Be(before.Replace("    Greet\r", "    One\r"));
    }

    [AvaloniaTheory]
    [InlineData(Key.Enter, PhysicalKey.Enter, RawInputModifiers.Alt)]
    [InlineData(Key.OemPeriod, PhysicalKey.Period, RawInputModifiers.Control)]
    public void Held_down_with_nothing_to_choose_the_message_stays_and_nothing_is_asked_again(Key key, PhysicalKey physical, RawInputModifiers with)
    {
        Offers();
        window.KeyPress(key, with, physical, null);
        Settle();
        var message = List;
        message.Should().NotBeNull();

        for (var i = 0; i < 3; i++) window.KeyPress(key, with, physical, null);
        Settle();

        List.Should().BeSameAs(message);
        asked.Should().Be(1);
    }

    // VB6 names a line and no place on it, so its error is over all of the line: always under the caret.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_problem_of_somebody_elses_over_the_whole_line_hides_no_fix(bool aServers)
    {
        var servers = new[] { Substitute.For<ILspClient>(), Substitute.For<ILspClient>() };
        using var caps = System.Text.Json.JsonDocument.Parse("""{"codeActionProvider":true}""");
        foreach (var server in servers)
        {
            server.IsRunning.Returns(true);
            server.AdvertisedCapabilities.Returns(caps.RootElement.Clone());
        }
        servers[0].RequestCodeActionsAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>())
            .Returns([Fix("Fix it")]);
        servers[0].HasQuickFixAsync(default!, default!, default!, default).ReturnsForAnyArgs(true);
        await using var registry = new LspClientRegistry([
            new LanguageServerRegistration("one", "One", [".bas"], "vb6", () => servers[0]),
            new LanguageServerRegistration("two", "Two", [".bas"], "vb6", () => servers[1])],
            Substitute.For<Microsoft.Extensions.Logging.ILogger<LspClientRegistry>>());
        await registry.OpenDocumentAsync(uri, before, TestContext.Current.CancellationToken);
        var line = problem.Range.Start.Line;
        var whole = new Diagnostic(new(new(line, 0), new(line, 999)), "Compile error", DiagnosticSeverity.Error);
        await registry.InjectDiagnosticsAsync(uri, [problem], "one");
        await registry.InjectDiagnosticsAsync(uri, [whole], aServers ? "two" : "the compiler");
        client.SupportsCapability(uri, "codeActionProvider").Returns(true);
        client.RequestCodeActionsAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>())
            .Returns(call => registry.RequestCodeActionsAsync(uri, call.Arg<HexIDE.Lsp.Messages.Range>(), call.Arg<Diagnostic[]>(), default));
        client.HasQuickFixAsync(default!, default!, default!, default).ReturnsForAnyArgs(call => registry.HasQuickFixAsync(uri, call.Arg<HexIDE.Lsp.Messages.Range>(), call.Arg<Diagnostic[]>(), default));
        client.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(client, new PublishDiagnosticsParams(uri, [whole, problem]));
        Dispatcher.UIThread.RunJobs();

        (await vm.HasQuickFixAsync(editor.CaretOffset, TestContext.Current.CancellationToken)).Should().BeTrue();
        PressKey();
        (await Within(() => List is not null)).Should().BeTrue();
        Items.Should().Equal("Fix it");
    }

    private OfferedCodeAction Replaces(string by) => Fix(by, edit: new WorkspaceEdit(new() { [uri] = [new TextEdit(problem.Range, by)] }));

    // What Enter takes, which has to be what is highlighted as well.
    private string? Chosen
    {
        get
        {
            var focused = window.FocusManager!.GetFocusedElement() as MenuItem;
            List!.Items.Cast<MenuItem>().Where(item => item.IsSelected).Should().Equal(focused is null ? [] : [focused]);
            return focused?.Header as string;
        }
    }

    private Point Middle(int entry)
    {
        var item = (MenuItem)List!.Items[entry]!;
        TopLevel.GetTopLevel(item).Should().BeSameAs(window);
        return item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), window)!.Value;
    }

    // What a drawn frame brings with it: the window looks again at what lies under the mouse.
    private static void Settle()
    {
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        Dispatcher.UIThread.RunJobs();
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
