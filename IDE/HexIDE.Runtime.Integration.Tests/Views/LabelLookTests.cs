using System;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.Integration.Tests.Views;

// Where a Label's lines are and where they break (#5017), from VB6 SP6's picture of 36 Labels at 96 DPI.
public class LabelLookTests : WindowTestFixture
{
    private const string Saved = "The file could not be saved, because the disk is full. Please make some room and try again, or choose another folder.";

    private static void Show(string caption, VBFont font, double width, double height, Action<VBLabel, TextBlock> check, Action<VBLabel>? set = null)
    {
        var label = new VBLabel { Text = caption };
        AttachedProperties.SetFont(label, font);
        set?.Invoke(label);
        (label.Width, label.Height) = (width, height);
        var window = new Window { Width = 400, Height = 200, Content = new Canvas { Children = { label } } };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            check(label, label.GetVisualDescendants().OfType<TextBlock>().Single());
        }
        finally { window.Close(); }
    }

    // On Windows every row, and elsewhere those in VB6's default font, whose widths HexIDE has listed.
    [AvaloniaTheory]
    [InlineData("MS Sans Serif", 400, 190, Saved, "The file could not be saved, because|the disk is full. Please make some room|and try again, or choose another folder.")]
    [InlineData("MS Sans Serif", 700, 190, Saved, "The file could not be saved,|because the disk is full. Please|make some room and try again,|or choose another folder.")]
    [InlineData("Arial", 400, 190, Saved, "The file could not be saved, because|the disk is full. Please make some room|and try again, or choose another|folder.")]
    [InlineData("Tahoma", 400, 190, Saved, "The file could not be saved, because|the disk is full. Please make some room|and try again, or choose another|folder.")]
    [InlineData("MS Sans Serif", 400, 81, "NOTE: these measurements represent TILES, not PIXELS", "NOTE: these|measurements|represent TILES,|not PIXELS")]
    [InlineData("MS Sans Serif", 400, 281, "Note: changes will not take place until the fire is restarted.", "Note: changes will not take place until the fire is restarted.")]
    [InlineData("MS Sans Serif", 400, 169, "MS Sans Serif, two lines of text that wrap", "MS Sans Serif, two lines of text that|wrap")]
    public void Lines_break_where_VB6_breaks_them(string font, int weight, int width, string caption, string lines)
    {
        if (OperatingSystem.IsWindows() || font == "MS Sans Serif")
            Show(caption, new VBFont(font, 8.25, weight: weight), width, 60, (_, text) =>
            {
                text.Text.Should().Be(lines.Replace('|', '\n'));
                text.TextLayout.TextLines.Should().HaveCount(lines.Split('|').Length).And.OnlyContain(line => line.Width <= width + 0.05 || IsAsCloseAsItGets(text));
            });
    }

    // The first and the last row of pixels of a capital in the first line, and how high a line is.
    [AvaloniaTheory]
    [InlineData("MS Sans Serif", 8.25, 400, 10, 13)]
    [InlineData("MS Sans Serif", 12, 400, 15, 20)]
    [InlineData("MS Sans Serif", 8.25, 700, 10, 13)]
    [InlineData("Arial", 8.25, 400, 10, 14)]
    [InlineData("Arial", 9, 700, 11, 15)]
    [InlineData("Arial", 18, 400, 20, 27)]
    [InlineData("Tahoma", 8.25, 400, 10, 13)]
    [InlineData("Tahoma", 24, 400, 31, 39)]
    [InlineData("Verdana", 12, 400, 14, 18)]
    [InlineData("Times New Roman", 18, 400, 20, 27)]
    [InlineData("Courier New", 8.25, 400, 10, 14)]
    [InlineData("Segoe UI", 8.25, 400, 10, 13)]
    public void Letters_stand_where_VB6_has_them(string font, double size, int weight, int foot, int line) =>
        Show("HI\nHI", new VBFont(font, size, weight: weight), 200, 120, (label, text) =>
        {
            text.TranslatePoint(new Point(0, text.TextLayout.Baseline), label)!.Value.Y.Should().BeApproximately(foot + 1, 0.51);
            text.TextLayout.TextLines.Should().OnlyContain(each => Math.Abs(each.Height - line) < 0.01);
        });

    // As in VB6, where the lower half of the letters was missing. HexIDE left out the line.
    [AvaloniaFact]
    public void A_line_that_has_only_half_its_height_shows_that_half() =>
        Show("First\nSecond", VBFont.Default, 80, 20, (label, text) =>
        {
            text.TextLayout.TextLines.Should().HaveCount(2);
            var place = (LabelText)text.Parent!;
            place.Clip!.Bounds.Height.Should().Be(20);
            text.Bounds.Height.Should().BeGreaterThan(20);
        });

    [AvaloniaTheory]
    [InlineData("Segoe UI", 13, 1)]
    [InlineData("Segoe UI", 13, 1.5)]
    [InlineData("MS Sans Serif", 13, 1)]
    [InlineData("MS Sans Serif", 13, 1.25)]
    [InlineData("MS Sans Serif", 13, 1.5)]
    [InlineData("Arial", 14, 1.75)]
    public void The_tails_of_the_letters_show_where_the_line_fits(string font, int line, double scaling)
    {
        foreach (var lines in new[] { 1, 2 })
            Show(lines == 1 ? "gypsy judge" : "gypsy\njudge", new VBFont(font, 8.25), 100, line * lines, (label, text) =>
            {
                ((Window)TopLevel.GetTopLevel(label)!).SetRenderScaling(scaling);
                label.InvalidateMeasure();
                text.GetSelfAndVisualAncestors().OfType<Layoutable>().ToList().ForEach(each => each.InvalidateArrange());
                Dispatcher.UIThread.RunJobs();
                text.ClipToBounds.Should().BeFalse();
                ((LabelText)text.Parent!).Clip!.Bounds.Bottom.Should()
                    .BeGreaterThanOrEqualTo(CaptionLine.Tails(text, text.Bounds.Y + (lines - 1) * line, scaling) - 0.01).And.BeLessThan(line * lines + 2.1);
            });
    }

    // A Mac has Microsoft Sans Serif too, and draws a bold one no other than the plain one, so it isn't used there.
    private static bool MakesBold => OperatingSystem.IsWindows() && VBFontExtensions.IsInstalled("Microsoft Sans Serif");

    [AvaloniaTheory]
    [InlineData("MS Sans Serif")]
    [InlineData("Microsoft Sans Serif")]
    [InlineData("MS Shell Dlg")]
    [InlineData("Arial")]
    public void Bold_letters_are_heavier_and_slanted_ones_lean(string name)
    {
        byte[] Drawn(int weight, bool italic)
        {
            byte[] pixels = [];
            Show("AutoSize bold illm", new VBFont(name, 24, weight: weight, italic: italic), 400, 60, (label, _) =>
            {
                using var frame = ((Window)TopLevel.GetTopLevel(label)!).CaptureRenderedFrame()!;
                pixels = new byte[frame.PixelSize.Width * frame.PixelSize.Height * 4];
                var pin = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
                try { frame.CopyPixels(new PixelRect(frame.PixelSize), pin.AddrOfPinnedObject(), pixels.Length, frame.PixelSize.Width * 4); }
                finally { pin.Free(); }
            });
            return pixels;
        }
        static double Ink(byte[] pixels) => pixels.Where((_, at) => at % 4 == 1).Sum(green => (double)Math.Abs(green - pixels[1]));
        if (MakesBold && name != "Arial")
            foreach (var (weight, italic) in new[] { (400, false), (700, false), (400, true), (700, true) })
                new VBFont(name, 24, weight: weight, italic: italic).ToFontFamily().Name.Should().Be("Microsoft Sans Serif");
        var plain = Drawn(400, false);
        Ink(plain).Should().BeGreaterThan(0);
        Ink(Drawn(700, false)).Should().BeGreaterThan(1.15 * Ink(plain));
        Drawn(400, true).Should().NotEqual(plain);
    }

    // Windows makes MS Sans Serif's bold letters itself, and each is a pixel wider for it. Arial has its own.
    [AvaloniaFact]
    public void Bold_letters_that_Windows_makes_have_a_pixel_more()
    {
        Show("AutoSize bold", new VBFont("Arial", 8.25, weight: 700), 200, 14, (label, _) => label.LetterSpacing.Should().Be(0));
        Show("AutoSize bold", new VBFont("MS Sans Serif", 8.25), 200, 14, (label, text) =>
        {
            text.LetterSpacing.Should().Be(0);
            AttachedProperties.SetFont(label, new VBFont("MS Sans Serif", 8.25, weight: 700));
            Dispatcher.UIThread.RunJobs();
            if (!MakesBold)
                return;
            text.LetterSpacing.Should().Be(1);
            text.TextLayout.Width.Should().BeApproximately(79, 3);
            // A slanted one is as wide, in VB6 too.
            AttachedProperties.SetFont(label, new VBFont("MS Sans Serif", 8.25, weight: 700, italic: true));
            Dispatcher.UIThread.RunJobs();
            text.LetterSpacing.Should().Be(1);
            text.TextLayout.Width.Should().BeApproximately(79, 3);
            AttachedProperties.SetFont(label, VBFont.Default);
            Dispatcher.UIThread.RunJobs();
            text.LetterSpacing.Should().Be(0);
        });
    }

    /// <summary>Whether a font that's much wider than VB6's, such as DejaVu Sans, is drawn as close as its letters allow.</summary>
    internal static bool IsAsCloseAsItGets(TextBlock text) => text.TextLayout.TextLines.Any(line => LetterFit.Letters(line) > 0
        && Math.Abs(line.Width - (line.Width - text.LetterSpacing * LetterFit.Letters(line)) * (1 - LetterFit.Most)) < 0.2);

    [AvaloniaFact]
    public void Letters_are_drawn_closer_only_so_far()
    {
        static double Fit(string shown, double room)
        {
            var text = new TextBlock { Text = shown, FontSize = 20 };
            text.Measure(Size.Infinity);
            LetterFit.Apply(text, _ => room, () => text.Measure(Size.Infinity));
            return text.LetterSpacing;
        }
        Fit("Customer name", 1000).Should().Be(0);
        var text = new TextBlock { Text = "Customer name", FontSize = 20 };
        text.Measure(Size.Infinity);
        Fit("Customer name", 10).Should().BeApproximately(-text.TextLayout.Width * LetterFit.Most / 13, 0.1, "past that they'd run into each other, and the end is cut off");
        Fit("Customer name", text.TextLayout.Width - 6).Should().BeApproximately(-0.5, 0.05);
        // Arabic letters hang together.
        Fit("\u0627\u0633\u0645 \u0627\u0644\u0639\u0645\u064A\u0644", 10).Should().Be(0);
    }

    // VB6 SP6 on a Japanese Windows breaks after every full-width letter, and in no other word. Windows knows Thai's words, and HexIDE doesn't.
    [Theory]
    [InlineData("Save", "Save")]
    [InlineData("ab-cd/ef.gh", "ab-cd/ef.gh")]
    [InlineData("\u4FDD\u5B58\u3002", "\u4FDD|\u5B58|\u3002")]
    [InlineData("ABC\u65E5\u672CXY", "ABC\u65E5|\u672C|XY")]
    [InlineData("\u3055\u3044\uFF08\u5FC5\u9808\uFF09", "\u3055|\u3044|\uFF08|\u5FC5|\u9808|\uFF09")]
    [InlineData("\uD30C\uC77C", "\uD30C|\uC77C")]
    [InlineData("\uFF76\uFF80\uFF76\uFF85", "\uFF76\uFF80\uFF76\uFF85")]
    [InlineData("\u0E1C\u0E39\u0E49\u0E43\u0E0A\u0E49", "\u0E1C\u0E39\u0E49|\u0E43|\u0E0A\u0E49")]
    [InlineData("a\u0E1C\u0E39\u0E49b", "a\u0E1C\u0E39\u0E49b")]
    [InlineData("", "")]
    // Half a character, which a String made from bytes can hold.
    [InlineData("\uD800\u0301\u65E5\uDC00x", "\uD800\u0301\u65E5|\uDC00x")]
    public void A_word_without_spaces_can_be_broken(string word, string pieces) =>
        UnspacedText.Pieces(word).Should().Equal(pieces.Split('|'));

    [AvaloniaFact]
    public void Half_a_character_is_drawn_and_does_not_end_the_program()
    {
        foreach (var half in new[] { "&\uD800", "&\uDC00x", "\uD800", "\uDC00", "a\uD800\u0301 b", "\uD800\uD800 &x \uDC00" })
            foreach (var font in new[] { "MS Sans Serif", "Arial" })
                Show(half, new VBFont(font, 8.25), 30, 60, (label, text) =>
                {
                    text.TextLayout.TextLines.Should().NotBeEmpty();
                    LabelCaptionMetrics.Measure(label).Width.Should().BeGreaterThan(0);
                }, label => (label.RecognizesAccessKey, label.WordWrap) = (true, true));
    }

    // A counter in a Japanese program, in a font without those letters.
    [AvaloniaFact]
    public void A_letter_is_measured_once()
    {
        var text = string.Concat(Enumerable.Repeat("\u65E5\u672C\u8A9E\u306E", 75));
        Show(text, new VBFont("MS Sans Serif", 8.25), 200, 400, (label, _) =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 200; i++)
                LabelCaptionMetrics.Measure(label);
            // 200 times 300 letters: 50 ms each before, and well under one now.
            watch.Elapsed.TotalSeconds.Should().BeLessThan(3);
        }, label => label.WordWrap = true);
    }

    [AvaloniaTheory]
    [InlineData("Arial", 12, 700, 19)]
    [InlineData("Times New Roman", 18, 700, 26)]
    [InlineData("Times New Roman", 18, 400, 27)]
    public void A_bold_line_is_as_high_as_VB6_has_it(string font, double size, int weight, int height) =>
        Show("gypsy", new VBFont(font, size, weight: weight), 200, 40, (label, text) =>
        {
            CaptionLine.Height(label).Should().Be(height);
            text.LineHeight.Should().Be(height);
        });

    [DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr process, uint kind);

    // Windows gives a process 10,000 of them.
    [AvaloniaTheory]
    [InlineData(2)]
    [InlineData(30)]
    public void Labels_in_many_fonts_do_not_use_up_the_fonts_of_Windows(int fonts)
    {
        if (!OperatingSystem.IsWindows())
            return;
        var labels = Enumerable.Range(0, fonts).Select(i =>
        {
            var label = new VBLabel { Width = 100, Height = 20 };
            AttachedProperties.SetFont(label, new VBFont("Arial", 8 + i));
            return label;
        }).ToArray();
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        void Count(int rounds)
        {
            for (var i = 0; i < rounds; i++)
                LabelCaptionMetrics.Measure(labels[i % fonts]);
        }
        Count(100);
        var before = GetGuiResources(process.Handle, 0);
        Count(20000);
        GetGuiResources(process.Handle, 0).Should().BeLessThan(before + 100);
    }

    // A form's font, and a Frame's, isn't its menus' or its StatusBar's.
    [AvaloniaFact]
    public void Bold_letters_of_a_UserControl_leave_what_is_on_it_alone()
    {
        static string Font(int weight) =>
            $"BeginProperty Font\nName = \"MS Sans Serif\"\nSize = 8.25\nCharset = 0\nWeight = {weight}\nUnderline = 0\nItalic = 0\nStrikethrough = 0\nEndProperty\n";
        static string Child(string kind, string caption, int weight, int top, string inner = "") =>
            $"Begin VB.{kind} {caption}1\n{(kind == "PictureBox" ? "" : $"Caption = \"{caption}\"\n")}{Font(weight)}Height = 300\nLeft = 0\nTop = {top}\nWidth = 1100\n{inner}End\n";
        using var run = new UserControlKeyTests.Run(Font(700) + Child("Label", "BoldLabel", 700, 0) + Child("Label", "PlainLabel", 400, 300) + Child("CheckBox", "Check", 400, 600)
            + Child("PictureBox", "Holder", 700, 900, Child("Label", "PlainInside", 400, 0)));
        Dispatcher.UIThread.RunJobs();
        run.Faults.Should().BeEmpty();

        var control = run.Named("uc1");
        AttachedProperties.GetFont(control)!.Value.Bold.Should().BeTrue();
        control.GetVisualDescendants().OfType<TextBlock>().Where(text => text.Text is { Length: > 0 })
            .Select(text => (text.Text!, text.LetterSpacing)).Should().BeEquivalentTo([
                ("BoldLabel", MakesBold ? 1.0 : 0), ("PlainLabel", 0), ("Check", 0), ("PlainInside", 0)]);
    }

    [AvaloniaFact]
    public void Bold_letters_of_a_form_or_a_Frame_leave_what_is_on_them_alone()
    {
        const string bold = """
            BeginProperty Font
                Name = "MS Sans Serif"
                Size = 8.25
                Charset = 0
                Weight = 700
                Underline = 0
                Italic = 0
                Strikethrough = 0
            EndProperty
            """;
        var plain = bold.Replace("700", "400");
        var (canvas, window, _, _) = ContainerRuntimeHarness.Laid($$"""
            VERSION 5.00
            Object = "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0"; "MSCOMCTL.OCX"
            Begin VB.Form Form1
               {{bold}}
               ClientWidth = 6000
               ClientHeight = 4000
               Begin MSComctlLib.StatusBar Status
                  Align = 2
                  Height = 300
                  SimpleText = "ready"
                  Style = 1
                  Top = 3700
                  Width = 6000
               End
               Begin VB.Frame Frame1
                  Caption = "Frame"
                  {{bold}}
                  Left = 100
                  Top = 100
                  Width = 3000
                  Height = 2000
                  Begin VB.CheckBox Plain
                     Caption = "Plain"
                     {{plain}}
                     Left = 100
                     Top = 300
                     Width = 1500
                     Height = 300
                  End
                  Begin VB.CheckBox Bold
                     Caption = "Bold"
                     {{bold}}
                     Left = 100
                     Top = 700
                     Width = 1500
                     Height = 300
                  End
               End
               Begin VB.Menu mnuFile
                  Caption = "&File"
               End
            End
            Attribute VB_Name = "Form1"
            """);
        window.UpdateLayout();
        var spaced = window.GetVisualDescendants().OfType<Control>().Where(each => each is TextBlock or VBMenuBar or VBStatusBar)
            .Select(each => ((each as TextBlock)?.Text ?? each.GetType().Name, Avalonia.Controls.Documents.TextElement.GetLetterSpacing(each))).ToArray();
        spaced.Should().Contain(each => each.Item1 == "Plain" && each.Item2 == 0);
        if (MakesBold)
            spaced.Should().Contain(("Bold", 1.0)).And.Contain(("Frame", 1.0));
        spaced.Where(each => each.Item1 is not ("Bold" or "Frame")).Should().HaveCountGreaterThan(2).And.OnlyContain(each => each.Item2 == 0);
    }

    [AvaloniaFact]
    public void Japanese_goes_on_to_the_next_line_and_keeps_its_access_key() =>
        Show("\u65E5\u672C\u8A9E\u306E\u6587\u7AE0\u306F\u7A7A\u767D\u306A\u3057(&S)", new VBFont("MS Sans Serif", 9.75), 50, 80, (_, text) =>
        {
            var lines = text.Text!.Split('\n');
            lines.Length.Should().BeInRange(3, 5);
            string.Concat(lines).Should().Be("\u65E5\u672C\u8A9E\u306E\u6587\u7AE0\u306F\u7A7A\u767D\u306A\u3057(_S)");
            ((Avalonia.Controls.Primitives.AccessText)text).AccessKey.Should().Be("S");
            // Measured in the font they're drawn in, and so not drawn closer.
            text.LetterSpacing.Should().BeGreaterThan(-0.6);
        }, label => label.RecognizesAccessKey = true);
}
