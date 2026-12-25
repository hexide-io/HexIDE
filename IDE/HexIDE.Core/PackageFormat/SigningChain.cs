using System.Security.Cryptography;
using System.Text.Json;
using HexIDE.Addins;

namespace HexIDE.PackageFormat;

/// <summary>
/// The signatures that say who made a manifest: the root signed the intermediate's record, the intermediate the publisher's, and the
/// publisher the manifest. It works on the bytes as they were read, never on a record written out again, so signer and verifier need
/// to agree on no form but the bytes. An add-in's folder and a package's archive share it; each reads the files its own way.
/// </summary>
internal static class SigningChain
{
    /// <summary>The bytes that are signed, each with its signature. A package's manifest is signed with a line before it, which
    /// <see cref="PackageEnvelope.SignedBytes"/> gives.</summary>
    internal sealed record Envelope(byte[] Manifest, string ManifestSignature, byte[] Publisher, string PublisherSignature,
        byte[] Intermediate, string IntermediateSignature);

    /// <summary>Records whose signatures hold. With <paramref name="UnrecognisedRoot"/> they hold under a root this HexIDE doesn't
    /// carry, whose fingerprint that is, so whatever they sign is refused all the same.</summary>
    internal sealed record Signed(PublisherRecord Publisher, IntermediateRecord Intermediate, string? UnrecognisedRoot)
    {
        /// <summary>The chain as the trust-chain inspector shows it. Every value comes from a record whose signature held.</summary>
        internal TrustChain Describe(string buildVersion, string buildHash, bool isFirstParty, string rootPublicKey) => new()
        {
            BuildVersion = buildVersion,
            BuildHash = buildHash,
            IsFirstParty = isFirstParty,
            Publisher = new TrustLink(Publisher.DisplayName, Publisher.PublisherId, PackageCrypto.KeyFingerprint(Publisher.PublicKey)),
            Intermediate = new TrustLink(Intermediate.DisplayName, Intermediate.IntermediateId, PackageCrypto.KeyFingerprint(Intermediate.PublicKey)),
            Root = new TrustLink("HexIDE root", "", PackageCrypto.KeyFingerprint(rootPublicKey)),
        };
    }

    /// <summary>Checks each signature under the one above it, starting from <paramref name="rootPublicKey"/>.</summary>
    /// <param name="kind">What the manifest is of, as a refusal names it.</param>
    /// <param name="manifestPublisherId">Who the manifest says published it, which the publisher's record must agree with.</param>
    /// <param name="claimedRoot">The root key that came with the envelope, asked for only when the embedded one didn't sign it.</param>
    /// <returns>The records, or why they can't be relied on.</returns>
    internal static (string? Error, Signed? Signed) Check(Envelope envelope, string kind, string? manifestPublisherId, string rootPublicKey,
        Func<string?> claimedRoot)
    {
        // When the root didn't sign the intermediate, the package may still be signed under a root this build doesn't carry: a newer
        // HexIDE's, or a forger's own. Checking then goes on under the package's own root only to tell that apart from a broken
        // chain, and the package is refused either way (#5316).
        string? unrecognisedRoot = null;
        try
        {
            using var root = PackageCrypto.ImportPublicKey(rootPublicKey);
            if (!PackageCrypto.Verify(root, envelope.Intermediate, envelope.IntermediateSignature))
            {
                unrecognisedRoot = UnrecognisedRoot(claimedRoot(), rootPublicKey, envelope);
                if (unrecognisedRoot is null) return Refused("intermediate signature invalid");
            }
        }
        catch (Exception ex) { return Refused($"root key error: {ex.Message}"); }

        IntermediateRecord? intermediate;
        try { intermediate = JsonSerializer.Deserialize(envelope.Intermediate, AddinJsonContext.Default.IntermediateRecord); }
        catch (Exception ex) { return Refused($"intermediate.json unreadable: {ex.Message}"); }
        if (intermediate is null || string.IsNullOrEmpty(intermediate.PublicKey)) return Refused("intermediate.json invalid");
        // Revocation matches ids, so a signed record without a proper one could never be revoked by it (#315). The packer
        // has never issued one.
        if (!HexIDE.Addins.PublisherId.IsValid(intermediate.IntermediateId)) return Refused("intermediate.json has no valid intermediateId");

        try
        {
            using var key = PackageCrypto.ImportPublicKey(intermediate.PublicKey);
            if (!PackageCrypto.Verify(key, envelope.Publisher, envelope.PublisherSignature)) return Refused("publisher signature invalid");
        }
        catch (Exception ex) { return Refused($"intermediate key error: {ex.Message}"); }

        PublisherRecord? publisher;
        try { publisher = JsonSerializer.Deserialize(envelope.Publisher, AddinJsonContext.Default.PublisherRecord); }
        catch (Exception ex) { return Refused($"publisher.json unreadable: {ex.Message}"); }
        if (publisher is null || string.IsNullOrEmpty(publisher.PublicKey)) return Refused("publisher.json invalid");
        if (!HexIDE.Addins.PublisherId.IsValid(publisher.PublisherId)) return Refused("publisher.json has no valid publisherId");

        if (!string.Equals(publisher.IntermediateId, intermediate.IntermediateId, StringComparison.Ordinal))
            return Refused("publisher record does not reference this intermediate");
        if (!string.Equals(manifestPublisherId, publisher.PublisherId, StringComparison.Ordinal))
            return Refused("manifest publisherId does not match the publisher record");

        try
        {
            using var key = PackageCrypto.ImportPublicKey(publisher.PublicKey);
            if (!PackageCrypto.Verify(key, envelope.Manifest, envelope.ManifestSignature)) return Refused($"{kind} signature invalid");
        }
        catch (Exception ex) { return Refused($"publisher key error: {ex.Message}"); }

        return (null, new Signed(publisher, intermediate, unrecognisedRoot));

        static (string?, Signed?) Refused(string error) => (error, null);
    }

    /// <summary>Whether both are the same key, however each was encoded. False when the pinned key is absent or unreadable.</summary>
    internal static bool IsSameKey(string key, string? pinned)
    {
        if (string.IsNullOrEmpty(pinned))
            return false;
        try
        {
            return string.Equals(PackageCrypto.KeyFingerprint(key), PackageCrypto.KeyFingerprint(pinned), StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// The fingerprint of the root key the package brought, when the intermediate's signature verifies under it; otherwise null.
    /// A forger can copy a real root's public key into a package to borrow its fingerprint, but can't make the signature verify
    /// under it, so a fingerprint given here is one the chain really was signed under. The embedded root's own key yields null: the
    /// signature has already failed under it.
    /// </summary>
    private static string? UnrecognisedRoot(string? claimed, string embeddedRoot, Envelope envelope)
    {
        if (string.IsNullOrWhiteSpace(claimed))
            return null;
        claimed = claimed.Trim();
        try
        {
            if (string.Equals(PackageCrypto.KeyFingerprint(claimed), PackageCrypto.KeyFingerprint(embeddedRoot), StringComparison.Ordinal))
                return null;
            using var key = PackageCrypto.ImportPublicKey(claimed);
            return PackageCrypto.Verify(key, envelope.Intermediate, envelope.IntermediateSignature) ? PackageCrypto.KeyFingerprint(claimed) : null;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }
    }
}
