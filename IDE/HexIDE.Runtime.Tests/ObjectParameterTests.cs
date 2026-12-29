using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A parameter declared as an object, given something that isn't one: 424, before the procedure runs. Measured in VB6 SP6, native
/// code and p-code alike (#8155): <c>a-typed-parameter-given-a-value-of-another-type.md</c>.
/// </summary>
public class ObjectParameterTests : BaseVBTestFixture
{
    private Task Ran(string body) => RunClasses("""
        Function FV(ByVal x)
        FV = x
        End Function
        Sub BO(ByVal a As Object)
        Debug.Print "in " & (a Is Nothing)
        End Sub
        Sub RO(a As Object)
        Debug.Print "in " & (a Is Nothing)
        End Sub
        Sub BK(ByVal a As Impl)
        Debug.Print "in " & (a Is Nothing)
        End Sub
        Sub RK(a As Impl)
        Debug.Print "in " & (a Is Nothing)
        End Sub
        Sub BC(ByVal a As Collection)
        Debug.Print "in " & (a Is Nothing)
        End Sub
        Sub P()
        Dim v, c As New Collection
        On Error Resume Next
        c.Add 5

        """ + body + """

        If Err.Number Then Debug.Print "err " & Err.Number
        End Sub
        P
        """, ("Impl", "Public X"));

    [Theory]
    [InlineData("v = 5")]
    [InlineData("v = \"x\"")]
    [InlineData("v = Empty")]
    [InlineData("v = Null")]
    [InlineData("v = Array(1)")]
    public async Task A_value_that_is_no_object_is_424_before_it_runs(string given)
    {
        string[] calls = ["BO v", "RO (v)", "BK v", "RK (v)", "BO FV(v)", "RO FV(v)", "RK FV(v)", "BO c(1)", "RO c(1)", "RK c(1)"];
        await Ran(given + "\n" + string.Concat(calls.Select(call => $"Err.Clear\n{call}\nDebug.Print Err.Number\n")) + "Err.Clear");

        AssertDebugLog([.. calls.Select(_ => new Vb6Value(424L))]);
    }

    [Theory]
    [InlineData("Set v = Nothing\nBO v", "in True")]
    [InlineData("Set v = Nothing\nBK v", "in True")]
    [InlineData("Set v = Nothing\nRO (v)", "err 91")]
    [InlineData("Set v = Nothing\nRK (v)", "err 91")]
    [InlineData("Set v = New Impl\nBK v", "in False")]
    [InlineData("BC c", "in False")]
    public async Task Nothing_and_an_object_are_not(string body, string printed)
    {
        await Ran(body);

        AssertDebugLog([new Vb6Value(printed)]);
    }

    // Through an object variable an Empty given by value is Nothing, and one in a variable is 13 (measured, #8155).
    [Theory]
    [InlineData("l.RO (v)", "in True")]
    [InlineData("l.BO (v)", "in True")]
    [InlineData("l.Q = v", "in True")]
    [InlineData("l.RO v", "err 13")]
    [InlineData("l.BO v", "err 13")]
    [InlineData("l.BK v", "err 13")]
    [InlineData("CallByName l, \"BO\", VbMethod, v", "err 13")]
    [InlineData("h.BO v", "err 424")]
    public async Task An_Empty_is_Nothing_only_late_and_by_value(string call, string printed)
    {
        await RunClasses($"Dim v, h As New Taker, l As Object\nSet l = h\nOn Error Resume Next\n{call}\nIf Err.Number Then Debug.Print \"err \" & Err.Number", ("Impl", "Public X"),
            ("Taker", """
                Public Sub BO(ByVal a As Object)
                Debug.Print "in " & (a Is Nothing)
                End Sub
                Public Sub RO(a As Object)
                Debug.Print "in " & (a Is Nothing)
                End Sub
                Public Sub BK(ByVal a As Impl)
                Debug.Print "in " & (a Is Nothing)
                End Sub
                Public Property Let Q(ByVal a As Object)
                Debug.Print "in " & (a Is Nothing)
                End Property
                """));

        AssertDebugLog([new Vb6Value(printed)]);
    }
}
