using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>Alignment and Style of a CheckBox and an OptionButton in their form's file (#8902).</summary>
public class MarkStyleRoundTripTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new Xunit.Sdk.XunitException(error);
    }

    private static string Block(string kind, bool set) =>
        $"   Begin VB.{kind} c \r\n"
        + (set ? "      Alignment       =   1  'Right Justify\r\n" : "")
        + "      Caption         =   \"c\"\r\n"
        + "      Height          =   495\r\n"
        + "      Left            =   240\r\n"
        + (set ? "      Style           =   1  'Graphical\r\n" : "")
        + "      TabIndex        =   0\r\n"
        + "      Top             =   240\r\n"
        + "      Width           =   1455\r\n"
        + "   End\r\n";

    private static FormDefinition Load(string block) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            "VERSION 5.00\r\nBegin VB.Form Form1 \r\n" + block + "End\r\nAttribute VB_Name = \"Form1\"\r\n", new Sink())!;

    private static ComponentInstance Mark(FormDefinition form) => form.Components.Single(c => c.BaseClass.VBTypeName != "VB.Form");

    [Theory]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    public void Both_are_read_and_save_byte_for_byte(string kind)
    {
        var form = Load(Block(kind, set: true));
        Mark(form).GetPropertyOrDefault(CommandButtonProperties.MarkAlignmentProperty).Should().Be(VBMarkAlignment.RightJustify);
        Mark(form).GetPropertyOrDefault(CommandButtonProperties.ButtonStyleProperty).Should().Be(VBButtonStyle.Graphical);
        Mark(form).UnknownRawProperties.Should().BeEmpty();
        new FormSerializer().Serialize(form, "Form1.frm").Item1.Should().Contain(Block(kind, set: true));
    }

    [Theory]
    [InlineData("CheckBox")]
    [InlineData("OptionButton")]
    public void Set_in_the_designer_they_are_written_where_VB6_writes_them(string kind)
    {
        var form = Load(Block(kind, set: false));
        new FormSerializer().Serialize(form, "Form1.frm").Item1.Should().Contain(Block(kind, set: false));
        Mark(form).SetProperty(CommandButtonProperties.MarkAlignmentProperty, VBMarkAlignment.RightJustify);
        Mark(form).SetProperty(CommandButtonProperties.ButtonStyleProperty, VBButtonStyle.Graphical);
        new FormSerializer().Serialize(form, "Form1.frm").Item1.Should().Contain(Block(kind, set: true));
    }

    [Fact]
    public void Every_Alignment_has_the_name_the_Properties_window_shows()
    {
        foreach (var value in System.Enum.GetValues<VBMarkAlignment>())
            typeof(VBMarkAlignment).GetField(value.ToString())!.GetCustomAttributes(typeof(Vb6NameAttribute), false).Should().NotBeEmpty();
    }
}
