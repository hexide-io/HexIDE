namespace HexIDE.Addins;

/// <summary>
/// The IDE's package verifier: supplies the baked-in HexIDE root public key and the pinned first-party
/// publisher public key (both from <see cref="TrustAnchors"/>) to the pure <see cref="PackageVerification"/>
/// logic. Replacing <c>hexide-root.pub</c> rotates the trust root; replacing <c>hexide-firstparty.pub</c>
/// rotates the first-party identity.
/// </summary>
internal sealed class PackageVerifier : IPackageVerifier
{
    public PackageVerificationResult Verify(string packageDirectory) =>
        ExplainRetiredRoot(
            PackageVerification.Verify(packageDirectory, TrustAnchors.RootPublicKey, TrustAnchors.FirstPartyPublicKey),
            TrustAnchors.RetiredRootFingerprints);

    /// <summary>
    /// Marks an already refused package whose root is one HexIDE has retired (#6360). It runs after the verdict and never
    /// changes it. <see cref="PackageVerificationResult.UnrecognisedRootFingerprint"/> is set only when the whole chain and
    /// every file verified under that root, so a package that merely carries or claims a retired root's key isn't marked.
    /// </summary>
    internal static PackageVerificationResult ExplainRetiredRoot(PackageVerificationResult result, IReadOnlyCollection<string> retiredRoots) =>
        result is { Verdict: PackageVerdict.Untrusted, UnrecognisedRootFingerprint: { } root }
            && retiredRoots.Contains(root, StringComparer.Ordinal)
            ? result with { UnrecognisedRootIsRetired = true, Error = "signed under a HexIDE root that has been retired" }
            : result;
}
