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

    // #7707, oracle PR #7749: VB6 SP6 reads and saves these in native code, p-code and the IDE.
    [Theory]
    [InlineData("Style = 1", "1000.5", 960)]
    [InlineData("Columns = 2", "1000.5", 840)]
    [InlineData("Small Fonts|6.75", "1000.5", 885)]
    [InlineData("Small Fonts|5.25", "1000.5", 900)]
    [InlineData("Small Fonts|3.75", "1000.5", 960)]
    [InlineData("Times New Roman|18", "1000.5", 870)]
    // Half to even, up and down, where the whole twips already fit: the line stays until edited (#4988).
    [InlineData("Style = 1", "740.5", 740, true)]
    [InlineData("Columns = 2", "650.5", 650, true)]
    [InlineData("Small Fonts|6.75", "395.5", 396, true)]
    [InlineData("Small Fonts|5.25", "425.5", 426, true)]
    [InlineData("Small Fonts|3.75", "335.5", 336, true)]
    [InlineData("Times New Roman|18", "470.5", 470, true)]
    public void Other_shapes_snap_a_fractional_height(string shape, string height, int expected, bool fits = false)
    {
        var properties = shape.Split('|') is [var name, var size] ? Font(name, double.Parse(size, CultureInfo.InvariantCulture)) : shape;
        CheckHeight(null, expected, $"{properties}\nHeight = {height}", width: 1215, saved: fits ? height : null);
        if (!fits)
            CheckHeight(null, expected, $"{properties}\nHeight = {height}\nHeight = False", width: 1215, refusedHeight: true);
    }

    // #7707, oracle PR #7749: a twips form rounds the fraction, and every other scale truncates it. At 652.9, 653 is fitted
    // to 645 and 652 stays.
    [Theory]
    [InlineData("ScaleMode = 1", 645, 652)]
    [InlineData("ScaleMode = 0\nScaleHeight = 2250\nScaleWidth = 9300", 652, 651)]
    [InlineData("ScaleMode = 2", 652, 651)]
    [InlineData("ScaleMode = 3", 652, 651)]
    [InlineData("ScaleMode = 4", 652, 651)]
    [InlineData("ScaleMode = 5", 652, 651)]
    [InlineData("ScaleMode = 6", 652, 651)]
    [InlineData("ScaleMode = 7", 652, 651)]
    public void The_forms_scale_decides_a_fractional_height(string scale, int from652Point9, int from651Point5)
    {
        CheckHeight(1000, 840, "", width: 1215, form: scale);
        CheckHeight(null, 840, "Height = 1000.5", width: 1215, form: scale);
        CheckHeight(null, from652Point9, "Height = 652.9", width: 1215, saved: from652Point9 == 645 ? null : "652.9", form: scale);
        CheckHeight(null, from651Point5, "Height = 651.5", width: 1215, saved: "651.5", form: scale);
    }

    // #7773, oracle PR #7779: the last ScaleMode line decides. The IDE truncates for one VB6 doesn't have, and rounds as
    // twips for one it can't read; /make refuses both. The value becomes a Single before it's truncated.
    [Theory]
    [InlineData("ScaleMode = 1\nScaleMode = 5", "652.9", 652)]
    [InlineData("ScaleMode = 5\nScaleMode = 1", "652.9", 645)]
    [InlineData("ScaleMode = 5\nScaleMode = 5", "652.9", 652)]
    [InlineData("ScaleMode = 99", "652.9", 652)]
    [InlineData("ScaleMode = Bogus", "652.9", 645)]
    [InlineData("ScaleMode = 1\nScaleMode = 5", "1000.5", 840)]
    [InlineData("ScaleMode = 99", "1000.5", 840)]
    [InlineData("ScaleMode = Bogus", "1000.5", 840)]
    [InlineData("ScaleMode = 99\nScaleMode = 5", "652.9", 652)]
    [InlineData("ScaleMode = 5\nScaleMode = 99", "652.9", 652)]
    [InlineData("ScaleMode = 8", "652.9", 652)]
    [InlineData("ScaleMode = 100", "652.9", 652)]
    [InlineData("ScaleMode = -1", "652.9", 645)]
    [InlineData("ScaleMode = 5.5", "652.9", 645)]
    [InlineData("ScaleMode = True", "652.9", 645)]
    [InlineData("ScaleMode = 8", "100", 255)]
    [InlineData("ScaleMode = 5.5", "100", 255)]
    [InlineData("ScaleMode = 1", "652.99999", 645)]
    [InlineData("ScaleMode = 3", "652.99999", 645)]
    [InlineData("ScaleMode = 5", "652.99999", 645)]
    [InlineData("ScaleMode = 1", "652.9999", 645)]
    [InlineData("ScaleMode = 3", "652.9999", 652)]
    [InlineData("ScaleMode = 5", "652.9999", 652)]
    public void The_scale_lines_and_a_Single_decide_a_fractional_height(string scale, string height, int expected)
    {
        // What VB6 logs of the last line (#7791).
        var refusal = scale.Split("= ")[^1] switch
        {
            "8" or "99" or "100" => "Line 2: Property ScaleMode in Form1 could not be set.",
            "Bogus" or "-1" or "5.5" or "True" => "Property ScaleMode in Form1 had an invalid value.",
            _ => null,
        };
        CheckHeight(null, expected, $"Height = {height}", width: 1215, saved: expected == 652 ? height : null, form: scale,
            refusedScale: refusal);
    }

    // A line VB6 can't read beside a good one, and a number above 100, aren't measured, so these are HexIDE's values.
    [Theory]
    [InlineData("ScaleMode = 5\nScaleMode = Bogus", "1000.5", 1000.5)]
    [InlineData("ScaleMode = 5\nScaleMode = Bogus", "100", 100)]
    [InlineData("ScaleMode = 101", "1000.5", 1000.5)]
    [InlineData("ScaleMode = 101", "100", 100)]
    public void An_unmeasured_scale_keeps_the_file_height(string scale, string height, double loaded)
    {
        CheckHeight(null, loaded, $"Height = {height}", width: 1215, saved: height, form: scale);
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
    [InlineData(20, "")]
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

    // #7772, oracle PR #7779: on a twips form, in native code, p-code and the IDE's save.
    [Theory]
    [InlineData("", 840, 645)]
    [InlineData("MultiSelect = 1", 840, 645)]
    [InlineData("MultiSelect = 2", 840, 645)]
    [InlineData("Style = 1", 960, 735)]
    [InlineData("Columns = 2", 840, 645)]
    [InlineData("Small Fonts|6.75", 885, 720)]
    [InlineData("Small Fonts|5.25", 900, 660)]
    [InlineData("Small Fonts|3.75", 960, 690)]
    [InlineData("Times New Roman|18", 870, 465)]
    public void A_list_in_a_container_loads_and_saves_whole_rows(string shape, int from1000, int from765)
    {
        var properties = shape.Split('|') is [var name, var size] ? Font(name, double.Parse(size, CultureInfo.InvariantCulture)) : shape;
        foreach (var container in new[] { "Frame", "PictureBox", "PictureBox|ScaleMode = 3", "PictureBox|ScaleMode = 5" })
        {
            CheckHeight(1000, from1000, properties, container, width: 1215);
            CheckHeight(null, from1000, $"{properties}\nHeight = 1000.5", container, width: 1215);
            CheckHeight(765, from765, properties, container, width: 1215);
        }
    }

    // #7772, oracle PR #7779: each font at 765 in a container, plain and as a checkbox list, and at 100 on the form.
    [Theory]
    [InlineData("MS Sans Serif", 8.25, 645, 735, 255)]
    [InlineData("MS Sans Serif", 9.75, 540, 600, 300)]
    [InlineData("MS Sans Serif", 12, 660, 720, 360)]
    [InlineData("MS Sans Serif", 13.5, 420, 450, 420)]
    [InlineData("Microsoft Sans Serif", 8.25, 645, 735, 255)]
    [InlineData("Tahoma", 8.25, 645, 735, 255)]
    [InlineData("Tahoma", 9.75, 540, 600, 300)]
    [InlineData("Verdana", 8.25, 645, 735, 255)]
    [InlineData("Arial", 8.25, 690, 540, 270)]
    [InlineData("Arial", 9.75, 540, 600, 300)]
    [InlineData("Arial", 12, 600, 660, 330)]
    [InlineData("Times New Roman", 12, 630, 690, 345)]
    [InlineData("Courier New", 9.75, 540, 600, 300)]
    [InlineData("Segoe UI", 9, 735, 570, 285)]
    [InlineData("Small Fonts", 6.75, 720, 645, 225)]
    [InlineData("Small Fonts", 5.25, 660, 645, 180)]
    [InlineData("Small Fonts", 3.75, 690, 645, 150)]
    [InlineData("Times New Roman", 18, 465, 495, 465)]
    public void Every_font_fits_whole_rows_in_a_container_and_when_low(string font, double size, int plain, int checkbox, int low)
    {
        foreach (var container in new[] { "Frame", "PictureBox" })
        {
            CheckHeight(765, plain, Font(font, size), container, width: 1215);
            CheckHeight(765, checkbox, "Style = 1\n" + Font(font, size), container, width: 1215);
        }
        CheckHeight(100, low, Font(font, size), width: 1215);
        CheckHeight(100, 60, "Style = 1\n" + Font(font, size), width: 1215);
    }

    // #7772, oracle PR #7779: the same at 30, 66, 100 and 119 twips, on a twips form and on a pixel form.
    [Theory]
    [InlineData("", 255)]
    [InlineData("Columns = 2", 255)]
    [InlineData("Style = 1", 60)]
    [InlineData("Small Fonts|6.75", 225)]
    [InlineData("Times New Roman|18", 465)]
    public void A_list_under_eight_pixels_high_loads_and_saves_whole_rows(string shape, int expected)
    {
        var properties = shape.Split('|') is [var name, var size] ? Font(name, double.Parse(size, CultureInfo.InvariantCulture)) : shape;
        foreach (var height in new[] { 30, 66, 100, 119 })
            foreach (var scale in new[] { "ScaleMode = 1", "ScaleMode = 3" })
                CheckHeight(height, expected, properties, width: 1215, form: scale);
    }

    // #7707 and #7771, oracle PR #7755: a Frame rounds whatever its form's scale, and a PictureBox goes by its own.
    [Theory]
    [InlineData("Frame", "ScaleMode = 3", 645)]
    [InlineData("Frame", "ScaleMode = 5", 645)]
    [InlineData("PictureBox", "ScaleMode = 5", 645)]
    public void A_list_in_a_twips_container_on_another_scale_rounds_and_fits(string container, string scale, int expected)
    {
        CheckHeight(null, expected, "Height = 652.9", container, width: 1215, form: scale);
    }

    private static string Font(string name, double size, int weight = 400, int italic = 0) => FormattableString.Invariant(
        $"BeginProperty Font\nName = \"{name}\"\nSize = {size}\nWeight = {weight}\nItalic = {italic}\nEndProperty");

    private static void CheckHeight(int? loaded, double expected, string properties, string? container = null, int width = 1500,
        bool refusedHeight = false, string? saved = null, string form = "", string? refusedScale = null)
    {
        var height = loaded is int twips ? $"Height = {twips}\n" : "";
        var list = $"Begin VB.ListBox List1\nWidth = {width}\n{height}{properties}\nEnd\n";
        // "PictureBox|ScaleMode = 5" is a PictureBox with that line.
        var controls = container is null ? list : $"Begin VB.{container.Replace("|", " Container1\n")}{(container.Contains('|') ? "" : " Container1")}\n{list}End\n";
        var source = $"VERSION 5.00\nBegin VB.Form Form1\n{(form.Length == 0 ? "" : form + "\n")}{controls}End\nAttribute VB_Name = \"Form1\"\n";
        var sink = new Sink();
        var loadedForm = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            source.ReplaceLineEndings("\r\n"), sink)!;
        var refusals = new[] { refusedScale, refusedHeight ? "Property Height in List1 had an invalid value." : null }
            .OfType<string>().ToArray();
        sink.Errors.Should().Equal(refusals);
        loadedForm.LoadedWithErrors.Should().Be(refusals.Length > 0);
        loadedForm.CanSaveFaithfully.Should().BeTrue();
        var control = loadedForm.Components.Single(c => c.BaseClass is ListBoxComponentClass);
        control.GetPropertyOrDefault(VBProperties.HeightProperty).Should().BeApproximately(expected / 15d, 1e-9);

        var lines = new FormSerializer().Serialize(loadedForm, "Form1.frm").frmText.ReplaceLineEndings("\n").Split('\n');
        var heights = lines.SkipWhile(line => !line.TrimStart().StartsWith("Begin VB.ListBox List1", StringComparison.Ordinal))
            .TakeWhile(line => line.Trim() != "End")
            .Select(line => line.TrimStart())
            .Where(line => line.StartsWith("Height ", StringComparison.Ordinal))
            .Select(line => line.Split('=')[1].Trim());
        heights.Should().Equal(saved ?? expected.ToString(CultureInfo.InvariantCulture));
    }
}
