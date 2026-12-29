using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Tests;

/// <summary>A Frame's Appearance and BorderStyle in its file (#8905), beside VB6's own layout of them.</summary>
public class FrameBorderRoundTripTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) => throw new Xunit.Sdk.XunitException(error);
    }

    private const string Plain =
          "   Begin VB.Frame Frame1 \r\n"
        + "      Caption         =   \"Frame1\"\r\n"
        + "      Height          =   975\r\n"
        + "      Left            =   240\r\n"
        + "      TabIndex        =   0\r\n"
        + "      Top             =   240\r\n"
        + "      Width           =   1815\r\n"
        + "   End\r\n";

    private const string FlatWithoutBorder =
          "   Begin VB.Frame Frame1 \r\n"
        + "      Appearance      =   0  'Flat\r\n"
        + "      BorderStyle     =   0  'None\r\n"
        + "      Caption         =   \"Frame1\"\r\n"
        + "      ClipControls    =   0   'False\r\n"
        + "      Height          =   975\r\n"
        + "      Left            =   240\r\n"
        + "      TabIndex        =   0\r\n"
        + "      Top             =   240\r\n"
        + "      Width           =   1815\r\n"
        + "   End\r\n";

    private static FormDefinition Load(string blocks) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            "VERSION 5.00\r\nBegin VB.Form Form1 \r\n" + blocks + "End\r\nAttribute VB_Name = \"Form1\"\r\n", new Sink())!;

    private static ComponentInstance Frame(FormDefinition form) => form.Components.Single(c => c.BaseClass.VBTypeName == "VB.Frame");

    [Theory]
    [InlineData(Plain, VBAppearance._3D, VBBorder.FixedSingle)]
    [InlineData(FlatWithoutBorder, VBAppearance.Flat, VBBorder.None)]
    public void A_Frame_is_read_and_saves_byte_for_byte(string block, VBAppearance appearance, VBBorder border)
    {
        var form = Load(block);
        Frame(form).GetPropertyOrDefault(AppearanceProperty).Should().Be(appearance);
        Frame(form).GetPropertyOrDefault(BorderStyleProperty).Should().Be(border);
        new FormSerializer().Serialize(form, "Form1.frm").Item1.Should().Contain(block);
    }

    [Fact]
    public void Both_set_in_the_designer_are_written_where_VB6_writes_them()
    {
        var form = Load(Plain);
        Frame(form).SetProperty(AppearanceProperty, VBAppearance.Flat);
        Frame(form).SetProperty(BorderStyleProperty, VBBorder.None);
        new FormSerializer().Serialize(form, "Form1.frm").Item1.Should().Contain(
            FlatWithoutBorder.Replace("      ClipControls    =   0   'False\r\n", ""));
    }
}
