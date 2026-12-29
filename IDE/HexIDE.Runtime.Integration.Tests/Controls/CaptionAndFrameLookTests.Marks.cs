using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Classic.Avalonia.Theme;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Integration.Tests.Controls;

// A CheckBox and an OptionButton with Style 1, and with Alignment 1 (#8902). VB6 SP6's pixels are in the oracle's page on them.
public partial class CaptionAndFrameLookTests
{
    private static readonly string[] Up = ["......", ".lllll", ".l    ", ".l    ", ".l    "];
    private static readonly string[] UpCorner = ["   sd", "   sd", "ssssd", "ddddd"];
    private static readonly string[] Down = ["dddddd", "dsssss", "ds    ", "ds    ", "ds    "];
    private static readonly string[] On = ["dddddd", "dsssss", "ds. . ", "ds . .", "ds. . "];
    private static readonly string[] OnCorner = [" . l.", ". .l.", "llll.", "....."];

    [AvaloniaTheory]
    [InlineData("CheckBox", "Value = 0", false)]
    [InlineData("CheckBox", "Value = 1", true)]
    [InlineData("CheckBox", "Value = 2", false)]
    [InlineData("CheckBox", "Value = 0: Enabled = 0", false)]
    [InlineData("CheckBox", "Value = 1: Enabled = 0", true)]
    [InlineData("CheckBox", "Value = 1: Appearance = 0", true)]
    [InlineData("OptionButton", "Value = 0", false)]
    [InlineData("OptionButton", "Value = -1", true)]
    [InlineData("OptionButton", "Value = 0: Appearance = 0", false)]
    public void Style_1_is_a_button_that_stays_down(string kind, string properties, bool on) => Show(kind, 97, 33, "Style = 1: Caption = \"Save\": " + properties, look =>
    {
        look.Map(0, 0, 6, 5).Should().Equal(on ? On : Up);
        look.Map(92, 29, 5, 4).Should().Equal(on ? OnCorner : UpCorner);
    });

    [AvaloniaTheory]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    public void Style_1_goes_down_under_the_mouse_and_stays_when_its_on(string kind) => Show(kind, 97, 33, "Style = 1: Caption = \"Save\": Value = 0", look =>
    {
        look.Window.MouseDown(new Point(50, 25), MouseButton.Left);
        // Below that the dotted line begins, since the mouse gives it the focus.
        look.Picture().Map(0, 0, 6, 4).Should().Equal(Down[..4]);
        look.Window.MouseUp(new Point(50, 25), MouseButton.Left);
        look.Picture().Map(0, 0, 6, 4).Should().Equal(On[..4]);
    });

    [AvaloniaTheory]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    public void An_ordinary_mark_is_grey_inside_while_its_held(string kind) => Show(kind, 97, 17, "Caption = \"Save\": Value = 0", look =>
    {
        look.Window.MouseDown(new Point(50, 15), MouseButton.Left);
        look.Picture().Map(4, 6, 6, 4).Should().OnlyContain(row => row == "      ");
        look.Window.MouseUp(new Point(50, 15), MouseButton.Left);
        look.Picture().Map(4, 6, 6, 4).Should().OnlyContain(row => row.Contains('.'), "it's white again");
    });

    // The line is 13 pixels high in the default font, with the letters' feet 11 down. It's a pixel lower while the button is down.
    [AvaloniaTheory]
    [InlineData(12, 1)]
    [InlineData(17, 3)]
    [InlineData(24, 6)]
    [InlineData(25, 7)]
    [InlineData(26, 7)]
    [InlineData(40, 14)]
    public void Style_1_places_its_caption(int height, int top) => Show("CheckBox", 61, height, "Style = 1: Caption = \"Save\": Value = 1", look =>
    {
        var text = look.Find<VBCheckBox>().GetVisualDescendants().OfType<TextBlock>().Single();
        var width = text.DesiredSize.Width;
        var place = text.TranslatePoint(new Point(0, text.TextLayout.Baseline), look.Find<VBCheckBox>())!.Value;
        place.X.Should().Be(Math.Truncate((61 - width) / 2) + 1);
        place.Y.Should().BeApproximately(top + 11, 0.5);
    });

    [AvaloniaFact]
    public void A_disabled_caption_with_Style_1_is_plain_grey() => Show("CheckBox", 97, 33, "Style = 1: Caption = \"Ab\": Enabled = 0: ForeColor = &H000000FF&", look =>
        Caption(look.Find<VBCheckBox>()).Should().Be((Color.FromUInt32(0xFF6D6D6D), (Color?)null)));

    [AvaloniaTheory]
    [InlineData("CheckBox", "Alignment = 1", "", 84)]
    [InlineData("CheckBox", "Alignment = 1: Appearance = 0", "", 84)]
    [InlineData("CheckBox", "Alignment = 0", "c.Alignment = 1", 84)]
    [InlineData("OptionButton", "Alignment = 1", "", 85)]
    [InlineData("OptionButton", "Alignment = 0", "c.Alignment = 1", 85)]
    public void Alignment_1_puts_the_mark_on_the_right(string kind, string properties, string load, int mark) => Show(kind, 97, 33, "Caption = \"Save\": " + properties, look =>
    {
        var control = (ContentControl)look.Window.GetVisualDescendants().OfType<Control>().First(c => c is VBCheckBox or VBOptionButton);
        control.GetVisualDescendants().OfType<ClassicBorderDecorator>().Single().TranslatePoint(default, control).Should().Be(new Point(mark, 10));
        control.GetVisualDescendants().OfType<TextBlock>().Single().TranslatePoint(default, control)!.Value.X.Should().Be(2);
    }, load);

    [AvaloniaTheory]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    public void Alignment_and_Style_in_code(string kind) => Show(kind, 97, 33, "Caption = \"\"", look =>
        ((ContentControl)look.Window.GetVisualDescendants().OfType<Control>().First(c => c is VBCheckBox or VBOptionButton)).Content
            .Should().Be("0 Integer, 380 1, 382 0"), """
        Dim o As Object, s As String: Set o = c: On Error Resume Next
        s = o.Alignment & " " & TypeName(o.Alignment)
        o.Alignment = "1": o.Alignment = 2: s = s & ", " & Err.Number & " " & o.Alignment
        Err.Clear: o.Style = 1: c.Caption = s & ", " & Err.Number & " " & o.Style
        """);
}
