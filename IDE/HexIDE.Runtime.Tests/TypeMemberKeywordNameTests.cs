using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// VB6 native and p-code measurements: https://github.com/hexide-io/HexIDE/issues/5873.
public class TypeMemberKeywordNameTests : BaseVBTestFixture
{
    private const string Shape = "Public Type Shape1\n    Scale As Single\n    Circle As Integer\n    PSet As Byte\nEnd Type\n";

    private Task RunMain(string source) =>
        new BasicInterpreter(new MockStdLib(debug), context, rootEnv, source).RunStartupSubMain();

    [Theory]
    [InlineData("Scale As Single")]
    [InlineData("Circle As Integer")]
    [InlineData("PSet As Byte")]
    public async Task GraphicsKeyword_IsAllowedAsAScalarTypeMember(string field)
    {
        await RunMain($"Public Type Shape1\n    {field}\nEnd Type\nSub Main()\nEnd Sub\n");
    }

    [Fact]
    public async Task QualifiedScale_CanBeRead()
    {
        await RunMain(Shape + "Sub Main()\nDim s As Shape1, x As Single\nx = s.Scale\nDebug.Print x\nEnd Sub\n");
        AssertDebugLog([new Vb6Value(0f)]);
    }

    [Fact]
    public async Task QualifiedCircle_CanBePrinted()
    {
        await RunMain(Shape + "Sub Main()\nDim s As Shape1\nDebug.Print s.Circle\nEnd Sub\n");
        debug.Should().ContainSingle();
    }

    [Fact]
    public async Task LeadingDotPSet_CanBeReadInWith()
    {
        await RunMain(Shape + "Sub Main()\nDim s As Shape1, x As Byte\nWith s\nx = .PSet\nEnd With\nEnd Sub\n");
    }

    [Fact]
    public async Task LeadingDotScale_CanBeWrittenInWith()
    {
        await RunMain(Shape + "Sub Main()\nDim s As Shape1\nWith s\n.Scale = 1.5\nEnd With\nDebug.Print s.Scale\nEnd Sub\n");
        AssertDebugLog([new Vb6Value(1.5f)]);
    }

    [Fact]
    public async Task LeadingDotCircle_CanBeWrittenInWith()
    {
        await RunMain(Shape + "Sub Main()\nDim s As Shape1\nWith s\n.Circle = 5\nEnd With\nDebug.Print s.Circle\nEnd Sub\n");
        AssertDebugLog([5]);
    }

    [Fact]
    public async Task LeadingDotPSet_CanBeWrittenInWith()
    {
        await RunMain(Shape + "Sub Main()\nDim s As Shape1\nWith s\n.PSet = 7\nEnd With\nDebug.Print s.PSet\nEnd Sub\n");
        AssertDebugLog([new Vb6Value((byte)7)]);
    }

    [Fact]
    public async Task LeadingDotScale_CanBeWrittenWithLetInWith()
    {
        await RunMain(Shape + "Sub Main()\nDim s As Shape1\nWith s\nLet .Scale = 2.5\nEnd With\nDebug.Print s.Scale\nEnd Sub\n");
        AssertDebugLog([new Vb6Value(2.5f)]);
    }

    [Fact]
    public async Task LeadingDotGraphicsKeyword_CanBeReadAndWrittenInWith()
    {
        await RunMain(Shape + "Sub Main()\nDim s As Shape1\nWith s\n.Scale = 1.5\n.Scale = .Scale + 1\n" +
                     ".Circle = .Scale * 2\nEnd With\nDebug.Print s.Scale\nDebug.Print s.Circle\nEnd Sub\n");
        AssertDebugLog([new Vb6Value(2.5f), 5]);
    }

    [Fact]
    public async Task QualifiedCircle_CanBePassedByRef()
    {
        await RunMain(Shape + "Sub Main()\nDim s As Shape1\nSetIt s.Circle\nDebug.Print s.Circle\nEnd Sub\n" +
                     "Private Sub SetIt(v As Integer)\nv = 42\nEnd Sub\n");
        AssertDebugLog([42]);
    }

    [Fact]
    public async Task TypeWithGraphicsKeywordMembers_CanBeCopied()
    {
        await RunMain(Shape + "Sub Main()\nDim s As Shape1, t As Shape1\nt = s\nEnd Sub\n");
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
    public async Task InvalidStatement_IsRefusedAtLoad(string statement)
    {
        // Isolate the statement so the graphics-keyword declarations do not mask its result on main.
        Func<Task> run = () => Run("Public Type Shape1\n    Line As Long\nEnd Type\n" +
                                   $"Sub Main()\nDim s As Shape1\n{statement}\nEnd Sub\n");
        var error = (await run.Should().ThrowAsync<VBCompileErrorException>()).Which;
        error.Line.Should().Be(6);
        error.ParserDetail.Should().StartWith("Parser: ");
    }

    [Theory]
    [InlineData("PSet(2) As Byte")]
    [InlineData("Scale(2) As Single")] // Unmeasured. Preserve the existing refusal.
    [InlineData("Circle(2) As Integer")] // Unmeasured. Preserve the existing refusal.
    public async Task GraphicsKeyword_IsRefusedAsAnArrayTypeMember(string field)
    {
        Func<Task> run = () => Run($"Public Type Shape1\n    {field}\nEnd Type\nSub Main()\nEnd Sub\n");
        var error = (await run.Should().ThrowAsync<VBCompileErrorException>()).Which;
        error.Line.Should().Be(2);
        error.ParserDetail.Should().StartWith("Parser: ");
    }

    [Fact]
    public async Task QualifiedLine_StillWorksAsAnAssignmentTarget()
    {
        await RunMain("Public Type Shape1\n    Line As Long\nEnd Type\n" +
                      "Sub Main()\nDim s As Shape1\ns.Line = 8\nDebug.Print s.Line\nEnd Sub\n");
        AssertDebugLog([new Vb6Value(8L)]);
    }
}
