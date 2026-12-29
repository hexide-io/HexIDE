using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.Interpreter;
using static HexIDE.Runtime.Integration.Tests.Views.LoadPictureFileTests;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6 native/p-code rows and input bytes: https://github.com/hexide-io/HexIDE/pull/6643.
public class LoadPictureMetafileTests : WindowTestFixture
{
    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.PictureBox Picture1
              Width = 600
              Height = 600
           End
           Begin VB.Image Image1
              Width = 600
              Height = 600
           End
           Begin TabDlg.SSTab SSTab1
              Width = 1200
              Height = 600
           End
           Begin MSComctlLib.StatusBar StatusBar1
              Height = 375
              Width = 6000
           End
        End
        Attribute VB_Name = "Form1"
        """;

    // Start with W1, including its records. Update the origin, extent and rectangle along with the placeable box.
    private static byte[] Wmf(short left, short top, short right, short bottom, ushort inch, bool wrongChecksum = false)
    {
        var file = Hex("""
            d7 cd c6 9a 00 00 00 00 00 00 e8 03 f4 01 e8 03 00 00 00 00 e5 56 01 00 09 00 00 03 34 00 00 00
            02 00 08 00 00 00 00 00 05 00 00 00 0b 02 00 00 00 00 05 00 00 00 0c 02 f4 01 e8 03 07 00 00 00
            fc 02 00 00 ff 00 00 00 00 00 08 00 00 00 fa 02 05 00 00 00 00 00 00 00 00 00 04 00 00 00 2d 01
            00 00 04 00 00 00 2d 01 01 00 07 00 00 00 1b 04 f4 01 e8 03 00 00 00 00 03 00 00 00 00 00
            """);
        void Write(int offset, int value) => BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(offset), (ushort)value);
        Write(6, left); Write(8, top); Write(10, right); Write(12, bottom); Write(14, inch);
        Write(46, top); Write(48, left); Write(56, bottom - top); Write(58, right - left);
        Write(112, bottom); Write(114, right); Write(116, top); Write(118, left);
        ushort checksum = 0;
        for (var offset = 0; offset < 20; offset += 2)
            checksum ^= BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(offset));
        Write(20, wrongChecksum ? checksum ^ 1 : checksum);
        return file;
    }

    private static byte[] Emf(int left, int top, int right, int bottom)
    {
        var file = Hex("""
            01 00 00 00 58 00 00 00 00 00 00 00 00 00 00 00 50 00 00 00 28 00 00 00 00 00 00 00 00 00 00 00
            ec 09 00 00 f6 04 00 00 20 45 4d 46 00 00 01 00 b4 00 00 00 06 00 00 00 02 00 00 00 00 00 00 00
            00 00 00 00 00 00 00 00 00 04 00 00 00 03 00 00 40 01 00 00 f0 00 00 00 27 00 00 00 18 00 00 00
            01 00 00 00 00 00 00 00 ff 00 00 00 00 00 00 00 25 00 00 00 0c 00 00 00 01 00 00 00 25 00 00 00
            0c 00 00 00 08 00 00 80 2b 00 00 00 18 00 00 00 00 00 00 00 00 00 00 00 51 00 00 00 29 00 00 00
            0e 00 00 00 14 00 00 00 00 00 00 00 10 00 00 00 14 00 00 00
            """);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(24), left);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(28), top);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(32), right);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(36), bottom);
        return file;
    }

    private static byte[] Hex(string bytes) => Convert.FromHexString(bytes.ReplaceLineEndings("").Replace(" ", ""));

    internal static byte[] Metafile(bool enhanced) => enhanced ? Emf(0, 0, 2540, 1270) : Wmf(0, 0, 1000, 500, 1000);

    private static string IconPath => Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests",
        "TestData", "SavePicture", "x.ico");

    [AvaloniaTheory]
    [InlineData("W1", 0, 0, 1000, 500, 1000, false, 2540, 1270)]
    [InlineData("W3", 0, 0, 100, 33, 96, false, 2646, 873)]
    [InlineData("W4", 50, 20, 150, 53, 96, false, 2646, 873)]
    [InlineData("W5", 0, 0, 1001, 3, 1000, false, 2542, 7)]
    [InlineData("W6", 0, 0, 7, 7, 3, false, 5927, 5927)]
    [InlineData("W9", 0, 0, 100, 50, 0, false, 176, 88)]
    [InlineData("W10", 0, 0, 1000, 500, 1000, true, 2540, 1270)]
    public Task LoadPictureReadsPlaceableWmf(string row, short left, short top, short right, short bottom, ushort inch,
        bool wrongChecksum, long width, long height) =>
        ReadSize(row, Wmf(left, top, right, bottom, inch, wrongChecksum), 2, width, height);

    [AvaloniaTheory]
    [InlineData("E1", 0, 0, 2540, 1270, 2540, 1270)]
    [InlineData("E2", 100, 200, 2640, 1470, 2540, 1270)]
    [InlineData("E3", 0, 0, 1000, 333, 1000, 333)]
    [InlineData("E4", 0, 0, 2539, 1269, 2539, 1269)]
    [InlineData("E5", 0, 0, 0, 0, 0, 0)]
    [InlineData("E6", 2540, 1270, 0, 0, -2540, -1270)]
    public Task LoadPictureReadsEmfFrame(string row, int left, int top, int right, int bottom, long width, long height) =>
        ReadSize(row, Emf(left, top, right, bottom), 4, width, height);

    private static async Task ReadSize(string row, byte[] file, short type, long width, long height)
    {
        using var files = new Pictures();
        var path = files.Write(row + ".dat", file);
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Picture
            Set p = LoadPicture({Literal(path)})
            Debug.Print p.Type
            Debug.Print p.Width
            Debug.Print p.Height
            """);
        values.Select(v => v.Value).Should().Equal(type, width, height);
    }

    [AvaloniaTheory]
    [InlineData("W7")]
    [InlineData("W8")]
    [InlineData("N1")]
    [InlineData("N2")]
    public async Task InvalidWmfRaisesTrappable481(string row)
    {
        var file = row switch
        {
            "W7" => Wmf(0, 0, 1, 3, 5080),
            "W8" => Wmf(100, 50, 0, 0, 1000),
            _ => Metafile(false)[22..],
        };
        if (row == "N2") file[0] = 2;
        using var files = new Pictures();
        var path = files.Write(row + ".wmf", file);
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Picture
            On Error Resume Next
            Set p = LoadPicture({Literal(path)})
            Debug.Print Err.Number
            Debug.Print Err.Description
            """);
        values.Select(v => v.Value).Should().Equal(481L, "Invalid picture");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DragIconRaises380AndKeepsItsIcon(bool enhanced)
    {
        using var files = new Pictures();
        var input = files.Write("metafile.dat", Metafile(enhanced));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Picture
            Set p = LoadPicture({Literal(IconPath)})
            Set Picture1.DragIcon = p
            On Error Resume Next
            Set Picture1.DragIcon = LoadPicture({Literal(input)})
            Debug.Print Err.Number
            Debug.Print Err.Description
            Debug.Print Picture1.DragIcon Is p
            """);
        values.Select(v => v.Value).Should().Equal(380L, "Invalid property value", true);
    }

    [AvaloniaTheory]
    [InlineData("Picture1", false)]
    [InlineData("Picture1", true)]
    [InlineData("Image1", false)]
    [InlineData("Image1", true)]
    public async Task PictureRefusesMetafileDrawingAndKeepsItsPicture(string control, bool enhanced)
    {
        using var files = new Pictures();
        var input = files.Write("metafile.dat", Metafile(enhanced));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        await ContainerRuntimeHarness.Run(ctx, env, $"Set {control}.Picture = LoadPicture({Literal(IconPath)})");
        var assign = () => ContainerRuntimeHarness.Run(ctx, env, $"Set {control}.Picture = LoadPicture({Literal(input)})");
        await assign.Should().ThrowAsync<NotImplementedException>().WithMessage("Drawing a metafile picture is not implemented (#6526)");
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim previous As Picture
            Set previous = {control}.Picture
            Debug.Print previous.Type
            Debug.Print previous.Width
            """);
        values.Select(v => v.Value).Should().Equal((short)3, 847L);
    }

    [AvaloniaTheory]
    [InlineData(1, 3)]
    [InlineData(3, 1)]
    public async Task OneWmfDimensionAtZeroTwipsRefuses(short right, short bottom)
    {
        using var files = new Pictures();
        var input = files.Write("one-zero.wmf", Wmf(0, 0, right, bottom, 2880));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var load = () => ContainerRuntimeHarness.Run(ctx, env, $"Set p = LoadPicture({Literal(input)})");
        await load.Should().ThrowAsync<NotImplementedException>().WithMessage("*one zero dimension*(#6526)");
    }

    [AvaloniaTheory]
    [InlineData("Set SSTab1.Picture = p", "Drawing a metafile picture is not implemented (#6526)")]
    [InlineData("Set SSTab1.TabPicture(0) = p", "Drawing a metafile picture is not implemented (#6526)")]
    [InlineData("Set StatusBar1.Panels(1).Picture = p", "Drawing a metafile picture is not implemented (#6526)")]
    [InlineData("Set panel = StatusBar1.Panels.Add(, , , , p)", "Drawing a metafile picture is not implemented (#6526)")]
    [InlineData("Dim bag As New PropertyBag: bag.WriteProperty \"picture\", p", "*#4741*")]
    [InlineData("Clipboard.SetData p, 14", "Clipboard.SetData is not implemented (#4682)")]
    [InlineData("Picture1.PaintPicture p, 0, 0", "Drawing a metafile picture is not implemented (#6526)")]
    public async Task OtherPictureConsumersRefuse(string statement, string message)
    {
        using var files = new Pictures();
        var input = files.Write("E1.emf", Metafile(true));
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var consume = () => ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Picture
            Set p = LoadPicture({Literal(input)})
            {statement}
            """);
        await consume.Should().ThrowAsync<NotImplementedException>().WithMessage(message);
    }

    [AvaloniaFact]
    public async Task SavePictureWritesEmfUnchanged()
    {
        using var files = new Pictures();
        var bytes = Metafile(true);
        var input = files.Write("E1.emf", bytes);
        var output = files.PathFor("saved.dat");
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        await ContainerRuntimeHarness.Run(ctx, env, $"SavePicture LoadPicture({Literal(input)}), {Literal(output)}");
        File.ReadAllBytes(output).Should().Equal(bytes);
    }

    [AvaloniaFact]
    public async Task SavePictureRefusesWmfBeforeWriting()
    {
        using var files = new Pictures();
        var input = files.Write("W1.wmf", Metafile(false));
        var output = files.PathFor("saved.wmf");
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var save = () => ContainerRuntimeHarness.Run(ctx, env, $"SavePicture LoadPicture({Literal(input)}), {Literal(output)}");
        await save.Should().ThrowAsync<NotImplementedException>().WithMessage("SavePicture of a WMF is not implemented (#6526)");
        File.Exists(output).Should().BeFalse();
    }
}
