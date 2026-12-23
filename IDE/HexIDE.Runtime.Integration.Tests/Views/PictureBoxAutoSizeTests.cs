using System.IO;
using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Headless.XUnit;
using Classic.Avalonia.Theme;
using HexIDE.Runtime.Serialization;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Integration.Tests;
using HexIDE.Integration.Tests.Views;
using PictureKind = HexIDE.Imaging.FrxImageHelper.FrxBlobKind;

namespace HexIDE.Runtime.Integration.Tests.Views;

// Measured: docs/vb6-fidelity-oracle/autosize-on-a-label-and-a-picturebox.md (#922).
public class PictureBoxAutoSizeTests
{
    [AvaloniaTheory]
    [InlineData(VBBorder.FixedSingle, "660", "510")]
    [InlineData(VBBorder.None, "600", "450")]
    public void Designer_autosize_saves_measured_twips(VBBorder border, string width, string height)
    {
        var instance = new ComponentInstance(PictureBoxComponentClass.Instance, "Picture1");
        instance.SetProperty(VBProperties.AutoSizeProperty, true);
        instance.SetProperty(VBProperties.BorderStyleProperty, border);
        instance.SetProperty(VBProperties.PictureProperty, Bitmap());
        PictureBoxComponentClass.Instance.ApplyDesignerConsequences(instance, VBProperties.PictureProperty);
        var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1");
        form.UpdateComponents([..form.Components, instance]);
        var saved = new FormSerializer().Serialize(form, "Form1.frm").frmText;
        saved.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim())
            .Should().Contain($"Width           =   {width}")
            .And.Contain($"Height          =   {height}");
    }

    [AvaloniaTheory]
    [InlineData(VBBorder.FixedSingle, 660, 510)]
    [InlineData(VBBorder.None, 600, 450)]
    public async Task Runtime_picture_assignment_fits_bitmap_and_keeps_explicit_width(VBBorder border, double width, double height)
    {
        var path = Path.Join(Path.GetTempPath(), Guid.NewGuid() + ".bmp");
        await File.WriteAllBytesAsync(path, Bitmap());
        try
        {
            var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn($"""
                VERSION 5.00
                Begin VB.Form Form1
                   Begin VB.PictureBox Picture1
                      AutoSize = -1
                      BorderStyle = {(int)border}
                      Width = 3000
                      Height = 1000
                   End
                End
                Attribute VB_Name = "Form1"
                """);
            var box = (VBPictureBox)ContainerRuntimeHarness.Child(canvas, "Picture1");
            box.Width.Should().Be(200);
            await ContainerRuntimeHarness.Run(ctx, env, $"Set Picture1.Picture = LoadPicture(\"{path}\")\r\n");
            box.Width.Should().Be(width / 15);
            box.Height.Should().Be(height / 15);
            AvaloniaInteroperability.TryGet(box, VBProperties.WidthProperty, out var read).Should().BeTrue();
            read.Value.Should().Be((float)width);
            await ContainerRuntimeHarness.Run(ctx, env, "Picture1.Width = 3000\r\n");
            box.Width.Should().Be(200);
            await ContainerRuntimeHarness.Run(ctx, env, $"Set Picture1.Picture = LoadPicture(\"{path}\")\r\n");
            box.Width.Should().Be(width / 15);
            // The measured no-picture transition must not undo a size explicitly assigned by code.
            await ContainerRuntimeHarness.Run(ctx, env, "Picture1.Width = 3000\r\nSet Picture1.Picture = LoadPicture()\r\n");
            box.Width.Should().Be(200);
            box.Height.Should().Be(height / 15);
            box.Picture.Should().BeNull();
            await ContainerRuntimeHarness.Run(ctx, env, "Picture1.AutoSize = False\r\nPicture1.AutoSize = True\r\n");
            box.Width.Should().Be(200);
        }
        finally { File.Delete(path); }
    }

    // VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/pull/6663 (#922).
    [AvaloniaTheory]
    [InlineData(PictureKind.Bitmap, VBBorder.FixedSingle, VBAppearance._3D, 540, 300)]
    [InlineData(PictureKind.Bitmap, VBBorder.None, VBAppearance._3D, 480, 240)]
    [InlineData(PictureKind.Bitmap, VBBorder.FixedSingle, VBAppearance.Flat, 510, 270)]
    [InlineData(PictureKind.Gif, VBBorder.FixedSingle, VBAppearance._3D, 540, 300)]
    [InlineData(PictureKind.Jpeg, VBBorder.FixedSingle, VBAppearance._3D, 540, 300)]
    public void Runtime_picture_assignment_fits_the_picture(PictureKind kind, VBBorder border,
        VBAppearance appearance, int width, int height)
    {
        var box = CreateBox(autoSize: true, border, appearance);
        var picture = kind switch
        {
            PictureKind.Gif => PictureLimitTests.Gif(32, 16, 32, 16),
            PictureKind.Jpeg => PictureLimitTests.Jpeg(32, 16),
            _ => Bitmap32By16(),
        };

        box.PictureData = picture;

        box.PictureData.Should().BeSameAs(picture);
        AssertRuntimeSize(box, width, height);
    }

    [AvaloniaFact]
    public void Runtime_unmeasured_autosize_refuses_before_replacing_picture()
    {
        var box = CreateBox(autoSize: true);
        box.PictureData = Bitmap32By16();
        var old = box.PictureData;
        Action assign = () => box.PictureData = IconFile();
        assign.Should().Throw<NotImplementedException>();
        box.PictureData.Should().BeSameAs(old);
        AssertRuntimeSize(box, 540, 300);
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    public void Runtime_unmeasured_picture_conversions_refuse(int kind)
    {
        var box = (VBPictureBox)PictureBoxComponentClass.Instance.Instantiate(
            new ComponentInstance(PictureBoxComponentClass.Instance, "Picture1"));
        var value = kind == 1 ? new Vb6Value(1) : new Vb6Value("picture");
        Action assign = () => AvaloniaInteroperability.TrySet(box, VBProperties.PictureProperty, value);
        assign.Should().Throw<NotImplementedException>();
        box.PictureData.Should().BeNull();
    }

    [AvaloniaFact]
    public async Task Runtime_clearing_a_fitted_picture_keeps_size_and_the_next_picture_fits()
    {
        var source = FormWithPictureBox("AutoSize = -1");
        var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn(source,
            FrxDeserializer.Read(PictureLimitTests.Record(Bitmap32By16()), source));
        var box = (VBPictureBox)ContainerRuntimeHarness.Child(canvas, "Picture1");
        box.Picture.Should().NotBeNull();

        await ContainerRuntimeHarness.Run(ctx, env, "Set Picture1.Picture = Nothing\r\n");

        box.PictureData.Should().BeNull();
        box.Picture.Should().BeNull();
        AssertRuntimeSize(box, 540, 300);
        var scale = await ContainerRuntimeHarness.Run(ctx, env, "Debug.Print Picture1.ScaleWidth & \"|\" & Picture1.ScaleHeight\r\n");
        scale.Single().Value.Should().Be("480|240");

        var path = Path.Join(Path.GetTempPath(), Guid.NewGuid() + ".bmp");
        try
        {
            await File.WriteAllBytesAsync(path, BitmapOfSize(100, 50), TestContext.Current.CancellationToken);
            await ContainerRuntimeHarness.Run(ctx, env, $"Set Picture1.Picture = LoadPicture({LoadPictureFileTests.Literal(path)})\r\n");
            box.Picture.Should().NotBeNull();
            AssertRuntimeSize(box, 1560, 810);
            var picture = await ContainerRuntimeHarness.Run(ctx, env, "Debug.Print Picture1.Picture.Type\r\n");
            picture.Single().Value.Should().Be((short)1);
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task Runtime_picture_read_after_setting_nothing_refuses()
    {
        var source = FormWithPictureBox("AutoSize = -1");
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(source,
            FrxDeserializer.Read(PictureLimitTests.Record(Bitmap32By16()), source));
        await ContainerRuntimeHarness.Run(ctx, env, "Set Picture1.Picture = Nothing\r\n");

        Func<Task> read = () => ContainerRuntimeHarness.Run(ctx, env, "Debug.Print Picture1.Picture.Type\r\n");
        await read.Should().ThrowAsync<NotImplementedException>().WithMessage("*PictureBox.Picture*#922*");
    }

    // The box stands for its picture in both of these. An empty picture, or 0, would be a value VB6 may not give.
    [AvaloniaTheory]
    [InlineData("Set SSTab1.TabPicture(0) = Picture1")]
    [InlineData("Dim handle As Long\r\nhandle = Picture1")]
    public async Task Runtime_reading_the_box_as_its_picture_after_setting_nothing_refuses(string read)
    {
        const string form = """
            VERSION 5.00
            Begin VB.Form Form1
               Begin TabDlg.SSTab SSTab1
                  Width = 1200
                  Height = 600
               End
               Begin VB.PictureBox Picture1
                  Width = 1200
                  Height = 600
               End
            End
            Attribute VB_Name = "Form1"
            """;
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(form);
        await ContainerRuntimeHarness.Run(ctx, env, read + "\r\n");
        await ContainerRuntimeHarness.Run(ctx, env, "Set Picture1.Picture = Nothing\r\n");

        Func<Task> again = () => ContainerRuntimeHarness.Run(ctx, env, read.Replace("Dim handle As Long\r\n", "") + "\r\n");
        await again.Should().ThrowAsync<NotImplementedException>().WithMessage("*PictureBox.Picture*#922*");
    }

    // MDI is left out of #922. During Load a box in a Frame isn't in its form's tree yet, so it's the form that declares it that says.
    [AvaloniaTheory]
    [InlineData("Set Picture1.Picture = Nothing")]
    [InlineData("Picture1.BorderStyle = 0")]
    public async Task Runtime_changes_on_an_mdi_childs_box_in_a_frame_are_refused_during_load(string assignment)
    {
        var path = Path.Join(Path.GetTempPath(), Guid.NewGuid() + ".bmp");
        try
        {
            await File.WriteAllBytesAsync(path, Bitmap32By16(), TestContext.Current.CancellationToken);
            var run = MDIChildRuntimeTests.Run("Form1.Show", """
                Begin VB.Frame Frame1
                   Width = 2400
                   Height = 1800
                   Begin VB.PictureBox Picture1
                      AutoSize = -1
                      Width = 1200
                      Height = 600
                   End
                End
                """, form1Load: $"Set Picture1.Picture = LoadPicture({LoadPictureFileTests.Literal(path)})\r\nDebug.Print \"loaded\"\r\n{assignment}");

            run.Log.Should().Contain("loaded");
            run.Errors.Should().ContainSingle().Which.Should().BeOfType<NotImplementedException>();
        }
        finally { File.Delete(path); }
    }

    [AvaloniaTheory]
    [InlineData(1, 540, 300, ClassicBorderStyle.Sunken, 2)]
    [InlineData(0, 510, 270, ClassicBorderStyle.Thin, 1)]
    public async Task Runtime_border_style_refits_the_picture(int appearance, int width, int height,
        ClassicBorderStyle border, int inset)
    {
        var source = FormWithPictureBox($"AutoSize = -1\n      Appearance = {appearance}");
        var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn(source,
            FrxDeserializer.Read(PictureLimitTests.Record(Bitmap32By16()), source));
        var box = (VBPictureBox)ContainerRuntimeHarness.Child(canvas, "Picture1");
        AssertRuntimeSize(box, width, height);
        var picture = box.Picture;
        const string readScale = "Debug.Print Picture1.ScaleWidth & \"|\" & Picture1.ScaleHeight\r\n";

        var borderlessScale = await ContainerRuntimeHarness.Run(ctx, env, "Picture1.BorderStyle = 0\r\n" + readScale);

        box.ClientBorderStyle.Should().Be(ClassicBorderStyle.None);
        box.ClientInset.Should().Be(new Thickness(0));
        AssertRuntimeSize(box, 480, 240);
        borderlessScale.Single().Value.Should().Be("480|240");

        var borderedScale = await ContainerRuntimeHarness.Run(ctx, env, "Picture1.BorderStyle = 1\r\n" + readScale);

        box.ClientBorderStyle.Should().Be(border);
        box.ClientInset.Should().Be(new Thickness(inset));
        box.Picture.Should().BeSameAs(picture);
        AssertRuntimeSize(box, width, height);
        borderedScale.Single().Value.Should().Be("480|240");
    }

    [AvaloniaTheory]
    [InlineData("", true)]
    [InlineData("AutoSize = -1", false)]
    public async Task Runtime_border_style_refuses_without_autosize_and_a_picture(string properties, bool hasPicture)
    {
        var source = FormWithPictureBox(properties, hasPicture: hasPicture);
        var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn(source,
            hasPicture ? FrxDeserializer.Read(PictureLimitTests.Record(Bitmap32By16()), source) : null);
        var box = (VBPictureBox)ContainerRuntimeHarness.Child(canvas, "Picture1");
        Func<Task> assign = () => ContainerRuntimeHarness.Run(ctx, env, "Picture1.BorderStyle = 0\r\n");

        await assign.Should().ThrowAsync<NotImplementedException>().WithMessage("PictureBox.BorderStyle is not implemented (#7123)");
        AssertRuntimeSize(box, 1575, 1215);
    }

    [AvaloniaTheory]
    [InlineData(VBBorder.FixedSingle, VBAppearance._3D, 540, 300)]
    [InlineData(VBBorder.None, VBAppearance._3D, 480, 240)]
    [InlineData(VBBorder.FixedSingle, VBAppearance.Flat, 510, 270)]
    public void Runtime_enabling_autosize_fits_the_picture(VBBorder border, VBAppearance appearance, int width, int height)
    {
        var box = CreateBox(autoSize: false, border, appearance);
        box.PictureData = Bitmap32By16();
        AssertRuntimeSize(box, 1575, 1215);

        SetAutoSize(box, true);

        box.AutoSize.Should().BeTrue();
        AssertRuntimeSize(box, width, height);
    }

    [AvaloniaTheory]
    [InlineData(false, 540, 300)]
    [InlineData(true, 1560, 810)]
    public void Runtime_replacing_the_picture_while_autosize_is_off(bool reenable, int width, int height)
    {
        var box = CreateBox(autoSize: true);
        box.PictureData = Bitmap32By16();
        SetAutoSize(box, false);
        box.PictureData = BitmapOfSize(100, 50);
        AssertRuntimeSize(box, 540, 300);

        if (reenable)
            SetAutoSize(box, true);

        AssertRuntimeSize(box, width, height);
    }

    [AvaloniaFact]
    public void Runtime_larger_bitmap_fits_and_repeating_autosize_keeps_size()
    {
        var box = CreateBox(autoSize: true);
        box.PictureData = BitmapOfSize(100, 50);
        AssertRuntimeSize(box, 1560, 810);

        SetAutoSize(box, true);

        AssertRuntimeSize(box, 1560, 810);
    }

    [AvaloniaFact]
    public void Runtime_enabling_autosize_without_a_picture_keeps_size()
    {
        var box = CreateBox(autoSize: false);
        SetAutoSize(box, true);
        box.AutoSize.Should().BeTrue();
        AssertRuntimeSize(box, 1575, 1215);
    }

    [AvaloniaFact]
    public async Task Runtime_explicit_dimensions_and_move_hold_after_fitting()
    {
        var source = FormWithPictureBox("AutoSize = -1");
        var picture = Bitmap32By16();
        var (_, canvas, ctx, env) = ContainerRuntimeHarness.Spawn(source,
            FrxDeserializer.Read(PictureLimitTests.Record(picture), source));
        var box = (VBPictureBox)ContainerRuntimeHarness.Child(canvas, "Picture1");
        box.PictureData = picture;

        await ContainerRuntimeHarness.Run(ctx, env, "Picture1.Width = 3000\r\n");
        AssertRuntimeSize(box, 3000, 300);
        await ContainerRuntimeHarness.Run(ctx, env, "Picture1.Height = 2000\r\n");
        AssertRuntimeSize(box, 3000, 2000);
        await ContainerRuntimeHarness.Run(ctx, env, "Picture1.Move 600, 600, 1575, 1215\r\n");
        AssertRuntimeSize(box, 1575, 1215);
    }

    [AvaloniaFact]
    public void Runtime_enabling_autosize_with_a_picture_refuses_unmeasured_sizing()
    {
        var box = CreateBox(autoSize: false);
        var icon = IconFile();
        box.PictureData = icon;
        Action enable = () => AvaloniaInteroperability.TrySet(box, VBProperties.AutoSizeProperty, new Vb6Value(true));
        enable.Should().Throw<NotImplementedException>();
        box.AutoSize.Should().BeFalse();
        box.PictureData.Should().BeSameAs(icon);
        AssertRuntimeSize(box, 1575, 1215);
    }

    [AvaloniaTheory]
    [InlineData("", 540, 300)]
    [InlineData("BorderStyle = 0", 480, 240)]
    [InlineData("Appearance = 0\n      Align = 0", 510, 270)]
    public void Loading_autosize_fits_the_picture_in_the_model_and_next_save(string properties, int width, int height)
    {
        var form = LoadForm(FormWithPictureBox($"AutoSize = -1\n      {properties}"), Bitmap32By16());
        AssertLoadedAndSavedSize(form, width, height);
    }

    [AvaloniaTheory]
    [InlineData("", false, false)]
    [InlineData("AutoSize = -1", true, false)]
    [InlineData("AutoSize = -1\n      Align = 1", false, false)]
    [InlineData("AutoSize = -1", false, true)]
    public void Loading_unfitted_picture_boxes_keeps_the_saved_size(string properties, bool icon, bool inFrame)
    {
        var form = LoadForm(FormWithPictureBox(properties, inFrame), icon ? IconFile() : Bitmap32By16());
        AssertLoadedAndSavedSize(form, 1575, 1215);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Designer_still_refuses_a_flat_border_or_gif(bool flatBorder)
    {
        var instance = new ComponentInstance(PictureBoxComponentClass.Instance, "Picture1");
        instance.SetProperty(VBProperties.AutoSizeProperty, true);
        if (flatBorder) instance.SetProperty(VBProperties.AppearanceProperty, VBAppearance.Flat);
        instance.SetProperty(VBProperties.PictureProperty,
            flatBorder ? Bitmap32By16() : PictureLimitTests.Gif(32, 16, 32, 16));

        Action assign = () => PictureBoxComponentClass.Instance.ApplyDesignerConsequences(instance, VBProperties.PictureProperty);
        assign.Should().Throw<NotImplementedException>().WithMessage(flatBorder ? "*flat border*#922*" : "*non-bitmap*#922*");
    }

    private static VBPictureBox CreateBox(bool autoSize, VBBorder border = VBBorder.FixedSingle,
        VBAppearance appearance = VBAppearance._3D)
    {
        var instance = new ComponentInstance(PictureBoxComponentClass.Instance, "Picture1");
        instance.SetProperty(VBProperties.AutoSizeProperty, autoSize);
        instance.SetProperty(VBProperties.BorderStyleProperty, border);
        instance.SetProperty(VBProperties.AppearanceProperty, appearance);
        var box = (VBPictureBox)PictureBoxComponentClass.Instance.Instantiate(instance);
        box.Width = 105;
        box.Height = 81;
        return box;
    }

    private static void SetAutoSize(VBPictureBox box, bool value) =>
        AvaloniaInteroperability.TrySet(box, VBProperties.AutoSizeProperty, new Vb6Value(value)).Should().BeTrue();

    private static void AssertRuntimeSize(VBPictureBox box, int width, int height)
    {
        AvaloniaInteroperability.TryGet(box, VBProperties.WidthProperty, out var readWidth).Should().BeTrue();
        AvaloniaInteroperability.TryGet(box, VBProperties.HeightProperty, out var readHeight).Should().BeTrue();
        readWidth.Value.Should().Be((float)width);
        readHeight.Value.Should().Be((float)height);
    }

    private static string FormWithPictureBox(string properties, bool inFrame = false, bool hasPicture = true) => $"""
        VERSION 5.00
        Begin VB.Form Form1
           {(inFrame ? "Begin VB.Frame Frame1" : "")}
           Begin VB.PictureBox Picture1
              Width           =   1575
              Height          =   1215
              {(hasPicture ? """Picture         =   "Form1.frx":0000""" : "")}
              {properties}
           End
           {(inFrame ? "End" : "")}
        End
        Attribute VB_Name = "Form1"
        """;

    private static FormDefinition LoadForm(string source, byte[] picture) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source,
            Substitute.For<IDeserializeErrorSink>(), FrxDeserializer.Read(PictureLimitTests.Record(picture), source))!;

    private static void AssertLoadedAndSavedSize(FormDefinition form, int width, int height)
    {
        var instance = form.Components.Single(component => component.BaseClass is PictureBoxComponentClass);
        instance.GetPropertyOrDefault(VBProperties.PictureProperty).Should().NotBeNull();
        instance.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(width / 15d);
        instance.GetPropertyOrDefault(VBProperties.HeightProperty).Should().Be(height / 15d);
        var saved = new FormSerializer().Serialize(form, "Form1.frm").frmText;
        saved.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim())
            .Should().Contain($"Width           =   {width}")
            .And.Contain($"Height          =   {height}");
    }

    private static byte[] IconFile() => File.ReadAllBytes(Path.Combine(RepoTree.Root(), "IDE",
        "HexIDE.Runtime.Integration.Tests", "TestData", "SavePicture", "x.ico"));


    internal static byte[] Bitmap() => BitmapOfSize(40, 30);

    internal static byte[] Bitmap32By16() => BitmapOfSize(32, 16);

    private static byte[] BitmapOfSize(int width, int height)
    {
        var bodyLength = ((width * 3 + 3) & ~3) * height;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)'B'); writer.Write((byte)'M'); writer.Write(54 + bodyLength);
        writer.Write(0); writer.Write(54); writer.Write(40);
        writer.Write(width); writer.Write(height); writer.Write((short)1); writer.Write((short)24);
        writer.Write(new byte[24 + bodyLength]);
        return stream.ToArray();
    }
}
