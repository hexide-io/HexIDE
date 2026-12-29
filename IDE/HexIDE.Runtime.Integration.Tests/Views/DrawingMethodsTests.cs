using Avalonia;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

// #988: SP6 native/p-code measurements in docs/vb6-fidelity-oracle/
// the-drawing-methods-line-pset-circle-cls-and-point.md and
// the-coordinate-system-scalemode-scale-scalex-and-scaley.md. Point is the oracle's readback path.
public partial class DrawingMethodsTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption = "Form1"
           ClientHeight = 3195
           ClientWidth = 4680
           Begin VB.PictureBox Picture1
              Left = 2160
              Top = 1200
              Width = 2415
              Height = 1815
           End
        End
        Attribute VB_Name = "Form1"

        """;

    private static void Check(string code, params string[] expected)
    {
        var run = RunLoad(Form, code);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected);
    }

    private sealed record Run(List<string> Printed, List<Exception> Errors);

    /// <summary>Run Form1 as F5 does, with <paramref name="load"/> as its Load, then close it.</summary>
    private static Run RunLoad(string frm, string load, Action<Window>? inspect = null, string procedures = "",
        Dictionary<int, byte[]>? companion = null, string? secondForm = null)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        if (secondForm is not null)
            project.AddForm(new FormDeserializer().Deserialize(project, secondForm, new NullSink(), null)!);
        var code = "Private Sub Form_Load()\r\n" + load.ReplaceLineEndings("\r\n") + "\r\nEnd Sub\r\n"
            + "Sub S(ByVal what As String, ByVal v As Variant)\r\n    Debug.Print what & \" = \" & v & \" \" & TypeName(v)\r\nEnd Sub\r\n"
            + procedures.ReplaceLineEndings("\r\n");
        var form = new FormDeserializer().Deserialize(project, frm + code, new NullSink(), companion)!;
        project.AddForm(form);

        var run = new Run([], []);
        void OnFaulted(VBWindowContext _, Exception e) => run.Errors.Add(e);
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => run.Errors.Add(e);
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => run.Errors.Add(e);
        VBDebugConsole.Output += run.Printed.Add;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        try
        {
            VBLoader.RunForm(form, CancellationToken.None, out var window);
            try
            {
                Dispatcher.UIThread.RunJobs();
                inspect?.Invoke(window);
            }
            catch (Exception e) when (run.Errors.Count > 0)
            {
                // A program that stopped early explains the check that failed after it.
                throw new AggregateException([.. run.Errors, e]);
            }
            finally
            {
                window.Close();
                // A second form stays open when the first one closes, as in VB6.
                if (secondForm is not null)
                    foreach (var other in HexIDE.Integration.Tests.WindowLeakGuard.Open.Keys.OfType<VBFormRuntime>().ToList())
                        other.Close();
            }
        }
        finally
        {
            VBDebugConsole.Output -= run.Printed.Add;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            VBWindowContext.CompileError -= OnCompileError;
        }
        return run;
    }


    private static string Position(string target = "") =>
        $"CStr({target}CurrentX) & \"|\" & CStr({target}CurrentY) & \"|\" & TypeName({target}CurrentX) & \"|\" & TypeName({target}CurrentY)";

    public static IEnumerable<object[]> Defaults()
    {
        foreach (var target in new[] { "Me.", "Picture1." })
        foreach (var (member, value) in new[] {
            ("CurrentX", "0 Single"), ("CurrentY", "0 Single"), ("DrawWidth", "1 Integer"),
            ("DrawStyle", "0 Integer"), ("DrawMode", "13 Integer"), ("FillStyle", "1 Integer"),
            ("FillColor", "0 Long"), ("ForeColor", "-2147483630 Long"), ("BackColor", "-2147483633 Long"),
            ("AutoRedraw", "False Boolean"), ("FontTransparent", "True Boolean") })
            yield return [target, member, value];
    }

    [AvaloniaTheory]
    [MemberData(nameof(Defaults))]
    public void New_form_and_PictureBox_read_measured_defaults(string target, string member, string expected) =>
        Check($"Debug.Print CStr({target}{member}) & \" \" & TypeName({target}{member})", expected);

    [AvaloniaFact]
    public void Saved_state_is_read_without_adding_designer_properties()
    {
        const string state = "DrawWidth = 3\nDrawStyle = 2\nDrawMode = 7\nFillStyle = 0\nFillColor = &H000000FF&\nAutoRedraw = -1\nFontTransparent = 0\n";
        var frm = Form.ReplaceLineEndings("\n").Replace("   Caption", state + "   Caption")
            .Replace("      Left", state + "      Left");
        var run = RunLoad(frm, "Debug.Print CStr(DrawWidth) & CStr(DrawStyle) & CStr(DrawMode) & CStr(FillStyle) & CStr(FillColor) & CStr(AutoRedraw) & CStr(FontTransparent)\n"
            + "Debug.Print CStr(Picture1.DrawWidth) & CStr(Picture1.DrawStyle) & CStr(Picture1.DrawMode) & CStr(Picture1.FillStyle) & CStr(Picture1.FillColor) & CStr(Picture1.AutoRedraw) & CStr(Picture1.FontTransparent)");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("3270255TrueFalse", "3270255TrueFalse");
    }

    [AvaloniaTheory]
    [InlineData("   Caption")]
    [InlineData("      Left")]
    public void An_unrepresentable_saved_FillColor_is_refused_instead_of_replaced_by_black(string before)
    {
        var frm = Form.Replace(before, "FillColor = &H80000019&\n" + before);
        Run? run = null;
        var attempt = () => run = RunLoad(frm, "");
        var exception = Record.Exception(attempt);
        var errors = exception is null ? run!.Errors : new List<Exception> { exception };
        errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain("Saved FillColor").And.Contain("#988");
    }

    [AvaloniaTheory]
    [InlineData("CurrentX = 100\nCurrentY = 200\nCls", "0|0")]
    [InlineData("PSet (300, 400)", "300|400")]
    [InlineData("PSet (300, 400)\nPSet Step(10, 20)", "310|420")]
    [InlineData("Line (100, 100)-(500, 700)", "500|700")]
    [InlineData("Line (100, 100)-(500, 700)\nLine -(900, 300)", "900|300")]
    [InlineData("CurrentX = 1000\nCurrentY = 1000\nLine Step(10, 10)-Step(100, 50)", "1110|1060")]
    [InlineData("CurrentX = 1000\nCurrentY = 1000\nLine Step(10, 10)-Step(100, 50)\nLine -Step(5, 5)", "1115|1065")]
    [InlineData("Line (100, 100)-(500, 700), , B", "500|700")]
    [InlineData("Line (100, 100)-(500, 700), vbRed, BF", "500|700")]
    [InlineData("Picture1.CurrentX = 50\nPicture1.CurrentY = 60\nPicture1.Cls", "0|0", "Picture1.")]
    [InlineData("Picture1.PSet (300, 400)", "300|400", "Picture1.")]
    [InlineData("Picture1.Line (10, 20)-(30, 40)", "30|40", "Picture1.")]
    public void Drawing_moves_the_current_position(string statement, string expected, string target = "") =>
        Check("AutoRedraw = True\n" + statement + "\nDebug.Print " + Position(target), expected + "|Single|Single");

    [AvaloniaTheory]
    [InlineData("7.4", "7")]
    [InlineData("7.5", "8")]
    [InlineData("7.6", "8")]
    [InlineData("0.49", "0")]
    [InlineData("0.5", "0")]
    [InlineData("1.25", "1")]
    [InlineData("1.5", "2")]
    [InlineData("2.5", "2")]
    [InlineData("-0.5", "0")]
    [InlineData("-1.5", "-2")]
    public void Current_coordinates_keep_whole_twips(string assigned, string expected) =>
        Check($"CurrentX = {assigned}\nCurrentY = {assigned}\nDebug.Print " + Position(), expected + "|" + expected + "|Single|Single");

    [AvaloniaTheory]
    [InlineData("0.37", "0.4")]
    [InlineData("0.5", "0.5333334")]
    [InlineData("1.5", "1.466667")]
    [InlineData("2.5", "2.533333")]
    [InlineData("0.0333", "0")]
    public void Pixel_coordinates_still_keep_whole_twips(string assigned, string expected) =>
        Check($"ScaleMode = vbPixels\nCurrentX = {assigned}\nCurrentY = {assigned}\nDebug.Print " + Position(),
            expected + "|" + expected + "|Single|Single");

    [AvaloniaFact]
    public void A_scale_change_keeps_the_current_physical_position() =>
        Check("CurrentX = 7\nCurrentY = 7\nScaleMode = vbPixels\nDebug.Print " + Position()
            + "\nScale (0, 0)-(100, 100)\nDebug.Print " + Position()
            + "\nScaleMode = vbTwips\nDebug.Print " + Position(),
            "0.4666667|0.4666667|Single|Single", "0.1495727|0.2190923|Single|Single", "7|7|Single|Single");

    [AvaloniaTheory]
    [InlineData("0", 0)]
    [InlineData("7", 0)]
    [InlineData("7.4", 0)]
    [InlineData("7.5", 1)]
    [InlineData("7.6", 1)]
    [InlineData("8", 1)]
    [InlineData("14", 1)]
    [InlineData("14.9", 1)]
    [InlineData("15", 1)]
    [InlineData("22", 1)]
    [InlineData("22.5", 1)]
    [InlineData("23", 2)]
    [InlineData("29.9", 2)]
    [InlineData("30", 2)]
    [InlineData("37.5", 3)]
    [InlineData("52.5", 3)]
    public void PSet_lights_the_pixel_nearest_the_kept_twips(string twips, int pixel) =>
        Check($"PSet ({twips}, {twips}), vbRed\nScaleMode = vbPixels\nDebug.Print CStr(Point({pixel}, {pixel}))", "255");

    [AvaloniaTheory]
    [InlineData("7.5", "")]
    [InlineData("22.5", "")]
    [InlineData("37.5", "")]
    [InlineData("52.5", "")]
    [InlineData("0.5", "Scale (0, 0)-(312, 213)")]
    [InlineData("1.5", "Scale (0, 0)-(312, 213)")]
    [InlineData("2.5", "Scale (0, 0)-(312, 213)")]
    public void Point_rounds_straight_to_pixels_at_halves(string coordinate, string scale) =>
        Check(scale + $"\nPSet ({coordinate}, {coordinate}), vbRed\nDebug.Print CStr(Point({coordinate}, {coordinate}))", "15790320");

    [AvaloniaTheory]
    [InlineData("0.4")]
    [InlineData("0.6")]
    [InlineData("1.4")]
    [InlineData("1.6")]
    public void Point_and_PSet_agree_away_from_halves(string coordinate) =>
        Check($"Scale (0, 0)-(312, 213)\nPSet ({coordinate}, {coordinate}), vbRed\nDebug.Print CStr(Point({coordinate}, {coordinate}))", "255");

    [AvaloniaTheory]
    [InlineData("0.5", 213)]
    [InlineData("0.6", 212)]
    [InlineData("1.5", 211)]
    public void Flipped_scale_lights_the_measured_row(string y, int row) =>
        Check($"Scale (0, 213)-(312, 0)\nPSet (0, {y}), vbRed\nScaleMode = vbPixels\nDebug.Print CStr(Point(0, {row}))", "255");

    [AvaloniaFact]
    public void Flipped_user_scale_rounding_and_Point_take_different_rows() =>
        Check("Scale (0, 100)-(10, 0)\nLine (0, 0)-(10, 100), vbRed\nPSet (5, 50), vbBlue\nDebug.Print CStr(CurrentY)\nDebug.Print CStr(Point(5, 50))",
            "49.98435", "255");

    [AvaloniaTheory]
    [InlineData(10, "..##...........")]
    [InlineData(11, "....##.........")]
    [InlineData(12, "......##.......")]
    [InlineData(13, "........##.....")]
    [InlineData(14, "..........##...")]
    [InlineData(15, "...............")]
    public void A_sloped_line_matches_the_measured_pixel_grid(int y, string expected) =>
        Check($"ScaleMode = vbPixels\nLine (10, 10)-(20, 15), vbRed\nDim x, row As String\nFor x = 8 To 22\nIf Point(x, {y}) = vbRed Then\nrow = row & \"#\"\nElse\nrow = row & \".\"\nEnd If\nNext\nDebug.Print row", expected);

    [AvaloniaTheory]
    [InlineData(9, "15790320")]
    [InlineData(10, "255")]
    [InlineData(19, "255")]
    [InlineData(20, "15790320")]
    public void A_line_leaves_out_its_last_pixel(int x, string expected) =>
        Check($"ScaleMode = vbPixels\nLine (10, 10)-(20, 10), vbRed\nDebug.Print CStr(Point({x}, 10))", expected);

    [AvaloniaTheory]
    [InlineData("Line (30, 30)-(40, 35), vbRed, B", 30, 30, "255")]
    [InlineData("Line (30, 30)-(40, 35), vbRed, B", 40, 30, "255")]
    [InlineData("Line (30, 30)-(40, 35), vbRed, B", 30, 35, "255")]
    [InlineData("Line (30, 30)-(40, 35), vbRed, B", 40, 35, "255")]
    [InlineData("Line (30, 30)-(40, 35), vbRed, B", 41, 35, "15790320")]
    [InlineData("Line (30, 30)-(40, 35), vbRed, B", 40, 36, "15790320")]
    [InlineData("Line (30, 30)-(40, 35), vbRed, B", 35, 32, "15790320")]
    [InlineData("Line (50, 50)-(60, 55), vbBlue, BF", 60, 55, "16711680")]
    [InlineData("Line (50, 50)-(60, 55), vbBlue, BF", 61, 55, "15790320")]
    [InlineData("Line (50, 50)-(60, 55), vbBlue, BF", 60, 56, "15790320")]
    [InlineData("FillStyle = 0\nFillColor = vbGreen\nLine (70, 50)-(80, 55), vbRed, B", 70, 50, "255")]
    [InlineData("FillStyle = 0\nFillColor = vbGreen\nLine (70, 50)-(80, 55), vbRed, B", 75, 52, "65280")]
    public void Boxes_include_the_far_corner_and_use_the_measured_fill(string drawing, int x, int y, string expected) =>
        Check($"ScaleMode = vbPixels\n{drawing}\nDebug.Print CStr(Point({x}, {y}))", expected);

    [AvaloniaTheory]
    [InlineData("PSet (5, 5)", "Point(5, 5)", "0")]
    [InlineData("Line (10, 10)-(20, 10)", "Point(10, 10)", "0")]
    [InlineData("ForeColor = vbBlue\nPSet (5, 5)", "Point(5, 5)", "16711680")]
    [InlineData("ForeColor = vbBlue\nLine (10, 10)-(20, 20), , B", "Point(10, 10)", "16711680")]
    [InlineData("PSet (7, 7), -1", "Point(7, 7)", "16777215")]
    [InlineData("PSet (8, 8), &H1000000", "Point(8, 8)", "0")]
    [InlineData("PSet (9, 9), &H80000005", "Point(9, 9)", "16777215")]
    public void Method_colours_use_ForeColor_or_the_low_RGB_bytes(string drawing, string point, string expected) =>
        Check($"ScaleMode = vbPixels\n{drawing}\nDebug.Print CStr({point}) & \" \" & TypeName({point})", expected + " Long");

    [AvaloniaFact]
    public void Cls_clears_to_BackColor_and_keeps_the_two_surfaces_independent() =>
        Check("ScaleMode = vbPixels\nPicture1.ScaleMode = vbPixels\nPSet (10, 10), vbRed\nPicture1.PSet (10, 10), vbBlue\n"
            + "Debug.Print CStr(Point(10, 10))\nDebug.Print CStr(Picture1.Point(10, 10))\nBackColor = vbGreen\nMe.Cls\n"
            + "Debug.Print CStr(Point(10, 10))\nDebug.Print CStr(Picture1.Point(10, 10))\nPicture1.Cls\nDebug.Print CStr(Picture1.Point(10, 10))",
            "255", "16711680", "65280", "16711680", "15790320");

    [AvaloniaTheory]
    [InlineData("DrawWidth = 0", "DrawWidth", "380", "1")]
    [InlineData("DrawWidth = -1", "DrawWidth", "380", "1")]
    [InlineData("DrawWidth = 32767", "DrawWidth", "0", "32767")]
    [InlineData("DrawWidth = 32768", "DrawWidth", "6", "1")]
    [InlineData("DrawStyle = 7", "DrawStyle", "380", "0")]
    [InlineData("DrawStyle = -1", "DrawStyle", "380", "0")]
    [InlineData("DrawMode = 0", "DrawMode", "380", "13")]
    [InlineData("DrawMode = 17", "DrawMode", "380", "13")]
    [InlineData("FillStyle = 8", "FillStyle", "380", "1")]
    [InlineData("ForeColor = -1", "ForeColor", "380", "-2147483630")]
    [InlineData("FillColor = -1", "FillColor", "380", "0")]
    public void Property_errors_keep_the_old_value(string assignment, string member, string error, string value) =>
        Check($"On Error Resume Next\n{assignment}\nDebug.Print CStr(Err.Number)\nDebug.Print CStr({member})", error, value);

    [AvaloniaTheory]
    [InlineData("CurrentX = 1E+30")]
    [InlineData("PSet (1E+30, 1E+30)")]
    [InlineData("Line (0, 0)-(1E+10, 1E+10)")]
    public void Overflow_leaves_both_current_coordinates_unchanged(string statement) =>
        Check("CurrentX = 100\nCurrentY = 200\nOn Error Resume Next\n" + statement + "\nDebug.Print CStr(Err.Number)\nDebug.Print " + Position(),
            "6", "100|200|Single|Single");

    [AvaloniaTheory]
    [InlineData("Point(-100, -100)", "-1")]
    [InlineData("Point(1E+7, 0)", "-1")]
    public void Point_returns_Long_minus_one_at_the_two_measured_outside_points(string point, string expected) =>
        Check($"Debug.Print CStr({point}) & \" \" & TypeName({point})", expected + " Long");

    [AvaloniaFact]
    public void Point_overflow_is_error_6() =>
        Check("On Error Resume Next\nDim p\np = Point(1E+30, 0)\nDebug.Print CStr(Err.Number)", "6");

    [AvaloniaFact]
    public void Point_can_read_the_measured_row_just_past_the_client_area() =>
        Check("AutoRedraw = True\nScale (0, 100)-(10, 0)\nLine (0, 0)-(10, 100), vbRed\nScaleMode = vbPixels\n"
            + "Debug.Print CStr(Point(0, 213))\nDebug.Print CStr(Point(312, 0))", "255", "15790320");

    // #7862, SP6 native and p-code. Each stage also runs the preceding steps without their assertions.
    public static IEnumerable<object[]> KeptFormRows()
    {
        foreach (var scaling in new[] { 1d, 1.5 })
        foreach (var (stage, width, height, x, y) in new[]
        {
            (0, 400, 300, "16777215", "16777215"),
            (1, 400, 300, "255", "255"),
            (2, 600, 300, "255", "255"),
            (3, 600, 400, "255", "255"),
            (4, 300, 400, "255", "255"),
            (5, 600, 400, "255", "255"),
            (6, 600, 400, "16777215", "16777215"),
            (7, 600, 400, "65535", "65535"),
        })
            yield return [scaling, stage, width, height, x, y];
    }

    private static string KeptForm(int width, int height) => $"""
        VERSION 5.00
        Begin VB.Form Form1
           Caption = "Form1"
           AutoRedraw = -1
           BackColor = &H00FFFFFF&
           ClientWidth = {width * 15}
           ClientHeight = {height * 15}
        End
        Attribute VB_Name = "Form1"

        """;

    [AvaloniaTheory]
    [MemberData(nameof(KeptFormRows))]
    public void Kept_form_picture_reappears_as_the_client_grows(double scaling, int stage, int width, int height,
        string point, string line)
    {
        string[] steps =
        [
            "PSet (450, 5), vbRed\nLine (0, 320)-(300, 320), vbRed",
            "Width = Width + 3000",
            "Height = Height + 1500",
            "Width = Width - 4500",
            "Width = Width + 4500",
            "Me.Cls",
            "BackColor = vbYellow",
        ];
        var procedures = "Public Sub Probe()\n" + string.Join("\n", steps.Take(stage)) + """

            Debug.Print CStr(ScaleWidth) & "x" & CStr(ScaleHeight)
            Debug.Print CStr(Point(450, 5)) & "|" & CStr(Point(5, 320))
            End Sub
            """;
        var run = RunLoad(KeptForm(400, 300), "ScaleMode = vbPixels", window =>
        {
            window.SetRenderScaling(scaling);
            window.UpdateLayout();
            ((VBFormRuntime)window).ExecuteSub("Probe");
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var canvas = window.GetLogicalDescendants().OfType<Canvas>().Single();
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No rendered frame");
            using var buffer = frame.Lock();
            if (width > 450)
                PixelAt(450, 5).Should().Be(Colour(point));
            if (height > 320)
                PixelAt(5, 320).Should().Be(Colour(line));

            Color PixelAt(int x, int y)
            {
                var p = canvas.TranslatePoint(new Point(x, y), window)!.Value;
                var offset = (int)(p.Y * scaling + 0.5) * buffer.RowBytes + (int)(p.X * scaling + 0.5) * 4;
                byte Read(int channel) => System.Runtime.InteropServices.Marshal.ReadByte(buffer.Address, offset + channel);
                return buffer.Format == Avalonia.Platform.PixelFormat.Bgra8888
                    ? Color.FromRgb(Read(2), Read(1), Read(0)) : Color.FromRgb(Read(0), Read(1), Read(2));
            }

            static Color Colour(string ole) => ole switch
            {
                "255" => Colors.Red,
                "65535" => Colors.Yellow,
                _ => Colors.White,
            };
        }, procedures);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal($"{width}x{height}", $"{point}|{line}");
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Kept_form_Point_ends_at_the_Screen_edge(double scaling)
    {
        // #7862 and the drawing oracle, Where Point reads -1. Use the host's Screen size in VB pixels.
        var run = RunDrawingProbe(KeptForm(260, 150), scaling, """
            ScaleMode = vbPixels
            Dim x As Long, y As Long
            x = Screen.Width / Screen.TwipsPerPixelX - 1
            y = Screen.Height / Screen.TwipsPerPixelY - 1
            Debug.Print CStr(Point(x, 5)) & "|" & CStr(Point(5, y))
            Debug.Print CStr(Point(x + 0.4, 5)) & "|" & CStr(Point(5, y + 0.4))
            Debug.Print CStr(Point(x + 0.5, 5)) & "|" & CStr(Point(5, y + 0.5))
            Debug.Print CStr(Point(x + 1, 5)) & "|" & CStr(Point(5, y + 1))
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("16777215|16777215", "16777215|16777215", "-1|-1", "-1|-1");
    }

    [AvaloniaFact]
    public void A_form_wider_than_the_screen_uses_its_client_edge()
    {
        var run = RunDrawingProbe(KeptForm(400, 300), 1, """
            ScaleMode = vbPixels
            Width = Screen.Width + 1500
            Debug.Print ScaleWidth > Screen.Width / Screen.TwipsPerPixelX
            PSet (ScaleWidth - 1, 5), vbRed
            Debug.Print CStr(Point(ScaleWidth - 1, 5)) & "|" & CStr(Point(ScaleWidth, 5))
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("True", "255|-1");
    }

    [AvaloniaFact]
    public void Cls_and_BackColor_reach_the_kept_picture_outside_the_client()
    {
        // #7862 infers this from the pixels cleared after the form grew over them.
        var run = RunDrawingProbe(KeptForm(400, 300), 1, """
            ScaleMode = vbPixels
            PSet (450, 5), vbRed
            Debug.Print CStr(Point(450, 5))
            Me.Cls
            Debug.Print CStr(Point(450, 5))
            BackColor = vbYellow
            Debug.Print CStr(Point(450, 5))
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("255", "16777215", "65535");
    }

    // VB6 SP6, native and p-code, 2026-12-23. The mark, the bare background and CurrentX, after the drawing, after BackColor is assigned and
    // after Refresh, which shows the kept picture again.
    [AvaloniaTheory]
    [InlineData("Me", true, "vbWhite", "255 16777215 7", "255 16777215 7")]
    [InlineData("Me", true, "vbYellow", "255 16777215 7", "65535 65535 7")]
    [InlineData("Me", false, "vbYellow", "255 16777215 7", "65535 65535 7")]
    [InlineData("Picture1", true, "vbWhite", "255 16777215 7", "16777215 16777215 7")]
    [InlineData("Picture1", true, "vbYellow", "255 16777215 7", "65535 65535 7")]
    [InlineData("Picture1", false, "vbWhite", "255 16777215 7", "16777215 16777215 7")]
    [InlineData("Picture1", false, "vbYellow", "255 16777215 7", "65535 65535 7")]
    public void Assigning_BackColor_wipes_the_drawing(string owner, bool autoRedraw, string colour, string drawn, string after)
    {
        var read = $"Debug.Print {owner}.Point(20, 20) & \" \" & {owner}.Point(50, 10) & \" \" & {owner}.CurrentX";
        var run = RunDrawingProbe(owner == "Me" ? KeptForm(400, 300) : KeptPictureForm(false), 1, $"""
            {owner}.ScaleMode = vbPixels
            {owner}.PSet (20, 20), vbRed
            {owner}.AutoRedraw = {autoRedraw}
            {owner}.Cls
            {owner}.PSet (20, 20), vbRed
            {owner}.CurrentX = 7
            {read}
            {owner}.BackColor = {colour}
            {read}
            {owner}.Refresh
            {read}
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(drawn, after, after);
    }

    private static string KeptPictureForm(bool bordered)
    {
        var inset = bordered ? 60 : 0;
        return Form.ReplaceLineEndings("\n").Replace("      Width = 2415\n      Height = 1815", $"""
                  Width = {1200 + inset}
                  Height = {900 + inset}
                  BorderStyle = {(bordered ? 1 : 0)}
                  AutoRedraw = -1
                  BackColor = &H00FFFFFF&
            """);
    }

    // Lets the window show what was drawn. The jobs leave the context they were posted in on this thread, so it's put back.
    private static void Settle()
    {
        var context = ExecutionContext.Capture();
        Dispatcher.UIThread.RunJobs();
        ExecutionContext.Restore(context!);
    }

    // #8268: showing a drawing copies all of it, so it's done once when the window can be drawn, and not at every statement.
    [AvaloniaTheory]
    [InlineData("pic.PSet (i, 5), vbRed")]
    [InlineData("pic.PSet (i, 5), vbRed: pic.Refresh")]
    [InlineData("pic.Line (0, 5)-(i, 5), vbRed")]
    public void A_drawing_is_shown_once_for_many_statements(string statement)
    {
        var run = RunLoad(OnePicture, "", window =>
        {
            var host = window.GetLogicalDescendants().OfType<VBPictureBox>().Single().ChildHost!;
            Color Shown()
            {
                using var buffer = ((Avalonia.Media.Imaging.WriteableBitmap)((ImageBrush)host.Background!).Source!).Lock();
                var pixel = System.Runtime.InteropServices.Marshal.ReadInt32(buffer.Address, 5 * buffer.RowBytes + 3 * 4);
                return Color.FromUInt32(unchecked((uint)pixel));
            }
            ((VBFormRuntime)window).ExecuteSub("Draw");
            Settle();
            Shown().Should().Be(Colors.Red);
            ((VBFormRuntime)window).ExecuteSub("Wipe");
            var before = host.Background;
            ((VBFormRuntime)window).ExecuteSub("Draw");
            host.Background.Should().BeSameAs(before, "nothing is copied while the program draws");
            Settle();
            host.Background.Should().NotBeSameAs(before);
            Shown().Should().Be(Colors.Red);
        }, procedures: $"""
            Public Sub Draw()
                Dim i As Integer
                For i = 0 To 40
                    {statement}
                Next
            End Sub
            Public Sub Wipe()
                pic.Cls
            End Sub
            """);
        run.Errors.Should().BeEmpty();
    }

    private static Run RunDrawingProbe(string form, double scaling, string source) => RunLoad(form, "", window =>
    {
        window.SetRenderScaling(scaling);
        window.UpdateLayout();
        ((VBFormRuntime)window).ExecuteSub("Probe");
    }, "Public Sub Probe()\n" + source + "\nEnd Sub\n");

    [AvaloniaTheory]
    [InlineData(1, false)]
    [InlineData(1.5, false)]
    [InlineData(1, true)]
    [InlineData(1.5, true)]
    public void Kept_picturebox_Point_ends_at_the_last_client_pixel(double scaling, bool bordered)
    {
        // #7862 and the drawing oracle, Where Point reads -1. The border is outside the client area.
        var run = RunDrawingProbe(KeptPictureForm(bordered), scaling, """
            Picture1.ScaleMode = vbPixels
            Debug.Print CStr(Picture1.Point(79, 5)) & "|" & CStr(Picture1.Point(5, 59))
            Debug.Print CStr(Picture1.Point(79.4, 5)) & "|" & CStr(Picture1.Point(5, 59.4))
            Debug.Print CStr(Picture1.Point(79.5, 5)) & "|" & CStr(Picture1.Point(5, 59.5))
            Debug.Print CStr(Picture1.Point(80, 5)) & "|" & CStr(Picture1.Point(5, 60))
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("16777215|16777215", "16777215|16777215", "-1|-1", "-1|-1");
    }

    public static IEnumerable<object[]> KeptPictureRows()
    {
        foreach (var scaling in new[] { 1d, 1.5 })
        foreach (var (stage, edge, beyond) in new[]
        {
            (0, "-1", "-1"),
            (1, "16777215", "16777215"),
            (2, "16777215", "255"),
            (3, "16777215", "255"),
            (4, "16777215", "255"),
        })
            yield return [scaling, stage, edge, beyond];
    }

    [AvaloniaTheory]
    [MemberData(nameof(KeptPictureRows))]
    public void Kept_picturebox_discards_off_surface_marks_and_keeps_its_largest_size(double scaling, int stage,
        string edge, string beyond)
    {
        // #7862, SP6 native and p-code, measured at both the right and bottom edges.
        const string grow = "Picture1.Width = 3450\nPicture1.Height = 3150";
        string[] steps =
        [
            grow,
            "Picture1.PSet (83, 5), vbRed\nPicture1.PSet (5, 63), vbRed",
            "Picture1.Width = 1200\nPicture1.Height = 900",
            grow,
        ];
        var run = RunDrawingProbe(KeptPictureForm(false), scaling, """
            Picture1.ScaleMode = vbPixels
            Picture1.PSet (79, 5), vbRed
            Picture1.PSet (80, 5), vbRed
            Picture1.PSet (83, 5), vbRed
            Picture1.PSet (5, 59), vbRed
            Picture1.PSet (5, 60), vbRed
            Picture1.PSet (5, 63), vbRed

            """ + string.Join("\n", steps.Take(stage)) + """

            Debug.Print CStr(Picture1.Point(79, 5)) & "|" & CStr(Picture1.Point(80, 5)) & "|" & CStr(Picture1.Point(83, 5))
            Debug.Print CStr(Picture1.Point(5, 59)) & "|" & CStr(Picture1.Point(5, 60)) & "|" & CStr(Picture1.Point(5, 63))
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal($"255|{edge}|{beyond}", $"255|{edge}|{beyond}");
    }

    [AvaloniaFact]
    public void Undrawn_picturebox_growth_still_extends_its_kept_picture()
    {
        var run = RunDrawingProbe(KeptPictureForm(false), 1, """
            Picture1.ScaleMode = vbPixels
            Picture1.Width = 3450
            Picture1.Height = 3150
            Picture1.Width = 1200
            Picture1.Height = 900
            Picture1.Cls
            Debug.Print CStr(Picture1.Point(83, 5)) & "|" & CStr(Picture1.Point(5, 63))
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("16777215|16777215");
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void Kept_form_rejects_far_points(double scaling)
    {
        var run = RunDrawingProbe(KeptForm(400, 300), scaling, """
            ScaleMode = vbPixels
            PSet (1E+7, 0), vbRed
            Debug.Print CStr(Point(1E+7, 0)) & "|" & CStr(Point(-100, -100))
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("-1|-1");
    }

    [AvaloniaFact]
    public void Form_without_AutoRedraw_keeps_the_existing_client_edge()
    {
        var run = RunDrawingProbe(KeptForm(400, 300), 1, """
            ScaleMode = vbPixels
            AutoRedraw = False
            PSet (400, 5), vbRed
            Debug.Print CStr(Point(400, 5)) & "|" & CStr(Point(401, 5))
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("255|-1");
    }

    [AvaloniaFact]
    public void Kept_child_drawing_goes_as_far_as_the_screen()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            Form1.AutoRedraw = True
            Form1.ScaleMode = vbPixels
            Form1.PSet (Form1.ScaleWidth + 40, 5), vbRed
            Debug.Print CStr(Form1.Point(Form1.ScaleWidth + 40, 5)) & "|" & CStr(Form1.Point(Form1.ScaleWidth + 41, 5) = Form1.Point(5, 5))
            """);
        run.Errors.Should().BeEmpty();
        run.Log.Should().ContainSingle(line => line == "255|True");
    }

    [AvaloniaFact]
    public void A_handle_taken_before_off_client_drawing_still_draws()
    {
        var form = KeptForm(400, 300).ReplaceLineEndings("\n").Replace("End\nAttribute", """
               Begin MSComctlLib.ImageList Images
                  Left = 0
                  Top = 0
               End
            End
            Attribute
            """);
        var run = RunLoad(form, "", window =>
        {
            var images = window.GetLogicalDescendants().OfType<VBImageList>().Should().ContainSingle().Which;
            var source = ToolbarImageListTests.Images().Images.Values.First().Value.Should().BeOfType<ImageListImage>().Which;
            source.TryGetProperty("Picture", out var picture).Should().BeTrue();
            images.Images.CallAsync("Add", [Vb6Value.Missing, Vb6Value.Missing, picture]).GetAwaiter().GetResult();
            ((VBFormRuntime)window).ExecuteSub("Probe");
        }, """
            Public Sub Probe()
                Dim saved As Long
                saved = hDC
                ScaleMode = vbPixels
                PSet (450, 5), vbRed
                Images.ListImages(1).Draw saved, 150, 150
                Debug.Print (saved = hDC) And (Point(10, 10) <> vbWhite)
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("True");
    }

    [AvaloniaTheory]
    [InlineData("Debug.Print Cls")]
    [InlineData("Debug.Print Me.Cls")]
    [InlineData("Debug.Print Picture1.Cls")]
    [InlineData("Me.Cls 1")]
    [InlineData("Debug.Print Point(1)")]
    [InlineData("Debug.Print Picture1.Point(1, 2, 3)")]
    public void Unmeasured_argument_counts_refuse_even_with_Resume_Next(string statement)
    {
        var run = RunLoad(Form, "On Error Resume Next\n" + statement + "\nDebug.Print \"continued\"");
        run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>()
            .Which.Message.Should().Contain("#988");
        run.Printed.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(1, false)]
    [InlineData(1.5, false)]
    [InlineData(1, true)]
    [InlineData(1.5, true)]
    public void Surface_pixels_align_with_controls_and_client_edges_before_and_after_resize(double scaling, bool inPicture)
    {
        // #988 round 2: compare the actual Skia frame with control layout, rather than Point's backing store.
        const string text = """
            Begin VB.TextBox Text1
                Text = ""
                Left = 600
                Top = 900
                Width = 900
                Height = 360
            End
            """;
        var frm = Form.ReplaceLineEndings("\n");
        frm = inPicture
            ? frm.Replace("      Left = 2160", text + "\n      Left = 450").Replace("      Top = 1200", "      Top = 600")
            : frm.Replace("   Begin VB.PictureBox Picture1", text + "\n   Begin VB.PictureBox Picture1");
        var target = inPicture ? "Picture1." : "";
        var procedures = $"""
            Public Sub Draw()
                {target}AutoRedraw = True
                {target}ScaleMode = vbPixels
                {target}BackColor = vbWhite
                {target}Cls
                {target}Line (Text1.Left, Text1.Top)-(Text1.Left + Text1.Width - 1, Text1.Top + Text1.Height - 1), vbRed, B
                {target}Line (0, 0)-({target}ScaleWidth - 1, {target}ScaleHeight - 1), vbGreen, B
                Dim x As Integer
                For x = 10 To 29
                    If x Mod 2 = 0 Then
                        {target}Line (x, 30)-(x, 39), vbRed, BF
                    Else
                        {target}Line (x, 30)-(x, 39), vbBlue, BF
                    End If
                Next
            End Sub
            """;
        var run = RunLoad(frm, "", window =>
        {
            window.SetRenderScaling(scaling);
            window.UpdateLayout();
            var canvas = window.GetLogicalDescendants().OfType<Canvas>().First(c => c.Children.OfType<VBPictureBox>().Any());
            var picture = canvas.Children.OfType<VBPictureBox>().Single();
            var host = inPicture ? picture.ChildHost! : canvas;
            var box = host.Children.OfType<VBTextBox>().Single();
            if (!inPicture) picture.IsVisible = false;
            ((VBFormRuntime)window).ExecuteSub("Draw");
            var textOrigin = box.TranslatePoint(default, window)!.Value;
            var textBounds = new Rect(textOrigin, box.Bounds.Size);
            // Reveal the drawing underneath the opaque TextBox, keeping its laid-out frame as the reference.
            box.IsVisible = false;

            void CheckFrame(bool edges)
            {
                window.UpdateLayout();
                var context = ExecutionContext.Capture();
                Dispatcher.UIThread.RunJobs();
                ExecutionContext.Restore(context!);
                using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No rendered frame");
                using var buffer = frame.Lock();
                Color At(int x, int y)
                {
                    var offset = y * buffer.RowBytes + x * 4;
                    byte Byte(int i) => System.Runtime.InteropServices.Marshal.ReadByte(buffer.Address, offset + i);
                    return buffer.Format == Avalonia.Platform.PixelFormat.Bgra8888
                        ? Color.FromRgb(Byte(2), Byte(1), Byte(0))
                        : Color.FromRgb(Byte(0), Byte(1), Byte(2));
                }
                var origin = host.TranslatePoint(default, window)!.Value;
                var client = new Rect(origin, host.Bounds.Size);
                void Outline(Color colour, Rect expected)
                {
                    var points = new List<Point>();
                    for (var y = (int)Math.Ceiling(client.Top * scaling); y < (int)(client.Bottom * scaling); y++)
                    for (var x = (int)Math.Ceiling(client.Left * scaling); x < (int)(client.Right * scaling); x++)
                        if (At(x, y) == colour && (colour != Colors.Red || y > (origin.Y + 45) * scaling))
                            points.Add(new Point(x, y));
                    points.Should().NotBeEmpty($"the {colour} outline must be visible");
                    points.Min(p => p.X).Should().BeApproximately(expected.Left * scaling, 1);
                    points.Min(p => p.Y).Should().BeApproximately(expected.Top * scaling, 1);
                    (points.Max(p => p.X) + 1).Should().BeApproximately(expected.Right * scaling, 1);
                    (points.Max(p => p.Y) + 1).Should().BeApproximately(expected.Bottom * scaling, 1);
                }
                Outline(Colors.Red, textBounds);
                if (edges) Outline(Colors.Lime, client);
                // Adjacent one-VB-pixel stripes must retain their colours without interpolated shades.
                for (var x = (int)((origin.X + 10) * scaling); x < (int)((origin.X + 30) * scaling); x++)
                    At(x, (int)((origin.Y + 35) * scaling)).Should().BeOneOf(Colors.Red, Colors.Blue);
            }

            CheckFrame(true);
            if (inPicture)
            {
                picture.Width += 20;
                picture.Height += 10;
            }
            else
            {
                window.Width += 20;
                window.Height += 10;
            }
            CheckFrame(false); // Retained pixels stay in place when the client grows.
            ((VBFormRuntime)window).ExecuteSub("Draw");
            CheckFrame(true); // A new outline reaches the resized client's edges.
        }, procedures);
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void The_surface_renders_on_both_owners_and_under_windowless_and_windowed_controls(double scaling)
    {
        const string controls = """
            Begin VB.Label Label1
                Caption = ""
                BackColor = &H0000FFFF&
                BackStyle = 1
                Left = 450
                Top = 150
                Width = 300
                Height = 300
            End
            Begin VB.Shape Shape1
                FillColor = &H0000FF00&
                FillStyle = 0
                Left = 900
                Top = 150
                Width = 300
                Height = 300
            End
            Begin VB.TextBox Text1
                Text = ""
                BackColor = &H00FFFFFF&
                Left = 1350
                Top = 150
                Width = 300
                Height = 300
            End
            """;
        var frm = Form.ReplaceLineEndings("\n").Replace("   Begin VB.PictureBox Picture1", controls + "\n   Begin VB.PictureBox Picture1");
        var run = RunLoad(frm, "AutoRedraw = True\nScaleMode = vbPixels\nLine (0, 0)-(120, 40), vbRed, BF\n"
            + "Picture1.AutoRedraw = True\nPicture1.ScaleMode = vbPixels\nPicture1.Line (10, 10)-(30, 30), vbBlue, BF", window =>
        {
            window.SetRenderScaling(scaling);
            window.UpdateLayout();
            var canvas = window.GetLogicalDescendants().OfType<Canvas>().First(c => c.Children.OfType<VBPictureBox>().Any());
            var picture = canvas.Children.OfType<VBPictureBox>().Single();
            var context = System.Threading.ExecutionContext.Capture();
            Dispatcher.UIThread.RunJobs();
            System.Threading.ExecutionContext.Restore(context!);
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No rendered frame");
            using var buffer = frame.Lock();
            Avalonia.Media.Color At(Control origin, int x, int y)
            {
                var point = origin.TranslatePoint(new Avalonia.Point(x, y), window)!.Value;
                var offset = (int)(point.Y * scaling) * buffer.RowBytes + (int)(point.X * scaling) * 4;
                byte Byte(int i) => System.Runtime.InteropServices.Marshal.ReadByte(buffer.Address, offset + i);
                return buffer.Format == Avalonia.Platform.PixelFormat.Bgra8888
                    ? Avalonia.Media.Color.FromRgb(Byte(2), Byte(1), Byte(0))
                    : Avalonia.Media.Color.FromRgb(Byte(0), Byte(1), Byte(2));
            }
            At(canvas, 10, 20).Should().Be(Avalonia.Media.Colors.Red);
            At(picture.ChildHost!, 20, 20).Should().Be(Avalonia.Media.Colors.Blue);
            At(canvas, 40, 20).Should().Be(Avalonia.Media.Colors.Yellow);
            At(canvas, 70, 20).Should().Be(Avalonia.Media.Colors.Lime);
            At(canvas, 100, 20).Should().Be(Avalonia.Media.Colors.White);
        });
        run.Errors.Should().BeEmpty();
    }
}
