using System.Collections.Immutable;

namespace HexIDE.PackageFormat;

/// <summary>The files at a package's root that say what it is and who signed it. They're asked for by name, never by listing a
/// folder (A1), and they're all that a package's inventory may leave out.</summary>
public static class PackageEnvelope
{
    public const string Manifest = "package.json";
    public const string ManifestSignature = "package.sig";
    public const string Publisher = "publisher.json";
    public const string PublisherSignature = "publisher.sig";
    public const string Intermediate = "intermediate.json";
    public const string IntermediateSignature = "intermediate.sig";

    /// <summary>The root key the package says it was signed under. It's a claim, read only to explain a refusal (A8, point 3).</summary>
    public const string Root = "root.pub";

    /// <summary>The six a signed package can't do without.</summary>
    public static ImmutableArray<string> FileNames { get; } =
        [Manifest, ManifestSignature, Publisher, PublisherSignature, Intermediate, IntermediateSignature];

    /// <summary>
    /// What a package's publisher signs: a line that says it's a package, then the manifest's bytes as they are.
    /// </summary>
    /// <remarks>
    /// The same key signs add-ins, whose manifest is signed bare and has much the same fields. Without the line, one kind's
    /// manifest and signature would pass as the other's under other names (A8, point 16). No add-in's manifest can begin with the
    /// line, since none that does is JSON.
    /// </remarks>
    public static byte[] SignedBytes(ReadOnlySpan<byte> manifest) => [.. "hexide-package-1\n"u8, .. manifest];

    /// <summary>Whether <paramref name="path"/> is one of them, in any case: no other file may borrow their names.</summary>
    public static bool Holds(string path) =>
        FileNames.Append(Root).Contains(path, StringComparer.OrdinalIgnoreCase);
}
