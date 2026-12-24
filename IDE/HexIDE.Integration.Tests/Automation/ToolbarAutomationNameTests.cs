using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Labs.Input;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Classic.Avalonia.Theme;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// Guards hexide-io/HexIDE#526 for the toolbars: every toolbar button has an automation name a caller can use.
/// </summary>
/// <remarks>
/// <para>
/// A toolbar button shows only an icon, so without a name of its own its automation peer falls back to the
/// icon's type: every one was <c>Avalonia.Controls.Shapes.Path</c>. The fix names each button after its
/// tooltip, which makes a button with no tooltip the way this regresses, and nineteen of them had none.
/// Only a live dump would notice the next one; this renders the real <see cref="MainView"/> instead.
/// </para>
/// <para>
/// The list families #526 also named (designer controls, project templates, property rows) need their view
/// models to render, which this setup does not provide. They are left to the broader guard proposed in
/// hexide-io/HexIDE#542.
/// </para>
/// </remarks>
public class ToolbarAutomationNameTests
{
    /// <summary>A dotted identifier: what a peer reports when it has fallen back to the content's type.</summary>
    private static readonly Regex TypeName = new(@"^[A-Za-z_][\w]*(\.[A-Za-z_][\w`]*)+$");

    private static readonly string[] Toolbars = ["StandardToolbar", "EditToolbar", "DebugToolbar", "FormEditorToolbar"];

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !(Directory.Exists(Path.Combine(dir.FullName, "IDE"))
                                && Directory.Exists(Path.Combine(dir.FullName, "LspServer"))))
            dir = dir.Parent;
        return dir!.FullName;
    }

    /// <summary>
    /// The main view with the resources its markup names: the icon geometries and IDE colours it takes from
    /// <c>App.axaml</c>, and the English strings its tooltips resolve, which the IDE loads from the same pack.
    /// </summary>
    internal static Window ShowMainView(Window? window = null)
    {
        window ??= new Window { Width = 1600, Height = 900 };
        foreach (var source in new[] { "Themes/IconGeometry.axaml", "Themes/Classic.axaml" })
            window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://HexIDE/"))
            {
                Source = new Uri("avares://HexIDE/" + source),
            });

        var pack = Path.Combine(RepoRoot(), "IDE", "HexIDE", "Localization", "Packs", "en.json");
        using var json = JsonDocument.Parse(File.ReadAllText(pack));
        foreach (var entry in json.RootElement.GetProperty("strings").EnumerateObject())
            window.Resources[entry.Name] = entry.Value.GetString();

        window.Content = new MainView();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    /// <summary>
    /// #8293: Cut, Copy, Paste, Undo and Redo act on whatever has the focus, so a button that took it on being clicked had
    /// nothing left to act on.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("Standard.Cut", false)]
    [InlineData("Standard.Cut", true)]
    [InlineData("Edit.Indent", false)]
    [InlineData("Edit.Indent", true)]
    public void Clicking_a_toolbar_button_acts_on_what_has_the_focus_and_leaves_it_there(string id, bool afterADesignerRun)
    {
        var window = ShowMainView();
        try
        {
            var view = (MainView)window.Content!;
            foreach (var toolbar in view.GetVisualDescendants().OfType<HexIDE.Chrome.Bevel>().Where(d => d.Classes.Contains("toolbar")))
                toolbar.IsVisible = true;
            window.Content = null;
            var editor = new TextBox();
            window.Content = new DockPanel { Children = { editor, view } };
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            var button = view.GetVisualDescendants().OfType<Button>()
                .Single(b => Avalonia.Automation.AutomationProperties.GetAutomationId(b) == id);
            var ran = 0;
            CommandManager.SetCommandBindings(editor, new List<CommandBinding>
            {
                new(button.Command!, (_, _) => ran++, (_, e) => e.CanExecute = true),
            });
            if (afterADesignerRun)
            {
                // What FocusBeforeDesignerSuspension does as a program starts, while the designer has the focus.
                view.HoldFocus();
                window.FocusManager!.GetFocusedElement().Should().BeSameAs(view);
            }
            editor.Focus().Should().BeTrue();
            Dispatcher.UIThread.RunJobs();
            button.IsEffectivelyEnabled.Should().BeTrue("the editor can run its command");

            var centre = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
            window.MouseDown(centre, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.MouseUp(centre, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            ran.Should().Be(1);
            window.FocusManager!.GetFocusedElement().Should().BeSameAs(editor);
        }
        finally { window.Close(); }
    }

    /// <summary>
    /// The view holds the focus while a program runs, so that the IDE's shortcuts and menus have something to act through.
    /// The program's own window takes the keyboard straight away, and a menu borrows it. Neither may end the hold: Open,
    /// Save and Exit went grey for the rest of the run when the first did (#8293).
    /// </summary>
    [AvaloniaTheory]
    [InlineData("the program's window")]
    [InlineData("a menu")]
    public void The_view_goes_on_holding_the_focus_through(string what)
    {
        var window = ShowMainView();
        Window? program = null;
        try
        {
            // The IDE fills its menu bar from a view model, which this setup lacks, so the menu here is one of its own.
            var view = (MainView)window.Content!;
            window.Content = null;
            var item = new MenuItem { Header = "File" };
            window.Content = new DockPanel { Children = { new Menu { Items = { item } }, view } };
            window.UpdateLayout();
            window.Activate();
            view.HoldFocus();
            window.FocusManager!.GetFocusedElement().Should().BeSameAs(view);

            if (what == "a menu")
            {
                item.Focus().Should().BeTrue();
                Dispatcher.UIThread.RunJobs();
                view.Focus().Should().BeTrue("the menu gives the focus back as it closes");
            }
            else
            {
                var box = new TextBox();
                program = new Window { Content = box };
                program.Show();
                program.Activate();
                box.Focus().Should().BeTrue();
                Dispatcher.UIThread.RunJobs();
                window.Activate();
            }
            Dispatcher.UIThread.RunJobs();

            window.FocusManager!.GetFocusedElement().Should().BeSameAs(view);
        }
        finally
        {
            program?.Close();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void No_toolbar_button_takes_the_focus()
    {
        var window = ShowMainView();
        try
        {
            var buttons = window.GetVisualDescendants().OfType<HexIDE.Chrome.Bevel>().Where(d => d.Classes.Contains("toolbar"))
                .SelectMany(d => d.GetVisualDescendants().OfType<Button>()).ToList();
            buttons.Count.Should().BeGreaterThan(50, "four toolbars hold over fifty buttons, so fewer means the walk missed some");
            buttons.Where(b => b.Focusable).Select(Avalonia.Automation.AutomationProperties.GetAutomationId).Should().BeEmpty();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Every_toolbar_button_is_named_for_what_it_does()
    {
        var window = ShowMainView();
        try
        {
            var decorators = window.GetVisualDescendants().OfType<HexIDE.Chrome.Bevel>()
                .Where(d => Toolbars.Contains(Avalonia.Automation.AutomationProperties.GetAutomationId(d)))
                .ToList();
            decorators.Select(d => Avalonia.Automation.AutomationProperties.GetAutomationId(d))
                .Should().BeEquivalentTo(Toolbars, "the guard has to reach every toolbar to guard it");

            var bad = new List<string>();
            var count = 0;
            foreach (var decorator in decorators)
            foreach (var button in decorator.GetVisualDescendants().OfType<Button>())
            {
                count++;
                var name = ControlAutomationPeer.CreatePeerForElement(button).GetName();
                var id = Avalonia.Automation.AutomationProperties.GetAutomationId(button);
                if (string.IsNullOrWhiteSpace(name) || TypeName.IsMatch(name))
                    bad.Add($"{id}: '{name}'");
            }

            count.Should().BeGreaterThan(50, "four toolbars hold over fifty buttons, so fewer means the walk missed some");
            string.Join(Environment.NewLine, bad).Should().BeEmpty(
                "a toolbar button without a tooltip is named after its icon's type, which no caller can use");
        }
        finally
        {
            window.Close();
        }
    }
}
