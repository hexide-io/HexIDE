using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using HexIDE.Addins;
using HexIDE.Automation;
using HexIDE.Chrome;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Looks;

namespace HexIDE.Integration.Tests.Looks;

/// <summary>
/// A look leaves what says the IDE is being driven its room (#7491). A pin keeps the look out of the status bar's two automation
/// sections, but not out of the menu and toolbars that share the window with them, and what a template does with its room can't be
/// read when a look registers. So each look HexIDE ships is measured, at the sizes a window has, by what's drawn: something drawn
/// over them hides them as surely as no room does.
/// </summary>
public class IndicatorRoomTests
{
    // From one that has room for everything down to one narrower than the status bar's own cells.
    private static readonly Size[] Sizes = [new(1600, 900), new(1000, 700), new(640, 480), new(420, 300), new(300, 160), new(136, 90)];

    /// <summary>
    /// Fails when either automation section shows less of itself under <paramref name="look"/> than under the core look, at any
    /// size.
    /// </summary>
    internal static async Task LeavesTheIndicatorsTheirRoom(RegisteredLook look)
    {
        var core = await Shown(null);
        core[0].Should().HaveCount(2).And.AllSatisfy(section => section.Whole.Should().BeTrue($"{section.Id} is all there at {Sizes[0]}"));
        var looked = await Shown(look);
        using var assertions = new AwesomeAssertions.Execution.AssertionScope();
        for (var i = 0; i < Sizes.Length; i++)
            string.Join(Environment.NewLine, looked[i]).Should().Be(string.Join(Environment.NewLine, core[i]), $"the look takes nothing from them at {Sizes[i]}");
    }

    // How much of it shows and what's drawn there, not where: a taller menu may move the bar down, as long as it stays in the window.
    private sealed record Section(string Id, Size Visible, bool Whole, string Drawn);

    // On the real shell: its menu and its docks are what would crowd the bar.
    private static async Task<List<List<Section>>> Shown(RegisteredLook? look)
    {
        await using var owned = new RealComposition();
        owned.Composition.Root.ResetWindowLayout();
        var window = new Window { DataContext = owned.Composition.Root };
        if (look is not null)
            LookScope.Apply(window, look);
        ToolbarAutomationNameTests.ShowMainView(window);
        try
        {
            var sections = window.GetVisualDescendants().OfType<Decorator>().Where(each => each.GetValue(CoreLook.IndicatorProperty)).ToList();
            foreach (var section in sections)
            {
                section.IsVisible = true;
                section.GetVisualDescendants().OfType<TextBlock>().Single().Text = "Automation · a-session";
            }
            return Sizes.Select(size =>
            {
                (window.Width, window.Height) = (size.Width, size.Height);
                LoudLook.Settle(window);
                window.ClientSize.Should().Be(size);
                using var frame = window.CaptureRenderedFrame()!;
                return sections.Select(section =>
                {
                    var visible = Visible(section, window);
                    var pixels = LoudLook.Pixels(frame, PixelRect.FromRect(visible, 1));
                    return new Section(AutomationProperties.GetAutomationId(section)!, visible.Size, visible.Size == section.Bounds.Size && visible.Height > 10,
                        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels)));
                }).ToList();
            }).ToList();
        }
        finally
        {
            window.DataContext = null;
            window.Close();
        }
    }

    // What of it is inside the window and everything round it.
    private static Rect Visible(Visual element, Window window)
    {
        var shown = new Rect(element.TranslatePoint(default, window)!.Value, element.Bounds.Size);
        foreach (var around in element.GetVisualAncestors())
            shown = shown.Intersect(new Rect(around.TranslatePoint(default, window)!.Value, around.Bounds.Size));
        return shown;
    }

    // The bar's room isn't bought by putting it first: that would move the path of everything in the strip above it, which is known
    // only by its place, and have a screen reader read the bar before the menu.
    [AvaloniaFact]
    public void The_menu_strip_is_still_first_in_the_window_and_the_status_bar_last()
    {
        var window = ToolbarAutomationNameTests.ShowMainView();
        try
        {
            var parts = UiAutomationDriver.Dump(window, "Window", 60, false).Children.Single(child => child.Path.EndsWith("[RootView]", StringComparison.Ordinal)).Children;
            parts[0].Path.Should().EndWith("/None[#0]");
            parts[0].Children.Should().Contain(child => child.Path.EndsWith("[StandardToolbar]", StringComparison.Ordinal));
            parts[^1].Path.Should().EndWith("[StatusBar]");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public Task A_look_with_large_text_leaves_them_their_room() => LeavesTheIndicatorsTheirRoom(LoudLook.Create());

    // As a template may: thick edges on the bevel inside it, or a least size no window has, and either way something to draw.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_look_whose_menu_and_buttons_want_the_whole_window_leaves_them_their_room(bool thick)
    {
        ControlTheme Theme(Type type) => new(type)
        {
            Setters =
            {
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate((_, _) => new Bevel
                    { Shape = BevelShape.Raised, BorderThickness = new Thickness(thick ? 900 : 1), Background = Brushes.Magenta, Child = new Border() })),
                new Setter(Layoutable.MinHeightProperty, thick ? 0d : 3000d),
            },
        };
        Type[] types = [typeof(Button), typeof(ToggleButton), typeof(Menu), typeof(Separator), typeof(ComboBox)];

        await LeavesTheIndicatorsTheirRoom(new("tests/greedy", "Str.Look.Greedy", new AddinOrigin("tests", "Tests") { IsComposed = true },
            types.ToDictionary(type => type, Theme), typeof(IndicatorRoomTests).Assembly));
    }
}
