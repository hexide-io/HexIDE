using HexIDE.Runtime.Components;

namespace HexIDE.Addins;

/// <summary>
/// Curated facade exposed to add-ins.
/// </summary>
public interface IHexIdeHost
{
    /// <summary>Reports a failure after the add-in has loaded which the user should see in Options → Add-ins.</summary>
    void ReportFailure(string message, Exception? exception = null) { }

    IMenuContributor Menus { get; }
    IToolWindowContributor ToolWindows { get; }
    IAddinEvents Events { get; }
    IAddinRegistry Registry { get; }
    IEditorAccess Editor { get; }
    IProjectAccess Project { get; }
    IDiagnosticsAccess Diagnostics { get; }
    IOptionsPageContributor Options { get; }

    /// <summary>
    /// The tools and context fragments running language servers offer AI Chat (#4257). The host decides which servers
    /// count, each tool's limits and whether a call asks first; the caller asks the person and names the server.
    /// </summary>
    /// <remarks>The capability design would map this to a declaration of its own; none is checked today.</remarks>
    IServerChatTools ServerChatTools { get; }

    IDisposable RegisterCommand(string id, string label, Action onInvoke, string? gesture = null, Func<bool>? canExecute = null);
    IDisposable RegisterCommand(string id, AddinTitle label, Action onInvoke, string? gesture = null, Func<bool>? canExecute = null);
    /// <summary>
    /// Contributes a control class until the returned handle is disposed: forms that name its type name load it, and the
    /// designer places it. The toolbox offers it once its owner registers a toolbox item for it, with
    /// <see cref="RegisterToolboxItem"/>.
    /// </summary>
    /// <remarks>
    /// Owned (#5594): only the host an add-in is given takes it, under the add-in's identity. A class whose role isn't
    /// <see cref="ComponentRole.Control"/>, or that's a container, is refused unless HexIDE grants its owner that. The class's
    /// role, whether it's a container and its type name are read once, and a type name is two names with a dot between, such
    /// as <c>Acme.Gauge</c>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The owner may not register such a class, or another registration, its own or another owner's, holds the class's
    /// <see cref="IComponentClass.VBTypeName"/>. The message names both owners.
    /// </exception>
    IDisposable RegisterComponent(IComponentClass component);

    /// <summary>
    /// Offers <paramref name="component"/> in the toolbox until the returned handle is disposed, after the items already
    /// there, with the icon resource <paramref name="iconKey"/> names, or the toolbox's generic control icon when it's null
    /// (#5594).
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The class isn't registered, or this add-in didn't register it, or the toolbox offers it already.
    /// </exception>
    IDisposable RegisterToolboxItem(IComponentClass component, string? iconKey = null);

    /// <summary>
    /// Registers a control library a project can reference until the returned handle is disposed (#5599): the Components
    /// dialog lists it, and while a project references it the toolbox offers <paramref name="controls"/>.
    /// </summary>
    /// <remarks>
    /// <paramref name="controls"/> is asked only when something first needs to know what the library offers, so its classes
    /// load only then. A library writes <c>Object=</c> lines into the projects that reference it, so it registers only under
    /// a namespace HexIDE's grant for its owner keeps: first-party only, for now.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The owner may not register this library; its GUID, version or file isn't one a project's <c>Object=</c> line can hold; or
    /// a registered library holds its name or GUID, and the message names both owners.
    /// </exception>
    IDisposable RegisterControlLibrary(IControlLibrary library, Func<IReadOnlyList<IComponentClass>> controls);
    /// <summary>Contributes a template to subsequently opened New Project dialogs until the returned handle is disposed.</summary>
    IDisposable RegisterProjectTemplate(IAddinProjectTemplate template);

    /// <summary>Starts the startup project in the IDE runtime. Returns false if it cannot start (none loaded or already running).</summary>
    bool RunProject();

    /// <summary>Stops the running project. Returns false if nothing is running.</summary>
    bool StopProject();

    /// <summary>
    /// Contributes a language server (#457, #2760): one the IDE launches, routes documents to and lists in the Language
    /// Servers window as it does one of <c>lsp-servers.json</c>, under the add-in's name. It starts on the first document
    /// it claims; one that is open already starts it now.
    /// </summary>
    /// <remarks>
    /// The capability design maps this member to <c>languageServer.contribute</c>. It checks no declaration today: that
    /// design's host checks are not built, so any add-in can call it.
    /// </remarks>
    /// <returns>The connection the add-in's own messages go over. Disposing it stops the server and takes it out.</returns>
    /// <exception cref="ArgumentException">
    /// The entry fails the checks an entry of the file gets, or its message prefix or one of its methods is not the
    /// add-in's to use. What was wrong with the entry is reported in the Language Servers window too.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The id is taken: the configuration names it, and keeps its own entry, or another add-in contributed it first.
    /// </exception>
    IAddinServerConnection RegisterLanguageServer(AddinLanguageServer server);

    /// <summary>
    /// Contributes a way to run a project under the External Debug Session: it appears under Run &gt; Start Once With and
    /// as a choice under Run &gt; F5 Runs, and F5 runs it only for a project whose user chose it there.
    /// </summary>
    /// <remarks>
    /// The capability design will need a name for this member, separate from <c>program.run</c>; none is checked today,
    /// as that design's host checks are not built.
    /// </remarks>
    /// <returns>
    /// What takes the launch out again: its command goes, F5 no longer offers it, and a debug session it started ends, as End
    /// ends it. Turning the add-in off or revoking its consent takes it out too.
    /// </returns>
    /// <exception cref="ArgumentException">It has no title, or nothing makes its configuration.</exception>
    /// <exception cref="InvalidOperationException">This add-in contributed a launch with that title already.</exception>
    IDisposable RegisterDebugLaunch(AddinDebugLaunch launch);

    /// <summary>
    /// Contributes a kind of project file HexIDE then opens, from Open Project, the recent projects list or a project group,
    /// as a project whose membership is the add-in's program's to change (<see cref="AddinProjectType"/>).
    /// </summary>
    /// <remarks>
    /// The capability design will need a name for this member; none is checked today, as that design's host checks are not
    /// built.
    /// </remarks>
    /// <returns>
    /// What takes the type out again: its files are no longer offered, and a project of it already open stays. Turning the
    /// add-in off or revoking its consent takes it out too.
    /// </returns>
    /// <exception cref="ArgumentException">It has no title, no file names, a malformed pattern, or nothing that reads it.</exception>
    /// <exception cref="InvalidOperationException">Another project type, an add-in's or HexIDE's own, reads one of its file names.</exception>
    IDisposable RegisterProjectType(AddinProjectType type);

    /// <summary>
    /// Offers <paramref name="toolchain"/> for building projects of <paramref name="projectType"/>, a type this add-in
    /// registered through <see cref="RegisterProjectType"/> (#6812). A type's toolchains are offered in the order they were
    /// registered.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only the owners HexIDE grants it may call it,</b> and only for a type the same owner registered. The grants are in
    /// HexIDE's own source, keyed by owner and type, deny by default, because a toolchain runs a build and decides where a
    /// program is written. Today the only grant is the Basic provider's, for VB6's type.
    /// </para>
    /// <para>
    /// <b>Read once, here.</b> Its <see cref="HexIDE.IDE.IProjectToolchain.Id"/> must be set and unique among the type's
    /// toolchains, and its <see cref="HexIDE.IDE.IProjectToolchain.CaptionKey"/> must be a key the owner's grant lets its
    /// language packs supply. Both are read when it's registered and kept.
    /// </para>
    /// <para>
    /// <b>Contained.</b> A member that throws is logged naming the add-in. Whether it's installed, and whether it can start
    /// what it made, are answered as with no toolchain; whether building runs the project's code is answered that it does; a
    /// build fails. Taking the type out takes its toolchains out too.
    /// </para>
    /// </remarks>
    /// <returns>
    /// What takes the toolchain out again; nothing asks it anything once it's disposed. Turning the add-in off or revoking its
    /// consent takes it out too.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The add-in holds no grant to build that type, didn't register it, names a caption key its grant doesn't cover, or gives
    /// an id that's empty or that another of the type's toolchains has.
    /// </exception>
    IDisposable RegisterToolchain(string projectType, HexIDE.IDE.IProjectToolchain toolchain);

    /// <summary>
    /// Adds an Avalonia resource dictionary from the add-in's own assembly to the IDE's resources: the control themes its
    /// controls need, and the resources they look up (#5396).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only the owners HexIDE grants it may call it.</b> The grants are in HexIDE's own source, keyed by owner, and
    /// each names the string-key families and the assemblies whose types its owner may register. Any other add-in is
    /// refused, whatever its signature. Today the only grant is the Basic provider's, which HexIDE composes itself.
    /// </para>
    /// <para>
    /// <b>It only adds.</b> Every key the dictionary holds, in its merged and theme dictionaries too, is read before
    /// anything is merged, and the whole dictionary is refused if any one of them is refused. A key is refused when:
    /// </para>
    /// <list type="bullet">
    /// <item>the IDE or another registration already holds it, in either theme;</item>
    /// <item>it is a string beginning <c>Str.</c>, which is the IDE's text, the consent and trust dialogs' included;</item>
    /// <item>it is a string outside the families its owner's grant names;</item>
    /// <item>it is a type the add-in's own assembly doesn't declare, or one its grant doesn't cover, which would restyle
    /// every control of that type;</item>
    /// <item>it is anything other than a string or a type.</item>
    /// </list>
    /// <para>
    /// So a granted owner can give its own controls their themes, and can never change how the IDE, or another add-in,
    /// looks or reads. Each refusal is logged naming the key and both owners.
    /// </para>
    /// <para>
    /// The capability design will need a name for this member; none is checked today, as that design's host checks are
    /// not built.
    /// </para>
    /// </remarks>
    /// <param name="dictionary">An <c>avares://</c> address in the calling add-in's own assembly, whose root is a
    /// <c>ResourceDictionary</c>.</param>
    /// <returns>
    /// What takes the dictionary out again. Turning the add-in off or revoking its consent takes it out too.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// The address isn't an <c>avares://</c> address in the calling assembly, or what it names isn't a resource dictionary.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The add-in holds no grant, or a key is refused, as above, and the message names it and its owner. Also thrown by a
    /// host that isn't an add-in's own: resources are registered only through the host an add-in is given.
    /// </exception>
    IDisposable RegisterResources(Uri dictionary);

    /// <summary>
    /// Offers a look: control themes that restyle the IDE's chrome (#7491). Registering one changes nothing on screen. The
    /// person selects a look, and it applies when the IDE next starts.
    /// </summary>
    /// <remarks>
    /// <b>Refused unless HexIDE grants it.</b> HexIDE's own source lists who may register which look, and only its own add-ins are
    /// on that list. The whole look is refused, and each fault logged, when its dictionary holds anything but control
    /// themes for the chrome's own control types, or when one of those themes, at any depth:
    /// <list type="bullet">
    /// <item>sets a property that isn't about how a control is drawn, such as <c>IsVisible</c>, <c>IsEnabled</c> or
    /// <c>Command</c>;</item>
    /// <item>names a colour of its own, rather than one of the colour theme's keys through <c>DynamicResource</c>;</item>
    /// <item>is animated, holds resources, or binds a value to anything else;</item>
    /// <item>would leave a control drawing nothing, as a theme with no template would.</item>
    /// </list>
    /// A theme may be based on the IDE's own theme for the same type, and then only what it sets over that is read.
    /// </remarks>
    /// <param name="look">The look's id, name and dictionary.</param>
    /// <returns>What takes the look off the list again. Turning the add-in off or revoking its consent does too. A look already
    /// applied stays until the IDE restarts.</returns>
    /// <exception cref="ArgumentException">Its dictionary isn't an <c>avares://</c> address in the calling assembly, or can't be
    /// read as a resource dictionary.</exception>
    /// <exception cref="InvalidOperationException">The add-in holds no grant for the look, or part of it is refused, as above.
    /// Also thrown by a host that isn't an add-in's own.</exception>
    IDisposable RegisterLook(AddinLook look);

    /// <summary>
    /// Contributes language packs for text the add-in owns (#5394): a folder of <c>{id}.json</c> files in the IDE's own pack
    /// format, an <c>en.json</c> and one for each language or region it translates. The IDE reads them in every layer it
    /// reads its own packs, and the user's translations, the Translation Editor and Pseudo cover them too.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only the owners HexIDE grants it may call it.</b> The grants are in HexIDE's own source, keyed by owner, and each
    /// names the <c>Str.*</c> families its owner's packs may supply. Any other add-in is refused, whatever its signature.
    /// Today the only grant is the Basic provider's, which HexIDE composes itself.
    /// </para>
    /// <para>
    /// <b>It only adds.</b> Every file is read before anything is merged, and the whole folder is refused if any one key is
    /// refused. A key is refused when:
    /// </para>
    /// <list type="bullet">
    /// <item>it is outside the add-in's grant, or doesn't start <c>Str.</c>;</item>
    /// <item>the IDE or another add-in already holds it;</item>
    /// <item>its English is blank;</item>
    /// <item>a language's file holds it and <c>en.json</c> doesn't;</item>
    /// <item>a translation's placeholders differ from its English.</item>
    /// </list>
    /// <para>
    /// Each refusal is logged naming the key and both owners. A pack's text direction is ignored: the IDE's own pack for
    /// that language sets it.
    /// </para>
    /// <para>
    /// The capability design will need a name for this member; none is checked today, as that design's host checks are
    /// not built.
    /// </para>
    /// </remarks>
    /// <param name="folder">An <c>avares://</c> folder in the calling add-in's own assembly, holding an <c>en.json</c>.</param>
    /// <returns>
    /// What takes the packs out again, and the IDE's text with them. Turning the add-in off or revoking its consent takes
    /// them out too.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// The address isn't an <c>avares://</c> address in the calling assembly, the folder holds no <c>en.json</c>, or a file
    /// in it isn't a language pack.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The add-in holds no grant, or a key is refused, as above; the message names each key and its owner. Also thrown by
    /// a host that isn't an add-in's own: language packs are registered only through the host an add-in is given.
    /// </exception>
    IDisposable RegisterLanguagePacks(Uri folder);

    /// <summary>
    /// Makes the add-in what draws the form designer's controls (#5591). For each control the designer draws, it calls
    /// <paramref name="pictures"/> with the place it lends the control while it's drawn, and asks what it gets back for
    /// the control's picture.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only the owners HexIDE grants it may call it.</b> The grants are in HexIDE's own source, keyed by owner. Any other
    /// add-in is refused, whatever its signature, because whatever draws is given a place in the designer's tree. Today the
    /// only grant is the Basic provider's, which HexIDE composes itself.
    /// </para>
    /// <para>
    /// <b>One at a time.</b> While one registration holds, another is refused, so nothing can replace the drawer silently.
    /// </para>
    /// <para>
    /// The capability design will need a name for this member; none is checked today, as that design's host checks are not
    /// built.
    /// </para>
    /// </remarks>
    /// <returns>
    /// What takes the drawer out again: until another registers, the designer draws no controls. Turning the add-in off or
    /// revoking its consent takes it out too.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The add-in holds no grant, or another owner's drawer is registered; the message names both owners. Also thrown by a
    /// host that isn't an add-in's own: the drawer is registered only through the host an add-in is given.
    /// </exception>
    IDisposable RegisterDesignerPictures(Func<IDesignerDrawingSurface, IDesignerPictures> pictures);

    /// <summary>
    /// Makes <paramref name="positions"/> what gives VB6's scale rules at design time (#5758): the units the Properties
    /// window, the toolbar's readout and automation show a control's Left, Top, Width and Height in, and the units the
    /// designer moves a Line's endpoints in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only the owners HexIDE grants it may call it.</b> The grants are in HexIDE's own source, keyed by owner. Any other
    /// add-in is refused, whatever its signature, because its answers decide the positions written into the user's forms.
    /// Today the only grant is the Basic provider's, which HexIDE composes itself.
    /// </para>
    /// <para>
    /// <b>One at a time.</b> While one registration holds, another is refused, so nothing can replace the rules silently.
    /// </para>
    /// <para>
    /// The capability design will need a name for this member; none is checked today, as that design's host checks are not
    /// built.
    /// </para>
    /// </remarks>
    /// <returns>
    /// What takes the rules out again: until another registers, positions are shown as the model holds them, in pixels, and
    /// none can be typed in. Turning the add-in off or revoking its consent takes it out too.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The add-in holds no grant, or another owner's rules are registered; the message names both owners. Also thrown by a
    /// host that isn't an add-in's own: the rules are registered only through the host an add-in is given.
    /// </exception>
    IDisposable RegisterDesignPositions(IDesignPositions positions);

    /// <summary>
    /// Makes <paramref name="editing"/>'s helpers the ones the languages it names are edited with (#5403): which lines an
    /// <c>#If</c> leaves out, where the parentheses are, and what a module declares when no language server answers.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only the owners HexIDE grants it may call it.</b> The grants are in HexIDE's own source, keyed by owner. Any other
    /// add-in is refused, whatever its signature, because the code window asks these helpers on every edit. Today the only
    /// grant is the Basic provider's.
    /// </para>
    /// <para>
    /// <b>It only adds.</b> A registration naming a language id another owner already serves is refused whole, naming both
    /// owners, so nothing replaces a language's helpers silently.
    /// </para>
    /// <para>
    /// <b>Its answers are checked, and its throws contained.</b> A throw from a helper is logged, that call answers as though
    /// nothing were registered, and the registration stays. An answer the code window can't use is trimmed to what it can: a
    /// parenthesis outside the text, a range of lines outside it, a declaration that's null.
    /// </para>
    /// <para>
    /// <b>It has 10 seconds to answer.</b> Each call comes on a thread of its own while the UI thread waits, so a helper must
    /// not wait on the UI thread, and calls may come from different threads. A call that hasn't answered in 10 seconds answers as
    /// though nothing were registered, and its late answer is thrown away. That helper is then left alone until the call
    /// returns and a minute has passed (#6180). HexIDE can't stop the call itself, so a helper that never returns keeps a
    /// thread busy until HexIDE closes. Greying is told when to stop, by a token.
    /// </para>
    /// <para>
    /// The capability design will need a name for this member; none is checked today, as that design's host checks are not
    /// built.
    /// </para>
    /// </remarks>
    /// <returns>
    /// What takes the helpers out again. Turning the add-in off or revoking its consent takes them out too, and an open code
    /// window then stops colouring and greying.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The add-in holds no grant, or another owner serves one of its languages; the message names both owners. Also thrown by
    /// a host that isn't an add-in's own: the helpers are registered only through the host an add-in is given.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="editing"/> names no language, or a blank one.</exception>
    IDisposable RegisterLanguageEditing(HexIDE.Language.LanguageEditing editing);

    /// <summary>
    /// Makes <paramref name="engine"/>'s result what runs projects in the IDE (#5616): Start, Break, End, the debugger's
    /// questions and the windows a running program shows. <paramref name="engine"/> is called once, at once.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only the owners HexIDE grants it may call it.</b> The grants are in HexIDE's own source, keyed by owner. Any other
    /// add-in is refused, whatever its signature, because an engine runs the developer's program. Today the only grant is
    /// the Basic provider's.
    /// </para>
    /// <para>
    /// <b>One at a time.</b> One engine serves every project. While one registration holds, another is refused, naming both
    /// owners, so nothing replaces the engine silently.
    /// </para>
    /// <para>
    /// <b>Its throws are contained.</b> A throw from the engine is logged, and that call answers as with no engine. A
    /// question that never returns isn't contained: the IDE asks some of them on the UI thread, as a command's state is
    /// refreshed (#5619).
    /// </para>
    /// <para>
    /// The contract it reaches is the Basic interpreter's: its debugger's and VB6's types (<c>HexIDE.Runtime.Debugging</c>,
    /// <c>VBCursorType</c>, the <c>Vb</c> dialog requests). It takes another shape when a second owner is granted an engine,
    /// with engines keyed by project type, as makers are.
    /// </para>
    /// </remarks>
    /// <returns>
    /// What takes the engine out again. A program it is running is ended first, as End ends it, and an engine that is
    /// <see cref="IDisposable"/> is then disposed, to put back anything it installed. Turning the add-in off or revoking its
    /// consent takes it out too.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The add-in holds no grant, another owner's engine is registered (the message names both owners), or
    /// <paramref name="engine"/> threw or made nothing. Also thrown by a host that isn't an add-in's own: the engine is
    /// registered only through the host an add-in is given.
    /// </exception>
    IDisposable RegisterRunEngine(Func<HexIDE.IDE.RunEngineServices, HexIDE.IDE.IRunEngine> engine);

    /// <summary>
    /// Lists <paramref name="library"/> in the Object Browser, under its name (#6215): VBA's built-in functions, which the
    /// Basic provider asks its language server for.
    /// </summary>
    /// <remarks>
    /// Only an owner whose grant names the library may register it, today the Basic provider for <c>VBA</c>, since what it
    /// lists is shown as that library's members. Registrations only add: a second one under a name already held is refused.
    /// The contract is VB-shaped, as <see cref="ObjectBrowserLibrary"/> says.
    /// </remarks>
    /// <returns>What takes the library out again. Turning the add-in off or revoking its consent takes it out too.</returns>
    /// <exception cref="InvalidOperationException">
    /// The add-in's grant doesn't name the library, or another owner's library holds the name; the message names both
    /// owners. Also thrown by a host that isn't an add-in's own: a library is registered only through the host an add-in is
    /// given.
    /// </exception>
    IDisposable RegisterObjectBrowserLibrary(ObjectBrowserLibrary library);
}
