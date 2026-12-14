using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;

namespace HexIDE.Runtime.Integration.Tests.Views;

// VB6 SP6, native and p-code: #6531, oracle PR https://github.com/hexide-io/HexIDE/pull/6578.
// GIF assignments were measured in oracle PR https://github.com/hexide-io/HexIDE/pull/7009.
public class ControlPictureTests : WindowTestFixture
{
    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin VB.PictureBox Picture1
           End
           Begin VB.Image Image1
           End
        End
        Attribute VB_Name = "Form1"
        """;

    private static string Fixture(string name) =>
        Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Runtime.Integration.Tests", "TestData", "SavePicture", name);

    private static string Load(string? file, LoadPictureFileTests.Pictures files)
    {
        if (file is null)
            return "LoadPicture()";
        var path = file == "image.cur" ? files.Write(file, LoadPictureFileTests.Cursor("32:1")) : Fixture(file);
        return $"LoadPicture(\"{path.Replace("\"", "\"\"")}\")";
    }

    [AvaloniaTheory]
    [InlineData("Picture1", "x24.bmp", 1)]
    [InlineData("Picture1", "x.ico", 3)]
    [InlineData("Picture1", "image.cur", 3)]
    [InlineData("Picture1", "x.jpg", 1)]
    [InlineData("Picture1", "x.gif", 1)]
    [InlineData("Picture1", null, 0)]
    [InlineData("Image1", "x24.bmp", 1)]
    [InlineData("Image1", "x.ico", 3)]
    [InlineData("Image1", "image.cur", 3)]
    [InlineData("Image1", "x.jpg", 1)]
    [InlineData("Image1", "x.gif", 1)]
    [InlineData("Image1", null, 0)]
    public async Task PictureKeepsTheAssignedObject(string control, string? file, int type)
    {
        using var files = new LoadPictureFileTests.Pictures();
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Object, readBack As Object
            Set p = {Load(file, files)}
            On Error Resume Next
            Set {control}.Picture = p
            Debug.Print Err.Number
            Err.Clear
            Set readBack = {control}.Picture
            Debug.Print readBack.Type
            Debug.Print readBack.Width = p.Width
            Debug.Print readBack.Height = p.Height
            Debug.Print readBack Is {control}.Picture
            Debug.Print Err.Number
            Debug.Print readBack Is p
            """);
        values.Select(v => v.Value).Should().Equal(0L, (short)type, true, true, true, 0L, true);
    }

    [AvaloniaTheory]
    [InlineData("Picture1")]
    [InlineData("Image1")]
    public async Task UntouchedDragIconIsAnEmptyPicture(string control)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Object
            Set p = {control}.DragIcon
            Debug.Print TypeName(p)
            Debug.Print p.Type
            Debug.Print p.Width
            Debug.Print p.Height
            Debug.Print p.Handle
            Debug.Print p Is {control}.DragIcon
            """);
        values.Select(v => v.Value).Should().Equal("Picture", (short)0, 0L, 0L, 0L, true);
    }

    [AvaloniaTheory]
    [InlineData("Picture1", "x.ico", 3)]
    [InlineData("Picture1", "image.cur", 3)]
    [InlineData("Picture1", null, 0)]
    [InlineData("Image1", "x.ico", 3)]
    [InlineData("Image1", "image.cur", 3)]
    [InlineData("Image1", null, 0)]
    public async Task DragIconKeepsTheAssignedObject(string control, string? file, int type)
    {
        using var files = new LoadPictureFileTests.Pictures();
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Object, readBack As Object
            Set p = {Load(file, files)}
            On Error Resume Next
            Set {control}.DragIcon = p
            Debug.Print Err.Number
            Err.Clear
            Set readBack = {control}.DragIcon
            Debug.Print readBack.Type
            Debug.Print readBack.Width = p.Width
            Debug.Print readBack.Height = p.Height
            Debug.Print readBack Is {control}.DragIcon
            Debug.Print Err.Number
            Debug.Print readBack Is p
            """);
        values.Select(v => v.Value).Should().Equal(0L, (short)type, true, true, true, 0L, true);
    }

    [AvaloniaTheory]
    [InlineData("Picture1", "x24.bmp")]
    [InlineData("Picture1", "x.jpg")]
    [InlineData("Picture1", "x.gif")]
    [InlineData("Image1", "x24.bmp")]
    [InlineData("Image1", "x.jpg")]
    [InlineData("Image1", "x.gif")]
    public async Task DragIconRefusesABitmapAndKeepsItsPreviousPicture(string control, string file)
    {
        using var files = new LoadPictureFileTests.Pictures();
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var target = control + ".DragIcon";
        // In the oracle the BMP followed the untouched default. The JPEG followed the accepted cursor.
        var seed = file == "x.jpg" ? $"Set {target} = {Load("image.cur", files)}" : "";
        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Object, previous As Object
            {seed}
            Set previous = {target}
            Set p = {Load(file, files)}
            On Error Resume Next
            Set {target} = p
            Debug.Print Err.Number
            Err.Clear
            Debug.Print {target} Is previous
            Debug.Print {target} Is {target}
            Debug.Print Err.Number
            """);
        values.Select(v => v.Value).Should().Equal(380L, true, true, 0L);
    }

    [AvaloniaTheory]
    [InlineData("Picture1", "Nothing")]
    [InlineData("Image1", "Image1")]
    [InlineData("Picture1", "New Collection")]
    [InlineData("Image1", "asVariant")]
    [InlineData("Picture1", "emptyVariant")]
    [InlineData("Image1", "scalarVariant")]
    [InlineData("Image1", "Empty")]
    [InlineData("Picture1", "Null")]
    public async Task UnmeasuredDragIconAssignmentsRefuse(string control, string expression)
    {
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);
        var run = () => ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim asVariant As Variant, emptyVariant As Variant, scalarVariant As Variant
            Set asVariant = LoadPicture()
            scalarVariant = 1
            Set {control}.DragIcon = {expression}
            """);
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*(#6531)");
    }

    [AvaloniaTheory]
    [InlineData("Picture1", false)]
    [InlineData("Picture1", true)]
    [InlineData("Image1", false)]
    [InlineData("Image1", true)]
    public async Task AFormFileDragIconRefusesUntilReplaced(string control, bool missingCompanion)
    {
        var (form, records) = WithSavedPicture(control, "DragIcon", missingCompanion);
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(form, records);
        var run = () => ContainerRuntimeHarness.Run(ctx, env, $"Debug.Print {control}.DragIcon.Type");
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*(#6531)");

        var values = await ContainerRuntimeHarness.Run(ctx, env, $"""
            Dim p As Object
            Set p = LoadPicture()
            Set {control}.DragIcon = p
            Debug.Print {control}.DragIcon Is p
            Debug.Print {control}.DragIcon.Handle
            """);
        values.Select(v => v.Value).Should().Equal(true, 0L);
    }

    [AvaloniaFact]
    public async Task SavedPictureKeepsItsReadIdentity()
    {
        var (form, records) = WithSavedPicture("Picture1", "Picture", missingCompanion: false);
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(form, records);
        var values = await ContainerRuntimeHarness.Run(ctx, env, """
            Debug.Print Picture1.Picture.Type
            Debug.Print Picture1.Picture Is Picture1.Picture
            """);
        values.Select(v => v.Value).Should().Equal((short)3, true);
    }

    private static (string Form, Dictionary<int, byte[]>? Records) WithSavedPicture(
        string control, string property, bool missingCompanion)
    {
        var form = Form.Replace(control, $"{control}\n      {property} = \"Form1.frx\":0000");
        var bytes = File.ReadAllBytes(Fixture("x.ico"));
        return (form, missingCompanion ? null : new() { [0] = [.. BitConverter.GetBytes(bytes.Length), .. bytes] });
    }
}
