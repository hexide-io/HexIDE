using System.Text;
using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Infrastructure;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Another program writes one of a project's files while HexIDE saves the ones before it (#8945). The save looked at all of them
/// first and then wrote them one after the other, so that version was gone without a question. Now each file is looked at again just
/// before it's replaced, and the save stops there and asks.
/// </summary>
public sealed class ChangedWhileSavingTests : IDisposable
{
    private const string Theirs = "' von woanders: Müller\r\n";
    private const string Ours = "' unsere Änderung\r\n";
    private static readonly Encoding Ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    private readonly string directory = Directory.CreateTempSubdirectory("hexide-changed-while-").FullName;
    private readonly ProjectManager manager;
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IRecentProjectsService recent = Substitute.For<IRecentProjectsService>();
    private readonly IUserSidecarService sidecar = Substitute.For<IUserSidecarService>();
    private readonly ILspClient server = Substitute.For<ILspClient>();
    private readonly EventBus events = new();
    private readonly List<(string[] Files, string? AlreadySaved)> questions = [];
    private readonly List<string> boxes = [];
    private readonly List<string> announced = [];
    private readonly List<string> status = [];
    private readonly ProjectService service;
    private Action<FileConflictViewModel> answer = _ => throw new InvalidOperationException("nothing changed, so nothing is asked");
    private Func<string, MessageBoxResult> boxAnswer = _ => MessageBoxResult.Yes;
    private bool happened;

    public ChangedWhileSavingTests()
    {
        manager = new ProjectManager(Substitute.For<IEditorService>(), events);
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        localization.GetString("Str.Dialog.FileConflict.AlreadySaved").Returns("Already saved: {0}");
        localization.GetString("Str.Dialog.Save.ChangedMeanwhile").Returns("{0} changed while it was being saved");
        localization.GetString("Str.Dialog.Save.WriteFailed").Returns("Not saved: {0}");
        localization.GetString("Str.Dialog.Save.ProjectsOnOneFile").Returns("{0} and {1} as {2}");
        localization.GetString("Str.StatusBar.ProjectFileLeft").Returns("Left {0}");
        events.Subscribe<DocumentSavedEvent>(e => announced.Add(e.Module?.Name ?? e.Form!.Name));
        events.Subscribe<ProjectFileSavedEvent>(_ => announced.Add("the project"));
        events.Subscribe<StatusMessageEvent>(e => status.Add(e.Message));
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
        {
            var question = call.Arg<FileConflictViewModel>();
            questions.Add(([.. question.Files.Select(file => file.Name)], question.AlreadySaved));
            var chosen = false;
            question.CloseRequested += result => chosen = result;
            answer(question);
            return chosen;
        });
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            boxes.Add(call.ArgAt<string>(0));
            return boxAnswer(call.ArgAt<string>(0));
        });
        service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, manager,
            recent, Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(), localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), lspClient: () => server,
            runner: () => Substitute.For<IProjectRunnerService>())
        {
            HostAnsi = new Vb6TextEncoding(1252),
        };
    }

    public void Dispose()
    {
        AtomicFileWriter.OpenStream.Value = null;
        DirectoryCleanup.DeleteWhenReleased(directory);
    }

    private string FileOf(string name) => Path.Join(directory, name);
    private string Text(string name) => File.ReadAllText(FileOf(name), Ansi);
    private byte[] Bytes(string name) => File.ReadAllBytes(FileOf(name));

    /// <summary>Two modules, a form with a picture, and an unsaved edit in each of the members named.</summary>
    private async Task<ProjectDefinition> Open(params string[] edited)
    {
        File.WriteAllText(FileOf("Form1.frm"), "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Übersicht\"\r\n"
            + "   Icon            =   \"Form1.frx\":0000\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n' Größe\r\n", Ansi);
        File.WriteAllBytes(FileOf("Form1.frx"), [4, 0, 0, 0, 1, 2, 3, 4]);
        foreach (var name in new[] { "Module1", "Module2" })
            File.WriteAllText(FileOf(name + ".bas"), $"Attribute VB_Name = \"{name}\"\r\nPublic Sub Größe{name}()\r\nEnd Sub\r\n", Ansi);
        File.WriteAllText(FileOf("P.vbp"),
            "Type=Exe\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nModule=Module2; Module2.bas\r\nName=\"P\"\r\n");
        await service.OpenProject(FileOf("P.vbp"));
        var project = manager.LoadedProjects.Single();
        foreach (var name in edited)
            if (project.Forms.SingleOrDefault(form => form.Name == name) is { } form) form.UpdateCode(form.Code + Ours);
            else Module(project, name).UpdateCode(Module(project, name).Code + Ours);
        recent.ClearReceivedCalls();
        sidecar.ClearReceivedCalls();
        return project;
    }

    private static ModuleDefinition Module(ProjectDefinition project, string name) => project.Modules.Single(module => module.Name == name);

    // When HexIDE has begun to write this file, and hasn't replaced it yet.
    private void WhileWriting(string file, Action change) => AtomicFileWriter.OpenStream.Value = temporary =>
    {
        if (!happened && Path.GetFileName(temporary).StartsWith(file + ".", StringComparison.Ordinal))
        {
            happened = true;
            change();
        }
        return null!;   // the writer opens its own
    };

    private void ChangeOutside(string file) => File.AppendAllText(FileOf(file), Theirs, Ansi);

    private Task SaveProject() => service.SaveAllProjects(saveAs: false);

    // ── A member ────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData("keep")]
    [InlineData("reload")]
    [InlineData("cancel")]
    public async Task A_module_changed_while_the_form_is_written_is_asked_about(string with)
    {
        var project = await Open("Form1", "Module1", "Module2");
        WhileWriting("Form1.frm", () => ChangeOutside("Module2.bas"));
        answer = question => (with switch { "keep" => (Action)question.KeepAll, "reload" => question.ReloadAll, _ => question.Cancel })();

        if (with == "keep")
            await SaveProject();
        else
            await ((Func<Task>)SaveProject).Should().ThrowAsync<OperationCanceledException>();

        happened.Should().BeTrue();
        questions.Should().ContainSingle();
        questions[0].Files.Should().Equal("Module2.bas");
        questions[0].AlreadySaved.Should().Be("Already saved: Form1.frm, Module1.bas");
        Text("Form1.frm").Should().Contain(Ours);
        Text("Module1.bas").Should().Contain(Ours);
        if (with == "keep")
        {
            Text("Module2.bas").Should().Contain(Ours).And.NotContain(Theirs);
            announced.Should().Equal("Form1", "Module1", "Module2", "the project");
            return;
        }
        Text("Module2.bas").Should().Contain(Theirs).And.NotContain(Ours);
        announced.Should().Equal("Form1", "Module1");
        status.Should().Contain("Already saved: Form1.frm, Module1.bas");
        Module(project, "Module2").Code.Should().Contain(with == "reload" ? Theirs : Ours);
    }

    [AvaloniaFact]
    public async Task One_with_nothing_unsaved_stays_as_it_is_on_disk()
    {
        await Open("Form1");
        WhileWriting("Form1.frm", () => ChangeOutside("Module2.bas"));

        await SaveProject();

        happened.Should().BeTrue();
        questions.Should().BeEmpty();
        Text("Module2.bas").Should().Contain(Theirs);
    }

    [AvaloniaFact]
    public async Task One_that_changes_to_what_is_being_saved_is_not_asked_about()
    {
        await Open("Form1", "Module2");
        WhileWriting("Form1.frm", () => File.AppendAllText(FileOf("Module2.bas"), Ours, Ansi));

        await SaveProject();

        happened.Should().BeTrue();
        questions.Should().BeEmpty();
        Text("Module2.bas").Should().EndWith("End Sub\r\n" + Ours);
        announced.Should().Contain("Module2");
    }

    [AvaloniaFact]
    public async Task One_that_is_deleted_meanwhile_is_written()
    {
        await Open("Form1", "Module2");
        WhileWriting("Form1.frm", () => File.Delete(FileOf("Module2.bas")));

        await SaveProject();

        happened.Should().BeTrue();
        Text("Module2.bas").Should().Contain(Ours);
    }

    [AvaloniaFact]
    public async Task One_that_changes_twice_is_asked_about_twice()
    {
        await Open("Module1", "Module2");
        var changes = 0;
        AtomicFileWriter.OpenStream.Value = temporary =>
        {
            if (Path.GetFileName(temporary).StartsWith("Module2.bas.", StringComparison.Ordinal))
            {
                changes++;
                ChangeOutside("Module2.bas");
            }
            return null!;
        };
        answer = question =>
        {
            if (questions.Count == 1) question.KeepAll();
            else question.Cancel();
        };

        await ((Func<Task>)SaveProject).Should().ThrowAsync<OperationCanceledException>();

        changes.Should().Be(2);
        questions.Select(question => question.Files.Single()).Should().Equal("Module2.bas", "Module2.bas");
        Text("Module2.bas").Should().EndWith(Theirs + Theirs);
    }

    // ── A form and its companion ────────────────────────────

    [AvaloniaTheory]
    [InlineData("Form1.frm", "Form1.frm", false)]
    [InlineData("Form1.frm", "Form1.frx", false)]
    [InlineData("Form1.frx", "Form1.frm", false)]
    [InlineData("Form1.frx", "Form1.frx", false)]
    [InlineData("Form1.frm", "Form1.frm", true)]
    [InlineData("Form1.frm", "Form1.frx", true)]
    public async Task A_form_and_its_companion_are_both_left_when_either_changes(string whileWriting, string changed, bool pictureRemoved)
    {
        var project = await Open("Form1");
        if (pictureRemoved)   // the save then deletes the companion
            project.Forms.Single().Components[0].SetProperty(VBProperties.IconProperty, null);
        var picture = Bytes("Form1.frx");
        var text = Text("Form1.frm");
        WhileWriting(whileWriting, () =>
        {
            if (changed == "Form1.frx") File.WriteAllBytes(FileOf(changed), [4, 0, 0, 0, 5, 6, 7, 8]);
            else ChangeOutside(changed);
        });
        answer = question => question.Cancel();

        await ((Func<Task>)SaveProject).Should().ThrowAsync<OperationCanceledException>();

        happened.Should().BeTrue();
        questions.Should().ContainSingle().Which.Files.Should().Equal("Form1.frm");
        questions[0].AlreadySaved.Should().BeNull("nothing is");
        Text("Form1.frm").Should().Be(changed == "Form1.frm" ? text + Theirs : text);
        Bytes("Form1.frx").Should().Equal(changed == "Form1.frx" ? [4, 0, 0, 0, 5, 6, 7, 8] : picture);
        Directory.GetFiles(directory, "*.tmp").Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("Widget.ctl")]
    [InlineData("Widget.ctx")]
    public async Task So_are_a_UserControl_and_its_companion(string changed)
    {
        File.WriteAllText(FileOf("Widget.ctl"), "VERSION 5.00\r\nBegin VB.UserControl Widget \r\n   ClientHeight    =   3600\r\n"
            + "   ClientWidth     =   4800\r\n   Begin VB.Image Image1\r\n      Picture = \"Widget.ctx\":0000\r\n   End\r\nEnd\r\n"
            + "Attribute VB_Name = \"Widget\"\r\n", Ansi);
        File.WriteAllBytes(FileOf("Widget.ctx"), [4, 0, 0, 0, 1, 2, 3, 4]);
        File.WriteAllText(FileOf("C.vbp"), "Type=Control\r\nUserControl=Widget.ctl\r\nName=\"C\"\r\n");
        await service.OpenProject(FileOf("C.vbp"));
        var widget = Module(manager.LoadedProjects.Single(), "Widget");
        widget.UpdateCode(widget.Code + Ours);
        var files = new[] { "Widget.ctl", "Widget.ctx" }.ToDictionary(file => file, Bytes);
        WhileWriting("Widget.ctx", () => File.AppendAllText(FileOf(changed), Theirs, Ansi));
        answer = question => question.Cancel();

        await ((Func<Task>)SaveProject).Should().ThrowAsync<OperationCanceledException>();

        happened.Should().BeTrue();
        questions.Should().ContainSingle().Which.Files.Should().Equal("Widget.ctl");
        foreach (var (file, before) in files)
            Bytes(file).Should().Equal(file == changed ? [.. before, .. Ansi.GetBytes(Theirs)] : before);
    }

    // Another program has it open and lets nobody read it. That it changed would be a guess, and the reason is worth more.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_that_cant_be_read_ends_the_save_with_the_reason(bool fromTheStart)
    {
        await Open("Form1", "Module2");
        FileStream? held = null;
        void Hold() => held = new FileStream(FileOf("Module2.bas"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        if (fromTheStart) Hold();
        WhileWriting("Form1.frm", () => { if (!fromTheStart) Hold(); });

        try { await ((Func<Task>)SaveProject).Should().ThrowAsync<IOException>(); }
        finally { held?.Dispose(); }

        happened.Should().BeTrue();
        questions.Should().BeEmpty();
        boxes.Should().ContainSingle().Which.Should().Contain(FileOf("Module2.bas")).And.NotContain("changed while");
        Text("Module2.bas").Should().NotContain(Ours);
        status.Should().Equal("Already saved: Form1.frm");

        await SaveProject();
        Text("Module2.bas").Should().Contain(Ours);
    }

    // Two open projects have the module, so the question about a shared file covers it.
    [AvaloniaFact]
    public async Task One_that_two_projects_share_is_asked_about_as_a_shared_file()
    {
        var first = await Open("Form1", "Module2");
        var second = new ProjectDefinition(VBProjectType.EXE, "Q") { AbsolutePath = FileOf("Q.vbp"), Format = first.Format };
        var copy = new ModuleDefinition(second, "Module2", ModuleKind.StandardModule) { AbsolutePath = FileOf("Module2.bas") };
        second.AddModule(copy);
        manager.AddProject(second);
        WhileWriting("Form1.frm", () => ChangeOutside("Module2.bas"));
        boxAnswer = text => text.StartsWith("Str.Dialog.SharedFile.DiskChanged", StringComparison.Ordinal) && happened
            ? MessageBoxResult.No : MessageBoxResult.Yes;

        await service.SaveProject(first, saveAs: false);

        happened.Should().BeTrue();
        boxes.Should().Contain("Str.Dialog.SharedFile.DiskChanged\n\nAlready saved: Form1.frm");
        Text("Module2.bas").Should().Contain(Theirs).And.NotContain(Ours);
    }

    // ── The project file ────────────────────────────────────

    // Reload closes the project and opens it again. The form written before that is no part of the new one, and isn't asked about as
    // another project's copy.
    [AvaloniaFact]
    public async Task Reload_of_the_project_file_leaves_the_old_project_alone()
    {
        var project = await Open("Form1");
        project.Name = "Umbenannt";
        WhileWriting("Form1.frm", () => File.WriteAllText(FileOf("P.vbp"), Text("P.vbp").Replace("\"P\"", "\"Theirs\"")));
        answer = question => question.ReloadAll();

        await ((Func<Task>)SaveProject).Should().ThrowAsync<OperationCanceledException>();

        manager.LoadedProjects.Single().Should().NotBeSameAs(project);
        manager.LoadedProjects.Single().Name.Should().Be("Theirs");
        manager.LoadedProjects.Single().Forms.Single().Code.Should().Contain(Ours, "that much was saved");
        boxes.Should().BeEmpty();
    }

    // Reload closes the project that wrote the module, and another one still holds the old text. Both are read from disk, so the other
    // one's copy is as it was read, and nothing in it is unsaved.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reload_of_the_project_file_still_offers_the_saved_module_to_another_project(bool stillNamed)
    {
        manager.UnloadProject(await Open());
        File.WriteAllText(FileOf("Q.vbp"), "Type=Exe\r\nModule=Module2; Module2.bas\r\nName=\"Q\"\r\n");
        File.WriteAllText(FileOf("Both.vbg"), "VBGROUP 5.0\r\nStartupProject=P.vbp\r\nProject=Q.vbp\r\n");
        await service.OpenProject(FileOf("Both.vbg"));
        var project = manager.LoadedProjects.Single(open => open.Name == "P");
        var second = manager.LoadedProjects.Single(open => open.Name == "Q");
        var copy = Module(second, "Module2");
        project.Name = "Umbenannt";
        project.Forms.Single().UpdateCode(project.Forms.Single().Code + Ours);
        Module(project, "Module2").UpdateCode(Module(project, "Module2").Code + Ours);
        WhileWriting("Form1.frm", () => File.WriteAllText(FileOf("P.vbp"),
            Text("P.vbp").Replace("\"P\"", "\"Theirs\"").Replace(stillNamed ? "\0" : "Module=Module2; Module2.bas\r\n", "")));
        answer = question => question.ReloadAll();
        boxAnswer = _ => MessageBoxResult.Yes;

        await ((Func<Task>)(() => service.SaveProject(project, saveAs: false))).Should().ThrowAsync<OperationCanceledException>();

        Text("Module2.bas").Should().Contain(Ours);
        manager.LoadedProjects.Should().Contain(second).And.NotContain(project);
        boxes.Count(box => box.StartsWith("Str.Dialog.SharedFile.Update")).Should().Be(1, "the form is in no other project");
        copy.Code.Should().Contain(Ours);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_project_file_is_asked_about_only_where_HexIDE_has_something_to_write_there(bool edited)
    {
        var project = await Open("Form1");
        if (edited)
            project.Name = "Umbenannt";
        WhileWriting("Form1.frm", () => File.AppendAllText(FileOf("P.vbp"), "Title=\"Theirs\"\r\n"));
        answer = question => question.Cancel();

        if (edited)
            await ((Func<Task>)SaveProject).Should().ThrowAsync<OperationCanceledException>();
        else
            await SaveProject();

        happened.Should().BeTrue();
        questions.SelectMany(question => question.Files).Should().Equal(edited ? ["P.vbp"] : []);
        Text("P.vbp").Should().Contain("Theirs");
        announced.Should().Equal("Form1");
        status.Should().Equal(edited ? "Already saved: Form1.frm" : "Left P.vbp");
    }

    // As a checkout does it.
    [AvaloniaFact]
    public async Task A_module_and_the_project_file_changed_together_are_asked_about_in_turn()
    {
        var project = await Open("Form1", "Module1");
        project.Name = "Umbenannt";
        WhileWriting("Form1.frm", () =>
        {
            ChangeOutside("Module1.bas");
            File.AppendAllText(FileOf("P.vbp"), "Title=\"Theirs\"\r\n");
        });
        answer = question =>
        {
            if (question.Files.Single().Name == "P.vbp") question.KeepAll();
            else question.Cancel();
        };

        await ((Func<Task>)SaveProject).Should().ThrowAsync<OperationCanceledException>();

        questions.Select(question => question.Files.Single()).Should().Equal("P.vbp", "Module1.bas");
        questions.Should().AllSatisfy(question => question.AlreadySaved.Should().Be("Already saved: Form1.frm"));
        Text("Module1.bas").Should().Contain(Theirs);
        Text("P.vbp").Should().Contain("Theirs", "nothing after the module is written either");
    }

    // ── What was written before it stopped ──────────────────

    // Q, with Module3, which has no file yet as far as HexIDE knows.
    private void AddSecondProject(ProjectDefinition first)
    {
        File.WriteAllText(FileOf("Q.vbp"), "Type=Exe\r\nModule=Module3; Module3.bas\r\nName=\"Q\"\r\n");
        var second = new ProjectDefinition(VBProjectType.EXE, "Q") { AbsolutePath = FileOf("Q.vbp"), Format = first.Format };
        var module = new ModuleDefinition(second, "Module3", ModuleKind.StandardModule) { AbsolutePath = FileOf("Module3.bas") };
        module.UpdateCode(Ours);
        second.AddModule(module);
        manager.AddProject(second);
    }

    [AvaloniaFact]
    public async Task A_file_already_written_is_written_and_finished_once()
    {
        var first = await Open("Form1");
        AddSecondProject(first);
        WhileWriting("P.vbp", () => File.WriteAllText(FileOf("Module3.bas"), Theirs, Ansi));
        answer = question =>
        {
            recent.DidNotReceiveWithAnyArgs().Add(default!);   // that can take seconds, in which a project can be closed
            question.KeepAll();
        };

        await SaveProject();

        happened.Should().BeTrue();
        questions.Select(question => question.Files.Single()).Should().Contain("Module3.bas");
        Text("Module3.bas").Should().Contain(Ours).And.NotContain(Theirs);
        announced.Should().Equal("Form1", "the project", "Module3", "the project");
        recent.Received(1).Add(FileOf("P.vbp"));
        await sidecar.Received(1).SaveAsync(first);
    }

    [AvaloniaFact]
    public async Task The_files_already_written_are_finished_when_a_later_one_cant_be_written()
    {
        var first = await Open("Form1");
        AddSecondProject(first);
        AtomicFileWriter.OpenStream.Value = temporary => Path.GetFileName(temporary).StartsWith("Module3.bas.", StringComparison.Ordinal)
            ? throw new IOException("Disk full") : null!;
        answer = question => question.KeepAll();

        await ((Func<Task>)SaveProject).Should().ThrowAsync<IOException>();

        announced.Should().StartWith(["Form1", "the project"]);
        recent.Received(1).Add(FileOf("P.vbp"));
        await sidecar.Received(1).SaveAsync(first);
    }

    [AvaloniaFact]
    public async Task Automation_is_refused()
    {
        var module = Module(await Open("Module1"), "Module1");
        WhileWriting("Module1.bas", () => ChangeOutside("Module1.bas"));

        var save = () => service.SaveModule(module, false, interactive: false);

        (await save.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("Module1.bas changed on disk")
            .And.EndWith("so nothing was written.");
        questions.Should().BeEmpty();
        Text("Module1.bas").Should().Contain(Theirs).And.NotContain(Ours);
    }

    // ── Where no question covers it ─────────────────────────

    // Picked for a Save As as a new file, and there when it comes to be written.
    [AvaloniaFact]
    public async Task A_picked_file_that_appears_meanwhile_is_refused_by_name()
    {
        var module = Module(await Open("Module1"), "Module1");
        var picked = FileOf("Neu.bas");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(picked);
        WhileWriting("Neu.bas", () => File.WriteAllText(picked, Theirs, Ansi));

        await ((Func<Task>)(() => service.SaveModule(module, saveAs: true))).Should().ThrowAsync<IOException>();

        happened.Should().BeTrue();
        File.ReadAllText(picked, Ansi).Should().Be(Theirs);
        boxes.Should().ContainSingle().Which.Should().Contain("Neu.bas changed while it was being saved").And.Contain(picked);
        module.AbsolutePath.Should().Be(FileOf("Module1.bas"));
    }

    [AvaloniaTheory]
    [InlineData("Neu.frm")]
    [InlineData("Neu.frx")]
    public async Task So_is_a_picked_form_when_either_file_appears(string appears)
    {
        var form = (await Open("Form1")).Forms.Single();
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(FileOf("Neu.frm"));
        WhileWriting("Neu.frx", () => File.WriteAllText(FileOf(appears), Theirs, Ansi));

        await ((Func<Task>)(() => service.SaveForm(form, saveAs: true))).Should().ThrowAsync<IOException>();

        happened.Should().BeTrue();
        Directory.GetFiles(directory, "Neu.*").Select(Path.GetFileName).Should().Equal(appears);
        Text(appears).Should().Be(Theirs);
        form.AbsolutePath.Should().Be(FileOf("Form1.frm"));
    }

    // Another program's companion can hold the very bytes this save was about to write, or be gone with its form. The look at the form
    // then stops the save, and there's nothing of ours to take back.
    [AvaloniaFact]
    public async Task A_stopped_save_leaves_another_programs_companion_that_holds_the_same()
    {
        var form = (await Open("Form1")).Forms.Single();
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(FileOf("Neu.frm"));
        WhileWriting("Neu.frx", () =>
        {
            File.WriteAllText(FileOf("Neu.frm"), Theirs, Ansi);
            File.Copy(FileOf("Form1.frx"), FileOf("Neu.frx"));
        });

        await ((Func<Task>)(() => service.SaveForm(form, saveAs: true))).Should().ThrowAsync<IOException>();

        happened.Should().BeTrue();
        Text("Neu.frm").Should().Be(Theirs);
        Bytes("Neu.frx").Should().Equal(Bytes("Form1.frx"));
    }

    [AvaloniaFact]
    public async Task A_stopped_save_brings_no_companion_back_that_another_program_deleted()
    {
        var project = await Open("Form1");
        project.Forms.Single().Components[0].SetProperty(VBProperties.IconProperty, new byte[] { 4, 0, 0, 0, 5, 6, 7, 8 });
        WhileWriting("Form1.frx", () =>
        {
            ChangeOutside("Form1.frm");
            File.Delete(FileOf("Form1.frx"));
        });
        answer = question => question.Cancel();

        await ((Func<Task>)SaveProject).Should().ThrowAsync<OperationCanceledException>();

        happened.Should().BeTrue();
        questions.Should().ContainSingle().Which.Files.Should().Equal("Form1.frm");
        File.Exists(FileOf("Form1.frx")).Should().BeFalse();
    }

    // A server that starts again takes seconds, and the project's marks are forgotten when it's closed.
    [AvaloniaFact]
    public async Task A_project_closed_while_a_server_hears_of_the_save_has_no_marks_to_write()
    {
        var project = await Open("Module1");
        project.Name = "Umbenannt";
        server.WorkspaceChangedAsync().Returns(_ =>
        {
            manager.UnloadProject(project);
            return Task.CompletedTask;
        });

        await service.SaveProject(project, saveAs: false);

        await server.Received().WorkspaceChangedAsync();
        manager.LoadedProjects.Should().BeEmpty();
        await sidecar.DidNotReceiveWithAnyArgs().SaveAsync(default!);
    }

    [AvaloniaFact]
    public async Task A_picked_file_that_cant_be_read_any_more_isnt_called_changed()
    {
        var project = await Open("Form1");
        foreach (var name in new[] { "NeuA", "NeuB" })
            project.AddModule(new ModuleDefinition(project, name, ModuleKind.StandardModule));
        File.WriteAllText(FileOf("NeuA.bas"), "' hat jemand gewählt\r\n", Ansi);
        var picks = new Queue<string>(["NeuA.bas", "NeuB.bas"]);
        FileStream? theirs = null;
        windows.SaveFilePickerAsync(default!, default).ReturnsForAnyArgs(_ =>
        {
            if (picks.Count == 1)
                theirs = new FileStream(FileOf("NeuA.bas"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return FileOf(picks.Dequeue());
        });

        try { await ((Func<Task>)SaveProject).Should().ThrowAsync<Exception>(); }
        finally { theirs?.Dispose(); }

        picks.Should().BeEmpty();
        Text("NeuA.bas").Should().NotContain("Attribute");
        boxes.Should().Contain(box => box.StartsWith("Not saved: ") && box.Contains("NeuA.bas"));
        boxes.Should().NotContain(box => box.Contains("changed while it was being saved"));
    }

    public static bool AdminShareAnswers => CompanionReachableTests.AdminShareAnswers;

    // Reading one has Windows sign in to the host (#5946). The save replaces the link and never looks behind it.
    [AvaloniaFact(Skip = @"Needs this machine's administrative share, \\localhost\<drive>$.", SkipUnless = nameof(AdminShareAnswers))]
    public async Task A_picked_file_that_links_to_another_computer_isnt_read()
    {
        var module = Module(await Open("Module1"), "Module1");
        Directory.CreateDirectory(FileOf("elsewhere"));
        File.WriteAllText(FileOf("elsewhere/Dort.bas"), "' dort\r\n", Ansi);
        File.CreateSymbolicLink(FileOf("Neu.bas"), CompanionReachableTests.OnShare(FileOf(@"elsewhere\Dort.bas")));
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(FileOf("Neu.bas"));
        // If it were read, this would be a change that ends the save.
        WhileWriting("Neu.bas", () => ChangeOutside("elsewhere/Dort.bas"));

        (await service.SaveModule(module, saveAs: true)).Should().BeTrue();

        happened.Should().BeTrue();
        new FileInfo(FileOf("Neu.bas")).LinkTarget.Should().BeNull();
        Text("Neu.bas").Should().Contain(Ours);
        Text("elsewhere/Dort.bas").Should().Contain("dort").And.Contain(Theirs);
    }

    // The question about a shared file covers a picked one, and what was answered there counts.
    [AvaloniaFact]
    public async Task An_answer_about_a_picked_file_that_another_project_has_counts()
    {
        var project = await Open("Module1");
        File.WriteAllText(FileOf("Geteilt.bas"), "Attribute VB_Name = \"Geteilt\"\r\n", Ansi);
        var second = new ProjectDefinition(VBProjectType.EXE, "Q") { AbsolutePath = FileOf("Q.vbp"), Format = project.Format };
        second.AddModule(new ModuleDefinition(second, "Geteilt", ModuleKind.StandardModule) { AbsolutePath = FileOf("Geteilt.bas") });
        manager.AddProject(second);
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(FileOf("Geteilt.bas"));
        var asked = 0;
        boxAnswer = text =>
        {
            // It changes while the first question about it is open, and the second one is about that.
            if (text.StartsWith("Str.Dialog.SharedFile.DiskChanged", StringComparison.Ordinal) && asked++ == 0)
                ChangeOutside("Geteilt.bas");
            return MessageBoxResult.Yes;
        };

        (await service.SaveModule(Module(project, "Module1"), saveAs: true)).Should().BeTrue();

        asked.Should().Be(2);
        Text("Geteilt.bas").Should().Contain(Ours).And.NotContain(Theirs);
    }

    // Somebody who believes that nothing was saved may put an old copy back over what was.
    [AvaloniaFact]
    public async Task A_save_that_ends_after_the_first_files_doesnt_say_that_nothing_was_saved()
    {
        var project = await Open("Form1");
        project.AddModule(new ModuleDefinition(project, "Module9", ModuleKind.StandardModule));
        File.WriteAllText(FileOf("Geteilt.bas"), "Attribute VB_Name = \"Geteilt\"\r\n", Ansi);
        var second = new ProjectDefinition(VBProjectType.EXE, "Q") { AbsolutePath = FileOf("Q.vbp"), Format = project.Format };
        second.AddModule(new ModuleDefinition(second, "Geteilt", ModuleKind.StandardModule) { AbsolutePath = FileOf("Geteilt.bas") });
        manager.AddProject(second);
        windows.SaveFilePickerAsync(default!, default).ReturnsForAnyArgs(FileOf("Geteilt.bas"));
        WhileWriting("Form1.frm", () => ChangeOutside("Geteilt.bas"));
        // Yes to the file as it was picked, and No once it has changed. Then Module9 has no file for the project file to name.
        boxAnswer = _ => happened ? MessageBoxResult.No : MessageBoxResult.Yes;

        await ((Func<Task>)(() => service.SaveProject(project, saveAs: false))).Should().ThrowAsync<UnsavedMemberRefusal>();

        happened.Should().BeTrue();
        Text("Form1.frm").Should().Contain(Ours);
        Text("Geteilt.bas").Should().Contain(Theirs);
        boxes[^1].Should().Be("Already saved: Form1.frm\n\nStr.Dialog.UnsavedMembers.ProjectFileLeft");
        boxes.Should().NotContain("Str.Dialog.UnsavedMembers.NothingWritten");
    }

    [AvaloniaFact]
    public async Task A_companion_that_cant_be_read_any_more_is_the_one_named()
    {
        var project = await Open("Form1");
        project.Forms.Single().Components[0].SetProperty(VBProperties.IconProperty, null);   // so the save deletes it
        var text = Text("Form1.frm");
        FileStream? theirs = null;
        WhileWriting("Form1.frm", () => theirs = new FileStream(FileOf("Form1.frx"), FileMode.Open, FileAccess.ReadWrite, FileShare.None));

        try { await ((Func<Task>)SaveProject).Should().ThrowAsync<Exception>(); }
        finally { theirs?.Dispose(); }

        happened.Should().BeTrue();
        boxes.Should().ContainSingle().Which.Should().StartWith("Not saved: ").And.Contain("Form1.frx").And.NotContain("Form1.frm");
        Text("Form1.frm").Should().Be(text);
        File.Exists(FileOf("Form1.frx")).Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task One_that_HexIDE_never_read_is_asked_about_too()
    {
        var project = await Open("Form1");
        File.WriteAllText(FileOf("Fremd.bas"), "Attribute VB_Name = \"Fremd\"\r\n", Ansi);
        var module = new ModuleDefinition(project, "Fremd", ModuleKind.StandardModule) { AbsolutePath = FileOf("Fremd.bas") };
        module.UpdateCode(Ours);
        project.AddModule(module);
        WhileWriting("Form1.frm", () => ChangeOutside("Fremd.bas"));
        answer = question => (happened ? (Action)question.Cancel : question.KeepAll)();

        await ((Func<Task>)SaveProject).Should().ThrowAsync<OperationCanceledException>();

        questions.Select(question => string.Join(", ", question.Files)).Should().Equal("Fremd.bas", "Fremd.bas");
        questions[1].AlreadySaved.Should().Be("Already saved: Form1.frm");
        Text("Fremd.bas").Should().Contain(Theirs).And.NotContain(Ours);
    }

    // A text can change while a question is open, and then a check refuses it that passed before.
    [AvaloniaFact]
    public async Task A_refusal_after_the_first_files_doesnt_say_that_nothing_was_written()
    {
        var project = await Open("Form1", "Module1", "Module2");
        WhileWriting("Form1.frm", () => ChangeOutside("Module2.bas"));
        answer = question =>
        {
            Module(project, "Module2").UpdateCode("' \u6f22\r\n");   // its code page has no such character
            question.KeepAll();
        };

        await ((Func<Task>)SaveProject).Should().ThrowAsync<SourceEncodingRefusal>();

        Text("Module1.bas").Should().Contain(Ours);
        Text("Module2.bas").Should().Contain(Theirs);
        boxes.Should().ContainSingle().Which.Should().StartWith("Not saved: Already saved: Form1.frm, Module1.bas\n\n").And.Contain("Module2");

        boxes.Clear();
        answer = question => question.KeepAll();
        await ((Func<Task>)SaveProject).Should().ThrowAsync<SourceEncodingRefusal>();
        boxes.Should().ContainSingle().Which.Should().Be("Str.Dialog.SourceEncoding.NothingWritten", "nothing was, this time");
    }

    [AvaloniaFact(Skip = @"Needs this machine's administrative share, \\localhost\<drive>$.", SkipUnless = nameof(AdminShareAnswers))]
    public async Task A_file_picked_in_a_folder_that_links_to_another_computer_is_looked_at()
    {
        var module = Module(await Open("Module1"), "Module1");
        Directory.CreateDirectory(FileOf("elsewhere"));
        Directory.CreateSymbolicLink(FileOf("linked"), CompanionReachableTests.OnShare(FileOf("elsewhere")));
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(FileOf(Path.Join("linked", "Neu.bas")));
        WhileWriting("Neu.bas", () => File.WriteAllText(FileOf("elsewhere/Neu.bas"), Theirs, Ansi));

        await ((Func<Task>)(() => service.SaveModule(module, saveAs: true))).Should().ThrowAsync<IOException>();

        happened.Should().BeTrue();
        Text("elsewhere/Neu.bas").Should().Be(Theirs);
    }

    // The other project was opened from a share, and this one is on the computer itself.
    [AvaloniaFact(Skip = @"Needs this machine's administrative share, \\localhost\<drive>$.", SkipUnless = nameof(AdminShareAnswers))]
    public async Task A_picked_file_on_a_share_that_another_project_has_can_be_saved_over()
    {
        var project = await Open("Module1");
        File.WriteAllText(FileOf("Geteilt.bas"), "Attribute VB_Name = \"Geteilt\"\r\n", Ansi);
        var shared = CompanionReachableTests.OnShare(FileOf("Geteilt.bas"));
        var second = new ProjectDefinition(VBProjectType.EXE, "Q")
            { AbsolutePath = CompanionReachableTests.OnShare(FileOf("Q.vbp")), Format = project.Format };
        second.AddModule(new ModuleDefinition(second, "Geteilt", ModuleKind.StandardModule) { AbsolutePath = shared });
        manager.AddProject(second);
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(shared);

        (await service.SaveModule(Module(project, "Module1"), saveAs: true)).Should().BeTrue();

        boxes.Should().Contain(box => box.StartsWith("Str.Dialog.SharedFile.DiskChanged"));
        Text("Geteilt.bas").Should().Contain(Ours);
    }

    [AvaloniaFact]
    public async Task A_project_closed_since_isnt_put_on_the_recent_list()
    {
        var first = await Open();
        AddSecondProject(first);
        windows.SaveFilePickerAsync(default!, default).ReturnsForAnyArgs(FileOf("NeuP.vbp"), FileOf("NeuQ.vbp"));
        server.WorkspaceChangedAsync().Returns(_ =>
        {
            manager.UnloadAllProjects();
            return Task.CompletedTask;
        });

        await service.SaveAllProjects(saveAs: true);

        File.Exists(FileOf("NeuP.vbp")).Should().BeTrue();
        File.Exists(FileOf("NeuQ.vbp")).Should().BeTrue();
        recent.ReceivedCalls().Should().ContainSingle("the second was closed while a server heard of the first");
    }

    // What a save was free to replace says nothing to a write outside it, such as Make's copy of a source.
    [AvaloniaFact]
    public async Task A_write_outside_a_save_is_no_part_of_it()
    {
        var form = (await Open("Form1")).Forms.Single();
        await SaveProject();
        ChangeOutside("Form1.frm");

        service.SerializeFormToFile(form, FileOf("Form1.frm")).Should().BeTrue();

        Text("Form1.frm").Should().Contain(Ours).And.NotContain(Theirs);
    }

    // The save stops at the module and asks about it. The project file that has appeared under the picked name by then is no more ours
    // than before.
    [AvaloniaFact]
    public async Task So_is_a_picked_project_file_that_appears_with_another_change()
    {
        var project = await Open("Form1", "Module1");
        windows.SaveFilePickerAsync(default!, default).ReturnsForAnyArgs(FileOf("Neu.vbp"));
        WhileWriting("Form1.frm", () =>
        {
            ChangeOutside("Module1.bas");
            File.WriteAllText(FileOf("Neu.vbp"), "Theirs");
        });
        answer = question => question.KeepAll();

        await ((Func<Task>)(() => service.SaveProject(project, saveAs: true))).Should().ThrowAsync<IOException>();

        questions.Should().ContainSingle().Which.Files.Should().Equal("Module1.bas");
        File.ReadAllText(FileOf("Neu.vbp")).Should().Be("Theirs");
        project.AbsolutePath.Should().Be(FileOf("P.vbp"));
        boxes.Should().ContainSingle().Which.Should().Contain("Neu.vbp changed while it was being saved");
    }

    [AvaloniaFact]
    public async Task A_picked_file_that_appears_while_the_next_is_picked_stops_the_save_before_it_writes()
    {
        var project = await Open("Form1");
        foreach (var name in new[] { "NeuA", "NeuB" })
            project.AddModule(new ModuleDefinition(project, name, ModuleKind.StandardModule));
        var picks = new Queue<string>(["NeuA.bas", "NeuB.bas"]);
        windows.SaveFilePickerAsync(default!, default).ReturnsForAnyArgs(_ =>
        {
            if (picks.Count == 1)
                File.WriteAllText(FileOf("NeuA.bas"), Theirs, Ansi);
            return FileOf(picks.Dequeue());
        });

        await ((Func<Task>)SaveProject).Should().ThrowAsync<IOException>();

        picks.Should().BeEmpty();
        Text("NeuA.bas").Should().Be(Theirs);
        Text("Form1.frm").Should().NotContain(Ours, "nothing is written");
        announced.Should().BeEmpty();
        boxes.Should().ContainSingle().Which.Should().Contain("NeuA.bas changed while it was being saved");
    }

    [AvaloniaFact]
    public async Task Two_projects_saved_under_one_new_name_dont_replace_each_other()
    {
        var first = await Open();
        AddSecondProject(first);
        windows.SaveFilePickerAsync(default!, default).ReturnsForAnyArgs(FileOf("Neu.vbp"));

        await ((Func<Task>)(() => service.SaveAllProjects(saveAs: true))).Should().ThrowAsync<ProjectsOnOneFileRefusal>();

        File.Exists(FileOf("Neu.vbp")).Should().BeFalse("it's refused before anything is written");
        boxes.Should().ContainSingle().Which.Should().Be("P and Q as Neu.vbp");
        manager.LoadedProjects.Select(project => project.AbsolutePath).Should().Equal(FileOf("P.vbp"), FileOf("Q.vbp"));
    }

    [AvaloniaFact]
    public async Task So_is_one_in_a_folder_the_project_is_written_to()
    {
        var project = await Open();
        var folder = Directory.CreateDirectory(FileOf("copy")).FullName;
        WhileWriting("Form1.frm", () => File.WriteAllText(Path.Join(folder, "Module2.bas"), Theirs, Ansi));

        await ((Func<Task>)(() => service.SaveProjectToDirectory(project, folder))).Should().ThrowAsync<IOException>();

        happened.Should().BeTrue();
        File.ReadAllText(Path.Join(folder, "Module2.bas"), Ansi).Should().Be(Theirs);
        File.Exists(Path.Join(folder, "P.vbp")).Should().BeFalse("it would name a module that isn't the project's");
        boxes.Should().Contain(box => box.Contains("Module2.bas changed while it was being saved"));
    }
}
