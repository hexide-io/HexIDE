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
        public List<string> Errors { get; } = new();
        public void LogError(string error) => Errors.Add(error);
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

    // VB6 SP6 native and p-code readback in #6665, oracle PR #7663 (ms6665, L0-L6).
    [Theory]
    [InlineData(0, 1000, 840)]
    [InlineData(1, 1000, 840)]
    [InlineData(2, 1000, 840)]
    [InlineData(1, 1100, 1035)]
    [InlineData(2, 1100, 1035)]
    [InlineData(2, 600, 450)]
    [InlineData(2, null, 450)]
    // Applying the same rule gives the plain list's measured 645 at 765.
    [InlineData(1, 765, 645)]
    public void Default_list_loads_and_saves_whole_rows_with_multiselect(int multiSelect, int? loaded, int expected)
    {
        CheckHeight(loaded, expected, $"MultiSelect = {multiSelect}", width: 1215);
    }

    // #6665, oracle PR #7682: VB6 SP6 reads 840 in native and p-code for all three MultiSelect values.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Default_list_snaps_a_fractional_height(int multiSelect)
    {
        CheckHeight(null, 840, $"MultiSelect = {multiSelect}\nHeight = 1000.5", width: 1215);
    }

    // A fractional height whose whole twips already fit whole rows keeps its line until edited, as any fractional
    // position does (#4988): 652.5 rounds half to even to 652, which the snap leaves.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Default_list_keeps_a_fractional_line_whose_whole_twips_fit(int multiSelect)
    {
        CheckHeight(null, 652, $"MultiSelect = {multiSelect}\nHeight = 652.5", width: 1215, saved: "652.5");
    }

    // #6665, oracle PR #7682: VB6 SP6's IDE saves 840 after refusing the trailing False.
    // The reader keeps the readable height in either order (#4317).
    [Theory]
    [InlineData(0, "Height = 1000.5\nHeight = False")]
    [InlineData(1, "Height = 1000.5\nHeight = False")]
    [InlineData(2, "Height = 1000.5\nHeight = False")]
    [InlineData(0, "Height = False\nHeight = 1000.5")]
    [InlineData(1, "Height = False\nHeight = 1000.5")]
    [InlineData(2, "Height = False\nHeight = 1000.5")]
    public void Default_list_snaps_the_readable_height(int multiSelect, string heights)
    {
        CheckHeight(null, 840, $"MultiSelect = {multiSelect}\n{heights}", width: 1215, refusedHeight: true);
    }

    [Fact]
    public void Nonintegral_multiselect_list_keeps_its_measured_height()
    {
        // VB6 SP6 #6665, oracle PR #7663 (ms6665, L7).
        CheckHeight(1000, 1000, "MultiSelect = 2\nIntegralHeight = 0", width: 1215);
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
    [InlineData(765, "MultiSelect = 2\nAppearance = 0")]
    [InlineData(765, "MultiSelect = 2\nColumns = 2")]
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

    [Fact]
    public void Multiselect_arial_list_loads_and_saves_the_file_height()
    {
        CheckHeight(765, 765, "MultiSelect = 2\n" + Font("Arial", 12));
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

    private static void CheckHeight(int? loaded, int expected, string properties, string? container = null, int width = 1500,
        bool refusedHeight = false, string? saved = null)
    {
        var height = loaded is int twips ? $"Height = {twips}\n" : "";
        var list = $"Begin VB.ListBox List1\nWidth = {width}\n{height}{properties}\nEnd\n";
        var controls = container is null ? list : $"Begin VB.{container} Container1\n{list}End\n";
        var source = $"VERSION 5.00\nBegin VB.Form Form1\n{controls}End\nAttribute VB_Name = \"Form1\"\n";
        var sink = new Sink();
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            source.ReplaceLineEndings("\r\n"), sink)!;
        sink.Errors.Should().Equal(refusedHeight ? ["Property Height in List1 had an invalid value."] : []);
        form.LoadedWithErrors.Should().Be(refusedHeight);
        form.CanSaveFaithfully.Should().BeTrue();
        var control = form.Components.Single(c => c.BaseClass is ListBoxComponentClass);
        control.GetPropertyOrDefault(VBProperties.HeightProperty).Should().BeApproximately(expected / 15d, 1e-9);

        var lines = new FormSerializer().Serialize(form, "Form1.frm").frmText.ReplaceLineEndings("\n").Split('\n');
        var heights = lines.SkipWhile(line => !line.TrimStart().StartsWith("Begin VB.ListBox List1", StringComparison.Ordinal))
            .TakeWhile(line => line.Trim() != "End")
            .Select(line => line.TrimStart())
            .Where(line => line.StartsWith("Height ", StringComparison.Ordinal))
            .Select(line => line.Split('=')[1].Trim());
        heights.Should().Equal(saved ?? expected.ToString(CultureInfo.InvariantCulture));
    }
}
