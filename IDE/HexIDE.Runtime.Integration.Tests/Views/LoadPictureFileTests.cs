using System;
using System.IO;
using System.IO.Compression;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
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

    // L1, L4, D4 and D6: colour cursors load in VB6 but draw differently from the icon holding the same image.
    [AvaloniaTheory]
    [InlineData("32:4")]
    [InlineData("128:32,96:32,64:32,48:32,32:32")]
    [InlineData("32:png")]
    public void UnimplementedCursorImagesRefuse(string images)
    {
        var load = () => PanelPicture.FromFile(Cursor(images), loadPicture: true);
        load.Should().Throw<NotImplementedException>().WithMessage("*cursor*(#6525)");
    }

    [AvaloniaFact]
    public async Task SavePictureRefusesACursorPicture()
    {
        using var files = new Pictures();
        var path = files.Write("image.cur", Cursor("32:1"));
        var output = files.PathFor("saved.ico");
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var save = () => ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Picture
            Set p = LoadPicture({Literal(path)})
            SavePicture p, {Literal(output)}
            """);
        (await save.Should().ThrowAsync<NotImplementedException>()).WithMessage(PictureWriter.Unmeasured().Message);
        File.Exists(output).Should().BeFalse();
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
        load.Should().Throw<NotImplementedException>().WithMessage("This Panel.Picture image is not implemented (#4882)");
    }
}
