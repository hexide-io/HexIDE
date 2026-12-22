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

    private const string ReadChildrenEnabled = "Debug.Print Child1.Enabled, Child2.Enabled, Child3.Enabled";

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

    // #7537: the rule measured for an UpDown and a FlatScrollBar in a-controls-enabled-inside-a-disabled-container.md.
    [AvaloniaTheory]
    [InlineData("MSComCtl2.UpDown")]
    [InlineData("MSComCtl2.FlatScrollBar")]
    [InlineData("MSComCtl2.Animation")] // #7691 extends the container rule to Animation and MonthView.
    [InlineData("MSComCtl2.MonthView")]
    public async Task A_disabled_container_masks_both_child_assignments(string type)
    {
        using var run = StartCarried(type, Container("Frame", "Frame1", 0, enabled: false, Block(type, "Child1", 0)));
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

    // #7691, a-controls-enabled-inside-a-disabled-container.md. SP6 native and p-code read the same at Load and Show.
    [AvaloniaTheory]
    [InlineData("MSComCtl2.Animation", true)]
    [InlineData("MSComCtl2.Animation", false)]
    [InlineData("MSComCtl2.MonthView", true)]
    [InlineData("MSComCtl2.MonthView", false)]
    public async Task Carried_children_read_saved_container_states_at_startup(string type, bool duringLoad)
    {
        using var run = StartCarriedProbe(type);
        if (!duringLoad)
        {
            run.Window.UpdateLayout();
            run.Lib.Printed.Clear();
            await run.Code(ReadChildrenEnabled);
        }

        AssertNoErrors(run);
        run.Lib.Printed.Select(value => value.Value).Should().Equal(false, false, true);
    }

    // #7691, oracle PR #7716. The third frame starts enabled and is disabled along with the other two.
    [AvaloniaTheory]
    [InlineData("MSComCtl2.Animation", true)]
    [InlineData("MSComCtl2.Animation", false)]
    [InlineData("MSComCtl2.MonthView", true)]
    [InlineData("MSComCtl2.MonthView", false)]
    public async Task Carried_children_follow_container_changes(string type, bool enabled)
    {
        using var run = StartCarriedProbe(type);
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
        await run.Code(ReadChildrenEnabled);
        AssertNoErrors(run);
        run.Lib.Printed.Select(value => value.Value).Should().Equal(enabled, enabled, enabled);
    }

    // #7691: on an enabled form the control reads its own setting.
    [AvaloniaTheory]
    [InlineData("MSComCtl2.Animation")]
    [InlineData("MSComctlLib.Toolbar")]
    [InlineData("MSComCtl2.MonthView")]
    public async Task A_control_on_an_enabled_form_reads_its_own_disabled_setting(string type)
    {
        using var run = Start(Block(type, "Child1", 0));
        await run.Code("""
            Child1.Enabled = False
            Debug.Print Child1.Enabled
            """);

        AssertNoErrors(run);
        run.Lib.Printed.Select(value => value.Value).Should().Equal(false);
        run.Named("Child1").IsEnabled.Should().BeFalse();
    }

    // #1095, in-box-controls-the-monthview.md ("The rest"). All three measured numbers read back True.
    [AvaloniaTheory]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("-1")]
    public async Task MonthView_retains_measured_numeric_enabled_conversions(string setting)
    {
        using var run = Start(Block("MSComCtl2.MonthView", "Child1", 0));
        // Disabled first, so an assignment that did nothing would read False.
        await run.Code($"""
            Child1.Enabled = False
            Debug.Print Child1.Enabled
            Child1.Enabled = {setting}
            Debug.Print Child1.Enabled
            """);

        AssertNoErrors(run);
        run.Lib.Printed.Select(value => value.Value).Should().Equal(false, true);
        run.Named("Child1").IsEnabled.Should().BeTrue();
    }

    // #7691: a Toolbar can't be saved in, or moved straight into, a Frame or PictureBox here, so it goes in through a
    // UserControl. VB6 was measured with the Toolbar directly in the container, and reads the same.
    [AvaloniaTheory]
    [InlineData("Frame")]
    [InlineData("PictureBox")]
    public async Task A_Toolbar_reads_Enabled_through_a_disabled_container(string container)
    {
        using var run = new UserControlKeyTests.Run("ControlContainer = -1", controlName: "UserControl1",
            blocks: Container(container, "Holder1", 0, enabled: false, UserControlKeyTests.Block("P.UserControl1", "UserControl11", 0))
                + Block("MSComctlLib.Toolbar", "Child1", 1));
        await run.Code("""
            Set Child1.Container = UserControl11
            Debug.Print Child1.Enabled
            Holder1.Enabled = True
            Debug.Print Child1.Enabled
            Holder1.Enabled = False
            Debug.Print Child1.Enabled
            """);

        AssertNoErrors(run);
        run.Lib.Printed.Select(value => value.Value).Should().Equal(false, true, false);
    }

    private static UserControlKeyTests.Run StartCarriedProbe(string type) => StartCarried(type,
        Container("Frame", "Frame1", 0, enabled: false, Block(type, "Child1", 0))
        + Container("PictureBox", "Picture1", 1, enabled: false, Block(type, "Child2", 0))
        + Container("Frame", "Frame3", 2, enabled: true, Block(type, "Child3", 0)),
        $"""
        Private Sub Form_Load()
            {ReadChildrenEnabled}
        End Sub
        """);

    // A top-aligned Toolbar's carried block has a runtime reader for the MonthViews inside its containers.
    private static UserControlKeyTests.Run StartCarried(string type, string blocks, string code = "") =>
        Start(type == "MSComCtl2.MonthView"
            ? UserControlKeyTests.Block("MSComctlLib.Toolbar", "Toolbar1", 0, blocks, extra: "Align = 1")
            : blocks, code);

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
