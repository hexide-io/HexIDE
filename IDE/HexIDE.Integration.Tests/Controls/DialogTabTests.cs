using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Classic.CommonControls;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Automation;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Themes;

namespace HexIDE.Integration.Tests.Controls;

// The tabs of a dialog (#8887): written as everything below them is, and the selected one open to its page, in every colour theme.
public sealed class DialogTabTests : WindowTestFixture
{
    private static readonly string[] Packs = ["Classic", "Classic 2000", "Dark", "Abyss", "HighContrastLight", "HighContrastDark"];

    public static TheoryData<string, double> EveryTheme()
    {
        var data = new TheoryData<string, double>();
        foreach (var pack in Packs)
        foreach (var scaling in new[] { 1.0, 1.5 })
            data.Add(pack, scaling);
        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(EveryTheme))]
    public async Task The_selected_tab_is_open_to_its_page_and_the_others_end_at_its_line(string pack, double scaling)
    {
        var service = new ThemeService();
        var (first, second, disabled) = (new TabItem { Header = "General", Content = new TextBlock { Text = "Page" } },
            new TabItem { Header = "Make" }, new TabItem { Header = "Compile", IsEnabled = false });
        var tabs = new TabControl { Width = 220, Height = 90, ItemsSource = new[] { first, second, disabled } };
        var window = new Window { Width = 240, Height = 120, ShowActivated = false, Content = tabs };
        try
        {
            service.Apply(pack);
            window.Show();
            window.SetRenderScaling(scaling);
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Color Resource(object key) => ((ISolidColorBrush)window.FindResource(window.ActualThemeVariant, key)!).Color;
            static ContentPresenter Face(TabItem tab) =>
                tab.GetVisualDescendants().OfType<ContentPresenter>().Single(part => part.Name == "PART_ContentPresenter");
            double Contrast(TabItem tab) => SyntaxHighlightingTheme.ContrastRatio(
                ((ISolidColorBrush)Face(tab).Foreground!).Color, ((ISolidColorBrush)Face(tab).Background!).Color);

            foreach (var tab in new[] { first, second, disabled })
                tab.FontSize.Should().Be(window.FontSize);
            var atLeast = pack.StartsWith("HighContrast", StringComparison.Ordinal) ? 7 : 4.5;
            Contrast(first).Should().BeGreaterThanOrEqualTo(atLeast);
            Contrast(second).Should().BeGreaterThanOrEqualTo(atLeast);
            ((ISolidColorBrush)Face(disabled).Foreground!).Color.Should().Be(Resource(SystemColors.GrayTextBrushKey));
            Face(disabled).Opacity.Should().Be(1);

            var page = window.GetVisualDescendants().OfType<Border>().Single(part => part.Name == "tabPage");
            var pixels = await Pixels(window, scaling);
            Color At(Visual part, double x, double y)
            {
                var place = part.TranslatePoint(new Point(x, y), window)!.Value * scaling;
                return pixels[(int)place.X, (int)place.Y];
            }
            var line = Resource("ThemeBorderMidBrush");
            var pageTop = page.TranslatePoint(default, window)!.Value.Y;
            Color UnderTheMiddleOf(TabItem tab) => At(page, tab.TranslatePoint(new Point(tab.Bounds.Width / 2, 0), page)!.Value.X, 0.5);
            UnderTheMiddleOf(second).Should().Be(line);
            UnderTheMiddleOf(disabled).Should().Be(line);
            if (pack.StartsWith("HighContrast", StringComparison.Ordinal))
                Face(first).BorderThickness.Should().Be(new Thickness(2), "a high-contrast theme draws a heavy border all round it");
            else
            {
                UnderTheMiddleOf(first).Should().Be(Resource("ThemeBackgroundBrush"));
                At(first, 0.5, first.Bounds.Height / 2).Should().Be(line, "it has an outline of its own");
                first.TranslatePoint(new Point(0, first.Bounds.Height), window)!.Value.Y.Should().BeGreaterThan(pageTop);
            }
        }
        finally
        {
            window.Close();
            service.Apply("Classic");
        }
    }

    [AvaloniaFact]
    public void Project_Properties_writes_its_tabs_as_it_writes_the_rest()
    {
        var viewModel = new ProjectPropertiesViewModel(new ProjectDefinition(VBProjectType.EXE, "TestProject"), _ => null);
        var view = new ProjectPropertiesView { DataContext = viewModel };
        var window = new Window { Content = view, Width = 440, Height = 430 };
        window.Show();
        try
        {
            window.UpdateLayout();
            var tabs = view.GetVisualDescendants().OfType<TabItem>().ToArray();
            tabs.Should().HaveCount(5);
            tabs.Should().OnlyContain(tab => tab.FontSize == view.FontSize);
            var field = view.GetVisualDescendants().OfType<TextBox>().First(box => box.Bounds.Height > 0);
            tabs.Max(tab => tab.Bounds.Height).Should().BeLessThan(field.Bounds.Height + 4, "a tab is about as tall as a field, not twice that");
        }
        finally { window.Close(); }
    }

    private static async Task<Color[,]> Pixels(Window window, double scaling)
    {
        var size = new PixelSize((int)(window.Width * scaling), (int)(window.Height * scaling));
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
        return pixels;
    }
}
