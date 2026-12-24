using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Name resolution measured on VB6 SP6, native and p-code, on 2026-12-23.
// https://github.com/hexide-io/HexIDE/issues/7925
public class ProcedureShadowsLibraryConstantTests : BaseVBTestFixture
{
    public static bool Windows => OperatingSystem.IsWindows();

    [Theory]
    [InlineData("Public", "", "42")]
    [InlineData("Private", "", "42")]
    [InlineData("Private", "Optional ByVal n As Long = 42", "n")]
    public async Task OwnFunction(string visibility, string parameters, string result)
    {
        await Run($"""
            {visibility} Function vbRed({parameters}) As Long
                vbRed = {result}
            End Function
            Main
            Sub Main()
                Dim x As Long
                x = VbReD
                Debug.Print x
            End Sub
            """);
        AssertDebugLog([new Vb6Value(42L)]);
    }

    [Fact]
    public async Task OwnPropertyGet()
    {
        await Run("""
            Private Property Get Default() As Long
                Default = 42
            End Property
            Main
            Sub Main()
                Debug.Print Default
            End Sub
            """);
        AssertDebugLog([new Vb6Value(42L)]);
    }

    [Theory]
    [InlineData("Property Get", "Property")]
    [InlineData("Function", "Function")]
    public async Task ClassReadsItsOwnMember(string declaration, string end)
    {
        await RunClasses("Dim c As New Class1\nDebug.Print c.ReadColor\n", ("Class1", $"""
            Private {declaration} Color() As Long
                Color = 42
            End {end}
            Public Function ReadColor() As Long
                ReadColor = Color
            End Function
            """));
        AssertDebugLog([new Vb6Value(42L)]);
    }

    [Theory]
    [InlineData("Function", "Function")]
    [InlineData("Property Get", "Property")]
    public async Task PublicProcedureInAnotherStandardModule(string declaration, string end)
    {
        await RunModules("Debug.Print vbKeyE\n", ("Module2", $"""
            Public {declaration} vbKeyE() As Long
                vbKeyE = 42
            End {end}
            """));
        AssertDebugLog([new Vb6Value(42L)]);
    }

    [Fact(Skip = "Windows-only refusal", SkipUnless = nameof(Windows))]
    public async Task OwnDeclareFunctionReachesNativeCallRefusal()
    {
        var run = () => Run("""
            Private Declare Function vbKeyA Lib "kernel32" Alias "GetTickCount" () As Long
            Main
            Sub Main()
                Dim x As Long
                x = vbKeyA
            End Sub
            """);
        await run.Should().ThrowAsync<NotImplementedException>()
            .WithMessage("Calling vbKeyA (Alias GetTickCount) in kernel32 isn't implemented yet: HexIDE doesn't call native code (#6383)");
    }

    [Fact(Skip = "Off-Windows behavior", SkipWhen = nameof(Windows))]
    public async Task OwnDeclareFunctionReachesMissingLibraryHandling()
    {
        // The missing-Lib behavior is pinned by DeclareCallTests (#4820).
        await Run("""
            Private Declare Function vbKeyA Lib "kernel32" Alias "GetTickCount" () As Long
            Main
            Sub Main()
                Dim x As Long
                On Error Resume Next
                x = vbKeyA
                Debug.Print Err.Number
            End Sub
            """);
        AssertDebugLog([new Vb6Value(53L)]);
    }

    [Theory]
    [InlineData("PrintValue vbRed")]
    [InlineData("If vbRed = 42 Then Debug.Print 42&")]
    [InlineData("Select Case 42\nCase vbRed\nDebug.Print 42&\nEnd Select")]
    public async Task BareReadInOtherExpressionPositions(string statement)
    {
        await Run($"""
            Function vbRed() As Long
                vbRed = 42
            End Function
            Sub PrintValue(ByVal value As Long)
                Debug.Print value
            End Sub
            Main
            Sub Main()
                {statement}
            End Sub
            """);
        AssertDebugLog([new Vb6Value(42L)]);
    }

    [Theory]
    [InlineData("", "Dim vbRed As Long\nvbRed = 42", "")]
    [InlineData("", "Const vbRed As Long = 42", "")]
    [InlineData("ByVal vbRed As Long", "", " 42")]
    public async Task LocalNameWins(string parameter, string local, string argument)
    {
        await Run($"""
            Sub ReadRed({parameter})
                {local}
                Debug.Print vbRed
            End Sub
            Main
            Sub Main()
                ReadRed{argument}
            End Sub
            """);
        AssertDebugLog([new Vb6Value(42L)]);
    }

    [Theory]
    [InlineData(false, "Private vbRed As Long", "vbRed = 42")]
    [InlineData(false, "Public vbRed As Long", "vbRed = 42")]
    [InlineData(false, "Private Const vbRed As Long = 42", "")]
    [InlineData(false, "Public Const vbRed As Long = 42", "")]
    [InlineData(false, "Private Enum Shade\nvbRed = 42\nEnd Enum", "")]
    [InlineData(false, "Public Enum Shade\nvbRed = 42\nEnd Enum", "")]
    [InlineData(true, "Public vbRed As Long", "vbRed = 42")]
    [InlineData(true, "Public Const vbRed As Long = 42", "")]
    [InlineData(true, "Public Enum Shade\nvbRed = 42\nEnd Enum", "")]
    public async Task ModuleValueWins(bool otherModule, string declaration, string assignment)
    {
        var reader = $"Main\nSub Main()\n{assignment}\nDebug.Print vbRed\nEnd Sub\n";
        if (otherModule)
            await RunModules(reader, ("Module2", declaration));
        else
            await Run(declaration + "\n" + reader);
        AssertDebugLog([new Vb6Value(42L)]);
    }

    [Theory]
    [InlineData("Private Function vbRed() As Long\nvbRed = 42\nEnd Function")]
    [InlineData("Private Const vbRed As Long = 42")]
    public async Task PrivateNameInAnotherModuleLeavesConstantVisible(string declaration)
    {
        await RunModules("Debug.Print vbRed\n", ("Module2", declaration));
        AssertDebugLog([new Vb6Value(255L)]);
    }

    [Fact]
    public async Task PublicFunctionInFormLeavesConstantVisible()
    {
        var interpreter = new BasicInterpreter(new MockStdLib(debug), context, rootEnv, "Debug.Print vbRed\n",
            formModules: [("Form1", "Public Function vbRed() As Long\nvbRed = 42\nEnd Function")]);
        await interpreter.Execute();
        AssertDebugLog([new Vb6Value(255L)]);
    }

    // #7925 leaves these unmeasured cases on their existing HexIDE path.
    [Theory]
    [InlineData("Private Function vbRed(ByVal n As Long) As Long\nvbRed = n\nEnd Function")]
    [InlineData("Private Sub vbRed()\nDebug.Print 42\nEnd Sub")]
    public async Task ProcedureThatCannotSupplyBareValueLeavesConstantVisible(string declaration)
    {
        await Run(declaration + "\nDebug.Print vbRed\n");
        AssertDebugLog([new Vb6Value(255L)]);
    }

    [Fact]
    public async Task DeclarationExpressionsKeepTheirExistingConstantResolution()
    {
        // #7925 measures executable reads. These declaration expressions keep the library value.
        await Run("""
            Function vbRed() As Long
                vbRed = 42
            End Function
            Sub ReadDefault(Optional ByVal n As Long = vbRed)
                Debug.Print n
            End Sub
            Main
            Sub Main()
                Const RedValue As Long = vbRed
                Dim colors(vbRed) As Long
                Debug.Print RedValue
                Debug.Print CLng(UBound(colors))
                ReadDefault
            End Sub
            """);
        AssertDebugLog([new Vb6Value(255L), new Vb6Value(255L), new Vb6Value(255L)]);
    }

    [Fact]
    public async Task ExplicitCallAlreadyFindsTheFunction()
    {
        await Run("Function vbRed() As Long\nvbRed = 42\nEnd Function\nDebug.Print vbRed()\n");
        AssertDebugLog([new Vb6Value(42L)]);
    }
}
