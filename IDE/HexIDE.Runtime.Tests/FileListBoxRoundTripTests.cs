using System.Linq;
using HexIDE.IDE;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using static HexIDE.Runtime.Components.FileListBoxProperties;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Tests;

public class FileListBoxRoundTripTests
{
    private sealed class Sink : IDeserializeErrorSink
    {
        public void LogError(string error) { }
    }

    // VB6 SP6's saved block, from the oracle's "The filesystem controls in VB6's designer" (#164).
    private const string EveryProperty =
        "   Begin VB.FileListBox File1 \r\n"
        + "      Appearance      =   0  'Flat\r\n"
        + "      Archive         =   0   'False\r\n"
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
        + "      Hidden          =   -1  'True\r\n"
        + "      Left            =   3480\r\n"
        + "      MousePointer    =   2  'Cross\r\n"
        + "      MultiSelect     =   2  'Extended\r\n"
        + "      Normal          =   0   'False\r\n"
        + "      OLEDragMode     =   1  'Automatic\r\n"
        + "      OLEDropMode     =   1  'Manual\r\n"
        + "      Pattern         =   \"*.txt;*.frm\"\r\n"
        + "      ReadOnly        =   0   'False\r\n"
        + "      System          =   -1  'True\r\n"
        + "      TabIndex        =   2\r\n"
        + "      TabStop         =   0   'False\r\n"
        + "      Tag             =   \"tag\"\r\n"
        + "      ToolTipText     =   \"tip\"\r\n"
        + "      Top             =   1185\r\n"
        + "      Visible         =   0   'False\r\n"
        + "      WhatsThisHelpID =   7\r\n"
        + "      Width           =   2535\r\n"
        + "   End\r\n";

    private const string Defaults =
        "   Begin VB.FileListBox File1 \r\n"
        + "      Height          =   480\r\n"
        + "      Left            =   2400\r\n"
        + "      TabIndex        =   2\r\n"
        + "      Top             =   2010\r\n"
        + "      Width           =   1215\r\n"
        + "   End\r\n";

    private static FormDefinition Load(string block)
    {
        // The oracle form's two other controls fill the tab stops before File1's TabIndex of 2.
        const string precedingTabStops =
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
        return new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
            "VERSION 5.00\r\nBegin VB.Form Form1 \r\n" + block + precedingTabStops
            + "End\r\nAttribute VB_Name = \"Form1\"\r\n", new Sink())!;
    }

    [Theory]
    [InlineData(EveryProperty)]
    [InlineData(Defaults)]
    public void The_FileListBox_block_saves_byte_for_byte(string block)
    {
        var (saved, companion) = new FormSerializer().Serialize(Load(block), "Form1.frm");
        saved.Should().Contain(block);
        companion.Should().BeNull();
    }

    [Theory]
    [InlineData(EveryProperty, false, true, VBMultiSelect.Extended, false, "*.txt;*.frm", false, true)]
    [InlineData(Defaults, true, false, VBMultiSelect.None, true, "*.*", true, false)]
    public void The_FileListBox_models_its_seven_properties(string block, bool archive, bool hidden, VBMultiSelect multiSelect,
        bool normal, string pattern, bool readOnly, bool system)
    {
        var file = Load(block).Components.Single(c => c.BaseClass.VBTypeName == "VB.FileListBox");
        file.BaseClass.Should().BeOfType<FileListBoxComponentClass>();
        var properties = file.BaseClass.PropertiesByName;
        file.GetPropertyOrDefault(ArchiveProperty).Should().Be(archive);
        file.GetPropertyOrDefault(HiddenProperty).Should().Be(hidden);
        file.GetPropertyOrDefault(MultiSelectProperty).Should().Be(multiSelect);
        file.GetPropertyOrDefault(NormalProperty).Should().Be(normal);
        file.GetPropertyOrDefault(PatternProperty).Should().Be(pattern);
        file.GetPropertyOrDefault(ReadOnlyProperty).Should().Be(readOnly);
        file.GetPropertyOrDefault(SystemProperty).Should().Be(system);
        properties.Keys.Should().NotContain(["List", "ItemData", "Locked", "RightToLeft", "Style", "Columns"]);
    }
}
