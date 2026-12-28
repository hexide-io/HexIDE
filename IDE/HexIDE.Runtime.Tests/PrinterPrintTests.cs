using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HexIDE.Pdf;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Printing;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.Pdf;
using SkiaSharp;

namespace HexIDE.Runtime.Tests;

// #7107, measured by VB6 SP6 in oracle PRs #7240 and #7271, native and p-code.
public partial class PrinterPrintTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("6", 6f)]
    [InlineData("7", 7.08f)]
    [InlineData("7.5", 7.56f)]
    [InlineData("8", 8.04f)]
    [InlineData("8.25", 8.28f)]
    [InlineData("8.5", 8.52f)]
    [InlineData("9", 9f)]
    [InlineData("9.25", 9.24f)]
    [InlineData("9.5", 9.48f)]
    [InlineData("9.75", 9.72f)]
    [InlineData("10", 10.08f)]
    [InlineData("10.25", 10.32f)]
    [InlineData("10.5", 10.56f)]
    [InlineData("11", 11.04f)]
    [InlineData("11.25", 11.28f)]
    [InlineData("12", 12f)]
    [InlineData("13", 13.08f)]
    [InlineData("14", 14.04f)]
    [InlineData("15", 15f)]
    [InlineData("16", 15.96f)]
    [InlineData("18", 18f)]
    [InlineData("20", 20.04f)]
    [InlineData("22", 21.96f)]
    [InlineData("24", 24f)]
    [InlineData("26", 26.04f)]
    [InlineData("28", 28.08f)]
    [InlineData("36", 36f)]
    [InlineData("48", 48f)]
    [InlineData("72", 72f)]
    public async Task Measured_sizes_read_back_in_Single_and_Currency(string requested, float points)
    {
        await Run($"""
            Printer.FontSize = {requested}
            Debug.Print Printer.FontSize, Printer.Font.Size
            Printer.Font.Size = 12
            Debug.Print Printer.FontSize
            """);
        AssertDebugLog([new(points), Vb6Value.NewCurrency((decimal)points), new(12f)]);
    }

    [Theory]
    [InlineData("ChrW$(&HD83D)")]
    [InlineData("\"a\" & Left$(ChrW$(&HD83D) & ChrW$(&HDE00), 1) & \"b\"")]
    public async Task Half_a_character_prints_or_raises_an_error_the_program_can_trap(string text)
    {
        await Run($"""
            On Error Resume Next
            Printer.Print {text};
            Debug.Print Err.Number = 0 Or Err.Number = 482
            Printer.KillDoc
            """);
        AssertDebugLog([new Vb6Value(true)]);
    }

    [WindowsOnlyTheory]
    [InlineData("8", false, 180, 878, 158)]
    [InlineData("9.25", false, 209, 1015, 185)]
    [InlineData("10", false, 226, 1106, 199)]
    [InlineData("16", false, 358, 1738, 302)]
    [InlineData("22", false, 490, 2390, 415)]
    [InlineData("10", true, 233, 1166, 190)]
    public async Task Gdi_matches_the_oracle(string size, bool bold, int height, int hello, int wide)
    {
        await Run($"""
            Printer.FontSize = {size}
            Printer.FontBold = {bold}
            Debug.Print Printer.TextHeight("W"), Printer.TextWidth("Hello, World"), Printer.TextWidth("W")
            """);
        AssertDebugLog([new((float)height), new((float)hello), new((float)wide)]);
    }

    [Theory]
    [InlineData("p.Print \"via p\"")]
    [InlineData("p.EndDoc")]
    [InlineData("p.NewPage")] // #7107 applies the measured output-method refusal to both page commands.
    [InlineData("p.KillDoc")]
    public async Task A_collection_printer_cannot_print(string output)
    {
        await Run($"""
            Dim p As Object
            Set p = Printers(0)
            On Error Resume Next
            {output}
            Debug.Print Err.Number, Err.Description
            """);
        AssertDebugLog([new(438L), "Object doesn't support this property or method"]);
    }

    [Fact]
    public async Task The_selected_object_keeps_its_identity_and_state()
    {
        await Run("""
            Dim p As Object, previous As Object
            Set p = Printers(0)
            Set previous = Printer
            Set Printer = p
            Debug.Print Printer Is p, Printer Is previous
            Printer.CurrentX = 500
            Printer.FontSize = 14
            Set Printer = p
            Debug.Print Printer.CurrentX, Printer.FontSize
            """);
        AssertDebugLog([false, true, new(500f), new(14.04f)]);
    }

    [Fact]
    public async Task TwipsPerPixelY_is_read_only()
    {
        await Run("""
            Dim p As Object
            Set p = Printer
            On Error Resume Next
            p.TwipsPerPixelY = 2
            Debug.Print Err.Number, Err.Description, p.TwipsPerPixelY
            """);
        AssertDebugLog([new(383L), "'TwipsPerPixelY' property is read-only", new(2.4f)]);
    }

    // Each position is read by the VB program after the real Printer.Print statement.
    [Theory]
    [InlineData("Printer.Print \"abc\"", 0, 226)]
    [InlineData("Printer.Print \"abc\";", 326, 0)]
    [InlineData("Printer.Print ,", 1243, 0)]
    [InlineData("Printer.Print \"a\", \"b\", \"c\";", 2587, 0)]
    [InlineData("Printer.Print Spc(5);", 444, 0)]
    [InlineData("Printer.Print \"x\"; Spc(0);", 178, 0)]
    [InlineData("Printer.Print \"x\"; Spc(1);", 266, 0)]
    [InlineData("Printer.Print \"x\"; Spc(3);", 444, 0)]
    [InlineData("Printer.Print \"i\"; Spc(0);", 89, 0)]
    [InlineData("Printer.Print \"W\"; Spc(1);", 355, 0)]
    [InlineData("Printer.Print \"abc\"; Spc(3);", 622, 0)]
    [InlineData("Printer.Print \"iiii\"; Spc(1);", 355, 0)]
    [InlineData("Printer.Print \"Hello\"; Spc(3);", 799, 0)]
    [InlineData("Printer.CurrentX = 100\nPrinter.Print Spc(2);", 355, 0)]
    [InlineData("Printer.Print Tab(10);", 799, 0)]
    [InlineData("Printer.Print \"abcdefgh\"; Tab(2); \"x\";", 192, 226)]
    [InlineData("Printer.Print Tab(5); Tab(5); \"y\";", 454, 0)]
    [InlineData("Printer.Print 5;", 223, 0)]
    [InlineData("Printer.Print -5;", 235, 0)]
    [InlineData("Printer.Print True;", 410, 0)]
    [InlineData("Printer.Print 1.5;", 391, 0)]
    [InlineData("Printer.Print #1/2/2000#;", 1068, 0)]
    [InlineData("Printer.Print Null;", 350, 0)]
    [InlineData("Printer.Print 5, 6;", 1466, 0)]
    [InlineData("Printer.Print \"a\" & vbCr & \"bbb\";", 338, 226)]
    [InlineData("Printer.Print \"a\" & vbLf & \"bbb\";", 338, 226)]
    [InlineData("Printer.Print \"a\" & vbCrLf & \"bbb\";", 338, 226)]
    [InlineData("Printer.Print \"g\" & vbTab & \"h\";", 823, 0)]
    [InlineData("Printer.CurrentX = Printer.ScaleWidth - 300\nPrinter.Print \"abcdefghij\";", 12533, 0)]
    [InlineData("Printer.CurrentX = Printer.ScaleWidth - 1500\nPrinter.Print \"a\", \"b\", \"c\";", 12533, 0)]
    [InlineData("With Printer\n    .Print ; Tab(3); \"x\",\nEnd With", 1243, 0)]
    public async Task Print_lays_out_output_in_device_pixels(string statements, int x, int y)
    {
        await RunWithDevice($"""
            Printer.FontSize = 10
            {statements}
            Debug.Print Printer.CurrentX, Printer.CurrentY
            Printer.KillDoc
            """);
        AssertDebugLog([new((float)x), new((float)y)]);
    }

    [Theory]
    [InlineData("\"\"", 0, 226)]
    [InlineData("\"a\" & vbCrLf & \"bbb\"", 338, 451)]
    [InlineData("vbCrLf & vbCrLf", 0, 677)]
    [InlineData("vbTab", 710, 226)]
    [InlineData("\"a\" & vbTab & \"b\"", 823, 226)]
    [InlineData("123", 338, 226)]
    [InlineData("-5", 180, 226)]
    [InlineData("True", 410, 226)]
    [InlineData("Empty", 0, 226)]
    public async Task Text_metrics_measure_lines_tabs_and_scalar_strings(string argument, int width, int height)
    {
        await RunWithDevice($"""
            Printer.FontSize = 10
            Debug.Print Printer.TextWidth({argument}), Printer.TextHeight({argument})
            """);
        AssertDebugLog([new((float)width), new((float)height)]);
    }

    [Fact]
    public async Task Font_aliases_share_the_pen_and_a_missing_family_uses_Arial()
    {
        await RunWithDevice("""
            Printer.Font.Name = "Courier New"
            Printer.Font.Size = 10
            Printer.Font.Bold = True
            Printer.FontItalic = True
            Debug.Print Printer.FontName, Printer.FontSize, Printer.FontBold, Printer.Font.Italic
            Printer.FontName = "Hexide No Such Face"
            Debug.Print Printer.Font.Name, Printer.FontSize, Printer.Font.Bold, Printer.FontItalic
            """);
        AssertDebugLog(["Courier New", new(10.08f), true, true, "Arial", new(10.08f), true, true]);
    }

    [Fact]
    public async Task Courier_New_uses_its_own_zone_width_and_line_height()
    {
        await RunWithDevice("""
            Printer.FontName = "Courier New"
            Printer.FontSize = 10
            Printer.Print "a",
            Debug.Print Printer.CurrentX, Printer.CurrentY
            Printer.Print "b"
            Debug.Print Printer.CurrentX, Printer.CurrentY
            Printer.Print Tab(10); "t"
            Debug.Print Printer.CurrentX, Printer.CurrentY
            Printer.KillDoc
            """);
        AssertDebugLog([new(1680f), new(0f), new(0f), new(214f), new(0f), new(427f)]);
    }

    [Theory]
    [InlineData("Debug.Print Printer.CurrentX", 0f)]
    [InlineData("Debug.Print Printer.FontSize", 10.08f)]
    [InlineData("Debug.Print Printer.TextWidth(\"abc\")", 326f)]
    public async Task Measured_reads_after_EndDoc_clear_Page_and_the_next_job_starts_at_one(string read, float result)
    {
        var output = new RecordingOutput();
        await RunWithDevice($"""
            Printer.FontSize = 10
            Printer.NewPage
            Printer.Print "abc"
            Printer.EndDoc
            Debug.Print Printer.Page
            {read}
            Debug.Print Printer.Page
            Printer.Print "abc"
            Debug.Print Printer.Page
            Printer.EndDoc
            """, output);
        AssertDebugLog([new(3), new(result), new(1), new(1)]);
        output.Jobs.Select(job => job.Pages.Count).Should().Equal(2, 1);
    }

    // #7107's third sitting, each after EndDoc of a one-page document. Page read 2 until one of the members that touch the
    // device was read, or a write succeeded.
    [Theory]
    [InlineData("rv = Printer.CurrentY", 1)]
    [InlineData("rv = Printer.FontName", 1)]
    [InlineData("rv = Printer.FontTransparent", 1)]
    [InlineData("rv = Printer.FillStyle", 1)]
    [InlineData("rv = Printer.DrawWidth", 1)]
    [InlineData("rv = Printer.DrawMode", 1)]
    [InlineData("rv = Printer.DrawStyle", 1)]
    [InlineData("rv = Printer.ScaleMode", 1)]
    [InlineData("rv = Printer.ScaleLeft", 1)]
    [InlineData("rv = Printer.ScaleWidth", 1)]
    [InlineData("rv = Printer.ScaleHeight", 1)]
    [InlineData("rv = Printer.Width", 1)]
    [InlineData("rv = Printer.Height", 1)]
    [InlineData("rv = Printer.TwipsPerPixelX", 1)]
    [InlineData("rv = Printer.TwipsPerPixelY", 1)]
    [InlineData("rv = Printer.Font.Name", 1)]
    [InlineData("rv = Printer.TextHeight(\"a\")", 1)]
    [InlineData("Printer.CurrentY = 0", 1)]
    [InlineData("Printer.ForeColor = 0", 1)]
    [InlineData("Printer.Font.Bold = False", 1)]
    [InlineData("Printer.Orientation = 1", 1)]
    [InlineData("Printer.Copies = 1", 1)]
    [InlineData("rv = Printer.ForeColor", 2)]
    [InlineData("rv = Printer.FillColor", 2)]
    [InlineData("rv = Printer.Orientation", 2)]
    [InlineData("rv = Printer.PaperSize", 2)]
    [InlineData("rv = Printer.Copies", 2)]
    [InlineData("rv = Printer.Port", 2)]
    [InlineData("rv = Printer.DriverName", 2)]
    [InlineData("rv = Printer.ColorMode", 2)]
    [InlineData("rv = Printer.PrintQuality", 2)]
    [InlineData("rv = Printer.Duplex", 2)]
    [InlineData("rv = Printer.PaperBin", 2)]
    [InlineData("rv = Printer.Zoom", 2)]
    [InlineData("rv = Printer.TrackDefault", 2)]
    [InlineData("o.TwipsPerPixelY = 2", 2)]
    [InlineData("o.Page = 5", 2)]
    [InlineData("rv = fo.Name", 2)]
    [InlineData("fo.Bold = False", 2)]
    [InlineData("Printer.KillDoc", 2)]
    [InlineData("Printer.EndDoc", 2)]
    [InlineData("Set Printer = Printers(0)", 2)]
    public async Task Page_after_EndDoc_follows_the_member_read_or_written(string statement, int page)
    {
        await RunWithDevice($"""
            Dim rv As Variant, o As Object, fo As Object
            Set o = Printer
            Set fo = Printer.Font
            Printer.FontSize = 10
            Printer.Print "x"
            Printer.EndDoc
            On Error Resume Next
            {statement}
            Debug.Print Printer.Page
            """, new RecordingOutput());
        AssertDebugLog([new(page)]);
    }

    // #7107's fifth sitting (oracle PR #7328): after EndDoc, ForeColor reads what it was until the printer's device context
    // is next used, then 0. A ForeColor write uses it first, so the written value stands. Only measured rows.
    [Theory]
    [InlineData("rv = Printer.CurrentX", 0L)]
    [InlineData("rv = Printer.DrawWidth", 0L)]
    [InlineData("rv = Printer.TextWidth(\"x\")", 0L)]
    [InlineData("Printer.CurrentX = 100", 0L)]
    [InlineData("Printer.FontSize = 12", 0L)]
    [InlineData("Printer.Orientation = 1", 0L)]
    [InlineData("Printer.Copies = 1", 0L)]
    [InlineData("Printer.Font.Bold = False", 0L)]
    [InlineData("Printer.Print \"y\";", 0L)]
    [InlineData("Printer.ForeColor = vbBlue", 16711680L)]
    [InlineData("rv = Printer.ForeColor", 255L)]
    [InlineData("rv = Printer.FillColor", 255L)]
    [InlineData("rv = Printer.Page", 255L)]
    [InlineData("rv = Printer.DeviceName", 255L)]
    [InlineData("Set Printer = Printers(0)", 255L)]
    public async Task ForeColor_after_EndDoc_is_kept_until_the_device_context_is_used(string statement, long foreColor)
    {
        await RunWithDevice($"""
            Dim rv As Variant
            Printer.ForeColor = vbRed
            Printer.Print "x"
            Printer.EndDoc
            {statement}
            Debug.Print Printer.ForeColor
            """, new RecordingOutput());
        AssertDebugLog([new(foreColor)]);
    }

    [Fact]
    public async Task ForeColor_after_KillDoc_is_kept_until_CurrentX_is_read_and_then_text_is_black()
    {
        var output = new RecordingOutput();
        await RunWithDevice("""
            Printer.ForeColor = vbRed
            Printer.Print "killed"
            Printer.KillDoc
            Debug.Print Printer.ForeColor
            Dim x As Single
            x = Printer.CurrentX
            Debug.Print Printer.ForeColor
            Printer.Print "kept";
            Printer.EndDoc
            """, output);
        AssertDebugLog([new(255L), new(0L)]);
        output.Jobs.Single().Pages.Single().Runs.Single().Color.Should().Be(SKColors.Black);
    }

    [Theory]
    [InlineData("Set Printer = Printer")]
    [InlineData("Set p = Printer\nSet Printer = p")]
    public async Task Selecting_Printer_itself_is_a_type_mismatch(string selection)
    {
        await RunWithDevice($"""
            Dim p As Object
            On Error Resume Next
            {selection}
            Debug.Print Err.Number
            """);
        AssertDebugLog([new(13L)]);
    }

    [Theory]
    [InlineData("TextWidth")]
    [InlineData("TextHeight")]
    public async Task Measuring_Null_is_an_invalid_use_of_Null(string member)
    {
        await RunWithDevice($"""
            Dim rv As Variant
            On Error Resume Next
            rv = Printer.{member}(Null)
            Debug.Print Err.Number
            """);
        AssertDebugLog([new(94L)]);
    }

    [Fact]
    public async Task An_installed_face_reads_back_in_its_own_spelling()
    {
        await RunWithDevice("""
            Printer.FontName = "arial"
            Debug.Print Printer.FontName
            Printer.Font.Name = "COURIER NEW"
            Debug.Print Printer.FontName, Printer.Font.Name
            """);
        AssertDebugLog(["Arial", "Courier New", "Courier New"]);
    }

    // #7107's third sitting: every quarter point from 1 to 100, and sizes written back as FontSize read them.
    [Theory]
    [InlineData("1", 8)]
    [InlineData("1.5", 13)]
    [InlineData("4.25", 36)]
    [InlineData("13.25", 110)]
    [InlineData("13.5", 113)]
    [InlineData("17", 142)]
    [InlineData("22.25", 186)]
    [InlineData("100", 834)]
    [InlineData("8.28", 69)]
    [InlineData("9.719999", 81)]
    [InlineData("21.96", 183)]
    [InlineData("28.08", 234)]
    public async Task Sizes_map_to_the_measured_device_pixels(string requested, int pixels)
    {
        await RunWithDevice($"""
            Printer.FontSize = {requested}
            Debug.Print Printer.FontSize, Printer.Font.Size
            """);
        AssertDebugLog([new(pixels * 0.12f), Vb6Value.NewCurrency(pixels * 0.12m)]);
    }

    [Fact]
    public async Task A_size_read_into_a_Single_can_be_written_back()
    {
        await RunWithDevice("""
            Dim s As Single
            Printer.FontSize = 9.75
            s = Printer.FontSize
            Printer.FontSize = 20
            Printer.FontSize = s
            Debug.Print CStr(Printer.FontSize), CStr(Printer.Font.Size)
            Printer.FontSize = 10
            Debug.Print CStr(Printer.FontSize)
            """);
        AssertDebugLog(["9.719999", "9.72", "10.08"]);
    }

    // #7107's third sitting: 12.5, 62.5 and 112.5 pixels printed from the next pixel up, for CurrentX and CurrentY.
    [Theory]
    [InlineData("Printer.CurrentX = 30", 134, 0)]
    [InlineData("Printer.CurrentX = 150", 254, 0)]
    [InlineData("Printer.CurrentX = 270", 374, 0)]
    [InlineData("Printer.CurrentY = 30", 103, 31)]
    [InlineData("Printer.CurrentY = 150", 103, 151)]
    public async Task A_position_at_half_a_pixel_goes_to_the_next_pixel(string position, int x, int y)
    {
        await RunWithDevice($"""
            Printer.FontSize = 10
            {position}
            Printer.Print "x";
            Debug.Print Printer.CurrentX, Printer.CurrentY
            Printer.KillDoc
            """);
        AssertDebugLog([new((float)x), new((float)y)]);
    }

    // #7107's third sitting: text that doesn't start at x 0, and the positioning edges.
    [Theory]
    [InlineData("Printer.Print \"ab\"; \"c\" & vbCrLf & \"dd\";", 226, 226)]
    [InlineData("Printer.Print \"ab\"; \"c\" & vbCr & \"dd\";", 226, 226)]
    [InlineData("Printer.Print \"ab\"; \"c\" & vbLf & \"dd\";", 226, 226)]
    [InlineData("Printer.Print \"ab\"; \"c\" & vbTab & \"d\";", 823, 0)]
    [InlineData("Printer.Print \"abcdefghijk\"; \"c\" & vbTab & \"d\";", 1534, 0)]
    [InlineData("Printer.Print \"ab\"; vbTab; \"d\";", 823, 0)]
    [InlineData("Printer.Print \"ab\"; vbCrLf; \"d\";", 113, 226)]
    [InlineData("Printer.CurrentX = 1000\nPrinter.Print \"c\" & vbTab & \"d\";", 1534, 0)]
    [InlineData("Printer.CurrentX = 1000\nPrinter.Print \"c\" & vbCrLf & \"dd\";", 226, 226)]
    [InlineData("Printer.Print \"ab\"; Tab(0); \"x\";", 103, 226)]
    [InlineData("Printer.Print Tab(0); \"x\";", 103, 0)]
    [InlineData("Printer.Print \"ab\"; Tab(-3); \"x\";", 103, 226)]
    [InlineData("Printer.Print \"ab\"; Spc(-1); \"x\";", 370, 0)]
    [InlineData("Printer.Print \"ab\"; Tab; \"x\";", 1346, 0)]
    [InlineData("Printer.Print Tab; \"x\";", 1346, 0)]
    public async Task Print_edges_away_from_the_line_start(string statements, int x, int y)
    {
        await RunWithDevice($"""
            Printer.FontSize = 10
            {statements}
            Debug.Print Printer.CurrentX, Printer.CurrentY
            Printer.KillDoc
            """);
        AssertDebugLog([new((float)x), new((float)y)]);
    }

    [Fact]
    public async Task A_font_and_position_assignment_do_not_start_a_document()
    {
        var output = new RecordingOutput();
        await RunWithDevice("""
            Printer.FontSize = 14
            Printer.CurrentX = 2000
            Printer.EndDoc
            Debug.Print Printer.Page, Printer.CurrentX, Printer.FontSize
            """, output);
        AssertDebugLog([new(1), new(2000f), new(14.04f)]);
        output.Jobs.Should().BeEmpty();
    }

    [Theory]
    [InlineData("16612.8", 16838, 1)]
    [InlineData("16615.2", 226, 2)]
    public async Task The_bottom_boundary_fits_exactly(string position, int y, int pages)
    {
        var output = new RecordingOutput();
        await RunWithDevice($"""
            Printer.FontSize = 10
            Printer.CurrentY = {position}
            Printer.Print "abc"
            Debug.Print Printer.CurrentY, Printer.Page
            Printer.EndDoc
            """, output);
        AssertDebugLog([new((float)y), new(pages)]);
        output.Jobs.Should().ContainSingle().Which.Pages.Should().HaveCount(pages);
    }

    [Theory]
    [InlineData("Printer.Print", 0, 226, 1)]
    [InlineData("Printer.Print ,", 1243, 0, 1)]
    [InlineData("Printer.Print Spc(3);", 266, 0, 1)]
    [InlineData("Printer.NewPage", 0, 0, 2)]
    public async Task Empty_first_output_creates_one_blank_page(string first, int x, int y, int page)
    {
        var output = new RecordingOutput();
        await RunWithDevice($"""
            Printer.FontSize = 10
            {first}
            Debug.Print Printer.CurrentX, Printer.CurrentY, Printer.Page
            Printer.EndDoc
            Debug.Print Printer.Page
            """, output);
        AssertDebugLog([new((float)x), new((float)y), new(page), new(2)]);
        output.Jobs.Should().ContainSingle().Which.Pages.Should().ContainSingle().Which.Runs.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, 595.32f, 841.92f)]
    [InlineData(false, 612f, 792f)]
    public async Task Delivery_preserves_page_geometry_glyph_positions_and_color(bool metric, float width, float height)
    {
        var output = new RecordingOutput();
        await RunWithDevice("""
            App.Title = "  example / title  "
            Printer.FontSize = 10
            Printer.ForeColor = vbRed
            Printer.CurrentX = 1440
            Printer.CurrentY = 1440
            Printer.Print "Hello";
            Printer.NewPage
            Printer.NewPage
            Printer.Print "Hello, World";
            Printer.EndDoc
            Debug.Print Printer.Page, Printer.DeviceName, Printer.Page
            Debug.Print Printer.CurrentX, Printer.Page, Printer.CurrentY, Printer.FontSize, Printer.ForeColor
            """, output, metric);
        AssertDebugLog([new(4), "PDF", new(4), new(0f), new(1), new(0f), new(10.08f), new(0L)]);
        var job = output.Jobs.Should().ContainSingle().Subject;
        job.Title.Should().Be("  example / title  ");
        job.Pages.Should().OnlyContain(page => page.Width == width && page.Height == height).And.HaveCount(3);
        var first = job.Pages[0].Runs.Single();
        first.Text.Should().Be("Hello");
        first.X.Should().Be(72f);
        first.Baseline.Should().Be(81f);
        first.Size.Should().Be(10.08f);
        first.Color.Should().Be(SKColors.Red);
        job.Pages[1].Runs.Should().BeEmpty();
        var last = job.Pages[2].Runs.Single();
        last.X.Should().Be(0f);
        last.Baseline.Should().Be(9f);
        last.Color.Should().Be(SKColors.Red);
        last.Positions[8].X.Should().Be(33.12f); // The fake device supplies the offset after kerning "Wo".
    }

    [Fact]
    public async Task EndDoc_reports_the_copies_the_program_set_and_then_restores_them()
    {
        // Copies is stored as the Printer design's divergence (#7107) and reported with the document, for the notice.
        var output = new RecordingOutput();
        await RunWithDevice("""
            Printer.Copies = 2
            Printer.Print "x"
            Printer.EndDoc
            Debug.Print Printer.Copies
            """, output);
        AssertDebugLog([new(1)]);
        output.Copies.Should().Equal(2);
    }

    [Fact]
    public async Task KillDoc_discards_the_page_and_keeps_the_pixel_position()
    {
        var output = new RecordingOutput();
        await RunWithDevice("""
            Printer.FontSize = 12
            Printer.CurrentX = 1000
            Printer.ForeColor = vbBlue
            Printer.Print "killed";
            Printer.KillDoc
            Debug.Print Printer.Page, Printer.CurrentX, Printer.CurrentY, Printer.ForeColor, Printer.FontSize
            Printer.Print "kept"
            Printer.EndDoc
            """, output);
        AssertDebugLog([new(1), new(1548f), new(0f), new(0L), new(12f)]);
        var run = output.Jobs.Single().Pages.Single().Runs.Single();
        run.Text.Should().Be("kept");
        run.X.Should().Be(77.4f);
        run.Color.Should().Be(SKColors.Black);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Program_exit_delivers_once(bool explicitEnd)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode($"""
            Sub Main()
                Printer.FontSize = 10
                Printer.Print "Hello"
                {(explicitEnd ? "End" : "")}
            End Sub
            """);
        project.AddModule(module);
        var program = new VBProgram(project, new VBWindowContext(new MockStdLib(debug)), null, null);
        var output = new RecordingOutput();
        SetupDevice(program.Interpreter, output);
        await VBLoader.RunSubMain(program, TestContext.Current.CancellationToken);
        program.Ended.IsCompletedSuccessfully.Should().BeTrue();
        output.Jobs.Should().ContainSingle().Which.Pages.Should().ContainSingle();
    }

    [Theory]
    [InlineData("Printer.FontSize = 17.1", "FontSize")]
    [InlineData("Printer.FontSize = 100.25", "FontSize")]
    [InlineData("Printer.FontSize = 0.75", "FontSize")]
    [InlineData("Printer.FontSize = 10.001", "FontSize")]
    [InlineData("Printer.Font.Size = 17.1", "Font.Size")]
    [InlineData("Printer.FontUnderline = True", "FontUnderline")]
    [InlineData("Printer.FontStrikethru = True", "FontStrikethru")]
    [InlineData("Printer.CurrentX = -30\nPrinter.Print \"x\"", "negative position")]
    [InlineData("Dim p As Object\nSet p = Printers(0)\np.CurrentX = 5", "CurrentX")]
    [InlineData("Dim p As Object\nSet p = Printers(0)\nDebug.Print p.TextWidth(\"a\")", "TextWidth")]
    [InlineData("Dim p As Object\nSet p = Printers(0)\np.Font.Name = \"Arial\"", "Font.Name")]
    [InlineData("Printer.Print\nSet Printer = Printer", "selection with a document open")]
    [InlineData("Printer.Print\nPrinter.TrackDefault = True", "TrackDefault")]
    [InlineData("Printer.NewPage\nPrinter.TrackDefault = True", "TrackDefault")]
    public async Task Deferred_cases_report_their_issue(string code, string member)
    {
        var run = () => RunWithDevice(code);
        var refusal = await run.Should().ThrowAsync<NotImplementedException>();
        refusal.Which.Message.Should().Contain(member).And.Contain("#7107");
    }

    // A made program can't save a printed document yet (#7107, task 3.6c). It's an error the program can trap, as someone who
    // pressed Print may have work open (#8551).
    [Theory]
    [InlineData("Printer.Print\nPrinter.EndDoc")]
    [InlineData("Printer.Print\nSet Printer = Printers(0)")]
    public async Task With_nowhere_to_save_a_document_the_program_s_own_handler_runs(string code)
    {
        await RunWithDevice($"""
            Sub PrintIt()
            On Error GoTo Failed
            {code}
            Debug.Print "saved"
            Exit Sub
            Failed:
            Debug.Print Err.Number & " " & Err.Description
            End Sub
            PrintIt
            Debug.Print "goes on"
            """);
        AssertDebugLog(["482 Printer error", "goes on"]);
    }

    // End saves what's still being printed. By then the program is over, so what fails there isn't its own to trap (#8551).
    [Theory]
    [InlineData("On Error Resume Next", "Printer.Print \"abc\"")]
    [InlineData("On Error GoTo Failed", "Printer.Print \"abc\"")]
    [InlineData("On Error Resume Next", "Printer.Print \"abc\"\nPrinter.Print ChrW$(&H65E5)")]
    [InlineData("On Error Resume Next", "Printer.Print \"abc\"\nPrinter.EndDoc\nPrinter.Print \"ab\"")]
    public async Task A_program_never_runs_on_past_its_End_when_its_printing_can_t_be_saved(string trap, string print)
    {
        var run = () => RunWithDevice($"""
            Sub Quit()
            {trap}
            {print}
            Debug.Print "ending"
            End
            Debug.Print "still here"
            Exit Sub
            Failed:
            Debug.Print "trapped"
            End Sub
            Quit
            Debug.Print "and here"
            """);

        (await run.Should().ThrowAsync<NotImplementedException>()).Which.Message.Should()
            .StartWith("What the program printed isn't saved.").And.Contain("#7107");
        AssertDebugLog(["ending"]);
    }

    // A document that couldn't be saved stays, so trying again can't pass for having printed it (#8551).
    [Fact]
    public async Task Every_EndDoc_fails_until_the_document_is_saved_or_killed()
    {
        await RunWithDevice("""
            Dim n
            On Error GoTo failed
            Printer.Print "abc"
            Printer.EndDoc
            Debug.Print "printed after " & n
            GoTo done
            failed:
            n = n + 1
            If n < 3 Then Resume
            Debug.Print "gave up after " & n
            Resume done
            done:
            On Error Resume Next
            Err.Clear
            Printer.Print "ab"
            Printer.EndDoc
            Debug.Print Err.Number
            Printer.KillDoc
            Err.Clear
            Printer.EndDoc
            Debug.Print Err.Number
            """);
        AssertDebugLog(["gave up after 3", new(482L), new(0L)]);
    }

    [Fact]
    public async Task A_document_that_couldn_t_be_saved_is_saved_as_it_was_by_the_next_EndDoc()
    {
        var output = new RecordingOutput { Failures = 1 };
        await RunWithDevice("""
            Printer.Copies = 3
            Printer.Print "abc"
            Printer.NewPage
            Printer.CurrentX = 240
            Printer.ForeColor = 255
            Printer.Print "ab";
            Dim before
            before = Printer.CurrentX & " " & Printer.CurrentY & " " & Printer.Page & " " & Printer.Copies & " " & Printer.ForeColor
            On Error Resume Next
            Printer.EndDoc
            Debug.Print Err.Number
            Debug.Print before = Printer.CurrentX & " " & Printer.CurrentY & " " & Printer.Page & " " & Printer.Copies & " " & Printer.ForeColor
            Err.Clear
            Printer.Orientation = 2
            Debug.Print Err.Number
            Err.Clear
            Printer.Print "a"
            Printer.EndDoc
            Debug.Print Err.Number
            Debug.Print Printer.Page
            Debug.Print Printer.Copies
            Debug.Print Printer.CurrentX
            """, output);

        AssertDebugLog([new(482L), true, new(396L), new(0L), 3, 1, new(0f)]);
        var pages = output.Jobs.Should().ContainSingle().Which.Pages;
        pages.Select(page => string.Join("|", page.Items.OfType<PdfGlyphRun>().Select(run => run.Text)))
            .Should().Equal("abc", "ab|a");
        output.Copies.Should().Equal(3);
    }

    // The program was told, so its end doesn't say it again, and doesn't save what it said couldn't be printed (#8551).
    [Theory]
    [InlineData("Printer.Print \"abc\"\nPrinter.EndDoc", 0)]
    [InlineData("Printer.Print \"abc\"\nPrinter.EndDoc\nPrinter.Print \"ab\"\nPrinter.EndDoc", 0)]
    [InlineData("Printer.Print \"abc\"\nPrinter.EndDoc\nPrinter.Print ChrW$(&H65E5)", 0)]
    [InlineData("Printer.Print \"abc\"\nSet Printer = Printers(0)", 0)]
    [InlineData("Printer.Print \"abc\"\nPrinter.EndDoc\nPrinter.KillDoc\nPrinter.Print \"ab\"", 1)]
    [InlineData("Printer.Print ChrW$(&H65E5)", 0)]
    public async Task A_program_that_was_told_ends_with_no_more_said(string print, int saved)
    {
        // As many failures as the program's own tries, so another at its end would save the document.
        var output = new RecordingOutput { Failures = Regex.Count(print, "EndDoc|Set Printer") };
        var program = InterpreterWithDevice($"""
            Sub Quit()
            On Error Resume Next
            {print}
            Debug.Print Err.Number
            End
            End Sub
            Quit
            """, output);
        var ended = 0;
        Action<BasicInterpreter> onEnd = one => ended += ReferenceEquals(one, program) ? 1 : 0;
        BasicInterpreter.EndReached += onEnd;
        try { await program.Execute(); }
        finally { BasicInterpreter.EndReached -= onEnd; }

        AssertDebugLog([new(482L)]);
        ended.Should().Be(1);
        output.Jobs.Should().HaveCount(saved);
        // The run's owner ends the printing too, and by then there's none.
        program.FinishPrinting();
        output.Jobs.Should().HaveCount(saved);
    }

    // The font and the characters are looked for first. An empty page would fail to be saved, or be saved empty (#8551).
    [Theory]
    [InlineData("Printer.Print \"abc\"", "none of these")]
    [InlineData("Printer.Print Tab(5); \"abc\"", "none of these")]
    [InlineData("Printer.Print , \"abc\"", "none of these")]
    [InlineData("Printer.Print Spc(3); \"abc\"", "none of these")]
    [InlineData("Printer.Print ChrW$(&H65E5)", "Arial")]
    [InlineData("Printer.Print vbCrLf & \"abc\" & vbCrLf & ChrW$(&H65E5)", "Arial")]
    [InlineData("Printer.Print \"abc\" & vbTab & ChrW$(&H65E5)", "Arial")]
    public async Task A_Print_that_fails_leaves_no_page(string print, string font)
    {
        var output = new RecordingOutput();
        await RunWithDevice($"""
            On Error Resume Next
            {print}
            Debug.Print Err.Number
            Err.Clear
            Printer.EndDoc
            Debug.Print Err.Number
            Debug.Print Printer.Page
            """, output, source: new FixtureSource(only: font));

        AssertDebugLog([new(482L), new(0L), 1]);
        output.Jobs.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Printer.Print \"abc\"\nPrinter.Print ChrW$(&H65E5)", "abc")]
    [InlineData("Printer.Print\nPrinter.Print ChrW$(&H65E5)", "")]
    [InlineData("Printer.Print \"abc\"\nPrinter.NewPage\nPrinter.Print ChrW$(&H65E5)", "abc")]
    [InlineData("Printer.Print \"abc\"; ChrW$(&H65E5)", "abc")]
    public async Task A_Print_that_fails_leaves_what_was_printed_before_it(string print, string text)
    {
        var output = new RecordingOutput();
        await RunWithDevice($"""
            On Error Resume Next
            {print}
            Debug.Print Err.Number
            Err.Clear
            Printer.EndDoc
            Debug.Print Err.Number
            """, output);

        AssertDebugLog([new(482L), new(0L)]);
        var page = output.Jobs.Should().ContainSingle().Which.Pages.Should().ContainSingle().Which;
        string.Concat(page.Items.OfType<PdfGlyphRun>().Select(run => run.Text)).Should().Be(text);
    }

    // What draws nothing needs no font, and starts a document (measured: Print, Print with a comma, and Spc).
    [Theory]
    [InlineData("Printer.Print")]
    [InlineData("Printer.Print ,")]
    [InlineData("Printer.Print Spc(3);")]
    [InlineData("Printer.Print \"\";")]
    public async Task A_Print_with_no_text_opens_its_page_with_no_font_to_print_in(string print)
    {
        var output = new RecordingOutput();
        await RunWithDevice(print + "\nPrinter.EndDoc", output, source: new FixtureSource(only: "none of these"));
        output.Jobs.Should().ContainSingle().Which.Pages.Should().ContainSingle().Which.Items.Should().BeEmpty();
    }

    // #7107, oracle PR #7299, and the recorded Copies, Duplex and PaperBin divergences in the Printer design.
    public static TheoryData<string, int, int> AcceptedSettings
    {
        get
        {
            var rows = new TheoryData<string, int, int>();
            (string Member, int[] Values)[] stored =
            [
                ("Orientation", [1, 2]),
                ("PaperSize", [1, 3, 5, 6, 7, 8, 9, 11, 12, 13]),
                ("Copies", [1, 2, 3, 99, 100, 999]),
                ("Duplex", [1, 2, 3]),
                ("PaperBin", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 14]),
            ];
            foreach (var (member, values) in stored)
                foreach (var value in values)
                    rows.Add(member, value, value);

            (string Member, int[] Values, int ReadBack)[] ignored =
            [
                ("PrintQuality", [-4, -3, -2, -1, 1, 72, 150, 300, 600, 1200, 2400, 32767], 600),
                ("ColorMode", [1, 2], 2),
                ("Zoom", [1, 50, 75, 100, 150, 200, 400, 1000, 32767, 32768, 100000], 0),
            ];
            foreach (var (member, values, readBack) in ignored)
                foreach (var value in values)
                    rows.Add(member, value, readBack);
            return rows;
        }
    }

    [Theory]
    [MemberData(nameof(AcceptedSettings))]
    public async Task Accepted_settings_read_back_the_device_value(string member, int value, int readBack)
    {
        await RunWithDevice($"""
            Dim p As Object
            Set p = Printer
            p.{member} = {value}
            Debug.Print p.{member}
            """);
        AssertDebugLog([member == "Zoom" ? new Vb6Value((long)readBack) : new Vb6Value(readBack)]);
    }

    public static TheoryData<string, int> InvalidSettings
    {
        get
        {
            var rows = new TheoryData<string, int>();
            (string Member, int[] Values)[] rejected =
            [
                ("Orientation", [-1, 0, 3]),
                ("PaperSize", [-1, 0, 2, 4, 10, .. Enumerable.Range(14, 28), 256, 999]),
                ("Copies", [-1, 0, 1000, 9999, 32767]),
                ("Duplex", [-1, 0, 4]),
                ("PaperBin", [-1, 0, 12, 13, 15, 16, 256, 257, 32767]),
                ("PrintQuality", [-5, 0]),
                ("ColorMode", [-1, 0, 3]),
                ("Zoom", [-1, 0]),
            ];
            foreach (var (member, values) in rejected)
                foreach (var value in values)
                    rows.Add(member, value);
            return rows;
        }
    }

    [Theory]
    [MemberData(nameof(InvalidSettings))]
    public async Task Invalid_settings_raise_380_and_leave_the_value_unchanged(string member, int value)
    {
        await RunWithDevice($"""
            Dim p As Object, before As Variant
            Set p = Printer
            before = p.{member}
            On Error Resume Next
            p.{member} = {value}
            Debug.Print Err.Number, p.{member} = before
            """);
        AssertDebugLog([new(380L), true]);
    }

    public static TheoryData<bool, int, int, int, int, bool> PaperDimensions
    {
        get
        {
            var rows = new TheoryData<bool, int, int, int, int, bool>();
            (int Paper, int Orientation, int Width, int Height, bool ReadSheetSize)[] measured =
            [
                (1, 1, 12240, 15840, true),
                (3, 1, 15840, 24480, false),
                (5, 1, 12240, 20160, false),
                (6, 1, 7920, 12240, false),
                (7, 1, 10440, 15120, false),
                (8, 1, 16838, 23810, false),
                (9, 1, 11906, 16838, true),
                (11, 1, 8390, 11906, true),
                (12, 1, 14570, 20635, false),
                (13, 1, 10318, 14570, false),
                (1, 2, 15840, 12240, true),
                (9, 2, 16838, 11906, true),
                (11, 2, 11906, 8390, false),
            ];
            foreach (var (paper, orientation, width, height, readSheetSize) in measured)
            {
                rows.Add(true, paper, orientation, width, height, readSheetSize);
                rows.Add(false, paper, orientation, width, height, readSheetSize);
            }
            return rows;
        }
    }

    [Theory]
    [MemberData(nameof(PaperDimensions))]
    public async Task Paper_and_orientation_set_the_measured_dimensions(
        bool metric, int paper, int orientation, int width, int height, bool readSheetSize)
    {
        await RunWithDevice($"""
            Dim p As Object
            Set p = Printer
            p.PaperSize = {paper}
            p.Orientation = {orientation}
            Debug.Print p.ScaleWidth, p.ScaleHeight
            {(readSheetSize ? "Debug.Print p.Width, p.Height" : "")}
            """, metric: metric);
        List<Vb6Value> expected = [new((float)width), new((float)height)];
        if (readSheetSize)
            expected.AddRange([new((long)width), new((long)height)]);
        AssertDebugLog(expected);
    }

    [Fact]
    public async Task A5_landscape_is_used_by_each_page()
    {
        var output = new RecordingOutput();
        await RunWithDevice("""
            Dim p As Object
            Set p = Printer
            p.PaperSize = 11
            p.Orientation = 2
            Printer.Print "abc"
            Printer.NewPage
            Printer.Print "bbb"
            Printer.NewPage
            Printer.Print "x"
            Printer.EndDoc
            """, output);
        output.Jobs.Should().ContainSingle().Which.Pages.Should().HaveCount(3)
            .And.OnlyContain(page => page.Width == 595.32f && page.Height == 419.52f);
    }

    [Theory]
    [InlineData("Orientation", 2, 841.92f, 595.32f)]
    [InlineData("PaperSize", 11, 419.52f, 595.32f)]
    public async Task A_setting_between_pages_sizes_only_the_next_page(string member, int value, float width, float height)
    {
        var output = new RecordingOutput();
        await RunWithDevice($"""
            Dim p As Object
            Set p = Printer
            Printer.Print "abc"
            Printer.NewPage
            p.{member} = {value}
            Printer.Print "bbb"
            Printer.EndDoc
            """, output);
        output.Jobs.Should().ContainSingle().Which.Pages.Select(page => (page.Width, page.Height)).Should()
            .Equal((595.32f, 841.92f), (width, height));
    }

    [Fact]
    public async Task A_line_that_no_longer_fits_the_smaller_page_starts_another_page()
    {
        // The 94-pixel line at pixel 4868 crosses A5's 4961-pixel bottom, using the measured row 4 fit rule
        // and #7299's A5 dimensions.
        var output = new RecordingOutput();
        await RunWithDevice("""
            Dim p As Object
            Set p = Printer
            Printer.FontSize = 10
            Printer.Print "abc"
            Printer.NewPage
            p.PaperSize = 11
            Printer.CurrentY = 11683.2
            Printer.Print "x"
            Printer.EndDoc
            """, output);
        var pages = output.Jobs.Should().ContainSingle().Which.Pages;
        pages.Should().HaveCount(3);
        pages[1].Runs.Should().BeEmpty();
        pages[2].Runs.Should().ContainSingle().Which.Text.Should().Be("x");
        pages[2].Height.Should().Be(595.32f);
    }

    [Theory]
    [InlineData("Orientation", 1)]
    [InlineData("Orientation", 2)]
    [InlineData("Orientation", 3)]
    [InlineData("PaperSize", 9)]
    [InlineData("PaperSize", 11)]
    [InlineData("PaperSize", 999)]
    [InlineData("Copies", 1)]
    [InlineData("Copies", 0)]
    [InlineData("Duplex", 4)]
    [InlineData("PaperBin", 15)]
    [InlineData("PrintQuality", 0)]
    [InlineData("ColorMode", 3)]
    [InlineData("Zoom", -1)]
    public async Task A_page_with_output_refuses_the_setting_before_validating_its_value(string member, int value)
    {
        await RunWithDevice($"""
            Dim p As Object, before As Variant
            Set p = Printer
            before = p.{member}
            Printer.Print "abc"
            On Error Resume Next
            p.{member.ToLowerInvariant()} = {value}
            Debug.Print Err.Number, Err.Description, p.{member} = before, p.TrackDefault
            """);
        AssertDebugLog([new(396L), $"'{member}' property cannot be set within a page", true, true]);
    }

    [Theory]
    [InlineData("Orientation", 3)]
    [InlineData("PaperSize", 999)]
    [InlineData("Copies", 0)]
    [InlineData("PaperBin", 15)]
    public async Task An_invalid_setting_between_pages_raises_380(string member, int value)
    {
        await RunWithDevice($"""
            Dim p As Object
            Set p = Printer
            Printer.Print "abc"
            Printer.NewPage
            On Error Resume Next
            p.{member} = {value}
            Debug.Print Err.Number
            """);
        AssertDebugLog([new(380L)]);
    }

    [Theory]
    [InlineData("EndDoc", "Printer.Print \"abc\"")]
    [InlineData("EndDoc", "")]
    [InlineData("KillDoc", "Printer.Print \"abc\"")]
    [InlineData("KillDoc", "")]
    public async Task Ending_or_killing_a_document_restores_settings_but_keeps_TrackDefault(string method, string print)
    {
        await RunWithDevice($"""
            Dim p As Object
            Set p = Printer
            p.Orientation = 2
            p.PaperSize = 11
            p.Copies = 2
            p.Duplex = 1
            p.PaperBin = 7
            p.TrackDefault = False
            {print}
            Printer.{method}
            Debug.Print p.Orientation, p.PaperSize, p.Copies, p.Duplex, p.PaperBin, p.TrackDefault
            """, new RecordingOutput());
        AssertDebugLog([new(1), new(9), new(1), new(0), new(15), false]);
    }

    [Theory]
    [InlineData("Set Printer = Printers(0)", false)]
    [InlineData("p.TrackDefault = True", true)]
    public async Task Reselecting_the_idle_device_restores_settings_and_keeps_font_and_position(string selection, bool tracks)
    {
        await RunWithDevice($"""
            Dim p As Object
            Set p = Printer
            p.Orientation = 2
            p.PaperSize = 11
            p.Copies = 2
            p.FontSize = 14
            p.CurrentX = 500
            {selection}
            Debug.Print p.Orientation, p.PaperSize, p.Copies, p.FontSize, p.CurrentX, p.TrackDefault
            """);
        AssertDebugLog([new(1), new(9), new(1), new(14.04f), new(500f), tracks]);
    }

    [Fact]
    public async Task Selecting_the_idle_device_stops_tracking_the_default()
    {
        await RunWithDevice("""
            Set Printer = Printers(0)
            Debug.Print Printer.TrackDefault
            """);
        AssertDebugLog([false]);
    }

    [Fact]
    public async Task Selecting_the_device_with_a_document_open_delivers_it_once()
    {
        var output = new RecordingOutput();
        await RunWithDevice("""
            Dim p As Object
            Set p = Printer
            p.Orientation = 2
            Printer.Print "abc";
            Set Printer = Printers(0)
            Debug.Print p.Orientation, p.CurrentX, p.TrackDefault
            Printer.EndDoc
            """, output);
        AssertDebugLog([new(1), new(0f), false]);
        var page = output.Jobs.Should().ContainSingle().Which.Pages.Should().ContainSingle().Which;
        page.Width.Should().Be(841.92f);
        page.Height.Should().Be(595.32f);
    }

    [Theory]
    [InlineData("Orientation", 1, 0)]
    [InlineData("PaperSize", 11, 0)]
    [InlineData("Copies", 1, 0)]
    [InlineData("Duplex", 1, 0)]
    [InlineData("PrintQuality", 300, 0)]
    [InlineData("ColorMode", 1, 0)]
    [InlineData("Zoom", 50, 0)]
    [InlineData("Orientation", 3, 380)]
    [InlineData("PaperBin", 15, 380)]
    public async Task A_setting_write_outside_a_page_stops_tracking_the_default(string member, int value, long error)
    {
        await RunWithDevice($"""
            Dim p As Object
            Set p = Printer
            p.TrackDefault = True
            On Error Resume Next
            p.{member} = {value}
            Debug.Print Err.Number, p.TrackDefault
            """);
        AssertDebugLog([new(error), false]);
    }

    [Theory]
    [InlineData("5", true, "")]
    [InlineData("0", false, "")]
    [InlineData("False", false, "Printer.Print \"abc\"")]
    public async Task TrackDefault_writes_store_a_Boolean(string value, bool tracks, string print)
    {
        await RunWithDevice($"""
            Dim p As Object
            Set p = Printer
            {print}
            p.TrackDefault = {value}
            Debug.Print p.TrackDefault
            """);
        AssertDebugLog([tracks]);
    }

    [Theory]
    [InlineData("rv = Printer.Orientation")]
    [InlineData("Printer.FontSize = 12")]
    [InlineData("Printer.CurrentX = 100")]
    [InlineData("Printer.ForeColor = 255")]
    [InlineData("Printer.Print \"abc\"")]
    [InlineData("Printer.NewPage")]
    [InlineData("Printer.EndDoc")]
    [InlineData("Printer.KillDoc")]
    [InlineData("Printer.Print \"abc\"\nPrinter.EndDoc")]
    [InlineData("Printer.Print \"abc\"\nPrinter.KillDoc")]
    public async Task Other_operations_keep_tracking_the_default(string action)
    {
        await RunWithDevice($"""
            Dim rv As Variant
            {action}
            Debug.Print Printer.TrackDefault
            """, new RecordingOutput());
        AssertDebugLog([true]);
    }

    [Fact]
    public async Task A_restricted_face_is_a_printer_error_by_the_shared_embedding_rule()
    {
        var run = () => RunWithDevice("Printer.Print \"abc\"", source: new FixtureSource(restricted: true));
        var error = (await run.Should().ThrowAsync<VBRunTimeException>()).Which;
        error.Error.Should().Be(VBStandardError.PrinterError);
        error.Message.Should().Contain("Arial (RestrictedEmbedding)");
    }

    // #8551: Arial isn't on most Linux machines, and it's the Printer's own font.
    [Fact]
    public async Task A_font_that_is_not_installed_prints_in_the_one_it_was_measured_in()
    {
        var output = new RecordingOutput();
        var interpreter = InterpreterWithDevice("Printer.Print \"abc\"\nPrinter.EndDoc", output,
            source: new FixtureSource(only: FixtureSource.Substitute));
        interpreter.PrinterMetrics = new OracleMetrics(FixtureSource.Substitute);

        await interpreter.Execute();

        var page = output.Jobs.Should().ContainSingle().Which.Pages.Should().ContainSingle().Which;
        page.Items.OfType<PdfGlyphRun>().Should().ContainSingle().Which.Text.Should().Be("abc");
    }

    [Fact]
    public async Task Text_printed_in_a_substitute_can_be_selected_in_the_saved_document()
    {
        var folder = Directory.CreateTempSubdirectory("hexide-print-");
        try
        {
            var interpreter = InterpreterWithDevice("Printer.Print \"abc\"\nPrinter.EndDoc", null,
                source: new FixtureSource(only: FixtureSource.Substitute));
            interpreter.PrinterMetrics = new OracleMetrics(FixtureSource.Substitute);
            interpreter.PrinterOutput = new FolderPrinterOutput(folder.FullName);

            await interpreter.Execute();

            var pdf = await File.ReadAllBytesAsync(folder.GetFiles("*.pdf").Should().ContainSingle().Which.FullName,
                TestContext.Current.CancellationToken);
            // A reader selects and searches text by the font's map from glyphs to characters.
            var map = PdfTestStreams.Read(pdf).Select(Encoding.Latin1.GetString)
                .Should().ContainSingle(stream => stream.Contains("begincmap", StringComparison.Ordinal)).Which;
            Characters(map).Should().Contain(['a', 'b', 'c']);
        }
        finally { folder.Delete(recursive: true); }

        static IEnumerable<char> Characters(string map)
        {
            foreach (Match one in Regex.Matches(map, @"(?m)^<[0-9A-Fa-f]+> <([0-9A-Fa-f]{4})>$"))
                yield return (char)Convert.ToInt32(one.Groups[1].Value, 16);
            foreach (Match range in Regex.Matches(map, @"(?m)^<([0-9A-Fa-f]+)> <([0-9A-Fa-f]+)> <([0-9A-Fa-f]{4})>$"))
                for (var step = 0; step <= Convert.ToInt32(range.Groups[2].Value, 16) - Convert.ToInt32(range.Groups[1].Value, 16); step++)
                    yield return (char)(Convert.ToInt32(range.Groups[3].Value, 16) + step);
        }
    }

    [Fact]
    public async Task The_program_s_own_handler_runs_where_no_font_can_print()
    {
        var interpreter = InterpreterWithDevice("""
            Sub PrintIt()
            On Error GoTo Failed
            Printer.Print "abc"
            Debug.Print "printed"
            Exit Sub
            Failed:
            Debug.Print Err.Number & " " & Err.Description
            End Sub
            PrintIt
            Debug.Print "goes on"
            """, new RecordingOutput(), source: new FixtureSource(only: "none of these"));
        interpreter.PrinterMetrics = new OracleMetrics(FixtureSource.Substitute);

        try { await interpreter.Execute(); }
        finally { interpreter.DiscardPrinting(); }

        AssertDebugLog(["482 Printer error", "goes on"]);
    }

    [Fact]
    public async Task Text_the_font_has_no_character_for_is_a_printer_error()
    {
        var run = () => RunWithDevice("Printer.Print ChrW$(&H65E5)", new RecordingOutput());
        (await run.Should().ThrowAsync<VBRunTimeException>()).Which.Error.Should().Be(VBStandardError.PrinterError);
    }

    private async Task RunWithDevice(string code, RecordingOutput? output = null, bool metric = true, FixtureSource? source = null)
    {
        var interpreter = InterpreterWithDevice(code, output, metric, source);
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-US"));
        try { await interpreter.Execute(); }
        finally { interpreter.DiscardPrinting(); }
    }

    private BasicInterpreter InterpreterWithDevice(string code, RecordingOutput? output, bool metric = true,
        FixtureSource? source = null)
    {
        var interpreter = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, code)
        {
            PrinterRegion = new RegionInfo(metric ? "DE" : "US"),
        };
        SetupDevice(interpreter, output, source);
        return interpreter;
    }

    private static void SetupDevice(BasicInterpreter interpreter, RecordingOutput? output, FixtureSource? source = null)
    {
        interpreter.PrinterMetrics = new OracleMetrics();
        interpreter.PrinterFontSource = _ => source ?? new FixtureSource();
        if (output is not null)
            interpreter.PrinterOutput = output;
    }

    private sealed class RecordingOutput : IPrinterOutput
    {
        internal List<(string Title, IReadOnlyList<PdfPage> Pages)> Jobs { get; } = [];
        internal List<int> Copies { get; } = [];
        internal int Failures { get; set; }

        public void Deliver(string title, IReadOnlyList<PdfPage> pages, int copies = 1)
        {
            if (Failures-- > 0)
                throw VbPrinter.Failed("The first ones fail.");
            Jobs.Add((title, pages));
            Copies.Add(copies);
        }
    }

    private sealed class FixtureSource(bool restricted = false, string? only = null) : IPdfFontSource
    {
        internal const string Substitute = "Liberation Sans";

        public PdfFontCandidate? Family(string family)
        {
            if (only is not null && family != only)
                return null;
            var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Pdf", "HexPrintTest.ttf"));
            if (restricted)
            {
                var count = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(4));
                for (var table = 12; table < 12 + 16 * count; table += 16)
                    if (bytes.AsSpan(table, 4).SequenceEqual("OS/2"u8))
                    {
                        var offset = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(table + 8));
                        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(offset + 8), 2);
                        break;
                    }
            }
            return new PdfFontCandidate(SKData.CreateCopy(bytes), 0);
        }

        public PdfFontCandidate? ForCharacter(string family, int codePoint) => null;
    }

    private sealed class OracleMetrics(string? substitute = null) : IPrinterTextMetrics
    {
        public string? Family(string family) =>
            family.Equals("Arial", StringComparison.OrdinalIgnoreCase) ? "Arial"
            : family.Equals("Courier New", StringComparison.OrdinalIgnoreCase) ? "Courier New" : null;
        public IPrinterFontMetrics Open(PrinterTextStyle style) => new OracleFont(style, substitute);
    }

    private sealed class OracleFont(PrinterTextStyle style, string? substitute) : IPrinterFontMetrics
    {
        public string? Substitute => substitute;
        public int Height => style.Pixels == 100 ? 112 : style.Family == "Courier New" ? 89 : 94;
        public int Ascent => 75;
        public int ColumnWidth => style.Family == "Courier New" ? 50 : 37;

        public int Measure(string text, int[]? offsets)
        {
            if (offsets is not null)
                for (var index = 0; index < offsets.Length; index++)
                    offsets[index] = text == "Hello, World" && index == 8 ? 276 : index * 35;

            if (style.Family == "Courier New")
                return text.Length * 50;

            return text switch
            {
                "" => 0, " " => 23, "abc" => 136, "a" or "b" or "h" => 47, "c" => 42, "g" => 47,
                "x" => 43, "i" => 19, "W" => 83, "iiii" => 76, "Hello" => 193, "y" => 41,
                "abcdefgh" => 210, "abcdefghij" => 386, "bbb" or "123" => 141,
                " 5 " or " 6 " => 93, "-5 " => 98, "-5" => 75, "True" => 171, " 1.5 " => 163,
                "Null" => 146, "1/2/2000 " => 445, "ab" or "dd" => 94, "d" => 47, "abcdefghijk" => 428, "killed" => 228, "kept" => 190, "Hello, World" => 461,
                _ => throw new InvalidOperationException(text),
            };
        }

        public void Dispose() { }
    }
}
