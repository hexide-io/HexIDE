using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.Views;
using HexIDE.IDE;
using HexIDE.Integration.Tests.Automation;
using HexIDE.Projects;
using HexIDE.TwinBasic;

namespace HexIDE.Integration.Tests.Views;

/// <summary>
/// An editor's tab in the IDE's own dock, left and come back to. The dock keeps the view and gives its data context
/// back before the bindings inside it have run, so an editor there has no document for a moment. A view that read the
/// document then closed the whole IDE (#8151).
/// </summary>
public sealed class ReturnToEditorTabTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-return-tab-" + Guid.NewGuid());
    public ReturnToEditorTabTests() => Directory.CreateDirectory(directory);
    public void Dispose() => Directory.Delete(directory, true);

    [AvaloniaTheory]
    [InlineData("twinBASIC source")]
    [InlineData("Office module")]
    [InlineData("project file")]
    [InlineData("carried file")]
    [InlineData("code window")]
    public async Task Going_back_to_an_open_tab_shows_its_text_and_caret_again(string kind)
    {
        await using var owned = new RealComposition();
        var c = owned.Composition;
        var window = Show(c.Root);
        File.WriteAllText(Path.Combine(directory, "One.vbp"),
            "Type=Exe\r\nModule=Module1; Module1.bas\r\nModule=Module2; Module2.bas\r\nRelatedDoc=Notes.txt\r\nName=\"One\"\r\n");
        File.WriteAllText(Path.Combine(directory, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\nPublic A As Long\r\n");
        File.WriteAllText(Path.Combine(directory, "Module2.bas"), "Attribute VB_Name = \"Module2\"\r\nPublic B As Long\r\n");
        File.WriteAllText(Path.Combine(directory, "Notes.txt"), "notes to go back to\r\n");
        var twin = Path.Combine(directory, "project.twinproj");
        using (var output = File.Create(twin))
            TwinBasicContainerWriter.Write(new(1, new("Project", 1, 0, 0,
                [new TwinBasicDirectory("Sources", 0, 0, 3, [Source("One")])])), output);
        try
        {
            await c.ProjectService.OpenProject(Path.Combine(directory, "One.vbp"));
            var project = c.ProjectManager.LoadedProjects.Single();
            await c.ArchiveProjects.Open(twin);
            Action open = kind switch
            {
                "twinBASIC source" => () => OpenEntry(c.ArchiveProjects, twin, "One.twin"),
                "Office module" => () => OpenEntry(c.ArchiveProjects, Office, null),
                "project file" => () => c.EditorService.EditProjectFile(new ProjectFileSource(project)),
                "carried file" => () => c.EditorService.EditRelatedDocument(project.RelatedDocuments.Single()),
                _ => () => c.EditorService.EditCode(project.Modules.Single(m => m.Name == "Module1")),
            };
            if (kind == "Office module") await c.ArchiveProjects.Open(Office);

            open();
            await Settle(window);
            var editor = Editor(window);
            var text = editor.Document.Text;
            text.Should().NotBeEmpty();
            editor.CaretOffset = 5;

            for (var round = 0; round < 2; round++)
            {
                c.EditorService.EditCode(project.Modules.Single(m => m.Name == "Module2"));
                await Settle(window);
                Editor(window).Document.Text.Should().Contain("Public B");
                open();
                await Settle(window);
                Editor(window).Document.Text.Should().Be(text);
                Editor(window).CaretOffset.Should().Be(5, "the caret is where it was left");
            }
        }
        finally
        {
            c.ProjectManager.UnloadAllProjects();
            await c.ArchiveProjects.Close();
            c.DocumentDockService.CloseAll();
            window.Close();
        }
    }

    private static string Office => Path.Combine(RepoTree.Root(), "corpus", "office", "m365-x64", "basic.xlsm");

    // The whole IDE, in its own window, with its views and themes.
    private static Window Show(MainViewViewModel root)
    {
        var window = ToolbarAutomationNameTests.ShowMainView();
        var app = new App();
        app.LoadMarkup();
        var resources = app.Resources;
        app.Resources = new ResourceDictionary();
        window.Resources.MergedDictionaries.Add(resources);
        while (app.Styles.Count > 0)
        {
            var style = app.Styles[0];
            app.Styles.RemoveAt(0);
            window.Styles.Add(style);
        }
        window.DataTemplates.Add(new ViewLocator());
        ((MainView)window.Content!).DataContext = root;
        return window;
    }

    // The dock puts a tab's view in place on a later turn of the dispatcher, after a delay of its own.
    private static async Task Settle(Window window)
    {
        for (var i = 0; i < 12; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    private static TextEditor Editor(Window window) => window.GetVisualDescendants().OfType<UserControl>()
        .Where(view => view is ArchiveDocumentView or ProjectFileDocumentView or RelatedDocumentEditorView or CodeEditorView
            && view.IsEffectivelyVisible)
        .SelectMany(view => view.GetVisualDescendants().OfType<TextEditor>()).First();

    private static void OpenEntry(ArchiveProjectService archives, string path, string? name) =>
        archives.OpenDocument(Entries(archives.Projects.Single(p => p.ContainerPath == path).Root)
            .First(entry => entry is not ContainerFolder && (name is null ? entry.ReadText()?.Text is { Length: > 10 } : entry.Name == name)));

    private static IEnumerable<ContainerEntry> Entries(ContainerEntry entry) =>
        entry is ContainerFolder folder ? folder.Children.SelectMany(Entries).Prepend(entry) : [entry];

    private static TwinBasicFile Source(string name) =>
        new(name + ".twin", 0, 0, 0, [.. Encoding.UTF8.GetBytes("Module " + name)], []);
}
