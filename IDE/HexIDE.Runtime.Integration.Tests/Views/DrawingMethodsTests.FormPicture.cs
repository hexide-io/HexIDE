using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using HexIDE.Runtime.AvaloniaInterop;

namespace HexIDE.Runtime.Integration.Tests.Views;

// A form's own Picture (#8883), beside what VB6 SP6 did with the same statements: docs/vb6-fidelity-oracle/paintpicture-and-image.md.
public partial class DrawingMethodsTests
{
    private const string PictureForm = """
        VERSION 5.00
        Begin VB.Form Form1
           AutoRedraw = -1
           BackColor = &H00FFFFFF&
           Caption = "Form1"
           ClientHeight = 900
           ClientWidth = 3000
           ScaleMode = 3
        End
        Attribute VB_Name = "Form1"

        """;

    private static byte[] Bitmap24(int width, int height, Func<int, int, (int Red, int Green, int Blue)> colour)
    {
        var stride = (width * 3 + 3) / 4 * 4;
        var file = new byte[54 + stride * height];
        void Put(int at, int value) => BitConverter.GetBytes(value).CopyTo(file, at);
        (file[0], file[1]) = ((byte)'B', (byte)'M');
        Put(2, file.Length); Put(10, 54); Put(14, 40); Put(18, width); Put(22, height);
        (file[26], file[28]) = (1, 24);
        Put(34, stride * height); Put(38, 3780); Put(42, 3780);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var (red, green, blue) = colour(x, y);
            var at = 54 + (height - 1 - y) * stride + x * 3;
            (file[at], file[at + 1], file[at + 2]) = ((byte)blue, (byte)green, (byte)red);
        }
        return file;
    }

    // 10 by 8 pixels: RGB(255, x * 20, y * 30). TEN in a program stands for its file.
    private static Run WithTen(string load, string form = PictureForm, Action<Window>? inspect = null, Dictionary<int, byte[]>? companion = null,
        string procedures = "")
    {
        var folder = Directory.CreateTempSubdirectory("hexide-formpicture-");
        try
        {
            var ten = Path.Join(folder.FullName, "ten.bmp");
            File.WriteAllBytes(ten, Bitmap24(10, 8, (x, y) => (255, x * 20, y * 30)));
            return RunLoad(form, load.Replace("TEN", $"LoadPicture(\"{ten}\")"), inspect, procedures, companion);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void A_forms_saved_Picture_lies_under_what_is_drawn()
    {
        var picture = Bitmap24(16, 12, (x, y) => (x * 15, y * 20, x * y % 7 * 36));
        byte[] record = [.. BitConverter.GetBytes(picture.Length + 8), 0x6C, 0x74, 0, 0, .. BitConverter.GetBytes(picture.Length), .. picture];
        var shown = 0u;
        var run = WithTen("""
            Debug.Print Me.Picture.Type; CLng(Me.Picture.Width); CLng(Me.Picture.Height); Picture Is Nothing; TypeName(Picture)
            Debug.Print Point(3, 4); Point(15, 11) = vbWhite; Point(16, 4) = vbWhite; Point(3, 12) = vbWhite
            Me.Line (0, 0)-(5, 5), vbRed, BF
            Debug.Print Point(3, 4) = vbRed; Point(8, 4)
            Me.Cls
            Debug.Print Point(3, 4)
            Me.BackColor = vbYellow
            Debug.Print Point(3, 4); Point(16, 4) = vbYellow
            """, PictureForm.ReplaceLineEndings("\n").Replace("   ScaleMode = 3\n", "   Picture = \"Form1.frx\":0000\n   ScaleMode = 3\n"), window =>
        {
            var brush = window.GetLogicalDescendants().OfType<Canvas>().Select(canvas => canvas.Background).OfType<ImageBrush>().First();
            using var buffer = ((WriteableBitmap)brush.Source!).Lock();
            shown = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(buffer.Address, 4 * buffer.RowBytes + 3 * 4);
        }, new() { [0] = record });

        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(" 1  423  318 FalsePicture", " 11817005 FalseTrueTrue", "True 9457784 ", " 11817005 ", " 11817005 True");
        shown.Should().Be(0xFF2D50B4u, "the window shows it, with nothing drawn over it");
    }

    [AvaloniaFact]
    public void Assigning_it_wipes_the_drawing_and_leaves_the_place()
    {
        var run = WithTen("""
            Dim p As StdPicture
            Set p = TEN
            Me.PSet (30, 30), vbRed
            CurrentX = 4: CurrentY = 5
            Set Me.Picture = p
            Debug.Print Me.Picture Is p; Me.Picture.Type; Point(3, 2) = RGB(255, 60, 60); Point(30, 30) = vbWhite; CurrentX; CurrentY
            Me.Print "Hey"
            Me.Picture = TEN
            Debug.Print Point(3, 2) = RGB(255, 60, 60); Point(8, 7) = RGB(255, 160, 210); Point(10, 7) = vbWhite; AutoRedraw
            Set Picture = LoadPicture()
            Debug.Print Me.Picture.Type; Point(3, 2) = vbWhite
            Picture = TEN
            Debug.Print Me.Picture.Type; Point(3, 2) = vbWhite
            Set Me.Picture = Nothing
            Debug.Print Me.Picture Is Nothing; Me.Picture.Type; Point(3, 2) = vbWhite
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal("True 1 TrueTrue 4  5 ", "TrueTrueTrueTrue", " 0 True", " 1 False", "False 0 True");
    }

    // On a display at 150 % what's shown is sharper than what a program reads, from the first text to the next Cls.
    [AvaloniaTheory]
    [InlineData("", 1, 0xFFFF3C5Au)]
    [InlineData("Me.Print 12345", 1.5, 0xFFFF3C5Au)]
    [InlineData("Me.Print 12345: Me.Cls", 1, 0xFFFF3C5Au)]
    [InlineData("Me.PSet (3, 3), vbBlue", 1, 0xFF0000FFu)]
    public void The_window_shows_it_at_its_size_on_a_sharper_display(string statement, double scale, uint expected)
    {
        var shown = 0u;
        var width = 0;
        var run = WithTen("Set Me.Picture = TEN: CurrentX = 60", inspect: window =>
        {
            window.SetRenderScaling(1.5);
            window.UpdateLayout();
            ((VBFormRuntime)window).ExecuteSub("Probe");
            Settle();
            var brush = window.GetLogicalDescendants().OfType<Canvas>().Select(canvas => canvas.Background).OfType<ImageBrush>().First();
            var bitmap = (WriteableBitmap)brush.Source!;
            width = bitmap.PixelSize.Width;
            using var buffer = bitmap.Lock();
            var at = (int)(3.5 * scale);
            shown = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(buffer.Address, at * buffer.RowBytes + at * 4);
        }, procedures: "Public Sub Probe()\r\n" + statement + "\r\nEnd Sub\r\n");
        run.Errors.Should().BeEmpty();
        shown.Should().Be(expected);
        width.Should().Be((int)Math.Ceiling(200 * scale - 0.5));
    }

    [AvaloniaFact]
    public void Its_own_Image_keeps_the_drawing()
    {
        var run = WithTen("""
            Me.Line (20, 20)-(40, 40), vbBlue, BF
            Set Me.Picture = Me.Image
            Me.Cls
            Debug.Print Me.Picture.Type; Point(30, 30) = vbBlue; Point(50, 30) = vbWhite
            Me.PaintPicture Me.Picture, 50, 10
            Debug.Print Point(80, 40) = vbBlue
            Set Me.Picture = TEN
            Debug.Print Point(30, 30) = vbWhite; Point(80, 40) = vbWhite; Point(3, 2) = RGB(255, 60, 60)
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(" 1 TrueTrue", "True", "TrueTrueTrue");
    }

    [AvaloniaFact]
    public void Late_bound_it_takes_a_picture_and_nothing_else()
    {
        var run = WithTen("""
            Dim o As Object, k As StdPicture
            Set o = Me
            Set o.Picture = TEN: Debug.Print o.Picture.Type
            o.Picture = LoadPicture(): Debug.Print o.Picture.Type
            Set k = TEN
            Set Form1.Picture = k: Debug.Print o.Picture Is k; Form1.Picture Is k
            On Error Resume Next
            o.Picture = 5: Debug.Print Err.Number;: Err.Clear
            Set o.Picture = Me.Font: Debug.Print Err.Number;: Err.Clear
            o.Picture = "x": Debug.Print Err.Number;: Err.Clear
            o.Picture = 0: Debug.Print Err.Number;: Err.Clear
            o.Picture = Empty: Debug.Print Err.Number;: Err.Clear
            Set o.Picture = Me: Debug.Print Err.Number: Err.Clear
            Debug.Print o.Picture Is k; CallByName(o, "Picture", VbGet).Type
            CallByName o, "Picture", VbSet, LoadPicture()
            Debug.Print Me.Picture.Type
            """);
        run.Errors.Should().BeEmpty();
        run.Printed.Should().Equal(" 1 ", " 0 ", "TrueTrue", " 13  481  13  13  13  481 ", "True 1 ", " 0 ");
    }
}
