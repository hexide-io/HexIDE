using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HexIDE.Addins;

/// <summary>A HexIDE-root-signed revocation list. Revokes by build (manifest hash), publisher, marketplace
/// intermediate, or signing key. Bundled (floor) and/or fetched; the freshest validly-signed list wins.</summary>
/// <remarks>Unknown fields are skipped and <see cref="Schema"/> is never checked, as in every build so far (measured on
/// v0.7.0, #5315). Keep it so: an older build that refused a list with a new field would keep its last list, and stop
/// updating, the first time a newer one used it. The other half of that rule (#315): the fields here are always written,
/// and a new kind of entry gets a field of its own. <see cref="Read"/> refuses a list whose entries it can't match, so
/// putting a new form of entry in one of these sets would stop this build updating.</remarks>
public sealed record RevocationList
{
    /// <summary>The largest list HexIDE will fetch, 4 MiB: over 50,000 revoked builds. The fetch runs before any add-in
    /// loads, so what a server sends has to be bounded (#315). The packer won't sign a larger one.</summary>
    public const int MaxBytes = 4 * 1024 * 1024;

    [JsonPropertyName("schema")]    public int Schema { get; init; } = 1;
    /// <summary>ISO-8601. The freshest validly-signed list (latest <c>issuedUtc</c>) is the active one.</summary>
    [JsonPropertyName("issuedUtc")] public string IssuedUtc { get; init; } = "";
    [JsonRequired]
    [JsonPropertyName("revoked")]   public RevokedSets Revoked { get; init; } = new();

    /// <summary>
    /// Whether the list says it was issued more than a day after <paramref name="now"/> (#315). The newest list wins, so one
    /// dated years ahead and signed with a stolen root key would hold off every genuine list until then. A field in the list
    /// can't bound that, since whoever signs it writes the field too. False for a time that can't be read.
    /// </summary>
    public bool IsDatedAhead(DateTimeOffset now) =>
        DateTimeOffset.TryParse(IssuedUtc, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var issued)
        && issued - now > TimeSpan.FromHours(24);

    /// <summary>
    /// Reads a list wholly or not at all (#315). Null, with at least one problem, when any part of it couldn't do what it
    /// says: it isn't a list, a set is missing, null or given twice, its issue time can't be read, or an entry could never
    /// match anything. The IDE refuses such a list and keeps the one it has, and the packer won't sign it, so both use this.
    /// Taken in part, a mistake in a newer list would quietly undo a revocation an earlier one made.
    /// </summary>
    /// <remarks>This says nothing about who signed the bytes: check the signature first.</remarks>
    public static RevocationList? Read(byte[] json, out IReadOnlyList<string> problems)
    {
        var found = new List<string>();
        problems = found;
        if (json.Length > MaxBytes)
        {
            found.Add($"it is {json.Length} bytes, and HexIDE reads no more than {MaxBytes}");
            return null;
        }
        RevocationList? list;
        try { list = JsonSerializer.Deserialize(json, RevocationJsonContext.Default.RevocationList); }
        catch (JsonException ex)
        {
            found.Add($"it isn't a revocation list ({ex.Message})");
            return null;
        }
        if (list?.Revoked is not { } revoked)
        {
            found.Add("it isn't a revocation list: it has no 'revoked'");
            return null;
        }
        if (!DateTimeOffset.TryParse(list.IssuedUtc, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out _))
            found.Add($"its issuedUtc, '{list.IssuedUtc}', isn't a time, so it can't be told from an older list");
        // A verified package's id is always valid, and its hash is always SHA-256 in hex, so nothing else could match.
        Check("manifestHashes", revoked.ManifestHashes, entry => RevocationCheck.NormalizeKeyFingerprint(entry) is not null
            && !entry.Contains(' '), "a build's hash: 64 hex digits");
        Check("publisherIds", revoked.PublisherIds, IsId, "a publisher id");
        Check("intermediateIds", revoked.IntermediateIds, IsId, "an intermediate id");
        Check("keyFingerprints", revoked.KeyFingerprints, entry => RevocationCheck.NormalizeKeyFingerprint(entry) is not null,
            "a key fingerprint: 64 hex digits, spaces allowed");
        return found.Count == 0 ? list : null;

        // Ids match whatever their case. ASCII first: the Kelvin sign lower-cases to k, but never matches one.
        static bool IsId(string entry) => System.Text.Ascii.IsValid(entry) && PublisherId.IsValid(entry.ToLowerInvariant());

        void Check(string name, string[]? set, Func<string, bool> canMatch, string kind)
        {
            if (set is null)
            {
                found.Add($"'{name}' is null");
                return;
            }
            foreach (var entry in set)
                if (entry is null)
                    found.Add($"'{name}' holds a null");
                else if (!canMatch(entry))
                    found.Add($"'{entry}' in {name} isn't {kind}, so it would revoke nothing");
        }
    }
}

public sealed record RevokedSets
{
    // Every list ever signed has these three, so one that lacks any has a misspelt name or isn't in this format (#315).
    [JsonRequired]
    [JsonPropertyName("manifestHashes")]  public string[] ManifestHashes { get; init; } = [];
    [JsonRequired]
    [JsonPropertyName("publisherIds")]    public string[] PublisherIds { get; init; } = [];
    [JsonRequired]
    [JsonPropertyName("intermediateIds")] public string[] IntermediateIds { get; init; } = [];
    /// <summary>
    /// Revoked signing keys, by SHA-256 fingerprint of the key's DER SubjectPublicKeyInfo (#5315): 64 hex digits, with
    /// case and spaces ignored, so the grouped form TRUST.md and Trust details show works as written. Checked against a
    /// package's publisher key and its intermediate's key, never the root's. Builds from before #5315 skip this field, so
    /// on them a key revocation does nothing; where that matters, revoke the publisher id as well.
    /// </summary>
    [JsonPropertyName("keyFingerprints")] public string[] KeyFingerprints { get; init; } = [];
}

[JsonSerializable(typeof(RevocationList))]
[JsonSourceGenerationOptions(WriteIndented = true, AllowDuplicateProperties = false)]
public partial class RevocationJsonContext : JsonSerializerContext;

/// <summary>Pure revocation decision for one package against a parsed list.</summary>
public static class RevocationCheck
{
    /// <summary>
    /// Returns the revocation reason, or null if not revoked. <b>Build</b> (manifest-hash) revocation
    /// applies to everyone — including a first-party build, so HexIDE can pull a bad release of its own
    /// add-in. It binds only a publisher who cooperates: packing the same files again gives another hash, so a hostile
    /// publisher is stopped by revoking the id or the key (#315). <b>Publisher</b> and <b>intermediate</b> revocation are
    /// identity-level and <b>exempt key-pinned first-party</b> add-ins, so a marketplace-key compromise can be killed
    /// without disabling the bundled first-party add-ins. Checks no key: callers that have the chain's keys use the
    /// overload that takes them.
    /// </summary>
    public static string? Reason(RevocationList list, string? manifestHash, string? publisherId,
                                 string? intermediateId, bool isFirstParty) =>
        Reason(list, manifestHash, publisherId, intermediateId, isFirstParty, null, null);

    /// <summary>
    /// Returns the revocation reason, or null if not revoked, checking the package's keys too (#5315). A revoked
    /// <b>publisher key</b> reaches every package it signed, first-party included: revoking the first-party key is a
    /// deliberate act about that key. A revoked <b>intermediate key</b> is identity-level, like an intermediate id, so it
    /// exempts first-party, and a stolen marketplace key can't switch off the bundled add-ins. The fingerprints are as
    /// <see cref="PackageCrypto.KeyFingerprint"/> gives them; any spacing and case match.
    /// </summary>
    public static string? Reason(RevocationList list, string? manifestHash, string? publisherId,
                                 string? intermediateId, bool isFirstParty,
                                 string? publisherKeyFingerprint, string? intermediateKeyFingerprint)
    {
        if (Contains(list.Revoked.ManifestHashes, manifestHash))
            return "build revoked";
        if (IsKeyRevoked(list, publisherKeyFingerprint))
            return "publisher key revoked";

        if (isFirstParty)
            return null;   // first-party is immune to identity-level (publisher/intermediate) revocation

        if (Contains(list.Revoked.PublisherIds, publisherId))
            return "publisher revoked";
        if (Contains(list.Revoked.IntermediateIds, intermediateId))
            return "intermediate revoked";
        if (IsKeyRevoked(list, intermediateKeyFingerprint))
            return "intermediate key revoked";
        return null;
    }

    /// <summary>Whether the list revokes the key with this fingerprint (#5315). False for a fingerprint that isn't 64 hex
    /// digits once spaces are dropped, and an entry in the list that isn't one never matches.</summary>
    public static bool IsKeyRevoked(RevocationList list, string? keyFingerprint)
    {
        if (NormalizeKeyFingerprint(keyFingerprint) is not { } key)
            return false;
        foreach (var entry in list.Revoked.KeyFingerprints)
            if (string.Equals(NormalizeKeyFingerprint(entry), key, StringComparison.Ordinal))
                return true;
        return false;
    }

    /// <summary>A key fingerprint as 64 upper-case hex digits, with its spaces dropped, or null when it isn't one.</summary>
    public static string? NormalizeKeyFingerprint(string? fingerprint)
    {
        if (fingerprint is null)
            return null;
        var digits = fingerprint.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        if (digits.Length != 64)
            return null;
        foreach (var c in digits)
            if (c is not (>= '0' and <= '9' or >= 'A' and <= 'F'))
                return null;
        return digits;
    }

    private static bool Contains(string[] set, string? value)
    {
        if (string.IsNullOrEmpty(value))
            return false;
        foreach (var s in set)
            if (string.Equals(s, value, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }
}
