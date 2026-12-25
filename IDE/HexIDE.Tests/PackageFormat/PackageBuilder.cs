using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HexIDE.Addins;
using HexIDE.PackageFormat;

namespace HexIDE.Tests.PackageFormat;

/// <summary>One entry of an archive, with every field a hostile one could set for itself.</summary>
internal sealed record RawEntry(string Name, byte[] Content)
{
    public ushort Method { get; init; } = 8;
    public ushort Flags { get; init; }
    /// <summary>The Unix mode in the high half, as a link's is.</summary>
    public uint Attributes { get; init; } = 0x81A4u << 16;
    /// <summary>What the archive says it expands to, when that isn't the truth.</summary>
    public uint? SaysLength { get; init; }
    /// <summary>What the header beside the data calls it, when that isn't <see cref="Name"/>.</summary>
    public string? LocalName { get; init; }
    /// <summary>Whether <see cref="Content"/> is already what the archive holds, however it's said to be compressed.</summary>
    public bool Raw { get; init; }
    /// <summary>Another entry, whose data this one is expanded from.</summary>
    public string? DataOf { get; init; }
}

/// <summary>Writes a ZIP archive field by field. .NET's own writer can't make most of what these tests must have refused.</summary>
internal static class RawZip
{
    public static MemoryStream Write(IEnumerable<RawEntry> entries, ushort? saysEntries = null)
    {
        var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1, leaveOpen: true);
        var written = new List<(RawEntry Entry, uint At, byte[] Data, uint Crc)>();
        foreach (var entry in entries)
        {
            var data = entry.Method == 8 && !entry.Raw ? Deflated(entry.Content) : entry.Content;
            var crc = Crc(entry.Content);
            var name = Encoding.UTF8.GetBytes(entry.LocalName ?? entry.Name);
            if (entry.DataOf is { } other)
            {
                written.Add((entry, written.Single(each => each.Entry.Name == other).At, data, crc));
                continue;
            }
            written.Add((entry, (uint)stream.Position, data, crc));
            writer.Write(0x04034B50u);
            Header(entry, data, crc);
            writer.Write((ushort)name.Length);
            writer.Write((ushort)0);
            writer.Write(name);
            writer.Write(data);
        }
        var start = (uint)stream.Position;
        foreach (var (entry, at, data, crc) in written)
        {
            var name = Encoding.UTF8.GetBytes(entry.Name);
            writer.Write(0x02014B50u);
            writer.Write((ushort)0x0314); // made on Unix, by version 2.0
            Header(entry, data, crc);
            writer.Write((ushort)name.Length);
            writer.Write((ushort)0); // extra
            writer.Write((ushort)0); // comment
            writer.Write((ushort)0); // disk
            writer.Write((ushort)0); // internal attributes
            writer.Write(entry.Attributes);
            writer.Write(at);
            writer.Write(name);
        }
        var size = (uint)stream.Position - start;
        var count = saysEntries ?? (ushort)written.Count;
        writer.Write(0x06054B50u);
        writer.Write(0u); // disks
        writer.Write(count);
        writer.Write(count);
        writer.Write(size);
        writer.Write(start);
        writer.Write((ushort)0);
        writer.Flush();
        stream.Position = 0;
        return stream;

        void Header(RawEntry entry, byte[] data, uint crc)
        {
            writer.Write((ushort)20);
            // Bit 11: the name is UTF-8.
            writer.Write((ushort)(entry.Flags | 0x0800));
            writer.Write(entry.Method);
            writer.Write((ushort)0); // time
            writer.Write((ushort)0x0021); // 1980-01-01
            writer.Write(crc);
            writer.Write((uint)data.Length);
            writer.Write(entry.SaysLength ?? (uint)entry.Content.Length);
        }
    }

    private static byte[] Deflated(byte[] content)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
            deflate.Write(content);
        return output.ToArray();
    }

    private static uint Crc(byte[] content)
    {
        var crc = uint.MaxValue;
        foreach (var b in content)
        {
            crc ^= b;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }
}

/// <summary>A signing chain made for one test, and the packages signed with it.</summary>
internal sealed class TestChain
{
    private readonly ECDsa root = ECDsa.Create(ECCurve.NamedCurves.nistP256), intermediate = ECDsa.Create(ECCurve.NamedCurves.nistP256),
        publisher = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public string RootKey => PackageCrypto.ExportPublicKey(root);
    public string PublisherKey => PackageCrypto.ExportPublicKey(publisher);
    public string PublisherId { get; init; } = "acme";
    public string[]? Namespaces { get; init; } = ["acme."];

    /// <summary>The envelope that signs <paramref name="manifest"/>, by file name.</summary>
    /// <param name="bare">Signs the manifest's bytes alone, as an add-in's are signed.</param>
    public Dictionary<string, byte[]> Sign(byte[] manifest, bool bare = false)
    {
        var intermediateRecord = JsonSerializer.SerializeToUtf8Bytes(new IntermediateRecord
            { IntermediateId = "market", DisplayName = "Market", PublicKey = PackageCrypto.ExportPublicKey(intermediate) }, AddinJsonContext.Default.IntermediateRecord);
        var publisherRecord = JsonSerializer.SerializeToUtf8Bytes(new PublisherRecord
            { PublisherId = PublisherId, DisplayName = "Acme", PublicKey = PublisherKey, IntermediateId = "market", Namespaces = Namespaces }, AddinJsonContext.Default.PublisherRecord);
        return new Dictionary<string, byte[]>
        {
            [PackageEnvelope.Manifest] = manifest,
            [PackageEnvelope.ManifestSignature] = Signature(publisher, bare ? manifest : PackageEnvelope.SignedBytes(manifest)),
            [PackageEnvelope.Publisher] = publisherRecord,
            [PackageEnvelope.PublisherSignature] = Signature(intermediate, publisherRecord),
            [PackageEnvelope.Intermediate] = intermediateRecord,
            [PackageEnvelope.IntermediateSignature] = Signature(root, intermediateRecord),
            [PackageEnvelope.Root] = Encoding.ASCII.GetBytes(RootKey),
        };
    }

    private static byte[] Signature(ECDsa key, byte[] data) => Encoding.ASCII.GetBytes(PackageCrypto.Sign(key, data));
}

/// <summary>A package in the making: a manifest that can be bent, and the files beside it.</summary>
internal static class Package
{
    public static readonly byte[] Dark = Encoding.UTF8.GetBytes("""{ "name": "Dark", "colors": {} }""");

    /// <summary>A manifest for one theme, with <paramref name="change"/> made to it.</summary>
    public static byte[] Manifest(string id = "local.themes", string? publisherId = null, Action<JsonObject>? change = null, params (string Path, byte[] Bytes)[] files)
    {
        if (files.Length == 0) files = [("themes/dark.json", Dark)];
        var manifest = new JsonObject
        {
            ["schema"] = 1, ["id"] = id, ["version"] = "1.2.0", ["minHexideVersion"] = "0.1", ["title"] = "Acme's themes",
            ["files"] = new JsonArray([.. files.Select(file => new JsonObject { ["path"] = file.Path, ["sha256"] = PackageCrypto.Sha256Hex(file.Bytes) })]),
            ["contributions"] = new JsonArray([.. files.Select((file, i) => new JsonObject
                { ["id"] = "c" + i, ["kind"] = "theme", ["payload"] = new JsonObject { ["path"] = file.Path } })]),
        };
        if (publisherId is not null) manifest["publisherId"] = publisherId;
        change?.Invoke(manifest);
        return Encoding.UTF8.GetBytes(manifest.ToJsonString());
    }

    public static List<RawEntry> Unsigned(byte[]? manifest = null, params RawEntry[] files) =>
        [new(PackageEnvelope.Manifest, manifest ?? Manifest()), .. files.Length == 0 ? [new RawEntry("themes/dark.json", Dark)] : files];

    public static List<RawEntry> Signed(TestChain chain, string id = "acme.themes", Action<Dictionary<string, byte[]>>? change = null, bool bare = false)
    {
        var envelope = chain.Sign(Manifest(id, chain.PublisherId), bare);
        change?.Invoke(envelope);
        return [.. envelope.Select(file => new RawEntry(file.Key, file.Value)), new RawEntry("themes/dark.json", Dark)];
    }
}
