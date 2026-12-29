using System.IO;
using System.Text;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A button's three pictures and its mask colour in their form's file and its companion (#8896). The form is one that VB6 SP6 saved: each
/// kind of button once with all five, and once with only a Style. It was given every line backwards, so the order is VB6's own.
/// </summary>
public class ButtonPictureRoundTripTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new Xunit.Sdk.XunitException(error);
    }

    private static byte[] File(string extension) =>
        System.IO.File.ReadAllBytes(Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "ButtonPictures", "Form1." + extension));

    private static readonly string Text = Encoding.ASCII.GetString(File("frm"));

    private static FormDefinition Load(string source) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new Sink(), FrxDeserializer.Read(File("frx"), source))!;

    private static ComponentInstance Button(FormDefinition form, string name) =>
        form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == name);

    [Fact]
    public void VB6s_own_file_saves_byte_for_byte()
    {
        var form = Load(Text);
        form.CanSaveFaithfully.Should().BeTrue();
        var (text, companion) = new FormSerializer().Serialize(form, "Form1.frm");
        text.Should().Be(Text);
        companion.Should().Equal(File("frx"));
    }

    [Fact]
    public void Given_backwards_the_lines_and_the_companion_come_out_in_VB6s_order()
    {
        var lines = Text.Split("\r\n");
        for (var start = 0; start < lines.Length; start++)
        {
            if (!lines[start].StartsWith("   Begin VB."))
                continue;
            var end = Array.IndexOf(lines, "   End", start);
            Array.Reverse(lines, start + 1, end - start - 1);
            start = end;
        }
        var backwards = string.Join("\r\n", lines);
        backwards.Should().NotBe(Text);

        var (text, companion) = new FormSerializer().Serialize(Load(backwards), "Form1.frm");
        text.Should().Be(Text);
        companion.Should().Equal(File("frx"));
    }

    [Theory]
    [InlineData("Com")]
    [InlineData("Che")]
    [InlineData("Opt")]
    public void All_five_are_read(string kind)
    {
        var form = Load(Text);
        var all = Button(form, kind + "All");
        all.UnknownRawProperties.Should().BeEmpty();
        // The records are of pictures 4, 3 and 2 pixels wide, and hold 12 bytes before each.
        all.GetPropertyOrDefault(ButtonPictureProperties.DisabledPictureProperty).Should().HaveCount(12 + 54 + 48);
        all.GetPropertyOrDefault(ButtonPictureProperties.DownPictureProperty).Should().HaveCount(12 + 54 + 36);
        all.GetPropertyOrDefault(VBProperties.PictureProperty).Should().HaveCount(12 + 54 + 16);
        all.GetPropertyOrDefault(ButtonPictureProperties.MaskColorProperty).Should().Be(VBColor.FromColor(0xFF, 0, 0xFF));
        all.GetPropertyOrDefault(ButtonPictureProperties.UseMaskColorProperty).Should().BeTrue();

        var none = Button(form, kind + "Default");
        none.GetPropertyOrDefault(ButtonPictureProperties.DownPictureProperty).Should().BeNull();
        none.GetPropertyOrDefault(ButtonPictureProperties.MaskColorProperty).Should().Be(VBColor.FromColor(0xC0, 0xC0, 0xC0));
        none.GetPropertyOrDefault(ButtonPictureProperties.UseMaskColorProperty).Should().BeFalse();
    }

    [Fact]
    public void A_picture_that_grows_moves_the_ones_after_it()
    {
        var form = Load(Text);
        byte[] longer = [.. Button(form, "ComAll").GetPropertyOrDefault(ButtonPictureProperties.DownPictureProperty)!, 1, 2, 3, 4];
        Button(form, "CheAll").SetProperty(ButtonPictureProperties.DisabledPictureProperty, longer);

        var (text, companion) = new FormSerializer().Serialize(form, "Form1.frm");
        var again = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), text, new Sink(), FrxDeserializer.Read(companion!, text))!;
        foreach (var name in new[] { "ComAll", "CheAll", "OptAll" })
            foreach (var property in new[] { ButtonPictureProperties.DisabledPictureProperty, ButtonPictureProperties.DownPictureProperty, VBProperties.PictureProperty })
                Button(again, name).GetPropertyOrDefault(property).Should().Equal(Button(form, name).GetPropertyOrDefault(property));
    }
}
