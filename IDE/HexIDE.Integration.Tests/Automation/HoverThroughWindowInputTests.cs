using HexIDE.Runtime.Serialization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Diagnostics;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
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
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// <c>hover</c> sends its move through the window's own input, as the platform delivers a real one, so it is hit-tested
/// against what was drawn and the tooltip service sees it (#1265). Events raised on the control never opened a declared
/// <c>ToolTip.Tip</c>; they remain the fallback for a window with nothing drawn at the point.
/// </summary>
public class HoverThroughWindowInputTests
{
    // Adapter startup, the DAP handshake and stopped-frame inspection need more than the tooltip default.
    private const int AdapterStartupTimeoutMs = 20_000;

    // Drawn, as the tool waits for: the move is hit-tested against the frame the window last drew.
    private static Window Show(Control content)
    {
        var window = new Window { Content = content, Width = 400, Height = 300 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Button TippedButton(string content, string tip, bool enabled = true)
    {
        var button = new Button { Content = content, Width = 120, Height = 40, IsEnabled = enabled };
        ToolTip.SetTip(button, tip);
        ToolTip.SetShowDelay(button, 0);
        return button;
    }

    private static async Task Settle(int ms)
    {
        var end = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < end) { await Task.Delay(20); Dispatcher.UIThread.RunJobs(); }
    }

    internal static async Task WaitForTip(Control control, Func<bool>? ready = null,
        string condition = "the tooltip to open", int timeoutMs = 5000)
    {
        ready ??= () => ToolTip.GetIsOpen(control);
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (!ready() && elapsed.ElapsedMilliseconds < timeoutMs)
        {
            await Task.Delay(20);
            var context = ExecutionContext.Capture();
            try { Dispatcher.UIThread.RunJobs(); }
            finally { if (context is not null) ExecutionContext.Restore(context); }
        }
        ready().Should().BeTrue("waited {0} ms (limit {1} ms) for {2}; tooltip open: {3}; tip: {4}",
            elapsed.ElapsedMilliseconds, timeoutMs, condition, ToolTip.GetIsOpen(control), ToolTip.GetTip(control) ?? "<null>");
    }

    // The delay hover quotes is the one on the control whose tip it found, not on what the point landed on (#2949).
    [AvaloniaFact]
    public void The_declared_tip_owner_is_the_nearest_control_with_a_tip()
    {
        var inner = new Button { Content = "inner", Width = 120, Height = 40 };
        var outer = new Border { Child = inner };
        ToolTip.SetTip(outer, "outer tip");
        ToolTip.SetShowDelay(outer, 1234);
        var window = Show(outer);

        var middle = new Point(60, 20);
        UiAutomationDriver.DeclaredToolTipOwnerAt(inner, middle).Should().BeSameAs(outer);
        UiAutomationDriver.DeclaredToolTipAt(inner, middle).Should().Be("outer tip");
        ToolTip.GetShowDelay(outer).Should().Be(1234);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_declared_tooltip_opens_and_the_reply_names_the_route()
    {
        var button = TippedButton("Add", "Add Form");
        var window = Show(button);
        try
        {
            var outcome = UiAutomationDriver.Hover(button, null, null, null, out var landing);
            await Settle(100);

            outcome.Success.Should().BeTrue(outcome.Error);
            outcome.Detail.Should().Be("hovered (60, 20) through the window's input");
            landing!.Value.ThroughWindowInput.Should().BeTrue();
            ToolTip.GetIsOpen(button).Should().BeTrue("the tooltip service saw the move");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_move_raised_on_the_control_carries_modifiers_on_both_events()
    {
        var button = new Button();
        var window = Show(button);
        var entered = KeyModifiers.None;
        var moved = KeyModifiers.None;
        button.PointerEntered += (_, e) => entered = e.KeyModifiers;
        button.PointerMoved += (_, e) => moved = e.KeyModifiers;
        try
        {
            const KeyModifiers modifiers = KeyModifiers.Meta | KeyModifiers.Alt;
            var reply = UiAutomationDriver.Hover(button, -10, -10, null, modifiers, out var landing);

            reply.Success.Should().BeTrue(reply.Error);
            landing!.Value.ThroughWindowInput.Should().BeFalse();
            entered.Should().Be(modifiers);
            moved.Should().Be(modifiers);
            reply.Detail.Should().Contain("with Alt+Meta carried on the move").And.Contain("raised on the control");
        }
        finally { window.Close(); }
    }

    // What a person's pointer would be over is what is drawn at the point, so a control drawn over the target takes the
    // move, its tip is the one that opens, and the reply says where it landed rather than claiming the target (#1265 review).
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_move_onto_a_control_drawn_over_the_target_lands_on_that_control_and_says_so(bool enabled)
    {
        var button = TippedButton("Under", "Under tip", enabled);
        var cover = new Border { Width = 120, Height = 40, Background = Avalonia.Media.Brushes.Red };
        ToolTip.SetTip(cover, "Cover tip");
        ToolTip.SetShowDelay(cover, 0);
        var window = Show(new Grid { Children = { button, cover } });
        try
        {
            var outcome = UiAutomationDriver.Hover(button, null, null, null, out var landing);
            await Settle(100);

            outcome.Detail.Should().StartWith("hovered (60, 20) through the window's input; it landed on ")
                .And.EndWith(", not the target, as that is what is drawn at the point, so it is what a person's pointer "
                             + "there would be over");
            landing!.Value.Receiver.Should().BeSameAs(cover);
            ToolTip.GetIsOpen(cover).Should().BeTrue();
            UiAutomationDriver.DeclaredToolTipAt(landing.Value.Receiver, landing.Value.Point).Should().Be("Cover tip");
            ToolTip.GetIsOpen(button).Should().BeFalse();
        }
        finally { window.Close(); }
    }

    // Avalonia's hit test skips a disabled control, so it is taken as reached, the tooltip service decides, and the reply
    // says why a tip may not open: the command-bound toolbar buttons are disabled much of the time (#1265 review).
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_disabled_target_is_hovered_through_the_window_and_the_reply_says_it_is_disabled(bool showOnDisabled)
    {
        var button = TippedButton("End", "End", enabled: false);
        ToolTip.SetShowOnDisabled(button, showOnDisabled);
        var window = Show(new StackPanel { Children = { button } });
        try
        {
            var outcome = UiAutomationDriver.Hover(button, null, null, null, out var landing);
            await Settle(100);

            outcome.Detail.Should().Be("hovered (60, 20) through the window's input; the target is disabled, so it takes no "
                                       + "pointer input and shows a tip only when it sets ToolTip.ShowOnDisabled");
            landing!.Value.Receiver.Should().BeSameAs(button);
            ToolTip.GetIsOpen(button).Should().Be(showOnDisabled);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_point_with_nothing_drawn_at_it_falls_back_to_raising_on_the_control_and_says_so()
    {
        var button = new Button { Content = "Off", Width = 120, Height = 40 };
        var window = Show(new StackPanel { Children = { button } });
        try
        {
            var moved = false;
            button.AddHandler(InputElement.PointerMovedEvent, (object? _, PointerEventArgs _) => moved = true, RoutingStrategies.Bubble);

            var outcome = UiAutomationDriver.Hover(button, -600, -600, null, out var landing);

            outcome.Detail.Should().Be("hovered (-600, -600) (raised on the control, as the move through the window's input "
                                       + "found nothing drawn at the point, which is outside the window or not drawn yet, so a "
                                       + "declared tooltip will not open)");
            landing!.Value.ThroughWindowInput.Should().BeFalse();
            moved.Should().BeTrue();
        }
        finally { window.Close(); }
    }

    // The tool ends every hover by moving the pointer out of the window, so a tip left open does not cover what the next
    // click is aimed at, and nothing stays pointer-over (#1265 review).
    [AvaloniaFact]
    public async Task Ending_a_hover_closes_the_tip_and_leaves_nothing_pointer_over_so_a_click_reaches_its_target()
    {
        var hovered = TippedButton("A", "A tip");
        var clicked = 0;
        var other = new Button { Content = "B", Width = 120, Height = 40 };
        other.Click += (_, _) => clicked++;
        var window = Show(new StackPanel { Children = { hovered, other } });
        try
        {
            UiAutomationDriver.Hover(hovered, null, null, null, out _).Success.Should().BeTrue();
            await Settle(100);
            ToolTip.GetIsOpen(hovered).Should().BeTrue();

            UiAutomationDriver.EndHover(hovered);
            Dispatcher.UIThread.RunJobs();

            ToolTip.GetIsOpen(hovered).Should().BeFalse();
            hovered.IsPointerOver.Should().BeFalse();
            var click = await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(other, "click", null));
            click.Success.Should().BeTrue(click.Error);
            clicked.Should().Be(1);
        }
        finally { window.Close(); }
    }

    // A hover through the window moves the window's pointer on, so the control the last hover left it over is told it has
    // gone, as it would be by a real pointer.
    // The real mouse, resting over the window, gets moves from the platform as windows change around it, and the tip goes
    // with them; another hover running at the same time moves the pointer too. The reply said no tip opened and could not
    // say why (#2376). The headless platform's mouse stands in for the real one.
    [AvaloniaFact]
    public void Input_the_hover_did_not_send_is_named_for_whose_it_was()
    {
        var first = TippedButton("First", "First tip");
        var second = TippedButton("Second", "Second tip");
        second.Name = "Second";
        var window = Show(new StackPanel { Children = { first, second } });
        try
        {
            UiAutomationDriver.Hover(first, null, null, null, out var landing).Success.Should().BeTrue();
            var point = landing!.Value.Receiver.TranslatePoint(landing.Value.Point, window)!.Value;

            using (var watch = new UiAutomationDriver.ForeignPointerWatch(window, point))
            {
                UiAutomationDriver.Hover(first, null, null, null, out _);
                second.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, second,
                    new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true), window, new Point(200, 60), 0,
                    new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other), KeyModifiers.None));
                watch.Moved.Should().BeNull("the hover's own move, and a routed move as click raises, cannot take the tip");
            }

            using (var watch = new UiAutomationDriver.ForeignPointerWatch(window, point))
            {
                UiAutomationDriver.Hover(second, null, null, null, out _);
                watch.Moved.Should().Be("another hover moved the pointer to (200, 60) in the window, over Button[Second], "
                    + "during the watch, and the tip went with it. Hover one control at a time");
            }

            using (var watch = new UiAutomationDriver.ForeignPointerWatch(window, point))
            {
                UiAutomationDriver.EndHover(second);
                watch.Moved.Should().Be("another hover ended during the watch, taking the pointer out of the window, and the "
                    + "tip went with it. Hover one control at a time");
            }

            using (var watch = new UiAutomationDriver.ForeignPointerWatch(window, point))
            {
                window.MouseMove(new Point(200, 60));
                watch.Moved.Should().Be("the real mouse moved the pointer to (200, 60) in the window, over Button[Second], "
                    + "during the watch, and the tip went with it, as it would for a person: one resting over the window is "
                    + "sent such moves as windows change around it. Move it off the window and hover again");
            }
        }
        finally { window.Close(); }
    }

    // #1303 asks that the same control hovered twice reports its tip both times. It does, here and live; the live misses
    // were the real mouse, resting over the window, taking the tip (#2376).
    [AvaloniaFact]
    public async Task Hovering_the_same_control_twice_opens_its_tip_twice()
    {
        var button = TippedButton("Add", "Add Form");
        var window = Show(new StackPanel { Children = { button } });
        try
        {
            for (var round = 1; round <= 2; round++)
            {
                UiAutomationDriver.Hover(button, null, null, null, out _).Success.Should().BeTrue();
                await Settle(100);
                ToolTip.GetIsOpen(button).Should().BeTrue($"hover {round} should open the tip");
                UiAutomationDriver.EndHover(button);
                await Settle(50);
                ToolTip.GetIsOpen(button).Should().BeFalse($"the end of hover {round} should close it");
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_hover_moves_the_pointer_off_the_control_the_last_one_left_it_over()
    {
        var first = new Button { Content = "First", Width = 120, Height = 40 };
        var second = new Button { Content = "Second", Width = 120, Height = 40 };
        var window = Show(new StackPanel { Children = { first, second } });
        try
        {
            UiAutomationDriver.Hover(first, null, null, null, out _).Success.Should().BeTrue();
            first.IsPointerOver.Should().BeTrue();
            UiAutomationDriver.Hover(second, null, null, null, out _).Success.Should().BeTrue();

            first.IsPointerOver.Should().BeFalse();
            second.IsPointerOver.Should().BeTrue();
        }
        finally { window.Close(); }
    }

    // What a handler throws is the program's: reported as the hover's failure, once, and not taken for an unreachable
    // Avalonia and raised a second time on the control (#1265 review).
    [AvaloniaFact]
    public async Task A_handler_that_throws_fails_the_hover_once()
    {
        var button = TippedButton("Add", "Add Form");
        var window = Show(new StackPanel { Children = { button } });
        try
        {
            var moves = 0;
            button.AddHandler(InputElement.PointerMovedEvent, (object? _, PointerEventArgs _) =>
            {
                moves++;
                throw new InvalidOperationException("app bug");
            }, RoutingStrategies.Bubble);

            var outcome = UiAutomationDriver.Hover(button, null, null, null, out _);

            outcome.Success.Should().BeFalse();
            outcome.Error.Should().Be("hover threw: app bug");
            moves.Should().Be(1);
            await Settle(100);
            button.IsPointerOver.Should().BeFalse();
            window.IsPointerOver.Should().BeFalse();
            ToolTip.GetIsOpen(button).Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_hidden_disabled_target_is_refused_as_not_showing()
    {
        var hidden = TippedButton("Hidden", "Hidden tip", enabled: false);
        hidden.IsVisible = false;
        var window = Show(new StackPanel { Children = { hidden, TippedButton("Shown", "Shown tip") } });
        try
        {
            var outcome = UiAutomationDriver.Hover(hidden, null, null, null, out var landing);
            outcome.Success.Should().BeFalse();
            outcome.Error.Should().Contain("is not showing");
            landing.Should().BeNull();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_container_prefers_its_showing_editor_to_its_first_hidden_editor()
    {
        var hidden = new TextEditor { Name = "HiddenEditor", IsVisible = false, Text = "Hidden", Height = 80 };
        var shown = new TextEditor { Name = "ShownEditor", Text = "Shown", Height = 80 };
        var panel = new StackPanel { Children = { hidden, shown } };
        var window = Show(panel);
        try
        {
            var outcome = UiAutomationDriver.Hover(panel, null, null, "0", out var landing);
            outcome.Success.Should().BeTrue(outcome.Error);
            outcome.Detail.Should().Contain("on TextEditor[ShownEditor], at 0");
            landing!.Value.Receiver.Should().BeSameAs(shown);
        }
        finally { window.Close(); }
    }

    private readonly ILspClient lsp = Substitute.For<ILspClient>();
    private readonly List<Position> hoverAsks = [];

    private (Window Window, TextEditor Editor, CodeEditorViewModel Vm) ShowEditor(ExternalDebugService? external = null, IEditorService? editors = null)
    {
        lsp.IsRunning.Returns(true);
        lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<DocumentSymbol>());
        lsp.RequestFoldingRangesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<FoldingRange>());
        lsp.RequestHoverAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                hoverAsks.Add(ci.ArgAt<Position>(1));
                return Task.FromResult<HoverResult?>(new HoverResult(new MarkupContent("plaintext", "Sub Foo()")));
            });
        var eventBus = Substitute.For<IEventBus>();
        eventBus.Subscribe<CreateOrNavigateToSubEvent>(Arg.Any<Action<CreateOrNavigateToSubEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<ApplyAllUnsavedChangesEvent>(Arg.Any<Action<ApplyAllUnsavedChangesEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<FormUnloadedEvent>(Arg.Any<Action<FormUnloadedEvent>>()).Returns(Substitute.For<IDisposable>());
        eventBus.Subscribe<DocumentSavedEvent>(Arg.Any<Action<DocumentSavedEvent>>()).Returns(Substitute.For<IDisposable>());
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        settings.AutoQuickInfo.Returns(true);
        var vm = new CodeEditorViewModel(
            Substitute.For<IWindowManager>(), editors ?? Substitute.For<IEditorService>(), Substitute.For<IProjectService>(),
            eventBus, lsp, settings, Substitute.For<IStatusBarService>(), new BookmarkService(), new BreakpointService(),
            Substitute.For<IDebugController>(), new RunScope(), Substitute.For<ILocalizationService>(), externalDebugger: external);
        var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Option Explicit\r\n\r\nPrivate Sub Foo()\r\n    Mid\r\nEnd Sub\r\n");
        vm.Initialize(module);
        var window = new Window { Width = 1200, Height = 800 };
        window.Show();
        window.Content = new CodeEditorView { DataContext = vm };
        Dispatcher.UIThread.RunJobs();
        var editor = ((CodeEditorView)window.Content).FindControl<TextEditor>("TextEditor")!;
        editor.TextArea.Caret.Offset = editor.Document.Text.IndexOf("    Mid", StringComparison.Ordinal) + 5;
        for (var i = 0; i < 5; i++) { Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }
        return (window, editor, vm);
    }

    // What the hover tool reports when no tip opened is the editor's own route at the point, read through the landing the
    // move made, not one the tool works out again (#2574).
    [AvaloniaFact]
    public void The_route_under_a_hover_is_the_one_the_editor_takes()
    {
        var (window, editor, vm) = ShowEditor();
        try
        {
            UiAutomationDriver.Hover(editor, null, null, null, out var landing).Success.Should().BeTrue();
            var onWord = CodeEditorView.RouteUnder(landing!.Value.Receiver, landing.Value.Point);
            UiAutomationDriver.EndHover(editor);
            onWord.Should().NotBeNull();
            onWord!.Value.Route.Should().Be(CodeEditorView.HoverRoute.QuickInfo);
            onWord.Value.Word.Should().Be("Mid");
            onWord.Value.Line.Should().Be(editor.Document.GetLocation(editor.CaretOffset).Line);
            onWord.Value.DocumentUri.Should().NotBeNull();

            var view = editor.TextArea.TextView;
            var blankLine = editor.Document.Lines.First(l => l.Length == 0).LineNumber;
            var blank = view.GetVisualPosition(new AvaloniaEdit.TextViewPosition(blankLine, 1),
                AvaloniaEdit.Rendering.VisualYPosition.TextMiddle) - view.ScrollOffset;
            var onBlank = CodeEditorView.RouteUnder(view, blank)!.Value;
            onBlank.Line.Should().Be(blankLine);
            onBlank.Word.Should().BeNull();

            var below = CodeEditorView.RouteUnder(view, new Point(20, view.Bounds.Height - 2))!.Value;
            below.Route.Should().Be(CodeEditorView.HoverRoute.NotOverText);
            below.Line.Should().BeNull();

            vm.Settings.AutoQuickInfo.Returns(false);
            CodeEditorView.RouteUnder(view, blank)!.Value.Route.Should().Be(CodeEditorView.HoverRoute.QuickInfoOff);

            CodeEditorView.RouteUnder(window, new Point(1, 1)).Should().BeNull("a window holding a code window is not in one");
        }
        finally { window.Close(); vm.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Scrolled_hover_requests_the_visible_identifier()
    {
        var (window, editor, vm) = ShowEditor();
        try
        {
            editor.Text = string.Join("\n", Enumerable.Range(1, 150).Select(i => $"identifier{i}"));
            editor.ScrollToLine(80);
            for (var i = 0; i < 5; i++) { Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }
            var view = editor.TextArea.TextView;
            view.ScrollOffset.Y.Should().BeGreaterThan(0);
            var point = view.GetVisualPosition(new AvaloniaEdit.TextViewPosition(80, 4), AvaloniaEdit.Rendering.VisualYPosition.TextMiddle) - view.ScrollOffset;
            var target = view.TranslatePoint(point, editor)!.Value;
            UiAutomationDriver.Hover(editor, target.X, target.Y, null, out _).Success.Should().BeTrue();
            await WaitForTip(editor);
            hoverAsks.Should().ContainSingle();
            hoverAsks[0].Line.Should().Be(79);
            var asked = hoverAsks[0];
            var line = editor.Document.GetLineByNumber(asked.Line + 1);
            editor.Document.GetText(line).Should().Be("identifier80");
        }
        finally { window.Close(); vm.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task External_stop_ignores_the_editor_callback_from_a_previous_attachment(bool reattach)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = Path.Combine(Path.GetTempPath(), "hexide-redock-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        await using var log = new HexIDE.Conversations.ConversationLog();
        var external = new ExternalDebugService(log);
        var localization = Substitute.For<ILocalizationService>();
        var controller = Substitute.For<IDebugController>();
        var immediate = new HexIDE.Tools.ImmediateToolViewModel(localization, controller, external);
        external.Failed += message => immediate.Document.Insert(immediate.Document.TextLength, message);
        external.Output += text => immediate.Document.Insert(immediate.Document.TextLength, text);
        var locals = new HexIDE.Tools.LocalsToolViewModel(localization, controller, external);
        var stack = new HexIDE.Tools.CallStackToolViewModel(localization, controller, external);
        Window? host = null;
        CodeEditorView? view = null;
        var redocked = false;
        bool? staleCallbackCancelledHover = null;
        using var hover = new CancellationTokenSource();
        // MainViewViewModel subscribes before the editor. Opening inspection tools re-parents the editor
        // during this invocation, whose delegate list still includes the old attachment's callback (#3048).
        external.Changed += () =>
        {
            if (redocked || external.SelectedFrame is null) return;
            redocked = true;
            host!.Content = null;
            if (reattach) host.Content = view;
            typeof(CodeEditorView).GetField("_hoverCts", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(view, hover);
        };
        var (window, _, vm) = ShowEditor(external);
        host = window;
        view = (CodeEditorView)window.Content!;
        external.Changed += () =>
        {
            if (redocked && staleCallbackCancelledHover is null)
                staleCallbackCancelledHover = hover.IsCancellationRequested;
        };
        var config = Path.Combine(directory, "launch.json");
        var executable = Path.GetFullPath("../../../dotnet" + (OperatingSystem.IsWindows() ? ".exe" : ""),
            System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory());
        await File.WriteAllTextAsync(config, System.Text.Json.JsonSerializer.Serialize(new
        {
            executable, arguments = new[] { typeof(HexIDE.Dap.TestAdapter.Program).Assembly.Location, "frames" },
            adapterId = "fixture", launch = new { },
        }), cancellationToken);
        var run = external.StartUnaskedAsync(config);
        try
        {
            await WaitForTip(view.FindControl<TextEditor>("TextEditor")!, () => external.Variables.Count == 1 || immediate.Document.TextLength > 0,
                "the stopped frame inspection to finish after re-docking", timeoutMs: AdapterStartupTimeoutMs);
            redocked.Should().BeTrue();
            immediate.Document.Text.Should().BeEmpty();
            staleCallbackCancelledHover.Should().BeFalse("an obsolete callback must not touch the new attachment's hover");
            locals.ContextLabel.Should().Be("Callee");
            var variable = locals.Roots.Should().ContainSingle().Subject;
            variable.Expression.Should().Be("calleeValue");
            variable.Value.Should().Be("41");
            stack.Frames.Should().HaveCount(2);
            stack.SelectedFrame?.FrameId.Should().Be(0);
            external.SelectedFrame!.Value.GetProperty("id").GetInt32().Should().Be(0);
        }
        finally
        {
            window.Close(); vm.Dispose();
            await external.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            Directory.Delete(directory, true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task External_hover_uses_a_stopped_frame_and_quick_info_after_continue(bool wayland)
    {
        // Read once, before any await: after continuations on Avalonia's dispatcher, TestContext.Current can resolve a
        // context already disposed, and a throw from the finally hides whatever the test body threw.
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = Path.Combine(Path.GetTempPath(), "hexide-hover-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        await using var log = new HexIDE.Conversations.ConversationLog();
        var external = new ExternalDebugService(log);
        var config = Path.Combine(directory, "launch.json");
        var executable = Path.GetFullPath("../../../dotnet" + (OperatingSystem.IsWindows() ? ".exe" : ""), System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory());
        await File.WriteAllTextAsync(config, System.Text.Json.JsonSerializer.Serialize(new
        {
            executable, arguments = new[] { typeof(HexIDE.Dap.TestAdapter.Program).Assembly.Location, "evaluate-running" },
            adapterId = "fixture", launch = new { },
        }), cancellationToken);
        var run = external.StartUnaskedAsync(config);
        var (window, editor, vm) = ShowEditor(external);
        try
        {
            NativeWayland.ForTest = wayland ? _ => true : null;
            // The variables response raises Changed and cancels pending hovers; wait for that inspection too.
            await WaitForTip(editor, () => external.CanEvaluateHover && external.Variables.Count > 0,
                "the stopped frame and its variables to finish loading", timeoutMs: AdapterStartupTimeoutMs);
            external.CanEvaluateHover.Should().BeTrue();
            editor.Text = "answer";
            for (var i = 0; i < 5; i++) { Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }
            var view = editor.TextArea.TextView;
            var point = view.GetVisualPosition(new AvaloniaEdit.TextViewPosition(1, 3), AvaloniaEdit.Rendering.VisualYPosition.TextMiddle) - view.ScrollOffset;
            var target = view.TranslatePoint(point, editor)!.Value;
            UiAutomationDriver.Hover(editor, target.X, target.Y, null, out _).Success.Should().BeTrue();
            await WaitForTip(editor);
            ToolTip.GetTip(editor)?.ToString().Should().Be("answer = frame:0:answer");
            ToolTip.GetPlacement(editor).Should().Be(wayland ? PlacementMode.Custom : PlacementMode.Pointer);
            hoverAsks.Should().BeEmpty();
            UiAutomationDriver.EndHover(editor);
            await external.CommandAsync("continue");
            for (var i = 0; i < 200 && external.Stop is not null; i++) await Settle(20);
            external.IsActive.Should().BeTrue();
            external.Stop.Should().BeNull();
            UiAutomationDriver.Hover(editor, target.X, target.Y, null, out _).Success.Should().BeTrue();
            await WaitForTip(editor);
            hoverAsks.Should().ContainSingle();
            ToolTip.GetTip(editor)?.ToString().Should().Contain("Sub Foo()");
            ToolTip.GetPlacement(editor).Should().Be(wayland ? PlacementMode.Custom : PlacementMode.Pointer);
        }
        finally
        {
            NativeWayland.ForTest = null;
            window.Close(); vm.Dispose();
            await external.StopAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            Directory.Delete(directory, true);
        }
    }

    // The editor's quick info through the window's input, twice at the same point: once with the tool's end of hover
    // between, as a person moves away and back, and once without. A new pointer per hover told the editor the last one
    // had left, which closed its tip, and the repeat was then taken for jitter and opened none (#1265 review).
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_editor_shows_quick_info_on_a_second_hover_at_the_same_point(bool endedBetween)
    {
        var (window, editor, vm) = ShowEditor();
        try
        {
            UiAutomationDriver.Hover(editor, null, null, null, out var first).Success.Should().BeTrue();
            first!.Value.ThroughWindowInput.Should().BeTrue();
            await WaitForTip(editor);
            ToolTip.GetIsOpen(editor).Should().BeTrue();
            if (endedBetween)
            {
                UiAutomationDriver.EndHover(editor);
                Dispatcher.UIThread.RunJobs();
                ToolTip.GetIsOpen(editor).Should().BeFalse();
            }

            UiAutomationDriver.Hover(editor, null, null, null, out _).Success.Should().BeTrue();
            await WaitForTip(editor);

            ToolTip.GetIsOpen(editor).Should().BeTrue();
            ToolTip.GetTip(editor)?.ToString().Should().Contain("Sub Foo()");
            hoverAsks.Should().HaveCount(endedBetween ? 2 : 1);
        }
        finally { window.Close(); vm.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData("typing")]
    [InlineData("completion")]
    [InlineData("signature")]
    public async Task Editing_popups_dismiss_an_open_markdown_hover(string action)
    {
        var (window, editor, vm) = ShowEditor();
        vm.Settings.AutoListMembers.Returns(action == "completion");
        vm.Settings.ListMembersAsYouType.Returns(true);
        lsp.RequestHoverAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<HoverResult?>(new HoverResult(new MarkupContent("markdown", "**Foo**"))));
        lsp.RequestCompletionAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(new[] { new CompletionItem("Foo", CompletionItemKind.Function) });
        lsp.RequestSignatureHelpAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>(), Arg.Any<string?>())
            .Returns((SignatureHelp?)new SignatureHelp([new SignatureInformation("Foo(value)", null,
                [new ParameterInformation("value")])], 0, 0));
        try
        {
            editor.Focus();
            UiAutomationDriver.Hover(editor, null, null, null, out _).Success.Should().BeTrue();
            await WaitForTip(editor);
            ToolTip.GetIsOpen(editor).Should().BeTrue();
            if (action == "typing")
            {
                (await UiAutomationDriver.TypeKeysAsync(editor, "x")).Success.Should().BeTrue();
                editor.Text.Should().Contain("Mxid");
            }
            else
            {
                var view = (CodeEditorView)window.Content!;
                if (action == "completion") view.TriggerCompletion();
                else view.TriggerSignatureHelp();
                if (CodeEditorView.PendingKeyRequestsOf(editor) is { } pending) await pending;
                CodeEditorView.OpenPopupsOf(editor).Should().ContainSingle();
            }
            ToolTip.GetIsOpen(editor).Should().BeFalse();
            ToolTip.GetTip(editor).Should().BeNull();
        }
        finally { window.Close(); vm.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Hover_file_links_open_only_documents_the_project_holds(bool loaded)
    {
        var editors = Substitute.For<IEditorService>();
        var (window, _, vm) = ShowEditor(editors: editors);
        var path = Path.Combine(Path.GetTempPath(), $"hexide-hover-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "help");
        var uri = new Uri(path);
        editors.NavigateTo(uri.AbsoluteUri, 1, 1).Returns(loaded);
        try
        {
            vm.OpenHoverFile(uri);
            editors.Received(1).NavigateTo(uri.AbsoluteUri, 1, 1);
            // Never an editor for an arbitrary file: a server's link is not the user choosing one.
            editors.DidNotReceive().EditRelatedDocument(Arg.Any<RelatedDocumentDefinition>());
        }
        finally { window.Close(); vm.Dispose(); File.Delete(path); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RelatedDiagnosticLocationsStayOpenAndNavigateOnClick(bool replaceTipBeforeExit)
    {
        var editors = Substitute.For<IEditorService>();
        const string target = "file:///tmp/related.bas";
        const string unknown = "untitled:Related";
        editors.DocumentNameForUri(target).Returns("Module2");
        editors.DocumentNameForUri(unknown).Returns((string?)null);
        var (window, editor, vm) = ShowEditor(editors: editors);
        var range = new HexIDE.Lsp.Messages.Range(new Position(4, 2), new Position(4, 6));
        var caret = editor.Document.GetLocation(editor.CaretOffset);
        var primary = new HexIDE.Lsp.Messages.Range(new Position(caret.Line - 1, caret.Column - 1),
            new Position(caret.Line - 1, caret.Column + 1));
        try
        {
            lsp.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(lsp,
                new PublishDiagnosticsParams(vm.GetDocumentUriPublic(), [new Diagnostic(
                    primary, "primary",
                    RelatedInformation: [new(new(target, range), "first site"), new(new(unknown, range), "second site")])]));
            Dispatcher.UIThread.RunJobs();
            ((CodeEditorView)window.Content!).TriggerQuickInfo();
            // Quick Info first shows diagnostics alone, then replaces the popup when the server answers (#5584).
            await WaitForTip(editor, () => ToolTip.GetTip(editor) is ToolTip { Content: StackPanel { Children.Count: 2 } },
                "the related tooltip with the server's quick info");
            var tip = ToolTip.GetTip(editor).Should().BeOfType<ToolTip>().Subject;
            var panel = ((StackPanel)tip.Content!).Children.OfType<StackPanel>().First();
            ((TextBlock)panel.Children[0]).Text.Should().Contain("primary");
            var rows = panel.Children.OfType<StackPanel>().ToArray();
            rows.Should().HaveCount(2);
            var links = rows.Select(r => (HyperlinkButton)r.Children[0]).ToArray();
            links.Select(l => l.Content).Should().Equal("Module2:5", unknown + ":5");
            rows.Select(r => ((TextBlock)r.Children[1]).Text).Should().Equal("first site", "second site");
            var firstLink = links[0];
            // Before the popup is drawn, a move to its link can hit the editor underneath (#5584).
            await WaitForTip(editor, () =>
                firstLink.TranslatePoint(new Rect(firstLink.Bounds.Size).Center, window) is { } point
                && window.InputHitTest(point) is Visual hit
                && (ReferenceEquals(hit, firstLink) || firstLink.IsVisualAncestorOf(hit)),
                "the related link to take pointer input");
            var hover = UiAutomationDriver.Hover(firstLink, null, null, null, out _);
            hover.Success.Should().BeTrue(hover.Error);
            await Settle(250);
            firstLink.IsPointerOver.Should().BeTrue(hover.Detail);
            ToolTip.GetIsOpen(editor).Should().BeTrue();
            ToolTip.GetTip(editor).Should().BeSameAs(tip);
            editors.DidNotReceive().NavigateTo(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<int>());
            foreach (var link in links) link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            editors.Received(1).NavigateTo(target, 5, 3);
            editors.Received(1).NavigateTo(unknown, 5, 3);

            if (replaceTipBeforeExit)
            {
                var view = editor.TextArea.TextView;
                var lineAbove = new TextViewPosition(caret.Line - 1, 1);
                var y = view.GetVisualPosition(lineAbove, AvaloniaEdit.Rendering.VisualYPosition.TextMiddle).Y - view.ScrollOffset.Y;
                var point = view.TranslatePoint(new Point(view.Bounds.Width / 2, y), editor)!.Value;
                hover = UiAutomationDriver.Hover(editor, point.X, point.Y, null, out var landing);
                hover.Success.Should().BeTrue(hover.Error);
                landing!.Value.ThroughWindowInput.Should().BeTrue(hover.Detail);
                landing.Value.Receiver.Should().BeSameAs(editor, hover.Detail);
                await WaitForTip(editor, () => ToolTip.GetIsOpen(editor) && ToolTip.GetTip(editor) is "Sub Foo()",
                    "quick info over unmarked text");
                TopLevel.GetTopLevel(firstLink).Should().BeNull();
            }

            // A replaced link has no top level to send the leave to (#5584).
            UiAutomationDriver.EndHover(window);
            await WaitForTip(editor, () => ToolTip.GetTip(editor) is null, "related tooltip to close after exit");
        }
        finally { window.Close(); vm.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Markdown_hover_links_can_be_reached_without_closing_the_tip()
    {
        var editors = Substitute.For<IEditorService>();
        const string target = "file:///tmp/hexide-hover-test.bas";
        editors.NavigateTo(target, 1, 1).Returns(true);
        var (window, editor, vm) = ShowEditor(editors: editors);
        lsp.RequestHoverAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<HoverResult?>(new HoverResult(new MarkupContent("markdown", $"[Help]({target})"))));
        try
        {
            UiAutomationDriver.Hover(editor, null, null, null, out _).Success.Should().BeTrue();
            await WaitForTip(editor);
            var tip = ToolTip.GetTip(editor).Should().BeOfType<ToolTip>().Subject;
            var panel = (StackPanel)((StackPanel)tip.Content!).Children.Single();
            var text = (TextBlock)panel.Children.Single();
            var link = (HyperlinkButton)text.Inlines!.OfType<Avalonia.Controls.Documents.InlineUIContainer>().Single().Child!;
            UiAutomationDriver.Hover(link, null, null, null, out _).Success.Should().BeTrue();
            await Settle(250);
            link.IsPointerOver.Should().BeTrue();
            ToolTip.GetIsOpen(editor).Should().BeTrue();
            editors.DidNotReceive().NavigateTo(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<int>());
            (await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(link, "click", null)))
                .Success.Should().BeTrue();
            editors.Received(1).NavigateTo(target, 1, 1);
            UiAutomationDriver.EndHover(link);
            await WaitForTip(editor, () => ToolTip.GetTip(editor) is null, "the rich tooltip to close after pointer exit");
        }
        finally { window.Close(); vm.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData("vb")]
    [InlineData("vba")]
    [InlineData("other")]
    public async Task Markdown_hover_renders_fences_as_editor_code(string language)
    {
        var (window, editor, vm) = ShowEditor();
        lsp.RequestHoverAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<HoverResult?>(new HoverResult(new MarkupContent("markdown",
                $"```{language}\nPublic Sub Greet(ByVal who As String)\n```\n\nMember of Module2"))));
        try
        {
            ((CodeEditorView)window.Content!).TriggerQuickInfo();
            await WaitForTip(editor);
            var tip = ToolTip.GetTip(editor).Should().BeOfType<ToolTip>().Subject;
            var panel = tip.Content.Should().BeOfType<StackPanel>().Subject;
            var blocks = panel.Children.OfType<StackPanel>().Single();
            var code = blocks.Children[0].Should().BeOfType<TextEditor>().Subject;
            code.Text.Should().Be("Public Sub Greet(ByVal who As String)");
            code.FontFamily.Should().Be(editor.FontFamily);
            code.FontSize.Should().Be(editor.FontSize);
            code.IsReadOnly.Should().BeTrue();
            if (language == "other") code.SyntaxHighlighting.Should().BeNull();
            else
            {
                code.SyntaxHighlighting.Should().BeSameAs(HexIDE.Themes.SyntaxHighlightingTheme.Definition);
                using var highlighter = new AvaloniaEdit.Highlighting.DocumentHighlighter(code.Document, code.SyntaxHighlighting);
                highlighter.HighlightLine(1).Sections.Should().Contain(section =>
                    section.Color == code.SyntaxHighlighting.GetNamedColor("Keyword"));
            }
            blocks.Children[1].Should().BeOfType<TextBlock>().Which.Inlines!.Text.Should().Be("Member of Module2");
        }
        finally { window.Close(); vm.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Markdown_hover_keeps_html_as_literal_text()
    {
        var (window, editor, vm) = ShowEditor();
        lsp.RequestHoverAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<HoverResult?>(new HoverResult(new MarkupContent("markdown", "<b>x</b>"))));
        try
        {
            ((CodeEditorView)window.Content!).TriggerQuickInfo();
            await WaitForTip(editor);
            var tip = ToolTip.GetTip(editor).Should().BeOfType<ToolTip>().Subject;
            var panel = tip.Content.Should().BeOfType<StackPanel>().Subject;
            panel.Children.OfType<StackPanel>().Single().Children.Single()
                .Should().BeOfType<TextBlock>().Which.Inlines!.Text.Should().Be("<b>x</b>");
        }
        finally { window.Close(); vm.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData("markdown")]
    [InlineData("plaintext")]
    public async Task An_open_diagnostic_tip_displays_the_hover_when_it_arrives(string kind)
    {
        var (window, editor, vm) = ShowEditor();
        var answer = new TaskCompletionSource<HoverResult?>();
        lsp.RequestHoverAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(answer.Task);
        var line = editor.Document.GetLocation(editor.CaretOffset).Line - 1;
        ToolTip OpenTip() => editor.GetValue(ToolTipDiagnostics.ToolTipProperty).Should().BeOfType<ToolTip>().Subject;
        try
        {
            lsp.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(lsp,
                new PublishDiagnosticsParams(vm.GetDocumentUriPublic(), [
                    new Diagnostic(new HexIDE.Lsp.Messages.Range(new Position(line, 4), new Position(line, 7)),
                        "Diagnostic first", DiagnosticSeverity.Warning)]));
            Dispatcher.UIThread.RunJobs();
            UiAutomationDriver.Hover(editor, null, null, null, out _).Success.Should().BeTrue();
            await WaitForTip(editor);
            OpenTip().Content.Should().Be("Diagnostic first");

            answer.SetResult(new HoverResult(new MarkupContent(kind, "Server hover")));
            await Settle(100);
            ToolTip.GetIsOpen(editor).Should().BeTrue();
            var content = OpenTip().Content;
            if (kind == "plaintext")
                content.Should().Be("Diagnostic first" + Environment.NewLine + Environment.NewLine + "Server hover");
            else
            {
                var panel = content.Should().BeOfType<StackPanel>().Subject;
                panel.Children[0].Should().BeOfType<StackPanel>().Which.Children.Single()
                    .Should().BeOfType<TextBlock>().Which.Text.Should().Be("Diagnostic first");
                panel.Children[1].Should().BeOfType<StackPanel>().Which.Children.Single()
                    .Should().BeOfType<TextBlock>().Which.Inlines!.Text.Should().Be("Server hover");
            }
        }
        finally { window.Close(); vm.Dispose(); }
    }

    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Diagnostic_hover_combines_overlaps_sources_and_optional_quick_info(bool autoQuickInfo, bool hasQuickInfo)
    {
        var (window, editor, vm) = ShowEditor();
        vm.Settings.AutoQuickInfo.Returns(autoQuickInfo);
        lsp.RequestHoverAsync(Arg.Any<string>(), Arg.Any<Position>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<HoverResult?>(hasQuickInfo
                ? new HoverResult(new MarkupContent("plaintext", "Quick info")) : null));
        var line = editor.Document.GetLocation(editor.CaretOffset).Line - 1;
        try
        {
            lsp.DiagnosticsPublished += Raise.Event<EventHandler<PublishDiagnosticsParams>>(lsp,
                new PublishDiagnosticsParams(vm.GetDocumentUriPublic(), [
                    new Diagnostic(new HexIDE.Lsp.Messages.Range(new Position(line, 4), new Position(line, 7)),
                        "First message", DiagnosticSeverity.Error, Source: "Server"),
                    new Diagnostic(new HexIDE.Lsp.Messages.Range(new Position(line, 5), new Position(line, 5)),
                        "Second message", DiagnosticSeverity.Warning)]));
            Dispatcher.UIThread.RunJobs();
            UiAutomationDriver.Hover(editor, null, null, null, out _).Success.Should().BeTrue();
            await WaitForTip(editor);
            ToolTip.GetIsOpen(editor).Should().BeTrue();
            var tip = ToolTip.GetTip(editor)?.ToString();
            tip.Should().Contain("Server: First message").And.Contain("Second message");
            if (autoQuickInfo && hasQuickInfo) tip.Should().Contain("Quick info");
            else tip.Should().NotContain("Quick info");

            editor.CaretOffset = editor.Document.GetLineByNumber(line + 1).Offset + 7;
            UiAutomationDriver.Hover(editor, null, null, null, out _).Success.Should().BeTrue();
            await WaitForTip(editor,
                () => autoQuickInfo && hasQuickInfo
                    ? ToolTip.GetIsOpen(editor) && ToolTip.GetTip(editor)?.ToString() == "Quick info"
                    : ToolTip.GetTip(editor) is null,
                "the hover outside diagnostics to replace or clear the tooltip");
            var outsideTip = ToolTip.GetTip(editor)?.ToString() ?? "";
            outsideTip.Should().NotContain("First message");
            outsideTip.Should().NotContain("Second message");

            UiAutomationDriver.EndHover(editor);
            Dispatcher.UIThread.RunJobs();
            ToolTip.GetTip(editor).Should().BeNull();
        }
        finally { window.Close(); vm.Dispose(); }
    }
}

public class HoverTipWaitTests
{
    [AvaloniaFact]
    public async Task Waiting_for_a_tip_allows_it_to_open_after_the_old_fixed_wait()
    {
        var button = new Button();
        ToolTip.SetTip(button, "Slow tip");
        var window = new Window { Content = button };
        window.Show();
        try
        {
            using var timer = DispatcherTimer.RunOnce(() => ToolTip.SetIsOpen(button, true),
                TimeSpan.FromMilliseconds(900));
            await HoverThroughWindowInputTests.WaitForTip(button);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Waiting_for_a_tip_reports_the_condition_elapsed_time_and_last_tip_on_timeout()
    {
        var button = new Button();
        ToolTip.SetTip(button, "Last tip");
        Func<Task> wait = () => HoverThroughWindowInputTests.WaitForTip(button, timeoutMs: 40);
        await wait.Should().ThrowAsync<Xunit.Sdk.XunitException>()
            .WithMessage("*waited*ms (limit 40 ms) for the tooltip to open; tooltip open: False; tip: Last tip*");
    }
}
