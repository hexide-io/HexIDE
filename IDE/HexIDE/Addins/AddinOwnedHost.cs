using System.Reflection;
using System.Runtime.CompilerServices;
using HexIDE.Runtime.Components;

namespace HexIDE.Addins;

// The facade retains its owner even when an add-in registers a window after Initialize returns. Once the add-in is revoked
// mid-session (withdrawn), none of its commands, menu items or event handlers run, whenever they were registered (#5577).
// Its commands, menu items, tool windows, Options pages and project templates are tracked whenever they are registered, so
// revoking, disabling or revoking consent takes them out at once, and one registered after that is taken out as it is made
// (#5661).
internal sealed class AddinOwnedHost(IHexIdeHost host, IToolWindowContributor tools, AddinOrigin origin, Func<bool>? withdrawn = null)
    : IHexIdeHost
{
    private readonly Func<bool> _withdrawn = withdrawn ?? (() => false);
    private readonly AddinCalls _calls = CallsOf(host, origin, withdrawn);

    private static AddinCalls CallsOf(IHexIdeHost host, AddinOrigin origin, Func<bool>? withdrawn) =>
        new(withdrawn ?? (() => false), (name, exception) =>
        {
            if (host.Registry is AddinRegistry addins) addins.ReportThrown(origin, name, exception);
            else host.ReportFailure($"'{name.Text}' failed: {exception.Message}", exception);
        });

    // Initialize's registrations are in its rollback ledger too, so a handle may be disposed twice; each of these five kinds'
    // handles ignores a second Dispose.
    private static T Track<T>(IHexIdeHost host, AddinOrigin origin, T handle) where T : IDisposable
    {
        if (host.Registry is AddinRegistry addins) addins.TrackContribution(origin, handle);
        return handle;
    }

    public IToolWindowContributor ToolWindows { get; } = new TrackedToolWindows(tools, handle => Track(host, origin, handle));
    public IMenuContributor Menus { get; } = new OwnedMenus(host.Menus, origin, CallsOf(host, origin, withdrawn),
        handle => Track(host, origin, handle));
    public IAddinEvents Events { get; } = new OwnedEvents(host.Events, CallsOf(host, origin, withdrawn));
    public IAddinRegistry Registry => host.Registry;
    public IEditorAccess Editor => host.Editor;
    public IProjectAccess Project => host.Project;
    public IDiagnosticsAccess Diagnostics => host.Diagnostics;
    public IOptionsPageContributor Options { get; } = new TrackedOptions(host, origin, handle => Track(host, origin, handle));
    // HexIDE's own add-ins only (#4257): the caller supplies the approval callback, so any other add-in could answer yes for
    // the person. A developer-unsigned add-in exists only in a Debug build's developer mode, as RegisteredAddinTitle allows.
    public IServerChatTools ServerChatTools =>
        origin.IsFirstParty || origin.IsDeveloperUnsigned ? host.ServerChatTools : ServerChatToolsUnavailable.Instance;

    /// <summary>
    /// Asks for the host's automation connections (#6844), judged from this facade's own origin, never from anything the
    /// caller passes. Returns the registration, whose disposal gives the grant up, or <see langword="null"/> when refused;
    /// the refusal is logged. Revoking or disabling the add-in takes the registration out with its other contributions.
    /// </summary>
    internal IDisposable? ServeAutomation(HexIDE.Automation.Pipe.IAutomationConnectionHandler handler) =>
        ServeAutomation(handler, HexIDE.Automation.Pipe.AutomationGrants.Shared);

    /// <summary>The same, against <paramref name="grants"/>, which tests give their own.</summary>
    internal IDisposable? ServeAutomation(HexIDE.Automation.Pipe.IAutomationConnectionHandler handler,
        HexIDE.Automation.Pipe.AutomationGrants grants) =>
        grants.Serve(origin, handler, _withdrawn) is { } registration ? Track(host, origin, registration) : null;
    public IDisposable RegisterCommand(string id, string label, Action onInvoke, string? gesture = null, Func<bool>? canExecute = null) =>
        Track(host, origin, host.RegisterCommand(id, label, _calls.Guard(onInvoke, new AddinTitle(label)), gesture,
            _calls.Guard(canExecute, new AddinTitle(label))));
    public IDisposable RegisterCommand(string id, AddinTitle label, Action onInvoke, string? gesture = null, Func<bool>? canExecute = null) =>
        Track(host, origin, host is HexIdeHost concrete
            ? concrete.RegisterCommand(id, label, _calls.Guard(onInvoke, label), gesture, _calls.Guard(canExecute, label), origin)
            : host.RegisterCommand(id, label, _calls.Guard(onInvoke, label), gesture, _calls.Guard(canExecute, label)));

    // A withdrawn add-in's command or menu item never runs, if anything of it outlives the withdrawal, and one that says when it
    // can run says no. One with no such check is left without one, as registered: running it does nothing.
    private sealed class OwnedMenus(IMenuContributor menus, AddinOrigin owner, AddinCalls calls,
        Func<IDisposable, IDisposable> track) : IMenuContributor
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public IDisposable Add(string parentPath, string label, object? icon, Action onInvoke, Func<bool>? canExecute = null) =>
            track(menus is AddinMenuService service
                ? service.AddOwned(owner, parentPath, new AddinTitle(label), icon, calls.Guard(onInvoke, new AddinTitle(label)),
                    calls.Guard(canExecute, new AddinTitle(label)), Assembly.GetCallingAssembly())
                : menus.Add(parentPath, label, icon, calls.Guard(onInvoke, new AddinTitle(label)), calls.Guard(canExecute, new AddinTitle(label))));
        [MethodImpl(MethodImplOptions.NoInlining)]
        public IDisposable Add(string parentPath, AddinTitle label, object? icon, Action onInvoke, Func<bool>? canExecute = null) =>
            track(menus is AddinMenuService service
                ? service.AddOwned(owner, parentPath, label, icon, calls.Guard(onInvoke, label), calls.Guard(canExecute, label),
                    Assembly.GetCallingAssembly())
                : menus.Add(parentPath, label, icon, calls.Guard(onInvoke, label), calls.Guard(canExecute, label)));
    }

    private sealed class TrackedToolWindows(IToolWindowContributor tools, Func<IToolWindowHandle, IToolWindowHandle> track)
        : IToolWindowContributor
    {
        public IToolWindowHandle Register(string id, string title, object? icon, Func<object> factory) =>
            track(tools.Register(id, title, icon, factory));
        public IToolWindowHandle Register(string id, AddinTitle title, object? icon, Func<object> factory) =>
            track(tools.Register(id, title, icon, factory));
        public IToolWindowHandle Register(string id, AddinTitle title, object? icon, Func<object> factory, ToolWindowPlace place) =>
            track(tools.Register(id, title, icon, factory, place));
    }

    // An Options row names its package directory. An owner outside a package still passes its calling assembly on (#5661).
    private sealed class TrackedOptions(IHexIdeHost host, AddinOrigin owner, Func<IOptionsPageHandle, IOptionsPageHandle> track)
        : IOptionsPageContributor
    {
        private readonly IOptionsPageContributor _options = host.Options;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public IOptionsPageHandle RegisterOptionsPage(Func<object> factory)
        {
            if (_options is not AddinOptionsService service)
                return track(_options.RegisterOptionsPage(factory));

            var packageDirectory = (host.Registry as AddinRegistry)?.PackageDirectoryOf(owner);
            return track(packageDirectory is not null
                ? service.RegisterOptionsPage(factory, packageDirectory)
                : service.RegisterOptionsPage(factory, Assembly.GetCallingAssembly()));
        }
    }

    // Each handler is wrapped so that one that throws is caught, and the next add-in still hears the event (#7890), and so that a
    // withdrawn add-in stops hearing events, including ones it subscribed after Initialize, which
    // nothing recorded to take out. Unsubscribing finds the wrapper the handler was given.
    private sealed class OwnedEvents(IAddinEvents events, AddinCalls calls) : IAddinEvents
    {
        private readonly Dictionary<Delegate, List<Delegate>> _wrappers = [];

        private T Wrap<T>(T handler, T wrapper) where T : Delegate
        {
            lock (_wrappers)
            {
                if (!_wrappers.TryGetValue(handler, out var list)) _wrappers[handler] = list = [];
                list.Add(wrapper);
            }
            return wrapper;
        }

        private T? Unwrap<T>(T? handler) where T : Delegate
        {
            if (handler is null) return null;
            lock (_wrappers)
            {
                if (!_wrappers.TryGetValue(handler, out var list) || list.Count == 0) return null;
                var wrapper = list[^1];
                list.RemoveAt(list.Count - 1);
                if (list.Count == 0) _wrappers.Remove(handler);
                return (T)wrapper;
            }
        }

        public event Action<AddinProjectEventArgs>? ProjectLoaded
        {
            add { if (value is not null) events.ProjectLoaded += Wrap(value, calls.Guard(value, new AddinTitle(nameof(ProjectLoaded)))); }
            remove => events.ProjectLoaded -= Unwrap(value);
        }
        public event Action<AddinProjectEventArgs>? ProjectUnloaded
        {
            add { if (value is not null) events.ProjectUnloaded += Wrap(value, calls.Guard(value, new AddinTitle(nameof(ProjectUnloaded)))); }
            remove => events.ProjectUnloaded -= Unwrap(value);
        }
        public event Action<AddinFileEventArgs>? FileOpened
        {
            add { if (value is not null) events.FileOpened += Wrap(value, calls.Guard(value, new AddinTitle(nameof(FileOpened)))); }
            remove => events.FileOpened -= Unwrap(value);
        }
        public event Action<AddinFileEventArgs>? FileClosed
        {
            add { if (value is not null) events.FileClosed += Wrap(value, calls.Guard(value, new AddinTitle(nameof(FileClosed)))); }
            remove => events.FileClosed -= Unwrap(value);
        }
        public event Action? RunStarted
        {
            add { if (value is not null) events.RunStarted += Wrap(value, calls.Guard(value, new AddinTitle(nameof(RunStarted)))); }
            remove => events.RunStarted -= Unwrap(value);
        }
        public event Action? RunStopped
        {
            add { if (value is not null) events.RunStopped += Wrap(value, calls.Guard(value, new AddinTitle(nameof(RunStopped)))); }
            remove => events.RunStopped -= Unwrap(value);
        }
    }
    public IDisposable RegisterComponent(IComponentClass component) =>
        host is HexIdeHost concrete ? concrete.RegisterComponent(component, origin) : host.RegisterComponent(component);
    public IDisposable RegisterToolboxItem(IComponentClass component, string? iconKey = null) =>
        host is HexIdeHost concrete ? concrete.RegisterToolboxItem(component, iconKey, origin) : host.RegisterToolboxItem(component, iconKey);
    public IDisposable RegisterControlLibrary(IControlLibrary library, Func<IReadOnlyList<IComponentClass>> controls) =>
        host is HexIdeHost concrete ? concrete.RegisterControlLibrary(library, controls, origin) : host.RegisterControlLibrary(library, controls);
    public IDisposable RegisterProjectTemplate(IAddinProjectTemplate template) =>
        Track(host, origin, host.RegisterProjectTemplate(new OwnedTemplate(template, _calls, origin.Title)));

    // The New Project dialog asks for the name and whether it's supported as it opens and closes, so one that throws there
    // mustn't stop the dialog. One that can't make its project still fails, and says why on the add-in's Options page (#7890).
    private sealed class OwnedTemplate(IAddinProjectTemplate template, AddinCalls calls, string addin) : IAddinProjectTemplate
    {
        public string Name => calls.Ask(() => template.Name, addin, new AddinTitle("IAddinProjectTemplate.Name"));
        public bool Supported => calls.Ask(() => template.Supported, false, new AddinTitle(Name));
        public ProjectDefinition Create(string name) => calls.Make(() => template.Create(name), new AddinTitle(Name));
        public ProjectDefinition Create(string name, IProjectFileFormat format) =>
            calls.Make(() => template.Create(name, format), new AddinTitle(Name));
    }
    public IAddinServerConnection RegisterLanguageServer(AddinLanguageServer server) =>
        host is HexIdeHost concrete ? concrete.RegisterLanguageServer(server, origin) : host.RegisterLanguageServer(server);
    public IDisposable RegisterDebugLaunch(AddinDebugLaunch launch) =>
        host is HexIdeHost concrete ? concrete.RegisterDebugLaunch(launch, origin) : host.RegisterDebugLaunch(launch);
    public IDisposable RegisterProjectType(AddinProjectType type) =>
        host is HexIdeHost concrete ? concrete.RegisterProjectType(type, origin) : host.RegisterProjectType(type);
    // Checked against the owner's grant, and against who registered the type, where it's registered (#6812).
    public IDisposable RegisterToolchain(string projectType, HexIDE.IDE.IProjectToolchain toolchain) =>
        host is HexIdeHost concrete ? concrete.RegisterToolchain(projectType, toolchain, origin) : host.RegisterToolchain(projectType, toolchain);
    public void ReportFailure(string message, Exception? exception = null)
    {
        if (host is HexIdeHost concrete) concrete.ReportFailure(message, exception, origin);
        else host.ReportFailure(message, exception);
    }
    // NoInlining keeps this a real frame, so GetCallingAssembly is the add-in's, which the dictionary must belong to.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IDisposable RegisterResources(Uri dictionary) =>
        host is HexIdeHost concrete ? concrete.RegisterResources(dictionary, origin, Assembly.GetCallingAssembly())
            : host.RegisterResources(dictionary);
    // NoInlining keeps this a real frame, so GetCallingAssembly is the add-in's, which the look must belong to (#7491).
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IDisposable RegisterLook(AddinLook look) =>
        host is HexIdeHost concrete ? concrete.RegisterLook(look, origin, Assembly.GetCallingAssembly())
            : host.RegisterLook(look);
    // NoInlining keeps this a real frame, so GetCallingAssembly is the add-in's, which the packs must belong to.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IDisposable RegisterLanguagePacks(Uri folder) =>
        host is HexIdeHost concrete ? concrete.RegisterLanguagePacks(folder, origin, Assembly.GetCallingAssembly())
            : host.RegisterLanguagePacks(folder);
    public IDisposable RegisterDesignerPictures(Func<IDesignerDrawingSurface, IDesignerPictures> pictures) =>
        host is HexIdeHost concrete ? concrete.RegisterDesignerPictures(pictures, origin) : host.RegisterDesignerPictures(pictures);
    public IDisposable RegisterDesignPositions(IDesignPositions positions) =>
        host is HexIdeHost concrete ? concrete.RegisterDesignPositions(positions, origin) : host.RegisterDesignPositions(positions);
    // Checked against the owner's grant where it's registered (#5403, #6179).
    public IDisposable RegisterLanguageEditing(HexIDE.Language.LanguageEditing editing) =>
        host is HexIdeHost concrete ? concrete.RegisterLanguageEditing(editing, origin) : host.RegisterLanguageEditing(editing);

    // Checked against the owner's grant where it's registered (#5616, #6206).
    public IDisposable RegisterRunEngine(Func<RunEngineServices, IRunEngine> engine) =>
        host is HexIdeHost concrete ? concrete.RegisterRunEngine(engine, origin) : host.RegisterRunEngine(engine);

    // Checked against the owner's grant where it's registered (#6215).
    public IDisposable RegisterObjectBrowserLibrary(ObjectBrowserLibrary library) =>
        host is HexIdeHost concrete ? concrete.RegisterObjectBrowserLibrary(library, origin) : host.RegisterObjectBrowserLibrary(library);
    public bool RunProject() => host.RunProject();
    public bool StopProject() => host.StopProject();
}
