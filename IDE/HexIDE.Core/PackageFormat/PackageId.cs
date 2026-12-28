using HexIDE.IO;

namespace HexIDE.PackageFormat;

/// <summary>
/// The id an add-in's package carries: one to four parts separated by dots, at most 100 characters in all. Each part starts with a
/// lower-case letter, holds only <c>a-z</c>, <c>0-9</c> and <c>-</c>, is at most 40 characters, and isn't a Windows device name
/// (openspec/changes/2026-11-03-package-format/design.md, A5).
/// </summary>
/// <remarks>The packer refuses to sign any other, since a signed id can't change without breaking whoever installed it (#7823).</remarks>
public static class PackageId
{
    /// <summary>What an unsigned package's id begins with. No publisher can be issued it, so an unsigned package never holds an id
    /// that's a publisher's, nor a publisher one of an unsigned package's (A5, A8).</summary>
    public const string UnsignedPrefix = "local.";

    private const int MaximumLength = 100;
    private const int MaximumParts = 4;
    private const int MaximumPartLength = 40;

    public static bool IsValid(string id) => Problem(id) is null;

    /// <summary>Whether <paramref name="part"/> can be one part of an id, which is also what a name derived for a path is checked
    /// against before it reaches one.</summary>
    public static bool IsPart(string part) => PartProblem(part) is null;

    /// <summary>What is wrong with <paramref name="id"/>, to end a sentence with, or null when it's one a package may carry.</summary>
    public static string? Problem(string id)
    {
        if (id.Length == 0)
            return "it's empty";
        if (id.Length > MaximumLength)
            return $"it's {id.Length} characters long, and the most is {MaximumLength}";
        var parts = id.Split('.');
        if (parts.Length > MaximumParts)
            return $"it has {parts.Length} parts separated by dots, and the most is {MaximumParts}";
        for (var i = 0; i < parts.Length; i++)
        {
            if (PartProblem(parts[i]) is { } problem)
                return $"part {i + 1} {problem}";
        }
        return null;
    }

    private static string? PartProblem(string part)
    {
        if (part.Length == 0)
            return "is empty";
        // Named by its code as well: what's wrong is often a character that looks like a letter it isn't.
        foreach (var rune in part.EnumerateRunes())
        {
            if (rune.Value is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-'))
                return $"holds {(rune.Value is > ' ' and < 0x7F ? $"'{rune}', " : "")}U+{rune.Value:X4}, and only a to z, 0 to 9 and - are allowed";
        }
        if (part[0] is not (>= 'a' and <= 'z'))
            return $"starts with '{part[0]}', and it must start with a letter";
        if (part.Length > MaximumPartLength)
            return $"is {part.Length} characters long, and the most is {MaximumPartLength}";
        return ConfinedPath.IsDeviceName(part) ? $"is '{part}', which Windows keeps for a device" : null;
    }
}
