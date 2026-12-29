using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

// The pens, dashes, hatches, modes and arcs (#988), beside what VB6 SP6 drew:
// docs/vb6-fidelity-oracle/pens-dashes-hatches-and-arcs-pixel-by-pixel.md.
public partial class DrawingMethodsTests
{
    private const string OnePicture = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption = "Form1"
           ClientHeight = 3000
           ClientWidth = 6000
           Begin VB.PictureBox pic
              AutoRedraw = -1
              BackColor = &H00C0E0FF&
              BorderStyle = 0
              ScaleMode = 3
              Left = 120
              Top = 120
              Width = 1050
              Height = 900
           End
        End
        Attribute VB_Name = "Form1"

        """;

    // Each letter is a colour, as in the file.
    private static int[] Picture(string answer)
    {
        var parts = answer.Split('|');
        var colours = parts[0].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(c => int.Parse(c, NumberStyles.HexNumber)).ToArray();
        List<int> all = [];
        foreach (var row in parts.Skip(1))
        {
            var (counts, times) = row.Split('*') is [var c, var n] ? (c, int.Parse(n)) : (row, 1);
            List<int> pixels = [];
            var count = 0;
            foreach (var letter in counts)
                if (char.IsDigit(letter)) count = count * 10 + letter - '0';
                else
                {
                    pixels.AddRange(Enumerable.Repeat(colours[letter - 'a'], count));
                    count = 0;
                }
            for (; times > 0; times--) all.AddRange(pixels);
        }
        return [.. all];
    }

    [AvaloniaFact]
    public void It_lights_the_pixels_VB6_lights()
    {
        var shapes = File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "Pens", "shapes.txt"))
            .Where(line => !line.StartsWith('#')).ToArray();
        shapes.Length.Should().BeGreaterThan(600);
        List<string> wrong = [];
        var run = RunLoad(OnePicture, "", window =>
        {
            var pic = window.GetLogicalDescendants().OfType<VBPictureBox>().Single();
            void Set(string name, long value) => (name == "ForeColor"
                ? AvaloniaInteroperability.TrySet(pic, VBProperties.ForeColorProperty, new Vb6Value(value))
                : RuntimeDrawing.TrySet(pic, name, new Vb6Value(value))).Should().BeTrue("{0} is set", name);
            static Vb6Value Number(string text) => text == "-" ? Vb6Value.Missing : new Vb6Value(float.Parse(text, CultureInfo.InvariantCulture));
            foreach (var line in shapes)
            {
                var fields = line.Split('|');
                var (state, shape, allowed, answer, after) = (fields[0].Split(' '), fields[1].Split(' '), int.Parse(fields[2]),
                    string.Join('|', fields[3..^1]), fields[^1]);
                Set("DrawMode", 13); Set("DrawWidth", 1); Set("DrawStyle", 0); Set("FillStyle", 1);
                Set("FontTransparent", state[4] == "through" ? -1 : 0);
                RuntimeDrawing.Call(pic, "Cls", []);
                RuntimeDrawing.Statement(pic, "Line", [Number("0"), Number("0"), Number("69"), Number("59"), new Vb6Value(0x336699L)], false, box: "BF");
                Set("ForeColor", 0x55AA0F); Set("FillColor", 0x0F55AA);
                Set("DrawWidth", long.Parse(state[0])); Set("DrawStyle", long.Parse(state[1]));
                Set("DrawMode", long.Parse(state[2])); Set("FillStyle", long.Parse(state[3]));
                Vb6Value[] places = [.. shape.Skip(1).TakeWhile(part => part[0] != 'B').Select(Number)];
                if (shape[0] == "Circle" && places.Length > 3) places = [.. places[..3], Vb6Value.Missing, .. places[3..]];
                RuntimeDrawing.Statement(pic, shape[0], places, false, box: shape[^1][0] == 'B' ? shape[^1] : null);

                var drawn = RuntimeDrawing.ImageOf(pic).ForPainting().Read;
                var expected = Picture(answer);
                expected.Length.Should().Be(70 * 60, "{0}", line);
                var off = 0;
                for (var i = 0; i < expected.Length; i++)
                {
                    var pixel = drawn(i % 70, i / 70);
                    if ((pixel >> 16 & 255 | pixel & 0xFF00 | (pixel & 255) << 16) != expected[i]) off++;
                }
                string Place(string name) => RuntimeDrawing.TryGet(pic, name, out var value)
                    ? VbDisplay.ToText(value) : throw new InvalidOperationException(name);
                if (off > allowed) wrong.Add($"{off} for {allowed}: {fields[0]} {fields[1]}");
                if ($"{Place("CurrentX")},{Place("CurrentY")}" is var at && at != after) wrong.Add($"ends at {at}, not {after}: {fields[1]}");
            }
        });
        run.Errors.Should().BeEmpty();
        wrong.Should().BeEmpty("{0} of {1} shapes differ, such as {2}", wrong.Count, shapes.Length, string.Join("; ", wrong.Take(8)));
    }

    // FontTransparent counts for the gaps from the next Cls, BackColor or AutoRedraw on, and not at once (measured).
    [AvaloniaTheory]
    [InlineData("", "beneath")]
    [InlineData("pic.PSet (60, 50)", "beneath")]
    [InlineData("pic.FillStyle = 3: pic.FillStyle = 2", "beneath")]
    [InlineData("pic.ForeColor = vbRed", "beneath")]
    [InlineData("pic.Refresh", "beneath")]
    [InlineData("pic.Cls: pic.Line (0, 0)-(69, 59), vbGreen, BF", "BackColor")]
    [InlineData("pic.BackColor = vbYellow: pic.Line (0, 0)-(69, 59), vbGreen, BF", "BackColor")]
    [InlineData("pic.AutoRedraw = False: pic.AutoRedraw = True", "BackColor")]
    public void A_gap_takes_up_FontTransparent_at_the_next_Cls(string then, string expected)
    {
        var run = RunLoad(OnePicture, $"""
            pic.BackColor = vbYellow
            pic.Line (0, 0)-(69, 59), vbGreen, BF
            pic.FillStyle = 2
            pic.FontTransparent = False
            {then}
            pic.Line (10, 10)-(40, 40), vbBlue, B
            Debug.Print IIf(pic.Point(12, 14) = vbGreen, "beneath", IIf(pic.Point(12, 14) = vbYellow, "BackColor", pic.Point(12, 14)))
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(expected);
    }

    // As programs write them, on a form, in twips and in a scale of its own, and late-bound.
    [AvaloniaFact]
    public void A_pie_a_gauge_and_a_selection_draw_from_ordinary_code()
    {
        var run = RunLoad(OnePicture, """
            Dim i As Integer, from As Single, part As Single, o As Object
            Const Pi = 3.14159265
            Me.AutoRedraw = True: Me.BackColor = vbWhite
            Me.FillStyle = vbFSSolid
            For i = 1 To 3
                part = i / 6 * 2 * Pi
                Me.FillColor = Choose(i, vbRed, vbGreen, vbBlue)
                Me.Circle (1500, 1500), 900, vbBlack, -(from + 0.0001), -(from + part)
                from = from + part
            Next
            Debug.Print Hex$(Point(2000, 1300)); " "; Hex$(Point(1200, 1000)); " "; Hex$(Point(1500, 2000))
            pic.Scale (-1, 1)-(1, -1)
            pic.DrawWidth = 5
            pic.Circle (0, 0), 0.8, vbBlue, 0, Pi
            ' The radius counts across, so 28 pixels are 0.93 of this scale's height.
            Debug.Print pic.Point(0, 0.93) = vbBlue; pic.Point(0, -0.93) = vbBlue
            pic.ScaleMode = 3: pic.DrawWidth = 1: pic.Cls
            pic.DrawMode = vbInvert: pic.DrawStyle = vbDot
            pic.Line (5, 5)-(60, 50), , B
            Debug.Print pic.Point(60, 5) = pic.BackColor; pic.Point(57, 5) = pic.BackColor
            pic.Line (5, 5)-(60, 50), , B
            Debug.Print pic.Point(60, 5) = pic.BackColor
            Set o = pic
            o.DrawMode = vbCopyPen: o.DrawStyle = vbSolid: o.DrawWidth = 7
            o.Line (10, 10)-(40, 30), vbRed
            Debug.Print o.Point(7, 10) = vbRed; o.Point(25, 20) = vbRed; o.Point(43, 30) = vbRed
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("FF FF00 FF0000", "TrueFalse", "FalseTrue", "True", "TrueTrueTrue");
    }

    // Left, top, right and bottom of what's lit, in pixels.
    [AvaloniaTheory]
    [InlineData("(0, 0)-(35, 60)", "(17, 30), 4", "26 22 42 38", "26 26 42 34", "30 22 38 38", "29 22 39 24", "29 23 42 38")]
    [InlineData("(0, 0)-(70, 30)", "(35, 15), 8", "27 22 43 38", "27 26 43 34", "31 22 39 38", "30 22 40 24", "30 23 43 38")]
    [InlineData("(0, 0)-(140, 20)", "(70, 10), 5", "32 27 38 33", "32 29 38 31", "34 27 36 33", "34 27 36 27", "33 28 38 33")]
    [InlineData("(-1, 1)-(1, -1)", "(0.1, 0.1), 0.4", "25 13 53 41", "25 20 53 34", "32 13 46 41", "28 13 49 18", "30 16 53 41")]
    [InlineData("(100, 0)-(0, 60)", "(50, 30), 11", "27 22 43 38", "27 26 43 34", "31 22 39 38", "30 22 40 24", "30 23 43 38")]
    [InlineData("(0, 0)-(33, 47)", "(16, 23.3), 6.2", "21 17 47 43", "21 23 47 36", "27 17 40 43", "25 17 43 21", "26 19 47 43")]
    public void In_any_scale_a_circle_is_round_and_its_radius_counts_across(string scale, string circle, params string[] boxes)
    {
        var run = RunLoad(OnePicture, string.Join('\n', new[] { "", ", , , , 0.5", ", , , , 2", ", , 0.7, 2.5", ", , -4, 1" }.Select(rest =>
            $"pic.Cls: pic.Scale {scale}: pic.Circle {circle}{rest}: pic.ScaleMode = 3: Lit")), procedures: """
            Private Sub Lit()
                Dim x As Integer, y As Integer, l As Integer, t As Integer, r As Integer, b As Integer
                l = 99: t = 99
                For y = 0 To 59
                    For x = 0 To 69
                        If pic.Point(x, y) <> pic.BackColor Then
                            If x < l Then l = x
                            If x > r Then r = x
                            If y < t Then t = y
                            If y > b Then b = y
                        End If
                    Next
                Next
                Debug.Print l & " " & t & " " & r & " " & b
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(boxes);
    }

    // The arguments are read before the object is asked for the method (measured, one row for each kind of object).
    [AvaloniaTheory]
    [InlineData("o As Object", "Set o = Nothing", "91")]
    [InlineData("o As Variant", "", "424")]
    [InlineData("o As Variant", "o = \"abc\"", "424")]
    [InlineData("o As Object", "Set o = Text1", "438")]
    [InlineData("o As Object", "Set o = New Collection", "438")]
    [InlineData("o As Control", "Set o = Text1", "438")]
    [InlineData("o As Variant", "Set o = Me", "0")]
    [InlineData("o As Object", "Set o = pic", "0")]
    [InlineData("o As Control", "Set o = pic", "0")]
    public void Late_bound_the_arguments_come_first(string declared, string first, string error)
    {
        var run = RunLoad(OnePicture.Replace("   Begin VB.PictureBox", "   Begin VB.TextBox Text1\n      Left = 2000\n   End\n   Begin VB.PictureBox"), $"""
            Dim {declared}
            On Error Resume Next
            {first}
            o.PSet (A(5), A(6)), A(1): Said
            o.Line (A(1), A(2))-(A(3), A(4)), A(5), BF: Said
            o.Line -(A(3), A(4)): Said
            o.Circle (A(9), A(8)), A(7): Said
            """, procedures: """
            Private Function A(ByVal n As Integer) As Integer
                Me.Tag = Me.Tag & n
                A = n
            End Function
            Private Sub Said()
                Debug.Print Err.Number & " " & Me.Tag
                Me.Tag = "": Err.Clear
            End Sub
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(error + " 561", error + " 12345", error + " 34", error + " 987");
    }

    // The numbers a program can hand over are far larger than any screen, and only what shows is worked out.
    [AvaloniaFact]
    public void Shapes_far_larger_than_the_picture_are_drawn_at_once()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var run = RunLoad(OnePicture, """
            pic.DrawStyle = vbDash
            pic.Line (-20000000, -20000000)-(20000000, 20000000), vbRed
            pic.Circle (10000000, 30), 10000000 - 5, vbRed
            pic.DrawWidth = 500: pic.DrawStyle = vbSolid
            pic.Line (-20000000, 300)-(20000000, 300), vbBlue
            pic.FillStyle = vbCross
            pic.Circle (35, 10000000), 10000000 - 50, vbBlue
            pic.DrawWidth = 32767
            pic.PSet (35, 30), vbGreen
            Debug.Print pic.Point(1, 1) = vbGreen; pic.Point(69, 59) = vbGreen
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("TrueTrue");
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(30));
    }
}
