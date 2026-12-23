using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class LabelAutoSizeDesignerTests
{
    private static readonly Rect SavedBounds = new(40, 40, 200, 1000.0 / VBScaleModeExtensions.PixelToTwips);

    // #921, oracle PR #5225: fixed-size Labels wrap in the designer too.
    [AvaloniaFact]
    public void Fixed_size_designer_preview_wraps_with_WordWrap_off()
    {
        var label = new ComponentInstance(LabelComponentClass.Instance, "Label2");
        label.SetProperty(VBProperties.CaptionProperty, "This caption is wider than its label");
        label.SetProperty(VBProperties.WidthProperty, 100.0);
        label.SetProperty(VBProperties.HeightProperty, 41.0);
        label.SetProperty(VBProperties.BorderStyleProperty, HexIDE.Runtime.BuiltinTypes.VBBorder.FixedSingle);
        label.SetProperty(VBProperties.AutoSizeProperty, false);
        label.SetProperty(VBProperties.WordWrapProperty, false);
        var control = (VBLabel)LabelComponentClass.Instance.Instantiate(label);
        control.Width = label.GetPropertyOrDefault(WidthProperty);
        control.Height = label.GetPropertyOrDefault(HeightProperty);
        var window = new Window();
        window.Content = control;
        try
        {
            window.Show();
            window.UpdateLayout();
            var text = control.GetVisualDescendants().OfType<TextBlock>().Single();
            text.TextWrapping.Should().Be(TextWrapping.NoWrap);
            text.TextLayout.TextLines.Count.Should().Be(2);
        }
        finally { window.Close(); }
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
}
