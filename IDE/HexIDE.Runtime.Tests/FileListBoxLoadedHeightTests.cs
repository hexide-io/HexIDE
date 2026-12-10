using System.Globalization;
using System.Linq;
using AwesomeAssertions.Execution;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

public class FileListBoxLoadedHeightTests
{
    private const string Client = "ClientHeight = 2010\nClientLeft = 60\nClientTop = 345\nClientWidth = 4800\n";

    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new InvalidOperationException(error);
    }

    // VB6 SP6 IDE load and save measurements in #6700 (oracle PRs #6698 and #6664).
    [Theory]
    [InlineData(495, 480)]
    [InlineData(600, 480)]
    [InlineData(700, 675)]
    [InlineData(800, 675)]
    [InlineData(900, 870)]
    [InlineData(1000, 870)]
    [InlineData(1100, 1065)]
    [InlineData(1200, 1065)]
    [InlineData(1500, 1455)]
    public void File_list_loads_and_saves_the_measured_height(int loaded, int expected)
    {
        CheckHeight(loaded, expected);
    }

    [Theory]
    [InlineData(480)]
    [InlineData(870)]
    [InlineData(1065)]
    [InlineData(485)]
    [InlineData(669)]
    [InlineData(300)]
    public void File_list_keeps_the_file_height_when_the_rounded_height_fits_or_is_too_short(int height)
    {
        CheckHeight(height, height);
    }

    [Fact]
    public void File_list_in_another_form_font_keeps_the_file_height()
    {
        CheckHeight(1000, 1000, formFont: Font("Arial", 12));
    }

    [Fact]
    public void Flat_file_list_keeps_the_file_height()
    {
        CheckHeight(1000, 1000, properties: "Appearance = 0\n");
    }

    [Fact]
    public void Nested_file_list_keeps_the_file_height()
    {
        CheckHeight(1000, 1000, container: "Frame");
    }

    // VB6 SP6 kept both other filesystem lists at 1000 twips (#6700, oracle PR #6698).
    [Theory]
    [InlineData("DirListBox")]
    [InlineData("DriveListBox")]
    public void Other_filesystem_lists_keep_the_file_height(string type)
    {
        CheckHeight(1000, 1000, type: type);
    }

    private static string Font(string name, double size) => FormattableString.Invariant(
        $"BeginProperty Font\nName = \"{name}\"\nSize = {size}\nWeight = 400\nItalic = 0\nEndProperty\n");

    private static void CheckHeight(int loaded, int expected, string type = "FileListBox",
        string properties = "", string? formFont = null, string? container = null)
    {
        var header = $"Begin VB.{type} List1";
        var list = $"{header}\nWidth = 1200\nHeight = {loaded}\n{properties}End\n";
        var controls = container is null ? list : $"Begin VB.{container} Container1\n{list}End\n";
        var font = formFont ?? Font("MS Sans Serif", 8.25);
        var source = $"VERSION 5.00\nBegin VB.Form Form1\n{Client}{font}{controls}End\nAttribute VB_Name = \"Form1\"\n";
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            source.ReplaceLineEndings("\r\n"), new Sink())!;
        form.LoadedWithErrors.Should().BeFalse();
        form.CanSaveFaithfully.Should().BeTrue();

        using var scope = new AssertionScope();
        var control = form.Components.Single(c => c.BaseClass.VBTypeName == $"VB.{type}");
        control.GetPropertyOrDefault(VBProperties.HeightProperty).Should().BeApproximately(expected / 15d, 1e-9);

        var saved = new FormSerializer().Serialize(form, "Form1.frm").frmText.ReplaceLineEndings("\n").Split('\n');
        var heights = saved.SkipWhile(line => line.Trim() != header)
            .TakeWhile(line => line.Trim() != "End")
            .Select(line => line.TrimStart())
            .Where(line => line.StartsWith("Height ", StringComparison.Ordinal))
            .Select(line => line.Split('=')[1].Trim());
        heights.Should().Equal(expected.ToString(CultureInfo.InvariantCulture));
    }
}
