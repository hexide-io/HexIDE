using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// VB6 SP6 /make, native and p-code (#6826, oracle PR #6831).
// See docs/vb6-fidelity-oracle/a-classs-private-and-friend-members-called-from-outside.md.
public class ClassMemberAccessTests : BaseVBTestFixture
{
    private const string Class1 = """
        Private Sub P()
            Debug.Print "ran P"
        End Sub

        Friend Sub F()
            Debug.Print "ran F"
        End Sub

        Private Function PF() As Long
            Debug.Print "ran PF"
            PF = 5
        End Function

        Friend Function FF() As Long
            Debug.Print "ran FF"
            FF = 6
        End Function

        Private Property Get PP() As Long
            Debug.Print "ran PP"
            PP = 7
        End Property

        Public Function ViaObjectMe() As Long
            Dim o As Object
            Set o = Me
            On Error Resume Next
            o.P
            ViaObjectMe = Err.Number
        End Function

        Public Sub CallMeP()
            Me.P
        End Sub
        """;

    private Task RunClassMember(string statements) => RunModulesAndClasses($"""
        Sub Main()
            Dim o As Object, v As Variant, c As Class1, x As Long
            Set c = New Class1
            Set o = c
            Set v = c
            On Error Resume Next
            {statements}
        End Sub
        Main
        """, [], [("Class1", Class1)]);

    [Theory]
    [InlineData("o.P")]
    [InlineData("Call o.P")]
    [InlineData("o.F")]
    [InlineData("Call o.F")]
    [InlineData("v.P")]
    [InlineData("v.F")]
    [InlineData("x = o.PF")]
    [InlineData("x = o.FF")]
    [InlineData("x = o.PP")]
    [InlineData("x = v.PF")]
    [InlineData("CallByName o, \"P\", VbMethod")]
    [InlineData("CallByName o, \"F\", VbMethod")]
    public async Task LateBoundPrivateOrFriendMember_Raises438WithoutRunning(string statement)
    {
        await RunClassMember(statement + "\nDebug.Print Err.Number");
        AssertDebugLog([new Vb6Value(438L)]);
    }

    [Fact]
    public async Task ObjectHoldingMe_PrivateMember_Raises438WithoutRunning()
    {
        await RunClassMember("Debug.Print c.ViaObjectMe");
        AssertDebugLog([new Vb6Value(438L)]);
    }

    [Theory]
    [InlineData("c.P")]
    [InlineData("Call c.P")]
    [InlineData("x = c.PF")]
    [InlineData("x = c.PP")]
    [InlineData("c.CallMeP")]
    public async Task EarlyBoundPrivateMember_IsCompileError(string statement)
    {
        Func<Task> run = () => RunClassMember(statement);
        var error = await run.Should().ThrowAsync<VBCompileErrorException>();
        error.Which.Message.ReplaceLineEndings("\n").Should().Be("Compile error:\n\nMethod or data member not found");
        AssertDebugLog([]);
    }

    [Theory]
    [InlineData("c.F")]
    [InlineData("Call c.F")]
    public async Task EarlyBoundFriendSub_Runs(string statement)
    {
        await RunClassMember(statement + "\nDebug.Print Err.Number");
        AssertDebugLog(["ran F", new Vb6Value(0L)]);
    }

    [Fact]
    public async Task EarlyBoundFriendFunction_ReturnsValue()
    {
        await RunClassMember("x = c.FF\nDebug.Print x\nDebug.Print Err.Number");
        AssertDebugLog(["ran FF", new Vb6Value(6L), new Vb6Value(0L)]);
    }

    // Round 2 of #6826's brief: a call through an interface the class implements runs, though the implementing procedure
    // is Private, as VB6's IDE writes it. Reasoned from how Implements works, not one of #6831's rows.
    private const string IFoo = """
        Public Sub Draw()
        End Sub

        Public Function Size() As Long
        End Function
        """;

    private const string Shape = """
        Implements IFoo

        Private Sub IFoo_Draw()
            Debug.Print "drew"
        End Sub

        Private Function IFoo_Size() As Long
            IFoo_Size = 9
        End Function
        """;

    private Task RunThroughInterface(string statements) => RunModulesAndClasses($"""
        Sub Main()
            Dim i As IFoo, o As Object, x As Long
            Set i = New Shape
            Set o = i
            On Error Resume Next
            {statements}
        End Sub
        Main
        """, [], [("IFoo", IFoo), ("Shape", Shape)]);

    [Theory]
    [InlineData("i.Draw")]
    [InlineData("Call i.Draw")]
    public async Task AnInterfaceCall_RunsItsPrivateImplementation(string statement)
    {
        await RunThroughInterface(statement + "\nDebug.Print Err.Number");
        AssertDebugLog(["drew", new Vb6Value(0L)]);
    }

    [Fact]
    public async Task AnInterfaceFunction_ReturnsItsPrivateImplementationsValue()
    {
        await RunThroughInterface("x = i.Size\nDebug.Print x\nDebug.Print Err.Number");
        AssertDebugLog([new Vb6Value(9L), new Vb6Value(0L)]);
    }

    [Fact]
    public async Task TheImplementingName_LateBound_Raises438()
    {
        await RunThroughInterface("o.IFoo_Draw\nDebug.Print Err.Number");
        AssertDebugLog([new Vb6Value(438L)]);
    }
}
