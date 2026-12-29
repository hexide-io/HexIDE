using System;
using System.IO;
using System.IO.Compression;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Serialization;
using HexIDE.Imaging;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 native/p-code measurements: https://github.com/hexide-io/HexIDE/issues/4597 (latest comment).
public class LoadPictureFileTests : WindowTestFixture
{
    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.PictureBox Picture1
              Width = 1200
              Height = 600
           End
           Begin VB.Image Image1
              Width = 1200
              Height = 600
           End
        End
        Attribute VB_Name = "Form1"
        """;

    // Generated with Pillow: Image.new("RGB", (20, 10), "red").save(stream, format).
    private const string Jpeg = "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/2wBDAQkJCQwLDBgNDRgyIRwhMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjL/wAARCAAKABQDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwDi6KKK+ZP3EKKKKAP/2Q==";
    private const string Gif = "R0lGODdhFAAKAIEAAP8AAAAAAAAAAAAAACwAAAAAFAAKAAAIGQABCBxIsKDBgwgTKlzIsKHDhxAjSpyoMCAAOw==";
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAABQAAAAKCAIAAAA7N+mxAAAAFUlEQVR4nGP8z0A+YKJA76jmEaIZAHjzARO1LQhGAAAAAElFTkSuQmCC";

    internal sealed class Pictures : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        public Pictures() => Directory.CreateDirectory(folder);
        public string PathFor(string name) => Path.Combine(folder, name);
        public string Write(string name, byte[] bytes)
        {
            var path = PathFor(name);
            File.WriteAllBytes(path, bytes);
            return path;
        }
        public void Dispose() => Directory.Delete(folder, true);
    }

    private static byte[] Bitmap()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0x4d42); writer.Write(654); writer.Write(0); writer.Write(54);
        writer.Write(40); writer.Write(20); writer.Write(10); writer.Write((ushort)1); writer.Write((ushort)24);
        writer.Write(new byte[24]);
        for (var i = 0; i < 200; i++) { writer.Write((byte)0); writer.Write((byte)0); writer.Write((byte)255); }
        return stream.ToArray();
    }


    // The headless runner says so where Skia doesn't load, and there no picture decodes.
    [AvaloniaFact]
    public async Task A_picture_that_cant_be_read_without_Skia_names_the_library()
    {
        using var pictures = new Pictures();
        var path = pictures.Write("p.bmp", Bitmap()[..20]);
        PanelPicture.SkiaMissing = true;
        try
        {
            var (_, _, ctx, env) = ContainerRuntimeHarness.Laid(Form);
            var run = () => ContainerRuntimeHarness.Run(ctx, env, $"Set Image1.Picture = LoadPicture({Literal(path)})");
            (await run.Should().ThrowAsync<NotImplementedException>()).Which.Message.Should().Contain("libfontconfig1");
        }
        finally
        {
            PanelPicture.SkiaMissing = false;
        }
    }

    // Additional no-32 and mask measurements: https://github.com/hexide-io/HexIDE/issues/4748 (oracle PR #4837).
    // SP6 native/p-code: #4623's latest comment, including order measurements from oracle PR #4692.
    [AvaloniaTheory]
    [InlineData("32:4", 847)]
    [InlineData("32:8", 847)]
    [InlineData("32:24", 847)]
    [InlineData("32:32", 847)]
    [InlineData("16:4", 423)]
    [InlineData("48:4", 1270)]
    [InlineData("32:4,16:4", 847)]
    [InlineData("16:4,32:4", 847)]
    [InlineData("32:32:h", 847)]
    [InlineData("256:png,32:4", 847)]
    [InlineData("32:4,256:png", 847)]
    [InlineData("32:png", 481)]
    [InlineData("32:32:n,256:png", 481)]
    [InlineData("48:32:n,32:32:n,16:32:n", 481)]
    [InlineData("256:png,48:32:n,32:32:n,16:32:n", 481)]
    [InlineData("32:32:nh", 481)]
    [InlineData("32:32:n", 481)]
    [InlineData("16:4,48:4", 423)]
    [InlineData("48:4,16:4", 1270)]
    [InlineData("16:32,48:32", 423)]
    [InlineData("16:8,24:8,48:8", 423)]
    [InlineData("48:4,64:4", 1270)]
    [InlineData("16:4,24:4", 423)]
    [InlineData("32:4:n", 481)]
    [InlineData("32:8:n", 481)]
    [InlineData("32:24:n", 481)]
    [InlineData("256:png,48:4", 481)]
    [InlineData("48:4:n,16:4", 481)]
    [InlineData("16:4,48:32:n", 423)]
    [InlineData("48:32:n,16:4", 481)]
    public void MeasuredIconFiles(string images, int expected)
    {
        var bytes = Icon(images);
        if (expected == 481)
        {
            var load = () => PanelPicture.FromFile(bytes, loadPicture: true);
            load.Should().Throw<VBRunTimeException>().Which.Error.ErrNo.Should().Be(481);
            return;
        }
        var picture = PanelPicture.FromFile(bytes, loadPicture: true);
        picture.TryGetProperty("Width", out var width).Should().BeTrue();
        width.Value.Should().Be((long)expected);
        picture.TryGetProperty("Type", out var type).Should().BeTrue();
        type.Value.Should().Be((short)3);
    }

    [AvaloniaTheory]
    [InlineData("32:32,32:4")]
    [InlineData("32:4,32:32")]
    [InlineData("32:8,32:32")]
    [InlineData("32:4,32:8,32:32")]
    [InlineData("32:4,32:32,32:8")]
    [InlineData("32:8,32:4,32:32")]
    [InlineData("32:8,32:32,32:4")]
    [InlineData("32:32,32:4,32:8")]
    [InlineData("32:32,32:8,32:4")]
    [InlineData("16:4,48:4")]
    [InlineData("48:4,16:4")]
    [InlineData("16:32,48:32")]
    [InlineData("16:8,24:8,48:8")]
    [InlineData("48:4,64:4")]
    [InlineData("16:4,24:4")]
    [InlineData("16:4,48:32:n")]
    public void MeasuredIconOrderTakesFirstColour(string images)
    {
        var picture = PanelPicture.FromFile(Icon(images), loadPicture: true);
        var pixels = new byte[4];
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try { picture.Bitmap!.CopyPixels(new PixelRect(0, 0, 1, 1), pin.AddrOfPinnedObject(), 4, 4); }
        finally { pin.Free(); }
        // First image is red, later images green/blue. Account for the decoder's pixel format.
        var red = picture.Bitmap!.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? 0 : 2;
        pixels[red].Should().Be(255);
        pixels[1].Should().Be(0);
        pixels[2 - red].Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData("256:png,32:4", 0, 847)]
    [InlineData("32:png", 481, 0)]
    public async Task LoadPictureUsesMeasuredIconRules(string images, int error, int width)
    {
        using var files = new Pictures();
        var path = files.Write("icon.dat", Icon(images));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Object
            On Error Resume Next
            Set p = LoadPicture({Literal(path)})
            Debug.Print Err.Number
            If Err.Number = 0 Then Debug.Print p.Width
            """);
        values.Select(v => v.Value).Should().Equal(error == 0 ? new object[] { 0L, (long)width } : new object[] { (long)error });
    }

    // VB6 SP6 native/p-code: https://github.com/hexide-io/HexIDE/pull/6524 (L2, L3, L5, L6).
    [AvaloniaTheory]
    [InlineData("32:1", 847)]
    [InlineData("128:1,96:1,64:1,48:1,32:1", 847)]
    [InlineData("64:1,48:1", 1693)]
    [InlineData("48:1,64:1", 1270)]
    public async Task LoadPictureKeepsTheSelectedCursorImageSize(string images, long extent)
    {
        using var files = new Pictures();
        var path = files.Write("image.cur", Cursor(images));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Picture
            Set p = LoadPicture({Literal(path)})
            Debug.Print p.Type
            Debug.Print p.Width
            Debug.Print p.Height
            """);
        values.Select(v => v.Value).Should().Equal((short)3, extent, extent);
    }

    // D3 and D5 compare the selected 1-bit image against an ICO with the same DIB.
    [AvaloniaTheory]
    [InlineData("32:1")]
    [InlineData("128:1,96:1,64:1,48:1,32:1")]
    public void CursorAndIconWithTheSameImageDecodeToTheSamePixels(string images)
    {
        var cursor = PanelPicture.FromFile(Cursor(images), loadPicture: true);
        cursor.FileBytes.AsSpan(10, 4).ToArray().Should().Equal(1, 0, 1, 0);
        var icon = PanelPicture.FromFile(Icon("32:1"), loadPicture: true);
        using var cursorBitmap = cursor.Bitmap!;
        using var iconBitmap = icon.Bitmap!;
        cursorBitmap.PixelSize.Should().Be(iconBitmap.PixelSize);
        cursorBitmap.Format.Should().Be(iconBitmap.Format);
        Pixels(cursorBitmap).Should().Equal(Pixels(iconBitmap));

        static byte[] Pixels(Avalonia.Media.Imaging.Bitmap bitmap)
        {
            var pixels = new byte[32 * 32 * 4];
            var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try { bitmap.CopyPixels(new PixelRect(0, 0, 32, 32), pin.AddrOfPinnedObject(), pixels.Length, 32 * 4); }
            finally { pin.Free(); }
            return pixels;
        }
    }

    // A1 and A2 used a colour cursor. Exercise the same assignments with the implemented 1-bit picture.
    [AvaloniaTheory]
    [InlineData("Picture1.Picture")]
    [InlineData("Image1.Picture")]
    public async Task ControlPictureAcceptsTheCursorPicture(string target)
    {
        using var files = new Pictures();
        var path = files.Write("image.cur", Cursor("32:1"));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Set {target} = LoadPicture({Literal(path)})
            Debug.Print {target}.Type
            Debug.Print {target}.Width
            """);
        values.Select(v => v.Value).Should().Equal((short)3, 847L);
    }

    [AvaloniaTheory]
    [InlineData("32:png")]
    [InlineData("32:4:n")]
    public void UnimplementedCursorImagesRefuse(string images)
    {
        var load = () => PanelPicture.FromFile(Cursor(images), loadPicture: true);
        load.Should().Throw<NotImplementedException>().WithMessage("*cursor*(#6525)");
    }

    // L1, L4, D4 and D6: colour cursors load in VB6 but draw differently from the icon holding the same image.
    // PR #6524, https://github.com/hexide-io/HexIDE/pull/6524.
    [AvaloniaTheory]
    [InlineData("32:4")]
    [InlineData("128:32,96:32,64:32,48:32,32:32")]
    public async Task ColourCursorKeepsTypeAndDimensions(string images)
    {
        using var files = new Pictures();
        var path = files.Write("image.cur", Cursor(images));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Picture
            Set p = LoadPicture({Literal(path)})
            Debug.Print p.Type
            Debug.Print p.Width
            Debug.Print p.Height
            """);
        values.Select(v => v.Value).Should().Equal((short)3, 847L, 847L);
    }

    // Swatches from the SP6 native/p-code probe in https://github.com/hexide-io/HexIDE/pull/6642.
    // The last swatch has AND 1 and an XOR value that is black after conversion.
    [AvaloniaTheory]
    [InlineData("C1W", 1, new[] { 0xffffff, 0 }, new[] { 0, 1, 0, 1 }, "WBWT")]
    [InlineData("C1PAL", 1, new[] { 0xff0000, 0xffff00 }, new[] { 0, 1, 1, 0 }, "BWWT")]
    [InlineData("C4B", 4, new[] { 0xffffff, 0xfefefe, 0xffffff, 0xff0000 }, new[] { 0, 1, 2, 3 }, "WBBT")]
    [InlineData("C4N", 4, new[] { 0xfefefe, 0xfffffe, 0xff0000 }, new[] { 0, 1, 0, 2 }, "BWBT")]
    [InlineData("C8N", 8, new[] { 0xfefefe, 0xfffffe, 0xfffffe, 0xfeffff, 0xfffeff }, new[] { 0, 1, 2, 3, 4 }, "BWBBT")]
    [InlineData("C24", 24, new int[0], new[] { 0xffffff, 0xfefefe, 0xfffffe, 0xfa5a00 }, "WBBT")]
    [InlineData("C32MIX", 32, new int[0], new[] { 0xffffff, 0x1ffffff, 0x7fffffff, unchecked((int)0xffffffff), 0xfefefe, 0xff0000, 0x1ffffff }, "WBBBBBT")]
    public async Task CursorDrawsMeasuredMonochromeSwatches(string row, int depth, int[] palette, int[] swatches, string expected)
    {
        using var files = new Pictures();
        var path = files.Write(row + ".cur", SwatchCursor(depth, palette, swatches));
        var form = Form.Replace("Begin VB.PictureBox Picture1", """
            Begin VB.PictureBox Picture1
                  BorderStyle = 0
                  BackColor = &H00C0C0C0&
                  AutoRedraw = -1
            """);
        var (canvas, window, ctx, env) = ContainerRuntimeHarness.Laid(form);
        await ContainerRuntimeHarness.Run(ctx, env, $"Set Picture1.Picture = LoadPicture({Literal(path)})");
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame was rendered");
        using var pixels = frame.Lock();
        var box = ContainerRuntimeHarness.Child(canvas, "Picture1");
        for (var i = 0; i < expected.Length; i++)
        {
            var point = box.TranslatePoint(new Point(i * 4 + 1, 1), window)!.Value;
            var offset = (int)point.Y * pixels.RowBytes + (int)point.X * 4;
            var shade = expected[i] switch { 'W' => 255, 'B' => 0, _ => 192 };
            for (var channel = 0; channel < 3; channel++)
                Marshal.ReadByte(pixels.Address, offset + channel).Should().Be((byte)shade, $"{row} swatch {i}");
        }
    }

    // #7862, VB6 SP6, native and p-code, 2026-12-23: over a green Picture, the mark goes and the Picture shows again.
    [AvaloniaTheory]
    [InlineData("BackColor = vbYellow", true)]
    [InlineData("BackColor = vbYellow", false)]
    [InlineData("Cls", true)]
    [InlineData("Cls", false)]
    public async Task ClearingTheDrawingKeepsThePictureUnderIt(string statement, bool autoRedraw)
    {
        using var files = new Pictures();
        byte[] green = new byte[54 + 40 * 40 * 4];
        "BM"u8.CopyTo(green);
        foreach (var (at, value) in new[] { (2, green.Length), (10, 54), (14, 40), (18, 40), (22, 40), (26, 1 | 32 << 16), (34, green.Length - 54) })
            BitConverter.GetBytes(value).CopyTo(green, at);
        for (var i = 54; i < green.Length; i += 4) green[i + 1] = 255;
        var form = Form.Replace("Begin VB.PictureBox Picture1", $"""
            Begin VB.PictureBox Picture1
                  BorderStyle = 0
                  ScaleMode = 3
                  AutoRedraw = {(autoRedraw ? -1 : 0)}
            """);
        var (canvas, window, ctx, env) = ContainerRuntimeHarness.Laid(form);
        await ContainerRuntimeHarness.Run(ctx, env, $"""
            Set Picture1.Picture = LoadPicture({Literal(files.Write("green.bmp", green))})
            Picture1.PSet (10, 10), vbRed
            """);
        PixelAt(10).Should().Be((255, 0, 0));
        await ContainerRuntimeHarness.Run(ctx, env, "Picture1." + statement);
        PixelAt(10).Should().Be((0, 255, 0));

        (byte Red, byte Green, byte Blue) PixelAt(int at)
        {
            Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame was rendered");
            using var pixels = frame.Lock();
            var point = ContainerRuntimeHarness.Child(canvas, "Picture1").TranslatePoint(new Point(at, at), window)!.Value;
            byte Read(int channel) => Marshal.ReadByte(pixels.Address, (int)point.Y * pixels.RowBytes + (int)point.X * 4 + channel);
            return pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888 ? (Read(2), Read(1), Read(0)) : (Read(0), Read(1), Read(2));
        }
    }

    private static byte[] SwatchCursor(int depth, int[] palette, int[] swatches)
    {
        var file = Cursor($"32:{depth}");
        var paletteBytes = depth <= 8 ? 4 << depth : 0;
        file.AsSpan(62, paletteBytes).Clear();
        for (var i = 0; i < palette.Length; i++)
            BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(62 + i * 4), palette[i]);
        var stride = 4 * depth;
        var xor = file.AsSpan(62 + paletteBytes, stride * 32);
        xor.Clear();
        var and = file.AsSpan(file.Length - 128);
        and.Clear();
        for (var y = 28; y < 32; y++)
        {
            for (var x = 0; x < swatches.Length * 4; x++)
            {
                var value = swatches[x / 4];
                var row = xor.Slice(y * stride, stride);
                if (depth <= 8)
                    row[x * depth / 8] |= (byte)(value << (8 - depth - x * depth % 8));
                else
                    for (var b = 0; b < depth / 8; b++)
                        row[x * (depth / 8) + b] = (byte)(value >> (8 * b));
                if (x / 4 == swatches.Length - 1)
                    and[y * 4 + x / 8] |= (byte)(0x80 >> (x % 8));
            }
        }
        return file;
    }

    // C1INV and C4A contain swatches where VB6 inverts the background (#6642).
    [AvaloniaTheory]
    [InlineData("c1inv.cur")]
    [InlineData("c4a.cur")]
    public async Task InvertingCursorLoadsAsAPicture(string source)
    {
        using var files = new Pictures();
        var path = files.Write(source, SavePictureTests.Fixture(source));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Picture, q As Picture
            Set p = LoadPicture({Literal(path)})
            Set q = p
            Debug.Print p.Type
            Debug.Print p.Width
            Debug.Print p.Height
            Debug.Print q Is p
            """);
        values.Select(v => v.Value).Should().Equal((short)3, 847L, 847L, true);
    }

    // #6525 round 2: record a completed load so a refusal during LoadPicture cannot pass this test.
    [AvaloniaTheory]
    [InlineData("Picture1.Picture", "c1inv.cur")]
    [InlineData("Picture1.Picture", "c4a.cur")]
    [InlineData("Image1.Picture", "c1inv.cur")]
    [InlineData("Picture1.DragIcon", "c1inv.cur")]
    [InlineData("Image1.DragIcon", "c1inv.cur")]
    [InlineData("SSTab1.Picture", "c1inv.cur")]
    [InlineData("SSTab1.TabPicture(0)", "c1inv.cur")]
    [InlineData("StatusBar1.Panels(1).Picture", "c1inv.cur")]
    public async Task DrawnPictureAssignmentRefusesInvertingCursorAndKeepsOldPicture(string target, string source)
    {
        using var files = new Pictures();
        var path = files.Write(source, SavePictureTests.Fixture(source));
        var icon = files.Write("old.ico", SavePictureTests.Fixture("x.ico"));
        var form = Form.Replace("Begin VB.PictureBox Picture1", """
            Begin TabDlg.SSTab SSTab1
               Width = 1200
               Height = 600
            End
            Begin MSComctlLib.StatusBar StatusBar1
               Width = 1200
               Height = 375
            End
            Begin VB.PictureBox Picture1
            """);
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(form);
        await ContainerRuntimeHarness.Run(ctx, env, $"""
            Set {target} = LoadPicture({Literal(icon)})
            Set oldPicture = {target}
            """);
        var assign = () => ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim candidate As Picture
            Set candidate = LoadPicture({Literal(path)})
            loaded = True
            Set {target} = candidate
            """);
        await assign.Should().ThrowAsync<NotImplementedException>().WithMessage(PanelPicture.UnimplementedCursorImage);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Debug.Print loaded
            Debug.Print {target} Is oldPicture
            """);
        values.Select(v => v.Value).Should().Equal(true, true);
    }

    [AvaloniaFact]
    public async Task PanelsAddRefusesInvertingCursorWithoutAddingAPanel()
    {
        using var files = new Pictures();
        var path = files.Write("c1inv.cur", SavePictureTests.Fixture("c1inv.cur"));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(StatusBarRuntimeTests.Form);
        await ContainerRuntimeHarness.Run(ctx, env, $"Set candidate = LoadPicture({Literal(path)})");
        var add = () => ContainerRuntimeHarness.Run(ctx, env, "StatusBar1.Panels.Add , , , , candidate");
        await add.Should().ThrowAsync<NotImplementedException>().WithMessage(PanelPicture.UnimplementedCursorImage);
        var values = await ContainerRuntimeHarness.Run(ctx, env, "Debug.Print StatusBar1.Panels.Count");
        values.Select(v => v.Value).Should().Equal(1L);
    }

    // Clipboard.SetData refuses every picture. The cursor must reach these refusals after it loads.
    [AvaloniaTheory]
    [InlineData("Picture1.PaintPicture candidate, 0, 0", "This LoadPicture cursor image is not implemented (#6525)")]
    [InlineData("Clipboard.SetData candidate", "Clipboard.SetData is not implemented (#4682)")]
    public async Task InvertingCursorReachesExistingPictureMethodRefusals(string statement, string message)
    {
        using var files = new Pictures();
        var path = files.Write("c1inv.cur", SavePictureTests.Fixture("c1inv.cur"));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var run = () => ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim candidate As Picture
            Set candidate = LoadPicture({Literal(path)})
            {statement}
            """);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage(message);
    }

    // X1 and X2 in oracle PR #6642 retain the directory length when the AND or XOR data is cut.
    [AvaloniaTheory]
    [InlineData(262)]
    [InlineData(134)]
    public async Task TruncatedMonochromeCursorRaisesUnexpectedError(int length)
    {
        using var files = new Pictures();
        var path = files.Write("truncated.cur", SavePictureTests.Fixture("c1inv.cur")[..length]);
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Picture
            On Error Resume Next
            Set p = LoadPicture({Literal(path)})
            Debug.Print Err.Number
            Debug.Print Err.Description
            """);
        values.Select(v => v.Value).Should().Equal(50003L, "Unexpected error");
    }

    // L7: an animated cursor raises 481 and leaves the variable Nothing.
    [AvaloniaFact]
    public async Task AnimatedCursorRaisesInvalidPicture()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        var frame = Cursor("32:1");
        writer.Write("RIFF"u8); writer.Write(76 + 2 * frame.Length); writer.Write("ACONanih"u8);
        writer.Write(36); writer.Write(36); writer.Write(2); writer.Write(2);
        writer.Write(new byte[16]); writer.Write(6); writer.Write(1);
        writer.Write("LIST"u8); writer.Write(20 + 2 * frame.Length); writer.Write("fram"u8);
        writer.Write("icon"u8); writer.Write(frame.Length); writer.Write(frame);
        writer.Write("icon"u8); writer.Write(frame.Length); writer.Write(frame);
        using var files = new Pictures();
        var path = files.Write("animated.ani", stream.ToArray());
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Picture
            On Error Resume Next
            Set p = LoadPicture({Literal(path)})
            Debug.Print Err.Number
            Debug.Print Err.Description
            Debug.Print p Is Nothing
            """);
        values.Select(v => v.Value).Should().Equal(481L, "Invalid picture", true);
    }

    [AvaloniaTheory]
    [InlineData("32:png", 847)]
    [InlineData("48:4,16:4", 1270)]
    [InlineData("256:png,32:4", 6773)]
    public void OtherPictureSourcesKeepTodaysDecoding(string images, long expectedWidth)
    {
        var picture = PanelPicture.FromFile(Icon(images));
        picture.TryGetProperty("Width", out var width).Should().BeTrue();
        width.Value.Should().Be(expectedWidth);
    }

    internal static byte[] Cursor(string description) => Icon(description, cursor: true);

    private static byte[] Icon(string description, bool cursor = false)
    {
        var entries = description.Split(',').Select((entry, index) =>
        {
            var fields = entry.Split(':');
            var size = int.Parse(fields[0]);
            var flags = fields.Length > 2 ? fields[2] : "";
            return (size, depth: fields[1] == "png" ? 32 : int.Parse(fields[1]),
                data: fields[1] == "png" ? IconPng(size) : IconDib(size, int.Parse(fields[1]), !flags.Contains('n'), flags.Contains('h'), index));
        }).ToArray();
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0); writer.Write((ushort)(cursor ? 2 : 1)); writer.Write((ushort)entries.Length);
        var offset = 6 + 16 * entries.Length;
        foreach (var entry in entries)
        {
            writer.Write((byte)entry.size); writer.Write((byte)entry.size); writer.Write((ushort)0);
            writer.Write((ushort)(cursor ? 5 : 1)); writer.Write((ushort)(cursor ? 7 : entry.depth));
            writer.Write(entry.data.Length); writer.Write(offset);
            offset += entry.data.Length;
        }
        foreach (var entry in entries) writer.Write(entry.data);
        return stream.ToArray();
    }

    private static byte[] IconDib(int size, int depth, bool mask, bool headerFields, int colour)
    {
        var stride = (size * depth + 31) / 32 * 4;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(40); writer.Write(size); writer.Write(size * 2);
        writer.Write((ushort)1); writer.Write((ushort)depth); writer.Write(0);
        writer.Write(headerFields ? stride * size : 0);
        writer.Write(headerFields ? 3780 : 0); writer.Write(headerFields ? 3780 : 0);
        writer.Write(0); writer.Write(0);
        var rgb = new byte[] { 0, 0, 0, 255 };
        rgb[2 - colour % 3] = 255;
        if (depth == 1)
        {
            writer.Write(0);
            writer.Write(0x00ffffff);
        }
        else if (depth <= 8)
            for (var i = 0; i < 1 << depth; i++) writer.Write(rgb);
        for (var y = 0; y < size; y++)
        {
            var row = new byte[stride];
            if (depth > 8)
                for (var x = 0; x < size; x++) Array.Copy(rgb, 0, row, x * (depth / 8), depth / 8);
            if (depth == 1) row[0] = 0x80;
            writer.Write(row);
        }
        if (mask)
        {
            var and = new byte[(size + 31) / 32 * 4 * size];
            if (depth == 1) and[0] = 0x40;
            writer.Write(and);
        }
        return stream.ToArray();
    }

    private static byte[] IconPng(int size)
    {
        using var stream = new MemoryStream();
        stream.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        void Chunk(string name, byte[] data)
        {
            var length = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, data.Length); stream.Write(length);
            var bytes = System.Text.Encoding.ASCII.GetBytes(name).Concat(data).ToArray();
            stream.Write(bytes);
            var crc = uint.MaxValue;
            foreach (var b in bytes)
            {
                crc ^= b;
                for (var bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xedb88320u);
            }
            BinaryPrimitives.WriteUInt32BigEndian(length, ~crc); stream.Write(length);
        }
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, size);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), size);
        header[8] = 8; header[9] = 2;
        Chunk("IHDR", header);
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(new byte[(size * 3 + 1) * size]);
        Chunk("IDAT", compressed.ToArray()); Chunk("IEND", []);
        return stream.ToArray();
    }

    internal static string Literal(string path) => "\"" + path.Replace("\"", "\"\"") + "\"";

    [AvaloniaTheory]
    [InlineData("bmp")]
    [InlineData("jpg")]
    [InlineData("gif")]
    public async Task MeasuredBitmapPicturesLoad(string kind)
    {
        using var files = new Pictures();
        // Deliberately use an unrelated extension: detection is by content.
        var path = files.Write("picture.dat", kind == "bmp" ? Bitmap() : Convert.FromBase64String(kind == "jpg" ? Jpeg : Gif));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Object
            On Error Resume Next
            Set p = LoadPicture({Literal(path)})
            Debug.Print Err.Number
            Debug.Print TypeName(p)
            Debug.Print p.Type
            Debug.Print p.Width
            Debug.Print p.Height
            """);
        values.Select(v => v.Value).Should().Equal(0L, "Picture", (short)1, 529L, 265L);
    }

    [AvaloniaTheory]
    [InlineData("png", 481, "Invalid picture")]
    [InlineData("text", 481, "Invalid picture")]
    [InlineData("empty", 481, "Invalid picture")]
    [InlineData("missing", 53, "File not found")]
    [InlineData("folderMissing", 76, "Path not found")]
    [InlineData("directory", 75, "Path/File access error")]
    public async Task MeasuredErrorsResumeNext(string kind, int number, string description)
    {
        using var files = new Pictures();
        var path = kind switch
        {
            "png" => files.Write("x.png", Convert.FromBase64String(Png)),
            "text" => files.Write("t.png", "not an image"u8.ToArray()),
            "empty" => files.Write("e.png", []),
            "missing" => files.PathFor("nope.png"),
            "folderMissing" => files.PathFor(Path.Combine("nodir", "x.png")),
            _ => files.PathFor("")
        };
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Object
            On Error Resume Next
            Set p = LoadPicture({Literal(path)})
            Debug.Print Err.Number
            Debug.Print Err.Description
            Debug.Print TypeName(p)
            """);
        values.Select(v => v.Value).Should().Equal((long)number,
            number == 481 ? description : $"{description}: '{path}'", "Nothing");
    }

    [AvaloniaTheory]
    [InlineData("png", 481)]
    [InlineData("missing", 53)]
    [InlineData("folderMissing", 76)]
    [InlineData("directory", 75)]
    public async Task MeasuredErrorsReachGoToFallback(string kind, int number)
    {
        using var files = new Pictures();
        var path = kind switch
        {
            "png" => files.Write("x.png", Convert.FromBase64String(Png)),
            "missing" => files.PathFor("nope.png"),
            "folderMissing" => files.PathFor(Path.Combine("nodir", "x.png")),
            _ => files.PathFor("")
        };
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Object
            On Error GoTo fallback
            Set p = LoadPicture({Literal(path)})
            Exit Sub
            fallback:
            Debug.Print Err.Number
            Debug.Print "fallback colour"
            """);
        values.Select(v => v.Value).Should().Equal((long)number, "fallback colour");
    }

    // VB6 SP6 native/p-code: https://github.com/hexide-io/HexIDE/issues/5010, comments 7027366913/7027394526.
    private const string SizedImageForm = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.Image Image1
              Width = 330
              Height = 330
              Stretch = 0
              BorderStyle = 0
           End
        End
        Attribute VB_Name = "Form1"
        """;

    [AvaloniaTheory]
    [InlineData("small", 210, 150)]
    [InlineData("large", 600, 450)]
    [InlineData("icon", 480, 480)]
    [InlineData("border", 270, 210)]
    [InlineData("stretch", 330, 330)]
    [InlineData("hidden", 210, 150)]
    [InlineData("let", 210, 150)]
    public async Task RuntimeImagePictureTakesMeasuredSize(string row, int width, int height)
    {
        using var files = new Pictures();
        var path = files.Write("picture.dat", row == "icon" ? Icon("32:32")
            : SizedBitmap(row == "large" ? 40 : 14, row == "large" ? 30 : 10));
        var form = SizedImageForm;
        if (row == "border") form = form.Replace("BorderStyle = 0", "BorderStyle = 1");
        if (row == "stretch") form = form.Replace("Stretch = 0", "Stretch = -1");
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            On Error Resume Next
            {(row == "hidden" ? "Image1.Visible = False" : "")}
            {(row == "let" ? "" : "Set ")}Image1.Picture = LoadPicture({Literal(path)})
            Debug.Print Err.Number
            Debug.Print Image1.Width
            Debug.Print Image1.Height
            """);
        values.Select(v => v.Value).Should().Equal(0L, (float)width, (float)height);
    }

    [AvaloniaTheory]
    [InlineData("Image1.Width = 600: Image1.Height = 600", 600, 600)]
    [InlineData("Image1.Width = 600: Image1.Height = 600\nImage1.Stretch = True", 600, 600)]
    [InlineData("Image1.Width = 600: Image1.Height = 600\nImage1.Stretch = True\nImage1.Stretch = False", 210, 150)]
    [InlineData("Set Image1.Picture = LoadPicture()", 210, 150)]
    [InlineData("Set Image1.Picture = Nothing", 210, 150)]
    public async Task RuntimeImageKeepsOrRestoresMeasuredSize(string statements, int width, int height)
    {
        using var files = new Pictures();
        var path = files.Write("small.bmp", SizedBitmap(14, 10));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(SizedImageForm);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            On Error Resume Next
            Set Image1.Picture = LoadPicture({Literal(path)})
            {statements}
            Debug.Print Err.Number
            Debug.Print Image1.Width
            Debug.Print Image1.Height
            """);
        values.Select(v => v.Value).Should().Equal(0L, (float)width, (float)height);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RuntimeImageStretchReadsBack(bool stretch)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(SizedImageForm);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            On Error Resume Next
            Image1.Stretch = {stretch}
            Debug.Print Image1.Stretch
            Debug.Print Err.Number
            """);
        values.Select(v => v.Value).Should().Equal(stretch, 0L);
    }

    [AvaloniaFact]
    public async Task SavedImagePictureKeepsFormFileDimensions()
    {
        var form = SizedImageForm.Replace("Stretch = 0", "Stretch = 0\n      Picture = \"Form1.frx\":0000");
        var bytes = SizedBitmap(14, 10);
        var record = BitConverter.GetBytes(bytes.Length).Concat(bytes).ToArray();
        var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn(form,
            new System.Collections.Generic.Dictionary<int, byte[]> { [0] = record });
        ((VBImage)ContainerRuntimeHarness.Child(canvas, "Image1")).Picture.Should().Equal(record);
        var values = await ContainerRuntimeHarness.Run(ctx, env, "Debug.Print Image1.Width: Debug.Print Image1.Height");
        values.Select(v => v.Value).Should().Equal(330F, 330F);
    }

    private static byte[] SizedBitmap(int width, int height)
    {
        var stride = (width * 3 + 3) / 4 * 4;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0x4d42); writer.Write(54 + stride * height); writer.Write(0); writer.Write(54);
        writer.Write(40); writer.Write(width); writer.Write(height); writer.Write((ushort)1); writer.Write((ushort)24);
        writer.Write(new byte[24]);
        writer.Write(new byte[stride * height]);
        return stream.ToArray();
    }

    [AvaloniaFact]
    public async Task JpegAssignedToImageDecodesAtItsPixelSize()
    {
        using var files = new Pictures();
        var path = files.Write("x.jpg", Convert.FromBase64String(Jpeg));
        var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        await ContainerRuntimeHarness.Run(ctx, env, $"Set Image1.Picture = LoadPicture({Literal(path)})");
        var image = (VBImage)ContainerRuntimeHarness.Child(canvas, "Image1");
        using var bitmap = FrxImageHelper.TryDecodeToAvaloniaBitmap(image.Picture);
        bitmap.Should().NotBeNull();
        bitmap!.PixelSize.Should().Be(new PixelSize(20, 10));
        image.Picture.Should().Equal(Convert.FromBase64String(Jpeg));
    }

    [AvaloniaTheory]
    [InlineData("D7CD C69A", false)]
    [InlineData("0100 0900", false)]
    [InlineData("0200 0900", false)]
    [InlineData("0000 0200", true)]
    [InlineData("0100 0000 000000000000000000000000000000000000000000000000000000000000000000000000 20454D46", false)]
    public void MetafilesAndCursorsOutsideLoadPictureRefuse(string signature, bool cursor)
    {
        var load = () => PanelPicture.FromFile(Convert.FromHexString(signature.Replace(" ", "")));
        load.Should().Throw<NotImplementedException>()
            .WithMessage(cursor ? "*cursor*(#6525)" : "*metafile*(#6526)");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SavedMetafilePictureStillRefuses(bool enhanced)
    {
        var metafile = LoadPictureMetafileTests.Metafile(enhanced);
        byte[] record = [.. BitConverter.GetBytes(24 + metafile.Length), .. PanelPicture.PersistenceClsid,
            .. BitConverter.GetBytes(PanelPicture.PersistenceTag), .. BitConverter.GetBytes(metafile.Length), .. metafile];
        var load = () => PanelPicture.FromRecord(record);
        load.Should().Throw<NotImplementedException>().WithMessage("*metafile*(#6526)");
    }

    [AvaloniaFact]
    public void SavedCursorPictureStillRefuses()
    {
        var cursor = Cursor("32:1");
        byte[] record = [.. BitConverter.GetBytes(24 + cursor.Length), .. PanelPicture.PersistenceClsid,
            .. BitConverter.GetBytes(PanelPicture.PersistenceTag), .. BitConverter.GetBytes(cursor.Length), .. cursor];
        var load = () => PanelPicture.FromRecord(record);
        load.Should().Throw<NotImplementedException>().WithMessage("*cursor*(#6525)");
    }

    [AvaloniaTheory]
    [InlineData("424D")]
    [InlineData("00000100")]
    [InlineData("FFD8FF")]
    [InlineData("474946383761")]
    [InlineData("474946383961")]
    public void RecognisedButUndecodablePicturesKeepTheRefusal(string signature)
    {
        var load = () => PanelPicture.FromFile(Convert.FromHexString(signature), loadPicture: true);
        load.Should().Throw<NotImplementedException>().WithMessage("HexIDE can't read this picture's file (#4882)");
    }
}
