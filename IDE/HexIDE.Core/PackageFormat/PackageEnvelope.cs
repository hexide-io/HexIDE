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

    /// <summary>Whether <paramref name="path"/> is one of them, in any case: no other file may borrow their names.</summary>
    public static bool Holds(string path) =>
        FileNames.Append(Root).Contains(path, StringComparer.OrdinalIgnoreCase);
}
