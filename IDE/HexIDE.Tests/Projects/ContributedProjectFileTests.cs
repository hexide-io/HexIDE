using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using HexIDE.Forms.ViewModels;
using HexIDE.Localization;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// An add-in's project type that writes its own project file (#3698): what it offers, where and when its writer is asked,
/// and the guards around the write. The writer here renders a format nothing like VB6's: a header line, then each member's
/// path from the project's folder, one to a line.
/// </summary>
public sealed class ContributedProjectFileTests : IDisposable
{
    private static readonly AddinOrigin Provider = new("provider", "A provider");
    private const string Module = "Attribute VB_Name = \"Code\"\r\nSub Main()\r\nEnd Sub\r\n";

    private readonly string _dir = Path.Join(Path.GetTempPath(), "hexide-contributed-project-file-" + Guid.NewGuid().ToString("N"));
    private readonly List<ProjectDefinition> _loaded = [];
    private readonly IWindowManager _windows = Substitute.For<IWindowManager>();
    private readonly ContributedProjects _types = new() { ReadFile = path => Task.FromResult(File.ReadAllBytes(path)) };
    private readonly StandInWriter _writer = new();
    private readonly IProjectManager _projects = Substitute.For<IProjectManager>();
    private readonly ProjectService _service;
    private IAddinProjectChanges? _changes;

    public ContributedProjectFileTests()
    {
        // VB6's files are read by VB6's type, which the composition registers first (#3411 slice 10b).
        Vb6Types.Register(_types, new Vb6ProjectFileFormat());
        Directory.CreateDirectory(_dir);
        File.WriteAllText(CodeFile, Module);
        File.WriteAllText(ProjectFile, "ledger\r\nCode.bas\r\n");

        var projects = _projects;
        projects.LoadedProjects.Returns(_ => _loaded);
        projects.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(call => _loaded.Add(call.Arg<ProjectDefinition>()));
        projects.When(m => m.UnloadProject(Arg.Any<ProjectDefinition>())).Do(call => _loaded.Remove(call.Arg<ProjectDefinition>()));
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() switch
        {
            "Str.Dialog.ProjectGroup.OtherKindRefused" => "{0} refuses {1}",
            "Str.ContributedProject.SavedInPlace" => "{0} is saved where it was opened, because {1} writes its project file only there.",
            "Str.ContributedProject.UnknownFormFormat" => "no installed format reads '{0}' forms",
            "Str.ContributedProject.RenderRefused" => "{0} wasn't written by {1}.",
            "Str.ContributedProject.MemberOverProjectFile" => "{0} would go over {1}.",
            "Str.ContributedProject.MembershipReadOnly" => "{0} is {1}'s to change.",
            "Str.ContributedProject.WithdrawWithChanges" => "{0} has unsaved files: {1}",
            "Str.ContributedProject.WithdrawnWithChanges" => "{0} has gone, and these weren't saved: {1}",
            "Str.ContributedProject.MemberRefused" => "Not opened: {0}",
            var key => key.StartsWith("Str.ContributedProject.", StringComparison.Ordinal) ? key + " {0} {1}" : key,
        });
        _windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>()).Returns(Task.FromResult(MessageBoxResult.Ok));
        _service = new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), _windows,
            Substitute.For<IEventBus>(), projects, Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(), strings,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), contributed: _types);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }

    private string ProjectFile => Path.Join(_dir, "Ledger.sproj");
    private string CodeFile => Path.Join(_dir, "Code.bas");

    private IDisposable Contribute(IProjectFileWriter? writer) =>
        _types.Register(new AddinProjectType("Stand-in projects")
        {
            FileNames = ["*.sproj"],
            ProjectFile = writer,
            OpenAsync = (path, changes, _) =>
            {
                _changes = changes;
                return Task.FromResult(new AddinProjectContent("Ledger") { Members = Listed(path) });
            },
        }, Provider);

    private IDisposable Contribute() => Contribute(_writer);

    // What the add-in reads: each line after the first is a member, from the project's folder.
    private static AddinProjectMember[] Listed(string path) =>
        [.. File.ReadAllLines(path).Skip(1).Where(line => line.Length > 0).Select(line =>
        {
            var full = Path.GetFullPath(Path.Join(Path.GetDirectoryName(path)!, line));
            return new AddinProjectMember(full, Path.GetExtension(full).ToLowerInvariant() switch
            {
                ".bas" => AddinMemberKind.StandardModule,
                ".cls" => AddinMemberKind.ClassModule,
                _ => AddinMemberKind.Other,
            });
        })];

    private async Task<ProjectDefinition> Opened()
    {
        await _service.OpenProject(ProjectFile);
        return _loaded.Should().ContainSingle().Subject;
    }

    // Whether the project's own file is edited, as crash recovery sees it.
    private bool ProjectFileEdited() => _service.CaptureUnsavedWork().SingleOrDefault()?.ProjectFile is not null;

    private string? ProjectFileCopy() => _service.CaptureUnsavedWork().SingleOrDefault()?.ProjectFile?.Text;

    private void PickForSave(string path) =>
        _windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(path);

    private void AnswerConflict(Action<FileConflictViewModel> choose) =>
        _windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(call =>
        {
            var conflict = call.Arg<FileConflictViewModel>();
            var chosen = true;
            conflict.CloseRequested += result => chosen = result;
            choose(conflict);
            return Task.FromResult(chosen);
        });

    private Task ToldOf(string text) => _windows.Received().MessageBox(Arg.Is<string>(said => said.Contains(text)),
        Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(), Arg.Any<Avalonia.Controls.Window?>());

    [AvaloniaFact(Skip = "Unix special files", SkipUnless = nameof(NotOnWindows))]
    public async Task Irregular5974_Contributed_project_baseline_failure_does_not_stop_its_reader()
    {
        _types.ReadFile = new ContributedProjects().ReadFile;
        using var type = _types.Register(new AddinProjectType("Stand-in projects")
        {
            FileNames = ["*.sproj"], ProjectFile = _writer,
            OpenAsync = (_, _, _) => Task.FromResult(new AddinProjectContent("Ledger")),
        }, Provider);
        await using var fifo = await UnixFifo.Create(ProjectFile);
        await fifo.Run(async () =>
        {
            var project = await Opened();
            project.Name.Should().Be("Ledger");
            project.Modules.Should().BeEmpty();
        });
    }

    [AvaloniaFact]
    public async Task A_member_left_out_at_open_cannot_be_lost_by_saving_the_project_file()
    {
        File.AppendAllText(ProjectFile, "Missing.bas\r\n");
        var before = File.ReadAllBytes(ProjectFile);
        _writer.Carries |= ProjectFileParts.References | ProjectFileParts.Properties;
        using var type = Contribute();
        var project = await Opened();
        await ToldOf("Missing.bas");
        project.Modules.Single().UpdateCode("Sub Main()\r\n'edited\r\nEnd Sub\r\n");
        project.SetReferences([new VbReference("probe", "1.0", 0, null, "Probe")]);

        await _service.SaveProject(project, saveAs: false);

        File.ReadAllBytes(ProjectFile).Should().Equal(before);
        File.ReadAllText(CodeFile).Should().Contain("'edited");
        project.Offers.WritesProjectFile.Should().BeFalse();
        project.Offers.ChangesMembership.Should().BeFalse();
        project.Offers.SetsReferences.Should().BeFalse();
        project.Offers.SetsProperties.Should().BeFalse();
        _writer.Renders.Should().Be(0);
    }

    [AvaloniaFact]
    public async Task A_form_with_an_unknown_format_cannot_be_lost_by_saving_the_project_file()
    {
        File.AppendAllText(ProjectFile, "Unknown.frm\r\n");
        File.WriteAllText(Path.Join(_dir, "Unknown.frm"), "unread");
        var before = File.ReadAllBytes(ProjectFile);
        _writer.Carries |= ProjectFileParts.References | ProjectFileParts.Properties;
        var definition = new AddinProjectType("Probe")
        {
            FileNames = ["*.sproj"], ProjectFile = _writer, FormFormat = "absent",
            OpenAsync = (_, _, _) => Task.FromResult(new AddinProjectContent("Ledger")
            {
                Members = [new(CodeFile, AddinMemberKind.StandardModule),
                    new(Path.Join(_dir, "Unknown.frm"), AddinMemberKind.Form)],
            }),
        };
        using var type = _types.Register(definition, Provider);
        var project = await Opened();
        await ToldOf("Unknown.frm");
        project.Modules.Single().UpdateCode("Sub Main()\r\n'edited\r\nEnd Sub\r\n");
        project.SetReferences([new VbReference("probe", "1.0", 0, null, "Probe")]);
        await _service.SaveProject(project, saveAs: false);
        File.ReadAllBytes(ProjectFile).Should().Equal(before);
        File.ReadAllText(CodeFile).Should().Contain("'edited");
        project.Offers.WritesProjectFile.Should().BeFalse();
        project.Offers.ChangesMembership.Should().BeFalse();
        project.Offers.SetsReferences.Should().BeFalse();
        project.Offers.SetsProperties.Should().BeFalse();
    }

    // ── What a type offers ─────────────────────────────────────────────────────────────────────

    [AvaloniaTheory]
    [InlineData(false, ProjectFileParts.None, false, false)]
    [InlineData(true, ProjectFileParts.None, true, false)]
    [InlineData(true, ProjectFileParts.Members, true, true)]
    [InlineData(true, ProjectFileParts.Members | ProjectFileParts.References | ProjectFileParts.Properties, true, true)]
    public async Task A_type_offers_its_project_file_with_what_its_writer_carries(bool hasWriter, ProjectFileParts carries,
        bool writesProjectFile, bool changesMembership)
    {
        _writer.Carries = carries;
        using var type = Contribute(hasWriter ? _writer : null);

        var offers = (await Opened()).Offers;

        offers.WritesProjectFile.Should().Be(writesProjectFile);
        offers.ChangesMembership.Should().Be(changesMembership);
        offers.SetsReferences.Should().Be(hasWriter && carries.HasFlag(ProjectFileParts.References));
        offers.MovesProjectFile.Should().BeFalse();
        offers.SetsProperties.Should().Be(hasWriter && carries.HasFlag(ProjectFileParts.Properties));
        offers.SetsComponents.Should().BeFalse("Components is VB6's project-file text, slice 10's");
        offers.Makes.Should().BeFalse();
        offers.Runs.Should().BeFalse();
    }

    [Fact]
    public void Built_in_projects_offer_moving_their_project_file() =>
        ProjectOffers.Everything.MovesProjectFile.Should().BeTrue();

    [AvaloniaFact]
    public async Task References_are_saved_where_the_writer_carries_them()
    {
        _writer.Carries |= ProjectFileParts.References;
        using var type = Contribute();
        var project = await Opened();
        await _service.EditProjectReferences(project);
        await _windows.Received(1).ShowDialog(Arg.Any<ReferencesViewModel>());
        project.SetReferences([new VbReference("probe", "1.0", 0, null, "Probe library")]);

        await _service.SaveProject(project, saveAs: false);

        File.ReadAllText(ProjectFile).Should().Be("ledger\r\nCode.bas\r\nref Probe library\r\n");
    }

    [AvaloniaFact]
    public async Task References_are_refused_where_the_writer_does_not_carry_them()
    {
        using var type = Contribute();
        await _service.EditProjectReferences(await Opened());

        await ToldOf("Str.ContributedProject.ReferencesReadOnly");
        await _windows.DidNotReceive().ShowDialog(Arg.Any<ReferencesViewModel>());
    }

    [AvaloniaFact]
    public async Task A_contributed_project_reads_its_plain_modules_through_the_IDE_s_format_and_keeps_its_own_forms_and_file()
    {
        using var type = Contribute();
        var project = await Opened();

        project.Format.Should().BeOfType<Vb6ProjectFileFormat>("its plain modules are read and rendered as before #4053");
        project.FormFormat.Should().BeOfType<ContributedFormFormat>();
        project.ProjectFileWriter.Should().NotBeNull();
    }

    [AvaloniaFact]
    public async Task Properties_applied_in_the_dialog_are_saved_where_the_writer_carries_them()
    {
        _writer.Carries |= ProjectFileParts.Properties;
        using var type = Contribute();
        var project = await Opened();
        project.StartsAtSubMain = true;
        _windows.ShowDialog(Arg.Any<ProjectPropertiesViewModel>()).Returns(call =>
        {
            var vm = call.Arg<ProjectPropertiesViewModel>();
            vm.CanSetVb6Properties.Should().BeFalse();
            vm.ProjectName = "Renamed";
            vm.ProjectDescription = "A new description";
            vm.SelectedProjectType = VBProjectType.OleDll;
            vm.SelectedStartupObject = null;
            return Task.FromResult(true);
        });

        await _service.EditProjectProperties(project);
        await _service.SaveProject(project, saveAs: false);

        await _windows.Received(1).ShowDialog(Arg.Any<ProjectPropertiesViewModel>());
        File.ReadAllText(ProjectFile).Should().Be("ledger\r\nCode.bas\r\nname Renamed\r\ndescription A new description\r\n");
        project.ProjectType.Should().Be(VBProjectType.EXE);
        project.StartsAtSubMain.Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_settings_refusal_names_only_the_dialog_refused(bool properties)
    {
        _writer.Carries |= ProjectFileParts.References;
        using var type = Contribute();
        var project = await Opened();

        if (properties)
            await _service.EditProjectProperties(project);
        else
            await _service.EditProjectComponents(project);

        await ToldOf(properties ? "Str.ContributedProject.PropertiesReadOnly" : "Str.ContributedProject.ComponentsReadOnly");
        await _windows.DidNotReceive().ShowDialog(Arg.Any<ProjectPropertiesViewModel>());
        await _windows.DidNotReceive().ShowDialog(Arg.Any<ComponentsViewModel>());
    }

    [AvaloniaFact]
    public async Task References_applied_in_the_dialog_reach_the_next_render()
    {
        _writer.Carries |= ProjectFileParts.References;
        using var type = Contribute();
        var project = await Opened();
        _windows.ShowDialog(Arg.Any<ReferencesViewModel>()).Returns(call =>
        {
            call.Arg<ReferencesViewModel>().References.Add(new ReferencesReferenceViewModel(
                new VbReference("probe", "1.0", 0, null, "Probe library"), isChecked: true, isBuiltIn: false));
            return Task.FromResult(true);
        });

        await _service.EditProjectReferences(project);
        await _service.SaveProject(project, saveAs: false);

        File.ReadAllText(ProjectFile).Should().Be("ledger\r\nCode.bas\r\nref Probe library\r\n");
    }

    [AvaloniaFact]
    public async Task Save_project_as_refuses_a_mixed_group_with_a_contributed_writer()
    {
        using var type = Contribute();
        var project = await Opened();
        await _service.RemoveDocument(DocumentIdentity.For(project.Modules.Single()));
        var vbp = Path.Join(_dir, "Probe.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nName=\"Probe\"\r\n");
        await _service.OpenProject(vbp);
        var moved = Path.Join(_dir, "Moved.vbp");
        PickForSave(moved);
        _windows.SaveFilePickerAsync(Arg.Is<FilePickerSaveOptions>(options => options.DefaultExtension == "vbg"),
            Arg.Any<string?>()).Returns(Path.Join(_dir, "Group.vbg"));

        var save = () => _service.SaveAllProjects(true);
        (await save.Should().ThrowAsync<ProjectGroupKindRefusal>()).Which.Members.Should().Equal("Ledger (Ledger.sproj)");

        File.Exists(moved).Should().BeFalse();
        File.Exists(Path.Join(_dir, "Group.vbg")).Should().BeFalse();
        project.AbsolutePath.Should().Be(ProjectFile);
        File.ReadAllText(ProjectFile).Should().Be("ledger\r\nCode.bas\r\n");
    }

    [AvaloniaFact]
    public async Task Save_project_as_refuses_a_mixed_group_without_a_contributed_writer()
    {
        using var type = Contribute(null);
        await Opened();
        var before = File.ReadAllBytes(ProjectFile);
        var vbp = Path.Join(_dir, "Probe.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nName=\"Probe\"\r\n");
        await _service.OpenProject(vbp);
        var moved = Path.Join(_dir, "Moved.vbp");
        PickForSave(moved);
        _windows.SaveFilePickerAsync(Arg.Is<FilePickerSaveOptions>(options => options.DefaultExtension == "vbg"),
            Arg.Any<string?>()).Returns(Path.Join(_dir, "Group.vbg"));

        var save = () => _service.SaveAllProjects(true);
        await save.Should().ThrowAsync<ProjectGroupKindRefusal>();

        File.Exists(moved).Should().BeFalse();
        File.ReadAllBytes(ProjectFile).Should().Equal(before);
        File.Exists(Path.Join(_dir, "Group.vbg")).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Save_project_as_with_a_dismissed_picker_writes_nothing_and_names_no_project()
    {
        using var type = Contribute();
        var project = await Opened();
        await _service.RemoveDocument(DocumentIdentity.For(project.Modules.Single()));
        var before = File.ReadAllBytes(ProjectFile);
        var vbp = Path.Join(_dir, "Probe.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nName=\"Probe\"\r\n");
        var vbpBefore = File.ReadAllBytes(vbp);
        await _service.OpenProject(vbp);
        _windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>()).Returns((string?)null);

        var save = () => _service.SaveAllProjects(true);

        await save.Should().ThrowAsync<OperationCanceledException>();
        File.ReadAllBytes(ProjectFile).Should().Equal(before);
        File.ReadAllBytes(vbp).Should().Equal(vbpBefore);
        await _windows.DidNotReceive().MessageBox(Arg.Is<string>(said => said.Contains("is saved where it was opened")),
            Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(), Arg.Any<Avalonia.Controls.Window?>());
    }

    [AvaloniaFact]
    public async Task A_project_opens_unedited_and_its_file_is_written_in_its_writer_s_encoding()
    {
        _writer.Encoding = new UTF8Encoding(true);
        using var type = Contribute();

        var project = await Opened();

        project.TextEncoding.Should().Be(new Vb6TextEncoding(65001, true));
        ProjectFileEdited().Should().BeFalse("a fresh render of what it read is what it rendered at open");
    }

    // ── Membership ─────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task A_module_added_is_saved_and_the_project_file_lists_it()
    {
        _writer.Encoding = new UTF8Encoding(true);
        using var type = Contribute();
        var project = await Opened();
        await _service.AddNewModule(project, "Extra", ModuleKind.StandardModule);
        PickForSave(Path.Join(_dir, "Extra.bas"));

        ProjectFileEdited().Should().BeTrue();
        await _service.SaveProject(project, saveAs: false);

        File.Exists(Path.Join(_dir, "Extra.bas")).Should().BeTrue();
        File.ReadAllBytes(ProjectFile).Should().Equal([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("ledger\r\nCode.bas\r\nExtra.bas\r\n")]);
        ProjectFileEdited().Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_member_removed_is_left_out_of_the_project_file_and_its_own_file_is_kept()
    {
        using var type = Contribute();
        var project = await Opened();

        await _service.RemoveDocument(DocumentIdentity.For(project.Modules.Single()));
        await _service.SaveProject(project, saveAs: false);

        File.ReadAllText(ProjectFile).Should().Be("ledger\r\n");
        File.ReadAllText(CodeFile).Should().Be(Module);
    }

    [AvaloniaFact]
    public async Task A_type_whose_file_carries_no_members_refuses_an_add_and_a_remove()
    {
        _writer.Carries = ProjectFileParts.None;
        using var type = Contribute();
        var project = await Opened();

        var add = () => _service.AddNewModule(project, "Extra", ModuleKind.StandardModule, interactive: false);
        await add.Should().ThrowAsync<InvalidOperationException>();
        await _service.RemoveDocument(DocumentIdentity.For(project.Modules.Single()));

        project.Modules.Should().ContainSingle("a member the project file can't drop isn't dropped");
        await ToldOf("is A provider's to change");
    }

    // ── Where the project file is written ─────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task Save_project_as_writes_the_project_file_where_it_was_opened_and_asks_for_nowhere_else()
    {
        using var type = Contribute();
        var project = await Opened();
        await _service.RemoveDocument(DocumentIdentity.For(project.Modules.Single()));
        var other = Path.Join(_dir, "other");
        PickForSave(Path.Join(other, "Ledger.sproj"));

        await _service.SaveProject(project, saveAs: true);

        File.ReadAllText(ProjectFile).Should().Be("ledger\r\n");
        Directory.GetFiles(_dir, "*.vbg").Should().BeEmpty();
        await _windows.DidNotReceive().MessageBox(Arg.Is<string>(said => said.Contains("as code modules")),
            Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(), Arg.Any<Avalonia.Controls.Window?>());
        Directory.Exists(other).Should().BeFalse();
        await _windows.DidNotReceive().SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>(), Arg.Any<string?>());
    }

    [AvaloniaFact]
    public async Task Writing_the_project_to_another_folder_is_refused_before_anything_is_written()
    {
        using var type = Contribute();
        var project = await Opened();
        var other = Path.Join(_dir, "elsewhere");

        var write = () => _service.SaveProjectToDirectory(project, other);

        await write.Should().ThrowAsync<RenderRefusal>("its project file is written only where it was opened");
        Directory.Exists(other).Should().BeFalse();
        File.ReadAllText(ProjectFile).Should().Be("ledger\r\nCode.bas\r\n");
    }

    [AvaloniaFact]
    public async Task A_module_saved_as_its_project_s_own_file_is_refused_before_anything_is_written()
    {
        using var type = Contribute();
        var project = await Opened();
        PickForSave(ProjectFile);
        // Agree to replacement so the member-over-project refusal is still reached (#4505).
        _windows.MessageBox(Arg.Any<string>(), buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Warning,
            layout: MessageBoxLayout.SecondButtonDefault).Returns(MessageBoxResult.Yes);

        var save = () => _service.SaveModule(project.Modules.Single(), saveAs: true);

        await save.Should().ThrowAsync<MemberOverProjectFileRefusal>();
        File.ReadAllText(ProjectFile).Should().Be("ledger\r\nCode.bas\r\n");
        await ToldOf("Code would go over Ledger.sproj.");
    }

    [AvaloniaFact]
    public async Task A_vbp_project_s_module_saved_over_its_vbp_is_refused_too()
    {
        var vbp = Path.Join(_dir, "Probe.vbp");
        File.WriteAllText(vbp, "Type=Exe\r\nModule=Code; Code.bas\r\nName=\"Probe\"\r\n");
        var before = File.ReadAllBytes(vbp);
        await _service.OpenProject(vbp);
        var project = _loaded.Should().ContainSingle().Subject;
        PickForSave(vbp);
        // Agree to replacement so the member-over-project refusal is still reached (#4505).
        _windows.MessageBox(Arg.Any<string>(), buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Warning,
            layout: MessageBoxLayout.SecondButtonDefault).Returns(MessageBoxResult.Yes);

        var save = () => _service.SaveModule(project.Modules.Single(), saveAs: true);

        await save.Should().ThrowAsync<MemberOverProjectFileRefusal>();
        File.ReadAllBytes(vbp).Should().Equal(before);
    }

    [AvaloniaFact]
    public async Task No_member_is_ever_the_project_file_whichever_route_names_it()
    {
        File.WriteAllText(ProjectFile, "ledger\r\nCode.bas\r\nLedger.sproj\r\n");
        using var type = Contribute();
        var project = await Opened();
        await ToldOf("is the project's own file");

        _changes!.MemberAdded(new AddinProjectMember(ProjectFile, AddinMemberKind.Other));
        _changes.MemberMoved(CodeFile, ProjectFile);
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();

        project.RelatedDocuments.Should().BeEmpty();
        project.Modules.Single().AbsolutePath.Should().Be(CodeFile);
    }

    // ── What an add-in's project may reach (#5959) ─────────────────────────────────────────────

    // Paths an add-in may build from a project file that came with a download, each judged as a .vbp's member line is (#5943):
    // another computer, or on Windows a device or a file stream (#5959). A relative row is in the project's folder. The
    // backslash shapes are Windows': elsewhere a backslash is part of a file's name.
    public static TheoryData<string, AddinMemberKind> Unreachable()
    {
        var rows = new TheoryData<string, AddinMemberKind>
        {
            { "//192.0.2.1/hexide/Remote.bas", AddinMemberKind.StandardModule },
        };
        if (OperatingSystem.IsWindows())
        {
            rows.Add("Sub/COM1.bas", AddinMemberKind.StandardModule);
            rows.Add("AUX.bas", AddinMemberKind.StandardModule);
            rows.Add("Remote.cls:secret", AddinMemberKind.ClassModule);
            rows.Add(@"\\192.0.2.1\hexide\Remote.bas", AddinMemberKind.StandardModule);
            rows.Add(@"\\192.0.2.1\hexide\Remote.frm", AddinMemberKind.Form);
            rows.Add(@"\\192.0.2.1\hexide\Readme.txt", AddinMemberKind.Other);
            rows.Add(@"\\?\UNC\192.0.2.1\hexide\Remote.bas", AddinMemberKind.StandardModule);
            rows.Add(@"\??\UNC\192.0.2.1\hexide\Remote.bas", AddinMemberKind.StandardModule);
        }
        return rows;
    }

    // Records every read, and reads only the project's own files: whatever else is asked for, nothing touches it.
    private List<string> RecordReads()
    {
        var asked = new List<string>();
        _types.ReadFile = path =>
        {
            asked.Add(path);
            return Task.FromResult(path == CodeFile || path == ProjectFile
                ? File.ReadAllBytes(path)
                : "Attribute VB_Name = \"Remote\"\r\n"u8.ToArray());
        };
        return asked;
    }

    private bool OwnFile(string path) => path == CodeFile || path == ProjectFile;

    [AvaloniaTheory]
    [MemberData(nameof(Unreachable))]
    public async Task A_member_the_project_may_not_reach_is_left_out_before_anything_touches_it(string listed, AddinMemberKind kind)
    {
        var member = Path.IsPathFullyQualified(listed) ? listed : Path.Join(_dir, listed.Replace('/', Path.DirectorySeparatorChar));
        var asked = RecordReads();
        var attributes = new List<string>();
        var attributesOf = HexIDE.IO.LocalPath.Attributes;
        HexIDE.IO.LocalPath.Attributes = path =>
        {
            attributes.Add(path);
            return attributesOf(path);
        };
        using var type = _types.Register(new AddinProjectType("Stand-in projects")
        {
            FileNames = ["*.sproj"],
            ProjectFile = _writer,
            OpenAsync = (_, _, _) => Task.FromResult(new AddinProjectContent("Ledger")
            {
                Members = [new(CodeFile, AddinMemberKind.StandardModule), new(member, kind)],
            }),
        }, Provider);
        var before = File.ReadAllBytes(ProjectFile);

        ProjectDefinition project;
        try
        {
            project = await Opened();
        }
        finally
        {
            HexIDE.IO.LocalPath.Attributes = attributesOf;
        }

        await ToldOf("Not opened: " + member);
        asked.Should().Contain(CodeFile).And.OnlyContain(path => OwnFile(path));
        attributes.Should().NotContain(path => path.Contains("192.0.2.1") || path.Contains("COM1") || path.IndexOf(':', 2) >= 0);
        project.Modules.Select(module => module.AbsolutePath).Should().Equal(CodeFile);
        project.Forms.Should().BeEmpty();
        project.RelatedDocuments.Should().BeEmpty();
        // Recorded as listed, for the code-trust question a language server waits on (#7484).
        project.RefusedMembers.Select(r => r.Written).Should().Equal(member);
        // Left out, as a member that can't be read is, so a save can't write the project file without its line.
        project.Offers.WritesProjectFile.Should().BeFalse();
        await _service.SaveProject(project, saveAs: false);
        File.ReadAllBytes(ProjectFile).Should().Equal(before);
    }

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    // Elsewhere than Windows a device's name or a colon is ordinary in a file's name, and refusing it protected nothing
    // while it broke real projects, such as a C project's aux.c (#5959).
    [AvaloniaFact(Skip = "Elsewhere than Windows only.", SkipUnless = nameof(NotOnWindows))]
    public async Task Elsewhere_a_member_named_like_a_device_or_with_a_colon_opens()
    {
        File.WriteAllText(Path.Join(_dir, "aux.c"), "int main(void) { return 0; }\n");
        File.WriteAllText(Path.Join(_dir, "AUX.bas"), "Attribute VB_Name = \"Aux\"\r\n");
        File.WriteAllText(Path.Join(_dir, "Notes:1.txt"), "notes");
        File.WriteAllText(ProjectFile, "ledger\r\nCode.bas\r\naux.c\r\nAUX.bas\r\nNotes:1.txt\r\n");
        using var type = Contribute();

        var project = await Opened();

        project.Modules.Select(module => module.Name).Should().Equal("Code", "Aux");
        project.RelatedDocuments.Select(document => document.Name).Should().Equal("aux.c", "Notes:1.txt");
        project.Offers.WritesProjectFile.Should().BeTrue("nothing was left out");
        project.RefusedMembers.Should().BeEmpty();
    }

    // An add-in's project refusing `remote`, and a .vbp in another folder writing `written`, loaded as HexIDE loads one. Then
    // a Yes about the .vbp's refused member, and what is left of the add-in's project's evidence (#7618).
    private async Task<IReadOnlyList<UntrustedFile>> AfterAYesAboutTheVbp(string remote, string written)
    {
        using var type = Contribute();
        var project = await Opened();
        _changes!.MemberAdded(new AddinProjectMember(remote, AddinMemberKind.StandardModule));
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        project.RefusedMembers.Should().ContainSingle(refused => refused.Where == remote);

        var folder = Path.Join(_dir, "Vbp");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Join(folder, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\nEnd Sub\r\n");
        var vbpPath = Path.Join(folder, "P.vbp");
        File.WriteAllText(vbpPath, $"Type=Exe\r\nModule=Module1; Module1.bas\r\nModule=Remote; {written}\r\nName=\"P\"\r\n");
        var vbp = (await new ProjectLoader().LoadAsync(vbpPath, Substitute.For<IDeserializeErrorSink>())).Project;

        var windows = Substitute.For<IWindowManager>();
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(Task.FromResult(MessageBoxResult.Yes));
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() == "Str.CodeTrust.ReaderPrompt" ? "{0} {1} {2}" : "{0}");
        var trust = new CodeTrust(windows, strings, _ => false);
        (await trust.AskBeforeTellingAsync("Some Server", "P", trust.ReachEvidence(vbp))).Should().BeTrue();
        return trust.ReachEvidence(project);
    }

    [AvaloniaFact]
    public async Task One_answer_covers_a_remote_member_an_add_ins_project_and_a_vbp_both_name()
    {
        // The add-in gives the path in this host's spelling, and the .vbp writes it as VB6 does.
        var remote = OperatingSystem.IsWindows() ? @"\\192.0.2.1\hexide\Remote.bas" : "//192.0.2.1/hexide/Remote.bas";

        (await AfterAYesAboutTheVbp(remote, @"\\192.0.2.1\hexide\Remote.bas")).Should().BeEmpty("the Yes was about the same place");
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    [AvaloniaFact(Skip = "Two spellings of one path are Windows'.", SkipUnless = nameof(OnWindows))]
    public async Task An_add_ins_other_spelling_of_the_remote_member_is_still_asked_about()
    {
        // An add-in's path is kept as the add-in gave it, so forward slashes on Windows are another key: asked again.
        (await AfterAYesAboutTheVbp("//192.0.2.1/hexide/Remote.bas", @"\\192.0.2.1\hexide\Remote.bas"))
            .Should().ContainSingle(file => file.Written == "//192.0.2.1/hexide/Remote.bas");
    }

    [AvaloniaFact]
    public async Task A_member_the_add_in_reports_later_is_judged_as_one_it_opened_with()
    {
        var remote = OperatingSystem.IsWindows() ? @"\\192.0.2.1\hexide\Remote.bas" : "//192.0.2.1/hexide/Remote.bas";
        var asked = RecordReads();
        using var type = Contribute();
        var project = await Opened();

        _changes!.MemberAdded(new AddinProjectMember(remote, AddinMemberKind.StandardModule));
        _changes.MemberMoved(CodeFile, remote);
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();

        await ToldOf("Not opened: " + remote);
        asked.Should().Contain(CodeFile).And.OnlyContain(path => OwnFile(path));
        project.Modules.Single().AbsolutePath.Should().Be(CodeFile, "a move to another computer is ignored, as one onto the project file is");
        project.RefusedMembers.Should().NotBeEmpty().And.OnlyContain(refused => refused.Written == remote && refused.Where == remote);
    }

    // ── A writer that refuses ──────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task A_writer_that_throws_at_a_save_leaves_every_file_as_it_was()
    {
        using var type = Contribute();
        var project = await Opened();
        await _service.AddNewModule(project, "Extra", ModuleKind.StandardModule);
        PickForSave(Path.Join(_dir, "Extra.bas"));
        _writer.Throws = new IOException("the ledger is locked");

        var save = () => _service.SaveProject(project, saveAs: false);

        await save.Should().ThrowAsync<RenderRefusal>();
        File.Exists(Path.Join(_dir, "Extra.bas")).Should().BeFalse("the project file is rendered before anything is written");
        File.ReadAllText(ProjectFile).Should().Be("ledger\r\nCode.bas\r\n");
        await ToldOf("the ledger is locked");
    }

    [AvaloniaFact]
    public async Task A_writer_that_throws_keeps_the_last_answer_and_the_last_copy()
    {
        using var type = Contribute();
        var project = await Opened();
        await _service.RemoveDocument(DocumentIdentity.For(project.Modules.Single()));
        var copy = ProjectFileCopy();

        _writer.Throws = new IOException("gone quiet");

        copy.Should().Be("ledger\r\n");
        ProjectFileEdited().Should().BeTrue("the last render that answered said it was edited");
        ProjectFileCopy().Should().Be(copy);
    }

    // #8920, as for a form: a project its writer can't write any more has changed since it was opened.
    [AvaloniaFact]
    public async Task A_project_file_whose_writer_throws_counts_as_changed_while_its_add_in_is_there()
    {
        var type = Contribute();
        var project = await Opened();
        _service.HasUnsavedChanges(project).Should().BeFalse();

        _writer.Throws = new IOException("gone quiet");
        _service.HasUnsavedChanges(project).Should().BeTrue();

        type.Dispose();
        Dispatcher.UIThread.RunJobs();
        _service.HasUnsavedChanges(project).Should().BeFalse("nothing writes it now");
        await ToldOf("has gone, and these weren't saved");
    }

    [AvaloniaFact]
    public async Task A_writer_that_fails_at_open_is_never_asked_to_write_that_session()
    {
        _writer.Throws = new IOException("not today");
        using var type = Contribute();
        var project = await Opened();
        _service.HasUnsavedChanges(project).Should().BeFalse("nothing can write it, so it isn't asked about");
        _writer.Throws = null;
        var renders = _writer.Renders;
        await _service.AddNewModule(project, "Extra", ModuleKind.StandardModule);
        PickForSave(Path.Join(_dir, "Extra.bas"));

        var save = () => _service.SaveProject(project, saveAs: false);

        await save.Should().ThrowAsync<RenderRefusal>();
        _writer.Renders.Should().Be(renders, "with no baseline, nothing can tell what its file would change");
        File.ReadAllText(ProjectFile).Should().Be("ledger\r\nCode.bas\r\n");
        await ToldOf("not today");
    }

    // ── Withdrawal ─────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task A_writer_is_never_called_once_its_type_is_withdrawn()
    {
        var type = Contribute();
        var project = await Opened();
        // Edited and captured, so every route after this has something it would render if it could.
        await _service.RemoveDocument(DocumentIdentity.For(project.Modules.Single()));
        _service.CaptureUnsavedWork();
        type.Dispose();
        var renders = _writer.Renders;

        _service.CaptureUnsavedWork();
        await _service.SaveProject(project, saveAs: false);
        await _service.ConfirmAddinWithdrawal("provider");

        _writer.Renders.Should().Be(renders);
        project.Offers.WritesProjectFile.Should().BeFalse();
        project.Offers.ChangesMembership.Should().BeFalse();
        File.ReadAllText(ProjectFile).Should().Be("ledger\r\nCode.bas\r\n");
    }

    [AvaloniaFact]
    public async Task Turning_the_add_in_off_asks_about_an_unsaved_project_file_and_Save_writes_it()
    {
        using var type = Contribute();
        var project = await Opened();
        await _service.RemoveDocument(DocumentIdentity.For(project.Modules.Single()));
        _windows.MessageBox(Arg.Is<string>(said => said.Contains("has unsaved files")), Arg.Any<string?>(),
            MessageBoxButtons.YesNoCancel, Arg.Any<MessageBoxIcon>(), Arg.Any<Avalonia.Controls.Window?>())
            .Returns(Task.FromResult(MessageBoxResult.Yes));

        var mayGo = await _service.ConfirmAddinWithdrawal("provider");

        mayGo.Should().BeTrue();
        await ToldOf("A provider has unsaved files:   • Ledger");
        File.ReadAllText(ProjectFile).Should().Be("ledger\r\n");
    }

    [AvaloniaFact]
    public async Task An_add_in_that_goes_with_nobody_asked_leaves_its_project_file_s_last_copy_and_says_so()
    {
        var type = Contribute();
        var project = await Opened();
        await _service.RemoveDocument(DocumentIdentity.For(project.Modules.Single()));
        var copy = ProjectFileCopy();

        type.Dispose();
        Dispatcher.UIThread.RunJobs();

        await ToldOf("A provider has gone, and these weren't saved:   • Ledger");
        ProjectFileCopy().Should().Be(copy, "crash recovery keeps the copy it last took");
    }

    // ── A file changed outside HexIDE ──────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task A_file_changed_outside_with_nothing_of_HexIDE_s_to_write_is_left_as_it_is()
    {
        using var type = Contribute();
        var project = await Opened();
        File.WriteAllText(ProjectFile, "ledger\r\nCode.bas\r\nTheirs.bas\r\n");

        await _service.SaveProject(project, saveAs: false);

        File.ReadAllText(ProjectFile).Should().Be("ledger\r\nCode.bas\r\nTheirs.bas\r\n");
        await _windows.DidNotReceive().ShowDialog(Arg.Any<FileConflictViewModel>());
    }

    [AvaloniaFact]
    public async Task A_file_changed_outside_is_asked_about_and_Keep_my_changes_overwrites_it()
    {
        using var type = Contribute();
        var project = await Opened();
        await _service.RemoveDocument(DocumentIdentity.For(project.Modules.Single()));
        File.WriteAllText(ProjectFile, "ledger\r\nCode.bas\r\nTheirs.bas\r\n");
        AnswerConflict(conflict => conflict.KeepAll());

        await _service.SaveProject(project, saveAs: false);

        File.ReadAllText(ProjectFile).Should().Be("ledger\r\n");
        await _windows.Received(1).ShowDialog(Arg.Is<FileConflictViewModel>(conflict =>
            conflict.Files.Single().Name == "Ledger.sproj"));
    }

    [AvaloniaFact]
    public async Task A_file_changed_outside_and_Cancel_leaves_every_file_as_it_was()
    {
        using var type = Contribute();
        var project = await Opened();
        await _service.AddNewModule(project, "Extra", ModuleKind.StandardModule);
        PickForSave(Path.Join(_dir, "Extra.bas"));
        File.WriteAllText(ProjectFile, "ledger\r\nCode.bas\r\nTheirs.bas\r\n");
        AnswerConflict(conflict => conflict.Cancel());

        var save = () => _service.SaveProject(project, saveAs: false);

        await save.Should().ThrowAsync<OperationCanceledException>();
        File.ReadAllText(ProjectFile).Should().Be("ledger\r\nCode.bas\r\nTheirs.bas\r\n");
        File.Exists(Path.Join(_dir, "Extra.bas")).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task A_file_changed_outside_and_Reload_opens_the_project_again_as_the_file_now_says()
    {
        File.WriteAllText(Path.Join(_dir, "Theirs.bas"), Module.Replace("Code", "Theirs"));
        using var type = Contribute();
        var project = await Opened();
        await _service.RemoveDocument(DocumentIdentity.For(project.Modules.Single()));
        File.WriteAllText(ProjectFile, "ledger\r\nCode.bas\r\nTheirs.bas\r\n");
        AnswerConflict(conflict => conflict.ReloadAll());

        var save = () => _service.SaveProject(project, saveAs: false);

        await save.Should().ThrowAsync<OperationCanceledException>("a reload saves nothing");
        File.ReadAllText(ProjectFile).Should().Be("ledger\r\nCode.bas\r\nTheirs.bas\r\n");
        _loaded.Should().ContainSingle().Which.Modules.Select(module => module.Name).Should().Equal("Code", "Theirs");
    }

    // ── Echoes of HexIDE's own write ───────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task A_report_the_project_already_matches_changes_nothing()
    {
        using var type = Contribute();
        var project = await Opened();

        _changes!.MemberRemoved(Path.Join(_dir, "Gone.bas"));
        _changes.MemberAdded(new AddinProjectMember(CodeFile, AddinMemberKind.StandardModule));
        _changes.ReferencesChanged([]);
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();

        project.Modules.Should().ContainSingle();
        ProjectFileEdited().Should().BeFalse();
    }

    // ── The language server ────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public async Task The_language_server_is_given_no_project_text_for_a_project_file_an_add_in_writes()
    {
        using var type = Contribute();
        await Opened();

        var workspace = new ProjectLspWorkspace(() => _projects);

        workspace.Projects.Should().ContainSingle().Which.ProjectText
            .Should().BeNull("the text would be the add-in's format, which a VB6 server doesn't read");
    }

    // ── The guard ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void No_product_code_renders_a_project_file_past_its_project_s_writer() =>
        // Through the injected format, or through a project's own (#4053).
        ProductSource.FilesMatching(new Regex(@"(\b_?format|\bFormatOf\([^)]*\)|\bProjectFormats\.Of\([^)]*\))\s*\.\s*RenderProject\b"),
                // The one call, which a project's writer goes before, and the language server's text, which is a .vbp's only.
                "ProjectService.ProjectFile.cs", "ProjectLspWorkspace.cs")
            .Should().BeEmpty("a project an add-in opened has its file written by that add-in's writer, or by nothing");

    // A writer for the stand-in format: a header line, then each member's path from the project's folder.
    private sealed class StandInWriter : IProjectFileWriter
    {
        public ProjectFileParts Carries { get; set; } = ProjectFileParts.Members;

        public Encoding Encoding { get; set; } = new UTF8Encoding(false);

        public Exception? Throws { get; set; }

        public int Renders { get; private set; }

        public string RenderProject(ProjectDefinition project, string path, Func<object, string?>? pathOf)
        {
            Renders++;
            if (Throws is not null)
                throw Throws;
            var folder = Path.GetDirectoryName(path)!;
            var lines = new List<string> { "ledger" };
            foreach (var member in project.Forms.Cast<object>().Concat(project.Modules).Concat(project.RelatedDocuments))
            {
                var at = member switch
                {
                    FormDefinition form => form.AbsolutePath,
                    ModuleDefinition module => module.AbsolutePath,
                    RelatedDocumentDefinition document => document.AbsolutePath,
                    _ => null,
                } ?? pathOf?.Invoke(member);
                if (at is not null)
                    lines.Add(Path.GetRelativePath(folder, at));
            }
            foreach (var reference in project.References)
                lines.Add("ref " + reference.Name);
            if (Carries.HasFlag(ProjectFileParts.Properties))
            {
                lines.Add("name " + project.Name);
                lines.Add("description " + project.Description);
            }
            return string.Join("\r\n", lines) + "\r\n";
        }
    }
}
