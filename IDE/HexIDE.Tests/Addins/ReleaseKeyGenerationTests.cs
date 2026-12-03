using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using HexIDE.AddinPacker;
using HexIDE.Addins;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Addins;

public sealed class ReleaseKeyGenerationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hexide-release-" + Guid.NewGuid().ToString("N"));
    private string RootKeys => Path.Combine(_root, "root");
    private string IntermediateKeys => Path.Combine(_root, "intermediate");
    private string PublisherKeys => Path.Combine(_root, "publisher");
    private string Public => Path.Combine(_root, "public");

    public ReleaseKeyGenerationTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task Private_keys_are_separated_from_each_other_and_public_records()
    {
        var result = await Generate();
        result.Code.Should().Be(0, result.Error);
        Directory.GetFiles(RootKeys).Select(Path.GetFileName).Should().Equal("root.key");
        Directory.GetFiles(IntermediateKeys).Select(Path.GetFileName).Should().Equal("intermediate.key");
        Directory.GetFiles(PublisherKeys).Select(Path.GetFileName).Should().Equal("firstparty.key");
        Directory.GetFiles(Public).Select(Path.GetFileName).Should().BeEquivalentTo(new[]
        {
            "hexide-root.pub", "hexide-firstparty.pub", "intermediate.json", "intermediate.sig", "publisher.json", "publisher.sig",
        });
        var publicKeys = new[] { File.ReadAllText(Path.Combine(Public, "hexide-root.pub")),
            ReadRecord("intermediate.json").GetProperty("publicKey").GetString()!,
            File.ReadAllText(Path.Combine(Public, "hexide-firstparty.pub")) };
        foreach (var key in publicKeys)
            result.Output.Should().Contain(PackageCrypto.KeyFingerprint(key));
        var privateFiles = new[] { Path.Combine(RootKeys, "root.key"), Path.Combine(IntermediateKeys, "intermediate.key"),
            Path.Combine(PublisherKeys, "firstparty.key") };
        for (var i = 0; i < privateFiles.Length; i++)
        {
            var material = File.ReadAllText(privateFiles[i]);
            (result.Output + result.Error).Contains(material, StringComparison.Ordinal).Should().BeFalse("private keys must not be logged");
            using var key = PackageCrypto.ImportPrivateKey(material);
            PackageCrypto.ExportPublicKey(key).Should().Be(publicKeys[i]);
        }
    }

    [Fact]
    public async Task Records_use_requested_ids_and_names_without_development_labels()
    {
        var result = await Generate();
        result.Code.Should().Be(0, result.Error);
        var intermediate = ReadRecord("intermediate.json");
        intermediate.GetProperty("intermediateId").GetString().Should().Be("test.marketplace");
        intermediate.GetProperty("displayName").GetString().Should().Be("Test Marketplace");
        var publisher = ReadRecord("publisher.json");
        publisher.GetProperty("publisherId").GetString().Should().Be("test.publisher");
        publisher.GetProperty("intermediateId").GetString().Should().Be("test.marketplace");
        publisher.GetProperty("displayName").GetString().Should().Be("Test Publisher");
        // Binary key/signature encodings can coincidentally contain these three letters.
        (intermediate.GetRawText() + publisher.GetRawText()).Should().NotContain("(DEV)");
        result.Output.Should().NotContain("DEV");
    }

    // #6225: genkeys-release reads back what it wrote. A signature that went wrong while it was made is caught, and the
    // files are removed, before the keys can be put away.
    [Theory]
    [InlineData("intermediate.sig")]
    [InlineData("publisher.sig")]
    public void A_signature_that_went_wrong_is_caught_and_nothing_is_left(string file)
    {
        // A fault while signing, simulated: the signature is made over other bytes than the record's.
        string Faulty(ECDsa key, byte[] data)
        {
            var isPublisher = System.Text.Encoding.UTF8.GetString(data).Contains("\"publisherId\"", StringComparison.Ordinal);
            return isPublisher == (file == "publisher.sig") ? PackageCrypto.Sign(key, [.. data, 0]) : PackageCrypto.Sign(key, data);
        }

        var act = () => PackageSigner.GenerateReleaseTrust(Request(), Faulty);

        act.Should().Throw<InvalidOperationException>().WithMessage($"the {file} written *run genkeys-release again*");
        NothingWritten();
    }

    [Theory]
    [InlineData("root/root.key", "root.key")]
    [InlineData("intermediate/intermediate.key", "intermediate.key")]
    [InlineData("publisher/firstparty.key", "firstparty.key")]
    [InlineData("public/hexide-firstparty.pub", "hexide-firstparty.pub")]
    [InlineData("public/intermediate.sig", "intermediate.sig")]
    [InlineData("public/publisher.sig", "publisher.sig")]
    public void The_read_back_refuses_a_chain_with_one_file_wrong(string relative, string named)
    {
        PackageSigner.GenerateReleaseTrust(Request());
        PackageSigner.VerifyWrittenReleaseTrust(Request(), RootKeys, IntermediateKeys, PublisherKeys, Public);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        // Each replacement is well formed, so only the check that compares it can refuse it.
        var replacement = named switch
        {
            "hexide-firstparty.pub" => PackageCrypto.ExportPublicKey(other),
            "intermediate.sig" => File.ReadAllText(Path.Combine(Public, "publisher.sig")),
            "publisher.sig" => File.ReadAllText(Path.Combine(Public, "intermediate.sig")),
            _ => PackageCrypto.ExportPrivateKey(other),
        };
        File.WriteAllText(Path.Combine(_root, relative), replacement);

        var act = () => PackageSigner.VerifyWrittenReleaseTrust(Request(), RootKeys, IntermediateKeys, PublisherKeys, Public);

        act.Should().Throw<InvalidOperationException>().WithMessage($"the {named} written *");
    }

    // A record that came out wrong is still signed over what was written, so its signature verifies. Here a correctly
    // signed chain made from one request is read back against another that differs in one field.
    [Theory]
    [InlineData("intermediate id", "intermediate.json")]
    [InlineData("intermediate name", "intermediate.json")]
    [InlineData("first-party id", "publisher.json")]
    [InlineData("first-party name", "publisher.json")]
    [InlineData("namespaces", "publisher.json")]
    public void The_read_back_refuses_records_that_dont_hold_what_was_asked(string field, string named)
    {
        PackageSigner.GenerateReleaseTrust(Request(namespaces: ["vb."]));
        var asked = field switch
        {
            "intermediate id" => Request(intermediateId: "test.other", namespaces: ["vb."]),
            "intermediate name" => Request(intermediateName: "Other Marketplace", namespaces: ["vb."]),
            "first-party id" => Request(firstPartyId: "test.other", namespaces: ["vb."]),
            "first-party name" => Request(firstPartyName: "Other Publisher", namespaces: ["vb."]),
            _ => Request(namespaces: ["vb.", "rdcore."]),
        };

        var act = () => PackageSigner.VerifyWrittenReleaseTrust(asked, RootKeys, IntermediateKeys, PublisherKeys, Public);

        act.Should().Throw<InvalidOperationException>().WithMessage($"the {named} written doesn't hold the {field} asked for");
    }

    [Fact]
    public void The_read_back_refuses_a_first_party_record_naming_another_intermediate()
    {
        PackageSigner.GenerateReleaseTrust(Request());
        // Signed by the right intermediate, but naming another one, so only the field check can refuse it.
        var path = Path.Combine(Public, "publisher.json");
        var record = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(path))!;
        record["intermediateId"] = "test.other";
        var bytes = System.Text.Encoding.UTF8.GetBytes(record.ToJsonString());
        File.WriteAllBytes(path, bytes);
        using var intermediate = PackageCrypto.ImportPrivateKey(File.ReadAllText(Path.Combine(IntermediateKeys, "intermediate.key")));
        File.WriteAllText(Path.Combine(Public, "publisher.sig"), PackageCrypto.Sign(intermediate, bytes));

        var act = () => PackageSigner.VerifyWrittenReleaseTrust(Request(), RootKeys, IntermediateKeys, PublisherKeys, Public);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("the publisher.json written doesn't hold the intermediate id asked for");
    }

    [Theory]
    [InlineData("root/root.key")]
    [InlineData("intermediate/intermediate.key")]
    [InlineData("publisher/firstparty.key")]
    [InlineData("public/hexide-root.pub")]
    [InlineData("public/hexide-firstparty.pub")]
    [InlineData("public/intermediate.json")]
    [InlineData("public/intermediate.sig")]
    [InlineData("public/publisher.json")]
    [InlineData("public/publisher.sig")]
    public async Task Existing_files_survive_without_a_partial_chain(string relative)
    {
        var existing = Path.GetFullPath(Path.Combine(_root, relative));
        Directory.CreateDirectory(Path.GetDirectoryName(existing)!);
        File.WriteAllText(existing, "keep");
        var result = await Generate();
        result.Error.Should().Contain("error:");
        result.Code.Should().Be(1);
        File.ReadAllText(existing).Should().Be("keep");
        Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Should().Equal(existing);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("Uppercase")]
    [InlineData("a..b")]
    [InlineData("a--b")]
    [InlineData("../bad")]
    [InlineData("bad\\id")]
    [InlineData("bad\nid")]
    [InlineData("bad.")]
    [InlineData(".bad")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task Invalid_ids_are_refused_before_writing(string id)
    {
        foreach (var option in new[] { "--intermediate-id", "--firstparty-id" })
        {
            var result = await Generate(option, id);
            result.Code.Should().Be(1);
            result.Error.Should().Contain("invalid", "an unknown command would not exercise validation");
            Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" untrimmed")]
    [InlineData("untrimmed ")]
    [InlineData("bad\nname")]
    [InlineData("bad\u007fname")]
    [InlineData("bad\u202Ename")]
    [InlineData("bad\u200Bname")]
    [InlineData("bad\uFEFFname")]
    [InlineData("bad\u2028name")]
    public async Task Invalid_names_are_refused_before_writing(string name)
    {
        foreach (var option in new[] { "--intermediate-name", "--firstparty-name" })
        {
            var result = await Generate(option, name);
            result.Code.Should().Be(1);
            result.Error.Should().Contain("invalid");
            Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData(128, 0)]
    [InlineData(129, 1)]
    public async Task Display_name_length_is_capped(int length, int expectedCode)
    {
        foreach (var option in new[] { "--intermediate-name", "--firstparty-name" })
        {
            var result = await Generate(option, new string('a', length));
            result.Code.Should().Be(expectedCode);
            if (expectedCode == 1) result.Error.Should().Contain("invalid");
            else
                foreach (var directory in Directory.GetDirectories(_root)) Directory.Delete(directory, true);
        }
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("a-b.c")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task Valid_id_boundaries_are_accepted(string id)
    {
        var result = await Generate("--firstparty-id", id);
        result.Code.Should().Be(0, result.Error);
        ReadRecord("publisher.json").GetProperty("publisherId").GetString().Should().Be(id);
    }

    [Theory]
    [InlineData("--root-out", "intermediate")]
    [InlineData("--public-out", "root")]
    [InlineData("--public-out", "root/public")]
    public async Task Overlapping_output_folders_are_refused(string option, string relative)
    {
        var result = await Generate(option, Path.Combine(_root, relative));
        result.Code.Should().Be(1);
        result.Error.Should().Contain("overlap");
        Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    public static bool CanCreateSymbolicLinks => SymbolicLinks.RunTests;

    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public async Task Linked_output_folders_cannot_alias_private_and_public_outputs()
    {
        Directory.CreateDirectory(RootKeys);
        Directory.CreateSymbolicLink(Public, RootKeys);
        var result = await Generate();
        result.Code.Should().Be(1);
        result.Error.Should().Contain("overlap");
        Directory.GetFiles(_root, "*", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public async Task Distinct_outputs_through_a_linked_parent_are_accepted()
    {
        var alias = Path.Combine(_root, "alias");
        Directory.CreateSymbolicLink(alias, _root);
        var result = await Generate("--public-out", Path.Combine(alias, "public"));
        result.Code.Should().Be(0, result.Error);
        File.Exists(Path.Combine(Public, "hexide-root.pub")).Should().BeTrue();
        Directory.Delete(alias);
    }

    [Fact]
    public async Task Generated_chain_verifies_a_package()
    {
        var result = await Generate();
        result.Code.Should().Be(0, result.Error);
        // pack --trust consumes the public records and the root they chain to (#5316) alongside the publisher key only.
        foreach (var record in Directory.GetFiles(Public, "*.json").Concat(Directory.GetFiles(Public, "*.sig"))
                     .Append(Path.Combine(Public, "hexide-root.pub")))
            File.Copy(record, Path.Combine(PublisherKeys, Path.GetFileName(record)));
        var src = Path.Combine(_root, "src");
        Directory.CreateDirectory(src);
        File.WriteAllBytes(Path.Combine(src, "test.dll"), [1, 2, 3]);
        var package = Path.Combine(_root, "package");
        PackageSigner.Pack(new PackRequest
        {
            SrcDir = src, OutDir = package, TrustDir = PublisherKeys, Id = "test.addin",
            Title = "Test", Version = "1.0", Entry = "test.dll",
        });
        var verified = PackageVerification.Verify(package, File.ReadAllText(Path.Combine(Public, "hexide-root.pub")),
            File.ReadAllText(Path.Combine(Public, "hexide-firstparty.pub")));
        verified.IsVerified.Should().BeTrue(verified.Error ?? "");
        verified.IsFirstParty.Should().BeTrue();
        verified.PublisherId.Should().Be("test.publisher");
        verified.PublisherDisplayName.Should().Be("Test Publisher");
    }

    [Fact]
    public async Task Release_chain_issues_and_packs_first_and_third_party_packages()
    {
        var generated = await Generate();
        generated.Code.Should().Be(0, generated.Error);
        var thirdParty = Path.Combine(_root, "thirdparty");
        Directory.CreateDirectory(thirdParty);
        using var publisher = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var publisherPublic = Path.Combine(thirdParty, "publisher.pub");
        File.WriteAllText(publisherPublic, PackageCrypto.ExportPublicKey(publisher));
        File.WriteAllText(Path.Combine(thirdParty, "firstparty.key"), PackageCrypto.ExportPrivateKey(publisher));
        var issued = await RunCommand("sign-publisher",
            "--root-public-key", Path.Combine(Public, "hexide-root.pub"),
            "--intermediate-key", Path.Combine(IntermediateKeys, "intermediate.key"),
            "--intermediate", Public, "--publisher-id", "test.thirdparty",
            "--display-name", "Third Party", "--public-key", publisherPublic, "--out", thirdParty);
        issued.Code.Should().Be(0, issued.Error);

        foreach (var record in new[] { "hexide-root.pub", "intermediate.json", "intermediate.sig", "publisher.json", "publisher.sig" })
            File.Copy(Path.Combine(Public, record), Path.Combine(PublisherKeys, record));
        foreach (var record in new[] { "hexide-root.pub", "intermediate.json", "intermediate.sig" })
            File.Copy(Path.Combine(Public, record), Path.Combine(thirdParty, record));

        var src = Path.Combine(_root, "src");
        Directory.CreateDirectory(src);
        File.WriteAllBytes(Path.Combine(src, "test.dll"), [1, 2, 3]);
        var rootPublic = File.ReadAllText(Path.Combine(Public, "hexide-root.pub"));
        var firstPartyPublic = File.ReadAllText(Path.Combine(Public, "hexide-firstparty.pub"));
        TrustAnchors.RootPublicKey.Should().NotBeNullOrWhiteSpace();
        foreach (var (trust, id, firstParty) in new[]
                 { (PublisherKeys, "test.publisher", true), (thirdParty, "test.thirdparty", false) })
        {
            var package = Path.Combine(_root, id);
            var packed = await RunCommand("pack", "--src", src, "--out", package, "--id", id,
                "--title", "Test", "--version", "1.0", "--entry", "test.dll", "--trust", trust);
            packed.Code.Should().Be(0, packed.Error);
            var verified = PackageVerification.Verify(package, rootPublic, firstPartyPublic);
            verified.IsVerified.Should().BeTrue(verified.Error ?? "");
            verified.IsFirstParty.Should().Be(firstParty);
            verified.PublisherId.Should().Be(id);
            PackageVerification.Verify(package, TrustAnchors.RootPublicKey, TrustAnchors.FirstPartyPublicKey)
                .Verdict.Should().Be(PackageVerdict.Untrusted);
        }
    }

    private JsonElement ReadRecord(string name) => JsonSerializer.Deserialize<JsonElement>(File.ReadAllBytes(Path.Combine(Public, name)));

    // ── The first-party record's namespaces, and options genkeys-release doesn't take (#5891) ─────────────────────

    [Fact]
    public async Task First_party_namespaces_are_issued_once_each_and_reach_the_packages_it_signs()
    {
        var result = await GenerateWith("--firstparty-namespaces", "vb., vb.");
        result.Code.Should().Be(0, result.Error);

        ReadRecord("publisher.json").GetProperty("namespaces").EnumerateArray().Select(ns => ns.GetString())
            .Should().Equal("vb.");
        foreach (var record in Directory.GetFiles(Public, "*.json").Concat(Directory.GetFiles(Public, "*.sig"))
                     .Append(Path.Combine(Public, "hexide-root.pub")))
            File.Copy(record, Path.Combine(PublisherKeys, Path.GetFileName(record)));
        var src = Path.Combine(_root, "src");
        Directory.CreateDirectory(src);
        File.WriteAllBytes(Path.Combine(src, "test.dll"), [1, 2, 3]);
        var package = Path.Combine(_root, "package");
        PackageSigner.Pack(new PackRequest
        {
            SrcDir = src, OutDir = package, TrustDir = PublisherKeys, Id = "test.addin",
            Title = "Test", Version = "1.0", Entry = "test.dll",
        });
        var verified = PackageVerification.Verify(package, File.ReadAllText(Path.Combine(Public, "hexide-root.pub")),
            File.ReadAllText(Path.Combine(Public, "hexide-firstparty.pub")));
        verified.IsVerified.Should().BeTrue(verified.Error ?? "");
        verified.IsFirstParty.Should().BeTrue();
        verified.PublisherNamespaces.Should().Equal("vb.");
    }

    [Fact]
    public async Task Without_the_option_the_first_party_record_issues_no_namespaces()
    {
        var result = await Generate();
        result.Code.Should().Be(0, result.Error);

        ReadRecord("publisher.json").TryGetProperty("namespaces", out var namespaces)
            .Should().BeFalse("a record without the field keeps today's rule: {0}", namespaces);
    }

    [Theory]
    [InlineData("hexide.", "'hexide.' is not a namespace that can be issued")]
    [InlineData("vb", "'vb' is not a namespace that can be issued")]
    public async Task A_namespace_that_cant_be_issued_is_refused_before_writing(string ns, string message)
    {
        var result = await GenerateWith("--firstparty-namespaces", ns);

        result.Code.Should().Be(1);
        result.Error.Should().Contain(message);
        NothingWritten();
    }

    // --namespaces is sign-publisher's name for it, so it's the likeliest slip on the ceremony's one run. It used to be
    // dropped without a word, and the record made without it.
    [Theory]
    [InlineData(new[] { "--namespaces", "vb." }, "genkeys-release doesn't take --namespaces")]
    [InlineData(new[] { "--firstparty-name", "Another" }, "genkeys-release takes --firstparty-name once")]
    [InlineData(new[] { "stray" }, "genkeys-release takes only --option value pairs")]
    public async Task An_option_it_doesnt_take_or_one_given_twice_is_refused_before_writing(string[] extra, string message)
    {
        var result = await GenerateWith(extra);

        result.Code.Should().Be(1);
        result.Error.Should().Contain(message);
        NothingWritten();
    }

    private void NothingWritten()
    {
        foreach (var folder in new[] { RootKeys, IntermediateKeys, PublisherKeys, Public })
            (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()).Should().BeFalse(folder);
    }

    private ReleaseTrustRequest Request(string intermediateId = "test.marketplace", string intermediateName = "Test Marketplace",
        string firstPartyId = "test.publisher", string firstPartyName = "Test Publisher", string[]? namespaces = null) => new()
    {
        RootOut = RootKeys, IntermediateOut = IntermediateKeys, FirstPartyOut = PublisherKeys, PublicOut = Public,
        IntermediateId = intermediateId, IntermediateName = intermediateName,
        FirstPartyId = firstPartyId, FirstPartyName = firstPartyName, FirstPartyNamespaces = namespaces,
    };

    private async Task<(int Code, string Output, string Error)> GenerateWith(params string[] extra)
    {
        var arguments = new List<string>
        {
            "genkeys-release", "--root-out", RootKeys, "--intermediate-out", IntermediateKeys,
            "--firstparty-out", PublisherKeys, "--public-out", Public,
            "--intermediate-id", "test.marketplace", "--intermediate-name", "Test Marketplace",
            "--firstparty-id", "test.publisher", "--firstparty-name", "Test Publisher",
        };
        arguments.AddRange(extra);
        return await RunCommand(arguments.ToArray());
    }

    private async Task<(int Code, string Output, string Error)> Generate(string? option = null, string? value = null)
    {
        var arguments = new List<string>
        {
            "genkeys-release", "--root-out", RootKeys, "--intermediate-out", IntermediateKeys,
            "--firstparty-out", PublisherKeys, "--public-out", Public,
            "--intermediate-id", "test.marketplace", "--intermediate-name", "Test Marketplace",
            "--firstparty-id", "test.publisher", "--firstparty-name", "Test Publisher",
        };
        if (option is not null) arguments[arguments.IndexOf(option) + 1] = value!;
        return await RunCommand(arguments.ToArray());
    }

    private static async Task<(int Code, string Output, string Error)> RunCommand(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(typeof(PackageSigner).Assembly.Location);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, await stdout, await stderr);
    }
}
