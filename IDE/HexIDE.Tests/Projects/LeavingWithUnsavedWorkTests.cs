using Avalonia.Headless.XUnit;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Exit, Remove Project, and opening another project ask about what's unsaved, save it, and close. Saving can take as long as a language server takes to start again,
/// with no dialog up, so more can be typed meanwhile; and a save can leave something unsaved. Whatever is unsaved by then is asked about before anything closes.
/// </summary>
public sealed class LeavingWithUnsavedWorkTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-leaving-").FullName;
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IUserSidecarService sidecar = Substitute.For<IUserSidecarService>();
    private readonly IDocumentDockService documents = Substitute.For<IDocumentDockService>();
    private readonly IProjectRunnerService runner = Substitute.For<IProjectRunnerService>();
    private readonly EventBus events = new();
    private readonly ProjectManager manager;
    private readonly ProjectService service;

    // Each question by the names in its list, and how it's answered: "yes", "no", "cancel", or the names to save.
    private readonly List<string> asked = [];
    private readonly Queue<string> answers = new();
    private Action whileSaving = () => { };

    public LeavingWithUnsavedWorkTests()
    {
        manager = new ProjectManager(Substitute.For<IEditorService>(), events);
        documents.OpenDocuments.Returns([]);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        // The last thing that a save of a project waits for, as it does for the language servers just before.
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(async _ =>
        {
            await Task.Yield();
            var now = whileSaving;
            whileSaving = () => { };
            now();
        });
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            var question = call.Arg<SaveChangesViewModel>();
            asked.Add(string.Join(",", question.ChangedFiles.Select(file => file.Name)));
            answers.Should().NotBeEmpty("it asked once more than it should, about " + asked[^1]);
            var answer = answers.Dequeue();
            if (answer == "cancel") return false;
            if (answer == "no")
            {
                question.No();
                return true;
            }
            if (answer != "yes")
                foreach (var file in question.SelectedFiles.Where(file => !answer.Split(',').Contains(file.Name)).ToList())
                    question.SelectedFiles.Remove(file);
            question.Yes();
            return true;
        });
        service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(), localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), documents: documents, runner: () => runner);
    }

    public void Dispose() => DirectoryCleanup.DeleteWhenReleased(directory);

    private string FileOf(string name) => Path.Join(directory, name);
    private string Text(string name) => File.ReadAllText(FileOf(name));

    private async Task<ProjectDefinition> Open(string form = "")
    {
        foreach (var name in new[] { "One", "Two" })
            File.WriteAllText(FileOf(name + ".bas"), $"Attribute VB_Name = \"{name}\"\r\n'{name}\r\n");
        if (form.Length > 0) File.WriteAllText(FileOf("Form1.frm"), form);
        File.WriteAllText(FileOf("P.vbp"), "Type=Exe\r\n" + (form.Length > 0 ? "Form=Form1.frm\r\n" : "")
            + "Module=One; One.bas\r\nModule=Two; Two.bas\r\nName=\"P\"\r\n");
        await service.OpenProject(FileOf("P.vbp"));
        return manager.LoadedProjects.Single();
    }

    private static void Type(ProjectDefinition project, string module, string text)
    {
        var typedInto = project.Modules.Single(one => one.Name == module);
        typedInto.UpdateCode(typedInto.Code + "'" + text + "\r\n");
    }

    private Task Leave(ProjectDefinition project, bool all) => all ? service.UnloadAllProjects(closingIde: true) : service.UnloadProject(project);

    [AvaloniaTheory]
    [InlineData(true, "yes")]
    [InlineData(true, "no")]
    [InlineData(true, "cancel")]
    [InlineData(false, "yes")]
    [InlineData(false, "no")]
    [InlineData(false, "cancel")]
    public async Task What_is_typed_while_it_saves_is_asked_about(bool all, string then)
    {
        var project = await Open();
        project.Name = "Renamed";
        Type(project, "One", "before");
        whileSaving = () => Type(project, "One", "meanwhile");
        answers.Enqueue("yes");
        answers.Enqueue(then);

        var leave = () => Leave(project, all);

        if (then == "cancel") await leave.Should().ThrowAsync<OperationCanceledException>();
        else await leave();
        asked.Should().Equal("Renamed,One", "One");
        manager.LoadedProjects.Should().HaveCount(then == "cancel" ? 1 : 0);
        Text("One.bas").Should().Contain("'before").And.Subject.Contains("'meanwhile").Should().Be(then == "yes");
        if (then == "cancel") project.Modules[0].Code.Should().Contain("'meanwhile");
    }

    [AvaloniaFact]
    public async Task What_was_given_up_is_asked_about_again_only_once_it_has_been_typed_into()
    {
        var project = await Open();
        project.Name = "Renamed";
        Type(project, "One", "given up");
        Type(project, "Two", "saved");
        answers.Enqueue("Renamed,Two");

        await Leave(project, all: true);

        asked.Should().Equal("Renamed,One,Two");
        Text("One.bas").Should().NotContain("'given up");

        project = await Open();
        asked.Clear();
        project.Name = "Renamed";
        Type(project, "One", "given up");
        whileSaving = () => Type(project, "One", "meanwhile");
        answers.Enqueue("Renamed");
        answers.Enqueue("yes");

        await Leave(project, all: true);

        asked.Should().Equal("Renamed,One", "One");
        Text("One.bas").Should().Contain("'given up").And.Contain("'meanwhile");
    }

    // A README's text is in its tab and nowhere else.
    [AvaloniaFact]
    public async Task What_is_typed_into_a_readme_is_asked_about_too()
    {
        var project = await Open();
        project.Name = "Renamed";
        File.WriteAllText(FileOf("README.md"), "read me\r\n");
        using var readme = new RelatedDocumentEditorViewModel(Substitute.For<HexIDE.Lsp.ILspClient>(), windows,
                Substitute.For<ILocalizationService>(), Substitute.For<ISettingsService>(), editors: null)
            .Initialize(new RelatedDocumentDefinition(project, "README.md", FileOf("README.md")))
            .WritingAnywhere();
        documents.OpenDocuments.Returns([readme]);
        whileSaving = () => readme.Document.Insert(readme.Document.TextLength, "meanwhile\r\n");
        answers.Enqueue("yes");
        answers.Enqueue("yes");

        await Leave(project, all: true);

        asked.Should().Equal("Renamed", "README.md");
        Text("README.md").Should().Contain("meanwhile");
    }

    // The project's own file, open as text.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_is_typed_into_the_project_files_text_is_asked_about_too(bool all)
    {
        var project = await Open();
        project.Name = "Renamed";
        ProjectFileDocumentViewModel? text = null;
        whileSaving = () =>
        {
            text = new ProjectFileDocumentViewModel(new ProjectFileSource(project), events, service);
            documents.OpenDocuments.Returns([text]);
            text.Document.Insert(text.Document.TextLength, "Description=\"typed\"\r\n");
            text.IsModified.Should().BeTrue();
        };
        answers.Enqueue("yes");
        answers.Enqueue("cancel");

        await FluentActions.Awaiting(() => Leave(project, all)).Should().ThrowAsync<OperationCanceledException>();

        asked.Should().Equal("Renamed", text!.Title);
        manager.LoadedProjects.Should().ContainSingle();
        text.Document.Text.Should().Contain("typed");
        text.Dispose();
    }

    // Its picture's file has gone, and then the picture is taken off. The save has nothing to delete, and what it wrote is all there is.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_form_whose_picture_went_with_its_file_is_asked_about_once(bool all)
    {
        var project = await Open("VERSION 5.00\r\nBegin VB.Form Form1 \r\n   ClientHeight    =   3000\r\n   ClientWidth     =   4000\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n");
        var form = project.Forms.Single();
        form.Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 4, 0, 0, 0, 9, 9, 9, 9 });
        (await service.SaveForm(form, saveAs: false)).Should().BeTrue();
        File.Delete(FileOf("Form1.frx"));
        form.Components[0].SetProperty(VBProperties.IconProperty, null);
        project.Name = "Renamed";
        answers.Enqueue("yes");

        await Leave(project, all);

        asked.Should().Equal("Renamed,Form1");
        Text("Form1.frm").Should().NotContain("Form1.frx");
        manager.LoadedProjects.Should().BeEmpty();
    }

    public static bool DiskHeedsCase => SharedFileSaveTests.DiskHeedsCase;

    // Two files, told apart by their capitals alone. What one was saved as says nothing about the other.
    [AvaloniaTheory(Skip = "Needs a disk that tells case apart", SkipUnless = nameof(DiskHeedsCase))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Two_files_that_differ_in_capitals_alone_are_asked_about_once(bool all)
    {
        File.WriteAllText(FileOf("One.bas"), "Attribute VB_Name = \"One\"\r\n'one\r\n");
        File.WriteAllText(FileOf("ONE.BAS"), "Attribute VB_Name = \"Other\"\r\n'other\r\n");
        File.WriteAllText(FileOf("P.vbp"), "Type=Exe\r\nModule=One; One.bas\r\nModule=Other; ONE.BAS\r\nName=\"P\"\r\n");
        await service.OpenProject(FileOf("P.vbp"));
        var project = manager.LoadedProjects.Single();
        // What HexIDE knows of the files on disk still goes by the name without its capitals, so the save can ask about a change that nobody made.
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
        {
            call.Arg<FileConflictViewModel>().KeepAll();
            return true;
        });
        project.Name = "Renamed";
        Type(project, "One", "typed");
        answers.Enqueue("yes");

        await Leave(project, all);

        asked.Should().Equal("Renamed,One");
        Text("One.bas").Should().Contain("'typed");
        Text("ONE.BAS").Should().Contain("'other").And.NotContain("'typed");
    }

    // One that loaded with errors is saved only to a new file, and from then on the project file has to name that.
    [AvaloniaTheory]
    [InlineData("yes")]
    [InlineData("no")]
    public async Task A_form_that_gets_a_new_file_has_the_project_asked_about(string then)
    {
        var project = await Open("VERSION 5.00\r\nBegin VB.Form Form1\r\nBegin VB.CommandButton Command2\r\nWidth = -150\r\nEnd\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n");
        var form = project.Forms.Single();
        form.LoadedWithErrors.Should().BeTrue();
        service.HasUnsavedChanges(project).Should().BeFalse();
        form.UpdateCode("'edited\r\n");
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(FileOf("Form1b.frm"));
        answers.Enqueue("yes");
        answers.Enqueue(then);

        await Leave(project, all: true);

        asked.Should().Equal("Form1", "P");
        Text("Form1b.frm").Should().Contain("'edited");
        Text("P.vbp").Should().Contain(then == "yes" ? "Form=Form1b.frm" : "Form=Form1.frm");
    }

    // Somebody who said that the project isn't to be saved didn't know of the file that a save would make. Without the project that file is in none.
    [AvaloniaTheory]
    [InlineData("yes")]
    [InlineData("no")]
    public async Task A_project_that_was_given_up_is_asked_about_again_for_a_new_file(string then)
    {
        var project = await Open();
        project.Name = "Renamed";
        var added = new ModuleDefinition(project, "New", ModuleKind.StandardModule);
        added.UpdateCode("'new\r\n");
        project.AddModule(added);
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(FileOf("New.bas"));
        answers.Enqueue("New");
        answers.Enqueue(then);

        await Leave(project, all: true);

        asked.Should().Equal("Renamed,New", "Renamed");
        Text("New.bas").Should().Contain("'new");
        Text("P.vbp").Contains("New.bas").Should().Be(then == "yes");
    }

    // The program is asked about once, before the files, however often those are.
    [AvaloniaTheory]
    [InlineData("open another")]
    [InlineData("remove")]
    [InlineData("exit")]
    public async Task A_running_program_is_asked_about_once(string how)
    {
        var project = await Open();
        project.Name = "Renamed";
        Type(project, "One", "before");
        runner.Runs(project).Returns(true);
        windows.TaskModalMessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>()).ReturnsForAnyArgs(MessageBoxResult.Ok);
        whileSaving = () => Type(project, "One", "meanwhile");
        answers.Enqueue("yes");
        answers.Enqueue("yes");

        await (how switch
        {
            "open another" => service.UnloadAllProjects(),
            "remove" => service.UnloadProject(project),
            _ => service.UnloadAllProjects(closingIde: true),
        });

        asked.Should().Equal("Renamed,One", "One");
        windows.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IWindowManager.TaskModalMessageBox)).Should().Be(how == "exit" ? 0 : 1);
        manager.LoadedProjects.Should().BeEmpty();
    }

    // Exit can come once more while the first one's question is up, from the taskbar or as Windows signs out. Whichever is answered first closes the projects, and the
    // other has nothing left to ask about.
    [AvaloniaTheory]
    [InlineData("yes", "no")]
    [InlineData("no", "yes")]
    [InlineData("yes", "yes")]
    [InlineData("no", "no")]
    public async Task Two_exits_at_once_ask_about_nothing_that_has_gone(string first, string second)
    {
        var project = await Open();
        project.Name = "Renamed";
        Type(project, "One", "before");
        var questions = new List<(SaveChangesViewModel Asked, TaskCompletionSource<bool> Answered)>();
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            questions.Add((call.Arg<SaveChangesViewModel>(), new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously)));
            return questions[^1].Answered.Task;
        });
        var one = service.UnloadAllProjects(closingIde: true);
        var two = service.UnloadAllProjects(closingIde: true);
        questions.Should().HaveCount(2);

        Answer(1, second);
        await two;
        Answer(0, first);
        await one;

        questions.Should().HaveCount(2);
        manager.LoadedProjects.Should().BeEmpty();
        Text("One.bas").Contains("'before").Should().Be(first == "yes" || second == "yes");

        void Answer(int question, string with)
        {
            if (with == "yes") questions[question].Asked.Yes();
            else questions[question].Asked.No();
            questions[question].Answered.SetResult(true);
        }
    }

    // Remove Project saves, and Exit closes everything meanwhile. The project that was being removed has gone then, with what was given up in it.
    [AvaloniaFact]
    public async Task A_project_that_an_exit_closed_meanwhile_isnt_asked_about()
    {
        var project = await Open();
        project.Name = "Renamed";
        Type(project, "One", "before");
        var saving = new TaskCompletionSource();
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(saving.Task);
        answers.Enqueue("yes");
        var remove = service.UnloadProject(project);
        Type(project, "Two", "given up");
        answers.Enqueue("no");
        await service.UnloadAllProjects(closingIde: true);
        manager.LoadedProjects.Should().BeEmpty();

        saving.SetResult();
        await remove;

        asked.Should().Equal("Renamed,One", "Two");
        Text("Two.bas").Should().NotContain("'given up");
    }

    // Windows' sign-out waits for as long as there's a project with something unsaved, and that has to last until nothing is asked any more.
    [AvaloniaFact]
    public async Task While_it_saves_a_sign_out_still_hears_of_what_is_unsaved()
    {
        var project = await Open();
        project.Name = "Renamed";
        string? heard = null;
        whileSaving = () =>
        {
            Type(project, "One", "meanwhile");
            heard = service.FirstUnsavedProjectName();
        };
        answers.Enqueue("yes");
        answers.Enqueue("yes");

        await Leave(project, all: true);

        heard.Should().Be("Renamed");
        service.FirstUnsavedProjectName().Should().BeNull();
        Text("One.bas").Should().Contain("'meanwhile");
    }

    // It says why, stays open, and asks no more by itself.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_save_that_fails_ends_it_and_the_next_exit_asks_once(bool all)
    {
        var project = await Open();
        Type(project, "One", "before");
        AtomicFileWriter.OpenStream.Value = _ => throw new IOException("The disk is full.");
        try
        {
            for (var exit = 0; exit < 2; exit++)
            {
                answers.Enqueue("yes");
                await FluentActions.Awaiting(() => Leave(project, all)).Should().ThrowAsync<Exception>();
            }
        }
        finally { AtomicFileWriter.OpenStream.Value = null; }

        asked.Should().Equal("One", "One");
        manager.LoadedProjects.Should().ContainSingle();
        project.Modules[0].Code.Should().Contain("'before");
        Text("One.bas").Should().NotContain("'before");
    }

    // A save can leave out a file that has come to lead out of the project's folder while something else was asked, as with a switch of git branch.
    [AvaloniaFact(Skip = SymbolicLinks.SkipReason, SkipType = typeof(SymbolicLinks), SkipUnless = nameof(SymbolicLinks.RunTests))]
    public async Task One_that_the_save_left_out_is_asked_about_again()
    {
        var project = await Open();
        var outside = Directory.CreateTempSubdirectory("hexide-leaving-outside-").FullName;
        try
        {
            void LinkOut(string name)
            {
                File.Copy(FileOf(name), Path.Join(outside, name));
                File.Delete(FileOf(name));
                File.CreateSymbolicLink(FileOf(name), Path.Join(outside, name));
            }
            LinkOut("One.bas");
            Type(project, "One", "mine");
            Type(project, "Two", "mine too");
            // The question about the file outside is up when another program writes that one, so its change is asked about after. By then nothing asks about Two.bas.
            windows.MessageBox(Arg.Any<string>()).ReturnsForAnyArgs(_ =>
            {
                File.AppendAllText(Path.Join(outside, "One.bas"), "'theirs\r\n");
                return MessageBoxResult.Yes;
            });
            windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
            {
                LinkOut("Two.bas");
                call.Arg<FileConflictViewModel>().KeepAll();
                return true;
            });
            answers.Enqueue("yes");
            answers.Enqueue("cancel");

            await FluentActions.Awaiting(() => Leave(project, all: true)).Should().ThrowAsync<OperationCanceledException>();

            asked.Should().Equal("One,Two", "Two");
            File.ReadAllText(Path.Join(outside, "One.bas")).Should().Contain("'mine").And.NotContain("'theirs");
            manager.LoadedProjects.Should().ContainSingle();
            project.Modules[1].Code.Should().Contain("'mine too");
            File.ReadAllText(Path.Join(outside, "Two.bas")).Should().NotContain("'mine too");
        }
        finally { DirectoryCleanup.DeleteWhenReleased(outside); }
    }
}
