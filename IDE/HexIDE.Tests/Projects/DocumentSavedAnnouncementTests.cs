using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Which writes to disk count as a save, and which do not.
///
/// <para>
/// The signal is raised where the bytes are written rather than in an editor, and these tests are what
/// makes that choice worth its extra type. Saving a project writes every form and module without an
/// editor being involved at all — as do saving every project and the prompt shown when something closes
/// with unsaved work — so an editor-raised signal would be silent for the IDE's primary save gesture and
/// loud only for the one that is bound to a broken command.
/// </para>
/// </summary>
public class DocumentSavedAnnouncementTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), "hexide-saved-" + Guid.NewGuid().ToString("N"));

    private readonly IEventBus _eventBus = Substitute.For<IEventBus>();
    private readonly List<DocumentSavedEvent> _announced = [];
    private readonly List<ProjectDefinition> _loaded = [];

    public DocumentSavedAnnouncementTests()
    {
        Directory.CreateDirectory(_dir);
        _eventBus.When(b => b.Publish(Arg.Any<DocumentSavedEvent>()))
            .Do(call => _announced.Add(call.Arg<DocumentSavedEvent>()));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
        GC.SuppressFinalize(this);
    }

    private readonly HexIDE.Lsp.ILspClient _lsp = Substitute.For<HexIDE.Lsp.ILspClient>();
    private readonly IWindowManager _windows = Substitute.For<IWindowManager>();

    private ProjectService MakeService()
    {
        var projectManager = Substitute.For<IProjectManager>();
        projectManager.LoadedProjects.Returns(_ => _loaded);
        projectManager.When(m => m.AddProject(Arg.Any<ProjectDefinition>()))
                      .Do(ci => _loaded.Add(ci.Arg<ProjectDefinition>()));

        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);

        return new ProjectService(            () => throw new InvalidOperationException("new-project dialog must not be reached"),
            _windows,
            _eventBus,
            projectManager,
            Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(),
            sidecar,
            new FileBaselineStore(),
            Substitute.For<HexIDE.Localization.ILocalizationService>(),
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), lspClient: () => _lsp);
    }

    private ProjectDefinition AProjectWith(params string[] moduleNames)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P")
        {
            AbsolutePath = Path.Combine(_dir, "P.vbp"),
        };
        foreach (var name in moduleNames)
        {
            var module = new ModuleDefinition(project, name, ModuleKind.StandardModule)
            {
                AbsolutePath = Path.Combine(_dir, name + ".bas"),
            };
            module.UpdateCode("Sub Main()\r\nEnd Sub\r\n");
            project.AddModule(module);
        }
        _loaded.Add(project);
        return project;
    }

    private static FormDefinition AddForm(ProjectDefinition project, string name)
    {
        var form = new FormDefinition(project, [new ComponentInstance(FormComponentClass.Instance, name)], "")
        {
            AbsolutePath = Path.Combine(Path.GetDirectoryName(project.AbsolutePath)!, name + ".frm"),
        };
        project.AddForm(form);
        return form;
    }

    [Vb6Format]
    [Fact]
    public async Task SavesReportCompletedDiskChangesDirectly()
    {
        var module = AProjectWith("Module1").Modules[0];
        var service = MakeService();
        await service.SaveModule(module, false);
        await service.SaveModule(module, false);
        File.Exists(module.AbsolutePath).Should().BeTrue();
        var calls = _lsp.ReceivedCalls().Where(c => c.GetMethodInfo().Name == "NotifyWatchedFile").ToArray();
        calls.Should().HaveCount(2);
        calls[0].GetArguments().Should().Equal(module.AbsolutePath, 1);
        calls[1].GetArguments().Should().Equal(module.AbsolutePath, 2);
    }

    [Vb6Format]
    [Theory]
    [InlineData(ModuleKind.StandardModule)]
    [InlineData(ModuleKind.ClassModule)]
    public async Task FirstModuleWriteReportsCreationOnce(ModuleKind kind)
    {
        var project = AProjectWith("Module1");
        var module = project.Modules[0];
        // Both module kinds use the same writer.
        if (kind == ModuleKind.ClassModule)
        {
            module = new ModuleDefinition(project, "Class1", kind)
            { AbsolutePath = Path.Combine(_dir, "Class1.cls") };
            project.AddModule(module);
        }
        var path = module.AbsolutePath!;
        _lsp.When(c => c.DidCreateFilesAsync(Arg.Any<string[]>(), Arg.Any<CancellationToken>()))
            .Do(_ => File.Exists(path).Should().BeTrue());
        var service = MakeService();
        await service.SaveModule(module, false);
        await service.SaveModule(module, false);
        await _lsp.Received(1).DidCreateFilesAsync(
            Arg.Is<string[]>(uris => uris.Length == 1 && uris[0] == new Uri(path).AbsoluteUri),
            Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [Fact]
    public async Task FirstFormWriteReportsCreation()
    {
        var form = AddForm(AProjectWith(), "Form1");
        await MakeService().SaveForm(form, false);
        await _lsp.Received(1).DidCreateFilesAsync(
            Arg.Is<string[]>(uris => uris.Length == 1 && uris[0] == new Uri(form.AbsolutePath!).AbsoluteUri),
            Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [Fact]
    public async Task SaveAsReportsTheNewFileAndKeepsTheOldFile()
    {
        var module = AProjectWith("Module1").Modules[0];
        var service = MakeService();
        await service.SaveModule(module, false);
        var original = module.AbsolutePath!;
        _lsp.ClearReceivedCalls();
        var target = Path.Combine(_dir, "Copy.bas");
        _windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(target);
        await service.SaveModule(module, true);
        File.Exists(original).Should().BeTrue();
        File.Exists(target).Should().BeTrue();
        await _lsp.Received(1).DidCreateFilesAsync(
            Arg.Is<string[]>(uris => uris.Length == 1 && uris[0] == new Uri(target).AbsoluteUri),
            Arg.Any<CancellationToken>());
        await _lsp.DidNotReceive().DidRenameFilesAsync(Arg.Any<HexIDE.Lsp.Messages.FileRename[]>(), Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [Fact]
    public async Task SavingToDirectoryReportsEveryNewFile()
    {
        var project = AProjectWith("Module1");
        AddForm(project, "Form1");
        var target = Path.Combine(_dir, "new-directory");
        await MakeService().SaveProjectToDirectory(project, target);
        foreach (var name in new[] { "Module1.bas", "Form1.frm", "P.vbp" })
        {
            var uri = new Uri(Path.Combine(target, name)).AbsoluteUri;
            await _lsp.Received(1).DidCreateFilesAsync(
                Arg.Is<string[]>(uris => uris.Length == 1 && uris[0] == uri), Arg.Any<CancellationToken>());
        }
    }

    [Vb6Format]
    [Fact]
    public async Task ExplorerRemoveLeavesTheFileAndReportsNoDeletion()
    {
        var project = AProjectWith();
        var form = AddForm(project, "Form1");
        var service = MakeService();
        await service.SaveForm(form, false);
        _lsp.ClearReceivedCalls();
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(new[] { project });
        var explorer = new HexIDE.Tools.ProjectToolViewModel(new HexIDE.Debugging.RunScope(), manager, _eventBus, service,
            Substitute.For<IEditorService>(), Substitute.For<HexIDE.Localization.ILocalizationService>());
        explorer.SelectedForm = explorer.LoadedProjects[0].Elements.OfType<HexIDE.Tools.FormViewModel>().Single();
        explorer.DeleteForm();
        project.Forms.Should().BeEmpty();
        File.Exists(form.AbsolutePath).Should().BeTrue();
        await _lsp.DidNotReceive().DidDeleteFilesAsync(Arg.Any<string[]>(), Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [Fact]
    public async Task TemporaryCopiesDoNotReportCreation()
    {
        var module = AProjectWith("Module1").Modules[0];
        await MakeService().SaveModuleCore(module, false, announceSave: false);
        File.Exists(module.AbsolutePath).Should().BeTrue();
        await _lsp.DidNotReceive().DidCreateFilesAsync(Arg.Any<string[]>(), Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [Fact]
    public async Task FailedWriteDoesNotReportCreation()
    {
        var module = AProjectWith("Module1").Modules[0];
        module.AbsolutePath = _dir; // A directory cannot be replaced by a module file.
        var save = () => MakeService().SaveModule(module, false);
        (await save.Should().ThrowAsync<Exception>()).Which.Should()
            .Match<Exception>(ex => ex is IOException || ex is UnauthorizedAccessException);
        await _lsp.DidNotReceive().DidCreateFilesAsync(Arg.Any<string[]>(), Arg.Any<CancellationToken>());
    }

    [Vb6Format]
    [Fact]
    public async Task A_later_write_failure_still_reports_files_already_created()
    {
        var project = AProjectWith("Module1", "Module2");
        var first = project.Modules[0].AbsolutePath!;
        Directory.CreateDirectory(project.Modules[1].AbsolutePath!);

        var save = () => MakeService().SaveProject(project, false);
        (await save.Should().ThrowAsync<Exception>()).Which.Should()
            .Match<Exception>(ex => ex is IOException || ex is UnauthorizedAccessException);

        File.Exists(first).Should().BeTrue();
        await _lsp.Received(1).DidCreateFilesAsync(
            Arg.Is<string[]>(uris => uris.Length == 1 && uris[0] == new Uri(first).AbsoluteUri),
            Arg.Any<CancellationToken>());
    }

    // ── What counts ───────────────────────────────────────────────────────────────────────────────────

    [Vb6Format]
    [Fact]
    public async Task SavingAFormAnnouncesIt()
    {
        var project = AProjectWith();
        var form = AddForm(project, "Form1");

        await MakeService().SaveForm(form, false);

        var saved = _announced.Should().ContainSingle().Which;
        saved.Form.Should().BeSameAs(form);
        saved.Module.Should().BeNull();
    }

    [Vb6Format]
    [Fact]
    public async Task SavingAModuleAnnouncesIt()
    {
        var project = AProjectWith("Module1");

        await MakeService().SaveModule(project.Modules[0], false);

        _announced.Should().ContainSingle()
            .Which.Module.Should().BeSameAs(project.Modules[0]);
    }

    [Vb6Format]
    [Fact]
    public async Task SavingTheWholeProjectAnnouncesEveryModule()
    {
        // The gesture an editor-raised signal would miss entirely: File > Save Project and the toolbar
        // button write every document with no editor involved.
        var project = AProjectWith("Module1", "Module2", "Module3");
        AddForm(project, "Form1");

        await MakeService().SaveProject(project, false);

        _announced.Select(e => e.Module?.Name ?? e.Form!.Name)
            .Should().BeEquivalentTo(["Form1", "Module1", "Module2", "Module3"]);
    }

    [Vb6Format]
    [Fact]
    public async Task EachSaveIsAnnouncedOnceNotOncePerCall()
    {
        var project = AProjectWith("Module1");
        var service = MakeService();

        await service.SaveModule(project.Modules[0], false);
        await service.SaveModule(project.Modules[0], false);

        _announced.Should().HaveCount(2, "two saves happened, and each is a separate fact about the file");
    }

    // ── What does not ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AModuleTheIdeRefusedToWriteIsNotAnnounced()
    {
        // A refusal is the opposite of a save. Announcing one would have a server re-read a file that
        // still holds the previous content and conclude the developer's edit had no effect.
        //
        // A REFUSAL, not an exception, and the distinction is why this test looks the way it does. My
        // first version pointed the module at an unwritable path, which throws — so the announcement was
        // never reached whether or not it was guarded, and the test passed against a version that
        // announced unconditionally. This drives the real refusal: a UserControl whose designer half
        // cannot be reproduced faithfully, which returns false without throwing.
        var project = new ProjectDefinition(VBProjectType.EXE, "P")
        {
            AbsolutePath = Path.Combine(_dir, "P.vbp"),
        };
        var control = new ModuleDefinition(project, "UserControl1", ModuleKind.UserControl)
        {
            AbsolutePath = Path.Combine(_dir, "UserControl1.ctl"),
        };
        var designerHalf = new FormDefinition(
            project, [new ComponentInstance(FormComponentClass.Instance, "UserControl1")], "");
        designerHalf.MarkUnfaithfulToSave(
            UnfaithfulSaveCause.NestedContainers, "it nests controls that HexIDE would flatten on save");
        control.UpdateFormPart(designerHalf);
        project.AddModule(control);
        _loaded.Add(project);

        var written = await MakeService().SaveModuleCore(control, saveAs: false);

        written.Should().BeFalse("the fixture is meant to be refused, not merely to fail");
        _announced.Should().BeEmpty();
    }

    [Vb6Format]
    [Fact]
    public async Task WritingACopyElsewhereIsNotAnnounced()
    {
        // Make EXE writes every module into a temporary directory through this same code and then puts
        // every AbsolutePath back. Announcing those would report saves the developer never made, and point
        // a server at files that are about to be deleted.
        //
        // Driven through the core directly because Make EXE itself needs a published standalone runtime
        // and refuses long before it reaches this loop. That is also why the flag exists rather than a
        // rule about temporary paths: SaveProjectToDirectory writes elsewhere too and IS a real save.
        var project = AProjectWith("Module1");

        var written = await MakeService().SaveModuleCore(
            project.Modules[0], saveAs: false, announceSave: false);

        written.Should().BeTrue("the file is still written — only the announcement is suppressed");
        _announced.Should().BeEmpty();
    }

    [Vb6Format]
    [Fact]
    public async Task SavingTheProjectToANewDirectoryStillAnnounces()
    {
        // The sibling of the Make-EXE path, and the reason the suppression is a parameter rather than a
        // rule about temporary directories: both write every module somewhere else through the same code,
        // and this one is a real save. It repoints each AbsolutePath PERMANENTLY, so those files are now
        // the project's files and a server should know they were written.
        //
        // Forms too, since #729: they used to be written here without a word, so a server kept a form's
        // pre-save text while its modules were refreshed.
        var project = AProjectWith("Module1", "Module2");
        AddForm(project, "Form1");
        var destination = Path.Combine(_dir, "elsewhere");
        Directory.CreateDirectory(destination);

        await MakeService().SaveProjectToDirectory(project, destination);

        _announced.Select(e => e.Module?.Name ?? e.Form!.Name).Should().BeEquivalentTo(["Form1", "Module1", "Module2"]);
    }

    [Vb6Format]
    [Fact]
    public async Task SavingTheProjectToANewDirectoryAnnouncesItsFormsToo()
    {
        // The half that was missing, and it was the half that mattered most. SerializeFormToFile repoints
        // every form's AbsolutePath, so this loop renames each of them as far as the language layer is
        // concerned -- a document is named by its file. Without the event a server goes on holding each
        // form under the name it had in the old directory, and every later change reaches it under a name
        // it was never told about (#273 task 2.4a).
        //
        // The module loop beside it had always announced, through SaveModuleCore. The two halves of one
        // method simply disagreed, which is why the gap survived: the test above passes either way.
        var project = AProjectWith("Module1");
        var form = new FormDefinition(project, FormComponentClass.Instance, "Form1");
        project.AddForm(form);
        var destination = Path.Combine(_dir, "elsewhere-with-a-form");
        Directory.CreateDirectory(destination);

        await MakeService().SaveProjectToDirectory(project, destination);

        _announced.Should().Contain(e => e.Form == form,
            "a form whose path this method repointed has been renamed as far as any server is concerned");
        _announced.Select(e => e.Module?.Name ?? e.Form!.Name)
            .Should().BeEquivalentTo(["Form1", "Module1"]);
    }

    [Fact]
    public void TheEventCarriesTheDefinitionRatherThanAPath()
    {
        // A path cannot be turned back into the identity a server knows the document by: that is fixed
        // when the document is opened and held by the editor's session, and for a VB6 document it bears no
        // relation to where the file lives. Subscribers match on the definition, as they do for every
        // other event about their document.
        var project = AProjectWith("Module1");

        var e = new DocumentSavedEvent(null, project.Modules[0]);

        e.Module.Should().BeSameAs(project.Modules[0]);
        e.Form.Should().BeNull();
    }
}
