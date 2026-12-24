using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit.Editing;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// As a run lays the panes out again, the code window gets views that are on the screen for a moment and never again. They're
/// still on the document, with the caret of that moment, which moves with the text. That caret isn't the person's (#8517).
/// </summary>
public class CaretAfterARunTests : IAsyncDisposable
{
    private readonly RealComposition composition = new();
    private readonly MainView? previousMain = Static.MainView;
    private readonly List<CodeEditorView> made = [];
    private readonly IDisposable making;
    private Window? window;
    private MainView view = null!;

    public CaretAfterARunTests() => making = StyledElement.DataContextProperty.Changed.AddClassHandler<CodeEditorView>((code, _) =>
    {
        if (!made.Contains(code)) made.Add(code);
    });

    private DISetup Setup => composition.Composition;

    public async ValueTask DisposeAsync()
    {
        Setup.ProjectRunnerService.EndProject();
        await Settle();
        Setup.ProjectManager.UnloadAllProjects();
        window?.Close();
        making.Dispose();
        Static.MainView = previousMain!;
        await composition.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    [AvaloniaTheory]
    [InlineData("whole", 1)]
    [InlineData("whole", 2)]
    [InlineData("upper", 1)]
    [InlineData("lower", 1)]
    public async Task What_is_typed_above_the_old_caret_stays_together(string pane, int runs)
    {
        var (project, form, _) = Show();
        Setup.EditorService.EditCode(form);
        await Settle();
        if (pane != "whole") Windows()[0].ToggleSplit();
        await Settle();
        for (var run = 0; run < runs; run++)
        {
            var old = Pane(pane);
            old.Focus();
            old.Caret.Line = 35;
            old.Caret.Column = 1;
            await Settle();
            Setup.ProjectRunnerService.RunProject(project);
            await Settle();
            Setup.ProjectRunnerService.RunningProject.Should().NotBeNull("the premise: it runs");
            Setup.ProjectRunnerService.EndProject();
            await Settle();
        }

        LeftOver(form).Should().NotBeEmpty("the premise");
        var area = Pane(pane);
        area.Focus();
        area.Caret.Line = 10;
        area.Caret.Column = area.Document.GetLineByNumber(10).Length + 1;
        await Settle();
        window!.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Settle();
        window!.KeyTextInput("' m");
        window!.KeyTextInput("ine");
        await Settle();

        Line(area, 11).Trim().Should().Be("' mine");
        area.Caret.Line.Should().Be(11);
        Setup.Root.StatusBar.Line.Should().Be(11);
        CodeOf(form).CaretOffset.Should().Be(area.Caret.Offset);

        // Undo puts back every caret on the document, the one off the screen as well.
        Pane(pane).FindAncestorOfType<CodeEditorView>()!.Undo.Execute(null);
        await Settle();
        area.Caret.Line.Should().BeInRange(10, 11);
        CodeOf(form).CaretOffset.Should().Be(area.Caret.Offset);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Text_put_into_a_code_window_behind_another_leaves_the_one_in_front_alone(bool afterARun)
    {
        var (project, form, other) = Show();
        Setup.EditorService.EditCode(form);
        await Settle();
        PutCaretOn(35);
        await Settle();
        if (afterARun)
        {
            Setup.ProjectRunnerService.RunProject(project);
            await Settle();
            Setup.ProjectRunnerService.EndProject();
            await Settle();
        }
        Setup.EditorService.EditCode(other);
        await Settle();
        PutCaretOn(5);
        await Settle();
        Setup.Root.StatusBar.Line.Should().Be(5, "the premise");
        LeftOver(form).Any().Should().Be(afterARun, "the premise");

        // As Replace All over the project, or a rename, writes it.
        var behind = CodeOf(form);
        behind.Document.Insert(behind.Document.GetLineByNumber(3).Offset, "' one more line\r\n");
        await Settle();

        Setup.Root.StatusBar.Line.Should().Be(5, "it's the caret of the code window in front");
        Pane("whole").Caret.Line.Should().Be(5);
        CodeOf(other).CaretOffset.Should().Be(Pane("whole").Caret.Offset);
    }

    private (ProjectDefinition Project, FormDefinition Form, ModuleDefinition Other) Show()
    {
        window = ToolbarAutomationNameTests.ShowMainView();
        view = (MainView)window.Content!;
        view.DataTemplates.Add(new ViewLocator());
        view.DataContext = Setup.Root;
        Static.MainView = view;
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var form = new FormDefinition(project, FormComponentClass.Instance, "Form1");
        form.UpdateCode(Code());
        project.AddForm(form);
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode(Code());
        project.AddModule(module);
        Setup.ProjectManager.AddProject(project);
        foreach (var tab in Setup.DocumentDockService.AllTabs.ToArray())
            Setup.DocumentDockService.TryCloseAny(t => ReferenceEquals(t, tab));
        return (project, form, module);
    }

    private static string Code()
    {
        var code = new StringBuilder();
        for (var i = 1; i <= 20; i++) code.Append($"Private Sub Part{i}()\r\n    Debug.Print {i}\r\nEnd Sub\r\n");
        return code.ToString();
    }

    private void PutCaretOn(int line)
    {
        var area = Pane("whole");
        area.Focus();
        area.Caret.Line = line;
        area.Caret.Column = 1;
    }

    // The code window in front, and its lower pane when it's split.
    private CodeEditorView[] Windows() =>
        view.GetVisualDescendants().OfType<CodeEditorView>().Where(v => v.IsEffectivelyVisible).ToArray();

    // The views on a document's code that aren't on the screen.
    private IEnumerable<CodeEditorView> LeftOver(object document) =>
        made.Where(code => !code.IsAttachedToVisualTree() && ReferenceEquals(code.DataContext, CodeOf(document)));

    private TextArea Pane(string pane)
    {
        var windows = Windows();
        windows.Should().HaveCount(pane == "whole" ? 1 : 2);
        return windows[pane == "lower" ? 1 : 0].FindControl<AvaloniaEdit.TextEditor>("TextEditor")!.TextArea;
    }

    private CodeEditorViewModel CodeOf(object document) =>
        Setup.DocumentDockService.OpenDocuments.OfType<CodeEditorViewModel>().Single(code =>
            ReferenceEquals(code.FormDefinition, document) || ReferenceEquals(code.ModuleDefinition, document));

    private static string Line(TextArea area, int number) => area.Document.GetText(area.Document.GetLineByNumber(number));

    private async Task Settle()
    {
        for (var i = 0; i < 3; i++)
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        window?.UpdateLayout();
        for (var i = 0; i < 3; i++)
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }
}
