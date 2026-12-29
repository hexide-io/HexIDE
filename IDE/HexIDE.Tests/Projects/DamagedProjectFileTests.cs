using System.IO;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A project file that's empty, cut off or full of git's marks opened as an empty project or a mixture of two, without a word,
/// and the next save hid the damage (#8508). And a save wrote back the module that a git branch had deleted (#8586).
/// VB6 SP6, measured on 2026-12-25: it opens none of the files without a line of a project, and asks at each line it can't read.
/// </summary>
public sealed class DamagedProjectFileTests : IDisposable
{
    private const string Whole = "Type=Exe\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n";
    private const string Merging = "Type=Exe\r\nForm=Form1.frm\r\n<<<<<<< HEAD\r\nModule=Module1; Module1.bas\r\n=======\r\n"
        + "Module=Module2; Module2.bas\r\n>>>>>>> zwei\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n";

    private readonly string directory = ResolvedTemp.CreateDirectory("hexide-damaged-");
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly IRecentProjectsService recent = Substitute.For<IRecentProjectsService>();
    private readonly EventBus events = new();
    private readonly List<string> said = [];
    private readonly ProjectManager manager;
    private readonly ProjectService service;
    private Action<FileConflictViewModel> answer = _ => throw new InvalidOperationException("nothing changed, so nothing is asked");

    public DamagedProjectFileTests()
    {
        manager = new ProjectManager(Substitute.For<IEditorService>(), events);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        foreach (var key in new[] { "NoProject", "UnfinishedMerge", "LineNotRead" })
            strings.GetString("Str.ProjectLoad." + key).Returns(key + " {0}" + (key == "UnfinishedMerge" ? " {1}" : ""));
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            said.Add(call.ArgAt<string>(0));
            return MessageBoxResult.Ok;
        });
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
        {
            var question = call.Arg<FileConflictViewModel>();
            var chosen = false;
            question.CloseRequested += result => chosen = result;
            answer(question);
            return chosen;
        });
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, manager, recent,
            Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(), strings, Substitute.For<IHeaderRefresher>(),
            InBoxRegistry.Create());
        Members("");
    }

    public void Dispose() => DirectoryCleanup.DeleteWhenReleased(directory);

    private string FileOf(string name) => Path.Join(directory, name);

    private void Members(string folder)
    {
        Directory.CreateDirectory(FileOf(folder));
        foreach (var name in new[] { "Module1", "Module2" })
            File.WriteAllText(FileOf(Path.Join(folder, name + ".bas")), $"Attribute VB_Name = \"{name}\"\r\nPublic Sub {name}Los()\r\nEnd Sub\r\n");
        File.WriteAllText(FileOf(Path.Join(folder, "Form1.frm")), "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"x\"\r\nEnd\r\n"
            + "Attribute VB_Name = \"Form1\"\r\n");
        File.WriteAllText(FileOf(Path.Join(folder, "Feld.ctl")), "VERSION 5.00\r\nBegin VB.UserControl Feld \r\n   ClientHeight    =   300\r\nEnd\r\n"
            + "Attribute VB_Name = \"Feld\"\r\n");
    }

    private async Task<ProjectDefinition> Open(string text = Whole)
    {
        File.WriteAllText(FileOf("P.vbp"), text);
        await service.OpenProject(FileOf("P.vbp"));
        return manager.LoadedProjects.Single();
    }

    // ── What can't be opened ────────────────────────────────

    public static TheoryData<string, string> NoProjects() => new()
    {
        { "empty", "" },
        { "blank lines", "\r\n   \r\n\r\n" },
        { "one line that says nothing", "Hello\r\n" },
        { "only a section", "[MS Transaction Server]\r\nAutoRefresh=1\r\n" },
        { "random bytes", "" },
    };

    [Theory, MemberData(nameof(NoProjects))]
    public async Task A_file_without_a_line_of_a_project_isnt_opened(string what, string text)
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes(text);
        if (what == "random bytes")
            new Random(8508).NextBytes(bytes = new byte[600]);
        File.WriteAllBytes(FileOf("P.vbp"), bytes);

        var open = () => service.OpenProject(FileOf("P.vbp"));

        await open.Should().ThrowAsync<OperationCanceledException>();
        manager.LoadedProjects.Should().BeEmpty();
        said.Should().Equal("NoProject P.vbp");
        recent.DidNotReceive().Add(Arg.Any<string>());
        File.ReadAllBytes(FileOf("P.vbp")).Should().Equal(bytes);
    }

    // Both sides were loaded, and of a setting that both sides change a save kept the lower one alone.
    [Theory]
    [InlineData(Merging, 3)]
    [InlineData("Type=Exe\r\n||||||| abc123\r\nName=\"P\"\r\n", 2)]
    [InlineData("Type=Exe\r\nName=\"P\"\r\n>>>>>>>", 3)]
    [InlineData("Type=Exe\r\nName=\"P\"\r\n\r\n[MS Transaction Server]\r\n<<<<<<< HEAD\r\nAutoRefresh=1\r\n=======\r\nAutoRefresh=0\r\n>>>>>>> zwei\r\n", 5)]
    public async Task One_with_gits_marks_isnt_opened(string text, int line)
    {
        var open = () => Open(text);

        await open.Should().ThrowAsync<OperationCanceledException>();
        manager.LoadedProjects.Should().BeEmpty();
        said.Should().Equal($"UnfinishedMerge P.vbp {line}");
        File.ReadAllText(FileOf("P.vbp")).Should().Be(text);
    }

    // ── What opens ──────────────────────────────────────────

    [Theory]
    [InlineData("Hello")]
    [InlineData("=======")]
    [InlineData("Modul")]
    [InlineData("=1")]
    [InlineData("Type=Wrong")]
    public async Task A_line_that_cant_be_read_is_named_and_the_rest_opens(string line)
    {
        var project = await Open(Whole + line + "\r\n");

        said.Should().ContainSingle().Which.Should().EndWith("LineNotRead " + line);
        project.Forms.Should().ContainSingle();
        project.Modules.Should().ContainSingle();
        project.Description = "neu";
        await service.SaveProject(project, saveAs: false);
        if (!line.StartsWith("Type", StringComparison.Ordinal))
            File.ReadAllLines(FileOf("P.vbp")).Should().Contain(line, "a save doesn't hide it");
    }

    [Theory]
    [InlineData("Form=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n")]   // no Type: VB6 takes it for a Standard EXE
    [InlineData("Type=Exe\r\n")]
    [InlineData(Whole + "FavorPentiumPro(tm)=0\r\n")]   // VB6 writes this one itself, into nearly every project file
    [InlineData(Whole + "FavorPentiumPro(tm)=-1\r\nSome Add-in's own key=1\r\n")]
    [InlineData("Type=Exe\r\nForm=Form1.frm\r\nStartup=\"For")]
    [InlineData(Whole + "HelpFile=\"\"\r\nExeName32=\"P.exe\"\r\nCondComp=\"A = 1\"\r\nObject={831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0; MSCOMCTL.OCX\r\n\r\n[Tail]\r\nHello=1\r\n")]
    public async Task What_VB6_opens_without_a_word_opens_without_one_here(string text)
    {
        (await Open(text)).ProjectType.Should().Be(VBProjectType.EXE);

        said.Should().BeEmpty();
    }

    private const string Section = "\r\n[MS Transaction Server]\r\nAutoRefresh=1\r\n";

    // A power cut can leave zero bytes where the end of a file was. VB6 says that it's corrupt, HexIDE opened it without a word, and a
    // save kept them, so VB6 went on refusing it.
    [Theory]
    [InlineData(Whole, 300, 0, "Chr$(0) × 300")]
    [InlineData(Whole + Section, 300, 0, "Chr$(0) × 300")]
    [InlineData(Whole + Section, 1, 0, "Chr$(0) × 1")]
    [InlineData(Whole + Section, 1, 26, "Chr$(26) × 1")]
    [InlineData(Whole, 1, 0, null)]    // VB6 opens these two
    [InlineData(Whole, 1, 26, null)]
    public async Task Zero_bytes_at_the_end_are_named_and_a_save_leaves_them_out(string text, int count, int character, string? named)
    {
        var project = await Open(text + new string((char)character, count));

        said.Should().HaveCount(named is null ? 0 : 1);
        if (named is not null) said[0].Should().EndWith("LineNotRead " + named);
        project.Forms.Should().ContainSingle();
        project.Modules.Should().ContainSingle();
        project.Description = "neu";
        await service.SaveProject(project, saveAs: false);
        var bytes = File.ReadAllBytes(FileOf("P.vbp"));
        bytes.Should().NotContain([(byte)0]).And.NotContain([(byte)26]);
        if (text.Contains('[')) File.ReadAllText(FileOf("P.vbp")).Should().EndWith(Section);
        said.Clear();
        await service.UnloadAllProjects();
        await service.OpenProject(FileOf("P.vbp"));
        said.Should().BeEmpty();
    }

    // VB6 opens none of these (measured).
    [Theory]
    [InlineData("Hello")]
    [InlineData("=1")]
    public async Task A_sections_line_without_a_key_is_named_and_kept(string line)
    {
        var project = await Open(Whole + Section + line + "\r\n");

        said.Should().ContainSingle().Which.Should().EndWith("LineNotRead " + line);
        project.Description = "neu";
        await service.SaveProject(project, saveAs: false);
        File.ReadAllText(FileOf("P.vbp")).Should().EndWith(Section + line + "\r\n");
    }

    // Further up something may be missing between them, so the line stays.
    [Theory]
    [InlineData("\0\0\0Title=\"T\"", "Chr$(0) × 3 Title=\"T\"")]
    [InlineData("Titel\0\0", "Titel Chr$(0) × 2")]
    [InlineData("[MS Transaction Server]\r\nAuto\0\0Refresh=1", "Auto Chr$(0) × 2 Refresh=1")]
    public async Task Zero_bytes_in_a_line_are_named_and_kept(string lines, string named)
    {
        var project = await Open(Whole + lines + "\r\n");

        said.Should().ContainSingle().Which.Should().EndWith("LineNotRead " + named);
        project.Description = "neu";
        await service.SaveProject(project, saveAs: false);
        File.ReadAllText(FileOf("P.vbp")).Should().Contain(lines);
    }

    // ── In a group, on a reload, and in the project's own tab ───────

    [Fact]
    public async Task The_other_projects_of_a_group_open_and_a_save_goes_on_naming_the_damaged_one()
    {
        foreach (var name in new[] { "A", "B" })
        {
            Members(name);
            File.WriteAllText(FileOf(Path.Join(name, name + ".vbp")), name == "A" ? "" : Whole.Replace("\"P\"", "\"B\""));
        }
        File.WriteAllText(FileOf("G.vbg"), "VBGROUP 5.0\r\nStartupProject=B\\B.vbp\r\nProject=A\\A.vbp\r\n");

        await service.OpenProject(FileOf("G.vbg"));

        manager.LoadedProjects.Should().ContainSingle().Which.Name.Should().Be("B");
        manager.StartupProject!.Name.Should().Be("B");
        said.Should().Equal("NoProject A.vbp");
        await service.SaveAllProjects(saveAs: false);
        File.ReadAllText(FileOf("G.vbg")).Should().Contain("Project=A\\A.vbp").And.Contain("StartupProject=B\\B.vbp");
        File.ReadAllText(FileOf("A\\A.vbp".Replace('\\', Path.DirectorySeparatorChar))).Should().BeEmpty();
    }

    [Theory]
    [InlineData("", "NoProject P.vbp")]
    [InlineData(Merging, "UnfinishedMerge P.vbp 3")]
    public async Task A_reload_of_one_that_cant_be_opened_keeps_the_open_project(string text, string message)
    {
        var project = await Open();
        project.Description = "ungespeichert";
        File.WriteAllText(FileOf("P.vbp"), text);
        answer = question => question.ReloadAll();

        var save = () => service.SaveProject(project, saveAs: false);

        await save.Should().ThrowAsync<OperationCanceledException>();
        manager.LoadedProjects.Should().ContainSingle().Which.Should().BeSameAs(project);
        project.Description.Should().Be("ungespeichert");
        said.Should().Equal(message);
        File.ReadAllText(FileOf("P.vbp")).Should().Be(text);
    }

    [Theory]
    [InlineData("", "NoProject P.vbp")]
    [InlineData(Merging, "UnfinishedMerge P.vbp 3")]
    public async Task The_projects_own_tab_doesnt_save_what_couldnt_be_opened(string text, string message)
    {
        var project = await Open();

        var applied = await service.ApplyProjectFileText(project, text, File.ReadAllBytes(FileOf("P.vbp")), () => Task.FromResult(true));

        applied.Should().BeFalse();
        said.Should().Equal(message);
        manager.LoadedProjects.Should().ContainSingle().Which.Should().BeSameAs(project);
        File.ReadAllText(FileOf("P.vbp")).Should().Be(Whole);
    }

    // The line is named again as the project is read again, and stays in the file.
    [Theory]
    [InlineData("Hello")]
    [InlineData("=======")]
    [InlineData("Type=Wrong")]
    public async Task The_projects_own_tab_saves_a_file_with_a_line_that_cant_be_read(string line)
    {
        var project = await Open(Whole + line + "\r\n");
        said.Clear();
        var text = Whole + line + "\r\nTitle=\"neu\"\r\n";

        var applied = await service.ApplyProjectFileText(project, text, File.ReadAllBytes(FileOf("P.vbp")), () => Task.FromResult(true));

        applied.Should().BeTrue();
        File.ReadAllText(FileOf("P.vbp")).Should().Be(text);
        manager.LoadedProjects.Should().ContainSingle();
        said.Should().ContainSingle().Which.Should().EndWith("LineNotRead " + line);
    }

    [Fact]
    public async Task The_projects_own_tab_can_mend_a_damaged_file()
    {
        var project = await Open();
        var read = File.ReadAllBytes(FileOf("P.vbp"));
        File.WriteAllText(FileOf("P.vbp"), "");
        answer = question => question.KeepAll();

        var applied = await service.ApplyProjectFileText(project, Whole + "Title=\"heil\"\r\n", read, () => Task.FromResult(true));

        applied.Should().BeTrue();
        said.Should().BeEmpty();
        File.ReadAllText(FileOf("P.vbp")).Should().Contain("Title=\"heil\"");
        manager.LoadedProjects.Should().ContainSingle();
    }

    // ── What a branch deleted ───────────────────────────────

    private const string Four = "Type=Exe\r\nForm=Form1.frm\r\nModule=Module1; Module1.bas\r\nModule=Module2; Module2.bas\r\nUserControl=Feld.ctl\r\n"
        + "Startup=\"Sub Main\"\r\nName=\"P\"\r\n";

    [Theory]
    [InlineData("Module2.bas", "Module=Module2; Module2.bas\r\n")]
    [InlineData("Form1.frm", "Form=Form1.frm\r\n")]
    [InlineData("Feld.ctl", "UserControl=Feld.ctl\r\n")]
    public async Task Save_Project_doesnt_write_back_what_a_branch_deleted(string file, string line)
    {
        var project = await Open(Four);
        var theirs = Four.Replace(line, "Module=Module3; Module3.bas\r\n");
        File.Delete(FileOf(file));
        File.WriteAllText(FileOf("P.vbp"), theirs);

        await service.SaveProject(project, saveAs: false);
        await service.SaveAllProjects(saveAs: false);

        File.Exists(FileOf(file)).Should().BeFalse();
        File.ReadAllText(FileOf("P.vbp")).Should().Be(theirs);
        said.Should().BeEmpty();
    }

    // HexIDE may hold the last copy, and the project needs it.
    [Theory]
    [InlineData("the project file is as it was")]
    [InlineData("the project file changed, and still names it")]
    [InlineData("the project file is damaged")]
    [InlineData("the project file is gone")]
    public async Task Save_Project_writes_back_a_file_that_only_went_missing(string what)
    {
        var project = await Open(Four);
        File.Delete(FileOf("Module2.bas"));
        switch (what)
        {
            case "the project file changed, and still names it": File.AppendAllText(FileOf("P.vbp"), "Title=\"x\"\r\n"); break;
            case "the project file is damaged": File.WriteAllText(FileOf("P.vbp"), ""); break;
            case "the project file is gone": File.Delete(FileOf("P.vbp")); break;
        }

        await service.SaveProject(project, saveAs: false);

        File.ReadAllText(FileOf("Module2.bas")).Should().Contain("Module2Los");
    }

    // Keep My Changes writes the project file with the module's line, so the file has to be there too.
    [Fact]
    public async Task After_Keep_My_Changes_the_project_file_names_no_file_that_isnt_there()
    {
        var project = await Open(Four);
        project.Description = "von hier";
        File.Delete(FileOf("Module2.bas"));
        File.WriteAllText(FileOf("P.vbp"), Four.Replace("Module=Module2; Module2.bas\r\n", ""));
        answer = question => question.KeepAll();

        await service.SaveProject(project, saveAs: false);

        File.ReadAllText(FileOf("P.vbp")).Should().Contain("Module2.bas").And.Contain("von hier");
        File.ReadAllText(FileOf("Module2.bas")).Should().Contain("Module2Los");
    }

    [Fact]
    public async Task An_unsaved_edit_in_a_deleted_module_is_still_saved()
    {
        var project = await Open(Four);
        var module = project.Modules.Single(module => module.Name == "Module2");
        module.UpdateCode(module.Code + "' eine Stunde Arbeit\r\n");
        File.Delete(FileOf("Module2.bas"));
        File.WriteAllText(FileOf("P.vbp"), Four.Replace("Module=Module2; Module2.bas\r\n", ""));

        await service.SaveProject(project, saveAs: false);

        File.ReadAllText(FileOf("Module2.bas")).Should().Contain("eine Stunde Arbeit");
    }
}
