using System.IO;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A member's file read again after another program changed it: every project's copy of it (#8741), and the name in it (#8587).
/// The watcher is handed the changed paths, so nothing here waits for the file system.
/// </summary>
public sealed class ReloadedCopiesAndNamesTests : IDisposable
{
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-reload-");
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly EventBus events = new();
    private readonly IDocumentDockService documents = Substitute.For<IDocumentDockService>();
    private readonly FileBaselineStore known = new();
    private readonly OutsideSaveConsent outsideSaves = new();
    private readonly ProjectManager manager;
    private readonly ProjectService service;
    private readonly FileWatcherService watcher;
    private readonly HeaderRefresher headers;
    private readonly BreakpointService breakpoints = new();
    private readonly BookmarkService bookmarks = new();
    private readonly UserSidecarService sidecar;
    private readonly List<string> boxes = [];
    private readonly Queue<MessageBoxResult> answers = new();
    private readonly List<string[]> conflicts = [];
    private bool reloadConflicts;
    private bool leaveUndecided;         // Cancel, Escape or the X
    private TaskCompletionSource? held;   // keeps a conflict question open until it's set
    private bool boxFails;
    private bool watches;   // has the watcher know each project's files, and follow their folders

    public ReloadedCopiesAndNamesTests()
    {
        manager = new ProjectManager(Substitute.For<IEditorService>(), events);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() + " {0} {1} {2}");
        strings.GetString("Str.StatusBar.FileReloaded").Returns("Reloaded {0}");
        strings.GetString("Str.Dialog.SharedFile.Update").Returns("Str.Dialog.SharedFile.Update {0} {1}");
        strings.GetString("Str.Dialog.SharedFile.DiskChanged").Returns("Str.Dialog.SharedFile.DiskChanged {0} {1}");
        strings.GetString("Str.Naming.Msg.DocumentNameTaken").Returns("Str.Naming.Msg.DocumentNameTaken {0}");
        strings.GetString("Str.Naming.Msg.NotAVb6Name").Returns("Str.Naming.Msg.NotAVb6Name {0}");
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(),
            Arg.Any<MessageBoxIcon>(), Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            boxes.Add(call.ArgAt<string>(0));
            if (boxFails) throw new InvalidOperationException("no window to show it over");
            return call.Arg<MessageBoxButtons>() == MessageBoxButtons.YesNo && answers.Count > 0
                ? answers.Dequeue() : MessageBoxResult.No;
        });
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(async call =>
        {
            var question = call.Arg<FileConflictViewModel>();
            conflicts.Add([.. question.Files.Select(file => file.Name)]);
            if (held is { } open) await open.Task;
            if (leaveUndecided) return false;
            if (reloadConflicts) question.ReloadAll(); else question.KeepAll();
            return true;
        });
        // The real one: a rename reaches a module's own text through it.
        headers = new HeaderRefresher(events, documents, breakpoints, bookmarks);
        sidecar = new UserSidecarService(bookmarks, breakpoints, manager);
        service = new ProjectService(() => throw new InvalidOperationException(), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            sidecar, known, strings, headers,
            InBoxRegistry.Create(), documents: documents, outsideSaves: outsideSaves);
        // Off, so it watches no folder: each test hands it the files that changed.
        var settings = Substitute.For<ISettingsService>();
        settings.ReloadFilesChangedOutsideIde.Returns(_ => watches);
        var clock = Substitute.For<HexIDE.IDE.IClock>();
        clock.UtcNow.Returns(_ => DateTime.UtcNow);
        watcher = new FileWatcherService(manager, documents, Substitute.For<IProjectRunnerService>(), settings, known, service,
            events, windows, Substitute.For<IStatusBarService>(), strings, clock, headers);
    }

    public void Dispose()
    {
        watcher.Dispose();
        headers.Dispose();
        DirectoryCleanup.DeleteWhenReleased(root);
    }

    // ── The files ───────────────────────────────────────────

    private static string Source(string extension, string name, string code) => (extension switch
    {
        "frm" => $"VERSION 5.00\r\nBegin VB.Form {name} \r\n   Caption         =   \"x\"\r\n   ClientHeight    =   1500\r\n   ClientWidth     =   3000\r\nEnd\r\n",
        "ctl" => $"VERSION 5.00\r\nBegin VB.UserControl {name} \r\n   ClientHeight    =   1500\r\n   ClientWidth     =   3000\r\nEnd\r\n",
        "cls" => "VERSION 1.0 CLASS\r\nBEGIN\r\n  MultiUse = -1  'True\r\nEND\r\n",
        _ => "",
    }) + $"Attribute VB_Name = \"{name}\"\r\n{code}\r\n";

    private static string Line(string extension, string name, string file) => extension switch
    {
        "frm" => $"Form={file}",
        "ctl" => $"UserControl={file}",
        "cls" => $"Class={name}; {file}",
        _ => $"Module={name}; {file}",
    };

    private string Shared(string extension) => Path.Join(root, "Shared." + extension);

    /// <summary>Two projects of a group that share one file, as in <see cref="SharedFileSaveTests"/>.</summary>
    private async Task<object[]> OpenShared(string extension, string? alsoInP1 = null, bool spelledOtherwise = false)
    {
        if (alsoInP1 is not null) File.WriteAllText(FileOf(alsoInP1, "bas"), Source("bas", alsoInP1, "'original"));
        File.WriteAllText(Shared(extension), Source(extension, "Shared", "'original"));
        foreach (var name in new[] { "P1", "P2" })
        {
            Directory.CreateDirectory(Path.Join(root, name));
            File.WriteAllText(Path.Join(root, name, name + ".vbp"),
                $"Type=Exe\r\n{Line(extension, "Shared", (spelledOtherwise && name == "P2" ? "..\\SHARED." : "..\\Shared.") + extension)}\r\n"
                + (alsoInP1 is not null && name == "P1" ? Line("bas", alsoInP1, $"..\\{alsoInP1}.bas") + "\r\n" : "")
                + $"Name=\"{name}\"\r\n");
        }
        File.WriteAllText(Path.Join(root, "Together.vbg"),
            "VBGROUP 5.0\r\nProject=P1\\P1.vbp\r\nStartupProject=P2\\P2.vbp\r\n");
        await service.OpenProject(Path.Join(root, "Together.vbg"));
        foreach (var project in manager.LoadedProjects)
            outsideSaves.Grant(project.AbsolutePath!, Shared(extension));
        boxes.Clear();
        var copies = manager.LoadedProjects.Select(p => p.Forms.Cast<object>().Concat(p.Modules).First()).ToArray();
        copies.Should().HaveCount(2);
        return copies;
    }

    /// <summary>One project with a module of each name, <c>One.bas</c> named <c>One</c> and so on.</summary>
    private async Task<ProjectDefinition> Open(params (string Name, string Extension)[] members)
    {
        var lines = "";
        foreach (var (name, extension) in members)
        {
            File.WriteAllText(FileOf(name, extension), Source(extension, name, "'original"));
            lines += Line(extension, name, $"{name}.{extension}") + "\r\n";
        }
        File.WriteAllText(ProjectFile, $"Type=Exe\r\n{lines}Name=\"P\"\r\n");
        await service.OpenProject(ProjectFile);
        boxes.Clear();
        return manager.LoadedProjects.Single();
    }

    private string ProjectFile => Path.Join(root, "P.vbp");
    private string FileOf(string name, string extension) => Path.Join(root, $"{name}.{extension}");

    private void Outside(string path, string text) => File.WriteAllText(path, text);

    /// <summary>Has the watcher take <paramref name="changed"/>, as it does once things settle, and waits until it's done.</summary>
    private Task Changed(params string[] changed)
    {
        watcher.ProcessBatch(changed);
        return Settle();
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 20; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    private static string Code(object member) => member is FormDefinition form ? form.Code : ((ModuleDefinition)member).Code;
    private bool Dirty(object member) => member is FormDefinition form
        ? service.HasUnsavedChanges(form) : service.HasUnsavedChanges((ModuleDefinition)member);
    private static void Edit(object member, string line)
    {
        if (member is FormDefinition form) form.UpdateCode(form.Code + line + "\r\n");
        else ((ModuleDefinition)member).UpdateCode(((ModuleDefinition)member).Code + line + "\r\n");
    }
    private Task<bool> Save(object member) => member is FormDefinition form
        ? service.SaveForm(form, false) : service.SaveModule((ModuleDefinition)member, false);

    private static ModuleDefinition Module(ProjectDefinition project, string file) =>
        project.Modules.Single(module => Path.GetFileName(module.AbsolutePath) == file);

    private string NameInFile(string path) => File.ReadLines(path)
        .Single(line => line.StartsWith("Attribute VB_Name", StringComparison.Ordinal)).Split('"')[1];

    // ── Every copy (#8741) ──────────────────────────────────

    public static TheoryData<string> Kinds => ["bas", "cls", "ctl", "frm"];
    public static TheoryData<string> NamedModules => ["bas", "cls", "ctl"];

    [AvaloniaTheory]
    [MemberData(nameof(Kinds))]
    public async Task Each_projects_copy_takes_an_outside_change(string extension)
    {
        var copies = await OpenShared(extension);

        Outside(Shared(extension), Source(extension, "Shared", "'theirs"));
        await Changed(Shared(extension));

        copies.Should().OnlyContain(copy => Code(copy).Contains("'theirs"));
        copies.Should().OnlyContain(copy => !Dirty(copy));
        conflicts.Should().BeEmpty("neither project had anything unsaved");
    }

    public static bool NamesIgnoreCase => !OperatingSystem.IsLinux();

    // The table of companions took the second spelling for another file, so each copy was asked about at every change (#8931).
    [AvaloniaTheory(Skip = "Two files on Linux", SkipUnless = nameof(NamesIgnoreCase))]
    [MemberData(nameof(Kinds))]
    public async Task Copies_whose_projects_spell_the_file_differently_take_an_outside_change(string extension)
    {
        watches = true;
        var copies = await OpenShared(extension, spelledOtherwise: true);

        Outside(Shared(extension), Source(extension, "Shared", "'theirs"));
        await Changed(Shared(extension));

        conflicts.Should().BeEmpty("neither project had anything unsaved");
        copies.Should().OnlyContain(copy => Code(copy).Contains("'theirs"));
        copies.Should().OnlyContain(copy => !Dirty(copy));
    }

    [AvaloniaTheory]
    [MemberData(nameof(Kinds))]
    public async Task A_copy_that_took_the_change_is_saved_without_the_overwrite_question(string extension)
    {
        var copies = await OpenShared(extension);
        Outside(Shared(extension), Source(extension, "Shared", "'theirs"));
        await Changed(Shared(extension));

        Edit(copies[1], "'mine");
        (await Save(copies[1])).Should().BeTrue();

        boxes.Should().NotContain(box => box.StartsWith("Str.Dialog.SharedFile.DiskChanged"));
        File.ReadAllText(Shared(extension)).Should().Contain("'theirs").And.Contain("'mine");
    }

    [AvaloniaTheory]
    [InlineData("bas", 0), InlineData("bas", 1), InlineData("cls", 1), InlineData("ctl", 0), InlineData("ctl", 1), InlineData("frm", 0), InlineData("frm", 1)]
    public async Task Only_the_copy_with_unsaved_changes_is_asked_about(string extension, int edited)
    {
        var copies = await OpenShared(extension);
        Edit(copies[edited], "'mine");

        Outside(Shared(extension), Source(extension, "Shared", "'theirs"));
        await Changed(Shared(extension));

        Code(copies[1 - edited]).Should().Contain("'theirs");
        Code(copies[edited]).Should().Contain("'mine").And.NotContain("'theirs");
        conflicts.Should().ContainSingle().Which.Should().Equal($"Shared (P{edited + 1})");
        // Kept, so a save still asks before it writes over what the other program wrote.
        (await Save(copies[edited])).Should().BeFalse();
        boxes.Should().ContainSingle(box => box.StartsWith("Str.Dialog.SharedFile.DiskChanged"));
        File.ReadAllText(Shared(extension)).Should().Contain("'theirs").And.NotContain("'mine");
    }

    [AvaloniaTheory]
    [MemberData(nameof(Kinds))]
    public async Task Two_edited_copies_are_asked_about_together_and_Reload_takes_both(string extension)
    {
        var copies = await OpenShared(extension);
        Edit(copies[0], "'first");
        Edit(copies[1], "'second");
        reloadConflicts = true;

        Outside(Shared(extension), Source(extension, "Shared", "'theirs"));
        await Changed(Shared(extension));

        conflicts.Should().ContainSingle().Which.Should().Equal("Shared (P1)", "Shared (P2)");
        copies.Should().OnlyContain(copy => Code(copy).Contains("'theirs") && !Code(copy).Contains("'first") && !Code(copy).Contains("'second"));
        copies.Should().OnlyContain(copy => !Dirty(copy));
    }

    // Its text is in no file any more, so it isn't replaced without a question, though it isn't unsaved either.
    [AvaloniaTheory]
    [MemberData(nameof(Kinds))]
    public async Task A_copy_kept_back_from_an_update_is_asked_about(string extension)
    {
        var copies = await OpenShared(extension);
        Edit(copies[0], "'saved by P1");
        answers.Enqueue(MessageBoxResult.No);   // to updating P2's copy
        (await Save(copies[0])).Should().BeTrue();

        Outside(Shared(extension), Source(extension, "Shared", "'theirs"));
        await Changed(Shared(extension));

        Code(copies[0]).Should().Contain("'theirs");
        Code(copies[1]).Should().NotContain("'theirs");
        conflicts.Should().ContainSingle().Which.Should().Equal("Shared (P2)");
    }

    [AvaloniaTheory]
    [InlineData(false, false), InlineData(false, true), InlineData(true, false), InlineData(true, true)]
    public async Task A_change_while_the_question_is_open_is_asked_about_next(bool changesAgain, bool bothEdited)
    {
        var copies = await OpenShared("bas");
        Edit(copies[0], "'mine");
        if (bothEdited) Edit(copies[1], "'mine too");
        held = new TaskCompletionSource();
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs"));
        await Changed(Shared("bas"));

        if (changesAgain) Outside(Shared("bas"), Source("bas", "Shared", "'theirs again"));
        await Changed(Shared("bas"));   // the same version, or the newer one
        held.SetResult();               // Keep My Changes
        held = null;
        await Settle();

        string[] about = bothEdited ? ["Shared (P1)", "Shared (P2)"] : ["Shared (P1)"];
        conflicts.Should().HaveCount(changesAgain ? 2 : 1).And.OnlyContain(names => names.SequenceEqual(about));
        Code(copies[0]).Should().Contain("'mine");
        Code(copies[1]).Should().Contain(bothEdited ? "'mine too" : changesAgain ? "'theirs again" : "'theirs");

        // What's known is right again, so the next change is taken by a copy that has nothing unsaved.
        conflicts.Clear();
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs at last"));
        await Changed(Shared("bas"));
        conflicts.Should().ContainSingle().Which.Should().Equal(about);
        if (!bothEdited) Code(copies[1]).Should().Contain("'theirs at last");
    }

    // Once a question about one copy has been answered, a save of it asks about the version on disk and no other.
    [AvaloniaTheory]
    [InlineData(true), InlineData(false)]
    public async Task Reload_of_one_copy_leaves_the_others_question_open(bool firstReloads)
    {
        var copies = await OpenShared("bas");
        Edit(copies[0], "'mine");
        held = new TaskCompletionSource();
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs"));
        await Changed(Shared("bas"));
        Edit(copies[1], "'mine too");
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs again"));
        await Changed(Shared("bas"));

        reloadConflicts = firstReloads;   // P1 alone is asked about first
        var first = held;
        held = new TaskCompletionSource();
        first.SetResult();
        await Settle();
        conflicts.Should().HaveCount(2);
        conflicts[0].Should().Equal("Shared (P1)");
        conflicts[1].Should().Equal(firstReloads ? ["Shared (P2)"] : ["Shared (P1)", "Shared (P2)"]);
        reloadConflicts = !firstReloads;
        held.SetResult();
        held = null;
        await Settle();

        Code(copies[0]).Should().Contain("'theirs again");
        if (firstReloads) Code(copies[1]).Should().Contain("'mine too"); else Code(copies[1]).Should().Contain("'theirs again");
        Dirty(copies[0]).Should().BeFalse();
        Dirty(copies[1]).Should().Be(firstReloads);
        conflicts.Should().HaveCount(2);
    }

    // The save wrote a version of its own, so the Keep that comes after it doesn't make the earlier one the known one again.
    [AvaloniaTheory]
    [InlineData(true), InlineData(false)]
    public async Task Keep_after_a_save_leaves_the_saved_version_known(bool shared)
    {
        var copies = shared ? await OpenShared("bas") : [(await Open(("Shared", "bas"))).Modules[0]];
        var member = (ModuleDefinition)copies[0];
        Edit(member, "'mine");
        var question = held = new TaskCompletionSource();
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs"));
        await Changed(Shared("bas"));
        held = null;                                // the save's own question is answered at once
        answers.Enqueue(MessageBoxResult.Yes);      // where it's shared: overwrite, and don't update P2's copy
        (await Save(member)).Should().BeTrue();
        question.SetResult();                       // Keep My Changes, about a version that's gone
        await Settle();
        conflicts.Clear();
        boxes.Clear();

        if (shared)
        {
            // The watcher hears of the save again. No left P2's copy as it was, and it's in no file any more.
            await Changed(Shared("bas"));
            Code(copies[1]).Should().Contain("'theirs").And.NotContain("'mine");
            conflicts.Should().BeEmpty();
        }

        Edit(member, "'more of mine");
        (await Save(member)).Should().BeTrue();

        conflicts.Should().BeEmpty("nobody else has written the file since the save");
        boxes.Should().NotContain(box => box.StartsWith("Str.Dialog.SharedFile.DiskChanged"));
        File.ReadAllText(Shared("bas")).Should().Contain("'more of mine");
    }

    // Neither choice (#8635). The version doesn't bring its question back, a save of either copy asks, and the next version is new.
    [AvaloniaTheory]
    [InlineData(true), InlineData(false)]
    public async Task Copies_left_undecided_are_not_asked_about_again_until_a_save_or_another_version(bool bothEdited)
    {
        var copies = await OpenShared("bas");
        Edit(copies[1], "'mine");
        if (bothEdited) Edit(copies[0], "'mine too");
        string[] about = bothEdited ? ["Shared (P1)", "Shared (P2)"] : ["Shared (P2)"];
        leaveUndecided = true;
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs"));

        await Changed(Shared("bas"));
        await Changed(Shared("bas"));

        conflicts.Should().ContainSingle().Which.Should().Equal(about);
        Code(copies[1]).Should().Contain("'mine");
        (await Save(copies[1])).Should().BeFalse("No to overwriting it");
        boxes.Should().ContainSingle().Which.Should().StartWith("Str.Dialog.SharedFile.DiskChanged");
        File.ReadAllText(Shared("bas")).Should().Contain("'theirs");

        conflicts.Clear();
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs again"));
        await Changed(Shared("bas"));
        conflicts.Should().ContainSingle().Which.Should().Equal(about);
    }

    // The answer was about a copy that has been read again since, so the version it was about is a change like any other.
    [AvaloniaTheory]
    [InlineData(true), InlineData(false)]
    public async Task An_answer_is_spent_once_the_copy_has_been_read_again(bool keep)
    {
        var copies = await OpenShared("bas");
        Edit(copies[0], "'mine");
        leaveUndecided = !keep;
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs"));
        await Changed(Shared("bas"));
        (leaveUndecided, reloadConflicts) = (false, true);
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs again"));
        await Changed(Shared("bas"));
        Code(copies[0]).Should().Contain("'theirs again");
        conflicts.Clear();

        Edit(copies[0], "'more of mine");
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs"));
        await Changed(Shared("bas"));

        conflicts.Should().ContainSingle().Which.Should().Equal("Shared (P1)");
    }

    // Keep was about their version while P1 still had the one before. P1 has written its own since, so theirs is a change again.
    [AvaloniaFact]
    public async Task An_answer_is_spent_when_the_copy_was_saved_before_it_was_given()
    {
        var copies = await OpenShared("bas");
        Edit(copies[0], "'mine");
        var question = held = new TaskCompletionSource();
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs"));
        await Changed(Shared("bas"));
        held = null;
        answers.Enqueue(MessageBoxResult.Yes);   // overwrite, and don't update P2's copy
        (await Save(copies[0])).Should().BeTrue();
        question.SetResult();
        await Settle();
        conflicts.Clear();

        Edit(copies[0], "'more of mine");
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs"));
        await Changed(Shared("bas"));

        conflicts.Should().ContainSingle().Which.Should().Equal("Shared (P1)");
    }

    // A dialog that opens halfway has the rest wait (#8579). By then P1 has read the file, so it's no change any more, and only
    // what was found before says that P2 is still to be asked about.
    [AvaloniaTheory]
    [InlineData(true), InlineData(false)]
    public async Task A_question_found_before_an_edit_had_the_rest_wait_is_asked_after_it(bool restIsStillChanged)
    {
        var copies = await OpenShared("bas", alsoInP1: "Own");
        var own = manager.LoadedProjects[0].Modules[1];
        Edit(copies[1], "'mine");
        windows.IsNativeDialogOpen.Returns(_ => Code(copies[0]).Contains("'theirs"));
        Outside(Shared("bas"), Source("bas", "Shared", "'theirs"));
        Outside(FileOf("Own", "bas"), Source("bas", "Own", "'theirs"));

        await Changed(Shared("bas"), FileOf("Own", "bas"));
        conflicts.Should().BeEmpty("a dialog is open");
        Code(own).Should().Contain("'original");

        windows.IsNativeDialogOpen.Returns(false);
        if (!restIsStillChanged) Outside(FileOf("Own", "bas"), Source("bas", "Own", "'original"));
        await Changed(Shared("bas"), FileOf("Own", "bas"));

        conflicts.Should().ContainSingle().Which.Should().Equal("Shared (P2)");
        Code(copies[1]).Should().Contain("'mine");
        Code(own).Should().Contain(restIsStillChanged ? "'theirs" : "'original");
    }

    // An edit that began while the first copy was read may show in nothing yet.
    [AvaloniaFact]
    public async Task A_copy_is_asked_about_when_an_edit_began_since_the_one_before()
    {
        var copies = await OpenShared("bas");
        windows.IsNativeDialogOpen.Returns(_ => Code(copies[0]).Contains("'theirs"));

        Outside(Shared("bas"), Source("bas", "Shared", "'theirs"));
        await Changed(Shared("bas"));

        conflicts.Should().ContainSingle().Which.Should().Equal("Shared (P2)");
        Code(copies[1]).Should().Contain("'original");
    }

    [AvaloniaFact]
    public async Task A_file_of_one_project_is_asked_about_by_its_name_alone()
    {
        var project = await Open(("One", "bas"));
        Edit(project.Modules[0], "'mine");

        Outside(FileOf("One", "bas"), Source("bas", "One", "'theirs"));
        await Changed(FileOf("One", "bas"));

        conflicts.Should().ContainSingle().Which.Should().Equal("One");
    }

    // ── The name in the file (#8587) ────────────────────────

    [AvaloniaTheory]
    [MemberData(nameof(NamedModules))]
    public async Task A_module_renamed_in_its_file_takes_that_name(string extension)
    {
        var project = await Open(("One", extension), ("Main", "bas"));
        var module = Module(project, $"One.{extension}");

        Outside(FileOf("One", extension), Source(extension, "Customer", "'original"));
        await Changed(FileOf("One", extension));

        module.Name.Should().Be("Customer");
        if (module.FormPart is { } designer) designer.Name.Should().Be("Customer");
        Dirty(module).Should().BeFalse("it holds what its file says");
        boxes.Should().BeEmpty();
        Edit(module, "'mine");
        (await Save(module)).Should().BeTrue();
        NameInFile(FileOf("One", extension)).Should().Be("Customer");
    }

    [AvaloniaTheory]
    [MemberData(nameof(NamedModules))]
    public async Task A_change_of_case_alone_is_taken(string extension)
    {
        var project = await Open(("one", extension));

        Outside(FileOf("one", extension), Source(extension, "One", "'original"));
        await Changed(FileOf("one", extension));

        project.Modules[0].Name.Should().Be("One");
        boxes.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData("bas", true), InlineData("bas", false), InlineData("cls", true), InlineData("cls", false), InlineData("ctl", true), InlineData("ctl", false)]
    public async Task An_unsaved_rename_is_asked_about_and_Reload_gives_the_files_name_back(string extension, bool reload)
    {
        var project = await Open(("One", extension));
        var module = project.Modules[0];
        ModuleRename.Apply(module, "Mine", events);
        reloadConflicts = reload;

        Outside(FileOf("One", extension), Source(extension, "One", "'theirs"));
        await Changed(FileOf("One", extension));

        conflicts.Should().ContainSingle();
        module.Name.Should().Be(reload ? "One" : "Mine");
        Dirty(module).Should().Be(!reload);
        Code(module).Contains("'theirs").Should().Be(reload);
    }

    [AvaloniaTheory]
    [InlineData("bas", "Two"), InlineData("cls", "two"), InlineData("ctl", "Two"), InlineData("bas", "Main"), InlineData("bas", "1st"), InlineData("cls", "a b")]
    public async Task A_name_the_project_cant_use_is_not_taken_and_counts_as_unsaved(string extension, string theirs)
    {
        var project = await Open(("One", extension), ("Two", "bas"), ("Main", "frm"));
        var module = Module(project, $"One.{extension}");

        Outside(FileOf("One", extension), Source(extension, theirs, "'theirs"));
        await Changed(FileOf("One", extension));

        module.Name.Should().Be("One");
        if (module.FormPart is { } designer) designer.Name.Should().Be("One");
        Code(module).Should().Contain("'theirs", "the rest of the file is taken all the same");
        Dirty(module).Should().BeTrue("a save would write another name than the file has");
        boxes.Should().ContainSingle().Which.Should().Contain($"One.{extension}").And.Contain(theirs);
        // Whoever saves it now has been told, and then nothing is unsaved.
        (await Save(module)).Should().BeTrue();
        NameInFile(FileOf("One", extension)).Should().Be("One");
        Dirty(module).Should().BeFalse();
    }

    // A commit can pass a name on. Whichever file is read first, all of them end up with their own.
    [AvaloniaTheory]
    [InlineData("bas", true), InlineData("bas", false), InlineData("ctl", true), InlineData("ctl", false)]
    public async Task A_name_passed_on_in_one_change_is_taken_whatever_the_order(string extension, bool forwards)
    {
        var project = await Open(("One", extension), ("Two", "cls"));
        Outside(FileOf("One", extension), Source(extension, "Two", "'original"));
        Outside(FileOf("Two", "cls"), Source("cls", "Three", "'original"));

        await Changed(forwards ? [FileOf("One", extension), FileOf("Two", "cls")] : [FileOf("Two", "cls"), FileOf("One", extension)]);

        Module(project, $"One.{extension}").Name.Should().Be("Two");
        Module(project, $"One.{extension}").FormPart?.Name.Should().Be("Two");
        Module(project, "Two.cls").Name.Should().Be("Three");
        project.Modules.Should().OnlyContain(module => !Dirty(module));
        boxes.Should().BeEmpty();
    }

    // A dialog that opens halfway has the rest wait (#8579). Nothing is said about a name that the rest may set free.
    [AvaloniaTheory]
    [InlineData(true), InlineData(false)]
    public async Task A_name_waits_for_the_files_that_an_edit_had_wait(bool restIsStillChanged)
    {
        var project = await Open(("One", "bas"), ("Two", "cls"));
        var (one, two) = (Module(project, "One.bas"), Module(project, "Two.cls"));
        windows.IsNativeDialogOpen.Returns(_ => Code(one).Contains("'theirs"));
        Outside(FileOf("One", "bas"), Source("bas", "Two", "'theirs"));
        Outside(FileOf("Two", "cls"), Source("cls", "Three", "'theirs"));

        await Changed(FileOf("One", "bas"), FileOf("Two", "cls"));
        (one.Name, two.Name).Should().Be(("One", "Two"));
        boxes.Should().BeEmpty();

        windows.IsNativeDialogOpen.Returns(false);
        if (!restIsStillChanged) Outside(FileOf("Two", "cls"), Source("cls", "Two", "'original"));
        await Changed(FileOf("One", "bas"), FileOf("Two", "cls"));

        (one.Name, two.Name).Should().Be(restIsStillChanged ? ("Two", "Three") : ("One", "Two"));
        boxes.Should().HaveCount(restIsStillChanged ? 0 : 1);
        Dirty(one).Should().Be(!restIsStillChanged);
    }

    // A form's file names the UserControl on it. A checkout that renames the control writes both files, and nobody has touched either (#9259).
    [AvaloniaTheory]
    [InlineData(true, false), InlineData(false, false), InlineData(true, true)]
    public async Task A_form_whose_control_is_renamed_in_the_same_change_is_read_again_without_a_question(bool controlFirst, bool nested)
    {
        var (holder, kind) = nested ? ("ctl", "UserControl") : ("frm", "Form");
        string Holding(string control) => Source(holder, "Holder", "'original").Replace("End\r\n",
            $"   Begin P.{control} Dial1 \r\n      Height          =   600\r\n      Left            =   120\r\n      Top             =   120\r\n      Width           =   900\r\n   End\r\nEnd\r\n");
        File.WriteAllText(FileOf("Dial", "ctl"), Source("ctl", "Dial", "'original"));
        File.WriteAllText(FileOf("Holder", holder), Holding("Dial"));
        File.WriteAllText(ProjectFile, $"Type=Exe\r\n{kind}=Holder.{holder}\r\nUserControl=Dial.ctl\r\nName=\"P\"\r\n");
        await service.OpenProject(ProjectFile);
        boxes.Clear();
        var project = manager.LoadedProjects.Single();
        var dial = Module(project, "Dial.ctl");
        object held = nested ? Module(project, "Holder.ctl") : project.Forms.Single();
        FormDefinition Designer() => held as FormDefinition ?? ((ModuleDefinition)held).FormPart!;
        Designer().Components.Should().HaveCount(2);
        reloadConflicts = false;

        Outside(FileOf("Dial", "ctl"), Source("ctl", "Knob", "'theirs"));
        Outside(FileOf("Holder", holder), Holding("Knob").Replace("'original", "'theirs"));
        await Changed(controlFirst ? [FileOf("Dial", "ctl"), FileOf("Holder", holder)] : [FileOf("Holder", holder), FileOf("Dial", "ctl")]);

        conflicts.Should().BeEmpty("nobody has touched either of them");
        dial.Name.Should().Be("Knob");
        Code(held).Should().Contain("'theirs");
        Designer().Components.Should().HaveCount(2, "the control is on it");
        (Dirty(dial), Dirty(held)).Should().Be((false, false));
    }

    // The control's file came first, and the form's with the next batch. What somebody typed in between is theirs.
    [AvaloniaTheory]
    [InlineData("nothing typed"), InlineData("typed before"), InlineData("typed after"), InlineData("both controls renamed"), InlineData("the name came free later")]
    public async Task A_form_whose_control_was_renamed_by_its_file_is_asked_about_only_where_somebody_typed(string how)
    {
        string Holding(string first, string second, string code) => Source("frm", "Holder", code).Replace("End\r\n", Placed(first, "Dial1") + Placed(second, "Gauge1") + "End\r\n");
        static string Placed(string control, string name) => $"   Begin P.{control} {name} \r\n      Height          =   600\r\n      Left            =   120\r\n      Top             =   120\r\n      Width           =   900\r\n   End\r\n";
        File.WriteAllText(FileOf("Dial", "ctl"), Source("ctl", "Dial", "'original"));
        File.WriteAllText(FileOf("Gauge", "ctl"), Source("ctl", "Gauge", "'original"));
        File.WriteAllText(FileOf("Knob", "bas"), Source("bas", how == "the name came free later" ? "Knob" : "Other", "'original"));
        File.WriteAllText(FileOf("Holder", "frm"), Holding("Dial", "Gauge", "'original"));
        File.WriteAllText(ProjectFile, "Type=Exe\r\nForm=Holder.frm\r\nUserControl=Dial.ctl\r\nUserControl=Gauge.ctl\r\n"
            + $"Module={(how == "the name came free later" ? "Knob" : "Other")}; Knob.bas\r\nName=\"P\"\r\n");
        await service.OpenProject(ProjectFile);
        boxes.Clear();
        var form = manager.LoadedProjects.Single().Forms.Single();
        using var designer = new HexIDE.VisualDesigner.FormEditViewModel(null!, events, service, null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
        documents.OpenDocuments.Returns([designer]);
        var second = how == "both controls renamed" ? "Meter" : "Gauge";
        if (how == "typed before") Edit(form, "'mine");
        Outside(FileOf("Dial", "ctl"), Source("ctl", "Knob", "'theirs"));
        Outside(FileOf("Gauge", "ctl"), Source("ctl", second, "'theirs"));
        Outside(FileOf("Knob", "bas"), Source("bas", "Other", "'theirs"));
        await Changed(FileOf("Dial", "ctl"), FileOf("Gauge", "ctl"), FileOf("Knob", "bas"));
        Module(form.Owner, "Dial.ctl").Name.Should().Be("Knob");
        Dirty(form).Should().BeTrue("its own file still names the control as it was");
        designer.IsModified.Should().BeTrue("and its window says so");
        if (how == "typed after") Edit(form, "'mine");
        conflicts.Should().BeEmpty();

        Outside(FileOf("Holder", "frm"), Holding("Knob", second, "'theirs"));
        await Changed(FileOf("Holder", "frm"));

        var typed = how.StartsWith("typed");
        conflicts.Should().HaveCount(typed ? 1 : 0);
        Code(form).Contains("'mine").Should().Be(typed);
        Code(form).Contains("'theirs").Should().Be(!typed);
        form.Components.Should().HaveCount(3, "both controls are on it");
        Dirty(form).Should().Be(typed);
    }

    // A project file that changed as well opens the project again, and there's nothing in it to ask about first.
    [AvaloniaFact]
    public async Task A_project_whose_control_was_renamed_by_its_file_is_opened_again_without_a_question()
    {
        service.FilesToCome = TimeSpan.Zero;
        string Holding(string control) => Source("frm", "Holder", "'original").Replace("End\r\n", $"   Begin P.{control} Dial1 \r\n      Height          =   600\r\n      Width           =   900\r\n   End\r\nEnd\r\n");
        File.WriteAllText(FileOf("Dial", "ctl"), Source("ctl", "Dial", "'original"));
        File.WriteAllText(FileOf("Holder", "frm"), Holding("Dial"));
        File.WriteAllText(FileOf("New", "bas"), Source("bas", "New", ""));
        File.WriteAllText(ProjectFile, "Type=Exe\r\nForm=Holder.frm\r\nUserControl=Dial.ctl\r\nName=\"P\"\r\n");
        await service.OpenProject(ProjectFile);
        var before = manager.LoadedProjects.Single();
        Outside(FileOf("Dial", "ctl"), Source("ctl", "Knob", "'theirs"));
        await Changed(FileOf("Dial", "ctl"));
        Dirty(before.Forms.Single()).Should().BeTrue();

        Outside(FileOf("Holder", "frm"), Holding("Knob"));
        Outside(ProjectFile, File.ReadAllText(ProjectFile) + "Module=New; New.bas\r\n");
        (await service.TakeProjectFileChange(before, () => false, [])).Should().Be(ProjectFileChange.Reopened);

        conflicts.Should().BeEmpty();
        var now = manager.LoadedProjects.Single();
        now.Should().NotBeSameAs(before);
        now.Forms.Single().Components.Should().HaveCount(2, "the control is on it");
        Dirty(now.Forms.Single()).Should().BeFalse();
    }

    // No to updating a copy leaves it with text that's in no file any more. That's asked about, whatever its control is called.
    [AvaloniaTheory]
    [InlineData(false), InlineData(true)]
    public async Task A_copy_that_was_left_behind_is_asked_about_though_only_its_controls_name_is_new(bool leftBehind)
    {
        service.FilesToCome = TimeSpan.Zero;
        var lists = new List<string>();
        windows.ShowDialog(Arg.Any<HexIDE.Forms.ViewModels.SaveChangesViewModel>()).Returns(call =>
        {
            lists.AddRange(call.Arg<HexIDE.Forms.ViewModels.SaveChangesViewModel>().ChangedFiles.Select(file => file.Name));
            return Task.FromResult(false);
        });
        File.WriteAllText(FileOf("Dial", "ctl"), Source("ctl", "Dial", "'original"));
        File.WriteAllText(FileOf("Holder", "frm"), Source("frm", "Holder", "'original").Replace("End\r\n",
            "   Begin P.Dial Dial1 \r\n      Height          =   600\r\n      Width           =   900\r\n   End\r\nEnd\r\n"));
        File.WriteAllText(ProjectFile, "Type=Exe\r\nForm=Holder.frm\r\nUserControl=Dial.ctl\r\nName=\"P\"\r\n");
        await service.OpenProject(ProjectFile);
        var project = manager.LoadedProjects.Single();
        var form = project.Forms.Single();
        Outside(FileOf("Dial", "ctl"), Source("ctl", "Knob", "'theirs"));
        await Changed(FileOf("Dial", "ctl"));
        Dirty(form).Should().BeTrue();
        Outside(FileOf("Holder", "frm"), File.ReadAllText(FileOf("Holder", "frm")).Replace("P.Dial", "P.Knob"));

        var again = await service.ReloadProjectFile(project, new Dictionary<object, string>(), leftBehind ? [form] : []);

        again.Should().Be(!leftBehind, "Cancel keeps the project open");
        lists.Should().Equal(leftBehind ? ["Holder"] : []);
    }

    // The answer to a question can set a name free, so nothing is said about it before (found by a review of #8587).
    [AvaloniaTheory]
    [InlineData("bas", true), InlineData("bas", false), InlineData("ctl", true), InlineData("ctl", false)]
    public async Task A_name_that_comes_free_with_an_answer_is_taken(string extension, bool reload)
    {
        var project = await Open(("One", extension), ("Two", "cls"));
        var (one, two) = (Module(project, $"One.{extension}"), Module(project, "Two.cls"));
        Edit(two, "'mine");
        reloadConflicts = reload;
        held = new TaskCompletionSource();
        Outside(FileOf("One", extension), Source(extension, "Two", "'theirs"));
        Outside(FileOf("Two", "cls"), Source("cls", "Three", "'theirs"));

        await Changed(FileOf("One", extension), FileOf("Two", "cls"));
        boxes.Should().BeEmpty("the question is still open");
        one.FormPart?.Name.Should().Be("One", "it's one module, whatever is still to come");

        held.SetResult();
        await Settle();

        (one.Name, two.Name).Should().Be(reload ? ("Two", "Three") : ("One", "Two"));
        one.FormPart?.Name.Should().Be(one.Name);
        Dirty(one).Should().Be(!reload);
        boxes.Should().HaveCount(reload ? 0 : 1);
        (await Save(one)).Should().BeTrue();
        NameInFile(FileOf("One", extension)).Should().Be(one.Name);
    }

    // Unsaved work is asked about whatever happens to a name.
    [AvaloniaFact]
    public async Task A_name_that_cant_be_spoken_of_keeps_no_other_question_back()
    {
        var project = await Open(("One", "bas"), ("Two", "cls"), ("Edited", "bas"));
        Edit(Module(project, "Edited.bas"), "'mine");
        Outside(FileOf("One", "bas"), Source("bas", "Two", "'theirs"));
        Outside(FileOf("Edited", "bas"), Source("bas", "Edited", "'theirs"));
        boxFails = true;

        await Changed(FileOf("One", "bas"), FileOf("Edited", "bas"));

        boxes.Should().ContainSingle("the name that's taken is spoken of");
        conflicts.Should().ContainSingle().Which.Should().Equal("Edited");
        Code(Module(project, "Edited.bas")).Should().Contain("'mine");

        Outside(FileOf("Edited", "bas"), Source("bas", "Edited", "'theirs again"));
        await Changed(FileOf("Edited", "bas"));
        conflicts.Should().HaveCount(2);
    }

    // They're kept under the document's name. A checkout renames the module in the project file too, so nothing there says the old one.
    [AvaloniaTheory]
    [MemberData(nameof(NamedModules))]
    public async Task Its_breakpoints_and_bookmarks_are_kept_under_the_new_name(string extension)
    {
        var project = await Open(("One", extension), ("Two", "bas"));
        var module = Module(project, $"One.{extension}");
        var above = DocumentContent.TextOf(DocumentIdentity.For(module), null).HeaderLineCount;
        breakpoints.SetDocument(DocumentIdentity.For(module), [above + 1]);
        bookmarks.SetBookmarks(DocumentIdentity.For(module), [above]);
        await sidecar.SaveAsync(project);
        Marks("codeBreakpoints", "One").Should().Equal(1);

        Outside(FileOf("One", extension), Source(extension, "Customer", "'theirs"));
        await Changed(FileOf("One", extension));

        Marks("codeBreakpoints", "Customer").Should().Equal(1);
        Marks("codeBookmarks", "Customer").Should().Equal(0);
        Marks("codeBreakpoints", "One").Should().BeNull();

        int[]? Marks(string kind, string name) =>
            JsonNode.Parse(File.ReadAllText(Path.ChangeExtension(ProjectFile, ".user.hexproj")))![kind]?[name]?
                .AsArray().Select(line => line!.GetValue<int>()).ToArray();
    }

    // Neither name is ever free, so both stay as they were. That's said once, and nothing is written.
    [AvaloniaFact]
    public async Task Two_modules_that_swapped_names_keep_theirs_and_say_so()
    {
        var project = await Open(("One", "bas"), ("Two", "cls"));
        Outside(FileOf("One", "bas"), Source("bas", "Two", "'theirs"));
        Outside(FileOf("Two", "cls"), Source("cls", "One", "'theirs"));

        await Changed(FileOf("One", "bas"), FileOf("Two", "cls"));

        Module(project, "One.bas").Name.Should().Be("One");
        Module(project, "Two.cls").Name.Should().Be("Two");
        project.Modules.Should().OnlyContain(module => Dirty(module) && Code(module).Contains("'theirs"));
        boxes.Should().ContainSingle().Which.Should().Contain("One.bas").And.Contain("Two.cls");
    }

    // The save's own question about a changed file, and what its Reload takes (#8538).
    [AvaloniaTheory]
    [InlineData("bas", "Customer", "Customer"), InlineData("ctl", "Customer", "Customer"), InlineData("cls", "Two", "One"), InlineData("ctl", "Two", "One")]
    public async Task Reload_chosen_as_a_save_asks_takes_the_name_as_well(string extension, string theirs, string becomes)
    {
        var project = await Open(("One", extension), ("Two", "bas"));
        var module = Module(project, $"One.{extension}");
        Edit(module, "'mine");
        Outside(FileOf("One", extension), Source(extension, theirs, "'theirs"));
        reloadConflicts = true;

        await FluentActions.Awaiting(() => Save(module)).Should().ThrowAsync<OperationCanceledException>("Reload writes nothing");
        await Settle();

        conflicts.Should().ContainSingle();
        Code(module).Should().Contain("'theirs").And.NotContain("'mine");
        module.Name.Should().Be(becomes);
        if (module.FormPart is { } designer) designer.Name.Should().Be(becomes);
        Dirty(module).Should().Be(theirs != becomes);
        boxes.Should().HaveCount(theirs == becomes ? 0 : 1);
        NameInFile(FileOf("One", extension)).Should().Be(theirs);
    }

    [AvaloniaTheory]
    [MemberData(nameof(NamedModules))]
    public async Task Reload_chosen_in_the_watchers_question_says_when_the_name_is_taken(string extension)
    {
        var project = await Open(("One", extension), ("Two", "bas"));
        var module = Module(project, $"One.{extension}");
        Edit(module, "'mine");
        reloadConflicts = true;

        Outside(FileOf("One", extension), Source(extension, "Two", "'theirs"));
        await Changed(FileOf("One", extension));

        conflicts.Should().ContainSingle();
        Code(module).Should().Contain("'theirs").And.NotContain("'mine");
        module.Name.Should().Be("One");
        if (module.FormPart is { } designer) designer.Name.Should().Be("One");
        Dirty(module).Should().BeTrue();
        boxes.Should().ContainSingle();
    }

    [AvaloniaTheory]
    [MemberData(nameof(NamedModules))]
    public async Task Updating_the_other_projects_copy_says_when_its_name_is_taken_there(string extension)
    {
        var copies = await OpenShared(extension);
        var (first, second) = ((ModuleDefinition)copies[0], (ModuleDefinition)copies[1]);
        second.Owner.AddModule(new ModuleDefinition(second.Owner, "Customer", ModuleKind.StandardModule));
        ModuleRename.Apply(first, "Customer", events);
        answers.Enqueue(MessageBoxResult.Yes);   // to updating P2's copy

        (await Save(first)).Should().BeTrue();

        second.Name.Should().Be("Shared");
        if (second.FormPart is { } designer) designer.Name.Should().Be("Shared");
        Dirty(second).Should().BeTrue();
        boxes.Should().ContainSingle(box => box.StartsWith("Str.Dialog.FileReload.NameKept"));
    }

    [AvaloniaTheory]
    [InlineData("bas"), InlineData("cls")]
    public async Task A_file_without_a_name_leaves_the_modules_own(string extension)
    {
        var project = await Open(("One", extension));

        Outside(FileOf("One", extension), Source(extension, "One", "'theirs").Replace("Attribute VB_Name = \"One\"\r\n", ""));
        await Changed(FileOf("One", extension));

        project.Modules[0].Name.Should().Be("One");
        Code(project.Modules[0]).Should().Contain("'theirs");
        boxes.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [MemberData(nameof(NamedModules))]
    public async Task Updating_the_other_projects_copy_takes_its_name_along(string extension)
    {
        var copies = await OpenShared(extension);
        var first = (ModuleDefinition)copies[0];
        ModuleRename.Apply(first, "Customer", events);
        answers.Enqueue(MessageBoxResult.Yes);   // to updating P2's copy

        (await Save(first)).Should().BeTrue();

        NameInFile(Shared(extension)).Should().Be("Customer");
        ((ModuleDefinition)copies[1]).Name.Should().Be("Customer");
        Dirty(copies[1]).Should().BeFalse();
    }

    // ── The project file's line for it ──────────────────────

    [AvaloniaTheory]
    [InlineData(true), InlineData(false)]
    public async Task The_project_is_unsaved_only_where_its_own_file_still_has_the_old_name(bool projectFileToo)
    {
        var project = await Open(("One", "cls"));
        // As HexIDE writes it, so what's on disk can be just what a save would write.
        project.AddModule(new ModuleDefinition(project, "Extra", ModuleKind.StandardModule) { AbsolutePath = FileOf("Extra", "bas") });
        File.WriteAllText(FileOf("Extra", "bas"), Source("bas", "Extra", ""));
        await service.SaveProject(project, false);
        service.HasUnsavedChanges(project).Should().BeFalse();

        Outside(FileOf("One", "cls"), Source("cls", "Customer", "'original"));
        if (projectFileToo)
            Outside(ProjectFile, File.ReadAllText(ProjectFile).Replace("Class=One; ", "Class=Customer; "));
        await Changed(FileOf("One", "cls"));

        Module(project, "One.cls").Name.Should().Be("Customer");
        service.HasUnsavedChanges(project).Should().Be(!projectFileToo);
    }
}
