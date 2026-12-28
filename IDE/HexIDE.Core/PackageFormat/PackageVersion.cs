namespace HexIDE.PackageFormat;

/// <summary>
/// The package format's grammar for a version, which every reader checks before it reaches anything else
/// (openspec/changes/2026-11-03-package-format/design.md, A7).
/// </summary>
public static class PackageVersion
{
    // Not in A7: a bound of this slice's own, so a pinned version can't be made arbitrarily long (#2904).
    public const int MaximumLength = 64;

    /// <summary>
    /// An exact SemVer 2.0 version: <c>MAJOR.MINOR.PATCH</c> with an optional pre-release, lower case only (A7). Build
    /// metadata is refused, since A5's version grammar admits only digits, letters, dots and hyphens. So are ranges,
    /// wildcards and floating names such as <c>latest</c>: a profile pins one version (Jen, 2026-11-03).
    /// </summary>
    public static bool IsExact(string version)
    {
        if (version.Length is 0 or > MaximumLength)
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
