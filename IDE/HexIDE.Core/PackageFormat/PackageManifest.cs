using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using HexIDE.Addins;
using HexIDE.Shared;

namespace HexIDE.PackageFormat;

/// <summary>What a contribution is. Schema 1 defines more kinds than these; the ones this HexIDE can't take yet are refused by name.</summary>
public enum PackageContributionKind { Theme, Keymap }

/// <summary>One file in a package's inventory.</summary>
/// <param name="Path">Where it is in the package, with <c>/</c> between folders.</param>
/// <param name="Sha256">Its digest, in lower case.</param>
public sealed record PackageFile(string Path, string Sha256);

/// <summary>One thing a package adds to HexIDE.</summary>
/// <param name="Id">Its id within the package. Its full id is the package's, a <c>/</c>, and this.</param>
/// <param name="Path">The inventory's file that holds it.</param>
public sealed record PackageContribution(string Id, PackageContributionKind Kind, string Path);

/// <summary>
/// What a package says it is: its <c>package.json</c>, read strictly
/// (openspec/changes/2026-11-03-package-format/design.md, A8 points 1 and 2).
/// </summary>
/// <remarks>
/// Strict, because the publisher's name is on it: a field this HexIDE doesn't know could be one the publisher counts on, and a field
/// given twice is one that two readers could take differently. So either refuses the package.
/// </remarks>
public sealed record PackageManifest
{
    /// <summary>The package format this HexIDE reads.</summary>
    public const int CurrentSchema = 1;

    public required string Id { get; init; }
    public required string Version { get; init; }
    public required string MinHexideVersion { get; init; }

    /// <summary>What people are shown for its name.</summary>
    public required string Title { get; init; }

    public string? Description { get; init; }

    /// <summary>Who published it. Only a signed package may say.</summary>
    public string? PublisherId { get; init; }

    public required ImmutableArray<PackageFile> Files { get; init; }
    public required ImmutableArray<PackageContribution> Contributions { get; init; }

    private static readonly string[] Fields =
        ["schema", "id", "version", "minHexideVersion", "title", "description", "publisherId", "links", "files", "contributions", "x"];

    // Schema 1's, and which of them this HexIDE takes.
    private static readonly IReadOnlyDictionary<string, PackageContributionKind?> Kinds = new Dictionary<string, PackageContributionKind?>
    {
        ["theme"] = PackageContributionKind.Theme, ["keymap"] = PackageContributionKind.Keymap,
        ["languageDefinition"] = null, ["translation"] = null, ["icons"] = null, ["profile"] = null, ["template"] = null,
        ["snippets"] = null, ["projectPropertySchema"] = null, ["languageServer"] = null, ["debugAdapter"] = null, ["tool"] = null,
        ["addin"] = null,
    };

    /// <summary>Reads a <c>package.json</c>.</summary>
    /// <param name="running">The version of HexIDE that is reading it.</param>
    /// <exception cref="PackageRefusedException">It isn't one this HexIDE can take.</exception>
    public static PackageManifest Read(ReadOnlyMemory<byte> json, Version running)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
            return Read(document.RootElement, running);
        }
        // The second is a string with half a character in it, which is found only when it's read.
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw Refused($"package.json can't be read: {PackageRefusedException.Shown(ex.Message)}");
        }
    }

    private static PackageManifest Read(JsonElement root, Version running)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw Refused("package.json isn't an object");

        // First, so that a later format's own fields don't make a package look broken.
        if (Required(root, "schema", "package.json") is not { ValueKind: JsonValueKind.Number } number || !number.TryGetInt32(out var schema) || schema < 1)
            throw Refused("schema isn't a whole number from 1");
        if (schema > CurrentSchema)
            throw Incompatible($"it's in package format {schema}, and this HexIDE reads {CurrentSchema}");
        Only(root, Fields, "package.json");

        var minimum = Text(root, "minHexideVersion", "package.json");
        // Version.TryParse takes spaces and line breaks around a number, and this is shown to people.
        if (!minimum.All(c => char.IsAsciiDigit(c) || c == '.') || !System.Version.TryParse(minimum, out var needed))
            throw Refused($"minHexideVersion is '{PackageRefusedException.Shown(minimum)}', which isn't a version");
        // A part that isn't given means zero, so 1.4 and 1.4.0 are one version, as addin.json's are.
        needed = new Version(needed.Major, needed.Minor, Math.Max(0, needed.Build), Math.Max(0, needed.Revision));
        if (needed > running)
            throw Incompatible($"it needs HexIDE {minimum} or later, and this is {running.ToString(3)}");

        var id = Text(root, "id", "package.json");
        if (PackageId.Problem(id) is { } idProblem)
            throw Refused($"its id is '{PackageRefusedException.Shown(id)}': {idProblem}");
        var version = Text(root, "version", "package.json");
        if (!PackageVersion.IsExact(version))
            throw Refused($"its version is '{PackageRefusedException.Shown(version)}', which isn't three numbers such as 1.0.0, in lower case and with no build metadata");
        var title = Shown(root, "title", 100) ?? throw Refused("package.json has no title");
        var description = Shown(root, "description", 1000);
        var publisher = root.TryGetProperty("publisherId", out _) ? Text(root, "publisherId", "package.json") : null;
        if (publisher is not null && !Addins.PublisherId.IsValid(publisher))
            throw Refused($"its publisherId is '{PackageRefusedException.Shown(publisher)}', which no publisher can have");
        if (root.TryGetProperty("links", out var links))
        {
            if (links.ValueKind != JsonValueKind.Object || links.EnumerateObject().Any(link => link.Value.ValueKind != JsonValueKind.String))
                throw Refused("links isn't an object of addresses");
        }
        if (root.TryGetProperty("x", out var extension) && extension.ValueKind != JsonValueKind.Object)
            throw Refused("x isn't an object");

        var files = ReadFiles(root);
        return new PackageManifest
        {
            Id = id, Version = version, MinHexideVersion = minimum, Title = title, Description = description, PublisherId = publisher,
            Files = files, Contributions = ReadContributions(root, files),
        };
    }

    private static ImmutableArray<PackageFile> ReadFiles(JsonElement root)
    {
        var files = ImmutableArray.CreateBuilder<PackageFile>();
        var names = new PackageNameSet();
        foreach (var entry in Items(root, "files"))
        {
            var where = $"files[{files.Count}]";
            Only(entry, ["path", "sha256", "executable"], where);
            var path = Text(entry, "path", where);
            if (PackagePath.Problem(path) is { } problem)
                throw Refused($"{where} is '{PackageRefusedException.Shown(path)}', which {problem}");
            if (PackageEnvelope.Holds(path))
                throw Refused($"{where} is '{path}', which can't be a file of its own");
            if (names.Add(path) is { } clash)
                throw Refused($"{where} is '{path}', which clashes with '{clash}'");
            var digest = Text(entry, "sha256", where);
            if (digest.Length != 64 || !digest.All(char.IsAsciiHexDigit))
                throw Refused($"{where}'s sha256 isn't 64 hexadecimal digits");
            if (entry.TryGetProperty("executable", out var executable) && executable.ValueKind != JsonValueKind.False)
            {
                // Nothing in a package of themes and keymaps runs, so nothing in one may be marked to (A1).
                throw Refused(executable.ValueKind == JsonValueKind.True ? $"{where} is marked executable, and nothing in this package may run"
                    : $"{where}'s executable isn't true or false");
            }
            files.Add(new PackageFile(path, digest.ToLowerInvariant()));
        }
        return files.ToImmutable();
    }

    private static ImmutableArray<PackageContribution> ReadContributions(JsonElement root, ImmutableArray<PackageFile> files)
    {
        var contributions = ImmutableArray.CreateBuilder<PackageContribution>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var listed = files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        var unused = new HashSet<string>(listed, StringComparer.Ordinal);
        foreach (var entry in Items(root, "contributions"))
        {
            var where = $"contributions[{contributions.Count}]";
            Only(entry, ["id", "kind", "payload"], where);
            var kindName = Text(entry, "kind", where);
            if (!Kinds.TryGetValue(kindName, out var known))
                throw Incompatible($"it holds a '{PackageRefusedException.Shown(kindName)}', a kind this HexIDE doesn't know");
            if (known is not { } kind)
                throw Incompatible($"it holds a '{kindName}', a kind this HexIDE can't install yet");
            var id = Text(entry, "id", where);
            if (!PackageId.IsPart(id))
                throw Refused($"{where}'s id is '{PackageRefusedException.Shown(id)}', which isn't one part of a package's id, such as dark");
            if (!ids.Add(id))
                throw Refused($"two contributions have the id '{id}'");
            var payload = Required(entry, "payload", where);
            Only(payload, ["path"], $"{where}'s payload");
            var path = Text(payload, "path", $"{where}'s payload");
            if (!listed.Contains(path))
                throw Refused($"{where}'s payload is '{PackageRefusedException.Shown(path)}', which isn't in files");
            unused.Remove(path);
            contributions.Add(new PackageContribution(id, kind, path));
        }
        if (contributions.Count == 0)
            throw Refused("it contributes nothing");
        // A file nothing asks for could be anything, a program at a known place among them (A1).
        if (files.FirstOrDefault(file => unused.Contains(file.Path)) is { } spare)
            throw Refused($"'{spare.Path}' is in files, and none of its contributions uses it");
        return contributions.ToImmutable();
    }

    private static IEnumerable<JsonElement> Items(JsonElement root, string name) =>
        Required(root, name, "package.json") is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : throw Refused($"{name} isn't a list");

    private static JsonElement Required(JsonElement from, string name, string where) =>
        from.TryGetProperty(name, out var value) ? value : throw Refused($"{where} has no {name}");

    private static string Text(JsonElement from, string name, string where) =>
        Required(from, name, where) is { ValueKind: JsonValueKind.String } value ? value.GetString()! : throw Refused($"{where}'s {name} isn't text");

    // Text people read when they're deciding, so it holds nothing that hides or reorders what's shown beside it. The joiners
    // U+200C and U+200D stay, as add-in titles allow them: Persian and some emoji need them.
    private static string? Shown(JsonElement root, string name, int most)
    {
        if (!root.TryGetProperty(name, out _))
            return null;
        var text = Text(root, name, "package.json");
        var characters = HiddenText.Read(text).ToList();
        if (text.Length > most || characters.All(c => c.Hidden || Rune.IsWhiteSpace(c.Rune)))
            throw Refused($"its {name} isn't 1 to {most} characters that can be seen");
        foreach (var (rune, hidden) in characters)
        {
            if (hidden && rune.Value is not (0x200C or 0x200D)
                || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                throw Refused($"its {name} holds U+{rune.Value:X4}, which could change how the text around it reads");
        }
        return text;
    }

    private static void Only(JsonElement element, string[] fields, string where)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw Refused($"{where} isn't an object");
        foreach (var field in element.EnumerateObject())
        {
            if (!fields.Contains(field.Name))
                throw Incompatible($"{where} has '{PackageRefusedException.Shown(field.Name)}', which this HexIDE doesn't know");
        }
    }

    private static PackageRefusedException Refused(string why) => new(why);

    private static PackageRefusedException Incompatible(string why) => new(why, isIncompatible: true);
}

/// <summary>The file names a package holds, to find two that would be one file on some disk, or a file where another needs a
/// folder.</summary>
internal sealed class PackageNameSet
{
    private readonly Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> folders = new(StringComparer.OrdinalIgnoreCase);

    /// <returns>The name it clashes with, or null once it's added.</returns>
    internal string? Add(string path)
    {
        if (files.TryGetValue(path, out var same) || folders.TryGetValue(path, out same))
            return same;
        foreach (var folder in PackagePath.Folders(path))
        {
            if (files.TryGetValue(folder, out var file))
                return file;
            // Themes and themes are one folder on one disk, and two on another.
            if (folders.TryGetValue(folder, out var within) && !within.StartsWith(folder, StringComparison.Ordinal))
                return within;
        }
        files.Add(path, path);
        foreach (var folder in PackagePath.Folders(path))
            folders.TryAdd(folder, path);
        return null;
    }
}
