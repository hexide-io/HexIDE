using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Labs.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit.Editing;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tools;
using HexIDE.TwinBasic;
using HexIDE.Utils;

namespace HexIDE.Integration.Tests.Views;

public class ProjectToolViewCodeTests
{
    // Measured in VB6 SP6 in docs/vb6-fidelity-oracle/which-property-the-properties-window-marks.md, row 1, and
    // docs/vb6-fidelity-oracle/which-property-is-selected-for-another-control.md, Project window table.
    [AvaloniaTheory]
    [InlineData("module", false)]
    [InlineData("form", false)]
    [InlineData("form", true)]
    [InlineData("project file", false)]
    public Task F7_opens_the_selected_item_from_the_Project_Explorer(string kind, bool running) =>
        WithProject(async (composition, window, project) =>
        {
            var root = composition.Root;
            var projectRow = root.ProjectExplorer.LoadedProjects.Single();
            var selection = kind switch
            {
                "module" => (IProjectTreeElement)projectRow.Elements.OfType<ModuleViewModel>().Single(),
                "form" => projectRow.Elements.OfType<FormViewModel>().Single(),
                _ => projectRow.Elements.OfType<ProjectFileViewModel>().Single(),
            };
            if (running)
                composition.ProjectRunnerService.RunProject(project);
            else if (kind == "form")
                composition.EditorService.EditCode(project.Modules.Single());

            for (var attempt = 0; attempt < (kind == "module" ? 2 : 1); attempt++)
            {
                var row = await FocusSelection(composition, window, selection);
                var menuEnabled = ViewCodeMenuEnabled(window, row);
                if (running) composition.ProjectRunnerService.RunningProject.Should().BeSameAs(project);
                await PressF7(window);

                if (kind == "project file")
                    composition.DocumentDockService.ActiveDocument.Should().BeOfType<ProjectFileDocumentViewModel>()
                        .Which.Source.Owner.Should().BeSameAs(project);
                else
                    CodeIsFocused(composition, window, kind == "module" ? project.Modules.Single() : project.Forms.Single());
                menuEnabled.Should().BeTrue();
            }
            if (kind == "module")
                composition.DocumentDockService.OpenDocuments.Should().ContainSingle();
        });

    [AvaloniaTheory]
    [InlineData("project")]
    [InlineData("carried file")]
    [InlineData("folder")]
    public Task F7_and_View_Code_are_off_for_rows_where_the_toolbar_button_is_off(string kind) =>
        WithProject(async (composition, window, project) =>
        {
            composition.EditorService.EditCode(project.Modules.Single());
            var active = composition.DocumentDockService.ActiveDocument;
            var projectRow = composition.Root.ProjectExplorer.LoadedProjects.Single();
            var folder = projectRow.Elements.OfType<DirectoryViewModel>().Single();
            var selection = kind switch
            {
                "project" => (IProjectTreeElement)projectRow,
                "carried file" => folder.Children.OfType<RelatedDocViewModel>().Single(),
                _ => folder,
            };

            var row = await FocusSelection(composition, window, selection);
            var menuEnabled = ViewCodeMenuEnabled(window, row);
            await PressF7(window);

            menuEnabled.Should().BeFalse();
            window.FocusManager!.GetFocusedElement().Should().BeSameAs(row);
            composition.DocumentDockService.OpenDocuments.Should().ContainSingle().Which.Should().BeSameAs(active);
        });

    [AvaloniaTheory]
    [InlineData("root")]
    [InlineData("folder")]
    [InlineData("source")]
    public Task F7_opens_archive_rows_the_toolbar_button_can_open(string kind) =>
        WithProject(async (composition, window, project) =>
        {
            var archive = Path.Combine(Path.GetDirectoryName(project.AbsolutePath)!, "Example.twinproj");
            using (var output = File.Create(archive))
                TwinBasicContainerWriter.Write(new(1, new("Project", 1, 0, 0,
                    [new TwinBasicDirectory("Sources", 0, 0, 3,
                        [new TwinBasicFile("One.twin", 0, 0, 0, [.. "Module One"u8], [])])])), output);
            await composition.ArchiveProjects.Open(archive);
            var root = composition.Root.ProjectExplorer.RootItems.OfType<ArchiveTreeNode>().Single();
            var folder = root.Children.Single();
            root.IsExpanded = folder.IsExpanded = true;
            var selection = kind switch { "root" => root, "folder" => folder, _ => folder.Children.Single() };

            var row = await FocusSelection(composition, window, selection);
            var menuEnabled = ViewCodeMenuEnabled(window, row);
            await PressF7(window);

            composition.DocumentDockService.ActiveDocument.Should().BeOfType<ArchiveDocumentViewModel>()
                .Which.Entry.Identity.Should().Be(selection.Entry.Identity);
            menuEnabled.Should().BeTrue();
        });

    [AvaloniaTheory]
    [InlineData("module")]
    [InlineData("designer")]
    [InlineData("project overview")]
    [InlineData("none")]
    public Task F7_in_another_tool_prefers_the_active_documents_code_then_the_Explorer(string active) =>
        WithProject(async (composition, window, project) =>
        {
            var module = project.Modules.Single();
            var form = project.Forms.Single();
            var explorer = composition.Root.ProjectExplorer;
            var projectRow = explorer.LoadedProjects.Single();
            if (active == "module") composition.EditorService.EditCode(module);
            if (active == "designer") composition.EditorService.EditForm(form);
            if (active == "project overview") composition.EditorService.EditProject(project);
            explorer.SelectedItem = active == "module"
                ? projectRow.Elements.OfType<FormViewModel>().Single()
                : projectRow.Elements.OfType<ModuleViewModel>().Single();
            composition.Root.OpenImmediateTool();
            await Settle(window);
            var input = window.GetVisualDescendants().OfType<ImmediateToolView>().Single()
                .GetVisualDescendants().OfType<TextArea>().Single();
            input.Focus().Should().BeTrue();
            var menuEnabled = ViewCodeMenuEnabled(window, input);
            await PressF7(window);

            CodeIsFocused(composition, window, active == "designer" ? form : module);
            menuEnabled.Should().BeTrue();
        });

    [AvaloniaFact]
    public Task F7_in_a_code_editor_reaches_its_own_binding() =>
        WithProject(async (composition, window, project) =>
        {
            composition.EditorService.EditCode(project.Modules.Single());
            await Settle(window);
            var view = window.GetVisualDescendants().OfType<CodeEditorView>().Single();
            var editor = view.FindControl<AvaloniaEdit.TextEditor>("TextEditor")!;
            var binding = CommandManager.GetCommandBindings(editor).Single(item => item.Command == ApplicationCommands.ViewCodeCommand);
            var executions = 0;
            binding.ExecutingCommand = new DelegateCommand(() => executions++);
            editor.TextArea.Focus().Should().BeTrue();

            await PressF7(window);

            executions.Should().Be(1);
        });

    private static async Task WithProject(Func<DISetup, Window, ProjectDefinition, Task> test)
    {
        var directory = Directory.CreateTempSubdirectory("hexide-view-code-");
        try
        {
            await using var owned = new RealComposition();
            var composition = owned.Composition;
            var window = ToolbarAutomationNameTests.ShowMainView();
            var view = (MainView)window.Content!;
            view.DataTemplates.Add(new ViewLocator());
            view.DataContext = composition.Root;
            var path = Path.Combine(directory.FullName, "P.vbp");
            File.WriteAllText(path, "Type=Exe\r\nName=\"P\"\r\n");
            var folder = directory.CreateSubdirectory("Notes");
            var notes = Path.Combine(folder.FullName, "Notes.txt");
            File.WriteAllText(notes, "Project notes");
            var project = new ProjectDefinition(VBProjectType.EXE, "P") { AbsolutePath = path };
            project.AddModule(new ModuleDefinition(project, "Module1", ModuleKind.StandardModule));
            project.AddForm(new FormDefinition(project, FormComponentClass.Instance, "Form1"));
            project.AddRelatedDocument(new RelatedDocumentDefinition(project, "Notes.txt", notes));
            composition.ProjectManager.AddProject(project);
            try { await test(composition, window, project); }
            finally
            {
                composition.ProjectRunnerService.EndProject();
                await composition.ArchiveProjects.Close();
                composition.ProjectManager.UnloadAllProjects();
                window.Close();
                view.DataContext = null;
            }
        }
        finally { directory.Delete(recursive: true); }
    }

    private static async Task<TreeViewItem> FocusSelection(DISetup composition, Window window, IProjectTreeElement selection)
    {
        composition.Root.ProjectExplorer.SelectedItem = selection;
        composition.Root.OpenProjectExplorerTool();
        await Settle(window);
        var tree = window.GetVisualDescendants().OfType<ProjectToolView>().Single()
            .GetVisualDescendants().OfType<TreeView>().Single();
        var row = tree.GetVisualDescendants().OfType<TreeViewItem>()
            .Single(item => ReferenceEquals(item.DataContext, selection));
        row.IsSelected.Should().BeTrue();
        row.Focus().Should().BeTrue();
        window.FocusManager!.GetFocusedElement().Should().BeSameAs(row);
        return row;
    }

    private static bool ViewCodeMenuEnabled(Window window, Control source)
    {
        var menu = ((MainView)window.Content!).GetLogicalDescendants().OfType<Menu>().Single();
        var view = menu.Items.OfType<MenuItem>().Single(item =>
            item.Items.OfType<MenuItem>().Any(child => child.Command == ApplicationCommands.ViewCodeCommand));
        var code = view.Items.OfType<MenuItem>().Single(item => item.Command == ApplicationCommands.ViewCodeCommand);
        view.IsSubMenuOpen = true;
        Dispatcher.UIThread.RunJobs();
        var enabled = code.IsEffectivelyEnabled;
        view.IsSubMenuOpen = false;
        source.Focus().Should().BeTrue();
        return enabled;
    }

    private static async Task PressF7(Window window)
    {
        window.KeyPress(Key.F7, RawInputModifiers.None, PhysicalKey.F7, null);
        window.KeyRelease(Key.F7, RawInputModifiers.None, PhysicalKey.F7, null);
        await Settle(window);
    }

    private static void CodeIsFocused(DISetup composition, Window window, object definition)
    {
        var editor = composition.DocumentDockService.ActiveDocument.Should().BeOfType<CodeEditorViewModel>().Which;
        editor.OpenDocument!.Definition.Should().BeSameAs(definition);
        var area = window.FocusManager!.GetFocusedElement().Should().BeAssignableTo<TextArea>().Which;
        var codeView = area.FindAncestorOfType<CodeEditorView>();
        (codeView?.DataContext).Should().BeSameAs(editor);
    }

    private static async Task Settle(Window window)
    {
        // Dock realizes its content on a later dispatcher turn.
        for (var i = 0; i < 12; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }
}
