using HexIDE.Events;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.ViewModels;

/// <summary>
/// A group has several projects, and one of them can be closed, or opened again by itself as its file changes (#8586). The designers of
/// the others lost their undo steps and the control that had been cut, with nothing said.
/// </summary>
public sealed class DesignerUndoAcrossProjectsTests : IDisposable
{
    private readonly EventBus events = new();
    private readonly ProjectDefinition own = TestHelpers.CreateProject();
    private readonly ProjectDefinition other = TestHelpers.CreateProject();
    private readonly List<FormEditViewModel> open = [];

    public void Dispose()
    {
        DesignerClipboard.Clear();
        open.ForEach(designer => designer.Dispose());
    }

    private FormEditViewModel Open(ProjectDefinition project)
    {
        var localization = Substitute.For<ILocalizationService>();
        var settings = Substitute.For<ISettingsService>();
        settings.GridWidth.Returns(8);
        settings.GridHeight.Returns(8);
        var form = new FormDefinition(project, [new ComponentInstance(FormComponentClass.Instance, "Form1"),
            new ComponentInstance(CommandButtonComponentClass.Instance, "Command1")
                .SetProperty(VBProperties.LeftProperty, 270).SetProperty(VBProperties.TopProperty, 330)
                .SetProperty(VBProperties.WidthProperty, 435).SetProperty(VBProperties.HeightProperty, 390)], "");
        var designer = new FormEditViewModel(new ToolBoxToolViewModel(Substitute.For<IDocumentDockService>(), InBoxRegistry.Create(), localization),
            events, Substitute.For<IProjectService>(), Substitute.For<IEditorService>(), Substitute.For<IWindowManager>(), settings, localization)
            .Initialize(form);
        open.Add(designer);
        return designer;
    }

    private static void CutButton(FormEditViewModel designer)
    {
        var button = designer.AllComponents.Single(component => component.Name == "Command1");
        designer.SelectedComponent = button;
        designer.SetSelectedComponents([button]);
        designer.CutSelectedControls();
    }

    [AvaloniaFact]
    public void Closing_another_project_leaves_the_undo_steps_and_the_cut_control()
    {
        var designer = Open(own);
        CutButton(designer);
        designer.AllComponents.Should().NotContain(component => component.Name == "Command1");

        events.Publish(new ProjectUnloadedEvent(other));

        DesignerClipboard.Contents.Should().ContainSingle();
        designer.UndoStack.CanUndo.Should().BeTrue();
        designer.UndoStack.Undo();
        designer.AllComponents.Should().Contain(component => component.Name == "Command1");
    }

    [AvaloniaFact]
    public void Closing_the_project_itself_takes_both()
    {
        var designer = Open(own);
        CutButton(designer);

        events.Publish(new ProjectUnloadedEvent(own));

        DesignerClipboard.Contents.Should().BeNull();
        designer.UndoStack.CanUndo.Should().BeFalse();
    }

    // What was cut there holds the closed project's own objects, and only the other project's designer is left to hear of it.
    [AvaloniaFact]
    public void A_control_cut_in_a_project_goes_with_it_and_the_others_keep_their_undo_steps()
    {
        var designer = Open(own);
        CutButton(designer);
        CutButton(Open(other));

        events.Publish(new ProjectUnloadedEvent(other));

        DesignerClipboard.Contents.Should().BeNull();
        designer.UndoStack.CanUndo.Should().BeTrue();
    }
}
