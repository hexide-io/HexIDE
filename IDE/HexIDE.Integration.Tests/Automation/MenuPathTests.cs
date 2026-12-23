using Avalonia.Controls;
using System.Windows.Input;
using Avalonia.Headless.XUnit;
using HexIDE.Automation;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// Guards the resolver behind <c>invoke_menu_item</c> (hexide-io/HexIDE#501).
///
/// <c>Project/Add Module</c> answered "not found" while the item was plainly there. The recorded cause was
/// that a closed menu has not realised its children, which is true of the <em>visual</em> tree and not of
/// the logical <c>Items</c> the resolver walks. The real cause was the header: <c>Add _Module</c> carries its
/// access key mid-word, and only a <em>leading</em> underscore was stripped. So every header with a
/// non-initial access key was unreachable — <c>F_ormat</c> among the top-level menus.
/// </summary>
public class MenuPathTests
{
    [Theory]
    [InlineData("_Project", "Project")]
    [InlineData("Add _Module", "Add Module")]
    [InlineData("F_ormat", "Format")]
    [InlineData("Remove", "Remove")]
    [InlineData("Snake__case", "Snake_case")]
    [InlineData("Trailing_", "Trailing_")]
    [InlineData("_First_Second", "First_Second")]
    [InlineData("__x_y", "_xy")]
    [InlineData("", "")]
    public void StripAccessKey_matches_what_Avalonia_displays(string header, string expected)
    {
        MenuPath.StripAccessKey(header).Should().Be(expected);
    }

    private static Menu BuildMenu() => new()
    {
        Items =
        {
            new MenuItem
            {
                Header = "_Project",
                Items =
                {
                    new MenuItem { Header = "Add _Form" },
                    new MenuItem { Header = "Add _Module" },
                },
            },
            new MenuItem
            {
                Header = "F_ormat",
                Items = { new MenuItem { Header = "_Align", Items = { new MenuItem { Header = "_Lefts" } } } },
            },
        },
    };

    // An ellipsis says the item opens a dialog; it is not part of the command's name (#564).
    private static Menu ToolsMenu() => new()
    {
        Items =
        {
            new MenuItem
            {
                Header = "_Tools",
                Items =
                {
                    new MenuItem { Header = "_Options..." },
                    new MenuItem { Header = "Protocol _Inspector…" },
                    new MenuItem { Header = "_Save" },
                    new MenuItem { Header = "Save _As..." },
                    new MenuItem { Header = "S_ave..." },
                },
            },
        },
    };

    [AvaloniaTheory]
    [InlineData("Tools/Options", "_Options...")]
    [InlineData("Tools/Options...", "_Options...")]
    [InlineData("Tools/Protocol Inspector", "Protocol _Inspector…")]
    [InlineData("Tools/Protocol Inspector...", "Protocol _Inspector…")]
    [InlineData("Tools/Save As", "Save _As...")]
    public void A_trailing_ellipsis_may_be_left_off_or_spelled_either_way(string path, string header)
    {
        var result = MenuPath.Resolve(ToolsMenu().Items, path);

        result.Error.Should().BeNull();
        result.Item!.Header.Should().Be(header);
    }

    [AvaloniaFact]
    public void An_exact_header_wins_over_one_that_differs_only_by_an_ellipsis()
    {
        MenuPath.Resolve(ToolsMenu().Items, "Tools/Save").Item!.Header.Should().Be("_Save");
        MenuPath.Resolve(ToolsMenu().Items, "Tools/Save...").Item!.Header.Should().Be("S_ave...");
    }

    [AvaloniaFact]
    public void Resolves_an_item_whose_access_key_is_not_its_first_letter()
    {
        var result = MenuPath.Resolve(BuildMenu().Items, "Project/Add Module");

        result.Error.Should().BeNull();
        result.Item!.Header.Should().Be("Add _Module");
    }

    [AvaloniaFact]
    public void Resolves_a_nested_path_under_a_top_level_menu_with_a_mid_word_access_key()
    {
        var result = MenuPath.Resolve(BuildMenu().Items, "Format/Align/Lefts");

        result.Error.Should().BeNull();
        result.Item!.Header.Should().Be("_Lefts");
    }

    [AvaloniaFact]
    public void Accepts_the_header_spelled_with_its_access_key()
    {
        var result = MenuPath.Resolve(BuildMenu().Items, "_Project/Add _Module");

        result.Item!.Header.Should().Be("Add _Module");
    }

    [AvaloniaFact]
    public void A_miss_names_the_menu_it_looked_in_and_what_that_menu_holds()
    {
        var result = MenuPath.Resolve(BuildMenu().Items, "Project/Add Widget");

        result.Item.Should().BeNull();
        result.Error.Should().Be("No item 'Add Widget' in menu 'Project'. It holds: Add Form, Add Module");
    }

    [AvaloniaFact]
    public void A_miss_at_the_top_level_names_the_menu_bar()
    {
        var result = MenuPath.Resolve(BuildMenu().Items, "Tools/Options");

        result.Error.Should().Be("No item 'Tools' in the menu bar. It holds: Project, Format");
    }

    [AvaloniaFact]
    public void An_empty_path_is_refused()
    {
        MenuPath.Resolve(BuildMenu().Items, "/").Error.Should().Be("Path is empty");
    }

    // #544: a caller types what the menu displays, and a displayed underscore is literal.
    [AvaloniaFact]
    public void Reaches_an_item_whose_displayed_text_contains_an_underscore()
    {
        // "_Remove {0}" formatted with a project called My_App: the menu shows "Remove My_App".
        var menu = new Menu { Items = { new MenuItem { Header = "_File", Items = { new MenuItem { Header = "_Remove My_App" } } } } };

        var result = MenuPath.Resolve(menu.Items, "File/Remove My_App");

        result.Error.Should().BeNull();
        result.Item!.Header.Should().Be("_Remove My_App");
    }

    public sealed record RecentEntry(string Header, ICommand Command);

    private sealed class Recorder : ICommand
    {
        public int Runs { get; private set; }
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => Runs++;
    }

    // #7638: a trailing path separator still reaches the IDE's Options dialog beside an add-in's Options/ entry.
    [AvaloniaFact]
    public void A_trailing_slash_still_reaches_Options_beside_an_add_in_command()
    {
        var menu = ToolsMenu();
        var tools = (MenuItem)menu.Items[0]!;
        var options = new Recorder();
        ((MenuItem)tools.Items[0]!).Command = options;
        var addin = new Recorder();
        tools.Items.Add(new MenuItem { Header = "Options/", Command = addin });

        var result = MenuPath.Resolve(menu.Items, "Tools/Options/");

        result.Error.Should().BeNull();
        result.Command!.Execute(result.CommandParameter);
        options.Runs.Should().Be(1);
        addin.Runs.Should().Be(0);
    }

    [AvaloniaFact]
    public void A_slash_in_an_add_in_command_is_not_a_literal_path_remainder()
    {
        var menu = ToolsMenu();
        var tools = (MenuItem)menu.Items[0]!;
        tools.Items.Add(new MenuItem { Header = "Options/extra", Command = new Recorder() });

        var result = MenuPath.Resolve(menu.Items, "Tools/Options/extra");

        result.Error.Should().Be("No item 'extra' in menu 'Options...'. It has no items.");
        result.Command.Should().BeNull();
    }

    // #544: an ItemsSource-backed submenu holds view models until it opens, and used to answer "no items".
    [AvaloniaFact]
    public void Reaches_an_entry_of_a_submenu_bound_to_ItemsSource_before_it_opens()
    {
        var open = new Recorder();
        var menu = new Menu
        {
            Items =
            {
                new MenuItem
                {
                    Header = "_File",
                    Items =
                    {
                        new MenuItem
                        {
                            Header = "Recent _Projects",
                            ItemsSource = new[] { new RecentEntry("_1 C:\\my_dir\\P.vbp", open) },
                        },
                    },
                },
            },
        };

        var result = MenuPath.Resolve(menu.Items, "File/Recent Projects/1 C:\\my_dir\\P.vbp");

        result.Error.Should().BeNull();
        result.Command.Should().BeSameAs(open, "the entry's own command is what the menu would run");
    }

    // #544: a hidden item is not in the menu the user sees.
    [AvaloniaFact]
    public void A_hidden_item_is_neither_listed_nor_resolved()
    {
        var menu = new Menu
        {
            Items =
            {
                new MenuItem { Header = "_Help" },
                new MenuItem { Header = "Go to github repo", IsVisible = false },
            },
        };

        MenuPath.Resolve(menu.Items, "Tolls").Error.Should().Be("No item 'Tolls' in the menu bar. It holds: Help");
        var hidden = MenuPath.Resolve(menu.Items, "Go to github repo");
        hidden.Command.Should().BeNull();
        hidden.Error.Should().Be("'Go to github repo' is in the menu bar but hidden in this IDE, so it was not invoked.");
    }

    // #2140 gives a saved layout a TextBlock header, so an underscore in its name is not an access key, and names the item
    // for automation. Read by its ToString, the header was its type's name: the item couldn't be reached, and a miss
    // listed "Avalonia.Controls.TextBlock" (#2321).
    [AvaloniaFact]
    public void An_item_whose_header_is_a_control_is_reached_and_listed_by_what_it_shows()
    {
        var named = new MenuItem { Header = new TextBlock { Text = "My_Layout" } };
        Avalonia.Automation.AutomationProperties.SetName(named, "My_Layout");
        var unnamed = new MenuItem { Header = new TextBlock { Text = "Beta" } };
        var command = new Recorder();
        named.Items.Add(new MenuItem { Header = "_Switch", Command = command });
        var bar = new[] { new MenuItem { Header = "_Window", Items = { new MenuItem { Header = "Panel Layouts", Items = { named, unnamed } } } } };

        MenuPath.Resolve(bar, "Window/Panel Layouts/My_Layout/Switch").Command.Should().BeSameAs(command);
        MenuPath.Resolve(bar, "Window/Panel Layouts/Beta").Item.Should().BeSameAs(unnamed);
        MenuPath.Resolve(bar, "Window/Panel Layouts/Gamma").Error
            .Should().Be("No item 'Gamma' in menu 'Panel Layouts'. It holds: My_Layout, Beta");
    }

    // Window → Panel Layouts holds a placeholder until SubmenuOpened fills it. In a session where nothing had opened it, the
    // path read the placeholder and found "no items" (#2321). Opening it raises the event, so the path does too.
    [AvaloniaFact]
    public void A_submenu_filled_when_it_opens_is_filled_before_it_is_read()
    {
        var command = new Recorder();
        var layouts = new MenuItem { Header = "Panel Layouts", Items = { new MenuItem { Header = "(none)", IsEnabled = false } } };
        var opened = 0;
        layouts.SubmenuOpened += (_, _) =>
        {
            opened++;
            layouts.Items.Clear();
            layouts.Items.Add(new MenuItem { Header = "Full Editor", Command = command });
        };
        var bar = new[] { new MenuItem { Header = "_Window", Items = { layouts } } };

        var found = MenuPath.Resolve(bar, "Window/Panel Layouts/Full Editor");

        found.Error.Should().BeNull();
        found.Command.Should().BeSameAs(command);
        opened.Should().Be(1);
    }
}
