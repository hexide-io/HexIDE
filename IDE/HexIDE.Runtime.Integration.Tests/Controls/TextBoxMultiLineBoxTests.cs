using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Controls;

/// <summary>
/// The box the designer and a run build for a TextBox follows its modelled MultiLine (#6775): the file's line, a
/// designer edit, or a spelling VB6 doesn't write, which keeps its line and the raw reading.
/// </summary>
public class TextBoxMultiLineBoxTests
{
    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string _) { } }

    private static ComponentInstance Load(string multiLineLine)
    {
        var source = "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   ClientHeight    =   3015\r\n   ClientWidth     =   4560\r\n"
            + "   Begin VB.TextBox Text1 \r\n      Height          =   735\r\n      Left            =   120\r\n" + multiLineLine
            + "      TabIndex        =   0\r\n      Text            =   \"\"\r\n      Top             =   120\r\n"
            + "      Width           =   1215\r\n   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n";
        var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"), source, new NullSink())!;
        return form.Components.Single(c => c.BaseClass is TextBoxComponentClass);
    }

    [AvaloniaTheory]
    [InlineData("      MultiLine       =   -1  'True\r\n", true)]
    [InlineData("", false)]
    [InlineData("      MultiLine       =   0.5\r\n", true)]
    [InlineData("      MultiLine       =   1&\r\n", false)]
    public void The_built_box_follows_the_file(string multiLineLine, bool multiLine)
    {
        var instance = Load(multiLineLine);

        using var scope = new AwesomeAssertions.Execution.AssertionScope();
        ((VBTextBox)TextBoxComponentClass.Instance.Instantiate(instance)).MultiLine.Should().Be(multiLine);
        ((VBTextBox)TextBoxComponentClass.Instance.InstantiateForDesigner(instance)).MultiLine.Should().Be(multiLine);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_built_box_follows_a_designer_edit(bool multiLine)
    {
        var instance = Load(multiLine ? "" : "      MultiLine       =   -1  'True\r\n");
        instance.SetProperty(VBProperties.MultiLineProperty, multiLine);

        ((VBTextBox)TextBoxComponentClass.Instance.InstantiateForDesigner(instance)).MultiLine.Should().Be(multiLine);
    }
}
