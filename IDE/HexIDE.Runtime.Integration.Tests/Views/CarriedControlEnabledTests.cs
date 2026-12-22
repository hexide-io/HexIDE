using System.Linq;
using System.Threading.Tasks;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class CarriedControlEnabledTests
{
    private const string ReadEnabled = """
        Debug.Print Frame1.Enabled, UpDown1.Enabled, FlatScrollBar1.Enabled, Text1.Enabled
        Debug.Print Picture1.Enabled, UpDown2.Enabled, Text2.Enabled
        Debug.Print Frame3.Enabled, UpDown3.Enabled, Text3.Enabled
        """;

    // #7537, VB6 SP6 native and p-code (oracle PR #7662). The first row was read both in Form_Load and after Show.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Saved_container_states_are_read_at_startup(bool duringLoad)
    {
        using var run = StartProbe();
        if (!duringLoad)
        {
            run.Window.UpdateLayout();
            run.Lib.Printed.Clear();
            await run.Code(ReadEnabled);
        }

        AssertNoErrors(run);
        run.Lib.Printed.Select(value => value.Value)
            .Should().Equal(false, false, false, false, false, false, false, true, true, true);
    }

    // #7537, oracle PR #7662. The third frame starts enabled and is disabled along with the other two.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reads_follow_changes_to_container_enabled(bool enabled)
    {
        using var run = StartProbe();
        run.Window.UpdateLayout();
        await run.Code("""
            Frame1.Enabled = True
            Picture1.Enabled = True
            """);
        if (!enabled)
        {
            await run.Code("""
                Frame1.Enabled = False
                Picture1.Enabled = False
                Frame3.Enabled = False
                """);
        }

        run.Lib.Printed.Clear();
        await run.Code(ReadEnabled);
        AssertNoErrors(run);
        run.Lib.Printed.Select(value => value.Value).Should().Equal(Enumerable.Repeat<object>(enabled, 10));
    }

    // #7537 applies the shared rule in a-controls-enabled-inside-a-disabled-container.md to carried controls.
    [AvaloniaTheory]
    [InlineData("MSComCtl2.UpDown")]
    [InlineData("MSComCtl2.FlatScrollBar")]
    [InlineData("MSComCtl2.Animation")]
    public async Task A_disabled_container_masks_both_child_assignments(string type)
    {
        using var run = Start(Container("Frame", "Frame1", 0, enabled: false, Block(type, "Child1", 0)));
        await run.Code("""
            Child1.Enabled = False
            Debug.Print Child1.Enabled
            Frame1.Enabled = True
            Debug.Print Child1.Enabled
            Frame1.Enabled = False
            Child1.Enabled = True
            Debug.Print Child1.Enabled
            Frame1.Enabled = True
            Debug.Print Child1.Enabled
            """);

        AssertNoErrors(run);
        run.Lib.Printed.Select(value => value.Value).Should().Equal(false, false, false, true);
    }

    // The saved Toolbar and MonthView readers load top-level blocks. Move them into a project container at run time
    // to exercise the same Enabled rule (#7537) without relying on a nested saved block.
    [AvaloniaTheory]
    [InlineData("MSComctlLib.Toolbar")]
    [InlineData("MSComCtl2.MonthView")]
    public async Task A_moved_carried_control_reads_through_its_new_ancestors(string type)
    {
        var holder = Block("P.Holder", "Holder1", 0);
        var blocks = Container("Frame", "Frame1", 0, enabled: false, holder)
            + UserControlKeyTests.Block(type, "Child1", 2);
        using var run = new UserControlKeyTests.Run("ControlContainer = -1", controlName: "Holder", blocks: blocks);
        await run.Code("""
            Set Child1.Container = Holder1
            Debug.Print Child1.Container Is Holder1
            Debug.Print Child1.Enabled
            Frame1.Enabled = True
            Debug.Print Child1.Enabled
            """);

        AssertNoErrors(run);
        run.Lib.Printed.Select(value => value.Value).Should().Equal(true, false, true);
    }

    private static UserControlKeyTests.Run StartProbe() => Start(
        Container("Frame", "Frame1", 0, enabled: false,
            Block("MSComCtl2.UpDown", "UpDown1", 0) + Block("MSComCtl2.FlatScrollBar", "FlatScrollBar1", 1) + Block("VB.TextBox", "Text1", 2))
        + Container("PictureBox", "Picture1", 1, enabled: false, Block("MSComCtl2.UpDown", "UpDown2", 0) + Block("VB.TextBox", "Text2", 1))
        + Container("Frame", "Frame3", 2, enabled: true, Block("MSComCtl2.UpDown", "UpDown3", 0) + Block("VB.TextBox", "Text3", 1)),
        $"""
        Private Sub Form_Load()
            {ReadEnabled}
        End Sub
        """);

    private static string Block(string type, string name, int tab) =>
        UserControlKeyTests.Block(type, name, tab, extra: "Enabled = -1");

    private static string Container(string type, string name, int row, bool enabled, string children) =>
        $"""
        Begin VB.{type} {name}
            Top = {row * 1800}
            Width = 3600
            Height = 1800
            Enabled = {(enabled ? -1 : 0)}
        {children}
        End

        """;

    private static UserControlKeyTests.Run Start(string blocks, string code = "")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var source = $"""
            VERSION 5.00
            Begin VB.Form Form1
                ClientWidth = 4560
                ClientHeight = 5505
            {blocks}
            End
            Attribute VB_Name = "Form1"
            {code}
            """;
        var form = new FormDeserializer().Deserialize(project, source.ReplaceLineEndings("\r\n"), new UserControlKeyTests.Sink())!;
        project.AddForm(form);
        return new UserControlKeyTests.Run(form);
    }

    private static void AssertNoErrors(UserControlKeyTests.Run run)
    {
        run.Faults.Should().BeEmpty();
        run.CompileErrors.Should().BeEmpty();
        run.RunTimeErrors.Should().BeEmpty();
    }
}
