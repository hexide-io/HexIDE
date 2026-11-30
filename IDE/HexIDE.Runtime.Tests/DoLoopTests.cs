using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

public class DoLoopTests : BaseVBTestFixture
{
    // #5874 (https://github.com/hexide-io/HexIDE/issues/5874) measured the empty Loop Until example.
    // The Loop While and numbered cases exercise the same form, with the numbered closer covered by #2529.
    [Theory]
    [InlineData("Loop Until n < 1")]
    [InlineData("Loop While n > 0")]
    [InlineData("20 Loop Until n < 1")]
    public async Task EmptyPostTestedDoLoop_ShouldRunToCompletion(string closingLine)
    {
        string code = $$"""
            Public Sub Qux1()
                Dim n As Long
                Do
                {{closingLine}}
            End Sub

            Qux1
            Debug.Print "done"
            """;

        await Run(code);

        AssertDebugLog([new Vb6Value("done")]);
    }

    [Fact]
    public async Task DoLoop_ShouldIterateUntilConditionIsMet()
    {
        string code = @"
            Dim i, result
            i = 1
            Do
                Debug.Print i
                i = i + 1
            Loop Until i > 3
        ";

        await Run(code);

        AssertDebugLog([new Vb6Value(1), new Vb6Value(2), new Vb6Value(3)]);
    }

    [Fact]
    public async Task DoLoopWhile_ShouldIterateWhileConditionIsTrue()
    {
        string code = @"
            Dim i, result
            i = 1
            Do
                Debug.Print i
                i = i + 1
            Loop While i <= 3
        ";

        await Run(code);

        AssertDebugLog([new Vb6Value(1), new Vb6Value(2), new Vb6Value(3)]);
    }

    [Fact]
    public async Task DoWhileLoop_ShouldIterateWhileConditionIsTrue()
    {
        string code = @"
            Dim i, result
            i = 1
            Do While i <= 3
                Debug.Print i
                i = i + 1
            Loop
        ";

        await Run(code);

        AssertDebugLog([new Vb6Value(1), new Vb6Value(2), new Vb6Value(3) ]);
    }

    [Fact]
    public async Task DoUntilLoop_ShouldIterateUntilConditionIsMet()
    {
        string code = @"
            Dim i, result
            i = 1
            Do Until i > 3
                Debug.Print i
                i = i + 1
            Loop
        ";

        await Run(code);

        AssertDebugLog([new Vb6Value(1), new Vb6Value(2), new Vb6Value(3)]);
    }

    [Fact]
    public async Task DoLoopUntil_ShouldExitLoopEarlyWithExitDo()
    {
        string code = @"
            Dim i, result
            i = 1
            Do
                If i = 2 Then Exit Do
                Debug.Print i
                i = i + 1
            Loop Until i > 3
        ";

        await Run(code);

        AssertDebugLog([new Vb6Value(1)]);
    }

    [Fact]
    public async Task DoLoopWhile_ShouldExitLoopEarlyWithExitDo()
    {
        string code = @"
            Dim i, result
            i = 1
            Do While i <= 3
                If i = 2 Then Exit Do
                Debug.Print i
                i = i + 1
            Loop
        ";

        await Run(code);

        AssertDebugLog([new Vb6Value(1)]);
    }

    [Fact]
    public async Task DoUntilLoop_ShouldExitLoopEarlyWithExitDo()
    {
        string code = @"
            Dim i, result
            i = 1
            Do Until i > 3
                If i = 2 Then Exit Do
                Debug.Print i
                i = i + 1
            Loop
        ";

        await Run(code);

        AssertDebugLog([new Vb6Value(1)]);
    }

    [Fact]
    public async Task ContinueDo_IsRefusedBeforeExecution()
    {
        string code = @"
            Dim i, result
            i = 1
            Do
                If i = 2 Then 
                    i = i + 1
                    Continue Do
                End If
                Debug.Print i
                i = i + 1
            Loop Until i > 4
        ";

        Func<Task> act = () => Run(code);
        var error = (await act.Should().ThrowAsync<VBCompileErrorException>()).Which;
        error.Message.ReplaceLineEndings("\n").Should().Be(
            "Compile error:\n\nContinue Do isn't part of VB6, VBA or VBScript, so this interpreter doesn't run it.");
        error.Line.Should().Be(7);
        debug.Should().BeEmpty();
    }

    [Fact]
    public async Task DoWhileLoop_ShouldNotExecuteWhenConditionIsFalseInitially()
    {
        string code = @"
            Dim i, result
            i = 5
            Do While i <= 3
                Debug.Print i
                i = i + 1
            Loop
        ";

        await Run(code);

        AssertDebugLog([]);
    }

    [Fact]
    public async Task DoUntilLoop_ShouldExecuteOnceEvenWhenConditionIsInitiallyTrue()
    {
        string code = @"
            Dim i, result
            i = 5
            Do
                Debug.Print i
                i = i + 1
            Loop Until i > 3
        ";

        await Run(code);

        AssertDebugLog([new Vb6Value(5)]);
    }

    [Fact]
    public async Task DoWhileLoop_ShouldHandleNegativeValues()
    {
        string code = @"
            Dim i, result
            i = -2
            Do While i < 2
                Debug.Print i
                i = i + 1
            Loop
        ";

        await Run(code);

        AssertDebugLog([new Vb6Value(-2), new Vb6Value(-1), new Vb6Value(0), new Vb6Value(1)]);
    }

    [Fact]
    public async Task DoUntilLoop_ShouldStopWhenVariableReachesThreshold()
    {
        string code = @"
            Dim i, result
            i = 0
            Do Until i = 3
                Debug.Print i
                i = i + 1
            Loop
        ";

        await Run(code);

        AssertDebugLog([new Vb6Value(0), new Vb6Value(1), new Vb6Value(2)]);
    }

    [Fact]
    public async Task DoLoopWhile_ShouldExitWhenConditionChangesMidLoop()
    {
        string code = @"
            Dim i, result
            i = 1
            Do
                Debug.Print i
                i = i + 1
                If i > 2 Then Exit Do
            Loop While i <= 5
        ";

        await Run(code);

        AssertDebugLog([new Vb6Value(1), new Vb6Value(2)]);
    }

    [Fact]
    public async Task DoUntilLoop_ShouldSkipOutputWhenExitDoIsCalledImmediately()
    {
        string code = @"
            Dim i, result
            i = 1
            Do Until i > 3
                Exit Do
                Debug.Print i
                i = i + 1
            Loop
        ";

        await Run(code);

        AssertDebugLog([]);
    }
}
