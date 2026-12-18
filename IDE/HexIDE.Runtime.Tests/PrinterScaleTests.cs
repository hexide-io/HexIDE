namespace HexIDE.Runtime.Tests;

// #7107, oracle PRs #7240, #7328 and #7374: VB6 SP6, native and p-code, Microsoft Print to PDF on A4.
public partial class PrinterPrintTests
{
    [Theory]
    [InlineData(0, "11906", "16838")]
    [InlineData(2, "595.3", "841.9")]
    [InlineData(3, "4960.833", "7015.833")]
    [InlineData(4, "99.21667", "70.15833")]
    [InlineData(5, "8.268056", "11.69306")]
    [InlineData(6, "210.0088", "297.0039")]
    [InlineData(7, "21.00088", "29.70039")]
    [InlineData(1, "11906", "16838")]
    public async Task Scale_mode_sets_the_page_extents(int mode, string width, string height)
    {
        await RunWithDevice($"""
            Printer.ScaleMode = 1
            Printer.ScaleMode = {mode}
            Debug.Print Printer.ScaleMode, CStr(Printer.ScaleWidth), CStr(Printer.ScaleHeight)
            """);
        AssertDebugLog([new(mode), width, height]);
    }

    [Theory]
    [InlineData("Printer.ScaleMode = 3", "4960.833", "7015.833")]
    [InlineData("Printer.Scale (0, 0)-(100, 100)", "100", "100")]
    public async Task Switching_to_mode_zero_keeps_the_current_units(string setup, string width, string height)
    {
        await RunWithDevice($"""
            {setup}
            Printer.ScaleMode = 0
            Debug.Print CStr(Printer.ScaleWidth), CStr(Printer.ScaleHeight)
            """);
        AssertDebugLog([width, height]);
    }

    [Fact]
    public async Task A_sheet_change_keeps_the_scale_unit()
    {
        await RunWithDevice("""
            Printer.ScaleMode = 3
            Printer.ScaleWidth = 1000
            Printer.Orientation = 2
            Printer.PaperSize = 1
            Debug.Print CStr(Printer.ScaleWidth), CStr(Printer.ScaleHeight)
            """);
        AssertDebugLog(["1330.422", "5100"]);
    }

    [Theory]
    [InlineData("Printer.ScaleMode = 32768", "Printer.ScaleMode = 3", 6, 3)]
    [InlineData("Printer.Scale (0, 0)-(0, 100)", "Printer.ScaleMode = 1", 11, 1)]
    [InlineData("Printer.Scale", "Printer.ScaleMode = 3", 0, 1)]
    public async Task Scale_mode_after_a_scale_statement_or_overflow(string statement, string setup, int error, int mode)
    {
        await RunWithDevice($"""
            {setup}
            On Error Resume Next
            {statement}
            Debug.Print Err.Number, Printer.ScaleMode
            """);
        AssertDebugLog([new((long)error), new(mode)]);
    }

    [Theory]
    [InlineData("ScaleWidth", "0", 380, "11906", "16838")]
    [InlineData("ScaleHeight", "0", 380, "11906", "16838")]
    [InlineData("ScaleWidth", "-1000", 0, "-1000", "16838")]
    public async Task An_extent_write_switches_to_user_mode(string member, string value, int error, string width, string height)
    {
        await RunWithDevice($"""
            On Error Resume Next
            Printer.{member} = {value}
            Debug.Print Err.Number, Printer.ScaleMode, CStr(Printer.ScaleWidth), CStr(Printer.ScaleHeight)
            """);
        AssertDebugLog([new((long)error), new(0), width, height]);
    }

    [Fact]
    public async Task Moving_the_origin_changes_the_position_read_back()
    {
        await RunWithDevice("""
            Printer.CurrentX = 0
            Printer.ScaleLeft = 100
            Debug.Print Printer.ScaleMode, CStr(Printer.ScaleLeft), CStr(Printer.ScaleWidth), CStr(Printer.CurrentX)
            """);
        AssertDebugLog([new(0), "100", "11906", "100"]);
    }

    [Theory]
    [InlineData(1, "29.7", "1433.7", "30", "1434", 134f, "1435")]
    [InlineData(3, "12.375", "597.375", "12.5", "597.5", (float)(134 / (double)2.4f), "597.9166")]
    public async Task A_written_position_becomes_whole_twips_before_placement(int mode, string x, string y,
        string pendingX, string pendingY, float printedX, string printedY)
    {
        var output = new RecordingOutput();
        // The twips row also runs on the base's initial scale, without requiring the new ScaleMode setter.
        var setup = mode == 1 ? "" : "Printer.ScaleMode = 3";
        await RunWithDevice($"""
            Printer.FontSize = 10
            {setup}
            Printer.CurrentX = {x}
            Printer.CurrentY = {y}
            Debug.Print CStr(Printer.CurrentX), CStr(Printer.CurrentY)
            Printer.Print "x";
            Debug.Print Printer.CurrentX, CStr(Printer.CurrentY)
            Printer.EndDoc
            """, output);
        AssertDebugLog([pendingX, pendingY, new(printedX), printedY]);
        debug[2].Value.Should().BeOfType<float>().Which.Should().Be(printedX);
        var run = output.Jobs.Single().Pages.Single().Runs.Single();
        run.X.Should().Be((float)(13 * 0.12));
        run.Baseline.Should().Be((float)((598 + 75) * 0.12));
    }

    [Fact]
    public async Task Pixel_units_use_the_Single_pixel_size_for_metrics_and_positions()
    {
        await RunWithDevice("""
            Printer.FontSize = 10
            Printer.ScaleMode = 3
            Debug.Print Printer.TextWidth("x"), Printer.TextHeight("W")
            Printer.CurrentX = 602.9166
            Debug.Print CStr(Printer.CurrentX)
            """);
        var width = (float)(103 / (double)2.4f);
        var height = (float)(226 / (double)2.4f);
        AssertDebugLog([new(width), new(height), "602.9166"]);
        debug[0].Value.Should().BeOfType<float>().Which.Should().Be(width);
        debug[1].Value.Should().BeOfType<float>().Which.Should().Be(height);
    }

    [Fact]
    public async Task Inch_positions_and_text_metrics_use_twips_over_1440()
    {
        await RunWithDevice("""
            Printer.FontSize = 10
            Printer.ScaleMode = 5
            Printer.CurrentX = 0.020625
            Printer.CurrentY = 0.995625
            Debug.Print CStr(Printer.CurrentX), CStr(Printer.CurrentY), Printer.TextWidth("x")
            """);
        AssertDebugLog(["2.083333E-02", "0.9958333", new((float)(103 / 1440.0))]);
    }

    [Theory]
    [InlineData("CurrentX", "0.932303", "0.9323031")]
    [InlineData("CurrentX", "0.9407021", "0.9407022")]
    [InlineData("CurrentX", "0.9575004", "0.9575005")]
    [InlineData("CurrentY", "5.944887", "5.944886")]
    [InlineData("CurrentY", "5.950826", "5.950825")]
    [InlineData("CurrentY", "5.956765", "5.956764")]
    [InlineData("CurrentX", "0.2494541", "0.2519738")]
    [InlineData("CurrentY", "8.514669", "8.516451")]
    public async Task User_scale_positions_use_a_Single_unit(string member, string value, string expected)
    {
        await RunWithDevice($"""
            Printer.Scale (0, 0)-(100, 100)
            Printer.{member} = {value}
            Debug.Print CStr(Printer.{member})
            """);
        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task User_scale_positions_include_the_origin()
    {
        await RunWithDevice("""
            Printer.Scale (100, 100)-(200, 200)
            Printer.CurrentX = 0
            Printer.CurrentY = 0
            Debug.Print CStr(Printer.CurrentX), CStr(Printer.CurrentY)
            Printer.CurrentX = 100.2495
            Debug.Print CStr(Printer.CurrentX)
            """);
        AssertDebugLog(["-2.050568E-06", "2.899877E-06", "100.252"]);
    }

    [Fact]
    public async Task A_flipped_vertical_scale_still_prints_down_the_page()
    {
        var output = new RecordingOutput();
        await RunWithDevice("""
            Printer.FontSize = 10
            Printer.Scale (0, 100)-(100, 0)
            Debug.Print CStr(Printer.ScaleTop), CStr(Printer.ScaleHeight)
            Printer.CurrentX = 10
            Printer.CurrentY = 90
            Debug.Print CStr(Printer.CurrentX), CStr(Printer.CurrentY), Printer.TextHeight("W")
            Printer.Print "x"
            Debug.Print Printer.CurrentY
            Printer.EndDoc
            """, output);
        var unit = (double)(float)(16838 / -100.0);
        // 1684 twips place the line at pixel 702. A 94-pixel line ends at pixel 796, or 1910 whole twips.
        AssertDebugLog(["100", "-100", "10.00336", "89.99881", new((float)(226 / unit)), new((float)(100 + 1910 / unit))]);
        output.Jobs.Single().Pages.Single().Runs.Single().Text.Should().Be("x");
    }

    [Theory]
    [InlineData("NewPage", "-2.050568E-06", "2.899877E-06")]
    [InlineData("EndDoc", "-2.050568E-06", "2.899877E-06")]
    public async Task Document_commands_read_positions_through_the_scale(string method, string x, string y)
    {
        await RunWithDevice($"""
            Printer.Print "a";
            Printer.Scale (100, 100)-(200, 200)
            Printer.CurrentX = 150
            Printer.{method}
            Debug.Print CStr(Printer.CurrentX), CStr(Printer.CurrentY)
            """, new RecordingOutput());
        AssertDebugLog([x, y]);
    }

    [Fact]
    public async Task KillDoc_keeps_the_position_in_a_user_scale()
    {
        await RunWithDevice("""
            Printer.Print "a";
            Printer.Scale (100, 100)-(200, 200)
            Printer.CurrentX = 150
            Printer.KillDoc
            Debug.Print CStr(Printer.CurrentX)
            """, new RecordingOutput());
        AssertDebugLog(["150"]);
    }

    [Fact]
    public async Task A_vertical_origin_survives_print_and_sets_the_new_page_position()
    {
        await RunWithDevice("""
            Printer.FontSize = 10
            Printer.Scale (0, 100)-(100, 200)
            Printer.CurrentY = 150
            Printer.Print "a"
            Debug.Print CStr(Printer.CurrentX), Printer.CurrentY
            Printer.NewPage
            Debug.Print CStr(Printer.CurrentY)
            """, new RecordingOutput());
        AssertDebugLog(["0", new((float)(100 + 8645 / (double)(float)168.38)), "2.899877E-06"]);
    }

    [Fact]
    public async Task A_page_break_keeps_CurrentX()
    {
        // 16615 whole twips put the line at pixel 6923, and its 94 pixels cross the 7016-pixel page. 1440 twips are 600
        // pixels across.
        var output = new RecordingOutput();
        await RunWithDevice("""
            Printer.FontSize = 10
            Printer.CurrentX = 1440
            Printer.CurrentY = 16615.2
            Printer.Print "abc";
            Debug.Print Printer.CurrentY, Printer.Page
            Printer.EndDoc
            """, output);
        AssertDebugLog([new(0f), new(2)]);
        var pages = output.Jobs.Single().Pages;
        pages.Should().HaveCount(2);
        pages[0].Runs.Should().BeEmpty();
        var run = pages[1].Runs.Single();
        run.X.Should().Be(72f);
        run.Baseline.Should().Be(9f);
    }

    [Fact]
    public async Task In_a_flipped_scale_a_page_break_goes_to_the_top_and_NewPage_to_the_bottom()
    {
        // CurrentY 0.5 is 16754 twips down, pixel 6981, so the first line doesn't fit. CurrentX 10 is 1191 twips, pixel
        // 496. NewPage and EndDoc go to 0 units, the bottom edge, so the next line doesn't fit either.
        var output = new RecordingOutput();
        await RunWithDevice("""
            Printer.FontSize = 10
            Printer.Scale (0, 100)-(100, 0)
            Printer.CurrentX = 10
            Printer.CurrentY = 0.5
            Printer.Print "abc";
            Debug.Print CStr(Printer.CurrentY), Printer.Page
            Printer.NewPage
            Debug.Print CStr(Printer.CurrentY)
            Printer.Print "x";
            Debug.Print CStr(Printer.CurrentY), Printer.Page
            Printer.EndDoc
            Printer.Print "y";
            Debug.Print CStr(Printer.CurrentY), Printer.Page
            Printer.EndDoc
            """, output);
        AssertDebugLog(["100", new(2), "2.899877E-06", "100", new(4), "100", new(2)]);
        output.Jobs.Should().HaveCount(2);
        var first = output.Jobs[0].Pages;
        first.Should().HaveCount(4);
        first[0].Runs.Should().BeEmpty();
        first[2].Runs.Should().BeEmpty();
        var line = first[1].Runs.Single();
        line.Text.Should().Be("abc");
        line.X.Should().Be((float)(496 * 0.12));
        line.Baseline.Should().Be(9f);
        var x = first[3].Runs.Single();
        x.Text.Should().Be("x");
        x.X.Should().Be(0f);
        x.Baseline.Should().Be(9f);
        var second = output.Jobs[1].Pages;
        second.Should().HaveCount(2);
        second[0].Runs.Should().BeEmpty();
        second[1].Runs.Single().Text.Should().Be("y");
    }

    [Fact]
    public async Task Below_a_vertical_origin_a_page_break_still_goes_to_the_top()
    {
        // CurrentY 199 is 16670 twips down, pixel 6946. The line ends 94 pixels, 226 twips, below the next page's top.
        var output = new RecordingOutput();
        await RunWithDevice("""
            Printer.FontSize = 10
            Printer.Scale (0, 100)-(100, 200)
            Printer.CurrentX = 10
            Printer.CurrentY = 199
            Printer.Print "abc"
            Debug.Print Printer.CurrentY, Printer.Page
            Printer.EndDoc
            """, output);
        AssertDebugLog([new((float)(100 + 226 / (double)(float)168.38)), new(2)]);
        var pages = output.Jobs.Single().Pages;
        pages.Should().HaveCount(2);
        pages[0].Runs.Should().BeEmpty();
        var run = pages[1].Runs.Single();
        run.Text.Should().Be("abc");
        run.X.Should().Be((float)(496 * 0.12));
        run.Baseline.Should().Be(9f);
    }

    [Theory]
    [InlineData("NewPage")]
    [InlineData("EndDoc")]
    public async Task A_zero_too_far_from_the_page_refuses_the_reset(string method)
    {
        // 0 units is 1.6838E+10 twips above the page, past a Long.
        var run = () => RunWithDevice($"""
            Printer.Print "a"
            Printer.Scale (0, 1000000)-(100, 1000001)
            On Error Resume Next
            Printer.{method}
            """, new RecordingOutput());
        var refusal = await run.Should().ThrowAsync<NotImplementedException>();
        refusal.Which.Message.Should().Contain("2^31").And.Contain("#7107");
    }

    [Theory]
    [InlineData("Printer.NewPage", true)]
    [InlineData("Printer.EndDoc", true)]
    [InlineData("Printer.KillDoc", true)]
    [InlineData("Set Printer = Printers(0)", false)]
    [InlineData("Set Printer = Printers(0)", true)]
    public async Task Page_document_and_selection_commands_keep_the_scale_and_pen(string statement, bool print)
    {
        var output = new RecordingOutput();
        await RunWithDevice($"""
            {(print ? "Printer.Print \"a\"" : "")}
            Printer.Scale (100, 100)-(200, 200)
            Printer.DrawWidth = 3
            Printer.DrawStyle = 2
            Printer.DrawMode = 6
            Printer.FillStyle = 0
            Printer.FillColor = RGB(0, 0, 255)
            {statement}
            Debug.Print Printer.ScaleMode, CStr(Printer.ScaleLeft), CStr(Printer.ScaleTop)
            Debug.Print CStr(Printer.ScaleWidth), CStr(Printer.ScaleHeight)
            Debug.Print Printer.DrawWidth, Printer.DrawStyle, Printer.DrawMode, Printer.FillStyle, Printer.FillColor
            """, output);
        AssertDebugLog([new(0), "100", "100", "100", "100", new(3), new(2), new(6), new(0), new(16711680L)]);
    }

    [Theory]
    [InlineData("DrawMode", 1)]
    [InlineData("DrawMode", 4)]
    [InlineData("DrawMode", 6)]
    [InlineData("DrawMode", 7)]
    [InlineData("DrawMode", 11)]
    [InlineData("DrawMode", 16)]
    [InlineData("FillStyle", 0)]
    [InlineData("FillStyle", 2)]
    [InlineData("FillStyle", 5)]
    [InlineData("FillStyle", 7)]
    public async Task Pen_and_fill_modes_read_back_as_written(string member, int value)
    {
        await RunWithDevice($"""
            Printer.{member} = {value}
            Debug.Print Printer.{member}
            """);
        AssertDebugLog([new(value)]);
    }

    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 10)]
    [InlineData(3, 10)]
    [InlineData(4, 10)]
    [InlineData(5, 1)]
    [InlineData(6, 10)]
    public async Task Only_draw_style_five_resets_the_width(int style, int width)
    {
        await RunWithDevice($"""
            Printer.DrawWidth = 10
            Printer.DrawStyle = {style}
            Debug.Print Printer.DrawWidth
            """);
        AssertDebugLog([new(width)]);
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(32767, 0)]
    [InlineData(1, 0)]
    [InlineData(0, 380)]
    [InlineData(-1, 380)]
    public async Task Draw_style_five_holds_width_at_one_until_the_style_changes(int width, int error)
    {
        await RunWithDevice($"""
            Printer.DrawWidth = 10
            Printer.DrawStyle = 5
            On Error Resume Next
            Printer.DrawWidth = {width}
            Debug.Print Err.Number, Printer.DrawWidth
            Err.Clear
            Printer.DrawStyle = 0
            Debug.Print Printer.DrawWidth
            """);
        AssertDebugLog([new((long)error), new(1), new(1)]);
    }

    [Fact]
    public async Task Draw_width_converts_to_Integer_before_storing()
    {
        await RunWithDevice("""
            Printer.DrawWidth = 2.5
            Debug.Print Printer.DrawWidth
            """);
        AssertDebugLog([new(2)]);
    }

    [Theory]
    [InlineData("&H1000000", 16777216L)]
    [InlineData("&H80000005", -2147483643L)]
    [InlineData("&HFFFFFF", 16777215L)]
    public async Task Fill_color_retains_the_OLE_value(string color, long expected)
    {
        await RunWithDevice($"""
            Printer.FillColor = {color}
            Debug.Print Printer.FillColor
            """);
        AssertDebugLog([new(expected)]);
    }

    [Theory]
    [InlineData("FillColor", "-2", 380, 0)]
    [InlineData("FillColor", "&H7FFFFFFF", 380, 0)]
    [InlineData("DrawWidth", "0", 380, 1)]
    [InlineData("DrawStyle", "7", 380, 0)]
    [InlineData("DrawMode", "17", 380, 13)]
    [InlineData("FillStyle", "8", 380, 1)]
    [InlineData("DrawWidth", "32768", 6, 1)]
    public async Task Invalid_pen_writes_keep_the_previous_value(string member, string value, int error, int previous)
    {
        await RunWithDevice($"""
            On Error Resume Next
            Printer.{member} = {value}
            Debug.Print Err.Number, CLng(Printer.{member})
            """);
        AssertDebugLog([new((long)error), new((long)previous)]);
    }

    [Theory]
    [InlineData("Printer.Scale (0, 0)-(100, 100)", 0, 0L, 1)]
    [InlineData("Printer.Scale", 0, 0L, 1)]
    [InlineData("Printer.ScaleMode = 3", 0, 0L, 1)]
    [InlineData("Printer.ScaleWidth = 0", 380, 0L, 1)]
    [InlineData("Printer.ScaleHeight = 0", 380, 0L, 1)]
    [InlineData("Printer.DrawWidth = 0", 380, 0L, 1)]
    [InlineData("Printer.DrawMode = 0", 380, 0L, 1)]
    [InlineData("Printer.Scale (0, 0)-(0, 100)", 11, 0L, 1)]
    [InlineData("Printer.DrawStyle = 7", 380, 255L, 2)]
    [InlineData("Printer.FillStyle = 8", 380, 255L, 2)]
    [InlineData("Printer.FillColor = -1", 380, 255L, 2)]
    [InlineData("Printer.DrawWidth = 32768", 6, 255L, 2)]
    public async Task Device_context_use_depends_on_which_check_the_write_reaches(string statement, int error, long color, int page)
    {
        await RunWithDevice($"""
            Printer.ForeColor = vbRed
            Printer.Print "x"
            Printer.EndDoc
            On Error Resume Next
            {statement}
            Debug.Print Printer.ForeColor, Printer.Page, Err.Number
            """, new RecordingOutput());
        AssertDebugLog([new(color), new(page), new((long)error)]);
    }

    [Theory]
    [InlineData("Printer.ScaleMode = 8", "ScaleMode")]
    [InlineData("Printer.ScaleMode = -1", "ScaleMode")]
    [InlineData("Printer.Scale (100, 0)-(200, 100)\nPrinter.Print \"x\"", "Scale")]
    [InlineData("Printer.Scale (100, 0)-(0, 100)\nPrinter.Print \"x\"", "Scale")]
    [InlineData("Set o = Printer\no.Scale (0, 0)-(1, 1)", "Scale")]
    [InlineData("Set o = Printers(0)\no.ScaleMode = 3", "ScaleMode")]
    [InlineData("Set o = Printers(0)\no.Scale (0, 0)-(1, 1)", "Scale")]
    public async Task Unsupported_printer_scale_cases_still_refuse(string statement, string member)
    {
        var run = () => RunWithDevice($"""
            Dim o As Object
            {statement}
            """);
        var refusal = await run.Should().ThrowAsync<NotImplementedException>();
        refusal.Which.Message.Should().Contain(member).And.Contain("#7107");
    }
}
