using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
using HexIDE.Projects;
using HexIDE.Runtime.Debugging;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Views;

/// <summary>The tip with a variable's value, over a paused program's code, through the window's own mouse.</summary>
public class ValueTipTests
{
    [AvaloniaTheory]
    [InlineData("step")]
    [InlineData("continue")]
    [InlineData("end")]
    [InlineData("a line in Immediate")]
    public async Task An_open_value_tip_goes_when_the_program_moves_or_its_value_may_have_changed(string move)
    {
        var debug = Substitute.For<IDebugController>();
        var value = 1;
        debug.EvaluateWatchAsync(Arg.Any<string>()).Returns(_ =>
            new DebugEvalResult(true, $"{value}", "Long", true, new DebugNode("count", $"{value}", "Long")));
        var settings = Substitute.For<ISettingsService>();
        settings.TabWidth.Returns(4);
        using var vm = new CodeEditorViewModel(Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), new EventBus(), Substitute.For<ILspClient>(), settings,
            Substitute.For<IStatusBarService>(), Substitute.For<IBookmarkService>(), Substitute.For<IBreakpointService>(), debug,
            Substitute.For<IRunScope>(), Substitute.For<ILocalizationService>());
        var module = new ModuleDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Sub Main()\r\n    count = count + 1\r\nEnd Sub\r\n");
        vm.Initialize(module);
        var window = new Window { Content = new CodeEditorView { DataContext = vm }, Width = 800, Height = 350 };
        window.SetRenderScaling(1.5);
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var editor = window.GetVisualDescendants().OfType<TextEditor>().First();
            void Pause(int line)
            {
                var stop = new StoppedInfo(StopReason.Step, "Module1", line);
                debug.State.Returns(DebugState.Paused);
                debug.CurrentStop.Returns(stop);
                debug.Stopped += Raise.Event<Action<StoppedInfo>>(stop);
            }
            Pause(3);
            await Hover(window, editor, 0);
            ToolTip.GetTip(editor).Should().Be("count = 1", "the premise: the tip is open");
            ToolTip.GetIsOpen(editor).Should().BeTrue();

            value = 2;
            if (move == "step") Pause(4);
            else if (move == "a line in Immediate") debug.ValuesChanged += Raise.Event<Action>();
            else
            {
                debug.State.Returns(move == "end" ? DebugState.Stopped : DebugState.Running);
                debug.CurrentStop.Returns((StoppedInfo?)null);
                debug.Continued += Raise.Event<Action>();
            }
            Dispatcher.UIThread.RunJobs();

            ToolTip.GetIsOpen(editor).Should().BeFalse();
            ToolTip.GetTip(editor).Should().BeNull("a tip that is closed and still attached is reported, and can open again");

            if (move != "step") return;
            await Hover(window, editor, 1);
            ToolTip.GetTip(editor).Should().Be("count = 2", "a move too small for a new hover opens one after a step");
        }
        finally { window.Close(); }
    }

    // On the first "count" of line 2, and until its tip is there.
    private static async Task Hover(Window window, TextEditor editor, double nudge)
    {
        var text = editor.TextArea.TextView;
        text.EnsureVisualLines();
        var offset = editor.Document.Text.IndexOf("count", StringComparison.Ordinal);
        var at = text.GetVisualPosition(new TextViewPosition(editor.Document.GetLocation(offset + 2)), VisualYPosition.TextMiddle)
                 - text.ScrollOffset;
        window.MouseMove(text.TranslatePoint(at, window)!.Value + new Point(nudge, 0));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (ToolTip.GetTip(editor) is null && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }
}
