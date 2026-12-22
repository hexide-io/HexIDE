using System.Text.RegularExpressions;
using Avalonia;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Tests.Infrastructure;
using HexIDE.Tests.Projects;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.Addins;

/// <summary>
/// A class registered as a plain control stays one, and keeps its type name, whatever it answers afterwards (#5748, #5609). The grant for a form, menu, line
/// or container is checked once, as it registers, so everything after reads what it answered then.
/// </summary>
public sealed class PinnedComponentClassTests : IDisposable
{
    private static readonly AddinOrigin Signed = new("signed.addin", "Signed Add-in");

    // A plain control with pages, until it's told to say otherwise.
    private sealed class Gauge : IComponentClass, IDesignerPages
    {
        public string Name => "Gauge";
        public string VBTypeName { get; set; } = "Signed.Gauge";
        public string ClassName => "Gauge";
        public ComponentRole Role { get; set; } = ComponentRole.Control;
        public bool IsContainer { get; set; }
        public bool IsVisual => true;
        public IReadOnlyList<PropertyClass> Properties => [];
        public IReadOnlyDictionary<string, PropertyClass> PropertiesByName => new Dictionary<string, PropertyClass>();
        public IReadOnlyList<EventClass> Events => [];
        public IReadOnlyList<PropertyChange> ApplyDesignerConsequences(ComponentInstance instance, PropertyClass property) => [];

        public int PageCalls { get; private set; }

        private T Asked<T>(T answer)
        {
            PageCalls++;
            return answer;
        }

        public void LoadPages(ComponentInstance instance) => PageCalls++;
        public void SynchronizePages(ComponentInstance instance, IReadOnlyList<ComponentInstance> children) => PageCalls++;
        public int ShownPage(ComponentInstance instance) => Asked(0);
        public int PageCount(ComponentInstance instance) => Asked(1);
        public int? PageOf(ComponentInstance instance, string childName) => Asked<int?>(null);
        public string? PageSwitchRefusal(ComponentInstance instance) => Asked<string?>(null);
        public bool ShowPageAt(ComponentInstance instance, double x, double y, double width, double height,
            IReadOnlyList<ComponentInstance> children) => Asked(true);
        public void ShowPage(ComponentInstance instance, int page, IReadOnlyList<ComponentInstance> children) => PageCalls++;
    }

    private readonly Gauge gauge = new();
    private readonly ComponentRegistry registry = new();
    private readonly IDisposable registration;
    private FormEditViewModel? designer;

    public PinnedComponentClassTests() => registration = registry.Register(gauge, Signed);

    public void Dispose()
    {
        designer?.Dispose();
        registration.Dispose();
    }

    // Form1 with Gauge1 on it, 200 by 100 pixels at 10, 20.
    private FormEditViewModel Open()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1") { WorkingDirectory = Path.GetTempPath(), Format = new StandInFormat() };
        var placed = new ComponentInstance(gauge, "Gauge1");
        placed.SetProperty(VBProperties.LeftProperty, 10);
        placed.SetProperty(VBProperties.TopProperty, 20);
        placed.SetProperty(VBProperties.WidthProperty, 200);
        placed.SetProperty(VBProperties.HeightProperty, 100);
        var form = new FormDefinition(project, [new ComponentInstance(StandInFormClass.Instance, "Form1"), placed], "");
        project.AddForm(form);
        return designer = new FormEditViewModel(null!, new EventBus(), null!, null!, null!, Substitute.For<ISettingsService>(),
            Substitute.For<ILocalizationService>()).Initialize(form);
    }

    [AvaloniaFact]
    public void A_control_that_later_says_its_a_container_takes_no_drop_and_gets_no_page_call()
    {
        gauge.IsContainer = true;

        var vm = Open();
        vm.FlushComponentsToModel();

        vm.ContainerAt(new Point(60, 60)).Should().BeNull("it registered without the grant a container needs");
        vm.SwitchDesignerPage(new Point(60, 60)).Should().BeFalse();
        gauge.PageCalls.Should().Be(0);
    }

    [AvaloniaTheory]
    [InlineData(ComponentRole.Form)]
    [InlineData(ComponentRole.Menu)]
    [InlineData(ComponentRole.Line)]
    public void A_control_that_later_claims_another_role_is_still_a_control(ComponentRole role)
    {
        gauge.Role = role;

        var vm = Open();

        gauge.PinnedRole().Should().Be(ComponentRole.Control);
        var shown = vm.Components.Single(c => c.Name == "Gauge1");
        shown.IsLine.Should().BeFalse();
        shown.BaseClassName.Should().Be("Gauge");
    }

    // The name it registered under is what its grant was checked for, and what goes in the user's file (#5609).
    [AvaloniaFact]
    public void A_control_that_later_gives_another_type_name_is_saved_under_the_one_it_registered()
    {
        gauge.VBTypeName = "VB.CommandButton";
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        var form = new FormDefinition(project,
            [new ComponentInstance(FormComponentClass.Instance, "Form1"), new ComponentInstance(gauge, "Gauge1")], "");

        var (saved, _) = new FormSerializer().Serialize(form, "Form1.frm");

        saved.Should().Contain("Begin Signed.Gauge Gauge1").And.NotContain("CommandButton");
    }

    [Theory]
    [InlineData(" VB.CommandButton")]
    [InlineData("Acme.Gauge ")]
    [InlineData("Acme.Gauge\n")]
    [InlineData("Acme.Gauge\r\nBegin VB.CommandButton")]
    [InlineData("Acme.Gauge Extra")]
    [InlineData("Acme .Gauge")]
    [InlineData(".Gauge")]
    [InlineData("Acme.")]
    [InlineData("Gauge")]
    [InlineData("")]
    [InlineData("Acme.Gauges.Gauge")]
    [InlineData("1Acme.Gauge")]
    [InlineData("Acme.Gau-ge")]
    public void A_name_that_isnt_a_type_names_shape_is_refused(string name)
    {
        var fresh = new ComponentRegistry();

        FluentActions.Invoking(() => fresh.Register(new Gauge { VBTypeName = name }, Signed))
            .Should().Throw<InvalidOperationException>()
            .WithMessage("Signed Add-in can't register *: a type name is two names with a dot between, such as Acme.Gauge.");
        fresh.Components.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Acme.Gauge")]
    [InlineData("Acme_2.Gauge_10")]
    [InlineData("\u00c5cme.J\u00e4mf\u00f6r")]
    public void A_type_names_shape_registers(string name)
    {
        var fresh = new ComponentRegistry();
        var control = new Gauge { VBTypeName = name };

        using var held = fresh.Register(control, Signed);

        fresh.Components.Should().Equal(control);
    }

    // Asked again after it's taken out, it may answer afresh to nobody: the first answers hold for the class's life.
    [Fact]
    public void Registering_again_after_changing_its_answers_grants_nothing_more()
    {
        registration.Dispose();
        gauge.IsContainer = true;

        using var again = registry.Register(gauge, Signed);

        gauge.PinnedIsContainer().Should().BeFalse();
    }

    // One reader left on the class's own property is the hole again, and the compiler can't tell.
    [Fact]
    public void Nothing_in_the_IDE_reads_a_classs_own_answers()
    {
        ProductSource.FilesMatching(
                new Regex(@"\bBaseClass\s*\.\s*Role\b|\bRole\s*(==|!=)\s*ComponentRole\b|\bRole\s*:\s*(not\s+)?ComponentRole\b|\.\s*IsContainer\b(?!\s*\()|\bIsContainer\s*:|\bBaseClass\s*\??\.\s*VBTypeName\b"),
                "PinnedComponentClass.cs")
            .Should().BeEmpty("a class's role and IsContainer are read through PinnedRole() and PinnedIsContainer(), and its type name through the instance or PinnedTypeName()");
    }
}
