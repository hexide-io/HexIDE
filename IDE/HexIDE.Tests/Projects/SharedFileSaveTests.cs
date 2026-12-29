using System.IO;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

// VB6 SP6 save/update measurements: https://github.com/hexide-io/HexIDE/pull/5201
// Multiple-copy save measurement: https://github.com/hexide-io/HexIDE/pull/5268
// Extra loss guards: https://github.com/hexide-io/HexIDE/issues/2756 (Team Desk decision).
public sealed class SharedFileSaveTests : IDisposable
{
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-shared-");
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly EventBus events = new();
    private readonly IDocumentDockService documents = Substitute.For<IDocumentDockService>();
    private readonly ProjectManager manager;
    private readonly ProjectService service;
    private readonly List<string> questions = [];
    private readonly Queue<MessageBoxResult> answers = new();
    private Action whileAsking = () => { };
    private string path = "";
    // The shared file sits outside both projects' folders, which a save asks about first (#5920). These tests are about
    // sharing, so the developer has already agreed to it.
    private readonly OutsideSaveConsent outsideSaves = new();
    private object[] copies = [];

    public SharedFileSaveTests()
    {
        manager = new ProjectManager(Substitute.For<IEditorService>(), events);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() + " {0} {1}");
        strings.GetString("Str.Tool.ProtocolInspector.ReplaceFiles").Returns("Str.Tool.ProtocolInspector.ReplaceFiles {0}");
        strings.GetString("Str.Dialog.Save.WriteFailed").Returns("Str.Dialog.Save.WriteFailed {0}");
        strings.GetString("Str.Dialog.SharedFile.MultipleModified").Returns("Str.Dialog.SharedFile.MultipleModified {0}");
        strings.GetString("Str.Dialog.Save.OverAnotherMember").Returns("{0} over {1} of {2}");
        strings.GetString("Str.FilePicker.ReplaceExisting").Returns("replace {0}");
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(),
            Arg.Any<MessageBoxIcon>(), Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            questions.Add(call.ArgAt<string>(0));
            whileAsking();
            return call.Arg<MessageBoxButtons>() == MessageBoxButtons.YesNo && answers.Count > 0
                ? answers.Dequeue() : MessageBoxResult.No;
        });
        service = new ProjectService(() => throw new InvalidOperationException(), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            Substitute.For<IUserSidecarService>(), new FileBaselineStore(), strings,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), documents: documents, outsideSaves: outsideSaves);
    }

    public void Dispose() => Directory.Delete(root, true);

    private async Task Open(string extension)
    {
        path = Path.Join(root, "Shared." + extension);
        var header = extension switch
        {
            "frm" => "VERSION 5.00\r\nBegin VB.Form Shared\r\n   Caption = \"Shared\"\r\n   ClientHeight = 1500\r\n   ClientWidth = 3000\r\nEnd\r\n",
            "cls" => "VERSION 1.0 CLASS\r\nBEGIN\r\n  MultiUse = -1\r\nEND\r\n",
            _ => ""
        };
        File.WriteAllText(path, header + "Attribute VB_Name = \"Shared\"\r\n'original\r\n");
        var line = extension == "frm" ? "Form=..\\Shared.frm"
            : $"{(extension == "cls" ? "Class" : "Module")}=Shared; ..\\Shared.{extension}";
        foreach (var name in new[] { "P1", "P2" })
        {
            Directory.CreateDirectory(Path.Join(root, name));
            File.WriteAllText(Path.Join(root, name, name + ".vbp"),
                $"Type=Exe\r\n{line}\r\nName=\"{name}\"\r\n");
        }
        File.WriteAllText(Path.Join(root, "Together.vbg"),
            "VBGROUP 5.0\r\nProject=P1\\P1.vbp\r\nStartupProject=P2\\P2.vbp\r\n");
        await service.OpenProject(Path.Join(root, "Together.vbg"));
        foreach (var project in manager.LoadedProjects)
            outsideSaves.Grant(project.AbsolutePath!, path);
        copies = manager.LoadedProjects.Select(p => extension == "frm" ? (object)p.Forms.Single() : p.Modules.Single()).ToArray();
        copies.Should().HaveCount(2);
        copies[0].Should().NotBeSameAs(copies[1]);
        questions.Clear();
    }

    // The disk says whether two spellings are one file: a Mac's usually ignores case, and so does a Windows drive seen from Linux.
    public static bool DiskIgnoresCase
    {
        get
        {
            var name = "hexide-case-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(Path.Join(Path.GetTempPath(), name), "");
            try { return File.Exists(Path.Join(Path.GetTempPath(), name.ToUpperInvariant())); }
            finally { File.Delete(Path.Join(Path.GetTempPath(), name)); }
        }
    }

    public static bool DiskHeedsCase => !DiskIgnoresCase;

    public static TheoryData<string, bool, string> SpelledTwice
    {
        get
        {
            var data = new TheoryData<string, bool, string>();
            foreach (var then in new[] { "save", "save twice", "exit", "edit the other", "edit both" })
                foreach (var inOneFolder in new[] { true, false })
                    foreach (var second in new[] { "Shared.bas", "SHARED.BAS" })
                        data.Add(then, inOneFolder, second);
            data.Add("edit the other", false, "folder");
            return data;
        }
    }

    private async Task OpenSpelledTwice(bool inOneFolder, string second)
    {
        var common = second == "folder" ? "Common" : "";
        Directory.CreateDirectory(Path.Join(root, common));
        path = Path.Join(root, common, "Shared.bas");
        File.WriteAllText(path, "Attribute VB_Name = \"Shared\"\r\n'original\r\n");
        foreach (var (name, file) in new[] { ("P1", second == "folder" ? "Common\\Shared.bas" : "Shared.bas"), ("P2", second == "folder" ? "COMMON\\Shared.bas" : second) })
        {
            if (!inOneFolder) Directory.CreateDirectory(Path.Join(root, name));
            File.WriteAllText(inOneFolder ? Path.Join(root, name + ".vbp") : Path.Join(root, name, name + ".vbp"),
                $"Type=Exe\r\nModule=Shared; {(inOneFolder ? "" : "..\\")}{file}\r\nName=\"{name}\"\r\n");
            if (OperatingSystem.IsWindows() || second != "SHARED.BAS" || DiskIgnoresCase) continue;
            File.WriteAllText(Path.Join(root, second), "Attribute VB_Name = \"Shared\"\r\n'original\r\n");
        }
        File.WriteAllText(Path.Join(root, "Together.vbg"),
            inOneFolder ? "VBGROUP 5.0\r\nProject=P1.vbp\r\nStartupProject=P2.vbp\r\n" : "VBGROUP 5.0\r\nProject=P1\\P1.vbp\r\nStartupProject=P2\\P2.vbp\r\n");
        await service.OpenProject(Path.Join(root, "Together.vbg"));
        foreach (var project in manager.LoadedProjects)
            foreach (var spelled in new[] { path, Path.Join(root, "SHARED.BAS"), Path.Join(root, "COMMON", "Shared.bas") })
                outsideSaves.Grant(project.AbsolutePath!, spelled);
        copies = manager.LoadedProjects.Select(p => (object)p.Modules.Single()).ToArray();
        questions.Clear();
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            var vm = call.Arg<SaveChangesViewModel>();
            while (vm.SelectedFiles.Count > 1) vm.SelectedFiles.RemoveAt(1);
            vm.Yes();
            return true;
        });
    }

    // Two projects of a group name one file, one of them in capitals. VB6 never minded, so old projects do.
    [Theory(Skip = "Needs a disk that ignores case", SkipUnless = nameof(DiskIgnoresCase))]
    [MemberData(nameof(SpelledTwice))]
    public async Task A_shared_file_that_two_projects_spell_with_another_case_keeps_the_edit(string then, bool inOneFolder, string second)
    {
        await OpenSpelledTwice(inOneFolder, second);
        Edit(0, "edit");
        if (then == "edit both") Edit(1, "other");
        answers.Enqueue(MessageBoxResult.No);

        await service.SaveAllProjects(false);
        if (then == "save twice") await service.SaveAllProjects(false);
        if (then == "exit") await service.UnloadAllProjects();
        if (then == "edit the other")
        {
            Edit(1, "other");
            await service.SaveAllProjects(false);
        }

        File.ReadAllText(path).Should().Contain("'edit").And.NotContain("'other");
        questions.Select(question => question.Split(' ')[0]).Should().Equal(then switch
        {
            "edit both" => ["Str.Dialog.SharedFile.MultipleModified", "Str.Dialog.SharedFile.Update"],
            "edit the other" => ["Str.Dialog.SharedFile.Update", "Str.Dialog.SharedFile.DiskChanged"],
            _ => new[] { "Str.Dialog.SharedFile.Update" },
        });
    }

    // Where the disk tells them apart, they're two files, and each is saved by itself.
    [Fact(Skip = "Needs a disk that tells case apart", SkipUnless = nameof(DiskHeedsCase))]
    public async Task Two_files_whose_names_differ_only_in_case_stay_two()
    {
        await OpenSpelledTwice(inOneFolder: true, "SHARED.BAS");
        Edit(0, "edit");

        await service.SaveAllProjects(false);

        questions.Should().BeEmpty();
        File.ReadAllText(path).Should().Contain("'edit");
        File.ReadAllText(Path.Join(root, "SHARED.BAS")).Should().Contain("'original");
        Dirty(1).Should().BeFalse();
    }

    private string Code(int copy) => copies[copy] is FormDefinition form ? form.Code : ((ModuleDefinition)copies[copy]).Code;
    private void Edit(int copy, string text)
    {
        if (copies[copy] is FormDefinition form) form.UpdateCode("'" + text + "\r\n");
        else ((ModuleDefinition)copies[copy]).UpdateCode("'" + text + "\r\n");
    }
    private Task<bool> Save(int copy, bool interactive = true) => copies[copy] is FormDefinition form
        ? service.SaveForm(form, false, interactive) : service.SaveModule((ModuleDefinition)copies[copy], false, interactive);
    private bool Dirty(int copy) => copies[copy] is FormDefinition form
        ? service.HasUnsavedChanges(form) : service.HasUnsavedChanges((ModuleDefinition)copies[copy]);
    private void GroupIntact()
    {
        manager.CurrentGroup!.Name.Should().Be("Together");
        manager.CurrentGroup.AbsolutePath.Should().Be(Path.Join(root, "Together.vbg"));
        manager.LoadedProjects.Select(p => p.Name).Should().Equal("P1", "P2");
        manager.StartupProject.Should().BeSameAs(manager.LoadedProjects[1]);
        manager.LoadedProjects.Should().OnlyContain(project => !service.HasUnsavedChanges(project));
    }
    public static TheoryData<string, int> EachCopy => new() { { "bas", 0 }, { "bas", 1 }, { "cls", 0 }, { "cls", 1 }, { "frm", 0 }, { "frm", 1 } };
    public static TheoryData<string, bool> EachAnswer => new() { { "bas", false }, { "bas", true }, { "cls", false }, { "cls", true }, { "frm", false }, { "frm", true } };

    // Three projects have it. While the question about the second one's edits is up, the third one's window is typed into (found by hexide-read).
    [Fact]
    public async Task A_copy_thats_typed_into_while_another_is_asked_about_is_asked_about_too()
    {
        path = Path.Join(root, "Shared.bas");
        File.WriteAllText(path, "Attribute VB_Name = \"Shared\"\r\n'original\r\n");
        var group = "VBGROUP 5.0\r\nStartupProject=P1.vbp\r\nProject=P2.vbp\r\nProject=P3.vbp\r\n";
        foreach (var name in new[] { "P1", "P2", "P3" })
            File.WriteAllText(Path.Join(root, name + ".vbp"), $"Type=Exe\r\nModule=Shared; Shared.bas\r\nName=\"{name}\"\r\n");
        File.WriteAllText(Path.Join(root, "Three.vbg"), group);
        await service.OpenProject(Path.Join(root, "Three.vbg"));
        copies = [.. manager.LoadedProjects.Select(project => project.Modules.Single())];
        questions.Clear();
        Edit(0, "saved");
        Edit(1, "second");
        string? window = null;
        events.Subscribe<HexIDE.Events.ApplyAllUnsavedChangesEvent>(_ =>
        {
            if (window is not { } text) return;
            window = null;
            Edit(2, text);
        });
        whileAsking = () =>
        {
            if (questions.Count(question => question.StartsWith("Str.Dialog.SharedFile.DiscardChanges")) == 1) window ??= "third";
        };
        answers.Enqueue(MessageBoxResult.Yes);   // to the other copies being updated, and then No to each one's edits being given up

        (await Save(0)).Should().BeTrue();

        Code(1).Should().Contain("second");
        Code(2).Should().Contain("third");
        questions.Select(question => question.Split(' ')[0]).Should().Equal("Str.Dialog.SharedFile.Update", "Str.Dialog.SharedFile.DiscardChanges",
            "Str.Dialog.SharedFile.DiscardChanges");
    }

    // --- A file that another member of the same project has isn't a shared one (#8584) ---

    private async Task<ProjectDefinition> OpenAlone()
    {
        string Form(string name) => $"VERSION 5.00\r\nBegin VB.Form {name}\r\n   Caption = \"{name}\"\r\n   ClientHeight = 1500\r\n   ClientWidth = 3000\r\nEnd\r\nAttribute VB_Name = \"{name}\"\r\n";
        foreach (var name in new[] { "Form1", "Form2" })
            File.WriteAllText(Path.Join(root, name + ".frm"), Form(name));
        foreach (var name in new[] { "Module1", "Module2" })
            File.WriteAllText(Path.Join(root, name + ".bas"), $"Attribute VB_Name = \"{name}\"\r\n'{name}\r\n");
        File.WriteAllText(Path.Join(root, "Alone.vbp"), "Type=Exe\r\nForm=Form1.frm\r\nForm=Form2.frm\r\nModule=Module1; Module1.bas\r\n"
            + "Module=Module2; Module2.bas\r\nName=\"Alone\"\r\n");
        await service.OpenProject(Path.Join(root, "Alone.vbp"));
        questions.Clear();
        return manager.LoadedProjects.Single();
    }

    private void Pick(string file) => windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>())
        .Returns(Path.Join(root, file));

    private Dictionary<string, byte[]> Files() => Directory.GetFiles(root).ToDictionary(file => file, File.ReadAllBytes);

    [Theory]
    [InlineData("Module1", "Module2.bas", "Module2", false)]
    [InlineData("Module1", "Module2.bas", "Module2", true)]
    [InlineData("Module1", "Form2.frm", "Form2", false)]
    [InlineData("Form1", "Form2.frm", "Form2", false)]
    [InlineData("Form1", "Form2.frm", "Form2", true)]
    public async Task Save_as_another_member_s_file_is_refused_and_names_it(string name, string file, string other, bool otherEdited)
    {
        var project = await OpenAlone();
        object member = project.Forms.FirstOrDefault(form => form.Name == name) ?? (object)project.Modules.Single(module => module.Name == name);
        Type(member, "'mine");
        if (otherEdited)
            Type(project.Forms.FirstOrDefault(form => form.Name == other) ?? (object)project.Modules.Single(module => module.Name == other), "'theirs");
        var before = Files();
        Pick(file);
        answers.Enqueue(MessageBoxResult.Yes);

        var save = () => member is FormDefinition form ? service.SaveForm(form, saveAs: true) : service.SaveModule((ModuleDefinition)member, saveAs: true);

        await save.Should().ThrowAsync<MemberOverAnotherRefusal>();
        questions.Should().Equal($"replace {file}", $"{name} over {file} of {other}");
        Files().Should().BeEquivalentTo(before);
        (member is FormDefinition stays ? stays.AbsolutePath : ((ModuleDefinition)member).AbsolutePath)
            .Should().Be(Path.Join(root, name + (member is FormDefinition ? ".frm" : ".bas")));

        // It still has its own file, and the next save writes that.
        questions.Clear();
        await (member is FormDefinition again ? service.SaveForm(again, saveAs: false) : service.SaveModule((ModuleDefinition)member, saveAs: false));
        questions.Should().BeEmpty();
        File.ReadAllText(Path.Join(root, name + (member is FormDefinition ? ".frm" : ".bas"))).Should().Contain("'mine");
        File.ReadAllBytes(Path.Join(root, file)).Should().Equal(before[Path.Join(root, file)]);

        static void Type(object member, string text)
        {
            if (member is FormDefinition form) form.UpdateCode(form.Code + text + "\r\n");
            else ((ModuleDefinition)member).UpdateCode(((ModuleDefinition)member).Code + text + "\r\n");
        }
    }

    [Theory]
    [InlineData("Module1.bas")]
    [InlineData("Other.bas")]
    public async Task Save_as_its_own_file_or_one_the_project_doesn_t_have_goes_on(string file)
    {
        var project = await OpenAlone();
        File.WriteAllText(Path.Join(root, "Other.bas"), "'other\r\n");
        var module = project.Modules.Single(m => m.Name == "Module1");
        module.UpdateCode("'mine\r\n");
        Pick(file);
        answers.Enqueue(MessageBoxResult.Yes);

        (await service.SaveModule(module, saveAs: true)).Should().BeTrue();

        questions.Should().ContainSingle();
        File.ReadAllText(Path.Join(root, file)).Should().Contain("'mine");
        module.AbsolutePath.Should().Be(Path.Join(root, file));
    }

    // Neither has a file yet, so nothing is there that a question about an existing file could be about.
    [Fact]
    public async Task Two_new_members_can_t_be_given_one_file_in_the_same_save()
    {
        var project = await OpenAlone();
        foreach (var name in new[] { "New1", "New2" })
        {
            var module = new ModuleDefinition(project, name, ModuleKind.StandardModule);
            project.AddModule(module);
            module.UpdateCode($"'{name}\r\n");
        }
        var before = Files();
        Pick("New.bas");

        var save = () => service.SaveProject(project, saveAs: false);

        await save.Should().ThrowAsync<MemberOverAnotherRefusal>();
        questions.Should().Equal("New1 over New.bas of New2");
        Files().Should().BeEquivalentTo(before);
        project.Modules.Where(module => module.Name.StartsWith("New")).Should().OnlyContain(module => module.AbsolutePath == null);
    }

    // Another name, and the companion beside it would still be the other form's.
    [Fact]
    public async Task A_form_s_pictures_don_t_go_over_another_form_s()
    {
        var project = await OpenAlone();
        var (one, two) = (project.Forms.Single(form => form.Name == "Form1"), project.Forms.Single(form => form.Name == "Form2"));
        one.Components[0].SetProperty(VBProperties.IconProperty, "one's icon"u8.ToArray());
        two.Components[0].SetProperty(VBProperties.IconProperty, "two's icon"u8.ToArray());
        await service.SaveForm(two, saveAs: false);
        questions.Clear();
        var before = Files();
        Pick("Form2.txt");
        answers.Enqueue(MessageBoxResult.Yes);

        var save = () => service.SaveForm(one, saveAs: true);

        await save.Should().ThrowAsync<MemberOverAnotherRefusal>();
        questions[^1].Should().Be("Form1 over Form2.frx of Form2");
        Files().Should().BeEquivalentTo(before);
    }

    // Only a file somebody chose counts. A project file can list one twice, and that's no reason not to save what is there.
    [Fact]
    public async Task A_project_that_lists_one_file_twice_can_still_be_saved()
    {
        File.WriteAllText(Path.Join(root, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\n'original\r\n");
        File.WriteAllText(Path.Join(root, "Twice.vbp"), "Type=Exe\r\nModule=Module1; Module1.bas\r\nModule=Module2; Module1.bas\r\nName=\"Twice\"\r\n");
        await service.OpenProject(Path.Join(root, "Twice.vbp"));
        var project = manager.LoadedProjects.Single();
        project.Modules.Should().HaveCount(2);
        project.Modules[0].UpdateCode("'mine\r\n");

        (await service.SaveModule(project.Modules[0], saveAs: false)).Should().BeTrue();

        File.ReadAllText(Path.Join(root, "Module1.bas")).Should().Contain("'mine");
        questions.Should().NotContain(question => question.Contains(" over "));
    }

    // A project can change while a save is asking about something else.
    [Fact]
    public async Task A_file_that_became_another_member_s_while_the_save_was_asking_is_refused_as_well()
    {
        await Open("bas");
        ModuleDefinition Added(ProjectDefinition project, string name)
        {
            var module = new ModuleDefinition(project, name, ModuleKind.StandardModule);
            project.AddModule(module);
            module.UpdateCode($"'{name}\r\n");
            return module;
        }
        Pick("Theirs.bas");
        var theirs = Added(manager.LoadedProjects[1], "Theirs");
        (await service.SaveModule(theirs, saveAs: false)).Should().BeTrue();
        theirs.UpdateCode("'unsaved\r\n");
        var (mine, other) = (Added(manager.LoadedProjects[0], "Mine"), Added(manager.LoadedProjects[0], "Other"));
        questions.Clear();
        var before = Files();
        for (var i = 0; i < 4; i++) answers.Enqueue(MessageBoxResult.Yes);
        whileAsking = () =>
        {
            if (questions[^1].StartsWith("Str.Dialog.SharedFile.", StringComparison.Ordinal)) other.AbsolutePath = theirs.AbsolutePath;
        };

        var save = () => service.SaveModule(mine, saveAs: true);

        await save.Should().ThrowAsync<MemberOverAnotherRefusal>();
        questions.Should().Contain(question => question.StartsWith("Str.Dialog.SharedFile.")).And.EndWith("Mine over Theirs.bas of Other");
        Files().Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task Automation_gets_the_refusal_and_no_box()
    {
        var project = await OpenAlone();
        var module = project.Modules.Single(m => m.Name == "Module1");
        Pick("Module2.bas");
        answers.Enqueue(MessageBoxResult.Yes);

        var save = () => service.SaveModule(module, saveAs: true, interactive: false);

        (await save.Should().ThrowAsync<MemberOverAnotherRefusal>()).Which.Message.Should().Contain("Module2.bas").And.Contain("the file of Module2");
        questions.Should().NotContain(question => question.Contains(" over "));
    }

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    [Fact(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    public async Task Irregular5974_Unreadable_shared_file_requires_overwrite_consent()
    {
        await Open("bas");
        Edit(0, "edit");
        answers.Enqueue(MessageBoxResult.No);
        await using var fifo = await UnixFifo.Create(path);
        await fifo.Run(async () =>
        {
            (await Save(0)).Should().BeFalse();
            questions.Should().Contain(question => question.StartsWith("Str.Dialog.SharedFile.DiskChanged"));
            Code(1).Should().Contain("'original");
        });
        manager.CurrentGroup!.Name.Should().Be("Together");
        manager.LoadedProjects.Select(project => project.Name).Should().Equal("P1", "P2");
        manager.StartupProject.Should().BeSameAs(manager.LoadedProjects[1]);
        manager.CurrentGroup.AbsolutePath.Should().Be(Path.Join(root, "Together.vbg"));
    }

    [Theory, MemberData(nameof(EachCopy))]
    public async Task Group_save_writes_only_the_changed_copy(string extension, int edited)
    {
        await Open(extension);
        Edit(edited, "edit");
        var written = new List<object>();
        using var saved = events.Subscribe<HexIDE.Events.DocumentSavedEvent>(e => written.Add((object?)e.Form ?? e.Module!));
        answers.Enqueue(MessageBoxResult.No);
        await service.SaveAllProjects(false);
        File.ReadAllText(path).Should().Contain("'edit");
        Code(1 - edited).Should().Contain("'original");
        written.Should().ContainSingle().Which.Should().BeSameAs(copies[edited]);
        Dirty(0).Should().BeFalse();
        Dirty(1).Should().BeFalse();
        GroupIntact();
    }

    [Theory, MemberData(nameof(EachAnswer))]
    public async Task Update_answer_controls_the_other_copy(string extension, bool update)
    {
        await Open(extension);
        Edit(0, "edit");
        answers.Enqueue(update ? MessageBoxResult.Yes : MessageBoxResult.No);
        (await Save(0)).Should().BeTrue();
        Code(1).Should().Contain(update ? "'edit" : "'original");
        questions.Should().ContainSingle(q => q.StartsWith("Str.Dialog.SharedFile.Update", StringComparison.Ordinal));
        Dirty(1).Should().BeFalse();
        if (update)
        {
            questions.Clear();
            Edit(1, "another edit");
            answers.Enqueue(MessageBoxResult.No);
            await Save(1);
            questions.Should().NotContain(q => q.StartsWith("Str.Dialog.SharedFile.DiskChanged", StringComparison.Ordinal));
        }
        GroupIntact();
    }

    [Theory, MemberData(nameof(EachAnswer))]
    public async Task Updating_a_dirty_copy_requires_its_own_consent(string extension, bool discard)
    {
        await Open(extension);
        Edit(0, "first");
        Edit(1, "second");
        answers.Enqueue(MessageBoxResult.Yes);
        answers.Enqueue(discard ? MessageBoxResult.Yes : MessageBoxResult.No);
        await Save(0);
        questions.Should().ContainSingle(q => q.StartsWith("Str.Dialog.SharedFile.DiscardChanges", StringComparison.Ordinal));
        Code(1).Should().Contain(discard ? "'first" : "'second");
        Dirty(1).Should().Be(!discard);
        File.ReadAllText(path).Should().Contain("'first");
    }

    [Theory, MemberData(nameof(EachAnswer))]
    public async Task Stale_copy_save_requires_overwrite_consent(string extension, bool overwrite)
    {
        await Open(extension);
        Edit(0, "first");
        answers.Enqueue(MessageBoxResult.No);
        await Save(0);
        Edit(1, "second");
        questions.Clear();
        answers.Enqueue(overwrite ? MessageBoxResult.Yes : MessageBoxResult.No);
        answers.Enqueue(MessageBoxResult.No);
        (await Save(1)).Should().Be(overwrite);
        File.ReadAllText(path).Should().Contain(overwrite ? "'second" : "'first");
        questions.Should().ContainSingle(q => q.StartsWith("Str.Dialog.SharedFile.DiskChanged", StringComparison.Ordinal));
        Dirty(1).Should().Be(!overwrite);
    }

    private int AskedAboutTheDisk => questions.Count(q => q.StartsWith("Str.Dialog.SharedFile.DiskChanged", StringComparison.Ordinal));

    // The answer is about the version the question was asked about, and not about one that came while it was open.
    [Theory, MemberData(nameof(EachAnswer))]
    public async Task A_shared_file_that_changes_while_its_question_is_open_is_asked_about_again(string extension, bool overwrite)
    {
        await Open(extension);
        Edit(0, "mine");
        File.AppendAllText(path, "'theirs, first\r\n");
        whileAsking = () =>
        {
            if (AskedAboutTheDisk == 1 && !File.ReadAllText(path).Contains("second")) File.AppendAllText(path, "'theirs, second\r\n");
        };
        answers.Enqueue(MessageBoxResult.Yes);
        answers.Enqueue(overwrite ? MessageBoxResult.Yes : MessageBoxResult.No);
        answers.Enqueue(MessageBoxResult.No);   // the other project's copy

        (await Save(0)).Should().Be(overwrite);

        AskedAboutTheDisk.Should().Be(2);
        var text = File.ReadAllText(path);
        if (overwrite) text.Should().Contain("'mine").And.NotContain("theirs");
        else text.Should().Contain("'theirs, second").And.NotContain("'mine");
        Dirty(0).Should().Be(!overwrite);
    }

    // One it can't read counts as changed each time it looks, and the save mustn't ask for ever.
    [WindowsOnlyFact]
    public async Task A_shared_file_that_cant_be_read_is_asked_about_once()
    {
        await Open("bas");
        Edit(0, "mine");
        answers.Enqueue(MessageBoxResult.Yes);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var save = () => Save(0);
            await save.Should().ThrowAsync<IOException>("it can't be looked at before it's replaced, and that is said");
        }

        AskedAboutTheDisk.Should().Be(1);
        File.ReadAllText(path).Should().Contain("'original");
        Dirty(0).Should().BeTrue();
    }

    public static TheoryData<string, int> EachChoice => new()
    {
        { "bas", -1 }, { "bas", 0 }, { "bas", 1 },
        { "cls", -1 }, { "cls", 0 }, { "cls", 1 },
        { "frm", -1 }, { "frm", 0 }, { "frm", 1 }
    };

    [Theory, MemberData(nameof(EachChoice))]
    public async Task Group_save_selects_one_modified_copy_or_cancels_that_file(string extension, int choice)
    {
        var cancel = choice < 0;
        await Open(extension);
        Edit(0, "first");
        Edit(1, "second");
        var original = File.ReadAllBytes(path);
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            var vm = call.Arg<SaveChangesViewModel>();
            vm.ChangedFiles.Select(f => f.Name).Should().Equal("Shared." + extension + " (P1)", "Shared." + extension + " (P2)");
            vm.SelectedFiles.Clear();
            vm.SelectedFiles.Add(vm.ChangedFiles[cancel ? 0 : choice]);
            if (cancel) vm.Cancel(); else vm.Yes();
            return !cancel;
        });
        answers.Enqueue(MessageBoxResult.No);
        manager.LoadedProjects[1].Description = "saved too";
        await service.SaveAllProjects(false);
        questions.Should().ContainSingle(q => q.StartsWith("Str.Dialog.SharedFile.MultipleModified", StringComparison.Ordinal));
        if (cancel) File.ReadAllBytes(path).Should().Equal(original);
        else File.ReadAllText(path).Should().Contain(choice == 0 ? "'first" : "'second")
            .And.NotContain(choice == 0 ? "'second" : "'first");
        Code(1).Should().Contain("'second");
        File.ReadAllText(manager.LoadedProjects[1].AbsolutePath!).Should().Contain("saved too");
        GroupIntact();
    }

    [Theory]
    [InlineData("bas"), InlineData("cls"), InlineData("frm")]
    public async Task Selecting_both_copies_warns_again_without_writing(string extension)
    {
        await Open(extension);
        Edit(0, "first");
        Edit(1, "second");
        var original = File.ReadAllBytes(path);
        var shown = 0;
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            File.ReadAllBytes(path).Should().Equal(original);
            var vm = call.Arg<SaveChangesViewModel>();
            vm.SelectedFiles.Clear();
            foreach (var row in vm.ChangedFiles) vm.SelectedFiles.Add(row);
            if (++shown == 1) { vm.Yes(); return true; }
            vm.Cancel(); return false;
        });
        await service.SaveAllProjects(false);
        shown.Should().Be(2);
        questions.Count(q => q.StartsWith("Str.Dialog.SharedFile.MultipleModified", StringComparison.Ordinal)).Should().Be(2);
        File.ReadAllBytes(path).Should().Equal(original);
    }

    [Theory]
    [InlineData("bas"), InlineData("cls"), InlineData("frm")]
    public async Task Unchanged_shared_copies_do_not_write_over_external_content(string extension)
    {
        await Open(extension);
        File.AppendAllText(path, "'outside\r\n");
        var original = File.ReadAllBytes(path);
        await service.SaveAllProjects(false);
        File.ReadAllBytes(path).Should().Equal(original);
        questions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("bas"), InlineData("cls"), InlineData("frm")]
    public async Task Automation_refuses_before_writing_when_an_update_question_is_due(string extension)
    {
        await Open(extension);
        Edit(0, "edit");
        var original = File.ReadAllBytes(path);
        Func<Task> save = () => Save(0, interactive: false);
        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("*shared*updat*consent*");
        File.ReadAllBytes(path).Should().Equal(original);
        questions.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("bas"), InlineData("cls"), InlineData("frm")]
    public async Task Update_refreshes_open_editors_and_preserves_a_declined_unsaved_buffer(string extension)
    {
        await Open(extension);
        using var first = ExternalFormChangeTests.Editor(service, events);
        using var second = ExternalFormChangeTests.Editor(service, events);
        if (copies[0] is FormDefinition form)
        {
            first.Initialize(form);
            second.Initialize((FormDefinition)copies[1]);
        }
        else
        {
            first.Initialize((ModuleDefinition)copies[0]);
            second.Initialize((ModuleDefinition)copies[1]);
        }
        documents.OpenDocuments.Returns(new BaseEditorWindowViewModel[] { first, second });
        first.Document.Text += "'first buffer edit\r\n";
        second.Document.Text += "'second buffer edit\r\n";
        answers.Enqueue(MessageBoxResult.Yes);
        answers.Enqueue(MessageBoxResult.No);
        await Save(0);
        questions.Should().Contain(q => q.StartsWith("Str.Dialog.SharedFile.DiscardChanges", StringComparison.Ordinal));
        second.BufferBody.Should().Contain("'second buffer edit").And.NotContain("'first buffer edit");
        questions.Clear();
        answers.Enqueue(MessageBoxResult.Yes);
        answers.Enqueue(MessageBoxResult.Yes);
        await Save(0);
        second.BufferBody.Should().Be(first.BufferBody);
        events.Publish(new HexIDE.Events.ApplyAllUnsavedChangesEvent());
        Code(1).Should().Be(Code(0));
        Dirty(1).Should().BeFalse();
        GroupIntact();
    }


    [Fact]
    public async Task Saving_one_project_does_not_ask_about_an_unchanged_shared_copy()
    {
        await Open("bas");
        File.WriteAllText(path, "Attribute VB_Name = \"Shared\"\r\n' changed on disk\r\n");
        var original = File.ReadAllBytes(path);
        Dirty(0).Should().BeFalse();

        await service.SaveProject(manager.LoadedProjects[0], false);

        questions.Should().BeEmpty();
        File.ReadAllBytes(path).Should().Equal(original);
        GroupIntact();
    }

    [Theory, MemberData(nameof(EachCopy))]
    public async Task Saving_one_project_offers_to_update_the_other_project(string extension, int saved)
    {
        await Open(extension);
        Edit(saved, "project edit");
        answers.Enqueue(MessageBoxResult.Yes);
        await service.SaveProject(manager.LoadedProjects[saved], false);
        File.ReadAllText(path).Should().Contain("'project edit");
        Code(1 - saved).Should().Be(Code(saved));
        questions.Should().ContainSingle(q => q.StartsWith("Str.Dialog.SharedFile.Update", StringComparison.Ordinal));
        GroupIntact();
    }

    [Theory]
    [InlineData("bas"), InlineData("cls"), InlineData("frm")]
    public async Task Saving_to_a_directory_also_offers_the_shared_file_update(string extension)
    {
        await Open(extension);
        Edit(0, "directory edit");
        answers.Enqueue(MessageBoxResult.Yes); // Existing output files.
        answers.Enqueue(MessageBoxResult.Yes); // Update the other copy.
        await service.SaveProjectToDirectory(manager.LoadedProjects[0], root);
        File.ReadAllText(path).Should().Contain("'directory edit");
        Code(1).Should().Be(Code(0));
        questions.Should().ContainSingle(q => q.StartsWith("Str.Dialog.SharedFile.Update", StringComparison.Ordinal));
    }

    [Theory, MemberData(nameof(EachAnswer))]
    public async Task Declined_shared_save_cancels_project_unload(string extension, bool wholeGroup)
    {
        await Open(extension);
        Edit(0, "first");
        answers.Enqueue(MessageBoxResult.No);
        await Save(0);
        Edit(1, "second");
        questions.Clear();
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            call.Arg<SaveChangesViewModel>().Yes();
            return true;
        });
        answers.Enqueue(MessageBoxResult.No);
        Func<Task> close = () => wholeGroup ? service.UnloadAllProjects()
            : service.UnloadProject(manager.LoadedProjects[1]);

        await close.Should().ThrowAsync<OperationCanceledException>();

        File.ReadAllText(path).Should().Contain("'first");
        Code(1).Should().Contain("'second");
        Dirty(1).Should().BeTrue();
        questions.Should().ContainSingle(q => q.StartsWith("Str.Dialog.SharedFile.DiskChanged", StringComparison.Ordinal));
        GroupIntact();
    }

    [Theory, MemberData(nameof(EachAnswer))]
    public async Task Unresolved_shared_choice_cancels_group_unload(string extension, bool cancel)
    {
        await Open(extension);
        Edit(0, "first");
        Edit(1, "second");
        var original = File.ReadAllBytes(path);
        manager.LoadedProjects[0].Description = "saved before cancelling close";
        windows.ShowDialog(Arg.Any<SaveChangesViewModel>()).Returns(call =>
        {
            var vm = call.Arg<SaveChangesViewModel>();
            if (vm.ChangedFiles[0].Name.EndsWith(" (P1)", StringComparison.Ordinal))
            {
                if (cancel)
                {
                    vm.Cancel();
                    return false;
                }
                vm.SelectedFiles.Clear();
                vm.SelectedFiles.Add(vm.ChangedFiles[0]);
            }
            vm.Yes();
            return true;
        });
        answers.Enqueue(MessageBoxResult.No); // Keep the other project's unsaved copy after a chosen write.
        Func<Task> close = () => service.UnloadAllProjects();

        await close.Should().ThrowAsync<OperationCanceledException>();

        if (cancel) File.ReadAllBytes(path).Should().Equal(original);
        else File.ReadAllText(path).Should().Contain("'first").And.NotContain("'second");
        Code(0).Should().Contain("'first");
        Code(1).Should().Contain("'second");
        File.ReadAllText(manager.LoadedProjects[0].AbsolutePath!).Should().Contain("saved before cancelling close");
        GroupIntact();
    }


    // This result already passes on main: the old loop writes the last project's copy last.
    [Theory]
    [InlineData("bas"), InlineData("cls"), InlineData("frm")]
    public async Task Last_project_edit_is_retained_as_a_regression_guard(string extension)
    {
        await Open(extension);
        Edit(1, "last project edit");
        answers.Enqueue(MessageBoxResult.No);
        await service.SaveAllProjects(false);
        File.ReadAllText(path).Should().Contain("'last project edit");
    }

}
