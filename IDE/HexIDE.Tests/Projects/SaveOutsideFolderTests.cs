using System.IO;
using HexIDE.Addins;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A save that would write a member outside its project's folder asks first (#5920). VB6 writes members wherever the
/// project file says, so a downloaded project naming <c>..\Common\Util.bas</c>, or anything further, had a save rewrite
/// that file with no word. A Yes is kept in the profile for the project file and the file written; a No leaves the member
/// unwritten and isn't kept. The project here is <c>P\P.vbp</c>, with <c>Main.bas</c> beside it and
/// <c>..\Common\Util.bas</c> outside, the shared-module shape real VB6 projects have.
/// </summary>
public sealed partial class SaveOutsideFolderTests : IDisposable
{
    private const string Prompt = "Str.Dialog.SaveOutside.Prompt";
    private const string CopyPrompt = "Str.Dialog.SaveOutside.CopyPrompt";
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-outside-");
    private readonly List<ProjectDefinition> loaded = [];
    private readonly IProjectManager projects = Substitute.For<IProjectManager>();
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly EventBus events = new();
    private readonly List<string> asked = [];
    private readonly Queue<MessageBoxResult> answers = new();
    // Runs while the question is open, before it is answered: what changes on disk while the developer reads it.
    private Action? whileAsking;
    private readonly List<string> status = [];

    private string Folder => Path.Join(root, "P");
    private string ProjectFile => Path.Join(Folder, "P.vbp");
    private string Inside => Path.Join(Folder, "Main.bas");
    private string Common => Path.Join(root, "Common");
    private string Outside => Path.Join(Common, "Util.bas");
    // The profile's consent file, shared by every service a test makes, as one user's profile is across sessions.
    private string ConsentFile => Path.Join(root, "profile", "save-outside-consent.json");

    public SaveOutsideFolderTests()
    {
        projects.LoadedProjects.Returns(_ => loaded);
        projects.When(manager => manager.AddProject(Arg.Any<ProjectDefinition>())).Do(call => loaded.Add(call.Arg<ProjectDefinition>()));
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            var text = call.ArgAt<string>(0);
            if (!text.StartsWith(Prompt, StringComparison.Ordinal) && !text.StartsWith(CopyPrompt, StringComparison.Ordinal))
                return text.StartsWith("Str.FilePicker.ReplaceExisting", StringComparison.Ordinal) ? MessageBoxResult.Yes : MessageBoxResult.Ok;
            asked.Add(text);
            whileAsking?.Invoke();
            return answers.Count > 0 ? answers.Dequeue() : MessageBoxResult.No;
        });
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            if (call.Arg<IDialog>() is SaveChangesViewModel vm) vm.Yes();
            return Task.FromResult(true);
        });
        events.Subscribe<StatusMessageEvent>(e => status.Add(e.Message));

        Directory.CreateDirectory(Folder);
        Directory.CreateDirectory(Common);
        File.WriteAllText(ProjectFile, "Type=Exe\r\nModule=Main; Main.bas\r\nModule=Util; ..\\Common\\Util.bas\r\nName=\"P\"\r\n");
        File.WriteAllText(Inside, "Attribute VB_Name = \"Main\"\r\n'main\r\n");
        File.WriteAllText(Outside, "Attribute VB_Name = \"Util\"\r\n'util\r\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    private ProjectService Service(IUserSidecarService? sidecar = null, OutsideSaveConsent? consent = null)
    {
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() + " {0}");
        strings.GetString(Prompt).Returns(Prompt + " {0} | {1} | {2}");
        strings.GetString(CopyPrompt).Returns(CopyPrompt + " {0} | {1} | {2}");
        if (sidecar is null)
        {
            sidecar = Substitute.For<IUserSidecarService>();
            sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
            sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        }
        return new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, projects,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(),
            strings, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(),
            outsideSaves: consent ?? new OutsideSaveConsent(() => new ConsentStore(ConsentFile)));
    }

    private async Task<(ProjectService Service, ProjectDefinition Project)> Opened(IUserSidecarService? sidecar = null)
    {
        loaded.Clear();
        var service = Service(sidecar);
        await service.OpenProject(ProjectFile);
        return (service, loaded.Single());
    }

    private static ModuleDefinition Module(ProjectDefinition project, string name) => project.Modules.Single(m => m.Name == name);

    private static string[] Listing(string folder) =>
        [.. Directory.GetFileSystemEntries(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];

    [Fact]
    public async Task An_edit_inside_the_folder_saves_without_asking_and_an_unchanged_member_outside_is_left_alone()
    {
        var (service, project) = await Opened();
        var outsideBefore = File.ReadAllBytes(Outside);
        var outsideWritten = File.GetLastWriteTimeUtc(Outside);
        Module(project, "Main").UpdateCode("'main, edited\r\n");

        await service.SaveProject(project, saveAs: false);

        asked.Should().BeEmpty();
        File.ReadAllText(Inside).Should().Contain("'main, edited");
        File.ReadAllBytes(Outside).Should().Equal(outsideBefore, "nothing in it changed, so nothing needs writing there");
        File.GetLastWriteTimeUtc(Outside).Should().Be(outsideWritten);
    }

    [Fact]
    public async Task An_edit_outside_asks_once_naming_the_file_and_the_profile_keeps_the_yes()
    {
        var (service, project) = await Opened();
        Module(project, "Util").UpdateCode("'util, first\r\n");
        answers.Enqueue(MessageBoxResult.Yes);

        await service.SaveProject(project, saveAs: false);

        asked.Should().ContainSingle().Which.Should().Contain(Path.GetFullPath(Outside)).And.Contain(Path.GetFullPath(Folder));
        File.ReadAllText(Outside).Should().Contain("'util, first");

        Module(project, "Util").UpdateCode("'util, second\r\n");
        await service.SaveProject(project, saveAs: false);
        asked.Should().ContainSingle("the Yes is kept for this project and this file");
        File.ReadAllText(Outside).Should().Contain("'util, second");

        // A later session, reading the same profile, doesn't ask again either.
        var (later, reopened) = await Opened();
        Module(reopened, "Util").UpdateCode("'util, third\r\n");
        await later.SaveProject(reopened, saveAs: false);
        asked.Should().ContainSingle();
        File.ReadAllText(Outside).Should().Contain("'util, third");
    }

    // #5984: Options forgets a kept Yes through the consent the service asks, so the next save asks again in this session,
    // with no restart, and a grant for another file is untouched.
    [Fact]
    public async Task A_yes_forgotten_in_options_asks_again_at_the_next_save_and_leaves_other_grants()
    {
        var consent = new OutsideSaveConsent(() => new ConsentStore(ConsentFile));
        var other = Path.Join(Common, "Other.bas");
        consent.Grant(Path.GetFullPath(ProjectFile), other);
        loaded.Clear();
        var service = Service(consent: consent);
        await service.OpenProject(ProjectFile);
        var project = loaded.Single();
        Module(project, "Util").UpdateCode("'util, first\r\n");
        answers.Enqueue(MessageBoxResult.Yes);
        await service.SaveProject(project, saveAs: false);
        asked.Should().ContainSingle();

        var page = new HexIDE.Forms.ViewModels.Options.ProjectConsentsPageViewModel(consent, new NetworkOutputConsent());
        page.Grants.Should().HaveCount(2);
        page.ForgetCommand.Execute(page.Grants.Single(grant => grant.Target.EndsWith("Util.bas", StringComparison.Ordinal)));
        page.SaveToSettings();

        Module(project, "Util").UpdateCode("'util, second\r\n");
        await service.SaveProject(project, saveAs: false);

        asked.Should().HaveCount(2, "the forgotten Yes is asked for again, in the same session");
        File.ReadAllText(Outside).Should().Contain("'util, first", "the No this time leaves the file as it was");
        consent.Allows(Path.GetFullPath(ProjectFile), other).Should().BeTrue("another file's grant is untouched");
    }

    // #5896: loading an absolute member must still use #5920's ordinary save consent path.
    [Fact]
    public async Task An_edited_absolute_member_outside_asks_before_writing_and_No_keeps_its_bytes()
    {
        File.WriteAllText(ProjectFile, $"Type=Exe\r\nModule=Main; Main.bas\r\nModule=Util; {Outside.Replace('/', '\\')}\r\nName=\"P\"\r\n");
        var (service, project) = await Opened();
        var before = File.ReadAllBytes(Outside);
        Module(project, "Util").UpdateCode("'absolute member, edited\r\n");
        answers.Enqueue(MessageBoxResult.No);

        await service.SaveProject(project, saveAs: false);

        asked.Should().ContainSingle().Which.Should().Contain(Path.GetFullPath(Outside)).And.Contain(Path.GetFullPath(Folder));
        File.ReadAllBytes(Outside).Should().Equal(before);
        service.HasUnsavedChanges(Module(project, "Util")).Should().BeTrue();
    }

    [Fact]
    public async Task A_No_writes_nothing_outside_saves_the_rest_says_so_and_asks_again_next_time()
    {
        var (service, project) = await Opened();
        var outsideBefore = File.ReadAllBytes(Outside);
        var commonBefore = Listing(Common);
        Module(project, "Main").UpdateCode("'main, edited\r\n");
        Module(project, "Util").UpdateCode("'util, edited\r\n");
        answers.Enqueue(MessageBoxResult.No);

        await service.SaveProject(project, saveAs: false);

        asked.Should().ContainSingle();
        File.ReadAllBytes(Outside).Should().Equal(outsideBefore);
        Listing(Common).Should().Equal(commonBefore, "no copy, recovery file or temporary file is left beside it either");
        File.ReadAllText(Inside).Should().Contain("'main, edited", "declining saves the rest of the project");
        service.HasUnsavedChanges(Module(project, "Util")).Should().BeTrue();
        status.Should().ContainSingle().Which.Should().StartWith("Str.StatusBar.SaveOutside.NotSaved").And.Contain("Util.bas");

        await service.SaveProject(project, saveAs: false);
        asked.Should().HaveCount(2, "a No isn't kept, so an edit never stops saving in silence");
    }

    [Fact]
    public async Task Closing_after_a_No_is_cancelled_so_the_edit_isnt_lost()
    {
        var (service, project) = await Opened();
        var outsideBefore = File.ReadAllBytes(Outside);
        Module(project, "Util").UpdateCode("'util, edited\r\n");
        answers.Enqueue(MessageBoxResult.No);

        var close = () => service.UnloadProject(project);

        await close.Should().ThrowAsync<OperationCanceledException>();
        projects.DidNotReceive().UnloadProject(Arg.Any<ProjectDefinition>());
        service.HasUnsavedChanges(Module(project, "Util")).Should().BeTrue();
        File.ReadAllBytes(Outside).Should().Equal(outsideBefore);
    }

    [Fact]
    public async Task An_automation_save_is_refused_before_anything_is_written_and_names_the_file()
    {
        var (service, project) = await Opened();
        var outsideBefore = File.ReadAllBytes(Outside);
        Module(project, "Util").UpdateCode("'util, edited\r\n");

        var save = () => service.SaveModule(Module(project, "Util"), saveAs: false, interactive: false);

        (await save.Should().ThrowAsync<InvalidOperationException>()).Which.Message
            .Should().Contain(Path.GetFullPath(Outside)).And.Contain("consent");
        asked.Should().BeEmpty("an automation caller is never asked");
        File.ReadAllBytes(Outside).Should().Equal(outsideBefore);

        // Once a person has agreed, in the IDE, automation may write it.
        answers.Enqueue(MessageBoxResult.Yes);
        await service.SaveModule(Module(project, "Util"), saveAs: false);
        Module(project, "Util").UpdateCode("'util, by automation\r\n");
        (await service.SaveModule(Module(project, "Util"), saveAs: false, interactive: false)).Should().BeTrue();
        File.ReadAllText(Outside).Should().Contain("'util, by automation");
    }

    // The user sidecar sits beside the project and a download can carry one, so consent must never be read from it, and a
    // Yes must never be written to it or to the project file.
    [Fact]
    public async Task A_sidecar_shipped_beside_the_project_claiming_consent_changes_nothing()
    {
        // Every shape a crafted sidecar might try: a flag, a file list, and the profile's own record, key and all.
        File.WriteAllText(Path.Join(Folder, "P.user.hexproj"),
            "{\"version\":4,\"saveOutside\":{\"consent\":true,\"files\":[\"..\\\\Common\\\\Util.bas\"]},\"schema\":2,"
            + "\"consents\":[{\"manifestHash\":\"" + OutsideSaveConsent.Key(ProjectFile, Outside) + "\",\"decision\":\"allow\"}]}");
        var sidecar = new UserSidecarService(new HexIDE.Bookmarks.BookmarkService(), new HexIDE.Debugging.BreakpointService(), projects);
        var (service, project) = await Opened(sidecar);
        var outsideBefore = File.ReadAllBytes(Outside);
        Module(project, "Util").UpdateCode("'util, edited\r\n");

        await service.SaveProject(project, saveAs: false);

        asked.Should().ContainSingle("only the profile holds consent");
        File.ReadAllBytes(Outside).Should().Equal(outsideBefore, "the question was answered No");
    }

    [Fact]
    public async Task A_yes_is_kept_in_the_profile_and_leaves_no_trace_beside_the_project()
    {
        var sidecar = new UserSidecarService(new HexIDE.Bookmarks.BookmarkService(), new HexIDE.Debugging.BreakpointService(), projects);
        var (service, project) = await Opened(sidecar);
        Module(project, "Util").UpdateCode("'util, edited\r\n");
        answers.Enqueue(MessageBoxResult.Yes);

        await service.SaveProject(project, saveAs: false);

        var key = OutsideSaveConsent.Key(ProjectFile, Outside);
        File.ReadAllText(ConsentFile).Should().Contain(key);
        foreach (var beside in Directory.GetFiles(Folder))
            File.ReadAllText(beside).Should().NotContain(key).And.NotContain("save-outside", "{0} isn't where consent is kept", beside);
    }

    [Fact]
    public void A_file_not_written_yet_inside_the_folder_is_inside()
    {
        HexIDE.IO.ConfinedPath.IsWithin(Folder, Path.Join(Folder, "New.bas")).Should().BeTrue();
        HexIDE.IO.ConfinedPath.IsWithin(Folder, Path.Join(Folder, "Sub", "New.bas")).Should().BeTrue("a folder a save would make is inside too");
        HexIDE.IO.ConfinedPath.IsWithin(Folder, Outside).Should().BeFalse();
    }

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    // Elsewhere than Windows a backslash is part of a name, so "P\Util.bas" is a file beside the folder P, not in it (#6182).
    [Fact(Skip = "A backslash is a separator on Windows", SkipUnless = nameof(NotOnWindows))]
    public void A_file_beside_the_folder_whose_name_starts_with_the_folders_and_a_backslash_is_outside()
    {
        var beside = Folder + @"\Util.bas";

        HexIDE.IO.ConfinedPath.Landing(Folder, beside).Should().Be(beside);
        HexIDE.IO.ConfinedPath.Landing(Folder, Path.Join(Folder, "Util.bas")).Should().BeNull("a slash is still a separator");
    }

    [Fact(Skip = "A backslash is a separator on Windows", SkipUnless = nameof(NotOnWindows))]
    public async Task A_save_to_a_file_beside_the_folder_whose_name_starts_with_the_folders_and_a_backslash_asks()
    {
        var (service, project) = await Opened();
        var util = Module(project, "Util");
        var beside = Folder + @"\Util.bas";
        util.AbsolutePath = beside;
        util.UpdateCode("'util, edited\r\n");

        await service.SaveModule(util, saveAs: false);

        asked.Should().ContainSingle().Which.Should().Contain(beside);
        File.Exists(beside).Should().BeFalse("the No leaves it unwritten");
    }

    // The gate fails closed: a path whose components can't be read is outside, so the save asks rather than guess. Windows
    // refuses a name holding '|', which is the portable way to make a component that can't be read.
    [WindowsOnlyFact]
    public void A_path_whose_attributes_cant_be_read_counts_as_outside()
    {
        var unreadable = Path.Join(Folder, "a|b", "Util.bas");

        HexIDE.IO.ConfinedPath.Resolve(unreadable).Should().BeNull();
        HexIDE.IO.ConfinedPath.IsWithin(Folder, unreadable).Should().BeFalse();
        HexIDE.IO.ConfinedPath.LeavesLocal(Folder, unreadable).Should().BeFalse(
            "a path that can't be followed is asked about, not refused as leaving this computer (#5998)");
    }

    // A file name is the project's to choose, and a right-to-left override or a line break in it could fake a line of the
    // question or reverse what follows it.
    [Fact]
    public async Task The_question_shows_each_name_on_one_line_without_formatting_characters()
    {
        var (service, project) = await Opened();
        var util = Module(project, "Util");
        util.AbsolutePath = Path.Join(Common, "Ut‮il.bas");
        util.UpdateCode("'util, edited\r\n");

        // The module alone: the project file is kept in a code page that can't hold the override.
        await service.SaveModule(util, saveAs: false);

        asked.Should().ContainSingle().Which.Should().NotContain("‮").And.Contain(Path.Join(Common, "Util.bas"));
        status.Should().ContainSingle().Which.Should().NotContain("‮");
    }

    // A link inside the project's folder that leads outside it is outside: the write goes where the link leads.
    [WindowsOnlyFact]
    public async Task A_member_reached_through_a_link_inside_the_folder_counts_as_outside()
    {
        Directory.CreateSymbolicLink(Path.Join(Folder, "Linked"), Common);
        File.WriteAllText(ProjectFile, "Type=Exe\r\nModule=Main; Main.bas\r\nModule=Util; Linked\\Util.bas\r\nName=\"P\"\r\n");
        var (service, project) = await Opened();
        var outsideBefore = File.ReadAllBytes(Outside);
        Module(project, "Util").UpdateCode("'util, edited\r\n");

        await service.SaveProject(project, saveAs: false);

        asked.Should().ContainSingle().Which.Should().Contain(Path.GetFullPath(Outside), "it names where the write would land");
        File.ReadAllBytes(Outside).Should().Equal(outsideBefore);
    }

    // The network paths whose attributes the check asks while act runs. Asking one is the contact: Windows connects to that
    // computer and offers it the user's credentials (#5998). Each is refused here, so a check that asked contacts nothing.
    private static async Task<List<string>> NetworkReadsDuring(Func<Task> act)
    {
        var network = new List<string>();
        var original = HexIDE.IO.LocalPath.Attributes;
        HexIDE.IO.LocalPath.Attributes = path =>
        {
            if (path.Length > 1 && path[0] is '\\' or '/' && path[1] is '\\' or '/')
            {
                network.Add(path);
                throw new IOException("asked a network path: " + path);
            }
            return original(path);
        };
        try { await act(); }
        finally { HexIDE.IO.LocalPath.Attributes = original; }
        return network;
    }

    private const string NotLocal = "Str.StatusBar.SaveOutside.NotLocal";
    private const string Form1Text = "VERSION 5.00\r\nBegin VB.Form Form1\r\n   Caption = \"Form1\"\r\n"
        + "   ClientHeight = 1500\r\n   ClientWidth = 3000\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n'form\r\n";
    private string Form1 => Path.Join(Folder, "Form1.frm");

    // The project, with a Form1 whose companion links to target, as a downloaded project can ship it. Returns the companion.
    private string FormWithLinkedCompanion(string target)
    {
        File.WriteAllText(Form1, Form1Text);
        var companion = Path.Join(Folder, "Form1.frx");
        File.CreateSymbolicLink(companion, target);
        File.WriteAllText(ProjectFile,
            "Type=Exe\r\nForm=Form1.frm\r\nModule=Main; Main.bas\r\nModule=Util; ..\\Common\\Util.bas\r\nName=\"P\"\r\n");
        return companion;
    }

    // A save never writes a file the project names to another computer, as a load never reads one from there. Nothing asks
    // first: the question would name an address nobody has reason to recognise, and a Yes would send the write, and the
    // signed-in account's credentials, there. The member stays unsaved and the status bar says why. The check asks that
    // computer nothing to find out where the link leads (#5998).
    [WindowsOnlyFact]
    public async Task A_form_whose_companion_links_to_another_computer_is_refused_without_a_question()
    {
        const string target = @"\\203.0.113.62\s\Form1.frx";
        var companion = FormWithLinkedCompanion(target);
        var formBefore = File.ReadAllBytes(Form1);
        ProjectService? service = null;
        FormDefinition? form = null;

        var network = await NetworkReadsDuring(async () =>
        {
            (service, var project) = await Opened();
            form = project.Forms.Single();
            form.UpdateCode("'form, edited\r\n");
            await service.SaveProject(project, saveAs: false);
        });

        network.Should().BeEmpty();
        asked.Should().BeEmpty();
        status.Should().ContainSingle().Which.Should().StartWith(NotLocal).And.Contain("Form1.frm");
        File.ReadAllBytes(Form1).Should().Equal(formBefore);
        new FileInfo(companion).LinkTarget.Should().Be(target);
        service!.HasUnsavedChanges(form!).Should().BeTrue("the edit is kept");
    }

    // A Yes to the question about another file in the same save still writes nothing to another computer.
    [WindowsOnlyFact]
    public async Task A_yes_to_the_other_files_in_the_same_save_still_writes_nothing_to_another_computer()
    {
        const string target = @"\\203.0.113.66\s\Form1.frx";
        var companion = FormWithLinkedCompanion(target);
        var formBefore = File.ReadAllBytes(Form1);
        answers.Enqueue(MessageBoxResult.Yes);

        var network = await NetworkReadsDuring(async () =>
        {
            var (service, project) = await Opened();
            project.Forms.Single().UpdateCode("'form, edited\r\n");
            Module(project, "Util").UpdateCode("'util, edited\r\n");
            await service.SaveProject(project, saveAs: false);
        });

        network.Should().BeEmpty();
        asked.Should().ContainSingle().Which.Should().Contain(Path.GetFullPath(Outside)).And.NotContain(target);
        File.ReadAllText(Outside).Should().Contain("'util, edited", "the Yes was for this file");
        File.ReadAllBytes(Form1).Should().Equal(formBefore);
        new FileInfo(companion).LinkTarget.Should().Be(target);
        status.Should().ContainSingle().Which.Should().StartWith(NotLocal);
    }

    // Consent kept in the profile for a file on another computer, as a build before #5998 could have kept it, lets nothing
    // through.
    [WindowsOnlyFact]
    public async Task Consent_kept_for_a_file_on_another_computer_doesnt_let_a_save_write_there()
    {
        const string target = @"\\203.0.113.67\s\Form1.frx";
        FormWithLinkedCompanion(target);
        var consent = new OutsideSaveConsent(() => new ConsentStore(ConsentFile));
        consent.Grant(Path.GetFullPath(ProjectFile), target);
        consent.Allows(Path.GetFullPath(ProjectFile), target).Should().BeTrue("the test needs the consent to be found");
        var formBefore = File.ReadAllBytes(Form1);

        var network = await NetworkReadsDuring(async () =>
        {
            var (service, project) = await Opened();
            project.Forms.Single().UpdateCode("'form, edited\r\n");
            await service.SaveProject(project, saveAs: false);
        });

        network.Should().BeEmpty();
        asked.Should().BeEmpty();
        status.Should().ContainSingle().Which.Should().StartWith(NotLocal);
        File.ReadAllBytes(Form1).Should().Equal(formBefore);
    }

    [WindowsOnlyFact]
    public async Task An_automation_save_that_would_write_to_another_computer_is_refused_before_anything_is_written()
    {
        const string target = @"\\203.0.113.68\s\Form1.frx";
        FormWithLinkedCompanion(target);
        var formBefore = File.ReadAllBytes(Form1);

        var network = await NetworkReadsDuring(async () =>
        {
            var (service, project) = await Opened();
            var form = project.Forms.Single();
            form.UpdateCode("'form, edited\r\n");
            var save = () => service.SaveForm(form, false, interactive: false);
            (await save.Should().ThrowAsync<InvalidOperationException>()).Which.Message
                .Should().Contain("Form1.frm").And.Contain("outside this computer's own drives");
        });

        network.Should().BeEmpty();
        asked.Should().BeEmpty("an automation caller is never asked");
        File.ReadAllBytes(Form1).Should().Equal(formBefore);
    }

    // A member that became a link to another computer after the project opened. Closing after the refusal is cancelled,
    // so the edit isn't lost.
    [WindowsOnlyFact]
    public async Task A_member_that_became_a_link_to_another_computer_is_refused_and_a_close_is_cancelled()
    {
        const string target = @"\\203.0.113.61\s\Main.bas";
        var (service, project) = await Opened();
        File.Delete(Inside);
        File.CreateSymbolicLink(Inside, target);
        Module(project, "Main").UpdateCode("'main, edited\r\n");

        var network = await NetworkReadsDuring(async () =>
        {
            await service.SaveProject(project, saveAs: false);
            var close = () => service.UnloadProject(project);
            await close.Should().ThrowAsync<OperationCanceledException>();
        });

        network.Should().BeEmpty();
        asked.Should().BeEmpty();
        status.Should().NotBeEmpty().And.OnlyContain(message => message.StartsWith(NotLocal) && message.Contains("Main.bas"));
        new FileInfo(Inside).LinkTarget.Should().Be(target);
        projects.DidNotReceive().UnloadProject(Arg.Any<ProjectDefinition>());
        service.HasUnsavedChanges(Module(project, "Main")).Should().BeTrue();
    }

    // A member's folder that became a link to another computer after the project opened. Whether the form's companion is
    // there isn't asked through it either: that would follow the link.
    [WindowsOnlyFact]
    public async Task A_member_folder_that_became_a_link_to_another_computer_is_refused_without_a_question()
    {
        const string target = @"\\203.0.113.65\s";
        var forms = Path.Join(Folder, "Forms");
        Directory.CreateDirectory(forms);
        File.WriteAllText(Path.Join(forms, "Form1.frm"), Form1Text);
        File.WriteAllText(ProjectFile, "Type=Exe\r\nForm=Forms\\Form1.frm\r\nModule=Main; Main.bas\r\nName=\"P\"\r\n");
        var (service, project) = await Opened();
        Directory.Delete(forms, recursive: true);
        Directory.CreateSymbolicLink(forms, target);
        project.Forms.Single().UpdateCode("'form, edited\r\n");

        var network = await NetworkReadsDuring(() => service.SaveProject(project, saveAs: false));

        network.Should().BeEmpty();
        asked.Should().BeEmpty();
        status.Should().ContainSingle().Which.Should().StartWith(NotLocal).And.Contain("Form1.frm");
    }

    // A project opened from a share has its members on that share, which opening it already reached, so they're inside its
    // folder and the save doesn't ask. A link there to another computer is still outside, and asked nothing. The share is
    // a fake, so nothing is reached: the check sees each component as an ordinary folder or file.
    [WindowsOnlyFact]
    public void A_folder_on_a_share_holds_its_members_and_a_link_from_there_to_another_computer_is_outside()
    {
        const string share = @"\\203.0.113.63\s";
        var reads = new List<string>();
        var original = HexIDE.IO.LocalPath.Attributes;
        HexIDE.IO.LocalPath.Attributes = path =>
        {
            reads.Add(path);
            return path.StartsWith(share, StringComparison.OrdinalIgnoreCase)
                ? FileAttributes.Normal
                : throw new IOException("asked off the share: " + path);
        };
        try
        {
            HexIDE.IO.ConfinedPath.IsWithin(share + @"\P", share + @"\P\Main.bas").Should().BeTrue();
            HexIDE.IO.ConfinedPath.Landing(share + @"\P", share + @"\Common\Util.bas").Should().Be(share + @"\Common\Util.bas");
            HexIDE.IO.ConfinedPath.Landing(share + @"\P", @"\\203.0.113.64\t\Util.bas").Should().Be(@"\\203.0.113.64\t\Util.bas");
        }
        finally { HexIDE.IO.LocalPath.Attributes = original; }

        reads.Should().NotBeEmpty().And.OnlyContain(path => path.StartsWith(share + @"\", StringComparison.OrdinalIgnoreCase));
    }

    // A project folder that is itself a link leading off this computer holds nothing inside it: each member lands where the
    // link leads, and leaves, with the target asked nothing (hexide-sign's review). A device path leaves too, which is why
    // the refusal speaks of this computer's own drives rather than of another computer.
    [WindowsOnlyFact]
    public async Task A_project_folder_that_is_a_link_off_this_computer_holds_nothing_and_is_asked_nothing()
    {
        const string target = @"\\203.0.113.69\s\P";
        var linked = Path.Join(root, "Linked");
        Directory.CreateSymbolicLink(linked, target);
        string? landing = null;
        var leaves = false;
        var device = false;

        var network = await NetworkReadsDuring(() =>
        {
            landing = HexIDE.IO.ConfinedPath.Landing(linked, Path.Join(linked, "Main.bas"));
            leaves = HexIDE.IO.ConfinedPath.LeavesLocal(linked, Path.Join(linked, "Main.bas"));
            device = HexIDE.IO.ConfinedPath.LeavesLocal(Folder, @"\\?\C:\Shared\Util.bas");
            return Task.CompletedTask;
        });

        network.Should().BeEmpty();
        landing.Should().Be(target + @"\Main.bas", "it names where the write would land");
        leaves.Should().BeTrue();
        device.Should().BeTrue();
    }

    // A carried file is written by its own editor, which asks the project service first, by the rules a member's save
    // follows (#6002). The project here carries ..\Common\Notes.txt, outside its folder, and Readme.txt inside it.
    private string Notes => Path.Join(Common, "Notes.txt");
    private string Readme => Path.Join(Folder, "Readme.txt");

    private async Task<(ProjectService Service, RelatedDocumentDefinition Notes, RelatedDocumentDefinition Readme)> OpenedCarrying()
    {
        File.WriteAllText(Notes, "notes\r\n");
        File.WriteAllText(Readme, "readme\r\n");
        File.WriteAllText(ProjectFile,
            "Type=Exe\r\nModule=Main; Main.bas\r\nRelatedDoc=..\\Common\\Notes.txt\r\nRelatedDoc=Readme.txt\r\nName=\"P\"\r\n");
        var (service, project) = await Opened();
        RelatedDocumentDefinition Carried(string name) =>
            project.RelatedDocuments.Single(document => Path.GetFileName(document.AbsolutePath) == name);
        return (service, Carried("Notes.txt"), Carried("Readme.txt"));
    }

    [Fact]
    public async Task A_carried_file_inside_the_folder_may_be_written_without_asking()
    {
        var (service, _, readme) = await OpenedCarrying();

        (await service.MayWriteCarriedFile(readme, readme.AbsolutePath!)).Should().BeTrue();
        asked.Should().BeEmpty();
    }

    [Fact]
    public async Task A_carried_file_outside_the_folder_asks_once_and_the_profile_keeps_the_yes()
    {
        var (service, notes, _) = await OpenedCarrying();
        answers.Enqueue(MessageBoxResult.Yes);

        (await service.MayWriteCarriedFile(notes, notes.AbsolutePath!)).Should().BeTrue();
        asked.Should().ContainSingle().Which.Should().Contain(Path.GetFullPath(Notes)).And.Contain(Path.GetFullPath(Folder));

        (await service.MayWriteCarriedFile(notes, notes.AbsolutePath!)).Should().BeTrue();
        asked.Should().ContainSingle("the Yes is kept for this project and this file");
    }

    [Fact]
    public async Task A_No_for_a_carried_file_outside_the_folder_allows_nothing_says_so_and_isnt_kept()
    {
        var (service, notes, _) = await OpenedCarrying();

        (await service.MayWriteCarriedFile(notes, notes.AbsolutePath!)).Should().BeFalse();
        status.Should().ContainSingle().Which.Should().StartWith("Str.StatusBar.SaveOutside.NotSaved").And.Contain("Notes.txt");

        (await service.MayWriteCarriedFile(notes, notes.AbsolutePath!)).Should().BeFalse();
        asked.Should().HaveCount(2, "a No isn't kept");
    }

    [Fact]
    public async Task An_automation_write_of_a_carried_file_outside_the_folder_is_refused_without_a_question()
    {
        var (service, notes, _) = await OpenedCarrying();

        var write = () => service.MayWriteCarriedFile(notes, notes.AbsolutePath!, interactive: false);

        (await write.Should().ThrowAsync<InvalidOperationException>()).Which.Message
            .Should().Contain(Path.GetFullPath(Notes)).And.Contain("consent");
        asked.Should().BeEmpty();
    }

    // A carried file that became a link to another computer after the project opened is refused, with nothing asked of
    // the developer or of that computer, and consent kept for it changes nothing (#5998, #6002).
    [WindowsOnlyFact]
    public async Task A_carried_file_that_leads_off_this_computer_is_refused_without_a_question()
    {
        const string target = @"\\203.0.113.74\s\Notes.txt";
        new OutsideSaveConsent(() => new ConsentStore(ConsentFile)).Grant(Path.GetFullPath(ProjectFile), target);
        var (service, notes, _) = await OpenedCarrying();
        File.Delete(Notes);
        File.CreateSymbolicLink(Notes, target);
        var allowed = true;

        var network = await NetworkReadsDuring(async () => allowed = await service.MayWriteCarriedFile(notes, notes.AbsolutePath!));

        network.Should().BeEmpty();
        allowed.Should().BeFalse();
        asked.Should().BeEmpty();
        status.Should().ContainSingle().Which.Should().StartWith(NotLocal).And.Contain("Notes.txt");
        new FileInfo(Notes).LinkTarget.Should().Be(target);
    }

    // The question is awaited between judging where a carried file's write lands and the write, so the landing is judged
    // again after a Yes, as DropUnapprovedOutside does for members (#6002, the supervisor's review). A link made while the
    // question was open takes the write neither off this computer nor anywhere the Yes didn't name.
    [WindowsOnlyFact]
    public async Task A_carried_file_that_became_a_link_off_this_computer_while_asked_is_refused_after_a_Yes()
    {
        const string target = @"\\203.0.113.76\s\Notes.txt";
        var (service, notes, _) = await OpenedCarrying();
        answers.Enqueue(MessageBoxResult.Yes);
        whileAsking = () => { File.Delete(Notes); File.CreateSymbolicLink(Notes, target); };
        var allowed = true;

        var network = await NetworkReadsDuring(async () => allowed = await service.MayWriteCarriedFile(notes, notes.AbsolutePath!));

        network.Should().BeEmpty();
        allowed.Should().BeFalse();
        asked.Should().ContainSingle();
        status.Should().ContainSingle().Which.Should().StartWith(NotLocal).And.Contain("Notes.txt");
    }

    [Fact]
    public async Task A_carried_file_that_became_a_link_elsewhere_while_asked_is_not_written_there_after_a_Yes()
    {
        var elsewhere = Path.Join(root, "Elsewhere");
        Directory.CreateDirectory(elsewhere);
        var target = Path.Join(elsewhere, "Notes.txt");
        File.WriteAllText(target, "elsewhere\r\n");
        var (service, notes, _) = await OpenedCarrying();
        answers.Enqueue(MessageBoxResult.Yes);
        whileAsking = () => { File.Delete(Notes); File.CreateSymbolicLink(Notes, target); };

        (await service.MayWriteCarriedFile(notes, notes.AbsolutePath!)).Should().BeFalse();

        asked.Should().ContainSingle().Which.Should().Contain(Path.GetFullPath(Notes)).And.NotContain(elsewhere);
        status.Should().ContainSingle().Which.Should().StartWith("Str.StatusBar.SaveOutside.NotSaved").And.Contain("Notes.txt");
    }
}
