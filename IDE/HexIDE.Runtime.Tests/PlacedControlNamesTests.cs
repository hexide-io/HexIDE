using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The names of renamed UserControls in text that HexIDE can't read in full and writes back as it was (#9259). One left with its old name
/// is a nuisance, and a wrong change to such a file is worse, so anything uncertain stays.
/// </summary>
public class PlacedControlNamesTests
{
    private readonly ProjectDefinition project = new(VBProjectType.EXE, "Project1");

    private ModuleDefinition Add(string name)
    {
        var module = new ModuleDefinition(project, name, ModuleKind.UserControl);
        project.AddModule(module);
        return module;
    }

    private IReadOnlyDictionary<string, ModuleDefinition>? AtRead(params string[] known) =>
        PlacedControlNames.AtRead(project, ProjectLoader.BuildUserControlRegistry(project), known.Contains);

    [Theory]
    [InlineData("Begin Project1.Dial Dial1 ", "Begin Shop.Knob Dial1 ")]
    [InlineData("      Begin Project1.Dial Dial1", "      Begin Shop.Knob Dial1")]
    [InlineData("\tBegin  project1.DIAL   Dial1\t", "\tBegin  Shop.Knob   Dial1\t")]
    public void Only_the_word_after_Begin_changes(string read, string written)
    {
        var dial = Add("Dial");
        var atRead = AtRead();
        (project.Name, dial.Name) = ("Shop", "Knob");

        PlacedControlNames.AsTheyAre(read, atRead).Should().Be(written);
    }

    [Theory]
    [InlineData("   Begin Project1.Dial")]
    [InlineData("   Begin Project1.Dial Dial1 'the big one")]
    [InlineData("   Begin Project1.Dial.1 Dial1 ")]
    [InlineData("   Begin Project1.Dialer Dial1 ")]
    [InlineData("   Begin Project12.Dial Dial1 ")]
    [InlineData("   Begin VB.Frame Dial1 ")]
    [InlineData("   Begin Dial Dial1 ")]
    [InlineData("   BeginProperty Project1.Dial Dial1 ")]
    [InlineData("   Caption         =   \"Begin Project1.Dial Dial1\"")]
    [InlineData("")]
    public void Any_other_line_stays(string line)
    {
        var dial = Add("Dial");
        var atRead = AtRead();
        (project.Name, dial.Name) = ("Shop", "Knob");

        PlacedControlNames.AsTheyAre(line, atRead).Should().Be(line);
    }

    [Fact]
    public void Other_capitals_alone_are_no_new_name()
    {
        var dial = Add("Dial");
        var atRead = AtRead();
        (project.Name, dial.Name) = ("PROJECT1", "DIAL");

        PlacedControlNames.AsTheyAre("Begin Project1.Dial Dial1 ", atRead).Should().Be("Begin Project1.Dial Dial1 ");
    }

    // Whatever the text means by it then, the project has no such control.
    [Fact]
    public void One_that_has_left_the_project_keeps_its_name_there()
    {
        var dial = Add("Dial");
        var atRead = AtRead();
        project.Name = "Shop";
        project.DeleteModule(dial);

        PlacedControlNames.AsTheyAre("Begin Project1.Dial Dial1 ", atRead).Should().Be("Begin Project1.Dial Dial1 ");
    }

    // A new one with the old name isn't what the text meant.
    [Fact]
    public void The_control_that_had_the_name_as_it_was_read_is_meant()
    {
        Add("Dial").Name = "Knob";
        var before = AtRead();
        project.Modules[0].Name = "Dial";
        var atRead = AtRead();
        project.Modules[0].Name = "Knob";
        Add("Dial");

        PlacedControlNames.AsTheyAre("Begin Project1.Dial Dial1 ", atRead).Should().Be("Begin Project1.Knob Dial1 ");
        PlacedControlNames.AsTheyAre("Begin Project1.Dial Dial1 ", before).Should().Be("Begin Project1.Dial Dial1 ");
    }

    [Fact]
    public void Nothing_is_taken_for_certain_where_two_have_one_name_or_the_name_is_another_classs()
    {
        Add("Dial");
        AtRead("Project1.Dial").Should().BeNull();
        AtRead().Should().ContainKey("Project1.Dial");
        Add("DIAL");
        AtRead().Should().BeNull();
    }
}
