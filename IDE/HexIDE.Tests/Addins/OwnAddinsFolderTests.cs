using HexIDE.Addins;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Addins;

/// <summary>
/// Add-ins a person installs lie in a folder of theirs, which an update of HexIDE leaves alone (#8605). HexIDE's own folder is read
/// first, and both get the same checks. The verifier answers as the test says, so nothing here loads any code: a package that would
/// be loaded waits for the question instead.
/// </summary>
public sealed class OwnAddinsFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("hexide-8605-").FullName;
    private readonly IPackageVerifier _verifier = Substitute.For<IPackageVerifier>();
    private readonly Dictionary<string, PackageVerificationResult> _verdicts = [];
    private readonly LocalizationService _localization = new();
    private readonly IWindowManager _windows = Substitute.For<IWindowManager>();
    private bool _answer = true;

    public static bool OnWindowsWithLinks => OperatingSystem.IsWindows() && SymbolicLinks.RunTests;
    public static bool RunLinks => SymbolicLinks.RunTests;
    public static bool OnWindows => OperatingSystem.IsWindows();
    public static bool OnUnix => !OperatingSystem.IsWindows() && !Environment.IsPrivilegedProcess;

    public OwnAddinsFolderTests()
    {
        _verifier.Verify(Arg.Any<string>()).Returns(call => _verdicts[call.Arg<string>()]);
        _windows.ShowDialog(Arg.Any<IDialog>()).Returns(_ => Task.FromResult(_answer));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Program => Path.Join(_root, "program", "addins");
    private string Own => Path.Join(_root, "profile", "addins");

    private string Package(string folder, string name, string id, bool verified = true, bool firstParty = false, string version = "1.0",
        string? publisher = "publisher")
    {
        var package = Directory.CreateDirectory(Path.Join(folder, name)).FullName;
        _verdicts[package] = new PackageVerificationResult(verified ? PackageVerdict.Verified : PackageVerdict.Untrusted,
            new AddinManifest { Id = id, Title = id, Version = version, Entry = "Entry.dll", Files = [new() { Path = "Entry.dll", Sha256 = "0" }] },
            null, verified ? publisher : null, verified ? null : "unsigned") { ManifestHash = "hash of " + package, IsFirstParty = firstParty };
        return package;
    }

    private string State => Path.Join(_root, "state.json");

    // As a HexIDE before this wrote it.
    private AddinRegistry Started(string? own = null, params string[] off)
    {
        File.WriteAllText(State, System.Text.Json.JsonSerializer.Serialize(new { disabled = off }));
        return StartedAgain(own);
    }

    private AddinRegistry StartedAgain(string? own = null)
    {
        var registry = new AddinRegistry(_verifier, Substitute.For<ISettingsService>(), Substitute.For<IDeveloperModeService>(),
            _windows, _localization, new ConsentStore(Path.Join(_root, "consent.json")),
            new RevocationStore(null, Path.Join(_root, "revocations")), State, Program, ownAddinsDirectory: own ?? Own);
        registry.LoadAll(Substitute.For<IHexIdeHost>());
        return registry;
    }

    private void Allowed(string package) =>
        new ConsentStore(Path.Join(_root, "consent.json")).Record("id", "publisher", "hash of " + package, ConsentDecisions.Allow);

    // It went on to load it, unasked. There's no file here to load, and that is all it finds wrong.
    private static bool WentOnToLoad(AddinRegistry registry, string package) => registry.GetStatus(package) == AddinStatus.Error
        && registry.GetAll().Single(addin => addin.AssemblyPath == package).LoadError is null;

    [Fact]
    public void An_add_in_in_the_persons_folder_is_found_and_asked_about()
    {
        var bundled = Package(Program, "com.example.with-hexide", "com.example.with-hexide");
        var own = Package(Own, "com.example.own", "com.example.own");

        using var registry = Started();

        registry.GetAll().Select(addin => addin.AssemblyPath).Should().Equal(bundled, own);
        registry.GetStatus(own).Should().Be(AddinStatus.AwaitingConsent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Either_folder_does_without_the_other(bool programs)
    {
        var package = Package(programs ? Program : Own, "probe", "com.example.probe");

        using var registry = Started();

        registry.GetAll().Should().ContainSingle().Which.AssemblyPath.Should().Be(package);
    }

    // The same id in both folders. The one that came with HexIDE wins, except that a signed one always beats an unsigned one.
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    public void Of_two_copies_the_programs_wins(bool programsVerified, bool ownVerified, bool programsWins)
    {
        // By its name alone, the person's would come first.
        var program = Package(Program, "z", "com.example.probe", programsVerified);
        var own = Package(Own, "a", "com.example.probe", ownVerified);

        using var registry = Started();

        var (winner, loser) = programsWins ? (program, own) : (own, program);
        registry.GetStatus(winner).Should().Be(AddinStatus.AwaitingConsent);
        registry.GetStatus(loser).Should().Be(AddinStatus.Error);
        registry.GetAll().Single(addin => addin.AssemblyPath == loser).LoadError.Should()
            .BeEquivalentTo(new AddinMessage("Str.Addins.DuplicateId", "com.example.probe", winner));
    }

    // An update in the person's folder mustn't wait for an administrator to delete the old one.
    [Theory]
    [InlineData("1.9", "1.10", true)]
    [InlineData("0.4.1-alpha", "0.4.1", true)]
    [InlineData("whatever", "1.0", true)]
    [InlineData("1.0", "1.0", false)]
    [InlineData("1.0", "whatever", false)]
    [InlineData("1.10", "1.9", false)]
    public void Of_two_copies_by_one_publisher_the_newer_runs(string programs, string persons, bool personsWins)
    {
        var program = Package(Program, "a", "com.example.probe", version: programs);
        var own = Package(Own, "z", "com.Example.Probe", version: persons);

        using var registry = Started();

        var (winner, loser) = personsWins ? (own, program) : (program, own);
        registry.GetStatus(winner).Should().Be(AddinStatus.AwaitingConsent);
        registry.GetAll().Single(addin => addin.AssemblyPath == loser).LoadError!.Arguments.Should().EndWith(winner);
    }

    // It wins by its version only over a copy by its own publisher. And HexIDE's own come with HexIDE.
    [Theory]
    [InlineData("unsigned")]
    [InlineData("another publisher's")]
    [InlineData("of a publisher that isn't named")]
    [InlineData("HexIDE's own")]
    public void A_higher_version_alone_doesnt_win(string kind)
    {
        var firstParty = kind == "HexIDE's own";
        var program = Package(Program, "probe", "com.example.probe", firstParty: firstParty, publisher: kind.Contains("named") ? null : "publisher");
        var own = Package(Own, "probe", "com.example.probe", verified: kind != "unsigned", firstParty: firstParty, version: "99.0",
            publisher: kind.Contains("named") ? null : firstParty ? "publisher" : "Publisher");

        using var registry = Started();

        registry.GetAll().Single(addin => addin.AssemblyPath == own).LoadError!.Arguments.Should().EndWith(program);
        if (firstParty) WentOnToLoad(registry, program).Should().BeTrue();
        else registry.GetStatus(program).Should().Be(AddinStatus.AwaitingConsent);
    }

    // The answer is about the add-in. The old one mustn't run after all, though it was allowed once.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_old_one_doesnt_come_in_the_place_of_a_newer_one(bool allow)
    {
        var old = Package(Program, "probe", "com.example.probe");
        var newer = Package(Own, "probe", "com.example.probe", version: "2.0");
        Allowed(old);
        _answer = allow;

        using (var registry = Started())
        {
            await registry.PromptPendingConsentAsync();
            registry.GetAll().Single(addin => addin.AssemblyPath == old).LoadError!.Arguments.Should().EndWith(newer);
        }

        using var next = StartedAgain();
        if (allow) WentOnToLoad(next, newer).Should().BeTrue();
        else next.GetStatus(newer).Should().Be(AddinStatus.ConsentDenied);
        next.GetAll().Single(addin => addin.AssemblyPath == old).LoadError!.Arguments.Should().EndWith(newer);
        await _windows.Received(1).ShowDialog(Arg.Any<IDialog>());
    }

    // The old one goes on running, and the row of the new one says what it needs.
    [Fact]
    public void A_newer_one_that_needs_a_newer_HexIDE_leaves_the_old_one_running()
    {
        var old = Package(Program, "probe", "com.example.probe");
        var newer = Package(Own, "probe", "com.example.probe", version: "2.0");
        _verdicts[newer] = _verdicts[newer] with
        {
            Verdict = PackageVerdict.Incompatible, PublisherId = null, Error = "built for HexIDE 99.0 or later",
            Manifest = new AddinManifest { Id = "com.example.probe", Title = "Probe", Version = "2.0", Entry = "Entry.dll", MinHexideVersion = "99.0" },
        };
        Allowed(old);

        using var registry = Started();

        WentOnToLoad(registry, old).Should().BeTrue();
        registry.GetStatus(newer).Should().Be(AddinStatus.Incompatible);
        using var page = new AddinOptionsPageViewModel(registry, registry.GetAll().Single(addin => addin.AssemblyPath == newer), localization: _localization);
        page.StatusText.Should().Contain("99.0");
    }

    [Fact]
    public void The_old_one_can_be_chosen()
    {
        var old = Package(Program, "probe", "com.example.probe");
        var newer = Package(Own, "probe", "com.example.probe", version: "2.0");
        Allowed(old);
        Allowed(newer);
        using (var registry = Started())
        {
            WentOnToLoad(registry, newer).Should().BeTrue();
            registry.SetEnabled(newer, false);
            registry.SetEnabled(old, true);
        }

        using var next = StartedAgain();
        WentOnToLoad(next, old).Should().BeTrue();
        next.GetStatus(newer).Should().Be(AddinStatus.Disabled);
    }

    // "Allowed" goes by the build, and "off" by the folder. A copy would run on the answer from before the add-in was switched off.
    [Theory]
    [InlineData("it was moved")]
    [InlineData("it was moved into a folder of another name")]
    [InlineData("it was moved out of another HexIDE")]
    [InlineData("it was copied")]
    public void An_allowed_add_in_that_is_switched_off_stays_off_in_the_persons_folder(string how)
    {
        const string id = "com.example.probe";
        var old = how.Contains("another HexIDE") ? Path.Join(_root, "older", "addins", id) : Path.Join(Program, id);
        if (how == "it was copied") Package(Program, id, id);
        var own = Package(Own, how.Contains("another name") ? "probe" : id, id);
        Allowed(own);

        using (var registry = Started(off: old))
        {
            registry.GetStatus(own).Should().Be(AddinStatus.Disabled);
            registry.SetEnabled(own, true);
        }

        using var next = StartedAgain();
        WentOnToLoad(next, own).Should().BeTrue("the person has switched it on");
        File.ReadAllText(State).Should().Contain("\"disabled\"").And.Contain(id, "the other one's choice stays what it was");
    }

    [Fact]
    public void HexIDEs_own_that_was_switched_off_and_moved_stays_off_too()
    {
        var moved = Package(Own, "com.hexide.aichat", "com.hexide.aichat", firstParty: true);

        using var registry = Started(off: Path.Join(Program, "com.hexide.aichat"));

        registry.GetStatus(moved).Should().Be(AddinStatus.Disabled);
    }

    // Installing HexIDE is the consent for the add-ins that come with it. One that somebody puts into their own folder didn't.
    [Fact]
    public async Task A_first_party_add_in_is_asked_about_in_the_persons_folder_and_not_with_the_program()
    {
        var program = Package(Program, "com.hexide.aichat", "com.hexide.aichat", firstParty: true);
        var own = Package(Own, "com.hexide.other", "com.hexide.other", firstParty: true);

        using (var registry = Started())
        {
            WentOnToLoad(registry, program).Should().BeTrue();
            registry.GetStatus(own).Should().Be(AddinStatus.AwaitingConsent);
            await registry.PromptPendingConsentAsync();
            WentOnToLoad(registry, own).Should().BeTrue();
        }
        using var next = StartedAgain();
        WentOnToLoad(next, own).Should().BeTrue("it was allowed");
        await _windows.Received(1).ShowDialog(Arg.Any<IDialog>());
    }

    [Fact]
    public void An_older_build_of_HexIDEs_own_is_asked_about_beside_the_one_that_is_switched_off()
    {
        var program = Package(Program, "com.hexide.aichat", "com.hexide.aichat", firstParty: true);
        var older = Package(Own, "older", "com.hexide.aichat", firstParty: true);

        using var registry = Started(off: program);

        registry.GetStatus(program).Should().Be(AddinStatus.Disabled);
        registry.GetStatus(older).Should().Be(AddinStatus.AwaitingConsent);
    }

    // The other way round: the one that came with HexIDE is on, and a copy beside it that is off says nothing about it.
    [Fact]
    public void A_copy_that_is_switched_off_in_the_persons_folder_doesnt_stop_HexIDEs_own()
    {
        var program = Package(Program, "com.hexide.aichat", "com.hexide.aichat", firstParty: true);
        var copy = Package(Own, "com.hexide.aichat", "com.hexide.aichat", firstParty: true);

        using var registry = Started(off: copy);

        registry.GetStatus(copy).Should().Be(AddinStatus.Disabled);
        WentOnToLoad(registry, program).Should().BeTrue();
    }

    // Somebody who can't delete the old one, which takes an administrator, switches it off and puts the new one into their own folder.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_newer_build_beside_an_old_one_that_is_switched_off_is_asked_about_once(bool allow)
    {
        var old = Package(Program, "com.example.probe", "com.example.probe");
        var newer = Package(Own, "com.example.probe", "com.example.probe");
        _answer = allow;

        using (var registry = Started(off: old))
        {
            registry.GetStatus(newer).Should().Be(AddinStatus.AwaitingConsent);
            await registry.PromptPendingConsentAsync();
        }

        using var next = StartedAgain();
        next.GetStatus(old).Should().Be(AddinStatus.Disabled);
        if (allow) WentOnToLoad(next, newer).Should().BeTrue();
        else next.GetStatus(newer).Should().Be(AddinStatus.ConsentDenied);
    }

    // The copy that stood back would come in its place at the next start.
    [Fact]
    public void Switching_off_the_one_that_runs_switches_off_its_copy()
    {
        var program = Package(Program, "probe", "com.example.probe");
        var own = Package(Own, "mine", "com.example.probe");
        var other = Package(Own, "other", "com.example.other");
        foreach (var package in new[] { program, own, other }) Allowed(package);

        using (var registry = Started())
        {
            var page = new AddinOptionsPageViewModel(registry, registry.GetAll().Single(addin => addin.AssemblyPath == own));
            page.IsAddinEnabled.Should().BeTrue();
            registry.SetEnabled(program, false);
            registry.GetStatus(own).Should().Be(AddinStatus.Disabled);
            page.IsAddinEnabled.Should().BeFalse("its page may be open, or have been");
            page.Dispose();
        }
        using (var next = StartedAgain())
        {
            next.GetStatus(program).Should().Be(AddinStatus.Disabled);
            next.GetStatus(own).Should().Be(AddinStatus.Disabled);
            WentOnToLoad(next, other).Should().BeTrue();
            next.SetEnabled(own, true);
        }
        using var last = StartedAgain();
        last.GetStatus(program).Should().Be(AddinStatus.Disabled);
        WentOnToLoad(last, own).Should().BeTrue("only that one was switched on");
    }

    [Fact]
    public void Switching_off_the_copy_that_stood_back_leaves_the_one_that_runs()
    {
        var program = Package(Program, "probe", "com.example.probe");
        var own = Package(Own, "probe", "com.example.probe");
        var another = Package(Own, "a third", "com.example.probe");
        Allowed(program);

        using (var registry = Started())
        {
            registry.SetEnabled(own, false);
            registry.GetStatus(another).Should().Be(AddinStatus.Error, "it was that one alone");
        }

        using var next = StartedAgain();
        WentOnToLoad(next, program).Should().BeTrue();
        next.GetStatus(own).Should().Be(AddinStatus.Disabled);
    }

    // Two HexIDEs can share a profile, and each has its own add-ins beside it.
    [Fact]
    public void One_that_is_switched_off_with_another_HexIDE_runs_with_this_one()
    {
        const string id = "com.example.probe";
        var program = Package(Program, id, id);
        Allowed(program);

        using var registry = Started(off: Path.Join(_root, "older", "addins", id));

        WentOnToLoad(registry, program).Should().BeTrue();
    }

    [Fact]
    public void Of_two_in_the_persons_folder_the_old_one_runs_where_the_newer_is_switched_off()
    {
        const string id = "com.example.probe";
        var newer = Package(Own, id, id, version: "2.0");
        var old = Package(Own, "kept", id);
        Allowed(old);

        using var registry = Started(off: newer);

        WentOnToLoad(registry, old).Should().BeTrue();
        registry.GetStatus(newer).Should().Be(AddinStatus.Disabled);
    }

    // What the person switched on goes off again when they say so.
    [Fact]
    public void One_that_was_switched_on_beside_an_old_one_can_be_switched_off_again()
    {
        var old = Package(Program, "probe", "com.example.probe");
        var own = Package(Own, "probe", "com.example.probe");
        Allowed(own);
        using (var registry = Started(off: old))
        {
            registry.SetEnabled(own, true);
            registry.SetEnabled(own, false);
        }
        using (var state = System.Text.Json.JsonDocument.Parse(File.ReadAllText(State)))
            state.RootElement.GetProperty("enabled").GetArrayLength().Should().Be(0);

        using var next = StartedAgain();
        next.GetStatus(own).Should().Be(AddinStatus.Disabled);
    }

    // Deleted, it says nothing about the next one by that name, which was allowed and then switched off with the program.
    [Theory]
    [InlineData("the package")]
    [InlineData("the whole folder")]
    public void One_that_was_switched_on_and_deleted_doesnt_let_in_another(string deleted)
    {
        var old = Package(Program, "probe", "com.example.probe");
        var own = Package(Own, "probe", "com.example.probe");
        Allowed(own);
        using (var registry = Started(off: old))
            registry.SetEnabled(own, true);
        Directory.Delete(deleted == "the package" ? own : Own, true);
        using (var without = StartedAgain())
            without.GetAll().Should().ContainSingle().Which.AssemblyPath.Should().Be(old);

        Directory.Delete(old, true);
        Package(Own, "probe", "com.example.probe");

        using var next = StartedAgain();
        next.GetStatus(own).Should().Be(AddinStatus.Disabled);
    }

    [Fact(Skip = "Needs a folder that this account can't read", SkipUnless = nameof(OnUnix))]
    public void A_folder_that_cant_be_read_for_once_keeps_what_was_switched_on()
    {
        if (OperatingSystem.IsWindows()) return;
        var old = Package(Program, "probe", "com.example.probe");
        var own = Package(Own, "probe", "com.example.probe");
        Allowed(own);
        using (var registry = Started(off: old))
            registry.SetEnabled(own, true);
        File.SetUnixFileMode(Own, UnixFileMode.None);
        try { using var without = StartedAgain(); }
        finally { File.SetUnixFileMode(Own, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }

        using var next = StartedAgain();
        WentOnToLoad(next, own).Should().BeTrue();
    }

    [Fact]
    public void One_that_is_switched_off_in_the_persons_folder_stays_off()
    {
        var own = Package(Own, "probe", "com.example.probe");
        var sameName = Package(Program, "probe", "com.example.other");

        using var registry = Started(off: own);

        registry.GetStatus(own).Should().Be(AddinStatus.Disabled);
        registry.GetStatus(sameName).Should().Be(AddinStatus.AwaitingConsent);
        _verifier.DidNotReceive().Verify(own);
    }

    [Fact(Skip = "Needs a folder that this account can't read", SkipUnless = nameof(OnUnix))]
    public void A_folder_that_cant_be_read_doesnt_cost_the_other_ones_add_ins()
    {
        if (OperatingSystem.IsWindows()) return;
        Package(Program, "hidden", "com.example.hidden");
        var own = Package(Own, "probe", "com.example.probe");
        File.SetUnixFileMode(Program, UnixFileMode.None);
        try
        {
            using var registry = Started();
            registry.GetAll().Should().ContainSingle().Which.AssemblyPath.Should().Be(own);
        }
        finally
        {
            File.SetUnixFileMode(Program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    // Windows refuses the name itself, so there's no telling whether it's a link.
    [Fact(Skip = "Windows names", SkipUnless = nameof(OnWindows))]
    public void A_folder_that_cant_even_be_asked_about_doesnt_stop_the_start()
    {
        var own = Path.Join(_root, "a|b", "addins");
        Asking(own).Should().Throw<IOException>();
        var package = Package(Program, "probe", "com.example.probe");

        using var registry = Started(own);

        registry.GetAll().Should().ContainSingle().Which.AssemblyPath.Should().Be(package);
        OwnAddinsPath.Made(own).Should().Be(own);

        static Action Asking(string path) => () => AddinPackagePath.LeadsElsewhere(path);
    }

    // With --user-data-dir a profile can be kept in the program's folder. Then both are one.
    [Fact]
    public void Each_package_is_read_once_where_both_are_one_folder()
    {
        var package = Package(Program, "probe", "com.example.probe");

        using var registry = Started(Program + Path.DirectorySeparatorChar);

        registry.GetAll().Should().ContainSingle();
        registry.GetStatus(package).Should().Be(AddinStatus.AwaitingConsent);
    }

    // A folder here stands in for one on another computer, and holds an add-in. Whatever follows the link finds it.
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(RunLinks))]
    [InlineData(false)]
    [InlineData(true)]
    public void Each_package_is_read_once_where_the_persons_folder_is_a_link_to_the_programs(bool withASeparator)
    {
        var package = Package(Program, "probe", "com.example.probe");
        Directory.CreateDirectory(Path.GetDirectoryName(Own)!);
        Directory.CreateSymbolicLink(Own, withASeparator ? Program + Path.DirectorySeparatorChar : Program);

        using var registry = Started();

        registry.GetAll().Should().ContainSingle().Which.AssemblyPath.Should().Be(package);
    }

    [Theory(Skip = "Windows paths, and links", SkipUnless = nameof(OnWindowsWithLinks))]
    [InlineData(true)]
    [InlineData(false)]
    public void The_persons_folder_that_leads_to_another_computer_is_never_read(bool itself)
    {
        var program = Package(Program, "probe", "com.example.probe");
        var away = Path.Join(_root, "away");
        Package(away, "theirs", "com.example.theirs");
        Directory.CreateDirectory(itself ? Path.GetDirectoryName(Own)! : Own);
        var link = itself ? Own : Path.Join(Own, "linked");
        Directory.CreateSymbolicLink(link, away);
        using var elsewhere = new Elsewhere(away);

        using var registry = Started();

        registry.GetStatus(program).Should().Be(AddinStatus.AwaitingConsent);
        _verifier.ReceivedCalls().Should().ContainSingle("only the program's was looked into");
        registry.GetAll().Where(addin => addin.AssemblyPath != program).Select(addin => (addin.AssemblyPath, addin.LoadError?.Key)).Should()
            .Equal(itself ? [] : [(link, "Str.Addins.FolderElsewhere")]);
    }

    private sealed class Elsewhere : IDisposable
    {
        private readonly Func<string, FileAttributes> _attributes = LocalPath.Attributes;

        public Elsewhere(string away) => LocalPath.Attributes = path => path.StartsWith(away, StringComparison.OrdinalIgnoreCase)
            ? throw new IOException("stands in for a computer the walk won't contact") : _attributes(path);

        public void Dispose() => LocalPath.Attributes = _attributes;
    }

    [Fact]
    public void Options_names_the_persons_folder_and_makes_it()
    {
        var page = new AddinsOverviewPageViewModel([]);

        page.InstallationDirectory.Should().Be(Path.Join(UserDataPath.Directory, "addins"));
        Directory.Exists(page.InstallationDirectory).Should().BeTrue();
        page.InstallationDirectory.Should().NotBe(BundledAddinsPath.Directory);
    }
}
