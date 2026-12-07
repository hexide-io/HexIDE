using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Measurements: https://github.com/hexide-io/HexIDE/issues/4820 (including argument evaluation).
public class DeclareCallTests : BaseVBTestFixture
{
    public static bool Windows => OperatingSystem.IsWindows();

    [Theory(Skip = "Off-Windows behavior", SkipWhen = nameof(Windows))]
    [InlineData("kernel32", "Sleep 1")]
    [InlineData("hexide-nosuch", "Sleep 1")]
    [InlineData("kernel32", "Call Sleep(1)")]
    [InlineData("kernel32", "Call Module1.Sleep(1)")]
    public async Task Sub_MissingLibrary_IsTrappable(string library, string call)
    {
        await Run($"""
            Private Declare Sub Sleep Lib "{library}" (ByVal milliseconds As Long)
            On Error Resume Next
            {call}
            Debug.Print Err.Number
            Debug.Print Err.Description
            """);
        AssertDebugLog([new Vb6Value(53L), new Vb6Value("File not found: " + library)]);
    }

    [Theory(Skip = "Off-Windows behavior", SkipWhen = nameof(Windows))]
    [InlineData("NoSuchLib")]
    [InlineData("Module1.NoSuchLib")]
    public async Task Function_EvaluatesArgumentOncePerCall_BeforeTrappableError(string call)
    {
        await Run($"""
            Private Declare Function NoSuchLib Lib "hexide-nosuch.dll" (ByRef n As Long) As Long
            Dim calls As Long
            Function Side() As Long
                calls = calls + 1
                Side = calls
            End Function
            On Error Resume Next
            Dim result As Long
            result = {call}(Side())
            Debug.Print Err.Number
            Debug.Print Err.Description
            Debug.Print calls
            Err.Clear
            result = {call}(Side())
            Debug.Print Err.Number
            Debug.Print Err.Description
            Debug.Print calls
            """);
        AssertDebugLog([new Vb6Value(53L), new Vb6Value("File not found: hexide-nosuch.dll"), new Vb6Value(1L),
            new Vb6Value(53L), new Vb6Value("File not found: hexide-nosuch.dll"), new Vb6Value(2L)]);
    }

    // An Alias doesn't change a missing library's error: vb6.exe raises 53 naming the Lib string, with or without one
    // (measured 2026-11-19, native and p-code, #4820).
    [Fact(Skip = "Off-Windows behavior", SkipWhen = nameof(Windows))]
    public async Task Alias_MissingLibrary_IsTrappable()
    {
        await Run("""
            Private Declare Function MissAlias Lib "hexide-nosuch.dll" Alias "Whatever" () As Long
            Dim x As Long
            On Error Resume Next
            x = MissAlias()
            Debug.Print Err.Number
            Debug.Print Err.Description
            """);
        AssertDebugLog([new Vb6Value(53L), new Vb6Value("File not found: hexide-nosuch.dll")]);
    }

    // Measured in VB6 SP6, native and p-code: https://github.com/hexide-io/HexIDE/issues/4869.
    [Fact(Skip = "Off-Windows behavior", SkipWhen = nameof(Windows))]
    public async Task NamedArgument_EvaluatesOnce_BeforeTrappableError()
    {
        await Run("""
            Private Declare Function MissNamed Lib "hexide-nosuch.dll" (ByVal n As Long) As Long
            Dim calls As Long
            Function Side() As Long
                calls = calls + 1
                Side = calls
            End Function
            On Error Resume Next
            Dim x As Long
            x = MissNamed(n:=Side())
            Debug.Print Err.Number
            Debug.Print Err.Description
            Debug.Print calls
            """);
        AssertDebugLog([new Vb6Value(53L), new Vb6Value("File not found: hexide-nosuch.dll"), new Vb6Value(1L)]);
    }

    // #6407: the corpus smoke runner uses the exception type to recognize a Declare refusal.
    [Theory]
    [InlineData("x = NoSuchProc(1)")]
    [InlineData("NoSuchProc 1")]
    [InlineData("Call NoSuchProc(1)")]
    public async Task UndeclaredProcedure_ReportsSameCompileErrorForEachCallForm(string call)
    {
        var run = () => Run(call);
        await run.Should().ThrowAsync<VBSubOrFunctionNotDefinedException>().WithMessage("*Sub or Function not defined (NoSuchProc)*");
    }

    [Theory(Skip = "Off-Windows behavior", SkipWhen = nameof(Windows))]
    [InlineData("native.dylib", "NativeCall", "NativeCall")]
    [InlineData("native.dylib", "Call NativeCall()", "NativeCall")]
    [InlineData("native.dylib", "x = F()", "F")]
    [InlineData("native.DYLIB", "NativeCall", "NativeCall")]
    [InlineData("native.DYLIB", "Call NativeCall()", "NativeCall")]
    [InlineData("native.DYLIB", "x = F()", "F")]
    [InlineData("native.so", "NativeCall", "NativeCall")]
    [InlineData("native.so", "Call NativeCall()", "NativeCall")]
    [InlineData("native.so", "x = F()", "F")]
    [InlineData("native.SO.6", "NativeCall", "NativeCall")]
    [InlineData("native.SO.6", "Call NativeCall()", "NativeCall")]
    [InlineData("native.SO.6", "x = F()", "F")]
    public async Task HostLibrary_KeepsRefusal(string library, string call, string name)
    {
        var run = () => Run($"""
            Private Declare Sub NativeCall Lib "{library}" ()
            Private Declare Function F Lib "{library}" () As Long
            On Error Resume Next
            {call}
            """);
        await run.Should().ThrowAsync<VBSubOrFunctionNotDefinedException>().WithMessage($"*Sub or Function not defined ({name})*");
    }

    [Theory(Skip = "Windows-only refusal", SkipUnless = nameof(Windows))]
    [InlineData("Sleep 1", "Sleep")]
    [InlineData("Call Sleep(1)", "Sleep")]
    [InlineData("x = GetTickCount()", "GetTickCount")]
    public async Task Windows_KeepsRefusal(string call, string name)
    {
        var run = () => Run($"""
            Private Declare Sub Sleep Lib "kernel32" (ByVal milliseconds As Long)
            Private Declare Function GetTickCount Lib "kernel32" () As Long
            On Error Resume Next
            {call}
            """);
        await run.Should().ThrowAsync<VBSubOrFunctionNotDefinedException>().WithMessage($"*Sub or Function not defined ({name})*");
    }
}
