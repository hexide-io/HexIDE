using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Rendering;
using HexIDE.Automation;
using HexIDE.Bookmarks;
using HexIDE.Controls;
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
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;

namespace HexIDE.Integration.Tests.Automation;

public class CodeWindowClickTests
{
    private sealed class Scene : IDisposable
    {
        public Window Window { get; }
        public TextEditor Editor { get; }
        public CodeEditorViewModel Vm { get; }
        private readonly CodeLensSession lenses;
        private readonly CodeLensDisplay display;

        public Scene()
        {
            var events = Substitute.For<IEventBus>();
            events.Subscribe<CreateOrNavigateToSubEvent>(Arg.Any<Action<CreateOrNavigateToSubEvent>>()).Returns(Substitute.For<IDisposable>());
            events.Subscribe<ApplyAllUnsavedChangesEvent>(Arg.Any<Action<ApplyAllUnsavedChangesEvent>>()).Returns(Substitute.For<IDisposable>());
            events.Subscribe<FormUnloadedEvent>(Arg.Any<Action<FormUnloadedEvent>>()).Returns(Substitute.For<IDisposable>());
            events.Subscribe<DocumentSavedEvent>(Arg.Any<Action<DocumentSavedEvent>>()).Returns(Substitute.For<IDisposable>());
            var settings = Substitute.For<ISettingsService>();
            settings.TabWidth.Returns(4);
            var lsp = Substitute.For<ILspClient>();
            lsp.RequestDocumentSymbolsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<DocumentSymbol>());
            Vm = new CodeEditorViewModel(Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(),
                Substitute.For<IProjectService>(), events, lsp, settings, Substitute.For<IStatusBarService>(),
                new BookmarkService(), new BreakpointService(), Substitute.For<IDebugController>(), new RunScope(),
                Substitute.For<ILocalizationService>());
            var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P3827"), "Main", ModuleKind.StandardModule);
            module.UpdateCode(string.Join("\n", Enumerable.Repeat("' abcdefghijklmnop", 120)));
            Vm.Initialize(module);
            var view = new CodeEditorView { DataContext = Vm };
            Window = new Window { Content = view, Width = 800, Height = 400 };
            Window.Show();
            Window.SetRenderScaling(1.5);
            Editor = view.FindControl<TextEditor>("TextEditor")!;
            Render();
            var before = Editor.TextArea.TextView.GetVisualPosition(new TextViewPosition(5, 1), VisualYPosition.TextMiddle).Y;
            var client = Substitute.For<ILspClient>();
            client.IsRunning.Returns(true);
            client.RequestCodeLensesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([
                new CodeLens(new HexIDE.Lsp.Messages.Range(new Position(2, 0), new Position(2, 0)), new Command("0 references", "test"))]);
            lenses = new CodeLensSession(client, Vm.GetDocumentUriPublic());
            display = new CodeLensDisplay(Editor, new Canvas(), lenses, _ => { });
            Render();
            Editor.TextArea.TextView.GetVisualPosition(new TextViewPosition(5, 1), VisualYPosition.TextMiddle).Y
                .Should().BeGreaterThan(before, "the lens has shifted the click's rendered line");
        }

        public void Render()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            Editor.TextArea.TextView.EnsureVisualLines();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        public Control Target(string kind) => kind switch
        {
            "text" => Editor.TextArea.TextView,
            "editor" => Editor,
            "view" => (Control)Window.Content!,
            "breakpoint" => Editor.TextArea.LeftMargins.OfType<BreakpointMargin>().Single(),
            "numbers" => Editor.TextArea.LeftMargins.OfType<LineNumberMargin>().Single(),
            _ => Editor.TextArea.LeftMargins.First(m => m.GetType().Name == "FoldingMargin")
        };

        public string Point(Control target, int line, int column = 1)
        {
            var view = Editor.TextArea.TextView;
            var point = view.GetVisualPosition(new TextViewPosition(line, column), VisualYPosition.TextMiddle) - view.ScrollOffset;
            var local = view.TranslatePoint(point, target)!.Value;
            if (target is AbstractMargin) local = new Point(target.Bounds.Width / 2, local.Y);
            return FormattableString.Invariant($"{local.X},{local.Y}");
        }

        public void Dispose() { display.Dispose(); lenses.Dispose(); Window.Close(); Vm.Dispose(); }
    }

    // #8521: the menu's commands work at the caret, so Toggle Breakpoint took another line's breakpoint away.
    [AvaloniaTheory]
    [InlineData("text", 4, 0, 4)]
    [InlineData("text", 18, 60, 19)]   // past the end of the line
    [InlineData("numbers", 4, 0, 1)]
    public async Task A_right_click_moves_the_caret_to_what_was_clicked(string target, int column, int right, int toColumn)
    {
        using var scene = new Scene();
        scene.Editor.TextArea.Caret.Position = new TextViewPosition(2, 3);
        scene.Editor.Select(20, 5);
        scene.Editor.CaretOffset = 25;
        var opened = 0;
        ((MenuFlyout)scene.Editor.ContextFlyout!).Opened += (_, _) => opened = scene.Editor.TextArea.Caret.Line;
        var control = scene.Target(target);
        var at = Point.Parse(scene.Point(control, 6, column)) + new Point(right, 0);

        await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(control, "click",
            FormattableString.Invariant($"{at.X},{at.Y} right")));
        scene.Render();

        (scene.Editor.TextArea.Caret.Line, scene.Editor.TextArea.Caret.Column).Should().Be((6, toColumn));
        scene.Editor.SelectionLength.Should().Be(0);
        opened.Should().Be(6, "the caret has moved by the time the menu is there");
    }

    [AvaloniaFact]
    public async Task A_right_click_inside_the_selection_leaves_it()
    {
        using var scene = new Scene();
        var start = scene.Editor.Document.GetOffset(6, 3);
        scene.Editor.CaretOffset = start + 8;
        scene.Editor.Select(start, 8);
        var caret = scene.Editor.CaretOffset;
        var text = scene.Target("text");

        await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(text, "click", scene.Point(text, 6, 6) + " right"));
        scene.Render();

        (scene.Editor.SelectionStart, scene.Editor.SelectionLength, scene.Editor.CaretOffset).Should().Be((start, 8, caret));
        ((MenuFlyout)scene.Editor.ContextFlyout!).IsOpen.Should().BeTrue();
    }

    [AvaloniaFact]
    public void The_menu_key_leaves_the_caret()
    {
        using var scene = new Scene();
        scene.Editor.CaretOffset = 25;
        scene.Editor.TextArea.TextView.RaiseEvent(new ContextRequestedEventArgs());
        scene.Render();
        scene.Editor.CaretOffset.Should().Be(25);
        ((MenuFlyout)scene.Editor.ContextFlyout!).IsOpen.Should().BeTrue();
    }

    // docs/vb6-fidelity-oracle/the-vb6-ide-while-a-program-is-stopped.md: these are in VB6's menu while stopped (#8493).
    [AvaloniaTheory]
    [InlineData(DebugState.Stopped, false)]
    [InlineData(DebugState.Running, false)]
    [InlineData(DebugState.Paused, true)]
    public void The_menu_has_the_debuggers_commands_while_a_program_is_stopped(DebugState state, bool shown)
    {
        using var scene = new Scene();
        scene.Vm.DebugController.State.Returns(state);
        scene.Editor.TextArea.TextView.RaiseEvent(new ContextRequestedEventArgs());
        scene.Render();

        var visible = ((MenuFlyout)scene.Editor.ContextFlyout!).Items.OfType<MenuItem>().Where(item => item.IsVisible)
            .Select(item => item.Command).ToArray();
        visible.Should().Contain(ApplicationCommands.AddWatchCommand);
        foreach (var command in new[] { ApplicationCommands.QuickWatchCommand, ApplicationCommands.RunToCursorCommand,
                     ApplicationCommands.SetNextStatementCommand, ApplicationCommands.ShowNextStatementCommand })
            visible.Contains(command).Should().Be(shown, command.Name);
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Covered_text_names_the_cover_and_the_line_it_covers(bool drag, bool otherCover)
    {
        using var scene = new Scene();
        scene.Editor.Document.Text = "Sub Helper()\n" + string.Join("\n", Enumerable.Repeat("' abcdefghijklmnop", 120)) + "\nEnd Sub";
        scene.Render();
        var view = (CodeEditorView)scene.Window.Content!;
        var headers = view.FindControl<StackPanel>("StickyHeaders")!;
        var settings = Substitute.For<ISettingsService>();
        settings.IsStickyScrollEnabled.Returns(true);
        settings.StickyScrollDepth.Returns(1);
        var folds = (FoldingManager)scene.Editor.TextArea.TextView.GetService(typeof(FoldingManager))!;
        var fold = folds.CreateFolding(0, scene.Editor.Document.TextLength);
        using var sticky = new StickyScrollController(headers, scene.Editor, settings, () => [fold]);
        scene.Editor.GetVisualDescendants().OfType<ScrollViewer>().First().Offset = new Vector(0, 400);
        scene.Render();
        sticky.Refresh();
        if (otherCover)
        {
            var parent = (Grid)headers.Parent!;
            headers.IsVisible = false;
            headers = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            parent.Children.Add(headers);
            headers.Children.Add(new Button { Content = "Other cover", HorizontalAlignment = HorizontalAlignment.Stretch });
        }
        scene.Render();
        var header = headers.Children.OfType<Button>().Single();
        var local = header.TranslatePoint(new Point(60, header.Bounds.Height / 2), scene.Editor)!.Value;
        var textView = scene.Editor.TextArea.TextView;
        var textPoint = scene.Editor.TranslatePoint(local, textView)!.Value;
        var coveredLine = textView.GetPosition(textPoint + textView.ScrollOffset)!.Value.Line;
        var point = FormattableString.Invariant($"{local.X},{local.Y}");
        var result = await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(scene.Editor, "click",
            point + (drag ? FormattableString.Invariant($" to {local.X + 60},{local.Y + 50}") : "")));
        result.Success.Should().BeTrue(result.Error);
        result.Detail.Should().Contain(otherCover ? "on 'Button[Other cover]', which covers line " : "on the sticky header for 'Sub Helper()', which covers line ")
            .And.Contain($"covers line {coveredLine} of P3827/Main")
            .And.NotContain($"; line {coveredLine}, column")
            .And.NotContain($"; line {coveredLine} of");
    }

    [AvaloniaTheory]
    [InlineData("text", "click")]
    [InlineData("view", "click")]
    [InlineData("breakpoint", "click")]
    [InlineData("numbers", "click")]
    [InlineData("fold", "click")]
    [InlineData("text", "double_click")]
    [InlineData("breakpoint", "double_click")]
    [InlineData("numbers", "double_click")]
    [InlineData("fold", "double_click")]
    public async Task Pixel_click_reports_the_document_line_and_existing_marks(string kind, string action)
    {
        using var scene = new Scene();
        scene.Vm.ToggleBreakpoint(5);
        scene.Vm.ToggleBookmark(5);
        var target = scene.Target(kind);
        var result = await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(target, action, scene.Point(target, 5, 3)));
        result.Success.Should().BeTrue(result.Error);
        result.Detail.Should().Contain("line 5").And.Contain("of P3827/Main").And.Contain("breakpoint").And.Contain("bookmark");
        if (kind == "text") result.Detail.Should().Contain("column 3");
        if (kind == "breakpoint" && action == "click") scene.Vm.HasBreakpoint(5).Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData("text")]
    [InlineData("breakpoint")]
    [InlineData("numbers")]
    [InlineData("fold")]
    public async Task Drag_reports_both_endpoints(string kind)
    {
        using var scene = new Scene();
        var target = scene.Target(kind);
        var result = await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(target, "click",
            scene.Point(target, 4) + " to " + scene.Point(target, 7)));
        result.Success.Should().BeTrue(result.Error);
        result.Detail.Should().Contain("line 4").And.Contain("line 7").And.Contain("of P3827/Main");
    }

    [AvaloniaTheory]
    [InlineData("text")]
    [InlineData("editor")]
    [InlineData("view")]
    [InlineData("breakpoint")]
    [InlineData("numbers")]
    [InlineData("fold")]
    public async Task Line_target_scrolls_to_the_requested_line(string kind)
    {
        using var scene = new Scene();
        var result = await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(scene.Target(kind), "click", "line:100,col:3"));
        result.Success.Should().BeTrue(result.Error);
        result.Detail.Should().Contain("line 100").And.Contain("of P3827/Main");
        if (kind is "text" or "editor" or "view") scene.Editor.TextArea.Caret.Location.Should().Be(new AvaloniaEdit.Document.TextLocation(100, 3));
        if (kind == "breakpoint") scene.Vm.HasBreakpoint(100).Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData("text", "double_click")]
    [InlineData("breakpoint", "double_click")]
    [InlineData("numbers", "double_click")]
    [InlineData("fold", "double_click")]
    [InlineData("text", "click")]
    public async Task Line_only_targets_use_the_rendered_glyph(string kind, string action)
    {
        using var scene = new Scene();
        var result = await UiAutomationDriver.FinishAsync(await UiAutomationDriver.InteractAsync(scene.Target(kind), action, "line:5"));
        result.Success.Should().BeTrue(result.Error);
        result.Detail.Should().Contain("line 5").And.Contain("of P3827/Main");
    }

    [AvaloniaTheory]
    [InlineData("line:9999", "121 lines")]
    [InlineData("line:0", "121 lines")]
    [InlineData("line:5,col:999", "column")]
    public async Task Invalid_positions_are_refused_before_pressing(string value, string reason)
    {
        using var scene = new Scene();
        var result = await UiAutomationDriver.InteractAsync(scene.Editor, "click", value);
        result.Success.Should().BeFalse();
        result.Error.Should().Contain(reason);
    }
}
