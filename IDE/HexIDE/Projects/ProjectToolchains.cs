using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;
using Serilog;

namespace HexIDE.Projects;

/// <summary>
/// The toolchains registered for project types (#6812): what builds a project of a type into a program. File > Make builds
/// with its type's first that builds from a packaged copy, and Make with VB6 and Run with VB6 with the first that builds in
/// place, can start what it made and is installed. Each make hands its request only to a toolchain that builds from what it
/// gives (<see cref="BuildsPackagedCopy"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Deny by default, and only for the owner's own types.</b> An owner may register a toolchain only for a type its grant
/// names (<see cref="RegistrationGrant.BuildsProjectTypes"/>), and only for a type it registered itself, so no grant lets
/// one owner build another's projects. Today that's the Basic provider, for VB6's type.
/// </para>
/// <para>
/// <b>Captioned from its owner's text.</b> Its caption key must be one its owner's grant lets its language packs supply, so
/// no toolchain can name itself with the IDE's text. Its id and caption key are read once, at registration, and kept, so the
/// key that was checked is the key that's shown.
/// </para>
/// <para>
/// <b>Several per type, in order.</b> A type's toolchains are offered in the order they were registered, and two of one type
/// can't share an id.
/// </para>
/// <para>
/// <b>Its code is contained.</b> What the IDE asks a toolchain (<see cref="For"/>) goes through a wrapper that logs a throw
/// naming its owner. A question gets the answer it would with no toolchain: not installed, and unable to start what it
/// made. Whether building runs the project's code answers that it does. What it builds for has no such answer, so that
/// throw goes on to the caller. A build fails, and the IDE reports it as failed and stays usable.
/// </para>
/// <para>
/// <b>Withdrawal never waits.</b> As <see cref="ProjectMakers"/>' does: disposing a handle marks the toolchain withdrawn, so
/// nothing asks it again, and posts the rest to the UI thread. Taking its type out takes it out too.
/// </para>
/// </remarks>
internal sealed class ProjectToolchains
{
    /// <summary>Who may register a toolchain for which types. HexIDE's own table; a test gives its own owners grants here.</summary>
    internal IReadOnlyList<RegistrationGrant> Grants { get; init; } = RegistrationGrants.All;

    private readonly object gate = new();
    private readonly List<Registration> registrations = [];

    /// <summary>A toolchain was registered or let go. Raised on the UI thread, never where the change happened.</summary>
    internal event Action? Changed;

    /// <summary>
    /// Whether building with <paramref name="toolchain"/> runs the project's code, failing closed: only exactly
    /// <see cref="BuildRunsProjectCode.RunsNone"/> says it doesn't, and a value the IDE doesn't know, or a throw, says it does.
    /// Every caller deciding whether to ask about code from outside this computer asks here.
    /// </summary>
    internal static bool RunsCode(IProjectToolchain toolchain)
    {
        ArgumentNullException.ThrowIfNull(toolchain);
        try
        {
            return toolchain.RunsProjectCode != BuildRunsProjectCode.RunsNone;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Project toolchains: {Toolchain} threw saying whether its build runs the project's code; taken as running it",
                toolchain.GetType().FullName);
            return true;
        }
    }

    /// <summary>
    /// Whether <paramref name="toolchain"/> builds from a copy of the project the IDE packages, failing towards the project in
    /// place: only exactly <see cref="ToolchainBuildInput.PackagedCopy"/> says it does, and a value the IDE doesn't know, or a
    /// throw, says it builds in place, where the IDE checks the program's name and folder first. Every caller deciding which
    /// make to hand a toolchain asks here.
    /// </summary>
    internal static bool BuildsPackagedCopy(IProjectToolchain toolchain)
    {
        ArgumentNullException.ThrowIfNull(toolchain);
        try
        {
            return toolchain.BuildInput == ToolchainBuildInput.PackagedCopy;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Project toolchains: {Toolchain} threw saying what it builds from; taken as the project in place",
                toolchain.GetType().FullName);
            return false;
        }
    }

    /// <summary>
    /// Registers <paramref name="toolchain"/> for <paramref name="type"/> on behalf of <paramref name="origin"/> (#6812).
    /// </summary>
    /// <param name="typeOwner">
    /// The id of the owner that registered <paramref name="type"/>, as the registry of project types knows it, or null when no
    /// type of that id is registered.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="origin"/> holds no grant to build <paramref name="type"/>, didn't register it, names a caption key its
    /// grant doesn't cover, or gives an id that's empty or that another of the type's toolchains has.
    /// </exception>
    internal IDisposable Register(IProjectToolchain toolchain, string type, AddinOrigin origin, string? typeOwner)
    {
        ArgumentNullException.ThrowIfNull(toolchain);
        if (RegistrationGrants.For(origin, Grants) is not { BuildsProjectTypes.Count: > 0 } grant)
            throw Refused(origin, "it holds no grant to build projects", $"{origin.Title} isn't one HexIDE lets build projects.");
        if (string.IsNullOrEmpty(type) || !grant.BuildsProjectType(type))
            throw Refused(origin, $"it holds no grant to build {type} projects",
                $"{origin.Title} isn't one HexIDE lets build {type} projects.");
        // Only for a type this same owner registered: unknown is refused, so a toolchain can't arrive ahead of its type.
        if (!string.Equals(typeOwner, origin.Id, StringComparison.Ordinal))
            throw Refused(origin, typeOwner is null ? $"no {type} project type is registered" : $"{type} projects are {typeOwner}'s",
                typeOwner is null
                    ? $"{origin.Title} can't build {type} projects: it hasn't registered that project type."
                    : $"{origin.Title} can't build {type} projects: another add-in registered that project type.");

        // Read once, here, and kept: the id and caption key checked are the ones the IDE uses.
        string? id, captionKey;
        try
        {
            id = toolchain.Id;
            captionKey = toolchain.CaptionKey;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Project toolchains: refused {Addin} ({AddinId}): its toolchain for {Type} projects threw saying what it is",
                origin.Title, origin.Id, type);
            throw new InvalidOperationException($"{origin.Title}'s toolchain for {type} projects couldn't say what it is: {ex.Message}", ex);
        }
        if (string.IsNullOrWhiteSpace(id))
            throw Refused(origin, $"its toolchain for {type} projects gives no id",
                $"{origin.Title}'s toolchain for {type} projects gives no id.");
        if (string.IsNullOrEmpty(captionKey) || !captionKey.StartsWith("Str.", StringComparison.Ordinal)
            || !grant.CoversLanguagePackKey(captionKey))
            throw Refused(origin, $"its toolchain {id} is captioned '{captionKey}', which its grant doesn't let it supply",
                $"{origin.Title}'s toolchain {id} is captioned '{captionKey}', which isn't one of its own text keys.");

        Registration registration;
        lock (gate)
        {
            if (registrations.FirstOrDefault(held => held.Type == type && held.Id == id) is { } held)
            {
                Log.Warning("Project toolchains: refused {Addin} ({AddinId}): {Owner} ({OwnerId}) builds {Type} projects as {Toolchain} already",
                    origin.Title, origin.Id, held.Owner.Title, held.Owner.Id, type, id);
                throw new InvalidOperationException(
                    $"{origin.Title} can't build {type} projects as {id}: {held.Owner.Title} ({held.Owner.Id}) has a toolchain of that id already.");
            }
            registrations.Add(registration = new Registration(this, type, origin, toolchain, id, captionKey));
        }

        Log.Information("Project toolchains: {Addin} ({AddinId}) builds {Type} projects as {Toolchain}", origin.Title, origin.Id, type, id);
        PostChanged();
        return registration;
    }

    private static InvalidOperationException Refused(AddinOrigin origin, string reason, string message)
    {
        Log.Warning("Project toolchains: refused {Addin} ({AddinId}): {Reason}", origin.Title, origin.Id, reason);
        return new InvalidOperationException(message);
    }

    /// <summary>
    /// The toolchains for <paramref name="project"/>'s type, in the order they were registered, each wrapped so what it throws
    /// is contained. Empty when none is registered, and without any being withdrawn.
    /// </summary>
    internal IReadOnlyList<IProjectToolchain> For(ProjectDefinition? project)
    {
        if (project is null)
            return [];
        // A project that names no type is one HexIDE made itself, which it reads as VB6's, as ProjectMakers does.
        var type = project.ContributedBy ?? Vb6ProjectType.Id;
        lock (gate)
            return [.. registrations.Where(registration => registration.Type == type && !registration.WithdrawingUnderLock)
                .Select(registration => (IProjectToolchain)new ContainedToolchain(registration))];
    }

    internal string? OwnerIdOf(IProjectToolchain toolchain) => OwnerOf(toolchain)?.Id;

    internal static AddinOrigin? OwnerOf(IProjectToolchain toolchain) => (toolchain as ContainedToolchain)?.Owner;

    /// <summary>
    /// The first toolchain for <paramref name="project"/>'s type that builds the project in place, can start what it made and is
    /// installed here, or null. Make with VB6 and Run with VB6 build with it until Make With replaces them (#6812). They build
    /// in place, so a toolchain that builds from a packaged copy is never handed their request.
    /// </summary>
    internal IProjectToolchain? StartingToolchainFor(ProjectDefinition? project) => For(project).FirstOrDefault(toolchain =>
        !BuildsPackagedCopy(toolchain) && toolchain.CanStartWhatItMade
        && toolchain.Availability == ToolchainAvailability.Installed);

    /// <summary>
    /// The first toolchain for <paramref name="project"/>'s type that builds from a copy the IDE packages, or null. File > Make
    /// packages the project and builds with it, so a toolchain that builds in place is never handed its request (#6812).
    /// </summary>
    internal IProjectToolchain? PackagingToolchainFor(ProjectDefinition? project) => For(project).FirstOrDefault(BuildsPackagedCopy);

    /// <summary>Withdraws every toolchain for <paramref name="type"/>, whose project type has been taken out.</summary>
    internal void WithdrawType(string type)
    {
        List<Registration> held;
        lock (gate)
            held = [.. registrations.Where(registration => registration.Type == type)];
        foreach (var registration in held)
            registration.Dispose();
    }

    // On the UI thread, with no lock held: the toolchain is let go, what's offered is asked again, and a toolchain that's
    // IDisposable is disposed.
    private void Withdraw(Registration registration)
    {
        lock (gate)
            registrations.Remove(registration);
        Changed?.Invoke();
        if (registration.Toolchain is IDisposable disposable)
            Call(registration, () => { disposable.Dispose(); return true; }, false, nameof(IDisposable.Dispose));
        Log.Information("Project toolchains: {Addin} ({AddinId}) no longer builds {Type} projects as {Toolchain}",
            registration.Owner.Title, registration.Owner.Id, registration.Type, registration.Id);
    }

    private void PostChanged() => Dispatcher.UIThread.Post(() => Changed?.Invoke());

    /// <summary>
    /// Asks the toolchain, containing what it throws: logged, naming its owner, and answered with <paramref name="fallback"/>,
    /// what the IDE answers with no toolchain.
    /// </summary>
    private static T Call<T>(Registration registration, Func<T> call, T fallback, string member)
    {
        try
        {
            return call();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Project toolchains: {Member} threw in the toolchain {Toolchain} of {Addin} ({AddinId}); answered as with no toolchain",
                member, registration.Id, registration.Owner.Title, registration.Owner.Id);
            return fallback;
        }
    }

    /// <summary>One toolchain's registration, and the handle that withdraws it.</summary>
    internal sealed class Registration(ProjectToolchains toolchains, string type, AddinOrigin owner, IProjectToolchain toolchain,
        string id, string captionKey) : IDisposable
    {
        private bool withdrawing;

        internal string Type => type;
        internal AddinOrigin Owner => owner;
        internal IProjectToolchain Toolchain => toolchain;
        internal string Id => id;
        internal string CaptionKey => captionKey;

        /// <summary>Whether it's being withdrawn: nothing asks it again from the moment its handle is disposed.</summary>
        internal bool Withdrawing
        {
            get { lock (toolchains.gate) return withdrawing; }
        }

        internal bool WithdrawingUnderLock => withdrawing;

        public void Dispose()
        {
            lock (toolchains.gate)
            {
                if (withdrawing)
                    return;
                withdrawing = true;
            }
            // Never waits. The thread that disables the owner may be one the UI thread is waiting on.
            Dispatcher.UIThread.Post(() => toolchains.Withdraw(this));
        }
    }

    // What the IDE holds of a toolchain: every call goes through the containment above, and none reaches one withdrawn.
    private sealed class ContainedToolchain(Registration registration) : IProjectToolchain
    {
        private IProjectToolchain Inner => registration.Toolchain;

        internal AddinOrigin Owner => registration.Owner;

        public string Id => registration.Id;

        public string CaptionKey => registration.CaptionKey;

        public ToolchainAvailability Availability => registration.Withdrawing
            ? ToolchainAvailability.NotInstalled
            : Call(registration, () => Inner.Availability, ToolchainAvailability.NotInstalled, nameof(Availability));

        // There's no answer with no toolchain, so a throw goes on to the caller, logged.
        public System.Runtime.InteropServices.Architecture TargetArchitecture(ProjectDefinition project)
        {
            try
            {
                return Inner.TargetArchitecture(project);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Project toolchains: TargetArchitecture threw in the toolchain {Toolchain} of {Addin} ({AddinId})",
                    registration.Id, registration.Owner.Title, registration.Owner.Id);
                throw;
            }
        }

        // Fails closed: a throw counts as running the code.
        public BuildRunsProjectCode RunsProjectCode =>
            Call(registration, () => Inner.RunsProjectCode, BuildRunsProjectCode.Runs, nameof(RunsProjectCode));

        public bool CanStartWhatItMade =>
            !registration.Withdrawing && Call(registration, () => Inner.CanStartWhatItMade, false, nameof(CanStartWhatItMade));

        // Fails towards the project in place, the make that checks the program's name and folder: a throw counts as that.
        public ToolchainBuildInput BuildInput =>
            Call(registration, () => Inner.BuildInput, ToolchainBuildInput.ProjectInPlace, nameof(BuildInput));

        // Fails closed: a throw goes on to the caller, which builds nothing.
        public IReadOnlyList<string> SwitchesToAgree(string projectFile)
        {
            try
            {
                return Inner.SwitchesToAgree(projectFile) ?? [];
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Project toolchains: SwitchesToAgree threw in the toolchain {Toolchain} of {Addin} ({AddinId}); nothing is built",
                    registration.Id, registration.Owner.Title, registration.Owner.Id);
                throw;
            }
        }

        // Fails closed, as SwitchesToAgree does.
        public ToolchainReads ReadsElsewhere(string projectFile)
        {
            try
            {
                return Inner.ReadsElsewhere(projectFile) is { } reads
                    ? new ToolchainReads(reads.Refused ?? [], reads.ToAgree ?? [])
                    : ToolchainReads.None;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Project toolchains: ReadsElsewhere threw in the toolchain {Toolchain} of {Addin} ({AddinId}); nothing is built",
                    registration.Id, registration.Owner.Title, registration.Owner.Id);
                throw;
            }
        }

        public async Task<ToolchainResult?> BuildAsync(ToolchainBuildRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);
            try
            {
                if (registration.Withdrawing)
                    throw new InvalidOperationException(
                        $"{registration.Owner.Title} no longer offers its {registration.Id} toolchain.");
                // An add-in compiled without nullable checks can leave a list out, so what it reports is read safely.
                return await Inner.BuildAsync(request) is { } result
                    ? result with
                    {
                        Output = result.Output ?? "",
                        Diagnostics = result.Diagnostics ?? [],
                        FilesWritten = result.FilesWritten ?? [],
                    }
                    : null;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Project toolchains: BuildAsync threw in the toolchain {Toolchain} of {Addin} ({AddinId}); the build failed",
                    registration.Id, registration.Owner.Title, registration.Owner.Id);
                throw;
            }
        }
    }
}
