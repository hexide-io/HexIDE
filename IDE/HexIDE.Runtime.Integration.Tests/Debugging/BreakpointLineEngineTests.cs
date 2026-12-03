using HexIDE.Addins;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Running;

namespace HexIDE.Runtime.Integration.Tests.Debugging;

public class BreakpointLineEngineTests
{
    // Measured in VB6 SP6 (#5296), docs/vb6-fidelity-oracle/a-breakpoint-on-a-procedures-end-line-or-its-header.md.
    // The false rows guard the limits of HexIDE's rule. They don't assert what VB6 does on unmeasured lines.
    [AvaloniaTheory]
    [InlineData("Dim x As Long", 4, true)]
    [InlineData("dIm x As Long ' note: declaration", 4, true)]
    [InlineData("Dim x As _\n        Long", 4, true)]
    [InlineData("Dim x As _\n        Long", 5, false)]
    [InlineData("Dim x As Long: _\n        x = 1", 4, false)]
    [InlineData("ReDim a(2)", 4, false)]
    [InlineData("x = 1", 4, false)]
    [InlineData("Dim = 1", 4, false)]
    [InlineData("Dim x: x = 1", 4, false)]
    [InlineData("Static x As Long", 4, false)]
    [InlineData("Const x = 1", 4, false)]
    [InlineData("Dim x As Long", 3, false)]
    [InlineData("Dim x As Long", 2, false)]
    [InlineData("Dim x As Long", 1, false)]
    public void Only_a_standalone_local_Dim_start_is_refused(string statement, int line, bool refuses)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Test");
        var services = new RunEngineServices(Substitute.For<IProgramHost>(), Substitute.For<IProgramDialogWindows>(),
            () => false, () => false);
        using var engine = new InterpreterRunEngine(services);
        var text = $"Attribute VB_Name = \"Module1\"\nDim outside As Long\nSub Main()\n    {statement}\nEnd Sub";

        engine.RefusesBreakpoint(project, text.ReplaceLineEndings("\r\n"), line).Should().Be(refuses);
    }

    [AvaloniaFact]
    public void ADimAfterANumberedEndSubIsOutsideTheProcedure()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Test");
        var services = new RunEngineServices(Substitute.For<IProgramHost>(), Substitute.For<IProgramDialogWindows>(),
            () => false, () => false);
        using var engine = new InterpreterRunEngine(services);
        const string text = "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\n90 End Sub\r\nDim outside As Long";

        engine.RefusesBreakpoint(project, text, 4).Should().BeFalse();
    }
}
