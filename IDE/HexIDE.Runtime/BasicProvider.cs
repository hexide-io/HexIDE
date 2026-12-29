using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Lsp;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter.ConditionalCompilation;

namespace HexIDE.Runtime;

/// <summary>
/// The Basic provider's way into the IDE: everything it contributes, registered through the host an add-in is given (#3411,
/// #5396).
/// </summary>
/// <remarks>
/// <para>
/// For now HexIDE.Desktop makes this and calls <see cref="Initialize"/> at startup, with an owned host under the provider's
/// own identity, so its registrations meet the same checks as any add-in's. Phase 3 of the move loads it as a bundled
/// add-in instead, and nothing here changes.
/// </para>
/// <para>
/// It registers its controls' resources, its language packs, its Form and controls with their toolbox items (#5594), its
/// control libraries (#5599), what draws the designer's controls (#5591), the VB family's editing helpers (#5403), VB6's
/// project type (#5625), what makes VB6's projects into programs (#5621) and its two toolchains, HexIDE's runner and VB6's
/// compiler (#6812), and the engine that runs projects, with its debugger (#5616).
/// </para>
/// </remarks>
public sealed class BasicProvider : IAddin
{
    /// <summary>The dictionaries the controls' themes are in, which the designer and a running program both need.</summary>
    internal static readonly IReadOnlyList<Uri> Resources =
    [
        new("avares://HexIDE.Runtime/BuiltinControls/VBTimer.axaml"),
        new("avares://HexIDE.Runtime/BuiltinControls/VBLabel.axaml"),
        new("avares://HexIDE.Runtime/BuiltinControls/Resources.axaml"),
        // VB6's system colours, the program's own rather than the IDE theme's (#806). Last, so the indexes above stay put.
        new("avares://HexIDE.Runtime/BuiltinControls/SystemColors.axaml"),
    ];

    /// <summary>
    /// The classes it registers, in the order the designer and the Object Browser have always had them: the Form, then the
    /// toolbox's controls.
    /// </summary>
    internal static readonly IReadOnlyList<IComponentClass> Components =
    [
        FormComponentClass.Instance,
        PictureBoxComponentClass.Instance,
        LabelComponentClass.Instance,
        TextBoxComponentClass.Instance,
        FrameComponentClass.Instance,
        CommandButtonComponentClass.Instance,
        CheckBoxComponentClass.Instance,
        OptionButtonComponentClass.Instance,
        ComboBoxComponentClass.Instance,
        ListBoxComponentClass.Instance,
        HScrollBarComponentClass.Instance,
        VScrollBarComponentClass.Instance,
        TimerComponentClass.Instance,
        DriveListBoxComponentClass.Instance,
        DirListBoxComponentClass.Instance,
        FileListBoxComponentClass.Instance,
        ShapeComponentClass.Instance,
        ImageComponentClass.Instance,
    ];

    /// <summary>What it puts in the toolbox, in VB6's order, with each button's icon. Every class but the Form.</summary>
    internal static readonly IReadOnlyList<(IComponentClass Class, string IconKey)> Toolbox =
    [
        (PictureBoxComponentClass.Instance, "Geo.Picture"),
        (LabelComponentClass.Instance, "Geo.Label"),
        (TextBoxComponentClass.Instance, "Geo.Textbox"),
        (FrameComponentClass.Instance, "Geo.Groupbox"),
        (CommandButtonComponentClass.Instance, "Geo.Button"),
        (CheckBoxComponentClass.Instance, "Geo.Checkbox"),
        (OptionButtonComponentClass.Instance, "Geo.Radio"),
        (ComboBoxComponentClass.Instance, "Geo.Combo"),
        (ListBoxComponentClass.Instance, "Geo.Listbox"),
        (HScrollBarComponentClass.Instance, "Geo.Hscroll"),
        (VScrollBarComponentClass.Instance, "Geo.Vscroll"),
        (TimerComponentClass.Instance, "Geo.Timer"),
        (DriveListBoxComponentClass.Instance, "Geo.Combo"),
        (DirListBoxComponentClass.Instance, "Geo.Listbox"),
        (FileListBoxComponentClass.Instance, "Geo.Listbox"),
        (ShapeComponentClass.Instance, "Geo.Shape"),
        (ImageComponentClass.Instance, "Geo.Image"),
    ];

    /// <summary>The control libraries it registers, in the order the Components dialog and the toolbox have always had them.</summary>
    internal static IReadOnlyList<RuntimeLibrary> Libraries => ControlLibraries.Registered;

    /// <summary>
    /// What <paramref name="library"/> offers: the in-box controls HexIDE implements that it declares, in their order. Asked
    /// only when something first needs to know, so these classes load only then.
    /// </summary>
    internal static IReadOnlyList<IComponentClass> ControlsOf(RuntimeLibrary library)
    {
        var controls = new List<IComponentClass>();
        foreach (var control in InBoxComponentClass.Implemented)
            if (control.Libraries.Contains(library))
                controls.Add(control);
        return controls;
    }

    /// <summary>
    /// The VB family's editing helpers (#5403): its interpreter's <c>#If</c> reader, and its lexer for the parentheses, the
    /// declarations and the names being made up. For <c>vb6</c>, the code window's id for every VB-family project's members, VBA's and RDCore's included,
    /// and for <c>twinbasic</c>, a twinBASIC container's sources in the archive view.
    /// </summary>
    /// <remarks>
    /// <c>twinbasic</c> is here only because these helpers have always greyed a container's <c>#If</c>s. A twinBASIC-owned
    /// registration would be refused while this one serves it, so the change that adds one removes <c>twinbasic</c> from this
    /// list in the same change.
    /// </remarks>
    internal static LanguageEditing LanguageEditing { get; } = new([DocumentLanguage.Vb6, DocumentLanguage.TwinBasic])
    {
        ConditionalCode = new InterpreterConditionalCode(),
        Brackets = new InterpreterBrackets(),
        Declarations = new VbFamilyDeclarationCollector(),
        NewNames = new VbNewNames(),
    };

    private readonly List<IDisposable> registrations = [];

    // A real frame: the host names the caller's assembly as the dictionaries' owner, so this can't be inlined away.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public void Initialize(IHexIdeHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        foreach (var dictionary in Resources)
            registrations.Add(host.RegisterResources(dictionary));
        registrations.Add(host.RegisterLanguagePacks(new Uri("avares://HexIDE.Runtime/Localization/Packs/")));
        foreach (var component in Components)
            registrations.Add(host.RegisterComponent(component));
        foreach (var (component, iconKey) in Toolbox)
            registrations.Add(host.RegisterToolboxItem(component, iconKey));
        foreach (var library in Libraries)
            registrations.Add(host.RegisterControlLibrary(library, () => ControlsOf(library)));
        // The VB family's editing helpers (#5403), through the call any add-in makes; the grant lets only this owner make it (#6179).
        registrations.Add(host.RegisterLanguageEditing(LanguageEditing));
        // VB6's projects, through the call any add-in uses; the grant gives the type VB6's identity (#5625), and lets its
        // maker, which answers File > Make's questions, come with it (#5621, #6188).
        var maker = new Making.Vb6ProjectMaker();
        registrations.Add(host.RegisterProjectType(Serialization.Vb6ProjectFileFormat.ProjectType() with { Maker = maker }));
        // What builds them, each on its own, for the type registered just above, which the grant lets it build (#6812):
        // HexIDE's runner first, which File > Make builds with, then VB6's compiler, for Make with VB6 and Run with VB6.
        registrations.Add(host.RegisterToolchain(Making.Vb6ProjectMaker.Vb6ProjectTypeId, new Making.RunnerToolchain(maker)));
        registrations.Add(host.RegisterToolchain(Making.Vb6ProjectMaker.Vb6ProjectTypeId, new Making.Vb6Toolchain()));
        // A refusal throws out of Initialize, so one here leaves the themes, text, controls, editing helpers and VB6's
        // projects with their maker and toolchains registered, and the run engine below unregistered (#5642).
        registrations.Add(host.RegisterDesignerPictures(surface => new InProcessDesignerPictures(surface)));
        // VB6's scale rules for its forms' positions and its Lines' units (#5758).
        registrations.Add(host.RegisterDesignPositions(new AvaloniaInterop.ProviderDesignPositions()));
        // The interpreter, as the engine that runs projects (#5616, #6206).
        registrations.Add(host.RegisterRunEngine(services => new Running.InterpreterRunEngine(services)));
        // VB6's language server, last and each on its own (#6215). The user's configuration may replace it or switch it
        // off, which refuses it: that's their choice, and it leaves everything above registered.
        foreach (var server in LanguageServers)
        {
            try
            {
                var connection = host.RegisterLanguageServer(new AddinLanguageServer(server) { MessagePrefix = "vb/" });
                registrations.Add(connection);
                ListBuiltinFunctions(host, connection);
            }
            catch (InvalidOperationException ex)
            {
                Serilog.Log.Information("The Basic provider's language server {Id} wasn't added: {Reason}", server.Id, ex.Message);
            }
            catch (ArgumentException ex)
            {
                Serilog.Log.Warning(ex, "The Basic provider's language server {Id} was refused", server.Id);
            }
        }
    }

    // VBA's built-in functions in the Object Browser, asked of this server under vb/ (#6215). A refusal leaves the server.
    private void ListBuiltinFunctions(IHexIdeHost host, IAddinServerConnection connection)
    {
        try
        {
            registrations.Add(host.RegisterObjectBrowserLibrary(
                new ObjectBrowserLibrary("VBA", cancellationToken => BuiltinFunctionsAsync(connection, cancellationToken))));
        }
        catch (InvalidOperationException ex)
        {
            Serilog.Log.Warning("The Basic provider's VBA library wasn't listed: {Reason}", ex.Message);
        }
    }

    /// <summary>
    /// VBA's built-in functions, from <c>vb/builtinSymbols</c> on the provider's own server (#6215): null while it isn't
    /// running, so the Object Browser asks again later. An entry without a name is left out.
    /// </summary>
    private static readonly System.Text.Json.JsonElement EmptyObject = System.Text.Json.JsonDocument.Parse("{}").RootElement.Clone();

    internal static async Task<IReadOnlyList<LibraryMember>?> BuiltinFunctionsAsync(
        IAddinServerConnection connection, CancellationToken cancellationToken)
    {
        if (!connection.IsRunning) return null;
        // With "params":{}, as the IDE's client sent it: the bundled server answers a request with no params with null.
        var reply = await connection.RequestAsync("vb/builtinSymbols", EmptyObject, null, cancellationToken);
        if (reply is not { ValueKind: System.Text.Json.JsonValueKind.Array } list) return [];
        var members = new List<LibraryMember>();
        foreach (var entry in list.EnumerateArray())
        {
            if (entry.ValueKind != System.Text.Json.JsonValueKind.Object) continue;
            var name = Text(entry, "name");
            if (string.IsNullOrEmpty(name)) continue;
            members.Add(new LibraryMember(name, Text(entry, "signature") ?? name, Text(entry, "documentation")));
        }
        return members;

        static string? Text(System.Text.Json.JsonElement entry, string property) =>
            entry.TryGetProperty(property, out var value) && value.ValueKind == System.Text.Json.JsonValueKind.String
                ? value.GetString() : null;
    }

    /// <summary>
    /// The language servers the provider registers, VB6's (#6215). Its composition finds them, since where the server is
    /// installed is the IDE's to know until the provider is loaded as a package.
    /// </summary>
    public IReadOnlyList<HexIDE.Lsp.LanguageServerEntry> LanguageServers { get; init; } = [];

    public void Dispose()
    {
        for (var i = registrations.Count - 1; i >= 0; i--)
            registrations[i].Dispose();
        registrations.Clear();
    }
}
