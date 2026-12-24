namespace HexIDE.Runtime.Tests;

/// <summary>
/// An object held by a variable that was never declared goes with the procedure, as one a <c>Dim</c> holds does (#8014). Measured on
/// vb6.exe SP6, native and p-code alike, on 2026-12-23, each log VB6's.
/// </summary>
public class UndeclaredVariableReleaseTests : BaseVBTestFixture
{
    private const string K = """
        Public Tag As String
        Private Sub Class_Terminate()
            Debug.Print "gone " & Tag
        End Sub
        Public Sub Method()
            Set u = Made("in a method")
            Debug.Print "leaving"
        End Sub
        Public Property Get Prop() As Long
            Set u = Made("in a Property")
            Prop = 3
        End Property
        """;

    private const string Source = """
        Public Event Going()
        Public Sub Fire()
            Debug.Print "fires"
            RaiseEvent Going
        End Sub
        """;

    private const string Listener = """
        Private WithEvents S As Source
        Public Sub Listen(ByVal o As Source)
            Set S = o
        End Sub
        Private Sub S_Going()
            Debug.Print "heard"
        End Sub
        """;

    private async Task Logs(string use, string procedures, string expected, string top = "")
    {
        await RunModulesAndClasses($"""
            {top}
            {use}
            Function Made(ByVal t As String) As K
                Set Made = New K
                Made.Tag = t
            End Function
            {procedures}
            """, [], [("K", K), ("Source", Source), ("Listener", Listener)]);
        debug.Select(line => line.Value?.ToString()).Should().Equal(expected.Split(','));
    }

    [Theory]
    [InlineData("Set a = Made(\"a\"): Set b = Made(\"b\")", "leaving,gone a,gone b,back")]
    [InlineData("Set u = Made(\"first\"): Set u = Made(\"second\"): Debug.Print \"replaced\": Set u = Nothing: Debug.Print \"emptied\"",
        "gone first,replaced,gone second,emptied,leaving,back")]
    [InlineData("Set u = Made(\"u\"): u = 5", "gone u,leaving,back")]
    // One object in two of them goes with the second.
    [InlineData("Set u = Made(\"u\"): Set w = u: Set u = Nothing: Debug.Print \"one gone\"", "one gone,leaving,gone u,back")]
    [InlineData("Dim v(1): Set v(0) = Made(\"v0\"): Set v(1) = Made(\"v1\"): w = v: Erase v: Debug.Print \"erased\"",
        "erased,leaving,gone v0,gone v1,back")]
    [InlineData("w = Array(Array(Made(\"deep\")), Made(\"shallow\"))", "leaving,gone deep,gone shallow,back")]
    [InlineData("Set c = New Collection: c.Add Made(\"item 1\"): c.Add Made(\"item 2\")", "leaving,gone item 1,gone item 2,back")]
    public async Task What_an_undeclared_variable_holds_goes_as_the_procedure_returns(string body, string expected)
    {
        await Logs("Use\nDebug.Print \"back\"", $"""
            Sub Use()
                {body}
                Debug.Print "leaving"
            End Sub
            """, expected);
    }

    [Theory]
    [InlineData("Early", "gone u,back")]
    [InlineData("On Error Resume Next\nFails", "gone u,back")]
    // The callee sets its caller's variable, which the caller lets go of.
    [InlineData("Passes", "callee leaving,holding set in the callee,gone set in the callee,back")]
    [InlineData("Keeps Made(\"passed\")", "callee leaving,gone passed,back")]
    [InlineData("n = Gives()", "gone in a Function,back")]
    [InlineData("Recurses 2", "1 has depth 1,gone depth 1,2 has depth 2,gone depth 2,back")]
    [InlineData("Dim o As New K\no.Tag = \"o\"\no.Method", "leaving,gone in a method,back")]
    [InlineData("Dim o As New K\nn = o.Prop", "gone in a Property,back")]
    public async Task Each_kind_of_procedure_lets_go_of_its_own(string use, string expected)
    {
        await Logs(use + "\nDebug.Print \"back\"", """
            Sub Early()
                Set u = Made("u")
                If True Then Exit Sub
                Debug.Print "not reached"
            End Sub
            Sub Fails()
                Set u = Made("u")
                Err.Raise 5
            End Sub
            Sub Takes(p)
                Set p = Made("set in the callee")
                Debug.Print "callee leaving"
            End Sub
            Sub Passes()
                Takes u
                Debug.Print "holding " & u.Tag
            End Sub
            Sub Keeps(ByVal p)
                Set q = p
                Debug.Print "callee leaving"
            End Sub
            Function Gives() As Long
                Set u = Made("in a Function")
                Gives = 5
            End Function
            Sub Recurses(ByVal n As Long)
                Set u = Made("depth " & n)
                If n > 1 Then Recurses n - 1
                Debug.Print n & " has " & u.Tag
            End Sub
            """, expected);
    }

    // DefObj gives an undeclared name a type of its own.
    [Fact]
    public async Task One_typed_by_a_DefType_goes_too() =>
        await Logs("Use\nDebug.Print \"back\"", """
            Sub Use()
                Set o1 = Made("o1")
                Debug.Print "leaving"
            End Sub
            """, "leaving,gone o1,back", top: "DefObj O");

    [Fact]
    public async Task A_listener_only_an_undeclared_variable_holds_stops_hearing() =>
        await Logs("Set src1 = New Source\nListens\nsrc1.Fire", """
            Sub Listens()
                Set l = New Listener
                l.Listen src1
                src1.Fire
                Debug.Print "leaving"
            End Sub
            """, "fires,heard,leaving,fires", top: "Public src1 As Source");
}
