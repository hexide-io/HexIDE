using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using static HexIDE.Runtime.Integration.Tests.Views.MDIChildRuntimeTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6, native and p-code: projects a and b in
// docs/vb6-fidelity-oracle/menus-at-run-time-and-the-menu-bar.md#an-mdi-childs-menu-bar-2026-11-21-4946-sp6.
public sealed class MDIChildMenuBarTests : IDisposable
{
    private readonly bool systemMenuBar = FormNativeMenu.UseSystemMenuBar;

    public MDIChildMenuBarTests() => FormNativeMenu.UseSystemMenuBar = false;

    public void Dispose() => FormNativeMenu.UseSystemMenuBar = systemMenuBar;

    private const string FileMenu = """
           Begin VB.Menu mnuFile
              Caption = "File"
           End
        """;

    private const string GameMenu = """
           Begin VB.Menu mnuGame
              Caption = "Game"
              Begin VB.Menu mnuPlay
                 Caption = "Play"
                 Shortcut = {F6}
              End
           End
        """;

    private const string HiddenToolsMenu = """
           Begin VB.Menu mnuGame
              Caption = "Tools"
              Visible = 0
           End
        """;

    private const string ClickEvents = """
        Private Sub mnuGame_Click()
            Debug.Print "Game|" & Me.Name
        End Sub
        Private Sub mnuPlay_Click()
            Debug.Print "Play|" & Me.Name
        End Sub
        """;

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_active_child_supplies_the_bar_and_its_size_changes_at_the_next_message(bool parentHasMenu)
    {
        var reads = new List<string>();
        var resizes = 0;
        var run = Run($"""
            MDIForm1.Show
            DoEvents
            Debug.Print "bar|initial|" & MDIForm1.ScaleHeight
            Form1.Show
            DoEvents
            Debug.Print "bar|game|" & MDIForm1.ScaleHeight
            Form1.mnuGame.Visible = False
            Debug.Print "bar|hide game|" & MDIForm1.ScaleHeight
            DoEvents
            Debug.Print "bar|game hidden|" & MDIForm1.ScaleHeight
            Form1.mnuGame.Visible = True
            Debug.Print "bar|show game|" & MDIForm1.ScaleHeight
            DoEvents
            Debug.Print "bar|game shown|" & MDIForm1.ScaleHeight
            {(parentHasMenu ? """
                MDIForm1.mnuFile.Visible = False
                DoEvents
                Debug.Print "bar|hide parent menu|" & MDIForm1.ScaleHeight
                MDIForm1.mnuFile.Visible = True
                DoEvents
                Debug.Print "bar|show parent menu|" & MDIForm1.ScaleHeight
                """ : "")}
            On Error Resume Next
            Form1.mnuPlay.Visible = False
            Debug.Print "last item|" & Err.Number
            On Error GoTo 0
            Form2.Show
            DoEvents
            Debug.Print "bar|tools initially hidden|" & MDIForm1.ScaleHeight
            Form2.mnuGame.Visible = True
            Debug.Print "bar|show tools|" & MDIForm1.ScaleHeight
            DoEvents
            Debug.Print "bar|tools shown|" & MDIForm1.ScaleHeight
            Form2.mnuGame.Visible = False
            DoEvents
            Debug.Print "bar|tools hidden|" & MDIForm1.ScaleHeight
            Unload Form2
            DoEvents
            Debug.Print "bar|game restored|" & MDIForm1.ScaleHeight
            Unload Form1
            DoEvents
            Debug.Print "bar|parent restored|" & MDIForm1.ScaleHeight
            """, designerLines: GameMenu, mdiBlocks: parentHasMenu ? FileMenu : "", form2Blocks: HiddenToolsMenu,
            mdiClientWidth: 7500, mdiClientHeight: 4500, onOutput: (window, line) =>
            {
                if (line == "MDIForm1 Resize")
                    resizes++;
                if (!line.StartsWith("bar|", StringComparison.Ordinal))
                    return;
                var bar = Bar(window);
                var captions = string.Join(",", bar.Items.OfType<MenuItem>().Where(item => item.IsVisible)
                    .Select(item => item.Header));
                reads.Add($"{line}|{captions}|{resizes}");
                resizes = 0;
            });

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("last item|387");
        reads.Should().Equal([
            parentHasMenu ? "bar|initial|4140|File|1" : "bar|initial|4440||1",
            $"bar|game|4140|Game|{(parentHasMenu ? 0 : 1)}",
            "bar|hide game|4140||0",
            "bar|game hidden|4440||1",
            "bar|show game|4440|Game|0",
            "bar|game shown|4140|Game|1",
            .. (parentHasMenu ? new[] { "bar|hide parent menu|4140|Game|0", "bar|show parent menu|4140|Game|0" } : []),
            "bar|tools initially hidden|4440||1",
            "bar|show tools|4440|Tools|0",
            "bar|tools shown|4140|Tools|1",
            "bar|tools hidden|4440||1",
            "bar|game restored|4140|Game|1",
            parentHasMenu ? "bar|parent restored|4140|File|0" : "bar|parent restored|4440||1"]);
    }

    [AvaloniaFact]
    public void A_child_without_menus_leaves_the_parents_menu_on_the_bar()
    {
        var run = Run("""
            Form2.Show
            DoEvents
            Debug.Print CStr(MDIForm1.ScaleHeight)
            """, mdiBlocks: FileMenu, mdiClientWidth: 7500, mdiClientHeight: 4500, input: window =>
        {
            Bar(window).Items.OfType<MenuItem>().Should().ContainSingle().Which.Header.Should().Be("File");
        });

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("4140");
    }

    [AvaloniaFact]
    public void A_child_saved_with_only_hidden_menus_empties_the_bar()
    {
        var run = Run("""
            MDIForm1.Show
            DoEvents
            Form2.Show
            DoEvents
            Debug.Print CStr(MDIForm1.ScaleHeight)
            """, mdiBlocks: FileMenu, form2Blocks: HiddenToolsMenu, mdiClientWidth: 7500, mdiClientHeight: 4500,
            input: window =>
            {
                Bar(window).Items.OfType<MenuItem>().Should().NotContain(item => item.IsVisible);
                Bar(window).IsVisible.Should().BeFalse();
            });

        run.Errors.Should().BeEmpty();
        run.Log.Should().Contain("4440");
        run.Log.Count(line => line == "MDIForm1 Resize").Should().Be(2);
    }

    [AvaloniaFact]
    public void Clicking_a_childs_menu_runs_handlers_in_the_childs_module()
    {
        var run = Run("Form1.Show\r\nDoEvents", designerLines: GameMenu, mdiBlocks: FileMenu,
            form1Events: ClickEvents, input: window =>
            {
                window.GetVisualDescendants().OfType<VBMenuBar>().Should().ContainSingle();
                var game = Bar(window).Items.OfType<MenuItem>().Should().ContainSingle().Which;
                Click(game);
                Click(game.Items.OfType<MenuItem>().Single());
            });

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.StartsWith("Game|", StringComparison.Ordinal) || line.StartsWith("Play|", StringComparison.Ordinal))
            .Should().Equal("Game|Form1", "Play|Form1");
    }

    [AvaloniaFact]
    public void A_childs_shortcut_only_runs_while_that_child_is_active()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            """, designerLines: GameMenu, form1Events: ClickEvents, form2Blocks: HiddenToolsMenu,
            mdiEvents: """
                Private Sub NextChild()
                    Form2.Show
                End Sub
                Private Sub FirstChild()
                    Form1.SetFocus
                End Sub
                """, input: window =>
        {
            PressShortcut(window);
            window.ExecuteSub("NextChild");
            Dispatcher.UIThread.RunJobs();
            PressShortcut(window);
            window.ExecuteSub("FirstChild");
            Dispatcher.UIThread.RunJobs();
            PressShortcut(window);
        });

        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.EndsWith(" Activate", StringComparison.Ordinal)
            || line.StartsWith("Game|", StringComparison.Ordinal) || line.StartsWith("Play|", StringComparison.Ordinal))
            .Should().Equal("MDIForm1 Activate", "Form1 Activate", "Game|Form1", "Play|Form1", "Form2 Activate",
                "Form1 Activate", "Game|Form1", "Play|Form1");
    }

    [AvaloniaTheory]
    [InlineData("Form1.mnuGame.WindowList = True")]
    [InlineData("Debug.Print Form1.mnuGame.WindowList")]
    public void An_active_childs_menu_still_refuses_WindowList(string statement)
    {
        var run = Run($"""
            Form1.Show
            DoEvents
            {statement}
            """, designerLines: GameMenu);

        run.Errors.Should().ContainSingle().Which.Should().BeAssignableTo<NotImplementedException>()
            .Which.Message.Should().Be("Menu.WindowList (MDI child) is not implemented (#5313).");
    }

    [AvaloniaFact]
    public void Child_menus_refuse_on_the_system_menu_bar_path()
    {
        FormNativeMenu.UseSystemMenuBar = true;
        var run = Run("Form1.Show", designerLines: GameMenu);

        run.Errors.Should().ContainSingle().Which.Should().BeAssignableTo<NotImplementedException>()
            .Which.Message.Should().Be("Form.Menu (MDI child, system menu bar) is not implemented (#5313).");
    }

    private static VBMenuBar Bar(VBFormRuntime window) => ((DockPanel)window.Content!).Children.OfType<VBMenuBar>().Single();

    private static void Click(Control control)
    {
        var root = TopLevel.GetTopLevel(control)!;
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), root)!.Value;
        root.MouseDown(point, MouseButton.Left);
        root.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void PressShortcut(VBFormRuntime window)
    {
        window.KeyPress(Key.F6, RawInputModifiers.None, PhysicalKey.F6, null);
        window.KeyRelease(Key.F6, RawInputModifiers.None, PhysicalKey.F6, null);
        Dispatcher.UIThread.RunJobs();
    }
}
