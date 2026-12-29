using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Integration.Tests.Controls;

// Where VB6 SP6 breaks a caption that's wider than its button (#8893). The widths are the ones it was measured at, to the pixel.
public partial class CaptionAndFrameLookTests
{
    private static ContentControl Button(Look look) =>
        (ContentControl)look.Window.GetVisualDescendants().OfType<Control>().First(c => c is VBCommandButton or VBCheckBox or VBOptionButton);

    // An underscore marks the letter with the access key.
    private static string Shown(Look look) => Button(look).GetVisualDescendants().OfType<TextBlock>().Single().Text!.Replace("_", "");

    [AvaloniaTheory]
    [InlineData("CommandButton", 49, "Save file", "Save file")]
    [InlineData("CommandButton", 48, "Save file", "Save\nfile")]
    [InlineData("CommandButton", 74, "WWWWWW", "WWWWWW")]
    [InlineData("CommandButton", 73, "WWWWWW", "WWWWW\nW")]
    [InlineData("CommandButton", 60, "Save the file now", "Save the\nfile now")]
    [InlineData("CommandButton", 60, "Unpronounceablenesses", "Unpronou\nnceablene\nsses")]
    [InlineData("CommandButton", 60, "&Save the f&&ile now", "Save the\nf&ile now")]
    [InlineData("CheckBox", 61, "Save file", "Save file")]
    [InlineData("CheckBox", 60, "Save file", "Save\nfile")]
    [InlineData("OptionButton", 61, "Save file", "Save file")]
    [InlineData("OptionButton", 60, "Save file", "Save\nfile")]
    [InlineData("CheckBox", 61, "Save the file now", "Save\nthe file\nnow")]
    [InlineData("CheckBox", 61, "WWWWWWWWWW", "WWW\nWWW\nWWW\nW")]
    public void A_long_caption_breaks_where_VB6_breaks_it(string kind, int width, string caption, string lines) =>
        Show(kind, width, 41, $"Caption = \"{caption}\"", look => Shown(look).Should().Be(lines));

    // The drawn letters can be wider than VB6's, and then the last ones were cut off. What fits in VB6 fits here.
    [AvaloniaTheory]
    [InlineData("CommandButton", 193, 41, "Change Brightness using DIB Sections", 1, 185)]
    [InlineData("CommandButton", 193, 49, "Change Brightness using BitmapBits (USE THIS ONLY IN 24/32-BIT COLOR MODES)", 3, 185)]
    [InlineData("CommandButton", 113, 65, "Equalize individual colors (as selected on the right)", 3, 105)]
    [InlineData("CheckBox", 193, 41, "Change Brightness using DIB Sections", 2, 174)]
    public void The_drawn_letters_of_a_caption_stay_in_its_room(string kind, int width, int height, string caption, int lines, int room) =>
        Show(kind, width, height, $"Caption = \"{caption}\"", look =>
        {
            var text = Button(look).GetVisualDescendants().OfType<TextBlock>().Single();
            // Where Arial isn't installed, and neither is the font with its widths, the lines break by another font's.
            if (!VBFontExtensions.IsInstalled("Arial") && !VBFontExtensions.IsInstalled("Liberation Sans"))
                return;
            text.TextLayout.TextLines.Should().HaveCount(lines);
            text.TextLayout.TextLines.Max(line => line.Width).Should().BeInRange(room * 0.75, room + 0.01);
            text.LetterSpacing.Should().BeInRange(OperatingSystem.IsWindows() ? -0.6 : -2, 0);
        }, inner: """
            BeginProperty Font 
                Name = "Arial"
                Size = 8.25
                Charset = 0
                Weight = 400
                Underline = 0
                Italic = 0
                Strikethrough = 0
            EndProperty
            """);

    [AvaloniaTheory]
    [InlineData("WWWWWWWWWW", "WWWWWWWWWW")]
    [InlineData("Save the file now", "Save the\nfile now")]
    public void With_Style_1_a_word_stays_whole(string caption, string lines) =>
        Show("CheckBox", 61, 33, $"Style = 1: Caption = \"{caption}\"", look => Shown(look).Should().Be(lines));

    // Its letters can have been drawn closer before that.
    [AvaloniaFact]
    public void A_button_thats_made_narrower_than_a_word_draws_it_with_its_usual_letters() =>
        Show("CommandButton", 100, 41, "Style = 1: Caption = \"WWWWWWWWWW\"", look =>
        {
            var text = Button(look).GetVisualDescendants().OfType<TextBlock>().Single();
            text.LetterSpacing = -0.5;
            Button(look).Width = 40;
            Dispatcher.UIThread.RunJobs();
            text.LetterSpacing.Should().Be(0);
        });

    [AvaloniaTheory]
    [InlineData("c.Caption = \"First\" & vbCrLf & \"second\"", "First\nsecond")]
    [InlineData("c.Caption = \"Save the file now\": c.Width = 1500", "Save the file now")]
    [InlineData("c.Caption = \"Save the file now\": c.Width = 900", "Save the\nfile now")]
    [InlineData("c.Caption = \"Save the file now\": c.Caption = \"Save\"", "Save")]
    public void It_breaks_anew_when_code_changes_it(string load, string lines) =>
        Show("CommandButton", 100, 41, "Caption = \"a\"", look => Shown(look).Should().Be(lines), load);

    // The font's line is 13 pixels high, so two lines have 26. On a button 25 pixels high they begin one above it.
    [AvaloniaTheory]
    [InlineData("CommandButton", 41, 7)]
    [InlineData("CommandButton", 25, -1)]
    [InlineData("OptionButton", 80, 26)]
    public void The_lines_are_centred_together(string kind, int height, int top) => Show(kind, 60, height, "Caption = \"Save file now\"", look =>
    {
        Shown(look).Count(c => c == '\n').Should().BePositive();
        var text = Button(look).GetVisualDescendants().OfType<TextBlock>().Single();
        text.TextLayout.TextLines.Should().HaveCount(2).And.OnlyContain(line => line.Height == 13);
        text.TranslatePoint(new Point(0, text.TextLayout.Baseline), Button(look))!.Value.Y.Should().BeApproximately(top + 11, 0.5);
    });

    // Each of a CommandButton's lines is centred by itself. The others begin 18 pixels in.
    [AvaloniaTheory]
    [InlineData("CommandButton", true)]
    [InlineData("CheckBox", false)]
    public void Each_line_stands_where_VB6_puts_it(string kind, bool centred) => Show(kind, 80, 41, "Caption = \"\"", look =>
    {
        var text = Button(look).GetVisualDescendants().OfType<TextBlock>().Single();
        var left = text.TranslatePoint(default, Button(look))!.Value.X;
        foreach (var line in text.TextLayout.TextLines)
            (left + line.Start).Should().BeApproximately(centred ? (80 - line.Width) / 2 : 18, 1.01);
    }, "c.Caption = \"i\" & vbCrLf & \"longer\"");

    // Where Windows enlarges the screen, layout makes a line a part of a pixel higher. The caption stays in the middle.
    [AvaloniaTheory]
    [InlineData("CommandButton", "", 14)]
    [InlineData("CommandButton", "Style = 1", 13)]
    [InlineData("CheckBox", "", 14)]
    [InlineData("CheckBox", "Style = 1", 13)]
    [InlineData("OptionButton", "", 14)]
    [InlineData("OptionButton", "Style = 1", 13)]
    public void A_caption_stands_where_VB6_has_it_at_any_scaling(string kind, string properties, int less)
    {
        for (var height = 20; height < 24; height++)
            Show(kind, 97, height, $"Caption = \"Ab\": {properties}", look =>
            {
                foreach (var scaling in new[] { 1, 1.25, 1.5, 1.75, 2, 2.5 })
                {
                    look.Window.SetRenderScaling(scaling);
                    Dispatcher.UIThread.RunJobs();
                    var control = look.Window.GetLogicalDescendants().OfType<Control>().First(c => c is VBCommandButton or VBCheckBox or VBOptionButton);
                    var line = control.GetVisualDescendants().OfType<CaptionLine>().Single();
                    line.TranslatePoint(default, control)!.Value.Y.Should().BeApproximately((height - less) / 2, 0.51 / scaling, "{0} high at {1}", height, scaling);
                }
            });
    }
}
