using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

// VB6 native and p-code measurements: https://github.com/hexide-io/HexIDE/issues/5873.
public class TypeMemberKeywordNameGrammarTests
{
    private const string Shape = "Public Type Shape1\n    Scale As Single\n    Circle As Integer\n    PSet As Byte\nEnd Type\n";

    [Theory]
    [InlineData("Scale As Single")]
    [InlineData("Circle As Integer")]
    [InlineData("PSet As Byte")]
    public void GraphicsKeyword_IsAllowedAsAScalarTypeMember(string field)
    {
        VbDiagnosticsProvider.GetDiagnostics($"Public Type Shape1\n    {field}\nEnd Type\nSub Main()\nEnd Sub\n")
            .Should().BeEmpty();
    }

    [Theory]
    [InlineData("x = s.Scale")]
    [InlineData("Debug.Print s.Circle")]
    [InlineData("With s\nx = .PSet\nEnd With")]
    [InlineData("With s\n.Scale = 1.5\nEnd With\nx = s.Scale")]
    [InlineData("With s\n.Circle = 5\nEnd With\nx = s.Circle")]
    [InlineData("With s\n.PSet = 7\nEnd With\nx = s.PSet")]
    [InlineData("With s\nLet .Scale = 2.5\nEnd With\nx = s.Scale")]
    [InlineData("With s\n.Scale = 1.5\n.Scale = .Scale + 1\n.Circle = .Scale * 2\nEnd With\nx = s.Scale\nx = s.Circle")]
    [InlineData("SetIt s.Circle\nDebug.Print s.Circle")]
    [InlineData("t = s")]
    public void GraphicsKeyword_CanBeUsedAsATypeMember(string statement)
    {
        VbDiagnosticsProvider.GetDiagnostics(Shape + $"Sub Main()\nDim s As Shape1, t As Shape1\nDim x\n{statement}\nEnd Sub\n" +
            "Private Sub SetIt(v As Integer)\nv = 42\nEnd Sub\n").Should().BeEmpty();
    }

    [Theory]
    [InlineData("s.Scale = 2.5")]
    [InlineData("s.Circle = 5")]
    [InlineData("Let s.Scale = 2.5")]
    [InlineData("Dim Scale As Single")]
    [InlineData("Debug.Print s.Circle(1)")] // Unmeasured. Preserve the existing refusals.
    [InlineData("Debug.Print s.Circle (1)")]
    [InlineData("Debug.Print s.Circle!x")]
    [InlineData("x = .Scale")]
    public void InvalidStatement_ProducesASyntaxDiagnostic(string statement)
    {
        // Isolate the statement so the graphics-keyword declarations do not mask its result on main.
        var source = "Public Type Shape1\n    Line As Long\nEnd Type\n" +
                     $"Sub Main()\nDim s As Shape1\n{statement}\nEnd Sub\n";
        VbDiagnosticsProvider.GetDiagnostics(source).Should().Contain(d => d.Severity == 1 && d.Range.Start.Line == 5);
    }

    [Theory]
    [InlineData("PSet(2) As Byte")]
    [InlineData("Scale(2) As Single")] // Unmeasured. Preserve the existing refusal.
    [InlineData("Circle(2) As Integer")] // Unmeasured. Preserve the existing refusal.
    public void GraphicsKeyword_IsRefusedAsAnArrayTypeMember(string field)
    {
        VbDiagnosticsProvider.GetDiagnostics($"Public Type Shape1\n    {field}\nEnd Type\nSub Main()\nEnd Sub\n")
            .Should().Contain(d => d.Severity == 1 && d.Range.Start.Line == 1);
    }

    [Fact]
    public void QualifiedLine_StillParsesAsAnAssignment()
    {
        VbDiagnosticsProvider.GetDiagnostics("Public Type Shape1\n    Line As Long\nEnd Type\n" +
            "Sub Main()\nDim s As Shape1\ns.Line = 8\nDebug.Print s.Line\nEnd Sub\n").Should().BeEmpty();
    }
}
