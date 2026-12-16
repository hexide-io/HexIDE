using System.Linq;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A control's design-time Index is written in VB6's property columns (#2701).
/// </summary>
public class ControlArrayIndexSerializationTests
{
    // Index layout measured by hexide-mcp on Windows, #2701 round-2 review.
    [Theory]
    [InlineData("new")]
    [InlineData("move")]
    [InlineData("untouched")]
    public void Saved_Index_uses_VB6_property_columns(string edit)
    {
        const string source = "VERSION 5.00\r\n"
            + "Begin VB.Form Form1 \r\n"
            + "   ClientHeight    =   3015\r\n   ClientWidth     =   4560\r\n"
            + "   ScaleHeight     =   3015\r\n   ScaleWidth      =   4560\r\n"
            + "   Begin VB.Timer Timer1 \r\n"
            + "      Index           =   1\r\n"
            + "   End\r\n"
            + "End\r\n"
            + "Attribute VB_Name = \"Form1\"\r\n";
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var input = source;
        if (edit == "new") input = input.Replace("      Index           =   1\r\n", "");
        var form = new FormDeserializer().Deserialize(project, input, Substitute.For<IDeserializeErrorSink>())!;
        var control = form.Components.Single(c => c.BaseClass is TimerComponentClass);
        if (edit != "untouched") control.SetUntypedProperty(VBProperties.DesignIndexProperty, "5");
        var output = new FormSerializer().Serialize(form, "Form1.frm").frmText;
        var edited = source.Replace("Index           =   1", "Index           =   5", StringComparison.Ordinal);
        output.Should().Be(edit == "untouched" ? source : edited);
    }
}
