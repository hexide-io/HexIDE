using HexIDE.Runtime.Components;

namespace HexIDE.Tests;

// A form root from Core types only, in place of the provider's FormComponentClass, so this stand-in binds no
// provider type and stays with the IDE's tests when the provider's leave (#3663, slice B).
internal sealed class StandInFormClass : IComponentClass
{
    public static readonly StandInFormClass Instance = new();
    public string Name => "Form";
    public string VBTypeName => "VB.Form";
    public string ClassName => "Form";
    public ComponentRole Role => ComponentRole.Form;
    public bool IsVisual => true;
    public IReadOnlyList<PropertyClass> Properties => [];
    public IReadOnlyDictionary<string, PropertyClass> PropertiesByName => new Dictionary<string, PropertyClass>();
    public IReadOnlyList<EventClass> Events => [];
    public IReadOnlyList<PropertyChange> ApplyDesignerConsequences(ComponentInstance instance, PropertyClass property) => [];
}

// A control from Core types only, in place of a provider control class such as CommandButtonComponentClass, for tests
// that need a control on a form but none of its properties (#3663).
internal sealed class StandInControlClass : IComponentClass
{
    public static readonly StandInControlClass Instance = new();
    public string Name => "CommandButton";
    public string VBTypeName => "VB.CommandButton";
    public string ClassName => "CommandButton";
    public ComponentRole Role => ComponentRole.Control;
    public bool IsVisual => true;
    public IReadOnlyList<PropertyClass> Properties => [];
    public IReadOnlyDictionary<string, PropertyClass> PropertiesByName => new Dictionary<string, PropertyClass>();
    public IReadOnlyList<EventClass> Events => [];
    public IReadOnlyList<PropertyChange> ApplyDesignerConsequences(ComponentInstance instance, PropertyClass property) => [];
}

internal static class StandInForms
{
    public static ProjectDefinition CreateProjectWithForm(
        string projectName = "TestProject",
        string formName = "Form1")
    {
        var project = new ProjectDefinition(VBProjectType.EXE, projectName);
        var form = new FormDefinition(project, StandInFormClass.Instance, formName);
        project.AddForm(form);
        return project;
    }

    public static FormDefinition CreateForm(
        ProjectDefinition? owner = null,
        string name = "Form1")
    {
        owner ??= TestHelpers.CreateProject();
        return new FormDefinition(owner, StandInFormClass.Instance, name);
    }
}
