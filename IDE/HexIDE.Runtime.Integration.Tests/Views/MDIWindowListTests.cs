using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using static HexIDE.Runtime.Integration.Tests.Views.MDIChildRuntimeTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6, native and p-code: re2 and rf2 in docs/vb6-fidelity-oracle/an-mdi-form-with-a-menu-and-aligned-pictureboxes.md.
public class MDIWindowListTests
{
    internal const string OwnItems = """
              Begin VB.Menu mnuCascade
                 Caption = "&Cascade"
              End
              Begin VB.Menu mnuTile
                 Caption = "&Tile"
              End
        """;

    private const string WindowClick = """
        Private Sub mnuWindow_Click()
            Debug.Print "Window Click"
        End Sub
        """;

    private const string ShowEightMore = """
        Dim child As Form1
        Dim i As Integer
        For i = 1 To 8
            Set child = New Form1
            child.Caption = "C" & i
            child.Show
        Next
        """;

    internal static string Menus(string ownItems = "") => $"""
           Begin VB.Menu mnuFile
              Caption = "&File"
           End
           Begin VB.Menu mnuWindow
              Caption = "&Window"
              WindowList = -1
        {ownItems}
           End
        """;

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_WindowList_tracks_shown_children_in_the_measured_order(bool hasOwnItems)
    {
        var snapshots = new List<string[]>();
        var run = Run($"""
            MDIForm1.Show
            DoEvents
            Debug.Print "menu 1"
            Form1.Show
            DoEvents
            Debug.Print "menu 2"
            Dim second As Form1
            Set second = New Form1
            second.Caption = "Second"
            second.Show
            DoEvents
            Debug.Print "menu 3"
            Form1.SetFocus
            DoEvents
            Debug.Print "menu 4"
            Form1.Caption = "Renamed"
            DoEvents
            Debug.Print "menu 5"
            {ShowEightMore}
            DoEvents
            Debug.Print "menu 8'"
            Unload second
            DoEvents
            Debug.Print "menu 9'"
            """, mdiBlocks: Menus(hasOwnItems ? OwnItems : ""),
            onOutput: (window, line) =>
            {
                if (line.StartsWith("menu ", StringComparison.Ordinal))
                    snapshots.Add(VisibleItems(window));
            });

        run.Errors.Should().BeEmpty();
        var own = hasOwnItems ? new[] { "_Cascade", "_Tile" } : [];
        var prefix = hasOwnItems ? new[] { "_Cascade", "_Tile", "-" } : [];
        snapshots.Should().HaveCount(7);
        snapshots[0].Should().Equal(own);
        snapshots[1].Should().Equal([.. prefix, "_1 Form1 (checked)"]);
        snapshots[2].Should().Equal([.. prefix, "_1 Form1", "_2 Second (checked)"]);
        snapshots[3].Should().Equal([.. prefix, "_1 Form1 (checked)", "_2 Second"]);
        snapshots[4].Should().Equal([.. prefix, "_1 Renamed (checked)", "_2 Second"]);
        // #7254: step 8' applies the measured ordering rule without the unimplemented child Hide in steps 6 and 7.
        snapshots[5].Should().Equal([.. prefix, "_1 Renamed", "_2 Second", "_3 C1", "_4 C2", "_5 C3", "_6 C4",
            "_7 C5", "_8 C6", "_9 C8 (checked)", "_More Windows..."], "step 8'");
        snapshots[6].Should().Equal([.. prefix, "_1 Renamed", "_2 C1", "_3 C2", "_4 C3", "_5 C4", "_6 C5",
            "_7 C6", "_8 C8 (checked)", "_9 C7"], "step 9'");
    }

    [AvaloniaFact]
    public void Opening_the_WindowList_raises_its_Click_once()
    {
        var run = Run("Form1.Show\r\nDoEvents", mdiBlocks: Menus(OwnItems), mdiEvents: WindowClick, input: window =>
        {
            var menu = WindowMenu(window);
            Click(menu);
            menu.IsSubMenuOpen.Should().BeTrue();
        });

        run.Errors.Should().BeEmpty();
        run.Log.Count(line => line == "Window Click").Should().Be(1);
    }

    [AvaloniaFact]
    public void An_empty_WindowList_raises_Click_without_a_popup()
    {
        var run = Run("MDIForm1.Show\r\nDoEvents", mdiBlocks: Menus(), mdiEvents: WindowClick, input: window =>
        {
            var menu = WindowMenu(window);
            Click(menu);
            menu.IsSubMenuOpen.Should().BeFalse();
        });

        run.Errors.Should().BeEmpty();
        run.Log.Count(line => line == "Window Click").Should().Be(1);
    }

    [AvaloniaFact]
    public void Choosing_the_first_item_activates_its_child()
    {
        // #7254: choosing a listed child is inferred. Read ActiveForm through VB after the pointer click.
        var run = Run("""
            Form1.Show
            DoEvents
            Form2.Show
            DoEvents
            Debug.Print "before menu"
            """, mdiBlocks: Menus(), mdiEvents: WindowClick + "\r\n" + """
            Private Sub ReadActive()
                Debug.Print "Active|" & MDIForm1.ActiveForm.Caption
            End Sub
            """, input: window =>
        {
            var menu = WindowMenu(window);
            Click(menu);
            var first = menu.Items.OfType<MenuItem>().First();
            first.GetVisualDescendants().OfType<AccessText>().Should().ContainSingle().Which.Text.Should().Be("_1 Form1");
            Click(first);
            // Choosing an entry closes the menu, as choosing any menu command does.
            menu.IsSubMenuOpen.Should().BeFalse();
            window.ExecuteSub("ReadActive");
            Dispatcher.UIThread.RunJobs();
        });

        run.Errors.Should().BeEmpty();
        run.Log.SkipWhile(line => line != "before menu").Take(5).Should().Equal(
            "before menu", "Window Click", "Form2 Deactivate", "Form1 Activate", "Active|Form1");
        run.Log.Count(line => line == "Window Click").Should().Be(1);
    }

    // The list's own numbers are letters of the menu too (#8037).
    [AvaloniaFact]
    public void Pressing_an_items_number_activates_its_child()
    {
        var run = Run("""
            Form1.Show
            DoEvents
            Form2.Show
            DoEvents
            Debug.Print "before menu"
            """, mdiBlocks: Menus(), mdiEvents: WindowClick, input: window =>
        {
            var menu = WindowMenu(window);
            Click(menu);
            window.KeyPressQwerty(PhysicalKey.Digit1, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            menu.IsSubMenuOpen.Should().BeFalse();
        });

        run.Errors.Should().BeEmpty();
        run.Log.SkipWhile(line => line != "before menu").Take(4).Should().Equal(
            "before menu", "Window Click", "Form2 Deactivate", "Form1 Activate");
    }

    [AvaloniaFact]
    public void A_child_loaded_hidden_joins_only_when_shown()
    {
        // qi step 9 measures the hidden load in an-mdi-form-and-its-child-at-run-time.md.
        // Its absence from the list follows the measured shown-children rule (#7254).
        var snapshots = new List<string[]>();
        var run = Run("""
            MDIForm1.Show
            Load Form1
            DoEvents
            Debug.Print "menu before Show"
            Form2.Show
            DoEvents
            Form1.Show
            DoEvents
            Debug.Print "menu after Show"
            """, mdiBlocks: "   AutoShowChildren = 0\r\n" + Menus(), onOutput: (window, line) =>
        {
            if (line.StartsWith("menu ", StringComparison.Ordinal))
                snapshots.Add(VisibleItems(window));
        });

        run.Errors.Should().BeEmpty();
        snapshots.Should().HaveCount(2);
        snapshots[0].Should().BeEmpty();
        snapshots[1].Should().Equal("_1 Form2", "_2 Form1 (checked)");
    }

    [AvaloniaFact]
    public void Only_visible_authored_items_call_for_a_separator()
    {
        // #7254 measured visible items. Applying the same rule when they are hidden is inferred.
        var run = Run("""
            Form1.Show
            DoEvents
            """, mdiBlocks: Menus(OwnItems), mdiEvents: """
            Private Sub mnuWindow_Click()
                mnuCascade.Visible = False
                mnuTile.Visible = False
            End Sub
            """, input: window =>
        {
            Click(WindowMenu(window));
            VisibleItems(window).Should().Equal("_1 Form1 (checked)");
        });

        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Choosing_More_Windows_leaves_the_active_child_unchanged()
    {
        // #7254 specifies a no-op until the dialog is measured.
        var run = Run($"""
            Form1.Show
            Form2.Show
            {ShowEightMore}
            DoEvents
            Debug.Print "before menu"
            """, mdiBlocks: Menus(), mdiEvents: WindowClick, input: window =>
        {
            var menu = WindowMenu(window);
            Click(menu);
            var more = menu.Items.OfType<MenuItem>().Last();
            more.Header.Should().Be("&More Windows...");
            var active = window.Context.MdiWorkspace!.ActiveChild;
            active!.Caption.Should().Be("C8");
            var clicks = 0;
            more.Click += (_, _) => clicks++;
            more.Focus().Should().BeTrue();
            var root = TopLevel.GetTopLevel(more)!;
            root.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            root.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
            clicks.Should().Be(1);
            window.Context.MdiWorkspace.ActiveChild.Should().BeSameAs(active);
        });

        run.Errors.Should().BeEmpty();
        run.Log.SkipWhile(line => line != "before menu").Take(2).Should().Equal("before menu", "Window Click");
    }

    private static MenuItem WindowMenu(VBFormRuntime window) =>
        window.GetVisualDescendants().OfType<Menu>().SelectMany(menu => menu.Items.OfType<MenuItem>())
            .Single(item => Equals(item.Header, "&Window"));

    internal static string[] VisibleItems(VBFormRuntime window) =>
        WindowMenu(window).Items.OfType<Control>().Where(control => control.IsVisible).Select(control =>
        {
            if (control is Separator)
                return "-";
            var item = (MenuItem)control;
            var text = item.HeaderTemplate!.Build(item.Header).Should().BeAssignableTo<AccessText>().Which;
            return text.Text + (item.IsChecked ? " (checked)" : "");
        }).ToArray();

    private static void Click(Control control)
    {
        var root = TopLevel.GetTopLevel(control)!;
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), root)!.Value;
        root.MouseDown(point, MouseButton.Left);
        root.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
