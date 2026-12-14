using System.Linq;
using System.Text;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>A form read without its project's UserControl carries that control's block and writes it back byte for byte.</summary>
public class UserControlCarriedBlockTests
{
    private const string LabelLine = "      Label           =   \"hello\"\r\n";
    private const string LevelLine = "      Level           =   7\r\n";
    private const string ExtentYLine = "      _ExtentY        =   1058\r\n";

    // VB6 SP6's two saves: docs/vb6-fidelity-oracle/a-usercontrols-own-propertybag.md (#5844, oracle PR #5848).
    private static string Form5(string ownProperties) =>
        "VERSION 5.00\r\nBegin VB.Form Form5 \r\n"
        + "   Caption         =   \"Form5\"\r\n   ClientHeight    =   1500\r\n   ClientWidth     =   3000\r\n"
        + "   ScaleHeight     =   1500\r\n   ScaleWidth      =   3000\r\n"
        + "   Begin MvceUc.UserControl1 Widget1 \r\n"
        + "      Height          =   600\r\n      Left            =   120\r\n      TabIndex        =   0\r\n"
        + "      Top             =   120\r\n      Width           =   1500\r\n      _ExtentX        =   2646\r\n"
        + ExtentYLine + ownProperties + "   End\r\nEnd\r\nAttribute VB_Name = \"Form5\"\r\n";

    [Fact]
    public void Reading_Form5_on_its_own_preserves_the_carried_block()
    {
        var original = Form5(LabelLine + LevelLine);
        var project = new ProjectDefinition(VBProjectType.EXE, "MvceUc");
        var form = new FormDeserializer().Deserialize(project, original, Substitute.For<IDeserializeErrorSink>())!;

        form.Components.Single().PreservedChildSubtrees.Should().ContainSingle();
        var (saved, _) = new FormSerializer().Serialize(form, "Form5.frm");
        Encoding.ASCII.GetBytes(saved).Should().Equal(Encoding.ASCII.GetBytes(original));
    }
}
