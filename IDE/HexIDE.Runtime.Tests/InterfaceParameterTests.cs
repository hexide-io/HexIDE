using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A <c>ByRef</c> parameter declared as a class or an interface of the project, given a variable that's declared as something else (#8422). Its
/// members are the ones of the type it's declared as itself. Every expected line is VB6's own, measured on SP6 on 2026-12-24, native and p-code
/// alike.
/// </summary>
public class InterfaceParameterTests : BaseVBTestFixture
{
    private const string Foo = """
        Public Sub Draw()
        End Sub
        Public Property Get N() As Long
        End Property
        Public Property Let N(ByVal v As Long)
        End Property
        Public Property Set O(ByVal v As Object)
        End Property
        Public Property Get O() As Object
        End Property
        Public Function F(ByVal x As Long) As Long
        End Function
        Public Property Get Item(ByVal i As Long) As Long
        End Property
        Public Property Let Item(ByVal i As Long, ByVal v As Long)
        End Property

        """;

    // The same members, as IFoo's (`IFoo_Draw`) or as the class's own.
    private static string Members(string prefix, string tag, string visibility) => $"""
        {visibility} Sub {prefix}Draw()
            L "{tag}Draw" & Who
        End Sub
        {visibility} Property Get {prefix}N() As Long
            L "{tag}GetN": {prefix}N = 1
        End Property
        {visibility} Property Let {prefix}N(ByVal v As Long)
            L "{tag}LetN" & v
        End Property
        {visibility} Property Set {prefix}O(ByVal v As Object)
            L "{tag}SetO"
        End Property
        {visibility} Property Get {prefix}O() As Object
            L "{tag}GetO": Set {prefix}O = Me
        End Property
        {visibility} Function {prefix}F(ByVal x As Long) As Long
            L "{tag}F" & x: {prefix}F = x
        End Function
        {visibility} Property Get {prefix}Item(ByVal i As Long) As Long
            L "{tag}Item" & i: {prefix}Item = i
        End Property
        {visibility} Property Let {prefix}Item(ByVal i As Long, ByVal v As Long)
            L "{tag}Item" & i & "=" & v
        End Property

        """;

    private const string Header = "Implements IFoo\nPublic Who As String\n";

    /// <summary>A class with nothing but the interface's members, and one that has its own by the same names.</summary>
    private static readonly string Sq = Header + Members("IFoo_", "I.", "Private"), Impl = Sq + Members("", "own.", "Public");

    private const string Log = """
        Public Buf As String
        Public Sub L(ByVal s As String)
            Buf = Buf & IIf(Len(Buf), ", ", "") & s
        End Sub
        Public Sub Out(ByVal e As Long)
            Debug.Print Buf & " | " & e: Buf = ""
        End Sub

        """;

    private static string EveryMember(string head) => $"""
        {head}
            Dim x As Variant, q As Object
            p.Draw: Call p.Draw: x = p.N: p.N = 5: Set p.O = Nothing: Set q = p.O: x = p.F(3): p.F 4
            x = p.Item(2): p.Item(2) = 7
            With p: .Draw: .N = 6: x = .F(1): End With
            If TypeOf p Is IFoo Then L "is IFoo"
            p.N = p.N + 1
            x = p.N + p.F(p.N)
        End Sub

        """;

    private static string Logged(string tag) => string.Join(", ", new[]
    {
        "Draw", "Draw", "GetN", "LetN5", "SetO", "GetO", "F3", "F4", "Item2", "Item2=7", "Draw", "LetN6", "F1", "is IFoo", "GetN", "LetN2", "GetN", "GetN", "F1",
    }.Select(line => line == "is IFoo" ? line : tag + line));

    private static readonly string[] Arguments = ["e", "o", "i", "a(1)", "b(1)", "r1.F", "r1.G", "vE", "Module1.Al", "Typed", "Loose", "New Thing"];

    public static TheoryData<string, string> Calls()
    {
        var calls = new TheoryData<string, string>();
        foreach (var way in new[] { "R", "Opt", "Call Named", "t.T", "tl.T", "FromObject", "FromObjectByVal", "FromClass", "FromClassByVal", "FromInterface", "FromInterfaceByVal", "FromOptional" })
            foreach (var argument in Arguments)
                calls.Add(way, argument);
        return calls;
    }

    private async Task Run(string thing, string body, string procedures = "")
    {
        await RunClasses($$"""
            Private Type Rec
                F As Thing
                G As Object
            End Type
            Private vE As Thing
            Public Al As Object
            {{Log}}
            {{EveryMember("Private Sub R(p As IFoo)")}}
            {{EveryMember("Private Sub Opt(Optional p As IFoo)")}}
            {{procedures}}
            Private Sub Named(x As IFoo)
                R p:=x
            End Sub
            Private Sub FromObject(p As Object)
                R p
            End Sub
            Private Sub FromObjectByVal(ByVal p As Object)
                R p
            End Sub
            Private Sub FromClass(p As Thing)
                R p
            End Sub
            Private Sub FromClassByVal(ByVal p As Thing)
                R p
            End Sub
            Private Sub FromInterface(p As IFoo)
                R p
            End Sub
            Private Sub FromInterfaceByVal(ByVal p As IFoo)
                R p
            End Sub
            Private Sub FromOptional(Optional p As Object)
                R p
            End Sub
            Private Property Get Typed() As Thing
                Set Typed = vE
            End Property
            Private Property Get Loose() As Object
                Set Loose = vE
            End Property
            Private Function NewThing(ByVal who As String) As Thing
                Set NewThing = New Thing: NewThing.Who = who
            End Function
            Sub Main()
                Dim o As Object, e As Thing, i As IFoo, a(1) As Thing, b(1) As Object, r1 As Rec, t As New Taker, tl As Object
                Set e = New Thing: Set o = e: Set i = e: Set a(1) = e: Set b(1) = e: Set r1.F = e: Set r1.G = e: Set vE = e: Set Al = e: Set tl = t
                {{body}}
            End Sub
            Main

            """, ("IFoo", Foo), ("Thing", thing), ("Taker", EveryMember("Public Sub T(p As IFoo)")));
    }

    [Theory]
    [MemberData(nameof(Calls))]
    public async Task A_class_with_only_the_interfaces_members(string way, string argument)
    {
        await Run(Sq, WithBrackets(way, argument) + ": Out 0");

        AssertDebugLog([new Vb6Value(Logged("I.") + " | 0")]);
    }

    [Theory]
    [MemberData(nameof(Calls))]
    public async Task A_class_with_members_of_its_own_by_the_same_names(string way, string argument)
    {
        await Run(Impl, WithBrackets(way, argument) + ": Out 0");

        AssertDebugLog([new Vb6Value(Logged("I.") + " | 0")]);
    }

    private static string WithBrackets(string way, string argument) => way.StartsWith("Call ") ? $"{way}({argument})" : $"{way} {argument}";

    // The other way round: a parameter As the class, given a variable As the interface, calls the class's own.
    [Theory]
    [InlineData("i")]
    [InlineData("o")]
    [InlineData("e")]
    [InlineData("b(1)")]
    public async Task A_parameter_as_the_class_calls_its_own(string argument)
    {
        await Run(Impl, $"C {argument}: Out 0", EveryMember("Private Sub C(p As Thing)"));

        AssertDebugLog([new Vb6Value(Logged("own.") + " | 0")]);
    }

    // `then` is what the caller's variable holds after the call, and its Draw through a second one.
    public static TheoryData<string, string, string, string> After()
    {
        var rows = new TheoryData<string, string, string, string>();
        foreach (var variable in new[] { "e", "o", "i", "a(1)", "b(1)", "r1.F", "r1.G" })
        {
            rows.Add("s.Draw", variable, "I.Draw1 | 0", "Thing, I.Draw1 | 0");
            rows.Add("s.Draw: Err.Raise 5: L \"no\"", variable, "I.Draw1 | 5", "Thing, I.Draw1 | 0");
            rows.Add("s.Draw: Exit Sub: L \"no\"", variable, "I.Draw1 | 0", "Thing, I.Draw1 | 0");
            rows.Add("Set s = NewThing(\"2\"): s.Draw", variable, "I.Draw2 | 0", "Thing, I.Draw2 | 0");
            rows.Add("Set s = Nothing: L CStr(s Is Nothing)", variable, "True | 0", "Nothing | 91");
            rows.Add("TakeThing s: s.Draw", variable, "Thing1, I.Draw1 | 0", "Thing, I.Draw1 | 0");
            rows.Add("TakeObject s: s.Draw", variable, "ThingFalse, I.Draw1 | 0", "Thing, I.Draw1 | 0");
            rows.Add("TakeVariant s: s.Draw", variable, "Thing9, I.Draw1 | 0", "Thing, I.Draw1 | 0");
            rows.Add("TakePlain s: s.Draw", variable, "ThingTrue, I.Draw1 | 0", "Thing, I.Draw1 | 0");
            rows.Add("s.Draw: Depth = Depth + 1: If Depth < 3 Then Way s\n s.Draw", variable, "I.Draw1, I.Draw1, I.Draw1, I.Draw1, I.Draw1, I.Draw1 | 0", "Thing, I.Draw1 | 0");
            rows.Add("SetsIt s: s.Draw", variable, "I.Draw2, I.Draw2 | 0", "Thing, I.Draw2 | 0");
        }
        return rows;
    }

    [Theory]
    [MemberData(nameof(After))]
    public async Task What_the_call_leaves_in_the_callers_variable(string way, string variable, string during, string then)
    {
        await Run(Sq, $"""
            On Error Resume Next
                Set {variable} = NewThing("1")
                Way {variable}: Out Err.Number: Err.Clear
                If {variable} Is Nothing Then L "Nothing" Else L TypeName({variable})
                Second {variable}: Out Err.Number
            """, $"""
            Private Depth As Long
            Private Sub Way(s As IFoo)
                {way}
            End Sub
            Private Sub Second(s As IFoo)
                s.Draw
            End Sub
            Private Sub SetsIt(s As IFoo)
                Set s = NewThing("2"): s.Draw
            End Sub
            Private Sub TakeThing(q As Thing)
                L TypeName(q) & q.Who
            End Sub
            Private Sub TakeObject(q As Object)
                L TypeName(q) & (q Is Nothing)
            End Sub
            Private Sub TakeVariant(q As Variant)
                L TypeName(q) & VarType(q)
            End Sub
            Private Sub TakePlain(q)
                L TypeName(q) & IsObject(q)
            End Sub

            """);

        AssertDebugLog([new Vb6Value(during), new Vb6Value(then)]);
    }

    // What the interface doesn't have isn't reachable through it, though the object does have it.
    [Theory]
    [InlineData("e")]
    [InlineData("o")]
    public async Task A_member_the_interface_lacks_is_not_found(string argument)
    {
        var run = () => Run(Sq, $"L \"before\": X {argument}", "Private Sub X(p As IFoo)\n    p.Who = \"x\"\nEnd Sub\n");

        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage("*Method or data member not found*");
    }
}
