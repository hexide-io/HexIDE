using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using HexIDE.Addins;

namespace HexIDE.AddinPacker;

public sealed class PackRequest
{
    public required string SrcDir { get; init; }
    public required string OutDir { get; init; }
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string Description { get; init; } = "";
    public required string Version { get; init; }
    public string Author { get; init; } = "";
    public required string Entry { get; init; }
    /// <summary>Directory holding publisher.json/.sig and intermediate.json/.sig, and firstparty.key unless
    /// <see cref="KeyFile"/> names the key.</summary>
    public required string TrustDir { get; init; }
    /// <summary>The publisher's private key, wherever it is kept (#5318). Null reads <c>firstparty.key</c> from
    /// <see cref="TrustDir"/>, which is what the release workflow and the Desktop build do.</summary>
    public string? KeyFile { get; init; }
    /// <summary>Package-relative names of private-dependency files to bundle alongside the entry.</summary>
    public List<string> Include { get; init; } = [];
    /// <summary>Optional package-relative path of a PNG logo. Copied + hashed like an <see cref="Include"/>
    /// file and recorded as the manifest's <c>logoPath</c> so it is signature-covered.</summary>
    public string? Logo { get; init; }
    public string? MinHexideVersion { get; init; }
    public List<string> Capabilities { get; init; } = [];
}

/// <summary>
/// Produces a signed add-in package folder. Mirror image of <c>HexIDE.Addins.PackageVerifier</c>:
/// it hashes every bundled file, writes <c>addin.json</c>, signs the exact manifest bytes with the
/// publisher key, and copies the publisher + intermediate chain artifacts so the package verifies
/// fully offline.
/// </summary>
public static class PackageSigner
{
    /// <summary>Generates a self-contained dev trust chain (root → intermediate → first-party
    /// publisher) into <paramref name="outDir"/>. One-time bootstrap; the outputs are committed.</summary>
    public static void GenerateDevTrust(string outDir)
    {
        Directory.CreateDirectory(outDir);

        var outputs = new Dictionary<string, byte[]>();

        using var root = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var intermediate = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var firstParty = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        var interRec = new IntermediateRecord
        {
            IntermediateId = "hexide-marketplace-dev",
            DisplayName = "HexIDE Marketplace (DEV)",
            PublicKey = PackageCrypto.ExportPublicKey(intermediate),
        };
        var interBytes = JsonSerializer.SerializeToUtf8Bytes(interRec, AddinJsonContext.Default.IntermediateRecord);
        outputs["intermediate.json"] = interBytes;
        outputs["intermediate.sig"] = Encoding.UTF8.GetBytes(PackageCrypto.Sign(root, interBytes));

        var pubRec = new PublisherRecord
        {
            PublisherId = "com.hexide.firstparty",
            DisplayName = "HexIDE (First-Party)",
            PublicKey = PackageCrypto.ExportPublicKey(firstParty),
            IntermediateId = "hexide-marketplace-dev",
        };
        var pubBytes = JsonSerializer.SerializeToUtf8Bytes(pubRec, AddinJsonContext.Default.PublisherRecord);
        outputs["publisher.json"] = pubBytes;
        outputs["publisher.sig"] = Encoding.UTF8.GetBytes(PackageCrypto.Sign(intermediate, pubBytes));

        outputs["hexide-root.pub"] = Encoding.UTF8.GetBytes(PackageCrypto.ExportPublicKey(root));
        // The first-party publisher PUBLIC key is pinned (baked into the IDE) so first-party status is
        // bound to possession of the first-party private key, not just the publisherId string.
        outputs["hexide-firstparty.pub"] = Encoding.UTF8.GetBytes(PackageCrypto.ExportPublicKey(firstParty));
        outputs["firstparty.key"] = Encoding.UTF8.GetBytes(PackageCrypto.ExportPrivateKey(firstParty));
        // Dev-only private keys retained so the chain can be regenerated/rotated. NEVER ship these.
        outputs["root.key"] = Encoding.UTF8.GetBytes(PackageCrypto.ExportPrivateKey(root));
        outputs["intermediate.key"] = Encoding.UTF8.GetBytes(PackageCrypto.ExportPrivateKey(intermediate));

        WriteNewFiles(outDir, outputs);
        Console.WriteLine($"Generated dev trust chain in {outDir}");
    }

    /// <summary>Generates a release chain with explicit identities and separate private-key outputs.</summary>
    public static void GenerateReleaseTrust(ReleaseTrustRequest r) => GenerateReleaseTrust(r, PackageCrypto.Sign);

    // sign is a seam for tests, which give it a signer that goes wrong (#6225).
    internal static void GenerateReleaseTrust(ReleaseTrustRequest r, Func<ECDsa, byte[], string> sign)
    {
        if (!PublisherId.IsValid(r.IntermediateId) || !PublisherId.IsValid(r.FirstPartyId))
            throw new ArgumentException("invalid publisher or intermediate id");
        ValidateDisplayName(r.IntermediateName);
        ValidateDisplayName(r.FirstPartyName);
        RequireIssuableNamespaces(r.FirstPartyNamespaces);

        var directories = new[] { r.RootOut, r.IntermediateOut, r.FirstPartyOut, r.PublicOut }
            .Select(path => ResolveOutputDirectory(path)).ToArray();
        var prefixes = directories.Select(path => Path.EndsInDirectorySeparator(path)
            ? path : path + Path.DirectorySeparatorChar).ToArray();
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        for (var i = 0; i < directories.Length; i++)
            for (var j = i + 1; j < directories.Length; j++)
                if (string.Equals(directories[i], directories[j], comparison) ||
                    directories[i].StartsWith(prefixes[j], comparison) ||
                    directories[j].StartsWith(prefixes[i], comparison))
                    throw new ArgumentException("output directories must not overlap");

        using var root = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var intermediate = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var firstParty = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var rootPublic = PackageCrypto.ExportPublicKey(root);
        var intermediatePublic = PackageCrypto.ExportPublicKey(intermediate);
        var firstPartyPublic = PackageCrypto.ExportPublicKey(firstParty);
        var interBytes = JsonSerializer.SerializeToUtf8Bytes(new IntermediateRecord
        {
            IntermediateId = r.IntermediateId,
            DisplayName = r.IntermediateName,
            PublicKey = intermediatePublic,
        }, AddinJsonContext.Default.IntermediateRecord);
        var pubBytes = JsonSerializer.SerializeToUtf8Bytes(new PublisherRecord
        {
            PublisherId = r.FirstPartyId,
            DisplayName = r.FirstPartyName,
            PublicKey = firstPartyPublic,
            IntermediateId = r.IntermediateId,
            Namespaces = r.FirstPartyNamespaces?.Distinct(StringComparer.Ordinal).ToArray(),
        }, AddinJsonContext.Default.PublisherRecord);

        var outputs = new Dictionary<string, byte[]>
        {
            [Path.Combine(directories[0], "root.key")] = Encoding.UTF8.GetBytes(PackageCrypto.ExportPrivateKey(root)),
            [Path.Combine(directories[1], "intermediate.key")] = Encoding.UTF8.GetBytes(PackageCrypto.ExportPrivateKey(intermediate)),
            [Path.Combine(directories[2], "firstparty.key")] = Encoding.UTF8.GetBytes(PackageCrypto.ExportPrivateKey(firstParty)),
            [Path.Combine(directories[3], "hexide-root.pub")] = Encoding.UTF8.GetBytes(rootPublic),
            [Path.Combine(directories[3], "hexide-firstparty.pub")] = Encoding.UTF8.GetBytes(firstPartyPublic),
            [Path.Combine(directories[3], "intermediate.json")] = interBytes,
            [Path.Combine(directories[3], "intermediate.sig")] = Encoding.UTF8.GetBytes(sign(root, interBytes)),
            [Path.Combine(directories[3], "publisher.json")] = pubBytes,
            [Path.Combine(directories[3], "publisher.sig")] = Encoding.UTF8.GetBytes(sign(intermediate, pubBytes)),
        };
        foreach (var directory in directories) Directory.CreateDirectory(directory);
        // Absolute paths let the existing reservation/cleanup cover all four directories together. The chain is read back
        // before the command finishes, so a failed check removes every file it wrote.
        WriteNewFiles("", outputs, () =>
        {
            try
            {
                VerifyWrittenReleaseTrust(r, directories[0], directories[1], directories[2], directories[3]);
            }
            catch (Exception ex) when (ex is InvalidOperationException or CryptographicException or FormatException
                                           or JsonException or IOException)
            {
                throw new InvalidOperationException(
                    $"{ex.Message}. The files it wrote are being removed; run genkeys-release again.", ex);
            }
        });
        Console.WriteLine($"Root: {PackageCrypto.KeyFingerprint(rootPublic)}");
        Console.WriteLine($"Intermediate: {PackageCrypto.KeyFingerprint(intermediatePublic)}");
        Console.WriteLine($"Publisher: {PackageCrypto.KeyFingerprint(firstPartyPublic)}");
    }

    /// <summary>
    /// Reads back every file <see cref="GenerateReleaseTrust(ReleaseTrustRequest)"/> wrote and checks the chain from them
    /// alone (#6225). Each private key must sign something the public key it belongs to verifies, so a key file whose
    /// private and public halves disagree is caught too. <c>hexide-firstparty.pub</c> must be the key the first-party record
    /// names, and both records' signatures must verify. Each record must also hold what <paramref name="r"/> asked for:
    /// a record that came out wrong still verifies, since it's signed over whatever was written. Runs once, offline, when
    /// the release chain is made: a fault there would otherwise be found only after the private keys have been put away.
    /// </summary>
    internal static void VerifyWrittenReleaseTrust(ReleaseTrustRequest r, string rootDir, string intermediateDir,
        string firstPartyDir, string publicDir)
    {
        string Read(string directory, string name) => File.ReadAllText(Path.Combine(directory, name)).Trim();
        var interBytes = File.ReadAllBytes(Path.Combine(publicDir, "intermediate.json"));
        var pubBytes = File.ReadAllBytes(Path.Combine(publicDir, "publisher.json"));
        var inter = JsonSerializer.Deserialize(interBytes, AddinJsonContext.Default.IntermediateRecord)
                    ?? throw new InvalidOperationException("the intermediate.json written can't be read");
        var publisher = JsonSerializer.Deserialize(pubBytes, AddinJsonContext.Default.PublisherRecord)
                        ?? throw new InvalidOperationException("the publisher.json written can't be read");
        using var rootPublic = PackageCrypto.ImportPublicKey(Read(publicDir, "hexide-root.pub"));
        using var interPublic = PackageCrypto.ImportPublicKey(inter.PublicKey);
        using var firstPartyPublic = PackageCrypto.ImportPublicKey(publisher.PublicKey);

        RequireKeyPair(Path.Combine(rootDir, "root.key"), rootPublic, "hexide-root.pub");
        RequireKeyPair(Path.Combine(intermediateDir, "intermediate.key"), interPublic, "the key intermediate.json names");
        RequireKeyPair(Path.Combine(firstPartyDir, "firstparty.key"), firstPartyPublic, "the key publisher.json names");
        if (!string.Equals(Read(publicDir, "hexide-firstparty.pub"), publisher.PublicKey, StringComparison.Ordinal))
            throw new InvalidOperationException("the hexide-firstparty.pub written isn't the key publisher.json names");
        if (!PackageCrypto.Verify(rootPublic, interBytes, Read(publicDir, "intermediate.sig")))
            throw new InvalidOperationException("the intermediate.sig written doesn't verify against hexide-root.pub");
        if (!PackageCrypto.Verify(interPublic, pubBytes, Read(publicDir, "publisher.sig")))
            throw new InvalidOperationException("the publisher.sig written doesn't verify against the intermediate's key");

        void Require(bool holds, string file, string field)
        {
            if (!holds) throw new InvalidOperationException($"the {file} written doesn't hold the {field} asked for");
        }
        Require(inter.IntermediateId == r.IntermediateId, "intermediate.json", "intermediate id");
        Require(inter.DisplayName == r.IntermediateName, "intermediate.json", "intermediate name");
        Require(publisher.PublisherId == r.FirstPartyId, "publisher.json", "first-party id");
        Require(publisher.DisplayName == r.FirstPartyName, "publisher.json", "first-party name");
        Require(publisher.IntermediateId == r.IntermediateId, "publisher.json", "intermediate id");
        Require((publisher.Namespaces ?? []).SequenceEqual(
                r.FirstPartyNamespaces?.Distinct(StringComparer.Ordinal) ?? [], StringComparer.Ordinal),
            "publisher.json", "namespaces");
    }

    // A key file's public half can be stored inside it, so comparing that with the public file would not prove the private
    // half matches. A signature made with the private half, verified with the public key, does.
    private static void RequireKeyPair(string keyPath, ECDsa publicKey, string publicName)
    {
        using var key = PackageCrypto.ImportPrivateKey(File.ReadAllText(keyPath).Trim());
        var probe = RandomNumberGenerator.GetBytes(32);
        if (!PackageCrypto.Verify(publicKey, probe, PackageCrypto.Sign(key, probe)))
            throw new InvalidOperationException($"the {Path.GetFileName(keyPath)} written doesn't match {publicName}");
    }

    // hexide-pack resolves a folder for private keys with this too, to refuse one inside a git clone (#5555).
    public static string ResolveOutputDirectory(string path, int links = 0)
    {
        if (links > 40) throw new IOException("too many symbolic links in output directory");
        var full = Path.GetFullPath(path);
        var current = Path.GetPathRoot(full)!;
        foreach (var part in full[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var directory = new DirectoryInfo(Path.Combine(current, part));
            current = directory.LinkTarget is null ? directory.FullName
                : ResolveOutputDirectory(directory.ResolveLinkTarget(true)!.FullName, links + 1);
        }
        return Path.TrimEndingDirectorySeparator(current);
    }

    /// <summary>Signs a revocation list with the HexIDE root key: copies the input JSON verbatim to
    /// <c>revocations.json</c> and writes the detached root signature to <c>revocations.sig</c>.</summary>
    public static void SignRevocations(string inJsonPath, string rootKeyPath, string outDir)
    {
        var jsonBytes = File.ReadAllBytes(inJsonPath);
        // Checked before the root key is read: a list HexIDE would ignore, wholly or in part, is never signed (#5315).
        if (RevocationListProblems(jsonBytes) is { Count: > 0 } problems)
            throw new ArgumentException($"{inJsonPath} is not signed: {string.Join("; ", problems)}");
        Directory.CreateDirectory(outDir);
        var outputs = new Dictionary<string, byte[]>();
        var keyB64 = File.ReadAllText(rootKeyPath).Trim();
        using var key = PackageCrypto.ImportPrivateKey(keyB64);
        outputs["revocations.json"] = jsonBytes;
        outputs["revocations.sig"] = Encoding.UTF8.GetBytes(PackageCrypto.Sign(key, jsonBytes));
        WriteNewFiles(outDir, outputs);
        Console.WriteLine($"Signed revocation list -> {Path.Combine(outDir, "revocations.json")}");
    }

    /// <summary>Checks a signed revocation list against a root public key, needing no private key. It reads the pair
    /// as <c>HexIDE.Addins.RevocationStore</c> does: the JSON's exact bytes, the signature's text trimmed, then the JSON
    /// parsed. Returns whether the list would be accepted, and says which way on the console.</summary>
    public static bool VerifyRevocations(string jsonPath, string sigPath, string rootPublicKeyPath)
    {
        var jsonBytes = File.ReadAllBytes(jsonPath);
        var signature = File.ReadAllText(sigPath).Trim();
        var rootPub = File.ReadAllText(rootPublicKeyPath).Trim();
        var fingerprint = PackageCrypto.KeyFingerprint(rootPub);
        using var root = PackageCrypto.ImportPublicKey(rootPub);
        if (!PackageCrypto.Verify(root, jsonBytes, signature))
        {
            Console.Error.WriteLine($"Revocation list {jsonPath} does NOT verify against root {fingerprint}");
            return false;
        }
        RevocationList? list;
        try { list = JsonSerializer.Deserialize(jsonBytes, RevocationJsonContext.Default.RevocationList); }
        catch (JsonException ex) { list = null; Console.Error.WriteLine(ex.Message); }
        if (list is null)
        {
            Console.Error.WriteLine($"Revocation list {jsonPath} verifies against root {fingerprint} but doesn't parse");
            return false;
        }
        if (RevocationListProblems(jsonBytes) is { Count: > 0 } problems)
        {
            Console.Error.WriteLine($"Revocation list {jsonPath} verifies against root {fingerprint}, but HexIDE would ignore "
                + $"some or all of it: {string.Join("; ", problems)}");
            return false;
        }
        Console.WriteLine($"Verified: revocation list issued {list.IssuedUtc} verifies against root {fingerprint}");
        return true;
    }

    /// <summary>
    /// What would make HexIDE ignore a revocation list, or part of it, without a word (#5315). That is JSON that isn't a
    /// list, a set that is null, an issue time it can't read (so the list is never the newest), or a key fingerprint that
    /// isn't 64 hex digits (so it revokes nothing). Empty when there is none.
    /// </summary>
    public static List<string> RevocationListProblems(byte[] json)
    {
        RevocationList? list;
        try { list = JsonSerializer.Deserialize(json, RevocationJsonContext.Default.RevocationList); }
        catch (JsonException ex) { return [$"it isn't a revocation list ({ex.Message})"]; }
        if (list?.Revoked is not { } revoked)
            return ["it isn't a revocation list: it has no 'revoked'"];
        var problems = new List<string>();
        if (!DateTimeOffset.TryParse(list.IssuedUtc, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out _))
            problems.Add($"its issuedUtc, '{list.IssuedUtc}', isn't a time, so HexIDE would never take it as the newest list");
        foreach (var (name, set) in new[] { ("manifestHashes", revoked.ManifestHashes), ("publisherIds", revoked.PublisherIds),
                     ("intermediateIds", revoked.IntermediateIds), ("keyFingerprints", revoked.KeyFingerprints) })
        {
            if (set is null)
                problems.Add($"'{name}' is null");
            else if (set.Any(entry => entry is null))
                problems.Add($"'{name}' holds a null");
        }
        foreach (var entry in revoked.KeyFingerprints ?? [])
            if (entry is not null && RevocationCheck.NormalizeKeyFingerprint(entry) is null)
                problems.Add($"'{entry}' in keyFingerprints isn't a key fingerprint: 64 hex digits, spaces allowed");
        return problems;
    }

    /// <summary>Issues a publisher's public key using an offline intermediate signing key.</summary>
    public static void SignPublisher(string rootPublicKeyPath, string intermediateKeyPath, string intermediateDir,
        string publisherId, string displayName, string publicKeyPath, string outDir, IReadOnlyList<string>? namespaces = null)
    {
        var signed = SignRecord(rootPublicKeyPath, intermediateKeyPath, intermediateDir, publisherId, displayName,
            () =>
            {
                using var publisher = ReadKey(publicKeyPath, privateKey: false, "publisher public key");
                return PackageCrypto.ExportPublicKey(publisher);
            }, namespaces);
        Directory.CreateDirectory(outDir);
        WriteNewFiles(outDir, new Dictionary<string, byte[]>
        {
            ["publisher.json"] = signed.Record,
            ["publisher.sig"] = Encoding.UTF8.GetBytes(signed.Signature),
        });
        VerifyWrittenChain(signed, intermediateDir, outDir);
        Console.WriteLine("Verified publisher record against the intermediate and supplied root public key");
    }

    /// <summary>A publisher record signed by the intermediate, with the chain it was checked against.</summary>
    internal sealed record SignedRecord(byte[] Record, string Signature, byte[] Intermediate, string IntermediateSignature,
        IntermediateRecord IntermediateRecord, string RootPublicKey);

    /// <summary>
    /// What sign-publisher and issue-publisher share (#5322): every input checked, the intermediate verified against the
    /// root and matched to its private key, then the record built and signed. Nothing is written. The publisher's public
    /// key is read last, after the other checks, as sign-publisher always has.
    /// </summary>
    internal static SignedRecord SignRecord(string rootPublicKeyPath, string intermediateKeyPath, string intermediateDir,
        string publisherId, string displayName, Func<string> publisherPublicKey, IReadOnlyList<string>? namespaces)
    {
        RequireIssuableNamespaces(namespaces);
        if (!PublisherId.IsValid(publisherId))
            throw new ArgumentException("invalid publisher id (expected 3–64 lowercase letters/digits joined by single dots or hyphens)");
        ValidateDisplayName(displayName);

        var interBytes = File.ReadAllBytes(Path.Combine(intermediateDir, "intermediate.json"));
        var interSig = File.ReadAllText(Path.Combine(intermediateDir, "intermediate.sig")).Trim();
        using var root = ReadKey(rootPublicKeyPath, privateKey: false, "root public key");
        if (!PackageCrypto.Verify(root, interBytes, interSig))
            throw new ArgumentException("intermediate signature does not verify against the supplied root");
        var inter = JsonSerializer.Deserialize(interBytes, AddinJsonContext.Default.IntermediateRecord)
                    ?? throw new ArgumentException("invalid intermediate record");
        if (!PublisherId.IsValid(inter.IntermediateId))
            throw new ArgumentException("invalid intermediate id");
        using var interPublic = PackageCrypto.ImportPublicKey(inter.PublicKey);
        RequireP256(interPublic, "intermediate public key");
        using var key = ReadKey(intermediateKeyPath, privateKey: true, "intermediate private key");
        if (PackageCrypto.ExportPublicKey(key) != PackageCrypto.ExportPublicKey(interPublic))
            throw new ArgumentException("intermediate private key does not match the intermediate record");
        var record = new PublisherRecord
        {
            PublisherId = publisherId,
            DisplayName = displayName,
            PublicKey = publisherPublicKey(),
            IntermediateId = inter.IntermediateId,
            Namespaces = namespaces?.Distinct(StringComparer.Ordinal).ToArray(),
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(record, AddinJsonContext.Default.PublisherRecord);
        return new SignedRecord(bytes, PackageCrypto.Sign(key, bytes), interBytes, interSig, inter,
            PackageCrypto.ExportPublicKey(root));
    }

    // Issued namespaces bind an add-in's protocol prefixes (#4258): never one core keeps, never one of the wrong shape. The
    // same rule for every record the packer signs: sign-publisher's, issue-publisher's and genkeys-release's (#5891).
    private static void RequireIssuableNamespaces(IReadOnlyList<string>? namespaces)
    {
        if (namespaces?.FirstOrDefault(ns => !PublisherNamespaces.IsUsable(ns)) is { } bad)
            throw new ArgumentException($"'{bad}' is not a namespace that can be issued: one is a name followed by '.', "
                + $"such as 'rdcore.', and '{PublisherNamespaces.Reserved}' is HexIDE's own");
    }

    // Reads back what was written and checks the chain again, so a write that went wrong can't pass for an issued record.
    internal static void VerifyWrittenChain(SignedRecord signed, string intermediateDir, string outDir)
    {
        using var root = PackageCrypto.ImportPublicKey(signed.RootPublicKey);
        using var interPublic = PackageCrypto.ImportPublicKey(signed.IntermediateRecord.PublicKey);
        if (!PackageCrypto.Verify(root, File.ReadAllBytes(Path.Combine(intermediateDir, "intermediate.json")),
                File.ReadAllText(Path.Combine(intermediateDir, "intermediate.sig")).Trim())
            || !PackageCrypto.Verify(interPublic, File.ReadAllBytes(Path.Combine(outDir, "publisher.json")),
                File.ReadAllText(Path.Combine(outDir, "publisher.sig")).Trim()))
            throw new InvalidOperationException("written publisher chain verification failed");
    }

    private static void ValidateDisplayName(string displayName)
    {
        if (!IsValidDisplayName(displayName))
            throw new ArgumentException(InvalidDisplayName);
    }

    public const string InvalidDisplayName =
        "invalid display name (expected 1–128 trimmed characters without control or invisible format characters)";

    // The trust inspector shows this name to users, so a bidi override or other invisible format character
    // (U+202E, U+200B, U+FEFF, ...) could make one publisher's name read as another's. Refuse them with the controls.
    // hexide-pack checks a typed name with this before it runs a command (#5555).
    public static bool IsValidDisplayName(string displayName) =>
        !(string.IsNullOrWhiteSpace(displayName) || displayName != displayName.Trim()
            || displayName.Length > 128 || displayName.Any(c => char.IsControl(c)
                || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Format
                    or System.Globalization.UnicodeCategory.LineSeparator
                    or System.Globalization.UnicodeCategory.ParagraphSeparator));

    /// <summary>Reads a base64 PKCS#8 P-256 private key, never echoing key material in a refusal.</summary>
    internal static ECDsa ReadPrivateKey(string path, string label) => ReadKey(path, privateKey: true, label);

    private static ECDsa ReadKey(string path, bool privateKey, string label)
    {
        try
        {
            var text = File.ReadAllText(path).Trim();
            var bytes = Convert.FromBase64String(text);
            var key = ECDsa.Create();
            try
            {
                int consumed;
                if (privateKey) key.ImportPkcs8PrivateKey(bytes, out consumed);
                else key.ImportSubjectPublicKeyInfo(bytes, out consumed);
                if (consumed != bytes.Length) throw new ArgumentException("trailing key data");
                RequireP256(key, label);
                return key;
            }
            catch { key.Dispose(); throw; }
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
        {
            // Key parser diagnostics must never echo key material.
            throw new ArgumentException($"invalid {label} (expected base64 ECDSA P-256 {(privateKey ? "PKCS#8" : "SPKI")})");
        }
    }

    private static void RequireP256(ECDsa key, string label)
    {
        if (key.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
            throw new ArgumentException($"invalid {label}: expected ECDSA P-256");
    }

    // verifyWritten runs once every file is written and closed. If it throws, the new files are removed, as for a failed
    // write.
    internal static void WriteNewFiles(string directory, Dictionary<string, byte[]> outputs, Action? verifyWritten = null)
    {
        var streams = new Dictionary<string, FileStream>();
        var completed = false;
        try
        {
            try
            {
                // Reserve every destination before writing, so a collision cannot replace part of a chain.
                foreach (var name in outputs.Keys)
                    streams.Add(name, new FileStream(Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write));
                foreach (var (name, bytes) in outputs)
                {
                    streams[name].Write(bytes);
                    streams[name].Flush(flushToDisk: true);
                }
            }
            finally
            {
                foreach (var stream in streams.Values)
                    stream.Dispose();
            }
            verifyWritten?.Invoke();
            completed = true;
        }
        finally
        {
            if (!completed)
                foreach (var name in streams.Keys)
                {
                    // Preserve the original failure if the filesystem also refuses cleanup.
                    try { File.Delete(Path.Combine(directory, name)); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
        }
    }

    public static void Pack(PackRequest r)
    {
        if (r.MinHexideVersion is { } minimum)
            _ = System.Version.Parse(minimum);

        var capabilities = JsonSerializer.SerializeToElement(r.Capabilities.Order(StringComparer.Ordinal).ToArray());
        if (!AddinCapabilities.IsValid(capabilities))
            throw new ArgumentException("invalid capabilities declaration", nameof(r));

        var keyPath = KeyPathOf(r);
        RequireKeyOfTheRecord(r.TrustDir, keyPath);
        RequireRootOfTheIntermediate(r.TrustDir);
        RequireKeyNotPacked(r, keyPath);
        var output = Path.TrimEndingDirectorySeparator(Path.GetFullPath(r.OutDir));
        RequireOwnedOutput(output, r.TrustDir, keyPath);
        var staging = output + "." + Guid.NewGuid().ToString("N") + ".staging";
        var previous = output + "." + Guid.NewGuid().ToString("N") + ".previous";
        Directory.CreateDirectory(staging);
        try
        {
            var count = WritePackage(r, staging, capabilities, keyPath);
            // Check again after staging: a user may have edited the old package while we built.
            RequireOwnedOutput(output, r.TrustDir, keyPath);
            var replacing = Directory.Exists(output);
            var previousPackage = Path.Combine(previous, "package");
            if (replacing)
            {
                Directory.CreateDirectory(previous);
                Directory.Move(output, previousPackage);
            }
            try { Directory.Move(staging, output); }
            catch
            {
                if (replacing)
                {
                    Directory.Move(previousPackage, output);
                    Directory.Delete(previous);
                }
                throw;
            }
            // Installation has committed. A cleanup failure must not turn a successful pack into
            // a reported failure with the old output gone. The container has no root manifest, so
            // any leftovers cannot be discovered as a second add-in by the IDE.
            if (replacing)
            {
                try { Directory.Delete(previous, recursive: true); }
                catch (IOException) { Console.Error.WriteLine(previous); }
                catch (UnauthorizedAccessException) { Console.Error.WriteLine(previous); }
            }
            Console.WriteLine($"Packed '{r.Id}' -> {r.OutDir} ({count} file(s))");
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    // Every package carries the root its chain was signed under, as root.pub, so a HexIDE that doesn't carry that root
    // can say which one it is (#5316). The trust folder's hexide-root.pub has to be the root that signed its intermediate,
    // or HexIDE would name a root the chain doesn't lead to: refused before anything is written.
    private static void RequireRootOfTheIntermediate(string trust)
    {
        var rootPath = Path.Combine(trust, "hexide-root.pub");
        var intermediatePath = Path.Combine(trust, "intermediate.json");
        if (!File.Exists(rootPath))
            throw new InvalidOperationException($"There's no hexide-root.pub in '{trust}'. It's the public root key your "
                + "intermediate was signed under, issued with your publisher record. Nothing was packed.");
        bool signed;
        try
        {
            using var root = PackageCrypto.ImportPublicKey(File.ReadAllText(rootPath).Trim());
            signed = PackageCrypto.Verify(root, File.ReadAllBytes(intermediatePath),
                File.ReadAllText(Path.Combine(trust, "intermediate.sig")).Trim());
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            throw new InvalidOperationException($"'{rootPath}' isn't a public key this tool can read. Nothing was packed.");
        }
        if (!signed)
            throw new InvalidOperationException($"'{intermediatePath}' isn't signed by '{rootPath}': they come from different "
                + "signing chains. Nothing was packed. Get the root and the intermediate from the same issue.");
    }

    private static string KeyPathOf(PackRequest r) => r.KeyFile ?? Path.Combine(r.TrustDir, "firstparty.key");

    // The trust folder's key has to be the one its publisher record names. A firstparty.key left over from an earlier
    // chain, or a release secret not yet changed along with the records, would otherwise sign packages that every HexIDE
    // trusting that record refuses, and nothing would fail until someone tried to load one (#4109). Checked before the
    // output is read or anything is written. The match is a signature the record's key accepts, imported and checked as
    // the IDE does, so pack refuses exactly what the IDE would: a record may encode the same key in other valid bytes.
    private static void RequireKeyOfTheRecord(string trust, string keyPath)
    {
        var recordPath = Path.Combine(trust, "publisher.json");
        if (!File.Exists(keyPath))
            throw new InvalidOperationException($"There's no key at '{keyPath}'. Give your publisher key with --key, or keep it "
                + "in the trust folder as firstparty.key. Nothing was packed.");
        ECDsa key;
        try
        {
            key = PackageCrypto.ImportPrivateKey(File.ReadAllText(keyPath).Trim());
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            // Never echo signing material from parser failures.
            throw new InvalidOperationException($"'{keyPath}' isn't a private key this tool can read. Nothing was packed.");
        }

        using (key)
        {
            var record = JsonSerializer.Deserialize(File.ReadAllBytes(recordPath), AddinJsonContext.Default.PublisherRecord);
            ECDsa named;
            try
            {
                named = PackageCrypto.ImportPublicKey(record?.PublicKey ?? throw new FormatException());
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                throw new InvalidOperationException($"'{recordPath}' names no public key this tool can read. Nothing was packed.");
            }

            using (named)
            {
                var probe = RandomNumberGenerator.GetBytes(32);
                if (PackageCrypto.Verify(named, probe, PackageCrypto.Sign(key, probe)))
                    return;
            }

            // The same fingerprints TRUST.md and the trust details show.
            throw new InvalidOperationException(
                $"'{keyPath}' isn't the key '{recordPath}' names: the key's public half is "
                + $"{PackageCrypto.KeyFingerprint(PackageCrypto.ExportPublicKey(key))}, and the record names "
                + $"{PackageCrypto.KeyFingerprint(record!.PublicKey)}. Nothing was packed. If this key is left over from an earlier "
                + "signing chain, remove it; otherwise get the current key for this record.");
        }
    }

    // A private key named among the package's own files would be published inside it. Only the files pack is told to
    // bundle are copied, so the key gets in only by being named, but a key kept beside the build output is one --include
    // away (#5318). A path match is the weakest form, because File.Copy follows links: a copy of the key, a symlink or a
    // hard link to it all have other paths. So each named file is read as File.Copy will read it, through any link, and
    // refused if it holds the key's text, as UTF-8 or UTF-16. The path is compared too, ignoring case, which also covers
    // a file named in another case on a case-insensitive disk. Neither message echoes the key.
    private static void RequireKeyNotPacked(PackRequest r, string keyPath)
    {
        var key = Path.GetFullPath(keyPath);
        var keyText = File.ReadAllText(keyPath).Trim();
        byte[][] forms = [Encoding.UTF8.GetBytes(keyText), Encoding.Unicode.GetBytes(keyText)];
        var named = new List<string> { r.Entry };
        named.AddRange(r.Include);
        if (!string.IsNullOrEmpty(r.Logo)) named.Add(r.Logo);
        foreach (var name in named)
        {
            var path = Path.GetFullPath(Path.Combine(r.SrcDir, name.Replace('\\', '/')));
            if (string.Equals(path, key, StringComparison.OrdinalIgnoreCase)
                || (File.Exists(path) && File.ReadAllBytes(path) is var bytes && forms.Any(form => bytes.AsSpan().IndexOf(form) >= 0)))
                throw new InvalidOperationException($"'{name}' is, or holds, your private key '{keyPath}', and it's named as a "
                    + "file to bundle, so the key would be published inside the package. Nothing was packed.");
        }
    }

    private static void RequireOwnedOutput(string output, string trust, string keyPath)
    {
        if (new DirectoryInfo(output).LinkTarget is not null)
            throw OutputRefusal(output, LinkedOutput);
        if (File.Exists(output)) throw OutputRefusal(output, UnownedOutput);
        if (!Directory.Exists(output)) return;

        var linked = false;
        try
        {
            var inventory = new HashSet<string>(StringComparer.Ordinal);
            void Scan(string directory)
            {
                foreach (var path in Directory.EnumerateFileSystemEntries(directory))
                {
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    {
                        linked = true;
                        throw new IOException(output);
                    }
                    inventory.Add(Path.GetRelativePath(output, path).Replace('\\', '/'));
                    if (Directory.Exists(path)) Scan(path);
                }
            }
            Scan(output);
            if (inventory.Count == 0) return;
            var manifestBytes = File.ReadAllBytes(Path.Combine(output, "addin.json"));
            using var key = PackageCrypto.ImportPrivateKey(File.ReadAllText(keyPath).Trim());
            if (!PackageCrypto.Verify(key, manifestBytes, File.ReadAllText(Path.Combine(output, "addin.sig"))))
                throw new IOException(output);
            var manifest = JsonSerializer.Deserialize(manifestBytes, AddinJsonContext.Default.AddinManifest);
            if (manifest?.Files is null) throw new IOException(output);
            var expected = new HashSet<string>(StringComparer.Ordinal) { "addin.json", "addin.sig" };
            foreach (var name in new[] { "publisher.json", "publisher.sig", "intermediate.json", "intermediate.sig" })
            {
                expected.Add(name);
                if (!File.ReadAllBytes(Path.Combine(output, name)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(trust, name))))
                    throw new IOException(output);
            }
            // A package from before #5316 has no root.pub, and is still this tool's own output to replace.
            if (inventory.Contains(PackageVerification.PackageRootFile))
            {
                expected.Add(PackageVerification.PackageRootFile);
                if (!File.ReadAllBytes(Path.Combine(output, PackageVerification.PackageRootFile)).AsSpan()
                        .SequenceEqual(File.ReadAllBytes(Path.Combine(trust, "hexide-root.pub"))))
                    throw new IOException(output);
            }
            foreach (var file in manifest.Files)
            {
                var name = file.Path.Replace('\\', '/');
                if (Path.IsPathRooted(name) || name.Split('/').Any(part => part is "" or "." or ".."))
                    throw new IOException(output);
                expected.Add(name);
                for (var slash = name.LastIndexOf('/'); slash >= 0; slash = name.LastIndexOf('/', slash - 1))
                    expected.Add(name[..slash]);
                if (PackageCrypto.Sha256Hex(File.ReadAllBytes(Path.Combine(output, name))) != file.Sha256)
                    throw new IOException(output);
            }
            if (!inventory.SetEquals(expected)) throw new IOException(output);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException or FormatException)
        {
            // Never echo signing material from parser failures.
            throw OutputRefusal(output, linked ? LinkedOutput : UnownedOutput);
        }
    }

    private const string LinkedOutput = "is or contains a link";
    private const string UnownedOutput = "is not unchanged output of this tool";

    private static IOException OutputRefusal(string output, string reason) =>
        new($"Output '{output}' {reason}. Nothing was changed. Choose another folder or move this one aside.");

    private static int WritePackage(PackRequest r, string destination, JsonElement capabilities, string keyPath)
    {
        var files = new List<AddinFileHash>();

        // HexIDE compares a package's names exactly and refuses two that differ only by case (#314), so they are refused here
        // first. Folders count too: on Windows both spellings land in one folder, under whichever came first.
        var spellings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in new[] { "addin.json", "addin.sig", "publisher.json", "publisher.sig", "intermediate.json",
                     "intermediate.sig", PackageVerification.PackageRootFile })
            spellings.Add(name, name);

        void CopyAndHash(string relName)
        {
            relName = relName.Replace('\\', '/');
            if (Path.IsPathRooted(relName) || relName.Contains(':') ||
                relName.Split('/').Any(part => part is "" or "." or ".."))
                throw new IOException(relName);
            for (var end = relName.IndexOf('/'); ; end = relName.IndexOf('/', end + 1))
            {
                var part = end < 0 ? relName : relName[..end];
                if (!spellings.TryAdd(part, part) && spellings[part] != part)
                    throw new InvalidOperationException($"'{part}' and '{spellings[part]}' differ only by case, and HexIDE refuses a "
                        + "package with both. Spell them the same way. Nothing was packed.");
                if (end < 0) break;
            }
            var dst = Path.Combine(destination, relName);
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(Path.Combine(r.SrcDir, relName), dst, overwrite: true);
            files.Add(new AddinFileHash
            {
                Path = relName.Replace('\\', '/'),
                Sha256 = PackageCrypto.Sha256Hex(File.ReadAllBytes(dst)),
            });
        }

        CopyAndHash(r.Entry);
        foreach (var inc in r.Include)
            CopyAndHash(inc);

        // The logo is just another hashed payload file. Copy it unless it was already included, so it is
        // listed in files[] exactly once and covered by the manifest signature + completeness check.
        var logoRel = string.IsNullOrEmpty(r.Logo) ? null : r.Logo.Replace('\\', '/');
        if (logoRel is not null && !files.Exists(f => string.Equals(f.Path, logoRel, StringComparison.Ordinal)))
            CopyAndHash(r.Logo!);

        var pubBytes = File.ReadAllBytes(Path.Combine(r.TrustDir, "publisher.json"));
        var pub = JsonSerializer.Deserialize(pubBytes, AddinJsonContext.Default.PublisherRecord)
                  ?? throw new InvalidOperationException("publisher.json in trust dir is invalid");

        var manifest = new AddinManifest
        {
            Schema = AddinManifest.CurrentSchema,
            Capabilities = capabilities,
            MinHexideVersion = r.MinHexideVersion,
            Id = r.Id,
            Title = r.Title,
            Description = r.Description,
            Version = r.Version,
            Author = r.Author,
            PublisherId = pub.PublisherId,
            Entry = r.Entry.Replace('\\', '/'),
            LogoPath = logoRel,
            Files = files.ToArray(),
        };
        var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, AddinJsonContext.Default.AddinManifest);
        File.WriteAllBytes(Path.Combine(destination, "addin.json"), manifestBytes);

        var keyB64 = File.ReadAllText(keyPath).Trim();
        using var key = PackageCrypto.ImportPrivateKey(keyB64);
        File.WriteAllText(Path.Combine(destination, "addin.sig"), PackageCrypto.Sign(key, manifestBytes));

        foreach (var f in new[] { "publisher.json", "publisher.sig", "intermediate.json", "intermediate.sig" })
            File.Copy(Path.Combine(r.TrustDir, f), Path.Combine(destination, f), overwrite: true);
        File.Copy(Path.Combine(r.TrustDir, "hexide-root.pub"), Path.Combine(destination, PackageVerification.PackageRootFile),
            overwrite: true);

        return files.Count;
    }
}
