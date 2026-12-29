using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Shared;
using HexIDE.Tools;

namespace HexIDE.Integration.Tests.Views;

/// <summary>Code is drawn in a font whose letters all have the same width, on each system that the tests run on (#8479).</summary>
public partial class CodeFontTests
{
    private static double Width(string text, FontFamily family) => new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(family), 13, Brushes.Black).WidthIncludingTrailingWhitespace;

    private static void ShouldBeFixed(FontFamily family) => Width("iiiiiiiiii", family).Should().BeApproximately(Width("mmmmmmmmmm", family), 0.01, $"of the fonts {family}");

    [AvaloniaFact]
    public void The_fonts_for_code_and_for_text_have_one_width()
    {
        ShouldBeFixed(CodeFont.Code);
        ShouldBeFixed(CodeFont.Text);
    }

    [Fact]
    public void On_Windows_and_macOS_they_are_the_lists_that_the_views_had()
    {
        if (OperatingSystem.IsLinux()) return;
        CodeFont.Code.Should().Be(new FontFamily("Courier New,Monospace"));
        CodeFont.Text.Should().Be(new FontFamily("Consolas,Courier New,Monospace"));
    }

    // As the view has it, before any setting is applied.
    [AvaloniaFact]
    public void The_code_window_s_own_has_one_width()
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

    [AvaloniaTheory]
    [InlineData("Courier New,Monospace", true)]
    [InlineData("Consolas", false)]
    [InlineData("Monospace", false)]
    public void A_settings_file_keeps_its_font_and_the_default_in_it_has_one_width(string saved, bool isDefault)
    {
        var path = Path.Combine(Path.GetTempPath(), $"hexide-font-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, $"{{\"editorFontFamily\":\"{saved}\"}}");
        try
        {
            var loaded = new SettingsService(path).EditorFontFamily;
            loaded.Should().Be(saved);
            if (isDefault) ShouldBeFixed(CodeFont.Of(loaded));
        }
        finally { File.Delete(path); }
    }

    // On Linux the name stands for the system's font. Elsewhere it's no font at all, and the list stays as it was written.
    [AvaloniaFact]
    public void Monospace_in_a_list_that_somebody_typed_is_the_system_s_own_font()
    {
        var family = CodeFont.Of("No Such Font, monospace");
        if (OperatingSystem.IsLinux()) ShouldBeFixed(family);
        else family.Should().Be(new FontFamily("No Such Font, monospace"));
    }

    [Theory]
    [InlineData("Courier New,Monospace", "Some Mono", "Courier New,Some Mono")]
    [InlineData("Fira Code, monospace", "Some Mono", "Fira Code,Some Mono")]
    [InlineData("Monospace", "Some Mono", "Some Mono")]
    [InlineData("Courier New,Monospace", null, "Courier New,Monospace")]
    [InlineData("Courier New", "Some Mono", "Courier New")]
    [InlineData("Monospace Neon,Consolas", "Some Mono", "Monospace Neon,Consolas")]
    public void Only_the_name_Monospace_stands_for_it(string names, string? systems, string expected) =>
        CodeFont.WithSystems(names, () => systems).Should().Be(expected);

    // The machine: what the system answers "Monospace" with, and then its fonts, those with one width with a star.
    [Theory]
    [InlineData("Set Mono", "Aa Mono*,Set Mono*", "Set Mono", "Monospace")]
    [InlineData(null, "Aa Sans,Bb Code*,Cc Sans,Dd Mono*", "Dd Mono", "Monospace,Dd Mono")]
    [InlineData(null, "Aa Mono,Bb Code*,Cc Sans", "Bb Code", "Monospace,Aa Mono,Bb Code")]
    [InlineData(null, "Aa Sans,Bb Sans", null, "Monospace,Aa Sans,Bb Sans")]
    public void The_system_s_own_is_the_one_that_it_names_or_else_one_that_is_installed(string? named, string installed, string? expected, string opened)
    {
        var fonts = installed.Split(',');
        var asked = new List<string>();
        CodeFont.FindSystems(fonts.Select(font => font.TrimEnd('*')), name =>
        {
            asked.Add(name);
            return name == "Monospace" ? named : fonts.Contains(name + "*") ? name : null;
        }).Should().Be(expected);
        asked.Should().Equal(opened.Split(','));
    }

    [AvaloniaFact]
    public void A_font_with_letters_of_several_widths_is_none_of_them()
    {
        CodeFont.FixedWidth(FontManager.Current.DefaultFontFamily.Name).Should().BeNull();
        FontManager.Current.TryGetGlyphTypeface(new Typeface(CodeFont.Code), out var face).Should().BeTrue();
        CodeFont.FixedWidth(face!.FamilyName).Should().Be(face.FamilyName);
    }

    private static readonly string Ide = Path.Combine(RepoTree.Root(), "IDE");

    private static IEnumerable<(string Name, string Text)> ShippedSource(string pattern) =>
        Directory.EnumerateFiles(Ide, pattern, SearchOption.AllDirectories)
            .Select(file => (File: file, Name: Path.GetRelativePath(Ide, file).Replace('\\', '/')))
            .Where(file => !file.Name.Split('/').Any(part => part is "obj" or "bin" || part.Contains("Test")))
            .Select(file => (file.Name, File.ReadAllText(file.File)));

    [Fact]
    public void No_view_names_a_font_itself() =>
        ShippedSource("*.axaml").SelectMany(view => NamedFonts(view.Text).Select(font => $"{view.Name}: {font}")).Should().BeEmpty(
            "a list that one view has isn't right on every system: take CodeFont.Code or CodeFont.Text");

    [Theory]
    [InlineData("<TextBlock FontFamily='Consolas,Monospace' />", "Consolas,Monospace")]
    [InlineData("<Border TextElement.FontFamily='Courier New' />", "Courier New")]
    [InlineData("<Setter Property='FontFamily' Value='Courier New' />", "Courier New")]
    [InlineData("<Setter Value='Menlo' Property='TextElement.FontFamily' />", "Menlo")]
    [InlineData("<Setter Property='FontFamily'><Setter.Value>Menlo</Setter.Value></Setter>", "Menlo")]
    [InlineData("<TextBlock><TextBlock.FontFamily>Menlo</TextBlock.FontFamily></TextBlock>", "Menlo")]
    [InlineData("<FontFamily x:Key='Mine'>Menlo</FontFamily>", "Menlo")]
    [InlineData("<TextBlock FontFamily='{x:Static shared:CodeFont.Code}' />", null)]
    [InlineData("<Setter Property='FontFamily' Value='{TemplateBinding FontFamily}' />", null)]
    [InlineData("<Setter Property='FontSize' Value='11' />", null)]
    public void The_search_finds_a_font_in_each_way_to_write_it(string element, string? found) =>
        NamedFonts($"<Root xmlns:x='x' xmlns:shared='s'>{element}</Root>").Should().Equal(found is null ? [] : [found]);

    private static IEnumerable<string> NamedFonts(string axaml)
    {
        foreach (var element in XDocument.Parse(axaml).Descendants())
        {
            var isSetter = element.Name.LocalName == "Setter" && IsFont(element.Attribute("Property")?.Value);
            foreach (var attribute in element.Attributes())
                if ((IsFont(attribute.Name.LocalName) || isSetter && attribute.Name.LocalName == "Value") && !attribute.Value.StartsWith('{')) yield return attribute.Value;
            if ((IsFont(element.Name.LocalName) || element.Name.LocalName == "Setter.Value" && IsFont(element.Parent!.Attribute("Property")?.Value))
                && !element.HasElements && element.Value.Trim() is { Length: > 0 } text) yield return text;
        }

        static bool IsFont(string? property) => property is not null && property.Split('.')[^1] == "FontFamily";
    }

    // Printing needs a font's file, so it has names of its own. The fonts in HexIDE.Runtime are those that a VB6 form can name.
    [Fact]
    public void Nor_does_any_code_name_a_fixed_width_font() =>
        ShippedSource("*.cs").Where(file => !file.Name.StartsWith("HexIDE.Runtime/") && FixedWidthName().IsMatch(file.Text)).Select(file => file.Name).Should().BeEquivalentTo(
            "HexIDE.Core/IDE/SettingsDefaults.cs", "HexIDE/Printing/PrintText.cs", "Shared/CodeFont.cs");

    [GeneratedRegex("\"[^\"\\r\\n]*\\b(Courier New|Consolas|Monospace|Menlo|Cascadia (Mono|Code)|Lucida Console|(DejaVu Sans|Liberation|Noto Sans|Ubuntu|Ubuntu Sans) Mono)\\b[^\"\\r\\n]*\"", RegexOptions.IgnoreCase)]
    private static partial Regex FixedWidthName();
}
