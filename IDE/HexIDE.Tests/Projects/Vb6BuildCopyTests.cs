using System.IO;
using HexIDE.Debugging;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Make and Run with VB6 build what the IDE shows (#749): with something unsaved, a copy of the project file is written beside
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

    private ProjectService Service()
    {
        manager = new ProjectManager(Substitute.For<IEditorService>(), events, () => Substitute.For<ILspClient>());
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var types = new ContributedProjects();
        Vb6Types.Register(types, new Vb6ProjectFileFormat());
        return new ProjectService(() => throw new InvalidOperationException("no new-project dialog"), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(),
            strings, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), contributed: types,
            outsideSaves: new OutsideSaveConsent(() => new ConsentStore(Path.Join(root, "profile", "save-outside-consent.json"))));
    }

    private async Task<(ProjectService Service, ProjectDefinition Project)> Opened()
    {
        var service = Service();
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

        using var source = await service.PrepareVb6BuildAsync(manager.LoadedProjects[0], Ask);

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

        using (var source = await service.PrepareVb6BuildAsync(project, Ask))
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

        using var source = await service.PrepareVb6BuildAsync(project, Ask);

        var folder = Path.GetFileNameWithoutExtension(source!.ProjectFile);
        Lines(source.ProjectFile).Should().Contain($"Module=Added; {folder}\\Added.bas").And.Contain("Module=M; M.bas");
        File.Exists(Path.Join(Folder, folder, "Added.bas")).Should().BeTrue();
        added.AbsolutePath.Should().BeNull();
        source.MapOutput("Compile Error in File 'x'").Should().Be("Compile Error in File 'x'", "it has no file of its own to name");
    }

    [Fact]
    public async Task A_change_to_the_project_alone_is_built_from_a_copy_with_no_member_written()
    {
        var (service, project) = await Opened();
        project.UnknownPreSectionLines.Add((project.UnknownPreSectionLines.Count, "HelpFile=\"Made.hlp\""));

        using var source = await service.PrepareVb6BuildAsync(project, Ask);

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

        using var source = await service.PrepareVb6BuildAsync(project, Ask);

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

        using var source = await service.PrepareVb6BuildAsync(project, Ask);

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

        using var source = await service.PrepareVb6BuildAsync(project, Ask);

        Lines(source!.ProjectFile).Should().Contain("ExeName32=\"P.exe\"")
            .And.NotContain(line => line.StartsWith("Path32", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task An_error_printed_in_a_copied_member_names_the_members_own_file()
    {
        var (service, project) = await Opened();
        Edit(Module(project));

        using var source = await service.PrepareVb6BuildAsync(project, Ask);

        // As the oracle's log printed one, in capitals where the copy's line had them.
        var printed = Path.Join(Folder, Path.GetFileNameWithoutExtension(source!.ProjectFile).ToUpperInvariant(), "m.BAS");
        source.MapOutput($"Compile Error in File '{printed}', Line 2 : Variable not defined")
            .Should().Be($"Compile Error in File '{ModuleFile}', Line 2 : Variable not defined");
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

        var source = await service.PrepareVb6BuildAsync(project, Ask);

        source.Should().BeNull();
        shown.Should().ContainSingle().Which.Should().StartWith("Str.Naming.Msg.NotAFileName");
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

        (await service.PrepareVb6BuildAsync(project, Ask)).Should().BeNull();
        status.Should().ContainSingle().Which.Should().Be("Str.StatusBar.SaveOutside.NotSaved | P.vbp");
        FolderNames().Should().Equal("M.bas", "P.vbp");
        shown.Should().BeEmpty("nothing is asked");

        service.OutsideSaves.Grant(Path.GetFullPath(group), Path.GetFullPath(ProjectFile));
        using var source = await service.PrepareVb6BuildAsync(project, Ask);
        source!.IsCopy.Should().BeTrue();
    }

    [Fact]
    public async Task With_AutoIncrementVer_and_something_unsaved_Cancel_builds_nothing_and_OK_builds_the_saved_files()
    {
        WriteProject("AutoIncrementVer=1\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));

        answer = MessageBoxResult.Cancel;
        (await service.PrepareVb6BuildAsync(project, Ask)).Should().BeNull();
        asked.Should().Equal("M");
        FolderNames().Should().Equal("M.bas", "P.vbp");

        answer = MessageBoxResult.Ok;
        using var source = await service.PrepareVb6BuildAsync(project, Ask);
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

        using var source = await service.PrepareVb6BuildAsync(project, Ask);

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

        (await service.PrepareVb6BuildAsync(project, Ask)).Should().BeNull();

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

        using (var source = await service.PrepareVb6BuildAsync(project, Ask))
        {
            Lines(source!.ProjectFile).Should().Contain("Form=Form1.frm", "an unchanged form builds from its own file");
            shown.Should().BeEmpty();
        }

        form.UpdateCode(form.Code + "' edited\r\n");
        (await service.PrepareVb6BuildAsync(project, Ask)).Should().BeNull();
        shown.Should().ContainSingle();
        FolderNames().Should().Equal("Form1.frm", "M.bas", "P.vbp");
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

        using var source = await service.PrepareVb6BuildAsync(project, Ask);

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

        using var source = await service.PrepareVb6BuildAsync(project, Ask);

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

    // ── Through Make with VB6 ───────────────────────────────────────────────────────────────────────────

    // VB6's toolchain with only the compiler stood in for, as Vb6ToolchainReplacementTests stands it in.
    private sealed class Compiler(string program) : Vb6Toolchain
    {
        public string? Built { get; private set; }
        public string? MemberText { get; private set; }
        public bool Timeout { get; set; }
        public Func<string, string>? Fails { get; set; }

        internal override Task<ToolchainBuild?> RunVb6Async(string projectPath, string? outputDirectory)
        {
            Built = projectPath;
            var folder = Path.Join(Path.GetDirectoryName(projectPath)!, Path.GetFileNameWithoutExtension(projectPath));
            MemberText = File.Exists(Path.Join(folder, "M.bas")) ? File.ReadAllText(Path.Join(folder, "M.bas")) : null;
            if (Timeout)
                return Task.FromResult<ToolchainBuild?>(null);
            if (Fails is { } output)
                return Task.FromResult<ToolchainBuild?>(new(1, output(folder)));
            File.WriteAllText(Path.Join(outputDirectory ?? Path.GetDirectoryName(projectPath)!, program), "built");
            return Task.FromResult<ToolchainBuild?>(new(0, ""));
        }
    }

    private (Vb6ToolchainService Build, Compiler Compiler, ILspClient Lsp) Toolchain(ProjectService service)
    {
        var lsp = Substitute.For<ILspClient>();
        var previous = Environment.GetEnvironmentVariable("VB6_EXE");
        // The toolchain finds VB6.EXE when it's made, so the variable is set first.
        Environment.SetEnvironmentVariable("VB6_EXE", Environment.ProcessPath);
        try
        {
            var compiler = new Compiler("Made.exe");
            return (new Vb6ToolchainService(lsp, events, windows, strings, new CodeTrust(windows, strings, _ => false),
                new ProjectRunRecords(Path.Join(root, "profile")), TestMakers.Vb6WithMaker(Path.GetTempPath(), compiler),
                new NetworkOutputConsent(), service), compiler, lsp);
        }
        finally { Environment.SetEnvironmentVariable("VB6_EXE", previous); }
    }

    [Fact]
    public async Task Make_with_VB6_builds_the_copy_holding_the_unsaved_module_and_removes_it_afterwards()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\n");
        var (service, project) = await Opened();
        var module = Module(project);
        Edit(module, "' only in the editor");
        var (build, compiler, _) = Toolchain(service);

        (await build.MakeWithVb6Async(project)).Should().BeTrue();

        Path.GetFileName(compiler.Built).Should().StartWith(Vb6BuildSource.CopyPrefix).And.EndWith(".vbp");
        compiler.MemberText.Should().Contain("' only in the editor");
        File.ReadAllText(Path.Join(Folder, "Made.exe")).Should().Be("built");
        FolderNames().Should().Equal("M.bas", "Made.exe", "P.vbp");
        File.ReadAllText(ModuleFile).Should().NotContain("' only in the editor");
    }

    [Fact]
    public async Task Make_with_VB6_asks_before_building_the_saved_files_of_an_AutoIncrementVer_project_and_Cancel_starts_nothing()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\nAutoIncrementVer=1\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));
        var (build, compiler, _) = Toolchain(service);
        answer = MessageBoxResult.Cancel;

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        shown.Should().ContainSingle().Which.Should().Be($"{AutoIncrementKey} | Pnm | M");
        compiler.Built.Should().BeNull();
        FolderNames().Should().Equal("M.bas", "P.vbp");
    }

    [Fact]
    public async Task A_build_that_runs_too_long_leaves_no_copy()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\n");
        var (service, project) = await Opened();
        Edit(Module(project));
        var (build, compiler, _) = Toolchain(service);
        compiler.Timeout = true;

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        Path.GetFileName(compiler.Built).Should().StartWith(Vb6BuildSource.CopyPrefix);
        FolderNames().Should().Equal("M.bas", "P.vbp");
    }

    [Fact]
    public async Task A_compile_error_in_the_copied_module_marks_the_module_and_the_copy_goes()
    {
        WriteProject("ExeName32=\"Made.exe\"\r\n");
        var (service, project) = await Opened();
        var module = Module(project);
        Edit(module);
        var (build, compiler, lsp) = Toolchain(service);
        compiler.Fails = folder => $"\r\nCompile Error in File '{Path.Join(folder, "M.bas")}', Line 2 : Variable not defined\r\n";

        (await build.MakeWithVb6Async(project)).Should().BeFalse();

        await lsp.Received(1).InjectDiagnosticsAsync(DocumentWireName.For(DocumentIdentity.For(module)),
            Arg.Is<HexIDE.Lsp.Messages.Diagnostic[]>(marks => marks.Length == 1 && marks[0].Message == "Variable not defined"),
            DiagnosticOwner.Vb6Compiler);
        shown.Should().BeEmpty("the error was placed, so the raw output isn't shown");
        FolderNames().Should().Equal("M.bas", "P.vbp");
    }
}
