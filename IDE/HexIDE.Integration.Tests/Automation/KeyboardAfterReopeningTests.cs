using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// A checkout of another branch changes the project file under an open project, which HexIDE then opens again in its place (#8586). It closes and
/// opens the project's tabs, and nobody asked for that: the next key goes where it would have gone.
/// </summary>
public sealed class KeyboardAfterReopeningTests : IAsyncDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("hexide-reopen-keys-").FullName;
    // The layout is the default one, whatever another test has saved, and none is saved.
    private readonly LayoutSaveRedirect layouts = new();
    private RealComposition? composition;

    private DISetup Composition => (composition ??= new RealComposition()).Composition;

    private string FileOf(string name) => Path.Combine(folder, name);

    private void Write(string name, params string[] lines) => File.WriteAllText(FileOf(name), string.Join("\r\n", lines) + "\r\n");

    private void WriteBranch(int module, string firstLine)
    {
        Write("Module1.bas", "Attribute VB_Name = \"Module1\"", firstLine, "Public Sub Here()", "    x = 1", "End Sub");
        Write($"Module{module}.bas", $"Attribute VB_Name = \"Module{module}\"");
        Write("notes.txt", firstLine, "one", "two");
        Write("P.vbp", "Type=Exe", "Module=Module1; Module1.bas", $"Module=Module{module}; Module{module}.bas", "RelatedDoc=notes.txt", "Startup=\"Sub Main\"", "Name=\"P\"");
    }

    [AvaloniaTheory]
    [InlineData("code", "code", false)]
    [InlineData("code", "code", true)]
    [InlineData("notes", "notes", false)]
    [InlineData("notes", "notes", true)]
    [InlineData("Immediate", "Immediate", false)]
    [InlineData("Immediate", "Immediate", true)]
    [InlineData("Project", "Project", false)]
    [InlineData("Properties", "Properties", false)]
    public async Task The_next_key_goes_where_it_would_have(string before, string after, bool away)
    {
        WriteBranch(2, "' main");
        var setup = Composition;
        _ = setup.FileWatcherService; // the application asks for it as it starts
        layouts.Root(composition!).ResetWindowLayout();
        var window = ToolbarAutomationNameTests.ShowMainView();
        var view = (MainView)window.Content!;
        view.DataTemplates.Add(new ViewLocator());
        view.DataContext = setup.Root;
        var previousMain = Static.MainView;
        Static.MainView = view;
        try
        {
            await setup.ProjectService.OpenProject(FileOf("P.vbp"));
            foreach (var tab in setup.DocumentDockService.AllTabs.ToArray())
                setup.DocumentDockService.TryCloseAny(t => ReferenceEquals(t, tab));
            var project = setup.ProjectManager.LoadedProjects.Single();
            setup.EditorService.EditRelatedDocument(project.RelatedDocuments.Single());
            setup.EditorService.EditCode(project.Modules.Single(m => m.Name == "Module1"));
            if (before == "notes") setup.EditorService.EditRelatedDocument(project.RelatedDocuments.Single());
            setup.Root.SetToolWindowVisible("Immediate", true).Error.Should().BeNull();
            // Opened by hand, the Properties window asks for the keyboard, and gets it once it's laid out. It has nothing to show for a text file.
            if (before != "notes") setup.Root.OpenPropertiesTool();
            await Until(() => (before == "notes" || (window.FocusManager!.GetFocusedElement() as Control)?.FindAncestorOfType<HexIDE.VisualDesigner.Views.PropertiesToolView>() is not null)
                && Panes().All(pane => pane.Control is { IsEffectivelyVisible: true }),
                () => $"{(window.FocusManager!.GetFocusedElement() as Control)?.GetType().Name ?? "nothing"} has the keyboard, and what shows is "
                    + string.Join(", ", Panes().Select(pane => $"{pane.Name}: {pane.Control?.IsEffectivelyVisible}")));
            if (before is "code" or "notes")
            {
                var editor = Editor();
                editor.CaretOffset = editor.Text.IndexOf(before == "code" ? "= 1" : "two", StringComparison.Ordinal);
            }
            Holder(before).Focus().Should().BeTrue();
            await Settle();
            if (away) WindowActivationTests.Leave(window);
            await Task.Delay(700); // the watcher has to see the files as they were

            WriteBranch(3, "' other\r\n' and a line more");
            File.Delete(FileOf("Module2.bas"));
            await Until(() => setup.ProjectManager.LoadedProjects.Any(p => p != project), () => "the project is opened again");
            setup.ProjectManager.LoadedProjects.Single().Modules.Select(m => m.Name).Should().Equal("Module1", "Module3");
            await Settle();
            if (away) window.Activate();
            await Settle();

            var focused = window.FocusManager!.GetFocusedElement() as Control;
            ReferenceEquals(focused, Holder(after)).Should().BeTrue($"{focused?.GetType().Name ?? "nothing"} has it");
            setup.Root.Layout.FocusedDockable.Should().BeSameAs(Holder(after).GetSelfAndVisualAncestors().OfType<UserControl>()
                .Select(c => c.DataContext).OfType<Dock.Model.Core.IDockable>().First(), "that pane shows as the active one");
            (setup.DocumentDockService.ActiveTab is RelatedDocumentEditorViewModel).Should().Be(before == "notes", "the tab in front stays there");
            if (before is "code" or "notes")
                Editor().CaretOffset.Should().Be(Editor().Text.IndexOf(before == "code" ? "= 1" : "two", StringComparison.Ordinal));

            // What somebody opens now gets it as ever.
            setup.EditorService.EditCode(setup.ProjectManager.LoadedProjects.Single().Modules.Single(m => m.Name == "Module3"));
            await Until(() => (window.FocusManager!.GetFocusedElement() as Control)?.FindAncestorOfType<CodeEditorView>()?.DataContext is CodeEditorViewModel { ModuleDefinition.Name: "Module3" },
                () => "a module that's opened takes the keyboard");
        }
        finally
        {
            setup.ProjectManager.UnloadAllProjects();
            await Settle();
            window.Close();
            Static.MainView = previousMain;
        }

        async Task Until(Func<bool> reached, Func<string> what)
        {
            var clock = Stopwatch.StartNew();
            while (!reached())
            {
                clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20), what());
                await Task.Delay(20);
                await Settle();
            }
        }

        IEnumerable<(string Name, Control? Control)> Panes()
        {
            var all = view.GetVisualDescendants().OfType<Control>().ToArray();
            yield return ("Immediate", all.OfType<HexIDE.Tools.ImmediateToolView>().FirstOrDefault());
            yield return ("Project", all.OfType<TreeViewItem>().FirstOrDefault());
            yield return before == "notes" ? ("notes", all.OfType<RelatedDocumentEditorView>().FirstOrDefault()) : ("code", (Control?)all.OfType<CodeEditorView>().FirstOrDefault());
        }

        async Task Settle()
        {
            for (var i = 0; i < 3; i++)
            {
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                window.UpdateLayout();
            }
        }

        AvaloniaEdit.TextEditor Editor() => Holder(before).FindAncestorOfType<AvaloniaEdit.TextEditor>()!;

        Control Holder(string place) => place switch
        {
            "code" => Shown<CodeEditorView>().ActiveTextArea,
            "notes" => Shown<RelatedDocumentEditorView>().GetVisualDescendants().OfType<AvaloniaEdit.TextEditor>().First().TextArea,
            "Immediate" => Shown<HexIDE.Tools.ImmediateToolView>().GetVisualDescendants().OfType<AvaloniaEdit.TextEditor>().First().TextArea,
            "Project" => view.GetVisualDescendants().OfType<TreeViewItem>().First(i => i.IsEffectivelyVisible),
            _ => Shown<HexIDE.VisualDesigner.Views.PropertiesToolView>().GetVisualDescendants().OfType<TextBox>().First(i => i.IsEffectivelyVisible),
        };

        T Shown<T>() where T : Control => view.GetVisualDescendants().OfType<T>().Single(v => v.IsEffectivelyVisible);
    }

    public async ValueTask DisposeAsync()
    {
        if (composition is not null)
        {
            composition.Composition.FileWatcherService.Dispose();
            await composition.DisposeAsync();
        }
        layouts.Dispose();
        try { Directory.Delete(folder, recursive: true); }
        catch (IOException) { }
    }
}
