using System.IO;
using System.Linq;
using System.Text;
using HexIDE.IDE;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Tests;

public class FormFontInheritanceTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => error.Should().BeNullOrEmpty();
    }

    private static string Font(string name, double size, int weight = 400) => $"""
        BeginProperty Font
           Name = "{name}"
           Size = {size.ToString(System.Globalization.CultureInfo.InvariantCulture)}
           Weight = {weight}
           Italic = 0
        EndProperty
        """;

    private static FormDefinition Load() => new FormDeserializer().Deserialize(
        new ProjectDefinition(VBProjectType.EXE, "P"), $"""
        VERSION 5.00
        Begin VB.Form Form1
           {Font("Arial", 12)}
           Begin VB.CommandButton Command1
           End
           Begin VB.Label Label1
           End
           Begin VB.TextBox Text1
           End
           Begin VB.PictureBox Picture1
              {Font("Courier New", 9.75)}
              Begin VB.CommandButton Command2
              End
              Begin VB.Frame Frame2
                 Begin VB.CommandButton Command4
                 End
              End
           End
           Begin VB.Frame Frame1
              {Font("Times New Roman", 9.75, 700)}
              Begin VB.CommandButton Command3
              End
           End
        End
        Attribute VB_Name = "Form1"
        """, new Sink())!;

    [Fact]
    public void Missing_Font_blocks_take_the_forms_font_at_every_depth_and_explicit_blocks_stay()
    {
        var form = Load();
        foreach (var name in new[] { "Command1", "Label1", "Text1", "Command2", "Frame2", "Command4", "Command3" })
            form.Components.Single(c => c.GetPropertyOrDefault(NameProperty) == name).GetPropertyOrDefault(FontProperty)
                .Should().Be(new VBFont("Arial", 12), name);
        form.Components.Single(c => c.GetPropertyOrDefault(NameProperty) == "Picture1").GetPropertyOrDefault(FontProperty)
            .Should().Be(new VBFont("Courier New", 9.75));
        form.Components.Single(c => c.GetPropertyOrDefault(NameProperty) == "Frame1").GetPropertyOrDefault(FontProperty)
            .Should().Be(new VBFont("Times New Roman", 9.75, bold: true));
    }

    [Fact]
    public void Inherited_fonts_are_load_time_copies()
    {
        var form = Load();
        form.Components.Single(c => c.GetPropertyOrDefault(NameProperty) == "Form1").SetProperty(FontProperty, new VBFont("Tahoma", 12));
        foreach (var name in new[] { "Command1", "Command2" })
            form.Components.Single(c => c.GetPropertyOrDefault(NameProperty) == name).GetPropertyOrDefault(FontProperty)
                .Should().Be(new VBFont("Arial", 12));
        form.Components.Single(c => c.GetPropertyOrDefault(NameProperty) == "Command1").SetProperty(FontProperty, new VBFont("Tahoma", 12));
        form.Components.Single(c => c.GetPropertyOrDefault(NameProperty) == "Label1").GetPropertyOrDefault(FontProperty)
            .Should().Be(new VBFont("Arial", 12));
    }

    private static byte[] ReadFixture(string fileName) =>
        File.ReadAllBytes(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "FormFontInheritance", fileName));

    private static FormDefinition Load(string source) => new FormDeserializer().Deserialize(
        new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink())!;

    // Form2 is the exact #5836 example. FormWithContainers recreates the control layout in oracle PR #5856.
    [Theory]
    [InlineData("Form2.frm")]
    [InlineData("FormWithContainers.frm")]
    public void Forms_with_inherited_fonts_round_trip_byte_for_byte(string fileName)
    {
        var bytes = ReadFixture(fileName);
        var form = Load(Encoding.ASCII.GetString(bytes));
        form.CanSaveFaithfully.Should().BeTrue();
        var (text, frx) = new FormSerializer().Serialize(form, fileName);
        Encoding.ASCII.GetBytes(text).Should().Equal(bytes);
        frx.Should().BeNull();
    }

    [Fact]
    public void TextBox_reads_the_forms_Arial_8_25_bold()
    {
        var form = Load(Encoding.ASCII.GetString(ReadFixture("Form2.frm")));
        form.Components.Single(c => c.GetPropertyOrDefault(NameProperty) == "Text1")
            .GetPropertyOrDefault(FontProperty).Should().Be(new VBFont("Arial", 8.25, bold: true));
    }

    [Fact]
    public void An_explicit_control_font_equal_to_the_forms_stays_in_the_file()
    {
        var source = Encoding.ASCII.GetString(ReadFixture("Form2.frm"));
        var start = source.IndexOf("   BeginProperty Font ", System.StringComparison.Ordinal);
        var end = source.IndexOf("   LinkTopic", System.StringComparison.Ordinal);
        var font = string.Concat(source[start..end].Split("\r\n", System.StringSplitOptions.RemoveEmptyEntries)
            .Select(line => "   " + line + "\r\n"));
        var withExplicitFont = source.Replace("      Height", font + "      Height");
        var (text, _) = new FormSerializer().Serialize(Load(withExplicitFont), "Form2.frm");
        text.Should().Be(withExplicitFont);
    }

    [Fact]
    public void The_in_box_StatusBar_still_saves_its_copied_font()
    {
        var source = File.ReadAllText(StatusBarPersistenceTests.Corpus("statusbar")).ReplaceLineEndings("\r\n")
            .Replace("   LinkTopic", "   " + Font("Arial", 8.25, 700).ReplaceLineEndings("\r\n") + "\r\n   LinkTopic");
        var (text, _) = new FormSerializer().Serialize(Load(source), "Form1.frm");
        var (saved, _) = new VbFrmFormatDeserializer().Deserialize(text);
        saved.SubComponents.Single(c => c.Name == "StatusBar1").Properties.Should().ContainKey("Font");
        Load(text).Components.Single(c => c.GetPropertyOrDefault(NameProperty) == "StatusBar1")
            .GetPropertyOrDefault(FontProperty).Should().Be(new VBFont("Arial", 8.25, bold: true));
    }

    // The save after an edit is a guard for HexIDE's existing behavior.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_a_font_edit_the_control_saves_the_font_it_shows(bool editForm)
    {
        var form = Load(Encoding.ASCII.GetString(ReadFixture("Form2.frm")));
        var control = form.Components.Single(c => c.GetPropertyOrDefault(NameProperty) == "Text1");
        var edited = editForm ? form.Components[0] : control;
        var newFont = new VBFont("Tahoma", 8.25, bold: true);
        edited.SetProperty(FontProperty, newFont);

        var (text, _) = new FormSerializer().Serialize(form, "Form2.frm");
        var (saved, _) = new VbFrmFormatDeserializer().Deserialize(text);
        saved.SubComponents.Single(c => c.Name == "Text1").Properties.Should().ContainKey("Font");
        Load(text).Components.Single(c => c.GetPropertyOrDefault(NameProperty) == "Text1")
            .GetPropertyOrDefault(FontProperty).Should().Be(editForm ? new VBFont("Arial", 8.25, bold: true) : newFont);
    }
}
