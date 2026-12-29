using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions.Execution;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

public sealed class RuntimeMenuFocusTests : IDisposable
{
    // These tests drive the in-window menu bar with Alt and Escape. On macOS a running form's menu is the system menu bar
    // (FormNativeMenu.UseSystemMenuBar), where the in-window bar isn't the live menu and Alt+F opens nothing, so both
    // Escape tests failed there before reaching Escape (#7460). Pin the in-window bar on every OS, as ClassicRenderTests does.
    private readonly bool systemMenuBar = FormNativeMenu.UseSystemMenuBar;

    public RuntimeMenuFocusTests() => FormNativeMenu.UseSystemMenuBar = false;

    public void Dispose() => FormNativeMenu.UseSystemMenuBar = systemMenuBar;

    private const string Menu = """
           Begin VB.Menu mnuFile
              Caption = "&File"
              Begin VB.Menu mnuExit
                 Caption = "E&xit"
              End
           End
        """;

    private const string TextBox = """
           Begin VB.TextBox Text1
              Width = 1200
              Height = 360
              TabIndex = 0
           End
        """;

    private const string KeyEvents = """
        Private Sub Text1_KeyDown(KeyCode As Integer, Shift As Integer)
            Debug.Print "key|Text1 KeyDown " & KeyCode & " " & Shift
        End Sub
        Private Sub Text1_KeyPress(KeyAscii As Integer)
            Debug.Print "key|Text1 KeyPress " & KeyAscii
        End Sub
        Private Sub Text1_KeyUp(KeyCode As Integer, Shift As Integer)
            Debug.Print "key|Text1 KeyUp " & KeyCode & " " & Shift
        End Sub
        Private Sub Form_KeyDown(KeyCode As Integer, Shift As Integer)
            Debug.Print "key|Form1 KeyDown " & KeyCode & " " & Shift
        End Sub
        Private Sub Form_KeyPress(KeyAscii As Integer)
            Debug.Print "key|Form1 KeyPress " & KeyAscii
        End Sub
        Private Sub Form_KeyUp(KeyCode As Integer, Shift As Integer)
            Debug.Print "key|Form1 KeyUp " & KeyCode & " " & Shift
        End Sub
        """;

    private const string ReportTextFocus = """
        Public Sub ReportFocus()
            Debug.Print "screen|" & Screen.ActiveControl.Name
            Debug.Print "form|" & Form1.ActiveControl.Name
        End Sub
        """;

    private const string ReportNoControl = """
        Public Sub ReportFocus()
            On Error Resume Next
            Dim controlName As String
            controlName = Screen.ActiveControl.Name
            Debug.Print "screen.Name|" & Err.Number
            Err.Clear
            Debug.Print "form nothing|" & (Form1.ActiveControl Is Nothing)
            controlName = Form1.ActiveControl.Name
            Debug.Print "form.Name|" & Err.Number
        End Sub
        """;

    // VB6 SP6, native and p-code, sitting 1218c (kmt): https://github.com/hexide-io/HexIDE/pull/7396.
    [AvaloniaFact]
    public void Escape_returns_focus_and_keyboard_input_to_the_text_box()
    {
        using var assertions = new AssertionScope();
        var run = MDIChildRuntimeTests.Run("Form1.Show", designerLines: TextBox + Environment.NewLine + Menu,
            ordinaryForm: true, form1Events: KeyEvents + Environment.NewLine + ReportTextFocus, input: window =>
            {
                var text = window.GetVisualDescendants().OfType<VBTextBox>().Single();
                window.FocusManager!.GetFocusedElement().Should().BeSameAs(text);
                TypeK(window);
                OpenAndDismissMenu(window);
                window.FocusManager.GetFocusedElement().Should().BeSameAs(text);
                TypeK(window);
                window.ExecuteSub("ReportFocus");
                Dispatcher.UIThread.RunJobs();
            });

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith("key|", StringComparison.Ordinal)).Should().Equal(
            "key|Text1 KeyDown 75 0", "key|Text1 KeyPress 107", "key|Text1 KeyUp 75 0",
            "key|Text1 KeyDown 18 4", "key|Text1 KeyDown 70 4", "key|Text1 KeyUp 27 0",
            "key|Text1 KeyDown 75 0", "key|Text1 KeyPress 107", "key|Text1 KeyUp 75 0");
        run.Log.Should().ContainInOrder("screen|Text1", "form|Text1");
    }

    // VB6 SP6, native and p-code, sitting 1218c (kmn): https://github.com/hexide-io/HexIDE/pull/7396.
    // #7387 infers the form's own ActiveControl from the focus measurement. Form key delivery belongs to #7386.
    [AvaloniaFact]
    public void Escape_leaves_a_menu_only_form_without_a_focused_control()
    {
        using var assertions = new AssertionScope();
        var run = MDIChildRuntimeTests.Run("Form1.Show", designerLines: Menu, ordinaryForm: true,
            form1Events: KeyEvents + Environment.NewLine + ReportNoControl,
            input: window =>
            {
                window.FocusManager!.GetFocusedElement().Should().BeNull();
                OpenAndDismissMenu(window);
                window.FocusManager.GetFocusedElement().Should().BeNull();
                TypeK(window);
                window.ExecuteSub("ReportFocus");
                Dispatcher.UIThread.RunJobs();
            });

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith("key|", StringComparison.Ordinal)).Should().Equal(
            "key|Form1 KeyDown 18 4", "key|Form1 KeyDown 70 4", "key|Form1 KeyUp 27 0",
            "key|Form1 KeyDown 75 0", "key|Form1 KeyPress 107", "key|Form1 KeyUp 75 0");
        run.Log.Should().Contain("screen.Name|91");
        run.Log.Should().ContainInOrder("form nothing|True", "form.Name|91");
    }

    // #7463 applies the 1218c kmt and kmn post-dismissal rows to the system menu: https://github.com/hexide-io/HexIDE/pull/7396.
    [AvaloniaFact]
    public void Closing_the_system_menu_preserves_text_box_focus_and_keyboard_input()
    {
        using var assertions = new AssertionScope();
        var run = RunWithSystemMenuBar(TextBox + Environment.NewLine + Menu, ReportTextFocus, window =>
        {
            var text = window.GetVisualDescendants().OfType<VBTextBox>().Single();
            window.FocusManager!.GetFocusedElement().Should().BeSameAs(text);
            TypeK(window);
            OpenAndCloseSystemMenu(window);
            window.FocusManager.GetFocusedElement().Should().BeSameAs(text);
            window.ExecuteSub("ReportFocus");
            Dispatcher.UIThread.RunJobs();
            TypeK(window);
        });

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.Contains('|')).Should().Equal(
            "key|Text1 KeyDown 75 0", "key|Text1 KeyPress 107", "key|Text1 KeyUp 75 0",
            "screen|Text1", "form|Text1",
            "key|Text1 KeyDown 75 0", "key|Text1 KeyPress 107", "key|Text1 KeyUp 75 0");
    }

    [AvaloniaFact]
    public void Closing_the_system_menu_leaves_a_menu_only_form_without_a_focused_control()
    {
        using var assertions = new AssertionScope();
        var run = RunWithSystemMenuBar(Menu, ReportNoControl, window =>
        {
            window.FocusManager!.GetFocusedElement().Should().BeNull();
            OpenAndCloseSystemMenu(window);
            window.FocusManager.GetFocusedElement().Should().BeNull();
            window.ExecuteSub("ReportFocus");
            Dispatcher.UIThread.RunJobs();
            TypeK(window);
        });

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.Contains('|')).Should().Equal("screen.Name|91", "form nothing|True", "form.Name|91",
            "key|Form1 KeyDown 75 0", "key|Form1 KeyPress 107", "key|Form1 KeyUp 75 0");
    }

    private static MDIChildRuntimeTests.Result RunWithSystemMenuBar(string designerLines, string reportFocus,
        Action<VBFormRuntime> input)
    {
        var previous = FormNativeMenu.UseSystemMenuBar;
        FormNativeMenu.UseSystemMenuBar = true;
        try
        {
            return MDIChildRuntimeTests.Run("Form1.Show", designerLines: designerLines, ordinaryForm: true,
                form1Events: KeyEvents + Environment.NewLine + reportFocus, input: input);
        }
        finally
        {
            FormNativeMenu.UseSystemMenuBar = previous;
        }
    }

    private static void OpenAndCloseSystemMenu(VBFormRuntime window)
    {
        var submenu = NativeMenu.GetMenu(window)!.Items.OfType<NativeMenuItem>().Single().Menu!;
        FormNativeMenuTests.OpeningBridge().Invoke(submenu, null);
        // An open and close before the dispatcher runs is treated as a menu read (#5379).
        Dispatcher.UIThread.RunJobs();
        FormNativeMenuTests.ClosedBridge().Invoke(submenu, null);
        Dispatcher.UIThread.RunJobs();
    }

    // A list of files kept behind a separator, which only the menu's own code fills.
    [AvaloniaFact]
    public void A_submenu_that_begins_with_a_separator_opened_by_its_letter_gives_the_keyboard_to_its_first_item()
    {
        var run = MDIChildRuntimeTests.Run("Form1.Show", designerLines: """
               Begin VB.Menu mnuFile
                  Caption = "&File"
                  Begin VB.Menu mnuRecent
                     Caption = "&Recent"
                     Begin VB.Menu mnuLine
                        Caption = "-"
                     End
                     Begin VB.Menu mnuOne
                        Caption = "&One"
                     End
                     Begin VB.Menu mnuTwo
                        Caption = "&Two"
                     End
                  End
                  Begin VB.Menu mnuExit
                     Caption = "E&xit"
                  End
               End
            """, ordinaryForm: true, input: window =>
        {
            void Press(Key key, PhysicalKey physical, RawInputModifiers modifiers, string? symbol)
            {
                window.KeyPress(key, modifiers, physical, symbol);
                window.KeyRelease(key, modifiers, physical, symbol);
                Dispatcher.UIThread.RunJobs();
            }
            object? Focused() => (window.FocusManager!.GetFocusedElement() as VBMenu)?.Header;
            window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
            Press(Key.F, PhysicalKey.F, RawInputModifiers.Alt, "f");
            window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
            Press(Key.R, PhysicalKey.R, RawInputModifiers.None, "r");
            Focused().Should().Be("&One");
            Press(Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.None, null);
            Focused().Should().Be("&Two");
        });
        run.Errors.Should().BeEmpty();
    }

    private static void OpenAndDismissMenu(VBFormRuntime window)
    {
        var menu = window.GetVisualDescendants().OfType<VBMenuBar>().Single();
        window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
        window.KeyPress(Key.F, RawInputModifiers.Alt, PhysicalKey.F, "f");
        window.KeyRelease(Key.F, RawInputModifiers.Alt, PhysicalKey.F, "f");
        window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
        Dispatcher.UIThread.RunJobs();
        menu.IsOpen.Should().BeTrue();

        for (var i = 0; i < 2; i++)
        {
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
        }
        menu.IsOpen.Should().BeFalse();
    }

    private static void TypeK(VBFormRuntime window)
    {
        window.KeyPress(Key.K, RawInputModifiers.None, PhysicalKey.K, "k");
        window.KeyTextInput("k");
        window.KeyRelease(Key.K, RawInputModifiers.None, PhysicalKey.K, "k");
        Dispatcher.UIThread.RunJobs();
    }
}
