using System.Threading.Tasks;
using HexIDE.IDE;

namespace HexIDE.Integration.Tests.Running;

public class ProgramOutputHandlerTests
{
    [AvaloniaFact]
    public async Task Real_composition_restores_the_program_output_handlers()
    {
        var before = RunningProgram.WrittenHandlers;
        await using (var owned = new RealComposition())
        {
            _ = owned.Composition.Root;
            RunningProgram.WrittenHandlers.Should().NotBeSameAs(before, "the main view subscribes to program output");
        }

        RunningProgram.WrittenHandlers.Should().BeSameAs(before);
    }

    [AvaloniaFact]
    public async Task No_provider_composition_restores_the_program_output_handlers()
    {
        var before = RunningProgram.WrittenHandlers;
        await using (var owned = new NoProviderComposition())
        {
            _ = owned.Composition.Root;
            RunningProgram.WrittenHandlers.Should().NotBeSameAs(before, "the main view subscribes to program output");
        }

        RunningProgram.WrittenHandlers.Should().BeSameAs(before);
    }
}
