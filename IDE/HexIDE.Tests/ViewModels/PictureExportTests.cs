using System.Buffers.Binary;
using Avalonia.Platform.Storage;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;
using HexIDE.Imaging;

namespace HexIDE.Tests.ViewModels;

public class PictureExportTests
{
    private static byte[] Record(byte[] payload)
    {
        var bytes = new byte[payload.Length + 12];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, payload.Length + 8);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), 0x746c);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), payload.Length);
        payload.CopyTo(bytes, 12);
        return bytes;
    }

    private static PropertyViewModel Row(IWindowManager windows, PropertyClass property, object? bytes) =>
        new(new PropertiesToolViewModel(Substitute.For<IDocumentDockService>(), Substitute.For<IEventBus>(),
            windows, Substitute.For<ILocalizationService>()), property, bytes);

    // VB6 SP6, #2715 and #2872:
    // docs/vb6-fidelity-oracle/a-picture-in-the-properties-window-and-the-save-and-the-designers-caption-icon.md
    [Theory]
    [InlineData(null, "(None)")]
    [InlineData("424D", "(Bitmap)")]
    [InlineData("00000100", "(Icon)")]
    [InlineData("474946383961", "(Bitmap)")]
    [InlineData("FFD8FFE0", "(Bitmap)")]
    [InlineData("0100000000000000000000000000000000000000000000000000000000000000000000000000000020454D46", "(Metafile)")]
    [InlineData("00000200", "System.Byte[]")]
    [InlineData("D7CDC69A", "System.Byte[]")]
    [InlineData("01000000", "System.Byte[]")]
    public void Picture_row_shows_the_measured_kind(string? signature, string expected)
    {
        var value = signature == null ? null : Record(Convert.FromHexString(signature));
        PropertiesToolViewModel.FormatPictureValue(value).Should().Be(expected);
    }

    [StandInProjectFormat]
    [AvaloniaFact]
    public void Clearing_a_picture_is_one_undoable_edit()
    {
        var form = StandInForms.CreateProjectWithForm("Project1").Forms[0];
        var picture = new ComponentInstance(PictureHolderClass.Instance, "Picture1");
        form.UpdateComponents([..form.Components, picture]);
        var property = VBProperties.PictureProperty;
        var record = Record([0x42, 0x4d]);
        picture.SetUntypedProperty(property, record);

        var bus = new EventBus();
        var loc = Substitute.For<ILocalizationService>();
        using var designer = new FormEditViewModel(null!, bus, null!, null!, null!, null!, loc).Initialize(form);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(designer);
        var grid = new PropertiesToolViewModel(dock, bus, Substitute.For<IWindowManager>(), loc);
        designer.SelectedComponent = designer.AllComponents.Single(c => c.Instance == picture);
        var row = grid.Properties.OfType<PropertyViewModel>().Single(p => p.PropertyClass == property);

        row.ClearPicture();
        row.Value.Should().BeNull();
        picture.GetBoxedPropertyOrDefault(property).Should().BeNull();
        designer.CanUndo.Should().BeTrue();

        designer.UndoStack.Undo();
        row.Value.Should().BeSameAs(record);
        picture.GetBoxedPropertyOrDefault(property).Should().BeSameAs(record);
        designer.CanUndo.Should().BeFalse();

        designer.UndoStack.Redo();
        row.Value.Should().BeNull();
        picture.GetBoxedPropertyOrDefault(property).Should().BeNull();
    }

    [Theory]
    [InlineData("FFD8FF", "jpg")]
    [InlineData("474946383761", "gif")]
    [InlineData("474946383961", "gif")]
    public async Task JpegAndGifExportUseTheirContentExtension(string signature, string extension)
    {
        var windows = Substitute.For<IWindowManager>();
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns((string?)null);
        var row = Row(windows, VBProperties.PictureProperty, Record(Convert.FromHexString(signature)));
        await row.ExportPictureCommand.ExecuteAsync(null);
        await windows.Received(1).SaveFilePickerAsync(Arg.Is<FilePickerSaveOptions>(options =>
            options.DefaultExtension == extension && options.SuggestedFileName == "Picture." + extension));
    }

    [Theory]
    [InlineData("Picture")]
    [InlineData("Icon")]
    [InlineData("MouseIcon")]
    [InlineData("DragIcon")]
    [InlineData("DownPicture")]
    [InlineData("DisabledPicture")]
    public async Task ExportWritesOnlyThePayloadAndLeavesTheRecordUntouched(string name)
    {
        byte[] payload = [0, 0, 1, 0, 42, 99];
        var bytes = Record(payload);
        var before = bytes.ToArray();
        var property = name switch
        {
            "Icon" => VBProperties.IconProperty,
            "MouseIcon" => VBProperties.MouseIconProperty,
            "DragIcon" => VBProperties.DragIconProperty,
            "DownPicture" => ButtonPictureProperties.DownPictureProperty,
            "DisabledPicture" => ButtonPictureProperties.DisabledPictureProperty,
            _ => VBProperties.PictureProperty,
        };
        var windows = Substitute.For<IWindowManager>();
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".ico");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(path);
        try
        {
            var row = Row(windows, property, bytes);
            row.CanExportPicture.Should().BeTrue();
            await row.ExportPictureCommand.ExecuteAsync(null);
            File.ReadAllBytes(path).Should().Equal(payload);
            bytes.Should().Equal(before);
            row.Value.Should().BeSameAs(bytes);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(MessageBoxResult.Yes)]
    [InlineData(MessageBoxResult.No)]
    [InlineData(MessageBoxResult.Cancel)]
    public async Task ExistingDestinationRequiresExplicitConsent(MessageBoxResult answer)
    {
        var windows = Substitute.For<IWindowManager>();
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString("Str.Tool.Properties.ReplacePicture").Returns("{0} already exists. Do you want to replace it?");
        localization.GetString("Str.Tool.Properties.ExportPictureTitle").Returns("Export Picture");
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".ico");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(path);
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string>(), MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, layout: MessageBoxLayout.SecondButtonDefault).Returns(answer);
        try
        {
            File.WriteAllBytes(path, [99]);
            var parent = new PropertiesToolViewModel(Substitute.For<IDocumentDockService>(),
                Substitute.For<IEventBus>(), windows, localization);
            await parent.ExportPictureAsync(VBProperties.PictureProperty, Record([42]));
            File.ReadAllBytes(path).Should().Equal(answer == MessageBoxResult.Yes ? new byte[] { 42 } : [99]);
            await windows.Received(1).MessageBox($"{path} already exists. Do you want to replace it?",
                "Export Picture", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, layout: MessageBoxLayout.SecondButtonDefault);
            localization.Received(1).GetString("Str.Tool.Properties.ReplacePicture");
            localization.Received(1).GetString("Str.Tool.Properties.ExportPictureTitle");
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task CancelWritesNothing()
    {
        var windows = Substitute.For<IWindowManager>();
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns((string?)null);
        var row = Row(windows, VBProperties.PictureProperty, Record([42]));
        await row.ExportPictureCommand.ExecuteAsync(null);
        await windows.Received(1).SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>());
        await windows.DidNotReceiveWithAnyArgs().MessageBox(default!);
    }

    [Fact]
    public async Task WriteFailureIsReported()
    {
        var windows = Substitute.For<IWindowManager>();
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(Path.GetTempPath());
        var row = Row(windows, VBProperties.PictureProperty, Record([42]));
        await row.ExportPictureCommand.ExecuteAsync(null);
        await windows.ReceivedWithAnyArgs(1).MessageBox(default!);
    }

    [Fact]
    public async Task OpaqueAndEmptyValuesDoNotOpenAPicker()
    {
        var windows = Substitute.For<IWindowManager>();
        var changing = Row(windows, VBProperties.PictureProperty, Record([42]));
        changing.CanExportPicture.Should().BeTrue();
        changing.UpdateValueNoRaise(null);
        changing.CanExportPicture.Should().BeFalse();
        changing.ExportPictureCommand.CanExecute(null).Should().BeFalse();
        foreach (var value in new object?[] { null, Array.Empty<byte>(), new byte[] { 42 }, Record([]), Record([42])[4..] })
        {
            var row = Row(windows, VBProperties.PictureProperty, value);
            row.CanExportPicture.Should().BeFalse();
            await row.ExportPictureCommand.ExecuteAsync(null);
        }
        var malformed = Record([42]);
        malformed[8] = 2;
        var malformedRow = Row(windows, VBProperties.PictureProperty, malformed);
        malformedRow.CanExportPicture.Should().BeFalse();
        await malformedRow.ExportPictureCommand.ExecuteAsync(null);
        var other = Row(windows, VBProperties.CaptionProperty, Record([42]));
        other.CanExportPicture.Should().BeFalse();
        await other.ExportPictureCommand.ExecuteAsync(null);
        await windows.DidNotReceiveWithAnyArgs().SaveFilePickerAsync(default!);
    }

    [AvaloniaFact]
    public void FramedPictureBoxImageDecodes()
    {
        // A 1x1 BMP, carried inside the two measured framing layers.
        byte[] bmp = new byte[58];
        bmp[0] = (byte)'B'; bmp[1] = (byte)'M'; bmp[2] = 58; bmp[10] = 54;
        bmp[14] = 40; bmp[18] = 1; bmp[22] = 1; bmp[26] = 1; bmp[28] = 24;
        using var raw = FrxImageHelper.TryDecodeToAvaloniaBitmap(bmp);
        raw.Should().NotBeNull();
        using var framed = FrxImageHelper.TryDecodeToAvaloniaBitmap(Record(bmp));
        framed.Should().NotBeNull();
        framed!.PixelSize.Should().Be(raw!.PixelSize);
    }

    // A control whose one property is Picture, in place of the provider's PictureBoxComponentClass (#3663).
    private sealed class PictureHolderClass : IComponentClass
    {
        public static readonly PictureHolderClass Instance = new();
        public string Name => "PictureBox";
        public string VBTypeName => "VB.PictureBox";
        public string ClassName => "PictureBox";
        public ComponentRole Role => ComponentRole.Control;
        public bool IsVisual => true;
        public IReadOnlyList<PropertyClass> Properties { get; } = [VBProperties.PictureProperty];
        public IReadOnlyDictionary<string, PropertyClass> PropertiesByName { get; } =
            new Dictionary<string, PropertyClass>(StringComparer.OrdinalIgnoreCase) { [VBProperties.PictureProperty.Name] = VBProperties.PictureProperty };
        public IReadOnlyList<EventClass> Events => [];
        public IReadOnlyList<PropertyChange> ApplyDesignerConsequences(ComponentInstance instance, PropertyClass property) => [];
    }
}
