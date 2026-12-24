using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using HexIDE.Addins;
using HexIDE.Automation;
using HexIDE.Debugging;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;
using HexIDE.Tests.Localization;
using HexIDE.Utils;

namespace HexIDE.Tests.Projects;

public sealed class MakeWithMenuTests : IDisposable
{
    private const string Type = "acme";
    private static readonly AddinOrigin Owner = new(Type, "Acme") { IsComposed = true };
    private static readonly RegistrationGrant Grant = new(Type, Composed: true)
    {
        BuildsProjectTypes = [Type], MakesProjectTypes = [Type], LanguagePackKeys = ["Str.Acme.*"],
    };
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-make-with-").FullName;
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ProjectDefinition project = new(VBProjectType.EXE, "Ledger") { ContributedBy = Type, Format = new StandInFormat() };
    private readonly ContributedProjects types = new()
    {
        Toolchains = new ProjectToolchains { Grants = [Grant] },
        Makers = new ProjectMakers { Grants = [Grant] },
    };
    private readonly MakeChoiceStore choices;
    private readonly Vb6ToolchainService inPlace;
    private readonly ProjectToolchainMakes makes;
    private readonly MakeWithMenuViewModel menu;
    private string Profile => Path.Join(directory, "profile");
    private string PackagedOutput => Path.Join(directory, "packaged.exe");
    private string InPlaceOutput => Path.Join(directory, "in-place.exe");

    public MakeWithMenuTests()
    {
        project.AbsolutePath = Path.Join(directory, "Ledger.project");
        var records = new ProjectRunRecords(Profile);
        choices = new MakeChoiceStore(records);
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        strings.GetString("Str.Acme.Package").Returns("Packager");
        strings.GetString("Str.Acme.Compile").Returns("Compiler");
        strings.GetString("Str.Acme.Other").Returns("Compiler (first)");
        strings.GetString("Str.Acme.Slash").Returns("/usr/bin/cc");
        strings.GetString("Str.Acme.NoLeadingSlash").Returns("usr/bin/cc (second)");
        strings.GetString("Str.Acme.TrailingSlash").Returns("Compiler/");
        strings.GetString("Str.Acme.Underscore").Returns("Compiler_");
        strings.GetString("Str.Menu.File.MakeWith.Bitness").Returns("{0} ({1})");
        strings.GetString("Str.Menu.ToolchainSuffix").Returns("{0} ({1})");
        strings.GetString("Str.Menu.File.MakeWith.Bits32").Returns("32-bit");
        strings.GetString("Str.Menu.File.MakeWith.Bits64").Returns("64-bit");
        strings.GetString("Str.Menu.File.MakeWith.Unavailable").Returns("{0} (not available)");
        strings.GetString("Str.Menu.File.MakeWith.NotInstalled").Returns("Cannot make {0} with {1} because it is not installed. Choose a toolchain under File > Make With.");
        strings.GetString("Str.Menu.File.MakeWith.UnsupportedPlatform").Returns("Cannot make {0} with {1} because it does not support this platform. Choose a toolchain under File > Make With.");
        strings.GetString("Str.Menu.File.MakeWith.NoLongerOffered").Returns("Cannot make {0} with {1} because it is no longer offered for this project. Choose a toolchain under File > Make With.");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(PackagedOutput);
        var focus = Substitute.For<IFocusedProjectUtil>();
        focus.FocusedOrStartupProject.Returns(project);
        var maker = Substitute.For<IProjectMaker>();
        maker.ProgramPath(project).Returns(InPlaceOutput);
        maker.WrittenBeside(Arg.Any<string>()).Returns([]);
        types.Makers.Register(maker, Type, Owner);
        var projects = Substitute.For<IProjectManager>();
        var events = Substitute.For<IEventBus>();
        var trust = new CodeTrust(windows, strings, _ => false);
        var packaged = new ProjectService(null!, windows, events, projects, Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(), Substitute.For<IUserSidecarService>(), new FileBaselineStore(),
            strings, Substitute.For<IHeaderRefresher>(), Substitute.For<IComponentRegistry>(), contributed: types, trust: trust);
        inPlace = new Vb6ToolchainService(Substitute.For<ILspClient>(), events, windows, strings, trust, records,
            types, new NetworkOutputConsent(), new BuildGuard(), projects, TestMakers.OwnFiles);
        makes = new ProjectToolchainMakes(types, choices, packaged, inPlace, windows, strings);
        menu = new MakeWithMenuViewModel(makes, choices, focus, strings);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private sealed class Toolchain(string id, string captionKey, ToolchainBuildInput input, Architecture? architecture,
        ToolchainAvailability availability) : IProjectToolchain
    {
        public string Id => id;
        public string CaptionKey => captionKey;
        public ToolchainAvailability Availability
        {
            get
            {
                AvailabilityReads++;
                return availability;
            }
        }

        public Architecture TargetArchitecture(ProjectDefinition project) => architecture ?? throw new InvalidOperationException();
        public ToolchainBuildInput BuildInput => input;
        public BuildRunsProjectCode RunsProjectCode => BuildRunsProjectCode.RunsNone;
        public bool CanStartWhatItMade => input == ToolchainBuildInput.PackagedCopy;
        public int AvailabilityReads { get; private set; }
        public List<ToolchainBuildRequest> Builds { get; } = [];

        public Task<ToolchainResult?> BuildAsync(ToolchainBuildRequest request)
        {
            Builds.Add(request);
            File.WriteAllText(request.Program, Id);
            return Task.FromResult<ToolchainResult?>(new ToolchainResult(true, "", [], [request.Program]));
        }
    }

    private Toolchain Register(string id, ToolchainBuildInput input, Architecture? architecture,
        ToolchainAvailability availability = ToolchainAvailability.Installed, string? captionKey = null)
    {
        var toolchain = new Toolchain(id, captionKey ?? (input == ToolchainBuildInput.PackagedCopy ? "Str.Acme.Package" : "Str.Acme.Compile"),
            input, architecture, availability);
        types.Toolchains.Register(toolchain, Type, Owner, Owner.Id);
        return toolchain;
    }

    private Toolchain Packager(string id = "package") => Register(id, ToolchainBuildInput.PackagedCopy, Architecture.X64);
    private Toolchain Compiler(ToolchainAvailability availability = ToolchainAvailability.Installed) =>
        Register("compile", ToolchainBuildInput.ProjectInPlace, Architecture.X86, availability);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Make_Uses_keeps_the_choice_in_the_profile_beside_the_run_choice(bool firstSave)
    {
        var projectFile = project.AbsolutePath!;
        var sidecar = Path.ChangeExtension(projectFile, ".user.hexproj");
        var projectBytes = "project bytes"u8.ToArray();
        var sidecarBytes = """{"makeWith":"sender-chose-this"}"""u8.ToArray();
        File.WriteAllBytes(projectFile, projectBytes);
        File.WriteAllBytes(sidecar, sidecarBytes);
        new ProjectRunRecords(Profile).SetRunWith(projectFile, "run choice");
        Packager();
        var compiler = Compiler();
        if (firstSave)
            project.AbsolutePath = null;
        menu.Refresh();

        menu.Choices[1].Command.Execute(null);
        if (firstSave)
        {
            project.AbsolutePath = projectFile;
            choices.Keep(project);
        }

        var reloaded = new ProjectRunRecords(Profile);
        new MakeChoiceStore(reloaded).Get(new ProjectDefinition(VBProjectType.EXE, project.Name) { AbsolutePath = projectFile })
            .Should().Be((Owner.Id, compiler.Id));
        reloaded.RunWith(projectFile).Should().Be("run choice");
        File.ReadAllBytes(projectFile).Should().Equal(projectBytes);
        File.ReadAllBytes(sidecar).Should().Equal(sidecarBytes);
    }

    [AvaloniaFact]
    public async Task Make_packages_with_the_kept_toolchain_even_when_another_packager_is_first()
    {
        var first = Packager();
        var kept = Packager("second-package");
        choices.Set(project, Owner.Id, kept.Id);

        await makes.MakeAsync(project);

        kept.Builds.Should().ContainSingle().Which.Sources.Should().NotBeNull();
        first.Builds.Should().BeEmpty();
        File.ReadAllText(PackagedOutput).Should().Be(kept.Id);
        File.Exists(InPlaceOutput).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Make_refuses_a_replacement_owners_toolchain_with_the_same_id()
    {
        var former = Compiler();
        menu.Refresh();
        menu.Choices.Single().Command.Execute(null);

        var replacementOwner = new AddinOrigin("replacement", "Replacement") { IsComposed = true };
        var replacementType = new ContributedProjects
        {
            Toolchains = new ProjectToolchains { Grants = [Grant with { OwnerId = replacementOwner.Id }] },
        };
        var replacement = new Toolchain(former.Id, "Str.Acme.Compile", ToolchainBuildInput.ProjectInPlace,
            Architecture.X86, ToolchainAvailability.Installed);
        using var registration = replacementType.Toolchains.Register(replacement, Type, replacementOwner, replacementOwner.Id);
        var inPlace = Substitute.For<IVb6ToolchainService>();
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString("Str.Acme.Compile").Returns("Compiler");
        strings.GetString("Str.Menu.File.MakeWith.Unavailable").Returns("{0} (not available)");
        strings.GetString("Str.Menu.File.MakeWith.NoLongerOffered").Returns("Cannot make {0} with {1} because it is no longer offered for this project.");
        var reopened = new MakeChoiceStore(new ProjectRunRecords(Profile));
        var next = new ProjectToolchainMakes(replacementType, reopened, Substitute.For<IProjectService>(), inPlace, windows, strings);
        var focus = Substitute.For<IFocusedProjectUtil>();
        focus.FocusedOrStartupProject.Returns(project);
        var nextMenu = new MakeWithMenuViewModel(next, reopened, focus, strings);

        await next.MakeAsync(project);
        nextMenu.Refresh();

        await inPlace.DidNotReceiveWithAnyArgs().MakeInPlaceAsync(default!, default!);
        await windows.Received(1).MessageBox("Cannot make Ledger with compile because it is no longer offered for this project.",
            icon: MessageBoxIcon.Warning);
        nextMenu.Choices.Select(item => (item.Header, item.IsChecked, item.Command.CanExecute(null))).Should().Equal(
            ("Compiler", false, true), ("compile (not available)", true, false));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Make_with_an_in_place_toolchain_uses_the_project_file_and_opens_no_picker(bool kept)
    {
        var compiler = kept ? null : Compiler();
        var packager = Packager();
        if (kept)
        {
            compiler = Compiler();
            choices.Set(project, Owner.Id, compiler.Id);
        }
        File.WriteAllText(project.AbsolutePath!, "project");

        await makes.MakeAsync(project);

        var request = compiler!.Builds.Should().ContainSingle().Which;
        request.ProjectFile.Should().Be(project.AbsolutePath);
        request.Sources.Should().BeNull();
        packager.Builds.Should().BeEmpty();
        await windows.DidNotReceiveWithAnyArgs().SaveFilePickerAsync(default!);
        File.ReadAllText(InPlaceOutput).Should().Be(compiler.Id);
    }

    [AvaloniaFact]
    public async Task Make_With_uses_the_second_toolchain_once_then_Make_uses_the_first()
    {
        var first = Packager();
        var compiler = Compiler();
        menu.Refresh();
        var once = (DelegateCommand)menu.Makes[1].Command;

        once.Execute(null);
        await once.ExecutionTask!;

        compiler.Builds.Should().ContainSingle();
        first.Builds.Should().BeEmpty();
        choices.Get(project).Should().BeNull();
        await makes.MakeAsync(project);
        first.Builds.Should().ContainSingle();
        compiler.Builds.Should().ContainSingle();
    }

    [AvaloniaTheory]
    [InlineData(false, "no toolchain could be used to build this project")]
    [InlineData(true, "the project has not been saved")]
    public async Task The_in_place_make_reports_why_it_cannot_build_the_project(bool unsaved, string reason)
    {
        var before = MakeOutcomes.Started;
        if (unsaved)
        {
            var compiler = Compiler();
            project.AbsolutePath = null;

            (await inPlace.MakeInPlaceAsync(project, compiler)).Should().BeFalse();

            compiler.Builds.Should().BeEmpty();
        }
        else
            (await inPlace.MakeWithVb6Async(project)).Should().BeFalse();

        MakeOutcomes.Started.Should().Be(before + 1);
        var outcome = await MakeOutcomes.Latest!.Ended.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        outcome.WhyNot.Should().Be(reason);
        outcome.BoxOpen.Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData(ToolchainAvailability.NotInstalled, "Compiler", "is not installed")]
    [InlineData(ToolchainAvailability.UnsupportedPlatform, "Compiler", "does not support this platform")]
    [InlineData(null, "gone", "is no longer offered for this project")]
    public async Task Make_refuses_an_unavailable_choice_without_asking_another_toolchain(
        ToolchainAvailability? availability, string caption, string reason)
    {
        var first = Packager();
        var kept = availability is { } state ? Compiler(state) : null;
        choices.Set(project, Owner.Id, kept?.Id ?? "gone");
        var message = $"Cannot make Ledger with {caption} because it {reason}. Choose a toolchain under File > Make With.";

        await makes.MakeAsync(project);

        await windows.Received(1).MessageBox(message, icon: MessageBoxIcon.Warning);
        var outcome = await MakeOutcomes.Latest!.Ended;
        outcome.WhyNot.Should().Be(message.TrimEnd('.'));
        outcome.BoxOpen.Should().BeTrue();
        first.AvailabilityReads.Should().Be(0);
        first.Builds.Should().BeEmpty();
        kept?.Builds.Should().BeEmpty();
        await windows.DidNotReceiveWithAnyArgs().SaveFilePickerAsync(default!);
    }

    // With nothing kept, a packaged-copy toolchain goes to File > Make's own make, which says exactly what's missing: HexIDE's
    // runner names the folder it looked in, as the README's "Making a program" promises. A generic refusal would hide that.
    [AvaloniaFact]
    public async Task With_nothing_kept_a_packager_that_isnt_installed_goes_to_File_Makes_own_make()
    {
        var packager = Register("package", ToolchainBuildInput.PackagedCopy, Architecture.X64, ToolchainAvailability.NotInstalled);

        await makes.MakeAsync(project);

        await windows.DidNotReceive().MessageBox(Arg.Is<string>(text => text.Contains("is not installed")),
            icon: MessageBoxIcon.Warning);
        packager.Builds.Should().ContainSingle("File > Make's own make, not a refusal, decides what happens");
    }

    // An in-place make assumes its tools are there, so Make With refuses one that isn't installed before anything runs.
    [AvaloniaFact]
    public async Task Make_With_refuses_an_in_place_toolchain_that_isnt_installed()
    {
        var compiler = Compiler(ToolchainAvailability.NotInstalled);
        var message = "Cannot make Ledger with Compiler because it is not installed. Choose a toolchain under File > Make With.";

        await makes.MakeOnceAsync(project, makes.Offered(project).Single());

        await windows.Received(1).MessageBox(message, icon: MessageBoxIcon.Warning);
        compiler.Builds.Should().BeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(Architecture.X86, Architecture.Arm, "Packager", "Compiler (compile)", "Compiler (unknown-architecture)")]
    [InlineData(Architecture.X64, Architecture.Arm64, "Packager", "Compiler (compile)", "Compiler (unknown-architecture)")]
    [InlineData(Architecture.X64, Architecture.Armv6, "Packager (64-bit)", "Compiler (32-bit)", "Compiler")]
    [InlineData(Architecture.X86, Architecture.X64, "Packager (32-bit)", "Compiler (64-bit)", "Compiler")]
    public void Menus_use_the_provider_captions_and_only_show_bitness_when_it_differs(
        Architecture package, Architecture compile, string packageHeader, string compileHeader, string unknownHeader)
    {
        Register("package", ToolchainBuildInput.PackagedCopy, package);
        var compiler = Register("compile", ToolchainBuildInput.ProjectInPlace, compile);
        Register("unknown-architecture", ToolchainBuildInput.ProjectInPlace, null);

        menu.Refresh();

        menu.Makes.Select(item => item.Header).Should().Equal(packageHeader, compileHeader, unknownHeader);
        menu.Choices.Select(item => (item.Header, item.IsChecked)).Should().Equal(
            (packageHeader, true), (compileHeader, false), (unknownHeader, false));
        choices.Set(project, Owner.Id, compiler.Id);
        menu.Refresh();
        menu.Choices.Select(item => item.IsChecked).Should().Equal(false, true, false);
    }

    [AvaloniaFact]
    public void Make_With_and_Make_Uses_distinguish_toolchains_still_sharing_a_caption_after_bitness()
    {
        Register("first", ToolchainBuildInput.ProjectInPlace, Architecture.X86);
        Register("second", ToolchainBuildInput.ProjectInPlace, Architecture.X86);
        Register("third", ToolchainBuildInput.ProjectInPlace, Architecture.X64);

        menu.Refresh();

        var expected = new[] { "Compiler (32-bit) (first)", "Compiler (32-bit) (second)", "Compiler (64-bit)" };
        menu.Makes.Select(item => item.Header).Should().Equal(expected);
        menu.Choices.Select(item => item.Header).Should().Equal(expected);
    }

    [AvaloniaFact]
    public void Make_With_and_Make_Uses_keep_distinct_captions_while_disambiguating_a_collision()
    {
        Register("first", ToolchainBuildInput.ProjectInPlace, Architecture.X64);
        Register("second", ToolchainBuildInput.ProjectInPlace, Architecture.X64);
        Register("package", ToolchainBuildInput.PackagedCopy, Architecture.X64);

        menu.Refresh();

        var expected = new[] { "Compiler (first)", "Compiler (second)", "Packager" };
        menu.Makes.Select(item => item.Header).Should().Equal(expected);
        menu.Choices.Select(item => item.Header).Should().Equal(expected);
    }

    [AvaloniaFact]
    public void Colliding_captions_from_different_owners_use_their_Add_In_Manager_names()
    {
        const string otherType = "contoso";
        var other = new AddinOrigin(otherType, "Contoso Tools") { IsComposed = true };
        var registry = new ProjectToolchains
        {
            Grants =
            [
                Grant,
                new RegistrationGrant(otherType, Composed: true)
                {
                    BuildsProjectTypes = [otherType], LanguagePackKeys = ["Str.Contoso.*"],
                },
            ],
        };
        var first = new Toolchain("compile", "Str.Acme.Compile", ToolchainBuildInput.ProjectInPlace,
            Architecture.X64, ToolchainAvailability.Installed);
        var second = new Toolchain("compile", "Str.Contoso.Compile", ToolchainBuildInput.ProjectInPlace,
            Architecture.X64, ToolchainAvailability.Installed);
        // Register each with its own type, then exercise a mixed-owner list without changing the registration grants.
        using var firstRegistration = registry.Register(first, Type, Owner, Owner.Id);
        using var secondRegistration = registry.Register(second, otherType, other, other.Id);
        var otherProject = new ProjectDefinition(VBProjectType.EXE, "Inventory") { ContributedBy = otherType };
        var entries = registry.For(project).Concat(registry.For(otherProject)).Select(toolchain => (toolchain, "Compiler"));

        var headers = ToolchainMenuHeaders.Disambiguate(entries, InTreeLanguagePacks.Service(), "Str.Menu.File.MakeWith.Unavailable");

        headers.Select(entry => entry.Header).Should().Equal("Compiler (Acme)", "Compiler (Contoso Tools)");
    }

    [AvaloniaFact]
    public void Make_headers_do_not_collide_with_an_existing_caption_or_an_id_differing_only_in_case()
    {
        Register("first", ToolchainBuildInput.ProjectInPlace, Architecture.X64);
        Register("First", ToolchainBuildInput.ProjectInPlace, Architecture.X64);
        Register("third", ToolchainBuildInput.ProjectInPlace, Architecture.X64, captionKey: "Str.Acme.Other");

        menu.Refresh();

        var headers = menu.Makes.Select(item => item.Header).ToArray();
        headers.Distinct(StringComparer.OrdinalIgnoreCase).Should().HaveCount(3);
        headers[2].Should().Be("Compiler (first)");
        menu.Choices.Select(item => item.Header).Should().Equal(headers);
    }

    [AvaloniaFact]
    public void Make_Uses_shows_a_gone_choice_checked_and_disabled()
    {
        Packager();
        choices.Set(project, Owner.Id, "gone");

        menu.Refresh();

        menu.HasChoices.Should().BeTrue();
        menu.Makes.Select(item => item.Header).Should().Equal("Packager");
        menu.Choices.Select(item => (item.Header, item.IsChecked, item.Command.CanExecute(null))).Should().Equal(
            ("Packager", false, true), ("gone (not available)", true, false));
    }

    [AvaloniaFact]
    public void A_suffix_does_not_read_as_a_withdrawn_choice()
    {
        Register("not available", ToolchainBuildInput.ProjectInPlace, Architecture.X86);
        Register("second", ToolchainBuildInput.ProjectInPlace, Architecture.X86);
        choices.Set(project, Owner.Id, "Compiler");

        menu.Refresh();

        menu.Choices.Select(item => item.Header).Should().OnlyHaveUniqueItems();
        menu.Choices.Select(item => (item.Header, item.IsChecked, item.Command.CanExecute(null))).Should().Equal(
            ("Compiler (not available) 2", false, true), ("Compiler (second)", false, true), ("Compiler (not available)", true, false));
    }

    [AvaloniaFact]
    public async Task Make_With_paths_keep_the_leading_slash_in_the_toolchains_caption()
    {
        var first = Register("first", ToolchainBuildInput.ProjectInPlace, Architecture.X86, captionKey: "Str.Acme.Slash");
        var second = Register("second", ToolchainBuildInput.ProjectInPlace, Architecture.X86, captionKey: "Str.Acme.Slash");
        var third = Register("third", ToolchainBuildInput.ProjectInPlace, Architecture.X86, captionKey: "Str.Acme.NoLeadingSlash");
        File.WriteAllText(project.AbsolutePath!, "project");
        menu.Refresh();
        var bar = new[] { new MenuItem { Header = "_File", Items = { new MenuItem { Header = "Make _With", ItemsSource = menu.Makes } } } };

        var resolved = MenuPath.Resolve(bar, "File/Make With//usr/bin/cc (second)");

        resolved.Error.Should().BeNull();
        var command = (DelegateCommand)resolved.Command!;
        command.Execute(resolved.CommandParameter);
        await command.ExecutionTask!;
        second.Builds.Should().ContainSingle();
        first.Builds.Should().BeEmpty();
        third.Builds.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void A_segment_match_takes_precedence_over_a_toolchain_header_with_a_slash()
    {
        Register("plain", ToolchainBuildInput.ProjectInPlace, Architecture.X86);
        Register("slash", ToolchainBuildInput.ProjectInPlace, Architecture.X86, captionKey: "Str.Acme.TrailingSlash");
        menu.Refresh();
        var bar = new[] { new MenuItem { Header = "_File", Items = { new MenuItem { Header = "Make _With", ItemsSource = menu.Makes } } } };

        var resolved = MenuPath.Resolve(bar, "File/Make With/Compiler/");

        resolved.Error.Should().BeNull();
        resolved.Command.Should().BeSameAs(menu.Makes[0].Command);
    }

    [AvaloniaFact]
    public void A_suffix_keeps_a_literal_trailing_underscore_in_the_caption()
    {
        Register("first", ToolchainBuildInput.ProjectInPlace, Architecture.X86, captionKey: "Str.Acme.Underscore");
        Register("second", ToolchainBuildInput.ProjectInPlace, Architecture.X86, captionKey: "Str.Acme.Underscore");

        menu.Refresh();

        menu.Makes.Select(item => MenuPath.StripAccessKey(item.Header)).Should().Equal("Compiler_ (first)", "Compiler_ (second)");
    }
}
