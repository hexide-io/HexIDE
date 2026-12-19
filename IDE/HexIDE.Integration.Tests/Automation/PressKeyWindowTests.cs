using System.Collections.Generic;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using HexIDE.Automation;
using HexIDE.Runtime;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Integration.Tests.Automation;

public class PressKeyWindowTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private static Window RunForm(string controls, string code)
    {
        var frm = $"""
            VERSION 5.00
            Begin VB.Form Form1
               Caption = "Form1"
               ClientHeight = 3000
               ClientWidth = 4000
               {controls}
            End
            Attribute VB_Name = "Form1"
            {code}
            """;
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDeserializer().Deserialize(project, frm.ReplaceLineEndings("\r\n"), new NullSink())!;
        project.AddForm(form);
        VBLoader.RunForm(form, CancellationToken.None, out var window);
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void An_empty_form_receives_its_own_keys()
    {
        var window = RunForm("", """
            Private Sub Form_KeyDown(KeyCode As Integer, Shift As Integer)
                Debug.Print "FD" & KeyCode & "/" & Shift
            End Sub
            Private Sub Form_KeyPress(KeyAscii As Integer)
                Debug.Print "FP" & KeyAscii
            End Sub
            Private Sub Form_KeyUp(KeyCode As Integer, Shift As Integer)
                Debug.Print "FU" & KeyCode & "/" & Shift
            End Sub
            """);
        var printed = new List<string>();
        Action<string> print = printed.Add;
        VBDebugConsole.Output += print;
        try
        {
            var outcome = UiAutomationDriver.PressKey(window, "K", null);

            outcome.Success.Should().BeTrue(outcome.Error);
            // #2325, docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md, "A form with no controls".
            printed.Should().Equal("FD75/0", "FP107", "FU75/0");
        }
        finally
        {
            VBDebugConsole.Output -= print;
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_form_whose_only_focusable_item_is_its_menu_receives_its_own_keys()
    {
        var window = RunForm("""
            Begin VB.Menu mnuFile
               Caption = "&File"
               Begin VB.Menu mnuOpen
                  Caption = "&Open"
               End
            End
            """, """
            Private Sub Form_KeyDown(KeyCode As Integer, Shift As Integer)
                Debug.Print "FD" & KeyCode & "/" & Shift
            End Sub
            Private Sub Form_KeyPress(KeyAscii As Integer)
                Debug.Print "FP" & KeyAscii
            End Sub
            Private Sub Form_KeyUp(KeyCode As Integer, Shift As Integer)
                Debug.Print "FU" & KeyCode & "/" & Shift
            End Sub
            """);
        var printed = new List<string>();
        Action<string> print = printed.Add;
        VBDebugConsole.Output += print;
        try
        {
            window.FocusManager!.GetFocusedElement().Should().BeNull();

            var outcome = UiAutomationDriver.PressKey(window, "K", null);

            outcome.Success.Should().BeTrue(outcome.Error);
            // Oracle sitting 1218c (oracle PR #7396), row 1, kmn: docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md.
            printed.Should().Equal("FD75/0", "FP107", "FU75/0");
            outcome.Detail.Should().Contain("went to the window itself").And.NotContain("moved focus");
        }
        finally
        {
            VBDebugConsole.Output -= print;
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_window_with_nothing_focused_takes_the_key_itself_rather_than_its_menu()
    {
        var file = new MenuItem { Name = "File", Header = "_File" };
        var menu = new Menu { Items = { file } };
        DockPanel.SetDock(menu, Avalonia.Controls.Dock.Top);
        var go = new Button { Name = "Go" };
        var clicks = 0;
        go.Click += (_, _) => clicks++;
        var panel = new DockPanel { Children = { menu, go } };
        var window = new Window { Width = 200, Height = 100, Content = panel };
        var keys = new List<(object? Source, Key Key)>();
        window.AddHandler(InputElement.KeyDownEvent, (_, e) => keys.Add((e.Source, e.Key)),
            RoutingStrategies.Tunnel, handledEventsToo: true);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            window.FocusManager!.GetFocusedElement().Should().BeNull();

            var outcome = UiAutomationDriver.PressKey(window, "Enter", null);

            outcome.Success.Should().BeTrue(outcome.Error);
            keys.Should().Equal([(window, Key.Enter)]);
            clicks.Should().Be(0);
            file.IsFocused.Should().BeFalse();
            outcome.Detail.Should().EndWith(". The key went to the window itself, as a person's does when nothing in it has focus. "
                + "To press it on a control, address that control.").And.NotContain("moved focus");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Tab_on_a_window_with_nothing_focused_focuses_its_first_tab_stop()
    {
        var first = new Button { Name = "First" };
        var second = new Button { Name = "Second" };
        var window = new Window { Content = new StackPanel { Children = { first, second } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            window.FocusManager!.GetFocusedElement().Should().BeNull();

            var outcome = UiAutomationDriver.PressKey(window, "Tab", null);

            outcome.Success.Should().BeTrue(outcome.Error);
            window.FocusManager.GetFocusedElement().Should().BeSameAs(first);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_form_whose_only_control_is_hidden_receives_the_key_on_its_window()
    {
        var window = RunForm("""
            Begin VB.CommandButton Command1
               Caption = "Ask"
               Height = 375
               Left = 120
               Top = 120
               Width = 1215
            End
            """, """
            Private Sub Form_Load()
                Command1.Visible = False
            End Sub
            Private Sub Form_KeyDown(KeyCode As Integer, Shift As Integer)
                Debug.Print "FD" & KeyCode & "/" & Shift
            End Sub
            Private Sub Form_KeyPress(KeyAscii As Integer)
                Debug.Print "FP" & KeyAscii
            End Sub
            Private Sub Form_KeyUp(KeyCode As Integer, Shift As Integer)
                Debug.Print "FU" & KeyCode & "/" & Shift
            End Sub
            """);
        var keys = new List<(object? Source, Key Key)>();
        window.AddHandler(InputElement.KeyDownEvent, (_, e) => keys.Add((e.Source, e.Key)),
            RoutingStrategies.Tunnel, handledEventsToo: true);
        var printed = new List<string>();
        Action<string> print = printed.Add;
        VBDebugConsole.Output += print;
        try
        {
            var outcome = UiAutomationDriver.PressKey(window, "K", null);

            outcome.Success.Should().BeTrue(outcome.Error);
            keys.Should().Equal([(window, Key.K)]);
            outcome.Detail.Should().Contain("went to the window itself").And.Contain("as a person's does when nothing in it has focus");
            // #7352, docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md, "A form whose controls can't take the focus".
            printed.Should().Equal("FD75/0", "FP107", "FU75/0");
        }
        finally
        {
            VBDebugConsole.Output -= print;
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_container_with_only_hidden_key_targets_names_an_example_and_refuses_the_key()
    {
        var clicks = 0;
        var button = new Button { Name = "Hidden", IsVisible = false };
        button.Click += (_, _) => clicks++;
        var panel = new StackPanel { Name = "Buttons", Children = { button } };
        var window = new Window { Width = 200, Height = 100, Content = panel };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var path = UiAutomationDriver.PathWithin(window, "Window", button);
            path.Should().EndWith("/Button[Hidden]");

            var outcome = UiAutomationDriver.PressKey(panel, "Enter", null);

            outcome.Success.Should().BeFalse();
            outcome.Error.Should().Contain("Everything under 'StackPanel[Buttons]' that could take a key is hidden")
                .And.Contain($"For example, 'Button[Hidden]' is not showing, at {path}")
                .And.Contain("dump_visual_tree marks \"isHidden\": true")
                .And.EndWith("'press_key' was refused and nothing was done.");
            clicks.Should().Be(0);
        }
        finally { window.Close(); }
    }
}
