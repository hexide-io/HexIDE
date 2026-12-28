using Avalonia.Controls;
using HexIDE.Automation;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using HexIDE.Forms.Views;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tools;
using HexIDE.VisualDesigner.Views;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Views;

public class WindowShortcutFocusTests
{
    // The destinations requested by #3393; no additional VB6 focus ordering is asserted.
    [AvaloniaTheory]
    [InlineData("code")]
    [InlineData("properties")]
    [InlineData("project")]
    [InlineData("immediate")]
    [InlineData("browser")]
    public async Task Shortcut_focuses_the_window_on_first_and_repeated_open(string destination)
    {
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        var root = composition.Root;
        var window = ToolbarAutomationNameTests.ShowMainView();
        var view = (MainView)window.Content!;
        view.DataTemplates.Add(new ViewLocator());
        view.DataContext = root;
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDefinition(project, FormComponentClass.Instance, "Form1");
        project.AddForm(form);
        composition.ProjectManager.AddProject(project);
        var command = destination switch
        {
            "code" => ApplicationCommands.ViewCodeCommand,
            "properties" => ApplicationCommands.OpenPropertiesCommand,
            "project" => ApplicationCommands.OpenProjectExplorerCommand,
            "immediate" => ApplicationCommands.OpenImmediateCommand,
            _ => ApplicationCommands.OpenObjectBrowserCommand,
        };
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                composition.EditorService.EditForm(form);
                await Settle();
                var designer = view.GetVisualDescendants().OfType<FormEditView>().Single(v => v.IsEffectivelyVisible);
                var source = designer.FindControl<Control>("FormContainer")!;
                source.Focus().Should().BeTrue();
                var gesture = command.Gestures.Single();
                var reply = UiAutomationDriver.PressKey(source, gesture.Key.ToString(), gesture.KeyModifiers == KeyModifiers.None ? null : gesture.KeyModifiers.ToString());
                reply.Success.Should().BeTrue(reply.Error);
                await Settle();
                var focused = window.FocusManager!.GetFocusedElement() as Control;
                focused.Should().NotBeNull(destination);
                var ancestors = focused!.GetVisualAncestors().Prepend(focused).Select(c => c.GetType()).ToList();
                switch (destination)
                {
                    case "code":
                        ancestors.Should().Contain(t => typeof(CodeEditorView).IsAssignableFrom(t));
                        ancestors.Should().Contain(t => typeof(TextEditor).IsAssignableFrom(t));
                        break;
                    case "properties":
                        ancestors.Should().Contain(t => typeof(PropertiesToolView).IsAssignableFrom(t));
                        ancestors.Should().Contain(t => typeof(ListBox).IsAssignableFrom(t));
                        break;
                    case "project":
                        ancestors.Should().Contain(t => typeof(ProjectToolView).IsAssignableFrom(t));
                        ancestors.Should().Contain(t => typeof(TreeView).IsAssignableFrom(t));
                        break;
                    case "immediate":
                        ancestors.Should().Contain(t => typeof(ImmediateToolView).IsAssignableFrom(t));
                        ancestors.Should().Contain(t => typeof(TextEditor).IsAssignableFrom(t));
                        break;
                    case "browser":
                        ancestors.Should().Contain(t => typeof(HexIDE.Tools.ObjectBrowser.ObjectBrowserToolView).IsAssignableFrom(t));
                        ancestors.Should().Contain(t => typeof(TextBox).IsAssignableFrom(t));
                        break;
                }
            }
        }
        finally { composition.ProjectManager.UnloadAllProjects(); window.Close(); }
    }

    // VB6 SP6 (#8390): a form opened from the Project window, or brought back there, has the keyboard, and Ctrl+E opens the Menu
    // Editor. Here the keyboard stayed in the tree, where neither the Menu Editor nor Undo has anything to act on.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_form_opened_from_the_Project_window_has_the_keyboard(bool alreadyOpen)
    {
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        var root = composition.Root;
        var window = ToolbarAutomationNameTests.ShowMainView();
        var view = (MainView)window.Content!;
        view.DataTemplates.Add(new ViewLocator());
        view.DataContext = root;
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDefinition(project, FormComponentClass.Instance, "Form1");
        project.AddForm(form);
        composition.ProjectManager.AddProject(project);
        try
        {
            if (alreadyOpen)
            {
                composition.EditorService.EditForm(form);
                await Settle();
                Designer().FindControl<Control>("FormContainer")!.Width = 5000;
                await Settle();
                Scroller().Offset = new Avalonia.Vector(300, 0);
                composition.EditorService.EditCode(form);
                await Settle();
            }
            ApplicationCommands.OpenProjectExplorerCommand.Execute(null, view);
            // Dock builds a tool's view in a layout of its own, which can come after these.
            for (var i = 0; i < 20 && Focused() is not TreeViewItem; i++) await Settle();
            Focused().Should().BeAssignableTo<TreeViewItem>("the premise: the keyboard is in the tree");
            var tree = (ProjectToolViewModel)view.GetVisualDescendants().OfType<ProjectToolView>().Single().DataContext!;
            ApplicationCommands.EditMenuCommand.CanExecute(null, Focused()!).Should().BeFalse();

            tree.SelectedItem = tree.LoadedProjects.Single().Elements.OfType<FormViewModel>().Single();
            tree.OpenSelected();
            await Settle();

            Focused().Should().BeSameAs(Designer().FindControl<Control>("FormContainer"), "a click on the form gives it the keyboard there");
            ApplicationCommands.EditMenuCommand.CanExecute(null, Focused()!).Should().BeTrue();
            if (alreadyOpen) Scroller().Offset.X.Should().Be(300, "the form comes back as it was left");

            // The toolbar follows the form's history without the focus moving in between (#8417).
            var vm = (FormEditViewModel)Designer().DataContext!;
            var (undo, redo) = (Button(ApplicationCommands.UndoCommand), Button(ApplicationCommands.RedoCommand));
            (undo.IsEffectivelyEnabled, redo.IsEffectivelyEnabled).Should().Be((false, false));
            vm.BeginDrag([vm.Form]);
            vm.Form.Width += 40;
            vm.EndDrag();
            await Settle();
            (undo.IsEffectivelyEnabled, redo.IsEffectivelyEnabled).Should().Be((true, false));
            vm.UndoStack.Undo();
            await Settle();
            (undo.IsEffectivelyEnabled, redo.IsEffectivelyEnabled).Should().Be((false, true));
        }
        finally { composition.ProjectManager.UnloadAllProjects(); window.Close(); }

        Button Button(System.Windows.Input.ICommand command) =>
            view.GetVisualDescendants().OfType<Button>().Single(b => ReferenceEquals(b.Command, command));
        Control? Focused() => window.FocusManager!.GetFocusedElement() as Control;
        FormEditView Designer() => view.GetVisualDescendants().OfType<FormEditView>().Single(v => v.IsEffectivelyVisible);
        ScrollViewer Scroller() => Designer().GetVisualDescendants().OfType<ScrollViewer>().First(v => v.Extent.Width > 4000);
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 3; i++)
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }
}
