using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using HexIDE.AddinPacker;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.PackageFormat;

namespace HexIDE.Tests.Addins;

/// <summary>
/// Exercises the pure package-verification pipeline against freshly-signed fixtures. Uses an ephemeral
/// trust chain per test class (via <see cref="PackageSigner"/>) so the tests are independent of the
/// committed dev chain and of the IDE's embedded root.
/// </summary>
public sealed class PackageVerificationTests : IDisposable
{
    private readonly string _root;
    private readonly string _trust;
    private readonly string _pkg;
    private readonly string _rootPub;
    private readonly string _firstPartyPub;

    public PackageVerificationTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "hexide_pkgtest_" + Guid.NewGuid().ToString("N"));
        _trust = Path.Combine(_root, "trust");
        var src = Path.Combine(_root, "src");
        _pkg = Path.Combine(_root, "pkg");
        Directory.CreateDirectory(src);

        PackageSigner.GenerateDevTrust(_trust);
        _rootPub = File.ReadAllText(Path.Combine(_trust, "hexide-root.pub")).Trim();
        _firstPartyPub = File.ReadAllText(Path.Combine(_trust, "hexide-firstparty.pub")).Trim();

        File.WriteAllBytes(Path.Combine(src, "MyAddin.dll"), [1, 2, 3, 4, 5]);
        PackageSigner.Pack(new PackRequest
        {
            SrcDir = src,
            OutDir = _pkg,
            Id = "com.test.addin",
            Title = "Test Addin",
            Version = "1.0.0",
            Author = "Tester",
            Entry = "MyAddin.dll",
            TrustDir = _trust,
        });
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch { /* best-effort cleanup */ }
    }

    [Fact]
    public void Verifies_a_correctly_signed_package()
    {
        var r = PackageVerification.Verify(_pkg, _rootPub);

        r.IsVerified.Should().BeTrue(r.Error ?? "");
        r.Manifest!.Id.Should().Be("com.test.addin");
        r.PublisherDisplayName.Should().Be("HexIDE (First-Party)");
        r.PublisherId.Should().Be("com.hexide.firstparty");
    }

    // The same key signs packages of themes and keymaps, whose manifests are much alike. PackageArchiveTests has the other way round.
    [Fact]
    public void An_addin_manifest_signed_as_a_packages_is_refused_for_its_signature()
    {
        using var key = PackageCrypto.ImportPrivateKey(File.ReadAllText(Path.Combine(_trust, "firstparty.key")).Trim());
        var manifest = File.ReadAllBytes(Path.Combine(_pkg, "addin.json"));
        File.WriteAllText(Path.Combine(_pkg, "addin.sig"), PackageCrypto.Sign(key, PackageEnvelope.SignedBytes(manifest)));

        var result = PackageVerification.Verify(_pkg, _rootPub);

        result.IsVerified.Should().BeFalse();
        result.Error.Should().Be("addin signature invalid");

        // And with the line in the file too, it's no add-in's manifest.
        File.WriteAllBytes(Path.Combine(_pkg, "addin.json"), PackageEnvelope.SignedBytes(manifest));
        PackageVerification.Verify(_pkg, _rootPub).Error.Should().StartWith("addin.json unreadable");
    }

    [Theory]
    [InlineData(2, "[\"project.read\",\"ui.contribute\"]", false)]
    [InlineData(2, "[]", false)]
    [InlineData(1, null, true)]
    [InlineData(0, "[\"project.write\"]", true)]
    public void Verified_declaration_preserves_build_identity_and_legacy_state(int schema, string? declaration, bool legacy)
    {
        ReSignManifest(_pkg, m => m with
        {
            Schema = schema,
            Capabilities = declaration is null ? null : JsonDocument.Parse(declaration).RootElement.Clone(),
        });
        var result = PackageVerification.Verify(_pkg, _rootPub);
        result.IsVerified.Should().BeTrue();

        var snapshot = result.VerifiedDeclaration;
        snapshot.Should().NotBeNull();

        snapshot.Should().BeEquivalentTo(new
        {
            Id = result.Manifest!.Id,
            PublisherId = result.PublisherId,
            ManifestHash = result.ManifestHash,
            IsLegacy = legacy,
            Capabilities = legacy ? Array.Empty<string>() :
                JsonSerializer.Deserialize<string[]>(declaration!)!,
        });
        var list = (System.Collections.Generic.IList<string>)snapshot!.Capabilities;
        list.IsReadOnly.Should().BeTrue();
        Action mutate = () => list.Add("program.run");
        mutate.Should().Throw<NotSupportedException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Failed_verification_does_not_expose_a_verified_declaration(bool incompatible)
    {
        if (incompatible)
            ReSignManifest(_pkg, m => m with { Schema = AddinManifest.CurrentSchema + 1 });
        else
            File.Delete(Path.Combine(_pkg, "addin.sig"));
        var result = PackageVerification.Verify(_pkg, _rootPub);
        result.IsVerified.Should().BeFalse();

        result.VerifiedDeclaration.Should().BeNull();
    }

    [Fact]
    public void Registry_exposes_the_verified_declaration_before_consent()
    {
        var result = PackageVerification.Verify(_pkg, _rootPub);
        var verifier = Substitute.For<IPackageVerifier>();
        verifier.Verify(Arg.Any<string>()).Returns(call => PackageVerification.Verify(call.Arg<string>(), _rootPub));
        using var registry = new AddinRegistry(
            verifier, Substitute.For<ISettingsService>(), Substitute.For<IDeveloperModeService>(),
            Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(),
            new ConsentStore(Path.Combine(_root, "consent.json")),
            new RevocationStore(rootPub: null, Path.Combine(_root, "revocations")),
            Path.Combine(_root, "addins.json"), _root);
        registry.LoadAll(Substitute.For<IHexIdeHost>());

        var info = registry.GetAll().Should().ContainSingle().Which;
        registry.GetStatus(_pkg).Should().Be(AddinStatus.AwaitingConsent);
        info.VerifiedDeclaration.Should().NotBeNull();
        info.VerifiedDeclaration.Should().BeEquivalentTo(result.VerifiedDeclaration);
    }

    [Theory]
    [InlineData(AddinManifest.CurrentSchema + 1, null)]
    [InlineData(1, "999.0")]
    [InlineData(1, "garbage")]
    [InlineData(1, "")]
    public void Incompatible_manifest_is_refused_before_trust(int schema, string? minimum)
    {
        ReSignManifest(_pkg, m => m with { Schema = schema, MinHexideVersion = minimum });
        PackageVerification.Verify(_pkg, _rootPub, _firstPartyPub).Verdict.ToString().Should().Be("Incompatible");
        File.Delete(Path.Combine(_pkg, "addin.sig"));

        var r = PackageVerification.Verify(_pkg, null);

        r.Verdict.ToString().Should().Be("Incompatible");
        r.ManifestHash.Should().NotBeNullOrEmpty();
        r.Error.Should().NotBeNullOrEmpty();
        r.Chain.Should().BeNull();
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "0.0")]
    public void Readable_older_manifests_remain_compatible(int schema, string? minimum)
    {
        ReSignManifest(_pkg, m => m with { Schema = schema, MinHexideVersion = minimum });
        PackageVerification.Verify(_pkg, _rootPub).IsVerified.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Legacy_packages_remain_verifiable_without_a_declaration(int schema)
    {
        ReSignManifest(_pkg, m => m with { Schema = schema, Capabilities = null });

        var result = PackageVerification.Verify(_pkg, _rootPub);

        result.IsVerified.Should().BeTrue();
        result.Manifest!.Schema.Should().Be(schema);
        result.Manifest.Capabilities.Should().BeNull();
    }

    [Fact]
    public void The_running_version_is_an_inclusive_minimum()
    {
        ReSignManifest(_pkg, m => m with { MinHexideVersion = typeof(AddinManifest).Assembly.GetName().Version!.ToString(3) });
        PackageVerification.Verify(_pkg, _rootPub).IsVerified.Should().BeTrue();
    }

    [Fact]
    public void Unknown_manifest_members_are_reportable_and_round_trip()
    {
        var json = File.ReadAllText(Path.Combine(_pkg, "addin.json"));
        json = json.Insert(json.LastIndexOf('}'), ",\"futureCapability\":{\"enabled\":true}");
        var manifest = JsonSerializer.Deserialize(json, AddinJsonContext.Default.AddinManifest)!;
        var roundTrip = JsonSerializer.Serialize(manifest, AddinJsonContext.Default.AddinManifest);
        using var doc = JsonDocument.Parse(roundTrip);
        doc.RootElement.TryGetProperty("futureCapability", out var capability).Should().BeTrue();
        capability.GetProperty("enabled").GetBoolean().Should().BeTrue();
    }

    // Bug-hunt MED: a locked/unreadable envelope file (e.g. antivirus holding a scan lock on first launch) made
    // File.ReadAllText throw IOException, which unwound through IDE startup instead of yielding a clean verdict.
    [WindowsOnlyFact]
    public void Locked_signature_file_yields_Untrusted_not_an_exception()
    {
        // Windows-only: file locks are advisory on Linux (CI), so FileShare.None wouldn't block the read there.
        var sig = Path.Combine(_pkg, "publisher.sig");
        using var hold = new FileStream(sig, FileMode.Open, FileAccess.Read, FileShare.None);

        var r = PackageVerification.Verify(_pkg, _rootPub);   // must not throw — a throw would crash startup

        r.IsVerified.Should().BeFalse();
    }

    [Fact]
    public void Rejects_a_tampered_payload_file()
    {
        File.WriteAllBytes(Path.Combine(_pkg, "MyAddin.dll"), [9, 9, 9]);

        var r = PackageVerification.Verify(_pkg, _rootPub);

        r.IsVerified.Should().BeFalse();
        r.Error.Should().Contain("hash mismatch");
    }

    [Fact]
    public void Rejects_a_tampered_manifest()
    {
        var manifestPath = Path.Combine(_pkg, "addin.json");
        File.WriteAllText(manifestPath, File.ReadAllText(manifestPath) + " ");

        var r = PackageVerification.Verify(_pkg, _rootPub);

        r.IsVerified.Should().BeFalse();
        r.Error.Should().Contain("addin signature invalid");
    }

    [Theory]
    [InlineData("[\"project.read\"]")]
    [InlineData("[\"ui.contribute\"]")]
    [InlineData("[\"ui.contribute\",\"project.read\"]")]
    public void Declaration_bytes_are_signed_and_hashed(string declaration)
    {
        ReSignManifest(_pkg, m => m with
        {
            Capabilities = JsonSerializer.SerializeToElement(new[] { "project.read", "ui.contribute" }),
        });
        var original = PackageVerification.Verify(_pkg, _rootPub);
        original.IsVerified.Should().BeTrue();
        var path = Path.Combine(_pkg, "addin.json");
        var manifest = JsonSerializer.Deserialize(File.ReadAllBytes(path), AddinJsonContext.Default.AddinManifest)!;
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(manifest with
        {
            Capabilities = JsonDocument.Parse(declaration).RootElement.Clone(),
        }, AddinJsonContext.Default.AddinManifest));

        var tampered = PackageVerification.Verify(_pkg, _rootPub);

        tampered.Verdict.Should().Be(PackageVerdict.Untrusted);
        tampered.Error.Should().Be("addin signature invalid");
        tampered.ManifestHash.Should().Be(PackageCrypto.Sha256Hex(File.ReadAllBytes(path)));
        tampered.ManifestHash.Should().NotBe(original.ManifestHash);
        tampered.Chain.Should().BeNull();
        ReSignManifest(_pkg, m => m);
        var resigned = PackageVerification.Verify(_pkg, _rootPub);
        resigned.IsVerified.Should().BeTrue();
        resigned.ManifestHash.Should().Be(tampered.ManifestHash);
        resigned.Manifest!.Capabilities!.Value.EnumerateArray().Select(c => c.GetString())
            .Should().Equal(JsonDocument.Parse(declaration).RootElement.EnumerateArray().Select(c => c.GetString()));
    }

    [Theory]
    [InlineData(2, "[\"project.read\"]", "[\"project.read\",\"project.write\"]")]
    [InlineData(2, "[\"project.read\"]", "[]")]
    [InlineData(2, "[\"project.read\",\"ui.contribute\"]", "[\"ui.contribute\",\"project.read\"]")]
    [InlineData(1, null, "[\"project.read\"]")]
    [InlineData(0, null, "[\"project.read\"]")]
    public async Task Resigned_declarations_require_fresh_consent_for_the_same_identity(
        int schema, string? previousDeclaration, string declaration)
    {
        ReSignManifest(_pkg, m => m with
        {
            Schema = schema,
            Capabilities = previousDeclaration is null ? null : JsonDocument.Parse(previousDeclaration).RootElement.Clone(),
        });
        var previous = PackageVerification.Verify(_pkg, _rootPub);
        previous.IsVerified.Should().BeTrue();
        var consentPath = Path.Combine(_root, "consent.json");
        new ConsentStore(consentPath).Record(previous.Manifest!.Id, previous.PublisherId!,
            previous.ManifestHash!, ConsentDecisions.Allow);

        ReSignManifest(_pkg, m => m with
        {
            Schema = 2,
            Capabilities = JsonDocument.Parse(declaration).RootElement.Clone(),
        });
        var updated = PackageVerification.Verify(_pkg, _rootPub);
        updated.IsVerified.Should().BeTrue();
        updated.Manifest!.Id.Should().Be(previous.Manifest.Id);
        updated.Manifest.Version.Should().Be(previous.Manifest.Version);
        updated.PublisherId.Should().Be(previous.PublisherId);
        updated.ManifestHash.Should().NotBe(previous.ManifestHash);

        var consent = new ConsentStore(consentPath);
        consent.GetDecision(previous.ManifestHash!).Should().Be(ConsentDecisions.Allow);
        consent.GetDecision(updated.ManifestHash!).Should().BeNull();

        // Drive discovery and the deferred prompt with real verification, without loading the fixture DLL.
        var verifier = Substitute.For<IPackageVerifier>();
        verifier.Verify(Arg.Any<string>()).Returns(call => PackageVerification.Verify(call.Arg<string>(), _rootPub));
        var windows = Substitute.For<IWindowManager>();
        windows.ShowDialog(Arg.Any<IDialog>()).Returns(Task.FromResult(false));
        using var registry = new AddinRegistry(
            verifier, Substitute.For<ISettingsService>(), Substitute.For<IDeveloperModeService>(),
            windows, Substitute.For<ILocalizationService>(), consent,
            new RevocationStore(rootPub: null, Path.Combine(_root, "revocations")),
            Path.Combine(_root, "addins.json"), _root);
        registry.LoadAll(Substitute.For<IHexIdeHost>());
        registry.GetAll().Should().ContainSingle().Which.ManifestHash.Should().Be(updated.ManifestHash);
        registry.GetStatus(_pkg).Should().Be(AddinStatus.AwaitingConsent);

        await registry.PromptPendingConsentAsync();

        await windows.Received(1).ShowDialog(Arg.Any<IDialog>());
        var persisted = new ConsentStore(consentPath);
        persisted.GetDecision(previous.ManifestHash!).Should().Be(ConsentDecisions.Allow);
        persisted.GetDecision(updated.ManifestHash!).Should().Be(ConsentDecisions.Block);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[1]")]
    [InlineData("[null]")]
    [InlineData("[\"project.read\",\"project.read\"]")]
    [InlineData("[\"Project.Read\"]")]
    [InlineData("[\"unknown\"]")]
    public void Even_a_valid_signature_cannot_authorize_an_invalid_declaration(string? declaration)
    {
        ReSignManifest(_pkg, m => m with
        {
            Capabilities = declaration is null ? null : JsonDocument.Parse(declaration).RootElement.Clone(),
        });

        var result = PackageVerification.Verify(_pkg, _rootPub, _firstPartyPub);

        result.Verdict.Should().Be(PackageVerdict.Incompatible);
        result.Error.Should().Be("invalid capabilities declaration");
        result.Chain.Should().BeNull();
    }

    [Fact]
    public void Rejects_a_missing_signature()
    {
        File.Delete(Path.Combine(_pkg, "addin.sig"));

        var r = PackageVerification.Verify(_pkg, _rootPub);

        r.IsVerified.Should().BeFalse();
        r.Error.Should().Contain("addin.sig missing");
    }

    [Fact]
    public void Rejects_a_chain_that_does_not_lead_to_the_trusted_root()
    {
        // A package signed by chain A, verified against chain B's root, must fail at the first link.
        var otherTrust = Path.Combine(_root, "other");
        PackageSigner.GenerateDevTrust(otherTrust);
        var otherRootPub = File.ReadAllText(Path.Combine(otherTrust, "hexide-root.pub")).Trim();

        var r = PackageVerification.Verify(_pkg, otherRootPub);

        r.IsVerified.Should().BeFalse();
        r.Error.Should().Contain("a root this HexIDE doesn't carry");
        r.UnrecognisedRootFingerprint.Should().Be(PackageCrypto.KeyFingerprint(_rootPub),
            "the packer put the chain's own root in the package, and the chain verifies under it");
    }

    [Fact]
    public void A_package_from_before_root_keys_reads_as_an_invalid_signature()
    {
        var otherTrust = Path.Combine(_root, "other");
        PackageSigner.GenerateDevTrust(otherTrust);
        File.Delete(Path.Combine(_pkg, PackageVerification.PackageRootFile));

        var r = PackageVerification.Verify(_pkg, File.ReadAllText(Path.Combine(otherTrust, "hexide-root.pub")).Trim());

        r.Error.Should().Contain("intermediate signature invalid");
        r.UnrecognisedRootFingerprint.Should().BeNull("the package carries no root key to name");
    }

    [Fact]
    public void Rejects_an_unlisted_file_in_the_package()
    {
        // A signed package that gains an extra (unlisted, unverified) DLL — e.g. a dependency smuggled
        // in for deps.json/native probing to pick up — must be rejected even though every LISTED file
        // still verifies. The manifest must be a complete inventory.
        File.WriteAllBytes(Path.Combine(_pkg, "Sneaky.dll"), [7, 7, 7]);

        var r = PackageVerification.Verify(_pkg, _rootPub);

        r.IsVerified.Should().BeFalse();
        r.Error.Should().Contain("unlisted file");
    }

    [Fact]
    public void Reports_no_manifest_for_a_directory_without_addin_json()
    {
        var empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(empty);

        var r = PackageVerification.Verify(empty, _rootPub);

        r.IsVerified.Should().BeFalse();
        r.Manifest.Should().BeNull();
        r.Error.Should().Be("addin.json not found");
    }

    // ── First-party is pinned to a KEY, not the publisherId string ──────────────

    [Fact]
    public void IsFirstParty_TrueWhenPublisherKeyMatchesThePinnedKey()
    {
        // The package is signed by the chain's first-party publisher key; pin that key.
        var r = PackageVerification.Verify(_pkg, _rootPub, _firstPartyPub);

        r.IsVerified.Should().BeTrue();
        r.IsFirstParty.Should().BeTrue();
    }

    [Fact]
    public void IsFirstParty_FalseWhenNoKeyIsPinned()
    {
        // No first-party key supplied (the 2-arg overload) — nothing is first-party.
        PackageVerification.Verify(_pkg, _rootPub).IsFirstParty.Should().BeFalse();
    }

    [Fact]
    public void Masquerade_RejectedEvenWhenPublisherIdStringMatches()
    {
        // The package's publisherId IS "com.hexide.firstparty" (a string check would pass), but it is
        // signed by THIS chain's key. Pin a DIFFERENT chain's first-party key: key mismatch -> NOT
        // first-party. This is the whole point of pinning the key instead of the id string.
        var otherTrust = Path.Combine(_root, "other");
        PackageSigner.GenerateDevTrust(otherTrust);
        var otherFirstPartyPub = File.ReadAllText(Path.Combine(otherTrust, "hexide-firstparty.pub")).Trim();

        var r = PackageVerification.Verify(_pkg, _rootPub, otherFirstPartyPub);

        r.Manifest!.PublisherId.Should().Be("com.hexide.firstparty");   // the id string matches…
        r.IsFirstParty.Should().BeFalse();                              // …but the key does not, so: not first-party
    }

    // ── Publisher logo (Phase 13): hash-covered, and surfaced only when it names a listed file ──

    [Fact]
    public void Verifies_a_package_with_a_logo_and_surfaces_its_path()
    {
        var pkg = PackWithLogo("logo.png");

        var r = PackageVerification.Verify(pkg, _rootPub);

        r.IsVerified.Should().BeTrue(r.Error ?? "");
        r.LogoPath.Should().Be("logo.png");
    }

    [Fact]
    public void A_tampered_logo_file_is_rejected()
    {
        // The logo is listed in files[] like any payload, so altering it breaks the hash — proof the
        // logo is signature-covered and cannot be swapped after signing.
        var pkg = PackWithLogo("logo.png");
        File.WriteAllBytes(Path.Combine(pkg, "logo.png"), [0xFF, 0xFF, 0xFF]);

        var r = PackageVerification.Verify(pkg, _rootPub);

        r.IsVerified.Should().BeFalse();
        r.Error.Should().Contain("hash mismatch");
    }

    [Fact]
    public void A_logoPath_that_is_not_a_listed_file_is_dropped()
    {
        // Re-sign the manifest so logoPath names a file that isn't in files[]. The signature is valid
        // (we re-sign with the chain key), but the verifier must not surface an unverified logo path.
        var pkg = PackWithLogo("logo.png");
        ReSignManifestWithLogoPath(pkg, "not-listed.png");

        var r = PackageVerification.Verify(pkg, _rootPub);

        r.IsVerified.Should().BeTrue(r.Error ?? "");
        r.LogoPath.Should().BeNull();
    }

    [Fact]
    public void A_traversal_logoPath_is_dropped()
    {
        // A logoPath that escapes the package directory must be refused even though the signature is
        // valid — otherwise the UI could be steered into decoding an arbitrary local file.
        var pkg = PackWithLogo("logo.png");
        ReSignManifestWithLogoPath(pkg, "../escape.png");

        var r = PackageVerification.Verify(pkg, _rootPub);

        r.IsVerified.Should().BeTrue(r.Error ?? "");
        r.LogoPath.Should().BeNull();
    }

    // ── Path-traversal defense in depth: a signed manifest can't steer a load outside the package ──

    [Fact]
    public void Rejects_a_traversal_entry_path()
    {
        // A validly-signed manifest whose entry escapes the package must be refused before any load —
        // otherwise a signed add-in could point the loader (Path.Combine) at an arbitrary local assembly.
        ReSignManifest(_pkg, m => m with { Entry = "../evil.dll" });

        var r = PackageVerification.Verify(_pkg, _rootPub);

        r.IsVerified.Should().BeFalse();
        r.Error.Should().Contain("entry path is not a safe");
    }

    [Fact]
    public void Rejects_a_rooted_entry_path()
    {
        ReSignManifest(_pkg, m => m with { Entry = OperatingSystem.IsWindows() ? @"C:\evil.dll" : "/evil.dll" });

        var r = PackageVerification.Verify(_pkg, _rootPub);

        r.IsVerified.Should().BeFalse();
        r.Error.Should().Contain("entry path is not a safe");
    }

    [Fact]
    public void Rejects_a_traversal_file_path()
    {
        // A listed payload path that escapes the package is refused even with a valid signature, so the
        // hash step (and any later native/managed probe of that path) never reaches outside the package.
        ReSignManifest(_pkg, m => m with
        {
            Files = [.. m.Files, new AddinFileHash { Path = "../escape.dll", Sha256 = "00" }]
        });

        var r = PackageVerification.Verify(_pkg, _rootPub);

        r.IsVerified.Should().BeFalse();
        r.Error.Should().Contain("unsafe file path");
    }

    // ── Trust chain (Phase 14): fingerprints + the chain surfaced on a verified result ──

    [Fact]
    public void KeyFingerprint_is_grouped_uppercase_hex_and_deterministic()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var spki = PackageCrypto.ExportPublicKey(key);

        var fp = PackageCrypto.KeyFingerprint(spki);

        fp.Replace(" ", "").Should().MatchRegex("^[0-9A-F]{64}$");   // SHA-256 = 64 upper-case hex chars
        fp.Should().Contain(" ");                                    // space-grouped
        PackageCrypto.KeyFingerprint(spki).Should().Be(fp);          // deterministic
    }

    [Fact]
    public void Verified_result_carries_the_trust_chain_with_matching_fingerprints()
    {
        var r = PackageVerification.Verify(_pkg, _rootPub, _firstPartyPub);

        r.IsVerified.Should().BeTrue(r.Error ?? "");
        r.Chain.Should().NotBeNull();
        var chain = r.Chain!;

        chain.BuildHash.Should().Be(r.ManifestHash);
        chain.BuildVersion.Should().Be("1.0.0");
        chain.IsFirstParty.Should().BeTrue();

        // The publisher fingerprint is exactly SHA-256 of the publisher's public key in the trust dir.
        var pub = JsonSerializer.Deserialize(File.ReadAllBytes(Path.Combine(_trust, "publisher.json")),
            AddinJsonContext.Default.PublisherRecord)!;
        chain.Publisher.KeyFingerprint.Should().Be(PackageCrypto.KeyFingerprint(pub.PublicKey));
        chain.Publisher.Id.Should().Be("com.hexide.firstparty");
        chain.Root.KeyFingerprint.Should().Be(PackageCrypto.KeyFingerprint(_rootPub));
        chain.Intermediate.KeyFingerprint.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void An_untrusted_result_carries_no_chain()
    {
        File.WriteAllBytes(Path.Combine(_pkg, "MyAddin.dll"), [9, 9, 9]);   // breaks the hash

        var r = PackageVerification.Verify(_pkg, _rootPub);

        r.IsVerified.Should().BeFalse();
        r.Chain.Should().BeNull();
    }

    // Packs a fresh single-DLL package that also bundles a logo file (any bytes — the verifier hashes,
    // it does not decode).
    private string PackWithLogo(string logoName)
    {
        var src = Path.Combine(_root, "src_logo_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(src);
        File.WriteAllBytes(Path.Combine(src, "MyAddin.dll"), [1, 2, 3, 4, 5]);
        File.WriteAllBytes(Path.Combine(src, logoName), [0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4]);
        var outDir = Path.Combine(_root, "pkg_logo_" + Guid.NewGuid().ToString("N"));
        PackageSigner.Pack(new PackRequest
        {
            SrcDir = src,
            OutDir = outDir,
            Id = "com.test.addin",
            Title = "Test Addin",
            Version = "1.0.0",
            Author = "Tester",
            Entry = "MyAddin.dll",
            TrustDir = _trust,
            Logo = logoName,
        });
        return outDir;
    }

    // Rewrites addin.json's logoPath and re-signs with the chain's first-party key, so the signature
    // stays valid and only the logoPath sanitization is under test.
    private void ReSignManifestWithLogoPath(string pkg, string logoPath) =>
        ReSignManifest(pkg, m => m with { LogoPath = logoPath });

    // Applies an arbitrary mutation to addin.json and re-signs with the chain's first-party key, so the
    // signature stays valid and only the mutated field is under test.
    private void ReSignManifest(string pkg, Func<AddinManifest, AddinManifest> mutate)
    {
        var manifestPath = Path.Combine(pkg, "addin.json");
        var manifest = JsonSerializer.Deserialize(File.ReadAllBytes(manifestPath), AddinJsonContext.Default.AddinManifest)!;
        var newBytes = JsonSerializer.SerializeToUtf8Bytes(mutate(manifest), AddinJsonContext.Default.AddinManifest);
        File.WriteAllBytes(manifestPath, newBytes);
        var keyB64 = File.ReadAllText(Path.Combine(_trust, "firstparty.key")).Trim();
        using var key = PackageCrypto.ImportPrivateKey(keyB64);
        File.WriteAllText(Path.Combine(pkg, "addin.sig"), PackageCrypto.Sign(key, newBytes));
    }

    // #5316: a package carries the root key its chain was signed under. When that isn't this build's root, the package is
    // refused as before, and the result names the root only if the chain really verifies under it.
    private string PackUnder(string trust, string name)
    {
        var pkg = Path.Combine(_root, name);
        PackageSigner.Pack(new PackRequest
        {
            SrcDir = Path.Combine(_root, "src"), OutDir = pkg, Id = "com.test.addin", Title = "Test Addin", Version = "1.0.0",
            Author = "Tester", Entry = "MyAddin.dll", TrustDir = trust,
        });
        return pkg;
    }

    private string NewTrust(string name)
    {
        var trust = Path.Combine(_root, name);
        PackageSigner.GenerateDevTrust(trust);
        return trust;
    }

    private static string RootOf(string trust) => File.ReadAllText(Path.Combine(trust, "hexide-root.pub")).Trim();

    private static void CarryRoot(string pkg, string rootPub) =>
        File.WriteAllText(Path.Combine(pkg, PackageVerification.PackageRootFile), rootPub);

    [Fact]
    public void A_chain_under_the_root_the_package_carries_is_refused_and_names_that_root()
    {
        var foreign = NewTrust("foreign");
        var pkg = PackUnder(foreign, "foreign-pkg");
        CarryRoot(pkg, RootOf(foreign));

        var r = PackageVerification.Verify(pkg, _rootPub, _firstPartyPub);

        r.Verdict.Should().Be(PackageVerdict.Untrusted, "the embedded root alone decides");
        r.UnrecognisedRootFingerprint.Should().Be(PackageCrypto.KeyFingerprint(RootOf(foreign)));
        r.Error.Should().Contain("a root this HexIDE doesn't carry");
        r.Chain.Should().BeNull();
        r.IsFirstParty.Should().BeFalse();
        r.PublisherDisplayName.Should().BeNull();
        r.VerifiedDeclaration.Should().BeNull();
        r.PublisherNamespaces.Should().BeNull();
    }

    [Fact]
    public void A_copied_real_root_key_does_not_lend_its_fingerprint_to_another_chain()
    {
        var pkg = PackUnder(NewTrust("forger"), "borrowed");
        CarryRoot(pkg, _rootPub);

        var r = PackageVerification.Verify(pkg, _rootPub);

        r.Verdict.Should().Be(PackageVerdict.Untrusted);
        r.UnrecognisedRootFingerprint.Should().BeNull("the chain doesn't verify under the root it names");
        r.Error.Should().Contain("intermediate signature invalid");
    }

    [Fact]
    public void A_root_key_that_did_not_sign_the_chain_is_not_named()
    {
        var pkg = PackUnder(NewTrust("signer"), "unrelated");
        CarryRoot(pkg, RootOf(NewTrust("bystander")));

        var r = PackageVerification.Verify(pkg, _rootPub);

        r.UnrecognisedRootFingerprint.Should().BeNull();
        r.Error.Should().Contain("intermediate signature invalid");
    }

    [Theory]
    [InlineData("not a key")]
    [InlineData("")]
    public void An_unreadable_root_key_is_ignored(string content)
    {
        var pkg = PackUnder(NewTrust("foreign"), "garbled");
        CarryRoot(pkg, content);

        var r = PackageVerification.Verify(pkg, _rootPub);

        r.UnrecognisedRootFingerprint.Should().BeNull();
        r.Error.Should().Contain("intermediate signature invalid");
    }

    [Fact]
    public void A_broken_package_under_an_unrecognised_root_reports_the_break_not_the_root()
    {
        var foreign = NewTrust("foreign");
        var pkg = PackUnder(foreign, "broken");
        CarryRoot(pkg, RootOf(foreign));
        File.WriteAllBytes(Path.Combine(pkg, "MyAddin.dll"), [9, 9, 9]);

        var r = PackageVerification.Verify(pkg, _rootPub);

        r.Verdict.Should().Be(PackageVerdict.Untrusted);
        r.Error.Should().Contain("hash mismatch");
        r.UnrecognisedRootFingerprint.Should().BeNull();
    }

    [Fact]
    public void A_verified_package_may_carry_its_root_key()
    {
        CarryRoot(_pkg, _rootPub);

        var r = PackageVerification.Verify(_pkg, _rootPub);

        r.IsVerified.Should().BeTrue(r.Error ?? "");
        r.UnrecognisedRootFingerprint.Should().BeNull();
    }

    // ── A root HexIDE has retired (#6360) ──────────────────────────────────────────────────────────────────────

    private PackageVerificationResult VerifyWithRetired(string pkg, params string[] retiredRoots) =>
        PackageVerifier.ExplainRetiredRoot(PackageVerification.Verify(pkg, _rootPub, _firstPartyPub),
            retiredRoots.Select(PackageCrypto.KeyFingerprint).ToArray());

    [Fact]
    public void A_package_signed_under_a_retired_root_is_refused_and_says_so()
    {
        var retired = NewTrust("retired");
        var pkg = PackUnder(retired, "retired-pkg");
        var before = PackageVerification.Verify(pkg, _rootPub, _firstPartyPub);

        var r = PackageVerifier.ExplainRetiredRoot(before, [PackageCrypto.KeyFingerprint(RootOf(retired))]);

        r.Verdict.Should().Be(PackageVerdict.Untrusted);
        r.UnrecognisedRootIsRetired.Should().BeTrue();
        r.Error.Should().Contain("retired");
        (r with { UnrecognisedRootIsRetired = false, Error = before.Error }).Should().Be(before, "only the explanation differs");
    }

    [Fact]
    public void Another_root_is_not_called_retired()
    {
        var foreign = NewTrust("foreign");
        var pkg = PackUnder(foreign, "foreign-pkg");

        var r = VerifyWithRetired(pkg, RootOf(NewTrust("retired")));

        r.UnrecognisedRootFingerprint.Should().Be(PackageCrypto.KeyFingerprint(RootOf(foreign)));
        r.UnrecognisedRootIsRetired.Should().BeFalse();
        r.Error.Should().Contain("a root this HexIDE doesn't carry");
    }

    [Fact]
    public void A_copied_retired_root_key_is_not_called_retired()
    {
        var retired = RootOf(NewTrust("retired"));
        var pkg = PackUnder(NewTrust("forger"), "borrowed-retired");
        CarryRoot(pkg, retired);

        var r = VerifyWithRetired(pkg, retired);

        r.Verdict.Should().Be(PackageVerdict.Untrusted);
        r.UnrecognisedRootIsRetired.Should().BeFalse("the chain doesn't verify under the root it claims");
        r.Error.Should().Contain("intermediate signature invalid");
    }

    [Fact]
    public void A_changed_package_under_a_retired_root_reports_the_change()
    {
        var retired = NewTrust("retired");
        var pkg = PackUnder(retired, "retired-changed");
        File.WriteAllBytes(Path.Combine(pkg, "MyAddin.dll"), [9, 9, 9]);

        var r = VerifyWithRetired(pkg, RootOf(retired));

        r.UnrecognisedRootIsRetired.Should().BeFalse();
        r.Error.Should().Contain("hash mismatch");
    }

    [Fact]
    public void A_verified_package_stays_verified_even_if_its_root_is_listed_as_retired()
    {
        var r = VerifyWithRetired(_pkg, _rootPub);

        r.IsVerified.Should().BeTrue(r.Error ?? "");
        r.UnrecognisedRootIsRetired.Should().BeFalse("the list explains refusals and decides nothing");
    }

    // Consent recorded while the root was still trusted must not carry the package past the refusal.
    [Fact]
    public void A_package_signed_under_a_retired_root_never_loads()
    {
        var retired = NewTrust("retired");
        var addins = Path.Combine(_root, "retired-addins");
        Directory.CreateDirectory(addins);
        var pkg = Path.Combine(addins, "pkg");
        Directory.Move(PackUnder(retired, "retired-load"), pkg);
        var trusted = PackageVerification.Verify(pkg, RootOf(retired));
        trusted.IsVerified.Should().BeTrue("it was a good package while its root was trusted");
        var consent = new ConsentStore(Path.Combine(_root, "retired-consent.json"));
        consent.Record("com.test.addin", trusted.PublisherId ?? "", trusted.ManifestHash!, ConsentDecisions.Allow);
        var verifier = Substitute.For<IPackageVerifier>();
        verifier.Verify(Arg.Any<string>()).Returns(call => VerifyWithRetired(call.Arg<string>(), RootOf(retired)));
        using var registry = new AddinRegistry(
            verifier, Substitute.For<ISettingsService>(), Substitute.For<IDeveloperModeService>(),
            Substitute.For<IWindowManager>(), Substitute.For<ILocalizationService>(), consent,
            new RevocationStore(rootPub: null, Path.Combine(_root, "retired-revocations")),
            Path.Combine(_root, "retired-addins.json"), addins);

        registry.LoadAll(Substitute.For<IHexIdeHost>());

        registry.GetStatus(pkg).Should().Be(AddinStatus.Untrusted);
        registry.GetAll().Should().ContainSingle().Which.UnrecognisedRootIsRetired.Should().BeTrue("the UI reads it from here");
    }

    // Every root HexIDE has shipped, oldest first. A new root goes at the end and nothing here is taken away, so replacing
    // hexide-root.pub fails this test until the old root is on the retired list.
    [Fact]
    public void Every_root_HexIDE_has_shipped_is_retired_except_the_last()
    {
        string[] shipped =
        [
            "DF36 B067 BF3A C047 CC28 B9E4 D5D4 B323 A491 84D4 C28E B0ED F9E8 9928 89D3 F491",
            "699C 1342 BDEA AAA8 1225 5012 B54A 7E18 2805 B827 3469 3732 EF75 B0B0 1DAE 10F1",
        ];
        TrustAnchors.RetiredRootFingerprints.Append(TrustAnchors.RootFingerprint).Should().Equal(shipped);
    }

    [Fact]
    public void The_shipped_retired_roots_are_whole_fingerprints_and_never_the_trusted_root()
    {
        TrustAnchors.RetiredRootFingerprints.Should().OnlyHaveUniqueItems().And.NotContain(TrustAnchors.RootFingerprint!);
        TrustAnchors.RetiredRootFingerprints.Should().AllSatisfy(fingerprint =>
            fingerprint.Should().MatchRegex("^([0-9A-F]{4} ){15}[0-9A-F]{4}$", "an entry in another form would never match"));
        TrustAnchors.RootFingerprint.Should().MatchRegex("^([0-9A-F]{4} ){15}[0-9A-F]{4}$");
    }
}
