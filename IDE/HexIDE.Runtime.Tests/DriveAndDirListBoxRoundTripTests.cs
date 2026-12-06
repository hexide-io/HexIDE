using System.Linq;
using HexIDE.IDE;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Tests;

public class DriveAndDirListBoxRoundTripTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) { }
    }

    // VB6 SP6's saved blocks, in their file order (#164, oracle PR #6278).
    private const string EveryProperty =
        "   Begin VB.DriveListBox Drive1 \r\n"
        + "      Appearance      =   0  'Flat\r\n"
        + "      BackColor       =   &H00C0FFFF&\r\n"
        + "      CausesValidation=   0   'False\r\n"
        + "      DragMode        =   1  'Automatic\r\n"
        + "      Enabled         =   0   'False\r\n"
        + "      BeginProperty Font \r\n"
        + "         Name            =   \"Arial\"\r\n"
        + "         Size            =   9.75\r\n"
        + "         Charset         =   0\r\n"
        + "         Weight          =   700\r\n"
        + "         Underline       =   0   'False\r\n"
        + "         Italic          =   -1  'True\r\n"
        + "         Strikethrough   =   0   'False\r\n"
        + "      EndProperty\r\n"
        + "      ForeColor       =   &H000000FF&\r\n"
        + "      Height          =   2430\r\n"
        + "      HelpContextID   =   5\r\n"
        + "      Left            =   240\r\n"
        + "      MousePointer    =   2  'Cross\r\n"
        + "      OLEDropMode     =   1  'Manual\r\n"
        + "      TabIndex        =   0\r\n"
        + "      TabStop         =   0   'False\r\n"
        + "      Tag             =   \"tag\"\r\n"
        + "      ToolTipText     =   \"tip\"\r\n"
        + "      Top             =   240\r\n"
        + "      Visible         =   0   'False\r\n"
        + "      WhatsThisHelpID =   7\r\n"
        + "      Width           =   2535\r\n"
        + "   End\r\n"
        + "   Begin VB.DirListBox Dir1 \r\n"
        + "      Appearance      =   0  'Flat\r\n"
        + "      BackColor       =   &H00C0FFFF&\r\n"
        + "      CausesValidation=   0   'False\r\n"
        + "      DragMode        =   1  'Automatic\r\n"
        + "      Enabled         =   0   'False\r\n"
        + "      BeginProperty Font \r\n"
        + "         Name            =   \"Arial\"\r\n"
        + "         Size            =   9.75\r\n"
        + "         Charset         =   0\r\n"
        + "         Weight          =   700\r\n"
        + "         Underline       =   0   'False\r\n"
        + "         Italic          =   -1  'True\r\n"
        + "         Strikethrough   =   0   'False\r\n"
        + "      EndProperty\r\n"
        + "      ForeColor       =   &H000000FF&\r\n"
        + "      Height          =   2430\r\n"
        + "      HelpContextID   =   5\r\n"
        + "      Left            =   3480\r\n"
        + "      MousePointer    =   2  'Cross\r\n"
        + "      OLEDragMode     =   1  'Automatic\r\n"
        + "      OLEDropMode     =   1  'Manual\r\n"
        + "      TabIndex        =   1\r\n"
        + "      TabStop         =   0   'False\r\n"
        + "      Tag             =   \"tag\"\r\n"
        + "      ToolTipText     =   \"tip\"\r\n"
        + "      Top             =   1185\r\n"
        + "      Visible         =   0   'False\r\n"
        + "      WhatsThisHelpID =   7\r\n"
        + "      Width           =   2535\r\n"
        + "   End\r\n";

    // The defaults-only save in the oracle's "The filesystem controls in VB6's designer" (#164).
    private const string Defaults =
        "   Begin VB.DirListBox Dir1 \r\n"
        + "      Height          =   315\r\n"
        + "      Left            =   2400\r\n"
        + "      TabIndex        =   1\r\n"
        + "      Top             =   2010\r\n"
        + "      Width           =   1215\r\n"
        + "   End\r\n"
        + "   Begin VB.DriveListBox Drive1 \r\n"
        + "      Height          =   315\r\n"
        + "      Left            =   2400\r\n"
        + "      TabIndex        =   0\r\n"
        + "      Top             =   2010\r\n"
        + "      Width           =   1215\r\n"
        + "   End\r\n";

    private static FormDefinition Load(string blocks) =>
        new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            "VERSION 5.00\r\nBegin VB.Form Form1 \r\n" + blocks + "End\r\nAttribute VB_Name = \"Form1\"\r\n", new Sink())!;

    [Theory]
    [InlineData(EveryProperty)]
    [InlineData(Defaults)]
    public void The_filesystem_blocks_save_byte_for_byte(string blocks)
    {
        var (saved, companion) = new FormSerializer().Serialize(Load(blocks), "Form1.frm");
        saved.Should().Contain(blocks);
        companion.Should().BeNull();
    }

    [Theory]
    [InlineData("DriveListBox")]
    [InlineData("DirListBox")]
    public void The_list_box_models_the_saved_properties(string type)
    {
        var control = Load(EveryProperty).Components.Single(c => c.BaseClass.VBTypeName == "VB." + type);
        control.BaseClass.GetType().Name.Should().Be(type + "ComponentClass");
        control.GetPropertyOrDefault(AppearanceProperty).Should().Be(VBAppearance.Flat);
        control.GetPropertyOrDefault(BackColorProperty).Should().Be(VBColor.FromOle(0x00C0FFFF));
        control.GetPropertyOrDefault(ForeColorProperty).Should().Be(VBColor.FromOle(0x000000FF));
        control.GetPropertyOrDefault(FontProperty).Should().Be(new VBFont("Arial", 9.75, bold: true, italic: true));
        control.GetPropertyOrDefault(EnabledProperty).Should().BeFalse();
        control.GetPropertyOrDefault(HeightProperty).Should().Be(162); // 2430 twips
    }

    [Theory]
    [InlineData("DriveListBox", 0)]
    [InlineData("DirListBox", 1)]
    public void The_list_box_models_the_measured_defaults(string type, int tabIndex)
    {
        var control = Load(Defaults).Components.Single(c => c.BaseClass.VBTypeName == "VB." + type);
        control.BaseClass.GetType().Name.Should().Be(type + "ComponentClass");
        control.GetPropertyOrDefault(AppearanceProperty).Should().Be(VBAppearance._3D);
        control.GetPropertyOrDefault(BackColorProperty).Should().Be(VBColor.FromSystemColor(VbSystemColor.Window));
        control.GetPropertyOrDefault(ForeColorProperty).Should().Be(VBColor.FromSystemColor(VbSystemColor.Windowtext));
        control.GetPropertyOrDefault(FontProperty).Should().Be(new VBFont("MS Sans Serif", 8.25));
        control.GetPropertyOrDefault(EnabledProperty).Should().BeTrue();
        control.GetPropertyOrDefault(TabStopProperty).Should().BeTrue();
        control.GetPropertyOrDefault(TabIndexProperty).Should().Be(tabIndex);
        control.GetPropertyOrDefault(MousePointerProperty).Should().Be(VBCursorType.Default);
        control.BaseClass.PropertiesByName.Keys.Should().NotContain(
            ["Drive", "Path", "List", "ListCount", "ListIndex", "MultiSelect"]);
    }
}
