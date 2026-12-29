using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Platform;
using Avalonia.Threading;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6, native and p-code, as recorded in #7126 and oracle PR #7166.
public class FormAlignedPictureBoxesTests
{
    private const string Menu = """
           Begin VB.Menu mnuFile
              Caption = "&File"
              Begin VB.Menu mnuExit
                 Caption = "E&xit"
              End
           End
        """;

    private static string Picture(int number, int edge, int tabIndex, int width, int height,
        int top = 0, string extra = "", int left = 0) => $"""
           Begin VB.PictureBox Picture{number}
              Align = {edge}
              TabIndex = {tabIndex}
              Left = {left}
              Top = {top}
              Width = {width}
              Height = {height}
              {extra}
           End
        """;

    private static string Form1(bool savedAtLayout) => string.Join("\n",
        Picture(3, 3, 2, 900, savedAtLayout ? 2115 : 1000, 600),
        Picture(2, 2, 1, 4560, 300, 2715),
        Picture(1, 1, 0, savedAtLayout ? 4560 : 3000, 600));

    private static string Form2() => string.Join("\n",
        Picture(1, 1, 1, 4560, 600), Picture(3, 3, 0, 900, 2115, 600), Picture(2, 2, 2, 4560, 300, 2715));

    private const string ReadBoxes = """
        DoEvents
        Form1.ReadBoxes
        """;

    // #9117 and #9119: loading the saved picture and its fitted size raises neither event.
    [AvaloniaTheory]
    [InlineData("Load Form1")]
    [InlineData("Form1.Show")]
    public void A_saved_picture_and_size_raise_nothing(string main)
    {
        var run = Run(Picture(1, 0, 0, 1575, 1215, extra: """
            AutoSize = -1
            Picture = "Form1.frx":0000
            """), main, menu: false, boxes: 1, frx: PictureLimitTests.Record(PictureBoxAutoSizeTests.Bitmap32By16()), code: """
            Private Sub Picture1_Change()
                Debug.Print "change"
            End Sub
            """, load: """Debug.Print Picture1.Width & "|" & Picture1.Height""");
        run.Log.Should().Equal(main == "Load Form1" ? ["540|300"] : ["540|300", "Form Resize|4560|3015"]);
    }

    // #9117 counted both Resizes, without recording their order. #7168 measured the top and side dimensions.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Aligning_a_box_resizes_it_and_the_side_box(bool shown)
    {
        var blocks = string.Join("\n", Picture(1, 0, 0, 1575, 600), Picture(2, 3, 1, 900, 3015));
        const string assign = """
            Debug.Print "before"
            Picture1.Align = 1
            Debug.Print "after"
            """;
        var run = Run(blocks, shown ? "Form1.Show\nForm1.Assign" : "Load Form1", load: shown ? "" : assign,
            menu: false, boxes: 2, scaling: 1.5, code: $"Public Sub Assign()\n{assign}\nEnd Sub");
        var events = run.Log.SkipWhile(line => line != "before").ToArray();
        events.Should().HaveCount(4);
        events[1..3].Should().BeEquivalentTo(new[] { "P1 Resize|4560|600", "P2 Resize|900|2415" });
        events[3].Should().Be("after");
    }

    // #922, autosize-on-a-label-and-a-picturebox.md: one Resize inside a Pixel-scale PictureBox during Load.
    [AvaloniaFact]
    public void Fitting_a_nested_box_during_Load_raises_Resize_before_Change()
    {
        var blocks = Picture(1, 0, 0, 1575, 1215, extra: $"""
            ScaleMode = 3
            Picture = "Form1.frx":0000
            {Picture(2, 0, 1, 101, 61, extra: "AutoSize = -1")}
            """);
        var run = Run(blocks, "Load Form1", load: "Set Picture2.Picture = Picture1.Picture", menu: false, boxes: 2,
            frx: PictureLimitTests.Record(PictureBoxAutoSizeTests.Bitmap32By16()), code: """
            Private Sub Picture2_Change()
                Debug.Print "change"
            End Sub
            """);
        run.Log.Should().Equal("P2 Resize|36|20", "change");
    }

    // #922, autosize-on-a-label-and-a-picturebox.md: a fit during Load on a saved top box gives two Resizes.
    [AvaloniaFact]
    public void Fitting_a_top_box_during_Load_raises_both_Resizes_before_Change()
    {
        var blocks = string.Join("\n", Picture(1, 1, 0, 12015, 1215, extra: "AutoSize = -1"),
            Picture(2, 0, 1, 1575, 1215, extra: """Picture = "Form1.frx":0000"""));
        var run = Run(blocks, "Form1.Show", load: "Set Picture1.Picture = Picture2.Picture", menu: false, boxes: 2,
            clientWidth: 12000, frx: PictureLimitTests.Record(PictureBoxAutoSizeTests.Bitmap32By16()), code: """
            Private Sub Picture1_Change()
                Debug.Print "change"
            End Sub
            """);
        run.Log.Should().Equal("P1 Resize|12000|300", "P1 Resize|12000|300", "change", "Form Resize|12000|3015");
    }

    // #922, autosize-on-a-label-and-a-picturebox.md: a fitted box raises two Resizes per BorderStyle change.
    [AvaloniaFact]
    public void Changing_a_fitted_box_border_resizes_and_refits_it()
    {
        var run = Run(Picture(1, 0, 0, 1575, 1215, extra: """
            AutoSize = -1
            Picture = "Form1.frx":0000
            """), "Load Form1", menu: false, boxes: 1, frx: PictureLimitTests.Record(PictureBoxAutoSizeTests.Bitmap32By16()),
            load: """
                Picture1.BorderStyle = 0
                Debug.Print Picture1.Width & "|" & Picture1.Height
                Picture1.BorderStyle = 1
                Debug.Print Picture1.Width & "|" & Picture1.Height
                """);
        run.Log.Select(line => line.StartsWith("P1 Resize", StringComparison.Ordinal) ? "resize" : line)
            .Should().Equal("resize", "resize", "480|240", "resize", "resize", "540|300");
    }

    // #922, oracle PR #6663: the top box fits the picture's height and spans the form.
    [AvaloniaTheory]
    [InlineData("AutoSize = -1\n      Picture = \"Form1.frx\":0000", "")]
    [InlineData("Picture = \"Form1.frx\":0000", "Picture1.AutoSize = True")]
    [InlineData("AutoSize = -1", "Set Picture1.Picture = Picture2.Picture")]
    public void AutoSize_fits_the_top_box_height_and_moves_the_box_below(string properties, string assignment)
    {
        var blocks = string.Join("\n", Picture(1, 1, 0, 12015, 1215, extra: properties),
            Picture(2, 3, 1, 900, 1800, top: 1215, extra: """Picture = "Form1.frx":0000"""));
        var run = Run(blocks, "Form1.Show", load: $$"""
            {{assignment}}
            Debug.Print "fit|" & Picture1.Width & "|" & Picture1.Height & "|" & Picture1.ScaleWidth & "|" & Picture1.ScaleHeight & "|" & Picture2.Top
            """, menu: false, boxes: 2, clientWidth: 12000, frx: PictureLimitTests.Record(PictureBoxAutoSizeTests.Bitmap32By16()));

        run.Log.Should().ContainSingle(line => line.StartsWith("fit|", StringComparison.Ordinal))
            .Which.Should().Be("fit|12000|300|11940|240|300");
    }

    // A hidden box has its fitted height when it shows, and what's below it goes where that leaves it.
    [AvaloniaFact]
    public void AutoSize_fits_a_hidden_top_box_and_it_shows_at_that_height()
    {
        var blocks = string.Join("\n", Picture(1, 1, 0, 12015, 1215, extra: """
            Visible = 0
            Picture = "Form1.frx":0000
            """), Picture(2, 3, 1, 900, 1800, top: 1215));
        var run = Run(blocks, "Form1.Show", load: """
            Picture1.AutoSize = True
            Debug.Print "hidden|" & Picture1.Width & "|" & Picture1.Height
            Picture1.Visible = True
            Debug.Print "shown|" & Picture1.Width & "|" & Picture1.Height & "|" & Picture2.Top
            """, menu: false, boxes: 2, clientWidth: 12000, frx: PictureLimitTests.Record(PictureBoxAutoSizeTests.Bitmap32By16()));

        run.Log.Where(line => line.StartsWith("hidden|", StringComparison.Ordinal) || line.StartsWith("shown|", StringComparison.Ordinal))
            .Should().Equal("hidden|12000|300", "shown|12000|300|300");
    }

    // Placing the box below raises its Resize while the top box is still being given its picture.
    // Fitting the box raises Resize, whose handler here has the last word on the picture. The box is 210 twips high for a
    // picture 10 pixels high, and only then does the handler act.
    [AvaloniaTheory]
    [InlineData("Set Picture1.Picture = LoadPicture()", "Picture1.Picture.Type", "0")]
    [InlineData("Set Picture2.Picture = LoadPicture(@x.jpg@)\nSet Picture1.Picture = Picture2.Picture", "Picture1.Picture Is Picture2.Picture", "True")]
    public void A_picture_a_Resize_handler_gives_or_clears_stays(string handler, string read, string expected)
    {
        static string Files(string code) => System.Text.RegularExpressions.Regex.Replace(code, "@(.*?)@", name => LoadPictureFileTests.Literal(
            Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "SavePicture", name.Groups[1].Value)));
        var blocks = string.Join("\n", Picture(1, 1, 0, 12015, 1215, extra: "AutoSize = -1"), Picture(2, 3, 1, 900, 1800, top: 1215));
        var run = Run(blocks, """
            Form1.Show
            Form1.Assign
            """, menu: false, boxes: 2, clientWidth: 12000, code: Files($"""
            Public Sub Assign()
                Set Picture1.Picture = LoadPicture(@x24.bmp@)
                Debug.Print "after|" & ({read}) & "|" & Picture1.Height
            End Sub
            """), picture2Resize: Files($"""
            If Picture1.Height = 210 Then
                {handler}
                Debug.Print "inside|" & ({read})
            End If
            """));

        run.Log.Where(line => line.StartsWith("inside|", StringComparison.Ordinal) || line.StartsWith("after|", StringComparison.Ordinal))
            .Should().Equal("inside|" + expected, $"after|{expected}|210");
    }

    // Only a box that isn't aligned, or is at the top, was measured (#922).
    [AvaloniaTheory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Clearing_the_picture_of_a_box_at_another_edge_is_refused(int align)
    {
        var run = Run(Picture(1, align, 0, 900, 900, extra: """
            AutoSize = -1
            Picture = "Form1.frx":0000
            """), "Form1.Show", load: "Set Picture1.Picture = Nothing", menu: false, boxes: 1, expectRefusal: true,
            frx: PictureLimitTests.Record(PictureBoxAutoSizeTests.Bitmap32By16()));

        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>();
    }

    [AvaloniaTheory]
    [InlineData(1, 1, "480|240")]
    [InlineData(1, 3, "32|16")]
    [InlineData(1.5, 1, "480|240")]
    [InlineData(1.5, 3, "32|16")]
    public void Unaligned_autosize_fits_both_sides_and_preserves_scale_units(double scaling, int scaleMode, string scale)
    {
        var run = Run(Picture(1, 0, 0, 1575, 1215, extra: $"""
            Picture = "Form1.frx":0000
            ScaleMode = {scaleMode}
            """), "Form1.Show", load: """
            Picture1.AutoSize = True
            Debug.Print "fit|" & Picture1.Width & "|" & Picture1.Height & "|" & Picture1.ScaleWidth & "|" & Picture1.ScaleHeight
            """, scaling: scaling, menu: false, boxes: 1, frx: PictureLimitTests.Record(PictureBoxAutoSizeTests.Bitmap32By16()));

        run.Log.Should().ContainSingle(line => line.StartsWith("fit|", StringComparison.Ordinal))
            .Which.Should().Be("fit|540|300|" + scale);
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Resizing_and_assigning_picture_boxes_under_a_menu(double scaling)
    {
        var run = Run(Form1(savedAtLayout: false), $$"""
            Form1.Show
            Debug.Print "Show returned"
            {{ReadBoxes}}
            Form1.Picture1.Height = 1200
            {{ReadBoxes}}
            Form1.Picture2.Visible = False
            {{ReadBoxes}}
            Form1.Width = Form1.Width + 1500
            {{ReadBoxes}}
            Form1.Height = Form1.Height + 600
            {{ReadBoxes}}
            Form1.Picture3.Width = 1500
            {{ReadBoxes}}
            Form1.Picture2.Visible = True
            {{ReadBoxes}}
            """, scaling: scaling, logActivation: true);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|2115",
            "Show returned", "Activate",
            "4560|3015", "True|0|0|4560|600", "True|0|2715|4560|300", "True|0|600|900|2115",
            "P3 Resize|900|1515", "P1 Resize|4560|1200",
            "4560|3015", "True|0|0|4560|1200", "True|0|2715|4560|300", "True|0|1200|900|1515",
            "P3 Resize|900|1815",
            "4560|3015", "True|0|0|4560|1200", "False|0|2715|4560|300", "True|0|1200|900|1815",
            "Form Resize|6060|3015", "P1 Resize|6060|1200", "P2 Resize|6060|300",
            "6060|3015", "True|0|0|6060|1200", "False|0|2715|6060|300", "True|0|1200|900|1815",
            "Form Resize|6060|3615", "P3 Resize|900|2415",
            "6060|3615", "True|0|0|6060|1200", "False|0|2715|6060|300", "True|0|1200|900|2415",
            "P3 Resize|1500|2415",
            "6060|3615", "True|0|0|6060|1200", "False|0|2715|6060|300", "True|0|1200|1500|2415",
            "P3 Resize|1500|2115",
            "6060|3615", "True|0|0|6060|1200", "True|0|3315|6060|300", "True|0|1200|1500|2115");
    }

    [AvaloniaFact]
    public void Events_follow_the_edges_with_names_file_order_and_TabIndex_permuted()
    {
        var run = Run(string.Join("\n", Picture(1, 3, 1, 900, 2115, 600),
            Picture(3, 1, 0, 4560, 600), Picture(2, 2, 2, 4560, 300, 2715)), """
            Form1.Show
            DoEvents
            Form1.Width = Form1.Width + 1500
            DoEvents
            Form1.Picture3.Height = 1200
            DoEvents
            Form1.Picture2.Height = 600
            DoEvents
            Debug.Print Form1.Picture2.Left & "|" & Form1.Picture2.Top
            """);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P3 Resize|4560|600", "P2 Resize|4560|300", "P1 Resize|900|2115",
            "Form Resize|6060|3015", "P3 Resize|6060|600", "P2 Resize|6060|300",
            "P1 Resize|900|1515", "P3 Resize|6060|1200",
            "P1 Resize|900|1215", "P2 Resize|6060|600", "0|2415");
    }

    [AvaloniaFact]
    public void Without_a_menu_increasing_height_moves_the_bottom_box_without_raising_its_Resize()
    {
        var run = Run(Form1(savedAtLayout: false), $$"""
            Form1.Show
            DoEvents
            Form1.Width = Form1.Width + 1500
            DoEvents
            Form1.Height = Form1.Height + 600
            {{ReadBoxes}}
            """, menu: false);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|2115",
            "Form Resize|6060|3015", "P1 Resize|6060|600", "P2 Resize|6060|300",
            "Form Resize|6060|3615", "P3 Resize|900|2715",
            "6060|3615", "True|0|0|6060|600", "True|0|3315|6060|300", "True|0|600|900|2715");
    }

    private const string Form5Steps = $$"""
        Form1.Show
        DoEvents
        Form1.Picture1.Visible = False
        {{ReadBoxes}}
        Form1.Width = Form1.Width + 1500
        {{ReadBoxes}}
        Form1.Height = Form1.Height + 600
        {{ReadBoxes}}
        Form1.Picture1.Visible = True
        {{ReadBoxes}}
        Form1.Picture3.Visible = False
        {{ReadBoxes}}
        Form1.Picture1.Height = 900
        {{ReadBoxes}}
        Form1.Height = Form1.Height + 600
        {{ReadBoxes}}
        Form1.Picture3.Visible = True
        {{ReadBoxes}}
        """;

    [AvaloniaFact]
    public void Hidden_top_and_left_boxes_resize_along_their_edges()
    {
        var run = Run(Form1(savedAtLayout: true), Form5Steps);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|2115",
            "P3 Resize|900|2715",
            "4560|3015", "False|0|0|4560|600", "True|0|2715|4560|300", "True|0|0|900|2715",
            "Form Resize|6060|3015", "P1 Resize|6060|600", "P2 Resize|6060|300",
            "6060|3015", "False|0|0|6060|600", "True|0|2715|6060|300", "True|0|0|900|2715",
            "Form Resize|6060|3615", "P3 Resize|900|3315",
            "6060|3615", "False|0|0|6060|600", "True|0|3315|6060|300", "True|0|0|900|3315",
            "P3 Resize|900|2715",
            "6060|3615", "True|0|0|6060|600", "True|0|3315|6060|300", "True|0|600|900|2715",
            "6060|3615", "True|0|0|6060|600", "True|0|3315|6060|300", "False|0|600|900|2715",
            "P3 Resize|900|2415", "P1 Resize|6060|900",
            "6060|3615", "True|0|0|6060|900", "True|0|3315|6060|300", "False|0|900|900|2415",
            "Form Resize|6060|4215", "P3 Resize|900|3015",
            "6060|4215", "True|0|0|6060|900", "True|0|3915|6060|300", "False|0|900|900|3015",
            "6060|4215", "True|0|0|6060|900", "True|0|3915|6060|300", "True|0|900|900|3015");
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Native_resize_dispatches_form_Resize_before_picture_box_Resizes(double scaling)
    {
        // The window size below counts the 20-DIP menu bar inside the window. On macOS a running form's menu is the system
        // menu bar (FormNativeMenu.UseSystemMenuBar), so the same size gives the client 300 twips more (#7459). Pin the
        // in-window bar; what the macOS path should read is #7463.
        var systemMenuBar = FormNativeMenu.UseSystemMenuBar;
        FormNativeMenu.UseSystemMenuBar = false;
        MDIChildRuntimeTests.Result run;
        try
        {
            run = Run(Form1(savedAtLayout: true), Form5Steps + "\nDebug.Print \"before native resize\"", scaling: scaling, input: window =>
            {
                // Form5 step 10, with 41 DIPs of height growth so 342 DIPs including the menu is whole at either scale.
                typeof(IWindowImpl).GetMethod("Resize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                    .Invoke(window.PlatformImpl, [new Size(504, 342), WindowResizeReason.User]);
                Dispatcher.UIThread.RunJobs();
                window.ExecuteSub("ReadBoxes");
            });
        }
        finally
        {
            FormNativeMenu.UseSystemMenuBar = systemMenuBar;
        }

        var beforeResize = run.Log.IndexOf("before native resize");
        beforeResize.Should().BeGreaterThanOrEqualTo(0);
        run.Log.GetRange(beforeResize, run.Log.Count - beforeResize).Should().Equal(
            "before native resize",
            "Form Resize|7560|4830", "P1 Resize|7560|900", "P2 Resize|7560|300", "P3 Resize|900|3630",
            "7560|4830", "True|0|0|7560|900", "True|0|4530|7560|300", "True|0|900|900|3630");
    }

    [AvaloniaFact]
    public void Assigning_Height_in_Form_Load_raises_the_first_layout_events_before_Show()
    {
        var run = Run(Form1(savedAtLayout: true), """
            Form1.Show
            Debug.Print "Show returned"
            DoEvents
            """, load: """
            Debug.Print "before assignment"
            Picture1.Height = 1200
            Debug.Print "after assignment"
            """);

        run.Log.Should().Equal("before assignment",
            "P1 Resize|4560|1200", "P2 Resize|4560|300", "P3 Resize|900|1515", "P1 Resize|4560|1200",
            "after assignment", "Form Resize|4560|3015", "Show returned");
    }

    // #7168, FormW and FormV: docs/vb6-fidelity-oracle/aligned-pictureboxes-on-an-ordinary-form.md.
    [AvaloniaFact]
    public void Resizing_the_form_in_Form_Load_raises_the_form_Resize_then_the_boxes_before_Show()
    {
        var run = Run(Form2(), """
            Form1.Show
            Debug.Print "Show returned"
            """, load: """
            Width = Width + 1500
            Debug.Print "assignment returned"
            ReadBoxes
            """, menu: false);

        run.Log.Should().Equal(
            "Form Resize|6060|3015", "P1 Resize|6060|600", "P2 Resize|6060|300", "P3 Resize|900|2115",
            "assignment returned",
            "6060|3015", "False|0|0|6060|600", "False|0|2715|6060|300", "False|0|600|900|2115",
            "Form Resize|6060|3015", "Show returned");
    }

    [AvaloniaFact]
    public void Hiding_a_box_in_Form_Load_raises_the_boxes_Resize_before_Show()
    {
        var run = Run(Form2(), """
            Form1.Show
            Debug.Print "Show returned"
            """, load: """
            Picture2.Visible = False
            Debug.Print "assignment returned"
            ReadBoxes
            """, menu: false);

        run.Log.Should().Equal(
            "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|2415",
            "assignment returned",
            "4560|3015", "False|0|0|4560|600", "False|0|2715|4560|300", "False|0|600|900|2415",
            "Form Resize|4560|3015", "Show returned");
    }

    // #7168, FormA, FormB and FormN: docs/vb6-fidelity-oracle/aligned-pictureboxes-on-an-ordinary-form.md.
    [AvaloniaTheory]
    [InlineData("Picture1.Width = 3000", 387, "Width")]
    [InlineData("Picture2.Width = 3000", 387)]
    [InlineData("Picture1.Left = 300", 387, "Left")]
    [InlineData("Picture2.Left = 300", 387, "Left")]
    [InlineData("Picture3.Height = 1000", 387, "Height")]
    [InlineData("Picture3.Top = 300", 387)]
    [InlineData("Picture1.Width = Form1.Picture1.Width", 387, "Width")]
    [InlineData("Picture1.Top = 300", 0)]
    [InlineData("Picture2.Top = 300", 0)]
    [InlineData("Picture3.Left = 300", 0)]
    [InlineData("Picture3.Move 120, 120", 0)]
    [InlineData("Picture1.Move 0, 0, 3000", 0)]
    [InlineData("Picture1.Move 300", 0)]
    public void Aligned_box_assignments_that_do_not_set_thickness_leave_the_layout_unchanged(
        string statement, int number, string? member = null)
    {
        var run = Run(Form2(), $"""
            Form1.Show
            DoEvents
            {ReadError("Form1." + statement, member)}
            Form1.ReadBoxes
            """, menu: false);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|2115",
            ExpectedError(number, member),
            "4560|3015", "True|0|0|4560|600", "True|0|2715|4560|300", "True|0|600|900|2115");
    }

    [AvaloniaFact]
    public void Refusing_Width_in_Form_Load_leaves_the_first_box_Resizes_for_Show()
    {
        var run = Run(Form2(), """
            Form1.Show
            Debug.Print "Show returned"
            """, load: $"""
            {ReadError("Picture1.Width = 3000", "Width")}
            ReadBoxes
            """, menu: false);

        run.Log.Should().Equal(
            ExpectedError(387, "Width"),
            "4560|3015", "False|0|0|4560|600", "False|0|2715|4560|300", "False|0|600|900|2115",
            "Form Resize|4560|3015", "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|2115",
            "Show returned");
    }

    [AvaloniaFact]
    public void Refusing_Width_on_a_loaded_form_does_not_change_the_layout()
    {
        var run = Run(Form2(), $"""
            Load Form1
            {ReadError("Form1.Picture1.Width = 3000", "Width")}
            Form1.ReadBoxes
            """, menu: false);

        run.Log.Should().Equal(
            ExpectedError(387, "Width"),
            "4560|3015", "False|0|0|4560|600", "False|0|2715|4560|300", "False|0|600|900|2115");
    }

    [AvaloniaFact]
    public void Refusing_Width_on_a_hidden_box_does_not_change_the_layout()
    {
        var run = Run(Form2(), $"""
            Form1.Show
            DoEvents
            Form1.Picture1.Visible = False
            {ReadError("Form1.Picture1.Width = 3000", "Width")}
            Form1.ReadBoxes
            """, menu: false);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|2115",
            "P3 Resize|900|2715", ExpectedError(387, "Width"),
            "4560|3015", "False|0|0|4560|600", "True|0|2715|4560|300", "True|0|0|900|2715");
    }

    [AvaloniaFact]
    public void Moving_the_top_box_sets_only_its_Height_and_raises_the_left_Resize_first()
    {
        var run = Run(Form2(), $"""
            Form1.Show
            DoEvents
            {ReadError("Form1.Picture1.Move 0, 0, 4560, 900")}
            Form1.ReadBoxes
            """, menu: false);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|2115",
            "P3 Resize|900|1815", "P1 Resize|4560|900", "0",
            "4560|3015", "True|0|0|4560|900", "True|0|2715|4560|300", "True|0|900|900|1815");
    }

    [AvaloniaFact]
    public void Moving_the_left_box_sets_only_its_Width()
    {
        var run = Run(Form2(), $"""
            Form1.Show
            DoEvents
            Form1.Picture1.Height = 900
            {ReadError("Form1.Picture3.Move 0, 600, 1500")}
            Form1.ReadBoxes
            """, menu: false);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|2115",
            "P3 Resize|900|1815", "P1 Resize|4560|900",
            "P3 Resize|1500|1815", "0",
            "4560|3015", "True|0|0|4560|900", "True|0|2715|4560|300", "True|0|900|1500|1815");
    }

    private static string ReadError(string statement, string? member = null) => $"""
        On Error Resume Next
        {statement}
        Debug.Print CStr(Err.Number){(member is null ? "" : """ & "|" & Err.Description""")}
        On Error GoTo 0
        """;

    private static string ExpectedError(int number, string? member) =>
        member is null ? number.ToString() : $"{number}|'{member}' property can't be set on this control";

    [AvaloniaFact]
    public void Form_Load_reads_the_saved_dimensions_when_the_boxes_are_already_at_layout()
    {
        var run = Run(Form2(), "Load Form1", load: "ReadBoxes");
        run.Log.Should().Equal("4560|3015", "False|0|0|4560|600", "False|0|2715|4560|300", "False|0|600|900|2115");
    }

    [AvaloniaFact]
    public void Boxes_saved_at_layout_raise_Resize_in_edge_order_on_Show_and_after_a_Height_assignment()
    {
        var run = Run(Form2(), """
            Form1.Show
            DoEvents
            Form1.Picture1.Height = 1200
            DoEvents
            Form1.ReadBoxes
            """);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|2115",
            "P3 Resize|900|1515", "P1 Resize|4560|1200",
            "4560|3015", "True|0|0|4560|1200", "True|0|2715|4560|300", "True|0|1200|900|1515");
    }

    private static string FormR() => string.Join("\n",
        Picture(3, 3, 3, 1200, 2115, 600), Picture(1, 4, 1, 900, 2115, 600, left: 3660),
        Picture(4, 2, 0, 4560, 300, 2715), Picture(2, 1, 2, 4560, 600));

    // #7168, FormR: docs/vb6-fidelity-oracle/aligned-pictureboxes-on-an-ordinary-form.md.
    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void The_right_box_follows_both_dimensions_and_resizes_last_in_edge_order(double scaling)
    {
        var run = Run(FormR(), $$"""
            Form1.Show
            {{ReadBoxes}}
            Form1.Picture2.Height = 1200
            {{ReadBoxes}}
            Form1.Picture1.Width = 1500
            {{ReadBoxes}}
            Form1.Width = Form1.Width + 1500
            {{ReadBoxes}}
            Form1.Height = Form1.Height + 600
            {{ReadBoxes}}
            """, scaling: scaling, menu: false, boxes: 4);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P2 Resize|4560|600", "P4 Resize|4560|300", "P3 Resize|1200|2115", "P1 Resize|900|2115",
            "4560|3015", "True|3660|600|900|2115", "True|0|0|4560|600", "True|0|600|1200|2115", "True|0|2715|4560|300",
            "P3 Resize|1200|1515", "P1 Resize|900|1515", "P2 Resize|4560|1200",
            "4560|3015", "True|3660|1200|900|1515", "True|0|0|4560|1200", "True|0|1200|1200|1515", "True|0|2715|4560|300",
            "P1 Resize|1500|1515",
            "4560|3015", "True|3060|1200|1500|1515", "True|0|0|4560|1200", "True|0|1200|1200|1515", "True|0|2715|4560|300",
            "Form Resize|6060|3015", "P2 Resize|6060|1200", "P4 Resize|6060|300",
            "6060|3015", "True|4560|1200|1500|1515", "True|0|0|6060|1200", "True|0|1200|1200|1515", "True|0|2715|6060|300",
            "Form Resize|6060|3615", "P3 Resize|1200|2115", "P1 Resize|1500|2115",
            "6060|3615", "True|4560|1200|1500|2115", "True|0|0|6060|1200", "True|0|1200|1200|2115", "True|0|3315|6060|300");
    }

    // #7168, FormB: docs/vb6-fidelity-oracle/aligned-pictureboxes-on-an-ordinary-form.md.
    [AvaloniaTheory]
    [InlineData("Height = 1000", 387)]
    [InlineData("Top = 300", 387, "Top")]
    [InlineData("Left = 300", 0)]
    public void Right_box_assignments_leave_its_position_and_size_unchanged(string statement, int number, string? member = null)
    {
        var run = Run(FormR(), $"""
            Form1.Show
            DoEvents
            Debug.Print "assigning"
            {ReadError("Form1.Picture1." + statement, member)}
            Form1.ReadBoxes
            """, menu: false, boxes: 4);

        var assigning = run.Log.IndexOf("assigning");
        assigning.Should().BeGreaterThanOrEqualTo(0);
        run.Log.GetRange(assigning, run.Log.Count - assigning).Should().Equal(
            "assigning", ExpectedError(number, member),
            "4560|3015", "True|3660|600|900|2115", "True|0|0|4560|600", "True|0|600|1200|2115", "True|0|2715|4560|300");
    }

    [AvaloniaFact]
    public void Align_reads_the_saved_edge_on_each_box_directly_on_the_form()
    {
        var run = Run(FormR(), """
            Form1.Show
            DoEvents
            Debug.Print Form1.Picture2.Align & "|" & Form1.Picture4.Align & "|" & Form1.Picture3.Align & "|" & Form1.Picture1.Align
            """, menu: false, boxes: 4);

        run.Log[^1].Should().Be("1|2|3|4");
    }

    // #7168, FormH: docs/vb6-fidelity-oracle/aligned-pictureboxes-on-an-ordinary-form.md.
    private static string FormH() => string.Join("\n",
        Picture(1, 1, 1, 4560, 600, extra: "Visible = 0"), Picture(3, 3, 0, 900, 2115, 600),
        Picture(2, 2, 2, 4560, 300, 2715));

    [AvaloniaFact]
    public void A_box_hidden_at_load_resizes_on_Show_and_reserves_space_only_when_made_visible()
    {
        var run = Run(FormH(), $$"""
            Form1.Show
            {{ReadBoxes}}
            Form1.Picture1.Visible = True
            {{ReadBoxes}}
            """, menu: false);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|2715",
            "4560|3015", "False|0|0|4560|600", "True|0|2715|4560|300", "True|0|0|900|2715",
            "P3 Resize|900|2115",
            "4560|3015", "True|0|0|4560|600", "True|0|2715|4560|300", "True|0|600|900|2115");
    }

    // Inferred in #7168 by applying FormV's measured first-layout rule to FormH.
    [AvaloniaFact]
    public void Showing_a_box_hidden_at_load_raises_the_first_box_Resizes_before_Form_Load_returns()
    {
        var run = Run(FormH(), """
            Form1.Show
            Debug.Print "Show returned"
            """, load: """
            Picture1.Visible = True
            Debug.Print "assignment returned"
            """, menu: false);

        run.Log.Should().Equal(
            "P1 Resize|4560|600", "P2 Resize|4560|300", "P3 Resize|900|2115", "assignment returned",
            "Form Resize|4560|3015", "Show returned");
    }

    private static string FormC() => $"""
           Begin VB.Frame Frame1
              Left = 0
              Top = 0
              Width = 3600
              Height = 1800
              TabIndex = 0
        {Picture(1, 1, 0, 2760, 600, 240, left: 120)}
        {Picture(2, 0, 1, 1200, 450, 1020, left: 300)}
           End
        """;

    // #7168, FormC: docs/vb6-fidelity-oracle/aligned-pictureboxes-on-an-ordinary-form.md.
    [AvaloniaFact]
    public void Pictures_in_a_Frame_read_Align_zero_and_keep_their_saved_positions_after_form_resize()
    {
        var run = Run(FormC(), $$"""
            Form1.Show
            DoEvents
            Debug.Print Form1.Picture1.Align & "|" & Form1.Picture2.Align
            {{ReadBoxes}}
            Form1.Width = Form1.Width + 1500
            {{ReadBoxes}}
            """, menu: false, boxes: 2);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "0|0",
            "4560|3015", "True|120|240|2760|600", "True|300|1020|1200|450",
            "Form Resize|6060|3015",
            "6060|3015", "True|120|240|2760|600", "True|300|1020|1200|450");
    }

    [AvaloniaTheory]
    [InlineData("1")]
    [InlineData("vbAlignTop")]
    public void Assigning_Align_inside_a_Frame_has_no_error_or_effect(string top)
    {
        var run = Run(FormC(), $"""
            Form1.Show
            DoEvents
            {ReadError("Form1.Picture2.Align = " + top)}
            Debug.Print CStr(Form1.Picture2.Align)
            """, menu: false, boxes: 2);

        run.Log.Should().Equal("Form Resize|4560|3015", "0", "0");
    }

    // Inferred in #7168: the Frame's box is unaligned, so it does not take part in the form's layout.
    [AvaloniaFact]
    public void A_picture_in_a_Frame_does_not_stop_a_top_box_from_following_its_form()
    {
        var run = Run(FormC() + "\n" + Picture(3, 1, 1, 4560, 600), $$"""
            Form1.Show
            {{ReadBoxes}}
            Form1.Width = Form1.Width + 1500
            {{ReadBoxes}}
            """, menu: false);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P3 Resize|4560|600",
            "4560|3015", "True|120|240|2760|600", "True|300|1020|1200|450", "True|0|0|4560|600",
            "Form Resize|6060|3015", "P3 Resize|6060|600",
            "6060|3015", "True|120|240|2760|600", "True|300|1020|1200|450", "True|0|0|6060|600");
    }

    private static string FormE(string middleBoxExtra = "") => string.Join("\n",
        Picture(2, 1, 2, 4560, 450, 600, extra: middleBoxExtra),
        Picture(3, 1, 0, 4560, 600),
        Picture(1, 1, 1, 4560, 300, 1050),
        Picture(4, 3, 3, 900, 1665, 1350));

    private static string FormS() => string.Join("\n",
        Picture(1, 1, 2, 4560, 600, 300),
        Picture(3, 1, 0, 4560, 450, 900),
        Picture(2, 1, 1, 4560, 300),
        Picture(5, 2, 3, 4560, 450, 2265),
        Picture(4, 2, 4, 4560, 300, 2715),
        Picture(7, 3, 5, 900, 915, 1350, left: 600),
        Picture(6, 3, 6, 600, 915, 1350));

    private static readonly string[] FormSShow =
    [
        "Form Resize|4560|3015", "P2 Resize|4560|300", "P1 Resize|4560|600", "P3 Resize|4560|450",
        "P4 Resize|4560|300", "P5 Resize|4560|450", "P6 Resize|600|915", "P7 Resize|900|915",
    ];

    // #7168, FormE and FormS: docs/vb6-fidelity-oracle/aligned-pictureboxes-on-an-ordinary-form.md, "Several boxes on one edge".
    [AvaloniaFact]
    public void Shared_top_boxes_stack_by_saved_position_and_close_the_gap_when_one_is_hidden()
    {
        var run = Run(FormE(), $$"""
            Form1.Show
            {{ReadBoxes}}
            Form1.Picture2.Visible = False
            {{ReadBoxes}}
            Form1.Picture1.Height = 900
            {{ReadBoxes}}
            """, menu: false, boxes: 4);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P3 Resize|4560|600", "P2 Resize|4560|450", "P1 Resize|4560|300", "P4 Resize|900|1665",
            "4560|3015", "True|0|1050|4560|300", "True|0|600|4560|450", "True|0|0|4560|600", "True|0|1350|900|1665",
            "P4 Resize|900|2115",
            "4560|3015", "True|0|600|4560|300", "False|0|600|4560|450", "True|0|0|4560|600", "True|0|900|900|2115",
            "P4 Resize|900|1515", "P1 Resize|4560|900",
            "4560|3015", "True|0|600|4560|900", "False|0|600|4560|450", "True|0|0|4560|600", "True|0|1500|900|1515");
    }

    [AvaloniaFact]
    public void Showing_a_hidden_box_on_a_shared_top_edge_refuses()
    {
        var run = Run(FormE(), """
            Form1.Show
            DoEvents
            Form1.Picture2.Visible = False
            Debug.Print "before show"
            Form1.Picture2.Visible = True
            Debug.Print "after show"
            """, menu: false, boxes: 4, expectRefusal: true);

        AssertSharedEdgeRefusal(run);
        run.Log.Should().EndWith(["P4 Resize|900|2115", "before show"]);
    }

    // Inferred in #7168: Visible = True on a box already showing re-shows nothing, so it neither refuses nor moves a box.
    [AvaloniaFact]
    public void Showing_a_visible_box_on_a_shared_edge_changes_nothing()
    {
        var run = Run(FormE(), $$"""
            Form1.Show
            DoEvents
            Debug.Print "assigning"
            Form1.Picture2.Visible = True
            {{ReadBoxes}}
            """, menu: false, boxes: 4);

        var assigning = run.Log.IndexOf("assigning");
        assigning.Should().BeGreaterThanOrEqualTo(0);
        run.Log.GetRange(assigning, run.Log.Count - assigning).Should().Equal(
            "assigning",
            "4560|3015", "True|0|1050|4560|300", "True|0|600|4560|450", "True|0|0|4560|600", "True|0|1350|900|1665");
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Shared_top_bottom_and_left_edges_stack_by_saved_position_on_show_and_resize(double scaling)
    {
        var run = Run(FormS(), $$"""
            Form1.Show
            {{ReadBoxes}}
            Form1.Height = Form1.Height + 600
            {{ReadBoxes}}
            Form1.Picture1.Visible = False
            {{ReadBoxes}}
            """, menu: false, boxes: 7, scaling: scaling);

        run.Log.Should().Equal([
            .. FormSShow,
            "4560|3015", "True|0|300|4560|600", "True|0|0|4560|300", "True|0|900|4560|450",
            "True|0|2715|4560|300", "True|0|2265|4560|450", "True|0|1350|600|915", "True|600|1350|900|915",
            "Form Resize|4560|3615", "P6 Resize|600|1515", "P7 Resize|900|1515",
            "4560|3615", "True|0|300|4560|600", "True|0|0|4560|300", "True|0|900|4560|450",
            "True|0|3315|4560|300", "True|0|2865|4560|450", "True|0|1350|600|1515", "True|600|1350|900|1515",
            "P6 Resize|600|2115", "P7 Resize|900|2115",
            "4560|3615", "False|0|300|4560|600", "True|0|0|4560|300", "True|0|300|4560|450",
            "True|0|3315|4560|300", "True|0|2865|4560|450", "True|0|750|600|2115", "True|600|750|900|2115"]);
    }

    [AvaloniaFact]
    public void A_hidden_outer_left_box_resizes_after_the_visible_box_and_cannot_be_shown_again()
    {
        var run = Run(FormS(), """
            Form1.Show
            DoEvents
            Form1.Picture6.Visible = False
            Debug.Print Form1.Picture6.Left & "|" & Form1.Picture6.Top & "|" & Form1.Picture7.Left
            Form1.Height = Form1.Height + 600
            DoEvents
            Debug.Print Form1.Picture4.Top & "|" & Form1.Picture5.Top
            Form1.Picture6.Visible = True
            Debug.Print "after show"
            """, menu: false, boxes: 7, expectRefusal: true);

        AssertSharedEdgeRefusal(run);
        run.Log.Should().Equal([
            .. FormSShow, "0|1350|0", "Form Resize|4560|3615", "P7 Resize|900|1515", "P6 Resize|600|1515", "3315|2865"]);
    }

    [AvaloniaFact]
    public void Hiding_an_outer_bottom_box_moves_the_inner_box_and_showing_it_again_refuses()
    {
        var run = Run(FormS(), """
            Form1.Show
            DoEvents
            Form1.Height = Form1.Height + 600
            DoEvents
            Form1.Picture4.Visible = False
            Debug.Print Form1.Picture4.Top & "|" & Form1.Picture5.Top
            Form1.Picture4.Visible = True
            Debug.Print "after show"
            """, menu: false, boxes: 7, expectRefusal: true);

        AssertSharedEdgeRefusal(run);
        run.Log.Should().Equal([
            .. FormSShow, "Form Resize|4560|3615", "P6 Resize|600|1515", "P7 Resize|900|1515",
            "P6 Resize|600|1815", "P7 Resize|900|1815", "3315|3165"]);
    }

    [AvaloniaTheory]
    [InlineData("Picture3.Top = 0")]
    [InlineData("Picture7.Left = 0")]
    [InlineData("Picture3.Move 0, 0")]
    public void Moving_a_box_across_a_shared_edge_refuses_at_the_statement(string statement)
    {
        var run = Run(FormS(), $"""
            Form1.Show
            DoEvents
            Debug.Print "before move"
            Form1.{statement}
            Debug.Print "after move"
            """, menu: false, boxes: 7, expectRefusal: true);

        AssertSharedEdgeRefusal(run);
        run.Log.Should().Equal([.. FormSShow, "before move"]);
    }

    // Inferred in #7168 from the Width assignment on a top box alone at its edge.
    [AvaloniaFact]
    public void Setting_width_on_a_shared_top_edge_raises_387()
    {
        var run = Run(FormS(), $"""
            Form1.Show
            DoEvents
            {ReadError("Form1.Picture1.Width = 3000", "Width")}
            Debug.Print CStr(Form1.Picture1.Width)
            """, menu: false, boxes: 7);

        run.Log.Should().Equal([.. FormSShow, ExpectedError(387, "Width"), "4560"]);
    }

    // Inferred in #7168 from #7267's MDI rows and the measured box hidden at load in FormH.
    [AvaloniaFact]
    public void A_box_saved_hidden_on_a_shared_edge_takes_no_space()
    {
        var run = Run(FormE(middleBoxExtra: "Visible = 0"), $$"""
            Form1.Show
            {{ReadBoxes}}
            """, menu: false, boxes: 4);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P3 Resize|4560|600", "P1 Resize|4560|300", "P2 Resize|4560|450", "P4 Resize|900|2115",
            "4560|3015", "True|0|600|4560|300", "False|0|600|4560|450", "True|0|0|4560|600", "True|0|900|900|2115");
    }

    // Inferred in #7168 by mirroring FormS's measured left pair.
    [AvaloniaFact]
    public void Shared_right_boxes_stack_from_the_right_edge()
    {
        var run = Run(string.Join("\n",
            Picture(1, 4, 0, 900, 3015, left: 3060), Picture(2, 4, 1, 600, 3015, left: 3960)), $$"""
            Form1.Show
            {{ReadBoxes}}
            Form1.Width = Form1.Width + 1500
            {{ReadBoxes}}
            """, menu: false, boxes: 2);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "P2 Resize|600|3015", "P1 Resize|900|3015",
            "4560|3015", "True|3060|0|900|3015", "True|3960|0|600|3015",
            "Form Resize|6060|3015",
            "6060|3015", "True|4560|0|900|3015", "True|5460|0|600|3015");
    }

    // #7168's FormS reads each PictureBox's Align along with its bounds.
    [AvaloniaFact]
    public void Boxes_on_shared_edges_read_their_saved_Align()
    {
        var run = Run(FormS(), """
            Form1.Show
            DoEvents
            With Form1
                Debug.Print .Picture1.Align & "|" & .Picture2.Align & "|" & .Picture3.Align & "|" & .Picture4.Align & "|" & .Picture5.Align & "|" & .Picture6.Align & "|" & .Picture7.Align
            End With
            """, menu: false, boxes: 7);

        run.Log.Should().EndWith("1|1|1|2|2|3|3");
    }

    // #7168 leaves ties at their saved placement.
    [AvaloniaFact]
    public void Two_boxes_tied_at_the_same_saved_edge_keep_their_placement()
    {
        var run = Run(string.Join("\n",
            Picture(1, 2, 0, 900, 301, 2714), Picture(2, 2, 1, 1200, 600, 2415)), $$"""
            Form1.Show
            {{ReadBoxes}}
            Form1.Height = Form1.Height + 600
            {{ReadBoxes}}
            """, menu: false, boxes: 2);

        run.Log.Should().Equal(
            "Form Resize|4560|3015", "4560|3015", "True|0|2714|900|301", "True|0|2415|1200|600",
            "Form Resize|4560|3615", "4560|3615", "True|0|2714|900|301", "True|0|2415|1200|600");
    }

    private static void AssertSharedEdgeRefusal(MDIChildRuntimeTests.Result run) =>
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain("#7168");

    [AvaloniaTheory]
    [InlineData(3, """
           Begin MSComctlLib.StatusBar StatusBar1
              Left = 0
              Top = 2715
              Width = 4560
              Height = 300
           End
        """)]
    public void Unmeasured_shapes_keep_saved_placement_after_form_resize(int align, string companion)
    {
        var run = Run(Picture(1, align, 0, 900, 1000, 120) + "\n" + companion, """
            Form1.Show
            DoEvents
            Form1.Height = Form1.Height + 600
            DoEvents
            Debug.Print Form1.Picture1.Left & "|" & Form1.Picture1.Top & "|" & Form1.Picture1.Width & "|" & Form1.Picture1.Height
            """, boxes: 1);
        run.Log.Should().Equal("Form Resize|4560|3015", "Form Resize|4560|3615", "0|120|900|1000");
    }

    private static MDIChildRuntimeTests.Result Run(string blocks, string main, string load = "", double scaling = 1,
        bool menu = true, bool logActivation = false, int boxes = 3, Action<VBFormRuntime>? input = null,
        bool expectRefusal = false, int clientWidth = 4560, byte[]? frx = null, string code = "", string picture2Resize = "")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { StartsAtSubMain = true };
        var handlers = new List<string> { code };
        var reads = new List<string>();
        for (var i = 1; i <= boxes; i++)
        {
            handlers.Add($"""
                Private Sub Picture{i}_Resize()
                    Debug.Print "P{i} Resize|" & Picture{i}.Width & "|" & Picture{i}.Height
                    {(i == 2 ? picture2Resize : "")}
                End Sub
                """);
            reads.Add($"""
                Debug.Print Picture{i}.Visible & "|" & Picture{i}.Left & "|" & Picture{i}.Top & "|" & Picture{i}.Width & "|" & Picture{i}.Height
                """);
        }
        var source = $"""
            VERSION 5.00
            Begin VB.Form Form1
               ClientWidth = {clientWidth}
               ClientHeight = 3015
            {blocks}
            {(menu ? Menu : "")}
            End
            Attribute VB_Name = "Form1"

            Private Sub Form_Load()
                {load}
            End Sub

            Private Sub Form_Resize()
                Debug.Print "Form Resize|" & ScaleWidth & "|" & ScaleHeight
            End Sub

            Private Sub Form_Activate()
                {(logActivation ? """Debug.Print "Activate" """ : "")}
            End Sub

            Public Sub ReadBoxes()
                Debug.Print ScaleWidth & "|" & ScaleHeight
                {string.Join("\n", reads)}
            End Sub

            {string.Join("\n", handlers)}
            """;
        source = source.ReplaceLineEndings("\r\n");
        project.AddForm(new FormDeserializer().Deserialize(project, source, new Sink(),
            frxBlobs: frx is null ? null : FrxDeserializer.Read(frx, source))!);
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode(("Sub Main()\n" + main + "\nEnd Sub\n").ReplaceLineEndings("\r\n"));
        project.AddModule(module);

        var run = new MDIChildRuntimeTests.Result([], []);
        var owner = new Window();
        VBFormRuntime? window = null;
        var program = new VBProgram(project, new VBWindowContext(new StandaloneStandardLib(owner, "")), null, definition =>
        {
            window = (VBFormRuntime)VBLoader.OpenWindow(definition);
            window.SetRenderScaling(scaling);
            return window;
        });
        void Faulted(VBWindowContext _, Exception error) => run.Errors.Add(error);
        void RuntimeError(VBWindowContext _, VBRunTimeException error) => run.Errors.Add(error);
        void CompileError(VBWindowContext _, VBCompileErrorException error) => run.Errors.Add(error);
        VBDebugConsole.Output += run.Log.Add;
        VBWindowContext.Faulted += Faulted;
        VBWindowContext.RunTimeError += RuntimeError;
        VBWindowContext.CompileError += CompileError;
        try
        {
            var task = program.RunMainAsync();
            Dispatcher.UIThread.RunJobs();
            task.IsCompleted.Should().BeTrue("the dispatcher has completed Sub Main");
            task.GetAwaiter().GetResult();
            if (!expectRefusal)
                run.Errors.Should().BeEmpty();
            if (input is not null)
            {
                window.Should().NotBeNull();
                window!.UpdateLayout();
                input(window);
                run.Errors.Should().BeEmpty();
            }
        }
        catch (NotImplementedException error) when (expectRefusal)
        {
            run.Errors.Add(error);
        }
        finally
        {
            program.Abandon();
            owner.Close();
            Dispatcher.UIThread.RunJobs();
            VBDebugConsole.Output -= run.Log.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= RuntimeError;
            VBWindowContext.CompileError -= CompileError;
        }

        return run;
    }

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new InvalidOperationException(message);
    }
}
