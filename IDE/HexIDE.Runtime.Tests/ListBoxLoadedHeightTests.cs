using System.Globalization;
using System.Linq;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 IDE load and Ctrl+S measurements in #6227 (oracle PR #6484).
public class ListBoxLoadedHeightTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    [Theory]
    [InlineData("MS Sans Serif", 8.25, 150, 255)]
    [InlineData("MS Sans Serif", 8.25, 248, 248)]
    [InlineData("MS Sans Serif", 8.25, 254, 254)]
    [InlineData("MS Sans Serif", 8.25, 260, 260)]
    [InlineData("MS Sans Serif", 8.25, 640, 640)]
    [InlineData("MS Sans Serif", 8.25, 645, 645)]
    [InlineData("MS Sans Serif", 8.25, 652, 652)]
    [InlineData("MS Sans Serif", 8.25, 658, 645)]
    [InlineData("MS Sans Serif", 8.25, 765, 645)]
    [InlineData("MS Sans Serif", 8.25, 1000, 840)]
    [InlineData("Arial", 12, 200, 330)]
    [InlineData("Arial", 12, 335, 335)]
    [InlineData("Arial", 12, 765, 600)]
    [InlineData("Arial", 12, 1100, 870)]
    public void Plain_list_loads_and_saves_the_measured_height(string font, double size, int loaded, int expected)
    {
        CheckHeight(loaded, expected, Font(font, size));
    }

    [Theory]
    [InlineData(150)]
    [InlineData(765)]
    public void Nonintegral_list_loads_and_saves_the_file_height(int height)
    {
        CheckHeight(height, height, "IntegralHeight = 0");
    }

    [Theory]
    [InlineData(765, "Appearance = 0")]
    [InlineData(765, "Columns = 2")]
    [InlineData(765, "MultiSelect = 1")]
    [InlineData(100, "")]
    // A checkbox list stays outside the plain ListBox rule in #6227. VB6 kept 740 too; its 765 became 735, which waits
    // on a checkbox row per font (#6493), so that row isn't pinned here.
    [InlineData(740, "Style = 1")]
    public void Excluded_list_loads_and_saves_the_file_height(int height, string properties)
    {
        CheckHeight(height, height, properties);
    }

    [Theory]
    [InlineData("MS Sans Serif", 700, 0)]
    [InlineData("MS Sans Serif", 400, -1)]
    [InlineData("Unlisted Font", 400, 0)]
    public void Excluded_font_loads_and_saves_the_file_height(string font, int weight, int italic)
    {
        CheckHeight(765, 765, Font(font, 8.25, weight, italic));
    }

    [Theory]
    [InlineData("Frame")]
    [InlineData("PictureBox")]
    public void Nested_list_loads_and_saves_the_file_height(string container)
    {
        CheckHeight(765, 765, "", container);
    }

    private static string Font(string name, double size, int weight = 400, int italic = 0) => FormattableString.Invariant(
        $"BeginProperty Font\nName = \"{name}\"\nSize = {size}\nWeight = {weight}\nItalic = {italic}\nEndProperty");

    private static void CheckHeight(int loaded, int expected, string properties, string? container = null)
    {
        var list = $"Begin VB.ListBox List1\nWidth = 1500\nHeight = {loaded}\n{properties}\nEnd\n";
        var controls = container is null ? list : $"Begin VB.{container} Container1\n{list}End\n";
        var source = $"VERSION 5.00\nBegin VB.Form Form1\n{controls}End\nAttribute VB_Name = \"Form1\"\n";
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            source.ReplaceLineEndings("\r\n"), new Sink())!;
        form.LoadedWithErrors.Should().BeFalse();
        form.CanSaveFaithfully.Should().BeTrue();
        var control = form.Components.Single(c => c.BaseClass is ListBoxComponentClass);
        control.GetPropertyOrDefault(VBProperties.HeightProperty).Should().BeApproximately(expected / 15d, 1e-9);

        var saved = new FormSerializer().Serialize(form, "Form1.frm").frmText.ReplaceLineEndings("\n").Split('\n');
        var heights = saved.SkipWhile(line => !line.TrimStart().StartsWith("Begin VB.ListBox List1", StringComparison.Ordinal))
            .TakeWhile(line => line.Trim() != "End")
            .Select(line => line.TrimStart())
            .Where(line => line.StartsWith("Height ", StringComparison.Ordinal))
            .Select(line => line.Split('=')[1].Trim());
        heights.Should().Equal(expected.ToString(CultureInfo.InvariantCulture));
    }
}
