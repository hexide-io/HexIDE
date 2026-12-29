using System.IO;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A build of a project in place builds what the IDE shows (#749): with something unsaved, a copy of the project file is written beside
/// its own, naming each unsaved form and module in a folder beside it, and the developer's files and the model are left
/// alone. What <c>vb6.exe</c> does with such a copy is measured in oracle PR #6650; here the compiler is stood in for.
/// </summary>
public sealed class Vb6BuildCopyTests : IDisposable
{
    private const string AutoIncrementKey = "Str.Vb6Toolchain.AutoIncrementBuildsSaved";
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-749-");
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILocalizationService strings = Substitute.For<ILocalizationService>();
    private readonly EventBus events = new();
    private readonly List<string> status = [];
    private readonly List<string> shown = [];
    private MessageBoxResult answer = MessageBoxResult.Ok;
    private ProjectManager manager = null!;

    private string Folder => Path.Join(root, "P");
    private string ProjectFile => Path.Join(Folder, "P.vbp");
    private string ModuleFile => Path.Join(Folder, "M.bas");

    public Vb6BuildCopyTests()
    {
        // The key, then each argument a message is given, so the assertions can read both.
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() is var key && key == AutoIncrementKey
            ? key + " | {0} | {1}" : key + " | {0}");
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(), Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            shown.Add(call.ArgAt<string>(0));
            return answer;
        });
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(true);
        events.Subscribe<StatusMessageEvent>(e => status.Add(e.Message));
        Directory.CreateDirectory(Folder);
        File.WriteAllText(ModuleFile, "Attribute VB_Name = \"M\"\r\nOption Explicit\r\n\r\nPublic Sub Main()\r\nEnd Sub\r\n");
        // Name differs from the file's, as it may: the program is named after the file (oracle PR #6650).
        WriteProject("");
    }

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    private void WriteProject(string extra) =>
        File.WriteAllText(ProjectFile, "Type=Exe\r\nModule=M; M.bas\r\nStartup=\"Sub Main\"\r\n" + extra + "Name=\"Pnm\"\r\n");

    private ProjectService Service(CodeTrust? trust = null)
    {
        manager = new ProjectManager(Substitute.For<IEditorService>(), events, () => Substitute.For<ILspClient>());
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var types = new ContributedProjects();
        Vb6Types.Register(types, new Vb6ProjectFileFormat());
        return new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(),
            strings, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), contributed: types, trust: trust,
            outsideSaves: new OutsideSaveConsent(() => new ConsentStore(Path.Join(root, "profile", "save-outside-consent.json"))));
    }

    private async Task<(ProjectService Service, ProjectDefinition Project)> Opened(CodeTrust? trust = null)
    {
        var service = Service(trust);
        await service.OpenProject(ProjectFile);
        return (service, manager.LoadedProjects.Should().ContainSingle().Subject);
    }

    // The question an AutoIncrementVer=1 project with unsaved work is asked, which the caller words; answered with 'answer'.
    private readonly List<string> asked = [];

    private Task<bool> Ask(string unsaved)
    {
        asked.Add(unsaved);
        return Task.FromResult(answer == MessageBoxResult.Ok);
    }

    // Why nothing was built, as Make's outcome gives it, and whether a box saying so opens.
    private readonly List<(string WhyNot, bool BoxOpen)> refusals = [];

    // The copy, or the project's own file, for the program the project's own file would build.
    private Task<Vb6BuildSource?> Prepare(ProjectService service, ProjectDefinition project) =>
        service.PrepareVb6BuildAsync(project, new Vb6ProjectMaker().ProgramPath(project), Ask,
            (whyNot, boxOpen) => refusals.Add((whyNot, boxOpen)));

    private static ModuleDefinition Module(ProjectDefinition project, string name = "M") => project.Modules.Single(m => m.Name == name);

    private static void Edit(ModuleDefinition module, string line = "' edited") => module.UpdateCode(module.Code + line + "\r\n");

    // What the project's folder holds, by name, with the copy's 32 digits written as <guid>.
    private string[] FolderNames(Vb6BuildSource? source = null)
    {
        var id = source is { IsCopy: true } ? Path.GetFileNameWithoutExtension(source.ProjectFile)[Vb6BuildSource.CopyPrefix.Length..] : null;
        return [.. Directory.GetFileSystemEntries(Folder).Select(Path.GetFileName).Select(name => id is null ? name! : name!.Replace(id, "<guid>"))
            .Order(StringComparer.Ordinal)];
    }

    private static string[] Lines(string path) => File.ReadAllText(path).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public async Task With_nothing_unsaved_the_build_reads_the_projects_own_file_and_nothing_is_written()
    {
        var (service, _) = await Opened();
        var before = FolderNames();

        using var source = await Prepare(service, manager.LoadedProjects[0]);

        source!.ProjectFile.Should().Be(ProjectFile);
        source.IsCopy.Should().BeFalse();
        FolderNames().Should().Equal(before);
    }

    [Fact]
    public async Task An_unsaved_module_is_built_from_a_copy_beside_the_project_file_that_differs_from_a_save_only_in_its_path()
    {
        var (service, project) = await Opened();
        await service.SaveProject(project, saveAs: false);
        var saved = Lines(ProjectFile);
        var projectBytes = File.ReadAllBytes(ProjectFile);
        var moduleBytes = File.ReadAllBytes(ModuleFile);
        var module = Module(project);
        Edit(module);

        using (var source = await Prepare(service, project))
        {
            source!.IsCopy.Should().BeTrue();
            Path.GetDirectoryName(source.ProjectFile).Should().Be(Folder);
            FolderNames(source).Should().Equal(".hexide-vb6build-<guid>", ".hexide-vb6build-<guid>.vbp", "M.bas", "P.vbp");
            var folder = Path.GetFileNameWithoutExtension(source.ProjectFile);
            // The module's line, written as the copy's file spells it; and ExeName32, since this project has none.
            Lines(source.ProjectFile).Should().Equal(saved
                .Select(line => line == "Module=M; M.bas" ? $"Module=M; {folder}\\M.bas" : line)
                .Append("ExeName32=\"P.exe\""));
            File.ReadAllText(Path.Join(Folder, folder, "M.bas")).Should().EndWith(module.Code);
            if (OperatingSystem.IsWindows())
            {
                File.GetAttributes(source.ProjectFile).Should().HaveFlag(FileAttributes.Hidden);
                File.GetAttributes(Path.Join(Folder, folder)).Should().HaveFlag(FileAttributes.Hidden);
            }
        }

        FolderNames().Should().Equal("M.bas", "P.vbp");
        File.ReadAllBytes(ProjectFile).Should().Equal(projectBytes);
        File.ReadAllBytes(ModuleFile).Should().Equal(moduleBytes);
        module.AbsolutePath.Should().Be(ModuleFile, "the build copies the module and never moves it");
        project.AbsolutePath.Should().Be(ProjectFile);
        service.HasUnsavedChanges(module).Should().BeTrue("the copy is no save");
    }

    [Fact]
    public async Task A_module_never_saved_is_written_in_the_copys_folder_and_listed_there()
    {
        var (service, project) = await Opened();
        var added = new ModuleDefinition(project, "Added", ModuleKind.StandardModule);
        added.UpdateCode("Option Explicit\r\n");
        project.AddModule(added);

        using var source = await Prepare(service, project);

        var folder = Path.GetFileNameWithoutExtension(source!.ProjectFile);
        Lines(source.ProjectFile).Should().Contain($"Module=Added; {folder}\\Added.bas").And.Contain("Module=M; M.bas");
        File.Exists(Path.Join(Folder, folder, "Added.bas")).Should().BeTrue();
        added.AbsolutePath.Should().BeNull();
        source.MapOutput($"Compile Error in File '{Path.Join(Folder, folder, "Added.bas")}', Line 1 : Syntax error")
            .Should().Be("Compile Error in File 'Added.bas', Line 1 : Syntax error", "it has no file of its own, and the copy is gone when this is read");
    }

    [Fact]
    public async Task A_change_to_the_project_alone_is_built_from_a_copy_with_no_member_written()
    {
        var (service, project) = await Opened();
        project.UnknownPreSectionLines.Add((project.UnknownPreSectionLines.Count, "HelpFile=\"Made.hlp\""));

        using var source = await Prepare(service, project);

        source!.IsCopy.Should().BeTrue();
        Lines(source.ProjectFile).Should().Contain("HelpFile=\"Made.hlp\"").And.Contain("Module=M; M.bas");
        FolderNames(source).Should().Equal(".hexide-vb6build-<guid>.vbp", "M.bas", "P.vbp");
        File.ReadAllText(ProjectFile).Should().NotContain("Made.hlp");
    }

    [Fact]
    public async Task An_unsaved_form_is_copied_with_its_companion_which_it_cites_by_file_name()
    {
        byte[] icon = [4, 0, 0, 0, 1, 2, 3, 4];
        File.WriteAllText(Path.Join(Folder, "Form1.frm"),
            "VERSION 5.00\r\nBegin VB.Form Form1\r\n   Caption = \"Form1\"\r\n   Icon = \"Form1.frx\":0000\r\nEnd\r\n"
            + "Attribute VB_Name = \"Form1\"\r\n");
        File.WriteAllBytes(Path.Join(Folder, "Form1.frx"), icon);
        File.WriteAllText(ProjectFile, "Type=Exe\r\nForm=Form1.frm\r\nModule=M; M.bas\r\nStartup=\"Sub Main\"\r\nName=\"Pnm\"\r\n");
        var (service, project) = await Opened();
        var form = project.Forms.Single();
        form.UpdateCode(form.Code + "' edited\r\n");

        using var source = await Prepare(service, project);

        var folder = Path.Join(Folder, Path.GetFileNameWithoutExtension(source!.ProjectFile));
        File.ReadAllBytes(Path.Join(folder, "Form1.frx")).Should().Equal(icon);
        File.ReadAllText(Path.Join(folder, "Form1.frm")).Should().Contain("\"Form1.frx\":0000").And.EndWith("' edited\r\n");
        File.ReadAllBytes(Path.Join(Folder, "Form1.frx")).Should().Equal(icon);
        form.AbsolutePath.Should().Be(Path.Join(Folder, "Form1.frm"));
    }

    [Fact]
    public async Task A_project_with_ExeName32_keeps_its_program_lines_in_the_copy()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\nPath32=\"out\"\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));

        using var source = await Prepare(service, project);

        Lines(source!.ProjectFile).Should().Contain("ExeName32=\"Made.exe\"").And.Contain("Path32=\"out\"")
            .And.NotContain(line => line.StartsWith("ExeName32=\"P", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_ExeName32_the_copy_names_the_program_after_the_project_file_and_drops_Path32()
    {
        // vb6.exe ignores Path32 with no ExeName32, and names the program after the file it builds (oracle PR #6650).
        WriteProject("Path32=\"out\"\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));

        using var source = await Prepare(service, project);

        Lines(source!.ProjectFile).Should().Contain("ExeName32=\"P.exe\"")
            .And.NotContain(line => line.StartsWith("Path32", StringComparison.OrdinalIgnoreCase));
    }

    // The line goes before the first section, where a build reads it, however the heading is written.
    [Theory]
    [InlineData("[Other]")]
    [InlineData("  [Other]")]
    [InlineData("\t[Other]")]
    public async Task The_copys_program_line_goes_before_the_first_section(string heading)
    {
        File.AppendAllText(ProjectFile, heading + "\r\nAutoRefresh=1\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));

        using var source = await Prepare(service, project);

        var lines = Lines(source!.ProjectFile).Select(line => line.Trim()).ToList();
        lines.Should().ContainInOrder("ExeName32=\"P.exe\"", "[Other]", "AutoRefresh=1");
    }

    // Two lines would stop the build (#8426).
    [Fact]
    public async Task An_empty_ExeName32_is_replaced_in_the_copy_not_joined_by_a_second()
    {
        WriteProject("ExeName32=\"\"\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));

        using var source = await Prepare(service, project);

        Lines(source!.ProjectFile).Where(line => line.StartsWith("ExeName32", StringComparison.OrdinalIgnoreCase)).Should()
            .Equal("ExeName32=\"P.exe\"");
    }

    [Fact]
    public async Task An_error_printed_in_a_copied_member_names_the_members_own_file()
    {
        var (service, project) = await Opened();
        Edit(Module(project));

        using var source = await Prepare(service, project);

        // As the oracle's log printed one, in capitals where the copy's line had them.
        var printed = Path.Join(Folder, Path.GetFileNameWithoutExtension(source!.ProjectFile).ToUpperInvariant(), "m.BAS");
        source.MapOutput($"Compile Error in File '{printed}', Line 2 : Variable not defined")
            .Should().Be($"Compile Error in File '{ModuleFile}', Line 2 : Variable not defined");
    }

    [Fact]
    public async Task Output_that_names_the_copied_project_file_names_the_projects_own()
    {
        var (service, project) = await Opened();
        Edit(Module(project));

        using var source = await Prepare(service, project);

        source!.MapOutput($"Path '{source.ProjectFile.ToUpperInvariant()}' and '{Path.GetFileName(source.ProjectFile)}' alone")
            .Should().Be($"Path '{ProjectFile}' and 'P.vbp' alone");
        Vb6BuildSource.ProjectsOwn(ProjectFile).MapOutput("as it is").Should().Be("as it is");
    }

    [Fact]
    public async Task A_module_named_after_a_Windows_device_is_copied_under_a_name_that_is_no_device()
    {
        // VB6 makes a program with one (oracle, "A program or a module named after a Windows device"), as File > Make does.
        var (service, project) = await Opened();
        var added = new ModuleDefinition(project, "CON", ModuleKind.StandardModule);
        added.UpdateCode("Option Explicit\r\n");
        project.AddModule(added);

        using var source = await Prepare(service, project);

        var folder = Path.GetFileNameWithoutExtension(source!.ProjectFile);
        Lines(source.ProjectFile).Should().Contain($"Module=CON; {folder}\\_CON.bas");
        File.Exists(Path.Join(Folder, folder, "_CON.bas")).Should().BeTrue();
    }

    [Theory]
    [InlineData("Exe", "P.exe")]
    [InlineData("OleExe", "P.exe")]
    [InlineData("OleDll", "P.dll")]
    [InlineData("Control", "P.ocx")]
    public async Task The_copy_names_the_program_the_IDE_looks_for_whatever_the_projects_type(string type, string program)
    {
        // Measured for each type (oracle PRs #6650 and #6802). A blank ExeName32 names none, as HexIDE reads it.
        File.WriteAllText(ProjectFile, $"Type={type}\r\nModule=M; M.bas\r\nStartup=\"(None)\"\r\nExeName32=\"\"\r\nName=\"Pnm\"\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));

        using var source = await Prepare(service, project);

        new Vb6ProjectMaker().ProgramPath(project).Should().Be(Path.Join(Folder, program));
        Lines(source!.ProjectFile).Where(line => line.StartsWith("ExeName32", StringComparison.OrdinalIgnoreCase))
            .Should().Equal($"ExeName32=\"{program}\"");
    }

    [Theory]
    [InlineData("..\\x")]
    [InlineData("../x")]
    public async Task A_member_whose_name_isnt_a_file_name_refuses_the_build_and_nothing_is_written(string name)
    {
        var (service, project) = await Opened();
        var module = Module(project);
        Edit(module);
        module.Name = name;
        var before = Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories);

        var source = await Prepare(service, project);

        source.Should().BeNull();
        shown.Should().ContainSingle().Which.Should().StartWith("Str.Naming.Msg.NotAFileName");
        refusals.Should().ContainSingle().Which.BoxOpen.Should().BeTrue();
        Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories).Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task A_project_its_group_lists_outside_the_groups_folder_builds_a_copy_only_with_the_consent_a_save_needs()
    {
        // A save of this project's file asks first, and a copy beside it is judged by the same consent (#5983), unasked.
        var group = Path.Join(root, "G", "G.vbg");
        Directory.CreateDirectory(Path.Join(root, "G", "Inner"));
        File.WriteAllText(Path.Join(root, "G", "Inner", "I.vbp"), "Type=Exe\r\nName=\"Inner\"\r\n");
        File.WriteAllText(group, "VBGROUP 5.0\r\nProject=..\\P\\P.vbp\r\nStartupProject=Inner\\I.vbp\r\n");
        var service = Service();
        await service.OpenProject(group);
        var project = manager.LoadedProjects.Single(loaded => loaded.Name == "Pnm");
        Edit(Module(project));

        (await Prepare(service, project)).Should().BeNull();
        status.Should().ContainSingle().Which.Should().Be("Str.StatusBar.SaveOutside.NotSaved | P.vbp");
        FolderNames().Should().Equal("M.bas", "P.vbp");
        shown.Should().BeEmpty("nothing is asked");
        refusals.Should().ContainSingle().Which.Should().Match<(string WhyNot, bool BoxOpen)>(refusal =>
            refusal.WhyNot.Contains("P.vbp") && !refusal.BoxOpen);

        service.OutsideSaves.Grant(Path.GetFullPath(group), Path.GetFullPath(ProjectFile));
        using var source = await Prepare(service, project);
        source!.IsCopy.Should().BeTrue();
    }

    public static bool OnWindowsWithLinks => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;

    [Fact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(OnWindowsWithLinks))]
    public async Task A_project_folder_that_became_a_link_to_another_computer_is_neither_asked_about_nor_written_through()
    {
        // As a save refuses it (#5998, #6024), before anything touches the copy's path. The address is never routed.
        var (service, project) = await Opened();
        Edit(Module(project));
        Directory.Move(Folder, Folder + "-moved");
        Directory.CreateSymbolicLink(Folder, @"\\203.0.113.150\s\P");
        var network = new List<string>();
        var original = LocalPath.Attributes;
        LocalPath.Attributes = path =>
        {
            if (!path.StartsWith(@"\\", StringComparison.Ordinal))
                return original(path);
            network.Add(path);
            throw new IOException("asked a network path: " + path);
        };
        try
        {
            (await Prepare(service, project)).Should().BeNull();
        }
        finally { LocalPath.Attributes = original; }

        network.Should().BeEmpty();
        shown.Should().BeEmpty("it's refused as a save refuses it, before anything there is tried");
        status.Should().ContainSingle().Which.Should().StartWith("Str.StatusBar.SaveOutside.NotLocal");
        refusals.Should().ContainSingle().Which.BoxOpen.Should().BeFalse();
        Directory.GetFileSystemEntries(Folder + "-moved").Select(Path.GetFileName).Should().BeEquivalentTo("M.bas", "P.vbp");
    }

    [Fact(Skip = SymbolicLinks.SkipReason + ", on Windows", SkipUnless = nameof(OnWindowsWithLinks))]
    public async Task A_copy_whose_folder_became_a_link_to_another_computer_during_the_build_is_left_where_it_is()
    {
        var (service, project) = await Opened();
        Edit(Module(project));
        var source = (await Prepare(service, project))!;
        Directory.Move(Folder, Folder + "-moved");
        Directory.CreateSymbolicLink(Folder, @"\\203.0.113.150\s\P");
        var log = new List<string>();
        var before = Serilog.Log.Logger;
        Serilog.Log.Logger = new Serilog.LoggerConfiguration().WriteTo.Sink(new LogLines(log)).CreateLogger();
        try { source.Dispose(); }
        finally { Serilog.Log.Logger = before; }

        // One that asked about a file there would log that it couldn't remove it, once Windows had given up on the address.
        log.Should().ContainSingle().Which.Should().Contain("leads off this computer");
        File.Exists(Path.Join(Folder + "-moved", Path.GetFileName(source.ProjectFile))).Should().BeTrue();
    }

    private sealed class LogLines(List<string> lines) : Serilog.Core.ILogEventSink
    {
        public void Emit(Serilog.Events.LogEvent logEvent) => lines.Add(logEvent.RenderMessage());
    }

    [Fact]
    public async Task With_AutoIncrementVer_and_something_unsaved_Cancel_builds_nothing_and_OK_builds_the_saved_files()
    {
        WriteProject("AutoIncrementVer=1\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));

        answer = MessageBoxResult.Cancel;
        (await Prepare(service, project)).Should().BeNull();
        asked.Should().Equal("M");
        refusals.Should().ContainSingle().Which.WhyNot.Should().Contain("declined");
        FolderNames().Should().Equal("M.bas", "P.vbp");

        answer = MessageBoxResult.Ok;
        using var source = await Prepare(service, project);
        source!.IsCopy.Should().BeFalse();
        source.ProjectFile.Should().Be(ProjectFile);
        FolderNames().Should().Equal("M.bas", "P.vbp");
    }

    [Fact]
    public async Task AutoIncrementVer_is_read_from_the_project_as_the_copy_would_write_it()
    {
        // Saved as 1 and changed to 0 without a save: VB6 would read 0 from the copy, so the copy is built, unasked.
        WriteProject("AutoIncrementVer=1\r\n");
        var (service, project) = await Opened();
        var at = project.UnknownPreSectionLines.FindIndex(line => line.Item2.StartsWith("AutoIncrementVer", StringComparison.Ordinal));
        project.UnknownPreSectionLines[at] = (project.UnknownPreSectionLines[at].Item1, "AutoIncrementVer=0");

        using var source = await Prepare(service, project);

        source!.IsCopy.Should().BeTrue();
        asked.Should().BeEmpty();
    }

    [Fact]
    public async Task AutoIncrementVer_turned_on_without_a_save_asks_as_the_copy_would_increment()
    {
        // Saved as 0 and changed to 1 without a save: the copy VB6 would read increments, so the question is asked.
        WriteProject("AutoIncrementVer=0\r\n");
        var (service, project) = await Opened();
        var at = project.UnknownPreSectionLines.FindIndex(line => line.Item2.StartsWith("AutoIncrementVer", StringComparison.Ordinal));
        project.UnknownPreSectionLines[at] = (project.UnknownPreSectionLines[at].Item1, "AutoIncrementVer=1");
        answer = MessageBoxResult.Cancel;

        (await Prepare(service, project)).Should().BeNull();

        asked.Should().Equal("P.vbp");
        FolderNames().Should().Equal("M.bas", "P.vbp");
    }

    [Fact]
    public async Task An_unsaved_form_HexIDE_cant_reproduce_refuses_the_build_and_a_saved_one_builds_from_its_own_file()
    {
        File.WriteAllText(Path.Join(Folder, "Form1.frm"),
            "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n   ClientHeight    =   3090\r\n"
            + "   ClientLeft      =   60\r\n   ClientTop       =   450\r\n   ClientWidth     =   4680\r\n   ScaleHeight     =   3090\r\n"
            + "   ScaleWidth      =   4680\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\nAttribute VB_GlobalNameSpace = False\r\n"
            + "Attribute VB_Creatable = False\r\nAttribute VB_PredeclaredId = True\r\nAttribute VB_Exposed = False\r\n");
        File.WriteAllText(ProjectFile, "Type=Exe\r\nForm=Form1.frm\r\nModule=M; M.bas\r\nStartup=\"Sub Main\"\r\nName=\"Pnm\"\r\n");
        var (service, project) = await Opened();
        var form = project.Forms.Single();
        form.MarkUnfaithfulToSave(UnfaithfulSaveCause.NestedContainers, "a menu was flattened");
        Edit(Module(project));

        using (var source = await Prepare(service, project))
        {
            Lines(source!.ProjectFile).Should().Contain("Form=Form1.frm", "an unchanged form builds from its own file");
            shown.Should().BeEmpty();
        }

        form.UpdateCode(form.Code + "' edited\r\n");
        (await Prepare(service, project)).Should().BeNull();
        shown.Should().ContainSingle();
        refusals.Should().ContainSingle().Which.WhyNot.Should().Contain("Form1");
        FolderNames().Should().Equal("Form1.frm", "M.bas", "P.vbp");
    }

    // A save refuses each of these before it writes anything (#6771, #6736, #729), and a build of the copy would compile what
    // the save wouldn't write.
    [Theory]
    [InlineData("caption", "Str.Dialog.Save.QuotedTextRefused")]
    [InlineData("size", "Str.Dialog.Save.OuterLineResizeRefused")]
    [InlineData("character", "Str.Dialog.SourceEncoding.NothingWritten")]
    public async Task What_a_save_refuses_to_write_refuses_the_build_with_the_saves_message(string change, string message)
    {
        // #6736's form, which holds its outer lines.
        File.WriteAllText(Path.Join(Folder, "Form1.frm"), "VERSION 5.00\r\nBegin VB.Form Form1 \r\n"
            + "   BorderStyle     =   1  'Fixed Single\r\n   ClientLeft      =   60\r\n   ClientTop       =   345\r\n"
            + "   Height          =   5000\r\n   Left            =   1200\r\n   Top             =   1200\r\n   Width           =   8000\r\n"
            + "   Begin VB.CommandButton Command1 \r\n      Caption         =   \"Before\"\r\n      Height          =   480\r\n"
            + "      Width           =   1200\r\n   End\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n");
        File.WriteAllText(ProjectFile, "Type=Exe\r\nForm=Form1.frm\r\nModule=M; M.bas\r\nStartup=\"Sub Main\"\r\nName=\"Pnm\"\r\n");
        var (service, project) = await Opened();
        var form = project.Forms.Single();
        if (change == "caption")
            form.Components[1].SetProperty(VBProperties.CaptionProperty, "\u00e9\0x");
        else if (change == "size")
            form.Components[0].SetProperty(VBProperties.HeightProperty, 240d);
        else
            form.UpdateCode(form.Code + "' \u4e2d\r\n");

        (await Prepare(service, project)).Should().BeNull();

        shown.Should().ContainSingle().Which.Should().StartWith(message);
        refusals.Should().ContainSingle().Which.BoxOpen.Should().BeTrue();
        FolderNames().Should().Equal("Form1.frm", "M.bas", "P.vbp");
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    [Fact(Skip = "The Mark of the Web is an NTFS stream.", SkipUnless = nameof(OnWindows))]
    public async Task A_copy_of_code_still_to_be_trusted_carries_the_download_mark_a_save_would_give_it()
    {
        // Closing HexIDE mid-build leaves the copy, and opened later it must not pass for local code (#7511).
        var trust = new CodeTrust(windows, strings, _ => false);
        trust.RecoveredOver(ModuleFile);
        var (service, project) = await Opened(trust);
        Edit(Module(project));
        trust.MarkToKeep(ModuleFile).Should().NotBeNull();

        using var source = await Prepare(service, project);

        var copied = Path.Join(Folder, Path.GetFileNameWithoutExtension(source!.ProjectFile), "M.bas");
        DownloadMark.Read(copied).Should().NotBeNull();
        DownloadMark.Read(source.ProjectFile).Should().BeNull("the project's own file has no mark to keep");
    }

    [Fact]
    public async Task A_class_retyped_without_a_save_builds_with_the_qualifiers_a_save_would_write_and_keeps_its_own()
    {
        // VB6's File > Make builds a retyped variable's description under its new name (measured on #749, 2026-11-22).
        File.WriteAllText(Path.Join(Folder, "C.cls"),
            "VERSION 1.0 CLASS\r\nBEGIN\r\n  MultiUse = -1  'True\r\nEND\r\nAttribute VB_Name = \"C\"\r\n"
            + "Attribute VB_GlobalNameSpace = False\r\nAttribute VB_Creatable = True\r\nAttribute VB_PredeclaredId = False\r\n"
            + "Attribute VB_Exposed = False\r\nOption Explicit\r\n\r\nPublic Count As Long\r\n"
            + "Attribute Count.VB_VarDescription = \"Described.\"\r\n");
        File.WriteAllText(ProjectFile, "Type=Exe\r\nModule=M; M.bas\r\nClass=C; C.cls\r\nStartup=\"Sub Main\"\r\nName=\"Pnm\"\r\n");
        var (service, project) = await Opened();
        var cls = Module(project, "C");
        cls.UpdateCode(cls.Code.Replace("Public Count As Long", "Public Tally As Long", StringComparison.Ordinal));
        var code = cls.Code;

        using var source = await Prepare(service, project);

        var copied = File.ReadAllText(Path.Join(Folder, Path.GetFileNameWithoutExtension(source!.ProjectFile), "C.cls"));
        copied.Should().Contain("Attribute Tally.VB_VarDescription = \"Described.\"").And.NotContain("Attribute Count.");
        cls.Code.Should().Be(code).And.Contain("Attribute Count.VB_VarDescription", "the copy leaves the class as it is");
    }

    [Fact]
    public async Task A_copy_left_by_an_earlier_build_goes_at_the_next_and_one_still_in_use_stays()
    {
        var old = Path.Join(Folder, Vb6BuildSource.CopyPrefix + new string('a', 32));
        var recent = Path.Join(Folder, Vb6BuildSource.CopyPrefix + new string('b', 32));
        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Join(old, "M.bas"), "old");
        File.WriteAllText(old + ".vbp", "old");
        Directory.CreateDirectory(recent);
        File.WriteAllText(recent + ".vbp", "recent");
        foreach (var path in new[] { Path.Join(old, "M.bas"), old + ".vbp" })
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-1));
        Directory.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddHours(-1));
        // Hidden, as a build leaves them.
        if (OperatingSystem.IsWindows())
            foreach (var path in new[] { Path.Join(old, "M.bas"), old, old + ".vbp", recent, recent + ".vbp" })
                File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Hidden);
        // Not a copy's name, so never touched, however old.
        var other = Path.Join(Folder, ".hexide-vb6build-notacopy.vbp");
        File.WriteAllText(other, "other");
        File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddHours(-1));
        var (service, project) = await Opened();
        Edit(Module(project));

        using var source = await Prepare(service, project);

        Path.Exists(old).Should().BeFalse();
        Path.Exists(old + ".vbp").Should().BeFalse();
        Directory.Exists(recent).Should().BeTrue();
        File.Exists(recent + ".vbp").Should().BeTrue();
        File.Exists(other).Should().BeTrue();
    }

    public static bool CanLink => SymbolicLinks.RunTests;

    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public void A_link_named_like_a_copy_is_removed_as_a_link_and_what_it_leads_to_is_kept()
    {
        // A download can carry one, aimed at a folder that matters. The sweep removes the link alone.
        var target = Path.Join(root, "Kept");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Join(target, "precious.txt"), "keep");
        var link = Path.Join(Folder, Vb6BuildSource.CopyPrefix + new string('c', 32));
        Directory.CreateSymbolicLink(link, target);
        var fileTarget = Path.Join(root, "kept.vbp");
        File.WriteAllText(fileTarget, "keep");
        File.CreateSymbolicLink(link + ".vbp", fileTarget);

        Vb6BuildSource.Sweep(Folder, TimeSpan.Zero);

        Path.Exists(link).Should().BeFalse();
        File.Exists(link + ".vbp").Should().BeFalse();
        File.ReadAllText(Path.Join(target, "precious.txt")).Should().Be("keep");
        File.ReadAllText(fileTarget).Should().Be("keep");
    }

    // ── Through the IDE's builds ────────────────────────────────────────────────────────────────────────

    // VB6's toolchain with only the compiler stood in for, as Vb6ToolchainReplacementTests stands it in.
    private sealed class Compiler(List<string> log) : Vb6Toolchain
    {
        public string? Built { get; private set; }
        public string? MemberText { get; private set; }
        public bool Timeout { get; set; }
        public bool Writes { get; set; } = true;
        public Func<string, string>? Fails { get; set; }
        public Action<string>? Reads { get; set; }

        internal override Task<Vb6CompilerRun?> RunVb6Async(string projectPath, string? outputDirectory)
        {
            Built = projectPath;
            Reads?.Invoke(projectPath);
            log.Add("compiler reads " + (File.Exists(projectPath) ? "" : "a missing ")
                + (Path.GetFileName(projectPath).StartsWith(Vb6BuildSource.CopyPrefix, StringComparison.Ordinal) ? "copy" : "own file"));
            var folder = Path.Join(Path.GetDirectoryName(projectPath)!, Path.GetFileNameWithoutExtension(projectPath));
            MemberText = File.Exists(Path.Join(folder, "M.bas")) ? File.ReadAllText(Path.Join(folder, "M.bas")) : null;
            if (Timeout)
                return Task.FromResult<Vb6CompilerRun?>(null);
            if (Fails is { } output)
                return Task.FromResult<Vb6CompilerRun?>(new(1, output(folder)));
            if (Writes)
                File.WriteAllText(Path.Join(outputDirectory ?? Path.GetDirectoryName(projectPath)!, "Made.exe"), "built");
            else if (outputDirectory is not null)
                File.Copy(Path.Join(Path.GetDirectoryName(projectPath)!, "Made.exe"), Path.Join(outputDirectory, "Made.exe"));
            return Task.FromResult<Vb6CompilerRun?>(new(0, ""));
        }
    }

    // That toolchain, with each time the IDE asks whether it's installed recorded: its code runs then too.
    private sealed class Watched(Vb6BuildCopyTests test, IProjectToolchain inner) : IProjectToolchain
    {
        public string Id => inner.Id;
        public string CaptionKey => inner.CaptionKey;
        public ToolchainAvailability Availability
        {
            get
            {
                if (test.watchAvailability)
                    test.log.Add("toolchain asked whether it's installed");
                return inner.Availability;
            }
        }
        public System.Runtime.InteropServices.Architecture TargetArchitecture(ProjectDefinition project) => inner.TargetArchitecture(project);
        public BuildRunsProjectCode RunsProjectCode => test.buildRunsNone ? BuildRunsProjectCode.RunsNone : inner.RunsProjectCode;
        public bool CanStartWhatItMade => inner.CanStartWhatItMade;
        public ToolchainBuildInput BuildInput => inner.BuildInput;
        public IReadOnlyList<string> SwitchesToAgree(string projectFile) => inner.SwitchesToAgree(projectFile);
        public ToolchainReads ReadsElsewhere(string projectFile) => inner.ReadsElsewhere(projectFile);
        public Task<ToolchainResult?> BuildAsync(ToolchainBuildRequest request) => inner.BuildAsync(request);
    }

    private bool watchAvailability;
    private bool buildRunsNone;

    // The IDE's flow, with the program it would start recorded in place of starting it.
    private sealed class Flow(Vb6BuildCopyTests test, ContributedProjects types, CodeTrust trust, IVb6BuildSources sources, ILspClient lsp)
        : Vb6ToolchainService(lsp, test.events, test.windows, test.strings, trust, new ProjectRunRecords(Path.Join(test.root, "profile")),
            types, new NetworkOutputConsent(), new BuildGuard(), Substitute.For<IProjectManager>(), sources)
    {
        public List<string> Started { get; } = [];
        internal override void StartExe(string exePath) => Started.Add(exePath);
    }

    // What prepares the build, recorded: a copy is written there and nowhere else.
    private sealed class Recorded(IVb6BuildSources inner, List<string> log, bool failsAfterwards) : IVb6BuildSources
    {
        public async Task<Vb6BuildSource?> PrepareVb6BuildAsync(ProjectDefinition project, string program,
            Func<string, Task<bool>> buildSavedFiles, Action<string, bool> refused)
        {
            var source = await inner.PrepareVb6BuildAsync(project, program, buildSavedFiles, refused);
            log.Add(source is { IsCopy: true } ? "copy written" : "own file");
            return source;
        }

        public Task TakeBuiltProjectFileAsync(ProjectDefinition project, Vb6BuildSource source) =>
            failsAfterwards ? throw new InvalidOperationException("nothing was expected here") : inner.TakeBuiltProjectFileAsync(project, source);
    }

    private bool failsAfterwards;

    // What the build did, in order.
    private readonly List<string> log = [];

    private bool CopyExists => Directory.GetFiles(Folder, Vb6BuildSource.CopyPrefix + "*.vbp").Length > 0;

    private (Flow Build, Compiler Compiler, ILspClient Lsp, IProjectToolchain Selected) Toolchain(ProjectService service,
        ProjectDefinition project, CodeTrust? trust = null)
    {
        var lsp = Substitute.For<ILspClient>();
        var previous = Environment.GetEnvironmentVariable("VB6_EXE");
        // The toolchain finds VB6.EXE when it's made, so the variable is set first.
        Environment.SetEnvironmentVariable("VB6_EXE", Environment.ProcessPath);
        try
        {
            var compiler = new Compiler(log);
            var types = TestMakers.Vb6WithMaker(Path.GetTempPath(), new Watched(this, compiler));
            var build = new Flow(this, types, trust ?? new CodeTrust(windows, strings, _ => false), new Recorded(service, log, failsAfterwards), lsp)
            {
                FileExists = path =>
                {
                    log.Add($"program looked for, {(CopyExists ? "copy there" : "no copy")}");
                    return File.Exists(path);
                },
                OpenRead = path =>
                {
                    log.Add($"program read, {(CopyExists ? "copy there" : "no copy")}");
                    return File.OpenRead(path);
                },
            };
            return (build, compiler, lsp, types.Toolchains.For(project).Single(toolchain => toolchain.Id == Vb6Toolchain.ToolchainId));
        }
        finally { Environment.SetEnvironmentVariable("VB6_EXE", previous); }
    }

    // A project file whose [VBCompiler] section gives VB6 these switches, or none.
    private void WriteSwitches(string? line) => File.WriteAllText(ProjectFile,
        "Type=Exe\r\nModule=M; M.bas\r\nStartup=\"Sub Main\"\r\nExeName32=\"Made.exe\"\r\nName=\"Pnm\"\r\n"
        + (line is null ? "" : $"\r\n[VBCompiler]\r\n{line}\r\n"));

    [Fact]
    public async Task Switches_are_agreed_to_once_for_an_unsaved_project_before_its_copy_is_written_and_the_copy_holds_them()
    {
        const string line = "LinkSwitches=/OUT:elsewhere.exe";
        WriteSwitches(line);
        var (service, project) = await Opened();
        Edit(Module(project), "' only in the editor");
        var (build, compiler, _, _) = Toolchain(service, project);
        windows.ShowDialog(Arg.Any<ProgramPlacesViewModel>()).Returns(call =>
        {
            log.Add($"asked about {call.Arg<ProgramPlacesViewModel>().Sections[0].Paths.Single()}, {(CopyExists ? "copy there" : "no copy")}");
            return true;
        });
        string? copied = null;
        compiler.Reads = path => copied = File.ReadAllText(path);

        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        log.Where(entry => entry.StartsWith("asked", StringComparison.Ordinal)).Should().Equal($"asked about {line}, no copy");
        Path.GetFileName(compiler.Built).Should().StartWith(Vb6BuildSource.CopyPrefix);
        compiler.MemberText.Should().Contain("' only in the editor");
        copied.Should().Contain("[VBCompiler]\r\n" + line);
        FolderNames().Should().Equal("M.bas", "Made.exe", "P.vbp");
    }

    // A file on another computer that the build opens (#7806) is agreed to before the copy is written, and the copy names it too.
    [Fact]
    public async Task Files_on_another_computer_are_agreed_to_once_for_an_unsaved_project_before_its_copy_is_written()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\nRelatedDoc=\\\\other.invalid\\share\\a.txt\r\n");
        var (service, project) = await Opened();
        Edit(Module(project), "' only in the editor");
        var (build, compiler, _, _) = Toolchain(service, project);
        windows.ShowDialog(Arg.Any<ProgramPlacesViewModel>()).Returns(call =>
        {
            log.Add($"asked about {call.Arg<ProgramPlacesViewModel>().Sections[0].Paths.Single()}, {(CopyExists ? "copy there" : "no copy")}");
            return true;
        });

        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        log.Where(entry => entry.StartsWith("asked", StringComparison.Ordinal)).Should()
            .Equal($"asked about {Vb6ProjectPaths.ToHostPath("\\\\other.invalid\\share\\a.txt")}, no copy");
        Path.GetFileName(compiler.Built).Should().StartWith(Vb6BuildSource.CopyPrefix);
        compiler.MemberText.Should().Contain("' only in the editor");
    }

    // The question is about the file on disk, and the copy holds the project as it was opened.
    [Fact]
    public async Task Unsaved_work_that_names_a_file_on_another_computer_the_saved_project_does_not_builds_no_copy()
    {
        WriteProject("RelatedDoc=\\\\other.invalid\\share\\a.txt\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));
        WriteProject("");
        var (build, compiler, _, _) = Toolchain(service, project);

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        compiler.Built.Should().BeNull();
        await windows.DidNotReceive().ShowDialog(Arg.Any<ProgramPlacesViewModel>());
        shown[^1].Should().Contain("Save the project and build it again");
        CopyExists.Should().BeFalse();
    }

    // The question is about the file on disk, and the copy holds the project as it was opened. Whoever is building changed neither.
    [Theory]
    [InlineData(null, "LinkSwitches=/OUT:elsewhere.exe", 1)]
    [InlineData("LinkSwitches=/OUT:elsewhere.exe", null, 0)]
    [InlineData("LinkSwitches=/OUT:elsewhere.exe", "LinkSwitches=/OUT:other.exe", 1)]
    public async Task A_project_file_whose_switches_changed_on_disk_after_it_was_opened_builds_no_copy(string? opened, string? later, int questions)
    {
        WriteSwitches(opened);
        var (service, project) = await Opened();
        Edit(Module(project));
        WriteSwitches(later);
        var (build, compiler, _, _) = Toolchain(service, project);

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        await windows.Received(questions).ShowDialog(Arg.Any<ProgramPlacesViewModel>());
        compiler.Built.Should().BeNull();
        shown.Should().ContainSingle().Which.Should().Contain("project file has changed since it was opened").And.Contain("nothing was built");
        FolderNames().Should().Equal("M.bas", "P.vbp");
    }

    // The developer took out the line a build had stopped at, with another editor, and the project is still open here as it was.
    [Theory]
    [InlineData("ExeName32=\"Made.exe\"\r\n")]
    [InlineData("Path32=bin\r\n")]
    [InlineData("Titl\u00e9=\"x\"\r\n")]
    public async Task A_project_file_mended_on_disk_builds_unless_unsaved_work_needs_a_copy_which_says_to_open_it_again(string line)
    {
        const string mended = "ExeName32=\"Made.exe\"\r\n";
        WriteProject(mended + line);
        var (service, project) = await Opened();
        var (build, compiler, _, _) = Toolchain(service, project);

        (await build.MakeWithVb6Async(project)).Should().BeFalse();
        shown.Should().ContainSingle().Which.Should().StartWith("Str.Vb6Toolchain.CompilationFailed | line 5 of the project file ")
            .And.EndWith("so nothing was built.");

        shown.Clear();
        WriteProject(mended);
        Edit(Module(project));
        (await build.MakeWithVb6Async(project)).Should().BeFalse();
        shown.Should().Equal($"Str.Vb6Toolchain.CompilationFailed | {project.Name}'s project file has changed since it was opened, so nothing "
            + "was built. Save your work, open the project again, and build it again.");
        compiler.Built.Should().BeNull();
        FolderNames().Should().Equal("M.bas", "P.vbp");

        // The advice works.
        shown.Clear();
        var (again, reopened) = await Opened();
        var (second, compiled, _, _) = Toolchain(again, reopened);
        (await second.MakeWithVb6Async(reopened)).Should().BeTrue();
        compiled.Built.Should().Be(ProjectFile);
        shown.Should().BeEmpty();
    }

    [Fact]
    public async Task A_project_file_mended_on_disk_with_nothing_unsaved_builds_without_opening_it_again()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\nTitl\u00e9=\"x\"\r\n");
        var (service, project) = await Opened();
        WriteProject("ExeName32=\"Made.exe\"\r\nTitle=\"x\"\r\n");
        var (build, compiler, _, _) = Toolchain(service, project);

        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        compiler.Built.Should().Be(ProjectFile);
        shown.Should().BeEmpty();
    }

    // The program judged, asked about and made is the one the line names, from the project's own file and from a copy.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_program_name_with_no_quotes_is_judged_asked_about_and_made(bool unsaved)
    {
        WriteProject("ExeName32=Made.exe\r\n");
        File.WriteAllText(Path.Join(Folder, "Made.exe"), "before");
        var (service, project) = await Opened();
        if (unsaved)
            Edit(Module(project));
        answer = MessageBoxResult.Yes;
        var (build, compiler, _, _) = Toolchain(service, project);

        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        shown.Should().Equal("Str.FilePicker.ReplaceExisting | Made.exe");
        File.ReadAllText(Path.Join(Folder, "Made.exe")).Should().Be("built");
        Path.GetFileName(compiler.Built)!.StartsWith(Vb6BuildSource.CopyPrefix, StringComparison.Ordinal).Should().Be(unsaved);
        FolderNames().Should().Equal("M.bas", "Made.exe", "P.vbp");
    }

    // Every entry that hands a project to a toolchain that builds it in place: File > Make with a toolchain kept for it and
    // File > Make With (MakeInPlaceAsync), Run > Start Once With (MakeAndStartAsync), and the two older commands.
    [Theory]
    [InlineData("Make with VB6")]
    [InlineData("File > Make, Make With")]
    [InlineData("Start with VB6")]
    [InlineData("Start Once With")]
    public async Task Every_build_in_place_is_given_the_copy_holding_the_unsaved_module_and_it_goes_afterwards(string command)
    {
        WriteProject("ExeName32=\"Made.exe\"\r\n");
        var (service, project) = await Opened();
        var module = Module(project);
        Edit(module, "' only in the editor");
        var (build, compiler, _, selected) = Toolchain(service, project);

        Func<Task> run = command switch
        {
            "Make with VB6" => () => build.MakeWithVb6Async(project),
            "File > Make, Make With" => () => build.MakeInPlaceAsync(project, selected),
            "Start with VB6" => () => build.RunWithVb6Async(project),
            _ => () => build.MakeAndStartAsync(project, selected),
        };
        await run();

        Path.GetFileName(compiler.Built).Should().StartWith(Vb6BuildSource.CopyPrefix).And.EndWith(".vbp");
        compiler.MemberText.Should().Contain("' only in the editor");
        File.ReadAllText(Path.Join(Folder, "Made.exe")).Should().Be("built");
        FolderNames().Should().Equal("M.bas", "Made.exe", "P.vbp");
        File.ReadAllText(ModuleFile).Should().NotContain("' only in the editor");
        // Only the build is given the copy: what's started, and what a Make reports, are the project's own.
        if (command.StartsWith("Start", StringComparison.Ordinal))
            build.Started.Should().Equal(Path.Join(Folder, "Made.exe"));
        else
        {
            var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            outcome.ProgramPath.Should().Be(Path.Join(Folder, "Made.exe"));
            outcome.ProjectPath.Should().Be(ProjectFile);
        }
    }

    [Fact]
    public async Task What_was_at_the_programs_path_is_read_after_the_copy_is_written_and_nothing_comes_before_the_build()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));
        File.WriteAllText(Path.Join(Folder, "Made.exe"), "old");
        answer = MessageBoxResult.Yes;
        var (build, _, _, selected) = Toolchain(service, project);
        watchAvailability = true;

        await build.MakeAndStartAsync(project, selected);

        log.Take(log.IndexOf("compiler reads copy") + 1).Should().Equal(
            // The question about replacing it, before anything is written.
            "program looked for, no copy",
            "copy written",
            "toolchain asked whether it's installed",
            "program looked for, copy there",
            "program read, copy there",
            "compiler reads copy");
        build.Started.Should().Equal(Path.Join(Folder, "Made.exe"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_program_that_arrives_while_the_copy_is_prepared_stops_the_build_and_the_copy_goes_before_the_box(bool start)
    {
        // Nobody agreed to replace it, and nobody made it here (#7834, #6666). Preparing the copy raises the event a second
        // time, and the program arrives then.
        WriteProject("ExeName32=\"Made.exe\"\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));
        var (build, compiler, _, _) = Toolchain(service, project);
        var applied = 0;
        events.Subscribe<ApplyAllUnsavedChangesEvent>(_ =>
        {
            if (++applied == 2)
                File.WriteAllText(Path.Join(Folder, "Made.exe"), "planted");
        });
        var whileShown = new List<string[]>();
        windows.When(shell => shell.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(),
            Arg.Any<MessageBoxIcon>(), Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>())).Do(_ => whileShown.Add(FolderNames()));

        if (start)
            await build.RunWithVb6Async(project);
        else
            (await build.MakeWithVb6Async(project)).Should().BeFalse();

        applied.Should().Be(2);
        log.Should().Contain("copy written");
        compiler.Built.Should().BeNull();
        build.Started.Should().BeEmpty();
        shown[0].Should().StartWith("Str.Dialog.ProgramPlace.Changed");
        whileShown[0].Should().Equal(["M.bas", "Made.exe", "P.vbp"], "the copy goes before the box about it waits");
        File.ReadAllText(Path.Join(Folder, "Made.exe")).Should().Be("planted");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_No_to_building_code_from_outside_this_computer_comes_before_any_copy(bool start)
    {
        WriteProject("ExeName32=\"Made.exe\"\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));
        var (build, compiler, _, selected) = Toolchain(service, project,
            new CodeTrust(windows, strings, path => Path.GetFileName(path) == "M.bas"));
        answer = MessageBoxResult.No;

        if (start)
            await build.MakeAndStartAsync(project, selected);
        else
            await build.MakeInPlaceAsync(project, selected);

        shown.Should().ContainSingle().Which.Should().StartWith(start ? "Str.CodeTrust.Prompt" : "Str.CodeTrust.BuildPrompt");
        log.Should().BeEmpty("nothing is prepared, and nothing is looked for");
        compiler.Built.Should().BeNull();
        FolderNames().Should().Equal("M.bas", "P.vbp");
    }

    [Theory(Skip = "Only Windows reads such a path as another computer's.", SkipUnless = nameof(OnWindows))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_No_to_the_programs_folder_on_another_computer_comes_before_any_copy(bool start)
    {
        WriteProject("ExeName32=\"Made.exe\"\r\nPath32=\"\\\\203.0.113.149\\s\\bin\"\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));
        var (build, compiler, _, selected) = Toolchain(service, project);
        answer = MessageBoxResult.No;

        if (start)
            await build.MakeAndStartAsync(project, selected);
        else
            await build.MakeInPlaceAsync(project, selected);

        shown.Should().ContainSingle().Which.Should().StartWith("Str.Dialog.NetworkOutput.");
        log.Should().BeEmpty("nothing is prepared, and nothing is looked for");
        compiler.Built.Should().BeNull();
        FolderNames().Should().Equal("M.bas", "P.vbp");
    }

    [Fact]
    public async Task A_program_moved_while_a_question_waited_is_not_built_from_a_copy_naming_its_new_folder()
    {
        // The questions are about the program's path as it was. The copy is rendered after them, and VB6 building in place
        // writes where it says.
        WriteProject("ExeName32=\"Made.exe\"\r\nPath32=\".\"\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));
        File.WriteAllText(Path.Join(Folder, "Made.exe"), "old");
        var (build, compiler, _, _) = Toolchain(service, project);
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(_ =>
        {
            var at = project.UnknownPreSectionLines.FindIndex(line => line.Item2.StartsWith("Path32", StringComparison.Ordinal));
            project.UnknownPreSectionLines[at] = (project.UnknownPreSectionLines[at].Item1, "Path32=\"elsewhere\"");
            return MessageBoxResult.Yes;
        });

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        log.Should().Equal("program looked for, no copy");
        compiler.Built.Should().BeNull();
        FolderNames().Should().Equal("M.bas", "Made.exe", "P.vbp");
        File.ReadAllText(Path.Join(Folder, "Made.exe")).Should().Be("old");
        (await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken))
            .ProgramPath.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Code_from_outside_this_computer_added_while_a_question_waited_is_not_built_from_a_copy_unasked(bool start)
    {
        // The project's saved file doesn't list it, and a copy would. A start asks about such code even with a toolchain whose
        // build runs none, since it starts the program.
        buildRunsNone = start;
        WriteProject("ExeName32=\"Made.exe\"\r\n");
        var (service, project) = await Opened();
        File.WriteAllText(Path.Join(Folder, "Made.exe"), "old");
        var (build, compiler, _, selected) = Toolchain(service, project,
            new CodeTrust(windows, strings, path => Path.GetFileName(path) == "Sent.bas"));
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), MessageBoxButtons.YesNo, Arg.Any<MessageBoxIcon>(),
            Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(_ =>
        {
            project.AddModule(new ModuleDefinition(project, "Sent", ModuleKind.StandardModule) { AbsolutePath = Path.Join(Folder, "Sent.bas") });
            return MessageBoxResult.Yes;
        });

        if (start)
            await build.MakeAndStartAsync(project, selected);
        else
            await build.MakeInPlaceAsync(project, selected);

        log.Should().Equal("program looked for, no copy");
        compiler.Built.Should().BeNull();
        build.Started.Should().BeEmpty();
        FolderNames().Should().Equal("M.bas", "Made.exe", "P.vbp");
    }

    [Fact]
    public async Task Make_with_VB6_asks_before_building_the_saved_files_of_an_AutoIncrementVer_project_and_Cancel_starts_nothing()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\nAutoIncrementVer=1\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));
        var (build, compiler, _, _) = Toolchain(service, project);
        answer = MessageBoxResult.Cancel;

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        shown.Should().ContainSingle().Which.Should().Be($"{AutoIncrementKey} | Pnm | M");
        compiler.Built.Should().BeNull();
        FolderNames().Should().Equal("M.bas", "P.vbp");
        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        outcome.WhyNot.Should().Contain("declined", "automation that started it is told, and isn't left waiting");
    }

    // #8505. VB6 wrote the next number into the file, HexIDE kept the old one, and the next save of the project asked about the
    // file. Keep My Changes then wrote the old number again. The lines VB6 adds are measured: where-make-puts-its-output.md.
    [Theory]
    [InlineData("")]
    [InlineData("HelpContextID=\"0\"\r\nCompatibleMode=\"0\"\r\nFavorPentiumPro(tm)=0\r\n")]
    public async Task The_version_a_build_raises_is_the_projects_from_then_on(string added)
    {
        WriteProject("ExeName32=\"Made.exe\"\r\nAutoIncrementVer=1\r\nRevisionVer=16\r\n");
        var (service, project) = await Opened();
        var (build, compiler, _, _) = Toolchain(service, project);
        compiler.Reads = path => File.WriteAllText(path, File.ReadAllText(path).Replace("RevisionVer=16", "RevisionVer=17") + added);

        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        project.PreSectionValue("RevisionVer").Should().Be("17");
        service.HasUnsavedChanges(project).Should().BeFalse();
        manager.LoadedProjects.Should().ContainSingle().Which.Should().BeSameAs(project);
        project.Description = "neu";
        await service.SaveProject(project, saveAs: false);
        await windows.DidNotReceive().ShowDialog(Arg.Any<FileConflictViewModel>());
        Lines(ProjectFile).Should().Contain(["RevisionVer=17", "Description=\"neu\"", .. added.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)]);
    }

    // The project's own change can't be built, and mustn't go for it either: only the number is taken over.
    [Theory]
    [InlineData("16", "17")]
    [InlineData("40", "40")]
    public async Task The_raised_version_joins_an_unsaved_change_and_one_typed_by_the_user_stays(string ours, string saved)
    {
        WriteProject("ExeName32=\"Made.exe\"\r\nAutoIncrementVer=1\r\nRevisionVer=16\r\n");
        var (service, project) = await Opened();
        project.Description = "neu";
        SetRevision(project, ours);
        var (build, compiler, _, _) = Toolchain(service, project);
        compiler.Reads = path => File.WriteAllText(path,
            File.ReadAllText(path).Replace("RevisionVer=16", "RevisionVer=17") + "HelpContextID=\"0\"\r\nFavorPentiumPro(tm)=0\r\n");

        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        service.HasUnsavedChanges(project).Should().BeTrue("its description isn't saved");
        await service.SaveProject(project, saveAs: false);
        await windows.DidNotReceive().ShowDialog(Arg.Any<FileConflictViewModel>());
        Lines(ProjectFile).Should().Contain(["Description=\"neu\"", "RevisionVer=" + saved, "HelpContextID=\"0\"",
            "FavorPentiumPro(tm)=0"], "the save asks nothing, so it mustn't drop what VB6 added either");
        Lines(ProjectFile).Should().OnlyHaveUniqueItems();
    }

    // Everything was saved as the build began, and VB6 can take a while.
    [Fact]
    public async Task The_raised_version_joins_a_change_made_while_VB6_was_building()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\nAutoIncrementVer=1\r\nRevisionVer=16\r\n");
        var (service, project) = await Opened();
        var (build, compiler, _, _) = Toolchain(service, project);
        compiler.Reads = path =>
        {
            project.Description = "neu";
            File.WriteAllText(path, File.ReadAllText(path).Replace("RevisionVer=16", "RevisionVer=17"));
        };

        (await build.MakeWithVb6Async(project)).Should().BeTrue();
        await service.SaveProject(project, saveAs: false);

        await windows.DidNotReceive().ShowDialog(Arg.Any<FileConflictViewModel>());
        Lines(ProjectFile).Should().Contain(["Description=\"neu\"", "RevisionVer=17"]);
    }

    // Whatever else changed is somebody's work, and the save asks about it as it did.
    [Theory]
    [InlineData("Module=Other; Other.bas\r\n")]
    [InlineData("CondComp=\"A = 1\"\r\n")]
    [InlineData(null)]
    public async Task With_an_unsaved_change_nothing_is_taken_over_where_more_than_settings_changed(string? added)
    {
        WriteProject("ExeName32=\"Made.exe\"\r\nTitle=\"T\"\r\nAutoIncrementVer=1\r\nRevisionVer=16\r\n");
        var (service, project) = await Opened();
        project.Description = "neu";
        var (build, compiler, _, _) = Toolchain(service, project);
        compiler.Reads = path => File.WriteAllText(path, File.ReadAllText(path).Replace("RevisionVer=16", "RevisionVer=17")
            .Replace("Title=\"T\"", added is null ? "Title=\"U\"" : "Title=\"T\"") + added);

        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        project.PreSectionValue("RevisionVer").Should().Be("16");
        project.Description.Should().Be("neu");
        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(false);
        var save = () => service.SaveProject(project, saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>();
        await windows.Received(1).ShowDialog(Arg.Any<FileConflictViewModel>());
    }

    [Fact]
    public async Task With_an_unsaved_change_nothing_is_taken_over_where_the_file_had_changed_before_the_build()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\nTitle=\"T\"\r\nAutoIncrementVer=1\r\nRevisionVer=16\r\n");
        var (service, project) = await Opened();
        project.Description = "neu";
        File.WriteAllText(ProjectFile, File.ReadAllText(ProjectFile).Replace("Title=\"T\"", "Title=\"Theirs\""));
        var (build, compiler, _, _) = Toolchain(service, project);
        compiler.Reads = path => File.WriteAllText(path, File.ReadAllText(path).Replace("RevisionVer=16", "RevisionVer=17"));

        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        windows.ShowDialog(Arg.Any<FileConflictViewModel>()).Returns(false);
        var save = () => service.SaveProject(project, saveAs: false);
        await save.Should().ThrowAsync<OperationCanceledException>("their title would go without a question");
        Lines(ProjectFile).Should().Contain(["Title=\"Theirs\"", "RevisionVer=17"]);
    }

    [Fact]
    public async Task A_program_that_was_made_stays_made_whatever_goes_wrong_with_the_new_version()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\nAutoIncrementVer=1\r\nRevisionVer=16\r\n");
        failsAfterwards = true;
        var (service, project) = await Opened();
        var (build, _, _, _) = Toolchain(service, project);

        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        outcome.ProgramPath.Should().Be(Path.Join(Folder, "Made.exe"));
    }

    private static void SetRevision(ProjectDefinition project, string value)
    {
        var at = project.UnknownPreSectionLines.FindIndex(line => line.Item2.StartsWith("RevisionVer", StringComparison.Ordinal));
        project.UnknownPreSectionLines[at] = (project.UnknownPreSectionLines[at].Item1, "RevisionVer=" + value);
    }

    [Fact]
    public async Task A_build_that_runs_too_long_leaves_no_copy()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));
        var (build, compiler, _, _) = Toolchain(service, project);
        compiler.Timeout = true;
        var whileShown = new List<string[]>();
        windows.When(shell => shell.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(),
            Arg.Any<MessageBoxIcon>(), Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>())).Do(_ => whileShown.Add(FolderNames()));

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        Path.GetFileName(compiler.Built).Should().StartWith(Vb6BuildSource.CopyPrefix);
        FolderNames().Should().Equal("M.bas", "P.vbp");
        whileShown.Should().ContainSingle("the copy goes before the box about the build waits")
            .Which.Should().Equal("M.bas", "P.vbp");
    }

    [Fact]
    public async Task A_compile_error_in_the_copied_module_marks_the_module_and_the_copy_goes()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\n");
        var (service, project) = await Opened();
        var module = Module(project);
        Edit(module);
        var (build, compiler, lsp, _) = Toolchain(service, project);
        // As the oracle's log printed one: the copy's path, whose case follows the copy's line.
        compiler.Fails = folder => $"\r\nCompile Error in File '{Path.Join(folder, "m.BAS")}', Line 2 : Variable not defined\r\n";

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        await lsp.Received(1).InjectDiagnosticsAsync(DocumentWireName.For(DocumentIdentity.For(module)),
            Arg.Is<HexIDE.Lsp.Messages.Diagnostic[]>(marks => marks.Length == 1 && marks[0].Message == "Variable not defined"),
            DiagnosticOwner.Vb6Compiler);
        shown.Should().BeEmpty("the error was placed, so the raw output isn't shown");
        FolderNames().Should().Equal("M.bas", "P.vbp");
    }

    [Fact]
    public async Task Output_that_places_no_error_is_shown_naming_the_developers_file_not_the_copys()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));
        var (build, compiler, _, _) = Toolchain(service, project);
        compiler.Fails = folder => $"Couldn't read '{Path.Join(folder, "M.bas")}'";

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        shown.Should().ContainSingle().Which.Should().Be($"Str.Vb6Toolchain.CompilationFailed | Couldn't read '{ModuleFile}'");
    }
}
