using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Integration.Tests.Controls;

// Where the letters stand in other fonts than the default one (#8892, #8908), from VB6 SP6's pictures of two forms with 163 controls.
public partial class CaptionAndFrameLookTests
{
    private static string FontBlock(string font, double size, int weight) => $"""
        BeginProperty Font 
            Name = "{font}"
            Size = {size.ToString(System.Globalization.CultureInfo.InvariantCulture)}
            Charset = 0
            Weight = {weight}
            Underline = 0
            Italic = 0
            Strikethrough = 0
        EndProperty
        """;

    // The last row of pixels of a capital, in a button and in a check box 31 pixels high, and in a frame's caption.
    [AvaloniaTheory]
    [InlineData("Arial", 8.25, 400, 18, 10)]
    [InlineData("Arial", 9.75, 400, 19, 12)]
    [InlineData("Arial", 8.25, 700, 18, 10)]
    [InlineData("Tahoma", 8.25, 400, 18, 10)]
    [InlineData("Tahoma", 9, 400, 19, 11)]
    [InlineData("Verdana", 8.25, 400, 18, 10)]
    [InlineData("Times New Roman", 9.75, 400, 18, 11)]
    [InlineData("Courier New", 9.75, 400, 18, 11)]
    [InlineData("MS Sans Serif", 8.25, 400, 18, 10)]
    [InlineData("MS Sans Serif", 9.75, 400, 19, 12)]
    public void The_letters_of_a_caption_stand_where_VB6_has_them(string font, double size, int weight, int face, int frame)
    {
        void Foot(string kind, int height, int foot) => Show(kind, 84, height, "Caption = \"HExit H\"", look =>
        {
            var control = look.Window.GetVisualDescendants().OfType<Control>().First(c => VBProps.GetName(c) == "c");
            var text = control.GetVisualDescendants().OfType<TextBlock>().First();
            text.TranslatePoint(new Point(0, text.TextLayout.Baseline), control)!.Value.Y.Should().BeApproximately(foot + 1, 0.51, kind);
        }, inner: FontBlock(font, size, weight));

        Foot("CommandButton", 31, face);
        Foot("CheckBox", 31, face);
        Foot("OptionButton", 31, face);
        Foot("Frame", 34, frame);
    }

    // A box 66 pixels wide. With 24 points it's too narrow for the margin Windows gives the text in most fonts.
    [AvaloniaTheory]
    [InlineData("Arial", 8.25, 6, 13, 22)]
    [InlineData("Arial", 12, 7, 17, 26)]
    [InlineData("Arial", 18, 10, 23, 35)]
    [InlineData("Arial", 24, 3, 31, 44)]
    [InlineData("Tahoma", 8.25, 6, 13, 21)]
    [InlineData("Tahoma", 12, 7, 18, 27)]
    [InlineData("Tahoma", 18, 9, 26, 37)]
    [InlineData("Tahoma", 24, 3, 34, 47)]
    [InlineData("Times New Roman", 8.25, 6, 13, 22)]
    [InlineData("Times New Roman", 12, 7, 17, 27)]
    [InlineData("Times New Roman", 18, 9, 23, 35)]
    [InlineData("Times New Roman", 24, 3, 30, 44)]
    [InlineData("Courier New", 8.25, 4, 13, 22)]
    [InlineData("Courier New", 12, 5, 16, 26)]
    [InlineData("Courier New", 18, 6, 22, 35)]
    [InlineData("Courier New", 24, 3, 29, 44)]
    [InlineData("Verdana", 8.25, 6, 13, 21)]
    [InlineData("Verdana", 12, 8, 17, 26)]
    [InlineData("Verdana", 18, 3, 26, 37)]
    [InlineData("Verdana", 24, 3, 34, 46)]
    [InlineData("Microsoft Sans Serif", 8.25, 3, 13, 21)]
    [InlineData("Microsoft Sans Serif", 12, 3, 18, 28)]
    [InlineData("Microsoft Sans Serif", 18, 3, 25, 37)]
    [InlineData("Microsoft Sans Serif", 24, 3, 31, 45)]
    public void The_text_of_a_combo_box_stands_where_VB6_has_it(string font, double size, int left, int foot, int height)
    {
        foreach (var style in new[] { 0, 2 })
            Show("ComboBox", 66, 21, $"Style = {style}", look =>
            {
                var combo = look.Find<VBComboBox>();
                combo.Bounds.Height.Should().Be(height);
                var at = style == 2
                    ? combo.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.TranslatePoint(new Point(0, text.TextLayout.Baseline), combo)!.Value).Single()
                    : combo.GetVisualDescendants().OfType<TextPresenter>().Select(text => text.TranslatePoint(new Point(0, text.TextLayout.Baseline), combo)!.Value).Single();
                // A Mac's fonts can have longer tails, and then the line of a Dropdown List stands a pixel higher.
                at.Y.Should().BeApproximately(style == 2 ? foot + 2 : foot + 1, OperatingSystem.IsWindows() ? 0.51 : 1.01);
                // The margin is reckoned from the letters' widths, which only Windows has for every font.
                if (OperatingSystem.IsWindows() || VBFontExtensions.IsInstalled(font))
                    at.X.Should().BeApproximately(style == 2 ? 4 : left, OperatingSystem.IsWindows() ? 0.01 : 1.01);
            }, style == 2 ? "c.AddItem \"HI\": c.ListIndex = 0" : "c.Text = \"HI\"", FontBlock(font, size, 400));
    }

    [AvaloniaFact]
    public void The_margins_of_a_combo_boxs_text_are_VB6s_in_every_font_and_character_set()
    {
        var wrong = new List<string>();
        var asked = 0;
        foreach (var row in File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "ComboMargins", "rows.txt"))
            .Where(line => line[0] != '#').Select(line => line.Split('\t')))
        {
            // VB6 makes Wingdings' character set 2 when it's given as 0.
            if (!VBFontExtensions.IsInstalled(row[0]) || row[0] == "Wingdings")
                continue;
            var (charset, size) = (int.Parse(row[1]), double.Parse(row[2], CultureInfo.InvariantCulture));
            foreach (var (width, i) in new[] { 110, 60, 50, 42 }.Select((width, i) => (width, i)))
            {
                var combo = new VBComboBox();
                AttachedProperties.SetFont(combo, new VBFont(row[0], size, charset: charset));
                // Asked in a session without a desktop, whose scroll bars are 16 pixels wide and not 17: the text part had 22 pixels less.
                var (left, right) = FontLines.EditMargins(combo, width - 22);
                asked++;
                if (OperatingSystem.IsWindows() ? $"{left}/{right}" != row[3 + i] : charset is 128 or 129 or 134 or 136 && (left, right) != (1, 1))
                    wrong.Add($"{row[0]} {size} in {charset}, {width} wide: {row[3 + i]} in VB6, {left}/{right} here");
            }
        }
        wrong.Should().BeEmpty();
        if (OperatingSystem.IsWindows())
            asked.Should().BeGreaterThan(200);
    }

    // The margin comes from the font and the width in the form's file. Later another width leaves it, and another font takes it away.
    [AvaloniaTheory]
    [InlineData("Style = 0", 66, "", 6)]
    [InlineData("Style = 0: Enabled = 0", 66, "", 6)]
    [InlineData("Style = 1", 66, "", 6)]
    [InlineData("Style = 1: Enabled = 0", 66, "", 6)]
    [InlineData("Style = 0", 30, "c.Width = 1140", 3)]
    [InlineData("Style = 0", 66, "c.Width = 540", 6)]
    [InlineData("Style = 0", 66, "c.FontName = ~Arial~: c.FontSize = 8.25", 6)]
    [InlineData("Style = 0", 66, "c.FontSize = 18", 3)]
    public void The_margin_of_a_combo_boxs_text_is_the_one_it_was_made_with(string properties, int width, string load, int left) =>
        Show("ComboBox", width, 48, properties + ": Text = ~HI~".Replace('~', '"'), look =>
        {
            var combo = look.Find<VBComboBox>();
            var at = combo.IsEffectivelyEnabled
                ? combo.GetVisualDescendants().OfType<TextPresenter>().First().TranslatePoint(default, combo)!.Value
                : combo.GetVisualDescendants().OfType<ListRowPanel>().First().Text.TranslatePoint(default, combo)!.Value;
            at.X.Should().BeApproximately(left, OperatingSystem.IsWindows() ? 0.01 : 1.01);
        }, load.Replace('~', '"'), FontBlock("Arial", 8.25, 400));

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Windows_answers_for_a_font_that_is_not_listed(bool bold)
    {
        var font = new HexIDE.Runtime.BuiltinTypes.VBFont("Arial", 11.25, weight: bold ? 700 : 400);
        FontLines.Of(font).Should().Be(bold ? (18, 4) : (17, 3));
        if (OperatingSystem.IsWindows())
            LabelCaptionMetrics.LineOnWindows(font).Should().Be(FontLines.Of(font), "the list was read from Windows");
        FontLines.Of(new HexIDE.Runtime.BuiltinTypes.VBFont("Arial", 40)).HasValue.Should().Be(OperatingSystem.IsWindows());
        FontLines.Of(null).Should().BeNull();
    }
}
