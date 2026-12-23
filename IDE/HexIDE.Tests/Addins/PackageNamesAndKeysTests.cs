using System.Security.Cryptography;
using System.Text.Json;
using HexIDE.AddinPacker;
using HexIDE.Addins;

namespace HexIDE.Tests.Addins;

/// <summary>#314: verification takes a package's names and keys exactly as they are, and never folds two into one.</summary>
public sealed class PackageNamesAndKeysTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hexide-names-" + Guid.NewGuid().ToString("N"));
    private readonly string _trust;
    private readonly string _src;
    private readonly string _pkg;
    private readonly string _rootPub;
    private readonly string _firstPartyPub;

    public PackageNamesAndKeysTests()
    {
        _trust = Path.Combine(_root, "trust");
        _src = Path.Combine(_root, "src");
        _pkg = Path.Combine(_root, "pkg");
        PackageSigner.GenerateDevTrust(_trust);
        _rootPub = ReadTrust("hexide-root.pub");
        _firstPartyPub = ReadTrust("hexide-firstparty.pub");
        Directory.CreateDirectory(Path.Combine(_src, "sub"));
        File.WriteAllBytes(Path.Combine(_src, "MyAddin.dll"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(_src, "LIBFOO.so"), [4, 5, 6]);
        File.WriteAllBytes(Path.Combine(_src, "sub", "Helper.dll"), [7, 8, 9]);
        Pack("LIBFOO.so", "sub/Helper.dll");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    public static bool IsLinux => OperatingSystem.IsLinux();

    private string ReadTrust(string name) => File.ReadAllText(Path.Combine(_trust, name)).Trim();

    private PackageVerificationResult Verify() => PackageVerification.Verify(_pkg, _rootPub, _firstPartyPub);

    private void Pack(params string[] include) => PackageSigner.Pack(new PackRequest
    {
        SrcDir = _src, OutDir = _pkg, Id = "com.test.names", Title = "Names", Version = "1.0.0", Author = "Tester",
        Entry = "MyAddin.dll", TrustDir = _trust, Include = [.. include],
    });

    private void ReSign(Func<AddinManifest, AddinManifest> change)
    {
        var path = Path.Combine(_pkg, "addin.json");
        var manifest = JsonSerializer.Deserialize(File.ReadAllBytes(path), AddinJsonContext.Default.AddinManifest)!;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(change(manifest), AddinJsonContext.Default.AddinManifest);
        File.WriteAllBytes(path, bytes);
        using var key = PackageCrypto.ImportPrivateKey(ReadTrust("firstparty.key"));
        File.WriteAllText(Path.Combine(_pkg, "addin.sig"), PackageCrypto.Sign(key, bytes));
    }

    private void Rename(string from, string to) =>
        ReSign(m => m with { Files = [.. m.Files.Select(f => f.Path == from ? f with { Path = to } : f)] });

    [Fact]
    public void The_packers_own_package_verifies() => Verify().IsVerified.Should().BeTrue(Verify().Error ?? "");

    // The attack: native probing finds a library by its file name, so the smuggled one is what a P/Invoke would load.
    [Theory(Skip = "Two names that differ only by case need a case-sensitive disk.", SkipUnless = nameof(IsLinux))]
    [InlineData("libfoo.so")]
    [InlineData("SUB/Helper.dll")]
    [InlineData("ADDIN.SIG")]
    [InlineData("sub\\Helper.dll")]
    public void An_unlisted_file_that_folds_onto_a_known_name_is_refused(string smuggled)
    {
        var path = Path.Combine(_pkg, smuggled);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [6, 6, 6]);

        var r = Verify();

        r.Verdict.Should().Be(PackageVerdict.Untrusted);
        r.Error.Should().Be($"unlisted file in package: {smuggled}");
    }

    [Theory]
    [InlineData("LIBFOO.so", "libfoo.so")]
    [InlineData("LIBFOO.so", "myaddin.dll")]
    [InlineData("LIBFOO.so", "Addin.json")]
    public void A_listed_name_in_another_case_is_refused_on_every_system(string listed, string renamed)
    {
        Rename(listed, renamed);

        Verify().Verdict.Should().Be(PackageVerdict.Untrusted);
    }

    [Fact]
    public void Two_listed_names_that_differ_only_by_case_are_refused()
    {
        ReSign(m => m with { Files = [.. m.Files, m.Files.Single(f => f.Path == "LIBFOO.so") with { Path = "libfoo.so" }] });

        Verify().Error.Should().Be("file names differ only by case: LIBFOO.so and libfoo.so");
    }

    [Theory]
    [InlineData("sub\\Helper.dll")]
    [InlineData("./sub/Helper.dll")]
    [InlineData("sub//Helper.dll")]
    [InlineData("sub/./Helper.dll")]
    [InlineData("sub/Helper.dll:stream")]
    public void A_listed_name_that_is_not_plain_is_refused(string name)
    {
        Rename("sub/Helper.dll", name);

        Verify().Error.Should().StartWith("file path in manifest isn't in its plain form");
    }

    [Fact]
    public void An_entry_in_another_case_than_its_listing_is_refused()
    {
        ReSign(m => m with { Entry = "myaddin.dll" });

        Verify().Error.Should().Contain("entry assembly is not in the manifest file list");
    }

    [Fact]
    public void A_logo_in_another_case_than_its_listing_is_dropped()
    {
        ReSign(m => m with { LogoPath = "libfoo.so" });
        Verify().LogoPath.Should().BeNull();

        ReSign(m => m with { LogoPath = "LIBFOO.so" });
        Verify().LogoPath.Should().Be("LIBFOO.so");
    }

    [Theory]
    [InlineData("libfoo.so")]
    [InlineData("SUB/Other.dll")]
    [InlineData("Addin.json")]
    public void The_packer_refuses_names_that_differ_only_by_case(string second)
    {
        var source = Path.Combine(_src, second);
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        File.WriteAllBytes(source, [1]);
        var before = File.ReadAllBytes(Path.Combine(_pkg, "addin.json"));

        var pack = () => Pack("LIBFOO.so", "sub/Helper.dll", second);

        pack.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("differ only by case");
        File.ReadAllBytes(Path.Combine(_pkg, "addin.json")).Should().Equal(before, "the earlier package stays");
    }

    // ── Keys ──────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void A_key_on_another_curve_is_refused()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var key = Convert.ToBase64String(p384.ExportSubjectPublicKeyInfo());

        ((Action)(() => PackageCrypto.ImportPublicKey(key))).Should().Throw<CryptographicException>();
        ((Action)(() => PackageCrypto.KeyFingerprint(key))).Should().Throw<CryptographicException>();
    }

    [Fact]
    public void A_key_with_bytes_after_it_is_refused()
    {
        var key = Convert.ToBase64String([.. Convert.FromBase64String(_rootPub), 0]);

        ((Action)(() => PackageCrypto.ImportPublicKey(key))).Should().Throw<CryptographicException>();
        ((Action)(() => PackageCrypto.KeyFingerprint(key))).Should().Throw<CryptographicException>();
    }

    // A correctly signed chain, so only the publisher key's own form can refuse it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_signed_record_naming_a_key_in_the_wrong_form_is_refused(bool otherCurve)
    {
        using var publisher = ECDsa.Create(otherCurve ? ECCurve.NamedCurves.nistP384 : ECCurve.NamedCurves.nistP256);
        var spki = publisher.ExportSubjectPublicKeyInfo();
        var recordPath = Path.Combine(_pkg, "publisher.json");
        var record = JsonSerializer.Deserialize(File.ReadAllBytes(recordPath), AddinJsonContext.Default.PublisherRecord)!
            with { PublicKey = Convert.ToBase64String(otherCurve ? spki : [.. spki, 0]) };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(record, AddinJsonContext.Default.PublisherRecord);
        File.WriteAllBytes(recordPath, bytes);
        using (var intermediate = PackageCrypto.ImportPrivateKey(ReadTrust("intermediate.key")))
            File.WriteAllText(Path.Combine(_pkg, "publisher.sig"), PackageCrypto.Sign(intermediate, bytes));
        File.WriteAllText(Path.Combine(_pkg, "addin.sig"), PackageCrypto.Sign(publisher, File.ReadAllBytes(Path.Combine(_pkg, "addin.json"))));

        var r = Verify();

        r.Verdict.Should().Be(PackageVerdict.Untrusted);
        r.Error.Should().StartWith("publisher key error");
    }

    [Fact]
    public void One_key_has_one_fingerprint_and_one_identity_however_it_is_written()
    {
        var wrapped = _firstPartyPub.Insert(20, "\n").Insert(50, " ");

        PackageCrypto.KeyFingerprint(wrapped).Should().Be(PackageCrypto.KeyFingerprint(_firstPartyPub));
        PackageVerification.Verify(_pkg, _rootPub, wrapped).IsFirstParty.Should().BeTrue();
        PackageVerification.Verify(_pkg, _rootPub, _rootPub).IsFirstParty.Should().BeFalse();
        PackageVerification.Verify(_pkg, _rootPub, "not a key").IsFirstParty.Should().BeFalse();
    }

    // ── The embedded trust files ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Every_embedded_trust_file_is_read_by_its_whole_name_and_no_other_exists()
    {
        string[] files = ["hexide-root.pub", "hexide-firstparty.pub", "revocations.json", "revocations.sig"];

        typeof(TrustAnchors).Assembly.GetManifestResourceNames()
            .Where(name => files.Any(file => name.EndsWith(file, StringComparison.OrdinalIgnoreCase))
                || name.StartsWith(TrustResources.Prefix, StringComparison.OrdinalIgnoreCase))
            .Should().BeEquivalentTo(files.Select(file => TrustResources.Prefix + file));
        files.Should().AllSatisfy(file => TrustResources.ReadBytes(file).Should().NotBeNullOrEmpty());
        TrustResources.ReadBytes("root.pub").Should().BeNull("the end of a name isn't enough");
    }
}
