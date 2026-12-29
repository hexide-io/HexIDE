using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Tools;

namespace HexIDE.Integration.Tests.Views;

/// <summary>Code is drawn in a font whose letters all have the same width, on each system that the tests run on (#8479).</summary>
public class CodeFontTests
{
    private static double Width(string text, FontFamily family) => new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(family), 13, Brushes.Black).WidthIncludingTrailingWhitespace;

    private static void ShouldBeFixed(FontFamily family) => Width("iiiiiiiiii", family).Should().BeApproximately(Width("mmmmmmmmmm", family), 0.01, $"of the fonts {family}");

    [AvaloniaFact]
    public void The_default_font_for_code_has_one_width() => ShouldBeFixed(new FontFamily(SettingsDefaults.EditorFontFamily));

    // Both as the view has it, before any setting is applied.
    [AvaloniaFact]
    public void So_has_the_code_window_s_own()
    {
        var view = new CodeEditorView();
        ShouldBeFixed(view.FindControl<AvaloniaEdit.TextEditor>("TextEditor")!.FontFamily);
    }

    [AvaloniaFact]
    public void So_has_the_immediate_window_s()
    {
        var window = new Window { Content = new ImmediateToolView() };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        ShouldBeFixed(window.GetVisualDescendants().OfType<AvaloniaEdit.TextEditor>().Single().FontFamily);
        window.Close();
    }

    [Theory]
    [InlineData("Courier New,Monospace", null)]
    [InlineData("Consolas", "Consolas")]
    [InlineData("Monospace", "Monospace")]
    public void A_settings_file_with_the_default_of_0_12_0_gets_today_s_and_a_font_that_was_chosen_stays(string saved, string? loaded)
    {
        var path = Path.Combine(Path.GetTempPath(), $"hexide-font-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, $"{{\"editorFontFamily\":\"{saved}\"}}");
        try
        {
            new SettingsService(path).EditorFontFamily.Should().Be(loaded ?? SettingsDefaults.EditorFontFamily);
        }
        finally { File.Delete(path); }
    }
}
