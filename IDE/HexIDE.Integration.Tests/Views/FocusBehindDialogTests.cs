using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Forms.Views;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// A document that opens behind a question doesn't take the keyboard from it (#8514). Avalonia gives it to any control that asks,
/// one in a held window too, so what was typed at a question at the start went into the code behind it.
/// </summary>
public class FocusBehindDialogTests
{
    [AvaloniaFact]
    public async Task A_code_window_opened_behind_a_question_gets_the_keyboard_once_it_is_answered()
    {
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        var root = composition.Root;
        root.ResetWindowLayout();
        var window = ToolbarAutomationNameTests.ShowMainView();
        var view = (MainView)window.Content!;
        view.DataTemplates.Add(new ViewLocator());
        view.DataContext = root;
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDefinition(project, FormComponentClass.Instance, "Form1");
        project.AddForm(form);
        composition.ProjectManager.AddProject(project);
        var no = new Button { Content = "No" };
        var question = new Window { Width = 200, Height = 100, Content = no };
        try
        {
            await Settle();
            var answered = question.ShowDialog(window);
            no.Focus().Should().BeTrue();

            composition.EditorService.EditCode(form);
            await Settle();

            var code = view.GetVisualDescendants().OfType<CodeEditorView>().Single(v => v.IsEffectivelyVisible);
            code.IsKeyboardFocusWithin.Should().BeFalse("the question has the keyboard");
            no.IsFocused.Should().BeTrue();

            question.Close();
            await answered;
            window.Activate();
            await Settle();
            code.ActiveTextArea.IsFocused.Should().BeTrue("the document it was opened for");
        }
        finally
        {
            question.Close();
            composition.ProjectManager.UnloadAllProjects();
            window.Close();
        }
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 5; i++)
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }
}
