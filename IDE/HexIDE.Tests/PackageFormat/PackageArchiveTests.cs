using System.Text;
using HexIDE.Addins;
using HexIDE.PackageFormat;

namespace HexIDE.Tests.PackageFormat;

/// <summary>
/// What a <c>.hexpkg</c> must be for HexIDE to take it (#1208, the package format's A1 and A8). A package is a file from anyone, so
/// each case here is an archive somebody could send.
/// </summary>
public class PackageArchiveTests
{
    private static readonly Version Running = new(1, 0, 0, 0);
    private static readonly TestChain Chain = new();

    private static VerifiedPackage Read(IEnumerable<RawEntry> entries, PackageLimits? limits = null, string? root = null, string? firstParty = null)
    {
        using var archive = RawZip.Write(entries);
        return PackageArchive.Read(archive, root ?? Chain.RootKey, firstParty, Running, (_, _) => null, limits);
    }

    private static PackageRefusedException Refused(IEnumerable<RawEntry> entries, string why, PackageLimits? limits = null, string? root = null) =>
        FluentActions.Invoking(() => Read(entries, limits, root)).Should().Throw<PackageRefusedException>().WithMessage($"*{why}*").Which;

    [Fact]
    public void An_unsigned_package_is_read_with_the_bytes_that_were_checked()
    {
        var package = Read(Package.Unsigned());

        package.Chain.Should().BeNull();
        package.Manifest.Id.Should().Be("local.themes");
        package.Manifest.Title.Should().Be("Acme's themes");
        package.Manifest.Contributions.Should().Equal(new PackageContribution("c0", PackageContributionKind.Theme, "themes/dark.json"));
        package.Files.Should().ContainSingle().Which.Key.Should().Be("themes/dark.json");
        package.Files["themes/dark.json"].Should().Equal(Package.Dark);
        package.ManifestHash.Should().Be(PackageCrypto.Sha256Hex(Package.Manifest()));
        package.Envelope.Keys.Should().Equal("package.json");
    }

    [Fact]
    public void A_signed_package_is_read_with_who_signed_it()
    {
        var package = Read(Package.Signed(Chain));

        package.Chain.Should().NotBeNull();
        package.Chain!.Publisher.Should().Be(new TrustLink("Acme", "acme", PackageCrypto.KeyFingerprint(Chain.PublisherKey)));
        package.Chain.BuildHash.Should().Be(package.ManifestHash);
        package.Chain.IsFirstParty.Should().BeFalse();
        package.Envelope.Keys.Should().BeEquivalentTo([.. PackageEnvelope.FileNames, PackageEnvelope.Root]);
    }

    // Any system's archiver may add an entry for a folder, and it says nothing the files don't.
    [Fact]
    public void A_folder_that_holds_a_listed_file_may_have_an_entry() =>
        Read([.. Package.Unsigned(), new RawEntry("themes/", []) { Method = 0, Attributes = 0x41EDu << 16 }]).Files.Should().ContainSingle();

    [Fact]
    public void An_archive_made_with_no_Unix_modes_is_read() =>
        Read(Package.Unsigned().Select(entry => entry with { Attributes = 0x20 })).Files.Should().ContainSingle();

    // Only what the archive's own list says is used, so a header beside the data can't say something else (A1).
    [Fact]
    public void The_name_beside_an_entrys_data_counts_for_nothing() =>
        Read(Package.Unsigned().Select(entry => entry with { LocalName = "other.txt" })).Files.Keys.Should().Equal("themes/dark.json");

    public static TheoryData<string, string> Names() => new()
    {
        { "/themes/dark.json", "has an empty part" },
        { "themes//dark.json", "has an empty part" },
        { "../dark.json", "ends in a dot or a space" },
        { "themes/../../dark.json", "ends in a dot or a space" },
        { "themes/./dark.json", "ends in a dot or a space" },
        { "themes/dark.json.", "ends in a dot or a space" },
        { "themes/dark.json ", "ends in a dot or a space" },
        { "themes /dark.json", "ends in a dot or a space" },
        { @"themes\dark.json", @"holds '\'" },
        { "C:dark.json", "holds ':'" },
        { "dark.json:stream", "holds ':'" },
        { "dark?.json", "holds '?'" },
        { "themes/nul.json", "Windows keeps for a device" },
        { "COM1/dark.json", "Windows keeps for a device" },
        { "PACKAG~1.JSO", "another file's short name" },
        { "themes/DARK~12.json", "another file's short name" },
        { "THEMES~1/dark.json", "another file's short name" },
        { "package.sig/dark.json", "in a folder named 'package.sig'" },
        { "Publisher.json/dark.json", "in a folder named 'Publisher.json'" },
        { "themes/d\u0430rk.json", "outside ASCII" },
        { "themes/dark\u202Enosj", "outside ASCII" },
        { "themes/dark\u0007.json", "outside ASCII" },
        { new string('a', 241), "241 characters long" },
        { string.Join('/', Enumerable.Repeat("a", 33)), "33 levels deep" },
    };

    [Theory]
    [MemberData(nameof(Names))]
    public void A_name_that_isnt_one_file_everywhere_is_refused_in_the_archive_and_in_the_manifest(string name, string why)
    {
        Refused([.. Package.Unsigned(), new RawEntry(name, [1])], why);
        Refused(Package.Unsigned(Package.Manifest(files: [("themes/dark.json", Package.Dark), (name, [1])])), why);
    }

    public static TheoryData<string, string, string> Pairs() => new()
    {
        { "themes/dark.json", "themes/dark.json", "clashes with 'themes/dark.json'" },
        { "themes/dark.json", "themes/DARK.json", "clashes with 'themes/dark.json'" },
        { "themes", "themes/dark.json", "clashes with 'themes'" },
        { "themes/dark.json", "Themes", "clashes with 'themes/dark.json'" },
        { "themes/dark.json", "Themes/light.json", "clashes with 'themes/dark.json'" },
    };

    // One file on one disk and two on another, or a file where a folder is needed (A8, point 7).
    [Theory]
    [MemberData(nameof(Pairs))]
    public void Two_names_that_clash_on_some_disk_are_refused(string first, string second, string why)
    {
        Refused([new RawEntry("package.json", Package.Manifest()), new RawEntry(first, [1]), new RawEntry(second, [2])], why);
        Refused([new RawEntry("package.json", Package.Manifest(files: [(first, [1]), (second, [2])]))], why);
    }

    [Theory]
    [InlineData(0xA1FFu)] // a symbolic link
    [InlineData(0x2180u)] // a character device
    [InlineData(0x6180u)] // a block device
    [InlineData(0x1180u)] // a named pipe
    [InlineData(0xC180u)] // a socket
    [InlineData(0x41EDu)] // a folder, named as a file
    public void An_entry_that_isnt_a_plain_file_is_refused(uint mode) =>
        Refused([.. Package.Unsigned(), new RawEntry("themes/other.json", "/etc/passwd"u8.ToArray()) { Attributes = mode << 16 }], "is a link, a device or another special file");

    [Fact]
    public void An_encrypted_entry_is_refused() =>
        Refused([Package.Unsigned()[0], new RawEntry("themes/dark.json", Package.Dark) { Flags = 1 }], "is encrypted");

    [Theory]
    [InlineData(9)] // Deflate64, which .NET would read
    [InlineData(12)]
    [InlineData(93)]
    public void A_compression_other_than_the_two_allowed_is_refused(int method) =>
        Refused([Package.Unsigned()[0], new RawEntry("themes/dark.json", Package.Dark) { Method = (ushort)method }], "compressed in a way a package may not use");

    [Fact]
    public void A_stored_entry_is_read() =>
        Read(Package.Unsigned().Select(entry => entry with { Method = 0 })).Files["themes/dark.json"].Should().Equal(Package.Dark);

    [Fact]
    public void A_file_the_manifest_doesnt_list_is_refused() =>
        Refused([.. Package.Unsigned(), new RawEntry("bin/tool.exe", [1])], "'bin/tool.exe', which its manifest doesn't list");

    [Fact]
    public void A_file_listed_in_another_case_isnt_the_one_listed() =>
        Refused(Package.Unsigned(null, new RawEntry("themes/Dark.json", Package.Dark)), "'themes/Dark.json', which its manifest doesn't list");

    [Fact]
    public void A_folder_with_nothing_listed_in_it_is_refused() =>
        Refused([.. Package.Unsigned(), new RawEntry("bin/", []) { Method = 0, Attributes = 0x41EDu << 16 }], "the folder 'bin/', which has nothing its manifest lists");

    [Fact]
    public void A_folder_with_contents_of_its_own_is_refused() =>
        Refused([.. Package.Unsigned(), new RawEntry("themes/", [1, 2]) { Method = 0, Attributes = 0x41EDu << 16 }], "has contents of its own");

    [Fact]
    public void A_listed_file_that_isnt_there_is_refused() =>
        Refused([Package.Unsigned()[0]], "lists 'themes/dark.json', which it doesn't hold");

    [Fact]
    public void A_file_that_isnt_the_one_listed_is_refused() =>
        Refused(Package.Unsigned(null, new RawEntry("themes/dark.json", [.. Package.Dark, 32])), "'themes/dark.json' isn't the file its manifest lists");

    [Fact]
    public void An_archive_with_no_manifest_is_refused() =>
        Refused([new RawEntry("themes/dark.json", Package.Dark)], "it has no package.json");

    [Theory]
    [InlineData("Package.json")]
    [InlineData("PUBLISHER.SIG")]
    [InlineData("Root.pub")]
    public void An_envelope_file_spelled_another_way_is_refused(string name) =>
        Refused([.. Package.Unsigned().Where(entry => !string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase)), new RawEntry(name, [1])], "must be spelled in lower case");

    [Fact]
    public void What_isnt_an_archive_is_refused()
    {
        var notOne = new MemoryStream("Not a ZIP archive, whatever it's called"u8.ToArray());

        FluentActions.Invoking(() => PackageArchive.Read(notOne, Chain.RootKey, null, Running, (_, _) => null)).Should().Throw<PackageRefusedException>().WithMessage("*can't be read as a ZIP archive*");
    }

    // Wherever it's cut short, and whichever single byte is changed, it's refused as a package or read as the same one. Nothing else
    // may come out of the reader.
    [Fact]
    public void A_damaged_archive_is_refused_or_changes_nothing()
    {
        var whole = RawZip.Write(Package.Signed(Chain)).ToArray();
        Outcome(whole).Should().BeTrue();
        for (var length = 0; length < whole.Length; length += 7)
            Outcome(whole[..length]).Should().BeFalse("it's cut at {0}", length);
        for (var at = 0; at < whole.Length; at += 3)
        {
            var changed = whole.ToArray();
            changed[at] ^= 0x41;
            Outcome(changed);
        }

        static bool Outcome(byte[] bytes)
        {
            try
            {
                var package = PackageArchive.Read(new MemoryStream(bytes), Chain.RootKey, null, Running, (_, _) => null);
                package.Files["themes/dark.json"].Should().Equal(Package.Dark);
                package.Manifest.Id.Should().Be("acme.themes");
                package.Chain.Should().NotBeNull();
                return true;
            }
            catch (PackageRefusedException)
            {
                return false;
            }
        }
    }

    [Theory]
    [InlineData(10u)]
    [InlineData(1000u)]
    public void An_entry_that_lies_about_its_size_is_refused(uint says)
    {
        var refusal = FluentActions.Invoking(() => Read(Package.Unsigned(null, new RawEntry("themes/dark.json", Package.Dark) { SaysLength = says })))
            .Should().Throw<PackageRefusedException>().Which;
        // Either .NET's reader finds the lie or this one does.
        (refusal.Message.Contains("isn't the size the archive says") || refusal.Message.Contains("can't be read as a ZIP archive") || refusal.Message.Contains("isn't the file its manifest lists"))
            .Should().BeTrue(refusal.Message);
    }

    private static readonly byte[] Noise = Enumerable.Range(0, 5000).Select(i => (byte)(i * 7919 >> 3)).ToArray();

    [Fact]
    public void An_entry_that_expands_too_far_is_refused_before_it_does()
    {
        var zeros = new byte[8 * 1024 * 1024];

        Refused(Package.Unsigned(Package.Manifest(files: [("themes/dark.json", zeros)]), new RawEntry("themes/dark.json", zeros)), "expands to more than 100 times its size");
    }

    [Fact]
    public void A_package_that_expands_too_far_in_all_is_refused()
    {
        (string, byte[])[] files = [.. Enumerable.Range(0, 5).Select(i => ($"themes/t{i}.json", Noise))];

        Refused([new RawEntry("package.json", Package.Manifest(files: files)), .. files.Select(file => new RawEntry(file.Item1, file.Item2) { Method = 0 })],
            "expands to more than 20,000 bytes in all", new PackageLimits { ExpandedBytes = 20_000 });
    }

    [Fact]
    public void An_envelope_file_over_its_limit_is_refused() =>
        Refused(Package.Unsigned(), "'package.json' expands to more than 100 bytes", new PackageLimits { EnvelopeFileBytes = 100 });

    // Thousands of entries could be expanded from the same bytes, so a small archive would take hours to read.
    [Fact]
    public void Entries_that_share_their_bytes_are_refused() =>
        Refused([new RawEntry("package.json", Package.Manifest(files: [("themes/a.json", Noise), ("themes/b.json", Noise)])),
            new RawEntry("themes/a.json", Noise), new RawEntry("themes/b.json", Noise) { DataOf = "themes/a.json" }], "more room than the archive has");

    [Fact]
    public void An_entry_padded_to_more_than_it_holds_is_refused() =>
        // 2,000 empty blocks before the one that ends the stream.
        Refused(Package.Unsigned(files: new RawEntry("themes/dark.json", [.. Enumerable.Repeat(new byte[] { 0, 0, 0, 0xFF, 0xFF }, 2000).SelectMany(b => b), 3, 0])
            { Method = 8, Raw = true, SaysLength = 0 }), "takes more room than what it holds");

    [Fact]
    public void Names_that_only_look_like_short_ones_are_taken() =>
        Read([new RawEntry("package.json", Package.Manifest(files: [("themes/dark~.json", Noise), ("themes/a~b.json", Noise), ("~themes/1.json", Noise)])),
            new RawEntry("themes/dark~.json", Noise), new RawEntry("themes/a~b.json", Noise), new RawEntry("~themes/1.json", Noise)]).Files.Should().HaveCount(3);

    // Asked once it's known who signed it, and before anything it installs is expanded.
    [Fact]
    public void A_revoked_package_is_refused_before_its_files_are_read()
    {
        var asked = new List<(string Hash, string? Publisher)>();
        using var archive = RawZip.Write(Package.Signed(Chain).Select(entry => entry.Name == "themes/dark.json" ? entry with { Content = [1] } : entry));

        FluentActions.Invoking(() => PackageArchive.Read(archive, Chain.RootKey, null, Running, (hash, chain) =>
        {
            asked.Add((hash, chain?.Publisher.Id));
            return "its publisher's key was stolen";
        })).Should().Throw<PackageRefusedException>().WithMessage("*revoked: its publisher's key was stolen*");
        asked.Should().Equal((PackageCrypto.Sha256Hex(Package.Manifest("acme.themes", "acme")), "acme"));
    }

    [Fact]
    public void An_unsigned_package_can_be_revoked_too()
    {
        using var archive = RawZip.Write(Package.Unsigned());
        FluentActions.Invoking(() => PackageArchive.Read(archive, "", null, Running, (hash, chain) =>
            chain is null && hash == PackageCrypto.Sha256Hex(Package.Manifest()) ? "why" : null)).Should().Throw<PackageRefusedException>().WithMessage("*revoked: why*");
    }

    // No signature covers root.pub, and nothing lists it, so it can't be a place for anything else.
    [Fact]
    public void A_root_key_file_that_isnt_the_roots_is_refused()
    {
        Refused(Package.Signed(Chain, change: envelope => envelope["root.pub"] = [.. "MZ"u8, .. Noise]), "its root.pub isn't the root that signed it");
        Refused(Package.Signed(Chain, change: envelope => envelope["root.pub"] = Encoding.ASCII.GetBytes(new TestChain().RootKey)), "its root.pub isn't the root that signed it");
    }

    [Fact]
    public void A_folder_entry_that_is_a_link_is_refused() =>
        Refused([.. Package.Unsigned(), new RawEntry("themes/", []) { Method = 0, Attributes = 0xA1FFu << 16 }], "is a link, a device or another special file");

    [Fact]
    public void Two_entries_for_one_folder_are_refused() =>
        Refused([.. Package.Unsigned(), new RawEntry("themes/", []) { Method = 0, Attributes = 0x41EDu << 16 },
            new RawEntry("Themes/", []) { Method = 0, Attributes = 0x41EDu << 16 }], "'Themes/' as a folder, and another entry of that name");

    [Fact]
    public void A_folder_named_as_a_file_is_refused() =>
        Refused([.. Package.Unsigned(), new RawEntry("Themes/Dark.json/", []) { Method = 0, Attributes = 0x41EDu << 16 }], "'Themes/Dark.json' as a file and as a folder");

    [Fact]
    public void Too_many_entries_are_refused() =>
        Refused([.. Package.Unsigned(), .. Enumerable.Range(0, 9).Select(i => new RawEntry($"f{i}", [1]))], "it has more than 10 entries", new PackageLimits { Entries = 10 });

    // The archive is read 80 KB at a time to count them, and the first entry's header may begin in one part and end in the next.
    [Theory]
    [InlineData(-5)]
    [InlineData(-4)]
    [InlineData(-3)]
    [InlineData(-2)]
    [InlineData(-1)]
    [InlineData(0)]
    public void As_many_entries_as_are_allowed_are_read_and_one_more_isnt(int fromTheNextPart)
    {
        const int part = 81_920, tried = 80_000;
        using var archive = RawZip.Write(Holding(tried));
        var header = archive.ToArray().AsSpan().IndexOf("PK\x01\x02"u8);
        var entries = Holding(tried + part + fromTheNextPart - header);

        Read(entries, new PackageLimits { Entries = 2 }).Files.Should().ContainSingle();
        Refused(entries, "it has more than 1 entries", new PackageLimits { Entries = 1 });

        static RawEntry[] Holding(int size) => [new(PackageEnvelope.Manifest, Package.Manifest(files: ("themes/dark.json", new byte[size]))) { Method = 0 },
            new("themes/dark.json", new byte[size]) { Method = 0 }];
    }

    [Fact]
    public void An_archive_over_its_limit_is_refused_unread() =>
        Refused(Package.Unsigned(), "and the most is 50", new PackageLimits { ArchiveBytes = 50 });

    // One key signs both kinds, and their manifests are much alike. An add-in's signature is made this way, so it's none of a
    // package's (A8, point 16). PackageVerificationTests has the other way round.
    [Fact]
    public void A_manifest_signed_as_an_add_ins_is_refused_for_its_signature() =>
        Refused(Package.Signed(Chain, bare: true), "its signature doesn't hold: package signature invalid");

    [Fact]
    public void An_unsigned_package_cant_name_a_publisher() =>
        Refused(Package.Unsigned(Package.Manifest(publisherId: "acme")), "it names a publisher, and nobody has signed it");

    [Theory]
    [InlineData("acme.themes")]
    [InlineData("local")]
    [InlineData("hexide.themes")]
    public void An_unsigned_packages_id_begins_with_local(string id) =>
        Refused(Package.Unsigned(Package.Manifest(id)), "an unsigned package's id begins with local.");

    // A signed package with part of its signature taken away isn't an unsigned one (A8, point 4).
    [Theory]
    [InlineData("package.sig")]
    [InlineData("publisher.json")]
    [InlineData("publisher.sig")]
    [InlineData("intermediate.json")]
    [InlineData("intermediate.sig")]
    [InlineData("root.pub")]
    public void Part_of_a_signature_is_no_signature(string missing) =>
        Refused(Package.Signed(Chain, change: envelope => envelope.Remove(missing)), $"part of its signature is missing: {missing}");

    [Fact]
    public void A_signed_package_with_all_of_its_signature_taken_away_isnt_an_unsigned_one()
    {
        Refused(Package.Signed(Chain).Where(entry => entry.Name is "package.json" or "themes/dark.json"), "it names a publisher, and nobody has signed it");
        // Not even when its own maker left the publisher out.
        Refused(Package.Unsigned(Package.Manifest("acme.themes")), "an unsigned package's id begins with local.");
    }

    [Fact]
    public void An_unsigned_package_with_one_envelope_file_added_is_refused() =>
        Refused([.. Package.Unsigned(), new RawEntry("root.pub", Encoding.ASCII.GetBytes(Chain.RootKey))], "part of its signature is missing: package.sig");

    [Fact]
    public void A_manifest_changed_after_it_was_signed_is_refused() =>
        Refused(Package.Signed(Chain, change: envelope => envelope["package.json"] = Package.Manifest("acme.themes", "acme", manifest => manifest["title"] = "Another")),
            "its signature doesn't hold: package signature invalid");

    [Theory]
    [InlineData("publisher.json", "publisher signature invalid")]
    [InlineData("intermediate.json", "intermediate signature invalid")]
    public void A_record_changed_after_it_was_signed_is_refused(string file, string why) =>
        Refused(Package.Signed(Chain, change: envelope => envelope[file] = [.. envelope[file], (byte)' ']), why);

    [Fact]
    public void A_package_signed_by_another_publisher_than_it_names_is_refused() =>
        Refused(Package.Signed(Chain, change: envelope =>
        {
            foreach (var (name, bytes) in Chain.Sign(Package.Manifest("acme.themes", "other"))) envelope[name] = bytes;
        }), "manifest publisherId does not match the publisher record");

    [Fact]
    public void A_signed_package_says_who_published_it() =>
        Refused(Package.Signed(Chain, change: envelope =>
        {
            foreach (var (name, bytes) in Chain.Sign(Package.Manifest("acme.themes"))) envelope[name] = bytes;
        }), "its manifest doesn't say by whom");

    [Fact]
    public void A_whole_chain_under_another_root_is_refused_and_the_root_named()
    {
        var other = new TestChain();

        Refused(Package.Signed(other), $"signed under a root this HexIDE doesn't carry, whose key's fingerprint is {PackageCrypto.KeyFingerprint(other.RootKey)}");
        // Its own root key, put in place of the one that signed it, explains nothing.
        Refused(Package.Signed(other, change: envelope => envelope["root.pub"] = Encoding.ASCII.GetBytes(Chain.RootKey)), "intermediate signature invalid");
    }

    [Theory]
    [InlineData("rival.themes")]
    [InlineData("acmes.themes")]
    [InlineData("acme")]
    [InlineData("local.themes")]
    [InlineData("hexide.themes")]
    public void A_signed_packages_id_is_under_a_namespace_issued_to_its_publisher(string id) =>
        Refused(Package.Signed(Chain, id), $"its id is '{id}', which isn't under a namespace issued to acme");

    [Fact]
    public void A_namespace_of_more_than_one_part_counts_in_full()
    {
        var chain = new TestChain { Namespaces = ["acme.labs."] };

        Read(Package.Signed(chain, "acme.labs.themes"), root: chain.RootKey).Manifest.Id.Should().Be("acme.labs.themes");
        Refused(Package.Signed(chain, "acme.themes"), "isn't under a namespace issued to acme", root: chain.RootKey);
    }

    [Fact]
    public void A_record_from_before_namespaces_signs_no_package()
    {
        var chain = new TestChain { Namespaces = null };

        Refused(Package.Signed(chain), "it has to be issued again", root: chain.RootKey);
    }

    // No record can be issued either, whatever it says.
    [Theory]
    [InlineData("hexide.", "hexide.themes")]
    [InlineData("local.", "local.themes")]
    public void A_record_issued_a_reserved_namespace_has_none(string ns, string id)
    {
        var chain = new TestChain { Namespaces = [ns] };

        Refused(Package.Signed(chain, id), "isn't under a namespace issued to acme", root: chain.RootKey);
    }

    [Fact]
    public void HexIDEs_own_ids_go_by_its_key()
    {
        var chain = new TestChain { PublisherId = "hexide", Namespaces = null };

        Read(Package.Signed(chain, "hexide.themes"), root: chain.RootKey, firstParty: chain.PublisherKey).Chain!.IsFirstParty.Should().BeTrue();
        Refused(Package.Signed(chain, "hexide.themes"), "it has to be issued again", root: chain.RootKey);
    }

    [Fact]
    public void A_package_for_a_later_HexIDE_is_refused_as_incompatible_and_a_damaged_one_isnt()
    {
        Refused(Package.Unsigned(Package.Manifest(change: manifest => manifest["minHexideVersion"] = "9.0")), "it needs HexIDE 9.0 or later").IsIncompatible.Should().BeTrue();
        Refused([Package.Unsigned()[0]], "doesn't hold").IsIncompatible.Should().BeFalse();
    }
}
