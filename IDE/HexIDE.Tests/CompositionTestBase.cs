using HexIDE;
using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Runtime.Running;

namespace HexIDE.Tests;

// xUnit awaits this owner after each test, including a failed assertion (#2588). It calls only DisposeAsync on a class
// that has both, so a test class with cleanup of its own overrides this rather than adding a Dispose.
public abstract class CompositionTestBase : IAsyncDisposable
{
    private DISetup? composition;
    private IDisposable? engineRegistration;
    private readonly IRunningProgram programBefore = RunningProgram.Current;
    private readonly Action<string>? writtenHandlersBefore = RunningProgram.WrittenHandlers;

    protected DISetup Composition => composition ??= Compose();

    /// <summary>The interpreter the Basic provider registers, as HexIDE.Desktop's composition registers it (#5616).</summary>
    protected InterpreterRunEngine? Engine { get; private set; }

    /// <summary>Whether to add the provider's registrations before the test exercises startup.</summary>
    protected virtual bool RegistersProvider => true;

    /// <summary>
    /// Whether the composition gets VB6's project type as the Basic provider registers it at start-up (#5625). A test of
    /// that registration itself turns it off and registers it, or not, as it needs.
    /// </summary>
    protected virtual bool RegistersVb6 => true;

    /// <summary>Whether the composition gets VB6's language server as the provider registers it (#6215).</summary>
    protected virtual bool RegistersLanguageServers => true;

    // The Basic provider's interpreter (#5616) and VB6's project type (#5625), through its owned host, as HexIDE.Desktop
    // registers them at start-up.
    private DISetup Compose()
    {
        var setup = new DISetup();
        if (!RegistersProvider)
            return setup;

        var provider = new AddinOrigin(RegistrationGrants.BasicProvider, "HexIDE.Basic") { IsComposed = true };
        var owned = new AddinOwnedHost(setup.HexIdeHost, null!, provider);
        engineRegistration = owned.RegisterRunEngine(services => Engine = new InterpreterRunEngine(services));
        if (RegistersVb6)
            owned.RegisterProjectType(HexIDE.Runtime.Serialization.Vb6ProjectFileFormat.ProjectType());
        // VB6's language server, which the provider registers now that the configuration has no default for it (#6215).
        // By id alone, as the provider names it, and the host completes the entry; a build without the server has none (#6392).
        if (RegistersLanguageServers)
        {
            try
            {
                owned.RegisterLanguageServer(new AddinLanguageServer(
                    new HexIDE.Lsp.LanguageServerEntry { Id = HexIDE.Lsp.LanguageServerDefaults.BundledVb6Id }));
            }
            catch (InvalidOperationException)
            {
            }
        }
        return setup;
    }

    public virtual async ValueTask DisposeAsync()
    {
        if (composition is not null)
            await composition.LspClient.DisposeAsync();
        engineRegistration?.Dispose();
        RunningProgram.Current = programBefore;
        RunningProgram.WrittenHandlers = writtenHandlersBefore;
        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// The IDE composed as HexIDE.Desktop composes it with no provider installed (#6088): no run engine, project type or
/// language server of the Basic provider's. A test of the IDE alone derives from this, not from
/// <see cref="CompositionTestBase"/>, which adds the provider (#3663).
/// </summary>
/// <remarks>
/// A sibling of <see cref="CompositionTestBase"/>, not its base: <c>ProviderTestSortTests</c> doesn't follow a virtual
/// override, so a base whose <c>Composition</c> the provider's class overrode would hide the provider from the sort.
/// xUnit awaits it after each test, as it does <see cref="CompositionTestBase"/> (#2588).
/// </remarks>
public abstract class IdeCompositionTestBase : IAsyncDisposable
{
    private DISetup? composition;
    private readonly IRunningProgram programBefore = RunningProgram.Current;
    private readonly Action<string>? writtenHandlersBefore = RunningProgram.WrittenHandlers;

    protected DISetup Composition => composition ??= new DISetup();

    public virtual async ValueTask DisposeAsync()
    {
        if (composition is not null)
            await composition.LspClient.DisposeAsync();
        RunningProgram.Current = programBefore;
        RunningProgram.WrittenHandlers = writtenHandlersBefore;
        GC.SuppressFinalize(this);
    }
}
