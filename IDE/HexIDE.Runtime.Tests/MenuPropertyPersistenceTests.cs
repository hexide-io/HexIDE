using HexIDE.IDE;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 measurements: https://github.com/hexide-io/HexIDE/issues/4141
// Save-format measurements: https://github.com/hexide-io/HexIDE/pull/4306.
public class MenuPropertyPersistenceTests
{
    private static FormDefinition Read(string properties) => new FormDeserializer().Deserialize(
        new ProjectDefinition(VBProjectType.EXE, "P"),
        "VERSION 5.00\nBegin VB.Form Form1\n Begin VB.Menu mnuItem\n Caption = \"Item\"\n"
        + properties + "\n End\nEnd\nAttribute VB_Name = \"Form1\"\n", Substitute.For<IDeserializeErrorSink>())!;

    private static string Save(FormDefinition form) => new FormSerializer().Serialize(form, "Form1.frm").frmText.ReplaceLineEndings("\n");

    [Theory]
    [InlineData("^+{F1}", "+^{F1}")]
    [InlineData("{DELETE}", "{DEL}")]
    [InlineData("%{BACKSPACE}", "%{BKSP}")]
    [InlineData("^{INS}", "")]
    [InlineData("+{INS}", "")]
    public void Loaded_shortcut_uses_the_measured_save_spelling(string input, string output)
    {
        var saved = Save(Read(" Shortcut = " + input));
        if (output.Length == 0)
            saved.Should().NotContain("Shortcut");
        else
            saved.Should().Contain("Shortcut        =   " + output + "\n");
    }

    [Fact]
    public void Measured_menu_defaults_are_omitted_even_when_loaded_explicitly()
    {
        Save(Read(" Enabled = -1\n Visible = -1\n HelpContextID = 0\n NegotiatePosition = 0"))
            .Should().NotContainAny("Enabled", "Visible", "HelpContextID", "NegotiatePosition");
    }

    [Fact]
    public void All_properties_follow_the_measured_order()
    {
        var form = Read(" WindowList = -1\n Visible = 0\n Shortcut = ^O\n NegotiatePosition = 2\n Index = 0\n HelpContextID = 7\n Enabled = 0\n Checked = -1");
        var text = Save(form);
        var names = new[] { "Caption", "Checked", "Enabled", "HelpContextID", "Index", "NegotiatePosition", "Shortcut", "Visible", "WindowList" };
        names.Select(n => text.IndexOf(n, StringComparison.Ordinal)).Should().BeInAscendingOrder();
    }

    // VB6 keeps it on a menu at any depth, and on any kind of form. With several, it keeps the last in the file and says nothing. Here all stay:
    // losing a line that somebody set is worse than writing one that VB6 will pass over (measured, #9355).
    [Theory]
    [InlineData("Begin VB.Form F\n")]
    [InlineData("Begin VB.Form F\n   MDIChild        =   -1  'True\n")]
    [InlineData("Begin VB.MDIForm F\n")]
    public void WindowList_stays_on_every_menu_that_has_it(string root)
    {
        for (var set = 0; set < 32; set++)
        {
            string Menu(int one, string name, int depth, string inside = "")
            {
                var indent = new string(' ', 3 * depth);
                return $"{indent}Begin VB.Menu {name} \n{indent}   Caption         =   \"{name}\"\n"
                    + ((set >> one & 1) == 1 ? $"{indent}   WindowList      =   -1  'True\n" : "") + inside + $"{indent}End\n";
            }
            var menus = Menu(0, "mnuWindow", 1, Menu(1, "mnuList", 2, Menu(2, "mnuInner", 3)) + Menu(3, "mnuOther", 2)) + Menu(4, "mnuHelp", 1);
            var form = new FormDeserializer().Deserialize(new ProjectDefinition(VBProjectType.EXE, "P"),
                "VERSION 5.00\n" + root + menus + "End\nAttribute VB_Name = \"F\"\n", Substitute.For<IDeserializeErrorSink>())!;

            Save(form).Should().Contain(menus);
        }
    }
}
