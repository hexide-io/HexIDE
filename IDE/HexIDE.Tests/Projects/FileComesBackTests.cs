using System.ComponentModel;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Localization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A module's file goes away and comes back, as when git switches to a branch that doesn't have it and back again. The file
/// watcher forgets a file that's gone, and then took an edited module for an unedited one: it read the file again, and the
/// unsaved work, its undo steps and its crash backup went without a question (#8607).
/// </summary>
public sealed class FileComesBackTests : IDisposable
{
    private const string Edit = "' eine Stunde Arbeit\r\n";
    private const string Theirs = "' von woanders\r\n";

    private readonly string directory = Directory.CreateTempSubdirectory("hexide-comes-back-").FullName;
    private readonly List<ProjectDefinition> loaded = [];
    private readonly List<BaseEditorWindowViewModel> open = [];
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IProjectRunnerService runner = Substitute.For<IProjectRunnerService>();
    private readonly IProjectManager manager = Substitute.For<IProjectManager>();
    private readonly FileBaselineStore known = new();
    private readonly EventBus events = new();
    private readonly ILocalizationService localization = Substitute.For<ILocalizationService>();
    private readonly TaskCompletionSource answered = new();
    private readonly List<string[]> questions = [];
    private readonly ProjectService service;

    public FileComesBackTests()
    {
        manager.LoadedProjects.Returns(loaded);
        manager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(call => loaded.Add(call.Arg<ProjectDefinition>()));
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(async call =>
        {
            var question = call.Arg<FileConflictViewModel>();
            questions.Add([.. question.Files.Select(file => file.Name)]);
            await answered.Task;
            question.KeepAll();
            return true;
        });
        service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, known, localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
    }

    public void Dispose()
    {
        foreach (var editor in open.OfType<IDisposable>())
            editor.Dispose();
        // A code window closed with unsaved text leaves its language-server session to the project (#3064).
        foreach (var project in loaded)
            events.Publish(new ProjectUnloadedEvent(project));
        DirectoryCleanup.DeleteWhenReleased(directory);
    }

    private string FileOf(string name) => Path.Join(directory, name);

    private async Task<ModuleDefinition> Open(string file, bool window)
    {
        File.WriteAllText(FileOf("Module1.bas"), "Attribute VB_Name = \"Module1\"\r\nPublic Sub Eins()\r\nEnd Sub\r\n");
        File.WriteAllText(FileOf("Class1.cls"), "VERSION 1.0 CLASS\r\nBEGIN\r\n  MultiUse = -1  'True\r\nEND\r\nAttribute VB_Name = \"Class1\"\r\n"
            + "Attribute VB_GlobalNameSpace = False\r\nAttribute VB_Creatable = True\r\nAttribute VB_PredeclaredId = False\r\n"
            + "Attribute VB_Exposed = False\r\nPublic Sub Eins()\r\nEnd Sub\r\n");
        File.WriteAllText(FileOf("P.vbp"), "Type=Exe\r\nModule=Module1; Module1.bas\r\nClass=Class1; Class1.cls\r\nStartup=\"Sub Main\"\r\nName=\"P\"\r\n");
        await service.OpenProject(FileOf("P.vbp"));
        var module = loaded.Single().Modules.Single(module => module.Name == Path.GetFileNameWithoutExtension(file));
        if (window)
            open.Add(ExternalFormChangeTests.Editor(service, events).Initialize(module));
        return module;
    }

    // As crash recovery does every few seconds, the text in the code window is copied into the module. Nothing is saved by that.
    private void Type(ModuleDefinition module)
    {
        if (open.OfType<CodeEditorViewModel>().SingleOrDefault() is { } editor)
        {
            editor.Document.Text += Edit;
            events.Publish(new ApplyAllUnsavedChangesEvent());
        }
        else
            module.UpdateCode(module.Code + Edit);
        module.Code.Should().EndWith(Edit);
        service.HasUnsavedChanges(module).Should().BeTrue();
    }

    private FileWatcherService Watch()
    {
        var settings = Substitute.For<ISettingsService>();
        settings.ReloadFilesChangedOutsideIde.Returns(true);
        var clock = Substitute.For<HexIDE.IDE.IClock>();
        clock.UtcNow.Returns(_ => DateTime.UtcNow);
        var documents = Substitute.For<IDocumentDockService>();
        documents.OpenDocuments.Returns(open);
        return new FileWatcherService(manager, documents, runner, settings, known, service, events, windows,
            Substitute.For<IStatusBarService>(), localization, clock, Substitute.For<IHeaderRefresher>());
    }

    private static async Task<bool> Wait(Func<bool> until, int milliseconds = 8000)
    {
        for (var over = DateTime.UtcNow.AddMilliseconds(milliseconds); !until() && DateTime.UtcNow < over;)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }
        return until();
    }

    private string? BackupOf(string file) => service.CaptureUnsavedWork().SelectMany(project => project.Documents)
        .SingleOrDefault(document => document.Path == FileOf(file))?.Content?.Text;

    [AvaloniaTheory]
    [InlineData("Module1.bas", true)]
    [InlineData("Module1.bas", false)]
    [InlineData("Class1.cls", true)]
    [InlineData("Class1.cls", false)]
    public async Task An_edited_module_whose_file_goes_and_comes_back_is_asked_about_and_kept(string file, bool window)
    {
        var module = await Open(file, window);
        using var watcher = Watch();
        Type(module);
        var bytes = File.ReadAllBytes(FileOf(file));

        File.Delete(FileOf(file));
        (await Wait(() => known.TryGet(FileOf(file)) is null)).Should().BeTrue("a file that's gone is forgotten");
        File.WriteAllBytes(FileOf(file), bytes);
        (await Wait(() => questions.Count > 0)).Should().BeTrue();

        module.Code.Should().EndWith(Edit, "the question isn't answered yet");
        BackupOf(file).Should().EndWith(Edit, "nor is the backup given up before the answer");
        answered.SetResult();
        await Wait(() => known.TryGet(FileOf(file)) is not null);

        questions.Should().ContainSingle().Which.Should().Equal(module.Name);
        module.Code.Should().EndWith(Edit);
        service.HasUnsavedChanges(module).Should().BeTrue();
        BackupOf(file).Should().EndWith(Edit);
        File.ReadAllBytes(FileOf(file)).Should().Equal(bytes);
    }

    // With no window open it kept its old text, and the next edit and save wrote that over what had come back.
    [AvaloniaTheory]
    [InlineData("Module1.bas", true)]
    [InlineData("Module1.bas", false)]
    [InlineData("Class1.cls", true)]
    [InlineData("Class1.cls", false)]
    public async Task One_with_nothing_unsaved_takes_what_comes_back(string file, bool window)
    {
        var module = await Open(file, window);
        using var watcher = Watch();
        var text = File.ReadAllText(FileOf(file));

        File.Delete(FileOf(file));
        (await Wait(() => known.TryGet(FileOf(file)) is null)).Should().BeTrue();
        File.WriteAllText(FileOf(file), text + Theirs);

        (await Wait(() => module.Code.EndsWith(Theirs, StringComparison.Ordinal))).Should().BeTrue();
        service.HasUnsavedChanges(module).Should().BeFalse();
        await service.SaveProject(loaded.Single(), saveAs: false);
        File.ReadAllText(FileOf(file)).Should().Be(text + Theirs);
        questions.Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task While_a_program_runs_the_edit_stays_and_the_question_comes_when_it_stops()
    {
        var module = await Open("Module1.bas", window: true);
        using var watcher = Watch();
        Type(module);
        var text = File.ReadAllText(FileOf("Module1.bas"));
        runner.IsRunning.Returns(true);

        File.Delete(FileOf("Module1.bas"));
        await Wait(() => false, 700);
        File.WriteAllText(FileOf("Module1.bas"), text + Theirs);
        await Wait(() => false, 700);
        questions.Should().BeEmpty();
        module.Code.Should().EndWith(Edit);

        runner.IsRunning.Returns(false);
        (await Wait(() => questions.Count > 0)).Should().BeTrue();
        module.Code.Should().EndWith(Edit).And.NotContain(Theirs);
        BackupOf("Module1.bas").Should().EndWith(Edit);
        answered.SetResult();
    }
}
