using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// The Line control at run time and in the designer (#163). Every expectation was measured on vb6.exe, native and
/// p-code agreeing, by reading members back and by reading pixels with <c>Point</c> on a painted form (the oracle's
/// "The Line control").
/// </summary>
public class LineControlTests : WindowTestFixture
{
    private static string Form(string scale, string controls) =>
        "VERSION 5.00\r\n"
      + "Begin VB.Form Form1 \r\n"
      + "   Caption         =   \"Form1\"\r\n"
      + scale
      + controls
      + "End\r\n"
      + "Attribute VB_Name = \"Form1\"\r\n";

    private const string Pixel =
        "   ClientHeight    =   3600\r\n   ClientWidth     =   4800\r\n   ScaleHeight     =   240\r\n"
      + "   ScaleMode       =   3  'Pixel\r\n   ScaleWidth      =   320\r\n";

    private const string Twips = "   ClientHeight    =   3000\r\n   ClientWidth     =   4000\r\n";

    // The About Dialog's.
    private const string User =
        "   ClientHeight    =   3555\r\n   ClientWidth     =   5730\r\n   ScaleHeight     =   2453.724\r\n"
      + "   ScaleMode       =   0  'User\r\n   ScaleWidth      =   5380.766\r\n";

    private static string Line(string name, string props = "", int? index = null) =>
        $"   Begin VB.Line {name} \r\n"
      + (index is { } i ? $"      Index           =   {i}\r\n" : "")
      + props
      + "   End\r\n";

    private static string At(double x1, double y1, double x2, double y2) =>
        string.Create(CultureInfo.InvariantCulture,
            $"      X1              =   {x1}\r\n      X2              =   {x2}\r\n      Y1              =   {y1}\r\n      Y2              =   {y2}\r\n");

    private const string User3000 = "   ClientWidth = 3000\r\n   ClientHeight = 3000\r\n   ScaleMode = 0\r\n";
    private const string ShiftedScale = "ScaleLeft = 10|ScaleTop = 20|ScaleWidth = 100|ScaleHeight = 50";
    private const string UpwardScale = "ScaleTop = 100|ScaleWidth = 100|ScaleHeight = -100";

    private static string ScaleLines(string scale, string indent) =>
        scale.Length == 0 ? "" : indent + scale.Replace("|", "\r\n" + indent) + "\r\n";

    private static string Picture(string scale, string line, bool bordered = false) =>
        "   Begin VB.PictureBox Picture1\r\n"
        + (bordered ? "      Width = 3060\r\n      Height = 3060\r\n" : "      Width = 3000\r\n      Height = 3000\r\n      BorderStyle = 0\r\n")
        + ScaleLines(scale, "      ") + "   " + line.TrimEnd().Replace("\r\n", "\r\n   ") + "\r\n   End\r\n";

    private static string PrintEnds(string name) =>
        $"Debug.Print CStr({name}.X1) & \" \" & CStr({name}.Y1) & \" \" & CStr({name}.X2) & \" \" & CStr({name}.Y2)";

    private static async Task<string[]> ReadFormEnds(string frm, string name)
    {
        var printed = await ContainerRuntimeHarness.RunSubMain(frm, $$"""
            Sub Main()
                Load Form1
                {{PrintEnds("Form1." + name)}}
                Form1.ScaleMode = 1
                {{PrintEnds("Form1." + name)}}
                Unload Form1
            End Sub
            """);
        return printed.Select(value => (string)value.Value!).ToArray();
    }

    private static async Task<List<string>> Run(string frm, string code)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(frm);
        return (await ContainerRuntimeHarness.Run(ctx, env, code + "\r\n")).Select(v => v.Value?.ToString() ?? "").ToList();
    }

    [AvaloniaFact]
    public async Task A_line_with_nothing_set_reads_VB6s_defaults_with_VB6s_types()
    {
        var printed = await Run(Form(Pixel, Line("LineBare")), """
            Debug.Print TypeName(LineBare)
            Debug.Print LineBare.X1 & " " & LineBare.Y1 & " " & LineBare.X2 & " " & LineBare.Y2
            Debug.Print Hex(LineBare.BorderColor) & " " & LineBare.BorderStyle & " " & LineBare.BorderWidth & " " & LineBare.DrawMode & " " & LineBare.Visible
            Debug.Print TypeName(LineBare.X1) & " " & TypeName(LineBare.BorderWidth) & " " & TypeName(LineBare.BorderStyle) & " " & TypeName(LineBare.BorderColor) & " " & TypeName(LineBare.DrawMode)
            """);

        printed.Should().Equal("Line", "0 0 0 0", "80000008 1 1 13 True", "Single Integer Integer Long Integer");
    }

    [AvaloniaFact]
    public async Task On_a_pixel_form_the_file_is_in_pixels_and_a_coordinate_is_held_as_whole_twips()
    {
        var printed = await Run(Form(Pixel, Line("LineP", At(150, 45, 300, 45))), """
            Debug.Print LineP.X1 & " " & LineP.X2 & " " & LineP.Y1
            LineP.X1 = 10.5
            Debug.Print CStr(LineP.X1)
            LineP.X1 = 10.4
            Debug.Print CStr(LineP.X1)
            LineP.X1 = 11.5
            Debug.Print CStr(LineP.X1)
            LineP.X1 = -5
            Debug.Print CStr(LineP.X1)
            LineP.X1 = "12"
            Debug.Print CStr(LineP.X1)
            """);

        // 10.5 pixels is 157.5 twips, held as 158; 11.5 is 172.5, held as 172. Half to even.
        printed.Should().Equal("150 300 45", "10.53333", "10.4", "11.46667", "-5", "12");
    }

    [AvaloniaFact]
    public async Task On_a_user_scale_form_a_coordinate_reads_back_through_the_scales_Single_factor()
    {
        var printed = await Run(Form(User, Line("LineU", At(84.515, 1687.583, 5309.398, 1687.583))), """
            Debug.Print CStr(LineU.X1) & " " & CStr(LineU.X2) & " " & CStr(LineU.Y1)
            """);

        // 84.515 is 90 twips, and 1687.583 is 2445. Divided by the twips per unit in Single precision they read
        // 84.51466 and 1687.583, as VB6 reads them; in Double they would be 84.51465 and 1687.582.
        printed.Should().Equal("84.51466 5309.398 1687.583");
    }

    [AvaloniaTheory]
    [InlineData("   ScaleLeft       =   0\r\n   ScaleTop        =   100\r\n", "0 3000 4000 3000")]
    [InlineData("   ScaleLeft       =   -12.5\r\n", "500 0 4500 0")]
    public async Task A_form_whose_scale_has_its_own_origin_loads_the_ends_relative_to_it(string origin, string twips)
    {
        // #7556's 4000-by-3000 form cases, including a y-up graph whose origin is at the bottom.
        var frm = Form("   ClientHeight    =   3000\r\n   ClientWidth     =   4000\r\n   ScaleHeight     =   -100\r\n"
                       + origin + "   ScaleMode       =   0  'User\r\n   ScaleWidth      =   100\r\n",
            Line("Axis", At(0, 0, 100, 0)));

        (await ReadFormEnds(frm, "Axis")).Should().Equal("0 0 100 0", twips);
    }

    // SP6 native and p-code, the-line-control.md, "A Line saved in a container with a User scale" (#7556).
    [AvaloniaTheory]
    [InlineData("ScaleWidth = 100|ScaleHeight = 50", 10, 5, 60, 45, "10 5 60 45", "300 300 1800 2700")]
    [InlineData(ShiftedScale, 20, 25, 90, 65, "20 25 90 65", "300 300 2400 2700")]
    [InlineData(UpwardScale, 10, 90, 60, 20, "10 90 60 20", "300 300 1800 2400")]
    [InlineData("ScaleLeft = 100|ScaleWidth = -100|ScaleHeight = 100", 90, 10, 20, 60, "90 10 20 60", "300 300 2400 1800")]
    [InlineData("", 300, 310, 1500, 1510, "300 310 1500 1510", "300 310 1500 1510")]
    [InlineData("ScaleLeft = 10|ScaleTop = 20", 310, 330, 1510, 1530, "310 330 1510 1530", "300 310 1500 1510")]
    [InlineData("ScaleWidth = 2000|ScaleHeight = 2000", 1, 3, 5, 7, "1.333333 2.666667 5.333333 6.666667", "2 4 8 10")]
    [InlineData("ScaleWidth = 100", 10, 300, 60, 1500, "10 300 60 1500", "300 300 1800 1500")]
    [InlineData("ScaleWidth = 12.5|ScaleHeight = 7.25", 1.25, 0.75, 10.5, 6.5, "1.25 0.7491667 10.5 6.500834", "300 310 2520 2690")]
    [InlineData("ScaleWidth = 100|ScaleHeight = 50", 10, 5, 60, 45, "10 5 60 45", "300 300 1800 2700", true)]
    public async Task Saved_User_scale_PictureBox_Line_ends_read_in_units_then_twips(string scale, double x1, double y1,
        double x2, double y2, string loaded, string twips, bool bordered = false)
    {
        var frm = Form(Twips, Picture("ScaleMode = 0" + (scale.Length == 0 ? "" : "|" + scale),
            Line("Ln", At(x1, y1, x2, y2)), bordered));
        var print = PrintEnds("Ln");

        (await Run(frm, $"{print}\r\nPicture1.ScaleMode = 1\r\n{print}")).Should().Equal(loaded, twips);
    }

    // the-coordinate-system-scalemode-scale-scalex-and-scaley.md, "On Form1 and its controls" (#4693). In Double three of the
    // four ends come out a twip short.
    [AvaloniaFact]
    public async Task Saved_User_scale_ends_are_worked_out_in_Single()
    {
        var frm = Form(Twips, "   Begin VB.PictureBox Picture1\r\n      Width = 2355\r\n      Height = 1755\r\n      BorderStyle = 0\r\n"
            + "      ScaleMode = 0\r\n      ScaleWidth = 100\r\n      ScaleHeight = 100\r\n   "
            + Line("Ln", At(10, 10, 90, 90)).TrimEnd().Replace("\r\n", "\r\n   ") + "\r\n   End\r\n");
        var print = PrintEnds("Ln");

        (await Run(frm, $"{print}\r\nPicture1.ScaleMode = 1\r\n{print}"))
            .Should().Equal("10.02123 10.02849 90.02123 89.97151", "236 176 2120 1579");
    }

    [AvaloniaFact]
    public void A_saved_User_scale_in_a_PictureBox_that_is_all_border_refuses_a_Line()
    {
        var frm = Form(Twips, Picture("ScaleMode = 0|ScaleWidth = 100|ScaleHeight = 100", Line("Ln", At(10, 10, 90, 90)), bordered: true)
            .Replace("Width = 3060", "Width = 60"));

        var act = () => ContainerRuntimeHarness.Spawn(frm);

        act.Should().Throw<NotImplementedException>();
    }

    // A Line in a UserControl is in twips, whatever scale it came from: the-line-control.md, "Controls placed in a ControlContainer
    // UserControl are in twips". A move there out of a User scale follows from it, and wasn't run by itself.
    [AvaloniaFact]
    public void A_Line_moved_into_a_UserControl_reads_in_twips()
    {
        var line = new VBLine(20, 25, 90, 65);
        line.Resolve((30, 60), (10, 20));
        line.Read(0).Should().Be(20);

        line.UseTwips();

        new[] { line.Read(0), line.Read(1), line.Read(2), line.Read(3) }.Should().Equal(300, 300, 2400, 2700);
        line.Write(0, 600);
        line.Read(0).Should().Be(600);
    }

    [AvaloniaTheory]
    [InlineData(ShiftedScale, 20, 25, 90, 65, "20 25 90 65", "300 300 2400 2700")]
    [InlineData(UpwardScale, 10, 90, 60, 20, "10 90 60 20", "300 300 1800 2400")]
    public async Task Saved_User_scale_form_Line_ends_read_in_units_then_twips(string scale, int x1, int y1, int x2, int y2,
        string loaded, string twips)
    {
        var frm = Form(User3000 + ScaleLines(scale, "   "), Line("Ln", At(x1, y1, x2, y2)));

        (await ReadFormEnds(frm, "Ln")).Should().Equal(loaded, twips);
    }

    // A loaded element takes the template's endpoints (#163), here using #7556's shifted-scale row.
    [AvaloniaFact]
    public async Task A_Line_array_element_loads_in_its_templates_saved_scale_and_origin()
    {
        var frm = Form(Twips, Picture("ScaleMode = 0|" + ShiftedScale, Line("Ln", At(20, 25, 90, 65), 0)));
        var print = PrintEnds("Ln(1)");

        var printed = await Run(frm, $"Load Ln(1)\r\n{print}\r\nPicture1.ScaleMode = 1\r\n{print}");

        printed.Should().Equal("20 25 90 65", "300 300 2400 2700");
    }

    // One missing extent is measured in #7556. Explicit zero is still unmeasured.
    [AvaloniaTheory]
    [InlineData("ScaleWidth = 0|ScaleHeight = 50", false)]
    [InlineData("ScaleWidth = 100|ScaleHeight = 0", false)]
    [InlineData("ScaleWidth = 0|ScaleHeight = 50", true)]
    [InlineData("ScaleWidth = 100|ScaleHeight = 0", true)]
    public void A_saved_User_scale_with_an_explicit_zero_extent_refuses_a_Line(string scale, bool picture)
    {
        var line = Line("Ln", At(10, 5, 60, 45));
        var frm = picture ? Form(Twips, Picture("ScaleMode = 0|" + scale, line))
            : Form(User3000 + ScaleLines(scale, "   "), line);

        var act = () => ContainerRuntimeHarness.Spawn(frm);

        act.Should().Throw<NotImplementedException>();
    }

    [AvaloniaFact]
    public async Task On_a_twips_form_a_fractional_coordinate_rounds_half_to_even()
    {
        var printed = await Run(Form(Twips, Line("LineT", At(100.5, 500.75, 2000.25, 1500))), """
            Debug.Print LineT.X1 & " " & LineT.X2 & " " & LineT.Y1 & " " & LineT.Y2
            """);

        printed.Should().Equal("100 2000 501 1500");
    }

    [AvaloniaFact]
    public async Task What_a_Line_refuses_is_380_and_what_it_takes_it_converts()
    {
        var printed = await Run(Form(Pixel, Line("LineP", At(150, 45, 300, 45))), """
            On Error Resume Next
            LineP.BorderWidth = 0
            Debug.Print "width 0: " & Err.Number & " " & LineP.BorderWidth
            Err.Clear
            LineP.BorderWidth = 2.5
            Debug.Print "width 2.5: " & Err.Number & " " & LineP.BorderWidth
            Err.Clear
            LineP.BorderWidth = 8193
            Debug.Print "width 8193: " & Err.Number & " " & LineP.BorderWidth
            Err.Clear
            LineP.BorderStyle = 7
            Debug.Print "style 7: " & Err.Number & " " & LineP.BorderStyle
            Err.Clear
            LineP.BorderStyle = -1
            Debug.Print "style -1: " & Err.Number & " " & LineP.BorderStyle
            Err.Clear
            LineP.BorderStyle = 6
            Debug.Print "style 6: " & Err.Number & " " & LineP.BorderStyle
            Err.Clear
            LineP.DrawMode = 0
            Debug.Print "mode 0: " & Err.Number & " " & LineP.DrawMode
            Err.Clear
            LineP.DrawMode = 17
            Debug.Print "mode 17: " & Err.Number & " " & LineP.DrawMode
            Err.Clear
            LineP.DrawMode = 16
            Debug.Print "mode 16: " & Err.Number & " " & LineP.DrawMode
            Err.Clear
            LineP.BorderColor = -1
            Debug.Print "color -1: " & Err.Number & " " & Hex(LineP.BorderColor)
            Err.Clear
            LineP.Visible = False
            Debug.Print "visible: " & Err.Number & " " & LineP.Visible
            Err.Clear
            LineP.Tag = "t"
            Debug.Print "tag: " & Err.Number & " " & LineP.Tag
            """);

        printed.Should().Equal(
            "width 0: 380 1", "width 2.5: 0 2", "width 8193: 0 8193",
            "style 7: 380 1", "style -1: 380 1", "style 6: 0 6",
            "mode 0: 380 13", "mode 17: 380 13", "mode 16: 0 16",
            "color -1: 380 80000008", "visible: 0 False", "tag: 0 t");
    }

    [AvaloniaFact]
    public async Task A_line_has_no_Left()
    {
        // vb6.exe refuses `LineP.Left` at compile time, "Method or data member not found", and late-bound it is 438.
        var act = () => Run(Form(Pixel, Line("LineP", At(150, 45, 300, 45))), "Debug.Print LineP.Left");

        await act.Should().ThrowAsync<VBMethodOrDataMemberNotFoundException>();
    }

    [AvaloniaFact]
    public async Task A_line_control_array_counts_loads_from_its_first_element_and_unloads()
    {
        var printed = await Run(Form(Pixel, Line("Line1", At(10, 30, 20, 30), 0) + Line("Line1", At(11, 31, 21, 31), 1)), """
            Debug.Print Line1.Count & " " & Line1.UBound & " " & Line1(1).X1
            Load Line1(2)
            Debug.Print Line1(2).Visible & " " & Line1(2).X1 & " " & Line1(2).Y1 & " " & Line1.Count
            Unload Line1(2)
            Debug.Print Line1.Count
            """);

        printed.Should().Equal("2 1 11", "False 10 30 3", "2");
    }

    // ── Drawing, read from a real Skia frame ─────────────────────────────────────────────────────────

    private static readonly Color Backdrop = Color.FromRgb(0, 0, 255);

    private static (Window window, Canvas canvas) Painted(string frm)
    {
        var (canvas, window, _, _) = ContainerRuntimeHarness.Laid(frm);
        canvas.Background = new SolidColorBrush(Backdrop);
        Dispatcher.UIThread.RunJobs();
        return (window, canvas);
    }

    // What each pixel of a run is: '#' black, '.' white, 'g' grey, 'b' the backdrop, '?' anything else.
    private static string Scan(Window window, Canvas canvas, IEnumerable<(int X, int Y)> pixels)
    {
        var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame was rendered");
        using var buffer = frame.Lock();
        var origin = canvas.TranslatePoint(new Point(0, 0), window) ?? throw new InvalidOperationException("not in the window");
        var chars = new List<char>();
        foreach (var (x, y) in pixels)
        {
            var offset = ((int)origin.Y + y) * buffer.RowBytes + ((int)origin.X + x) * 4;
            byte At(int i) => Marshal.ReadByte(buffer.Address, offset + i);
            var colour = buffer.Format == Avalonia.Platform.PixelFormat.Bgra8888
                ? Color.FromRgb(At(2), At(1), At(0))
                : Color.FromRgb(At(0), At(1), At(2));
            chars.Add(colour == Colors.Black ? '#' : colour == Colors.White ? '.' : colour == Color.FromRgb(0x80, 0x80, 0x80) ? 'g'
                : colour == Backdrop ? 'b' : '?');
        }
        return new string(chars.ToArray());
    }

    private static IEnumerable<(int, int)> Row(int y, int from, int to) => Enumerable.Range(from, to - from + 1).Select(x => (x, y));

    private static IEnumerable<(int, int)> Column(int x, int from, int to) => Enumerable.Range(from, to - from + 1).Select(y => (x, y));

    private static string Black(int style, int width) =>
        $"      BorderColor     =   &H00000000&\r\n      BorderStyle     =   {style}\r\n      BorderWidth     =   {width}\r\n";

    [AvaloniaFact]
    public void The_About_Dialogs_two_lines_draw_its_etched_rule()
    {
        var (window, canvas) = Painted(Form(User,
            Line("Line1", "      BorderColor     =   &H00808080&\r\n      BorderStyle     =   6  'Inside Solid\r\n"
                          + At(84.515, 1687.583, 5309.398, 1687.583), 1)
          + Line("Line1", "      BorderColor     =   &H00FFFFFF&\r\n      BorderWidth     =   2\r\n"
                          + At(98.6, 1697.936, 5309.398, 1697.936), 0)));

        // Measured on the console session: grey from 6 to 376 on row 163, white from 7 to 377 on row 164, and the white
        // line's end showing on row 163 at 377, where the grey line, drawn over it, stops.
        Scan(window, canvas, Row(162, 4, 12)).Should().Be("bbbbbbbbb");
        Scan(window, canvas, Row(163, 4, 12)).Should().Be("bbggggggg");
        Scan(window, canvas, Row(164, 4, 12)).Should().Be("bbb......");
        Scan(window, canvas, Row(165, 4, 12)).Should().Be("bbbbbbbbb");
        Scan(window, canvas, Row(163, 372, 380)).Should().Be("ggggg.bbb");
        Scan(window, canvas, Row(164, 372, 380)).Should().Be("......bbb");
    }

    [AvaloniaFact]
    public void A_Line_in_a_shifted_User_scale_PictureBox_draws_inside_its_client_area()
    {
        var (window, canvas) = Painted(Form(Twips, Picture("ScaleMode = 0|" + ShiftedScale,
            Line("Ln", Black(1, 1) + At(20, 25, 90, 65)), bordered: true)));
        var host = ContainerRuntimeHarness.HostOf(canvas, "Picture1");
        host.Background = new SolidColorBrush(Backdrop);
        Dispatcher.UIThread.RunJobs();

        // #7556's (300, 300) to (2400, 2700) twips, or (20, 20) to (160, 180) client pixels.
        Scan(window, host, Row(20, 19, 21)).Should().Be("b#b");
        Scan(window, host, Row(179, 158, 160)).Should().Be("b#b");
        Scan(window, host, Row(180, 159, 161)).Should().Be("bbb");
    }

    [AvaloniaTheory]
    [InlineData(1, "########################################")]
    [InlineData(2, "##################......################")]
    [InlineData(3, "###...###...###...###...###...###...###.")]
    [InlineData(4, "#########......###......#########......#")]
    [InlineData(5, "#########...###...###...#########...###.")]
    [InlineData(6, "########################################")]
    [InlineData(0, "........................................")]
    public void A_one_pixel_line_is_dashed_by_its_BorderStyle_from_its_first_endpoint(int style, string expected)
    {
        var (window, canvas) = Painted(Form(Pixel, Line("Ln", Black(style, 1) + At(20, 20, 220, 20))));
        canvas.Background = Brushes.White;
        Dispatcher.UIThread.RunJobs();

        Scan(window, canvas, Row(20, 20, 59)).Should().Be(expected);
    }

    [AvaloniaFact]
    public void A_one_pixel_line_leaves_out_its_second_endpoint()
    {
        var (window, canvas) = Painted(Form(Pixel, Line("Ln", Black(1, 1) + At(20, 20, 220, 20))));

        Scan(window, canvas, Row(20, 16, 24)).Should().Be("bbbb#####");
        Scan(window, canvas, Row(20, 216, 224)).Should().Be("####bbbbb");
        Scan(window, canvas, Column(120, 16, 24)).Should().Be("bbbb#bbbb");
    }

    [AvaloniaTheory]
    [InlineData(2, "bbb##bbbb", "#####bbbb")]
    [InlineData(3, "bbb###bbb", "#####bbbb")]
    public void A_wider_line_is_solid_covers_its_second_endpoint_and_sits_across_its_first(int width, string across, string end)
    {
        // Dashed, and drawn solid anyway, as every style is past one pixel.
        var (window, canvas) = Painted(Form(Pixel, Line("Ln", Black(2, width) + At(20, 20, 220, 20))));

        Scan(window, canvas, Column(120, 16, 24)).Should().Be(across);
        Scan(window, canvas, Row(20, 216, 224)).Should().Be(end);
        Scan(window, canvas, Row(20, 20, 59)).Should().Be(new string('#', 40));
    }

    [AvaloniaFact]
    public void A_diagonal_steps_as_GDI_steps()
    {
        var (window, canvas) = Painted(Form(Pixel, Line("Ln", Black(1, 1) + At(300, 200, 310, 205))));

        var rows = Enumerable.Range(199, 8).Select(y => Scan(window, canvas, Row(y, 298, 312))).ToList();

        rows.Should().Equal(
            "bbbbbbbbbbbbbbb",
            "bb##bbbbbbbbbbb",
            "bbbb##bbbbbbbbb",
            "bbbbbb##bbbbbbb",
            "bbbbbbbb##bbbbb",
            "bbbbbbbbbb##bbb",
            "bbbbbbbbbbbbbbb",
            "bbbbbbbbbbbbbbb");
    }

    [AvaloniaFact]
    public void A_line_earlier_in_the_file_is_drawn_over_a_later_one()
    {
        var (window, canvas) = Painted(Form(Twips,
            Line("LineA", "      BorderColor     =   &H00FFFFFF&\r\n" + At(300, 1500, 1500, 1500))
          + Line("LineB", "      BorderColor     =   &H00000000&\r\n" + At(300, 1500, 1500, 1500))));

        Scan(window, canvas, Row(100, 50, 50)).Should().Be(".");
    }

    [AvaloniaFact]
    public void A_line_takes_no_clicks()
    {
        var (_, canvas) = Painted(Form(Pixel, Line("Ln", Black(1, 3) + At(20, 20, 220, 20))));

        canvas.Children.OfType<VBLine>().Single().IsHitTestVisible.Should().BeFalse();
    }

}
