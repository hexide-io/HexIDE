using System.IO;
using System.Text;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

// Two open files with one file behind them, since one is a link to the other or both are links to a third (#8756). Each has its own text, so
// a save follows neither link: written to one file, the later would replace the earlier.
public sealed partial class SaveOutsideFolderTests
{
    private readonly List<string> conflicts = [];

    private string At(string name) => Path.Join(Folder, name);

    // The project lists these, in this order.
    private async Task<(ProjectService Service, ProjectDefinition Project)> OpenedWith(params string[] files)
    {
        File.WriteAllText(ProjectFile, "Type=Exe\r\n" + string.Concat(files.Select(file => $"Module={Path.GetFileNameWithoutExtension(file)}; {file}\r\n")) + "Name=\"P\"\r\n");
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
        {
            conflicts.AddRange(call.Arg<FileConflictViewModel>().Files.Select(file => file.Name));
            call.Arg<FileConflictViewModel>().KeepAll();
            return true;
        });
        return await Opened();
    }

    // By its file, since what a module is called can come from its text.
    private static ModuleDefinition Member(ProjectDefinition project, string file) =>
        project.Modules.Single(module => Path.GetFileNameWithoutExtension(module.AbsolutePath) == file);

    private static void Edit(ProjectDefinition project, params string[] names)
    {
        foreach (var name in names)
            Member(project, name).UpdateCode(Member(project, name).Code + $"' from {name}\r\n");
    }

    // Two projects saved together are a group, which has no file yet.
    private void PickAGroupFile() => windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>())
        .Returns(Path.Join(root, "G.vbg"));

    private void PutReal(string path) => File.WriteAllText(path, "Attribute VB_Name = \"Real\"\r\n'util\r\n");

    // What each holds, and that it's a file of its own.
    private void EachHasItsOwn(params string[] files)
    {
        foreach (var file in files)
        {
            TargetOf(file).Should().BeNull();
            File.ReadAllText(file).Split("' from ").Should().HaveCount(2).And.HaveElementAt(1, Path.GetFileNameWithoutExtension(file) + "\r\n");
        }
        asked.Should().BeEmpty();
    }

    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData("Linked.bas", "Real.bas")]
    [InlineData("Real.bas", "Linked.bas")]
    public async Task A_link_to_another_member_and_that_member_saved_together_are_both_kept(string first, string second)
    {
        PutReal(At("Real.bas"));
        File.CreateSymbolicLink(Linked, "Real.bas");
        var (service, project) = await OpenedWith(first, second);
        Edit(project, "Linked", "Real");

        await service.SaveProject(project, saveAs: false);

        EachHasItsOwn(Linked, At("Real.bas"));
        conflicts.Should().BeEmpty("nobody but this save wrote them");
        service.HasUnsavedChanges(project).Should().BeFalse();
    }

    // The project spells the other member with other capitals than the link does, which is one file where the disk says so.
    [Theory(Skip = "Needs links, and a disk that ignores case", SkipUnless = nameof(CanLinkAndDiskIgnoresCase))]
    [InlineData("REAL.BAS")]
    [InlineData("Real.bas")]
    public async Task A_link_to_another_member_that_is_spelled_with_other_capitals_gets_a_file_of_its_own(string spelled)
    {
        PutReal(At("Real.bas"));
        File.CreateSymbolicLink(Linked, "Real.bas");
        var (service, project) = await OpenedWith("Linked.bas", spelled);
        Edit(project, "Linked");

        (await service.SaveModule(Member(project, "Linked"), saveAs: false)).Should().BeTrue();

        EachHasItsOwn(Linked);
        File.ReadAllText(At("Real.bas")).Should().NotContain("' from ");
    }

    public static bool CanLinkAndDiskIgnoresCase => CanLink && SharedFileSaveTests.DiskIgnoresCase;

    // Replacing a link loses nothing that a file holds. Once somebody has put a file there, it does, so that's asked about as for any other.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_link_that_becomes_a_file_as_its_replaced_is_asked_about(bool becomesAFile)
    {
        PutReal(At("Real.bas"));
        File.WriteAllText(At("Other.bas"), "' somebody else's\r\n");
        File.CreateSymbolicLink(Linked, "Real.bas");
        var (service, project) = await OpenedWith("Linked.bas", "Real.bas");
        Edit(project, "Linked");
        var changed = false;
        AtomicFileWriter.OpenStream.Value = temp =>
        {
            if (!changed && (changed = true))
            {
                File.Delete(Linked);
                if (becomesAFile) File.Copy(At("Other.bas"), Linked);
                else File.CreateSymbolicLink(Linked, "Other.bas");
            }
            return new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        };

        try { (await service.SaveModule(Member(project, "Linked"), saveAs: false)).Should().BeTrue(); }
        finally { AtomicFileWriter.OpenStream.Value = null; }

        conflicts.Should().Equal(becomesAFile ? ["Linked.bas"] : []);
        EachHasItsOwn(Linked);
        File.ReadAllText(At("Other.bas")).Should().Be("' somebody else's\r\n");
    }

    // One after the other. Once the other member is saved, the link does show another text than the module was read from, so that's asked about, as before.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData("Linked", "Real")]
    [InlineData("Real", "Linked")]
    public async Task So_are_the_two_saved_one_after_the_other(string first, string second)
    {
        PutReal(At("Real.bas"));
        File.CreateSymbolicLink(Linked, "Real.bas");
        var (service, project) = await OpenedWith("Linked.bas", "Real.bas");
        Edit(project, "Linked", "Real");

        (await service.SaveModule(Member(project, first), saveAs: false)).Should().BeTrue();
        (await service.SaveModule(Member(project, second), saveAs: false)).Should().BeTrue();

        EachHasItsOwn(Linked, At("Real.bas"));
        conflicts.Should().Equal(first == "Real" ? ["Linked.bas"] : []);
    }

    // The other member is open and unchanged. Its file stays as it is, so what's open and what's on disk still agree.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task Saving_the_link_alone_leaves_the_other_members_file()
    {
        PutReal(At("Real.bas"));
        var before = File.ReadAllBytes(At("Real.bas"));
        File.CreateSymbolicLink(Linked, "Real.bas");
        var (service, project) = await OpenedWith("Linked.bas", "Real.bas");
        Edit(project, "Linked");

        (await service.SaveModule(Member(project, "Linked"), saveAs: false)).Should().BeTrue();

        EachHasItsOwn(Linked);
        File.ReadAllBytes(At("Real.bas")).Should().Equal(before);
    }

    // Neither is the file itself. One can be a link to the other, and then the first to be saved changes where the second leads.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData("src/Real.bas", "Linked.bas", "Second.bas")]
    [InlineData("src/Real.bas", "Second.bas", "Linked.bas")]
    [InlineData("Second.bas", "Linked.bas", "Second.bas")]
    [InlineData("Second.bas", "Second.bas", "Linked.bas")]
    public async Task Two_links_to_one_file_that_isnt_open_leave_it_as_it_is(string linkedTo, string first, string second)
    {
        var real = At(Path.Join("src", "Real.bas"));
        Directory.CreateDirectory(At("src"));
        PutReal(real);
        var before = File.ReadAllBytes(real);
        File.CreateSymbolicLink(At("Second.bas"), Path.Join("src", "Real.bas"));
        File.CreateSymbolicLink(Linked, linkedTo.Replace('/', Path.DirectorySeparatorChar));
        var (service, project) = await OpenedWith(first, second);
        Edit(project, "Linked", "Second");

        await service.SaveProject(project, saveAs: false);

        EachHasItsOwn(Linked, At("Second.bas"));
        File.ReadAllBytes(real).Should().Equal(before);
        conflicts.Should().BeEmpty();
        service.HasUnsavedChanges(project).Should().BeFalse();
    }

    // A second name of the same file is no link. A save has always put a new file at the name it writes, and the other name keeps the old one.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task A_link_to_a_second_name_of_the_other_members_file_is_followed_and_both_are_kept()
    {
        PutReal(At("Real.bas"));
        File.CreateHardLink(At("Name.bas"), At("Real.bas"));
        File.CreateSymbolicLink(Linked, "Name.bas");
        var (service, project) = await OpenedWith("Linked.bas", "Real.bas");
        Edit(project, "Linked", "Real");

        await service.SaveProject(project, saveAs: false);

        TargetOf(Linked).Should().Be("Name.bas");
        File.ReadAllText(At("Name.bas")).Should().Contain("' from Linked").And.NotContain("' from Real");
        File.ReadAllText(At("Real.bas")).Should().Contain("' from Real").And.NotContain("' from Linked");
        conflicts.Should().BeEmpty();
    }

    // The other project has the shared file itself. What it holds would come into this one's folder with the save, so that's what the question says.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true, MessageBoxResult.Yes)]
    [InlineData(false, MessageBoxResult.Yes)]
    [InlineData(true, MessageBoxResult.No)]
    [InlineData(false, MessageBoxResult.No)]
    public async Task The_two_can_be_in_two_projects(bool linkFirst, MessageBoxResult answer)
    {
        var (real, other) = (Path.Join(Common, "Real.bas"), Path.Join(Common, "Q.vbp"));
        PutReal(real);
        File.CreateSymbolicLink(Linked, real);
        File.WriteAllText(other, "Type=Exe\r\nModule=Real; Real.bas\r\nName=\"Q\"\r\n");
        var (service, project) = await OpenedWith("Linked.bas");
        await service.OpenProject(other);
        Edit(project, "Linked");
        Edit(loaded[1], "Real");
        if (!linkFirst) loaded.Reverse();
        PickAGroupFile();
        answers.Enqueue(answer);

        await service.SaveAllProjects(saveAs: false);

        asked.Should().ContainSingle().Which.Should().StartWith(CopyPrompt).And.Contain(real);
        File.ReadAllText(real).Should().Contain("' from Real").And.NotContain("' from Linked");
        conflicts.Should().BeEmpty();
        service.HasUnsavedChanges(Member(project, "Linked")).Should().Be(answer == MessageBoxResult.No);
        TargetOf(Linked).Should().Be(answer == MessageBoxResult.No ? real : null);
        if (answer == MessageBoxResult.Yes) File.ReadAllText(Linked).Should().Contain("' from Linked").And.NotContain("' from Real");
    }

    // Two projects that both list the link have one file, not two, so it's still followed.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task One_link_that_two_projects_list_is_still_followed()
    {
        var other = At("Q.vbp");
        PutReal(At("Real.bas"));
        File.CreateSymbolicLink(Linked, "Real.bas");
        File.WriteAllText(other, "Type=Exe\r\nModule=Linked; Linked.bas\r\nName=\"Q\"\r\n");
        var (service, project) = await OpenedWith("Linked.bas");
        await service.OpenProject(other);
        Edit(project, "Linked");

        (await service.SaveModule(Member(project, "Linked"), saveAs: false)).Should().BeTrue();

        TargetOf(Linked).Should().Be("Real.bas");
        File.ReadAllText(At("Real.bas")).Should().Contain("' from Linked");
    }

    // The other member goes to the file behind the link in the same save, or was closed before it.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_counts_is_what_is_open_and_what_this_save_writes(bool picked)
    {
        PutReal(At("Real.bas"));
        File.CreateSymbolicLink(Linked, "Real.bas");
        var (service, project) = await OpenedWith("Linked.bas", "Real.bas");
        project.DeleteModule(Member(project, "Real"));
        if (picked)
        {
            var added = new ModuleDefinition(project, "Neu", ModuleKind.StandardModule);
            added.UpdateCode("' from Neu\r\n");
            project.AddModule(added);
            windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(At("Real.bas"));
        }
        Edit(project, "Linked");

        await service.SaveProject(project, saveAs: false);

        TargetOf(Linked).Should().Be(picked ? null : "Real.bas");
        File.ReadAllText(Linked).Should().Contain("' from Linked");
        File.ReadAllText(At("Real.bas")).Should().Contain(picked ? "' from Neu" : "' from Linked").And.NotContain(picked ? "' from Linked" : "' from Neu");
    }

    // Save As onto the link of another member is refused, as onto any member's file, and at a link no member has a file takes its place.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Save_As_onto_the_link(bool aMembers)
    {
        PutReal(At("Real.bas"));
        File.CreateSymbolicLink(Linked, "Real.bas");
        var (service, project) = await OpenedWith(aMembers ? ["Real.bas", "Linked.bas"] : ["Real.bas", "Main.bas"]);
        var saved = Member(project, aMembers ? "Real" : "Main");
        Edit(project, aMembers ? ["Real"] : ["Real", "Main"]);
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(Linked);

        if (aMembers)
            await FluentActions.Awaiting(() => service.SaveModule(saved, saveAs: true)).Should().ThrowAsync<MemberOverAnotherRefusal>();
        else
            (await service.SaveModule(saved, saveAs: true)).Should().BeTrue();

        TargetOf(Linked).Should().Be(aMembers ? "Real.bas" : null);
        File.ReadAllText(At("Real.bas")).Should().NotContain("' from");
        service.HasUnsavedChanges(Member(project, "Real")).Should().BeTrue();
    }

    // Both halves of a form, and a companion that's shared alone, as where two forms were made from one.
    [AvaloniaTheory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task A_form_and_its_pictures_too(bool wholeForm, bool linkFirst)
    {
        PutPictureForm("Real");
        if (wholeForm) File.CreateSymbolicLink(At("Linked.frm"), "Real.frm");
        else PutPictureForm("Linked");
        File.Delete(At("Linked.frx"));
        File.CreateSymbolicLink(At("Linked.frx"), "Real.frx");
        if (wholeForm) File.WriteAllText(At("Real.frm"), File.ReadAllText(At("Real.frm")).Replace("Real.frx", "Linked.frx"));
        string[] forms = linkFirst ? ["Linked", "Real"] : ["Real", "Linked"];
        await OpenedWith();
        File.WriteAllText(ProjectFile, "Type=Exe\r\n" + string.Concat(forms.Select(form => $"Form={form}.frm\r\n")) + "Name=\"P\"\r\n");
        var (service, project) = await Opened();
        FormDefinition Form(string name) => project.Forms.Single(form => Path.GetFileNameWithoutExtension(form.AbsolutePath) == name);
        // Linked keeps its second picture alone, and Real both.
        Form("Linked").UpdateComponents([Form("Linked").Components[0], Form("Linked").Components[2]]);
        Form("Real").UpdateCode(Form("Real").Code + "' from Real\r\n");

        await service.SaveProject(project, saveAs: false);

        conflicts.Should().BeEmpty();
        asked.Should().BeEmpty();
        TargetOf(At("Linked.frm")).Should().BeNull();
        TargetOf(At("Linked.frx")).Should().BeNull();
        File.ReadAllBytes(At("Real.frx")).Should().Equal([.. Picture(1), .. Picture(2)]);
        File.ReadAllBytes(At("Linked.frx")).Should().Equal(Picture(2));
        File.ReadAllText(At("Real.frm")).Should().Contain("\"Real.frx\":0020").And.Contain("' from Real");
        File.ReadAllText(At("Linked.frm")).Should().Contain("\"Linked.frx\":0000").And.NotContain("\"Linked.frx\":0020").And.NotContain("' from Real");
    }

    // Somebody else's project can have two links to one private file. Taking their place, a save would put what that file holds into the project's folder, where it's
    // soon in a repository. So it's asked about, by the name of the file it comes from.
    [AvaloniaTheory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true, MessageBoxResult.No)]
    [InlineData(true, MessageBoxResult.Yes)]
    [InlineData(false, MessageBoxResult.No)]
    [InlineData(false, MessageBoxResult.Yes)]
    public async Task What_a_file_outside_holds_isnt_copied_into_the_folder_unasked(bool pictures, MessageBoxResult answer)
    {
        var theirs = Path.Join(Common, "private");
        string[] links = pictures ? ["Real.frx", "Linked.frx"] : ["Real.bas", "Linked.bas"];
        PutPictureForm("Real");
        PutPictureForm("Linked");
        File.Move(At("Real.frx"), theirs);
        if (!pictures) PutReal(theirs);
        File.Delete(At("Linked.frx"));
        foreach (var link in links) File.CreateSymbolicLink(At(link), theirs);
        var before = File.ReadAllBytes(theirs);
        File.WriteAllText(ProjectFile, "Type=Exe\r\n" + (pictures ? "Form=Linked.frm\r\nForm=Real.frm\r\n" : "Module=Linked; Linked.bas\r\nModule=Real; Real.bas\r\n") + "Name=\"P\"\r\n");
        var (service, project) = await Opened();
        answers.Enqueue(answer);

        if (pictures)
        {
            var form = project.Forms.Single(one => one.Name == "Linked");
            form.UpdateCode(form.Code + "' neu\r\n");
            await service.SaveForm(form, saveAs: false);
        }
        else
        {
            Edit(project, "Linked");
            await service.SaveModule(Member(project, "Linked"), saveAs: false);
        }

        asked.Should().ContainSingle().Which.Should().StartWith(CopyPrompt).And.Contain(theirs).And.Contain("P.vbp").And.Contain(Folder);
        File.ReadAllBytes(theirs).Should().Equal(before);
        TargetOf(At(links[0])).Should().Be(theirs);
        TargetOf(At(links[1])).Should().Be(answer == MessageBoxResult.Yes ? null : theirs);
    }

    // The file outside is a member too, and may be written. That says nothing about what it holds coming into the folder.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(MessageBoxResult.No, MessageBoxResult.No)]
    [InlineData(MessageBoxResult.No, MessageBoxResult.Yes)]
    [InlineData(MessageBoxResult.Yes, MessageBoxResult.No)]
    [InlineData(MessageBoxResult.Yes, MessageBoxResult.Yes)]
    public async Task Writing_a_file_outside_and_copying_it_in_are_two_questions(MessageBoxResult write, MessageBoxResult copy)
    {
        File.CreateSymbolicLink(Linked, Outside);
        File.CreateSymbolicLink(At("Second.bas"), Outside);
        var (service, project) = await OpenedWith("Linked.bas", "../Common/Util.bas".Replace('/', (char)92), "Second.bas");
        Edit(project, "Linked", "Util", "Second");
        answers.Enqueue(write);
        answers.Enqueue(copy);

        await service.SaveProject(project, saveAs: false);

        asked.Should().HaveCount(2);
        asked[0].Should().StartWith(Prompt).And.Contain(Outside);
        asked[1].Should().StartWith(CopyPrompt).And.Contain(Outside);
        File.ReadAllText(Outside).Contains("' from Util").Should().Be(write == MessageBoxResult.Yes);
        foreach (var link in new[] { "Linked", "Second" })
        {
            TargetOf(At(link + ".bas")).Should().Be(copy == MessageBoxResult.Yes ? null : Outside);
            service.HasUnsavedChanges(Member(project, link)).Should().Be(copy == MessageBoxResult.No);
        }
        new OutsideSaveConsent(() => new ConsentStore(ConsentFile)).Kept().Should().HaveCount(write == MessageBoxResult.Yes ? 1 : 0, "a copy isn't kept as consent");
    }

    // Its own place is outside, through a folder that's a link, and so is the file it leads to. After a No to the first there's nothing left to ask.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(MessageBoxResult.No, MessageBoxResult.None)]
    [InlineData(MessageBoxResult.Yes, MessageBoxResult.No)]
    [InlineData(MessageBoxResult.Yes, MessageBoxResult.Yes)]
    public async Task One_that_needs_both_answers_is_saved_after_both(MessageBoxResult write, MessageBoxResult copy)
    {
        var (link, far) = (Path.Join(Common, "Linked.bas"), Path.Join(root, "Far.bas"));
        PutReal(far);
        Directory.CreateSymbolicLink(At("shared"), Common);
        File.CreateSymbolicLink(link, far);
        File.CreateSymbolicLink(At("Second.bas"), far);
        var (service, project) = await OpenedWith("shared/Linked.bas".Replace('/', (char)92), "Second.bas");
        Edit(project, "Linked");
        answers.Enqueue(write);
        if (copy != MessageBoxResult.None) answers.Enqueue(copy);

        await service.SaveProject(project, saveAs: false);

        asked.Select(text => text.Split(' ')[0]).Should().Equal(copy == MessageBoxResult.None ? [Prompt] : [Prompt, CopyPrompt]);
        asked[0].Should().Contain(link);
        if (copy != MessageBoxResult.None) asked[1].Should().Contain(far);
        TargetOf(link).Should().Be(copy == MessageBoxResult.Yes ? null : far);
        File.ReadAllText(far).Should().NotContain("' from");
    }

    // The project file's own tab writes that file by itself.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(MessageBoxResult.No)]
    [InlineData(MessageBoxResult.Yes)]
    public async Task The_project_file_tab_asks_too(MessageBoxResult answer)
    {
        var (link, real) = (At("Q.vbp"), Path.Join(Common, "Real.vbp"));
        File.WriteAllText(real, "Type=Exe\r\nName=\"R\"\r\n");
        File.CreateSymbolicLink(link, real);
        var service = Service();
        await service.OpenProject(real);
        await service.OpenProject(link);
        answers.Enqueue(answer);

        (await service.MayWriteProjectFile(loaded[1], link)).Should().Be(answer == MessageBoxResult.Yes);

        asked.Should().ContainSingle().Which.Should().StartWith(CopyPrompt).And.Contain(real);
    }

    // Only carried, and in no question by itself. A module that's a link to it would still bring what it holds into the folder.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task A_carried_file_outside_that_a_module_links_to_is_asked_about()
    {
        var notes = Path.Join(Common, "Notes.txt");
        PutReal(notes);
        File.CreateSymbolicLink(Linked, notes);
        var (service, project) = await OpenedWith("Linked.bas");
        project.AddRelatedDocument(new RelatedDocumentDefinition(project, "Notes.txt", notes));
        Edit(project, "Linked");
        answers.Enqueue(MessageBoxResult.No);

        await service.SaveModule(Member(project, "Linked"), saveAs: false);

        asked.Should().ContainSingle().Which.Should().StartWith(CopyPrompt).And.Contain(notes);
        TargetOf(Linked).Should().Be(notes);
    }

    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task An_automation_callers_save_is_refused_and_told_which_file_it_would_copy()
    {
        File.CreateSymbolicLink(Linked, Outside);
        File.CreateSymbolicLink(At("Second.bas"), Outside);
        var (service, project) = await OpenedWith("Linked.bas", "Second.bas");
        Edit(project, "Linked");
        new OutsideSaveConsent(() => new ConsentStore(ConsentFile)).Grant(ProjectFile, Outside);

        (await FluentActions.Awaiting(() => service.SaveModule(Member(project, "Linked"), saveAs: false, interactive: false)).Should().ThrowAsync<InvalidOperationException>())
            .WithMessage($"*Linked.bas is a link to {Outside}*copy what that file holds into the project's folder*nothing was written*");

        asked.Should().BeEmpty();
        TargetOf(Linked).Should().Be(Outside);
    }

    // One Yes is for one file. The link comes back, as with a switch of branch, and leads to another.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_yes_to_one_copy_is_none_to_another(bool sameFile)
    {
        var second = sameFile ? Outside : Path.Join(Common, "Second.bas");
        if (!sameFile) File.Copy(Outside, second);
        File.CreateSymbolicLink(Linked, Outside);
        File.CreateSymbolicLink(At("Second.bas"), Outside);
        var (service, project) = await OpenedWith("Linked.bas", "Second.bas");
        Edit(project, "Linked");
        answers.Enqueue(MessageBoxResult.Yes);
        (await service.SaveModule(Member(project, "Linked"), saveAs: false)).Should().BeTrue();
        foreach (var link in new[] { Linked, At("Second.bas") })
        {
            File.Delete(link);
            File.CreateSymbolicLink(link, second);
        }

        Edit(project, "Linked");
        await service.SaveModule(Member(project, "Linked"), saveAs: false);

        asked.Should().HaveCount(sameFile ? 1 : 2);
        asked[^1].Should().Contain(second);
        TargetOf(Linked).Should().Be(sameFile ? null : second);
    }

    // The other form is open and isn't part of the save. Its lines name places in the pictures as they are.
    [AvaloniaFact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task Pictures_that_another_open_form_has_stay_as_they_are_when_the_link_to_them_is_saved()
    {
        PutPictureForm("Real");
        PutPictureForm("Linked");
        File.Delete(At("Linked.frx"));
        File.CreateSymbolicLink(At("Linked.frx"), "Real.frx");
        File.WriteAllText(ProjectFile, "Type=Exe\r\nForm=Linked.frm\r\nForm=Real.frm\r\nName=\"P\"\r\n");
        var (service, project) = await Opened();
        var form = project.Forms.Single(one => one.Name == "Linked");
        form.UpdateComponents([form.Components[0], form.Components[2]]);

        (await service.SaveForm(form, saveAs: false)).Should().BeTrue();

        TargetOf(At("Linked.frx")).Should().BeNull();
        File.ReadAllBytes(At("Linked.frx")).Should().Equal(Picture(2));
        File.ReadAllBytes(At("Real.frx")).Should().Equal([.. Picture(1), .. Picture(2)]);
    }

    private static byte[] Picture(byte fill) => [28, 0, 0, 0, 0x6c, 0x74, 0, 0, 20, 0, 0, 0, .. Enumerable.Repeat(fill, 20)];

    private void PutPictureForm(string name)
    {
        File.WriteAllBytes(At(name + ".frx"), [.. Picture(1), .. Picture(2)]);
        File.WriteAllText(At(name + ".frm"),
            $"VERSION 5.00\r\nBegin VB.Form {name} \r\n   Caption         =   \"{name}\"\r\n   ClientHeight    =   3000\r\n   ClientWidth     =   4000\r\n"
            + string.Concat(new[] { "0000", "0020" }.Select((place, i) => $"   Begin VB.Image Image{i + 1} \r\n      Height          =   480\r\n      Left            =   0\r\n"
                + $"      Picture         =   \"{name}.frx\":{place}\r\n      Top             =   {i * 480}\r\n      Width           =   480\r\n   End\r\n"))
            + $"End\r\nAttribute VB_Name = \"{name}\"\r\n", Encoding.Latin1);
    }

    // The link itself is outside the folder, through a folder that's a link, and leads back inside. The new file would be outside, so that's asked about.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(MessageBoxResult.No)]
    [InlineData(MessageBoxResult.Yes)]
    public async Task The_question_is_about_the_file_that_would_be_written(MessageBoxResult answer)
    {
        var outside = Path.Join(Common, "Linked.bas");
        PutReal(At("Real.bas"));
        Directory.CreateSymbolicLink(At("shared"), Common);
        File.CreateSymbolicLink(outside, At("Real.bas"));
        var (service, project) = await OpenedWith(Path.Join("shared", "Linked.bas"), "Real.bas");
        Edit(project, "Linked", "Real");
        answers.Enqueue(answer);

        await service.SaveProject(project, saveAs: false);

        asked.Should().ContainSingle().Which.Should().Contain(outside);
        TargetOf(outside).Should().Be(answer == MessageBoxResult.Yes ? null : At("Real.bas"));
        File.ReadAllText(At("Real.bas")).Should().Contain("' from Real").And.NotContain("' from Linked");
        service.HasUnsavedChanges(Member(project, "Linked")).Should().Be(answer == MessageBoxResult.No);
    }

    // A project's own file as well, saved with the other project or alone while that one is open.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Two_projects_with_one_file_behind_them_each_get_their_own(bool linkFirst, bool alone)
    {
        var other = At("Q.vbp");
        var (service, project) = await OpenedWith("Main.bas");
        File.CreateSymbolicLink(other, "P.vbp");
        await service.OpenProject(other);
        var linked = loaded[1];
        (project.Description, linked.Description) = ("eins", "zwei");
        if (linkFirst) loaded.Reverse();
        PickAGroupFile();

        if (alone) await service.SaveProject(linked, saveAs: false);
        else await service.SaveAllProjects(saveAs: false);

        TargetOf(other).Should().BeNull();
        File.ReadAllText(ProjectFile).Contains("eins").Should().Be(!alone);
        File.ReadAllText(ProjectFile).Should().NotContain("zwei");
        File.ReadAllText(other).Should().Contain("zwei").And.NotContain("eins");
    }

    // A carried file's editor follows a link always, and it's the file behind that it's asked about. The other's change isn't lost without a question, since the editor
    // looks at the file before it writes.
    [AvaloniaFact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task A_carried_file_is_still_asked_about_where_its_written()
    {
        var notes = Path.Join(Common, "Notes.txt");
        File.WriteAllText(notes, "alt");
        File.CreateSymbolicLink(At("Notes.txt"), notes);
        var (service, project) = await OpenedWith("Main.bas");
        var carried = new[] { At("Notes.txt"), notes }.Select(path => new RelatedDocumentDefinition(project, "Notes.txt", path)).ToList();
        foreach (var one in carried)
            project.AddRelatedDocument(one);
        answers.Enqueue(MessageBoxResult.No);

        (await service.MayWriteCarriedFile(carried[0], At("Notes.txt"))).Should().BeFalse();

        asked.Should().ContainSingle().Which.Should().Contain(notes);
    }
}
