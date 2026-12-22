using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Layout;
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
using HexIDE.Looks;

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

    private static TabControl Tabs() => new()
    {
        Width = 120, Height = 60, ItemsSource = new[] { new TabItem { Header = "General", Content = "Page" }, new TabItem { Header = "Make" } },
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
            var pixels = new Color[size.Width, size.Height];
            for (var x = 0; x < size.Width; x++)
            for (var y = 0; y < size.Height; y++)
            {
                var at = (y * size.Width + x) * 4;
                pixels[x, y] = Color.FromRgb(bytes[at + 2], bytes[at + 1], bytes[at]);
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

    // An icon keeps the colours its view gives it, so without this a disabled toolbar button looked enabled. Text turns grey, and
    // with both it would be hard to read.
    [AvaloniaTheory]
    [InlineData(typeof(Button))]
    [InlineData(typeof(RepeatButton))]
    [InlineData(typeof(ToggleButton))]
    public void A_disabled_button_fades_an_icon_and_not_text(Type type)
    {
        ContentControl Make(object content)
        {
            var button = (ContentControl)Activator.CreateInstance(type)!;
            button.Content = content;
            return button;
        }
        var (icon, text) = (Make(new Rectangle { Width = 16, Height = 16 }), Make("Text"));
        var panel = new StackPanel { Children = { icon, text } };
        var window = new Window();
        LookScope.Apply(window, Look());
        window.Content = panel;
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            double Shown(Control button) => button.GetVisualDescendants().OfType<ContentPresenter>().Single(each => each.Name == "PART_ContentPresenter").Opacity;

            (Shown(icon), Shown(text)).Should().Be((1.0, 1.0));
            icon.IsEnabled = text.IsEnabled = false;
            var faded = (double)window.FindResource("ThemeDisabledOpacity")!;
            (Shown(icon), Shown(text)).Should().Be((faded, 1.0), "the core look fades a disabled button to {0}", faded);
            icon.IsEnabled = text.IsEnabled = true;
            (Shown(icon), Shown(text)).Should().Be((1.0, 1.0));
            // As a whole toolbar is.
            panel.IsEnabled = false;
            (Shown(icon), Shown(text)).Should().Be((faded, 1.0));
        }
        finally { window.Close(); }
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
