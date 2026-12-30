using HexIDE.Tests.Infrastructure;
using HexIDE.Runtime.Serialization;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Covers the closed-form overwrite (issue #23).
///
/// A <c>.frm</c> that is not open in a tab used to be skipped by the file watcher
/// (<c>DirtyDetector.ClassifyForm</c> returned <c>Indeterminate</c> for <c>!IsOpen</c>), so its cached
/// model stayed at the pre-change content. Because <see cref="ProjectService.SaveProject"/> writes every
/// form unconditionally — <c>IsDirty</c> gates only the close-time prompt — the next save serialised that
/// stale model back over the file, silently discarding whatever had landed on disk.
///
/// These tests exercise the two halves at the service level: adopting an external change must leave the
/// form reported as clean (so the watcher classifies the *next* change correctly rather than raising a
/// false conflict), and a save afterwards must not revert the adopted content.
/// </summary>
public class ExternalFormChangeTests : IDisposable
{
    private readonly string dir = Path.Join(Path.GetTempPath(), "hexide-extchange-" + Guid.NewGuid().ToString("N"));
    private readonly List<ProjectDefinition> loaded = new();

    public ExternalFormChangeTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        GC.SuppressFinalize(this);
    }

    private const string OneTextBox =
        "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n" +
        "   Begin VB.TextBox Text1 \r\n      Left            =   120\r\n   End\r\n" +
        "End\r\nAttribute VB_Name = \"Form1\"\r\n" +
        "Private Sub Form_Load()\r\nEnd Sub\r\n";

    /// <summary>What a `git pull` might land: a second control and different code.</summary>
    private const string TwoControlsPulled =
        "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n" +
        "   Begin VB.TextBox Text1 \r\n      Left            =   120\r\n   End\r\n" +
        "   Begin VB.CommandButton Command1 \r\n      Left            =   240\r\n   End\r\n" +
        "End\r\nAttribute VB_Name = \"Form1\"\r\n" +
        "Private Sub Form_Load()\r\n    Text1.Text = \"pulled\"\r\nEnd Sub\r\n";

    private readonly EventBus events = new();
    private readonly FileBaselineStore baselines = new();

    private ProjectService MakeService()
    {
        var projectManager = Substitute.For<IProjectManager>();
        projectManager.LoadedProjects.Returns(_ => loaded);
        projectManager.When(m => m.AddProject(Arg.Any<ProjectDefinition>()))
                      .Do(ci => loaded.Add(ci.Arg<ProjectDefinition>()));

        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);

        var windows = Substitute.For<IWindowManager>();
        // Keep My Changes, where a save finds the file changed outside (#8538).
        windows.ShowDialog(Arg.Any<HexIDE.Forms.ViewModels.FileConflictViewModel>()).Returns(true);
        return new ProjectService(            () => throw new InvalidOperationException("new-project dialog must not be reached"),
            windows,
            events,
            projectManager,
            Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(),
            sidecar,
            baselines,
            Substitute.For<HexIDE.Localization.ILocalizationService>(),
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
    }

    /// <summary>
    /// Opens the project and saves once, so every baseline matches this build's serializer output — a
    /// hand-authored fixture can differ cosmetically from what a save writes and would otherwise register
    /// as dirty for reasons unrelated to the test.
    /// </summary>
    private async Task<(ProjectService svc, FormDefinition form, string frmPath)> OpenNormalised()
    {
        var frmPath = Path.Join(dir, "Form1.frm");
        File.WriteAllText(frmPath, OneTextBox);
        File.WriteAllText(Path.Join(dir, "Test.vbp"), "Type=Exe\r\nForm=Form1.frm\r\nName=\"Test\"\r\n");

        var svc = MakeService();
        await svc.OpenProject(Path.Join(dir, "Test.vbp"));
        var project = loaded.Single();
        await svc.SaveProject(project, saveAs: false);
        return (svc, project.Forms.Single(), frmPath);
    }

    /// <summary>The same project with a standard module beside the form, opened and saved once.</summary>
    private async Task<(ProjectService svc, ModuleDefinition module)> OpenWithModule()
    {
        File.WriteAllText(Path.Join(dir, "Form1.frm"), OneTextBox);
        File.WriteAllText(Path.Join(dir, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\nPublic Sub Hello()\r\nEnd Sub\r\n");
        File.WriteAllText(Path.Join(dir, "Test.vbp"),
            "Type=Exe\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nName=\"Test\"\r\n");

        var svc = MakeService();
        await svc.OpenProject(Path.Join(dir, "Test.vbp"));
        var project = loaded.Single();
        await svc.SaveProject(project, saveAs: false);
        return (svc, project.Modules.Single());
    }

    internal static CodeEditorViewModel Editor(IProjectService svc, IEventBus events) => new(
        Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(), svc, events,
        Substitute.For<HexIDE.Lsp.ILspClient>(), Substitute.For<ISettingsService>(),
        Substitute.For<IStatusBarService>(), Substitute.For<HexIDE.Bookmarks.IBookmarkService>(),
        Substitute.For<HexIDE.Debugging.IBreakpointService>(),
        Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
        Substitute.For<HexIDE.Debugging.IRunScope>(), Substitute.For<HexIDE.Localization.ILocalizationService>());

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    [AvaloniaFact(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    public async Task Irregular5974_Reload_refuses_a_fifo_companion()
    {
        var (service, form, path) = await OpenNormalised();
        var code = form.Code;
        await using var fifo = await UnixFifo.Create(Path.ChangeExtension(path, ".frx"));
        await fifo.Run(async () =>
        {
            Func<Task> reload = async () => await service.ReloadFormFromDisk(form);
            await reload.Should().ThrowAsync<HexIDE.IO.NotARegularFileException>();
            form.Code.Should().Be(code);
        });
    }

    [AvaloniaFact(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    public async Task Irregular5974_Add_file_refuses_a_fifo_companion()
    {
        var (service, form, path) = await OpenNormalised();
        var addedPath = Path.Join(dir, "Added.frm");
        File.WriteAllText(addedPath, OneTextBox.Replace("Form1", "Added"));
        await using var fifo = await UnixFifo.Create(Path.ChangeExtension(addedPath, ".frx"));
        await fifo.Run(async () =>
        {
            Func<Task> add = async () => await service.AddExistingForm(form.Owner, addedPath);
            await add.Should().ThrowAsync<HexIDE.IO.NotARegularFileException>();
            form.Owner.Forms.Should().ContainSingle().Which.Should().BeSameAs(form);
        });
    }

    // #2862: applying the buffer to the model is not a save.
    [AvaloniaFact]
    public async Task OpenModule_AppliedEditsConflictUntilSaved()
    {
        var (svc, module) = await OpenWithModule();
        using var editor = Editor(svc, events).Initialize(module);
        editor.Document.Text += "' edited\r\n";
        events.Publish(new ApplyAllUnsavedChangesEvent());
        editor.BufferBody.Should().Be(module.Code);
        module.Code.Should().Contain("' edited");
        var path = Path.Join(dir, "Module1.bas");
        File.AppendAllText(path, "' external\r\n");
        var target = new WatchedFileTarget(path, null, module, editor, null);
        var detector = new DirtyDetector(baselines, svc);
        detector.Classify(target).Should().Be(ReloadDecision.Conflict);

        await svc.SaveProject(loaded.Single(), saveAs: false);
        File.AppendAllText(path, "' another external change\r\n");
        detector.Classify(target).Should().Be(ReloadDecision.CleanReload);
    }

    [AvaloniaFact]
    public async Task OpenForm_AppliedEditsConflictUntilSaved()
    {
        var (svc, form, path) = await OpenNormalised();
        using var editor = Editor(svc, events).Initialize(form);
        editor.Document.Text += "' edited\r\n";
        events.Publish(new ApplyAllUnsavedChangesEvent());
        editor.BufferBody.Should().Be(form.Code);
        form.Code.Should().Contain("' edited");
        File.AppendAllText(path, "' external\r\n");
        var target = new WatchedFileTarget(path, form, null, editor, null);
        var detector = new DirtyDetector(baselines, svc);
        detector.Classify(target).Should().Be(ReloadDecision.Conflict);

        await svc.SaveProject(loaded.Single(), saveAs: false);
        File.AppendAllText(path, "' another external change\r\n");
        detector.Classify(target).Should().Be(ReloadDecision.CleanReload);
    }

    // The module overload exists for get_file_content, whose hasUnsavedChanges used to report only whether
    // the text came from an open editor. (#481)
    [Fact]
    public async Task UntouchedModule_ReportsNoUnsavedChanges()
    {
        var (svc, module) = await OpenWithModule();

        svc.HasUnsavedChanges(module).Should().BeFalse();
    }

    [Fact]
    public async Task EditedModule_ReportsUnsavedChanges()
    {
        var (svc, module) = await OpenWithModule();

        module.UpdateCode("Public Sub Hello()\r\n    ' edited in the IDE\r\nEnd Sub\r\n");

        svc.HasUnsavedChanges(module).Should().BeTrue();
    }

    [Fact]
    public async Task UntouchedForm_ReportsNoUnsavedChanges()
    {
        var (svc, form, _) = await OpenNormalised();

        svc.HasUnsavedChanges(form).Should().BeFalse();
    }

    [Fact]
    public async Task EditedForm_ReportsUnsavedChanges()
    {
        var (svc, form, _) = await OpenNormalised();

        form.UpdateCode("Private Sub Form_Load()\r\n    ' edited in the IDE\r\nEnd Sub\r\n");

        svc.HasUnsavedChanges(form).Should().BeTrue();
    }

    [Fact]
    public async Task ReloadFromDisk_AdoptsExternalChange_AndLeavesFormClean()
    {
        var (svc, form, frmPath) = await OpenNormalised();

        File.WriteAllText(frmPath, TwoControlsPulled);
        (await svc.ReloadFormFromDisk(form)).Should().BeTrue();

        form.Code.Should().Contain("pulled");
        form.Components.Select(c => c.GetPropertyOrDefault(VBProperties.NameProperty))
            .Should().Contain("Command1");

        // The render baseline must be re-established by the reload; otherwise the untouched form reports
        // itself as edited — a spurious save prompt on close, and a false Conflict on the next external
        // change (which is what the watcher now asks HasUnsavedChanges to decide).
        svc.HasUnsavedChanges(form).Should().BeFalse();
    }

    [Fact]
    public async Task ReloadFromDisk_LeavesAFormThatWasEditedWhileItsFileWasRead()
    {
        var (svc, form, frmPath) = await OpenNormalised();
        File.WriteAllText(frmPath, TwoControlsPulled);

        var asked = 0;
        using (events.Subscribe<ApplyAllUnsavedChangesEvent>(_ => { if (++asked == 2) form.UpdateCode("' typed\r\n"); }))
            (await svc.ReloadFormFromDisk(form)).Should().BeFalse();
        asked.Should().Be(2);
        form.Code.Should().Be("' typed\r\n");
        svc.HasUnsavedChanges(form).Should().BeTrue();
        (await svc.ReloadFormFromDisk(form)).Should().BeTrue("nobody types this time");
        form.Code.Should().Contain("pulled");
    }

    [Fact]
    public async Task ReloadFromDisk_LeavesAModuleThatWasEditedWhileItsFileWasRead()
    {
        var (svc, module) = await OpenWithModule();
        File.AppendAllText(Path.Join(dir, "Module1.bas"), "' pulled\r\n");

        var asked = 0;
        using (events.Subscribe<ApplyAllUnsavedChangesEvent>(_ => { if (++asked == 2) module.UpdateCode("' typed\r\n"); }))
            (await svc.ReloadModuleFromDisk(module)).Should().BeFalse();
        asked.Should().Be(2);
        module.Code.Should().Be("' typed\r\n");
        svc.HasUnsavedChanges(module).Should().BeTrue();
        (await svc.ReloadModuleFromDisk(module)).Should().BeTrue("nobody types this time");
        module.Code.Should().Contain("pulled");
    }

    [Fact]
    public async Task SaveAfterReload_DoesNotRevertTheExternalChange()
    {
        var (svc, form, frmPath) = await OpenNormalised();
        var project = loaded.Single();

        File.WriteAllText(frmPath, TwoControlsPulled);
        await svc.ReloadFormFromDisk(form);

        await svc.SaveProject(project, saveAs: false);

        // End-to-end guard rather than a regression test: this passes with or without the classifier fix,
        // because it calls ReloadFormFromDisk directly and so bypasses the skip that caused #23. What it
        // pins is the other half — that once the external change *is* adopted, the unconditional
        // save-every-form loop writes it back out rather than reverting it. The classifier itself is
        // covered by DirtyDetectorTests.NotOpenForm_*.
        var onDisk = File.ReadAllText(frmPath);
        onDisk.Should().Contain("pulled");
        onDisk.Should().Contain("Command1");
    }
}
