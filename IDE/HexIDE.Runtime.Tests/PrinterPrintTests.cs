using System.Globalization;
using System.Buffers.Binary;
using HexIDE.Pdf;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Printing;
using HexIDE.Runtime.ProjectElements;
using SkiaSharp;

namespace HexIDE.Runtime.Tests;

// #7107, measured by VB6 SP6 in oracle PRs #7240 and #7271, native and p-code.
public class PrinterPrintTests : BaseVBTestFixture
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
    [InlineData("Printer.Print\nSet Printer = Printers(0)", "selection with a document open")]
    [InlineData("Printer.Print\nPrinter.EndDoc", "saving a printed document")]
    public async Task Deferred_cases_report_their_issue(string code, string member)
    {
        var run = () => RunWithDevice(code);
        var refusal = await run.Should().ThrowAsync<NotImplementedException>();
        refusal.Which.Message.Should().Contain(member).And.Contain("#7107");
    }

    [Fact]
    public async Task A_restricted_face_is_refused_by_the_shared_embedding_rule()
    {
        var run = () => RunWithDevice("Printer.Print \"abc\"", source: new FixtureSource(restricted: true));
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*RestrictedEmbedding*#7107*");
    }

    private async Task RunWithDevice(string code, RecordingOutput? output = null, bool metric = true, FixtureSource? source = null)
    {
        var interpreter = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, code)
        {
            PrinterRegion = new RegionInfo(metric ? "DE" : "US"),
        };
        SetupDevice(interpreter, output, source);
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-US"));
        try { await interpreter.Execute(); }
        finally { interpreter.DiscardPrinting(); }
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
        public void Deliver(string title, IReadOnlyList<PdfPage> pages) => Jobs.Add((title, pages));
    }

    private sealed class FixtureSource(bool restricted = false) : IPdfFontSource
    {
        public PdfFontCandidate Family(string family)
        {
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

    private sealed class OracleMetrics : IPrinterTextMetrics
    {
        public string? Family(string family) =>
            family.Equals("Arial", StringComparison.OrdinalIgnoreCase) ? "Arial"
            : family.Equals("Courier New", StringComparison.OrdinalIgnoreCase) ? "Courier New" : null;
        public IPrinterFontMetrics Open(PrinterTextStyle style) => new OracleFont(style);
    }

    private sealed class OracleFont(PrinterTextStyle style) : IPrinterFontMetrics
    {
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
