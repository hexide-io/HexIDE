using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class ImageListRuntimeTests
{
    // #7588, oracle PR #7682: VB6 SP6 native and p-code agree on this sequence into a second, empty ImageList.
    [AvaloniaFact]
    public async Task Form_icon_can_be_added_under_keys_that_differ_only_in_case()
    {
        var output = await ContainerRuntimeHarness.RunSubMain("""
            VERSION 5.00
            Begin VB.Form Form1
               Begin MSComctlLib.ImageList ImageList2
                  Left = 2715
                  Top = 1965
               End
            End
            Attribute VB_Name = "Form1"
            """, """
            Sub Main()
                Load Form1
                Form1.ImageList2.ListImages.Add , "Key1", Form1.Icon
                On Error Resume Next
                Set item = Form1.ImageList2.ListImages("key1")
                Debug.Print Err.Number
                Err.Clear
                Set item = Form1.ImageList2.ListImages("KEY1")
                Debug.Print Err.Number
                On Error GoTo 0
                Form1.ImageList2.ListImages.Add , "KEY1", Form1.Icon
                Debug.Print Form1.ImageList2.ListImages.Count
                Debug.Print Form1.ImageList2.ImageWidth
                Debug.Print Form1.ImageList2.ImageHeight
                Unload Form1
            End Sub
            """);
        output.Should().Equal(new Vb6Value(35601L), new Vb6Value(35601L), new Vb6Value(2),
            // The default icon holds several sizes, and VB6 takes its 32 by 32 image.
            new Vb6Value(32), new Vb6Value(32));
    }

    // What follows is measured on VB6 SP6, native and p-code, on 2026-12-26 (#8962).
    private static async Task<List<string>> Run(string main)
    {
        var folder = Directory.CreateTempSubdirectory("hexide-pictures-").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "a.bmp"), Bitmap(16, 12));
            File.WriteAllBytes(Path.Combine(folder, "b.bmp"), Bitmap(24, 24));
            File.WriteAllBytes(Path.Combine(folder, "c.gif"), Convert.FromBase64String("R0lGODlhAQABAIAAAP8AAP///ywAAAAAAQABAAACAkQBADs="));
            using (var picture = new SkiaSharp.SKBitmap(20, 10))
            using (var jpeg = picture.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90))
                File.WriteAllBytes(Path.Combine(folder, "d.jpg"), jpeg.ToArray());
            File.WriteAllBytes(Path.Combine(folder, "i.ico"), Icon(16));
            var output = await ContainerRuntimeHarness.RunSubMain("""
                VERSION 5.00
                Begin VB.Form Form1
                   Begin VB.Image Image1
                      Height = 700
                      Width = 700
                   End
                   Begin MSComctlLib.ImageList Il
                      Left = 2715
                      Top = 1965
                   End
                End
                Attribute VB_Name = "Form1"
                """, $"""
                Function P(ByVal file As String) As Object
                    Set P = LoadPicture("{folder.Replace('\\', '/')}/" & file)
                End Function
                Sub Main()
                    Load Form1
                    On Error Resume Next
                    With Form1.Il
                {main}
                    End With
                    Unload Form1
                End Sub
                """);
            return output.Select(value => Convert.ToString(value.Value, System.Globalization.CultureInfo.InvariantCulture)!).ToList();
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static byte[] Dib(int width, int height, bool icon)
    {
        var row = (width * 3 + 3) / 4 * 4;
        var mask = icon ? (width + 31) / 32 * 4 * height : 0;
        var dib = new byte[40 + row * height + mask];
        BitConverter.TryWriteBytes(dib.AsSpan(0), 40);
        BitConverter.TryWriteBytes(dib.AsSpan(4), width);
        BitConverter.TryWriteBytes(dib.AsSpan(8), icon ? height * 2 : height);
        dib[12] = 1;
        dib[14] = 24;
        dib.AsSpan(40, row * height).Fill(0x80);
        return dib;
    }

    private static byte[] Bitmap(int width, int height)
    {
        var dib = Dib(width, height, icon: false);
        var file = new byte[14 + dib.Length];
        (file[0], file[1], file[10]) = ((byte)'B', (byte)'M', 54);
        BitConverter.TryWriteBytes(file.AsSpan(2), file.Length);
        dib.CopyTo(file, 14);
        return file;
    }

    private static byte[] Icon(int size)
    {
        var dib = Dib(size, size, icon: true);
        var file = new byte[22 + dib.Length];
        (file[2], file[4], file[6], file[7], file[10], file[12], file[18]) = (1, 1, (byte)size, (byte)size, 1, 24, 22);
        BitConverter.TryWriteBytes(file.AsSpan(14), dib.Length);
        dib.CopyTo(file, 22);
        return file;
    }

    [AvaloniaTheory]
    [InlineData("a.bmp", "1", "16", "12", "423", "318")]
    [InlineData("c.gif", "1", "1", "1", "26", "26")]
    [InlineData("d.jpg", "1", "20", "10", "529", "265")]
    [InlineData("i.ico", "3", "16", "16", "423", "423")]
    public async Task A_loaded_picture_goes_into_the_list_and_gives_it_its_size(string file, string type, string width, string height,
        string himetricWidth, string himetricHeight) =>
        (await Run($"""
            .ListImages.Add , "k", P("{file}")
            Debug.Print Err.Number, .ListImages.Count, .ImageWidth, .ImageHeight
            Debug.Print .ListImages("k").Picture.Type, .ListImages("k").Picture.Width, .ListImages("k").Picture.Height
            """)).Should().Equal("0", "1", width, height, type, himetricWidth, himetricHeight);

    [AvaloniaFact]
    public async Task Only_the_first_picture_gives_a_size_and_only_where_the_program_set_none() =>
        (await Run("""
            .ListImages.Add , , P("a.bmp"): .ListImages.Add , , P("b.bmp")
            Debug.Print Err.Number, .ImageWidth, .ImageHeight, .ListImages(2).Picture.Width
            .ListImages.Clear: .ImageWidth = 16: .ImageHeight = 16
            .ListImages.Add , , P("b.bmp")
            Debug.Print Err.Number, .ImageWidth, .ImageHeight
            .ListImages.Clear: .ImageWidth = 16
            .ListImages.Add , , P("b.bmp")
            Debug.Print Err.Number, .ImageWidth, .ImageHeight
            """)).Should().Equal("0", "16", "12", "635", "0", "16", "16", "0", "16", "24");

    [AvaloniaTheory]
    [InlineData("Nothing", "481")]
    [InlineData("LoadPicture()", "481")]
    [InlineData("Form1", "481")]
    [InlineData("Form1.Il", "481")]
    [InlineData("Form1.Il.ListImages(1)", "481")]
    [InlineData("5", "13")]
    [InlineData("\"x\"", "13")]
    [InlineData("Null", "13")]
    [InlineData("Empty", "13")]
    [InlineData("Form1.Il.ListImages(1).Picture", "0")]
    [InlineData("Form1.Icon", "0")]
    public async Task What_is_no_picture_raises_the_measured_error(string value, string error) =>
        (await Run($"""
            .ListImages.Add , , P("a.bmp"): Err.Clear
            .ListImages.Add , , {value}
            Debug.Print Err.Number, .ListImages.Count
            """)).Should().Equal(error, error == "0" ? "2" : "1");

    [AvaloniaFact]
    public async Task An_entrys_picture_goes_on_to_an_Image_and_is_only_read() =>
        (await Run("""
            .ListImages.Add , , P("a.bmp")
            Set Form1.Image1.Picture = .ListImages(1).Picture
            Debug.Print Err.Number, Form1.Image1.Width, Form1.Image1.Height
            Debug.Print .ListImages(1).Picture Is .ListImages(1).Picture, TypeName(.ListImages(1).Picture)
            Set .ListImages(1).Picture = P("b.bmp")
            Debug.Print Err.Number
            """)).Should().Equal("0", "240", "180", "True", "Picture", "383");

    // VB6 takes such a cursor, and inverts what's behind it. Nothing here draws one right yet, so a list refuses it, as a control does (#6662).
    [AvaloniaFact]
    public void A_cursor_that_inverts_is_refused_by_name()
    {
        var file = new byte[22 + 48 + 32 * 8];
        new byte[] { 0, 0, 2, 0, 1, 0, 32, 32, 2, 0, 0, 0, 0, 0, 48 & 255, 1, 0, 0, 22 }.CopyTo(file, 0);
        BitConverter.GetBytes(48 + 32 * 8).CopyTo(file, 14);
        foreach (var (at, value) in new[] { (22, 40), (26, 32), (30, 64), (34, 0x10001), (42, 256), (66, 0xFFFFFF) }) BitConverter.GetBytes(value).CopyTo(file, at);
        file.AsSpan(70).Fill(0xFF);
        var picture = PanelPicture.FromFile(file, loadPicture: true);
        picture.HasInvertingPixels.Should().BeTrue("both of its masks are set");

        var adding = () => ImageListPictureObject.From(new Vb6Value(picture));

        adding.Should().Throw<NotImplementedException>().WithMessage("*cursor image is not implemented*");
    }

    // A PictureBox's Image goes on changing after it was added, and the entry doesn't.
    [AvaloniaFact]
    public void An_entry_has_a_picture_of_its_own()
    {
        var picture = PanelPicture.FromFile(Bitmap(16, 12));

        var entry = ImageListPictureObject.From(new Vb6Value(picture));

        entry.Picture.Should().NotBeSameAs(picture);
        entry.Picture.FileBytes.Should().Equal(picture.FileBytes).And.NotBeSameAs(picture.FileBytes);
    }
}
