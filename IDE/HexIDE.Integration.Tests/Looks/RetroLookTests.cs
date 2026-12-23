using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Classic.CommonControls;
using HexIDE.Addins;
using HexIDE.Automation;
using HexIDE.Basic.Look;
using HexIDE.Chrome;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Integration.Tests.Controls;
using HexIDE.Looks;
using HexIDE.Themes;
using HexIDE.Utils;
using Path = Avalonia.Controls.Shapes.Path;

namespace HexIDE.Integration.Tests.Looks;

/// <summary>
/// The retro look (#7491): every control it themes, drawn in a window that has it and read back pixel by pixel. An edge is right
/// when it has its colour, takes whole device pixels, and isn't covered by what's inside it.
/// </summary>
public class RetroLookTests : WindowTestFixture
{
    // Colours no two of which blend into a third, in place of the colour theme's, so one pixel says what drew it.
    private static readonly Color Highlight = Color.Parse("#FF0000"), Light = Color.Parse("#00FF00"), Shadow = Color.Parse("#0000FF"),
        DarkShadow = Color.Parse("#FFFF00"), Frame = Color.Parse("#00FFFF"), Face = Color.Parse("#808080"), Field = Color.Parse("#F0F0F0"),
        FieldText = Color.Parse("#400040"), Selection = Color.Parse("#800000"), Tip = Color.Parse("#008000"), TipText = Color.Parse("#000080");

    private static readonly (object Key, Color Colour)[] Colours =
    [
        (SystemColors.ControlLightLightBrushKey, Highlight), (SystemColors.ControlLightBrushKey, Light),
        (SystemColors.ControlDarkBrushKey, Shadow), (SystemColors.ControlDarkDarkBrushKey, DarkShadow),
        (SystemColors.ControlTextBrushKey, Frame), (SystemColors.ControlBrushKey, Face), (SystemColors.MenuBrushKey, Face),
        (SystemColors.WindowBrushKey, Field), (SystemColors.WindowTextBrushKey, FieldText), (SystemColors.HighlightBrushKey, Selection),
        (SystemColors.InfoBrushKey, Tip), (SystemColors.InfoTextBrushKey, TipText),
    ];

    /// <summary>The colours met from outside in, on the left and on the right. An inner edge is what's left of two units.</summary>
    private sealed record Edges((Color Colour, bool Inner)[] Left, (Color Colour, bool Inner)[] Right);

    private static readonly Edges
        Raised = new([(Highlight, false), (Light, true)], [(DarkShadow, false), (Shadow, true)]),
        Default = new([(Frame, false), (Highlight, false), (Light, true)], [(Frame, false), (DarkShadow, false), (Shadow, true)]),
        Held = new([(DarkShadow, false), (Shadow, true)], [(Highlight, false), (Light, true)]),
        Popup = new([(Light, false), (Highlight, true)], [(DarkShadow, false), (Shadow, true)]),
        Sunken = new([(Shadow, false), (DarkShadow, true)], [(Highlight, false), (Light, true)]),
        Etched = new([(Shadow, false), (Highlight, false)], [(Highlight, false), (Shadow, false)]),
        ThinRaised = new([(Highlight, false)], [(Shadow, false)]),
        ThinSunken = new([(Shadow, false)], [(Highlight, false)]),
        Tab = new([(Highlight, false), (Light, false)], [(DarkShadow, false), (Shadow, false)]),
        Groove = new([(Shadow, false), (Highlight, false)], []);

    private sealed record EdgeCase(Type Theme, Func<Control> Make, Func<Control, Control> Part, Edges Edges);

    private sealed record FillCase(Type Theme, Func<Control> Make, Func<Control, Control> Part, Color Colour);

    private static T Find<T>(Control root, string? name = null) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(part => name is null || part.Name == name);

    private static Bevel Named(Control root, string name) => Find<Bevel>(root, name);

    private static ScrollBar Bar(Orientation orientation) => new()
    {
        Orientation = orientation, Maximum = 100, ViewportSize = 30, Value = 40, Visibility = ScrollBarVisibility.Visible,
        Width = orientation == Orientation.Vertical ? 17 : 90, Height = orientation == Orientation.Vertical ? 90 : 17,
    };

    private static readonly string[] Rows = ["One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight"];

    private static readonly IReadOnlyDictionary<string, EdgeCase> EdgeCases = new Dictionary<string, EdgeCase>
    {
        ["button"] = new(typeof(Button), () => new Button { Width = 75, Content = "Apply" }, root => Named(root, "bevel"), Raised),
        ["default button"] = new(typeof(Button), () => new Button { Width = 75, Content = "OK", IsDefault = true }, root => Named(root, "bevel"), Default),
        ["repeat button"] = new(typeof(RepeatButton), () => new RepeatButton { Width = 40, Content = "+" }, root => Named(root, "bevel"), Raised),
        ["toggle, off"] = new(typeof(ToggleButton), () => new ToggleButton { Width = 40, Content = "B" }, root => Named(root, "bevel"), Raised),
        ["toggle, on"] = new(typeof(ToggleButton), () => new ToggleButton { Width = 40, Content = "B", IsChecked = true }, root => Named(root, "bevel"), Held),
        ["check box"] = new(typeof(CheckBox), () => new CheckBox { Content = "Trust", IsChecked = true }, root => Named(root, "box"), Sunken),
        ["text box"] = new(typeof(TextBox), () => new TextBox { Width = 80, Text = "Project1" }, root => Named(root, "bevel"), Sunken),
        ["combo box"] = new(typeof(ComboBox), () => new ComboBox { Width = 90, ItemsSource = Rows, SelectedIndex = 0 }, root => Named(root, "bevel"), Sunken),
        ["combo box's button"] = new(typeof(ComboBox), () => new ComboBox { Width = 90, ItemsSource = Rows, SelectedIndex = 0 }, root => Named(root, "button"), Popup),
        ["spinner"] = new(typeof(ButtonSpinner), () => new ButtonSpinner { Width = 80, Content = "4" }, root => Named(root, "bevel"), Sunken),
        ["spinner's button"] = new(typeof(ButtonSpinner), () => new ButtonSpinner { Width = 80, Height = 30, Content = "4" }, root => Named(root, "button"), Popup),
        ["number box"] = new(typeof(NumericUpDown), () => new NumericUpDown { Width = 90, Value = 4 }, root => Named(root, "bevel"), Sunken),
        ["list"] = new(typeof(ListBox), () => new ListBox { Width = 90, Height = 60, ItemsSource = Rows }, root => Named(root, "bevel"), Sunken),
        ["tree"] = new(typeof(TreeView), () => new TreeView { Width = 90, Height = 60, ItemsSource = Rows }, root => Named(root, "bevel"), Sunken),
        ["tab page"] = new(typeof(TabControl), Tabs, root => Named(root, "page"), Raised),
        ["selected tab"] = new(typeof(TabItem), Tabs, root => Named(root, "tab"), Tab),
        ["scroll bar's button, across"] = new(typeof(ScrollBar), () => Bar(Orientation.Horizontal), root => Named(root, "button"), Popup),
        ["scroll bar's button, down"] = new(typeof(ScrollBar), () => Bar(Orientation.Vertical), root => Named(root, "button"), Popup),
        ["scroll bar's thumb, across"] = new(typeof(ScrollBar), () => Bar(Orientation.Horizontal), root => Find<Bevel>(Find<Thumb>(root, "thumb")), Popup),
        ["scroll bar's thumb, down"] = new(typeof(ScrollBar), () => Bar(Orientation.Vertical), root => Find<Bevel>(Find<Thumb>(root, "thumb")), Popup),
        ["group box"] = new(typeof(HeaderedContentControl), () => new HeaderedContentControl { Width = 100, Height = 50, Header = "Scope" }, root => Named(root, "groove"), Etched),
        ["progress bar"] = new(typeof(ProgressBar), () => new ProgressBar { Width = 100, Height = 16, Value = 100 }, root => Find<Bevel>(root), ThinSunken),
        ["toolbar's separator"] = new(typeof(Separator), () => new Separator { Height = 20 }, root => Find<Bevel>(root), Groove),
        ["menu bar's item, chosen"] = new(typeof(Menu), () => new Menu { Items = { new MenuItem { Header = "File", IsSelected = true } } }, root => Named(root, "bar"), ThinRaised),
        ["shortcut menu"] = new(typeof(ContextMenu), () => new ContextMenu { ItemsSource = Rows }, root => Find<Bevel>(root), Popup),
        ["menu flyout"] = new(typeof(MenuFlyoutPresenter), () => new MenuFlyoutPresenter { ItemsSource = Rows }, root => Named(root, "LayoutRoot"), Popup),
        ["flyout"] = new(typeof(FlyoutPresenter), () => new FlyoutPresenter { Content = "Text" }, root => Named(root, "LayoutRoot"), Popup),
    };

    private static readonly IReadOnlyDictionary<string, FillCase> FillCases = new Dictionary<string, FillCase>
    {
        ["selected list row"] = new(typeof(ListBoxItem), () => new ListBox { Width = 90, Height = 60, ItemsSource = Rows, SelectedIndex = 1 },
            root => root.GetVisualDescendants().OfType<ListBoxItem>().Single(item => item.IsSelected), Selection),
        ["selected drop-down row"] = new(typeof(ComboBoxItem), () => new ComboBoxItem { Width = 90, Height = 20, IsSelected = true }, root => root, Selection),
        ["selected tree row"] = new(typeof(TreeViewItem), () => new TreeView { Width = 90, Height = 60, Items = { new TreeViewItem { IsSelected = true, MinHeight = 18 } } },
            root => Find<Border>(root, "SelectionBorder"), Selection),
        ["chosen menu item"] = new(typeof(MenuItem), () => new MenuFlyoutPresenter { Items = { new MenuItem { Header = "", MinHeight = 20, MinWidth = 60, IsSelected = true } } },
            root => Find<Border>(root, "row"), Selection),
        ["option button, on"] = new(typeof(RadioButton), () => new RadioButton { IsChecked = true }, root => Find<Ellipse>(root, "checkMark"), FieldText),
        ["option button, off"] = new(typeof(RadioButton), () => new RadioButton(), root => Find<Ellipse>(root, "well"), Field),
        ["tool tip"] = new(typeof(ToolTip), () => new ToolTip { Width = 60, Height = 20 }, root => root, Tip),
        ["splitter"] = new(typeof(GridSplitter), () => new GridSplitter { Width = 6, Height = 30 }, root => root, Face),
    };

    // Wide enough for both tabs in one row in any system's font: on Linux they took two, which left no room for the page's edges.
    private static TabControl Tabs() => new()
    {
        Width = 200, Height = 90, ItemsSource = new[] { new TabItem { Header = "General", Content = "Page" }, new TabItem { Header = "Make" } },
    };

    private static IReadOnlyDictionary<Type, ControlTheme> Themes(IResourceDictionary dictionary)
    {
        var themes = new Dictionary<Type, ControlTheme>();
        foreach (var merged in dictionary.MergedDictionaries)
        foreach (var (type, theme) in Themes(merged is ResourceInclude include ? include.Loaded : (IResourceDictionary)merged))
            themes[type] = theme;
        foreach (var key in dictionary.Keys.ToList())
            if (key is Type type && dictionary[key] is ControlTheme theme)
                themes[type] = theme;
        return themes;
    }

    /// <summary>The look as registering it reads it.</summary>
    internal static RegisteredLook Look() => new(RetroLook.Id, RetroLook.NameKey, new AddinOrigin("tests", "Tests") { IsComposed = true },
        Themes(new ResourceInclude((Uri?)null) { Source = new Uri("avares://HexIDE.Basic.Look/Retro.axaml") }.Loaded), typeof(RetroLook).Assembly);

    private static async Task<(Color[,] Pixels, Rect Part)> Drawn(Control control, Func<Control, Control> partOf, double scaling)
    {
        (control.HorizontalAlignment, control.VerticalAlignment, control.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(8));
        var window = new Window { Width = 240, Height = 120, ShowActivated = false };
        foreach (var (key, colour) in Colours)
            window.Resources[key] = new SolidColorBrush(colour);
        LookScope.Apply(window, Look());
        window.Content = control;
        try
        {
            window.Show();
            window.SetRenderScaling(scaling);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var part = partOf(control);
            var place = new Rect(part.TranslatePoint(default, window)!.Value, part.Bounds.Size) * scaling;
            var size = new PixelSize((int)(240 * scaling), (int)(120 * scaling));
            using var snapshot = await SnapshotComposerTests.Drawn(SnapshotComposer.ComposeAsync(window, new PixelRect(size), [], scaling));
            using var readable = SnapshotComposerTests.Readable(snapshot.Image);
            var bytes = new byte[size.Width * size.Height * 4];
            var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { readable.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), bytes.Length, size.Width * 4); }
            finally { handle.Free(); }
            // Blue first on Windows and Linux, and red first on macOS (#8028).
            var (red, blue) = readable.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? (0, 2) : (2, 0);
            var pixels = new Color[size.Width, size.Height];
            for (var x = 0; x < size.Width; x++)
            for (var y = 0; y < size.Height; y++)
            {
                var at = (y * size.Width + x) * 4;
                pixels[x, y] = Color.FromRgb(bytes[at + red], bytes[at + 1], bytes[at + blue]);
            }
            return (pixels, place);
        }
        finally { window.Close(); }
    }

    public static TheoryData<string, double> EveryEdge() => Every(EdgeCases.Keys);

    public static TheoryData<string, double> EveryFill() => Every(FillCases.Keys);

    private static TheoryData<string, double> Every(IEnumerable<string> names)
    {
        var data = new TheoryData<string, double>();
        foreach (var name in names)
        foreach (var scaling in new[] { 1.0, 1.25, 1.5 })
            data.Add(name, scaling);
        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(EveryEdge))]
    public async Task Its_edges_have_their_colours_and_take_whole_device_pixels(string name, double scaling)
    {
        var (_, make, partOf, edges) = EdgeCases[name];

        var (pixels, part) = await Drawn(make(), partOf, scaling);

        var outer = Math.Max(1, (int)Math.Round(scaling));
        var inner = Math.Max(1, (int)Math.Round(2 * scaling) - outer);
        Color[] Across((Color Colour, bool Inner)[] side) => side.SelectMany(edge => Enumerable.Repeat(edge.Colour, edge.Inner ? inner : outer)).ToArray();
        var (left, right) = (Across(edges.Left), Across(edges.Right));
        part.Left.Should().BeApproximately(Math.Round(part.Left), 0.01, "it starts on a whole pixel");
        part.Right.Should().BeApproximately(Math.Round(part.Right), 0.01, "it ends on a whole pixel");
        if (right.Length > 0)
            part.Height.Should().BeGreaterThan(2 * left.Length, "a bevel with no room for an edge leaves it out");
        var y = (int)(part.Top + part.Height / 2);
        Enumerable.Range(0, left.Length).Select(i => pixels[(int)Math.Round(part.Left) + i, y]).Should().Equal(left, "of the left edge, outside in");
        Enumerable.Range(0, right.Length).Select(i => pixels[(int)Math.Round(part.Right) - 1 - i, y]).Should().Equal(right, "of the right edge, outside in");
    }

    [AvaloniaTheory]
    [MemberData(nameof(EveryFill))]
    public async Task What_it_fills_has_its_colour(string name, double scaling)
    {
        var (_, make, partOf, colour) = FillCases[name];

        var (pixels, part) = await Drawn(make(), partOf, scaling);

        pixels[(int)part.Center.X, (int)part.Center.Y].Should().Be(colour);
    }

    // A theme nobody drew here could be blank, or a pixel out at 150%, with every test above still green.
    [AvaloniaFact]
    public void Every_control_it_themes_is_drawn_above()
    {
        var drawn = EdgeCases.Values.Select(each => each.Theme).Concat(FillCases.Values.Select(each => each.Theme)).Append(typeof(Bevel)).ToHashSet();

        Look().Themes.Keys.Should().BeEquivalentTo(drawn);
    }

    /// <summary>What a look may theme and this one doesn't, on purpose.</summary>
    private static readonly Type[] StayCore =
    [
        // The IDE shows none of these.
        typeof(DropDownButton), typeof(SplitButton), typeof(TabStrip), typeof(TabStripItem),
        // It draws nothing of its own: its bars are ScrollBars.
        typeof(ScrollViewer),
        // A scroll bar gives its own its template, and nothing else in the chrome has one.
        typeof(Thumb),
        // Windows 95 had nothing like it to draw.
        typeof(Expander),
    ];

    [AvaloniaFact]
    public void What_it_leaves_in_the_core_look_is_on_a_list() =>
        LookRules.ThemeTypes.Except(Look().Themes.Keys).Should().BeEquivalentTo(StayCore);

    private static readonly Color HighlightText = Color.Parse("#FFFFFE"), Grey = Color.Parse("#A0A0A0"), IconInk = Color.Parse("#102030");

    private static readonly string[] IconKeys = ["IconInk", "IconRun", "IconStop", "IconBreak"];

    // A window with the look, in the test's colours, and a view's icon and grey text for it to draw.
    private static Window With(Control content)
    {
        var window = new Window { Width = 240, Height = 160, ShowActivated = false };
        foreach (var (key, colour) in Colours)
            window.Resources[key] = new SolidColorBrush(colour);
        window.Resources[SystemColors.HighlightTextBrushKey] = new SolidColorBrush(HighlightText);
        window.Resources[SystemColors.GrayTextBrushKey] = new SolidColorBrush(Grey);
        foreach (var key in IconKeys)
            window.Resources[key] = new SolidColorBrush(IconInk);
        LookScope.Apply(window, Look());
        window.Content = content;
        window.Show();
        Settle(window);
        return window;
    }

    private static void Settle(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static Panel IconsAndDetail()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var key in IconKeys)
            panel.Children.Add(new Rectangle { Width = 4, Height = 8, [!Shape.FillProperty] = new DynamicResourceExtension(key) });
        panel.Children.Add(new TextBlock { Text = "Form1", [!TextBlock.ForegroundProperty] = new DynamicResourceExtension(SystemColors.GrayTextBrushKey) });
        return panel;
    }

    private static Color Of(IBrush? brush) => ((ISolidColorBrush)brush!).Color;

    private static void ShouldBeDrawnIn(Panel content, Color icons, Color detail)
    {
        content.Children.OfType<Rectangle>().Select(icon => Of(icon.Fill)).Should().Equal(Enumerable.Repeat(icons, IconKeys.Length));
        Of(content.Children.OfType<TextBlock>().Single().Foreground).Should().Be(detail);
    }

    // Their own colours are made for the core look's pale rows. On this one's highlight an icon all but disappeared.
    [AvaloniaTheory]
    [InlineData(typeof(ListBoxItem))]
    [InlineData(typeof(ComboBoxItem))]
    [InlineData(typeof(TreeViewItem))]
    [InlineData(typeof(MenuItem))]
    public void On_the_highlight_a_rows_icons_and_grey_text_take_its_texts_colour(Type type)
    {
        var content = IconsAndDetail();
        var row = (Control)Activator.CreateInstance(type)!;
        if (row is HeaderedItemsControl headed) headed.Header = content;
        else if (row is HeaderedSelectingItemsControl menu) menu.Header = content;
        else ((ContentControl)row).Content = content;
        var window = With(row is MenuItem ? new MenuFlyoutPresenter { Items = { row } } : row is TreeViewItem ? new TreeView { Items = { row } } : row);
        try
        {
            ShouldBeDrawnIn(content, IconInk, Grey);
            foreach (var selected in new[] { true, false, true })
            {
                row.SetValue(SelectingItemsControl.IsSelectedProperty, selected);
                Settle(window);
                ShouldBeDrawnIn(content, selected ? HighlightText : IconInk, selected ? HighlightText : Grey);
            }
            // As when another colour theme is chosen.
            window.Resources[SystemColors.HighlightTextBrushKey] = new SolidColorBrush(Tip);
            Settle(window);
            ShouldBeDrawnIn(content, Tip, Tip);
        }
        finally { window.Close(); }
    }

    // The icon as the IDE's menus give it to an item, and an open submenu's own, which hangs under an item on the highlight.
    [AvaloniaFact]
    public void A_menu_items_icon_takes_the_texts_colour_on_the_highlight_and_its_submenus_do_not()
    {
        static MenuItem Item(string header)
        {
            var item = new MenuItem { Header = header };
            MenuUtils.SetMenuIcon(item, Geometry.Parse("M0,0 L8,0 L8,8 Z"));
            return item;
        }
        var (inner, outer) = (Item("Form"), Item("Add"));
        outer.Items.Add(inner);
        var window = With(new MenuFlyoutPresenter { Items = { outer } });
        Color Ink(MenuItem item) => Of(((Shape)item.Icon!).Fill);
        try
        {
            Ink(outer).Should().Be(IconInk);
            outer.IsSelected = true;
            outer.IsSubMenuOpen = true;
            Settle(window);
            inner.IsAttachedToVisualTree().Should().BeTrue("the submenu is open");
            (Ink(outer), Ink(inner)).Should().Be((HighlightText, IconInk));

            inner.IsSelected = true;
            Settle(window);
            Ink(inner).Should().Be(HighlightText);
        }
        finally
        {
            outer.IsSubMenuOpen = false;
            window.Close();
        }
    }

    // Nothing else would show that a button holding only an icon is disabled: its text is what turns grey.
    [AvaloniaTheory]
    [InlineData(typeof(Button))]
    [InlineData(typeof(RepeatButton))]
    [InlineData(typeof(ToggleButton))]
    public void A_disabled_buttons_icons_turn_grey_with_its_text(Type type)
    {
        var (button, content) = ((ContentControl)Activator.CreateInstance(type)!, IconsAndDetail());
        var caption = new TextBlock { Text = "Back" };
        content.Children.Insert(0, caption);
        button.Content = content;
        var toolbar = new StackPanel { Children = { button } };
        var window = With(toolbar);
        void ShouldBeGrey(bool grey)
        {
            Settle(window);
            Of(caption.Foreground).Should().Be(grey ? Grey : Frame);
            content.Children.OfType<Rectangle>().Select(icon => Of(icon.Fill)).Should().Equal(Enumerable.Repeat(grey ? Grey : IconInk, IconKeys.Length));
            // Faded as well, grey text would be too faint to read.
            content.GetSelfAndVisualAncestors().Select(each => each.Opacity).Should().OnlyContain(opacity => opacity == 1);
        }
        try
        {
            ShouldBeGrey(false);
            button.IsEnabled = false;
            ShouldBeGrey(true);
            button.IsEnabled = true;
            ShouldBeGrey(false);
            // As a whole toolbar is.
            toolbar.IsEnabled = false;
            ShouldBeGrey(true);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_number_boxs_button_that_does_nothing_is_grey_and_so_is_all_of_a_disabled_one()
    {
        var box = new NumericUpDown { Width = 90, Value = 9, Maximum = 9, Minimum = 0 };
        var window = With(box);
        Color Arrow(string button) => Of(Find<Path>(Find<RepeatButton>(box, button), "arrow").Fill);
        try
        {
            (Arrow("PART_IncreaseButton"), Arrow("PART_DecreaseButton")).Should().Be((Grey, Frame), "it's at its greatest");
            Of(Find<ButtonSpinner>(box).Background).Should().Be(Field);

            box.IsEnabled = false;
            Settle(window);
            (Arrow("PART_IncreaseButton"), Arrow("PART_DecreaseButton")).Should().Be((Grey, Grey));
            Of(Find<ButtonSpinner>(box).Background).Should().Be(Face);
            Of(Find<TextPresenter>(box).Foreground).Should().Be(Grey);
        }
        finally { window.Close(); }
    }

    // A dialog is on the window's colour, where a caption that hid the line behind the control's showed as a patch.
    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public async Task A_group_boxs_frame_stops_for_its_caption_and_nothing_is_painted_behind_it(double scaling)
    {
        var box = new Border
        {
            Width = 120, Height = 70, Background = Brushes.Magenta,
            Child = new HeaderedContentControl { Width = 100, Height = 50, Header = new Panel { Width = 30, Height = 14 } },
        };

        var (pixels, caption) = await RetroLookTests.Drawn(box, root => Find<ContentPresenter>(root, "PART_HeaderPresenter"), scaling);

        bool[] Marked(int x) => [.. Enumerable.Range((int)caption.Top, (int)caption.Height).Select(y => pixels[x, y] != Colors.Magenta)];
        var (left, right) = ((int)Math.Ceiling(caption.Left), (int)Math.Floor(caption.Right));
        for (var x = left; x < right; x++)
            Marked(x).Should().OnlyContain(drawn => !drawn, "nothing is drawn {0} pixels into the caption", x - left);
        Marked(left - 3).Should().Contain(true, "the line runs up to the caption");
        Marked(right + 3).Should().Contain(true, "and goes on after it");
    }

    // As the Properties window's rows ask, which are too short to spare a pixel.
    [AvaloniaFact]
    public void A_text_box_that_asks_for_no_edge_gives_its_text_the_room_the_core_look_does()
    {
        Rect Text(bool look)
        {
            var box = new TextBox { Width = 90, Height = 16, MinHeight = 0, BorderThickness = default, Padding = new Thickness(2, 0), Text = "gjpqy" };
            var window = new Window { Content = look ? null : box };
            if (look)
            {
                LookScope.Apply(window, Look());
                window.Content = box;
            }
            window.Show();
            try
            {
                Settle(window);
                var shown = Find<ScrollViewer>(box, "PART_ScrollViewer");
                return new Rect(shown.TranslatePoint(default, box)!.Value, shown.Bounds.Size);
            }
            finally { window.Close(); }
        }

        Text(look: true).Should().Be(Text(look: false));
    }

    [AvaloniaTheory]
    [InlineData(Orientation.Horizontal)]
    [InlineData(Orientation.Vertical)]
    public void A_scroll_bars_thumb_is_as_thick_as_the_bar(Orientation orientation)
    {
        var bar = Bar(orientation);
        var window = With(bar);
        try
        {
            var thumb = Find<Thumb>(bar, "thumb").Bounds;
            (orientation == Orientation.Horizontal ? thumb.Height : thumb.Width).Should().Be(17);
        }
        finally { window.Close(); }
    }

    public static TheoryData<string> EveryTheme() => [.. new ThemeService().AvailableThemes];

    // Any colour theme can go with the look, and high contrast can come on while it's in use. A toggle that was on used to be
    // drawn over high contrast's own text colour.
    [AvaloniaTheory]
    [MemberData(nameof(EveryTheme))]
    public void Its_text_can_be_read_in_every_theme(string theme)
    {
        var themes = new ThemeService();
        var variant = Application.Current!.RequestedThemeVariant;
        var menu = new MenuItem { Header = "Copy", IsSelected = true };
        var (toggle, list, tree, button) = (new ToggleButton { Content = "Preview", IsChecked = true }, new ListBox { ItemsSource = Rows, SelectedIndex = 0 },
            new TreeView { Items = { new TreeViewItem { Header = "Form1", IsSelected = true } } }, new Button { Content = "Apply" });
        var (box, combo) = (new TextBox { Text = "Project1" }, new ComboBoxItem { Content = "One", IsSelected = true });
        themes.Apply(theme);
        var window = new Window { Width = 300, Height = 600 };
        try
        {
            LookScope.Apply(window, Look());
            window.Content = new StackPanel { Children = { toggle, list, tree, button, box, combo, new MenuFlyoutPresenter { Items = { menu } } } };
            window.Show();
            Settle(window);
            ContentPresenter Content(Control control) => Find<ContentPresenter>(control, "PART_ContentPresenter");
            var chosen = Find<ListBoxItem>(list);
            var node = Find<TreeViewItem>(tree);

            (string What, IBrush? Text, IBrush? Behind)[] drawn =
            [
                ("a toggle that's on", Content(toggle).Foreground, Named(toggle, "bevel").Background),
                ("a button", Content(button).Foreground, Named(button, "bevel").Background),
                ("a chosen list row", Content(chosen).Foreground, Content(chosen).Background),
                ("a chosen drop-down row", Content(combo).Foreground, Content(combo).Background),
                ("a chosen tree row", Find<ContentPresenter>(node, "PART_HeaderPresenter").Foreground, Find<Border>(node, "SelectionBorder").Background),
                ("a chosen menu item", Find<ContentPresenter>(menu, "PART_HeaderPresenter").Foreground, Find<Border>(menu, "row").Background),
                ("a text box", box.Foreground, Named(box, "bevel").Background),
            ];
            foreach (var (what, text, behind) in drawn)
                ClassicRenderTests.ContrastRatio(Of(text), Of(behind)).Should().BeGreaterThanOrEqualTo(4.5, "{0} is read in {1}", what, theme);
        }
        finally
        {
            window.Close();
            themes.Apply("Classic");
            Application.Current.RequestedThemeVariant = variant;
        }
    }

    // Items take their theme from such a parent and not by their type, so one missed here would show the core's items in this
    // look's frame. An upgrade of Avalonia can add one.
    [AvaloniaFact]
    public void It_themes_the_items_of_every_control_whose_core_theme_does()
    {
        static bool ThemesItems(ControlTheme? theme) =>
            theme is not null && (theme.Setters.OfType<Setter>().Any(setter => setter.Property == ItemsControl.ItemContainerThemeProperty) || ThemesItems(theme.BasedOn));
        var core = LookRules.ThemeTypes.Where(type => Application.Current!.TryGetResource(type, ThemeVariant.Light, out var theme) && ThemesItems(theme as ControlTheme));

        core.Should().Equal(typeof(Menu));
        Look().Themes.Where(each => ThemesItems(each.Value)).Select(each => each.Key).Should().Equal(typeof(Menu));
    }

    [AvaloniaFact]
    public void HexIDE_takes_every_theme_in_it()
    {
        var service = new AddinLookService { Grants = [new RegistrationGrant("tests", Composed: true) { Looks = [RetroLook.Id], LanguagePackKeys = [RetroLook.NameKey] }] };

        using var registration = service.Register(new AddinLook(RetroLook.Id, RetroLook.NameKey, new Uri("avares://HexIDE.Basic.Look/Retro.axaml")),
            new AddinOrigin("tests", "Tests") { IsComposed = true }, typeof(RetroLook).Assembly);

        service.Looks.Should().ContainSingle().Which.Themes.Keys.Should().BeEquivalentTo(Look().Themes.Keys);
    }

    [AvaloniaFact]
    public Task It_leaves_the_automation_indicators_their_room() => IndicatorRoomTests.LeavesTheIndicatorsTheirRoom(Look());
}
