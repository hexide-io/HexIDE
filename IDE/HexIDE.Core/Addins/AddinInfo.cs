namespace HexIDE.Addins;

/// <summary>
/// Public, read-only view of an installed add-in. For a signed package, <see cref="AssemblyPath"/> is
/// the package directory and the metadata comes from the (verified) manifest. <see cref="Publisher"/>
/// is the verified publisher display name, or empty for an unsigned/developer-mode add-in.
/// <see cref="ManifestHash"/> is the package's content identity (also the consent key).
/// </summary>
public record AddinInfo(
    string AssemblyPath,
    string Title,
    string Description,
    string Version,
    string Author,
    string Publisher = "",
    string Id = "",
    string ManifestHash = "",
    string? LogoPath = null,
    TrustChain? Chain = null)
{
    /// <summary>Verified build declaration for consent/disclosure consumers, not host-use telemetry.</summary>
    public AddinCapabilityDeclaration? VerifiedDeclaration { get; init; }

    /// <summary>The namespaces its verified publisher record issues (<see cref="PublisherNamespaces"/>); null when the record
    /// carries none, or the add-in isn't verified.</summary>
    public string[]? PublisherNamespaces { get; init; }

    public AddinMessage? LoadError { get; init; }

    public AddinMessage? CompatibilityMessage { get; init; }

    public string? CompatibilityError { get; init; }

    /// <summary>For a refused package whose chain verifies only under the root it carries: that root's fingerprint
    /// (<see cref="PackageVerificationResult.UnrecognisedRootFingerprint"/>, #5316). Null otherwise.</summary>
    public string? UnrecognisedRootFingerprint { get; init; }

    /// <summary>True when that root is one HexIDE used before and has retired
    /// (<see cref="PackageVerificationResult.UnrecognisedRootIsRetired"/>, #6360).</summary>
    public bool UnrecognisedRootIsRetired { get; init; }
}

public enum AddinStatus
{
    /// <summary>Verified package, consented (or first-party), loaded and initialized.</summary>
    Loaded,

    /// <summary>Verification or initialization failed.</summary>
    Error,

    /// <summary>Disabled by the user (enable/disable axis); not loaded this session.</summary>
    Disabled,

    /// <summary>Signature missing/invalid and developer mode is off — refused.</summary>
    Untrusted,

    /// <summary>Loaded via developer mode despite a missing/invalid signature.</summary>
    DeveloperUnsigned,

    /// <summary>Verified (or dev-unsigned) but awaiting the user's first-load consent — not loaded yet.</summary>
    AwaitingConsent,

    /// <summary>The user blocked this add-in at the consent prompt — not loaded.</summary>
    ConsentDenied,

    /// <summary>Revoked by the HexIDE-root-signed revocation list — not loaded.</summary>
    Revoked,

    /// <summary>Unsupported manifest schema or host version requirement; never loaded.</summary>
    Incompatible,
}

/// <summary>A host localization key and its load-time facts, formatted in the display language.</summary>
public sealed record AddinMessage(string Key, params object[] Arguments);
