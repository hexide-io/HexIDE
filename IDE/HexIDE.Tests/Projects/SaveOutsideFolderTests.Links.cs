using System.IO;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

// A member that's a link to a file elsewhere (#8756). The question named the file behind the link, and then the save put a file of its own in the link's
// place: the one that was asked about stayed as it was, and other projects that share it never got the change.
public sealed partial class SaveOutsideFolderTests
{
    public static bool CanLink => SymbolicLinks.RunTests;

    private string Linked => Path.Join(Folder, "Linked.bas");

    private async Task<(ProjectService Service, ModuleDefinition Module)> OpenedLink(string target)
    {
        File.CreateSymbolicLink(Linked, target);
        File.WriteAllText(ProjectFile, "Type=Exe\r\nModule=Main; Main.bas\r\nModule=Util; Linked.bas\r\nName=\"P\"\r\n");
        var (service, project) = await Opened();
        var module = Module(project, "Util");
        module.UpdateCode(module.Code + "' neu\r\n");
        return (service, module);
    }

    private static string? TargetOf(string link) => new FileInfo(link).LinkTarget;

    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_link_to_a_file_outside_is_written_through_after_a_yes(bool relative)
    {
        var target = relative ? Path.Join("..", "Common", "Util.bas") : Outside;
        var (service, module) = await OpenedLink(target);
        answers.Enqueue(MessageBoxResult.Yes);

        (await service.SaveModule(module, saveAs: false)).Should().BeTrue();

        asked.Should().ContainSingle().Which.Should().Contain(Outside);
        File.ReadAllText(Outside).Should().Contain("'util").And.Contain("' neu");
        TargetOf(Linked).Should().Be(target);
        service.HasUnsavedChanges(module).Should().BeFalse();
        Listing(Folder).Should().Equal("Linked.bas", "Main.bas", "P.vbp");
        Listing(Common).Should().Equal("Util.bas");
    }

    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task After_a_no_neither_is()
    {
        var (service, module) = await OpenedLink(Outside);
        answers.Enqueue(MessageBoxResult.No);

        await service.SaveModule(module, saveAs: false);

        File.ReadAllText(Outside).Should().NotContain("neu");
        TargetOf(Linked).Should().Be(Outside);
        service.HasUnsavedChanges(module).Should().BeTrue();
    }

    // One that stays in the project's folder asks nothing, and a link to a link is followed to the end.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task One_inside_the_folder_is_written_through_without_a_question()
    {
        var real = Path.Join(Folder, "src", "Real.bas");
        Directory.CreateDirectory(Path.GetDirectoryName(real)!);
        File.WriteAllText(real, "Attribute VB_Name = \"Util\"\r\n'util\r\n");
        File.CreateSymbolicLink(Path.Join(Folder, "between"), real);
        var (service, module) = await OpenedLink("between");

        (await service.SaveModule(module, saveAs: false)).Should().BeTrue();

        asked.Should().BeEmpty();
        File.ReadAllText(real).Should().Contain("' neu");
        TargetOf(Linked).Should().Be("between");
        TargetOf(Path.Join(Folder, "between")).Should().Be(real);
    }

    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task A_project_file_thats_a_link_is_written_through()
    {
        var real = Path.Join(Folder, "real.txt");
        File.Move(ProjectFile, real);
        File.CreateSymbolicLink(ProjectFile, real);
        var (service, project) = await Opened();
        project.Description = "neu";

        await service.SaveProject(project, saveAs: false);

        File.ReadAllText(real).Should().Contain("Description=\"neu\"");
        TargetOf(ProjectFile).Should().Be(real);
    }

    // A lone project has no group's folder to be judged against, so it's its own (hexide-sign's review).
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(MessageBoxResult.No)]
    [InlineData(MessageBoxResult.Yes)]
    public async Task A_project_file_that_leads_out_of_its_folder_is_asked_about(MessageBoxResult answer)
    {
        var real = Path.Join(Common, "real.vbp");
        File.Move(ProjectFile, real);
        File.CreateSymbolicLink(ProjectFile, real);
        var (service, project) = await Opened();
        project.Description = "neu";
        answers.Enqueue(answer);

        await service.SaveProject(project, saveAs: false);

        asked.Should().ContainSingle().Which.Should().Contain("P.vbp").And.Contain(Folder).And.Contain(real);
        File.ReadAllText(real).Contains("neu").Should().Be(answer == MessageBoxResult.Yes);
        TargetOf(ProjectFile).Should().Be(real);
        service.HasUnsavedChanges(project).Should().Be(answer == MessageBoxResult.No);
        status.Count(text => text.StartsWith("Str.StatusBar.SaveOutside.NotSaved")).Should().Be(answer == MessageBoxResult.No ? 1 : 0);

        project.Description = "neuer";
        await service.SaveProject(project, saveAs: false);
        asked.Should().HaveCount(answer == MessageBoxResult.Yes ? 1 : 2, "a Yes is kept");
    }

    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task So_is_a_member_of_a_project_with_no_file_yet()
    {
        var (_, opened) = await Opened();
        var project = new ProjectDefinition(VBProjectType.EXE, "Neu") { Format = opened.Format };
        loaded.Clear();   // The other project has that file itself, and then the link is replaced.
        loaded.Add(project);
        File.CreateSymbolicLink(Linked, Outside);
        var module = new ModuleDefinition(project, "Util", ModuleKind.StandardModule) { AbsolutePath = Linked };
        module.UpdateCode("' neu\r\n");
        project.AddModule(module);

        await Service().SaveModule(module, saveAs: false);

        asked.Should().ContainSingle().Which.Should().Contain("Linked.bas").And.Contain(Outside);
        File.ReadAllText(Outside).Should().NotContain("neu");
        TargetOf(Linked).Should().Be(Outside);
    }

    // What a save noted about its files is for that save only.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task The_project_file_tab_writes_a_link_that_came_after_the_last_save()
    {
        projects.When(manager => manager.UnloadProject(Arg.Any<ProjectDefinition>())).Do(call => loaded.Remove(call.Arg<ProjectDefinition>()));
        var (service, project) = await Opened();
        project.Description = "eins";
        await service.SaveProject(project, saveAs: false);
        var real = Path.Join(Folder, "real.txt");
        File.Move(ProjectFile, real);
        File.CreateSymbolicLink(ProjectFile, real);

        var text = File.ReadAllText(real).Replace("eins", "zwei");
        (await service.ApplyProjectFileText(project, text, File.ReadAllBytes(real), () => Task.FromResult(true))).Should().BeTrue();

        File.ReadAllText(real).Should().Contain("zwei");
        TargetOf(ProjectFile).Should().Be(real);
    }

    // Whenever the link changes after the Yes, no file is written that no question has named (hexide-sign's review).
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task No_moment_after_the_yes_lets_it_lead_elsewhere_unasked(bool sameContent)
    {
        var looks = 0;
        for (var (at, changed) = (1, true); changed; at++)
        {
            using var one = new SaveOutsideFolderTests();
            var elsewhere = Path.Join(one.root, "Elsewhere.bas");
            var (service, module) = await one.OpenedLink(one.Outside);
            if (sameContent) File.Copy(one.Outside, elsewhere);
            else File.WriteAllText(elsewhere, "somebody's own\r\n");
            one.answers.Enqueue(MessageBoxResult.Yes);
            changed = false;
            var (seen, armed) = (0, false);
            one.whileAsking = () => armed = true;
            var attributesOf = LocalPath.Attributes;
            LocalPath.Attributes = path =>
            {
                var attributes = attributesOf(path);
                if (armed && !changed && path == one.Linked && ++seen == at)
                {
                    changed = true;
                    File.Delete(one.Linked);
                    File.CreateSymbolicLink(one.Linked, elsewhere);
                }
                return attributes;
            };
            try { await service.SaveModule(module, saveAs: false); }
            finally { LocalPath.Attributes = attributesOf; }

            if (!changed)
                break;
            looks = at;
            File.ReadAllText(elsewhere).Should().NotContain("' neu", "it changed at look {0}, and the one Yes was about another file", at);
            File.ReadAllText(one.Outside).Should().NotContain("' neu", "it changed at look {0}", at);
            service.HasUnsavedChanges(module).Should().BeTrue();
        }
        looks.Should().BeGreaterThan(8);
    }

    // Nothing asks the other computer anything, though the file was an ordinary one until the last moment.
    [WindowsOnlyFact]
    public async Task One_that_becomes_a_link_to_another_computer_as_its_written_isnt_followed()
    {
        var (service, project) = await Opened();
        var module = Module(project, "Main");
        module.UpdateCode(module.Code + "' neu\r\n");
        const string target = @"\\203.0.113.77\s\Main.bas";
        AtomicFileWriter.OpenStream.Value = temp =>
        {
            File.Delete(Inside);
            File.CreateSymbolicLink(Inside, target);
            return new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        };

        try { await service.SaveModule(module, saveAs: false); }
        finally { AtomicFileWriter.OpenStream.Value = null; }

        TargetOf(Inside).Should().Be(target);
        service.HasUnsavedChanges(module).Should().BeTrue();
        status.Should().Contain(text => text.StartsWith("Str.StatusBar.SaveOutside.NotLocal"));
    }

    // Whoever picks a name means that name, and nobody has named the file that a link there leads to. That can be somebody's own, or another member's (hexide-sign's
    // review). So the link is replaced by a file, also where it's the member's own.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData("a file outside")]
    [InlineData("a file beside it")]
    [InlineData("another member outside, which may be written")]
    [InlineData("its own file")]
    public async Task A_link_at_a_picked_name_is_replaced(string to)
    {
        var target = to switch
        {
            "a file outside" => Path.Join(Common, "Theirs.bas"),
            "a file beside it" => Path.Join(Folder, "Theirs.bas"),
            _ => Outside
        };
        if (target != Outside) File.WriteAllText(target, "theirs");
        var picked = Path.Join(Folder, "Neu.bas");
        if (to == "its own file")
            (picked, _) = (Linked, await OpenedLink(Outside));
        else
            File.CreateSymbolicLink(picked, target);
        var (service, project) = await Opened();
        new OutsideSaveConsent(() => new ConsentStore(ConsentFile)).Grant(ProjectFile, Outside);
        var before = File.ReadAllBytes(target);
        var module = Module(project, to == "its own file" ? "Util" : "Main");
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(picked);

        (await service.SaveModule(module, saveAs: true)).Should().BeTrue();
        module.UpdateCode(module.Code + "' neu\r\n");
        (await service.SaveModule(module, saveAs: false)).Should().BeTrue();

        asked.Should().BeEmpty();
        File.ReadAllBytes(target).Should().Equal(before);
        TargetOf(picked).Should().BeNull();
        File.ReadAllText(picked).Should().Contain("' neu");
        new OutsideSaveConsent(() => new ConsentStore(ConsentFile)).Kept().Should().ContainSingle("the pick is no consent for what the link led to");
    }

    // A pick outside the project's folder is one for later saves, by the name the file has then.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_name_picked_outside_the_folder_is_consent_for_that_name(bool link)
    {
        var (picked, real) = (Path.Join(Common, "Neu.bas"), Path.Join(root, "Real.bas"));
        if (link)
        {
            File.WriteAllText(real, "real");
            File.CreateSymbolicLink(picked, real);
        }
        var (service, project) = await Opened();
        var module = Module(project, "Main");
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(picked);

        (await service.SaveModule(module, saveAs: true)).Should().BeTrue();
        module.UpdateCode(module.Code + "' neu\r\n");
        (await service.SaveModule(module, saveAs: false)).Should().BeTrue();

        asked.Should().BeEmpty();
        File.ReadAllText(picked).Should().Contain("' neu");
        if (link) File.ReadAllText(real).Should().Be("real");
        new OutsideSaveConsent(() => new ConsentStore(ConsentFile)).Kept().Should().ContainSingle().Which.Target.Should().Be(picked);
    }

    // The save of a whole project into a folder asks before it replaces what's there, and names what it would write: a link there, or the file behind it where the
    // folder is the project's own and the link its member.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(false, MessageBoxResult.No)]
    [InlineData(false, MessageBoxResult.Yes)]
    [InlineData(true, MessageBoxResult.No)]
    [InlineData(true, MessageBoxResult.Yes)]
    public async Task A_save_into_a_folder_names_what_it_would_write(bool ownFolder, MessageBoxResult answer)
    {
        var into = ownFolder ? Folder : Path.Join(root, "Into");
        var link = Path.Join(into, "Util.bas");
        Directory.CreateDirectory(into);
        File.CreateSymbolicLink(link, Outside);
        if (ownFolder) File.WriteAllText(ProjectFile, "Type=Exe\r\nModule=Main; Main.bas\r\nModule=Util; Util.bas\r\nName=\"P\"\r\n");
        var (service, project) = await Opened();
        Module(project, "Util").UpdateCode(Module(project, "Util").Code + "' neu\r\n");
        var questions = new List<string>();
        windows.MessageBox("").ReturnsForAnyArgs(call => { questions.Add(call.ArgAt<string>(0)); return answer; });

        var save = () => service.SaveProjectToDirectory(project, into);
        if (answer == MessageBoxResult.Yes) await save();
        else await save.Should().ThrowAsync<OperationCanceledException>();

        questions.Should().ContainSingle();
        questions[0].Split(Environment.NewLine).Select(line => line.Split(' ')[^1]).Should().Contain(ownFolder ? Outside : link).And.NotContain(ownFolder ? link : Outside);
        File.ReadAllText(Outside).Contains("' neu").Should().Be(ownFolder && answer == MessageBoxResult.Yes);
        TargetOf(link).Should().Be(ownFolder || answer == MessageBoxResult.No ? Outside : null);
        File.ReadAllText(link).Contains("' neu").Should().Be(answer == MessageBoxResult.Yes);
    }

    // One to another computer is there without asking that computer, and is replaced by a file of the project's own.
    [WindowsOnlyFact]
    public async Task A_save_into_a_folder_doesnt_follow_a_link_there_to_another_computer()
    {
        var into = Path.Join(root, "Into");
        var link = Path.Join(into, "Main.bas");
        Directory.CreateDirectory(into);
        var (service, project) = await Opened();
        File.CreateSymbolicLink(link, @"\\203.0.113.77\s\Main.bas");
        var questions = new List<string>();
        windows.MessageBox("").ReturnsForAnyArgs(call => { questions.Add(call.ArgAt<string>(0)); return MessageBoxResult.Yes; });

        var network = await NetworkReadsDuring(() => service.SaveProjectToDirectory(project, into));

        network.Should().BeEmpty();
        questions.Should().ContainSingle().Which.Should().EndWith(link);
        TargetOf(link).Should().BeNull();
        File.ReadAllText(link).Should().Contain("'main");
    }

    // Through a folder that's a link a save has always gone, and the file there is replaced as any other.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task A_file_in_a_linked_folder_is_saved_as_before()
    {
        Directory.CreateSymbolicLink(Path.Join(Folder, "shared"), Common);
        File.WriteAllText(ProjectFile, "Type=Exe\r\nModule=Util; shared\\Util.bas\r\nName=\"P\"\r\n");
        var (service, project) = await Opened();
        var module = Module(project, "Util");
        module.UpdateCode(module.Code + "' neu\r\n");
        answers.Enqueue(MessageBoxResult.Yes);

        (await service.SaveModule(module, saveAs: false)).Should().BeTrue();

        File.ReadAllText(Outside).Should().Contain("' neu");
        TargetOf(Outside).Should().BeNull();
        new DirectoryInfo(Path.Join(Folder, "shared")).LinkTarget.Should().Be(Common);
    }

    // The answer was about one file. The link changes as that answer is kept, or while the new text is written.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true, MessageBoxResult.No)]
    [InlineData(true, MessageBoxResult.Yes)]
    [InlineData(false, MessageBoxResult.No)]
    [InlineData(false, MessageBoxResult.Yes)]
    public async Task One_that_leads_elsewhere_by_then_is_asked_about_again(bool asItsWritten, MessageBoxResult second)
    {
        var elsewhere = Path.Join(root, "Elsewhere.bas");
        var (service, module) = await OpenedLink(Outside);
        File.Copy(Outside, elsewhere);
        answers.Enqueue(MessageBoxResult.Yes);
        answers.Enqueue(second);
        var changed = false;
        AtomicFileWriter.OpenStream.Value = temp =>
        {
            if (temp.StartsWith(Common) == asItsWritten && !changed && (changed = true))
            {
                File.Delete(Linked);
                File.CreateSymbolicLink(Linked, elsewhere);
            }
            return new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        };

        try { await service.SaveModule(module, saveAs: false); }
        finally { AtomicFileWriter.OpenStream.Value = null; }

        asked.Should().HaveCount(2);
        asked[1].Should().Contain(elsewhere);
        File.ReadAllText(Outside).Should().NotContain("neu", "it's no longer the module's file");
        File.ReadAllText(elsewhere).Contains("' neu").Should().Be(second == MessageBoxResult.Yes);
        TargetOf(Linked).Should().Be(elsewhere);
        service.HasUnsavedChanges(module).Should().Be(second == MessageBoxResult.No);
        Listing(Common).Should().Equal("Util.bas");
    }

    // A link that leads nowhere may name anything, and a save makes no file there. So the module gets one of its own, as before.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_whose_file_has_gone(bool folderToo)
    {
        var target = Path.Join(root, "away", "Util.bas");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(Outside, target);
        var (service, module) = await OpenedLink(target);
        File.Delete(target);
        if (folderToo) Directory.Delete(Path.GetDirectoryName(target)!);
        answers.Enqueue(MessageBoxResult.Yes);

        (await service.SaveModule(module, saveAs: false)).Should().BeTrue();

        asked.Should().ContainSingle().Which.Should().Contain(target);
        File.Exists(target).Should().BeFalse();
        Directory.Exists(Path.GetDirectoryName(target)).Should().Be(!folderToo);
        File.ReadAllText(Linked).Should().Contain("' neu");
        TargetOf(Linked).Should().BeNull();
    }

    // Each half by itself: here only the pictures are shared.
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public void A_companion_is_judged_by_its_own_link()
    {
        var companion = Path.Join(Common, "Form1.frx");
        File.WriteAllBytes(companion, [1, 2, 3]);
        File.CreateSymbolicLink(Path.Join(Folder, "Form1.frx"), companion);
        File.WriteAllText(Path.Join(Folder, "Form1.frm"), "");

        ConfinedPath.Behind(Path.Join(Folder, "Form1.frx"), null).File.Should().Be(companion);
        ConfinedPath.Behind(Path.Join(Folder, "Form1.frm"), null).File.Should().Be(Path.Join(Folder, "Form1.frm"));
    }

    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public void One_that_leads_round_in_a_circle_or_off_this_computer_isnt_followed()
    {
        var (one, two) = (Path.Join(Folder, "one"), Path.Join(Folder, "two"));
        File.CreateSymbolicLink(one, two);
        File.CreateSymbolicLink(two, one);
        ConfinedPath.Behind(one, null).File.Should().Be(one);

        var attributesOf = LocalPath.Attributes;
        LocalPath.Attributes = path => path.StartsWith(Common, StringComparison.OrdinalIgnoreCase)
            ? throw new IOException("stands in for a computer the walk won't contact") : attributesOf(path);
        try
        {
            File.CreateSymbolicLink(Linked, Outside);
            ConfinedPath.Behind(Linked, null).File.Should().Be(Linked);
        }
        finally { LocalPath.Attributes = attributesOf; }
    }

    [AvaloniaFact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task A_carried_file_is_written_through_too()
    {
        var (service, project) = await Opened();
        var (link, notes) = (Path.Join(Folder, "Notes.txt"), Path.Join(Common, "Notes.txt"));
        File.WriteAllText(notes, "alt");
        File.CreateSymbolicLink(link, notes);
        answers.Enqueue(MessageBoxResult.Yes);
        using var editor = new RelatedDocumentEditorViewModel(Substitute.For<ILspClient>(), windows,
                Substitute.For<HexIDE.Localization.ILocalizationService>(), Substitute.For<ISettingsService>(), editors: null)
            .Initialize(new RelatedDocumentDefinition(project, "Notes.txt", link));
        editor.WriteGate = (document, path) => service.MayWriteCarriedFile(document, path);
        editor.RecoveryRoot = Path.Join(root, "profile", "copies");
        editor.Document.Text = "neu";

        (await editor.SaveBeforeClosingAsync()).Should().BeTrue();

        asked.Should().ContainSingle().Which.Should().Contain(notes);
        File.ReadAllText(notes).Should().Be("neu");
        TargetOf(link).Should().Be(notes);
        Listing(Common).Should().Equal("Notes.txt", "Util.bas");
        Directory.GetFiles(editor.RecoveryRoot, "*.recovery", SearchOption.AllDirectories).Should().ContainSingle();
    }

    // The answer was about one file. Where the link changes while the new text is written, it's asked about again, as for a module. Where it changes as that answer is
    // kept, the save ends there and the edit stays.
    [AvaloniaTheory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    [InlineData(true, MessageBoxResult.No)]
    [InlineData(true, MessageBoxResult.Yes)]
    [InlineData(false, MessageBoxResult.None)]
    public async Task A_carried_file_that_leads_elsewhere_by_then_isnt_written_there(bool asItsWritten, MessageBoxResult second)
    {
        var (service, project) = await Opened();
        var (link, notes, elsewhere) = (Path.Join(Folder, "Notes.txt"), Path.Join(Common, "Notes.txt"), Path.Join(root, "Elsewhere.txt"));
        File.WriteAllText(notes, "alt");
        File.WriteAllText(elsewhere, "alt");
        File.CreateSymbolicLink(link, notes);
        answers.Enqueue(MessageBoxResult.Yes);
        if (asItsWritten) answers.Enqueue(second);
        using var editor = new RelatedDocumentEditorViewModel(Substitute.For<ILspClient>(), windows,
                Substitute.For<HexIDE.Localization.ILocalizationService>(), Substitute.For<ISettingsService>(), editors: null)
            .Initialize(new RelatedDocumentDefinition(project, "Notes.txt", link));
        editor.WriteGate = (document, path) => service.MayWriteCarriedFile(document, path);
        editor.RecoveryRoot = Path.Join(root, "profile", "copies");
        editor.Document.Text = "neu";
        var changed = false;
        AtomicFileWriter.OpenStream.Value = temp =>
        {
            if (temp.StartsWith(Common) == asItsWritten && !changed && (changed = true))
            {
                File.Delete(link);
                File.CreateSymbolicLink(link, elsewhere);
            }
            return new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        };

        try { (await editor.SaveBeforeClosingAsync()).Should().Be(second == MessageBoxResult.Yes); }
        finally { AtomicFileWriter.OpenStream.Value = null; }

        changed.Should().BeTrue();
        asked.Should().HaveCount(asItsWritten ? 2 : 1);
        asked[^1].Should().Contain(asItsWritten ? elsewhere : notes);
        editor.IsDirty.Should().Be(second != MessageBoxResult.Yes);
        File.ReadAllText(notes).Should().Be("alt", "it's no longer the project's file");
        File.ReadAllText(elsewhere).Should().Be(second == MessageBoxResult.Yes ? "neu" : "alt");
        TargetOf(link).Should().Be(elsewhere);
        Listing(Common).Should().Equal("Notes.txt", "Util.bas");
    }
}
