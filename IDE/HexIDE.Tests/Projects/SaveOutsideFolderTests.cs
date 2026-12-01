using System.IO;
using HexIDE.Addins;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A save that would write a member outside its project's folder asks first (#5920). VB6 writes members wherever the
/// project file says, so a downloaded project naming <c>..\Common\Util.bas</c>, or anything further, had a save rewrite
/// that file with no word. A Yes is kept in the profile for the project file and the file written; a No leaves the member
/// unwritten and isn't kept. The project here is <c>P\P.vbp</c>, with <c>Main.bas</c> beside it and
/// <c>..\Common\Util.bas</c> outside, the shared-module shape real VB6 projects have.
/// </summary>
public sealed class SaveOutsideFolderTests : IDisposable
{
    private const string Prompt = "Str.Dialog.SaveOutside.Prompt";
    private readonly string root = Directory.CreateTempSubdirectory("hexide-outside-").FullName;
    private readonly List<ProjectDefinition> loaded = [];
    private readonly IProjectManager projects = Substitute.For<IProjectManager>();
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly EventBus events = new();
    private readonly List<string> asked = [];
    private readonly Queue<MessageBoxResult> answers = new();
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
            if (!text.StartsWith(Prompt, StringComparison.Ordinal))
                return MessageBoxResult.Ok;
            asked.Add(text);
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

    private ProjectService Service(IUserSidecarService? sidecar = null)
    {
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() + " {0}");
        strings.GetString(Prompt).Returns(Prompt + " {0} | {1} | {2}");
        if (sidecar is null)
        {
            sidecar = Substitute.For<IUserSidecarService>();
            sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
            sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        }
        return new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, projects,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(),
            strings, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(),
            outsideSaves: new OutsideSaveConsent(() => new ConsentStore(ConsentFile)));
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

    // The gate fails closed: a path whose components can't be read is outside, so the save asks rather than guess. Windows
    // refuses a name holding '|', which is the portable way to make a component that can't be read.
    [WindowsOnlyFact]
    public void A_path_whose_attributes_cant_be_read_counts_as_outside()
    {
        var unreadable = Path.Join(Folder, "a|b", "Util.bas");

        HexIDE.IO.ConfinedPath.Resolve(unreadable).Should().BeNull();
        HexIDE.IO.ConfinedPath.IsWithin(Folder, unreadable).Should().BeFalse();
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
}
