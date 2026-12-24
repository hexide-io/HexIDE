using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;
using HexIDE.Bookmarks;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.VisualDesigner;

namespace HexIDE.Integration.Tests.Controls;

public class DocumentFloatingTests
{
    // The project file's own text has only its tab: one closed with a floated window took the edit with it (#8286).
    private static BaseEditorWindowViewModel CreateDocument(string kind) => kind switch
    {
        "designer" => new FormEditViewModel(),
        "project text" => new ProjectFileDocumentViewModel(new ProjectFileSource(
            new ProjectDefinition(VBProjectType.EXE, "Project1") { AbsolutePath = Path.Combine(Path.GetTempPath(), "Project1.vbp") }),
            events: null) { IsModified = true },
        _ => new CodeEditorViewModel(Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(),
            Substitute.For<IProjectService>(), Substitute.For<IEventBus>(), Substitute.For<ILspClient>(),
            Substitute.For<ISettingsService>(), Substitute.For<IStatusBarService>(), Substitute.For<IBookmarkService>(),
            Substitute.For<HexIDE.Debugging.IBreakpointService>(), Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
            Substitute.For<HexIDE.Debugging.IRunScope>(), Substitute.For<ILocalizationService>()),
    };

    [AvaloniaTheory]
    [InlineData("code")]
    [InlineData("designer")]
    [InlineData("project text")]
    public void Document_tab_menu_offers_no_float(string kind)
    {
        using var document = CreateDocument(kind);
        document.Title = "Document";
        var factory = new Factory();
        var documents = new DocumentDock
        {
            CanFloat = false,
            VisibleDockables = factory.CreateList<IDockable>(document), ActiveDockable = document,
        };
        var root = new RootDock
        {
            VisibleDockables = factory.CreateList<IDockable>(documents), ActiveDockable = documents,
        };
        factory.InitLayout(root);
        var host = new DockControl { Layout = root };
        var window = new Window { Content = host, Width = 800, Height = 600 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var tab = host.GetVisualDescendants().OfType<DocumentTabStripItem>().Single();
            var menu = tab.DocumentContextMenu;
            menu.Should().NotBeNull();
            menu!.Open();
            Dispatcher.UIThread.RunJobs();
            var items = menu.Items.OfType<MenuItem>().ToArray();
            items.Should().NotBeEmpty();
            var floatItems = items.Where(i => i.Header?.ToString()?.Replace("_", "").ToLowerInvariant() is "float" or "float all").ToArray();
            floatItems.Should().HaveCount(2);
            floatItems.Should().OnlyContain(i => !i.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("code")]
    [InlineData("designer")]
    [InlineData("project text")]
    public void Float_attempts_leave_document_in_tab_list(string kind)
    {
        using var document = CreateDocument(kind);
        var factory = new Factory();
        var documents = new DocumentDock
        {
            CanFloat = false,
            VisibleDockables = factory.CreateList<IDockable>(document), ActiveDockable = document,
        };
        var root = new RootDock
        {
            VisibleDockables = factory.CreateList<IDockable>(documents), ActiveDockable = documents,
        };
        factory.InitLayout(root);

        factory.FloatDockable(document);
        factory.FloatAllDockables(document);

        documents.VisibleDockables.Should().Contain(document);
        document.Owner.Should().BeSameAs(documents);
        root.Windows.Should().BeNullOrEmpty();
    }
}
