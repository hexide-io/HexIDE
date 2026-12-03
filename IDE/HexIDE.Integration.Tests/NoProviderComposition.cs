using System;
using System.Threading.Tasks;
using HexIDE.IDE;

namespace HexIDE.Integration.Tests;

/// <summary>The IDE's composition before any provider or add-in has registered.</summary>
internal sealed class NoProviderComposition : IAsyncDisposable
{
    private readonly IRunningProgram programBefore = RunningProgram.Current;
    private readonly Action<string>? writtenHandlersBefore = RunningProgram.WrittenHandlers;

    public DISetup Composition { get; } = new();

    public NoProviderComposition() => RunningProgram.Current = new EmptyRunningProgram();

    public async ValueTask DisposeAsync()
    {
        try { await Composition.LspClient.DisposeAsync(); }
        finally
        {
            RunningProgram.Current = programBefore;
            RunningProgram.WrittenHandlers = writtenHandlersBefore;
        }
    }
}
