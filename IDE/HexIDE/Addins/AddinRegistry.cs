using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using HexIDE.Addins;
using Avalonia.Threading;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Packages;
using Serilog;

namespace HexIDE.Addins;

internal sealed class AddinRegistry : IAddinRegistry, IAddinLoader
{
    private readonly IPackageVerifier _verifier;
    private readonly ISettingsService _settings;
    private readonly IDeveloperModeService _devMode;
    private readonly IWindowManager _windowManager;
    private readonly ILocalizationService _localization;
    private readonly ConsentStore _consent;
    private readonly RevocationStore _revocations;
    private readonly List<AddinContext> _contexts = [];
    private readonly string _stateFilePath;
    // HexIDE's own folder first, then the person's, if there is one to read (#8605).
    private readonly string[] _addinsDirectories;
    private readonly PackageFolderComparer _packageFolders;
    private readonly string? _ownAddinsDirectory;
    // The packages that are switched off, by their folder, and those of the person's folder that they switched on, or allowed, though
    // one by that name is off elsewhere.
    private readonly HashSet<string> _disabled;
    private readonly HashSet<string> _switchedOn;
    // Those of the first that are there, with the program.
    private readonly HashSet<string> _offWithTheProgram;
    private IHexIdeHost? _host;
    private bool _disposed;
    private bool _hasPackages;
    private RevocationMonitor? _revocationMonitor;
    private readonly PackageStore? _dataPackages;
    private readonly object _serverTrustGate = new();
    private readonly HashSet<string> _revokedConsent = new(StringComparer.Ordinal);
    // What each add-in contributed that is taken out when it is disabled or its consent is revoked: its language servers,
    // debug launches, project types, resources, language packs and the designer's drawer, by owner.
    private readonly Dictionary<ContributionOwner, List<IDisposable>> _contributions = [];

    // Whose contributions a list holds (#5597): the package that loaded, by its directory; a composed owner, the Basic
    // provider, which is never a package, by its id; or an owner in no package, a host or test assembly, by its id. No
    // package's id addresses another's registrations: a refused row with a loaded package's id, or the provider's, owns none.
    private enum OwnerKind { Package, Composed, Unpackaged }

    private readonly record struct ContributionOwner(string Key, OwnerKind Kind)
    {
        // A package's directory as the file system gave it; an id in any case.
        private StringComparer Comparer => Kind == OwnerKind.Package ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

        public bool Equals(ContributionOwner other) => Kind == other.Kind && Comparer.Equals(Key, other.Key);

        public override int GetHashCode() => HashCode.Combine(Comparer.GetHashCode(Key), Kind);
    }
    private readonly bool _recoveryMode = Static.IsRecoveryMode;

    private static readonly JsonSerializerOptions s_jsonOptions = new() { WriteIndented = true };

    public AddinRegistry(IPackageVerifier verifier, ISettingsService settings, IDeveloperModeService devMode,
                         IWindowManager windowManager, ILocalizationService localization)
        : this(verifier, settings, devMode, windowManager, localization, new RevocationStore(), null)
    {
    }

    /// <summary>With the revocation list and the installed packages it shares with the rest of the IDE. One check, at start and every
    /// hour, serves add-ins and packages both (openspec/changes/2026-11-03-package-format/design.md, A8, point 10).</summary>
    internal AddinRegistry(IPackageVerifier verifier, ISettingsService settings, IDeveloperModeService devMode,
                           IWindowManager windowManager, ILocalizationService localization,
                           RevocationStore revocations, PackageStore? dataPackages)
        : this(verifier, settings, devMode, windowManager, localization,
               new ConsentStore(), revocations, DefaultStateFilePath(),
               BundledAddinsPath.Directory, dataPackages, OwnAddinsPath.Directory)
    {
    }

    /// <summary>
    /// Every per-user and per-install location named explicitly, so a test can run the real registry against a
    /// temporary directory instead of the user's profile. The public constructor supplies the real ones and
    /// behaves exactly as it did before this existed.
    /// </summary>
    internal AddinRegistry(IPackageVerifier verifier, ISettingsService settings, IDeveloperModeService devMode,
                           IWindowManager windowManager, ILocalizationService localization,
                           ConsentStore consent, RevocationStore revocations, string stateFilePath,
                           string addinsDirectory, PackageStore? dataPackages = null, string? ownAddinsDirectory = null)
    {
        _dataPackages = dataPackages;
        _verifier = verifier;
        _settings = settings;
        _devMode = devMode;
        _windowManager = windowManager;
        _localization = localization;
        _consent = consent;
        _revocations = revocations;
        _stateFilePath = stateFilePath;
        if (ownAddinsDirectory is not null && OwnAddinsPath.IsHere(ownAddinsDirectory) && !SamePlace(ownAddinsDirectory, addinsDirectory))
            _ownAddinsDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ownAddinsDirectory));
        _addinsDirectories = _ownAddinsDirectory is null ? [addinsDirectory] : [addinsDirectory, _ownAddinsDirectory];
        _packageFolders = PackageFolderComparer.For(_addinsDirectories);
        (_disabled, _switchedOn) = LoadChoices();
        _offWithTheProgram = new HashSet<string>(_packageFolders);
    }

    // ── IAddinLoader ─────────────────────────────────────────────

    public void LoadAll(IHexIdeHost host)
    {
        if (_recoveryMode)
            return;
        _host = host;   // retained for the post-window consent pass (late-loading consented add-ins)

        // Unsigned packages load only when BOTH the session is in developer mode AND the persisted
        // capability is on — neither alone is sufficient (the gate the developer-mode spec defines).
        var allowUnsigned = _devMode.IsEnabled && _settings.LoadUnsignedAddins;
        if (allowUnsigned)
            Log.Warning("AddinRegistry: developer mode + load-unsigned-add-ins is ON — unsigned add-ins will load");

        // Verify every folder before loading any code, so a verified package wins over an unsigned copy, and HexIDE's own folder over the
        // person's.
        var packages = new List<(string Directory, PackageVerificationResult Result)>();
        foreach (var dir in _addinsDirectories)
            Discover(dir, packages);
        // Refresh before loading code or offering consent, with a short timeout and fail-open. First-party packages
        // count too: a build revocation applies to them, and a default install has nothing else (#5572).
        _hasPackages = packages.Any(package => package.Result.Manifest is not null);
        RefreshRevocations();

        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Guard EACH package: a third-party package that can't be read/verified/loaded (a locked .sig held by AV on
        // first launch, an inaccessible subdir, a MAX_PATH path, a malformed load) must be skipped — never abort the
        // rest of the add-ins nor unwind through IDE startup. Startup robustness beats loading one broken add-in.
        foreach (var (packageDir, result) in NewestFirst(packages.OrderByDescending(package => package.Result.IsVerified)))
        {
            try
            {
                LoadPackage(packageDir, result, allowUnsigned, host, owners);
            }
            catch (Exception ex)
            {
                RefuseUnchecked(packageDir, BuildInfo(packageDir, result), ex);
            }
        }
    }

    // Of the copies of one add-in by one publisher the newest comes first, and so runs: an update in the person's folder mustn't wait for
    // an administrator to delete the old one. HexIDE's own keep their order, the one with the program first (#8605).
    private static IEnumerable<(string Directory, PackageVerificationResult Result)> NewestFirst(
        IEnumerable<(string Directory, PackageVerificationResult Result)> packages) => packages
        .GroupBy(package => package.Result is { IsVerified: true, IsFirstParty: false, PublisherId: { } publisher, Manifest: { } manifest }
            ? (manifest.Id.ToUpperInvariant(), publisher) : (package.Directory, ""))
        .SelectMany(copies => copies.OrderByDescending(package => package.Result.Manifest?.Version, AddinVersionComparer.Instance));

    // A profile can be kept in the program's folder, or the person's folder be a link to the program's. Each package would be there twice.
    private static bool SamePlace(string a, string b) => HostFilePath.Comparer.Equals(LeadsTo(a), LeadsTo(b));

    private static string LeadsTo(string folder)
    {
        folder = LocalPath.FullPath(folder);
        return Path.TrimEndingDirectorySeparator(LocalPath.Follow(folder, LocalPath.ShareOf(folder))?.Path ?? folder);
    }

    private bool IsOwn(string packageDir) => _ownAddinsDirectory is not null
        && HostFilePath.Comparer.Equals(Path.GetDirectoryName(packageDir), _ownAddinsDirectory);

    // Installing HexIDE is the consent for the add-ins that come with it. A first-party build in the person's folder didn't.
    private bool ComesWithHexIDE(string packageDir, bool isFirstParty) => isFirstParty && !IsOwn(packageDir);

    // The answer to the question goes by the build, and "off" by the folder. So an add-in that was allowed, switched off and then moved
    // into the person's folder, or copied there, would run on that answer. It's off there too, until the person says otherwise (#8605).
    // A build that nobody has allowed is asked about instead, where the one that's off is still with the program: it's the newer one
    // beside an old one that takes an administrator to delete.
    private bool IsOffElsewhere(string packageDir, string id, string? manifestHash)
    {
        if (!IsOwn(packageDir) || _switchedOn.Contains(packageDir))
            return false;
        var off = OffElsewhere(packageDir, id);
        return off.Count > 0 && (!off.TrueForAll(_offWithTheProgram.Contains)
                                 || _consent.GetDecision(manifestHash ?? "") == ConsentDecisions.Allow);
    }

    private List<string> OffElsewhere(string packageDir, string id) => [.. _disabled.Where(off => !IsOwn(off)
        && Path.GetFileName(off) is { Length: > 0 } name
        && (string.Equals(name, id, StringComparison.OrdinalIgnoreCase)
            || _packageFolders.Equals(Path.Join(Path.GetDirectoryName(packageDir), name), packageDir)))];

    // Each immediate subdirectory is a package (addins/<id>/ with an addin.json manifest). One folder that can't be read doesn't cost the
    // add-ins in the other.
    private void Discover(string dir, List<(string Directory, PackageVerificationResult Result)> packages)
    {
        if (!Directory.Exists(dir))
        {
            Log.Debug("AddinRegistry: addins/ folder not found at {Dir} — skipping", dir);
            ForgetSwitchedOn(dir, []);
            return;
        }
        string[] packageDirs;
        try
        {
            packageDirs = Directory.GetDirectories(dir);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "AddinRegistry: cannot enumerate {Dir} — none of its add-ins loaded", dir);
            return;
        }
        ForgetSwitchedOn(dir, packageDirs);
        Array.Sort(packageDirs, StringComparer.Ordinal);
        foreach (var packageDir in packageDirs)
        {
            try
            {
                var fullPath = Path.GetFullPath(packageDir);
                if (_disabled.Contains(fullPath))
                {
                    if (!IsOwn(fullPath))
                        _offWithTheProgram.Add(fullPath);
                    _contexts.Add(new AddinContext(ShallowInfo(fullPath)) { Status = AddinStatus.Disabled, PackageDirectory = fullPath });
                    Log.Debug("AddinRegistry: {Dir} is disabled — skipped", fullPath);
                    continue;
                }
                if (AddinPackagePath.LeadsElsewhere(fullPath) is { } elsewhere)
                {
                    RefuseFolderElsewhere(fullPath, elsewhere);
                    continue;
                }
                packages.Add((fullPath, _verifier.Verify(fullPath)));
            }
            catch (Exception ex)
            {
                RefuseUnchecked(packageDir, ShallowInfo(packageDir), ex);
            }
        }
    }

    // "On" is said of a package that is there. Kept once that one is gone, it would let in another by its name that has been switched
    // off since (#8605). A folder that can't be read says nothing about what is in it.
    private void ForgetSwitchedOn(string dir, string[] packageDirs)
    {
        if (dir == _ownAddinsDirectory && _switchedOn.RemoveWhere(on => !packageDirs.Contains(on, _packageFolders)) > 0)
            SaveChoices();
    }

    // Data packages were read against the list already held, so a newer one is asked about them again.
    private void RefreshRevocations()
    {
        if (!AnyInstalled || string.IsNullOrWhiteSpace(_settings.RevocationListUrl))
            return;
        if (_revocations.RefreshFromUrl(_settings.RevocationListUrl, TimeSpan.FromSeconds(3)) == RevocationRefresh.Applied)
            _dataPackages?.ApplyRevocations();
    }

    private bool AnyInstalled => _hasPackages || _dataPackages is { Installed.Length: > 0 };

    private void LoadPackage(string packageDir, PackageVerificationResult result, bool allowUnsigned, IHexIdeHost host,
        Dictionary<string, string> owners)
    {
        // A directory without a manifest is simply not an add-in package. Somebody writing one is told, though: it's the
        // first thing they leave out, and the page said that nothing was installed (#8334).
        if (result.Manifest is null && result.Error == "addin.json not found")
        {
            if (_devMode.IsEnabled)
            {
                var folder = new AddinContext(ShallowInfo(packageDir)) { RefusedAtLoad = true, PackageDirectory = packageDir };
                _contexts.Add(folder);
                Refuse(folder, new AddinMessage("Str.Addins.NoManifest"));
            }
            else
                Log.Information("AddinRegistry: {Dir} has no addin.json, so it isn't an add-in — skipped", packageDir);
            return;
        }

        var info = BuildInfo(packageDir, result);

        // Verification stops at a link before it reads anything, so there is no manifest to go on with (#7804).
        if (result.LinkInPackage is { } link)
        {
            RefuseFileOutside(packageDir, info, link);
            return;
        }

        if (result.Verdict == PackageVerdict.Incompatible)
        {
            var details = new AddinMessage("Str.Addins.Incompatible", result.Manifest!.Schema,
                result.Manifest.MinHexideVersion ?? "—", AddinManifest.CurrentSchema,
                PackageVerification.RunningVersion.ToString(3));
            var message = string.Format(_localization.GetString(details.Key), details.Arguments);
            info = info with { CompatibilityError = message, CompatibilityMessage = details };
            _contexts.Add(new AddinContext(info) { RefusedAtLoad = true, Status = AddinStatus.Incompatible, ErrorMessage = message, PackageDirectory = packageDir });
            Log.Warning("AddinRegistry: {Dir} is incompatible ({Reason}) — not loaded", packageDir, result.Error);
            return;
        }

        // HexIDE's own ids, hexide. and under it, are kept for packages the first-party key signed: the Basic provider is
        // hexide.basic, and phase 3 of #3411 loads it as such a package (#5597).
        if (result.Manifest is { } reservedManifest && PublisherNamespaces.IsReserved(reservedManifest.Id) && !result.IsFirstParty)
        {
            var message = string.Format(_localization.GetString("Str.Addins.ReservedId"), reservedManifest.Id);
            info = info with { LoadError = new AddinMessage("Str.Addins.ReservedId", reservedManifest.Id) };
            _contexts.Add(new AddinContext(info) { RefusedAtLoad = true, Status = AddinStatus.Error, ErrorMessage = message, PackageDirectory = packageDir });
            Log.Warning("AddinRegistry: {Message}", message);
            return;
        }

        if (result.Manifest is { } duplicateManifest && owners.TryGetValue(duplicateManifest.Id, out var ownerDirectory))
        {
            var message = string.Format(_localization.GetString("Str.Addins.DuplicateId"), duplicateManifest.Id, ownerDirectory);
            info = info with { LoadError = new AddinMessage("Str.Addins.DuplicateId", duplicateManifest.Id, ownerDirectory) };
            _contexts.Add(new AddinContext(info) { RefusedAtLoad = true, Status = AddinStatus.Error, ErrorMessage = message, PackageDirectory = packageDir });
            Log.Warning("AddinRegistry: {Message}", message);
            return;
        }

        if (!result.IsVerified && !allowUnsigned)
        {
            _contexts.Add(new AddinContext(info) { RefusedAtLoad = true, Status = AddinStatus.Untrusted, ErrorMessage = result.Error, PackageDirectory = packageDir });
            Log.Warning("AddinRegistry: {Dir} is untrusted ({Reason}) — skipped (developer mode + load-unsigned-add-ins required)",
                packageDir, result.Error);
            return;
        }

        if (result.Manifest is not { Entry.Length: > 0, ListsItsFiles: true } manifest)
        {
            var reason = result.Error ?? "no manifest";
            _contexts.Add(new AddinContext(info with { LoadError = new AddinMessage(NotChecked, reason) })
                { RefusedAtLoad = true, Status = AddinStatus.Error, ErrorMessage = reason, PackageDirectory = packageDir });
            Log.Warning("AddinRegistry: {Dir} has no usable manifest ({Reason}) — skipped", packageDir, result.Error);
            return;
        }

        // A file the package would load from outside its own folder (#6416). Verification refuses such a path before it opens
        // the file, but a package that failed it still gets here in developer mode. Refused before consent.
        if (AddinPackagePath.FirstOutside(packageDir, manifest) is { } outside)
        {
            RefuseFileOutside(packageDir, info, outside);
            return;
        }

        // An entry named after an assembly a host HexIDE assembly grants its internals to would compile against them
        // (#7526). Refused here, so it's never offered for consent, and again on the assembly as loaded, which is the name
        // the runtime's friend check reads. A package the first-party key signed may: the automation add-in keeps such a
        // grant (openspec/changes/2026-12-12-automation-as-an-addin).
        if (!result.IsFirstParty && AddinPackagePath.Inside(packageDir, manifest.Entry) is { } entryFile
            && ReservedEntryName(entryFile) is { } reservedName)
        {
            var message = string.Format(_localization.GetString("Str.Addins.ReservedAssemblyName"), reservedName);
            info = info with { LoadError = new AddinMessage("Str.Addins.ReservedAssemblyName", reservedName) };
            _contexts.Add(new AddinContext(info) { RefusedAtLoad = true, Status = AddinStatus.Error, ErrorMessage = message, PackageDirectory = packageDir });
            Log.Warning("AddinRegistry: {Message}", message);
            return;
        }

        if (IsOffElsewhere(packageDir, manifest.Id, result.ManifestHash))
        {
            _contexts.Add(new AddinContext(info) { Status = AddinStatus.Disabled, PackageDirectory = packageDir, Manifest = manifest });
            Log.Information("AddinRegistry: {Dir} stays off, as {Id} was switched off in another folder", packageDir, manifest.Id);
            return;
        }

        owners.Add(manifest.Id, packageDir);

        var status = result.IsVerified ? AddinStatus.Loaded : AddinStatus.DeveloperUnsigned;

        // Revocation outranks everything: a revoked package never loads and is never prompted. Build
        // (hash) revocation hits everyone including first-party; publisher/intermediate revocation exempts
        // key-pinned first-party (so a marketplace compromise can't disable the bundled add-ins). A revoked
        // publisher key reaches first-party too; a revoked intermediate key doesn't (#5315).
        if (_revocations.IsRevoked(result.ManifestHash, result.PublisherId, result.IntermediateId, result.IsFirstParty,
                result.Chain?.Publisher.KeyFingerprint, result.Chain?.Intermediate.KeyFingerprint) is { } revokeReason)
        {
            _contexts.Add(new AddinContext(info) { Status = AddinStatus.Revoked, ErrorMessage = revokeReason, PackageDirectory = packageDir, Manifest = manifest });
            Log.Warning("AddinRegistry: {Title} REVOKED ({Reason}) — not loaded", info.Title, revokeReason);
            return;
        }

        // Consent gate: first-party packages that lie with the program are pre-consented (installing HexIDE is consent for its
        // own features); everything else needs the user's recorded first-load decision, keyed by the
        // manifest hash. With no decision the add-in is AwaitingConsent and is NOT loaded here — the
        // prompt is deferred to the post-window pass, because LoadAll runs before the window (and thus
        // before any modal can have an owner) exists.
        // First-party is pinned to the first-party publisher KEY (PackageVerification.IsFirstParty),
        // not the publisherId string — a mis-issued id or a compromised intermediate cannot masquerade.
        if (!ComesWithHexIDE(packageDir, result.IsFirstParty))
        {
            var decision = _consent.GetDecision(result.ManifestHash ?? "");
            if (decision == ConsentDecisions.Block)
            {
                _contexts.Add(new AddinContext(info) { Status = AddinStatus.ConsentDenied, PackageDirectory = packageDir, Manifest = manifest });
                Log.Information("AddinRegistry: {Title} blocked by a prior consent decision — not loaded", info.Title);
                return;
            }
            if (decision is null)
            {
                _contexts.Add(new AddinContext(info)
                {
                    Status = AddinStatus.AwaitingConsent,
                    PackageDirectory = packageDir,
                    Manifest = manifest,
                    PendingResult = result,
                });
                Log.Information("AddinRegistry: {Title} awaiting first-load consent", info.Title);
                return;
            }
            // decision == Allow → fall through and load.
        }

        var ctx = new AddinContext(info) { PackageDirectory = packageDir, Manifest = manifest };
        _contexts.Add(ctx);
        LoadEntry(ctx, result, status, host);
    }

    /// <summary>
    /// The entry's assembly name when a host assembly grants its internals to that name, read from the file's metadata
    /// without loading it. Null when it's free, or when the file can't be read as an assembly: loading it then reports why.
    /// </summary>
    private string? ReservedEntryName(string entryPath)
    {
        string? name;
        try
        {
            name = AssemblyName.GetAssemblyName(entryPath).Name;
        }
        catch (Exception ex) when (ex is IOException or BadImageFormatException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
        return name is not null && IsReservedName(name) ? name : null;
    }

    /// <summary>Whether a host assembly grants its internals to that name; for tests, which make the reading of them fail.</summary>
    internal Func<string, bool> IsReservedName { get; init; } = name => HostFriendAssemblies.Names.Contains(name);

    private const string NotChecked = "Str.Addins.CouldNotBeChecked";

    // Something threw while a package was being checked, such as one of HexIDE's own files being locked. It's refused, and
    // listed with the reason as any other refusal is, or the add-in would only seem to have gone (#7904).
    private void RefuseUnchecked(string packageDir, AddinInfo info, Exception error)
    {
        Log.Error(error, "AddinRegistry: couldn't check package {Dir} — skipped", packageDir);
        if (_contexts.Exists(context => _packageFolders.Equals(context.PackageDirectory, packageDir)))
            return;
        _contexts.Add(new AddinContext(info with { LoadError = new AddinMessage(NotChecked, error.Message) })
            { RefusedAtLoad = true, Status = AddinStatus.Error, ErrorMessage = error.Message, PackageDirectory = packageDir });
    }

    // A file that is outside the package's folder, or a link in it, found before consent or, below, after it.
    private void RefuseFileOutside(string packageDir, AddinInfo info, string file)
    {
        var details = new AddinMessage("Str.Addins.FileOutsidePackage", file);
        var message = string.Format(_localization.GetString(details.Key), details.Arguments);
        _contexts.Add(new AddinContext(info with { LoadError = details }) { RefusedAtLoad = true, Status = AddinStatus.Error, ErrorMessage = message, PackageDirectory = packageDir });
        Log.Warning("AddinRegistry: {Dir}: {Message}", packageDir, message);
    }

    private void RefuseFileOutside(AddinContext ctx, string file) => Refuse(ctx, new AddinMessage("Str.Addins.FileOutsidePackage", file));

    // A package whose folder is a link to another computer, found before it's opened or, below, after consent. Its manifest is never
    // read, so its row has the folder's name.
    private void RefuseFolderElsewhere(string packageDir, string target)
    {
        var ctx = new AddinContext(ShallowInfo(packageDir)) { RefusedAtLoad = true, PackageDirectory = packageDir };
        _contexts.Add(ctx);
        RefuseFolderElsewhere(ctx, target);
    }

    private void RefuseFolderElsewhere(AddinContext ctx, string target) => Refuse(ctx, new AddinMessage("Str.Addins.FolderElsewhere", target));

    private void Refuse(AddinContext ctx, AddinMessage details)
    {
        ctx.Status = AddinStatus.Error;
        ctx.ErrorMessage = string.Format(_localization.GetString(details.Key), details.Arguments);
        ctx.Info = ctx.Info with { LoadError = details };
        Log.Warning("AddinRegistry: {Title}: {Message}", ctx.Info.Title, ctx.ErrorMessage);
    }

    /// <summary>Loads + initializes the entry assembly into <paramref name="ctx"/> (used both at startup
    /// for consented add-ins and later, after consent is granted).</summary>
    private void LoadEntry(AddinContext ctx, PackageVerificationResult result, AddinStatus status, IHexIdeHost host)
    {
        try
        {
            // The folder itself can have become a link while consent was asked (#7882).
            if (AddinPackagePath.LeadsElsewhere(ctx.PackageDirectory) is { } elsewhere)
            {
                RefuseFolderElsewhere(ctx, elsewhere);
                return;
            }
            // Both startup and post-consent loads must still match the discovery verification.
            var fresh = _verifier.Verify(ctx.PackageDirectory);
            if (fresh.LinkInPackage is { } link)
            {
                RefuseFileOutside(ctx, link);
                return;
            }
            if (fresh.Verdict != result.Verdict
                || !string.Equals(fresh.ManifestHash, result.ManifestHash, StringComparison.Ordinal)
                || fresh.Manifest is not { } manifest)
            {
                var message = _localization.GetString("Str.Addins.ChangedAfterVerification");
                ctx.Status = AddinStatus.Error;
                ctx.ErrorMessage = message;
                ctx.Info = ctx.Info with { LoadError = new AddinMessage("Str.Addins.ChangedAfterVerification") };
                Log.Warning("AddinRegistry: {Title}: {Message}", ctx.Info.Title, message);
                return;
            }

            // Checked again: a folder in the package can have become a link since discovery, while consent was asked (#6416).
            var outside = AddinPackagePath.FirstOutside(ctx.PackageDirectory, manifest);
            if (outside is not null || AddinPackagePath.Inside(ctx.PackageDirectory, manifest.Entry) is not { } entryPath)
            {
                RefuseFileOutside(ctx, outside ?? manifest.Entry);
                return;
            }

            var alc = new AddinLoadContext(ctx.PackageDirectory, manifest);
            ctx.LoadContext = alc;
            var assembly = alc.LoadFromAssemblyPath(entryPath);
            bool reserved;
            try
            {
                reserved = !result.IsFirstParty && assembly.GetName().Name is { } name && IsReservedName(name);
            }
            catch (Exception ex)
            {
                ctx.Status = AddinStatus.Error;
                ctx.ErrorMessage = ex.Message;
                ctx.Info = ctx.Info with { LoadError = new AddinMessage(NotChecked, ex.Message) };
                Log.Error(ex, "AddinRegistry: couldn't check {Dir} — not loaded", ctx.PackageDirectory);
                return;
            }
            if (reserved)
            {
                var loadedName = assembly.GetName().Name!;
                var message = string.Format(_localization.GetString("Str.Addins.ReservedAssemblyName"), loadedName);
                ctx.Status = AddinStatus.Error;
                ctx.ErrorMessage = message;
                ctx.Info = ctx.Info with { LoadError = new AddinMessage("Str.Addins.ReservedAssemblyName", loadedName) };
                Log.Warning("AddinRegistry: {Title}: {Message}", ctx.Info.Title, message);
                return;
            }

            var addinType = assembly.GetExportedTypes()
                .FirstOrDefault(t => typeof(IAddin).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
            if (addinType is null)
            {
                ctx.Status = AddinStatus.Error;
                ctx.ErrorMessage = "no IAddin implementation found";
                Log.Warning("AddinRegistry: no IAddin implementor in {Dir} — skipped", ctx.PackageDirectory);
                return;
            }

            var addin = (IAddin)Activator.CreateInstance(addinType)!;
            InitializeAddin(ctx, addin, status, host);
        }
        catch (Exception ex)
        {
            ctx.Status = AddinStatus.Error;
            ctx.ErrorMessage = ex.Message;
            Log.Warning(ex, "AddinRegistry: failed to load {Dir}", ctx.PackageDirectory);
        }
    }

    internal void InitializeAddin(AddinContext ctx, IAddin addin, AddinStatus status, IHexIdeHost host)
    {
        try
        {
            using var contributions = new AddinInitializationScope();
            ctx.Instance = addin;
            var origin = new AddinOrigin(ctx.Info.Id, ctx.Info.Title, ctx.Info.Chain?.IsFirstParty == true,
                status == AddinStatus.DeveloperUnsigned) { PublisherNamespaces = ctx.Info.PublisherNamespaces };
            addin.Initialize(host.ToolWindows is AddinToolWindowService tools
                ? new AddinOwnedHost(host, tools.ForOwner(origin, (title, thrown) => ReportThrown(origin, title, thrown)), origin,
                    () => IsWithdrawn(ctx))
                : host);
            ctx.InitializationWithdrawals = contributions.Complete();
            ctx.Status = status;
            Log.Information("AddinRegistry: {Title} v{Version} loaded from {Dir} [{Trust}]",
                ctx.Info.Title, ctx.Info.Version, ctx.PackageDirectory,
                status == AddinStatus.Loaded ? $"verified: {ctx.Info.Publisher}" : "developer-unsigned");
        }
        catch (Exception ex)
        {
            ctx.Status = AddinStatus.Error;
            ctx.ErrorMessage = ex.Message;
            Log.Warning(ex, "AddinRegistry: failed to initialize {Dir}", ctx.PackageDirectory);
            try { addin.Dispose(); }
            catch (Exception cleanup) { Log.Warning(cleanup, "AddinRegistry: error disposing failed add-in"); }
            ctx.Instance = null;
        }
    }

    /// <summary>
    /// Prompts (modally) for every add-in still <see cref="AddinStatus.AwaitingConsent"/> and, on Allow,
    /// records the decision and late-loads it. Must run AFTER the main window is shown (so the modal has
    /// an owner); the MCP server runs on a background thread so the modal does not block it.
    /// </summary>
    public async Task PromptPendingConsentAsync()
    {
        if (_host is not { } host)
            return;

        // Snapshot: prompting mutates statuses, not the list.
        var pending = _contexts
            .Where(c => c.Status == AddinStatus.AwaitingConsent && c.PendingResult is not null)
            .ToList();

        foreach (var ctx in pending)
        {
            var result = ctx.PendingResult!;
            ctx.PendingResult = null;   // clear up-front so an exception can't leave it pending/re-promptable
            // A revocation can land while an earlier prompt is open: never ask about, or load, a build it refuses (#5577).
            if (ctx.Status != AddinStatus.AwaitingConsent || RefuseIfRevoked(ctx, result))
                continue;
            var vm = new AddinConsentDialogViewModel(
                ctx.Info.Title, ctx.Info.Version, ctx.Info.Author,
                result.IsVerified ? result.PublisherDisplayName : null,
                _localization,
                result.Chain, _windowManager, result.UnrecognisedRootFingerprint, result.UnrecognisedRootIsRetired);

            bool allowed;
            try
            {
                allowed = await _windowManager.ShowDialog(vm);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "AddinRegistry: consent dialog failed for {Title}", ctx.Info.Title);
                continue;
            }

            if (_disposed)
                return;   // the IDE was shut down while the consent dialog was open — do not load anything

            // Checked again: the hourly check can revoke it while the dialog is open, and its posted job runs in the modal's
            // frame. Neither answer then changes anything, and nothing is recorded for a refused build.
            if (ctx.Status != AddinStatus.AwaitingConsent || RefuseIfRevoked(ctx, result))
            {
                Log.Warning("AddinRegistry: {Title} was revoked while its consent prompt was open — not loaded", ctx.Info.Title);
                continue;
            }

            lock (_serverTrustGate)
            {
                _consent.Record(ctx.Info.Id, result.PublisherId ?? "", result.ManifestHash ?? "",
                    allowed ? ConsentDecisions.Allow : ConsentDecisions.Block);
                // Asked about beside an old one that's off. Allowed now, it would be off with that one at the next start.
                if (allowed && IsOwn(ctx.PackageDirectory) && OffElsewhere(ctx.PackageDirectory, ctx.Info.Id).Count > 0
                    && _switchedOn.Add(ctx.PackageDirectory))
                    SaveChoices();
            }

            if (!allowed)
            {
                ctx.Status = AddinStatus.ConsentDenied;
                Log.Information("AddinRegistry: {Title} blocked by the user at the consent prompt", ctx.Info.Title);
                continue;
            }

            LoadEntry(ctx, result, result.IsVerified ? AddinStatus.Loaded : AddinStatus.DeveloperUnsigned, host);
        }
    }

    // ── What wasn't loaded at the start (#8628) ──────────────────

    /// <summary>Opens Options on the page of the add-in in this package folder.</summary>
    internal Action<string> OpenAddinOptions { get; set; } = folder => Static.RootViewModel?.OpenAddInOptions(folder);

    /// <summary>
    /// Said once for each add-in, version and reason. One that the person turned off or blocked isn't among them. It comes after
    /// the consent questions, so an add-in that failed once allowed is in it.
    /// </summary>
    public async Task TellWhatWasNotLoadedAsync()
    {
        if (_host is null || _disposed)
            return;
        var refused = _contexts
            .Where(ctx => ctx.Status is AddinStatus.Untrusted or AddinStatus.Incompatible or AddinStatus.Error or AddinStatus.Revoked
                && !ctx.RevokedMidSession && !IsBesideItsOwnReplacement(ctx))
            .Select(ctx => (ctx.Info, ctx.Status, Told: ToldKey(ctx)))
            .ToList();
        var told = LoadTold();
        var untold = refused.Where(addin => !told.Contains(addin.Told)).ToList();
        var options = false;
        var opened = Stopwatch.GetTimestamp();
        if (untold.Count > 0)
        {
            try
            {
                options = await _windowManager.ShowDialog(new AddinNotLoadedNoticeViewModel(
                    [.. untold.Select(addin => (addin.Info, addin.Status))], _localization));
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "AddinRegistry: couldn't show the notice for add-ins that weren't loaded");
                return;
            }
        }
        // Said only once it has been there to read: a key meant for another window closes it, and it opens by itself. An add-in that
        // loads again, or is gone, is dropped, so a later refusal is said again.
        if (untold.Count == 0 || options || Stopwatch.GetElapsedTime(opened) >= TimeToRead)
            SaveTold(told, [.. refused.Select(addin => addin.Told).Distinct()]);
        if (options && !_disposed)
            OpenAddinOptions(untold[0].Info.AssemblyPath);
    }

    // An old package, no longer verified, or an older one by the same publisher, left beside the one that runs under its id: whoever has
    // the new one misses nothing. Any other verified one is said.
    private bool IsBesideItsOwnReplacement(AddinContext refused) => refused.Info.Id.Length > 0
        && _contexts.Any(ctx => ctx.Status is AddinStatus.Loaded or AddinStatus.DeveloperUnsigned
            && string.Equals(ctx.Info.Id, refused.Info.Id, StringComparison.OrdinalIgnoreCase)
            && (refused.Info.Chain is not { } chain || chain.Publisher.Id == ctx.Info.Chain?.Publisher.Id
                && AddinVersionComparer.Instance.Compare(refused.Info.Version, ctx.Info.Version) < 0));

    /// <summary>How long the message has to be open to count as read; for tests, which close it at once.</summary>
    internal TimeSpan TimeToRead { get; set; } = TimeSpan.FromSeconds(2);

    // Which refusals have been said (ToldKey), in a file of its own. addins.json holds what the person turned off, and is written
    // only when they turn something on or off: written here, at a start, a list that couldn't be read would be saved as empty.
    private string ToldFile => Path.Combine(Path.GetDirectoryName(_stateFilePath)!, "addins-told.json");

    private HashSet<string> LoadTold()
    {
        try
        {
            return File.Exists(ToldFile)
                ? new HashSet<string>(JsonSerializer.Deserialize<string[]>(File.ReadAllText(ToldFile)) ?? [], StringComparer.Ordinal) : [];
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "AddinRegistry: Failed to read {Path}, so what it holds is said again", ToldFile);
            return [];
        }
    }

    private void SaveTold(HashSet<string> before, string[] told)
    {
        if (before.SetEquals(told))
            return;
        try
        {
            AtomicFileWriter.WriteRecoverableText(ToldFile, JsonSerializer.Serialize(told, s_jsonOptions));
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "AddinRegistry: Failed to save {Path}, so it's said again at the next start", ToldFile);
        }
    }

    private static string ToldKey(AddinContext ctx) =>
        $"{ctx.Status}|{ctx.Info.UnrecognisedRootFingerprint}|{ctx.Info.ManifestHash}|{ctx.PackageDirectory}";

    // Marks a pending add-in Revoked when the active list now refuses it, by the identity verified at load. Says whether it did.
    private bool RefuseIfRevoked(AddinContext ctx, PackageVerificationResult result)
    {
        if (_revocations.IsRevoked(result.ManifestHash, result.PublisherId, result.IntermediateId, result.IsFirstParty,
                result.Chain?.Publisher.KeyFingerprint, result.Chain?.Intermediate.KeyFingerprint) is not { } reason)
            return false;
        ctx.MarkRevokedMidSession();
        ctx.Status = AddinStatus.Revoked;
        ctx.ErrorMessage = reason;
        return true;
    }

    // ── Hourly revocation check (#5577) ──────────────────────────

    /// <summary>
    /// Starts checking the revocation list every hour, as startup did once, while any add-in or data package is installed.
    /// Called once startup has loaded the add-ins; tests never start it, so no test waits on a timer or reaches the network.
    /// </summary>
    public void StartRevocationChecks()
    {
        if (_recoveryMode)
            return;
        if (_dataPackages is not null)
            _dataPackages.Changed += Watch;
        Watch();
    }

    // The first package of a session may be installed long after startup.
    private void Watch()
    {
        lock (_serverTrustGate)
        {
            if (_disposed || _revocationMonitor is not null || !AnyInstalled)
                return;
            _revocationMonitor = new RevocationMonitor(CheckRevocations);
        }
        _revocationMonitor.Start();
    }

    /// <summary>Whether the hourly check is running.</summary>
    internal bool ChecksRevocations => _revocationMonitor is not null;

    // Off the UI thread, never holding the gate: the fetch can take its full timeout. The address is read each time, so an
    // empty revocationListUrl stops the checks without a restart.
    internal void CheckRevocations()
    {
        var url = _settings.RevocationListUrl;
        if (string.IsNullOrWhiteSpace(url))
            return;
        if (_revocations.RefreshFromUrl(url, TimeSpan.FromSeconds(3)) != RevocationRefresh.Applied)
            return;
        // Nothing awaits this task, so a failure is logged here, or nobody would know a newer list wasn't applied.
        _ = Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try { _dataPackages?.ApplyRevocations(); }
            catch (Exception ex) { Log.Error(ex, "AddinRegistry: couldn't withdraw a revoked package mid-session"); }
            try { await ApplyRevocationsAndNotifyAsync(); }
            catch (Exception ex) { Log.Error(ex, "AddinRegistry: couldn't apply a newer revocation list mid-session"); }
        });
    }

    // ── The notice, and the state Options shows (#5577) ──────────

    // Titles of revoked add-ins whose code is loaded, waiting for the notice. Only the UI thread touches these.
    private readonly List<string> _noticePending = [];
    private bool _noticeOpen;

    /// <summary>Closes HexIDE the way File → Exit does, through the main window's Closing and its prompts to save.</summary>
    internal Action CloseIde { get; set; } = () =>
        (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow?.Close();

    /// <summary>
    /// Applies the active list, then tells the user about every add-in it revoked whose code is loaded, offering to close
    /// HexIDE. An add-in that never loaded needs no notice: it shows as Revoked in Options and won't load again. Runs on the
    /// UI thread, after the withdrawal and outside the gate.
    /// </summary>
    internal async Task ApplyRevocationsAndNotifyAsync()
    {
        var revoked = ApplyRevocations();
        if (revoked.Count == 0)
            return;
        List<string> loaded;
        lock (_serverTrustGate)
            loaded = [.. _contexts
                .Where(ctx => revoked.Contains(ctx.Info) && (ctx.Instance is not null || ctx.LoadContext is not null))
                .Select(ctx => string.IsNullOrWhiteSpace(ctx.Info.Title) ? ctx.Info.Id ?? ctx.PackageDirectory : ctx.Info.Title)];
        _noticePending.AddRange(loaded);
        await ShowRevokedNoticeAsync();
    }

    // One notice at a time. Add-ins revoked while one is open are named in the next. If the notice can't be shown, the names
    // stay pending, for the next revocation to show.
    private async Task ShowRevokedNoticeAsync()
    {
        if (_noticeOpen)
            return;
        _noticeOpen = true;
        try
        {
            while (_noticePending.Count > 0 && !_disposed)
            {
                var titles = _noticePending.ToList();
                bool close;
                try
                {
                    close = await _windowManager.ShowDialog(new AddinRevokedNoticeViewModel(titles, _localization));
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "AddinRegistry: couldn't show the notice for revoked add-ins");
                    return;
                }
                _noticePending.RemoveRange(0, titles.Count);
                if (close && !_disposed)
                {
                    CloseIde();
                    return;
                }
            }
        }
        finally
        {
            _noticeOpen = false;
        }
    }

    /// <summary>
    /// The line Options → Add-Ins shows about the revocation checks: off, not yet checked, when last checked, or that the last
    /// check failed. Null when no add-in package is installed, since nothing is then checked.
    /// </summary>
    internal string? RevocationStatusLine()
    {
        if (!_hasPackages)
            return null;
        if (string.IsNullOrWhiteSpace(_settings.RevocationListUrl))
            return _localization.GetString("Str.Options.Addins.Revocation.Off");
        var checks = _revocations.Checks;
        var issued = DateTimeOffset.TryParse(_revocations.ActiveIssuedUtc, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out var time) ? Display(time) : "—";
        return checks switch
        {
            { LastAttemptFailed: true, LastFailed: { } failed, LastSucceeded: { } worked } =>
                Format("Str.Options.Addins.Revocation.Failed", Display(failed), Display(worked), issued),
            { LastAttemptFailed: true, LastFailed: { } failed } =>
                Format("Str.Options.Addins.Revocation.FailedNever", Display(failed), issued),
            { LastSucceeded: { } worked } => Format("Str.Options.Addins.Revocation.Checked", Display(worked), issued),
            _ => Format("Str.Options.Addins.Revocation.NotChecked", issued),
        };

        static string Display(DateTimeOffset time) => time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        string Format(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, _localization.GetString(key), args);
    }

    /// <summary>Raised on the UI thread after a newer list has revoked add-ins mid-session, so an open Options page can show
    /// it (#5577).</summary>
    internal event Action? RevocationsApplied;

    /// <summary>
    /// Re-checks every add-in against the active list, by the identity verified when it loaded, never re-read from disk.
    /// A revoked one is marked Revoked, and everything it contributed is taken out: what Initialize registered and what it
    /// registered since. Its code stays loaded until HexIDE restarts, but it gets no events, no command or menu of its runs,
    /// and anything it registers from now on is refused. Runs on the UI thread. Returns the add-ins it revoked.
    /// </summary>
    internal IReadOnlyList<AddinInfo> ApplyRevocations()
    {
        var revoked = new List<AddinContext>();
        lock (_serverTrustGate)
        {
            if (_disposed)
                return [];
            foreach (var ctx in _contexts)
            {
                if (ctx.RefusedAtLoad || ctx.RevokedMidSession || ctx.Status == AddinStatus.Revoked)
                    continue;
                var chain = ctx.Info.Chain;
                if (_revocations.IsRevoked(ctx.Info.ManifestHash, chain?.Publisher.Id, chain?.Intermediate.Id,
                        chain?.IsFirstParty == true, chain?.Publisher.KeyFingerprint, chain?.Intermediate.KeyFingerprint) is not { } reason)
                    continue;
                ctx.MarkRevokedMidSession();
                ctx.Status = AddinStatus.Revoked;
                ctx.ErrorMessage = reason;
                revoked.Add(ctx);
            }
        }

        foreach (var ctx in revoked)
        {
            List<IDisposable> contributions;
            lock (_serverTrustGate)
                contributions = RemoveContributions(ctx) ?? [];
            var withdrawn = new HashSet<object>(contributions, ReferenceEqualityComparer.Instance);
            DisposeContributions(ctx, contributions);
            // What Initialize registered, newest first, as a failed Initialize is rolled back; a handle already taken out
            // above is skipped, since not every handle can be disposed twice.
            var undo = ctx.InitializationWithdrawals;
            ctx.InitializationWithdrawals = [];
            for (var i = undo.Count - 1; i >= 0; i--)
            {
                if (undo[i].Target is { } target && withdrawn.Contains(target))
                    continue;
                try { undo[i](); }
                catch (Exception ex) { Log.Warning(ex, "AddinRegistry: error withdrawing a contribution of {Title}", ctx.Info.Title); }
            }
            Log.Warning("AddinRegistry: {Title} REVOKED mid-session ({Reason}) — its contributions are withdrawn; its code stays "
                + "loaded until HexIDE restarts", ctx.Info.Title, ctx.ErrorMessage);
        }
        // An open page's failure to follow must not keep the notice from showing.
        if (revoked.Count > 0)
        {
            try { RevocationsApplied?.Invoke(); }
            catch (Exception ex) { Log.Warning(ex, "AddinRegistry: an open page couldn't show a mid-session revocation"); }
        }
        return [.. revoked.Select(ctx => ctx.Info)];
    }

    public void Dispose()
    {
        if (_dataPackages is not null)
            _dataPackages.Changed -= Watch;
        _revocationMonitor?.Dispose();
        lock (_serverTrustGate) _disposed = true;
        foreach (var ctx in _contexts)
        {
            if (ctx.Instance is { } instance)
            {
                try { instance.Dispose(); }
                catch (Exception ex) { Log.Warning(ex, "AddinRegistry: error disposing {Title}", ctx.Info.Title); }
            }

            try { ctx.LoadContext?.Unload(); }
            catch (Exception ex) { Log.Warning(ex, "AddinRegistry: error unloading {Title}", ctx.Info.Title); }
        }
        lock (_serverTrustGate) _contexts.Clear();
    }

    // ── IAddinRegistry ───────────────────────────────────────────

    public IReadOnlyList<AddinInfo> GetAll() => [.. _contexts.Select(c => c.Info)];

    public AddinStatus GetStatus(string assemblyPath)
    {
        var norm = Path.GetFullPath(assemblyPath);
        var ctx = _contexts.FirstOrDefault(c =>
            _packageFolders.Equals(c.Info.AssemblyPath, norm));
        if (ctx is not null)
            return ctx.Status;
        return _disabled.Contains(norm) ? AddinStatus.Disabled : AddinStatus.Loaded;
    }

    public void SetEnabled(string assemblyPath, bool enabled)
    {
        List<(AddinContext Addin, List<IDisposable> Contributions)> withdrawn = [];
        lock (_serverTrustGate)
        {
            var norm = Path.GetFullPath(assemblyPath);
            if (enabled)
            {
                _disabled.Remove(norm);
                if (IsOwn(norm))
                    _switchedOn.Add(norm);
            }
            else
            {
                TurnOff(norm);
                // Another copy stood back for this one, and would come in its place at the next start (#8605).
                if (_contexts.FirstOrDefault(c => _packageFolders.Equals(c.PackageDirectory, norm)) is { RefusedAtLoad: false, Info.Id.Length: > 0 } turned)
                    foreach (var copy in _contexts.Where(c => c.RefusedAtLoad && string.Equals(c.Info.Id, turned.Info.Id, StringComparison.OrdinalIgnoreCase)))
                    {
                        TurnOff(copy.PackageDirectory);
                        copy.Status = AddinStatus.Disabled;
                    }
            }

            if (!enabled)
                foreach (var addin in _contexts.Where(c => _packageFolders.Equals(c.Info.AssemblyPath, norm)))
                    if (RemoveContributions(addin) is { } contributions)
                        withdrawn.Add((addin, contributions));

            SaveChoices();

            var ctx = _contexts.FirstOrDefault(c =>
                _packageFolders.Equals(c.Info.AssemblyPath, norm));
            // A revoked add-in stays Revoked, whether revoked at load or mid-session: toggling it records the choice for the
            // next start and changes nothing now (#5577).
            if (ctx is not null && ctx.Status != AddinStatus.Revoked && !ctx.RevokedMidSession)
                ctx.Status = !enabled ? AddinStatus.Disabled
                    : ctx.Info.CompatibilityError is not null ? AddinStatus.Incompatible
                    : ctx.Info.LoadError is not null ? AddinStatus.Error : AddinStatus.Loaded;
        }
        foreach (var (addin, contributions) in withdrawn)
            DisposeContributions(addin, contributions);
        ChoicesChanged?.Invoke();
    }

    /// <summary>Raised when the person has switched an add-in on or off, which can switch off another copy of it as well.</summary>
    internal event Action? ChoicesChanged;

    private void TurnOff(string packageDir)
    {
        _disabled.Add(packageDir);
        _switchedOn.Remove(packageDir);
    }

    public void RevokeConsent(string manifestHash)
    {
        List<(AddinContext Addin, List<IDisposable> Contributions)> withdrawn = [];
        lock (_serverTrustGate)
        {
            if (_recoveryMode || string.IsNullOrEmpty(manifestHash))
                return;
            _revokedConsent.Add(manifestHash);
            _consent.Revoke(manifestHash);
            foreach (var addin in _contexts.Where(c => c.Info.ManifestHash == manifestHash))
                if (RemoveContributions(addin) is { } contributions)
                    withdrawn.Add((addin, contributions));
            var ctx = _contexts.FirstOrDefault(c => c.Info.ManifestHash == manifestHash);
            Log.Information("AddinRegistry: consent revoked for {Title} — re-prompts next launch",
                ctx?.Info.Title ?? manifestHash);
        }
        foreach (var (addin, contributions) in withdrawn)
            DisposeContributions(addin, contributions);
    }

    internal AddinFailureReport? GetReportedFailure(string id)
    {
        lock (_serverTrustGate)
            return _contexts.FirstOrDefault(c => string.Equals(c.Info.Id, id, StringComparison.OrdinalIgnoreCase))?.ReportedFailure;
    }

    internal void ReportFailure(AddinOrigin origin, string message, Exception? exception)
    {
        string title;
        lock (_serverTrustGate)
        {
            var ctx = PackageContext(origin);
            title = ctx?.Info.Title ?? origin.Title;
            if (!_disposed && ctx is not null && !_disabled.Contains(ctx.PackageDirectory)
                && !_revokedConsent.Contains(ctx.Info.ManifestHash))
                ctx.ReportedFailure = new AddinFailureReport(message, exception?.GetType().FullName,
                    exception?.Message, DateTimeOffset.UtcNow);
        }
        Log.Warning(exception, "AddinRegistry: {Title} ({AddinId}) reported a failure: {Message}", title, origin.Id, message);
    }

    /// <summary>Reports what an add-in's own code threw while HexIDE was calling it, by the name the user knows it by: a menu
    /// item's or command's label, or the event's (#7890).</summary>
    internal void ReportThrown(AddinOrigin origin, AddinTitle what, Exception exception) =>
        ReportFailure(origin, string.Format(_localization.GetString("Str.Addins.CallFailed"),
            HexIDE.Automation.MenuPath.StripAccessKey(new RegisteredAddinTitle(what, origin).Resolve(_localization)), exception.Message), exception);

    internal void CheckLanguageServerLaunch(AddinOrigin owner) => CheckLaunch(owner, "Str.Addins.ServerLaunchRefused");

    internal void CheckDebugLaunch(AddinOrigin owner) => CheckLaunch(owner, "Str.Addins.DebugLaunchRefused");

    // The folder of the package an owner is, which keys what it contributed; null for a composed owner, or one in no
    // package (#5819).
    internal string? PackageDirectoryOf(AddinOrigin owner)
    {
        lock (_serverTrustGate)
            return PackageContext(owner)?.PackageDirectory;
    }

    // Whether an add-in may start what it contributed, now: it is enabled and consented to, and neither it nor its
    // publisher is revoked. Throws the refusal, naming the add-in, otherwise.
    //
    // A composed owner has no package to ask, and is the only owner that starts without one: IsComposed is set only where
    // the IDE composes the provider, on a type no add-in can make (#6215). Any other owner with no loaded package is
    // refused, as an assembly outside every add-in's context is nothing the user consented to.
    private void CheckLaunch(AddinOrigin owner, string refusal)
    {
        if (owner.IsComposed) return;
        lock (_serverTrustGate)
        {
            var ctx = PackageContext(owner);
            var info = ctx?.Info;
            var chain = info?.Chain;
            if (ctx is not null && info is not null && !_disposed && !_disabled.Contains(ctx.PackageDirectory)
                && !_revokedConsent.Contains(info.ManifestHash)
                && (ComesWithHexIDE(ctx.PackageDirectory, chain?.IsFirstParty == true) || _consent.GetDecision(info.ManifestHash) == ConsentDecisions.Allow)
                && _revocations.IsRevoked(info.ManifestHash, chain?.Publisher.Id, chain?.Intermediate.Id,
                    chain?.IsFirstParty == true, chain?.Publisher.KeyFingerprint, chain?.Intermediate.KeyFingerprint) is null)
                return;

            var title = info is null ? owner.Title : string.IsNullOrWhiteSpace(info.Title) ? info.Id : info.Title;
            throw new InvalidOperationException(string.Format(_localization.GetString(refusal), title));
        }
    }

    // Turned off, consent withdrawn, or revoked, since it loaded. Its code stays loaded until HexIDE restarts, so what it
    // registered is taken out, and its event handlers, commands and menu items no longer run (#5577, #7803).
    private bool IsWithdrawn(AddinContext ctx)
    {
        lock (_serverTrustGate)
            return _disabled.Contains(ctx.PackageDirectory) || _revokedConsent.Contains(ctx.Info.ManifestHash) || ctx.RevokedMidSession;
    }

    // Keeps what an add-in contributed, to take out when it is disabled or its consent is revoked; taken out at once when
    // it is already. A composed owner has no package to disable, so a package's state never reaches it (#5597).
    internal void TrackContribution(AddinOrigin owner, IDisposable contribution)
    {
        lock (_serverTrustGate)
        {
            var ctx = PackageContext(owner);
            var refused = _disposed || ctx is not null && IsWithdrawn(ctx);
            if (!refused)
            {
                var key = owner.IsComposed ? new ContributionOwner(owner.Id, OwnerKind.Composed)
                    : ctx is not null ? new ContributionOwner(ctx.PackageDirectory, OwnerKind.Package)
                    : new ContributionOwner(owner.Id, OwnerKind.Unpackaged);
                if (!_contributions.TryGetValue(key, out var contributions))
                    _contributions[key] = contributions = [];
                contributions.Add(contribution);
                return;
            }
        }
        contribution.Dispose();
    }

    // The package an owner is: the one with its id, in any case, that wasn't refused at load. A refused row shares a loaded
    // package's id when it's a duplicate or reserved, and no package is a composed owner, the Basic provider: so another
    // package's state can't refuse an owner's launches, take out its registrations or carry its failures (#5597). Call
    // under _serverTrustGate.
    private AddinContext? PackageContext(AddinOrigin owner) => owner.IsComposed ? null
        : _contexts.FirstOrDefault(c => !c.RefusedAtLoad
            && string.Equals(c.Info.Id, owner.Id, StringComparison.OrdinalIgnoreCase));

    // What the package in addin contributed, by its directory: a row refused at load is never an owner, so it has none.
    // Call under _serverTrustGate, then release it before disposing the handles, which can call other code (#5606).
    private List<IDisposable>? RemoveContributions(AddinContext addin) =>
        _contributions.Remove(new ContributionOwner(addin.PackageDirectory, OwnerKind.Package), out var contributions)
            ? contributions : null;

    // One contribution that fails to come out doesn't keep the rest in, as with Initialize's rollback (#5661).
    private static void DisposeContributions(AddinContext addin, List<IDisposable> contributions)
    {
        foreach (var contribution in contributions)
        {
            try { contribution.Dispose(); }
            catch (Exception ex) { Log.Warning(ex, "AddinRegistry: error withdrawing a contribution of {Title}", addin.Info.Title); }
        }
    }

    // ── Metadata helpers ─────────────────────────────────────────

    private static AddinInfo BuildInfo(string packageDir, PackageVerificationResult result) =>
        result.Manifest is { } m
            ? new AddinInfo(packageDir, m.Title, m.Description, m.Version, m.Author,
                            result.PublisherDisplayName ?? "", m.Id, result.ManifestHash ?? "",
                            result.LogoPath, result.Chain)
              {
                  VerifiedDeclaration = result.VerifiedDeclaration, PublisherNamespaces = result.PublisherNamespaces,
                  UnrecognisedRootFingerprint = result.UnrecognisedRootFingerprint,
                  UnrecognisedRootIsRetired = result.UnrecognisedRootIsRetired,
              }
            : ShallowInfo(packageDir);

    private static AddinInfo ShallowInfo(string packageDir) =>
        new(packageDir, Path.GetFileName(packageDir), string.Empty, string.Empty, string.Empty);

    // ── Persistence (enable/disable state) ───────────────────────

    private static string DefaultStateFilePath()
    {
        var dir = UserDataPath.Directory;
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "addins.json");
    }

    private (HashSet<string> Off, HashSet<string> On) LoadChoices()
    {
        try
        {
            if (!_recoveryMode && File.Exists(_stateFilePath))
            {
                var json = File.ReadAllText(_stateFilePath);
                var data = JsonSerializer.Deserialize<AddinStateData>(json);
                return (new HashSet<string>(data?.Disabled ?? [], _packageFolders), new HashSet<string>(data?.Enabled ?? [], _packageFolders));
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "AddinRegistry: Failed to read {Path}, using defaults", _stateFilePath);
        }
        return (new HashSet<string>(_packageFolders), new HashSet<string>(_packageFolders));
    }

    private void SaveChoices()
    {
        if (_recoveryMode) return;
        try
        {
            var data = new AddinStateData { Disabled = [.. _disabled], Enabled = [.. _switchedOn] };
            var json = JsonSerializer.Serialize(data, s_jsonOptions);
            AtomicFileWriter.WriteRecoverableText(_stateFilePath, json);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "AddinRegistry: Failed to save {Path}", _stateFilePath);
        }
    }

    private sealed class AddinStateData
    {
        [JsonPropertyName("disabled")]
        public List<string> Disabled { get; set; } = [];

        // In the person's folder, and on whatever is said of one by that name elsewhere. A HexIDE before #8605 drops them as it saves,
        // and such an add-in is then off until it's switched on again.
        [JsonPropertyName("enabled")]
        public List<string> Enabled { get; set; } = [];
    }
}
