using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace HexIDE.Integration.Tests.Controls;

public sealed class DisabledCaptionTests
{
    private static readonly Color GrayText = Color.Parse("#808080");

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisabledCaptionUsesGrayText(bool radioButton)
    {
        ContentControl disabled = radioButton ? new RadioButton() : new CheckBox();
        ContentControl enabled = radioButton ? new RadioButton() : new CheckBox();
        disabled.Content = "Disabled";
        disabled.IsEnabled = false;
        enabled.Content = "Enabled";
        var window = new Window { Content = new StackPanel { Children = { disabled, enabled } } };
        try
        {
            window.Show();
            window.UpdateLayout();

            CaptionColor(disabled).Should().Be(GrayText);
            CaptionColor(enabled).Should().NotBe(GrayText);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CaptionFollowsEnabledStateAfterShowing()
    {
        var checkBox = new CheckBox { Content = "Hide this member" };
        var window = new Window { Content = checkBox };
        try
        {
            window.Show();
            window.UpdateLayout();
            var enabledColor = CaptionColor(checkBox);
            enabledColor.Should().NotBe(GrayText);

            checkBox.IsEnabled = false;
            window.UpdateLayout();
            CaptionColor(checkBox).Should().Be(GrayText);

            checkBox.IsEnabled = true;
            window.UpdateLayout();
            CaptionColor(checkBox).Should().Be(enabledColor);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void DisabledAncestorGreysCaption()
    {
        var checkBox = new CheckBox { Content = "User Interface Default" };
        var panel = new StackPanel { IsEnabled = false, Children = { checkBox } };
        var window = new Window { Content = panel };
        try
        {
            window.Show();
            window.UpdateLayout();

            checkBox.IsEnabled.Should().BeTrue();
            checkBox.IsEffectivelyEnabled.Should().BeFalse();
            CaptionColor(checkBox).Should().Be(GrayText);
        }
        finally { window.Close(); }
    }

    private static Color CaptionColor(ContentControl control)
    {
        var presenter = control.GetVisualDescendants().OfType<ContentPresenter>()
            .Single(p => p.Name == "PART_ContentPresenter");
        var caption = presenter.GetVisualDescendants().OfType<TextBlock>().Single();
        return caption.Foreground.Should().BeAssignableTo<ISolidColorBrush>().Which.Color;
    }
}
