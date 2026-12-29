using HexIDE.Runtime.Serialization;
using Dock.Model.Core;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.ViewModels;

public sealed class DocumentSessionTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-document-session-" + Guid.NewGuid().ToString("N"));
    private readonly IDocumentDockService dock = Substitute.For<IDocumentDockService>();
    private readonly List<BaseEditorWindowViewModel> tabs = [];
    private readonly List<BaseEditorWindowViewModel> made = [];
    private readonly EventBus bus = new();
    private readonly IProjectService projects = Substitute.For<IProjectService>();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly EditorService editors;
    private readonly ProjectManager manager;
    private readonly DocumentSessionStore store;
    private IDockable? active;

    public DocumentSessionTests()
    {
        Directory.CreateDirectory(directory);
        store = new DocumentSessionStore(Path.Combine(directory, "sessions"));
        dock.AllTabs.Returns(_ => tabs.Cast<IDockable>().ToArray());
        dock.OpenDocuments.Returns(tabs);
        dock.ActiveTab.Returns(_ => active);
        dock.When(d => d.OpenDocument(Arg.Any<BaseEditorWindowViewModel>(), Arg.Any<bool>())).Do(c =>
        {
            var tab = c.Arg<BaseEditorWindowViewModel>();
            tabs.Add(tab);
            made.Add(tab);
            if (c.Arg<bool>()) active = tab;
        });
        dock.TryActivateAny(Arg.Any<Func<IDockable, bool>>()).Returns(c =>
        {
            var found = tabs.FirstOrDefault(t => c.Arg<Func<IDockable, bool>>()(t));
            if (found is null) return false;
            active = found;
            return true;
        });
        editors = new EditorService(Substitute.For<HexIDE.IDE.IWindowManager>(), new HexIDE.Debugging.RunScope(), dock, NewCode, () => new RelatedDocumentEditorViewModel(Substitute.For<ILspClient>(), Substitute.For<IWindowManager>(), localization, Substitute.For<HexIDE.IDE.ISettingsService>(), editors: null),
            () => new ProjectDocumentViewModel(localization), NewDesigner, () => manager!, localization) { DocumentSessions = store };
        manager = new ProjectManager(editors, bus);
        bus.Subscribe<ProjectUnloadedEvent>(_ => { tabs.Clear(); active = null; });
    }

    private CodeEditorViewModel NewCode() => new(Substitute.For<IWindowManager>(), editors, projects, bus,
        Substitute.For<ILspClient>(), Substitute.For<ISettingsService>(), Substitute.For<IStatusBarService>(),
        Substitute.For<IBookmarkService>(), Substitute.For<IBreakpointService>(),
        Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(), Substitute.For<IRunScope>(), localization);

    private FormEditViewModel NewDesigner() => new(null!, bus, projects, null!, null!,
        Substitute.For<ISettingsService>(), localization);

    private ProjectDefinition Project(string name = "Test")
    {
        var project = TestHelpers.CreateProject(name);
        project.AbsolutePath = Path.Combine(directory, name + ".vbp");
        File.WriteAllText(project.AbsolutePath, "");
        var form = StandInForms.CreateForm(project);
        form.AbsolutePath = Path.Combine(directory, "Form1.frm");
        File.WriteAllText(form.AbsolutePath, "");
        project.AddForm(form);
        var module = TestHelpers.CreateModule(project);
        module.AbsolutePath = Path.Combine(directory, "Module1.bas");
        File.WriteAllText(module.AbsolutePath, "");
        project.AddModule(module);
        return project;
    }

    [StandInProjectFormat]
    [AvaloniaFact]
    public void ProjectCloseAndFreshOpenRestoreCodeAndDesignerInOrderAndActiveTab()
    {
        var project = Project();
        manager.AddProject(project);
        editors.EditCode(project.Modules[0]);
        editors.EditForm(project.Forms[0]);
        editors.EditCode(project.Forms[0]);
        active = tabs[0];
        manager.UnloadProject(project);
        // New model instances, as on a fresh process opening the same project.
        var reopened = Project();
        manager.AddProject(reopened);
        tabs.Should().BeEmpty("project loading has not established its baselines yet");
        bus.Publish(new ProjectOpenedEvent(reopened));
        tabs.Should().HaveCount(3);
        tabs[0].Should().BeOfType<CodeEditorViewModel>().Which.ModuleDefinition.Should().BeSameAs(reopened.Modules[0]);
        tabs[1].Should().BeOfType<FormEditViewModel>().Which.FormDefinition.Should().BeSameAs(reopened.Forms[0]);
        tabs[2].Should().BeOfType<CodeEditorViewModel>().Which.FormDefinition.Should().BeSameAs(reopened.Forms[0]);
        active.Should().BeSameAs(tabs[0]);
        new DocumentSessionStore(Path.Combine(directory, "sessions")).Load(project.AbsolutePath).Should().HaveCount(3);
    }

    // Opened again from other files, as after a switch of git branch: the next key goes in where it would have (#8586).
    [StandInProjectFormat]
    // Opened again in one go, as a switch of git branch does it. After closing alone the text isn't kept.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheCaretComesBackToItsTextWhenTheProjectIsOpenedAgain(bool inOneGo)
    {
        const string text = "Sub A()\r\nEnd Sub\r\n\r\nSub B()\r\n    x = 1\r\nEnd Sub\r\n";
        var project = Project();
        project.Modules[0].UpdateCode(text);
        manager.AddProject(project);
        editors.EditCode(project.Modules[0]);
        var editor = tabs[0].Should().BeOfType<CodeEditorViewModel>().Subject;
        editor.CaretOffset = editor.Document.Text.IndexOf("= 1", StringComparison.Ordinal);
        using (inOneGo ? manager.BeginReload() : null)
        {
            manager.UnloadProject(project);

            var reopened = Project();
            reopened.Modules[0].UpdateCode("' new\r\n' lines\r\n" + text);
            manager.AddProject(reopened);
            bus.Publish(new ProjectOpenedEvent(reopened));
        }

        var again = tabs[0].Should().BeOfType<CodeEditorViewModel>().Subject;
        again.Should().NotBeSameAs(editor);
        again.CaretOffset.Should().Be(inOneGo ? again.Document.Text.IndexOf("= 1", StringComparison.Ordinal) : 0);
    }

    [AvaloniaFact]
    public void CarriedFilesProjectViewAndUserControlDesignerAreRestored()
    {
        var project = Project();
        var carried = new RelatedDocumentDefinition(project, "notes.txt", Path.Combine(directory, "notes.txt"));
        File.WriteAllText(carried.AbsolutePath!, "notes");
        project.AddRelatedDocument(carried);
        var control = TestHelpers.CreateModule(project, "Control1", ModuleKind.UserControl);
        control.AbsolutePath = Path.Combine(directory, "Control1.ctl");
        File.WriteAllText(control.AbsolutePath, "");
        var form = StandInForms.CreateForm(project, "Control1");
        form.AbsolutePath = control.AbsolutePath;
        control.UpdateFormPart(form);
        project.AddModule(control);
        editors.EditRelatedDocument(carried);
        editors.EditProject(project);
        editors.EditForm(form);
        editors.SaveOpenDocuments(project);
        tabs.Clear();
        editors.RestoreOpenDocuments(project);
        tabs.Should().HaveCount(3);
        tabs[0].Should().BeOfType<RelatedDocumentEditorViewModel>().Which.RelatedDocument.Should().BeSameAs(carried);
        tabs[1].Should().BeOfType<ProjectDocumentViewModel>().Which.Project.Should().BeSameAs(project);
        tabs[2].Should().BeOfType<FormEditViewModel>().Which.FormDefinition.Should().BeSameAs(form);
    }

    [StandInProjectFormat]
    [AvaloniaFact]
    public void ExplicitlyClosedTabsAndOtherProjectsAreNotRecorded()
    {
        var project = Project();
        var other = Project("Other");
        manager.AddProject(project);
        editors.EditCode(project.Modules[0]);
        editors.EditForm(project.Forms[0]);
        editors.EditCode(other.Modules[0]);
        tabs.RemoveAt(0);
        editors.SaveOpenDocuments(project);
        var saved = store.Load(project.AbsolutePath);
        saved.Should().ContainSingle().Which.Kind.Should().Be("designer");
        tabs.Clear();
        editors.SaveOpenDocuments(project);
        store.Load(project.AbsolutePath).Should().BeEmpty();
    }

    [AvaloniaFact]
    public void MissingRemovedUnknownAndMalformedEntriesDoNotPreventRemainingTabs()
    {
        var project = Project();
        store.Save(project.AbsolutePath, [new("code", Path.Combine(directory, "gone.bas"), false),
            new("code", project.AbsolutePath!, false), new("future-kind", project.Forms[0].AbsolutePath!, false),
            null!, new("designer", project.Forms[0].AbsolutePath!, true)]);
        manager.AddProject(project);
        bus.Publish(new ProjectOpenedEvent(project));
        tabs.Should().ContainSingle().Which.Should().BeOfType<FormEditViewModel>();
        active.Should().BeSameAs(tabs[0]);
    }

    [Fact]
    public void RecoveryAndPathlessProjectsNeitherReadNorOverwriteSavedSessions()
    {
        var project = Project();
        store.Save(project.AbsolutePath, [new("code", project.Modules[0].AbsolutePath!, true)]);
        var recovery = new DocumentSessionStore(Path.Combine(directory, "sessions"), recoveryMode: true);
        recovery.Load(project.AbsolutePath).Should().BeEmpty();
        recovery.Save(project.AbsolutePath, []);
        store.Save(null, [new("code", "unsaved", true)]);
        store.Load(null).Should().BeEmpty();
        store.Load(project.AbsolutePath).Should().ContainSingle();
    }

    [Fact]
    public void UnreadableStateIsIgnoredAndProjectsHaveSeparateRecords()
    {
        var project = Project();
        var other = Project("Other");
        store.Save(project.AbsolutePath, [new("code", project.Modules[0].AbsolutePath!, false)]);
        store.Load(other.AbsolutePath).Should().BeEmpty();
        File.WriteAllText(Directory.GetFiles(Path.Combine(directory, "sessions")).Single(), "{broken");
        store.Load(project.AbsolutePath).Should().BeEmpty();
    }

    // A saved tab can name a member whose folder has since become a link to another computer. Reopening the project used to
    // ask File.Exists about that path first, which reached the host through the link: measured for #6908 with a folder
    // swapped for a link to 203.0.113.x while the IDE was down, a SYN to port 445 as the project opened, and the UI thread
    // blocked in File.Exists under RestoreOpenDocuments for about 21 s. The stand-in is #6906's (PostLoadLinkReachTests): a
    // link to C:\ whose C:\PROGRA~1 the walk can't read. A file that does exist there makes main reopen the tab.
    public static bool CanStandInWithAFile => HexIDE.Tests.Projects.PostLoadLinkReachTests.CanStandIn
        && Directory.EnumerateFiles(@"C:\PROGRA~1").Any();

    [StandInProjectFormat]
    [AvaloniaFact(Skip = @"Needs symbolic links on Windows, C:\PROGRA~1 as a short name, and a file in it",
        SkipUnless = nameof(CanStandInWithAFile))]
    public void A_saved_tab_through_a_link_off_this_computer_is_not_reopened()
    {
        var attributesOf = HexIDE.IO.LocalPath.Attributes;
        try
        {
            var project = Project();
            Directory.CreateSymbolicLink(Path.Combine(directory, "L"), @"C:\");
            var file = Path.GetFileName(Directory.EnumerateFiles(@"C:\PROGRA~1").First());
            var linked = TestHelpers.CreateModule(project, "Linked");
            linked.AbsolutePath = Path.Combine(directory, @"L\PROGRA~1", file);
            project.AddModule(linked);
            editors.EditCode(linked);
            editors.SaveOpenDocuments(project);
            tabs.Clear();
            HexIDE.IO.LocalPath.Attributes = path => path.StartsWith(@"C:\PROGRA~1", StringComparison.OrdinalIgnoreCase)
                ? throw new IOException("stands in for a computer the walk won't contact")
                : attributesOf(path);

            editors.RestoreOpenDocuments(project);

            tabs.Should().BeEmpty("the saved path leads off this computer, so it isn't asked about");
        }
        finally
        {
            HexIDE.IO.LocalPath.Attributes = attributesOf;
        }
    }

    public void Dispose()
    {
        foreach (var tab in made) tab.Dispose();
        Directory.Delete(directory, recursive: true);
    }
}
