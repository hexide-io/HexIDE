using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.ViewModels;

/// <summary>
/// A control-array element renamed out of its array can be renamed back, and an element can join another array, as
/// VB6 allows: its names are unique by name and Index together (#1276). The rule refused every name already held, so
/// <c>optSize(0)</c> renamed to <c>optBoard</c> could never become <c>optSize(0)</c> again.
/// </summary>
public class ArrayElementRenameTests
{
    private sealed class StandInOptionButtonClass : IComponentClass
    {
        public static readonly StandInOptionButtonClass Instance = new();
        public string Name => "OptionButton";
        public string VBTypeName => "VB.OptionButton";
        public string ClassName => "OptionButton";
        public ComponentRole Role => ComponentRole.Control;
        public bool IsVisual => true;
        public IReadOnlyList<PropertyClass> Properties => [];
        public IReadOnlyDictionary<string, PropertyClass> PropertiesByName => new Dictionary<string, PropertyClass>();
        public IReadOnlyList<EventClass> Events => [];
        public IReadOnlyList<PropertyChange> ApplyDesignerConsequences(ComponentInstance instance, PropertyClass property) => [];
    }

    private readonly ILocalizationService _loc = Substitute.For<ILocalizationService>();
    private readonly FormDefinition _form;

    public ArrayElementRenameTests()
    {
        _loc.GetString("Str.Naming.Msg.NameNotUniqueInForm").Returns("Name must be unique in form");
        _loc.GetString("Str.Naming.Msg.NotAVb6Name").Returns("'{0}' is not a VB6 name");
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        // The provider read of this fixture is pinned in ContainerHierarchyLoadTests (#7538).
        var root = new ComponentInstance(StandInFormClass.Instance, "Form1");
        root.AddPreservedChildSubtree(6, 0,
            "   Begin VB.Data datArr \r\n"
            + "      Caption         =   \"Data\"\r\n"
            + "      Index           =   0\r\n"
            + "   End");
        root.AddPreservedChildSubtree(8, 1,
            "   Begin VB.Data optPlace \r\n"
            + "      Caption         =   \"There\"\r\n"
            + "      Index           =   1\r\n"
            + "   End");

        _form = new FormDefinition(project,
            [
                root,
                OptionButton("optSize", "      Index           =   0"),
                OptionButton("optSize", "      Index           =   1"),
                OptionButton("optSize", "      Index           =   2"),
                new ComponentInstance(StandInControlClass.Instance, "cmdGo"),
                OptionButton("optPlain"),
                OptionButton("optLone", "      Index           =   1"),
                OptionButton("optPlace", "      Index           =   0"),
            ], "Attribute VB_Name = \"Form1\"");
        foreach (var control in _form.Components.Skip(1))
            control.SetContainer(root);
        project.AddForm(_form);
    }

    private static ComponentInstance OptionButton(string name, string? indexLine = null)
    {
        var button = new ComponentInstance(StandInOptionButtonClass.Instance, name);
        if (indexLine is not null)
            button.UnknownRawProperties.Add(new("Index", [indexLine]));
        return button;
    }

    private ComponentInstance Element(string name, int? index = null) =>
        PropertyText.Named(_form.Components, index is { } i ? $"{name}({i})" : name).Single();

    private string? Refusal(ComponentInstance target, string proposed) =>
        ComponentNaming.RefusalFor(target, target.GetPropertyOrDefault(VBProperties.NameProperty), proposed,
            _form.Components, _form, isRoot: false, _loc);

    private static void Rename(ComponentInstance target, string name) => target.SetProperty(VBProperties.NameProperty, name);

    [Fact]
    public void An_element_renamed_out_of_its_array_can_be_renamed_back()
    {
        var small = Element("optSize", 0);
        Refusal(small, "optBoard").Should().BeNull("a free name");
        Rename(small, "optBoard");

        Refusal(small, "optSize").Should().BeNull("its Index, 0, is free among optSize(1) and optSize(2)");
    }

    [Fact]
    public void An_element_may_join_another_array_where_its_Index_is_free()
    {
        var small = Element("optSize", 0);
        Rename(small, "optBoard");

        Refusal(Element("optSize", 1), "optBoard").Should().BeNull("optBoard holds only Index 0, and this is Index 1");
        Refusal(Element("optSize", 1), "OPTBOARD").Should().BeNull("names are compared without regard to case");
    }

    [Fact]
    public void An_element_may_not_take_an_Index_its_new_array_already_holds()
    {
        // optLone is Index 1, and optSize holds 0, 1 and 2.
        Refusal(Element("optLone"), "optSize").Should().Be("Name must be unique in form");
    }

    [Fact]
    public void A_name_held_by_a_control_with_no_Index_is_still_taken()
    {
        Refusal(Element("optSize", 1), "cmdGo").Should().Be("Name must be unique in form");
    }

    [Fact]
    public void A_control_with_no_Index_can_join_an_array()
    {
        // #1397: joining an existing array asks no question.
        Refusal(Element("optPlain"), "optSize").Should().BeNull();
    }

    [Fact]
    public void An_unindexed_control_of_another_type_stays_refused()
    {
        // Cross-type creation/joining was not measured in #1397; retain today's refusal.
        Refusal(Element("cmdGo"), "optSize").Should().Be("Name must be unique in form");
        Refusal(Element("optPlain"), "cmdGo").Should().Be("Name must be unique in form");
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("32767")]
    [InlineData("32768")]
    [InlineData("2147483647")]
    [InlineData("x")]
    public void An_unindexed_control_cannot_join_an_invalid_or_full_array(string index)
    {
        // Preserve HexIDE's existing refusal for malformed persisted indexes and an unavailable next Index.
        Element("optSize", 0).SetUntypedProperty(VBProperties.DesignIndexProperty, index);
        Refusal(Element("optPlain"), "optSize").Should().Be("Name must be unique in form");
    }

    [Fact]
    public void A_malformed_target_Index_does_not_become_an_automatic_join()
    {
        var plain = Element("optPlain");
        plain.SetUntypedProperty(VBProperties.DesignIndexProperty, "x");
        Refusal(plain, "optSize").Should().Be("Name must be unique in form");
    }

    [Fact]
    public void Multiple_persisted_Index_properties_do_not_form_a_joinable_array()
    {
        Element("optSize", 0).UnknownRawProperties.Add(new("Index", ["Index = 3"]));
        Refusal(Element("optPlain"), "optSize").Should().Be("Name must be unique in form");
    }

    [Fact]
    public void A_name_held_by_a_preserved_control_is_still_taken()
    {
        // datArr is kept as text, whose Index HexIDE does not read.
        Refusal(Element("optSize", 1), "datArr").Should().Be("Name must be unique in form");
    }

    [Fact]
    public void An_array_with_a_preserved_element_takes_no_more()
    {
        // optPlace(0) is modelled and has Index 0, which leaves 2 free, but its other element is kept as text, whose Index
        // HexIDE does not read.
        Refusal(Element("optSize", 2), "optPlace").Should().Be("Name must be unique in form");
    }

    [Fact]
    public void An_element_may_change_the_case_of_its_arrays_name()
    {
        // #854 refused this, since the siblings keep the name. Its Index is free among them, so it is an element still.
        Refusal(Element("optSize", 0), "OptSize").Should().BeNull();
    }
}
