using System.Linq;
using HexIDE.IDE;

namespace HexIDE.Integration.Tests;

// Ordinary test failures are reported once; assembly-fixture failures are repeated for every test (#3502).
[Collection(HexIDE.TestGuards.LspSessionLeakGuard.RunsLast)]
public class SuiteLeakChecks
{
    [Fact]
    public void Every_language_server_was_stopped() => LanguageServerLeakGuard.Check();

    [AvaloniaFact]
    public void Every_window_was_closed() => WindowLeakGuard.Check();

    [Fact]
    public void Every_program_output_handler_was_removed()
    {
        var handlers = RunningProgram.WrittenHandlers;
        (handlers is null).Should().BeTrue("every test must restore its program output handlers, including those from {0}",
            string.Join(", ", handlers?.GetInvocationList().Select(handler => handler.Method.DeclaringType) ?? []));
    }
}
