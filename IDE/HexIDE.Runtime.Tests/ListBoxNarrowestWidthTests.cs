using System.Globalization;
using System.Linq;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 IDE load and save and /make measurements in #6649 (oracle PR #6664).
public class ListBoxNarrowestWidthTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(15, "")]
    [InlineData(114, "")]
    [InlineData(120, "")]
    [InlineData(127, "")]
    [InlineData(114, "Style = 1")]
    [InlineData(114, "Columns = 2")]
    [InlineData(15, "MultiSelect = 2")]
    [InlineData(15, "Sorted = -1")]
    public void Default_3D_list_loads_and_saves_at_least_nine_pixels(int loaded, string properties)
    {
        CheckWidth(loaded, 135, properties);
    }

    [Fact]
    public void List_with_no_height_still_gets_its_default_height()
    {
        CheckWidth(114, 135, "", expectedDefaultHeight: 450);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(97)]
    public void Default_flat_list_loads_and_saves_at_least_seven_pixels(int loaded)
    {
        CheckWidth(loaded, 105, "Appearance = 0");
    }

    [Theory]
    [InlineData("Arial", 12, 165)]
    [InlineData("MS Sans Serif", 12, 180)]
    [InlineData("Small Fonts", 6.75, 135)]
    [InlineData("Times New Roman", 18, 210)]
    public void Plain_3D_list_uses_its_measured_font_width(string font, double size, int expected)
    {
        CheckWidth(15, expected, Font(font, size));
    }

    [Theory]
    [InlineData(128, "")]
    [InlineData(129, "")]
    [InlineData(134, "")]
    [InlineData(135, "")]
    [InlineData(150, "")]
    [InlineData(98, "Appearance = 0")]
    public void List_that_rounds_to_at_least_the_minimum_keeps_the_saved_twips(int loaded, string properties)
    {
        CheckWidth(loaded, loaded, properties);
    }

    [Theory]
    [InlineData("IntegralHeight = 0")]
    [InlineData("IntegralHeight = 0\nAppearance = 0")]
    public void Nonintegral_list_keeps_the_saved_width(string properties)
    {
        CheckWidth(15, 15, properties);
    }

    [Theory]
    [InlineData("MS Sans Serif", 700, 0)]
    [InlineData("MS Sans Serif", 400, -1)]
    [InlineData("Unlisted Font", 400, 0)]
    public void Excluded_font_keeps_the_saved_width(string font, int weight, int italic)
    {
        CheckWidth(15, 15, Font(font, 8.25, weight, italic));
    }

    [Theory]
    [InlineData("Style = 1")]
    [InlineData("Columns = 2")]
    [InlineData("MultiSelect = 2")]
    [InlineData("Sorted = -1")]
    public void Unmeasured_default_flat_list_shape_keeps_the_saved_width(string properties)
    {
        CheckWidth(15, 15, "Appearance = 0\n" + properties);
    }

    [Theory]
    [InlineData("Appearance = 0")]
    [InlineData("Style = 1")]
    public void Unmeasured_Arial_list_keeps_the_saved_width(string properties)
    {
        CheckWidth(15, 15, properties + "\n" + Font("Arial", 12));
    }

    [Theory]
    [InlineData("Frame")]
    [InlineData("PictureBox")]
    public void Nested_list_keeps_the_saved_width(string container)
    {
        CheckWidth(15, 15, "", container: container);
    }

    [Theory]
    [InlineData("DirListBox")]
    [InlineData("FileListBox")]
    public void File_system_list_keeps_the_saved_width(string type)
    {
        CheckWidth(114, 114, "", type: type);
    }

    private static string Font(string name, double size, int weight = 400, int italic = 0) => FormattableString.Invariant(
        $"BeginProperty Font\nName = \"{name}\"\nSize = {size}\nWeight = {weight}\nItalic = {italic}\nEndProperty");

    private static void CheckWidth(int loaded, int expected, string properties, string? container = null,
        string type = "ListBox", int? expectedDefaultHeight = null)
    {
        var height = expectedDefaultHeight is null ? "Height = 1000\n" : "";
        var header = $"Begin VB.{type} List1";
        var list = $"{header}\nWidth = {loaded}\n{height}{properties}\nEnd\n";
        var controls = container is null ? list : $"Begin VB.{container} Container1\n{list}End\n";
        var source = $"VERSION 5.00\nBegin VB.Form Form1\n{controls}End\nAttribute VB_Name = \"Form1\"\n";
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            source.ReplaceLineEndings("\r\n"), new Sink())!;
        form.LoadedWithErrors.Should().BeFalse();
        form.CanSaveFaithfully.Should().BeTrue();
        var control = form.Components.Single(c => c.BaseClass.VBTypeName == $"VB.{type}");
        control.GetPropertyOrDefault(VBProperties.WidthProperty).Should().BeApproximately(expected / 15d, 1e-9);

        var saved = new FormSerializer().Serialize(form, "Form1.frm").frmText.ReplaceLineEndings("\n").Split('\n');
        var block = saved.SkipWhile(line => line.Trim() != header).TakeWhile(line => line.Trim() != "End").ToArray();
        CheckSaved("Width", expected);
        if (expectedDefaultHeight is int heightTwips)
        {
            control.GetPropertyOrDefault(VBProperties.HeightProperty).Should().BeApproximately(heightTwips / 15d, 1e-9);
            CheckSaved("Height", heightTwips);
        }

        void CheckSaved(string name, int twips)
        {
            var values = block.Select(line => line.TrimStart())
                .Where(line => line.StartsWith(name + " ", StringComparison.Ordinal))
                .Select(line => line.Split('=')[1].Trim());
            values.Should().Equal(twips.ToString(CultureInfo.InvariantCulture));
        }
    }
}
