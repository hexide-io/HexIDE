using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Integration.Tests.Controls;

// A Shape's border and fill, and an Image's border (#8907). VB6 SP6's pixels are in the oracle's page on them.
public partial class CaptionAndFrameLookTests
{
    [AvaloniaFact]
    public void A_circle_a_rounded_square_and_a_small_one() => ShowShape(20, 20, "Shape = 3", look =>
    {
        look.Map(0, 0, 20, 10).Should().Equal(
            "        ####        ",
            "     ###    ###     ",
            "    #          #    ",
            "   #            #   ",
            "  #              #  ",
            " #                # ",
            " #                # ",
            " #                # ",
            "#                  #",
            "#                  #");
        var shape = look.Find<VBShape>();
        shape.ShapeType = ShapeTypes.RoundedSquare;
        look = look.Picture();
        look.Map(0, 0, 20, 3).Should().Equal("  ################  ", " #                # ", "#                  #");
        look.Map(0, 17, 20, 3).Should().Equal("#                  #", " #                # ", "  ################  ");
        (shape.Width, shape.Height) = (5, 5);
        look.Picture().Map(0, 0, 5, 5).Should().Equal("#####", "#   #", "#   #", "#   #", "#####");
    });

    [AvaloniaTheory]
    [InlineData(0, "                                                             ")]
    [InlineData(1, "#############################################################")]
    [InlineData(2, "#############      ##################      ##################")]
    [InlineData(3, "#   ###   ###   ###   ###   ###   ###   ###   ###   ###   ###")]
    [InlineData(4, "    #########      ###      #########      ###      #########")]
    [InlineData(5, "#   #########   ###   ###   #########   ###   ###   #########")]
    [InlineData(6, "#############################################################")]
    public void A_shapes_border(int style, string top) => ShowShape(61, 41, $"BorderStyle = {style}", look =>
    {
        look.Map(0, 0, 61, 1)[0].Should().Be(top);
        look.Map(1, 1, 59, 39).Should().OnlyContain(row => row.All(c => c == ' '));
        if (style == 2)
            string.Concat(look.Map(0, 0, 1, 41)).Should().Be("######      ##################      #####", "the dashes go on from the top along the left side");
    });

    // Half of a wide border is outside the shape, unless it's an inside one. It isn't dashed.
    [AvaloniaTheory]
    [InlineData("BorderWidth = 5", -3, "            ", " ###########", " ###########", " ###########", " ###########", " ###########", " #####      ")]
    [InlineData("BorderWidth = 5: BorderStyle = 3", -3, "            ", " ###########", " ###########", " ###########", " ###########", " ###########", " #####      ")]
    [InlineData("BorderWidth = 5: BorderStyle = 6", 0, "############", "############", "############", "############", "############", "#####       ")]
    [InlineData("BorderWidth = 5: Shape = 4", -3, "            ", "     #######", "   #########", "  ##########", "  ##########", " ###########", " #####      ")]
    [InlineData("BorderWidth = 5: Shape = 2: BorderStyle = 6", 0, "                ", "             ###", "           #####", "         #######",
        "       #########", "      ##########", "     #########  ")]
    public void A_wide_border(string properties, int from, params string[] rows) =>
        ShowShape(41, 31, properties, look => look.Map(from, from, rows[0].Length, rows.Length).Should().Equal(rows));

    // A fill has the edge's own pixels left out, and without an edge the shape is a pixel smaller.
    [AvaloniaTheory]
    [InlineData("FillStyle = 0: FillColor = &H00A0A0A0&", "#####", "#ssss", "sss#", "####")]
    [InlineData("BackStyle = 1: BackColor = &H00FFFFFF&", "#####", "#....", "...#", "####")]
    [InlineData("BackStyle = 1: BackColor = &H00FFFFFF&: FillStyle = 0: FillColor = &H00A0A0A0&", "#####", "#ssss", "sss#", "####")]
    [InlineData("BorderStyle = 0: FillStyle = 0: FillColor = &H00A0A0A0&", "sssss", "sssss", "sss ", "    ")]
    [InlineData("BorderStyle = 0: BackStyle = 1: BackColor = &H00FFFFFF&", ".....", ".....", "... ", "    ")]
    public void A_shapes_fill(string properties, string first, string second, string lastButOne, string last) => ShowShape(61, 41, properties, look =>
    {
        look.Map(0, 0, 5, 2).Should().Equal(first, second);
        look.Map(57, 39, 4, 2).Should().Equal(lastButOne, last);
    });

    // The gaps of a dash and of a pattern show the form, or an opaque BackColor.
    [AvaloniaFact]
    public void An_opaque_shape_fills_the_gaps() => ShowShape(61, 41, "BorderStyle = 2: BackStyle = 1: BackColor = &H00FFFFFF&: FillStyle = 6: FillColor = &H00A0A0A0&", look =>
    {
        look.Map(10, 0, 10, 1)[0].Should().Be("###......#");
        look.Map(1, 2, 12, 3).Should().Equal("...s.......s", "ssssssssssss", "...s.......s");
        look.Find<VBShape>().BackStyle = BackStyles.Transparent;
        look = look.Picture();
        look.Map(10, 0, 10, 1)[0].Should().Be("###      #");
        look.Map(1, 2, 12, 3).Should().Equal("   s       s", "ssssssssssss", "   s       s");
    });

    [AvaloniaTheory]
    [InlineData(2, "        ", "        ", "        ", "ssssssss", "        ", "        ", "        ", "        ")]
    [InlineData(3, "    s   ", "    s   ", "    s   ", "    s   ", "    s   ", "    s   ", "    s   ", "    s   ")]
    [InlineData(4, "s       ", " s      ", "  s     ", "   s    ", "    s   ", "     s  ", "      s ", "       s")]
    [InlineData(5, "       s", "      s ", "     s  ", "    s   ", "   s    ", "  s     ", " s      ", "s       ")]
    [InlineData(6, "    s   ", "    s   ", "    s   ", "ssssssss", "    s   ", "    s   ", "    s   ", "    s   ")]
    [InlineData(7, "s      s", " s    s ", "  s  s  ", "   ss   ", "   ss   ", "  s  s  ", " s    s ", "s      s")]
    public void A_pattern(int style, params string[] tile) => ShowShape(61, 41, $"FillStyle = {style}: FillColor = &H00A0A0A0&", look =>
    {
        look.Map(8, 8, 8, 8).Should().Equal(tile);
        look.Map(40, 24, 8, 8).Should().Equal(tile);
        // Its lines stay where they are on the form when the shape moves over them.
        var shape = look.Find<VBShape>();
        Canvas.SetLeft(shape, Canvas.GetLeft(shape) + 3);
        Canvas.SetTop(shape, Canvas.GetTop(shape) + 5);
        look = look.Picture();
        look.Map(16, 16, 8, 8).Should().Equal(tile);
        look.Map(3, 5, 5, 1)[0].Should().Be("#####");
    });

    // On a transparent UserControl the mouse goes by this: a filled shape is the control, the middle of a hollow one isn't, nor is the corner
    // beside a circle. A pattern's gaps weren't measured, and are the shape's, as they were.
    [AvaloniaTheory]
    [InlineData("", "0,0 30,0 60,40", "1,1 30,20 -1,5 61,5")]
    [InlineData("FillStyle = 0", "0,0 30,20 60,40", "-1,5 61,5")]
    [InlineData("FillStyle = 2", "0,0 30,20 31,21", "-1,5")]
    [InlineData("BackStyle = 1", "0,0 30,20", "61,5")]
    [InlineData("Shape = 3: FillStyle = 0", "30,20 30,0", "0,0 10,0 12,5 60,40")]
    [InlineData("Shape = 3", "30,0", "30,20 0,0")]
    [InlineData("BorderStyle = 0", "", "0,0 30,20")]
    [InlineData("BorderWidth = 5", "-2,5 0,0 2,2", "-3,5 3,3")]
    public void Where_the_mouse_meets_a_shape(string properties, string on, string beside) => ShowShape(61, 41, properties, look =>
    {
        var shape = look.Find<VBShape>();
        bool Hit(string at) => shape.HitTest(new(double.Parse(at.Split(',')[0]) + 0.5, double.Parse(at.Split(',')[1]) + 0.5));
        on.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(at => !Hit(at)).Should().BeEmpty();
        beside.Split(' ').Where(Hit).Should().BeEmpty();
    });

    // Only the part that shows is drawn, so that its size costs nothing.
    [AvaloniaTheory]
    [InlineData("BorderWidth = 8000: BorderColor = 0", 61, 41, "###")]
    [InlineData("FillStyle = 0", 20000, 15000, "###")]
    [InlineData("Shape = 2: FillStyle = 0", 2000000, 1500000, "   ")]
    public void A_very_large_shape_is_drawn_and_costs_nothing(string properties, int width, int height, string shown)
    {
        var before = GC.GetTotalAllocatedBytes();
        ShowShape(width, height, properties, look => look.Map(5, 5, 3, 1)[0].Should().Be(shown));
        (GC.GetTotalAllocatedBytes() - before).Should().BeLessThan(150_000_000);
    }

    // A program moves one in a Timer: that alone draws nothing again, and what's drawn anew lets go of the old pixels, which are Windows'.
    [AvaloniaTheory]
    [InlineData("FillStyle = 0", 1)]
    [InlineData("FillStyle = 4", 0)]
    public void A_shape_that_moves_is_not_drawn_again_unless_its_pattern_stays_behind(string properties, int same) => ShowShape(31, 21, properties, look =>
    {
        var shape = look.Find<VBShape>();
        var first = shape.Drawn;
        first.Should().NotBeNull();
        for (var i = 1; i <= 20; i++)
        {
            Canvas.SetLeft(shape, 8 + i);
            shape.IsVisible = i % 2 == 0;
            look.Picture();
        }
        ReferenceEquals(first, shape.Drawn).Should().Be(same == 1);
        var last = shape.Drawn!;
        shape.FillColor = VBColor.FromSystemColor(VbSystemColor.Highlight);
        look.Picture();
        shape.Drawn.Should().NotBeNull().And.NotBeSameAs(last);
        IsGone(last).Should().BeTrue();
        last = shape.Drawn!;
        ((Panel)shape.Parent!).Children.Remove(shape);
        look.Picture();
        IsGone(last).Should().BeTrue();
    });

    private static bool IsGone(Avalonia.Media.Imaging.WriteableBitmap bitmap)
    {
        try
        {
            using var buffer = bitmap.Lock();
            return buffer.Address == IntPtr.Zero;
        }
        catch (Exception e) when (e is ObjectDisposedException or NullReferenceException)
        {
            return true;
        }
    }

    [AvaloniaFact]
    public void A_large_shape_on_a_board_that_is_scrolled_draws_what_comes_into_view() =>
        Show("PictureBox", 20000, 15000, "BorderStyle = 0", look =>
        {
            var shape = look.Find<VBShape>();
            (shape.HitTest(new(100, 50)), shape.HitTest(new(9100, 50))).Should().Be((true, false));
            Canvas.SetLeft(look.Find<VBPictureBox>(), -9000);
            look.Picture();
            (shape.HitTest(new(100, 50)), shape.HitTest(new(9100, 50))).Should().Be((false, true));
        }, inner: "Begin VB.Shape s\nFillStyle = 0\nHeight = 225000\nLeft = 0\nTop = 0\nWidth = 300000\nEnd");

    private static void ShowShape(int width, int height, string properties, Action<Look> check) => Show("Shape", width, height, properties, check);

    [AvaloniaTheory]
    [InlineData("BorderStyle = 1", "sssss", "sdddd", "sd   ", "l.", "..")]
    [InlineData("BorderStyle = 1: Appearance = 0", "fffff", "f    ", "f    ", " f", "ff")]
    [InlineData("Appearance = 0", "     ", "     ", "     ", "  ", "  ")]
    public void An_Images_border(string properties, string first, string second, string third, string lastButOne, string last) =>
        Show("Image", 61, 41, properties, look =>
        {
            look.Map(0, 0, 5, 3).Should().Equal(first, second, third);
            look.Map(59, 39, 2, 2).Should().Equal(lastButOne, last);
        });

    // The picture is 14 by 10 and goes inside the border.
    [AvaloniaTheory]
    [InlineData("", "", "14 10")]
    [InlineData("BorderStyle = 1", "", "18 14")]
    [InlineData("BorderStyle = 1: Appearance = 0", "", "16 12")]
    [InlineData("Stretch = -1: BorderStyle = 1", "", "61 41")]
    // Set in code it makes the Image 2 wider and higher, whichever border it is, until the picture is fitted again.
    [InlineData("", "c.BorderStyle = 1", "16 12")]
    [InlineData("Appearance = 0", "c.BorderStyle = 1", "16 12")]
    [InlineData("BorderStyle = 1", "c.BorderStyle = 0", "16 12")]
    [InlineData("", "c.BorderStyle = 1: c.BorderStyle = 1", "16 12")]
    [InlineData("", "c.BorderStyle = 1: c.BorderStyle = 0", "14 10")]
    [InlineData("", "c.BorderStyle = 1: c.Stretch = True: c.Stretch = False", "18 14")]
    [InlineData("", "c.Stretch = True: c.BorderStyle = 1", "14 10")]
    [InlineData("BorderStyle = 1", "c.Appearance = 0", "18 14")]
    [InlineData("BorderStyle = 1", "c.Appearance = 0: Set c.Picture = p", "16 12")]
    [InlineData("", "Set c.Picture = Nothing: c.BorderStyle = 1", "14 10")]
    public void An_Images_size(string properties, string code, string size)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"hexide-8907-{Guid.NewGuid():N}.bmp");
        System.IO.File.WriteAllBytes(path, Bitmap(14, 10));
        try
        {
            Show("Image", 61, 41, properties, look =>
            {
                look.Window.Title.Should().Be(size);
                if (code.Length > 0 || properties.Contains("Stretch"))
                    return;
                var inset = properties.Length == 0 ? 0 : properties.Contains("Appearance") ? 1 : 2;
                look.Map(inset, inset, 14, 10).Should().OnlyContain(row => row.All(c => c == '#'));
                look.Map(inset + 14, inset, 1, 1)[0].Should().NotBe("#");
            }, $"Dim p: Set p = LoadPicture(\"{path}\")\r\nSet c.Picture = p\r\n{code}\r\nMe.Caption = c.Width / 15 & \" \" & c.Height / 15");
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    // A black picture with 24 bits a pixel.
    private static byte[] Bitmap(int width, int height)
    {
        var row = (width * 3 + 3) / 4 * 4;
        var file = new byte[54 + row * height];
        (file[0], file[1], file[10], file[14], file[18], file[22], file[26], file[28]) = ((byte)'B', (byte)'M', 54, 40, (byte)width, (byte)height, 1, 24);
        BitConverter.GetBytes(file.Length).CopyTo(file, 2);
        return file;
    }
}
