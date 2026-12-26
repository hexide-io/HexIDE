using System.Collections.Immutable;
using System.IO;
using System.Text.Json;
using System.Threading;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.PackageFormat;
using Serilog;

namespace HexIDE.Packages;

/// <summary>An installed package, as its files were when they were last read.</summary>
/// <param name="Version">Empty when the record of what's installed can't be read.</param>
/// <param name="Package">Null when it's broken, and then it contributes nothing.</param>
/// <param name="Problem">Why it's broken, to follow the package's name in a sentence.</param>
internal sealed record InstalledPackage(string Id, string Version, VerifiedPackage? Package, string? Problem);

/// <summary>Why a package couldn't be installed or taken out. The message is for the person doing it.</summary>
internal sealed class PackageStoreException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// The packages installed for this user (openspec/changes/2026-11-03-package-format/design.md, A1 and A8). Each is a folder,
/// <c>&lt;id&gt;/&lt;version&gt;</c>, and a record beside it that says which version is in use.
/// </summary>
/// <remarks>
/// <para>
/// Installing writes to a staging folder, reads that back by the checks the archive had, renames it into place and then writes the
/// record. So whatever stops it half way leaves the package that was there. Uninstalling renames the package's folder into staging,
/// so it's installed or it isn't.
/// </para>
/// <para>
/// Every start checks each package again in full, against the revocation list already held and with no network. What a package gives
/// the IDE comes from the bytes that were checked, and its files aren't read again.
/// </para>
/// </remarks>
internal sealed class PackageStore
{
    private const string RecordName = "installed.json", StagingName = ".staging", LockName = ".lock";
    private const int MostRecordBytes = 4096;

    // How long an install or an uninstall waits for another HexIDE's, whose clean-up at start takes a moment.
    private static readonly TimeSpan LockWait = TimeSpan.FromSeconds(3);

    // What a start reads in all, which stays in memory. A folder filled with packages can't then fill it, or hold a start up for long.
    private const int MostPackages = 256;
    private const long MostBytes = 128L * 1024 * 1024;

    // How long a rename waits for what holds a new file open, as Windows' virus scanner does.
    private static readonly TimeSpan RenameWait = TimeSpan.FromSeconds(3);

    private readonly string folder;
    private readonly string? rootKey, firstPartyKey;
    private readonly Version running;
    private readonly Func<string, TrustChain?, string?> revoked;
    private readonly int mostPackages;
    private readonly long mostBytes;
    private readonly Lock gate = new();
    // Revoked since they were last read, and nobody has been told yet.
    private readonly List<InstalledPackage> withdrawn = [];
    private ImmutableArray<InstalledPackage> installed;

    /// <param name="folder">Made when something is first installed.</param>
    /// <param name="rootKey">The root this HexIDE trusts, or null in a build that has none, which then takes no signed package.</param>
    /// <param name="revoked">As <see cref="PackageArchive.Read"/> takes it.</param>
    internal PackageStore(string folder, string? rootKey, string? firstPartyKey, Version running, Func<string, TrustChain?, string?> revoked)
        : this(folder, rootKey, firstPartyKey, running, revoked, MostPackages, MostBytes)
    {
    }

    /// <summary>One with another most, for tests.</summary>
    internal PackageStore(string folder, string? rootKey, string? firstPartyKey, Version running, Func<string, TrustChain?, string?> revoked,
        int mostPackages, long mostBytes) =>
        (this.folder, this.rootKey, this.firstPartyKey, this.running, this.revoked, this.mostPackages, this.mostBytes) =
            (Path.GetFullPath(folder), rootKey, firstPartyKey, running, revoked, mostPackages, mostBytes);

    /// <summary>This user's, checked against the list <paramref name="revocations"/> holds.</summary>
    public static PackageStore ForUser(RevocationStore revocations) => new(Path.Join(UserDataPath.Directory, "packages"),
        TrustResources.ReadText("hexide-root.pub"), TrustResources.ReadText("hexide-firstparty.pub"), PackageVerification.RunningVersion,
        (manifestHash, chain) => revocations.IsRevoked(manifestHash, chain?.Publisher.Id, chain?.Intermediate.Id, chain?.IsFirstParty == true,
            chain?.Publisher.KeyFingerprint, chain?.Intermediate.KeyFingerprint));

    /// <summary>What <see cref="Installed"/> holds has changed, or may have: an install that failed raises it too. It's raised on the
    /// thread that changed it.</summary>
    public event Action? Changed;

    /// <summary>What's installed, by id. The first read of it cleans up what an install left half done, and reads every package.</summary>
    public ImmutableArray<InstalledPackage> Installed
    {
        get
        {
            lock (gate)
            {
                if (installed.IsDefault)
                    installed = Start();
                return installed;
            }
        }
    }

    /// <summary>The packages whose contributions the IDE may use. A recovery start uses none, and still lists them, so one that breaks
    /// the IDE can be taken out.</summary>
    public IEnumerable<VerifiedPackage> Usable =>
        Static.IsRecoveryMode ? [] : Installed.Select(each => each.Package).OfType<VerifiedPackage>();

    /// <summary>Reads a package from an archive, by every check an install needs. It changes nothing.</summary>
    /// <exception cref="PackageRefusedException">HexIDE won't take it, for the reason given.</exception>
    public VerifiedPackage Read(Stream archive) => PackageArchive.Read(archive, rootKey ?? "", firstPartyKey, running, revoked);

    /// <summary>Installs a package <see cref="Read"/> took, in place of any other version of it.</summary>
    /// <exception cref="PackageStoreException">It wasn't installed, and what was there before still is.</exception>
    public void Install(VerifiedPackage package) => Change(package.Manifest.Id, () =>
    {
        var (id, version) = (package.Manifest.Id, package.Manifest.Version);
        var home = Path.Join(folder, id);
        var place = Path.Join(home, version);
        RefuseLinks(home, place);
        var isNew = Home(id) is null;
        if (isNew && Directory.Exists(home))
            throw new PackageStoreException($"'{home}' is there already, with its name in other capitals. Move it away first.");
        // A version is one thing for good, so that a record, or a person, who names it means the same files (A1).
        if (Directory.Exists(place) && Record.Read(home) is { } now && now.Version == version && now.Manifest != package.ManifestHash)
            throw new PackageStoreException($"Version {version} of it is installed already, and this file holds a different {version}. Uninstall that one first.");
        // It's here and whole. Putting it in again would leave a moment with neither.
        if (Look(id) is { Package: { } whole } && whole.ManifestHash == package.ManifestHash)
            return;
        // No more than a start reads, or this one or another would be broken at the next.
        var others = Installed.Where(each => each.Id != id).ToList();
        if (isNew && others.Count >= mostPackages || others.Sum(each => Size(each.Package)) + Size(package) > mostBytes)
            throw new PackageStoreException("There's no room for it beside what's installed. Uninstall something first.");

        var staged = Path.Join(Staging(), Guid.NewGuid().ToString("N"));
        var files = Path.Join(staged, version);
        try
        {
            Write(files, package);
            // Read back by the same checks, so what the disk holds is what was checked.
            if (ReadFolder(files).ManifestHash != package.ManifestHash)
                throw new PackageRefusedException("what was written isn't what was read");
            var record = new Record(version, package.ManifestHash);
            if (isNew)
            {
                // The files and the record in one step, so nothing is ever there without one.
                Record.Write(staged, record);
                Rename(staged, home);
            }
            else
            {
                Replace(place, files);
                Record.Write(home, record);
            }
        }
        catch (PackageRefusedException ex)
        {
            throw new PackageStoreException($"It couldn't be written: {ex.Message}", ex);
        }
        finally
        {
            // What's left waits for the next start, as an install that was cut short does.
            Remove(Path.Join(folder, StagingName));
        }
        Log.Information("PackageStore: installed {Id} {Version} ({Hash})", id, version, package.ManifestHash);
    });

    /// <summary>Takes a package out, broken or not.</summary>
    /// <exception cref="PackageStoreException">It's still installed.</exception>
    public void Uninstall(string id)
    {
        if (!PackageId.IsValid(id))
            throw new ArgumentException($"'{id}' isn't a package's id.", nameof(id));
        Change(id, () =>
        {
            if (Home(id) is not { } home)
                return;
            RefuseLinks(home);
            Rename(home, Path.Join(Staging(), Guid.NewGuid().ToString("N")));
            Remove(Path.Join(folder, StagingName));
            Log.Information("PackageStore: uninstalled {Id}", id);
        });
    }

    /// <summary>Asks again whether each package is revoked, once a newer list is in use. One that is contributes nothing from then on.</summary>
    /// <returns>The packages this withdrew.</returns>
    public ImmutableArray<InstalledPackage> ApplyRevocations()
    {
        ImmutableArray<InstalledPackage> told;
        lock (gate)
        {
            var now = Installed;
            for (var i = 0; i < now.Length; i++)
            {
                if (now[i].Package is not { } package || revoked(package.ManifestHash, package.Chain) is not { } reason)
                    continue;
                withdrawn.Add(now[i]);
                now = now.SetItem(i, now[i] with { Package = null, Problem = PackageArchive.Revoked(reason) });
                Log.Warning("PackageStore: {Id} is revoked ({Reason}), so what it contributed is withdrawn", now[i].Id, reason);
            }
            installed = now;
            told = [.. withdrawn];
            withdrawn.Clear();
        }
        if (told.Length > 0)
            Changed?.Invoke();
        return told;
    }

    private void Change(string id, Action change)
    {
        var looked = false;
        try
        {
            lock (gate)
            {
                // Read, and cleaned up, before this takes the lock that the clean-up takes.
                _ = Installed;
                // Made by the first install; an uninstall without it has nothing to do.
                Directory.CreateDirectory(folder);
                RefuseLinks();
                using var held = Hold(LockWait);
                try
                {
                    change();
                }
                finally
                {
                    LookAgain(id);
                    looked = true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PackageStoreException(ex.Message, ex);
        }
        finally
        {
            if (looked)
                Changed?.Invoke();
        }
    }

    private void LookAgain(string id)
    {
        var was = installed.FirstOrDefault(each => each.Id == id);
        var now = Look(id);
        // A newer list may have come since it was last read. Whoever asks what that list withdrew has to hear of this one too.
        if (was?.Package is { } package && now is { Package: null } && now.Version == was.Version && revoked(package.ManifestHash, package.Chain) is not null)
            withdrawn.Add(was);
        installed = [.. installed.Where(each => each.Id != id).Concat(now is null ? [] : [now]).OrderBy(each => each.Id, StringComparer.Ordinal)];
    }

    private ImmutableArray<InstalledPackage> Start()
    {
        // The IDE starts whatever is wrong here.
        try
        {
            if (!Directory.Exists(folder))
                return [];
            RefuseLinks();
            try
            {
                using var held = Hold(TimeSpan.Zero);
                CleanUp();
            }
            // Another HexIDE that holds it is installing something, or cleaning up itself. What's installed is read all the same.
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Log.Information(ex, "PackageStore: nothing was cleaned up in {Folder}", folder);
            }
            return Look();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Log.Error(ex, "PackageStore: {Folder} can't be read, so no package is used", folder);
            return [];
        }
    }

    // What an install or an uninstall that was cut short left, and the version each package was before the one it is.
    private void CleanUp()
    {
        Remove(Path.Join(folder, StagingName));
        foreach (var home in Homes())
        {
            // With no record to read, nothing says which version is in use, so nothing is removed.
            if (Record.Read(home) is not { } now)
                continue;
            var others = Directory.EnumerateDirectories(home).Where(each => PackageVersion.IsExact(Path.GetFileName(each))
                && !string.Equals(Path.GetFileName(each), now.Version, StringComparison.OrdinalIgnoreCase)).ToList();
            // Until the one in use is whole, one of these may be the only good one.
            if (others.Count > 0 && Look(home, now).Package is not null)
                others.ForEach(Remove);
        }
    }

    private ImmutableArray<InstalledPackage> Look()
    {
        var found = ImmutableArray.CreateBuilder<InstalledPackage>();
        var left = mostBytes;
        foreach (var home in Homes().Where(HasRecord))
        {
            var each = found.Count >= mostPackages || left < 0 ? null : LookAt(home);
            left -= Size(each?.Package);
            found.Add(each is null || left < 0 ? Broken(Path.GetFileName(home), "", "more is installed than HexIDE reads when it starts") : each);
        }
        return found.ToImmutable();
    }

    private InstalledPackage? Look(string id) => Home(id) is { } home && !IsLink(home) && HasRecord(home) ? LookAt(home) : null;

    private InstalledPackage LookAt(string home) => Record.Read(home) is { } record
        ? Look(home, record) : Broken(Path.GetFileName(home), "", "the record of what's installed can't be read");

    private InstalledPackage Look(string home, Record record)
    {
        var id = Path.GetFileName(home);
        try
        {
            var package = ReadFolder(Path.Join(home, record.Version));
            return package.Manifest.Id == id && package.Manifest.Version == record.Version && package.ManifestHash == record.Manifest
                ? new InstalledPackage(id, record.Version, package, null)
                : Broken(id, record.Version, "its files aren't the ones that were installed");
        }
        catch (PackageRefusedException ex)
        {
            return Broken(id, record.Version, ex.Message);
        }
    }

    private static InstalledPackage Broken(string id, string version, string why)
    {
        Log.Warning("PackageStore: {Id} {Version} is broken, so it isn't used: {Why}", id, version, why);
        return new InstalledPackage(id, version, null, why);
    }

    private static bool HasRecord(string home) => File.Exists(Path.Join(home, RecordName));

    private static long Size(VerifiedPackage? package) =>
        package is null ? 0 : package.Envelope.Values.Concat(package.Files.Values).Sum(bytes => bytes.LongLength);

    // The folders that can be a package's, by id. Anything else here isn't this store's, and is left alone. No package's id is a single
    // part: an unsigned one begins with "local.", and a signed one is under its publisher's namespace.
    private List<string> Homes() => [.. Directory.EnumerateDirectories(folder)
        .Where(home => PackageId.IsValid(Path.GetFileName(home)) && Path.GetFileName(home).Contains('.') && !IsLink(home))
        .OrderBy(Path.GetFileName, StringComparer.Ordinal)];

    // By the name the disk has. Windows and macOS would open a folder by another spelling too, and the next start wouldn't list it.
    private string? Home(string id) => Directory.EnumerateDirectories(folder).FirstOrDefault(home => Path.GetFileName(home) == id);

    // One that can't be asked is taken for what it seems, and then reading its files says what is wrong with it.
    private static bool IsLink(string home)
    {
        try { return Links.IsLink(home); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    // Made, or made again: whatever else has its name is in the way of every install.
    private string Staging()
    {
        var staging = Path.Join(folder, StagingName);
        RefuseLinks(staging);
        if (File.Exists(staging))
            File.Delete(staging);
        return Directory.CreateDirectory(staging).FullName;
    }

    private VerifiedPackage ReadFolder(string place) => PackageArchive.ReadFolder(place, rootKey ?? "", firstPartyKey, running, revoked);

    private static void Write(string place, VerifiedPackage package)
    {
        foreach (var (path, bytes) in package.Envelope.Concat(package.Files))
        {
            // Every name was checked when the package was read (PackagePath), so none leads out of the folder.
            var file = Path.Join(place, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
    }

    // The packages folder itself, and each folder gone through inside it (A8, point 6).
    private void RefuseLinks(params string[] within)
    {
        if (within.Prepend(folder).FirstOrDefault(Links.IsLink) is { } link)
            throw new PackageStoreException($"'{link}' is a link, and packages are kept only in a folder of their own.");
    }

    private FileStream Hold(TimeSpan wait)
    {
        var path = Path.Join(folder, LockName);
        RefuseLinks(path);
        for (var until = DateTime.UtcNow + wait; ; Thread.Sleep(50))
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (DateTime.UtcNow < until)
            {
            }
            catch (IOException ex)
            {
                throw new PackageStoreException("Another HexIDE is changing what's installed. Try again when it has finished.", ex);
            }
        }
    }

    // What was there goes back if the new one can't take its place.
    private void Replace(string place, string files)
    {
        string? old = null;
        if (Directory.Exists(place))
            Rename(place, old = Path.Join(folder, StagingName, Guid.NewGuid().ToString("N")));
        try
        {
            Rename(files, place);
        }
        catch when (old is not null)
        {
            Rename(old, place);
            throw;
        }
    }

    private static void Rename(string from, string to)
    {
        for (var until = DateTime.UtcNow + RenameWait; ; Thread.Sleep(100))
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && DateTime.UtcNow < until)
            {
                Log.Debug(ex, "PackageStore: waiting to rename {Folder}", from);
            }
        }
    }

    // A link is removed, and what it leads to is left alone. What can't be removed now is removed at a later start.
    private static void Remove(string path)
    {
        try
        {
            if (Links.IsLink(path))
                Directory.Delete(path);
            else if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            else if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "PackageStore: couldn't remove {Folder}, which the next start tries again", path);
        }
    }

    // Which version is in use, and the digest of its manifest. Until this names it, a package isn't installed.
    private sealed record Record(string Version, string Manifest)
    {
        public static Record? Read(string home)
        {
            var path = Path.Join(home, RecordName);
            try
            {
                if (Links.IsLink(path))
                    return null;
                RegularFile.ThrowIfIrregular(path);
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (stream.Length > MostRecordBytes)
                    return null;
                using var json = JsonDocument.Parse(stream);
                return json.RootElement.ValueKind == JsonValueKind.Object
                    && json.RootElement.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.String
                    && json.RootElement.TryGetProperty("manifest", out var manifest) && manifest.ValueKind == JsonValueKind.String
                    // It becomes part of a path.
                    && PackageVersion.IsExact(version.GetString()!)
                    ? new Record(version.GetString()!, manifest.GetString()!)
                    : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                Log.Debug(ex, "PackageStore: {Record} can't be read", path);
                return null;
            }
        }

        public static void Write(string home, Record record) => AtomicFileWriter.WriteAllText(Path.Join(home, RecordName),
            $$"""{ "version": "{{record.Version}}", "manifest": "{{record.Manifest}}" }""" + "\n");
    }
}
