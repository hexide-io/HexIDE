using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Printing;

namespace HexIDE.Runtime.Integration.Tests.Views;

// Print, TextWidth and TextHeight (#989): SP6 native/p-code measurements in
// docs/vb6-fidelity-oracle/print-on-a-form-zones-columns-currentx-and-textwidth.md.
public partial class DrawingMethodsTests
{
    public static bool OnWindows => OperatingSystem.IsWindows();
    private const string WindowsFonts = "VB6 measures with Windows' own fonts.";

    private const string PrintForm = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption = "Form1"
           ClientHeight = 4500
           ClientWidth = 6000
           Begin VB.PictureBox Picture1
              AutoRedraw = -1
              BorderStyle = 0
              Left = 120
              Top = 120
              Width = 4000
              Height = 3000
           End
        End
        Attribute VB_Name = "Form1"

        """;

    // Each of VB6's programs began like this. At is where the next text goes.
    private const string Fresh = """
        AutoRedraw = True
        ScaleMode = 1: FontName = "MS Sans Serif": FontSize = 8.25: ForeColor = 0: BackColor = vbWhite
        Cls
        Dim s As String, i As Long, o As Object

        """;

    private const string Helpers = """
        Private Function At() As String
            At = CurrentX & ", " & CurrentY
        End Function
        Private Function Ink(ByVal w As Long, ByVal h As Long) As String
            Dim x As Long, y As Long, l As Long, t As Long, r As Long, b As Long
            l = 9999: t = 9999: r = -1: b = -1
            ScaleMode = 3
            For y = 0 To h
                For x = 0 To w
                    If Point(x, y) <> vbWhite Then
                        If x < l Then l = x
                        If x > r Then r = x
                        If y < t Then t = y
                        If y > b Then b = y
                    End If
                Next
            Next
            Ink = l & "," & t & "-" & r & "," & b
        End Function
        Private Function Row(ByVal y As Long, ByVal w As Long) As String
            Dim x As Long
            ScaleMode = 3
            For x = 0 To w: Row = Row & IIf(Point(x, y) = vbBlue, "b", IIf(Point(x, y) = vbWhite, ".", "#")): Next
        End Function

        """;

    private static void Prints(string code, params string[] expected)
    {
        var run = RunLoad(PrintForm, Fresh + code, procedures: Helpers);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected);
    }

    private static void PrintsAt(string code, string expected) => Prints(code + "\nDebug.Print s & At()", expected);

    [AvaloniaTheory(Skip = WindowsFonts, SkipUnless = nameof(OnWindows))]
    [InlineData("Print \"a\"; Spc(2); \"x\";", "375, 0")]
    [InlineData("Print \"abc\"; Spc(1); \"x\";", "450, 0")]
    [InlineData("Print \"a\"; Spc(-1); \"x\";", "225, 0")]
    [InlineData("Print Tab(-3); \"x\";", "75, 0")]
    [InlineData("Print \"ab\"; Tab(3); \"x\";", "225, 195")]
    [InlineData("Print \"ab\"; Tab(4); \"x\";", "300, 0")]
    [InlineData("Print vbTab & \"x\";", "675, 0")]
    [InlineData("Print \"a\" & vbTab & \"x\";", "675, 0")]
    [InlineData("CurrentX = 1000\nPrint \"a\" & vbTab & \"x\";", "1275, 0")]
    [InlineData("s = TextWidth(\"a\" & vbTab & \"x\") & \" \"", "675 0, 0")]
    [InlineData("Print \"aaaaaaaaa\" & vbTab & \"x\";", "1275, 0")]
    [InlineData("Print \"a\" & Chr$(0) & \"b\";", "225, 0")]
    [InlineData("s = TextWidth(\"a\" & Chr$(0) & \"b\") & \" \" & TextWidth(Chr$(1)) & \" \"", "225 45 0, 0")]
    [InlineData("Print \"a\"; , \"b\";", "1140, 0")]
    [InlineData("Print \"a\", , \"b\";", "2190, 0")]
    [InlineData("CurrentX = 1000\nPrint , \"x\";", "2175, 0")]
    [InlineData("CurrentX = -500: CurrentY = -300\nPrint \"a\";", "-405, -300")]
    [InlineData("CurrentX = -500\nPrint , \"a\";", "1140, 0")]
    [InlineData("CurrentX = -500\nPrint Tab(1); \"a\";", "90, 0")]
    [InlineData("CurrentX = -500\nPrint Spc(1); \"a\";", "165, 0")]
    [InlineData("Print CVErr(5);", "465, 0")]
    public void A_list_goes_where_VB6_puts_it(string code, string expected) => PrintsAt(code, expected);

    [AvaloniaTheory(Skip = WindowsFonts, SkipUnless = nameof(OnWindows))]
    [InlineData("ScaleLeft = -500\nPrint Tab(3); \"a\";", "235, 0")]
    [InlineData("ScaleLeft = -500\nPrint , \"a\";", "1135, 0")]
    [InlineData("ScaleLeft = -500\nCurrentX = 0\nPrint , \"a\";", "1135, 0")]
    [InlineData("ScaleLeft = -500\nCurrentX = 0\nPrint Spc(3); \"a\";", "310, 0")]
    [InlineData("ScaleLeft = -500\nCurrentX = 0\nPrint vbTab & \"a\";", "685, 0")]
    [InlineData("ScaleLeft = -500\nPrint vbTab & \"a\";", "685, 0")]
    [InlineData("ScaleLeft = -500\nCurrentX = 0\nPrint \"a\" & vbCrLf & \"b\";", "85, 195")]
    [InlineData("ScaleLeft = 500\nPrint \"a\";\ns = At() & \" | \"\nPrint\ns = s & At() & \" | \"\nPrint \"b\", \"c\";", "590, 0 | 5, 195 | 1145, 195")]
    [InlineData("ScaleLeft = -500\nCurrentX = 200\nPrint Tab(2); \"a\";", "160, 195")]
    [InlineData("ScaleLeft = -500\nCurrentX = 0\nPrint Tab(2); \"a\";", "160, 0")]
    [InlineData("Scale (1000, 0)-(0, 1000)\nCurrentX = 0\nPrint \"a\", \"b\";", "-190, 0")]
    [InlineData("Scale (1000, 0)-(0, 1000)\nCurrentX = 0\nPrint \"a\" & vbTab & \"b\";", "-115, 0")]
    [InlineData("Scale (1000, 0)-(0, 1000)\ns = At() & \" | \"\nPrint \"a\", \"b\";", "1000, 0 | -190, 0")]
    [InlineData("Scale (1000, 0)-(0, 1000)\nCurrentX = 0\nPrint \"a\"; Spc(2); \"b\";", "-65, 0")]
    [InlineData("Scale (1000, 0)-(0, 1000)\nCurrentX = -100\nPrint Tab(2); \"b\";", "-27.5, 43.33333")]
    [InlineData("CurrentX = 1020\nPrint , \"a\";", "2190, 0")]
    [InlineData("CurrentX = 975\nPrint , \"a\";", "1140, 0")]
    [InlineData("CurrentX = 990\nPrint , \"a\";", "2190, 0")]
    [InlineData("CurrentX = 990\nPrint Spc(0); \"a\";", "1140, 0")]
    [InlineData("CurrentX = -1500\nPrint , \"a\";", "1140, 0")]
    [InlineData("CurrentX = -1500\nPrint vbTab & \"a\";", "-510, 0")]
    [InlineData("CurrentX = 585\nPrint vbTab & \"a\";", "690, 0")]
    [InlineData("CurrentX = 600\nPrint vbTab & \"a\";", "1290, 0")]
    [InlineData("Print Tab(0); \"a\";", "90, 0")]
    [InlineData("Print Tab(300); \"a\";", "22515, 0")]
    public void Columns_zones_and_tabs_count_from_0_in_the_scales_own_units(string code, string expected) => PrintsAt(code, expected);

    [AvaloniaTheory(Skip = WindowsFonts, SkipUnless = nameof(OnWindows))]
    [InlineData("ScaleMode = 3\nPrint \"a\", \"b\"\ns = TextWidth(\"abc\") & \" \" & TextHeight(\"abc\") & \" \"", "18 13 0, 13")]
    [InlineData("ScaleMode = 4\nPrint \"a\", \"b\"\ns = TextWidth(\"abc\") & \" \" & TextHeight(\"abc\") & \" \"", "2.25 0.8125 0, 0.8125")]
    [InlineData("Scale (100, 100)-(200, 300)\nPrint \"a\";\ns = At() & \" | \"\nPrint\ns = s & (CurrentX = 100) & \" \" & Format$(TextWidth(\"abc\"), \"0.0000\") & \" \" & Format$(TextHeight(\"abc\"), \"0.0000\") & \" \"", "101.5, 100 | False 4.5000 8.6667 0, 108.6667")]
    [InlineData("Scale (0, 1000)-(1000, 0)\nCurrentX = 0: CurrentY = 1000\nPrint \"a\"\ns = Format$(TextWidth(\"abc\"), \"0.0000\") & \" \" & Format$(TextHeight(\"abc\"), \"0.0000\") & \" \"", "45.0000 -43.3333 0, 956.6667")]
    [InlineData("Scale (0, 1000)-(1000, 0)\nCurrentX = 500: CurrentY = 500\nPrint \"a\";", "515, 500")]
    [InlineData("Scale (1000, 0)-(0, 1000)\nCurrentX = 500: CurrentY = 500\nPrint \"a\";\ns = Format$(TextWidth(\"abc\"), \"0.0000\") & \" \"", "-45.0000 485, 500")]
    [InlineData("Scale (1000, 0)-(0, 1000)\nPrint Tab(5); \"a\";", "-65, 0")]
    [InlineData("ScaleLeft = -500: ScaleTop = 200\nPrint \"a\"", "-5, 395")]
    [InlineData("CurrentX = 7: CurrentY = 8\nPrint \"a\";", "90, 15")]
    [InlineData("CurrentX = 22: CurrentY = 23\nPrint \"a\";", "105, 30")]
    [InlineData("CurrentX = 7: CurrentY = 8\nPrint \"\";", "7, 8")]
    [InlineData("CurrentX = 1007: CurrentY = 8\nPrint Tab(1);", "0, 210")]
    public void A_scale_of_ones_own_turns_and_shifts_it(string code, string expected) => PrintsAt(code, expected);

    [AvaloniaTheory(Skip = WindowsFonts, SkipUnless = nameof(OnWindows))]
    [InlineData("FontSize = 24\nPrint \"a\";\nFontSize = 8.25\nPrint", "0, 195")]
    [InlineData("Print \"a\";\nFontSize = 24\nPrint", "0, 555")]
    [InlineData("FontSize = 24\nPrint \"a\";\nFontSize = 8.25\nPrint \"b\"", "0, 195")]
    [InlineData("FontBold = True\ns = TextWidth(\"Hello\") & \" \" & TextHeight(\"Hello\") & \" \" & TextWidth(\"H\") & \" \" & TextWidth(\"\") & \" \"\nPrint \"Hello\";", "435 195 135 0 435, 0")]
    [InlineData("FontItalic = True\ns = TextWidth(\"Hello\") & \" \" & TextHeight(\"Hello\") & \" \" & TextWidth(\"H\") & \" \"\nPrint \"Hello\";", "360 195 120 360, 0")]
    [InlineData("FontBold = True: FontItalic = True\ns = TextWidth(\"Hello\") & \" \" & TextWidth(\"H\") & \" \"\nPrint \"Hello\";", "435 135 435, 0")]
    [InlineData("FontBold = True\nPrint \"Hel\"; \"lo\";", "435, 0")]
    [InlineData("FontBold = True\nPrint ,", "1260, 0")]
    [InlineData("FontName = \"Arial\": FontSize = 12\ns = TextWidth(\"Hello, World\") & \" \" & TextHeight(\"H\") & \" \"\nPrint \"Hello, World\";", "1260 270 1260, 0")]
    [InlineData("FontName = \"Arial\": FontSize = 12: FontBold = True\ns = TextWidth(\"Hello, World\") & \" \" & TextHeight(\"H\") & \" \"\nPrint \"Hello, World\";", "1380 285 1380, 0")]
    [InlineData("FontName = \"Arial\": FontSize = 24\ns = TextWidth(\"AVAVAV\") & \" \" & TextWidth(\"A\") & \" \" & TextWidth(\"V\") & \" \"\nPrint \"AVAVAV\";", "1740 315 315 1740, 0")]
    [InlineData("FontName = \"Times New Roman\": FontSize = 14: FontItalic = True\ns = TextWidth(\"fjord\") & \" \" & TextHeight(\"H\") & \" \" & TextWidth(\"f\") & \" \"\nPrint \"fjord\";", "525 315 75 525, 0")]
    [InlineData("FontName = \"Courier New\": FontSize = 10\ns = TextWidth(\"iiiWWW\") & \" \" & TextHeight(\"H\") & \" \"\nPrint \"iiiWWW\", \"x\";", "720 240 1800, 0")]
    [InlineData("FontName = \"Tahoma\": FontSize = 8\ns = TextWidth(\"The quick brown fox\") & \" \" & TextHeight(\"H\") & \" \"\nPrint \"The quick brown fox\";", "1455 195 1455, 0")]
    [InlineData("FontName = \"Verdana\": FontSize = 8\ns = TextWidth(\"The quick brown fox\") & \" \" & TextHeight(\"H\") & \" \"\nPrint ,", "1740 195 1260, 0")]
    [InlineData("FontName = \"Wingdings\": FontSize = 12\ns = TextWidth(\"abc\") & \" \" & TextHeight(\"H\") & \" \"\nPrint ,", "705 255 2940, 0")]
    [InlineData("s = TextWidth(\"The quick brown fox jumps over the lazy dog\") & \" \" & TextWidth(\"0123456789\") & \" \" & TextWidth(\"WWW\") & \" \" & TextWidth(\"iii\") & \" \"", "3165 900 495 90 0, 0")]
    public void Each_font_measures_as_in_VB6(string code, string expected) => PrintsAt(code, expected);

    [AvaloniaTheory(Skip = WindowsFonts, SkipUnless = nameof(OnWindows))]
    [InlineData("Set o = Me\no.Print \"a\"; \"b\";\ns = o.TextWidth(\"abc\") & \" \" & o.TextHeight(\"abc\") & \" \"", "270 195 180, 0")]
    [InlineData("s = CallByName(Me, \"TextWidth\", VbMethod, \"abc\") & \" \"", "270 0, 0")]
    [InlineData("s = TextWidth(Str:=\"abc\") & \" \" & Me.TextWidth(Str:=\"a\") & \" \"", "270 90 0, 0")]
    [InlineData("s = TextWidth(True) & \" \" & TextWidth(1.5) & \" \" & TextWidth(-1) & \" \"", "330 225 135 0, 0")]
    [InlineData("TextWidth \"abc\"", "0, 0")]
    [InlineData("Print (\"a\"); (\"b\");", "180, 0")]
    [InlineData("Print \"a\";\nPrint ;\nPrint \"b\";", "180, 0")]
    [InlineData("AutoRedraw = False\nPrint \"a\";", "90, 0")]
    [InlineData("Font.Size = 24\nFont.Name = \"Arial\"\ns = TextHeight(\"a\") & \" \"\nFont.Bold = True\ns = s & TextWidth(\"a\") & \" \"", "540 270 0, 0")]
    [InlineData("Picture1.Print \"a\", \"b\"\ns = Picture1.CurrentX & \" \" & Picture1.CurrentY & \" \" & Picture1.TextWidth(\"abc\") & \" \"", "0 195 270 0, 0")]
    [InlineData("Set o = Picture1\no.Print \"x\";\ns = Picture1.CurrentX & \" \" & o.TextHeight(\"x\") & \" \"", "75 195 0, 0")]
    public void It_is_reached_every_way_VB6_has(string code, string expected) => PrintsAt(code, expected);

    [AvaloniaTheory(Skip = WindowsFonts, SkipUnless = nameof(OnWindows))]
    [InlineData("Print \"H\";", "1,2-6,10")]
    [InlineData("CurrentX = 150: CurrentY = 150\nPrint \"H\";", "11,12-16,20")]
    [InlineData("FontBold = True\nPrint \"H\";", "1,2-7,10")]
    [InlineData("FontItalic = True\nPrint \"H\";", "2,2-11,10")]
    [InlineData("FontUnderline = True\nPrint \"HH\";", "0,2-15,12")]
    [InlineData("FontUnderline = True\nPrint \"  \";", "0,12-5,12")]
    [InlineData("FontUnderline = True\nPrint \"H\" & vbTab & \"H\";", "0,2-47,12")]
    [InlineData("FontStrikethru = True\nPrint \"HH\";", "0,2-15,10")]
    [InlineData("DrawMode = 7: DrawWidth = 5: DrawStyle = 2\nPrint \"H\";", "1,2-6,10")]
    public void The_ink_is_where_VB6_puts_it(string code, string expected) => Prints(code + "\nDebug.Print Ink(80, 40)", expected);

    // The cell is as high as the font, and a slanted or thickened letter's reaches past its own width.
    [AvaloniaTheory(Skip = WindowsFonts, SkipUnless = nameof(OnWindows))]
    [InlineData("Print \"H\", \"H\"; Spc(2); \"H\";", 0, "........bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb........bbbbbbbbbbbb......")]
    [InlineData("FontItalic = True\nPrint \"H\";", 0, "..............bbbbbbb")]
    [InlineData("FontBold = True\nPrint \"H\";", 0, "..........bbbbbbbbbbb")]
    [InlineData("Print \"H\" & vbTab & \"H\";", 0, "................................................bbbbbbbbbbbbb")]
    [InlineData("Print \"H\";", 12, "........bbbbb")]
    [InlineData("Print \"H\";", 13, "bbbbbbbbbbbbb")]
    public void Without_FontTransparent_BackColor_fills_the_texts_cell(string code, int row, string expected) => Prints(
        "Line (0, 0)-(3000, 600), vbBlue, BF\nCurrentX = 0: CurrentY = 0\nFontTransparent = False\n" + code
        + $"\nDebug.Print FontTransparent & Row({row}, {expected.Length - 1})", "False" + expected);

    // Skia gives no glyphs for a text with half a surrogate pair in it, which ended the program on Linux and macOS.
    [AvaloniaTheory]
    [InlineData("ChrW$(&HD83D)")]
    [InlineData("ChrW$(&HDE00)")]
    [InlineData("\"a\" & Left$(ChrW$(&HD83D) & ChrW$(&HDE00), 1) & \"b\"")]
    [InlineData("ChrW$(&HDE00) & ChrW$(&HD83D) & \"b\"")]
    public void Half_a_character_takes_a_place_of_its_own(string text) => Prints($"""
        s = {text}
        Print s;
        Debug.Print (CurrentX = TextWidth(s)) & " " & (TextWidth(s) > 0) & " " & (TextWidth("a" & s & "b") > TextWidth("ab"))
        """, "True True True");

    [AvaloniaFact]
    public void Text_shows_in_ForeColor_and_leaves_with_Cls()
    {
        Prints("""
            FontSize = 40: FontBold = True: ForeColor = vbRed
            Print "H";
            ScaleMode = 3
            For i = 0 To 30
                If Point(i, 25) = vbRed Then s = "red"
            Next
            Debug.Print s
            Cls
            Debug.Print Ink(60, 60) & " " & CurrentX & " " & CurrentY
            """, "red", "9999,9999--1,-1 0 0");
    }

    [AvaloniaTheory(Skip = WindowsFonts, SkipUnless = nameof(OnWindows))]
    [InlineData("s = TextWidth(String$(2978, \"W\")) & \" \"", "491370 0, 0")]
    [InlineData("Print String$(2979, \"W\");", "491535, 0")]
    [InlineData("s = TextHeight(String$(3000, vbCr)) & \" \"", "585195 0, 0")]
    [InlineData("s = TextWidth(String$(2000, \"W\") & vbCr & String$(2000, \"W\")) & \" \"", "330000 0, 0")]
    public void Only_a_width_has_a_limit(string code, string expected) => PrintsAt(code, expected);

    // A form is 400 pixels wide here, so all but a few of the letters are off it.
    [AvaloniaFact]
    public void A_long_text_shows_the_letters_that_reach_the_form()
    {
        Prints("""
            FontName = "Courier New": FontSize = 12
            Dim one As String, all As String
            Print "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            one = Ink(399, 40) & Row(8, 200)
            Cls
            ScaleMode = 1
            CurrentX = -3000 * TextWidth("x")
            Print String$(3000, "x") & "ABCDEFGHIJKLMNOPQRSTUVWXYZ" & String$(20000, " ");
            all = Ink(399, 40) & Row(8, 200)
            Debug.Print (one = all) & " " & (Len(Replace(one, ".", "")) > 20)
            """, "True True");
    }

    // Over a PictureBox's background and over what's been drawn, the letters' edges mix with what's there.
    [AvaloniaFact]
    public void Every_pixel_of_a_text_lies_between_its_colour_and_the_ground()
    {
        Prints("""
            Dim x As Long, y As Long, c As Long, n As Long
            Picture1.BackColor = vbYellow: Picture1.ForeColor = vbBlue: Picture1.FontName = "Arial": Picture1.FontSize = 20
            Picture1.Print "Sg";
            Picture1.ScaleMode = 3
            For y = 0 To 40: For x = 0 To 60
                c = Picture1.Point(x, y)
                If c <> vbYellow Then n = n + 1
                If Abs((c And 255) + (c \ 65536) - 255) > 1 Or (c And 255) <> ((c \ 256) And 255) Then Debug.Print Hex$(c)
            Next: Next
            Debug.Print n > 50
            """, "True");
    }

    [AvaloniaTheory]
    [InlineData("Print \"a\"; 1 / 0; \"b\";", 11)]
    [InlineData("s = TextWidth(Null)", 94)]
    [InlineData("Set o = Me\ns = o.TextWidth()", 450)]
    [InlineData("s = TextWidth(String$(5000, \"W\"))", 6)]
    [InlineData("Print Tab(40000); \"a\";", 6)]
    [InlineData("Print Spc(Null); \"a\";", 94)]
    public void An_error_in_the_list_leaves_the_form_as_it_was(string code, int error) => Prints(
        "On Error Resume Next\n" + code + "\nDebug.Print Err.Number & \" \" & At() & \" \" & Ink(40, 40)", $"{error} 0, 0 9999,9999--1,-1");

    [AvaloniaFact]
    public void A_line_after_a_text_starts_at_0_below_it()
    {
        Prints("""
            Print "one"
            Debug.Print CurrentX & " " & (CurrentY = TextHeight("one"))
            Print "two";
            Debug.Print (CurrentX = TextWidth("two")) & " " & (CurrentY = TextHeight("one"))
            Print "a" & vbCrLf & "bb";
            Debug.Print (CurrentX = TextWidth("bb")) & " " & (CurrentY = 2 * TextHeight("one"))
            Debug.Print TextWidth("") & " " & (TextHeight("") = TextHeight("x")) & " " & (TextHeight(vbCrLf) = 2 * TextHeight("x"))
            Debug.Print TypeName(TextWidth("a")) & " " & TypeName(TextHeight("a"))
            """, "0 True", "True True", "True True", "0 True True", "Single Single");
    }

    // At 150% the letters are drawn at the screen's own scale, and a program still reads the pixels it has at 100%.
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void On_a_scaled_display_the_text_is_sharp_and_Point_reads_the_same(bool autoRedraw, bool inPicture)
    {
        var target = inPicture ? "Picture1." : "";
        var procedures = $"""
            Public Sub Draw()
                {target}AutoRedraw = {autoRedraw}
                {target}ScaleMode = vbPixels
                {target}BackColor = vbWhite: {target}ForeColor = vbBlue
                {target}Font.Size = 48
                {target}CurrentX = 20: {target}CurrentY = 10
                {target}Print "HO";
                {target}Line (0, 40)-(200, 44), vbRed, BF
            End Sub
            Public Sub Tell()
                Dim x As Long, y As Long, s As String, c As Long
                For y = 0 To 90 Step 3
                    For x = 0 To 160
                        c = (c * 7 + {target}Point(x, y) Mod 65521) And 16777215
                    Next
                Next
                Debug.Print c
            End Sub
            Public Sub Wipe()
                {target}Cls
            End Sub
            """;
        List<string> told = [];
        foreach (var scaling in new[] { 1, 1.5 })
        {
            var run = RunLoad(PrintForm, "", window =>
            {
                window.SetRenderScaling(scaling);
                window.UpdateLayout();
                var canvas = window.GetLogicalDescendants().OfType<Canvas>().First(c => c.Children.OfType<VBPictureBox>().Any());
                var picture = canvas.Children.OfType<VBPictureBox>().Single();
                var host = inPicture ? picture.ChildHost! : canvas;
                picture.IsVisible = inPicture;
                PixelSize Shown() => ((Avalonia.Media.Imaging.Bitmap)((ImageBrush)host.Background!).Source!).PixelSize;
                var form = (VBFormRuntime)window;

                form.ExecuteSub("Draw");
                form.ExecuteSub("Tell");

                var across = Shown().Width / host.Bounds.Width;
                across.Should().BeApproximately(scaling, 0.01);
                CheckLetters(window, host, scaling);
                form.ExecuteSub("Wipe");
                (Shown().Width / host.Bounds.Width).Should().BeApproximately(1, 0.01, "nothing is left that needs more than VB6's pixels");
            }, procedures);
            run.Errors.Should().BeEmpty();
            told.Add(run.Printed.Should().ContainSingle().Subject);
        }
        told[1].Should().Be(told[0]);
    }

    // The H's left stem: blue, as wide on every row, above the red bar and below it, and none of it on the bar.
    private static void CheckLetters(Window window, Control host, double scaling)
    {
        var context = ExecutionContext.Capture();
        Dispatcher.UIThread.RunJobs();
        ExecutionContext.Restore(context!);
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No rendered frame");
        using var buffer = frame.Lock();
        var origin = host.TranslatePoint(default, window)!.Value;
        Color At(double x, double y)
        {
            var offset = (int)((origin.Y + y) * scaling) * buffer.RowBytes + (int)((origin.X + x) * scaling) * 4;
            byte Byte(int i) => System.Runtime.InteropServices.Marshal.ReadByte(buffer.Address, offset + i);
            return buffer.Format == Avalonia.Platform.PixelFormat.Bgra8888 ? Color.FromRgb(Byte(2), Byte(1), Byte(0)) : Color.FromRgb(Byte(0), Byte(1), Byte(2));
        }
        int Stem(double y)
        {
            var count = 0;
            for (var x = 20.0; x < 40; x += 1 / scaling)
                if (At(x, y) == Colors.Blue) count++;
            return count;
        }
        // Some fonts have the H's crossbar above the bar, as on a Mac, so it's the narrowest row on each side that is the stem alone.
        int Narrowest(int from, int to) => Enumerable.Range(from, to - from + 1).Select(y => Stem(y)).Where(count => count > 0).DefaultIfEmpty().Min();
        Narrowest(28, 38).Should().BeGreaterThan(3, "at {0} the row is {1}", scaling,
            string.Join(" ", Enumerable.Range(0, 70).Select(x => At(x, 35).ToString())));
        Narrowest(47, 57).Should().Be(Narrowest(28, 38));
        Stem(42).Should().Be(0);
        At(30, 42).Should().Be(Colors.Red);
        At(150, 42).Should().Be(Colors.Red);
        At(10, 35).Should().Be(Colors.White);
    }

    // The same rules on any system, with a font whose column is 5 pixels, whose line is 13 and whose letters are all 6.
    [Theory]
    [InlineData(0, 0, "a,b", 76, 0)]
    [InlineData(68, 0, ",b", 146, 0)]      // the fourteenth column has begun, so the next zone is the third
    [InlineData(65, 0, ",b", 76, 0)]
    [InlineData(-33, 0, ",b", 76, 0)]
    [InlineData(0, 33, ",b", 109, 0)]
    [InlineData(0, 0, "a<2>b", 26, 0)]
    [InlineData(-33, 0, "<1>b", 11, 0)]
    [InlineData(0, 0, "a[2]b", 11, 13)]    // the second column is behind the text
    [InlineData(0, 0, "a[3]b", 16, 0)]
    [InlineData(0, 33, "[3]b", 49, 0)]
    [InlineData(0, 0, "a|b", 46, 0)]
    [InlineData(-100, 0, "|b", -34, 0)]
    [InlineData(40, 0, "|b", 86, 0)]
    [InlineData(67, 0, "a.", 0, 13)]
    [InlineData(67, 33, "a.", 33, 13)]
    public void The_layout_counts_whole_columns_from_the_lines_start(int x, int start, string list, int left, int top)
    {
        var page = new Page { X = x, Start = start };
        var whole = new PrintedTextLayout.Whole();
        VbPrint.ITarget print = whole;
        for (var i = 0; i < list.Length; i++)
            switch (list[i])
            {
                case ',': print.NextZone(); break;
                case '.': print.EndLine(); break;
                case '|': print.Write("\t"); break;
                case '<': print.Spc(list[i + 1] - '0'); i += 2; break;
                case '[': print.Tab(list[i + 1] - '0'); i += 2; break;
                default: print.Write(list[i].ToString()); break;
            }
        page.X.Should().Be(x, "nothing is printed before the whole list has been read");

        whole.PrintOn(new PrintedTextLayout.Target(page));

        (page.X, page.Y).Should().Be((left, top));
    }

    private sealed class Page : IPrintedTextDevice, IPrinterFontMetrics
    {
        public int X { get; set; }
        public int Y { get; private set; }
        public int Start { get; init; }
        public int Height => 13;
        public int Ascent => 11;
        public int ColumnWidth => 5;
        public IPrinterFontMetrics OpenFont() => this;
        public void EndLine(IPrinterFontMetrics font) => (X, Y) = (Start, Y + Height);
        public void Check(string[] parts, IPrinterFontMetrics font) { }
        public void Draw(string text, IPrinterFontMetrics font) => X += Measure(text, null);
        public void Skip(int x, IPrinterFontMetrics font) => X = x;
        public int Measure(string text, int[]? offsets) => 6 * text.Length;
        public void Dispose() { }
    }
}
