using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Headless.XUnit;

namespace HexIDE.Runtime.Integration.Tests.Views;

// What's kept of a drawing: VB6 SP6, native and p-code, in docs/vb6-fidelity-oracle/what-is-kept-of-a-drawing.md. VB6 gave the same on a
// PictureBox, a form and an MDI child, but for the rows that say so.
public partial class DrawingMethodsTests
{
    private const string KeptPage = """
        VERSION 5.00
        Begin VB.Form Form1
           BorderStyle = 0
           Caption = "Form1"
           ClientHeight = 1500
           ClientWidth = 4500
           ScaleMode = 3
           Begin VB.PictureBox box
              BorderStyle = 0
              Height = 1500
              Left = 0
              ScaleMode = 3
              Top = 0
              Width = 4500
           End
           Begin VB.PictureBox small
              BorderStyle = 0
              Height = 1500
              Left = 0
              ScaleMode = 3
              Top = 0
              Width = 2250
           End
           Begin VB.PictureBox pic
              AutoRedraw = -1
              BorderStyle = 0
              Height = 1500
              Left = 0
              ScaleMode = 3
              Top = 3000
              Width = 4500
           End
        End
        Attribute VB_Name = "Form1"

        """;

    // T is what's drawn on. A blue square covers the left third and more of it.
    private const string KeptProcedures = """
        Private T As Object, held As StdPicture
        Private Sub Size(ByVal w As Long)
            If T Is Me Then Me.Width = Me.Width + (w - Me.ScaleWidth) * 15 Else T.Width = w
            DoEvents
        End Sub
        Private Sub Red()
            T.Line (0, 0)-(299, 99), vbRed, BF
        End Sub
        Private Sub Square(ByVal c As Long)
            T.Line (0, 0)-(120, 99), c, BF
        End Sub
        Private Function N(ByVal c As Long) As String
            Select Case c
            Case vbRed: N = "red"
            Case vbBlue: N = "blue"
            Case vbYellow: N = "yellow"
            Case vbWhite: N = "white"
            Case -1: N = "-1"
            Case Else: N = "back"
            End Select
        End Function
        Private Sub P(ByVal what As String)
            Debug.Print what & ": " & N(T.Point(50, 50)) & " " & N(T.Point(250, 50))
        End Sub
        Private Sub I(ByVal what As String, ByVal image As StdPicture)
            pic.Cls
            pic.PaintPicture image, 0, 0
            Debug.Print what & ": " & N(pic.Point(50, 50)) & " " & N(pic.Point(250, 50))
        End Sub
        """;

    private static void Keeps(string target, string code, params string[] expected)
    {
        var run = RunLoad(KeptPage, $"Set T = {target}: T.AutoRedraw = True\n{code}", procedures: KeptProcedures);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected);
    }

    [AvaloniaTheory]
    [InlineData("box")]
    [InlineData("Me")]
    public void A_smaller_box_loses_nothing_that_was_kept(string target) => Keeps(target, """
        Red
        T.AutoRedraw = False: Set held = T.Image
        Size 150: P "150": I "Image", T.Image
        Size 300: P "300"
        T.Refresh: P "Refresh": I "Image", T.Image: I "held", held
        T.AutoRedraw = True: Size 150: P "on, 150"
        Size 300: P "on, 300"
        """, "150: red -1", "Image: red red", "300: red red", "Refresh: red red", "Image: red red", "held: red red", "on, 150: red red", "on, 300: red red");

    // What was drawn with AutoRedraw off is lost where the box was cut, and stays in the rest of it.
    [AvaloniaTheory]
    [InlineData("box")]
    [InlineData("Me")]
    public void Where_it_was_cut_the_window_shows_what_was_kept(string target) => Keeps(target, """
        Me.Show: DoEvents
        Red
        T.AutoRedraw = False: T.Line (0, 0)-(299, 99), vbYellow, BF: P "drawn over"
        Size 150: Size 300: P "300"
        T.Refresh: P "Refresh"
        """, "drawn over: yellow yellow", "300: yellow red", "Refresh: red red");

    [AvaloniaTheory]
    [InlineData("small", "blue back")]
    [InlineData("Me", "blue blue")]
    public void Drawn_past_the_edge_a_form_keeps_it_and_a_box_doesnt(string target, string larger) => Keeps(target, """
        Size 150: T.Line (0, 0)-(299, 99), vbBlue, BF
        Size 300: P "300"
        """, "300: " + larger);

    [AvaloniaTheory]
    [InlineData("box", "Square vbRed", "red back")]
    [InlineData("Me", "Square vbRed", "red back")]
    [InlineData("box", "T.Cls", "blue back")]
    [InlineData("Me", "T.Cls", "blue back")]
    [InlineData("box", "T.Cls: Square vbRed", "red back")]
    [InlineData("Me", "Square vbRed: T.Cls", "blue back")]
    public void AutoRedraw_on_again_takes_nothing_over(string target, string between, string off) => Keeps(target, $"""
        Square vbBlue: Set held = T.Image
        T.AutoRedraw = False: {between}: P "off"
        T.AutoRedraw = True: P "on": I "Image", T.Image
        T.Refresh: P "Refresh": Debug.Print held Is T.Image
        T.Line (200, 0)-(299, 99), vbYellow, BF: I "held", held
        T.AutoRedraw = False: T.Refresh: P "off again"
        """, "off: " + off, "on: blue back", "Image: blue back", "Refresh: blue back", "True", "held: blue yellow", "off again: blue yellow");

    // The same colour again does nothing on a form. It's the same when it's the same number, and not when it looks the same.
    [AvaloniaTheory]
    [InlineData("box", "T.BackColor = vbYellow", "yellow yellow", "blue back")]
    [InlineData("Me", "T.BackColor = vbYellow", "yellow yellow", "blue back")]
    [InlineData("box", "T.BackColor = T.BackColor", "back back", "blue back")]
    [InlineData("Me", "T.BackColor = T.BackColor", "blue back", "blue red")]
    [InlineData("box", "T.AutoRedraw = False: T.BackColor = vbYellow: T.AutoRedraw = True", "yellow yellow", "blue back")]
    [InlineData("Me", "T.AutoRedraw = False: T.BackColor = vbYellow: T.AutoRedraw = True", "yellow yellow", "blue back")]
    [InlineData("Me", "T.AutoRedraw = False: T.BackColor = T.BackColor: T.AutoRedraw = True", "blue back", "blue red")]
    public void A_new_BackColor_wipes_what_is_kept_and_lets_go_of_the_Image(string target, string colour, string after, string image) => Keeps(target, $"""
        Square vbBlue: Set held = T.Image
        {colour}: P "set"
        T.Refresh: P "Refresh"
        T.Line (200, 0)-(299, 99), vbRed, BF: I "held", held
        """, "set: " + after, "Refresh: " + after, "held: " + image);

    [AvaloniaTheory]
    [InlineData("box")]
    [InlineData("Me")]
    public void The_same_white_by_another_number_wipes(string target) => Keeps(target, """
        T.BackColor = vbWhite: Square vbBlue
        T.BackColor = &H80000005: P "set"
        """, "set: white white");

    // When FontTransparent counts for the gaps of a dash, beside the rows for Cls and AutoRedraw in the test above.
    [AvaloniaTheory]
    [InlineData("box", "", "red yellow")]
    [InlineData("box", "T.BackColor = T.BackColor: Call Yellow", "red back")]
    [InlineData("Me", "T.BackColor = T.BackColor: Call Yellow", "red yellow")]
    [InlineData("box", "T.BackColor = vbWhite: Call Yellow", "red white")]
    [InlineData("Me", "T.BackColor = vbWhite: Call Yellow", "red white")]
    [InlineData("box", "Set T.Picture = LoadPicture(): Call Yellow", "red back")]
    [InlineData("Me", "Set T.Picture = LoadPicture(): Call Yellow", "red back")]
    [InlineData("Me", "T.Refresh: T.Print \"a\";", "red yellow")]
    [InlineData("box", "FIRST", "red back")]
    [InlineData("Me", "FIRST", "red back")]
    public void When_FontTransparent_counts(string target, string then, string expected)
    {
        var run = RunLoad(KeptPage, $"""
            Set T = {target}: T.AutoRedraw = True
            {(then == "FIRST" ? "T.FontTransparent = False: Call Yellow" : $"Call Yellow: T.FontTransparent = False: {then}")}
            T.DrawStyle = 2: T.Line (0, 50)-(299, 50), vbRed
            Debug.Print N(T.Point(1, 50)) & " " & N(T.Point(4, 50))
            """, procedures: KeptProcedures + "\nPrivate Sub Yellow()\n    T.Line (0, 0)-(299, 99), vbYellow, BF\nEnd Sub\n");
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected);
    }

    [AvaloniaFact]
    public void An_MDI_child_keeps_its_drawing_as_a_form_does()
    {
        var run = MDIChildRuntimeTests.Run("""
            Form1.Show
            DoEvents
            Dim w As Single, k As StdPicture
            Form1.AutoRedraw = True: Form1.ScaleMode = 3: w = Form1.Width
            Form1.Line (0, 0)-(400, 99), vbRed, BF
            Set k = Form1.Image
            Form1.AutoRedraw = False
            Form1.Width = w - 900: DoEvents
            Debug.Print "smaller " & Form1.Point(Form1.ScaleWidth - 5, 50) & " " & Form1.Point(Form1.ScaleWidth + 20, 50)
            Form1.Width = w: DoEvents
            Debug.Print "back " & Form1.Point(Form1.ScaleWidth - 5, 50)
            Form1.Line (0, 0)-(100, 99), vbBlue, BF
            Debug.Print "off " & Form1.Point(50, 50)
            Form1.AutoRedraw = True
            Debug.Print "on " & Form1.Point(50, 50) & " " & (k Is Form1.Image) & " " & (k.Width > Form1.ScaleX(Form1.ScaleWidth + 100, 3, 8))
            Form1.BackColor = Form1.BackColor
            Debug.Print "same " & Form1.Point(50, 50) & " " & (k Is Form1.Image)
            Form1.BackColor = vbYellow
            Debug.Print "yellow " & Form1.Point(50, 50) & " " & (k Is Form1.Image)
            """);
        run.Errors.Should().BeEmpty();
        run.Log.Where(line => line.Split(' ')[0] is "smaller" or "back" or "off" or "on" or "same" or "yellow").Should()
            .Equal("smaller 255 -1", "back 255", "off 16711680", "on 255 True True", "same 255 True", "yellow 65535 False");
    }
}
