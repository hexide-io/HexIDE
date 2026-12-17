using System.Collections.Immutable;
using System.Linq;
using HexIDE.IDE.Profiles;

namespace HexIDE.IDE.PackageFormat;

/// <summary>
/// The package format's name grammars, which every reader of a package id or version checks before the name reaches
/// anything else: openspec/changes/2026-11-03-package-format/design.md, A5 (ids) and A7 (versions).
/// </summary>
internal static class PackageNames
{
    private const int MaximumIdLength = 100;
    private const int MaximumSegmentLength = 40;
    private const int MaximumSegments = 4;

    // Not in A7: a bound of this slice's own, so a pinned version can't be made arbitrarily long (#2904).
    internal const int MaximumVersionLength = 64;

    /// <summary>
    /// One to four dot-separated segments, at most 100 characters in all. Each segment starts with a lower-case letter,
    /// holds only <c>a-z</c>, <c>0-9</c> and <c>-</c>, is at most 40 characters, and is not a Windows device name (A5).
    /// </summary>
    public static bool IsPackageId(string id)
    {
        if (id.Length is 0 or > MaximumIdLength)
            return false;
        var segments = id.Split('.');
        return segments.Length <= MaximumSegments && segments.All(IsSegment);
    }

    /// <summary>
    /// A5's segment rule, which is also what a name derived for a path is checked against before it reaches one.
    /// </summary>
    public static bool IsSegment(string segment) =>
        segment.Length is > 0 and <= MaximumSegmentLength
        && segment[0] is >= 'a' and <= 'z'
        && segment.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')
        && !ProfilePaths.IsDeviceName(segment);

    /// <summary>
    /// An exact SemVer 2.0 version: <c>MAJOR.MINOR.PATCH</c> with an optional pre-release, lower case only (A7). Build
    /// metadata is refused, since A5's version grammar admits only digits, letters, dots and hyphens. So are ranges,
    /// wildcards and floating names such as <c>latest</c>: a profile pins one version (Jen, 2026-11-03).
    /// </summary>
    public static bool IsExactVersion(string version)
    {
        if (version.Length is 0 or > MaximumVersionLength)
            return false;
        var dash = version.IndexOf('-');
        var core = dash < 0 ? version : version[..dash];
        var parts = core.Split('.');
        if (parts.Length != 3 || !parts.All(IsNumericIdentifier))
            return false;
        if (dash < 0)
            return true;
        var identifiers = version[(dash + 1)..].Split('.');
        return identifiers.All(identifier => IsNumericIdentifier(identifier) || IsAlphanumericIdentifier(identifier));
    }

    // SemVer 2.0: a numeric identifier has no leading zero.
    private static bool IsNumericIdentifier(string text) =>
        text.Length > 0 && text.All(char.IsAsciiDigit) && (text.Length == 1 || text[0] != '0');

    // SemVer 2.0 allows upper case here; A7 doesn't, so two version directories can't differ by case alone.
    private static bool IsAlphanumericIdentifier(string text) =>
        text.Length > 0 && text.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')
        && !text.All(char.IsAsciiDigit);
}

/// <summary>
/// The signing envelope's six files, read by name and never by enumerating a folder (A1).
/// </summary>
internal static class PackageEnvelope
{
    public static ImmutableArray<string> FileNames { get; } =
        ["package.json", "package.sig", "publisher.json", "publisher.sig", "intermediate.json", "intermediate.sig"];
}
