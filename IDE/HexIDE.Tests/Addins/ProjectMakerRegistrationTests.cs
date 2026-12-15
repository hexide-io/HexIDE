using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Lsp.Messages;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.Addins;

/// <summary>
/// Who may register what makes a project type's programs, what the IDE asks it, and how a registration is withdrawn
/// (#3411 slice 2.8, #5621). A maker's code makes files on the developer's machine and starts VB6's compiler, so this is
/// deny by default, one per type, contained, and withdrawn without waiting on the UI thread, as the run engine's
/// registration is (#5616). Each test reads what the IDE then holds, not only what the call returned.
/// </summary>
/// <remarks>
/// A maker comes only on the project type it makes (#6188). The makers here are written out, so each records what it's asked.
/// </remarks>
public sealed class ProjectMakerRegistrationTests : IdeCompositionTestBase
{
    private const string Vb6 = "hexide.vb6";

    private static AddinOrigin Owner(string id) => new(id, "Owner " + id) { IsComposed = true };

    private static RegistrationGrant Grant(string id, params string[] types) => new(id, Composed: true) { MakesProjectTypes = types };

    private static ProjectMakers Makers(params RegistrationGrant[] grants) => new() { Grants = grants };

    private static HexIdeHost Ide(ProjectMakers makers, ContributedProjects? types = null) =>
        new(null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            types ?? new ContributedProjects { Makers = makers }, new AddinResourceService(), new AddinLanguagePackService(),
            new AddinLanguageEditingService());

    private static ProjectDefinition Project(string? type = Vb6) => new(VBProjectType.EXE, "P") { ContributedBy = type };

    // A maker that records what it's asked, and throws where a test says.
    private sealed class FakeMaker : IProjectMaker
    {
        public int Calls { get; private set; }
        public int ProgramPaths { get; private set; }
        public Exception? RefusedTypeThrows { get; init; }
        public Exception? UnavailableThrows { get; init; }
        public Exception? MakeThrows { get; init; }
        public Func<IProjectToolchain?> ToolchainRead { get; set; } = () => null;

        public MakeRefusal? RefusedProgramType(ProjectDefinition project)
        {
            Calls++;
            return RefusedTypeThrows is null ? null : throw RefusedTypeThrows;
        }

        public (string Field, string Value)? RefusedProgramName(ProjectDefinition project)
        {
            Calls++;
            return null;
        }

        public string ProgramPath(ProjectDefinition project)
        {
            Calls++;
            ProgramPaths++;
            return "P.exe";
        }

        public MakeRefusal? Unavailable(string program)
        {
            Calls++;
            return UnavailableThrows is null ? null : throw UnavailableThrows;
        }

        public IReadOnlyList<string> WrittenBeside(string program)
        {
            Calls++;
            return [];
        }

        public void Make(ProjectDefinition project, string sources, string projectFile, string program)
        {
            Calls++;
            if (MakeThrows is not null)
                throw MakeThrows;
        }

        public IProjectToolchain? Toolchain
        {
            get
            {
                Calls++;
                return ToolchainRead();
            }
        }
    }

    // A type that an add-in of its own reads, with the maker given.
    private static AddinProjectType Type(string extension, IProjectMaker? maker) => new("Projects of " + extension)
    {
        FileNames = ["*." + extension],
        OpenAsync = (_, _, _) => Task.FromResult(new AddinProjectContent("P")),
        Maker = maker,
    };

    private static ContributedProjects Types(ProjectMakers makers) => new() { Makers = makers };

    private sealed class FakeToolchain(Func<bool> installed) : IProjectToolchain
    {
        public bool IsInstalled => installed();

        public Task<ToolchainBuild?> BuildAsync(ProjectDefinition project, string projectFile, string program,
            Action<string> keepRecovery) =>
            Task.FromResult<ToolchainBuild?>(new ToolchainBuild(0, ""));

        public IReadOnlyList<(string Uri, Diagnostic Diagnostic)> Diagnostics(string output, ProjectDefinition project) => [];
    }

    // A maker comes only on the type it makes, so the type is refused whole when its owner isn't granted the maker: nothing
    // is registered and none of the maker's code runs (#6188).
    [AvaloniaFact]
    public void A_type_whose_owner_isnt_granted_its_maker_is_refused_whole_on_every_route()
    {
        var makers = Makers(Grant("acme", "acme"), Grant("themes-only"));
        var types = Types(makers);
        var host = Ide(makers, types);
        var maker = new FakeMaker();

        FluentActions.Invoking(() => new AddinOwnedHost(host, null!, Owner("stranger")).RegisterProjectType(Type("stranger", maker)))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner stranger isn't one HexIDE lets make projects.");
        FluentActions.Invoking(() => types.Register(Type("themes", maker), Owner("themes-only")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner themes-only isn't one HexIDE lets make projects.");
        // A package naming itself as the composed owner holds no composed grant.
        FluentActions.Invoking(() => types.Register(Type("acme", maker), new AddinOrigin("acme", "Impostor")))
            .Should().Throw<InvalidOperationException>().WithMessage("Impostor isn't one HexIDE lets make projects.");
        // The IDE's own host names its caller as the owner, which here is this test assembly.
        FluentActions.Invoking(() => host.RegisterProjectType(Type("ide", maker)))
            .Should().Throw<InvalidOperationException>().WithMessage("* isn't one HexIDE lets make projects.");

        maker.Calls.Should().Be(0, "a refused owner's code never runs");
        types.Types.Should().BeEmpty("a type whose maker is refused is refused whole");
        makers.Makes(Project("acme")).Should().BeFalse();
    }

    // A type's id is decided by the registry, from the owner's id or the identity its grant reserves, never by the maker: a
    // granted owner's maker is offered for that type and no other.
    [AvaloniaFact]
    public void A_granted_owner_makes_its_own_type_and_nothing_else()
    {
        var makers = Makers(Grant("acme", "acme2"), Grant("acme2", "acme2"));
        var types = Types(makers);

        FluentActions.Invoking(() => types.Register(Type("acme", new FakeMaker()), Owner("acme")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner acme isn't one HexIDE lets make acme projects.");
        types.Types.Should().BeEmpty();

        using var registered = types.Register(Type("acme2", new FakeMaker()), Owner("acme2"));
        makers.Makes(Project("acme2")).Should().BeTrue();
        makers.Makes(Project()).Should().BeFalse("a maker is offered only for its own type");
        types.Types.Should().ContainSingle().Which.Type.Maker.Should().BeNull("the IDE reaches a maker only through the registry's containment");
    }

    // The maker is registered before the type is added, so a type refused after that takes its maker out with it.
    [AvaloniaFact]
    public void A_type_refused_after_its_maker_registered_takes_the_maker_out_with_it()
    {
        var makers = Makers(Grant("acme", "acme"), Grant("other", "other"));
        var types = Types(makers);
        using var first = types.Register(Type("acme", null), Owner("acme"));

        FluentActions.Invoking(() => types.Register(Type("acme", new FakeMaker()), Owner("other")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner other contributes a project type for '*.acme', which another project type reads already.");

        makers.Makes(Project("other")).Should().BeFalse("the refused type's maker went with it");
        // As with any withdrawn maker, its type is free again once the UI thread has let it go.
        Dispatcher.UIThread.RunJobs();
        using var again = types.Register(Type("other", new FakeMaker()), Owner("other"));
        makers.Makes(Project("other")).Should().BeTrue("and left the type's id free");
    }

    // The type's handle is the maker's: disposing it withdraws both.
    [AvaloniaFact]
    public void Withdrawing_a_type_withdraws_its_maker()
    {
        var makers = Makers(Grant("acme", "acme"));
        var types = Types(makers);
        var maker = new FakeMaker();
        var registered = types.Register(Type("acme", maker), Owner("acme"));
        makers.Makes(Project("acme")).Should().BeTrue();

        registered.Dispose();

        makers.Makes(Project("acme")).Should().BeFalse();
        makers.For(Project("acme")).Should().BeNull();
        Dispatcher.UIThread.RunJobs();
        maker.Calls.Should().Be(0);
    }

    // A slow or hostile maker's makes still run under VB6's toolchain's shape until a second type's owner is granted one
    // (#6188). Until then the IProjectToolchain the API publishes is VB6's, and its captions are HexIDE's own keys, so no
    // owner but HexIDE's own Basic provider may be granted a maker.
    [Fact]
    public void Only_the_Basic_provider_is_granted_a_maker_until_the_toolchain_is_reshaped()
    {
        RegistrationGrants.All.Where(grant => grant.MakesProjectTypes.Count > 0).Select(grant => grant.OwnerId)
            .Should().NotBeEmpty().And.OnlyContain(id => id == RegistrationGrants.BasicProvider,
                "IProjectToolchain is VB6's toolchain's shape, captioned with HexIDE's own keys; #6188 reshapes it, with the "
                + "captions taken from the owner's granted language-pack keys, before any other owner's grant names a maker");
    }

    [AvaloniaFact]
    public void A_second_maker_for_a_type_is_refused_naming_both_owners_and_the_first_stands()
    {
        var makers = Makers(Grant("a", Vb6), Grant("b", Vb6));
        var first = new FakeMaker();
        var second = new FakeMaker();
        makers.Register(first, Vb6, Owner("a"));

        FluentActions.Invoking(() => makers.Register(second, Vb6, Owner("b")))
            .Should().Throw<InvalidOperationException>()
            .WithMessage("Owner b can't make hexide.vb6 projects: Owner a (a) makes them already.");

        makers.For(Project())!.ProgramPath(Project());
        first.ProgramPaths.Should().Be(1, "the first maker still serves the type");
        second.ProgramPaths.Should().Be(0);
    }

    [AvaloniaFact]
    public void A_maker_that_throws_when_asked_answers_as_no_toolchain_and_stays_registered()
    {
        var makers = Makers(Grant("a", Vb6));
        var maker = new FakeMaker { ToolchainRead = () => throw new InvalidOperationException("boom") };
        makers.Register(maker, Vb6, Owner("a"));

        makers.InstalledToolchainFor(Project()).Should().BeNull();

        maker.ToolchainRead = () => new FakeToolchain(() => throw new InvalidOperationException("boom"));
        makers.InstalledToolchainFor(Project()).Should().BeNull();

        maker.ToolchainRead = () => new FakeToolchain(() => true);
        makers.InstalledToolchainFor(Project()).Should().NotBeNull();
        makers.Makes(Project()).Should().BeTrue("a throw is contained, and the maker stays");
    }

    [AvaloniaFact]
    public void What_a_make_needs_from_a_maker_that_throws_goes_on_to_the_make_which_fails()
    {
        var makers = Makers(Grant("a", Vb6));
        makers.Register(new FakeMaker { UnavailableThrows = new InvalidOperationException("no runner") }, Vb6, Owner("a"));

        FluentActions.Invoking(() => makers.For(Project())!.Unavailable("P.exe"))
            .Should().Throw<InvalidOperationException>().WithMessage("no runner");
        makers.Makes(Project()).Should().BeTrue();
    }

    [AvaloniaFact]
    public void A_maker_that_throws_while_answering_for_the_project_type_fails_the_make()
    {
        var makers = Makers(Grant("a", Vb6));
        makers.Register(new FakeMaker { RefusedTypeThrows = new InvalidOperationException("unknown type") }, Vb6, Owner("a"));

        FluentActions.Invoking(() => makers.For(Project())!.RefusedProgramType(Project()))
            .Should().Throw<InvalidOperationException>().WithMessage("unknown type");
        makers.Makes(Project()).Should().BeTrue();
    }

    [Theory]
    [InlineData(VBProjectType.EXE, null)]
    [InlineData(VBProjectType.OleExe, null)]
    [InlineData(VBProjectType.OleDll, MakeRefusalReason.NoProgram)]
    [InlineData(VBProjectType.Control, MakeRefusalReason.NoProgram)]
    public void The_Basic_maker_answers_whether_the_project_type_makes_a_program(VBProjectType type, MakeRefusalReason? reason)
    {
        IProjectMaker maker = new Vb6ProjectMaker();
        var refusal = maker.RefusedProgramType(new ProjectDefinition(type, "P"));
        (refusal?.Reason).Should().Be(reason);
    }

    [AvaloniaFact]
    public void Disposing_from_another_thread_never_waits_and_the_maker_is_asked_nothing_more()
    {
        var makers = Makers(Grant("a", Vb6));
        var changed = 0;
        makers.Changed += () => changed++;
        var registration = makers.Register(new FakeMaker(), Vb6, Owner("a"));
        Dispatcher.UIThread.RunJobs();
        changed.Should().Be(1, "registering is announced, on the UI thread");

        // The UI thread is held in Wait here, so a dispose that waited on it would never return.
        Task.Run(registration.Dispose).Wait(TimeSpan.FromSeconds(10)).Should().BeTrue("a dispose that waited on the UI thread would hang");

        makers.Makes(Project()).Should().BeFalse("a withdrawn maker is asked nothing from the moment its handle is disposed");
        makers.For(Project()).Should().BeNull();
        changed.Should().Be(1, "the rest is posted, not run under the caller's lock");
        Dispatcher.UIThread.RunJobs();

        changed.Should().Be(2);
        makers.Register(new FakeMaker(), Vb6, Owner("a")).Should().NotBeNull("once let go, its type is free again");
    }

    [AvaloniaFact]
    public void A_handle_disposed_late_never_takes_out_a_maker_registered_after_it()
    {
        var makers = Makers(Grant("a", Vb6));
        var first = makers.Register(new FakeMaker(), Vb6, Owner("a"));
        first.Dispose();
        Dispatcher.UIThread.RunJobs();
        makers.Register(new FakeMaker(), Vb6, Owner("a"));

        first.Dispose();
        Dispatcher.UIThread.RunJobs();

        makers.Makes(Project()).Should().BeTrue();
    }

    // The provider's other registrations go to a substitute: several of them reach the application's own resources and
    // text, which other tests in the run also change. Its project type, and the maker on it, go through the owned host,
    // under HexIDE's real grants.
    [AvaloniaFact]
    public void The_provider_brings_VB6s_maker_on_VB6s_type_and_withdraws_both_when_disposed()
    {
        var makers = new ProjectMakers();
        var types = Types(makers);
        var owned = new AddinOwnedHost(Ide(makers, types), null!, HexIDE.Tests.Projects.TestMakers.BasicProvider);
        var provider = new HexIDE.Runtime.BasicProvider();

        provider.Initialize(new TypeHost(Substitute.For<IHexIdeHost>(), owned));

        makers.Makes(Project()).Should().BeTrue();
        types.Types.Should().ContainSingle(type => type.AddinId == Vb6).Which.Type.Maker.Should().BeNull();
        var second = new FakeMaker();
        FluentActions.Invoking(() => owned.RegisterProjectType(
                HexIDE.Runtime.Serialization.Vb6ProjectFileFormat.ProjectType() with { Maker = second }))
            .Should().Throw<InvalidOperationException>().WithMessage("*HexIDE.Basic (hexide.basic) makes them already.");
        second.Calls.Should().Be(0);

        provider.Dispose();
        Dispatcher.UIThread.RunJobs();

        makers.Makes(Project()).Should().BeFalse("disabling the provider withdraws its type, and its maker with it");
        types.Types.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void A_host_that_isnt_one_HexIDE_gives_an_add_in_gets_no_maker()
    {
        using var provider = new HexIDE.Runtime.BasicProvider();

        FluentActions.Invoking(() => provider.Initialize(Substitute.For<IHexIdeHost>())).Should().NotThrow();
    }

    // A host that takes everything else the provider registers, as a substitute, and forwards its project types.
    private sealed class TypeHost(IHexIdeHost inner, IHexIdeHost types) : IHexIdeHost
    {
        public IMenuContributor Menus => inner.Menus;
        public IToolWindowContributor ToolWindows => inner.ToolWindows;
        public IAddinEvents Events => inner.Events;
        public IAddinRegistry Registry => inner.Registry;
        public IEditorAccess Editor => inner.Editor;
        public IProjectAccess Project => inner.Project;
        public IDiagnosticsAccess Diagnostics => inner.Diagnostics;
        public IOptionsPageContributor Options => inner.Options;
        public IServerChatTools ServerChatTools => inner.ServerChatTools;
        public IDisposable RegisterCommand(string id, string label, Action onInvoke, string? gesture = null, Func<bool>? canExecute = null) =>
            inner.RegisterCommand(id, label, onInvoke, gesture, canExecute);
        public IDisposable RegisterCommand(string id, AddinTitle label, Action onInvoke, string? gesture = null, Func<bool>? canExecute = null) =>
            inner.RegisterCommand(id, label, onInvoke, gesture, canExecute);
        public IDisposable RegisterComponent(IComponentClass component) => inner.RegisterComponent(component);
        public IDisposable RegisterToolboxItem(IComponentClass component, string? iconKey = null) =>
            inner.RegisterToolboxItem(component, iconKey);
        public IDisposable RegisterControlLibrary(IControlLibrary library, Func<IReadOnlyList<IComponentClass>> controls) =>
            inner.RegisterControlLibrary(library, controls);
        public IDisposable RegisterProjectTemplate(IAddinProjectTemplate template) => inner.RegisterProjectTemplate(template);
        public bool RunProject() => inner.RunProject();
        public bool StopProject() => inner.StopProject();
        public IAddinServerConnection RegisterLanguageServer(AddinLanguageServer server) => inner.RegisterLanguageServer(server);
        public IDisposable RegisterDebugLaunch(AddinDebugLaunch launch) => inner.RegisterDebugLaunch(launch);
        public IDisposable RegisterProjectType(AddinProjectType type) => types.RegisterProjectType(type);
        public IDisposable RegisterResources(Uri dictionary) => inner.RegisterResources(dictionary);
        public IDisposable RegisterLanguagePacks(Uri folder) => inner.RegisterLanguagePacks(folder);
        public IDisposable RegisterDesignerPictures(Func<IDesignerDrawingSurface, IDesignerPictures> pictures) =>
            inner.RegisterDesignerPictures(pictures);
        public IDisposable RegisterDesignPositions(IDesignPositions positions) => inner.RegisterDesignPositions(positions);
        public IDisposable RegisterLanguageEditing(HexIDE.Language.LanguageEditing editing) => inner.RegisterLanguageEditing(editing);
        public IDisposable RegisterRunEngine(Func<HexIDE.IDE.RunEngineServices, HexIDE.IDE.IRunEngine> engine) => inner.RegisterRunEngine(engine);
        public IDisposable RegisterObjectBrowserLibrary(ObjectBrowserLibrary library) => inner.RegisterObjectBrowserLibrary(library);
    }

    private static (ProjectService Service, IWindowManager Windows) Service(ProjectMakers makers, string exe)
    {
        var windows = Substitute.For<IWindowManager>();
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>()).Returns(exe);
        var localization = Substitute.For<HexIDE.Localization.ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() + " {0}");
        // VB6's type, registered as the composition registers it, with these makers.
        var types = new ContributedProjects { Makers = makers };
        HexIDE.Tests.Infrastructure.Vb6Types.Register(types);
        var service = new ProjectService(() => throw new InvalidOperationException(), windows, Substitute.For<IEventBus>(),
            Substitute.For<IProjectManager>(), Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            Substitute.For<HexIDE.Sidecar.IUserSidecarService>(), new FileBaselineStore(), localization,
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), contributed: types);
        return (service, windows);
    }

    private static ProjectDefinition MadeProject()
    {
        var project = Project();
        var module = new ModuleDefinition(project, "Module1", ModuleKind.StandardModule);
        module.UpdateCode("Sub Main()\nEnd Sub");
        project.AddModule(module);
        return project;
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task A_maker_that_throws_while_making_fails_the_Make_which_is_never_reported_as_made()
    {
        var folder = Directory.CreateTempSubdirectory("hexide-maker-throws-").FullName;
        try
        {
            var makers = Makers(Grant(RegistrationGrants.BasicProvider, Vb6));
            makers.Register(new FakeMaker { MakeThrows = new IOException("disk full") }, Vb6, HexIDE.Tests.Projects.TestMakers.BasicProvider);
            var exe = Path.Join(folder, "Made.exe");
            var (service, windows) = Service(makers, exe);
            var project = MadeProject();

            var make = () => service.MakeProject(project);

            await make.Should().ThrowAsync<IOException>();
            var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            outcome.ProgramPath.Should().BeNull();
            outcome.WhyNot.Should().Be("Make failed: disk full");
            await windows.Received(1).MessageBox("Str.MakeProject.Failed disk full", icon: MessageBoxIcon.Error);
            project.Modules[0].AbsolutePath.Should().BeNull("the paths Make repointed are put back");
            File.Exists(exe).Should().BeFalse();
            makers.Makes(project).Should().BeTrue("the IDE stays usable, and so does the maker's registration");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [AvaloniaFact]
    public async Task With_no_maker_a_Make_reached_directly_is_refused_and_logged_with_no_box()
    {
        var (service, windows) = Service(Makers(), Path.Join(Path.GetTempPath(), "never.exe"));

        var make = () => service.MakeProject(MadeProject());

        await make.Should().ThrowAsync<OperationCanceledException>();
        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        outcome.WhyNot.Should().Be("nothing loaded makes hexide.vb6 projects, so P wasn't made");
        await windows.DidNotReceive().SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>());
        await windows.DidNotReceiveWithAnyArgs().MessageBox(default!);
    }

    // The compiler comes from the user's machine, never from a project (#5621, condition 4): VB6_EXE, then VB6's install
    // folders, read once when the toolchain is made. The project reaches the start only as the path VB6 is told to build, so a
    // project file naming other programs changes nothing, and the start below is the only one the toolchain makes.
    [Fact]
    public void Nothing_in_a_project_names_the_program_Make_with_VB6_starts()
    {
        var previous = Environment.GetEnvironmentVariable("VB6_EXE");
        Environment.SetEnvironmentVariable("VB6_EXE", Environment.ProcessPath);
        Vb6Toolchain toolchain;
        try { toolchain = new Vb6Toolchain(); }
        finally { Environment.SetEnvironmentVariable("VB6_EXE", previous); }
        var folder = Directory.CreateTempSubdirectory("hexide-compiler-").FullName;
        try
        {
            var vbp = Path.Join(folder, "P.vbp");
            File.WriteAllText(vbp, "Type=Exe\r\nExeName32=\"C:\\Windows\\System32\\calc.exe\"\r\nVB6_EXE=\"C:\\evil\\VB6.EXE\"\r\n");

            var start = toolchain.StartInfo(vbp, null, "log.txt");

            start.FileName.Should().Be(Environment.ProcessPath);
            start.UseShellExecute.Should().BeFalse();
            start.Arguments.Should().Be($"/make \"{vbp}\" /out \"log.txt\"");
        }
        finally
        {
            Directory.Delete(folder, true);
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Join(dir.FullName, "CLAUDE.md"))) dir = dir.Parent;
        var source = File.ReadAllText(Path.Join(dir!.FullName, "IDE/HexIDE.Runtime/Making/Vb6Toolchain.cs"));
        System.Text.RegularExpressions.Regex.Matches(source, @"Process\.Start\(|new ProcessStartInfo|new Process\(").Select(m => m.Value)
            .Should().Equal(["Process.Start("], "the toolchain starts the compiler in one place");
        source.Should().Contain("Process.Start(StartInfo(projectPath, outputDirectory, logPath))");
    }
}
