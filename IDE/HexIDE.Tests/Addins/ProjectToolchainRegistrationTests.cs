using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;
using Architecture = System.Runtime.InteropServices.Architecture;

namespace HexIDE.Tests.Addins;

/// <summary>
/// Who may register what builds a project type's programs, what the IDE asks it, and how a registration is withdrawn
/// (#6812). A toolchain runs a build on the developer's machine and decides where a program is written, so this is deny by
/// default, only for a type the same owner registered, captioned only from the owner's own text, contained, and withdrawn
/// without waiting on the UI thread, as a maker is. Each test reads what the IDE then holds, not only what the call returned.
/// </summary>
public sealed class ProjectToolchainRegistrationTests : IdeCompositionTestBase
{
    private const string Vb6 = "hexide.vb6";

    private static AddinOrigin Owner(string id) => new(id, "Owner " + id) { IsComposed = true };

    // A grant to build these types, captioned from the owner's own text area.
    private static RegistrationGrant Grant(string id, params string[] types) =>
        new(id, Composed: true) { BuildsProjectTypes = types, LanguagePackKeys = ["Str.Acme.*"] };

    private static ContributedProjects Types(params RegistrationGrant[] grants) =>
        new() { Toolchains = new ProjectToolchains { Grants = grants } };

    // A type an add-in of its own reads, whose id is its owner's.
    private static AddinProjectType Type(string extension) => new("Projects of " + extension)
    {
        FileNames = ["*." + extension],
        OpenAsync = (_, _, _) => Task.FromResult(new AddinProjectContent("P")),
    };

    private static ProjectDefinition Project(string? type = Vb6) => new(VBProjectType.EXE, "P") { ContributedBy = type };

    private static HexIdeHost Ide(ContributedProjects types) =>
        new(null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            types, new AddinResourceService(), new AddinLanguagePackService(), new AddinLanguageEditingService());

    // A toolchain that records what it's asked, and throws where a test says.
    private sealed class FakeToolchain(string id = "acme.compiler", string captionKey = "Str.Acme.Compiler") : IProjectToolchain, IDisposable
    {
        public int Calls { get; private set; }
        public int Builds { get; private set; }
        public bool Disposed { get; private set; }
        public Exception? Throws { get; set; }
        public string CurrentId { get; set; } = id;
        public BuildRunsProjectCode Declares { get; init; } = BuildRunsProjectCode.Runs;
        public ToolchainBuildInput Input { get; init; } = ToolchainBuildInput.ProjectInPlace;

        private T Answer<T>(T value)
        {
            Calls++;
            return Throws is null ? value : throw Throws;
        }

        public string Id => Answer(CurrentId);
        public string CaptionKey => Answer(captionKey);
        public ToolchainAvailability Availability => Answer(ToolchainAvailability.Installed);
        public Architecture TargetArchitecture(ProjectDefinition project) => Answer(Architecture.Arm64);
        public BuildRunsProjectCode RunsProjectCode => Answer(Declares);
        public bool CanStartWhatItMade => Answer(true);
        public ToolchainBuildInput BuildInput => Answer(Input);

        public Task<ToolchainResult?> BuildAsync(ToolchainBuildRequest request)
        {
            Builds++;
            return Task.FromResult<ToolchainResult?>(Answer(new ToolchainResult(true, "", [], [request.Program])));
        }

        public void Dispose() => Disposed = true;
    }

    // One that says nothing about whether building runs the project's code, nor whether it can start what it made.
    private sealed class SilentToolchain : IProjectToolchain
    {
        public string Id => "silent";
        public string CaptionKey => "Str.Acme.Silent";
        public ToolchainAvailability Availability => ToolchainAvailability.Installed;
        public Architecture TargetArchitecture(ProjectDefinition project) => Architecture.X64;
        public Task<ToolchainResult?> BuildAsync(ToolchainBuildRequest request) => Task.FromResult<ToolchainResult?>(null);
    }

    // --- Refusals ---

    [AvaloniaFact]
    public void An_owner_with_no_grant_to_build_is_refused_and_none_of_its_toolchains_code_runs()
    {
        var types = Types(Grant("acme", "acme"), new RegistrationGrant("themes-only", Composed: true) { LanguagePackKeys = ["Str.Acme.*"] });
        using var stranger = types.Register(Type("stranger"), Owner("stranger"));
        using var themes = types.Register(Type("themes"), Owner("themes-only"));
        var toolchain = new FakeToolchain();

        FluentActions.Invoking(() => types.RegisterToolchain("stranger", toolchain, Owner("stranger")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner stranger isn't one HexIDE lets build projects.");
        FluentActions.Invoking(() => types.RegisterToolchain("themes-only", toolchain, Owner("themes-only")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner themes-only isn't one HexIDE lets build projects.");
        // A package naming itself as the composed owner holds no composed grant.
        FluentActions.Invoking(() => types.RegisterToolchain("acme", toolchain, new AddinOrigin("acme", "Impostor")))
            .Should().Throw<InvalidOperationException>().WithMessage("Impostor isn't one HexIDE lets build projects.");

        toolchain.Calls.Should().Be(0, "a refused owner's code never runs");
        types.Toolchains.For(Project("stranger")).Should().BeEmpty();
    }

    [AvaloniaFact]
    public void A_type_the_grant_doesnt_name_is_refused()
    {
        var types = Types(Grant("acme", "acme2"));
        using var type = types.Register(Type("acme"), Owner("acme"));

        FluentActions.Invoking(() => types.RegisterToolchain("acme", new FakeToolchain(), Owner("acme")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner acme isn't one HexIDE lets build acme projects.");
        types.Toolchains.For(Project("acme")).Should().BeEmpty();
    }

    // A grant lists only its own owner's types, which a test below holds the table to. Should one ever name another's, the
    // registration is still refused: the type's owner is asked of the registry of types, and unknown is refused.
    [AvaloniaFact]
    public void A_type_another_owner_registered_or_none_did_is_refused_and_lists_nothing_from_that_owner()
    {
        var types = Types(Grant("acme", "acme"), Grant("other", "acme", "ghost"));
        using var acme = types.Register(Type("acme"), Owner("acme"));
        var toolchain = new FakeToolchain();

        FluentActions.Invoking(() => types.RegisterToolchain("acme", toolchain, Owner("other")))
            .Should().Throw<InvalidOperationException>()
            .WithMessage("Owner other can't build acme projects: another add-in registered that project type.");
        FluentActions.Invoking(() => types.RegisterToolchain("ghost", toolchain, Owner("other")))
            .Should().Throw<InvalidOperationException>()
            .WithMessage("Owner other can't build ghost projects: it hasn't registered that project type.");

        toolchain.Calls.Should().Be(0);
        types.Toolchains.For(Project("acme")).Should().BeEmpty("the type's Make With lists nothing from that add-in");
        types.Toolchains.For(Project("ghost")).Should().BeEmpty();
    }

    // Its name is read from its owner's pack, under a key its grant covers, so no toolchain names itself with the IDE's text.
    [AvaloniaTheory]
    [InlineData("Str.Menu.File.Make")]
    [InlineData("Str.Vb6Toolchain.ToolchainCaption")]
    [InlineData("Acme compiler")]
    [InlineData("")]
    public void A_caption_key_its_grant_doesnt_cover_is_refused(string captionKey)
    {
        var types = Types(Grant("acme", "acme"));
        using var type = types.Register(Type("acme"), Owner("acme"));

        FluentActions.Invoking(() => types.RegisterToolchain("acme", new FakeToolchain(captionKey: captionKey), Owner("acme")))
            .Should().Throw<InvalidOperationException>().WithMessage("*isn't one of its own text keys.");
        types.Toolchains.For(Project("acme")).Should().BeEmpty();
    }

    [AvaloniaFact]
    public async Task An_empty_or_repeated_id_is_refused_naming_who_holds_it_and_the_first_stands()
    {
        var types = Types(Grant("acme", "acme"));
        using var type = types.Register(Type("acme"), Owner("acme"));

        FluentActions.Invoking(() => types.RegisterToolchain("acme", new FakeToolchain(""), Owner("acme")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner acme's toolchain for acme projects gives no id.");
        FluentActions.Invoking(() => types.RegisterToolchain("acme", new FakeToolchain("  "), Owner("acme")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner acme's toolchain for acme projects gives no id.");
        var first = new FakeToolchain();
        types.RegisterToolchain("acme", first, Owner("acme"));
        var second = new FakeToolchain();
        FluentActions.Invoking(() => types.RegisterToolchain("acme", second, Owner("acme")))
            .Should().Throw<InvalidOperationException>()
            .WithMessage("Owner acme can't build acme projects as acme.compiler: Owner acme (acme) has a toolchain of that id already.");
        types.RegisterToolchain("acme", new FakeToolchain("acme.other"), Owner("acme"));

        types.Toolchains.For(Project("acme")).Select(toolchain => toolchain.Id).Should().Equal("acme.compiler", "acme.other");
        await types.Toolchains.For(Project("acme"))[0].BuildAsync(Request());
        first.Builds.Should().Be(1, "the first toolchain of that id still builds");
        second.Builds.Should().Be(0);
    }

    [AvaloniaFact]
    public void One_that_throws_saying_what_it_is_is_refused()
    {
        var types = Types(Grant("acme", "acme"));
        using var type = types.Register(Type("acme"), Owner("acme"));

        FluentActions.Invoking(() => types.RegisterToolchain("acme",
                new FakeToolchain { Throws = new InvalidOperationException("boom") }, Owner("acme")))
            .Should().Throw<InvalidOperationException>()
            .WithMessage("Owner acme's toolchain for acme projects couldn't say what it is: boom");
        types.Toolchains.For(Project("acme")).Should().BeEmpty();
    }

    // --- What the IDE holds ---

    [AvaloniaFact]
    public void A_types_toolchains_are_offered_in_the_order_they_were_registered()
    {
        var types = Types(Grant("acme", "acme"), Grant("other", "other"));
        using var acme = types.Register(Type("acme"), Owner("acme"));
        using var other = types.Register(Type("other"), Owner("other"));
        types.RegisterToolchain("acme", new FakeToolchain("c"), Owner("acme"));
        var a = types.RegisterToolchain("acme", new FakeToolchain("a"), Owner("acme"));
        types.RegisterToolchain("other", new FakeToolchain("x"), Owner("other"));
        types.RegisterToolchain("acme", new FakeToolchain("b"), Owner("acme"));

        types.Toolchains.For(Project("acme")).Select(toolchain => toolchain.Id).Should().Equal("c", "a", "b");
        a.Dispose();
        Dispatcher.UIThread.RunJobs();
        types.RegisterToolchain("acme", new FakeToolchain("d"), Owner("acme"));

        types.Toolchains.For(Project("acme")).Select(toolchain => toolchain.Id).Should().Equal("c", "b", "d");
        types.Toolchains.For(Project("other")).Select(toolchain => toolchain.Id).Should().Equal("x");
        types.Toolchains.For(Project("nobody")).Should().BeEmpty();
        types.Toolchains.For(null).Should().BeEmpty();
    }

    // The id and caption key the IDE uses are the ones it checked, whatever the toolchain says later.
    [AvaloniaFact]
    public void The_id_and_caption_key_read_at_registration_are_the_ones_kept()
    {
        var types = Types(Grant("acme", "acme"));
        using var type = types.Register(Type("acme"), Owner("acme"));
        var toolchain = new FakeToolchain();
        types.RegisterToolchain("acme", toolchain, Owner("acme"));

        toolchain.CurrentId = "hexide.runner";

        types.Toolchains.For(Project("acme")).Should().ContainSingle()
            .Which.Should().Match<IProjectToolchain>(held => held.Id == "acme.compiler" && held.CaptionKey == "Str.Acme.Compiler");
    }

    [AvaloniaFact]
    public async Task Disposing_from_another_thread_never_waits_and_the_toolchain_is_asked_nothing_more()
    {
        var types = Types(Grant("acme", "acme"));
        using var type = types.Register(Type("acme"), Owner("acme"));
        var changed = 0;
        types.Toolchains.Changed += () => changed++;
        var toolchain = new FakeToolchain();
        var registration = types.RegisterToolchain("acme", toolchain, Owner("acme"));
        Dispatcher.UIThread.RunJobs();
        changed.Should().Be(1, "registering is announced, on the UI thread");
        var held = types.Toolchains.For(Project("acme")).Single();

        // The UI thread is held in Wait here, so a dispose that waited on it would never return.
        Task.Run(registration.Dispose).Wait(TimeSpan.FromSeconds(10)).Should().BeTrue("a dispose that waited on the UI thread would hang");

        types.Toolchains.For(Project("acme")).Should().BeEmpty("a withdrawn toolchain is offered no more from the moment its handle is disposed");
        var calls = toolchain.Calls;
        held.Availability.Should().Be(ToolchainAvailability.NotInstalled);
        held.CanStartWhatItMade.Should().BeFalse();
        await FluentActions.Awaiting(() => held.BuildAsync(Request())).Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Owner acme no longer offers its acme.compiler toolchain.");
        toolchain.Calls.Should().Be(calls, "a toolchain withdrawn is asked nothing, even through a wrapper held from before");
        toolchain.Builds.Should().Be(0);
        changed.Should().Be(1, "the rest is posted, not run under the caller's lock");

        Dispatcher.UIThread.RunJobs();

        changed.Should().Be(2);
        toolchain.Disposed.Should().BeTrue("an IDisposable toolchain is disposed once let go");
        types.RegisterToolchain("acme", new FakeToolchain(), Owner("acme")).Should().NotBeNull("once let go, its id is free again");
    }

    // A toolchain is offered only for a type its owner registers, so it goes when the type does.
    [AvaloniaFact]
    public void Withdrawing_a_type_withdraws_its_toolchains_and_no_others()
    {
        var types = Types(Grant("acme", "acme"), Grant("other", "other"));
        var acme = types.Register(Type("acme"), Owner("acme"));
        using var other = types.Register(Type("other"), Owner("other"));
        types.RegisterToolchain("acme", new FakeToolchain("a"), Owner("acme"));
        types.RegisterToolchain("other", new FakeToolchain("x"), Owner("other"));

        acme.Dispose();

        types.Toolchains.For(Project("acme")).Should().BeEmpty();
        types.Toolchains.For(Project("other")).Should().ContainSingle();
    }

    // A throw is contained: a question gets the answer it would with no toolchain, and whether building runs the code says
    // it does. A build fails, and the toolchain stays registered.
    [AvaloniaFact]
    public async Task A_toolchain_that_throws_is_contained_and_stays_registered()
    {
        var types = Types(Grant("acme", "acme"));
        using var type = types.Register(Type("acme"), Owner("acme"));
        var toolchain = new FakeToolchain { Declares = BuildRunsProjectCode.RunsNone, Input = ToolchainBuildInput.PackagedCopy };
        types.RegisterToolchain("acme", toolchain, Owner("acme"));
        toolchain.Throws = new InvalidOperationException("boom");
        var held = types.Toolchains.For(Project("acme")).Single();

        held.Availability.Should().Be(ToolchainAvailability.NotInstalled);
        held.CanStartWhatItMade.Should().BeFalse();
        held.RunsProjectCode.Should().Be(BuildRunsProjectCode.Runs, "a toolchain that can't say counts as running the code");
        ProjectToolchains.RunsCode(held).Should().BeTrue();
        held.BuildInput.Should().Be(ToolchainBuildInput.ProjectInPlace, "a toolchain that can't say builds in place");
        ProjectToolchains.BuildsPackagedCopy(held).Should().BeFalse();
        FluentActions.Invoking(() => held.TargetArchitecture(Project("acme")))
            .Should().Throw<InvalidOperationException>().WithMessage("boom");
        await FluentActions.Awaiting(() => held.BuildAsync(Request())).Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
        types.Toolchains.StartingToolchainFor(Project("acme")).Should().BeNull();

        types.Toolchains.For(Project("acme")).Should().ContainSingle("a throw is contained, and the toolchain stays");
        toolchain.Throws = null;
        held.Availability.Should().Be(ToolchainAvailability.Installed);
        held.RunsProjectCode.Should().Be(BuildRunsProjectCode.RunsNone);
        held.BuildInput.Should().Be(ToolchainBuildInput.PackagedCopy);
        held.TargetArchitecture(Project("acme")).Should().Be(Architecture.Arm64);
    }

    // --- Whether building runs the project's code fails closed ---

    [Fact]
    public void A_toolchain_that_says_nothing_about_running_the_code_counts_as_running_it()
    {
        ProjectToolchains.RunsCode(new SilentToolchain()).Should().BeTrue();
        ((IProjectToolchain)new SilentToolchain()).CanStartWhatItMade.Should().BeFalse();
    }

    [Theory]
    [InlineData(BuildRunsProjectCode.Runs, true)]
    [InlineData(BuildRunsProjectCode.RunsNone, false)]
    [InlineData((BuildRunsProjectCode)42, true)]
    [InlineData((BuildRunsProjectCode)(-1), true)]
    public void Only_exactly_runs_none_counts_as_running_none_of_the_code(BuildRunsProjectCode declared, bool runs) =>
        ProjectToolchains.RunsCode(new FakeToolchain { Declares = declared }).Should().Be(runs);

    // The IDE asks through the wrapper, which must pass a declaration on, or every toolchain would count as running the code.
    [AvaloniaTheory]
    [InlineData(BuildRunsProjectCode.Runs, true)]
    [InlineData(BuildRunsProjectCode.RunsNone, false)]
    [InlineData((BuildRunsProjectCode)42, true)]
    public void What_the_IDE_holds_passes_the_declaration_on(BuildRunsProjectCode declared, bool runs)
    {
        var types = Types(Grant("acme", "acme"));
        using var type = types.Register(Type("acme"), Owner("acme"));
        types.RegisterToolchain("acme", new FakeToolchain { Declares = declared }, Owner("acme"));

        var held = types.Toolchains.For(Project("acme")).Single();

        ProjectToolchains.RunsCode(held).Should().Be(runs);
        held.CanStartWhatItMade.Should().BeTrue("the wrapper passes this on too");
    }

    // --- What a toolchain builds from fails towards the project in place ---

    [Fact]
    public void A_toolchain_that_says_nothing_about_what_it_builds_from_builds_in_place()
    {
        ((IProjectToolchain)new SilentToolchain()).BuildInput.Should().Be(ToolchainBuildInput.ProjectInPlace);
        ProjectToolchains.BuildsPackagedCopy(new SilentToolchain()).Should().BeFalse();
    }

    [Theory]
    [InlineData(ToolchainBuildInput.PackagedCopy, true)]
    [InlineData(ToolchainBuildInput.ProjectInPlace, false)]
    [InlineData((ToolchainBuildInput)42, false)]
    [InlineData((ToolchainBuildInput)(-1), false)]
    public void Only_exactly_a_packaged_copy_counts_as_one(ToolchainBuildInput declared, bool packaged) =>
        ProjectToolchains.BuildsPackagedCopy(new FakeToolchain { Input = declared }).Should().Be(packaged);

    // The IDE asks through the wrapper, which must pass a declaration on, or every toolchain would build in place.
    [AvaloniaTheory]
    [InlineData(ToolchainBuildInput.PackagedCopy, true)]
    [InlineData(ToolchainBuildInput.ProjectInPlace, false)]
    [InlineData((ToolchainBuildInput)42, false)]
    public void What_the_IDE_holds_passes_what_it_builds_from_on(ToolchainBuildInput declared, bool packaged)
    {
        var types = Types(Grant("acme", "acme"));
        using var type = types.Register(Type("acme"), Owner("acme"));
        types.RegisterToolchain("acme", new FakeToolchain { Input = declared }, Owner("acme"));

        var held = types.Toolchains.For(Project("acme")).Single();

        ProjectToolchains.BuildsPackagedCopy(held).Should().Be(packaged);
    }

    // Each make hands its request only to a toolchain that builds from what it gives: Make and Run with VB6 build in place,
    // and File > Make packages a copy.
    [AvaloniaFact]
    public void Each_make_finds_only_a_toolchain_that_builds_from_what_it_gives()
    {
        var types = Types(Grant("acme", "acme"));
        using var type = types.Register(Type("acme"), Owner("acme"));
        types.RegisterToolchain("acme", new FakeToolchain("acme.packaged") { Input = ToolchainBuildInput.PackagedCopy }, Owner("acme"));
        types.RegisterToolchain("acme", new FakeToolchain("acme.inplace"), Owner("acme"));

        types.Toolchains.StartingToolchainFor(Project("acme"))!.Id.Should().Be("acme.inplace",
            "the first can start what it made and is installed, but builds from a packaged copy");
        types.Toolchains.PackagingToolchainFor(Project("acme"))!.Id.Should().Be("acme.packaged");
    }

    [AvaloniaFact]
    public void With_only_a_toolchain_that_builds_from_a_packaged_copy_Make_and_Run_with_VB6_find_none()
    {
        var types = Types(Grant("acme", "acme"));
        using var type = types.Register(Type("acme"), Owner("acme"));
        types.RegisterToolchain("acme", new FakeToolchain { Input = ToolchainBuildInput.PackagedCopy }, Owner("acme"));

        types.Toolchains.StartingToolchainFor(Project("acme")).Should().BeNull();
        types.Toolchains.PackagingToolchainFor(Project("acme"))!.Id.Should().Be("acme.compiler");
    }

    // --- Through the hosts ---

    [AvaloniaFact]
    public void An_add_ins_host_registers_under_its_own_identity_and_the_IDEs_under_its_callers()
    {
        var types = Types(Grant("acme", "acme"));
        var host = Ide(types);
        var owned = new AddinOwnedHost(host, null!, Owner("acme"));
        using var type = owned.RegisterProjectType(Type("acme"));

        using var registered = owned.RegisterToolchain("acme", new FakeToolchain());
        // The IDE's own host names its caller as the owner, which here is this test assembly.
        FluentActions.Invoking(() => host.RegisterToolchain("acme", new FakeToolchain("acme.other")))
            .Should().Throw<InvalidOperationException>().WithMessage("* isn't one HexIDE lets build projects.");

        types.Toolchains.For(Project("acme")).Select(toolchain => toolchain.Id).Should().Equal("acme.compiler");
    }

    // --no-vb6 leaves VB6's type out, so the provider's toolchains for it are left out too, quietly: a refusal would throw out
    // of the provider's Initialize and leave the run engine and everything after it unregistered.
    [AvaloniaFact]
    public void With_no_VB6_the_providers_toolchains_are_left_out_and_its_other_registrations_go_on()
    {
        var previous = HexIDE.Static.WithoutVb6;
        HexIDE.Static.WithoutVb6 = true;
        try
        {
            var types = new ContributedProjects();
            var owned = new AddinOwnedHost(Ide(types), null!, HexIDE.Tests.Projects.TestMakers.BasicProvider);
            var inner = Substitute.For<IHexIdeHost>();
            using var provider = new HexIDE.Runtime.BasicProvider();

            FluentActions.Invoking(() => provider.Initialize(new ProjectMakerRegistrationTests.TypeHost(inner, owned))).Should().NotThrow();

            types.Toolchains.For(Project()).Should().BeEmpty();
            types.Types.Should().BeEmpty();
            inner.ReceivedWithAnyArgs(1).RegisterRunEngine(default!);
        }
        finally
        {
            HexIDE.Static.WithoutVb6 = previous;
        }
    }

    // --- The Basic provider ---

    // The provider's other registrations go to a substitute, as in ProjectMakerRegistrationTests; its type and toolchains
    // go through the owned host, under HexIDE's real grants.
    [AvaloniaFact]
    public void The_Basic_provider_offers_its_runner_first_then_VB6s_compiler_each_captioned_from_its_own_pack()
    {
        var types = new ContributedProjects();
        var owned = new AddinOwnedHost(Ide(types), null!, HexIDE.Tests.Projects.TestMakers.BasicProvider);
        var provider = new HexIDE.Runtime.BasicProvider();

        provider.Initialize(new ProjectMakerRegistrationTests.TypeHost(Substitute.For<IHexIdeHost>(), owned));

        var offered = types.Toolchains.For(Project());
        offered.Select(toolchain => toolchain.Id).Should().Equal(RunnerToolchain.ToolchainId, Vb6Toolchain.ToolchainId);
        offered.Select(toolchain => toolchain.CaptionKey).Should()
            .Equal("Str.MakeProject.RunnerToolchainCaption", "Str.Vb6Toolchain.ToolchainCaption");
        var pack = System.Text.Json.JsonDocument.Parse(File.ReadAllText(
            Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime", "Localization", "Packs", "en.json"))).RootElement.GetProperty("strings");
        pack.GetProperty("Str.MakeProject.RunnerToolchainCaption").GetString().Should().Be("HexIDE runner");
        pack.GetProperty("Str.Vb6Toolchain.ToolchainCaption").GetString().Should().Be("VB6 compiler");

        var (runner, compiler) = (offered[0], offered[1]);
        ProjectToolchains.RunsCode(runner).Should().BeFalse("HexIDE's runner copies a runner and archives the sources");
        runner.CanStartWhatItMade.Should().BeFalse();
        ProjectToolchains.BuildsPackagedCopy(runner).Should().BeTrue("HexIDE's runner makes only from the sources the IDE packaged");
        runner.TargetArchitecture(Project()).Should().Be(System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture);
        compiler.TargetArchitecture(Project()).Should().Be(Architecture.X86, "VB6 builds 32-bit programs");
        ProjectToolchains.RunsCode(compiler).Should().BeTrue("VB6 may run a UserControl's code while it makes, unmeasured");
        compiler.CanStartWhatItMade.Should().BeTrue();
        ProjectToolchains.BuildsPackagedCopy(compiler).Should().BeFalse("VB6 writes AutoIncrementVer back and registers ActiveX where it builds");

        provider.Dispose();
        Dispatcher.UIThread.RunJobs();

        types.Toolchains.For(Project()).Should().BeEmpty("disabling the provider withdraws its toolchains");
    }

    // Where the machine names VB6's compiler, it's offered on any host, as before #6812.
    [Fact]
    public void VB6s_compiler_is_installed_wherever_the_machine_names_it()
    {
        var previous = Environment.GetEnvironmentVariable("VB6_EXE");
        Environment.SetEnvironmentVariable("VB6_EXE", Environment.ProcessPath);
        Vb6Toolchain found;
        try { found = new Vb6Toolchain(); }
        finally { Environment.SetEnvironmentVariable("VB6_EXE", previous); }

        found.Availability.Should().Be(ToolchainAvailability.Installed);
    }

    // --- The grants ---

    [Fact]
    public void Every_grant_builds_only_types_its_own_owner_registers()
    {
        foreach (var grant in RegistrationGrants.All)
            grant.BuildsProjectTypes.Should().BeSubsetOf(grant.ProjectTypes.Select(type => type.Id),
                $"{grant.OwnerId}'s grant may let it build only the project types its own owner registers");

        RegistrationGrants.All.Single(grant => grant.OwnerId == RegistrationGrants.BasicProvider && grant.Composed)
            .BuildsProjectTypes.Should().Equal(new[] { Vb6ProjectType.Id }, "the provider builds VB6's projects, which it registers");
    }

    private static ToolchainBuildRequest Request() => new(Project("acme"), "P.acme", "P.exe", null, _ => { });
}
