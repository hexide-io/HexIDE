using HexIDE.IDE;
using HexIDE.Tests.ViewModels;

namespace HexIDE.Tests;

public class ProgramOutputHandlerTests
{
    [AvaloniaFact]
    public async Task Composition_fixture_restores_the_program_output_handlers()
    {
        var before = RunningProgram.WrittenHandlers;
        await using (var fixture = new TestComposition())
        {
            _ = fixture.Setup.Root;
            RunningProgram.WrittenHandlers.Should().NotBeSameAs(before, "the main view subscribes to program output");
        }

        RunningProgram.WrittenHandlers.Should().BeSameAs(before);
    }

    [AvaloniaFact]
    public void Main_view_fixture_restores_the_program_output_handlers()
    {
        var before = RunningProgram.WrittenHandlers;
        using (var fixture = new MainViewViewModelTests())
        {
            RunningProgram.WrittenHandlers.Should().NotBeSameAs(before, "the main view subscribes to program output");
        }

        RunningProgram.WrittenHandlers.Should().BeSameAs(before);
    }

    private sealed class TestComposition : CompositionTestBase
    {
        public DISetup Setup => Composition;
    }
}
