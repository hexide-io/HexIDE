using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using HexIDE.IO;

namespace HexIDE.Addins;

/// <summary>
/// Pure verification of a signed add-in package directory against a supplied root public key.
/// Independent of the host and of where the root key comes from, so it is fully unit-testable with an
/// ephemeral chain. The IDE wraps this with its baked-in root (see <c>HexIDE.Addins.PackageVerifier</c>).
///
/// Signatures are checked over the <b>raw bytes on disk</b> (never a re-serialization), so there is no
/// canonical-form coupling between signer and verifier. Order: parse manifest → check compatibility → verify intermediate
/// (by root) → verify publisher (by intermediate) → verify manifest (by publisher) → hash every file.
/// </summary>
public static class PackageVerification
{
    /// <summary>The signing envelope (manifest + chain + signatures) — present in every package and
    /// therefore not part of the hashed payload inventory.</summary>
    private static readonly HashSet<string> s_envelopeFiles = new(StringComparer.Ordinal)
    {
        "addin.json", "addin.sig",
        "publisher.json", "publisher.sig",
        "intermediate.json", "intermediate.sig",
        PackageRootFile,
    };

    /// <summary>The root public key the package says its chain was signed under (#5316). It is a claim, never trusted:
    /// the embedded root alone decides. It is read only to explain a refusal, and only once the chain verifies under it.</summary>
    public const string PackageRootFile = "root.pub";

    public static Version RunningVersion { get; } = typeof(PackageVerification).Assembly.GetName().Version!;

    public static PackageVerificationResult Verify(string packageDirectory, string? rootPublicKeyBase64,
                                                   string? firstPartyPublicKeyBase64 = null)
    {
        // Before the first read. Opening a link, or even asking whether what it names is there, reaches that place, another
        // computer included, and this runs at every start for packages that end up refused too (#7804).
        try
        {
            if (FirstLink(packageDirectory) is { } link)
                return new(PackageVerdict.Untrusted, null, null, null, $"'{link}' is a link, and a package may not hold one")
                    { LinkInPackage = link };
        }
        catch (DirectoryNotFoundException) { return new(PackageVerdict.Untrusted, null, null, null, "addin.json not found"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new(PackageVerdict.Untrusted, null, null, null, $"package not fully enumerable: {ex.Message}");
        }

        var manifestPath = Path.Combine(packageDirectory, "addin.json");
        if (!File.Exists(manifestPath))
            return new(PackageVerdict.Untrusted, null, null, null, "addin.json not found");

        byte[] manifestBytes;
        AddinManifest? manifest;
        try
        {
            manifestBytes = File.ReadAllBytes(manifestPath);
            manifest = JsonSerializer.Deserialize(manifestBytes, AddinJsonContext.Default.AddinManifest);
        }
        catch (Exception ex)
        {
            return new(PackageVerdict.Untrusted, null, null, null, $"addin.json unreadable: {ex.Message}");
        }

        // Content identity of the package (the consent key) — computed as soon as the bytes are read,
        // so EVERY manifest-bearing result carries a non-null hash and the consent gate can never key
        // on an empty string.
        var manifestHash = PackageCrypto.Sha256Hex(manifestBytes);

        if (manifest is null || string.IsNullOrEmpty(manifest.Entry))
            return new(PackageVerdict.Untrusted, manifest, null, null, "addin.json invalid (no entry)") { ManifestHash = manifestHash };
        if (!manifest.ListsItsFiles)
            return new(PackageVerdict.Untrusted, manifest, null, null, "addin.json invalid (no list of its files)") { ManifestHash = manifestHash };

        // Carry the manifest + hash on every result so developer mode can still resolve and identify
        // the entry even when verification fails.
        PackageVerificationResult Untrusted(string error) =>
            new(PackageVerdict.Untrusted, manifest, null, null, error) { ManifestHash = manifestHash };

        // Defense in depth: a signed manifest must never be able to steer a load OUTSIDE its package.
        // The entry and every listed file are combined with the package dir at hash time (below) and at
        // load time (AddinRegistry.LoadEntry / AddinLoadContext), where a rooted, absolute, or "..".bearing
        // path would escape via Path.Combine. Reject such an entry up-front so no downstream Path.Combine
        // ever sees an unsafe value — even from an otherwise-valid signature.
        if (!IsSafeRelative(manifest.Entry.Replace('\\', '/')))
            return Untrusted("entry path is not a safe package-relative path");

        PackageVerificationResult Incompatible(string error) =>
            new(PackageVerdict.Incompatible, manifest, null, null, error) { ManifestHash = manifestHash };

        if (manifest.Schema > AddinManifest.CurrentSchema)
            return Incompatible($"requires manifest schema {manifest.Schema}; this build supports {AddinManifest.CurrentSchema}");
        if (manifest.Schema >= 2 && !AddinCapabilities.IsValid(manifest.Capabilities))
            return Incompatible("invalid capabilities declaration");
        if (manifest.MinHexideVersion is { } minimum)
        {
            if (!Version.TryParse(minimum, out var required))
                return Incompatible($"invalid minHexideVersion: {minimum}");
            // Missing build/revision components mean zero, so 1.4 and 1.4.0 compare equally.
            required = new Version(required.Major, required.Minor, Math.Max(0, required.Build), Math.Max(0, required.Revision));
            if (required > RunningVersion)
                return Incompatible($"built for HexIDE {minimum} or later; this is {RunningVersion.ToString(3)}");
        }

        if (string.IsNullOrEmpty(rootPublicKeyBase64))
            return Untrusted("no root public key available");

        if (!TryReadBytes(packageDirectory, "intermediate.json", out var interBytes)) return Untrusted("intermediate.json missing");
        if (!TryReadText(packageDirectory, "intermediate.sig", out var interSig))     return Untrusted("intermediate.sig missing");
        if (!TryReadBytes(packageDirectory, "publisher.json", out var pubBytes))       return Untrusted("publisher.json missing");
        if (!TryReadText(packageDirectory, "publisher.sig", out var pubSig))           return Untrusted("publisher.sig missing");
        if (!TryReadText(packageDirectory, "addin.sig", out var addinSig))             return Untrusted("addin.sig missing");

        // 1. intermediate record signed by the root. When it isn't, the package may still be signed under a root this
        // build doesn't carry: a newer HexIDE's, or a forger's own. Verification then goes on under the package's own root
        // only to tell that apart from a broken chain, and the package is refused either way (#5316).
        string? unrecognisedRoot = null;
        try
        {
            using var root = PackageCrypto.ImportPublicKey(rootPublicKeyBase64);
            if (!PackageCrypto.Verify(root, interBytes, interSig))
            {
                unrecognisedRoot = UnrecognisedRootFingerprint(packageDirectory, rootPublicKeyBase64, interBytes, interSig);
                if (unrecognisedRoot is null) return Untrusted("intermediate signature invalid");
            }
        }
        catch (Exception ex) { return Untrusted($"root key error: {ex.Message}"); }

        IntermediateRecord? inter;
        try { inter = JsonSerializer.Deserialize(interBytes, AddinJsonContext.Default.IntermediateRecord); }
        catch (Exception ex) { return Untrusted($"intermediate.json unreadable: {ex.Message}"); }
        if (inter is null || string.IsNullOrEmpty(inter.PublicKey)) return Untrusted("intermediate.json invalid");
        // Revocation matches ids, so a signed record without a proper one could never be revoked by it (#315). The packer
        // has never issued one.
        if (!HexIDE.Addins.PublisherId.IsValid(inter.IntermediateId)) return Untrusted("intermediate.json has no valid intermediateId");

        // 2. publisher record signed by the intermediate.
        try
        {
            using var interKey = PackageCrypto.ImportPublicKey(inter.PublicKey);
            if (!PackageCrypto.Verify(interKey, pubBytes, pubSig)) return Untrusted("publisher signature invalid");
        }
        catch (Exception ex) { return Untrusted($"intermediate key error: {ex.Message}"); }

        PublisherRecord? pub;
        try { pub = JsonSerializer.Deserialize(pubBytes, AddinJsonContext.Default.PublisherRecord); }
        catch (Exception ex) { return Untrusted($"publisher.json unreadable: {ex.Message}"); }
        if (pub is null || string.IsNullOrEmpty(pub.PublicKey)) return Untrusted("publisher.json invalid");
        if (!HexIDE.Addins.PublisherId.IsValid(pub.PublisherId)) return Untrusted("publisher.json has no valid publisherId");

        if (!string.Equals(pub.IntermediateId, inter.IntermediateId, StringComparison.Ordinal))
            return Untrusted("publisher record does not reference this intermediate");
        if (!string.Equals(manifest.PublisherId, pub.PublisherId, StringComparison.Ordinal))
            return Untrusted("manifest publisherId does not match the publisher record");

        // 3. manifest signed by the publisher.
        try
        {
            using var pubKey = PackageCrypto.ImportPublicKey(pub.PublicKey);
            if (!PackageCrypto.Verify(pubKey, manifestBytes, addinSig)) return Untrusted("addin signature invalid");
        }
        catch (Exception ex) { return Untrusted($"publisher key error: {ex.Message}"); }

        // 4. integrity: every listed file exists and matches its hash; the entry must be listed.
        var entryListed = false;
        // Names are compared exactly, never folded (#314). On a case-sensitive disk a folded match lets an unlisted libfoo.so
        // pass as the listed LIBFOO.so, and native probing finds it by name.
        var listed = new HashSet<string>(StringComparer.Ordinal);
        var spellings = s_envelopeFiles.ToDictionary(name => name, StringComparer.OrdinalIgnoreCase);
        foreach (var f in manifest.Files)
        {
            var rel = f.Path;

            // Same traversal guard as the entry: a listed payload path must stay inside the package, or
            // the hash below (and any later native/managed probe of that path) would reach outside it.
            if (!IsSafeRelative(rel.Replace('\\', '/')))
                return Untrusted($"unsafe file path in manifest: {f.Path}");
            if (!IsNormalised(rel))
                return Untrusted($"file path in manifest isn't in its plain form: {f.Path}");

            // Two names that differ only by case are two files on one disk and one file on another, so what was hashed would
            // depend on the machine.
            if (!spellings.TryAdd(rel, rel) && spellings[rel] != rel)
                return Untrusted($"file names differ only by case: {spellings[rel]} and {rel}");

            listed.Add(rel);

            var filePath = Path.Combine(packageDirectory, f.Path);
            if (!File.Exists(filePath)) return Untrusted($"listed file missing: {f.Path}");

            string actual;
            try { actual = PackageCrypto.Sha256Hex(File.ReadAllBytes(filePath)); }
            catch (Exception ex) { return Untrusted($"cannot hash {f.Path}: {ex.Message}"); }

            if (!string.Equals(actual, f.Sha256, StringComparison.OrdinalIgnoreCase))
                return Untrusted($"hash mismatch: {f.Path}");

            if (string.Equals(rel, manifest.Entry, StringComparison.Ordinal))
                entryListed = true;
        }
        if (!entryListed) return Untrusted("entry assembly is not in the manifest file list");

        // 5. completeness: the manifest must be a FULL inventory of the package. Any payload file that
        // is not listed (and therefore not hash-verified) is rejected, so nothing unverified — e.g. a
        // dependency smuggled in for deps.json/native probing to pick up — can exist to be loaded.
        IEnumerable<string> packageFiles;
        try
        {
            // Materialize the enumeration inside the guard: EnumerateFiles is lazy, and an inaccessible subdirectory
            // or a MAX_PATH-exceeding nested path throws DURING iteration — which must become Untrusted, not a crash.
            packageFiles = Directory.EnumerateFiles(packageDirectory, "*", SearchOption.AllDirectories).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return Untrusted($"package not fully enumerable: {ex.Message}");
        }
        foreach (var file in packageFiles)
        {
            // Only this system's own separator becomes '/'. On Linux a backslash is part of a file's name.
            var rel = Path.GetRelativePath(packageDirectory, file).Replace(Path.DirectorySeparatorChar, '/');
            if (s_envelopeFiles.Contains(rel) || listed.Contains(rel)) continue;
            return Untrusted($"unlisted file in package: {rel}");
        }

        // Every check below the root passed, but the root is the package's own, not this build's. Refused like any other
        // untrusted package; only the reason differs, so the IDE can say which root the chain leads to.
        if (unrecognisedRoot is not null)
            return Untrusted("signed under a root this HexIDE doesn't carry") with { UnrecognisedRootFingerprint = unrecognisedRoot };

        // First-party is pinned to the publisher's KEY, not the publisherId string: only a package
        // signed by the first-party private key (which only HexIDE holds) matches.
        var isFirstParty = IsSameKey(pub.PublicKey, firstPartyPublicKeyBase64);

        // Logo: honour the manifest's logoPath ONLY when it names a listed (hence hash-verified),
        // in-package, traversal-free file. A logoPath that is rooted, contains "..", or is not in the
        // verified inventory is silently dropped — the add-in still loads, just without a logo. This is
        // what lets the UI decode <package>/<LogoPath> safely: it can never point outside the package or
        // at an unverified file.
        string? logoPath = null;
        if (!string.IsNullOrEmpty(manifest.LogoPath))
        {
            var logoRel = manifest.LogoPath;
            if (IsSafeRelative(logoRel) && listed.Contains(logoRel))
                logoPath = logoRel;
        }

        // The verified signing chain, for the trust-chain inspector. Built only here (a Verified result),
        // from records we just cryptographically checked: every value is an IDE-computed fact.
        var chain = new TrustChain
        {
            BuildVersion = manifest.Version,
            BuildHash = manifestHash,
            IsFirstParty = isFirstParty,
            Publisher = new TrustLink(pub.DisplayName, pub.PublisherId, PackageCrypto.KeyFingerprint(pub.PublicKey)),
            Intermediate = new TrustLink(inter.DisplayName, inter.IntermediateId, PackageCrypto.KeyFingerprint(inter.PublicKey)),
            Root = new TrustLink("HexIDE root", "", PackageCrypto.KeyFingerprint(rootPublicKeyBase64!)),
        };

        return new(PackageVerdict.Verified, manifest, pub.DisplayName, pub.PublisherId, null)
        {
            ManifestHash = manifestHash,
            IsFirstParty = isFirstParty,
            IntermediateId = inter.IntermediateId,
            LogoPath = logoPath,
            Chain = chain,
            VerifiedDeclaration = new AddinCapabilityDeclaration(manifest, manifestHash),
            // From the record whose signature was checked above, never from the manifest (#4258).
            PublisherNamespaces = HexIDE.Addins.PublisherNamespaces.From(pub.Namespaces),
        };
    }

    /// <summary>
    /// The fingerprint of the package's own root key, when the intermediate's signature verifies under it; otherwise null.
    /// A forger can copy a real root's public key into a package to borrow its fingerprint, but can't make the signature
    /// verify under it, so a fingerprint shown here is one the chain really was signed under. The embedded root's own key
    /// yields null: the signature has already failed under it.
    /// </summary>
    private static string? UnrecognisedRootFingerprint(string packageDirectory, string embeddedRoot, byte[] interBytes, string interSig)
    {
        if (!TryReadText(packageDirectory, PackageRootFile, out var packageRoot) || string.IsNullOrWhiteSpace(packageRoot))
            return null;
        packageRoot = packageRoot.Trim();
        try
        {
            if (string.Equals(PackageCrypto.KeyFingerprint(packageRoot), PackageCrypto.KeyFingerprint(embeddedRoot), StringComparison.Ordinal))
                return null;
            using var key = PackageCrypto.ImportPublicKey(packageRoot);
            return PackageCrypto.Verify(key, interBytes, interSig) ? PackageCrypto.KeyFingerprint(packageRoot) : null;
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// The first link anywhere in the package, as a path within it, or null when there is none. The listing follows none. The
    /// package's own folder may be a link: that's the folder the user installed. A folder with no manifest isn't a package, so
    /// it is searched no further.
    /// </summary>
    private static string? FirstLink(string packageDirectory)
    {
        var entries = FolderEntries.List(packageDirectory);
        if (!entries.Exists(entry => string.Equals(Path.GetFileName(entry.Path), "addin.json", StringComparison.OrdinalIgnoreCase)))
            return null;
        var folders = new Stack<string>();
        while (true)
        {
            foreach (var entry in entries)
            {
                if (Links.IsLink(entry))
                    return Path.GetRelativePath(packageDirectory, entry.Path).Replace('\\', '/');
                if (entry.IsDirectory)
                    folders.Push(entry.Path);
            }
            if (!folders.TryPop(out var next))
                return null;
            entries = FolderEntries.List(next);
        }
    }

    /// <summary>A safe package-relative path: not rooted, not absolute, and with no <c>..</c> segment that
    /// could escape the package directory.</summary>
    private static bool IsSafeRelative(string rel)
    {
        if (string.IsNullOrEmpty(rel) || rel.StartsWith('/') || Path.IsPathRooted(rel))
            return false;
        foreach (var segment in rel.Split('/'))
            if (segment == "..")
                return false;
        return true;
    }

    /// <summary>The one form the packer writes: <c>/</c> between parts, no empty, <c>.</c> or <c>..</c> part, and no
    /// <c>:</c>, which names an alternate stream on Windows. Each file then has one spelling, so no two can fold together.</summary>
    private static bool IsNormalised(string rel) =>
        !rel.Contains('\\') && !rel.Contains(':') && rel.Split('/').All(part => part is not ("" or "." or ".."));

    /// <summary>Whether both are the same key, however each was encoded. False when the pinned key is absent or unreadable.</summary>
    private static bool IsSameKey(string key, string? pinned)
    {
        if (string.IsNullOrEmpty(pinned))
            return false;
        try
        {
            return string.Equals(PackageCrypto.KeyFingerprint(key), PackageCrypto.KeyFingerprint(pinned), StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or FormatException)
        {
            return false;
        }
    }

    private static bool TryReadBytes(string dir, string name, out byte[] bytes)
    {
        var path = Path.Combine(dir, name);
        try
        {
            if (File.Exists(path)) { bytes = File.ReadAllBytes(path); return true; }
        }
        // A locked/unreadable envelope file (e.g. AV holding a scan lock on first launch) is treated as missing →
        // Untrusted, never an exception that unwinds through IDE startup.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        bytes = [];
        return false;
    }

    private static bool TryReadText(string dir, string name, out string text)
    {
        var path = Path.Combine(dir, name);
        try
        {
            if (File.Exists(path)) { text = File.ReadAllText(path).Trim(); return true; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        text = "";
        return false;
    }
}
