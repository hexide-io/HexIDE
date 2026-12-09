using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using HexIDE.Imaging;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using SkiaSharp;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A picture is decoded only once its header's size is within a limit (#5461): tight for the designer and every IDE
/// preview, looser for a running program. A project someone downloads could otherwise make the IDE allocate gigabytes by
/// opening a form whose .frx holds a small file claiming a huge picture.
/// </summary>
public class PictureLimitTests
{
    private const int Huge = 60000;

    // Each is a picture whose header claims more pixels than either limit, over a body of a few bytes. Skia decodes a
    // truncated picture at its full size, so the size has to be refused before the decode starts. These are past Skia's
    // own 2 GB bitmap limit too; the test below is one it would decode.
    public static TheoryData<string> HugeHeaders => new()
    {
        "png", "jpeg", "gif screen", "gif first frame", "bmp", "bmp top-down", "bmp rle8", "ico dib", "ico png", "cur",
    };

    private static byte[] HugeHeader(string kind) => kind switch
    {
        "png" => Png(Huge, Huge),
        "jpeg" => Jpeg(Huge, Huge),
        "gif screen" => Gif(65535, 65535, 1, 1),
        // A GIF's first frame enlarges the picture past its logical screen, which is why the size is the decoder's own.
        "gif first frame" => Gif(10, 10, 65535, 65535),
        "bmp" => Bmp(Huge, Huge, 24),
        "bmp top-down" => Bmp(Huge, -Huge, 24),
        "bmp rle8" => Bmp(Huge, Huge, 8, compression: 1),
        "ico dib" => Ico(1, [.. Dib(Huge, 2 * Huge, 32), .. new byte[16]]),
        "ico png" => Ico(1, Png(Huge, Huge)),
        "cur" => Ico(2, [.. Dib(Huge, 2 * Huge, 32), .. new byte[16]]),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [AvaloniaTheory]
    [MemberData(nameof(HugeHeaders))]
    public void A_header_claiming_a_huge_picture_over_a_tiny_body_is_refused_by_the_header_read(string kind)
    {
        var picture = HugeHeader(kind);
        picture.Length.Should().BeLessThan(2048, "the file is small; only its header claims a huge picture");
        var expected = kind.StartsWith("gif") ? new PixelSize(65535, 65535) : new PixelSize(Huge, Huge);
        FrxImageHelper.DecodedSize(picture).Should().Be(expected);

        var before = PrivateBytes();
        foreach (var limit in new[] { PictureLimits.Preview, PictureLimits.Run })
        {
            FrxImageHelper.DecodeImage(picture, limit, out var bitmap).Should().Be(PictureDecodeOutcome.TooLarge);
            bitmap.Should().BeNull();
            // The same picture inside a .frx record, as a form's PictureBox holds it. A record's cursor is refused by its
            // kind, before its size is read; an Image control, which takes any kind, reads it as DecodeImage does.
            FrxImageHelper.Decode(Record(picture), limit, out bitmap, png: true).Should()
                .Be(kind == "cur" ? PictureDecodeOutcome.Undecodable : PictureDecodeOutcome.TooLarge);
            bitmap.Should().BeNull();
            FrxImageHelper.TryDecodeToAvaloniaBitmap(Record(picture), png: true, maxPixels: limit).Should().BeNull();
        }
        (PrivateBytes() - before).Should().BeLessThan(256L << 20, "nothing is allocated for a refused picture's pixels");
    }

    // The bomb #5461 measured: before it, this JPEG of a few hundred bytes, claiming 23000 by 23000 pixels, was decoded
    // in the designer at its full size, 2 GB at 32 bits, within Skia's own limit.
    [AvaloniaFact]
    public void A_header_Skia_would_decode_at_2_GB_is_refused_under_the_preview_limit()
    {
        var picture = Jpeg(23000, 23000);
        var before = PrivateBytes();
        FrxImageHelper.Decode(Record(picture), PictureLimits.Preview, out var bitmap).Should().Be(PictureDecodeOutcome.TooLarge);
        bitmap.Should().BeNull();
        (PrivateBytes() - before).Should().BeLessThan(256L << 20, "nothing is allocated for a refused picture's pixels");
    }

    [Fact]
    public void A_GIFs_first_frame_sets_its_size_when_larger_than_its_screen()
    {
        // The logical screen says 10 by 10. Read from the screen alone, a larger first frame would pass any limit: the
        // "gif first frame" row above is one of 65535 by 65535.
        FrxImageHelper.DecodedSize(Gif(10, 10, 200, 300)).Should().Be(new PixelSize(200, 300));
    }

    [AvaloniaFact]
    public void A_picture_within_the_limit_decodes_at_its_size()
    {
        FrxImageHelper.Decode(Record(SmallBitmap()), PictureLimits.Preview, out var bitmap).Should().Be(PictureDecodeOutcome.Decoded);
        using (bitmap) bitmap!.PixelSize.Should().Be(new PixelSize(20, 10));
        // And no further: one pixel less is too large.
        FrxImageHelper.Decode(Record(SmallBitmap()), 199, out bitmap).Should().Be(PictureDecodeOutcome.TooLarge);
        bitmap.Should().BeNull();
    }

    [Fact]
    public void Bytes_no_decoder_reads_are_undecodable_not_too_large()
    {
        FrxImageHelper.DecodeImage("not a picture"u8.ToArray(), PictureLimits.Run, out _).Should().Be(PictureDecodeOutcome.Undecodable);
        FrxImageHelper.Decode([], PictureLimits.Run, out _).Should().Be(PictureDecodeOutcome.Undecodable);
        FrxImageHelper.DecodedSize([]).Should().BeNull();
    }

    [Theory]
    [InlineData(8192, 8192, PictureLimits.Preview, false)]
    [InlineData(8193, 8192, PictureLimits.Preview, true)]
    [InlineData(32768, 32768, PictureLimits.Run, false)]
    [InlineData(32769, 32768, PictureLimits.Run, true)]
    [InlineData(65535, 65535, PictureLimits.Run, true)]
    public void The_limits_count_pixels(int width, int height, long limit, bool exceeds) =>
        PictureLimits.Exceeds(new PixelSize(width, height), limit).Should().Be(exceeds);

    // VB6 SP6's LoadPicture, measured in the-largest-picture-loadpicture-loads.md: it refuses a picture that needs more
    // than about 1.7 GB at its own depth, a JPEG's being 24 bits. Past 2^30 pixels HexIDE refuses one VB6 loads.
    [Theory]
    [InlineData("jpeg", 20000, 20000, false)]
    [InlineData("jpeg", 24000, 24000, false)]
    [InlineData("jpeg", 28000, 28000, true)]
    [InlineData("jpeg", 32000, 32000, true)]
    [InlineData("jpeg", 65000, 64, false)]
    [InlineData("jpeg", 64, 65000, false)]
    [InlineData("gif", 32000, 32000, false)]
    [InlineData("gif", 44000, 44000, true)]
    // VB6 loads these two, an 8-bit and a 1-bit GIF: the documented divergence.
    [InlineData("gif", 40000, 40000, true)]
    [InlineData("gif", 65000, 65000, true)]
    public void LoadPicture_refuses_what_VB6_cant_hold_and_what_HexIDE_wont(string kind, int width, int height, bool refused) =>
        PanelPicture.TooLargeToLoad(kind == "jpeg" ? FrxImageHelper.FrxBlobKind.Jpeg : FrxImageHelper.FrxBlobKind.Gif,
            new PixelSize(width, height)).Should().Be(refused);

    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.PictureBox Picture1
              Width = 1200
              Height = 600
           End
        End
        Attribute VB_Name = "Form1"
        """;

    // Both files are a header over a few bytes, so a LoadPicture that decoded before refusing would allocate gigabytes.
    [AvaloniaTheory]
    [InlineData("jpeg")]
    [InlineData("gif")]
    public async Task LoadPicture_raises_Out_of_memory_before_decoding_a_picture_too_large(string kind)
    {
        var folder = Directory.CreateTempSubdirectory("hexide-5461-").FullName;
        try
        {
            var path = Path.Combine(folder, "picture.dat");
            File.WriteAllBytes(path, kind == "jpeg" ? Jpeg(28000, 28000) : Gif(65000, 65000, 1, 1));
            var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
            var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
                Dim p As Object
                On Error Resume Next
                Set p = LoadPicture("{path}")
                Debug.Print Err.Number
                Debug.Print Err.Description
                Debug.Print TypeName(p)
                """);
            values.Select(v => v.Value).Should().Equal(-2147024882L, "Out of memory", "Nothing");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [AvaloniaFact]
    public void A_running_form_gives_its_controls_the_run_limit_and_the_designer_keeps_the_preview_limit()
    {
        var (_, canvas, _, _) = ContainerRuntimeHarness.Spawn(Form);
        VBProps.GetPictureLimit(canvas.Children.OfType<VBPictureBox>().Single()).Should().Be(PictureLimits.Run);

        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "MyProject"), Form,
            new NullSink())!;
        var designer = VBLoader.SpawnComponentsForDesigner(form);
        VBProps.GetPictureLimit(designer.Children.OfType<VBPictureBox>().Single()).Should().Be(PictureLimits.Preview);
    }

    [AvaloniaFact]
    public void A_control_nothing_has_placed_decodes_under_the_preview_limit_and_shows_the_placeholder()
    {
        var box = new VBPictureBox { PictureData = Record(Bmp(Huge, 2000, 24)) };
        VBProps.GetPictureLimit(box).Should().Be(PictureLimits.Preview);
        box.PictureOutcome.Should().Be(PictureDecodeOutcome.TooLarge);
        box.Picture.Should().BeSameAs(TooLargePicture.Instance);
    }

    [AvaloniaFact]
    public void A_picture_too_large_for_one_limit_is_decoded_again_where_the_control_inherits_a_larger()
    {
        var tight = new Canvas();
        VBProps.SetPictureLimit(tight, 100);
        var loose = new Canvas();
        VBProps.SetPictureLimit(loose, 1000);
        var box = new VBPictureBox();
        tight.Children.Add(box);
        box.PictureData = Record(SmallBitmap());
        box.PictureOutcome.Should().Be(PictureDecodeOutcome.TooLarge);
        box.Picture.Should().BeSameAs(TooLargePicture.Instance);

        tight.Children.Remove(box);
        loose.Children.Add(box);
        box.PictureOutcome.Should().Be(PictureDecodeOutcome.Decoded);
        box.Picture.Should().BeOfType<Bitmap>().Which.PixelSize.Should().Be(new PixelSize(20, 10));
    }

    [AvaloniaFact]
    public void An_Image_draws_the_placeholder_for_a_picture_too_large_to_preview()
    {
        var image = new VBImage { Picture = Record(Jpeg(Huge, Huge)), Width = 40, Height = 40 };
        image.Measure(new Size(40, 40));
        image.Arrange(new Rect(0, 0, 40, 40));
        using var target = new RenderTargetBitmap(new PixelSize(40, 40), new Vector(96, 96));
        target.Render(image);
        image.PictureOutcome.Should().Be(PictureDecodeOutcome.TooLarge);
        Alpha(target, 8, 8).Should().Be(255, "the glyph's cross is drawn at the picture's top left");
        Alpha(target, 30, 30).Should().Be(0, "and nothing else is");
    }

    [Fact]
    public void AutoSize_sizes_a_PictureBox_from_the_header_whatever_the_limit()
    {
        // 120 million pixels: too large to preview, but VB6 would size the control to it.
        PictureBoxComponentClass.AutoSizePixels(Record(Bmp(Huge, 2000, 24)), Classic.Avalonia.Theme.ClassicBorderStyle.Sunken)
            .Should().Be(new Size(Huge + 4, 2004));
    }

    [AvaloniaFact]
    public void An_ImageList_picture_too_large_for_the_control_drawing_it_isnt_decoded()
    {
        var list = new VBImageList(new ComponentInstance(Components.InBox.ImageListComponentClass.Instance, "ImageList1"));
        var picture = new ImageListPictureObject(ImageListRecord(Bmp(Huge, Huge, 24)));
        ToolbarImage.Decode(picture, list, PictureLimits.Run).Should().BeNull();
        using var small = ToolbarImage.Decode(new ImageListPictureObject(ImageListRecord(SmallBitmap())), list, PictureLimits.Preview);
        small!.PixelSize.Should().Be(new PixelSize(20, 10));
    }

    // --- Pictures ---

    private static long PrivateBytes()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        using var self = Process.GetCurrentProcess();
        return self.PrivateMemorySize64;
    }

    // The alpha byte, which is the fourth in both of the orders a RenderTargetBitmap may have.
    private static byte Alpha(Bitmap bitmap, int x, int y)
    {
        var pixel = new byte[4];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixel, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(x, y, 1, 1), handle.AddrOfPinnedObject(), 4, 4);
            return pixel[3];
        }
        finally { handle.Free(); }
    }

    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    /// <summary>A picture as a .frx record holds it: a length, the StdPicture preamble, the image's length, the image.</summary>
    internal static byte[] Record(byte[] image) =>
        [.. Le32(image.Length + 8), .. Le32(0x746c), .. Le32(image.Length), .. image];

    private static byte[] ImageListRecord(byte[] image) =>
        [.. Le32(image.Length + 24), .. new Guid("0BE35204-8F91-11CE-9DE3-00AA004BB851").ToByteArray(),
            .. Le32(0x746c), .. Le32(image.Length), .. image];

    private static byte[] Le16(int v) => [(byte)v, (byte)(v >> 8)];
    private static byte[] Le32(int v) => [(byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24)];
    private static byte[] Be32(uint v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];

    /// <summary>A whole 20 by 10 24-bit bitmap.</summary>
    private static byte[] SmallBitmap() => [.. Bmp(20, 10, 24, bodyLength: 600)];

    private static byte[] Encoded(SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(1, 1);
        bitmap.SetPixel(0, 0, SKColors.Red);
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(format, 50).ToArray();
    }

    private static byte[] Png(int width, int height)
    {
        var png = Encoded(SKEncodedImageFormat.Png);
        Be32((uint)width).CopyTo(png, 16);
        Be32((uint)height).CopyTo(png, 20);
        Be32(Crc32(png.AsSpan(12, 17))).CopyTo(png, 29);
        return png;
    }

    internal static byte[] Jpeg(int width, int height)
    {
        var jpeg = Encoded(SKEncodedImageFormat.Jpeg);
        for (var i = 2; i < jpeg.Length - 9; i++)
            if (jpeg[i] == 0xFF && jpeg[i + 1] is 0xC0 or 0xC2)
            {
                jpeg[i + 5] = (byte)(height >> 8); jpeg[i + 6] = (byte)height;
                jpeg[i + 7] = (byte)(width >> 8); jpeg[i + 8] = (byte)width;
                return jpeg;
            }
        throw new InvalidOperationException("The encoder wrote no start-of-frame marker.");
    }

    /// <summary>A GIF with a two-colour table and one frame of the given size at the screen's origin.</summary>
    internal static byte[] Gif(int screenWidth, int screenHeight, int frameWidth, int frameHeight) =>
    [
        .. "GIF89a"u8.ToArray(), .. Le16(screenWidth), .. Le16(screenHeight), 0x80, 0, 0, 0, 0, 0, 255, 255, 255,
        0x2C, .. Le16(0), .. Le16(0), .. Le16(frameWidth), .. Le16(frameHeight), 0,
        2, 2, 0x4C, 0x01, 0, 0x3B,
    ];

    private static byte[] Dib(int width, int height, int depth, int compression = 0) =>
    [
        .. Le32(40), .. Le32(width), .. Le32(height), .. Le16(1), .. Le16(depth), .. Le32(compression),
        .. Le32(0), .. Le32(0), .. Le32(0), .. Le32(0), .. Le32(0),
    ];

    private static byte[] Bmp(int width, int height, int depth, int compression = 0, int bodyLength = 16)
    {
        var palette = depth <= 8 ? new byte[(1 << depth) * 4] : [];
        var offset = 14 + 40 + palette.Length;
        return [.. "BM"u8.ToArray(), .. Le32(offset + bodyLength), .. Le32(0), .. Le32(offset),
            .. Dib(width, height, depth, compression), .. palette, .. new byte[bodyLength]];
    }

    /// <summary>An icon (type 1) or cursor (type 2) holding one image.</summary>
    private static byte[] Ico(int type, byte[] image) =>
        [.. Le16(0), .. Le16(type), .. Le16(1), 0, 0, 0, 0, .. Le16(1), .. Le16(32), .. Le32(image.Length), .. Le32(22), .. image];

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
        return crc ^ 0xFFFFFFFFu;
    }
}
