using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class LabelCaptionLayoutTests : WindowTestFixture
{
    private const string Sentence = "The quick brown fox jumps over the lazy dog";

    private static string Form(string caption, int width, int alignment = 0, bool wordWrap = false) => $$"""
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.Label Label1
              Caption = "{{caption}}"
              Width = {{width * 15}}
              Height = 900
              Alignment = {{alignment}}
              WordWrap = {{(wordWrap ? -1 : 0)}}
              BackColor = &H00FFFFFF&
              ForeColor = &H00000000&
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private static TextBlock TextOf(Canvas canvas) => canvas.Children.OfType<VBLabel>().Single()
        .GetVisualDescendants().OfType<TextBlock>().Single();

    // VB6 SP6 native and p-code pixel measurements in #5017, 2026-12-22. Off Windows, keep the boxes away
    // from pixel boundaries, using the same word-boundary cases with the host font's whole-pixel advances.
    [AvaloniaTheory]
    [InlineData("Hello", 24, 12, "Hello")]
    [InlineData("Hello", 23, 10, "Hello")]
    [InlineData("Hello", 22, 8, "Hello")]
    [InlineData("Antidisestablishmentarianism", 40, 40, "Antidisestablishmentarianism")]
    [InlineData("a Antidisestablishmentarianism b", 40, 40, "a\nAntidisestablishmentarianism\nb")]
    [InlineData("Hello Hello", 24, 40, "Hello\nHello")]
    [InlineData("Hello-Hello", 24, 32, "Hello-Hello")]
    [InlineData(@"ab/cd\ef.gh,ij;kl", 24, 24, @"ab/cd\ef.gh,ij;kl")]
    [InlineData(Sentence, 211, 360, Sentence)]
    [InlineData(Sentence, 210, 40, "The quick brown fox jumps over the lazy\ndog", "Hello Hello", "Hello\nHello")]
    public void Fixed_size_caption_uses_the_measured_break_rule(string caption, int windowsWidth, int portableWidth,
        string expected, string? portableCaption = null, string? portableExpected = null)
    {
        var windows = OperatingSystem.IsWindows();
        var (canvas, _, _, _) = ContainerRuntimeHarness.Laid(Form(windows ? caption : portableCaption ?? caption,
            windows ? windowsWidth : portableWidth));
        var text = TextOf(canvas);
        var lines = (windows ? expected : portableExpected ?? expected).Split('\n');
        text.Text!.Split('\n', StringSplitOptions.TrimEntries).Should().Equal(lines);
        text.TextLayout.TextLines.Should().HaveCount(lines.Length);
    }

    [AvaloniaFact]
    public void Repeated_spaces_use_the_measured_line_count()
    {
        var windows = OperatingSystem.IsWindows();
        var (canvas, _, _, _) = ContainerRuntimeHarness.Laid(windows
            ? Form("The quick  brown", 46)
            : Form("a  Antidisestablishmentarianism  b", 40));
        var text = TextOf(canvas);
        text.Text!.Split('\n').Should().HaveCount(3);
        text.TextLayout.TextLines.Should().HaveCount(3);
    }

    // Leading spaces count towards the width, as autosize-on-a-label-and-a-picturebox.md measured for AutoSize. Without them
    // the two words are 51 pixels on Windows, and would share the line.
    [AvaloniaFact]
    public void Leading_spaces_take_room_on_their_line()
    {
        var (canvas, _, _, _) = ContainerRuntimeHarness.Laid(Form("  Hello Hello", 54));
        TextOf(canvas).Text.Should().Be("  Hello\nHello");
    }

    [AvaloniaFact]
    public void Overlong_word_ink_stops_at_the_labels_edge()
    {
        var (canvas, window, _, _) = ContainerRuntimeHarness.Laid(Form("Antidisestablishmentarianism", 40));
        window.SetRenderScaling(1.5);
        window.UpdateLayout();
        var label = canvas.Children.OfType<VBLabel>().Single();
        var origin = label.TranslatePoint(new Point(), window)!.Value;
        var box = PixelRect.FromRect(new Rect(origin, label.Bounds.Size), window.RenderScaling);
        var region = new PixelRect(box.X, box.Y, box.Width * 2, box.Height);
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No rendered frame");
        var pixels = new int[region.Width * region.Height];
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try { frame.CopyPixels(region, pin.AddrOfPinnedObject(), pixels.Length * 4, region.Width * 4); }
        finally { pin.Free(); }
        var ink = Enumerable.Range(0, pixels.Length).Where(i => (pixels[i] & 0xff) < 128).ToArray();
        ink.Should().NotBeEmpty();
        ink.Max(i => i % region.Width).Should().BeLessThan(box.Width);
        ink.Max(i => i / region.Width).Should().BeLessThan(box.Height / 3, "the overlong word stays on its first line");
    }

    // VB6 sizes the text from MS Sans Serif's bitmaps, and the outline font drawn for it is usually wider. On Windows
    // "Customer name" is 73 pixels in VB6 and 78 drawn, and an AutoSize Label is exactly VB6's 73.
    [AvaloniaTheory]
    [InlineData("Customer name")]
    [InlineData("Address:")]
    [InlineData("Please wait...")]
    [InlineData("Enter your &password:")]
    [InlineData("iiiiiiiiii")]
    [InlineData("mmmmmmmmmm")]
    public async Task An_autosized_caption_is_drawn_inside_its_box(string caption)
    {
        var (canvas, window, ctx, env) = ContainerRuntimeHarness.Laid(Form(caption, 10));
        await ContainerRuntimeHarness.Run(ctx, env, "Label1.AutoSize = True");
        window.UpdateLayout();
        var text = TextOf(canvas);
        text.TextLayout.WidthIncludingTrailingWhitespace.Should().BePositive();
        if (!LabelLookTests.IsAsCloseAsItGets(text))
            text.TextLayout.WidthIncludingTrailingWhitespace.Should().BeLessThanOrEqualTo(canvas.Children.OfType<VBLabel>().Single().Width + 0.01);
    }

    [AvaloniaFact]
    public void A_wrapped_line_that_only_just_fits_is_drawn_inside_its_box()
    {
        var (canvas, _, _, _) = ContainerRuntimeHarness.Laid(Form("MS Sans Serif, two lines of text that wrap",
            OperatingSystem.IsWindows() ? 169 : 180, wordWrap: true));
        var text = TextOf(canvas);
        text.TextLayout.TextLines.Should().HaveCount(2).And.OnlyContain(line => line.Width <= text.Bounds.Width + 0.01);
    }

    [AvaloniaFact]
    public void A_caption_with_room_keeps_its_letter_spacing()
    {
        var (canvas, _, _, _) = ContainerRuntimeHarness.Laid(Form("Customer name", 200));
        TextOf(canvas).LetterSpacing.Should().Be(0);
    }

    // It's 135 pixels in VB6 and cut off at the 40th, so it's drawn as long as that and shows the same letters.
    [AvaloniaFact]
    public void A_word_too_long_in_VB6_is_cut_after_the_same_letter()
    {
        var (canvas, _, _, _) = ContainerRuntimeHarness.Laid(Form("Antidisestablishmentarianism", 40));
        TextOf(canvas).TextLayout.WidthIncludingTrailingWhitespace.Should().BeLessThanOrEqualTo(135.01);
    }

    [AvaloniaTheory]
    [InlineData(1, TextAlignment.Right)]
    [InlineData(2, TextAlignment.Center)]
    public void Alignment_applies_to_each_line(int alignment, TextAlignment expected)
    {
        var (canvas, _, _, _) = ContainerRuntimeHarness.Laid(Form("Hello Bonjour", 48, alignment, wordWrap: true));
        var text = TextOf(canvas);
        // The space where the line was broken counts at the right, as in VB6.
        text.Text.Should().Be(expected == TextAlignment.Right ? "Hello \nBonjour" : "Hello\nBonjour");
        text.TextAlignment.Should().Be(expected);
        var lines = text.TextLayout.TextLines;
        lines.Should().HaveCount(2);
        foreach (var line in lines)
        {
            var remaining = text.Bounds.Width - line.WidthIncludingTrailingWhitespace;
            line.Start.Should().BeApproximately(expected == TextAlignment.Center ? remaining / 2 : remaining, 0.01);
        }
    }

    [AvaloniaFact]
    public async Task Reflow_keeps_the_access_key_and_literal_ampersand()
    {
        var (canvas, window, ctx, env) = ContainerRuntimeHarness.Laid(Form("a && &Bravo", 42));
        var access = TextOf(canvas).Should().BeOfType<AccessText>().Which;
        access.Text.Should().Be("a &\n_Bravo");
        access.ShowAccessKey.Should().BeTrue();
        access.AccessKey.Should().Be("B");

        await ContainerRuntimeHarness.Run(ctx, env, "Label1.UseMnemonic = False");
        window.UpdateLayout();
        TextOf(canvas).Text.Should().Be("a &&\n&Bravo");
    }

    [AvaloniaTheory]
    [InlineData("vbCrLf")]
    [InlineData("vbCr")]
    [InlineData("vbLf")]
    public async Task Explicit_breaks_keep_their_line_and_access_key(string separator)
    {
        var (canvas, window, ctx, env) = ContainerRuntimeHarness.Laid(Form("Caption", 250));
        await ContainerRuntimeHarness.Run(ctx, env, $"Label1.Caption = \"Hi\" & {separator} & \"&Bonjour\"");
        window.UpdateLayout();
        var text = TextOf(canvas);
        text.Text.Should().Be("Hi\n_Bonjour");
        text.TextLayout.TextLines.Should().HaveCount(2);
    }

    [AvaloniaTheory]
    [InlineData("Label1.Width = 240")]
    [InlineData("Label1.FontSize = 18")]
    public async Task Runtime_width_or_font_change_breaks_the_caption_again(string assignment)
    {
        var (canvas, window, ctx, env) = ContainerRuntimeHarness.Laid(Form("Hi Hi", 40));
        TextOf(canvas).Text.Should().Be("Hi Hi");
        await ContainerRuntimeHarness.Run(ctx, env, assignment);
        window.UpdateLayout();
        TextOf(canvas).Text.Should().Be("Hi\nHi");
    }

    [AvaloniaFact]
    public async Task Runtime_border_change_uses_the_narrower_box()
    {
        var (canvas, window, ctx, env) = ContainerRuntimeHarness.Laid(Form("x x", 60));
        await ContainerRuntimeHarness.Run(ctx, env, "Label1.AutoSize = True\r\nLabel1.AutoSize = False");
        window.UpdateLayout();
        TextOf(canvas).Text.Should().Be("x x");
        await ContainerRuntimeHarness.Run(ctx, env, "Label1.BorderStyle = 1");
        window.UpdateLayout();
        TextOf(canvas).Text.Should().Be("x\nx");
    }

    [AvaloniaFact]
    public async Task Runtime_word_wrap_change_reflows_an_autosized_caption()
    {
        var (canvas, window, ctx, env) = ContainerRuntimeHarness.Laid(Form("Hello Hello", 40));
        await ContainerRuntimeHarness.Run(ctx, env, "Label1.AutoSize = True\r\nLabel1.Width = 600");
        window.UpdateLayout();
        TextOf(canvas).Text.Should().Be("Hello Hello");
        await ContainerRuntimeHarness.Run(ctx, env, "Label1.WordWrap = True");
        window.UpdateLayout();
        TextOf(canvas).Text.Should().Be("Hello\nHello");
    }
}
