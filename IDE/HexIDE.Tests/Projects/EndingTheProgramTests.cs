using System.IO;
using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using HexIDE.Addins;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Localization;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A command that takes away the running program's project asks first, with the question typing asks, and ends nothing before the
/// question about saving is answered too (#8483).
/// </summary>
public sealed class EndingTheProgramTests : IDisposable
{
    private readonly string directory = Path.Join(Path.GetTempPath(), "hexide-ending-" + Guid.NewGuid().ToString("N"));
    private readonly EventBus events = new();
    private readonly ProjectManager manager;
    private readonly ProjectService service;
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IProjectRunnerService runner = Substitute.For<IProjectRunnerService>();
    private readonly List<BaseEditorWindowViewModel> tabs = [];
    private readonly List<string> log = [];
    private ProjectDefinition? running;
    private MessageBoxResult toEnding = MessageBoxResult.Ok;
    private bool? toSaving = false;

    private string FirstPath => Path.Join(directory, "First.vbp");
    private string ThirdPath => Path.Join(directory, "Third.vbp");
    private ProjectDefinition First => manager.LoadedProjects.Single(project => project.Name == "First");
    private ProjectDefinition Second => manager.LoadedProjects.Single(project => project.Name == "Second");

    public EndingTheProgramTests()
    {
        Directory.CreateDirectory(directory);
        Write("First.vbp", "Type=Exe\r\nForm=Form1.frm\r\nModule=Code; Code.bas\r\nModule=Helper; Helper.bas\r\nModule=Gone; Gone.bas\r\nStartup=\"Form1\"\r\nName=\"First\"\r\n");
        Write("Second.vbp", "Type=Exe\r\nModule=Library; Library.bas\r\nName=\"Second\"\r\n");
        Write("Third.vbp", "Type=Exe\r\nModule=Extra; Extra.bas\r\nName=\"Third\"\r\n");
        Write("Both.vbg", "VBGROUP 5.0\r\nStartupProject=First.vbp\r\nProject=Second.vbp\r\n");
        Write("Form1.frm", "VERSION 5.00\r\nBegin VB.Form Form1\r\n   Caption = \"Form1\"\r\n   ClientHeight = 3000\r\n   ClientWidth = 4500\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n");
        foreach (var module in new[] { "Code", "Helper", "Gone", "Library", "Extra" })
            Write(module + ".bas", $"Attribute VB_Name = \"{module}\"\r\nSub Main()\r\nEnd Sub\r\n");

        manager = new ProjectManager(Substitute.For<IEditorService>(), events);
        manager.ProjectUnloaded += project =>
        {
            log.Add(project.Name + " goes");
            if (ReferenceEquals(project, running)) runner.EndProject();   // as ProjectRunnerService does
        };
        runner.Runs(Arg.Any<ProjectDefinition>()).Returns(call => running is not null && ReferenceEquals(call.Arg<ProjectDefinition>(), running));
        runner.When(program => program.EndProject()).Do(_ => { log.Add("ended"); running = null; });

        windows.TaskModalMessageBox("reset?", Arg.Any<string?>(), MessageBoxButtons.OkCancel, MessageBoxIcon.Warning, Arg.Any<Avalonia.Controls.Window?>())
            .Returns(_ => { log.Add("reset?"); return Task.FromResult(toEnding); });
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call => Task.FromResult(Answer(call.Arg<IDialog>())));
        windows.OpenFilePickerAsync(Arg.Any<FilePickerOpenOptions>()).Returns(new[] { ThirdPath });
        windows.MessageBox(default!).ReturnsForAnyArgs(MessageBoxResult.Ok);

        var documents = Substitute.For<IDocumentDockService>();
        documents.OpenDocuments.Returns(tabs);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        strings.GetString("Str.ProjectRunner.EditWhileRunningConfirm").Returns("reset?");
        var templates = new AddinProjectTemplateService();
        Vb6ProjectType.RegisterTemplates(templates);
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var profile = Substitute.For<IProfileService>();
        profile.AvailableProjectTypes.Returns(Vb6ProjectType.Templates);
        service = new ProjectService(() => new NewProjectViewModel(windows, Substitute.For<IRecentProjectsService>(),
                Substitute.For<ISettingsService>(), profile, strings), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(), strings,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), documents: documents, templates: templates, runner: () => runner);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private void Write(string name, string text) => File.WriteAllText(Path.Join(directory, name), text);

    private bool Answer(IDialog dialog)
    {
        switch (dialog)
        {
            case SaveChangesViewModel changes:
                log.Add("save?");
                if (toSaving == true) changes.Yes();
                else if (toSaving == false) changes.No();
                return toSaving is not null;
            case FileConflictViewModel conflict:
                log.Add("reload?");
                conflict.ReloadAll();
                return true;
            default:
                return true;
        }
    }

    // Both projects are open and the first one runs. A module in each has an unsaved edit, and a module was taken out of the first.
    private async Task Start(bool edited = true)
    {
        await service.OpenProject(Path.Join(directory, "Both.vbg"));
        manager.LoadedProjects.Should().HaveCount(2, "the premise");
        running = First;
        First.DeleteModule(First.Modules.Single(module => module.Name == "Gone"));
        if (edited)
        {
            First.Modules.Single(module => module.Name == "Code").UpdateCode("Sub Main()\r\n    Beep\r\nEnd Sub\r\n");
            Second.Modules.Single().UpdateCode("Sub Main()\r\n    Beep\r\nEnd Sub\r\n");
        }
        log.Clear();
    }

    private Func<Task> Command(string command) => command switch
    {
        "New Project" => () => service.CreateNewProject(replaceExisting: true),
        "Open Project" => () => service.OpenProject(),
        "a recent project" => async () => { await service.UnloadAllProjects(); await service.OpenProject(ThirdPath); },
        "Remove Project" => () => service.UnloadProject(First),
        "Remove Code.bas" => () => service.RemoveDocument(DocumentIdentity.For(First.Modules.Single(module => module.Name == "Code"))),
        "Reload, as a save asks" => async () =>
        {
            File.AppendAllText(FirstPath, "Title=\"Elsewhere\"\r\n");
            await service.SaveProject(First, saveAs: false);
        },
        "its project file's text" => async () =>
        {
            var tab = new ProjectFileDocumentViewModel(new ProjectFileSource(First), events, service);
            tabs.Add(tab);
            tab.Document.Insert(tab.Document.TextLength, "Title=\"Typed\"\r\n");
            await service.SaveProjectFileText(tab);
        },
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    public static TheoryData<string> Commands =>
        ["New Project", "Open Project", "a recent project", "Remove Project", "Remove Code.bas", "Reload, as a save asks", "its project file's text"];

    private string Asked => string.Join(", ", log.Where(entry => entry is "reset?" or "save?" or "ended"));

    [AvaloniaTheory]
    [MemberData(nameof(Commands))]
    public async Task Cancel_leaves_everything_as_it_was(string command)
    {
        await Start();
        toEnding = MessageBoxResult.Cancel;
        var (first, second, members) = (First, Second, DocumentLookup.DocumentsOf(First).ToList());

        await Command(command).Should().ThrowAsync<OperationCanceledException>();

        Asked.Should().Be("reset?");
        manager.LoadedProjects.Should().Equal(first, second);
        DocumentLookup.DocumentsOf(first).Should().Equal(members);
        running.Should().BeSameAs(first);
        File.ReadAllText(FirstPath).Should().NotContain("Typed");
        // Such as whether to replace the project's unsaved settings with the file's.
        await windows.DidNotReceiveWithAnyArgs().MessageBox(default!);
    }

    [AvaloniaTheory]
    [MemberData(nameof(Commands))]
    public async Task Cancel_at_the_question_about_saving_ends_nothing_either(string command)
    {
        await Start();
        toSaving = null;
        var (first, second, members) = (First, Second, DocumentLookup.DocumentsOf(First).ToList());

        await Command(command).Should().ThrowAsync<OperationCanceledException>();

        Asked.Should().Be("reset?, save?");
        manager.LoadedProjects.Should().Equal(first, second);
        DocumentLookup.DocumentsOf(first).Should().Equal(members);
        running.Should().BeSameAs(first);

        // The answer was for that one command.
        log.Clear();
        await Command("Remove Project").Should().ThrowAsync<OperationCanceledException>();
        Asked.Should().StartWith("reset?");
    }

    [AvaloniaTheory]
    [MemberData(nameof(Commands))]
    public async Task OK_ends_the_program_once_both_questions_are_answered(string command)
    {
        await Start();

        var run = Command(command);
        if (command.StartsWith("Reload")) await run.Should().ThrowAsync<OperationCanceledException>("a reload saves nothing");
        else await run();

        Asked.Should().Be("reset?, save?, ended");
        running.Should().BeNull();
        manager.LoadedProjects.Select(project => project.Name).Should().BeEquivalentTo(command switch
        {
            "New Project" => ["Project1"],
            "Open Project" or "a recent project" => ["Third"],
            "Remove Project" => ["Second"],
            _ => new[] { "First", "Second" },
        });
        if (command == "Remove Code.bas")
            First.Modules.Select(module => module.Name).Should().Equal("Helper");
    }

    [AvaloniaTheory]
    [InlineData("Form1")]
    [InlineData("Helper")]
    public async Task Removing_any_form_or_module_of_the_running_project_asks(string name)
    {
        await Start(edited: false);
        var document = DocumentLookup.DocumentsOf(First).Single(member => member.IsNamed(name));

        await service.RemoveDocument(document);

        Asked.Should().Be("reset?, ended");
        DocumentLookup.DocumentsOf(First).Should().NotContain(document);
        log.Clear();
        await service.RemoveDocument(DocumentLookup.DocumentsOf(First).First());
        Asked.Should().BeEmpty("nothing runs any more");
    }

    [AvaloniaTheory]
    [MemberData(nameof(Commands))]
    public async Task With_nothing_running_only_saving_is_asked_about(string command)
    {
        await Start();
        running = null;
        toSaving = null;

        await Command(command).Should().ThrowAsync<OperationCanceledException>();

        Asked.Should().Be("save?");
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Another_project_of_the_group_leaves_the_program_alone(bool wholeProject)
    {
        await Start();
        var second = Second;

        await (wholeProject ? service.UnloadProject(second) : service.RemoveDocument(DocumentIdentity.For(second.Modules.Single())));

        Asked.Should().Be("save?");
        running.Should().BeSameAs(First);
    }

    // Closing them all counts, whichever of them runs.
    [AvaloniaFact]
    public async Task Opening_another_project_asks_when_the_group_s_other_project_runs()
    {
        await Start();
        running = Second;
        toEnding = MessageBoxResult.Cancel;

        await Command("Open Project").Should().ThrowAsync<OperationCanceledException>();

        Asked.Should().Be("reset?");
        manager.LoadedProjects.Should().HaveCount(2);
    }

    // The text of the project file is saved on the way, which opens the project again: one answer is enough for both.
    [AvaloniaFact]
    public async Task Text_typed_into_the_project_file_makes_no_second_question()
    {
        await Start();
        toSaving = true;
        var tab = new ProjectFileDocumentViewModel(new ProjectFileSource(First), events, service);
        tabs.Add(tab);
        tab.Document.Insert(tab.Document.TextLength, "Title=\"Typed\"\r\n");

        await service.UnloadProject(First);

        log.Count(entry => entry == "reset?").Should().Be(1);
        log.Count(entry => entry == "ended").Should().Be(1);
        File.ReadAllText(FirstPath).Should().Contain("Typed");
        manager.LoadedProjects.Select(project => project.Name).Should().Equal("Second");
    }

    // As VB6 does, which ends the program at once and asks about saving alone.
    [AvaloniaFact]
    public async Task Closing_HexIDE_doesn_t_ask()
    {
        await Start();

        await service.UnloadAllProjects(closingIde: true);

        Asked.Should().Be("save?, ended");
        manager.LoadedProjects.Should().BeEmpty();
    }

    // Saving that text opens the project again, and an add-in's debugger still runs then: HexIDE leaves it alone until it has closed.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Nor_when_text_typed_into_the_project_file_is_saved_on_the_way(bool changedElsewhere)
    {
        await Start();
        toSaving = true;
        var tab = new ProjectFileDocumentViewModel(new ProjectFileSource(First), events, service);
        tabs.Add(tab);
        tab.Document.Insert(tab.Document.TextLength, "Title=" + '"' + "Typed" + '"' + Environment.NewLine);
        if (changedElsewhere) File.AppendAllText(FirstPath, "Title=Elsewhere" + Environment.NewLine);

        await service.UnloadAllProjects(closingIde: true);

        log.Should().NotContain("reset?").And.Contain("ended");
        manager.LoadedProjects.Should().BeEmpty();

        // And the next command asks again.
        await Start();
        await Command("Remove Project")();
        Asked.Should().StartWith("reset?");
    }
}
