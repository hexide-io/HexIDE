using System;
using System.Collections.Generic;

namespace HexIDE.Addins;

/// <summary>
/// The IDE's baked-in trust anchors (embedded <c>hexide-root.pub</c> / <c>hexide-firstparty.pub</c>) and
/// their key fingerprints. The fingerprints are the <b>canonical values HexIDE publishes</b> (TRUST.md
/// and the About dialog) so a user can confirm out of band that this binary trusts the genuine root and
/// first-party key — the anchor the whole trust-chain inspector compares back to.
/// </summary>
internal static class TrustAnchors
{
    private static readonly Lazy<string?> s_root = new(() => TrustResources.ReadText("hexide-root.pub"));
    private static readonly Lazy<string?> s_firstParty = new(() => TrustResources.ReadText("hexide-firstparty.pub"));

    public static string? RootPublicKey => s_root.Value;
    public static string? FirstPartyPublicKey => s_firstParty.Value;

    public static string? RootFingerprint => s_root.Value is { } k ? PackageCrypto.KeyFingerprint(k) : null;
    public static string? FirstPartyFingerprint => s_firstParty.Value is { } k ? PackageCrypto.KeyFingerprint(k) : null;

    /// <summary>The fingerprints of the roots HexIDE used before and has retired, as <see cref="PackageCrypto.KeyFingerprint"/>
    /// writes them. <b>Not trust anchors:</b> nothing verifies against them, and a package signed under one is refused. They
    /// only let the refusal say that its publisher needs to sign it again (#6360). Replacing <c>hexide-root.pub</c> adds the
    /// old root's fingerprint here.</summary>
    public static IReadOnlyList<string> RetiredRootFingerprints { get; } =
    [
        // The alpha root, up to 0.11.0 (#4109).
        "DF36 B067 BF3A C047 CC28 B9E4 D5D4 B323 A491 84D4 C28E B0ED F9E8 9928 89D3 F491",
    ];
}
