using System.IO;
using System.Security.Cryptography;
using System.Text;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.PackageFormat;
using HexIDE.Packages;

namespace HexIDE.Tests.PackageFormat;

/// <summary>
/// Installing packages, taking them out, and what every start makes of what it finds (#1208, the package format's A1 and A8). The folder
/// is the user's own, so what's in it is whatever an earlier HexIDE, a crash or a person left there.
/// </summary>
public sealed class PackageStoreTests : IDisposable
{
    private static readonly TestChain Chain = new();
    private readonly string root = Directory.CreateTempSubdirectory("hexide-packages-").FullName;
    private readonly HashSet<string> revoked = [];

    public void Dispose()
    {
        Static.IsRecoveryMode = false;
        Directory.Delete(root, true);
    }

    private string Folder => Path.Join(root, "packages");

    // A store as a new start of HexIDE has it.
    private PackageStore Store(string? rootKey = null, int most = 100, long mostBytes = 1 << 20) => new(Folder, rootKey ?? Chain.RootKey, null, new Version(1, 0, 0, 0),
        (hash, chain) => revoked.Contains(hash) ? "a build" : chain is not null && revoked.Contains(chain.Publisher.Id!) ? "a publisher" : null, most, mostBytes);

    private static VerifiedPackage Read(PackageStore store, IEnumerable<RawEntry> entries)
    {
        using var archive = RawZip.Write(entries);
        return store.Read(archive);
    }

    private static byte[] Version(string version, string id = "local.themes") => Package.Manifest(id, change: manifest => manifest["version"] = version);

    private VerifiedPackage Install(PackageStore store, string version = "1.2.0", string id = "local.themes")
    {
        var package = Read(store, Package.Unsigned(Version(version, id)));
        store.Install(package);
        return package;
    }

    private string[] Files() => !Directory.Exists(Folder) ? [] :
        [.. Directory.EnumerateFileSystemEntries(Folder, "*", SearchOption.AllDirectories).Where(File.Exists)
            .Select(file => Path.GetRelativePath(Folder, file).Replace('\\', '/')).Where(file => file != ".lock").Order(StringComparer.Ordinal)];

    [Fact]
    public void Nothing_is_made_until_something_is_installed()
    {
        Store().Installed.Should().BeEmpty();

        Directory.Exists(Folder).Should().BeFalse();
    }

    [Fact]
    public void An_installed_package_is_there_at_the_next_start()
    {
        var changed = 0;
        var store = Store();
        store.Changed += () => changed++;
        var package = Install(store);

        changed.Should().Be(1);
        Files().Should().Equal("local.themes/1.2.0/package.json", "local.themes/1.2.0/themes/dark.json", "local.themes/installed.json");
        foreach (var each in new[] { store, Store() })
        {
            var installed = each.Installed.Should().ContainSingle().Which;
            (installed.Id, installed.Version, installed.Problem).Should().Be(("local.themes", "1.2.0", null));
            installed.Package!.ManifestHash.Should().Be(package.ManifestHash);
            installed.Package.Files["themes/dark.json"].Should().Equal(Package.Dark);
            each.Usable.Should().ContainSingle();
        }
    }

    [Fact]
    public void A_signed_one_keeps_its_signature()
    {
        var store = Store();
        store.Install(Read(store, Package.Signed(Chain)));

        Store().Installed.Single().Package!.Chain!.Publisher.Id.Should().Be("acme");
        Files().Should().HaveCount(9);
        // Under a HexIDE with another root, it isn't trusted because it was once.
        Store(new TestChain().RootKey).Installed.Single().Problem.Should().Contain("root");
    }

    [Fact]
    public void Another_version_takes_its_place_and_the_last_one_goes_at_the_next_start()
    {
        var store = Store();
        Install(store, "1.2.0");
        Install(store, "1.3.0-beta");

        store.Installed.Single().Version.Should().Be("1.3.0-beta");
        Directory.Exists(Path.Join(Folder, "local.themes", "1.2.0")).Should().BeTrue("something may still be reading it");

        Store().Installed.Single().Version.Should().Be("1.3.0-beta");
        Files().Should().Equal("local.themes/1.3.0-beta/package.json", "local.themes/1.3.0-beta/themes/dark.json", "local.themes/installed.json");
    }

    [Fact]
    public void An_older_version_can_go_back_in_before_and_after_the_next_start()
    {
        var store = Store();
        Install(store, "1.2.0");
        Install(store, "1.3.0");
        Install(store, "1.2.0");
        store.Installed.Single().Version.Should().Be("1.2.0");

        var next = Store();
        Install(next, "1.1.0");
        Store().Installed.Single().Version.Should().Be("1.1.0");
    }

    // Replacing it would leave a moment in which a crash loses a package that was fine.
    [Fact]
    public void The_same_package_again_leaves_the_one_there_alone()
    {
        var store = Store();
        Install(store);
        var file = Path.Join(Folder, "local.themes", "1.2.0", "themes", "dark.json");
        var then = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(file, then);

        Install(store);

        File.GetLastWriteTimeUtc(file).Should().Be(then);
        store.Installed.Single().Problem.Should().BeNull();
    }

    [Fact]
    public void One_version_isnt_two_packages()
    {
        var store = Store();
        var first = Install(store);
        var other = Read(store, Package.Unsigned(Package.Manifest(change: manifest => manifest["title"] = "Something else")));

        FluentActions.Invoking(() => store.Install(other)).Should().Throw<PackageStoreException>().WithMessage("*installed already*");

        Store().Installed.Single().Package!.ManifestHash.Should().Be(first.ManifestHash);
        store.Uninstall("local.themes");
        store.Install(other);
        store.Installed.Single().Package!.Manifest.Title.Should().Be("Something else");
    }

    [Fact]
    public void An_uninstalled_package_is_gone()
    {
        var store = Store();
        Install(store);
        Install(store, id: "local.other");
        store.Uninstall("local.themes");

        store.Installed.Single().Id.Should().Be("local.other");
        Files().Should().OnlyContain(file => file.StartsWith("local.other/"));
        store.Uninstall("local.themes");
        FluentActions.Invoking(() => store.Uninstall("../elsewhere")).Should().Throw<ArgumentException>();
    }

    // ── What a start finds ──

    [Theory]
    [InlineData("themes/dark.json", "{}", "isn't the file its manifest lists")]
    [InlineData("themes/dark.json", null, "'themes/dark.json' is missing")]
    [InlineData("package.json", null, "it has no package.json")]
    [InlineData("package.json", "{}", "package.json has no schema")]
    [InlineData("package.sig", "AAAA", "part of its signature is missing")]
    public void A_damaged_package_is_listed_as_broken_and_gives_nothing(string file, string? now, string why)
    {
        Install(Store());
        var path = Path.Join(Folder, "local.themes", "1.2.0", file);
        if (now is null) File.Delete(path); else File.WriteAllText(path, now);

        var store = Store();
        var installed = store.Installed.Should().ContainSingle().Which;
        installed.Package.Should().BeNull();
        installed.Problem.Should().Contain(why);
        store.Usable.Should().BeEmpty();

        // The same file puts it right, and it can be taken out instead.
        Install(store);
        Store().Installed.Single().Problem.Should().BeNull();
        store.Uninstall("local.themes");
        Files().Should().BeEmpty();
    }

    // Every byte of it is as good as the one installed, so only the record can tell.
    [Fact]
    public void A_whole_package_put_in_anothers_place_is_broken()
    {
        var store = Store();
        Install(store);
        Install(store, id: "local.other");
        var place = Path.Join(Folder, "local.themes", "1.2.0");
        Directory.Delete(place, true);
        Directory.Move(Path.Join(Folder, "local.other", "1.2.0"), place);

        Store().Installed.Single(each => each.Id == "local.themes").Problem.Should().Be("its files aren't the ones that were installed");
    }

    [Fact]
    public void A_file_nobody_listed_isnt_read()
    {
        Install(Store());
        File.WriteAllText(Path.Join(Folder, "local.themes", "1.2.0", "themes", ".DS_Store"), "x");

        var package = Store().Installed.Single().Package!;
        package.Files.Keys.Should().Equal("themes/dark.json");
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("""{ "version": 1, "manifest": "" }""")]
    [InlineData("""{ "version": "../../elsewhere", "manifest": "x" }""")]
    [InlineData("""{ "version": "1.2.0" }""")]
    public void A_record_that_cant_be_read_breaks_its_package_and_removes_nothing(string record)
    {
        Install(Store());
        File.WriteAllText(Path.Join(Folder, "local.themes", "installed.json"), record);

        var store = Store();
        store.Installed.Single().Should().Match<InstalledPackage>(each => each.Package == null && each.Version == "" && each.Problem!.Contains("record"));
        Directory.Exists(Path.Join(Folder, "local.themes", "1.2.0")).Should().BeTrue();
        Install(store);
        Store().Installed.Single().Problem.Should().BeNull();
    }

    // A folder with no record isn't known to be this store's: a tool that copies the profile may not have copied the record yet.
    [Fact]
    public void What_was_cut_short_is_cleaned_up_and_what_isnt_a_packages_is_left_alone()
    {
        Install(Store());
        foreach (var left in new[] { ".staging/one/package.json", "local.half/1.0.0/package.json", "local.themes/1.1.0/package.json",
            "local.themes/notes/mine.txt", "My notes/mine.txt", "backup/1.0.0/mine.txt", "backup/installed.json" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Join(Folder, left))!);
            File.WriteAllText(Path.Join(Folder, left), "x");
        }

        Store().Installed.Should().ContainSingle();

        Files().Should().Equal("My notes/mine.txt", "backup/1.0.0/mine.txt", "backup/installed.json", "local.half/1.0.0/package.json",
            "local.themes/1.2.0/package.json", "local.themes/1.2.0/themes/dark.json", "local.themes/installed.json", "local.themes/notes/mine.txt");
    }

    // The other version may be the only good one, so it stays until the one in use is.
    [Fact]
    public void Nothing_is_cleaned_up_beside_a_version_that_isnt_whole()
    {
        Install(Store());
        File.WriteAllText(Path.Join(Folder, "local.themes", "installed.json"), """{ "version": "9.9.9", "manifest": "x" }""");

        Store().Installed.Single().Should().Match<InstalledPackage>(each => each.Version == "9.9.9" && each.Package == null);

        Files().Should().Contain("local.themes/1.2.0/package.json");
    }

    // No signature covers root.pub. The platform's own code throws a type of its own for a curve it doesn't know.
    [Fact]
    public void A_made_up_key_breaks_its_package_alone()
    {
        var store = Store();
        Install(store);
        store.Install(Read(store, Package.Signed(Chain)));
        var key = Convert.FromBase64String(Chain.RootKey);
        byte[] p256 = [0x06, 0x08, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x03, 0x01, 0x07];
        key[key.AsSpan().IndexOf(p256) + p256.Length - 1] = 0x7F;
        File.WriteAllText(Path.Join(Folder, "acme.themes", "1.2.0", "root.pub"), Convert.ToBase64String(key));

        store = Store();
        store.Usable.Should().ContainSingle().Which.Manifest.Id.Should().Be("local.themes");
        store.Installed.Single(each => each.Id == "acme.themes").Problem.Should().NotBeNull();
        store.Uninstall("acme.themes");
        store.Installed.Should().ContainSingle();
    }

    [Fact]
    public void Something_in_the_locks_place_stops_changes_and_not_what_is_installed()
    {
        Install(Store());
        File.Delete(Path.Join(Folder, ".lock"));
        Directory.CreateDirectory(Path.Join(Folder, ".lock"));

        var store = Store();
        store.Usable.Should().ContainSingle();
        FluentActions.Invoking(() => store.Uninstall("local.themes")).Should().Throw<PackageStoreException>();
        store.Usable.Should().ContainSingle();
    }

    [Fact]
    public void A_file_in_the_staging_folders_place_is_no_obstacle()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Join(Folder, ".staging"), "x");
        var store = Store();
        _ = store.Installed;
        File.WriteAllText(Path.Join(Folder, ".staging"), "x");

        Install(store);
        File.WriteAllText(Path.Join(Folder, ".staging"), "x");
        store.Uninstall("local.themes");

        Files().Should().BeEmpty();
    }

    // Windows and macOS open "Local.Themes" by "local.themes" too, and its files would go where no start looks for them.
    [Fact]
    public void A_folder_whose_name_differs_only_in_capitals_isnt_the_packages()
    {
        var theirs = Directory.CreateDirectory(Path.Join(Folder, "Local.Themes")).FullName;
        File.WriteAllText(Path.Join(theirs, "mine.txt"), "x");
        var store = Store();

        if (Directory.Exists(Path.Join(Folder, "local.themes")))
            FluentActions.Invoking(() => Install(store)).Should().Throw<PackageStoreException>().WithMessage("*other capitals*");
        else
            Install(store);
        store.Uninstall("local.themes");

        Files().Should().Equal("Local.Themes/mine.txt");
    }

    [Fact]
    public void There_is_a_most_that_a_start_reads()
    {
        var store = Store();
        Install(store);
        Install(store, id: "local.other");
        var size = store.Installed[0].Package!.Envelope.Values.Concat(store.Installed[0].Package!.Files.Values).Sum(bytes => bytes.Length);

        foreach (var full in new[] { Store(most: 1), Store(mostBytes: size) })
        {
            full.Usable.Should().ContainSingle().Which.Manifest.Id.Should().Be("local.other");
            full.Installed.Should().HaveCount(2);
            full.Installed[1].Problem.Should().Be("more is installed than HexIDE reads when it starts");
            FluentActions.Invoking(() => Install(full, id: "local.third")).Should().Throw<PackageStoreException>().WithMessage("There's no room*");
            // One that's there can still be replaced or taken out.
            Install(full, "1.3.0", "local.other");
            full.Uninstall("local.other");
            Store(most: 1).Usable.Should().ContainSingle().Which.Manifest.Id.Should().Be("local.themes");
            Install(Store(), id: "local.other");
        }
    }

    [Fact]
    public void While_another_HexIDE_holds_the_lock_a_start_removes_nothing_and_a_change_is_refused()
    {
        Install(Store());
        var staging = Directory.CreateDirectory(Path.Join(Folder, ".staging", "theirs")).FullName;
        using (new FileStream(Path.Join(Folder, ".lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var store = Store();
            store.Installed.Should().ContainSingle();
            Directory.Exists(staging).Should().BeTrue();
            FluentActions.Invoking(() => store.Uninstall("local.themes")).Should().Throw<PackageStoreException>().WithMessage("Another HexIDE*");
            store.Installed.Should().ContainSingle();
        }
        Store().Installed.Should().ContainSingle();
        Directory.Exists(staging).Should().BeFalse();
    }

    [Fact]
    public void An_install_that_fails_leaves_what_was_there()
    {
        var store = Store();
        Install(store, "1.2.0");
        var next = Read(store, Package.Unsigned(Version("1.3.0")));
        // Revoked between the reading and the installing, so what was written is refused when it's read back.
        revoked.Add(next.ManifestHash);

        FluentActions.Invoking(() => store.Install(next)).Should().Throw<PackageStoreException>().WithMessage("*revoked*");

        store.Installed.Single().Version.Should().Be("1.2.0");
        Files().Should().Equal("local.themes/1.2.0/package.json", "local.themes/1.2.0/themes/dark.json", "local.themes/installed.json");
    }

    // ── Links ──

    public static bool CanCreateSymbolicLinks => SymbolicLinks.RunTests;

    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    [InlineData("local.themes")]
    [InlineData("local.themes/1.2.0")]
    [InlineData("local.themes/1.2.0/themes")]
    [InlineData("local.themes/1.2.0/themes/dark.json")]
    [InlineData("local.themes/1.2.0/package.json")]
    [InlineData("local.themes/installed.json")]
    public void Nothing_is_reached_through_a_link(string linked)
    {
        Install(Store());
        var path = Path.Join(Folder, linked);
        var elsewhere = Path.Join(root, "elsewhere");
        if (File.Exists(path)) { File.Move(path, elsewhere); File.CreateSymbolicLink(path, elsewhere); }
        else { Directory.Move(path, elsewhere); Directory.CreateSymbolicLink(path, elsewhere); }

        var store = Store();
        store.Usable.Should().BeEmpty();
        // Neither taking it out nor cleaning up follows one.
        try { store.Uninstall("local.themes"); }
        catch (PackageStoreException) { }
        _ = Store().Installed;
        (File.Exists(elsewhere) || Directory.EnumerateFiles(elsewhere, "*", SearchOption.AllDirectories).Any()).Should().BeTrue();
    }

    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public void A_packages_folder_that_is_a_link_is_refused()
    {
        Install(Store());
        Directory.Move(Folder, Path.Join(root, "elsewhere"));
        Directory.CreateSymbolicLink(Folder, Path.Join(root, "elsewhere"));

        var store = Store();
        store.Installed.Should().BeEmpty();
        FluentActions.Invoking(() => Install(store)).Should().Throw<PackageStoreException>().WithMessage("*is a link*");
    }

    // ── Revocation ──

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_package_revoked_while_HexIDE_runs_is_withdrawn(bool signed)
    {
        var store = Store();
        store.Install(Read(store, signed ? Package.Signed(Chain) : Package.Unsigned()));
        Install(store, id: "local.other");
        var id = signed ? "acme.themes" : "local.themes";
        var changed = 0;
        store.Changed += () => changed++;

        store.ApplyRevocations().Should().BeEmpty();
        changed.Should().Be(0);
        revoked.Add(signed ? "acme" : store.Installed.Single(each => each.Id == id).Package!.ManifestHash);

        store.ApplyRevocations().Should().ContainSingle().Which.Id.Should().Be(id);
        changed.Should().Be(1);
        store.Usable.Should().ContainSingle().Which.Manifest.Id.Should().Be("local.other");
        store.Installed.Single(each => each.Id == id).Problem.Should().Contain("revoked");
        store.ApplyRevocations().Should().BeEmpty();
        Store().Installed.Single(each => each.Id == id).Problem.Should().Contain("revoked");
    }

    // The list came between the last read and the install, so the install is what found it out.
    [Fact]
    public void A_package_found_revoked_while_another_version_fails_to_install_is_still_reported()
    {
        var store = Store();
        var first = Install(store);
        var next = Read(store, Package.Unsigned(Version("1.3.0")));
        var changed = 0;
        store.Changed += () => changed++;
        revoked.UnionWith([first.ManifestHash, next.ManifestHash]);

        FluentActions.Invoking(() => store.Install(next)).Should().Throw<PackageStoreException>();

        changed.Should().Be(1);
        store.Usable.Should().BeEmpty();
        store.ApplyRevocations().Should().ContainSingle().Which.Package!.ManifestHash.Should().Be(first.ManifestHash);
        store.ApplyRevocations().Should().BeEmpty();
    }

    [Fact]
    public void A_recovery_start_uses_no_package_and_can_take_one_out()
    {
        Install(Store());
        Static.IsRecoveryMode = true;

        var store = Store();
        store.Usable.Should().BeEmpty();
        store.Installed.Should().ContainSingle();
        store.Uninstall("local.themes");
        store.Installed.Should().BeEmpty();
    }

    // One list and one check serve add-ins and packages, so somebody with packages and no add-ins is checked for too.
    [Fact]
    public void The_registrys_check_runs_for_packages_alone_and_withdraws_what_it_revokes()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var fetches = 0;
        var hash = "";
        var revocations = new RevocationStore(PackageCrypto.ExportPublicKey(key), root, (_, _) =>
        {
            fetches++;
            var list = Encoding.UTF8.GetBytes($$$"""{"schema":1,"issuedUtc":"2099-01-01T00:00:00Z","revoked":{"manifestHashes":["{{{hash}}}"],"publisherIds":[],"intermediateIds":[],"keyFingerprints":[]}}""");
            return (list, PackageCrypto.Sign(key, list));
        }) { Clock = () => new DateTimeOffset(2099, 1, 2, 0, 0, 0, TimeSpan.Zero) };
        var store = new PackageStore(Folder, Chain.RootKey, null, new Version(1, 0, 0, 0), (manifest, _) => revocations.IsRevoked(manifest, null, null, false, null, null));
        var settings = Substitute.For<ISettingsService>();
        settings.RevocationListUrl.Returns("https://example.invalid/list");
        AddinRegistry Registry() => new(Substitute.For<IPackageVerifier>(), settings, Substitute.For<IDeveloperModeService>(), Substitute.For<IWindowManager>(),
            Substitute.For<ILocalizationService>(), new ConsentStore(Path.Join(root, "consent.json")), revocations, Path.Join(root, "state.json"),
            Path.Join(root, "addins"), store);

        using (var registry = Registry())
        {
            registry.LoadAll(Substitute.For<IHexIdeHost>());
            fetches.Should().Be(0, "nothing is installed to ask about");
            registry.StartRevocationChecks();
            registry.ChecksRevocations.Should().BeFalse();
            hash = Install(store).ManifestHash;
            registry.ChecksRevocations.Should().BeTrue("a package has come since");
        }

        using (var registry = Registry())
        {
            registry.LoadAll(Substitute.For<IHexIdeHost>());
            fetches.Should().Be(1);
            store.Usable.Should().BeEmpty();
            store.Installed.Single().Problem.Should().Contain("revoked");
        }
    }
}
