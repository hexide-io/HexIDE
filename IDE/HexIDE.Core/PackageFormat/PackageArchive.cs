using System.Collections.Immutable;
using System.IO.Compression;
using System.Text;
using HexIDE.Addins;
using HexIDE.IO;

namespace HexIDE.PackageFormat;

/// <summary>What a package may cost to read. Each is held to what is measured while reading, never to what the archive says of
/// itself (A1), and a package of themes and keymaps may expand to 16 MiB in all (A8, point 9).</summary>
public sealed record PackageLimits
{
    private const int MiB = 1024 * 1024;

    public long ArchiveBytes { get; init; } = 32 * MiB;
    public int Entries { get; init; } = 20_000;
    public int EnvelopeFileBytes { get; init; } = MiB;
    public long ExpandedBytes { get; init; } = 16 * MiB;

    /// <summary>How many times its size in the archive an entry may expand to.</summary>
    public int Ratio { get; init; } = 100;
}

/// <summary>A package that passed every check <see cref="PackageArchive.Read"/> makes, with the bytes those checks were made on.</summary>
public sealed class VerifiedPackage
{
    internal VerifiedPackage(PackageManifest manifest, string manifestHash, TrustChain? chain,
        ImmutableDictionary<string, byte[]> envelope, ImmutableDictionary<string, byte[]> files) =>
        (Manifest, ManifestHash, Chain, Envelope, Files) = (manifest, manifestHash, chain, envelope, files);

    public PackageManifest Manifest { get; }

    /// <summary>The digest of <c>package.json</c>, which names this exact build.</summary>
    public string ManifestHash { get; }

    /// <summary>Who signed it, or null for an unsigned package, whose id then begins with <c>local.</c>.</summary>
    public TrustChain? Chain { get; }

    /// <summary>The files that say what it is and who signed it, by name.</summary>
    public ImmutableDictionary<string, byte[]> Envelope { get; }

    /// <summary>What it installs, by path. These are the bytes whose digests matched, so what is written or read next can't be
    /// another file that took their place. Nobody has read them as themes or keymaps yet: whoever installs them does, and refuses
    /// the package if one isn't what its manifest calls it (A8, point 14).</summary>
    public ImmutableDictionary<string, byte[]> Files { get; }
}

/// <summary>
/// Reads a <c>.hexpkg</c>: a ZIP archive holding a package (openspec/changes/2026-11-03-package-format/design.md, A1 and A8). It
/// writes nothing, and takes a package whole or not at all.
/// </summary>
/// <remarks>
/// The order matters. What the archive lists is checked first, then the signatures, over the envelope alone. Only then are the files
/// it installs expanded, and each must match the digest the manifest gives.
/// </remarks>
public static class PackageArchive
{
    /// <summary>The file name extension of a package.</summary>
    public const string Extension = ".hexpkg";

    /// <param name="archive">Read from its start, and left open. It must be seekable.</param>
    /// <param name="rootPublicKey">The root this HexIDE trusts.</param>
    /// <param name="firstPartyPublicKey">HexIDE's own publisher key, which alone may sign a <c>hexide.</c> id.</param>
    /// <param name="running">The version of HexIDE that is reading it.</param>
    /// <param name="revoked">Why the package is revoked, or null when it isn't. It's given the manifest's digest and who signed it,
    /// null for an unsigned package. It's asked once the signatures hold, before anything the package installs is expanded.</param>
    /// <exception cref="PackageRefusedException">HexIDE won't take it, for the reason given.</exception>
    public static VerifiedPackage Read(Stream archive, string rootPublicKey, string? firstPartyPublicKey, Version running,
        Func<string, TrustChain?, string?> revoked, PackageLimits? limits = null)
    {
        limits ??= new PackageLimits();
        if (archive.Length > limits.ArchiveBytes)
            throw Refused($"it's {archive.Length:N0} bytes, and the most is {limits.ArchiveBytes:N0}");
        try
        {
            if (HoldsMoreHeaders(archive, limits.Entries))
                throw Refused($"it has more than {limits.Entries:N0} entries");
            archive.Position = 0;
            using var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
            return Read(zip, archive.Length, rootPublicKey, firstPartyPublicKey, running, revoked, limits);
        }
        // What a damaged or made-up archive makes the ZIP reader throw isn't one type, and none of it may reach the caller as
        // anything but a refusal.
        catch (Exception ex) when (ex is not (PackageRefusedException or OutOfMemoryException))
        {
            throw Refused($"it can't be read as a ZIP archive: {ex.Message}");
        }
    }

    /// <summary>Reads a package back from the folder it was installed in, by the checks its archive had.</summary>
    /// <remarks>Each file is asked for by the name the envelope or the manifest gives it, and the folder is never listed. So a file that
    /// nobody listed isn't read, and does nothing. Nothing is reached through a link inside the folder.</remarks>
    /// <inheritdoc cref="Read(Stream, string, string?, Version, Func{string, TrustChain?, string?}, PackageLimits?)"/>
    public static VerifiedPackage ReadFolder(string folder, string rootPublicKey, string? firstPartyPublicKey, Version running,
        Func<string, TrustChain?, string?> revoked, PackageLimits? limits = null)
    {
        limits ??= new PackageLimits();
        try
        {
            if (Links.IsLink(folder))
                throw Refused("its folder is a link");
            var budget = limits.ExpandedBytes;
            var envelope = ImmutableDictionary.CreateBuilder<string, byte[]>(StringComparer.Ordinal);
            foreach (var name in PackageEnvelope.FileNames.Append(PackageEnvelope.Root))
            {
                if (Take(folder, name, limits.EnvelopeFileBytes, ref budget) is { } bytes)
                    envelope.Add(name, bytes);
            }
            var (manifest, manifestHash, chain) = Identify(envelope.ToImmutable(), rootPublicKey, firstPartyPublicKey, running, revoked);

            foreach (var within in manifest.Files.SelectMany(file => PackagePath.Folders(file.Path)).Distinct(StringComparer.Ordinal))
            {
                if (Links.IsLink(Path.Join(folder, within)))
                    throw Refused($"its folder '{within}' is a link");
            }
            var files = ImmutableDictionary.CreateBuilder<string, byte[]>(StringComparer.Ordinal);
            foreach (var file in manifest.Files)
                files.Add(file.Path, Checked(file, Take(folder, file.Path, limits.ExpandedBytes, ref budget) ?? throw Refused($"its file '{file.Path}' is missing")));
            return new VerifiedPackage(manifest, manifestHash, chain, envelope.ToImmutable(), files.ToImmutable());
        }
        // As in Read: a made-up key can make the platform's own code throw a type of its own.
        catch (Exception ex) when (ex is not (PackageRefusedException or OutOfMemoryException))
        {
            throw Refused($"its files can't be read: {ex.Message}");
        }
    }

    private static byte[]? Take(string folder, string name, long most, ref long budget)
    {
        var path = Path.Join(folder, name);
        if (Links.IsLink(path))
            throw Refused($"its file '{name}' is a link");
        if (!File.Exists(path))
            return null;
        RegularFile.ThrowIfIrregular(path);
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > Math.Min(most, budget))
            throw Refused($"its file '{name}' is {file.Length:N0} bytes, which is more than a package may hold");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        budget -= bytes.Length;
        return bytes;
    }

    private static VerifiedPackage Read(ZipArchive zip, long archiveBytes, string rootPublicKey, string? firstPartyPublicKey, Version running,
        Func<string, TrustChain?, string?> revoked, PackageLimits limits)
    {
        var (envelopeEntries, fileEntries, folders) = List(zip, archiveBytes, limits);

        var budget = limits.ExpandedBytes;
        var envelope = envelopeEntries.ToImmutableDictionary(entry => entry.FullName, entry => Expand(entry, limits.EnvelopeFileBytes, ref budget, limits), StringComparer.Ordinal);
        var (manifest, manifestHash, chain) = Identify(envelope, rootPublicKey, firstPartyPublicKey, running, revoked);

        // Compared exactly, never folded: what the manifest calls dark.json isn't Dark.json on every disk (#314).
        var listed = manifest.Files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        if (fileEntries.FirstOrDefault(entry => !listed.Contains(entry.FullName)) is { } extra)
            throw Refused($"it holds '{extra.FullName}', which its manifest doesn't list");
        var used = manifest.Files.SelectMany(file => PackagePath.Folders(file.Path)).ToHashSet(StringComparer.Ordinal);
        if (folders.FirstOrDefault(folder => !used.Contains(folder[..^1])) is { } empty)
            throw Refused($"it holds the folder '{empty}', which has nothing its manifest lists");

        var entries = fileEntries.ToDictionary(entry => entry.FullName, StringComparer.Ordinal);
        var files = ImmutableDictionary.CreateBuilder<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in manifest.Files)
        {
            if (!entries.TryGetValue(file.Path, out var entry))
                throw Refused($"its manifest lists '{file.Path}', which it doesn't hold");
            files.Add(file.Path, Checked(file, Expand(entry, limits.ExpandedBytes, ref budget, limits)));
        }
        return new VerifiedPackage(manifest, manifestHash, chain, envelope, files.ToImmutable());
    }

    /// <summary>What is said of a package that has been revoked, for <paramref name="reason"/>.</summary>
    internal static string Revoked(string reason) => $"it has been revoked: {PackageRefusedException.Shown(reason)}";

    // What a package is and who signed it, from its envelope alone.
    private static (PackageManifest Manifest, string Hash, TrustChain? Chain) Identify(ImmutableDictionary<string, byte[]> envelope,
        string rootPublicKey, string? firstPartyPublicKey, Version running, Func<string, TrustChain?, string?> revoked)
    {
        if (!envelope.TryGetValue(PackageEnvelope.Manifest, out var bytes))
            throw Refused("it has no package.json");
        var manifest = PackageManifest.Read(bytes, running);
        var hash = PackageCrypto.Sha256Hex(bytes);

        // Any other envelope file makes it a signed package, and then nothing but a whole chain will do. A bad signature never makes
        // a package unsigned.
        var chain = envelope.Count == 1 ? Unsigned(manifest) : Signed(envelope, manifest, hash, rootPublicKey, firstPartyPublicKey);

        return revoked(hash, chain) is { } reason ? throw Refused(Revoked(reason)) : (manifest, hash, chain);
    }

    private static byte[] Checked(PackageFile file, byte[] bytes) =>
        string.Equals(PackageCrypto.Sha256Hex(bytes), file.Sha256, StringComparison.Ordinal)
            ? bytes : throw Refused($"'{file.Path}' isn't the file its manifest lists");

    // The ZIP reader makes an object of every entry before it says how many there are, and an archive of this size has room for some
    // 700,000. Each is made from a header that begins with these four bytes, so there are no more entries than of them.
    private static bool HoldsMoreHeaders(Stream archive, int most)
    {
        var header = "PK\x01\x02"u8;
        var buffer = new byte[81920];
        int kept = 0, read, found = 0;
        archive.Position = 0;
        while ((read = archive.Read(buffer, kept, buffer.Length - kept)) > 0)
        {
            var bytes = buffer.AsSpan(0, kept + read);
            for (int at; (at = bytes.IndexOf(header)) >= 0; bytes = bytes[(at + header.Length)..])
                if (++found > most)
                    return true;
            // The next header may have begun in the last three.
            kept = Math.Min(bytes.Length, header.Length - 1);
            bytes[^kept..].CopyTo(buffer);
        }
        return false;
    }

    // Every name and kind of entry, before any is expanded.
    private static (List<ZipArchiveEntry> Envelope, List<ZipArchiveEntry> Files, List<string> Folders) List(ZipArchive zip, long archiveBytes, PackageLimits limits)
    {
        var (envelope, files, folders) = (new List<ZipArchiveEntry>(), new List<ZipArchiveEntry>(), new List<string>());
        var names = new PackageNameSet();
        var taken = 0L;
        var (folderNames, fileNames) = (new HashSet<string>(StringComparer.OrdinalIgnoreCase), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        foreach (var entry in zip.Entries)
        {
            var isFolder = entry.FullName.EndsWith('/');
            var name = isFolder ? entry.FullName[..^1] : entry.FullName;
            var shown = PackageRefusedException.Shown(entry.FullName);
            if (PackagePath.Problem(name) is { } problem)
                throw Refused($"it holds '{shown}', whose name {problem}");
            // The high half is a Unix mode, where a link or a device says so. Zero is an archive made without one.
            const int typeBits = 0xF000, regular = 0x8000, folder = 0x4000;
            var type = (entry.ExternalAttributes >> 16) & typeBits;
            if (type != 0 && type != (isFolder ? folder : regular))
                throw Refused($"'{shown}' is a link, a device or another special file");
            // Entries can share the bytes they're expanded from, so what they say they take is held to what there is. Without this,
            // a small archive could list one long stream thousands of times.
            if ((taken += entry.CompressedLength) > archiveBytes)
                throw Refused("its entries say they take more room than the archive has");
            if (entry.CompressedLength > entry.Length + entry.Length / 64 + 1024)
                throw Refused($"'{shown}' takes more room than what it holds");
            if (entry.IsEncrypted)
                throw Refused($"'{shown}' is encrypted");
            if (entry.CompressionMethod is not (ZipCompressionMethod.Stored or ZipCompressionMethod.Deflate))
                throw Refused($"'{shown}' is compressed in a way a package may not use");
            if (isFolder)
            {
                // Deflated, nothing is two bytes.
                if (entry.Length != 0 || entry.CompressedLength > (entry.CompressionMethod == ZipCompressionMethod.Stored ? 0 : 2))
                    throw Refused($"the folder '{shown}' has contents of its own");
                if (!folderNames.Add(name) || PackageEnvelope.Holds(name))
                    throw Refused($"it holds '{shown}' as a folder, and another entry of that name");
                folders.Add(entry.FullName);
                continue;
            }
            if (names.Add(name) is { } clash)
                throw Refused($"it holds '{shown}', which clashes with '{clash}'");
            if (!PackageEnvelope.Holds(name))
            {
                files.Add(entry);
                fileNames.Add(name);
                continue;
            }
            if (!PackageEnvelope.FileNames.Contains(name) && name != PackageEnvelope.Root)
                throw Refused($"it holds '{shown}', which must be spelled in lower case");
            envelope.Add(entry);
        }
        // A folder named as a file is.
        if (folders.FirstOrDefault(folder => fileNames.Contains(folder[..^1])) is { } both)
            throw Refused($"it holds '{both[..^1]}' as a file and as a folder");
        return (envelope, files, folders);
    }

    private static byte[] Expand(ZipArchiveEntry entry, long most, ref long budget, PackageLimits limits)
    {
        using var content = entry.Open();
        using var bytes = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = content.Read(buffer)) > 0)
        {
            var length = bytes.Length + read;
            if (length > most)
                throw Refused($"'{entry.FullName}' expands to more than {most:N0} bytes");
            if ((budget -= read) < 0)
                throw Refused($"it expands to more than {limits.ExpandedBytes:N0} bytes in all");
            // The archive's own word for the size it takes, so its length is what bounds a lie.
            if (length > Math.Max(1, entry.CompressedLength) * limits.Ratio)
                throw Refused($"'{entry.FullName}' expands to more than {limits.Ratio} times its size");
            bytes.Write(buffer, 0, read);
        }
        if (bytes.Length != entry.Length)
            throw Refused($"'{entry.FullName}' isn't the size the archive says");
        return bytes.ToArray();
    }

    private static TrustChain? Unsigned(PackageManifest manifest)
    {
        if (manifest.PublisherId is not null)
            throw Refused("it names a publisher, and nobody has signed it");
        if (!manifest.Id.StartsWith(PackageId.UnsignedPrefix, StringComparison.Ordinal))
            throw Refused($"nobody has signed it, and an unsigned package's id begins with {PackageId.UnsignedPrefix}: this one's is '{manifest.Id}'");
        return null;
    }

    private static TrustChain Signed(ImmutableDictionary<string, byte[]> envelope, PackageManifest manifest, string manifestHash,
        string rootPublicKey, string? firstPartyPublicKey)
    {
        if (PackageEnvelope.FileNames.Append(PackageEnvelope.Root).FirstOrDefault(name => !envelope.ContainsKey(name)) is { } missing)
            throw Refused($"part of its signature is missing: {missing}");
        if (manifest.PublisherId is null)
            throw Refused("it's signed, and its manifest doesn't say by whom");

        var (error, signed) = SigningChain.Check(
            new SigningChain.Envelope(PackageEnvelope.SignedBytes(envelope[PackageEnvelope.Manifest]), Text(PackageEnvelope.ManifestSignature),
                envelope[PackageEnvelope.Publisher], Text(PackageEnvelope.PublisherSignature),
                envelope[PackageEnvelope.Intermediate], Text(PackageEnvelope.IntermediateSignature)),
            "package", manifest.PublisherId, rootPublicKey, () => Text(PackageEnvelope.Root));
        if (signed is null)
            throw Refused($"its signature doesn't hold: {error}");
        if (signed.UnrecognisedRoot is { } root)
            throw Refused($"it's signed under a root this HexIDE doesn't carry, whose key's fingerprint is {root}");
        // No signature covers it and the manifest can't list it, so it's held to the one thing it may be.
        if (!SigningChain.IsSameKey(Text(PackageEnvelope.Root), rootPublicKey))
            throw Refused("its root.pub isn't the root that signed it");

        var isFirstParty = SigningChain.IsSameKey(signed.Publisher.PublicKey, firstPartyPublicKey);
        if (!Issued(manifest.Id, signed.Publisher, isFirstParty))
        {
            throw Refused(signed.Publisher.Namespaces is null
                ? "its publisher's record was issued before packages, so it holds no namespace: it has to be issued again"
                : $"its id is '{manifest.Id}', which isn't under a namespace issued to {PackageRefusedException.Shown(signed.Publisher.PublisherId)}");
        }
        return signed.Describe(manifest.Version, manifestHash, isFirstParty, rootPublicKey);

        // As File.ReadAllText reads the same files of an add-in's folder.
        string Text(string name) => new StreamReader(new MemoryStream(envelope[name]), Encoding.UTF8).ReadToEnd().Trim();
    }

    // In full, and a namespace can be more than one part (A8). HexIDE's own goes by its key, since no record can be issued it.
    private static bool Issued(string id, PublisherRecord publisher, bool isFirstParty) =>
        isFirstParty && id.StartsWith(PublisherNamespaces.Reserved, StringComparison.Ordinal)
        || PublisherNamespaces.From(publisher.Namespaces) is { } namespaces
            && namespaces.Any(ns => id.Length > ns.Length && id.StartsWith(ns, StringComparison.Ordinal));

    private static PackageRefusedException Refused(string why) => new(why);
}
