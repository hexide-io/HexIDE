using System.IO;
using System.Linq;
using HexIDE.Forms.ViewModels;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Tests.ViewModels;

/// <summary>
/// The Components dialog (#1103). Every expectation is vb6.exe's, measured through its own Components dialog on the oracle
/// VM: the descriptions it lists, where Save Project writes an added <c>Object=</c> line, and the refusal to remove a
/// library a form uses.
/// </summary>
public class ComponentsViewModelTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private static readonly string Ocx6 = ControlLibraries.MSComctlLib.ProjectLine;

    // Form1 holds a ProgressBar, so its header names MSCOMCTL; Form2 holds nothing.
    private static ProjectDefinition Project(bool form1UsesMsComctl, params string[] objectLines)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P1103");
        project.KnownLineKeys.Clear();
        foreach (var line in objectLines)
            project.UnknownPreSectionLines.Add((1, line));
        var header = form1UsesMsComctl ? "Object = \"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"\r\n" : "";
        foreach (var (name, head) in new[] { ("Form1", header), ("Form2", "") })
        {
            var form = new FormDeserializer().Deserialize(project,
                $"VERSION 5.00\r\n{head}Begin VB.Form {name}\r\n   Caption = \"{name}\"\r\nEnd\r\nAttribute VB_Name = \"{name}\"\r\n", new NullSink())!;
            form.AbsolutePath = Path.Join(Path.GetTempPath(), "p1103", name + ".frm");
            project.AddForm(form);
        }
        return project;
    }

    [Fact]
    public void The_dialog_lists_the_libraries_the_component_registry_lists_and_calls_any_other_not_implemented()
    {
        var standIn = new RuntimeLibrary("Stand", "A stand-in library", "{11111111-2222-3333-4444-555555555555}", "1.0", "STAND.OCX", 1,
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["Thing"] = 1 }, constantsResource: "never-read.json");
        var registry = Substitute.For<IComponentRegistry>();
        registry.Libraries.Returns([standIn]);

        var vm = new ComponentsViewModel(Project(form1UsesMsComctl: false, Ocx6), registry);

        vm.Controls.Select(c => (c.Name, c.Location, c.IsSelected, c.CanChange)).Should().Equal(
            ("A stand-in library", "STAND.OCX", false, true),
            ("MSCOMCTL.OCX (not implemented in HexIDE)", "MSCOMCTL.OCX", true, false));
    }

    [Fact]
    public void Each_library_is_listed_under_its_registry_description_and_checked_where_referenced()
    {
        var vm = new ComponentsViewModel(Project(form1UsesMsComctl: true, Ocx6), InBoxRegistry.Create());

        // Keep these measured registry descriptions independent of later library additions.
        vm.Controls.Where(c => c.Library == ControlLibraries.ComctlLib || c.Library == ControlLibraries.MSComctlLib
                || c.Library == ControlLibraries.MSComDlg || c.Library == ControlLibraries.MSComCtl2
                || c.Library == ControlLibraries.RichTextLib || c.Library == ControlLibraries.MSFlexGridLib)
            .Select(c => (c.Name, c.Location, c.IsSelected)).Should().Equal(
            ("Microsoft Common Dialog Control 6.0", "COMDLG32.OCX", false),
            ("Microsoft Windows Common Controls 5.0 (SP2)", "COMCTL32.OCX", false),
            ("Microsoft Windows Common Controls 6.0 (SP6)", "MSCOMCTL.OCX", true),
            ("Microsoft Windows Common Controls-2 6.0 (SP6)", "MSCOMCT2.OCX", false),
            ("MSFLXGRD.OCX", "MSFLXGRD.OCX", false),
            ("RichTextLib", "RICHTX32.OCX", false));
        vm.Controls.Should().OnlyContain(c => c.CanChange);
    }

    /// <summary>A form with a Winsock opens and runs (#6394), but there's none to place: the dialog says so where the project has the library, and doesn't offer it otherwise.</summary>
    [Fact]
    public void A_library_whose_controls_cant_be_used_yet_isnt_offered()
    {
        new ComponentsViewModel(Project(form1UsesMsComctl: false), InBoxRegistry.Create()).Controls.Select(c => c.Location)
            .Should().Contain("COMDLG32.OCX").And.NotContain(["MSWINSCK.OCX", "MSINET.OCX", "MSCOMM32.OCX"]);

        new ComponentsViewModel(Project(form1UsesMsComctl: false, ControlLibraries.MSWinsockLib.ProjectLine), InBoxRegistry.Create()).Controls
            .Single(c => c.Location == "MSWINSCK.OCX").Should().Match<ComponentsComponentViewModel>(c => c.IsSelected && !c.CanChange && c.Name.Contains("not implemented"));
    }

    [Fact]
    public void MsComCtl2_can_be_selected_and_saved_as_a_known_library()
    {
        const string line = "Object={86CF1D34-0C5F-11D2-A9FC-0000F8754DA1}#2.0#0; MSCOMCT2.OCX";
        var project = Project(form1UsesMsComctl: false, line);
        var vm = new ComponentsViewModel(project, InBoxRegistry.Create());
        var row = vm.Controls.Single(c => c.Location == "MSCOMCT2.OCX");

        row.Library.Should().BeSameAs(ControlLibraries.MSComCtl2);
        row.Name.Should().Be("Microsoft Windows Common Controls-2 6.0 (SP6)");
        row.CanChange.Should().BeTrue();
        row.IsSelected.Should().BeTrue();
        ControlLibraries.MSComCtl2.PersistedVersion.Should().Be(393216);
        ControlLibraries.MSComCtl2.TryBare("NoSuchConstant", out _).Should().BeFalse();
        row.Library!.ProjectLine.Should().Be(line);
        row.Library!.FormLine.Should().Be("Object = \"{86CF1D34-0C5F-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCT2.OCX\"");
        ControlLibraries.MSComCtl2.Controls.Keys.Should().BeEquivalentTo("UpDown", "DTPicker", "MonthView", "Animation", "FlatScrollBar");
        InBoxComponentClass.IssueFor("MSComCtl2.UpDown").Should().Be(1093);

        row.IsSelected = false;
        vm.ApplyCommand.Execute(null);
        project.ObjectReferences.Should().BeEmpty();
        row.IsSelected = true;
        vm.ApplyCommand.Execute(null);
        project.ObjectReferences.Select(r => r.File).Should().Equal("MSCOMCT2.OCX");
        new ProjectSerializer().Serialize(project, Path.Join(Path.GetTempPath(), "p1103", "probe.vbp"))
            .Should().Contain(line);
    }

    // Measured: checking 5.0's library and saving the project wrote its line after the Form= lines, and left the line
    // already there after Type=.
    [Fact]
    public void Checking_a_library_writes_its_Object_line_after_the_Form_lines()
    {
        var project = Project(form1UsesMsComctl: true, Ocx6);
        var vm = new ComponentsViewModel(project, InBoxRegistry.Create());

        vm.Controls.Single(c => c.Library == ControlLibraries.ComctlLib).IsSelected = true;
        vm.ApplyCommand.Execute(null);

        var vbp = new ProjectSerializer().Serialize(project, Path.Join(Path.GetTempPath(), "p1103", "probe.vbp"));
        vbp.Should().StartWith("Type=Exe\r\n"
            + "Object={831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0; MSCOMCTL.OCX\r\n"
            + "Form=Form1.frm\r\n"
            + "Form=Form2.frm\r\n"
            + "Object={6B7E6392-850A-101B-AFC0-4210102A8DA7}#1.3#0; COMCTL32.OCX\r\n"
            + "Startup=");
    }

    // Measured: unchecking a library a form uses is refused at once, with "Can't remove control or reference; in use", and
    // the box stays checked.
    [Fact]
    public void Unchecking_a_library_a_form_uses_is_refused_and_the_box_stays_checked()
    {
        var project = Project(form1UsesMsComctl: true, Ocx6);
        var vm = new ComponentsViewModel(project, InBoxRegistry.Create());
        IControlLibrary? refused = null;
        vm.Refused += library => refused = library;

        var row = vm.Controls.Single(c => c.Library == ControlLibraries.MSComctlLib);
        row.IsSelected = false;
        vm.OkCommand.Execute(null);

        refused.Should().BeSameAs(ControlLibraries.MSComctlLib);
        row.IsSelected.Should().BeTrue();
        project.ObjectReferences.Should().ContainSingle();
    }

    [Fact]
    public void Unchecking_a_library_no_form_uses_drops_its_line()
    {
        var project = Project(form1UsesMsComctl: false, Ocx6);
        var vm = new ComponentsViewModel(project, InBoxRegistry.Create());
        var refused = false;
        vm.Refused += _ => refused = true;

        vm.Controls.Single(c => c.Library == ControlLibraries.MSComctlLib).IsSelected = false;
        vm.ApplyCommand.Execute(null);

        refused.Should().BeFalse();
        project.ObjectReferences.Should().BeEmpty();
    }

    // A control library HexIDE doesn't implement is listed, checked, and can't be changed here; Apply leaves its line.
    [Fact]
    public void A_library_HexIDE_does_not_implement_is_listed_and_left_alone()
    {
        const string unknown = "Object={00000000-0000-0000-0000-000000000000}#1.0#0; UNKNOWN.OCX";
        var project = Project(form1UsesMsComctl: false, unknown);
        var vm = new ComponentsViewModel(project, InBoxRegistry.Create());

        var row = vm.Controls.Single(c => c.Library is null);
        row.Name.Should().Be("UNKNOWN.OCX (not implemented in HexIDE)");
        row.IsSelected.Should().BeTrue();
        row.CanChange.Should().BeFalse();

        vm.ApplyCommand.Execute(null);
        project.UnknownPreSectionLines.Select(l => l.RawLine).Should().Contain(unknown);
    }

    [Fact]
    public void Selected_Items_Only_lists_the_checked_libraries()
    {
        var vm = new ComponentsViewModel(Project(form1UsesMsComctl: true, Ocx6), InBoxRegistry.Create()) { ShowOnlySelectedControls = true };

        vm.Controls.Select(c => c.Name).Should().Equal("Microsoft Windows Common Controls 6.0 (SP6)");
    }

    [Fact]
    public void Cancel_changes_nothing()
    {
        var project = Project(form1UsesMsComctl: false, Ocx6);
        var vm = new ComponentsViewModel(project, InBoxRegistry.Create());

        vm.Controls.Single(c => c.Library == ControlLibraries.ComctlLib).IsSelected = true;
        vm.CancelCommand.Execute(null);

        project.ObjectReferences.Select(r => r.File).Should().Equal("MSCOMCTL.OCX");
    }
}
