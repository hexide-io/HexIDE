using Avalonia.Controls;
using Avalonia.Labs.Input;
using Avalonia.Threading;
using HexIDE.Automation;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Runtime;
using HexIDE.Runtime.Debugging;
using HexIDE.Utils;

namespace HexIDE.Integration.Tests.Views;

public class RunningFormShortcutTests
{
    // vb6.exe SP6 measurements (2026-11-16): https://github.com/hexide-io/HexIDE/issues/1297
    [AvaloniaFact]
    public async Task Break_key_then_statement_gate_activates_ide()
    {
        await using var owned = new RealComposition();
        _ = owned.Composition.Root;
        var previous = Static.MainView;
        var activation = new IdeActivationProbe();
        var ide = ToolbarAutomationNameTests.ShowMainView(activation.Window);
        Static.MainView = (MainView)ide.Content!;
        // The pause reaches the window through the view's own view model, as in the IDE (PauseFocusRequested).
        Static.MainView.DataContext = owned.Composition.Root;
        var input = new TextBox();
        var form = new VBFormRuntime { Content = input };
        var debug = (IDebugGate)owned.Engine.Debugger;
        var main = Static.MainView;
        CommandManager.GetCommandBindings(main)!.Clear();
        CommandManager.GetCommandBindings(main)!.Add(new CommandBinding
        {
            Command = ApplicationCommands.BreakProjectCommand,
            ExecutingCommand = new DelegateCommand(debug.Pause)
        });
        try
        {
            form.Show();
            IdeDialogOwnershipTests.Activate(form);
            debug.Reset();
            input.Focus().Should().BeTrue();
            // The declared gesture. On Windows the keymap appends Ctrl+Cancel, Windows' name for Ctrl+Break, and that
            // stays on the static command for the rest of the run.
            var gesture = ApplicationCommands.BreakProjectCommand.Gestures.First();
            var reply = UiAutomationDriver.PressKey(input, gesture.Key.ToString(), gesture.KeyModifiers.ToString());
            reply.Success.Should().BeTrue(reply.Error);
            reply.Mechanism.Should().Be("window-input");
            var paused = debug.OnStatementAsync(1, "Form1", null);
            debug.State.Should().Be(DebugState.Paused);
            Dispatcher.UIThread.RunJobs();
            activation.Requests.Should().Be(1);
            debug.Continue();
            await paused;
        }
        finally { debug.Stop(); form.Close(); ide.Close(); Static.MainView = previous; }
    }

    // The key's message can't arrive during a loop with no DoEvents, and nor can what was typed before it (#8263).
    [AvaloniaFact]
    public async Task What_was_typed_during_a_loop_goes_to_the_form_before_the_ide_comes_forward()
    {
        await using var owned = new RealComposition();
        var root = owned.Composition.Root;
        var debug = (DebugController)owned.Engine.Debugger;
        var order = new List<string>();
        root.PauseFocusRequested += () => order.Add("the IDE comes forward");
        debug.Reset();
        debug.TimeSliceMs = -1;
        debug.BreakKeyDown = () => true;
        try
        {
            Dispatcher.UIThread.Post(() => order.Add("a key"), DispatcherPriority.Input);
            var paused = debug.OnStatementAsync(1, "Form1", null);

            debug.State.Should().Be(DebugState.Paused);
            debug.CurrentStop!.Value.Reason.Should().Be(StopReason.Pause);
            Dispatcher.UIThread.RunJobs();
            order.Should().Equal("a key", "the IDE comes forward");
            debug.Continue();
            await paused;
        }
        finally { debug.Stop(); }
    }

    // #8308: with the reset prompt open over the IDE, a break brought the IDE's window in front of it. That window can't take
    // the keyboard while the prompt holds it, and the prompt had lost it.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_break_under_a_box_brings_the_box_forward(bool boxIsTheIdes)
    {
        await using var owned = new RealComposition();
        _ = owned.Composition.Root;
        var previous = Static.MainView;
        var activation = new IdeActivationProbe();
        var ide = ToolbarAutomationNameTests.ShowMainView(activation.Window);
        Static.MainView = (MainView)ide.Content!;
        Static.MainView.DataContext = owned.Composition.Root;
        var floating = new Window();
        var box = new Window();
        var debug = (IDebugGate)owned.Engine.Debugger;
        try
        {
            floating.Show();
            _ = box.ShowDialog(boxIsTheIdes ? ide : floating);
            Dispatcher.UIThread.RunJobs();
            // As the prompt does to every window under it.
            ide.IsEnabled = false;
            WindowActivationTests.Active(box, false);
            debug.Reset();
            debug.Pause();
            var paused = debug.OnStatementAsync(1, "Form1", null);
            debug.State.Should().Be(DebugState.Paused);
            Dispatcher.UIThread.RunJobs();

            activation.Requests.Should().Be(0);
            box.IsActive.Should().Be(boxIsTheIdes, "a box over a floating window isn't the IDE's to bring forward");
            debug.Continue();
            await paused;
        }
        finally { debug.Stop(); box.Close(); floating.Close(); ide.Close(); Static.MainView = previous; }
    }

    [AvaloniaTheory]
    [InlineData("find")]
    [InlineData("immediate")]
    [InlineData("break")]
    public void Only_Break_reaches_ide_from_running_form(string name)
    {
        var previous = Static.MainView;
        var ide = ToolbarAutomationNameTests.ShowMainView();
        var main = (MainView)ide.Content!;
        Static.MainView = main;
        var input = new TextBox();
        var form = new VBFormRuntime { Content = input };
        var command = name switch
        {
            "find" => ApplicationCommands.FindCommand,
            "immediate" => ApplicationCommands.OpenImmediateCommand,
            _ => ApplicationCommands.BreakProjectCommand
        };
        var calls = 0;
        // Bind a real IDE command, rather than invoking the handler directly.
        CommandManager.GetCommandBindings(main)!.Clear();
        CommandManager.GetCommandBindings(main)!.Add(new CommandBinding
        {
            Command = command,
            ExecutingCommand = new DelegateCommand(() => calls++)
        });
        try
        {
            form.Show();
            IdeDialogOwnershipTests.Activate(form);
            input.Focus().Should().BeTrue();
            var gesture = command.Gestures.First(); // the declared one; see Break_key_then_statement_gate_activates_ide
            var reply = UiAutomationDriver.PressKey(input, gesture.Key.ToString(), gesture.KeyModifiers.ToString());
            reply.Success.Should().BeTrue(reply.Error);
            reply.Mechanism.Should().Be("window-input");
            calls.Should().Be(name == "break" ? 1 : 0);
            if (name != "break")
            {
                var ideInput = new TextBox();
                main.Content = ideInput;
                ide.Activate();
                ideInput.Focus();
                UiAutomationDriver.PressKey(ideInput, gesture.Key.ToString(), gesture.KeyModifiers.ToString());
                calls.Should().Be(1, "the shortcut must actually be bound in the IDE");
            }
        }
        finally { form.Close(); ide.Close(); Static.MainView = previous; }
    }
}
