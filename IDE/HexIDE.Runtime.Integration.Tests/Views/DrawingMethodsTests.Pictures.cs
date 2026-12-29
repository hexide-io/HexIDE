using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using HexIDE.Integration.Tests;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

// PaintPicture and Image (#992): VB6 SP6, native and p-code, in docs/vb6-fidelity-oracle/paintpicture-and-image.md. The programs are the
// ones VB6 ran, and what each prints is what VB6 answered.
public partial class DrawingMethodsTests
{
    private const string TwoPictures = """
        VERSION 5.00
        Begin VB.Form Form1
           Caption = "Form1"
           ClientHeight = 3000
           ClientWidth = 6000
           Begin VB.PictureBox src
              AutoRedraw = -1
              BorderStyle = 0
              ScaleMode = 3
              Left = 120
              Top = 120
              Width = 120
              Height = 90
           End
           Begin VB.PictureBox pic
              AutoRedraw = -1
              BackColor = &H00FFFFFF&
              BorderStyle = 0
              ScaleMode = 3
              Left = 1200
              Top = 120
              Width = 360
              Height = 300
           End
        End
        Attribute VB_Name = "Form1"

        """;

    // src gets 8 by 6 pixels with a colour each, and Map shows a drawing with a letter for each of them.
    private const string DrawAndMap = """
        Private Sub Draw()
            Dim x As Long, y As Long
            For y = 0 To 5
                For x = 0 To 7
                    src.PSet (x, y), RGB(x * 30 + 10, y * 40 + 10, 77)
                Next
            Next
        End Sub
        Private Function Map(t As Object, Optional ByVal w As Long = 24, Optional ByVal h As Long = 20) As String
            Dim x As Long, y As Long, c As Long, l As String, last As String, n As Long
            For y = 0 To h - 1
                l = ""
                For x = 0 To w - 1
                    c = t.Point(x, y)
                    If c = vbWhite Then
                        l = l & "."
                    ElseIf (c \ 65536) = 77 And (c And 255) Mod 30 = 10 And ((c \ 256) And 255) Mod 40 = 10 Then
                        l = l & Mid$("01234567abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOP", ((c And 255) \ 30) + 8 * (((c \ 256) And 255) \ 40) + 1, 1)
                    ElseIf c = vbBlack Then
                        l = l & "#"
                    Else
                        l = l & "?"
                    End If
                Next
                If l = last Then
                    n = n + 1
                Else
                    If n > 1 Then Map = Map & "x" & n
                    Map = Map & "/" & l: last = l: n = 1
                End If
            Next
            If n > 1 Then Map = Map & "x" & n
        End Function
        Private Sub Say(ByVal s As String)
            Debug.Print s
        End Sub

        """;

    private const string Letters = "01234567abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOP";

    private static void Paints(string code, string procedures, params string[] expected)
    {
        var folder = Directory.CreateTempSubdirectory("hexide-paint-");
        try
        {
            var temp = $"Private Function TempFile(ByVal n As String) As String\nTempFile = \"{folder.FullName}{Path.DirectorySeparatorChar}\" & n\nEnd Function\n";
            var run = RunLoad(TwoPictures, "Dim p As StdPicture\nMe.AutoRedraw = True\nDraw\n" + code, procedures: DrawAndMap + temp + procedures);
            run.Errors.Should().BeEmpty();
            run.Printed.Should().Equal(expected);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void It_takes_the_pixels_VB6_takes()
    {
        var calls = File.ReadAllLines(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "PaintPicture", "calls.txt"))
            .Where(line => !line.StartsWith('#')).Select(line => line.Split(" = ")).ToArray();
        calls.Length.Should().BeGreaterThan(400);
        var run = RunLoad(TwoPictures, "Draw", window =>
        {
            var boxes = window.GetLogicalDescendants().OfType<VBPictureBox>().ToArray();
            var (src, pic) = (boxes.Single(b => b.Width == 8), boxes.Single(b => b.Width == 24));
            var image = new Vb6Value(RuntimeDrawing.ImageOf(src));
            foreach (var call in calls)
            {
                RuntimeDrawing.Call(pic, "Cls", []);
                string drawn;
                try
                {
                    RuntimeDrawing.Call(pic, "PaintPicture", [image, .. call[0].Split(',').Select(a => string.IsNullOrWhiteSpace(a) ? Vb6Value.Missing
                        : new Vb6Value(float.Parse(a, System.Globalization.CultureInfo.InvariantCulture)))]);
                    drawn = Drawn(pic);
                }
                catch (VBRunTimeException e)
                {
                    drawn = "error " + e.Error.ErrNo;
                }
                drawn.Should().Be(call[1], "{0}", call[0]);
            }
        }, DrawAndMap);
        run.Errors.Should().BeEmpty();
    }

    // As the file writes it: each row of letters behind its first column and row.
    private static string Drawn(VBPictureBox pic)
    {
        string Row(int y) => string.Concat(Enumerable.Range(0, 24).Select(x =>
        {
            var colour = (long)RuntimeDrawing.Call(pic, "Point", [new Vb6Value(x), new Vb6Value(y)]).Value!;
            return colour == 0xFFFFFF ? '.' : Letters[(int)((colour & 255) / 30 + 8 * ((colour >> 8 & 255) / 40))];
        }));
        var rows = Enumerable.Range(0, 20).Select(Row).ToArray();
        var parts = new System.Collections.Generic.List<string>();
        for (var y = 0; y < rows.Length;)
        {
            var same = rows.Skip(y).TakeWhile(row => row == rows[y]).Count();
            if (rows[y].Trim('.') is { Length: > 0 } letters)
                parts.Add($"{rows[y].Length - rows[y].TrimStart('.').Length},{y}{(same > 1 ? "x" + same : "")}:{letters}");
            y += same;
        }
        return parts.Count == 0 ? "nothing" : string.Join(" ", parts);
    }

    // Places and sizes are in the target's scale, the source's among them, and an axis that runs the other way turns the picture round.
    [AvaloniaFact]
    public void In_each_scale() => Paints("""
        pic.ScaleMode = vbTwips
        pic.PaintPicture src.Image, 30, 45
        Say Map2(pic)
        pic.Cls: pic.PaintPicture src.Image, 30, 45, 240, 180
        Say Map2(pic)
        pic.Cls: pic.PaintPicture src.Image, 0, 0, 120, 90, 30, 15, 60, 45
        Say Map2(pic)
        pic.Cls: pic.PaintPicture src.Image, 7, 8
        Say Map2(pic)
        pic.Cls: pic.Scale (0, 0)-(1, 1)
        pic.PaintPicture src.Image, 0.5, 0.5
        Say Map2(pic)
        pic.Cls: pic.PaintPicture src.Image, 0, 0, 1, 1
        Say Map2(pic)
        pic.Cls: pic.Scale (0, 20)-(24, 0)
        pic.PaintPicture src.Image, 0, 20
        Say Map2(pic)
        pic.Cls: pic.PaintPicture src.Image, 0, 20, 8, -6
        Say Map2(pic)
        pic.Cls: pic.PaintPicture src.Image, 2, 6, 8, 6
        Say Map2(pic)
        pic.Cls: pic.Scale (24, 0)-(0, 20)
        pic.PaintPicture src.Image, 10, 0
        Say Map2(pic)
        pic.Cls: pic.ScaleMode = 0: pic.ScaleLeft = 5
        pic.PaintPicture src.Image, 5, 0, , , 1, 1
        Say Map2(pic)
        """, """
        Private Function Map2(t As PictureBox) As String
        Dim l As Single, tp As Single, w As Single, h As Single, m As Integer
        m = t.ScaleMode: l = t.ScaleLeft: tp = t.ScaleTop: w = t.ScaleWidth: h = t.ScaleHeight
        t.ScaleMode = 3
        Map2 = Map(t)
        t.ScaleMode = m
        If m = 0 Then t.Scale (l, tp)-(l + w, tp + h)
        End Function

        """,
        "/........................x3/..01234567............../..abcdefgh............../..ijklmnop............../..qrstuvwx............../..yzABCDEF............../..GHIJKLMN............../........................x11",
        "/........................x3/..0011223344556677......x2/..aabbccddeeffgghh......x2/..iijjkkllmmnnoopp......x2/..qqrrssttuuvvwwxx......x2/..yyzzAABBCCDDEEFF......x2/..GGHHIIJJKKLLMMNN......x2/........................x5",
        "/ccddeeff................x2/kkllmmnn................x2/ssttuuvv................x2/........................x14",
        "/......................../01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x13",
        "/........................x10/............01234567..../............abcdefgh..../............ijklmnop..../............qrstuvwx..../............yzABCDEF..../............GHIJKLMN..../........................x4",
        "/000111222333444555666777x3/aaabbbcccdddeeefffggghhhx4/iiijjjkkklllmmmnnnooopppx3/qqqrrrssstttuuuvvvwwwxxxx3/yyyzzzAAABBBCCCDDDEEEFFFx4/GGGHHHIIIJJJKKKLLLMMMNNNx3",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/........................x9/..GHIJKLMN............../..yzABCDEF............../..qrstuvwx............../..ijklmnop............../..abcdefgh............../..01234567............../........................x5",
        "/..............01234567../..............abcdefgh../..............ijklmnop../..............qrstuvwx../..............yzABCDEF../..............GHIJKLMN../........................x14",
        "/efgh..................../mnop..................../uvwx..................../CDEF..................../KLMN..................../........................x15");

    [AvaloniaFact]
    public void Image_is_the_drawing_itself_and_a_Picture_made_from_it_a_copy() => Paints("""
        pic.CurrentX = 5: pic.CurrentY = 6
        pic.PaintPicture src.Image, 2, 3
        Say pic.CurrentX & " " & pic.CurrentY
        Set p = src.Image
        Say TypeName(p) & " " & p.Type & " " & p.Width & " " & p.Height & " " & TypeName(src.Image) & " " & (src.Image Is src.Image) & " " & (src.Picture Is Nothing) & " " & src.Picture.Type
        src.PSet (0, 0), vbBlack
        pic.Cls: pic.PaintPicture p, 0, 0
        Say Map(pic)
        src.Cls
        pic.Cls: pic.PaintPicture p, 0, 0
        Say Map(pic)
        Draw
        Set pic.Picture = src.Image
        Say Map(pic)
        src.Cls
        Say Map(pic)
        pic.Cls
        Say Map(pic)
        Say pic.Picture.Type & " " & pic.Picture.Width & " " & pic.Image.Width
        Set pic.Picture = Nothing
        Say Map(pic)
        Set pic.Picture = LoadPicture()
        Say pic.Picture.Type
        """, "",
        "5 6",
        "Picture 1 212 159 Picture True False 0",
        "/#1234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/#1234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "1 212 635",
        "/........................x20",
        "0");

    [AvaloniaFact]
    public void Its_own_Image_paints_nothing() => Paints("""
        pic.PaintPicture src.Image, 0, 0
        pic.PaintPicture pic.Image, 4, 0
        Say Map(pic)
        pic.Cls: pic.PaintPicture src.Image, 0, 0
        pic.PaintPicture pic.Image, 0, 2, 24, 18, 0, 0, 24, 18
        Say Map(pic)
        pic.Cls: pic.PaintPicture src.Image, 0, 2
        pic.PaintPicture pic.Image, 0, 0, 24, 18, 0, 2, 24, 18
        Say Map(pic)
        pic.Cls: pic.PaintPicture src.Image, 0, 0
        Set p = pic.Image
        pic.PaintPicture p, 8, 6
        pic.PaintPicture p, 16, 12
        Say Map(pic)
        """, "",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/........................x2/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x12",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14");

    [AvaloniaFact]
    public void A_form_paints_too_and_through_Object() => Paints("""
        Me.BackColor = vbWhite: Me.ScaleMode = 3
        Me.PaintPicture src.Image, 1, 1
        Say Map(Me)
        Cls
        PaintPicture src.Image, 0, 0, 16, 12
        Say Map(Me)
        Dim o As Object
        Set o = Me
        o.Cls: o.PaintPicture src.Image, 3, 0
        Say Map(Me)
        Set o = pic
        o.PaintPicture src.Image, 3, 0
        Say Map(pic)
        """, "",
        "/......................../.01234567.............../.abcdefgh.............../.ijklmnop.............../.qrstuvwx.............../.yzABCDEF.............../.GHIJKLMN.............../........................x13",
        "/0011223344556677........x2/aabbccddeeffgghh........x2/iijjkkllmmnnoopp........x2/qqrrssttuuvvwwxx........x2/yyzzAABBCCDDEEFF........x2/GGHHIIJJKKLLMMNN........x2/........................x8",
        "/...01234567............./...abcdefgh............./...ijklmnop............./...qrstuvwx............./...yzABCDEF............./...GHIJKLMN............./........................x14",
        "/...01234567............./...abcdefgh............./...ijklmnop............./...qrstuvwx............./...yzABCDEF............./...GHIJKLMN............./........................x14");

    [AvaloniaFact]
    public void Image_is_as_large_as_the_box_has_been_and_saves_as_a_24_bit_file() => Paints("""
        Say src.Image.Width & " " & src.Image.Height & " " & src.ScaleX(src.Image.Width, vbHimetric, vbPixels)
        src.Width = 60
        Say src.Image.Width & " " & src.Image.Height
        pic.PaintPicture src.Image, 0, 0
        Say Map(pic)
        src.Width = 150: src.Height = 120
        Say src.Image.Width & " " & src.Image.Height
        pic.Cls: pic.PaintPicture src.Image, 0, 0
        Say Map(pic)
        SavePicture src.Image, TempFile("s.bmp")
        Say FileLen(TempFile("s.bmp"))
        Set p = LoadPicture(TempFile("s.bmp"))
        Say p.Width & " " & p.Height & " " & p.Type
        pic.Cls: pic.PaintPicture p, 1, 1
        Say Map(pic)
        pic.Cls: pic.PaintPicture p, 0, 0, 5, 4, 2, 1, 5, 4
        Say Map(pic)
        Kill TempFile("s.bmp")
        """, "",
        "212 159 8.012599",
        "212 159",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "265 212",
        "/01234567??............../abcdefgh??............../ijklmnop??............../qrstuvwx??............../yzABCDEF??............../GHIJKLMN??............../??????????..............x2/........................x12",
        "310",
        "265 212 1",
        "/......................../.01234567??............./.abcdefgh??............./.ijklmnop??............./.qrstuvwx??............./.yzABCDEF??............./.GHIJKLMN??............./.??????????.............x2/........................x11",
        "/cdefg.................../klmno.................../stuvw.................../ABCDE.................../........................x16");

    [AvaloniaFact]
    public void A_drawing_goes_on_without_the_Picture_made_from_it() => Paints("""
        Dim q As StdPicture
        Set pic.Picture = src.Image
        Say pic.Picture Is src.Image
        src.PSet (0, 0), vbBlack
        Say Map(pic)
        pic.Refresh
        Say Map(pic)
        pic.Cls
        Say Map(pic)
        src.Cls
        Say Map(pic) & " " & (pic.Picture Is src.Image)
        Draw
        pic.Picture = src.Image
        Say Map(pic) & " " & (pic.Picture Is src.Image)
        src.PSet (0, 0), vbBlack
        Say Map(pic)
        pic.Cls
        Say Map(pic)
        """, "",
        "False",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14 False",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14 False",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14");

    [AvaloniaFact]
    public void What_starts_another_Image() => Paints("""
        Dim q As StdPicture, n As String
        SavePicture src.Image, TempFile("s.bmp")
        Set q = src.Image: src.Refresh: Say "refresh " & (q Is src.Image)
        Set q = src.Image: src.CurrentX = 3: Say "current " & (q Is src.Image)
        Set q = src.Image: src.Cls: Say "cls " & (q Is src.Image): Draw
        Set q = src.Image: src.BackColor = vbYellow: Say "back " & (q Is src.Image)
        pic.PaintPicture q, 0, 0: Say Map(pic): pic.Cls: Draw
        Set q = src.Image: src.BackColor = vbYellow: Say "back again " & (q Is src.Image): Draw
        Set q = src.Image: src.Width = 60: Say "smaller " & (q Is src.Image)
        Set q = src.Image: src.Width = 120: Say "back to size " & (q Is src.Image)
        Set q = src.Image: src.ScaleMode = 1: src.ScaleMode = 3: Say "scale " & (q Is src.Image)
        Set q = src.Image: Set src.Picture = LoadPicture(TempFile("s.bmp")): Say "picture " & (q Is src.Image)
        pic.PaintPicture q, 0, 0: Say Map(pic): pic.Cls
        Set q = src.Image: Set src.Picture = Nothing: Say "nothing " & (q Is src.Image)
        Draw
        Set q = src.Image: src.AutoRedraw = False: Say "auto off " & (q Is src.Image)
        Set q = src.Image: src.AutoRedraw = True: Say "auto on " & (q Is src.Image)
        pic.PaintPicture src.Image, 0, 0: Say Map(pic): pic.Cls
        Set q = src.Image: src.Visible = False: Say "hidden " & (q Is src.Image)
        pic.PaintPicture src.Image, 0, 0: Say Map(pic)
        Kill TempFile("s.bmp")
        """, "",
        "refresh True",
        "current True",
        "cls False",
        "back False",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "back again False",
        "smaller True",
        "back to size True",
        "scale True",
        "picture False",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "nothing False",
        "auto off True",
        "auto on True",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "hidden True",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14");

    [AvaloniaFact]
    public void Without_AutoRedraw_Image_has_the_background_and_the_Picture() => Paints("""
        SavePicture src.Image, TempFile("s.bmp")
        Me.AutoRedraw = False
        src.AutoRedraw = False
        Say src.Image.Width & " " & src.Image.Height & " " & src.Image.Type & " " & (src.Image Is src.Image)
        src.Width = 150
        Say src.Image.Width
        src.Cls
        pic.PaintPicture src.Image, 0, 0: Say Map(pic): pic.Cls
        src.BackColor = vbBlack
        pic.PaintPicture src.Image, 0, 0: Say Map(pic): pic.Cls
        Set src.Picture = LoadPicture(TempFile("s.bmp"))
        Say src.Image.Width
        pic.PaintPicture src.Image, 0, 0: Say Map(pic): pic.Cls

        """, "",
        "212 159 1 True",
        "265",
        "/01234567??............../abcdefgh??............../ijklmnop??............../qrstuvwx??............../yzABCDEF??............../GHIJKLMN??............../........................x14",
        "/##########..............x6/........................x14",
        "265",
        "/01234567##............../abcdefgh##............../ijklmnop##............../qrstuvwx##............../yzABCDEF##............../GHIJKLMN##............../........................x14");

    [AvaloniaFact]
    public void What_is_drawn_without_AutoRedraw_is_not_in_the_Image() => Paints("""
        src.AutoRedraw = False
        pic.AutoRedraw = True
        pic.Cls: pic.PaintPicture src.Image, 0, 0
        Say Map(pic)
        src.Line (0, 0)-(7, 5), vbBlack, BF
        pic.Cls: pic.PaintPicture src.Image, 0, 0
        Say Map(pic)
        """, "",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14");

    [AvaloniaFact]
    public void A_GIFs_see_through_colour_is_painted_and_a_control_shows_through_it() => Paints("""
        Dim h As String, b() As Byte, i As Integer, f As Integer
        h = "47494638396106000400810000ff000000ff000000ff00000021f90401000001002c000000000600040000020e44a81023428518112ac48850215600" & _
        "3b"
        ReDim b(0 To Len(h) \ 2 - 1)
        For i = 0 To UBound(b): b(i) = CByte("&H" & Mid$(h, i * 2 + 1, 2)): Next
        f = FreeFile
        Open TempFile("t.gif") For Binary As #f
        Put #f, , b
        Close #f
        pic.Line (0, 0)-(30, 20), vbYellow, BF
        Set p = LoadPicture(TempFile("t.gif"))
        Say p.Type & " " & p.Width & " " & p.Height
        pic.PaintPicture p, 1, 1
        Say Colours(pic)
        pic.Line (0, 0)-(30, 20), vbYellow, BF
        pic.PaintPicture p, 1, 0, 12, 4
        Say Colours(pic)
        pic.Line (0, 0)-(30, 20), vbYellow, BF
        pic.PaintPicture p, 1, 0, , , , , , , vbSrcCopy
        Say Colours(pic)
        pic.Line (0, 0)-(30, 20), vbYellow, BF
        pic.PaintPicture p, 1, 0, , , , , , , vbSrcAnd
        Say Colours(pic)
        pic.Line (0, 0)-(30, 20), vbYellow, BF
        pic.PaintPicture p, 1, 0, , , , , , , vbSrcInvert
        Say Colours(pic)
        pic.Line (0, 0)-(30, 20), vbYellow, BF
        pic.PaintPicture p, 7, 0, -6, 4
        Say Colours(pic)
        pic.Cls: pic.BackColor = vbYellow
        Set pic.Picture = p
        Say Colours(pic)
        src.PaintPicture pic.Image, 0, 0
        Say Colours(src, 8, 6)
        """, """
            Private Function Colours(t As Object, Optional ByVal w As Integer = 14, Optional ByVal h As Integer = 6) As String
            Dim y As Integer, x As Integer
            For y = 0 To h - 1
            Colours = Colours & "/"
            For x = 0 To w - 1
            Select Case t.Point(x, y)
            Case vbWhite: Colours = Colours & "."
            Case vbBlack: Colours = Colours & "#"
            Case vbRed: Colours = Colours & "R"
            Case vbGreen: Colours = Colours & "G"
            Case vbBlue: Colours = Colours & "B"
            Case vbYellow: Colours = Colours & "Y"
            Case Else: Colours = Colours & "?"
            End Select
            Next
            Next
            End Function
            """,
        "1 159 106",
        "/YYYYYYYYYYYYYY/YRGBGR#YYYYYYY/YRGBGR#YYYYYYY/YRGBGR#YYYYYYY/YRGBGR#YYYYYYY/YYYYYYYYYYYYYY",
        "/YRRGGBBGGRR##Y/YRRGGBBGGRR##Y/YRRGGBBGGRR##Y/YRRGGBBGGRR##Y/YYYYYYYYYYYYYY/YYYYYYYYYYYYYY",
        "/YRGBGR#YYYYYYY/YRGBGR#YYYYYYY/YRGBGR#YYYYYYY/YRGBGR#YYYYYYY/YYYYYYYYYYYYYY/YYYYYYYYYYYYYY",
        "/YRG#GR#YYYYYYY/YRG#GR#YYYYYYY/YRG#GR#YYYYYYY/YRG#GR#YYYYYYY/YYYYYYYYYYYYYY/YYYYYYYYYYYYYY",
        "/YGR.RGYYYYYYYY/YGR.RGYYYYYYYY/YGR.RGYYYYYYYY/YGR.RGYYYYYYYY/YYYYYYYYYYYYYY/YYYYYYYYYYYYYY",
        "/YY#RGBGRYYYYYY/YY#RGBGRYYYYYY/YY#RGBGRYYYYYY/YY#RGBGRYYYYYY/YYYYYYYYYYYYYY/YYYYYYYYYYYYYY",
        "/RYBYR#YYYYYYYY/RYBYR#YYYYYYYY/RYBYR#YYYYYYYY/RYBYR#YYYYYYYY/YYYYYYYYYYYYYY/YYYYYYYYYYYYYY",
        "/RYBYR#YY/RYBYR#YY/RYBYR#YY/RYBYR#YY/YYYYYYYY/YYYYYYYY");

    [AvaloniaFact]
    public void A_Picture_wipes_the_drawing_and_leaves_CurrentX() => Paints("""
        SavePicture src.Image, TempFile("s.bmp")
        Set p = LoadPicture(TempFile("s.bmp"))
        pic.PSet (20, 10), vbBlack: pic.PSet (1, 1), vbBlack
        pic.CurrentX = 3: pic.CurrentY = 4
        Set pic.Picture = p
        Say Map(pic) & " " & pic.CurrentX & " " & pic.CurrentY
        pic.PSet (20, 10), vbBlack: pic.PSet (1, 1), vbBlack
        Set pic.Picture = p
        Say Map(pic)
        pic.PSet (20, 10), vbBlack: pic.PSet (1, 1), vbBlack
        Set pic.Picture = pic.Picture
        Say Map(pic)
        pic.PSet (20, 10), vbBlack: pic.PSet (1, 1), vbBlack
        Set pic.Picture = Nothing
        Say Map(pic)
        pic.PSet (20, 10), vbBlack
        Set pic.Picture = LoadPicture()
        Say Map(pic)
        pic.PSet (20, 10), vbBlack: pic.PSet (1, 1), vbBlack
        pic.Picture = p
        Say Map(pic)

        """, "",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14 3 4",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/........................x20",
        "/........................x20",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14");

    [AvaloniaFact]
    public void Reached_every_way_and_refused_as_in_VB6() => Paints("""
        Dim o As Object, r As Variant
        Set o = pic: Set p = src.Image
        On Error Resume Next
        r = 7: r = o.PaintPicture(p, 0, 0): Say TypeName(r) & " " & Err.Number & " " & Err.Description & " " & Map(pic): Err.Clear
        r = CallByName(pic, "PaintPicture", VbMethod, p, 10, 0): Say TypeName(r) & " " & Err.Number & " " & Map(pic): Err.Clear
        r = 7: r = CallByName(pic, "Image", VbGet).Width: Say r & " " & Err.Number: Err.Clear
        pic.Cls
        Call pic.PaintPicture(p, 0, 0): Say Map(pic): pic.Cls
        With pic
        .PaintPicture src.Image, 1, 0
        Say Map(pic) & " " & .Image.Width
        End With
        pic.Cls: Me.pic.PaintPicture Me.src.Image, 2, 0: Say Map(pic)
        pic.Cls: Me.Controls("pic").PaintPicture Me.Controls("src").Image, 3, 0: Say Map(pic)
        o.PaintPicture 0, 0, 0: Say Err.Number & " " & Err.Description: Err.Clear
        o.PaintPicture Empty, 0, 0: Say Err.Number & " " & Err.Description: Err.Clear
        o.PaintPicture Null, 0, 0: Say Err.Number & " " & Err.Description: Err.Clear
        o.PaintPicture Me, 0, 0: Say Err.Number & " " & Err.Description: Err.Clear
        o.PaintPicture p: Say Err.Number & " " & Err.Description: Err.Clear
        o.PaintPicture p, 0: Say Err.Number & " " & Err.Description: Err.Clear
        o.PaintPicture p, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8: Say Err.Number & " " & Err.Description: Err.Clear
        o.PaintPicture p, 0, 0, , , , , 0, 0: Say Err.Number: Err.Clear
        o.PaintPicture p, , 0: Say Err.Number: Err.Clear
        pic.Cls: o.PaintPicture p, True, "3": Say Err.Number & " " & Map(pic): Err.Clear
        Me.ScaleMode = 3
        Me.PaintPicture src.Image, 0, 0: Say Err.Number & " " & Me.CurrentX
        """, "",
        "Integer 438 Object doesn't support this property or method /........................x20",
        "Empty 0 /..........01234567....../..........abcdefgh....../..........ijklmnop....../..........qrstuvwx....../..........yzABCDEF....../..........GHIJKLMN....../........................x14",
        "635 0",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "/.01234567.............../.abcdefgh.............../.ijklmnop.............../.qrstuvwx.............../.yzABCDEF.............../.GHIJKLMN.............../........................x14 635",
        "/..01234567............../..abcdefgh............../..ijklmnop............../..qrstuvwx............../..yzABCDEF............../..GHIJKLMN............../........................x14",
        "/...01234567............./...abcdefgh............./...ijklmnop............./...qrstuvwx............./...yzABCDEF............./...GHIJKLMN............./........................x14",
        "13 Type mismatch",
        "13 Type mismatch",
        "13 Type mismatch",
        "481 Invalid picture",
        "450 Wrong number of arguments or invalid property assignment",
        "450 Wrong number of arguments or invalid property assignment",
        "450 Wrong number of arguments or invalid property assignment",
        "5",
        "0",
        "0 /........................x3/1234567................./bcdefgh................./jklmnop................./rstuvwx................./zABCDEF................./HIJKLMN................./........................x11",
        "0 0");

    // Brush, source and target each have their own colour. Only the operation's third byte counts, so 13 is black.
    [AvaloniaFact]
    public void Each_operation() => Paints("""
        On Error Resume Next
        Dim v, o
        src.PSet (0, 0), &H336699
        For Each v In Array(vbSrcCopy, vbSrcPaint, vbSrcAnd, vbSrcInvert, vbSrcErase, vbNotSrcCopy, vbNotSrcErase, vbMergeCopy, vbMergePaint, vbPatCopy, vbPatPaint, vbPatInvert, vbDstInvert, &H42&, &HFF0062&, 0, 1, 13, &HAA0029&, &H990066&, -1)
        Err.Clear
        pic.Cls
        pic.Line (0, 0)-(23, 19), &H0F55C3, BF
        pic.FillColor = &HFF8001: pic.FillStyle = 0
        pic.PaintPicture src.Image, 0, 0, , , , , , , v
        Say Hex$(v) & " = " & Hex$(pic.Point(0, 0)) & " " & Hex$(pic.Point(3, 2)) & " " & Hex$(pic.Point(9, 9)) & " " & Err.Number
        Next
        """, "",
        "CC0020 = 336699 4D5A64 F55C3 0",
        "EE0086 = 3F77DB 4F5FE7 F55C3 0",
        "8800C6 = 34481 D5040 F55C3 0",
        "660046 = 3C335A 420FA7 F55C3 0",
        "440328 = 302218 400A24 F55C3 0",
        "330008 = CC9966 B2A59B F55C3 0",
        "1100A6 = C08824 B0A018 F55C3 0",
        "C000CA = 330001 4D0000 F55C3 0",
        "BB0226 = CFDDE7 BFF5DB F55C3 0",
        "F00021 = FF8001 FF8001 F55C3 0",
        "FB0A09 = FFDDE7 FFF5DB F55C3 0",
        "5A0049 = F0D5C2 F0D5C2 F55C3 0",
        "550009 = F0AA3C F0AA3C F55C3 0",
        "42 = 0 0 F55C3 0",
        "FF0062 = FFFFFF FFFFFF F55C3 0",
        "0 = 0 0 F55C3 0",
        "1 = 0 0 F55C3 0",
        "D = 0 0 F55C3 0",
        "AA0029 = F55C3 F55C3 F55C3 0",
        "990066 = C3CCA5 BDF058 F55C3 0",
        "FFFF = FFFFFF FFFFFF F55C3 0");

    [AvaloniaFact]
    public void Without_a_brush_an_operation_that_needs_one_does_nothing() => Paints("""
        On Error Resume Next
        Dim v, o
        src.PSet (0, 0), &H336699
        For Each v In Array(vbSrcPaint, vbSrcAnd, vbSrcInvert, vbSrcErase, vbNotSrcCopy, vbNotSrcErase, vbMergeCopy, vbMergePaint, vbPatCopy, vbPatPaint, vbPatInvert, vbDstInvert, &H42&, &HFF0062&, 0, 1, 13, &HAA0029&, &H990066&, -1)
        Err.Clear
        pic.Cls
        pic.Line (0, 0)-(23, 19), &HF0AA3C, BF
        pic.FillColor = &HFF8001: pic.FillStyle = 1
        pic.PaintPicture src.Image, 0, 0, , , , , , , v
        Say Hex$(v) & " = " & Hex$(pic.Point(0, 0)) & " " & Hex$(pic.Point(3, 2)) & " " & Hex$(pic.Point(9, 9)) & " " & Err.Number
        Next
        """, "",
        "EE0086 = F3EEBD FDFA7C F0AA3C 0",
        "8800C6 = 302218 400A24 F0AA3C 0",
        "660046 = C3CCA5 BDF058 F0AA3C 0",
        "440328 = 34481 D5040 F0AA3C 0",
        "330008 = CC9966 B2A59B F0AA3C 0",
        "1100A6 = C1142 20583 F0AA3C 0",
        "C000CA = F0AA3C F0AA3C F0AA3C 0",
        "BB0226 = FCBB7E F2AFBF F0AA3C 0",
        "F00021 = F0AA3C F0AA3C F0AA3C 0",
        "FB0A09 = F0AA3C F0AA3C F0AA3C 0",
        "5A0049 = F0AA3C F0AA3C F0AA3C 0",
        "550009 = F55C3 F55C3 F0AA3C 0",
        "42 = 0 0 F0AA3C 0",
        "FF0062 = FFFFFF FFFFFF F0AA3C 0",
        "0 = 0 0 F0AA3C 0",
        "1 = 0 0 F0AA3C 0",
        "D = 0 0 F0AA3C 0",
        "AA0029 = F0AA3C F0AA3C F0AA3C 0",
        "990066 = 3C335A 420FA7 F0AA3C 0",
        "FFFF = FFFFFF FFFFFF F0AA3C 0");

    [AvaloniaFact]
    public void A_mask_and_a_picture_make_a_sprite() => Paints("""
        Dim x As Long
        pic.Line (0, 0)-(23, 19), &HC08040, BF
        src.Line (0, 0)-(7, 5), vbWhite, BF
        src.Line (2, 1)-(5, 4), vbBlack, BF
        pic.PaintPicture src.Image, 1, 1, , , , , , , vbSrcAnd
        Say Hex$(pic.Point(1, 1)) & " " & Hex$(pic.Point(3, 2)) & " " & Hex$(pic.Point(0, 0))
        src.Line (0, 0)-(7, 5), vbBlack, BF
        src.Line (2, 1)-(5, 4), vbRed, BF
        pic.PaintPicture src.Image, 1, 1, , , , , , , vbSrcPaint
        Say Hex$(pic.Point(1, 1)) & " " & Hex$(pic.Point(3, 2)) & " " & Hex$(pic.Point(0, 0))
        """, "",
        "C08040 0 C08040",
        "C08040 FF C08040");

    // Its names are VB6's, from its type library (#7584).
    [AvaloniaFact]
    public void By_name() => Paints("""
        Dim s As String
        pic.PaintPicture Opcode:=vbSrcCopy, Height2:=3, Width2:=4, Y2:=1, X2:=2, Height1:=3, Width1:=4, Y1:=1, X1:=5, Picture:=src.Image: Say Map(pic)
        pic.Cls: pic.PaintPicture src.Image, 5, 1, 4, 3, 2, 1, 4, 3, vbSrcCopy: Say Map(pic)
        pic.Cls: pic.PaintPicture src.Image, 1, 0, Height1:=12: s = Map(pic)
        pic.Cls: pic.PaintPicture src.Image, 1, 0, , 12: Say (s = Map(pic)) & " " & (InStr(s, "GHIJKLMN") > 0)
        """, "",
        "/......................../.....cdef.............../.....klmn.............../.....stuv.............../........................x16",
        "/......................../.....cdef.............../.....klmn.............../.....stuv.............../........................x16",
        "True True");

    [AvaloniaFact]
    public void Refused_arguments() => Paints("""
        On Error Resume Next
        pic.Cls: Err.Clear
        pic.PaintPicture src.Picture, 0, 0
        Say IIf(Err.Number, "error " & Err.Number, Map(pic))
        pic.Cls: Err.Clear
        pic.PaintPicture Nothing, 0, 0
        Say IIf(Err.Number, "error " & Err.Number, Map(pic))
        pic.Cls: Err.Clear
        pic.PaintPicture src.Image, 0, 0, Null
        Say IIf(Err.Number, "error " & Err.Number, Map(pic))
        pic.Cls: Err.Clear
        pic.PaintPicture src.Image, "2", "3"
        Say IIf(Err.Number, "error " & Err.Number, Map(pic))
        pic.Cls: Err.Clear
        pic.PaintPicture src.Image, 0, 0, "x"
        Say IIf(Err.Number, "error " & Err.Number, Map(pic))
        pic.Cls: Err.Clear
        pic.PaintPicture src.Image, 0, 0, 8, 6, 0, 0, 8, 6, vbSrcCopy
        Say IIf(Err.Number, "error " & Err.Number, Map(pic))
        pic.Cls: Err.Clear
        pic.PaintPicture src.Image, 1E+10, 0
        Say IIf(Err.Number, "error " & Err.Number, Map(pic))
        pic.Cls: Err.Clear
        pic.PaintPicture src.Image, 40000, 0
        Say IIf(Err.Number, "error " & Err.Number, Map(pic))
        pic.Cls: Err.Clear
        pic.PaintPicture src.Image, 0, 0, 40000, 6
        Say IIf(Err.Number, "error " & Err.Number, Map(pic))
        pic.Cls: Err.Clear
        pic.PaintPicture src.Image, 0, 0, , , , , , , 1E+12
        Say IIf(Err.Number, "error " & Err.Number, Map(pic))
        pic.Cls: Err.Clear
        pic.PaintPicture src.Image, 0, 0, Empty, Empty
        Say IIf(Err.Number, "error " & Err.Number, Map(pic))
        pic.Cls: Err.Clear
        pic.PaintPicture src.Image, 0, 0, , , , , , , Null
        Say IIf(Err.Number, "error " & Err.Number, Map(pic))
        """, "",
        "error 481",
        "error 91",
        "error 13",
        "/........................x3/..01234567............../..abcdefgh............../..ijklmnop............../..qrstuvwx............../..yzABCDEF............../..GHIJKLMN............../........................x11",
        "error 13",
        "/01234567................/abcdefgh................/ijklmnop................/qrstuvwx................/yzABCDEF................/GHIJKLMN................/........................x14",
        "error 6",
        "/........................x20",
        "/000000000000000000000000/aaaaaaaaaaaaaaaaaaaaaaaa/iiiiiiiiiiiiiiiiiiiiiiii/qqqqqqqqqqqqqqqqqqqqqqqq/yyyyyyyyyyyyyyyyyyyyyyyy/GGGGGGGGGGGGGGGGGGGGGGGG/........................x14",
        "error 6",
        "error 5",
        "error 13");

    // A colour that VB6 refuses is error 380 and changes nothing, on a form as on a control: the OLE_COLOR table in
    // docs/vb6-fidelity-oracle/assigning-to-a-control-property.md.
    [AvaloniaTheory]
    [InlineData("Me", "&H80000019")]
    [InlineData("Me", "-1")]
    [InlineData("Picture1", "&H80000019")]
    [InlineData("Picture1", "-1")]
    public void A_refused_BackColor_is_an_error_and_leaves_the_drawing(string target, string colour) => Check($"""
        Dim p As StdPicture
        {target}.AutoRedraw = True
        {target}.Line (0, 0)-(500, 500), vbRed, BF
        Set p = {target}.Image
        On Error Resume Next
        {target}.BackColor = {colour}
        Debug.Print CStr(Err.Number)
        On Error GoTo 0
        Debug.Print CStr({target}.Point(100, 100)) & " " & CStr({target}.BackColor) & " " & CStr(p Is {target}.Image)
        {target}.Refresh
        Debug.Print CStr({target}.Point(100, 100))
        """, "380", "255 -2147483633 True", "255");

    // 600 by 400 pixels are 960,000 bytes, twice over for what shows and what's kept. The run has the closed windows until it ends.
    [AvaloniaTheory]
    [InlineData("Form2.Width = 9000: Form2.Height = 6000: Form2.AutoRedraw = True: Form2.Show: Form2.PSet (100, 100), vbRed", "Unload Form2")]
    [InlineData("Set b = Controls.Add(\"VB.PictureBox\", \"b\"): b.Move 0, 0, 9000, 6000: b.AutoRedraw = True: b.PSet (100, 100), vbRed", "Set b = Nothing: Controls.Remove \"b\"")]
    public void What_a_form_or_a_box_was_drawn_with_goes_with_it(string make, string takeAway)
    {
        var after = new List<long>();
        void Measure(string _) => after.Add(GC.GetTotalMemory(forceFullCollection: true));
        VBDebugConsole.Output += Measure;
        try
        {
            var run = RunLoad(Form, $"""
                Dim i As Long, b As PictureBox
                For i = 1 To 11
                    {make}
                    DoEvents
                    {takeAway}
                    DoEvents
                    Debug.Print CStr(i)
                Next
                """, _ =>
            {
                for (var i = 0; i < 200 && after.Count < 11; i++) Dispatcher.UIThread.RunJobs();
            }, secondForm: Form.Replace("Form1", "Form2"));
            run.Errors.Should().BeEmpty();
        }
        finally { VBDebugConsole.Output -= Measure; }
        after.Should().HaveCount(11);
        (after[10] - after[0]).Should().BeLessThan(8_000_000, "ten of them had 19 million bytes");
    }

    [AvaloniaFact]
    public void An_Image_outlives_the_form_and_the_box_it_came_from()
    {
        var run = RunLoad(Form, """
            Dim fromForm As StdPicture, fromBox As StdPicture, b As PictureBox
            Form2.AutoRedraw = True
            Form2.Line (0, 0)-(600, 600), vbRed, BF
            Set fromForm = Form2.Image
            Unload Form2
            Set b = Controls.Add("VB.PictureBox", "b")
            b.AutoRedraw = True
            b.Line (0, 0)-(600, 600), vbBlue, BF
            Set fromBox = b.Image
            Controls.Remove "b"
            Picture1.AutoRedraw = True
            Picture1.PaintPicture fromForm, 0, 0
            Debug.Print CStr(Picture1.Point(300, 300))
            Picture1.PaintPicture fromBox, 0, 0
            Debug.Print CStr(Picture1.Point(300, 300))
            """, secondForm: Form.Replace("Form1", "Form2"));
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("255", "16711680");
    }

    [AvaloniaFact]
    public void A_hDC_of_a_form_that_has_unloaded_isnt_drawn_into()
    {
        var given = new List<int>();
        void Take(string printed) => given.Add(int.Parse(printed));
        VBDebugConsole.Output += Take;
        try
        {
            var run = RunLoad(Form, """
                Dim i As Long
                For i = 1 To 5
                    Form2.Show
                    Form2.PSet (100, 100), vbRed
                    Debug.Print CStr(Form2.hDC)
                    DoEvents
                    Unload Form2
                    DoEvents
                Next
                Form2.Show
                Unload Form2
                Form2.Show
                Form2.PSet (100, 100), vbRed
                Debug.Print CStr(Form2.hDC)
                """, window =>
            {
                for (var i = 0; i < 200 && given.Count < 6; i++) Dispatcher.UIThread.RunJobs();
                Dispatcher.UIThread.RunJobs();
                var handles = DrawingHandles.For(window.GetLogicalDescendants().OfType<Canvas>().First());
                given.Should().HaveCount(6).And.OnlyHaveUniqueItems();
                // The last one was unloaded and shown again by the same procedure, and is there.
                given.Where(handle => handles.Find(handle) is not null).Should().Equal([given[5]], "the other forms are gone");
                ((VBFormRuntime)window).ExecuteSub("Leave");
            }, "Private Sub Leave()\r\nUnload Form2\r\nEnd Sub\r\n", secondForm: Form.Replace("Form1", "Form2"));
            run.Errors.Should().BeEmpty();
        }
        finally { VBDebugConsole.Output -= Take; }
    }
}
