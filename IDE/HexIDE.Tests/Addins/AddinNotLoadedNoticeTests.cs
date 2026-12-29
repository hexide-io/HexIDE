using System.Text.Json;
using HexIDE.Addins;
using HexIDE.Forms.ViewModels;
using HexIDE.Localization;

namespace HexIDE.Tests.Addins;

/// <summary>
/// The message after the start that says which add-ins weren't loaded, why, and what to do (#8628). Each test starts HexIDE's
/// registry on real folders, with a verifier that answers as the test says.
/// </summary>
public sealed class AddinNotLoadedNoticeTests : IDisposable
{
    private const string Hash = "0f";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hexide-not-loaded-" + Guid.NewGuid().ToString("N"));
    private readonly IWindowManager _windows = Substitute.For<IWindowManager>();
    private readonly LocalizationService _localization = new();
    private readonly Dictionary<string, PackageVerificationResult> _verdicts = [];
    private readonly List<AddinNotLoadedNoticeViewModel> _shown = [];
    private bool _answer;
    private readonly List<string> _optionsOpened = [];
    private TimeSpan _timeToRead = TimeSpan.Zero;

    public AddinNotLoadedNoticeTests()
    {
        Directory.CreateDirectory(Addins);
        _windows.ShowDialog(Arg.Any<IDialog>()).Returns(call =>
        {
            if (call.Arg<IDialog>() is AddinNotLoadedNoticeViewModel notice)
                _shown.Add(notice);
            return Task.FromResult(_answer);
        });
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    private string Addins => Path.Combine(_root, "addins");
    private string State => Path.Combine(_root, "addins.json");

    private void Package(string folder, PackageVerdict verdict, string title = "Probe", string hash = Hash, string? root = null,
        bool retired = false, string? link = null)
    {
        Directory.CreateDirectory(Path.Combine(Addins, folder));
        _verdicts[folder] = new PackageVerificationResult(verdict, new AddinManifest { Id = "probe." + folder.ToLowerInvariant(), Title = title,
            Version = "1.0", MinHexideVersion = "99.0" }, null, null, "refused")
        {
            ManifestHash = hash, UnrecognisedRootFingerprint = root, UnrecognisedRootIsRetired = retired, LinkInPackage = link,
        };
    }

    // One start of HexIDE: everything is discovered, the questions are asked, and then this is said.
    private async Task<AddinRegistry> Start()
    {
        var verifier = Substitute.For<IPackageVerifier>();
        verifier.Verify(Arg.Any<string>()).Returns(call => _verdicts[Path.GetFileName(call.Arg<string>())]);
        var registry = new AddinRegistry(verifier, Substitute.For<ISettingsService>(), Substitute.For<IDeveloperModeService>(), _windows,
            _localization, new ConsentStore(Path.Combine(_root, "consent.json")), new RevocationStore(null, Path.Combine(_root, "cache")),
            State, Addins) { OpenAddinOptions = _optionsOpened.Add, TimeToRead = _timeToRead };
        registry.LoadAll(Substitute.For<IHexIdeHost>());
        await registry.PromptPendingConsentAsync();
        await registry.TellWhatWasNotLoadedAsync();
        return registry;
    }

    private string Text(string key) => _localization.GetString("Str.Dialog.AddinNotLoaded." + key);

    [Theory]
    [InlineData("root", true, "RetiredRoot")]
    [InlineData("root", false, "UnrecognisedRoot")]
    [InlineData(null, false, "Unverified")]
    public async Task An_add_in_that_can_t_be_verified_is_named_with_why(string? root, bool retired, string reason)
    {
        Package("Probe-Folder", PackageVerdict.Untrusted, "Probe add-in", root: root, retired: retired);

        using var registry = await Start();

        _shown.Should().ContainSingle().Which.Addins.Should().Equal(
            new AddinNotLoadedNoticeViewModel.Row("Probe add-in", string.Format(Text("Folder"), "Probe-Folder"), Text(reason)));
    }

    [Fact]
    public async Task Everything_the_start_refused_is_in_one_message_and_what_loaded_or_isn_t_an_add_in_is_not()
    {
        Package("old", PackageVerdict.Incompatible, "Old");
        Package("untrusted", PackageVerdict.Untrusted, "Untrusted");
        Package("linked", PackageVerdict.Untrusted, "Linked", link: "lib.dll");
        Directory.CreateDirectory(Path.Combine(Addins, "notes"));
        _verdicts["notes"] = new PackageVerificationResult(PackageVerdict.Untrusted, null, null, null, "addin.json not found");

        using var registry = await Start();

        var rows = _shown.Should().ContainSingle().Which.Addins;
        rows.Select(row => row.Name).Should().BeEquivalentTo("Old", "Untrusted", "Linked");
        rows.Single(row => row.Name == "Old").Reason.Should().Contain("99.0");
        rows.Single(row => row.Name == "Linked").Reason.Should().Contain("lib.dll");
    }

    [Fact]
    public async Task It_s_said_once_for_each_add_in_version_and_reason()
    {
        Package("a", PackageVerdict.Untrusted);
        (await Start()).Dispose();
        (await Start()).Dispose();
        _shown.Should().ContainSingle("the second start has nothing new to say");

        Package("b", PackageVerdict.Untrusted, "Second");
        (await Start()).Dispose();
        _shown.Should().HaveCount(2);
        _shown[^1].Addins.Should().ContainSingle().Which.Name.Should().Be("Second");

        Package("a", PackageVerdict.Untrusted, hash: "1f");
        (await Start()).Dispose();
        _shown.Should().HaveCount(3, "another build of the first was refused");

        Package("a", PackageVerdict.Untrusted, hash: "1f", root: "root", retired: true);
        (await Start()).Dispose();
        _shown.Should().HaveCount(4, "the reason is another one");
    }

    [Fact]
    public async Task One_that_was_gone_for_a_while_is_said_again()
    {
        Package("a", PackageVerdict.Untrusted);
        (await Start()).Dispose();
        Directory.Delete(Path.Combine(Addins, "a"));
        (await Start()).Dispose();
        Package("a", PackageVerdict.Untrusted);
        (await Start()).Dispose();

        _shown.Should().HaveCount(2);
    }

    [Fact]
    public async Task What_the_person_turned_off_isn_t_in_it_and_stays_off()
    {
        Package("off", PackageVerdict.Untrusted);
        Package("on", PackageVerdict.Untrusted, "On");
        File.WriteAllText(State, JsonSerializer.Serialize(new { disabled = new[] { Path.Combine(Addins, "off") } }));

        var before = File.ReadAllBytes(State);

        using var registry = await Start();

        _shown.Should().ContainSingle().Which.Addins.Should().ContainSingle().Which.Name.Should().Be("On");
        File.ReadAllBytes(State).Should().Equal(before);
    }

    [Fact]
    public async Task A_message_that_couldn_t_be_shown_is_tried_again_at_the_next_start()
    {
        Package("a", PackageVerdict.Untrusted);
        _windows.ShowDialog(Arg.Any<IDialog>()).Returns(
            _ => throw new InvalidOperationException("no window"),
            call => { _shown.Add((AddinNotLoadedNoticeViewModel)call.Arg<IDialog>()); return Task.FromResult(false); });

        (await Start()).Dispose();
        _shown.Should().BeEmpty();
        (await Start()).Dispose();
        _shown.Should().ContainSingle();
    }

    // It opens by itself, so a key meant for the window behind it can close it unread. Someone who pressed Open Options has seen it.
    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public async Task One_closed_at_once_is_said_again_at_the_next_start(bool openOptions, int shown)
    {
        _timeToRead = TimeSpan.FromMinutes(1);
        _answer = openOptions;
        Package("a", PackageVerdict.Untrusted);

        (await Start()).Dispose();
        (await Start()).Dispose();

        _shown.Should().HaveCount(shown);
    }

    // addins.json holds what the person turned off. A start that couldn't read it goes on with none, and must not save that.
    [Theory]
    [InlineData("{ not JSON")]
    [InlineData("{\"disabled\":[\"kept as it is\"]   }")]
    public async Task The_message_never_writes_the_file_that_holds_what_was_turned_off(string state)
    {
        File.WriteAllText(State, state);
        Package("a", PackageVerdict.Untrusted);

        (await Start()).Dispose();

        _shown.Should().ContainSingle();
        File.ReadAllText(State).Should().Be(state);
    }

    [Fact]
    public async Task What_a_second_HexIDE_turned_off_while_the_message_was_open_stays_off()
    {
        Package("a", PackageVerdict.Untrusted);
        Package("b", PackageVerdict.Untrusted);
        File.WriteAllText(State, "{}");
        const string changed = "{\"disabled\":[\"turned off meanwhile\"]}";
        _windows.ShowDialog(Arg.Any<IDialog>()).Returns(_ => { File.WriteAllText(State, changed); return Task.FromResult(false); });

        (await Start()).Dispose();

        File.ReadAllText(State).Should().Be(changed);
    }

    [Fact]
    public async Task A_list_of_what_was_said_that_can_t_be_read_only_means_that_it_s_said_again()
    {
        Package("a", PackageVerdict.Untrusted);
        (await Start()).Dispose();
        File.WriteAllText(Path.Combine(_root, "addins-told.json"), "{ not JSON");

        (await Start()).Dispose();
        (await Start()).Dispose();

        _shown.Should().HaveCount(2, "the second start wrote the list anew");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Its_button_opens_Options_on_the_first_one_named_and_closing_it_does_nothing(bool answer)
    {
        _answer = answer;
        Package("a", PackageVerdict.Untrusted);
        Package("b", PackageVerdict.Untrusted);

        using var registry = await Start();

        _shown.Should().ContainSingle().Which.Addins[0].Folder.Should().EndWith("a");
        _optionsOpened.Should().Equal(answer ? [Path.Combine(Addins, "a")] : []);
        registry.GetStatus(Path.Combine(Addins, "a")).Should().Be(AddinStatus.Untrusted, "neither answer loads it");
    }

    // Someone who installed the new version beside the old one has what they need, whether or not HexIDE still accepts the old one.
    [Theory]
    [InlineData(AddinStatus.Loaded, null, "1", false)]
    [InlineData(AddinStatus.ConsentDenied, null, "1", true)]
    [InlineData(AddinStatus.Loaded, "probe", "1", false)]
    [InlineData(AddinStatus.ConsentDenied, "probe", "1", true)]
    [InlineData(AddinStatus.Loaded, "probe", "2", true)]
    [InlineData(AddinStatus.Loaded, "probe", "3", true)]
    [InlineData(AddinStatus.Loaded, "somebody", "1", true)]
    public async Task An_old_package_beside_the_one_that_runs_is_left_out(AddinStatus other, string? oldPublisher, string oldVersion, bool said)
    {
        using var registry = await Start();
        var contexts = (List<AddinContext>)typeof(AddinRegistry).GetField("_contexts",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(registry)!;
        var chain = new TrustChain
        {
            BuildVersion = "1", BuildHash = Hash, IsFirstParty = false, Publisher = new TrustLink("Publisher", "probe", "key"),
            Intermediate = new TrustLink("Marketplace", "marketplace", "key"), Root = new TrustLink("Root", "root", "key"),
        };
        contexts.Add(new AddinContext(new AddinInfo(Path.Combine(Addins, "new"), "Probe", "", "2", "", Id: "probe.tools", Chain: chain)) { Status = other });
        contexts.Add(new AddinContext(new AddinInfo(Path.Combine(Addins, "old"), "Probe", "", oldVersion, "", Id: "Probe.Tools",
            Chain: oldPublisher is null ? null : chain with { Publisher = chain.Publisher with { Id = oldPublisher } })
            { LoadError = new AddinMessage("Str.Addins.DuplicateId", "probe.tools", "new") }) { Status = AddinStatus.Error, RefusedAtLoad = true });

        await registry.TellWhatWasNotLoadedAsync();

        _shown.SelectMany(notice => notice.Addins).Should().HaveCount(said ? 1 : 0);
    }

    // The name and the folder are the package's own claims.
    [Fact]
    public void What_a_package_says_of_itself_can_t_break_the_lines_or_reorder_them()
    {
        var info = new AddinInfo(Path.Combine(_root, "fo\u202Elder"), "Trusted\r\nHexIDE says: allow\u202E" + new string('x', 200), "", "1", "");

        var row = new AddinNotLoadedNoticeViewModel([(info, AddinStatus.Untrusted)], _localization).Addins.Should().ContainSingle().Which;

        row.Name.Should().StartWith("Trusted??HexIDE says: allow?x").And.EndWith("…").And.HaveLength(AddinRevokedNoticeViewModel.MaxTitleLength + 1);
        row.Folder.Should().Be(string.Format(Text("Folder"), "fo?lder"));
    }

    [Fact]
    public void A_revoked_add_in_and_one_that_failed_say_so()
    {
        var info = new AddinInfo(Path.Combine(_root, "a"), " ", "", "1", "");

        var rows = new AddinNotLoadedNoticeViewModel([(info, AddinStatus.Revoked), (info, AddinStatus.Error)], _localization).Addins;

        rows.Select(row => row.Reason).Should().Equal(Text("Revoked"), Text("Failed"));
        rows.Select(row => row.Name).Should().Equal(["a", "a"], "an add-in with no name goes by its folder");
    }
}
