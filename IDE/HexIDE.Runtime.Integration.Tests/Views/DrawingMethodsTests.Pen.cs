using Avalonia.Headless.XUnit;

namespace HexIDE.Runtime.Integration.Tests.Views;

// Where the pen is after Cls, when a form opens, and after a Print without any text: SP6 measurements in
// docs/vb6-fidelity-oracle/print-on-a-form-zones-columns-currentx-and-textwidth.md.
public partial class DrawingMethodsTests
{
    [AvaloniaTheory]
    [InlineData("o.ScaleLeft = -500: o.ScaleTop = 200", "0.0 0.0")]
    [InlineData("o.Scale (0, 10)-(100, 0)", "0.0 0.0")]
    [InlineData("o.Scale (10, 0)-(0, 10)", "0.0 0.0")]
    [InlineData("o.ScaleLeft = 33.3", "0.3 0.0")]
    [InlineData("o.ScaleMode = 3", "0.0 0.0")]
    public void Cls_goes_to_0_in_the_programs_own_units(string scale, string expected) => Check($"""
        Dim o As Object
        Set o = Me
        Again:
        {scale}
        o.CurrentX = 7: o.CurrentY = 8
        o.Cls
        Debug.Print Format$(o.CurrentX, "0.0##") & " " & Format$(o.CurrentY, "0.0##")
        If o Is Me Then Set o = Picture1: GoTo Again
        """, expected, expected);

    [AvaloniaFact]
    public void A_form_and_a_box_saved_with_a_scale_begin_at_0_in_its_units()
    {
        const string onForm = "   ScaleMode = 0\n   ScaleLeft = -100\n   ScaleTop = 200\n   ScaleWidth = 312\n   ScaleHeight = -213\n";
        const string inBox = "      ScaleMode = 0\n      ScaleLeft = 10\n      ScaleTop = 20\n      ScaleWidth = 100\n      ScaleHeight = 50\n";
        var saved = Form.ReplaceLineEndings("\n")
            .Replace("   ClientWidth = 4680\n", "   ClientWidth = 4680\n" + onForm).Replace("      Height = 1815\n", "      Height = 1815\n" + inBox);
        var run = RunLoad(saved, """
            Debug.Print Format$(CurrentX, "0") & " " & Format$(CurrentY, "0") & " " & ScaleLeft
            Debug.Print Format$(Picture1.CurrentX, "0") & " " & Format$(Picture1.CurrentY, "0") & " " & Picture1.ScaleLeft
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("0 0 -100", "0 0 10");
    }

    // A chart over an hour, with days for a unit: 0 is further away than a Long of twips reaches. VB6 raises nothing, and its pen starts again at the other end.
    [AvaloniaTheory(Skip = WindowsFonts, SkipUnless = nameof(OnWindows))]
    [InlineData("o.Scale (46382.5, 0)-(46382.5417, 100)", "o.Cls", "-2.147484E+09 0")]
    [InlineData("o.Scale (-1000000, 0)-(-999999, 1)", "o.Cls", "-2.147484E+09 0")]
    [InlineData("o.Scale (0, 1000000)-(1, 1000001)", "o.Cls", "0 -2.147484E+09")]
    [InlineData("o.Scale (0, 1000000)-(1, 1000001)", "o.Cls: o.Print \"a\";", "90 2.147484E+09")]
    [InlineData("o.Scale (268000, 0)-(268001, 1)", "o.Cls", "-2.14266E+09 0")]
    [InlineData("o.Scale (1000000, 0)-(1000001, 1)", "o.Print \"a\"", "5.949346E+08 495")]
    [InlineData("o.Scale (1000000, 0)-(1000001, 1)", "o.Print Tab(3);", "5.949347E+08 495")]
    [InlineData("o.Scale (-1000000, 0)-(-999999, 1)", "o.Print ,", "-5.949336E+08 300")]
    public void The_pen_goes_round_in_a_scale_that_begins_far_away(string scale, string statement, string expected)
    {
        var form = PrintForm.Replace("ClientWidth = 6000", "ClientWidth = 7995").Replace("ClientHeight = 4500", "ClientHeight = 4995");
        var run = RunLoad(form, Fresh + $"""
            Set o = Me
            o.CurrentX = 500: o.CurrentY = 300
            {scale}
            {statement}
            ScaleMode = 1
            Debug.Print CurrentX & " " & CurrentY
            """, procedures: Helpers);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected);
    }

    [AvaloniaTheory]
    [InlineData("DrawWidth = 1")]
    [InlineData("DrawWidth = 5")]
    [InlineData("DrawStyle = 2")]
    public void A_line_from_a_pen_that_far_away_is_drawn_at_once(string pen)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Check($"""
            {pen}
            Scale (46382.5, 0)-(46382.5417, 100)
            Cls
            Line -(46382.52, 0), vbRed
            Line -Step(0, 50), vbRed
            Debug.Print Point(46382.51, 0) = vbRed Or DrawStyle = 2
            """, "True");
        watch.Elapsed.TotalSeconds.Should().BeLessThan(5);
    }

    // Only a text and a new line go by whole pixels from top to bottom.
    [AvaloniaTheory(Skip = WindowsFonts, SkipUnless = nameof(OnWindows))]
    [InlineData("Print Spc(3);", "375, 62")]
    [InlineData("Print Tab(5);", "300, 62")]
    [InlineData("Print ,", "1050, 62")]
    [InlineData("Print ;", "107, 62")]
    [InlineData("Print vbTab;", "600, 60")]
    [InlineData("Print \"a\";", "195, 60")]
    [InlineData("Print", "0, 255")]
    [InlineData("Print Tab(1);", "0, 255")]
    public void Without_a_text_Print_leaves_CurrentY_alone(string print, string expected) => PrintsAt("CurrentX = 107.3: CurrentY = 61.7\n" + print, expected);

    // How wide one is belongs to the version of Windows: Chr$(1) is 45 on Windows 10 and 150 on Server 2025, in VB6 too (measured).
    [AvaloniaTheory(Skip = WindowsFonts, SkipUnless = nameof(OnWindows))]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(28)]
    public void A_control_character_has_a_width_of_its_own(int code) => Prints($"""
        Print "a" & Chr$({code}) & "b";
        Debug.Print (CurrentX = TextWidth("a" & Chr$({code}) & "b")) & " " & (CurrentX = TextWidth("a") + TextWidth(Chr$({code})) + TextWidth("b")) & " " & (TextWidth(Chr$({code})) = 0)
        """, $"True True {code == 28}");

    // The pairs that a font's own table has aren't what Windows draws with: Tahoma has one for "To", and in 9.75 points it comes to nothing.
    [AvaloniaTheory(Skip = WindowsFonts, SkipUnless = nameof(OnWindows))]
    [InlineData("Tahoma", 8, false, "420 720 180 240 ")]
    [InlineData("Tahoma", 8, true, "480 825 210 270 ")]
    [InlineData("Tahoma", 10, false, "510 870 225 285 ")]
    [InlineData("Tahoma", 10, true, "555 975 225 315 ")]
    [InlineData("Tahoma", 12, false, "630 1095 285 330 ")]
    [InlineData("Arial", 8, false, "375 720 165 240 ")]
    [InlineData("Arial", 10, true, "525 900 225 315 ")]
    [InlineData("Arial", 12, false, "540 1035 240 345 ")]
    public void Letters_stand_as_close_as_Windows_puts_them(string font, int size, bool bold, string expected) => Prints($"""
        FontName = "{font}": FontSize = {size}: FontBold = {bold}
        s = TextWidth("Total:") & " " & TextWidth("AVAToWa") & " " & TextWidth("To") & " " & TextWidth("Wa") & " "
        Print "Tot"; "al:";
        Debug.Print s
        """, expected);
}
