using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Runtime.Tests;

public sealed class NestedUserControlSerializationTests : IDisposable
{
    private readonly string dir = ResolvedTemp.CreateDirectory("hexide-nested-uc-");

    public void Dispose() => Directory.Delete(dir, recursive: true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_measured_nested_project_round_trips_byte_for_byte(bool innerFirst)
    {
        var path = NestedUserControlProject.WritePair(dir, innerFirst);
        var project = await Load(path);

        AssertSaveBytes(project, path);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_cycle_keeps_its_back_edge_carried_on_open_and_reread(bool mutual)
    {
        NestedUserControlProject.Write(dir, "A.ctl", NestedUserControlProject.Control("A",
            mutual ? NestedUserControlProject.Placed("B", "B1") : NestedUserControlProject.Placed("A", "A1")));
        if (mutual)
            NestedUserControlProject.Write(dir, "B.ctl", NestedUserControlProject.Control("B", NestedUserControlProject.Placed("A", "A1")));
        var path = NestedUserControlProject.WriteProject(dir, "A", mutual ? ["A", "B"] : ["A"]);
        var project = await Load(path);
        var blocked = project.Modules.Single(m => m.Name == (mutual ? "B" : "A"));

        blocked.FormPart!.UnknownChildSubtreeTexts.Should().ContainSingle().Which.Should().Contain("Begin p6584.A A1");
        AssertSaveBytes(project, path);

        var fresh = new Vb6ProjectFileFormat().ReadDesignerPart(project, File.ReadAllText(blocked.AbsolutePath!),
            null, Substitute.For<IDeserializeErrorSink>());
        fresh!.UnknownChildSubtreeTexts.Should().ContainSingle().Which.Should().Contain("Begin p6584.A A1");
    }

    [Fact]
    public async Task Three_levels_load_the_final_inner_definition_and_round_trip()
    {
        NestedUserControlProject.Write(dir, "A.ctl", NestedUserControlProject.Control("A", NestedUserControlProject.Placed("B", "B1")));
        NestedUserControlProject.Write(dir, "B.ctl", NestedUserControlProject.Control("B", NestedUserControlProject.Placed("C", "C1")));
        NestedUserControlProject.Write(dir, "C.ctl", NestedUserControlProject.Control("C"));
        var path = NestedUserControlProject.WriteProject(dir, "A", ["A", "B", "C"]);
        var project = await Load(path);

        var b = project.Modules.Single(m => m.Name == "B").FormPart!;
        b.Components.Should().Contain(c => c.BaseClass is UserControlComponentClass && c.BaseClass.VBTypeName == "p6584.C");
        var a = project.Modules.Single(m => m.Name == "A").FormPart!;
        var placed = a.Components.Select(c => c.BaseClass).OfType<UserControlComponentClass>().Should().ContainSingle().Which;
        placed.VBTypeName.Should().Be("p6584.B");
        placed.ContainsDefinition("p6584.C", null).Should().BeTrue();
        AssertSaveBytes(project, path);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_chain_preserves_the_placement_that_would_make_a_type_25_levels_tall(bool reread)
    {
        var path = NestedUserControlProject.WriteChain(dir);
        var project = await Load(path);

        var atLimit = ReadControl("Level6");
        atLimit.Components.Select(c => c.BaseClass).OfType<UserControlComponentClass>()
            .Should().ContainSingle().Which.VBTypeName.Should().Be("p6584.Level7");
        var overLimit = ReadControl("Level5");
        overLimit.Components.Select(c => c.BaseClass).OfType<UserControlComponentClass>().Should().BeEmpty();
        overLimit.UnknownChildSubtreeTexts.Should().ContainSingle().Which.Should().Contain("Begin p6584.Level6 Child6");
        AssertSaveBytes(project, path);

        FormDefinition ReadControl(string name)
        {
            var module = project.Modules.Single(m => m.Name == name);
            return reread ? RereadControl(module) : module.FormPart!;
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task The_expansion_budget_counts_each_placement_and_keeps_later_placements_that_fit(bool inForm, bool reread)
    {
        var path = NestedUserControlProject.WriteFanOut(dir, inForm);
        var project = await Load(path);
        FormDefinition container;
        if (inForm)
        {
            var form = project.Forms.Single();
            container = reread
                ? new Vb6ProjectFileFormat().ReadForm(project, File.ReadAllText(form.AbsolutePath!), null, Substitute.For<IDeserializeErrorSink>())!
                : form;
        }
        else
        {
            var module = project.Modules.Single(m => m.Name == "Outer");
            container = reread ? RereadControl(module) : module.FormPart!;
        }

        var placements = container.Components.Where(c => c.BaseClass is UserControlComponentClass);
        placements.Count(c => c.BaseClass.VBTypeName == "p6584.Branch").Should().Be(9);
        placements.Should().ContainSingle(c => c.BaseClass.VBTypeName == "p6584.Leaf").Which
            .GetPropertyOrDefault(VBProperties.NameProperty).Should().Be("LastFits");
        container.UnknownChildSubtreeTexts.Should().SatisfyRespectively(
            block => block.Should().Contain("Begin p6584.Branch Branch9"),
            block => block.Should().Contain("Begin p6584.Leaf FirstOver"));
        AssertSaveBytes(project, path);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_expansion_budget_includes_ordinary_controls_built_by_each_copy(bool inForm)
    {
        var path = NestedUserControlProject.WriteLabelFanOut(dir, inForm, labels: 100);
        var project = await Load(path);
        var container = inForm ? project.StartupForm! : project.Modules.Single(m => m.Name == "Outer").FormPart!;

        container.Components.Count(c => c.BaseClass is UserControlComponentClass).Should().Be(9);
        container.UnknownChildSubtreeTexts.Should().ContainSingle().Which.Should().Contain("Begin p6584.Branch Branch9");
        AssertSaveBytes(project, path);
    }

    [Theory]
    [InlineData(false, "Child6", "p6584.Level6", "UserControlNestingLimit")]
    [InlineData(true, "Branch9", "p6584.Branch", "UserControlExpansionLimit")]
    public async Task A_carried_placement_reports_the_specific_limit_on_project_open(bool fanOut, string name, string type, string key)
    {
        var path = fanOut ? NestedUserControlProject.WriteFanOut(dir, inForm: true) : NestedUserControlProject.WriteChain(dir);
        var problems = Substitute.For<IDeserializeErrorSink>();

        await new ProjectLoader().LoadAsync(path, problems);

        problems.Received(1).LogError($"Str.ProjectLoad.{key}", Arg.Any<string>(), name, type, 24, 10_000);
        problems.ReceivedCalls().Should().NotContain(call => "Str.ProjectLoad.UnknownControl".Equals(call.GetArguments()[0]));
    }

    [Fact]
    public async Task Rereading_a_leaf_carries_an_edge_that_would_make_an_open_outer_type_too_tall()
    {
        var path = NestedUserControlProject.WriteChain(dir);
        NestedUserControlProject.Write(dir, "Level23.ctl", NestedUserControlProject.Control("Level23"));
        var project = await Load(path);
        var leaf = project.Modules.Single(m => m.Name == "Level23");
        leaf.FormPart!.UnknownChildSubtreeTexts.Should().BeEmpty();

        NestedUserControlProject.Write(dir, "Level23.ctl", NestedUserControlProject.Control("Level23",
            NestedUserControlProject.Placed("Level24", "Child24")));
        var fresh = RereadControl(leaf);

        fresh.UnknownChildSubtreeTexts.Should().ContainSingle().Which.Should().Contain("Begin p6584.Level24 Child24");
    }

    [Fact]
    public async Task Rereading_a_type_counts_all_its_existing_placements_on_a_form()
    {
        var path = NestedUserControlProject.WriteFanOut(dir, inForm: true);
        var branchPath = Path.Combine(dir, "Branch.ctl");
        var expandedBranch = File.ReadAllText(branchPath);
        NestedUserControlProject.Write(dir, "Branch.ctl", NestedUserControlProject.Control("Branch"));
        var project = await Load(path);
        project.Forms.Single().UnknownChildSubtreeTexts.Should().BeEmpty();
        var branch = project.Modules.Single(m => m.Name == "Branch");

        File.WriteAllText(branchPath, expandedBranch);
        var fresh = RereadControl(branch);

        // The form's two Leaf placements leave room for eight Twigs in each of its ten Branch placements.
        fresh.Components.Count(c => c.BaseClass is UserControlComponentClass).Should().Be(8);
        fresh.UnknownChildSubtreeTexts.Should().SatisfyRespectively(
            block => block.Should().Contain("Begin p6584.Twig Twig8"),
            block => block.Should().Contain("Begin p6584.Twig Twig9"));
    }

    private static FormDefinition RereadControl(ModuleDefinition module) =>
        ((IFormFileReader)new Vb6ProjectFileFormat()).ReadDesignerPart(module, File.ReadAllText(module.AbsolutePath!),
            null, Substitute.For<IDeserializeErrorSink>())!;

    private static async Task<ProjectDefinition> Load(string path) =>
        (await new ProjectLoader().LoadAsync(path, Substitute.For<IDeserializeErrorSink>())).Project;

    private static void AssertSaveBytes(ProjectDefinition project, string path)
    {
        var format = new Vb6ProjectFileFormat();
        AssertBytes(path, format.RenderProject(project, path), project.TextEncoding);
        foreach (var module in project.Modules)
            AssertBytes(module.AbsolutePath!, format.RenderModule(module, Path.GetFileName(module.AbsolutePath)!).Text, module.TextEncoding);
        var form = project.Forms.Single();
        AssertBytes(form.AbsolutePath!, format.RenderForm(form, Path.GetFileName(form.AbsolutePath)!).Text, form.TextEncoding);
    }

    private static void AssertBytes(string path, string text, Vb6TextEncoding encoding) =>
        Vb6TextFile.EncodeDocument(path, text, encoding).Should().Equal(File.ReadAllBytes(path), Path.GetFileName(path));
}
