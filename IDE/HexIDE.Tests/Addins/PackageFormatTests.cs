using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using HexIDE.AddinPacker;
using HexIDE.Addins;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Addins;

/// <summary>
/// The package format, pinned against <see cref="AddinManifest.CurrentSchema"/>, the package format number (#5897). Every
/// release from v0.3.0 checks it before any trust check, so a HexIDE given a package whose schema is newer than it knows
/// says the add-in needs a newer HexIDE. Given a package it can't read under a schema it does know, it says the add-in is
/// untrusted instead: that's how #5316's <c>root.pub</c> reached v0.7.0, as "unlisted file in package".
/// </summary>
public sealed class PackageFormatTests : IDisposable
{
    // ── The pin ──────────────────────────────────────────────────────────────────────────────────────────────────
    // When the envelope or a record's fields change, decide before you update the pin:
    // - Would a HexIDE built before the change refuse a package that has it, or read it wrongly? Then raise
    //   AddinManifest.CurrentSchema in the same commit, and update PinnedSchema with it.
    // - Would it load the package as it should, as it does a manifest field it doesn't know? Then update the pin alone.
    // Never predict a product version for this: minHexideVersion is the publisher's own floor, for an API their add-in needs.
    private const int PinnedSchema = 3;

    /// <summary>What pack writes into a package beside the payload that <c>files[]</c> lists and hashes.</summary>
    private static readonly string[] PinnedEnvelope =
    [
        "addin.json", "addin.sig", "intermediate.json", "intermediate.sig", "publisher.json", "publisher.sig", "root.pub",
    ];

    /// <summary>The JSON fields of each record a package carries.</summary>
    private static readonly string[] PinnedFields =
    [
        "AddinFileHash: path, sha256",
        "AddinManifest: author, capabilities, description, entry, files, id, logoPath, minHexideVersion, publisherId, schema, title, version",
        "IntermediateRecord: displayName, intermediateId, publicKey",
        "PublisherRecord: displayName, intermediateId, namespaces, publicKey, publisherId",
    ];

    private const string Decide = "the package format changed: decide whether a HexIDE built before the change would refuse "
        + "or misread the package, raise AddinManifest.CurrentSchema if so, and update the pin in PackageFormatTests either way";

    private readonly string _work = ResolvedTemp.CreateDirectory("hexide-package-format-");

    public void Dispose() => Directory.Delete(_work, recursive: true);

    [Fact]
    public void The_format_number_is_the_one_the_format_was_pinned_with()
    {
        AddinManifest.CurrentSchema.Should().Be(PinnedSchema,
            "a raised schema needs the pin's lists checked against the format it now names, and PinnedSchema raised with it");
    }

    [Fact]
    public void Pack_writes_the_pinned_envelope_beside_the_payload()
    {
        var package = PackOne();

        var listed = PackageVerification.Verify(package, RootOf()).Manifest!.Files.Select(f => f.Path).ToHashSet();
        var envelope = Directory.EnumerateFiles(package, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(package, file).Replace('\\', '/'))
            .Where(rel => !listed.Contains(rel));

        envelope.Should().BeEquivalentTo(PinnedEnvelope, Decide);
    }

    [Fact]
    public void The_records_a_package_carries_have_the_pinned_fields()
    {
        var fields = new[] { typeof(AddinFileHash), typeof(AddinManifest), typeof(IntermediateRecord), typeof(PublisherRecord) }
            .Select(type => type.Name + ": " + string.Join(", ", type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(property => property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name)
                .OfType<string>()
                .Order(StringComparer.Ordinal)));

        fields.Should().Equal(PinnedFields, Decide);
    }

    // The ordering the whole scheme rests on: a newer format is refused as incompatible, before its signature is looked
    // at, so no older HexIDE calls it untrusted.
    [Fact]
    public void A_package_in_a_newer_format_is_incompatible_before_any_trust_check()
    {
        var package = PackOne();
        var manifestPath = Path.Combine(package, "addin.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        manifest["schema"] = AddinManifest.CurrentSchema + 1;
        File.WriteAllText(manifestPath, manifest.ToJsonString());

        var result = PackageVerification.Verify(package, RootOf());

        result.Verdict.Should().Be(PackageVerdict.Incompatible, result.Error);
        result.Error.Should().Be($"requires manifest schema {AddinManifest.CurrentSchema + 1}; "
            + $"this build supports {AddinManifest.CurrentSchema}");
    }

    private string Chain => Path.Combine(_work, "chain");

    private string RootOf() => File.ReadAllText(Path.Combine(Chain, "hexide-root.pub"));

    private string PackOne()
    {
        PackageSigner.GenerateDevTrust(Chain);
        var src = Directory.CreateDirectory(Path.Combine(_work, "src")).FullName;
        File.WriteAllBytes(Path.Combine(src, "test.dll"), [1, 2, 3]);
        Directory.CreateDirectory(Path.Combine(src, "data"));
        File.WriteAllText(Path.Combine(src, "data", "notes.txt"), "payload in a folder");
        var package = Path.Combine(_work, "package");
        PackageSigner.Pack(new PackRequest
        {
            SrcDir = src, OutDir = package, Id = "test.format", Title = "Test", Version = "1.0", Entry = "test.dll",
            TrustDir = Chain,
        });
        PackageVerification.Verify(package, RootOf()).IsVerified.Should().BeTrue("the package under test must verify as packed");
        return package;
    }
}
