using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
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

/// <summary>The lightbulb after the caret's line, and the list that it and Ctrl+. open.</summary>
public class QuickFixBulbTests : IDisposable
{
    private const string Code = "Option Explicit\r\nPublic Sub Greet()\r\n    Greet\r\n    Greet \"A long line\", \"with its end far to the right\"\r\nEnd Sub\r\n";

    private readonly ILspClient client = Substitute.For<ILspClient>();
    private readonly ISettingsService settings = Substitute.For<ISettingsService>();
    private readonly IWindowManager messages = Substitute.For<IWindowManager>();
    private readonly IEventBus events = Substitute.For<IEventBus>();
    private readonly ModuleDefinition module;
    private readonly CodeEditorViewModel vm;
    private readonly CodeEditorView view;
    private readonly Window window;
    private readonly TextEditor editor;
    private readonly string uri;
    private readonly string before;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;
    private Action<ModuleReadOnlyChangedEvent>? readOnlyChanged;
    private bool hasFix = true;
    private int asked;

    public QuickFixBulbTests()
    {
        client.IsRunning.Returns(true);
        client.SupportsCapability(Arg.Any<string>(), "codeActionProvider").Returns(true);
        client.HasQuickFixAsync(Arg.Any<string>(), Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            asked++;
            return hasFix;
        });
        events.Subscribe(Arg.Do<Action<ModuleReadOnlyChangedEvent>>(handler => readOnlyChanged = handler));
        settings.TabWidth.Returns(4);
        settings.ShowQuickFixBulb.Returns(true);
        var localization = new LocalizationService();
        localization.Apply("en");
        vm = new CodeEditorViewModel(messages, Substitute.For<IEditorService>(), Substitute.For<IProjectService>(),
            events, client, settings, Substitute.For<IStatusBarService>(), new BookmarkService(),
            new BreakpointService(), Substitute.For<IDebugController>(), new RunScope(), localization);
        module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "Module1", ModuleKind.StandardModule)
        {
            AbsolutePath = Path.Combine(Path.GetTempPath(), "HexIDE-quick-fix-bulb", "Module1.bas")
        };
        module.UpdateCode(Code);
        vm.Initialize(module);
        view = new CodeEditorView { DataContext = vm };
        window = new Window { Content = view, Width = 900, Height = 500 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        editor = view.FindControl<TextEditor>("TextEditor")!;
        editor.TextArea.Focus();
        uri = vm.GetDocumentUriPublic();
        before = vm.Document.Text;
        Publish(ProblemOn("    Greet\r"));
        CaretTo("    Greet\r", 6);
    }

    public void Dispose()
    {
        window.Close();
        vm.Dispose();
        Dispatcher.UIThread.RunJobs();
        GC.SuppressFinalize(this);
    }

    private QuickFixBulb Bulb => view.QuickFixBulb!;
    private bool Shown => Bulb.Button.IsVisible;

    private int OffsetOf(string text) => vm.Document.Text.IndexOf(text, StringComparison.Ordinal) is >= 0 and var at ? at
        : throw new ArgumentException($"'{text}' isn't in the code");

    private void CaretTo(string text, int into = 0)
    {
        editor.CaretOffset = OffsetOf(text) + into;
        Dispatcher.UIThread.RunJobs();
    }

    // On the word Greet of the line that starts with the text.
    private Diagnostic ProblemOn(string text)
    {
        var at = vm.Document.GetLocation(vm.Document.Text.IndexOf("Greet", OffsetOf(text), StringComparison.Ordinal));
        return new(new(new(at.Line - 1, at.Column - 1), new(at.Line - 1, at.Column + 4)), "problem");
    }

    private void Publish(params Diagnostic[] problems)
    {
        client.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(client, new PublishDiagnosticsParams(uri, problems));
        Dispatcher.UIThread.RunJobs();
    }

    private async Task Rested()
    {
        await Bulb.AskAsync();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task<bool> Within(TimeSpan time, Func<bool> done)
    {
        for (var waited = Stopwatch.StartNew(); waited.Elapsed < time && !done();)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        return done();
    }

    // ── The bulb ────────────────────────────────────────────

    [AvaloniaFact]
    public async Task It_stands_behind_the_end_of_the_carets_line()
    {
        await Rested();

        Shown.Should().BeTrue();
        var text = editor.TextArea.TextView;
        var line = vm.Document.GetLineByOffset(editor.CaretOffset).LineNumber;
        var end = text.GetVisualPosition(new TextViewPosition(line, vm.Document.GetLineByNumber(line).Length + 1), VisualYPosition.TextTop) - text.ScrollOffset;
        var bulb = Bulb.Button.Bounds.Translate(-(Vector)text.TranslatePoint(default, (Visual)Bulb.Button.Parent!)!.Value);
        bulb.Left.Should().BeInRange(end.X + 1, end.X + 20);
        bulb.Center.Y.Should().BeApproximately(end.Y + text.DefaultLineHeight / 2, 1.5);
        bulb.Width.Should().BeInRange(12, 24);
    }

    // Over the text it would cover code, and with the caret at the line's end the letters just typed.
    [AvaloniaTheory]
    [InlineData("above")]
    [InlineData("below")]
    [InlineData("below, since the header lines at the top cover the row above")]
    [InlineData("nowhere")]
    public async Task On_a_line_with_no_room_behind_it_it_stands_at_the_windows_edge_where_a_row_beside_it_is_free(string where)
    {
        window.Width = 420;
        const string filler = " ' a remark that goes on past the edge of the window, whatever its width";
        if (where is "below" or "nowhere") vm.Document.Insert(OffsetOf("    Greet\r") + 9, filler);
        if (where == "nowhere") vm.Document.Insert(OffsetOf("End Sub") + 7, filler);
        if (where.Contains("header")) view.FindControl<StackPanel>("StickyHeaders")!.MinHeight = editor.TextArea.TextView.DefaultLineHeight * 4;
        await vm.FlushDocumentAsync(ct);
        Dispatcher.UIThread.RunJobs();
        Publish(ProblemOn("    Greet \""));
        CaretTo("    Greet \"", 6);

        await Rested();

        Shown.Should().Be(where != "nowhere");
        if (where == "nowhere") return;
        var text = editor.TextArea.TextView;
        var row = vm.Document.GetLineByOffset(editor.CaretOffset).LineNumber + (where == "above" ? -1 : 1);
        var end = text.GetVisualPosition(new TextViewPosition(row, vm.Document.GetLineByNumber(row).Length + 1), VisualYPosition.TextTop) - text.ScrollOffset;
        var bulb = Bulb.Button.Bounds.Translate(-(Vector)text.TranslatePoint(default, (Visual)Bulb.Button.Parent!)!.Value);
        bulb.Right.Should().BeApproximately(text.Bounds.Width, 1);
        bulb.Left.Should().BeGreaterThan(end.X);
        bulb.Center.Y.Should().BeApproximately(end.Y + text.DefaultLineHeight / 2, 1.5);
    }

    [AvaloniaFact]
    public async Task It_goes_when_the_text_changes_or_the_caret_leaves_the_line_and_stays_within_it()
    {
        await Rested();
        editor.CaretOffset++;
        Shown.Should().BeTrue("the caret is still on its line");

        CaretTo("End Sub");
        Shown.Should().BeFalse();

        CaretTo("    Greet\r", 6);
        await Rested();
        Shown.Should().BeTrue();
        vm.Document.Insert(editor.CaretOffset, "x");
        Shown.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task It_goes_when_the_problem_does()
    {
        await Rested();
        Publish();

        await Rested();

        Shown.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Anywhere_on_the_line_is_enough()
    {
        CaretTo("    Greet\r");   // before the problem

        await Rested();

        Shown.Should().BeTrue();
        await client.Received(1).HasQuickFixAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Is<Diagnostic[]>(problems => problems.Length == 1), Arg.Any<CancellationToken>());
    }

    // The banner over the code says so, as where the file can't be written back unharmed.
    private void MakeReadOnly()
    {
        module.MarkUnfaithfulToSave(UnfaithfulSaveCause.RefusedByFormat, "test");
        readOnlyChanged!(new ModuleReadOnlyChangedEvent(module));
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task It_goes_when_the_window_becomes_read_only()
    {
        await Rested();
        Shown.Should().BeTrue();

        MakeReadOnly();

        (await Within(TimeSpan.FromSeconds(20), () => !Shown)).Should().BeTrue();
    }

    // Two windows side by side: the problem of the one is mended in the other, and only the other has the keyboard.
    [AvaloniaTheory]
    [InlineData("the problem is mended", false)]
    [InlineData("the server stops", false)]
    [InlineData("the problem is still there", true)]
    [InlineData("another line has one more", true)]
    public async Task In_a_window_without_the_keyboard_it_goes_with_its_problem(string what, bool shown)
    {
        await Rested();
        window.FocusManager!.Focus(null);
        asked = 0;

        switch (what)
        {
            case "the problem is mended": Publish(ProblemOn("    Greet \"")); break;
            case "the server stops":
                client.SupportsCapability(Arg.Any<string>(), "codeActionProvider").Returns(false);
                client.StateChanged += Raise.Event<EventHandler>(client, EventArgs.Empty);
                break;
            case "the problem is still there": Publish(ProblemOn("    Greet\r")); break;
            default: Publish(ProblemOn("    Greet\r"), ProblemOn("    Greet \"")); break;
        }
        Dispatcher.UIThread.RunJobs();

        Shown.Should().Be(shown);
        asked.Should().Be(0, "nobody is typing there");
    }

    // The keyboard and the problem go while the server is still thinking about it.
    [AvaloniaFact]
    public async Task An_answer_that_comes_after_the_problem_went_shows_nothing_in_a_window_without_the_keyboard()
    {
        var answer = new TaskCompletionSource<bool>();
        client.HasQuickFixAsync(default!, default!, default!, default).ReturnsForAnyArgs(answer.Task);
        var question = Bulb.AskAsync();
        window.FocusManager!.Focus(null);
        Publish();

        answer.SetResult(true);
        await question;
        Dispatcher.UIThread.RunJobs();

        Shown.Should().BeFalse();
    }

    // ── What it asks, and when ──────────────────────────────

    // On the real timer: a caret that keeps moving asks nothing, and one question comes when it rests.
    [AvaloniaFact]
    public async Task It_asks_once_after_the_caret_has_rested()
    {
        (await Within(TimeSpan.FromSeconds(20), () => Shown)).Should().BeTrue("the caret was put there and left");
        asked = 0;

        foreach (var line in new[] { "Public", "    Greet \"", "End Sub", "    Greet\r" }) editor.CaretOffset = OffsetOf(line) + 2;
        asked.Should().Be(0);
        (await Within(TimeSpan.FromSeconds(20), () => Shown)).Should().BeTrue();
        await Task.Delay(QuickFixBulb.Rest * 2, ct);
        Dispatcher.UIThread.RunJobs();

        asked.Should().Be(1);
    }

    [AvaloniaTheory]
    [InlineData("the option is off")]
    [InlineData("the caret is elsewhere")]
    [InlineData("the line has no problem")]
    [InlineData("no server offers fixes")]
    [InlineData("the text is newer than its problems")]
    [InlineData("nothing can be typed there")]
    public async Task It_asks_nothing_where(string reason)
    {
        await Rested();
        asked = 0;
        switch (reason)
        {
            case "the option is off": settings.ShowQuickFixBulb.Returns(false); break;
            case "the caret is elsewhere": window.FocusManager!.Focus(null); break;
            case "the line has no problem": CaretTo("End Sub"); break;
            case "no server offers fixes": client.SupportsCapability(Arg.Any<string>(), "codeActionProvider").Returns(false); break;
            case "the text is newer than its problems": vm.Document.Insert(editor.CaretOffset, "x"); break;
            default: MakeReadOnly(); break;
        }

        await Rested();

        asked.Should().Be(0);
    }

    [AvaloniaFact]
    public async Task New_diagnostics_are_asked_about_with_the_caret_at_rest()
    {
        vm.Document.Insert(editor.CaretOffset, "x");
        asked = 0;
        await Rested();
        asked.Should().Be(0);
        await vm.FlushDocumentAsync(ct);   // the server has the edit before its problems are the new text's

        var at = vm.Document.GetLocation(editor.CaretOffset);
        Publish(new Diagnostic(new(new(at.Line - 1, 4), new(at.Line - 1, 10)), "problem"));

        (await Within(TimeSpan.FromSeconds(20), () => Shown)).Should().BeTrue();
    }

    // It publishes because it was asked, and answers after that.
    [AvaloniaFact]
    public async Task A_server_that_publishes_while_it_is_asked_still_gets_to_answer()
    {
        var answer = new TaskCompletionSource<bool>();
        var tokens = new List<CancellationToken>();
        client.HasQuickFixAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Do<CancellationToken>(tokens.Add)).Returns(answer.Task);
        var question = Bulb.AskAsync();
        Dispatcher.UIThread.RunJobs();
        tokens.Should().ContainSingle();

        Publish(ProblemOn("    Greet\r"));
        tokens[0].IsCancellationRequested.Should().BeFalse();
        answer.SetResult(true);
        await question;

        Shown.Should().BeTrue();
        (await Within(TimeSpan.FromSeconds(20), () => tokens.Count == 2)).Should().BeTrue("what was published meanwhile is asked about after that");
        Shown.Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_answer_for_a_place_that_was_left_shows_nothing(bool typed)
    {
        var answer = new TaskCompletionSource<bool>();
        var token = CancellationToken.None;
        client.HasQuickFixAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            token = call.Arg<CancellationToken>();
            return answer.Task;
        });
        var asking = Bulb.AskAsync();
        if (typed) vm.Document.Insert(editor.CaretOffset, "x");
        else editor.CaretOffset = OffsetOf("End Sub");

        token.IsCancellationRequested.Should().BeTrue("the server needn't go on with it");
        answer.SetResult(true);
        await asking;
        Dispatcher.UIThread.RunJobs();

        Shown.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task What_goes_wrong_is_no_bulb_and_no_message()
    {
        client.HasQuickFixAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>()).Returns<bool>(_ => throw new InvalidOperationException("broken"));

        await Rested();

        Shown.Should().BeFalse();
        messages.ReceivedCalls().Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task Turning_the_option_off_takes_it_away()
    {
        await Rested();

        settings.ShowQuickFixBulb.Returns(false);
        settings.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(settings, new PropertyChangedEventArgs(nameof(ISettingsService.ShowQuickFixBulb)));

        Shown.Should().BeFalse();
    }

    // ── The list, beyond what QuickFixKeyTests covers ────────────────────────────────────────────

    private static OfferedCodeAction Fix(string title, string server = "one", string? disabled = null, bool preferred = false, WorkspaceEdit? edit = null) =>
        new(server, title, disabled, edit, null, ServerDisplayName: "Server " + server, IsPreferred: preferred);

    private void Offers(params OfferedCodeAction[] fixes) =>
        client.RequestCodeActionsAsync(uri, Arg.Any<HexIDE.Lsp.Messages.Range>(), Arg.Any<Diagnostic[]>(), Arg.Any<CancellationToken>()).Returns(fixes);

    private MenuFlyout? List => Avalonia.Controls.Primitives.FlyoutBase.GetAttachedFlyout(view.FindControl<Border>("QuickFixAnchor")!) is MenuFlyout { IsOpen: true } open ? open : null;

    private string[] Items => [.. List!.Items.Cast<MenuItem>().Select(item => item.IsEnabled ? (string)item.Header! : $"({item.Header})")];

    private async Task Open()
    {
        await view.ShowQuickFixesAsync();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task One_servers_fixes_are_one_list_that_starts_at_the_preferred_one()
    {
        Offers(Fix("Not now", disabled: "save first", preferred: true), Fix("Rename my_var"), Fix("Best", preferred: true), Fix("Second best", preferred: true));

        await Open();

        Items.Should().Equal("(Not now — save first)", "Rename my__var", "Best", "Second best");
        window.FocusManager!.GetFocusedElement().Should().BeSameAs(List!.Items[2]);
    }

    [AvaloniaTheory]
    [InlineData("bulb")]
    [InlineData("Alt+Enter")]
    [InlineData("the menu, which has the keyboard then")]
    public async Task It_opens_with(string how)
    {
        Offers(Fix("Fix it"));
        await Rested();

        switch (how)
        {
            case "bulb": Bulb.Button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); break;
            case "Alt+Enter": window.KeyPress(Key.Enter, RawInputModifiers.Alt, PhysicalKey.Enter, null); break;
            default:
                window.FocusManager!.Focus(null);
                view.ShowQuickFixes();
                break;
        }

        (await Within(TimeSpan.FromSeconds(10), () => List is not null)).Should().BeTrue();
        Items.Should().Equal("Fix it");
        vm.Document.Text.Should().Be(before, "the key types nothing");
    }

    [AvaloniaFact]
    public async Task The_bulb_has_a_name_and_says_its_key()
    {
        await Rested();

        AutomationProperties.GetName(Bulb.Button).Should().Be("Quick Fixes");
        ToolTip.GetTip(Bulb.Button).Should().BeOfType<string>().Which.Should().StartWith("Quick Fixes (").And.Contain(".");
    }

    [AvaloniaFact]
    public async Task A_window_that_is_moved_to_another_place_has_one_bulb()
    {
        window.Content = null;
        view.QuickFixBulb.Should().BeNull();
        window.Content = view;
        Dispatcher.UIThread.RunJobs();
        editor.TextArea.Focus();

        await Rested();

        Shown.Should().BeTrue();
        ((Canvas)Bulb.Button.Parent!).Children.OfType<Button>().Should().ContainSingle();
    }
}
