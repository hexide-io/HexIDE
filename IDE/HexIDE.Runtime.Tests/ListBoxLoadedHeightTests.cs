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
    // The 120-twip rows are measured in #6493 (oracle PR #6518).
    [InlineData("MS Sans Serif", 8.25, 120, 255)]
    [InlineData("MS Sans Serif", 9.75, 120, 300)]
    [InlineData("MS Sans Serif", 12, 120, 360)]
    [InlineData("MS Sans Serif", 13.5, 120, 420)]
    [InlineData("Microsoft Sans Serif", 8.25, 120, 255)]
    [InlineData("Tahoma", 8.25, 120, 255)]
    [InlineData("Tahoma", 9.75, 120, 300)]
    [InlineData("Verdana", 8.25, 120, 255)]
    [InlineData("Arial", 8.25, 120, 270)]
    [InlineData("Arial", 9.75, 120, 300)]
    [InlineData("Arial", 12, 120, 330)]
    [InlineData("Times New Roman", 12, 120, 345)]
    [InlineData("Courier New", 9.75, 120, 300)]
    [InlineData("Segoe UI", 9, 120, 285)]
    // #6540 adds the other four fonts measured in oracle PR #6518.
    [InlineData("Small Fonts", 6.75, 120, 225)]
    [InlineData("Small Fonts", 5.25, 120, 180)]
    [InlineData("Small Fonts", 3.75, 120, 150)]
    [InlineData("Times New Roman", 18, 120, 465)]
    public void Plain_list_loads_and_saves_the_measured_height(string font, double size, int loaded, int expected)
    {
        CheckHeight(loaded, expected, Font(font, size));
    }

    // VB6 SP6 IDE load and Ctrl+S measurements in #6493 (oracle PR #6518).
    [Theory]
    [InlineData("MS Sans Serif", 8.25, 1000, 960)]
    [InlineData("MS Sans Serif", 9.75, 1000, 870)]
    [InlineData("MS Sans Serif", 12, 1000, 720)]
    [InlineData("MS Sans Serif", 13.5, 1000, 840)]
    [InlineData("Microsoft Sans Serif", 8.25, 1000, 960)]
    [InlineData("Tahoma", 8.25, 1000, 960)]
    [InlineData("Tahoma", 9.75, 1000, 870)]
    [InlineData("Verdana", 8.25, 1000, 960)]
    [InlineData("Arial", 8.25, 1000, 780)]
    [InlineData("Arial", 9.75, 1000, 870)]
    [InlineData("Arial", 12, 1000, 960)]
    [InlineData("Times New Roman", 12, 1000, 1000)]
    [InlineData("Courier New", 9.75, 1000, 870)]
    [InlineData("Segoe UI", 9, 1000, 825)]
    [InlineData("MS Sans Serif", 8.25, 120, 60)]
    [InlineData("Arial", 8.25, 120, 60)]
    [InlineData("Tahoma", 8.25, 120, 60)]
    [InlineData("Arial", 12, 120, 60)]
    [InlineData("Courier New", 9.75, 120, 60)]
    // #6540 adds the other checkbox heights measured in oracle PR #6518.
    [InlineData("Small Fonts", 6.75, 1000, 840)]
    [InlineData("Small Fonts", 5.25, 1000, 840)]
    [InlineData("Small Fonts", 3.75, 1000, 840)]
    [InlineData("Times New Roman", 18, 1000, 930)]
    [InlineData("Small Fonts", 6.75, 120, 60)]
    [InlineData("Times New Roman", 18, 120, 60)]
    // The 765- and 740-twip rows were measured in #6227 (oracle PR #6484).
    [InlineData("MS Sans Serif", 8.25, 765, 735)]
    [InlineData("MS Sans Serif", 8.25, 740, 740)]
    public void Checkbox_list_loads_and_saves_the_measured_height(string font, double size, int loaded, int expected)
    {
        CheckHeight(loaded, expected, "Style = 1\n" + Font(font, size));
    }

    [Theory]
    // VB6 SP6 IDE save and p-code readback in #6665, oracle PR #6664 (ly1 and lw1).
    [InlineData(1000, 840, 114)]
    // The same whole-row rule gives the plain list's 645 at 765. Only the plain list was measured at 765.
    [InlineData(765, 645, 1500)]
    public void Two_column_list_loads_and_saves_whole_rows(int loaded, int expected, int width)
    {
        CheckHeight(loaded, expected, "Columns = 2", width: width);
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
    [InlineData(765, "Columns = 3")]
    [InlineData(765, "Columns = 2\nAppearance = 0")]
    [InlineData(765, "MultiSelect = 1")]
    [InlineData(100, "")]
    public void Excluded_list_loads_and_saves_the_file_height(int height, string properties)
    {
        CheckHeight(height, height, properties);
    }

    [Fact]
    public void Two_column_arial_list_loads_and_saves_the_file_height()
    {
        CheckHeight(765, 765, "Columns = 2\n" + Font("Arial", 12));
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

    private static void CheckHeight(int loaded, int expected, string properties, string? container = null, int width = 1500)
    {
        var list = $"Begin VB.ListBox List1\nWidth = {width}\nHeight = {loaded}\n{properties}\nEnd\n";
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
