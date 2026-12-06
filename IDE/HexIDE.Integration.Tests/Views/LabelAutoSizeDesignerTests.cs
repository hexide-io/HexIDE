using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Integration.Tests.Views;

public class LabelAutoSizeDesignerTests
{
    private const string LongerCaption = "Hello, world, a longer caption";
    private static readonly Rect SavedBounds = new(40, 40, 200, 1000.0 / VBScaleModeExtensions.PixelToTwips);

    // Measured in docs/vb6-fidelity-oracle/autosize-on-a-label-and-a-picturebox.md (#922).
    [AvaloniaTheory]
    [InlineData(VBTextAlignment.LeftJustify)]
    [InlineData(VBTextAlignment.RightJustify)]
    public void Properties_caption_edit_resizes_and_undo_restores_caption_and_bounds(VBTextAlignment alignment)
    {
        var label = CreateLabel(autoSize: true);
        label.SetProperty(AlignmentProperty, alignment);
        using var designer = OpenDesigner(label, out var properties);
        var runtimeLabel = CreateRuntimeLabel(label);
        LabelAutoSize.Caption(runtimeLabel, LongerCaption);

        Row(properties, CaptionProperty).Value = LongerCaption;

        label.GetPropertyOrDefault(CaptionProperty).Should().Be(LongerCaption);
        Bounds(label).Should().Be(new Rect(Canvas.GetLeft(runtimeLabel), SavedBounds.Y, runtimeLabel.Width, runtimeLabel.Height));
        if (alignment == VBTextAlignment.LeftJustify)
            Bounds(label).X.Should().Be(SavedBounds.X);
        else
            Bounds(label).Right.Should().Be(SavedBounds.Right);
        designer.CanUndo.Should().BeTrue();

        designer.UndoStack.Undo();

        label.GetPropertyOrDefault(CaptionProperty).Should().Be("Hello");
        Bounds(label).Should().Be(SavedBounds);
        designer.CanUndo.Should().BeFalse();
    }

    [AvaloniaFact]
    public void Properties_enabling_autosize_resizes_and_undo_restores_autosize_and_bounds()
    {
        var label = CreateLabel(autoSize: false);
        using var designer = OpenDesigner(label, out var properties);
        var runtimeLabel = CreateRuntimeLabel(label);
        LabelAutoSize.Set(runtimeLabel, true);

        Row(properties, AutoSizeProperty).Value = true;

        label.GetPropertyOrDefault(AutoSizeProperty).Should().BeTrue();
        Bounds(label).Should().Be(new Rect(SavedBounds.Position, new Size(runtimeLabel.Width, runtimeLabel.Height)));
        designer.CanUndo.Should().BeTrue();

        designer.UndoStack.Undo();

        label.GetPropertyOrDefault(AutoSizeProperty).Should().BeFalse();
        Bounds(label).Should().Be(SavedBounds);
        designer.CanUndo.Should().BeFalse();
    }

    [AvaloniaFact]
    public void Properties_caption_edit_with_autosize_off_keeps_saved_size()
    {
        var label = CreateLabel(autoSize: false);
        using var designer = OpenDesigner(label, out var properties);

        Row(properties, CaptionProperty).Value = LongerCaption;

        label.GetPropertyOrDefault(CaptionProperty).Should().Be(LongerCaption);
        Bounds(label).Should().Be(SavedBounds);
    }

    [AvaloniaFact]
    public void Opening_designer_with_autosize_on_keeps_saved_size()
    {
        var label = CreateLabel(autoSize: true);
        using var designer = OpenDesigner(label, out _);

        Bounds(label).Should().Be(SavedBounds);
        designer.CanUndo.Should().BeFalse();
    }

    [AvaloniaFact]
    public void Properties_enabling_autosize_for_unmeasured_wrapped_caption_refuses_edit()
    {
        var label = CreateLabel(autoSize: false)
            .SetProperty(WordWrapProperty, true)
            .SetProperty(CaptionProperty, "\n");
        var windows = Substitute.For<IWindowManager>();
        using var designer = OpenDesigner(label, out var properties, windows);
        var row = Row(properties, AutoSizeProperty);

        row.Value = true;

        _ = windows.Received(1).MessageBox("This feature is not yet implemented", icon: MessageBoxIcon.Error);
        row.Value.Should().Be(false);
        label.GetPropertyOrDefault(AutoSizeProperty).Should().BeFalse();
        Bounds(label).Should().Be(SavedBounds);
        designer.CanUndo.Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData(true, 137, 13, 2055, 195)]
    [InlineData(false, 24, 13, 360, 195)]
    public void Windows_measured_designer_size(bool editCaption, int width, int height, int widthTwips, int heightTwips)
    {
        if (!OperatingSystem.IsWindows()) throw Xunit.Sdk.SkipException.ForSkip("Requires Windows GDI and the measured fonts");
        var label = CreateLabel(autoSize: editCaption);
        using var designer = OpenDesigner(label, out var properties);

        if (editCaption)
            Row(properties, CaptionProperty).Value = LongerCaption;
        else
            Row(properties, AutoSizeProperty).Value = true;

        Bounds(label).Size.Should().Be(new Size(width, height));
        Row(properties, WidthProperty).Value.Should().Be((double)widthTwips);
        Row(properties, HeightProperty).Value.Should().Be((double)heightTwips);
    }

    [AvaloniaFact]
    public void Preview_caption_change_keeps_saved_size()
    {
        var control = (VBLabel)LabelComponentClass.Instance.Instantiate(CreateLabel(autoSize: true));
        // The preview's own Text handler must not resize it either.
        control.Width = 200;
        control.Height = 60;
        control.Text = "A longer caption";
        control.Width.Should().Be(200);
        control.Height.Should().Be(60);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Preview_property_change_keeps_saved_size(bool changeWordWrap)
    {
        var label = new ComponentInstance(LabelComponentClass.Instance, "Label1");
        label.SetProperty(VBProperties.AutoSizeProperty, true);
        label.SetProperty(VBProperties.CaptionProperty, "Hello");
        var control = (VBLabel)LabelComponentClass.Instance.Instantiate(label);
        control.Width = 200;
        control.Height = 60;

        if (changeWordWrap)
            control.WordWrap = true;
        else
            control.BorderStyle = VBBorder.FixedSingle;

        control.Width.Should().Be(200);
        control.Height.Should().Be(60);
    }

    private static ComponentInstance CreateLabel(bool autoSize) => new ComponentInstance(LabelComponentClass.Instance, "Label1")
        .SetProperty(AutoSizeProperty, autoSize)
        .SetProperty(CaptionProperty, "Hello")
        .SetProperty(LeftProperty, SavedBounds.X)
        .SetProperty(TopProperty, SavedBounds.Y)
        .SetProperty(WidthProperty, SavedBounds.Width)
        .SetProperty(HeightProperty, SavedBounds.Height);

    private static Rect Bounds(ComponentInstance label) => new(label.GetPropertyOrDefault(LeftProperty),
        label.GetPropertyOrDefault(TopProperty), label.GetPropertyOrDefault(WidthProperty), label.GetPropertyOrDefault(HeightProperty));

    private static VBLabel CreateRuntimeLabel(ComponentInstance label)
    {
        var control = (VBLabel)LabelComponentClass.Instance.Instantiate(label);
        Canvas.SetLeft(control, SavedBounds.X);
        Canvas.SetTop(control, SavedBounds.Y);
        control.Width = SavedBounds.Width;
        control.Height = SavedBounds.Height;
        return control;
    }

    private static FormEditViewModel OpenDesigner(ComponentInstance label, out PropertiesToolViewModel properties,
        IWindowManager? windows = null)
    {
        var form = new FormDefinition(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1");
        form.UpdateComponents([..form.Components, label]);
        var bus = new EventBus();
        var loc = Substitute.For<ILocalizationService>();
        loc.GetString("Str.Shell.NotImplemented").Returns("This feature is not yet implemented");
        var designer = new FormEditViewModel(null!, bus, null!, null!, null!, null!, loc).Initialize(form);
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(designer);
        properties = new PropertiesToolViewModel(dock, bus, windows ?? Substitute.For<IWindowManager>(), loc);
        designer.SelectedComponent = designer.AllComponents.Single(component => component.Instance == label);
        return designer;
    }

    private static PropertyViewModel Row(PropertiesToolViewModel properties, PropertyClass property) =>
        properties.Properties.OfType<PropertyViewModel>().Single(row => row.PropertyClass == property);
}
