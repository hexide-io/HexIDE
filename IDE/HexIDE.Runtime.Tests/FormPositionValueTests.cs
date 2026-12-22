using System.Globalization;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// #4988, oracle PRs #5161 and #5916: runtime read-back and VB6 IDE save measurements.
public class FormPositionValueTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string LeftLine = "      Left            =   3.4999999  'source";
    private const string WidthLine = "      Width           =   1215.5";
    private const string HeightLine = "      Height          =   480";
    private const string ClientSize = "   ClientHeight    =   3015\r\n   ClientWidth     =   4560\r\n"
        + "   ScaleHeight     =   3015\r\n   ScaleWidth      =   4560\r\n";
    private const string Source = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n" + ClientSize + "   Begin VB.CommandButton Command1 \r\n"
        + HeightLine + "\r\n" + LeftLine + "\r\n" + WidthLine + "\r\n   End\r\nEnd\r\n";

    private static FormDefinition Load(string source) => new FormDeserializer().Deserialize(
        new ProjectDefinition(VBProjectType.EXE, "P"), source, new NullSink())!;

    [Fact]
    public void Unchanged_fractional_positions_save_byte_for_byte()
    {
        var form = Load(Source);

        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Be(Source);
    }

    [Theory]
    [InlineData(120, "120")]
    [InlineData(100.5, "100")]
    // Rounded to 100006, a whole twip, so it takes the exponent form (#6141).
    [InlineData(100005.5, "1.00006e5")]
    public void An_edited_position_saves_whole_twips_and_keeps_the_other_source_line(double edited, string saved)
    {
        var form = Load(Source);
        form.Components[1].SetProperty(VBProperties.LeftProperty, edited / VBScaleModeExtensions.PixelToTwips);

        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should()
            .Be(Source.Replace(LeftLine, $"      Left            =   {saved}"));
    }

    // The six measured rows are from https://github.com/hexide-io/HexIDE/pull/6133.
    // Fractional twips and values needing more than six digits keep their text (#6141).
    [Theory]
    [InlineData(99990, "99990")]
    [InlineData(100005, "1.00005e5")]
    [InlineData(200010, "2.00010e5")]
    [InlineData(-100005, "-1.00005e5")]
    [InlineData(245745, "2.45745e5")]
    [InlineData(-245760, "-2.45760e5")]
    [InlineData(1000000, "1000000")]
    [InlineData(1234567, "1234567")]
    [InlineData(100005.5, "100005.5")]
    public void A_changed_control_position_saves_in_exponent_form_only_for_six_digit_whole_twips(double twips, string saved)
    {
        var form = Load(Source.Replace(LeftLine + "\r\n", ""));
        form.Components[1].SetProperty(VBProperties.LeftProperty, twips / VBScaleModeExtensions.PixelToTwips);

        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should()
            .Be(Source.Replace(LeftLine, $"      Left            =   {saved}"));
    }

    [Fact]
    public async Task An_exponent_position_uses_a_dot_under_de_DE()
    {
        var form = Load(Source);
        form.Components[1].SetProperty(VBProperties.LeftProperty, 245745d / VBScaleModeExtensions.PixelToTwips);

        var saved = await Task.Run(() =>
        {
            var thread = Thread.CurrentThread;
            var previous = thread.CurrentCulture;
            try
            {
                thread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                return new FormSerializer().Serialize(form, "Form1.frm").frmText;
            }
            finally
            {
                thread.CurrentCulture = previous;
            }
        }, TestContext.Current.CancellationToken);

        saved.Should().Be(Source.Replace(LeftLine, "      Left            =   2.45745e5"));
    }

    [Fact]
    public void An_exponent_position_loads_as_twips_and_saves_verbatim_until_moved()
    {
        var source = Source.Replace(LeftLine, "      Left = 1.00005e5");
        var form = Load(source);
        var button = form.Components[1];
        var serializer = new FormSerializer();

        button.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(100005d / VBScaleModeExtensions.PixelToTwips);
        serializer.Serialize(form, "Form1.frm").frmText.Should().Be(source);

        button.SetProperty(VBProperties.LeftProperty, 100006d / VBScaleModeExtensions.PixelToTwips);

        serializer.Serialize(form, "Form1.frm").frmText.Should()
            .Be(Source.Replace(LeftLine, "      Left            =   1.00006e5"));
    }

    [Fact]
    public void A_PictureBox_size_is_whole_twips_in_the_model()
    {
        // #5162 / oracle PR #5297: the PictureBox itself sits in the twips form.
        var form = Load(Source.Replace("VB.CommandButton", "VB.PictureBox")
            .Replace(WidthLine, "      Width           =   3082.5")
            .Replace(HeightLine, "      Height          =   3097.5"));

        var picture = form.Components[1];
        picture.GetPropertyOrDefault(VBProperties.WidthProperty).Should().BeApproximately(3082d / 15, 1e-10);
        picture.GetPropertyOrDefault(VBProperties.HeightProperty).Should().BeApproximately(3098d / 15, 1e-10);
    }

    // #7707, oracle PR #7749: the CommandButton on a form in each scale.
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void Every_scale_but_twips_truncates_positions_in_the_model(int scaleMode)
    {
        var form = Load(Source.Replace(ClientSize, ClientSize + $"   ScaleMode = {scaleMode}\r\n")
            .Replace(LeftLine, "      Left            =   121.5")
            .Replace(WidthLine, "      Width           =   1201.5")
            .Replace(HeightLine, "      Height          =   375.9"));

        var button = form.Components[1];
        button.GetPropertyOrDefault(VBProperties.LeftProperty).Should().BeApproximately(121d / 15, 1e-10);
        button.GetPropertyOrDefault(VBProperties.WidthProperty).Should().BeApproximately(1201d / 15, 1e-10);
        button.GetPropertyOrDefault(VBProperties.HeightProperty).Should().BeApproximately(375d / 15, 1e-10);
    }

    [Fact]
    public void A_saved_user_scale_truncates_positions_in_the_model()
    {
        // #4988 / oracle PR #5161, probe C: 10.9 reads as 10 twips in the recorded user scale.
        var form = Load(Source.Replace(ClientSize, "   ClientWidth = 9000\r\n   ScaleHeight = 50.25\r\n"
                + "   ScaleLeft = 0.5\r\n   ScaleMode = 0\r\n   ScaleTop = -0.25\r\n   ScaleWidth = 100.5\r\n")
            .Replace(LeftLine, "      Left            =   10.9"));

        form.Components[1].GetPropertyOrDefault(VBProperties.LeftProperty).Should().BeApproximately(10d / 15, 1e-10);
    }
}
