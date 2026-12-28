using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HexIDE.Addins;
using HexIDE.PackageFormat;

namespace HexIDE.AddinPacker;

/// <summary>What goes in a package of themes and keymaps.</summary>
public sealed class PackageRequest
{
    /// <summary>The folder the files are in. Their paths under it are their paths in the package.</summary>
    public required string SrcDir { get; init; }
    /// <summary>The <c>.hexpkg</c> to write, which mustn't exist yet.</summary>
    public required string OutFile { get; init; }
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Version { get; init; }
    public required string MinHexideVersion { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<string> Themes { get; init; } = [];
    public IReadOnlyList<string> Keymaps { get; init; } = [];
    /// <summary>The folder of the publisher's records, or null for an unsigned package.</summary>
    public string? TrustDir { get; init; }
    /// <summary>The publisher's private key, or null for <c>firstparty.key</c> in <see cref="TrustDir"/>.</summary>
    public string? KeyFile { get; init; }
}

/// <summary>
/// Makes a <c>.hexpkg</c> of themes and keymaps (openspec/changes/2026-11-03-package-format/design.md, A8). The archive is made in
/// memory and read back by the checks HexIDE makes on it, so what is written is one HexIDE takes, or nothing is.
/// </summary>
public static class PackagePacker
{
    public static void Pack(PackageRequest r)
    {
        var output = Path.GetFullPath(r.OutFile);
        if (!string.Equals(Path.GetExtension(output), PackageArchive.Extension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"--out names a {PackageArchive.Extension} file. Nothing was packed.");
        if (Path.Exists(output))
            throw new InvalidOperationException($"'{output}' is there already. Nothing was packed.");

        var contributions = r.Themes.Select(path => (Kind: "theme", Path: Normalised(path)))
            .Concat(r.Keymaps.Select(path => (Kind: "keymap", Path: Normalised(path)))).ToList();
        if (contributions.Count == 0)
            throw new ArgumentException("a package needs a --theme or a --keymap. Nothing was packed.");
        foreach (var (_, path) in contributions)
        {
            if (PackagePath.Problem(path) is { } problem)
                throw new ArgumentException($"a package can't hold '{path}', which {problem}. Nothing was packed.");
        }

        string? keyPath = null;
        if (r.TrustDir is { } trust)
        {
            keyPath = r.KeyFile ?? Path.Combine(trust, "firstparty.key");
            PackageSigner.RequireKeyOfTheRecord(trust, keyPath);
            PackageSigner.RequireRootOfTheIntermediate(trust);
            PackageSigner.RequireKeyNotPacked(r.SrcDir, contributions.Select(each => each.Path), keyPath);
        }
        else if (r.KeyFile is not null)
        {
            throw new ArgumentException("--key signs with the records in --trust, and there's no --trust. Nothing was packed.");
        }

        var files = contributions.Select(each => each.Path).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(path => (Path: path, Bytes: File.ReadAllBytes(Path.Combine(r.SrcDir, path)))).ToList();
        // Any private key, not only the one that signs this package, and whether or not one does.
        if (files.FirstOrDefault(file => IsPrivateKey(file.Bytes)) is { Path: { } keyFile })
            throw new InvalidOperationException($"'{keyFile}' is a private key, which would be published inside the package. Nothing was packed.");
        var record = r.TrustDir is null ? null
            : JsonSerializer.Deserialize(File.ReadAllBytes(Path.Combine(r.TrustDir, PackageEnvelope.Publisher)), AddinJsonContext.Default.PublisherRecord);
        var manifest = Manifest(r, record?.PublisherId, files, contributions);

        var envelope = new List<(string Path, byte[] Bytes)> { (PackageEnvelope.Manifest, manifest) };
        string? root = null;
        if (r.TrustDir is not null)
        {
            using var key = PackageCrypto.ImportPrivateKey(File.ReadAllText(keyPath!).Trim());
            envelope.Add((PackageEnvelope.ManifestSignature, Encoding.ASCII.GetBytes(PackageCrypto.Sign(key, PackageEnvelope.SignedBytes(manifest)))));
            foreach (var name in new[] { PackageEnvelope.Publisher, PackageEnvelope.PublisherSignature, PackageEnvelope.Intermediate, PackageEnvelope.IntermediateSignature })
                envelope.Add((name, File.ReadAllBytes(Path.Combine(r.TrustDir, name))));
            var rootBytes = File.ReadAllBytes(Path.Combine(r.TrustDir, "hexide-root.pub"));
            envelope.Add((PackageEnvelope.Root, rootBytes));
            root = Encoding.UTF8.GetString(rootBytes).Trim();
        }

        using var archive = new MemoryStream();
        using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, bytes) in envelope.Concat(files))
                Add(zip, path, bytes);
        }
        Check(archive, r.TrustDir, root);

        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        // CreateNew: a file that has come since is someone else's.
        using (var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
        {
            try
            {
                archive.WriteTo(file);
                file.Flush();
            }
            catch
            {
                // Part of a package is no use to anyone, and the next run would refuse to write over it.
                file.Dispose();
                File.Delete(output);
                throw;
            }
        }
        Console.WriteLine($"Packed '{r.Id}' -> {r.OutFile} ({files.Count} file(s), {(record is null ? "unsigned" : "signed by " + record.PublisherId)})");
    }

    // In two parts, so that the check that no key is committed doesn't take this file for one.
    private const string PemPrivateKeyEnd = "PRIVATE" + " KEY-----";

    // A key file is one line of base64, as ImportPrivateKey reads it, or PEM.
    private static bool IsPrivateKey(byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes);
        if (text.Contains(PemPrivateKeyEnd, StringComparison.Ordinal))
            return true;
        try
        {
            using var key = PackageCrypto.ImportPrivateKey(text.Trim());
            return true;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return false;
        }
    }

    private static string Normalised(string path) => path.Replace('\\', '/');

    private static void Check(Stream archive, string? trust, string? root)
    {
        // The packer may be older than the HexIDE the package is for, so what it needs isn't held against this one.
        var latest = new Version(int.MaxValue, 0, 0, 0);
        var firstParty = trust is null ? null : Path.Combine(trust, "hexide-firstparty.pub");
        try
        {
            // The packer holds no revocation list. HexIDE asks its own when somebody installs the package.
            PackageArchive.Read(archive, root ?? "", File.Exists(firstParty) ? File.ReadAllText(firstParty).Trim() : null, latest, (_, _) => null);
        }
        catch (PackageRefusedException ex)
        {
            throw new InvalidOperationException($"HexIDE would refuse this package: {ex.Message}. Nothing was packed.");
        }
    }

    // A contribution takes the id its file's name gives it, so dark.json is <package>/dark.
    private static byte[] Manifest(PackageRequest r, string? publisherId, List<(string Path, byte[] Bytes)> files, List<(string Kind, string Path)> contributions)
    {
        using var bytes = new MemoryStream();
        using (var json = new Utf8JsonWriter(bytes, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            json.WriteStartObject();
            json.WriteNumber("schema", PackageManifest.CurrentSchema);
            json.WriteString("id", r.Id);
            json.WriteString("version", r.Version);
            json.WriteString("minHexideVersion", r.MinHexideVersion);
            json.WriteString("title", r.Title);
            if (!string.IsNullOrEmpty(r.Description)) json.WriteString("description", r.Description);
            if (publisherId is not null) json.WriteString("publisherId", publisherId);
            json.WriteStartArray("files");
            foreach (var (path, content) in files)
            {
                json.WriteStartObject();
                json.WriteString("path", path);
                json.WriteString("sha256", PackageCrypto.Sha256Hex(content));
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("contributions");
            foreach (var (kind, path) in contributions)
            {
                json.WriteStartObject();
                json.WriteString("id", Path.GetFileNameWithoutExtension(path[(path.LastIndexOf('/') + 1)..]));
                json.WriteString("kind", kind);
                json.WriteStartObject("payload");
                json.WriteString("path", path);
                json.WriteEndObject();
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        return bytes.ToArray();
    }

    private static void Add(ZipArchive zip, string path, byte[] bytes)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        // The same files make the same archive, whenever it's packed. .NET also writes which system it ran on.
        entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
        const int regularFile = 0x81A4; // 0100644
        entry.ExternalAttributes = regularFile << 16;
        using var content = entry.Open();
        content.Write(bytes);
    }
}
