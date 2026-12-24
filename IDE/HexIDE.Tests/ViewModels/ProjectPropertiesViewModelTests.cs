using HexIDE.Forms.ViewModels;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.ViewModels;

public class ProjectPropertiesViewModelTests
{

    /// <summary>
    /// A validator that objects to nothing. These tests are about the dialog's other fields; the naming
    /// rules have their own, in <c>ProjectNameRefusalTests</c>.
    /// </summary>
    private static string? NoNameObjection(string _) => null;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Apply_NoStartupObject_PreservesStartup(bool editDescription)
    {
        // #3730: accepting unrelated properties must not choose Sub Main on the user's behalf.
        var project = TestHelpers.CreateProject("Proj");
        project.StartupFormName = "(None)";
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);
        if (editDescription)
            vm.ProjectDescription = "Tide tables";

        vm.Apply(project);

        project.StartsAtSubMain.Should().BeFalse();
        project.StartupForm.Should().BeNull();
        project.StartupFormName.Should().Be("(None)");
        vm.SelectedStartupObject.Should().BeNull();
        project.Description.Should().Be(editDescription ? "Tide tables" : "");
    }

    [Fact]
    public void Apply_ImpliedSubMain_ShowsItAndKeepsTheFilesLine()
    {
        // #8012: the file names a form the project doesn't have, so it starts at Sub Main, which nobody chose.
        var project = StandInForms.CreateProjectWithForm("Proj", "MainForm");
        project.StartupFormName = "Form9";
        project.SubMainIsImplied = true;
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);
        vm.SelectedStartupObject.Should().Be(ProjectStartupObjectViewModel.SubMain);
        vm.ProjectDescription = "Tide tables";

        vm.Apply(project);

        project.StartsAtSubMain.Should().BeTrue();
        project.SubMainIsImplied.Should().BeTrue();
    }

    [Fact]
    public void Apply_NoSelectedRow_PreservesExistingStartup()
    {
        var project = StandInForms.CreateProjectWithForm("Proj", "MainForm");
        var startup = project.StartupForm;
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);
        vm.SelectedStartupObject = null;

        vm.Apply(project);

        project.StartupForm.Should().BeSameAs(startup);
        project.StartsAtSubMain.Should().BeFalse();
    }

    [Fact]
    public void Apply_GeneralPropertiesOnly_PreservesProjectTypeAndStartupObject()
    {
        var project = StandInForms.CreateProjectWithForm("Original", "MainForm");
        var startup = project.StartupForm;
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection, generalPropertiesOnly: true);
        vm.ProjectName = "Updated";
        vm.ProjectDescription = "New description";
        vm.SelectedProjectType = VBProjectType.OleDll;
        vm.SelectedStartupObject = ProjectStartupObjectViewModel.SubMain;

        vm.Apply(project);

        project.Name.Should().Be("Updated");
        project.Description.Should().Be("New description");
        project.ProjectType.Should().Be(VBProjectType.EXE);
        project.StartupForm.Should().BeSameAs(startup);
        project.StartsAtSubMain.Should().BeFalse();
        vm.CanSetVb6Properties.Should().BeFalse();
    }

    [Fact]
    public void Title_IncludesProjectName()
    {
        var project = TestHelpers.CreateProject("MyApp");
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);

        vm.Title.Should().Contain("MyApp");
    }

    [Fact]
    public void CanResize_IsFalse()
    {
        var project = TestHelpers.CreateProject();
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);

        vm.CanResize.Should().BeFalse();
    }

    [Fact]
    public void ProjectName_InitializedFromProjectDefinition()
    {
        var project = TestHelpers.CreateProject("SomeProject");
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);

        vm.ProjectName.Should().Be("SomeProject");
    }

    [Fact]
    public void ProjectDescription_InitializedFromProjectDefinition()
    {
        var project = TestHelpers.CreateProject("Proj");
        project.Description = "A test description";
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);

        vm.ProjectDescription.Should().Be("A test description");
    }

    [Fact]
    public void SelectedProjectType_InitializedFromProjectDefinition()
    {
        var project = TestHelpers.CreateProject();
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);

        vm.SelectedProjectType.Should().Be(VBProjectType.EXE);
    }

    [Fact]
    public void StartupObjects_PopulatedFromProjectForms()
    {
        var project = TestHelpers.CreateProject("Proj");
        var form1 = new FormDefinition(project, StandInFormClass.Instance, "Form1");
        project.AddForm(form1);
        var form2 = new FormDefinition(project, StandInFormClass.Instance, "Form2");
        project.AddForm(form2);

        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);

        // Sub Main leads the list and every form follows in project order — VB6's own arrangement (#210).
        // This asserted exactly two entries before Sub Main became selectable; the forms are still all
        // there and still in order, they are simply no longer first.
        vm.StartupObjects.Should().HaveCount(3);
        vm.StartupObjects[0].IsSubMain.Should().BeTrue();
        vm.StartupObjects[1].Form.Should().Be(form1);
        vm.StartupObjects[2].Form.Should().Be(form2);
    }

    [Fact]
    public void SelectedStartupObject_MatchesProjectStartupForm()
    {
        var project = StandInForms.CreateProjectWithForm("Proj", "MainForm");
        var startupForm = project.StartupForm;

        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);

        vm.SelectedStartupObject.Should().NotBeNull();
        vm.SelectedStartupObject!.Form.Should().Be(startupForm);
    }

    [Fact]
    public void OkCommand_CanExecute_WhenProjectNameIsNotEmpty()
    {
        var project = TestHelpers.CreateProject("NonEmpty");
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);

        vm.OkCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void OkCommand_CannotExecute_WhenProjectNameIsEmpty()
    {
        var project = TestHelpers.CreateProject("NonEmpty");
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);

        vm.ProjectName = "";

        vm.OkCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void OkCommand_FiresCloseRequestedTrue()
    {
        var project = TestHelpers.CreateProject();
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);
        bool? receivedValue = null;
        vm.CloseRequested += val => receivedValue = val;

        vm.OkCommand.Execute(null);

        receivedValue.Should().BeTrue();
    }

    [Fact]
    public void CancelCommand_FiresCloseRequestedFalse()
    {
        var project = TestHelpers.CreateProject();
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);
        bool? receivedValue = null;
        vm.CloseRequested += val => receivedValue = val;

        vm.CancelCommand.Execute(null);

        receivedValue.Should().BeFalse();
    }

    [Fact]
    public void Apply_WritesBackName()
    {
        var project = TestHelpers.CreateProject("Original");
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);
        vm.ProjectName = "Updated";

        var target = TestHelpers.CreateProject("Target");
        vm.Apply(target);

        target.Name.Should().Be("Updated");
    }

    [Fact]
    public void Apply_WritesBackDescription()
    {
        var project = TestHelpers.CreateProject();
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);
        vm.ProjectDescription = "New description";

        var target = TestHelpers.CreateProject();
        vm.Apply(target);

        target.Description.Should().Be("New description");
    }

    [Fact]
    public void Apply_WritesBackProjectType()
    {
        var project = TestHelpers.CreateProject();
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);
        vm.SelectedProjectType = VBProjectType.EXE;

        var target = TestHelpers.CreateProject();
        vm.Apply(target);

        target.ProjectType.Should().Be(VBProjectType.EXE);
    }

    [Fact]
    public void Apply_WritesBackStartupForm()
    {
        var project = StandInForms.CreateProjectWithForm("Proj", "Form1");
        var vm = new ProjectPropertiesViewModel(project, NoNameObjection);

        var target = TestHelpers.CreateProject("Target");
        vm.Apply(target);

        target.StartupForm.Should().Be(vm.SelectedStartupObject?.Form);
    }
}
