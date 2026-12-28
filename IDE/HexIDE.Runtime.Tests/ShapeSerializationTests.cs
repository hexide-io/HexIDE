using System.Linq;
using System.Text;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// The absent default and explicit button-face cases in https://github.com/hexide-io/HexIDE/issues/8351 (#8006).
public class ShapeSerializationTests
{
    private static string Source(string shapeProperties) =>
        "VERSION 5.00\r\n"
        + "Begin VB.Form Form1 \r\n"
        + "   ClientHeight    =   1500\r\n"
        + "   ClientWidth     =   1800\r\n"
        + "   ScaleHeight     =   1500\r\n"
        + "   ScaleWidth      =   1800\r\n"
        + "   Begin VB.Shape Shape1 \r\n"
        + shapeProperties
        + "      Height          =   600\r\n"
        + "      Left            =   600\r\n"
        + "      Top             =   300\r\n"
        + "      Width           =   600\r\n"
        + "   End\r\n"
        + "End\r\n"
        + "Attribute VB_Name = \"Form1\"\r\n";

    [Theory]
    [InlineData("")]
    [InlineData("      BackColor       =   &H8000000F&\r\n")]
    [InlineData("      DrawMode        =   7  'Invert\r\n")] // Measured in the-line-control.md.
    public void An_untouched_Shape_round_trips_byte_for_byte(string line)
    {
        var source = Source(line);
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new ErrorSink())!;
        var saved = new FormSerializer().Serialize(form, "Form1.frm").frmText;

        Encoding.ASCII.GetBytes(saved).Should().Equal(Encoding.ASCII.GetBytes(source));
    }

    [Fact]
    public void A_new_Shape_does_not_write_a_BackColor_line()
    {
        var form = FormDefinition.NewForm(new ProjectDefinition(VBProjectType.EXE, "P"), FormComponentClass.Instance, "Form1");
        var root = form.Components.Single();
        var shape = new ComponentInstance(ShapeComponentClass.Instance, "Shape1");
        shape.SetContainer(root);
        form.UpdateComponents([root, shape]);

        var saved = new FormSerializer().Serialize(form, "Form1.frm").frmText;
        saved.Should().Contain("Begin VB.Shape Shape1").And.NotContain("BackColor");
    }

    private sealed class ErrorSink : IDeserializeErrorSink
    {
        public void LogError(string message) => throw new System.InvalidOperationException(message);
    }
}
