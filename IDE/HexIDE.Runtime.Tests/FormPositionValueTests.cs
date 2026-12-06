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
    [InlineData(120, 120)]
    [InlineData(100.5, 100)]
    public void An_edited_position_saves_whole_twips_and_keeps_the_other_source_line(double edited, int saved)
    {
        var form = Load(Source);
        form.Components[1].SetProperty(VBProperties.LeftProperty, edited / VBScaleModeExtensions.PixelToTwips);

        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should()
            .Be(Source.Replace(LeftLine, $"      Left            =   {saved}"));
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
