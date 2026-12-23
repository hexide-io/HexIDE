using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.Automation;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Keymaps;
using HexIDE.Localization;
using HexIDE.Looks;
using HexIDE.Themes;

namespace HexIDE.Integration.Tests.Looks;

/// <summary>
/// The retro look (#7491) changes no path, name or type an automation caller sees, so a path saved under one look still finds its
/// control under the other.
/// </summary>
public class LookPathTests
{
    private static IEnumerable<UiNode> Nodes(UiNode node) => node.Children.SelectMany(Nodes).Prepend(node);

    // Every node of a window that holds what make returns, with the look or without it.
    private static List<string> Paths(Func<Control> make, bool look, Action<Window>? then = null)
    {
        var window = new Window { Width = 1300, Height = 900 };
        if (look)
            LookScope.Apply(window, RetroLookTests.Look());
        window.Content = make();
        window.Show();
        try
        {
            Settle(window);
            then?.Invoke(window);
            Settle(window);
            return Nodes(UiAutomationDriver.Dump(window, "Window", 60, false))
                .Select(node => $"{node.Path} | {node.Name} | {node.ControlType}").ToList();
        }
        finally
        {
            ((Control)window.Content).DataContext = null;
            window.Close();
        }
    }

    private static void Settle(Window window)
    {
        for (var i = 0; i < 5; i++)
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public async Task The_main_windows_are_the_same()
    {
        await using var core = new RealComposition();
        await using var looked = new RealComposition();

        var expected = Paths(() => new MainView { DataContext = core.Composition.Root }, look: false);

        expected.Should().HaveCountGreaterThan(100);
        Paths(() => new MainView { DataContext = looked.Composition.Root }, look: true).Should().Equal(expected);
    }

    // Each page in turn, since the dialog holds only the one it shows. The Add-Ins page keeps the core look in both.
    [AvaloniaFact]
    public void Every_page_of_Options_is_the_same()
    {
        List<string> Pages(bool look)
        {
            var options = Options();
            var leaves = options.RootNodes.SelectMany(Leaves).ToList();
            leaves.Should().HaveCountGreaterThan(5);
            return leaves.SelectMany(leaf => Paths(() => new OptionsView { DataContext = options }, look, _ => options.SelectedNode = leaf)
                .Select(path => $"{leaf.Key}: {path}")).ToList();
        }

        var expected = Pages(look: false);

        expected.Should().HaveCountGreaterThan(200);
        Pages(look: true).Should().Equal(expected);
    }

    private static IEnumerable<OptionsNodeViewModel> Leaves(OptionsNodeViewModel node)
        => node.Children.SelectMany(Leaves).Concat(node.Page is null ? [] : [node]);

    private static OptionsViewModel Options()
    {
        var settings = Substitute.For<ISettingsService>();
        settings.ActiveTheme.Returns("Classic");
        settings.ActiveKeymap.Returns("Default");
        settings.ActiveLanguage.Returns("en");
        settings.TabWidth.Returns(4);
        settings.GridWidth.Returns(8);
        settings.GridHeight.Returns(8);
        var themes = Substitute.For<IThemeService>();
        themes.ActiveTheme.Returns("Classic");
        themes.AvailableThemes.Returns(["Classic", "Dark"]);
        var keymaps = Substitute.For<IKeymapService>();
        keymaps.ActiveKeymap.Returns("Default");
        keymaps.AvailableKeymaps.Returns(["Default"]);
        var languages = Substitute.For<ILanguageSwitchService>();
        languages.ActiveLanguage.Returns("en");
        languages.AvailableLanguages.Returns([new LanguageInfo("en", "English", "ltr")]);
        languages.RegionsFor(Arg.Any<string>()).Returns([]);
        return new OptionsViewModel(settings, themes, keymaps, languages, Substitute.For<IAddinRegistry>(), new AddinOptionsService(),
            Substitute.For<IDeveloperModeService>(), new LocalizationService(), Substitute.For<IEventBus>());
    }

    // Every type a look may theme, filled, so the parts a template adds or drops show whatever the shell happens to hold.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_control_a_look_may_theme_is_the_same(bool other)
    {
        Control Make()
        {
            var panel = new StackPanel();
            foreach (var type in LookRules.ThemeTypes.Where(type => type.GetConstructor([]) is not null).OrderBy(type => type.Name))
            {
                var control = (Control)Activator.CreateInstance(type)!;
                control.Name = "The" + type.Name;
                switch (control)
                {
                    case TabControl tabs:
                        tabs.Items.Add(new TabItem { Header = "One", Content = new TextBox { Text = "x" } });
                        tabs.Items.Add(new TabItem { Header = "Two" });
                        break;
                    case ComboBox combo:
                        combo.Items.Add("a");
                        combo.Items.Add("b");
                        combo.SelectedIndex = 0;
                        combo.IsEditable = other;
                        break;
                    case ListBox list:
                        list.Height = 40;
                        for (var i = 0; i < 30; i++) list.Items.Add("row " + i);
                        break;
                    case Menu menu:
                        menu.Items.Add(new MenuItem { Header = "File", Items = { new MenuItem { Header = "Open" } } });
                        break;
                    case TreeView tree:
                        tree.Items.Add(new TreeViewItem { Header = "root", IsExpanded = true, Items = { new TreeViewItem { Header = "leaf" } } });
                        break;
                    case TextBox text:
                        text.Text = "text";
                        text.AcceptsReturn = other;
                        break;
                    case ScrollViewer scroll:
                        scroll.Height = 40;
                        scroll.Content = new Border { Height = 400, Width = 4000 };
                        scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                        break;
                    case HeaderedContentControl headered:
                        headered.Header = "Header";
                        headered.Content = new Button { Content = "inside" };
                        break;
                    case ContentControl { Content: null } holder:
                        holder.Content = "content";
                        break;
                }
                if (control is Expander expander)
                    expander.IsExpanded = other;
                panel.Children.Add(control);
            }
            return new ScrollViewer { Content = panel };
        }

        var expected = Paths(Make, look: false);

        expected.Should().HaveCountGreaterThan(100);
        Paths(Make, look: true).Should().Equal(expected);
    }

    [AvaloniaFact]
    public void An_open_menu_and_an_open_drop_down_are_the_same()
    {
        Control Make() => new StackPanel
        {
            Children =
            {
                new Menu { Items = { new MenuItem { Header = "_File", Items = { new MenuItem { Header = "_Open" }, new Separator(),
                    new MenuItem { Header = "_Recent", Items = { new MenuItem { Header = "One" } } } } } } },
                new ComboBox { Items = { "a", "b" }, SelectedIndex = 0 },
            },
        };
        void Open(Window window)
        {
            var panel = (StackPanel)window.Content!;
            var file = (MenuItem)((Menu)panel.Children[0]).Items[0]!;
            file.IsSubMenuOpen = true;
            Settle(window);
            ((MenuItem)file.Items[2]!).IsSubMenuOpen = true;
            ((ComboBox)panel.Children[1]).IsDropDownOpen = true;
        }

        var expected = Paths(Make, look: false, Open);

        expected.Should().Contain(path => path.Contains("One"), "the submenu is open");
        Paths(Make, look: true, Open).Should().Equal(expected);
    }
}
