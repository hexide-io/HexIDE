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

    // VB6 SP6 accepts both spellings (#6601); a missing Lib raises 53 (see the #4820 oracle).
    [Theory(Skip = "Off-Windows behavior", SkipWhen = nameof(Windows))]
    [InlineData("Option Explicit", "GetCurrentProcessId")]
    [InlineData("Option Explicit", "GetCurrentProcessId()")]
    [InlineData("", "GetCurrentProcessId")]
    [InlineData("", "GetCurrentProcessId()")]
    public async Task ParameterlessFunction_MissingLibrary_IsTrappable(string option, string call)
    {
        await Run($"""
            {option}
            Private Declare Function GetCurrentProcessId Lib "hexide-nosuch.dll" () As Long
            Dim p As Long
            On Error Resume Next
            p = {call}
            Debug.Print Err.Number
            Debug.Print Err.Description
            Debug.Print p
            """);
        AssertDebugLog([new Vb6Value(53L), new Vb6Value("File not found: hexide-nosuch.dll"), new Vb6Value(0L)]);
    }

    // #6601 uses the same visibility and refusal for both forms of the expression call.
    [Theory]
    [InlineData("F", true)]
    [InlineData("F()", true)]
    [InlineData("NativeModule.F", true)]
    [InlineData("NativeModule.F()", true)]
    [InlineData("F", false)]
    public async Task ParameterlessFunction_UsesStandardModuleVisibility(string call, bool exported)
    {
        var visibility = exported ? "Public" : "Private";
        var run = () => RunModules($"""
            Option Explicit
            Dim p As Long
            p = {call}
            """, ("NativeModule", $"""{visibility} Declare Function F Lib "native.so" () As Long"""));
        if (exported)
            await run.Should().ThrowAsync<NotImplementedException>()
                .WithMessage("Calling F in native.so isn't implemented yet: HexIDE doesn't call native code (#6383)");
        else
            await run.Should().ThrowAsync<VBVariableNotDefinedException>().WithMessage("*Variable not defined (F)*");
    }

    // Exercise the separate member receiver lookup. The native call is refused before any member is read.
    [Theory]
    [InlineData("F.Member")]
    [InlineData("F().Member")]
    public async Task ParameterlessFunction_AsMemberReceiver_ReachesDeclareRefusal(string call)
    {
        var run = () => Run($"""
            Option Explicit
            Private Declare Function F Lib "native.so" () As Long
            Dim p As Long
            p = {call}
            """);
        await run.Should().ThrowAsync<NotImplementedException>()
            .WithMessage("Calling F in native.so isn't implemented yet: HexIDE doesn't call native code (#6383)");
    }

    [Fact]
    public async Task UserFunction_WithoutParentheses_IsCalled()
    {
        await Run("""
            Option Explicit
            Function F() As Long
                F = 42
            End Function
            Debug.Print F
            """);
        AssertDebugLog([new Vb6Value(42L)]);
    }

    [Fact]
    public async Task UndeclaredName_WithoutOptionExplicit_IsEmpty()
    {
        await Run("Debug.Print IsEmpty(UndeclaredName)");
        AssertDebugLog([new Vb6Value(true)]);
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
    [InlineData("native.dylib", "x = F", "F")]
    [InlineData("native.DYLIB", "NativeCall", "NativeCall")]
    [InlineData("native.DYLIB", "Call NativeCall()", "NativeCall")]
    [InlineData("native.DYLIB", "x = F()", "F")]
    [InlineData("native.DYLIB", "x = F", "F")]
    [InlineData("native.so", "NativeCall", "NativeCall")]
    [InlineData("native.so", "Call NativeCall()", "NativeCall")]
    [InlineData("native.so", "x = F()", "F")]
    [InlineData("native.so", "x = F", "F")]
    [InlineData("native.SO.6", "NativeCall", "NativeCall")]
    [InlineData("native.SO.6", "Call NativeCall()", "NativeCall")]
    [InlineData("native.SO.6", "x = F()", "F")]
    [InlineData("native.SO.6", "x = F", "F")]
    public async Task HostLibrary_RefusesNativeCalls(string library, string call, string name)
    {
        var run = () => Run($"""
            Private Declare Sub NativeCall Lib "{library}" ()
            Private Declare Function F Lib "{library}" () As Long
            On Error Resume Next
            {call}
            """);
        await run.Should().ThrowAsync<NotImplementedException>()
            .WithMessage($"Calling {name} in {library} isn't implemented yet: HexIDE doesn't call native code (#6383)");
    }

    [Theory(Skip = "Windows-only refusal", SkipUnless = nameof(Windows))]
    [InlineData("Sleep 1", "Sleep")]
    [InlineData("Call Sleep(1)", "Sleep")]
    [InlineData("x = GetTickCount()", "GetTickCount")]
    [InlineData("x = GetTickCount", "GetTickCount")]
    public async Task Windows_RefusesNativeCalls(string call, string name)
    {
        var run = () => Run($"""
            Private Declare Sub Sleep Lib "kernel32" (ByVal milliseconds As Long)
            Private Declare Function GetTickCount Lib "kernel32" () As Long
            On Error Resume Next
            {call}
            """);
        await run.Should().ThrowAsync<NotImplementedException>()
            .WithMessage($"Calling {name} in kernel32 isn't implemented yet: HexIDE doesn't call native code (#6383)");
    }

    public static TheoryData<bool, string, bool, bool> NativeCalls => new()
    {
        { false, "result = {0}()", false, false },
        { true, "result = {0}(Side(), buffer)", false, false },
        { false, "result = {0}()", true, false },
        { true, "result = {0}(Side(), buffer)", true, false },
        { false, "{0}", false, false },
        { true, "{0} Side(), buffer", false, false },
        { false, "Call {0}()", false, true },
        { true, "Call {0}(Side(), buffer)", false, true },
        { false, "result = {0}()", false, true },
        { true, "result = {0}(Side(), buffer)", false, true },
        { true, "result = NativeModule.{0}(Side(), buffer)", true, false },
        { true, "Call NativeModule.{0}(Side(), buffer)", true, false },
        { true, "NativeModule.{0} Side(), buffer", true, false },
    };

    // #7132 specifies the refusal. The host-library path is the same on Windows and for a .so on Linux.
    [Theory(Skip = "Windows-only refusal", SkipUnless = nameof(Windows))]
    [MemberData(nameof(NativeCalls))]
    public Task Windows_ResolvesNativeFunctions(bool withArguments, string call, bool fromForm, bool resumeNext) =>
        RefusesNativeFunction("kernel32", withArguments, call, fromForm, resumeNext);

    [Theory(Skip = "Off-Windows host-library refusal", SkipWhen = nameof(Windows))]
    [MemberData(nameof(NativeCalls))]
    public Task HostLibrary_ResolvesNativeFunctions(bool withArguments, string call, bool fromForm, bool resumeNext) =>
        RefusesNativeFunction("libc.so.6", withArguments, call, fromForm, resumeNext);

    private async Task RefusesNativeFunction(string library, bool withArguments, string call, bool fromForm, bool resumeNext)
    {
        var name = withArguments ? "GetTempPath" : "GetVersion";
        var parameters = withArguments ? "ByVal n As Long, ByVal buffer As String" : "";
        var declaration = $"Declare Function {name} Lib \"{library}\" ({parameters}) As Long";
        var source = $"""
            Private Function Side() As Long
                Debug.Print "argument"
                Side = 1
            End Function
            Private Sub {(fromForm ? "Form_Load" : "Main")}()
                Dim result As Long
                Dim buffer As String
                {(resumeNext ? "On Error Resume Next" : "")}
                Debug.Print "before"
                {call.Replace("{0}", name, StringComparison.Ordinal)}
                Debug.Print "after"
            End Sub
            """;

        Func<Task> run = RunCall;
        await run.Should().ThrowAsync<NotImplementedException>()
            .WithMessage($"Calling {name} in {library} isn't implemented yet: HexIDE doesn't call native code (#6383)");
        AssertDebugLog(withArguments ? [new Vb6Value("before"), new Vb6Value("argument")] : [new Vb6Value("before")]);

        async Task RunCall()
        {
            var stdLib = new MockStdLib(debug, written, dialogs, SettingsStore);
            if (!fromForm)
            {
                var interpreter = new BasicInterpreter(stdLib, context, rootEnv, $"Private {declaration}\n{source}");
                await interpreter.RunStartupSubMain();
                return;
            }

            var vb = new BasicInterpreter(stdLib, context, rootEnv, source, primaryName: "Form1",
                primaryKind: InterpreterModuleKind.Form, additionalModules: [("NativeModule", "Public " + declaration)]);
            var form = vb.NewFormInstance(vb.PrimaryModule);
            await vb.RunFormDeclarations(form);
            await vb.RunProcedure(form.ClassDef, form.ClassDef.PrePass.Procedures["Form_Load"], [], form.InstanceEnv,
                Vb6Value.NewObject(form), isEntry: true);
        }
    }

    [Fact]
    public async Task PrivateDeclare_IsNotCallableFromAnotherModule()
    {
        var run = () => RunModules("result = F(1)", ("NativeModule", "Private Declare Function F Lib \"native.so\" (ByVal n As Long) As Long"));

        await run.Should().ThrowAsync<VBSubOrFunctionNotDefinedException>().WithMessage("*Sub or Function not defined (F)*");
    }

    // #7132 includes the Alias in the refusal and preserves argument evaluation (#4869).
    [Fact]
    public async Task NativeAlias_EvaluatesNamedArgumentOnce_BeforeRefusal()
    {
        var run = () => Run("""
            Private Declare Function NativeCall Lib "native.so" Alias "OtherEntry" (ByVal n As Long) As Long
            Private Function Side() As Long
                Debug.Print "argument"
                Side = 1
            End Function
            On Error Resume Next
            x = NativeCall(n:=Side())
            Debug.Print "after"
            """);

        await run.Should().ThrowAsync<NotImplementedException>()
            .WithMessage("Calling NativeCall (Alias OtherEntry) in native.so isn't implemented yet: HexIDE doesn't call native code (#6383)");
        AssertDebugLog([new Vb6Value("argument")]);
    }
}
