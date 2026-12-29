namespace HexIDE.Runtime.Tests;

/// <summary>
/// What a For Each does first, measured with VB6 (#9024 and #9054): it works out where the item goes, a Variant lets go of what it holds, then comes the
/// item, and an object variable lets go once it has that. An index function, a Class_Initialize and a Class_Terminate can each change what's walked
/// in between. A Collection's next item is settled as the one before it is handed over.
/// </summary>
public class ForEachOrderTests : BaseVBTestFixture
{
    private const string Module = """
        Public All As Collection, g() As Variant, tr As String, n As Long
        Private Type T1
            V As Variant
            W(0 To 2) As Variant
            N As New Adds
        End Type
        Private Sub Say(ByVal s As String)
            tr = tr & " " & s
        End Sub
        Private Function Sh(ByVal v As Variant) As String
            If IsObject(v) Then
                If v Is Nothing Then Sh = "Nothing" Else Sh = TypeName(v)
            ElseIf IsArray(v) Then
                Sh = "array"
            Else
                Sh = "[" & v & "]"
            End If
        End Function
        Private Function Ch(ByVal i As Long) As Long
            n = n + 1
            If n <= 3 Then g(n - 1) = 100 + n
            Ch = i
        End Function
        Private Function Cc(ByVal i As Long) As Long
            n = n + 1
            If n <= 3 Then All.Add 100 + n
            Cc = i
        End Function
        Private Function Cr(ByVal i As Long) As Long
            If All.Count > 0 Then All.Remove 1
            Cr = i
        End Function
        Private Sub Three()
            ReDim g(2)
            g(0) = 1: g(1) = 2: g(2) = 3
        End Sub

        """;

    private const string Locals = "Dim w(0 To 2) As Variant, v As Variant, o As Object, held As Dies, t As T1, i As Long, made As New Adds, some(1) As New Adds\n";

    [Theory]
    // the array's own element is Empty by its turn
    [InlineData("w(0) = 1: w(1) = 2: w(2) = 3", "w(1)", "w", "[1] [] [3] 0")]
    [InlineData("w(0) = 1: w(1) = 2: w(2) = 3", "w(0)", "w", "[] [2] [3] 0")]
    [InlineData("w(0) = 1: w(1) = 2: w(2) = 3", "w(2)", "w", "[1] [2] [] 0")]
    [InlineData("w(0) = 1: w(1) = 2: w(2) = 3: v = w", "w(1)", "v", "[1] [2] [3] 0")]
    [InlineData("t.W(0) = 1: t.W(1) = 2: t.W(2) = 3", "t.W(1)", "t.W", "[1] [] [3] 0")]
    [InlineData("Set w(0) = New Plain: Set w(1) = New Plain: w(2) = 3", "w(1)", "w", "Plain [] [3] 0")]
    [InlineData("v = Array(1, 2)", "v", "v", "array 10")]
    // a Collection that only the variable held is gone before the first item
    [InlineData("Set v = New Collection: v.Add 1: v.Add 2", "v", "v", "0")]
    [InlineData("Set o = New Collection: o.Add New Collection: o.Add New Collection", "o", "o", "Collection 0")]
    // an index function that changes what's walked
    [InlineData("Three", "w(Ch(1))", "g", "[101] [102] [103] 0")]
    [InlineData("", "w(Cc(1))", "All", "[101] 0")]
    [InlineData("All.Add 5", "w(Cc(1))", "All", "[5] [101] [102] [103] 0")]
    [InlineData("All.Add 5: All.Add 6: All.Add 7", "w(Cr(1))", "All", "[6] [7] 0")]
    // As New makes its object before the loop looks for the first item, and that one adds itself
    [InlineData("", "made", "All", "Adds 0")]
    [InlineData("", "t.N", "All", "Adds 0")]
    [InlineData("", "some(1)", "All", "Adds 0")]
    // an object that adds to the Collection as it goes: a Variant's goes before the item is fetched, an object variable's after
    [InlineData("Set v = New Dies", "v", "All", "-D 0")]
    [InlineData("Set o = New Dies", "o", "All", "-D 0")]
    [InlineData("Set v = New Dies: All.Add New Plain", "v", "All", "-D Plain Plain 0")]
    [InlineData("Set w(1) = New Dies: All.Add New Plain", "w(1)", "All", "-D Plain Plain 0")]
    [InlineData("Set t.V = New Dies: All.Add New Plain", "t.V", "All", "-D Plain Plain 0")]
    [InlineData("Set o = New Dies: All.Add New Plain", "o", "All", "-D Plain 0")]
    [InlineData("Call Three: Set v = New Changes", "v", "g", "[101] [102] [3] 0")]
    // one that another variable holds as well is let go of once
    [InlineData("Call Three: Set o = New Dies: Set v = o", "v", "g", "[1] [2] [3] 0")]
    [InlineData("Call Three: Set o = New Dies: Set w(1) = o", "w(1)", "g", "[1] [2] [3] 0")]
    [InlineData("Call Three: Set w(1) = New Changes", "w(1)", "g", "[101] [102] [3] 0")]
    public async Task The_place_comes_before_the_item(string first, string variable, string walked, string expected)
    {
        var plain = variable.Replace("Ch(1)", "1").Replace("Cc(1)", "1").Replace("Cr(1)", "1");
        await RunModulesAndClasses(Module + $"Private Sub Walk()\n{Locals}On Error Resume Next\nSet All = New Collection\n{first}\ntr = \"\"\n"
            + $"For Each {variable} In {walked}\nSay Sh({plain})\nIf Len(tr) > 90 Then Exit For\nNext\nSay Err.Number\nDebug.Print Mid$(tr, 2)\nEnd Sub\nWalk", [], [
            ("Plain", "Public Id As Long"),
            ("Adds", "Private Sub Class_Initialize()\nIf All.Count < 3 Then All.Add Me\nEnd Sub"),
            ("Dies", "Private Sub Class_Terminate()\nSay_ \"-D\"\nIf All.Count < 3 Then All.Add New Plain\nEnd Sub\nPrivate Sub Say_(s As String)\ntr = tr & \" \" & s\nEnd Sub"),
            ("Changes", "Private Sub Class_Terminate()\nIf g(0) > 100 Then Exit Sub\ng(0) = g(0) + 100: g(1) = g(1) + 100\nEnd Sub"),
        ]);
        AssertDebugLog([expected]);
    }

    // VB6 crashes here. The object that Class_Terminate puts into the loop's own variable is let go of as the next item goes in.
    [Theory]
    [InlineData("a")]
    [InlineData("c")]
    public async Task An_object_put_there_while_the_variable_is_emptied_is_let_go(string walked)
    {
        await RunModulesAndClasses("Public gv As Variant, live As Long\nDim a(1) As Variant, c As New Collection\na(0) = 1: a(1) = 2: c.Add 1: c.Add 2\n"
            + $"Set gv = New Puts\nFor Each gv In {walked}\nDebug.Print gv & \" \" & live\nNext", [],
            [("Puts", "Private Sub Class_Terminate()\nSet gv = New Counts\nEnd Sub"),
             ("Counts", "Private Sub Class_Initialize()\nlive = live + 1\nEnd Sub\nPrivate Sub Class_Terminate()\nlive = live - 1\nEnd Sub")]);
        AssertDebugLog(["1 0", "2 0"]);
    }

    // The object isn't made, so nothing has started: the body once, and Next makes it again before it raises 92.
    [Theory]
    [InlineData("bad = 9", "k", "", "On Error Resume Next", "+B b +B 9")]
    [InlineData("bad = 9", "k", "bad = 0", "On Error Resume Next", "+B b +B 92")]
    [InlineData("bad = 9", "t.B", "bad = 0", "On Error Resume Next", "+B b +B 92")]
    [InlineData("bad = 9", "some(1)", "bad = 0", "On Error Resume Next", "+B b +B 92")]
    [InlineData("bad = 9", "k", "", "On Error GoTo h", "+B h9 b +B h92 0")]
    [InlineData("", "k", "bad = 9", "On Error Resume Next", "+B b b 0")]
    [InlineData("", "k", "bad = 9: Set k = Nothing", "On Error GoTo h", "+B b +B h9 0")]
    public async Task An_object_that_cannot_be_made_starts_no_loop(string first, string variable, string body, string handler, string expected)
    {
        await RunModulesAndClasses("Public tr As String, bad As Long\nPrivate Type T1\nB As New Bad\nEnd Type\nPrivate Sub Walk(c As Collection)\n"
            + $"Dim k As New Bad, some(1) As New Bad, t As T1\ntr = \"\"\n{first}\n{handler}\nFor Each {variable} In c\ntr = tr & \" b\"\n{body}\nNext\ntr = tr & \" \" & Err.Number\n"
            + "GoTo done\nh: tr = tr & \" h\" & Err.Number: bad = 0: Resume Next\ndone:\nDebug.Print Mid$(tr, 2)\nbad = 0\nEnd Sub\n"
            + $"Dim c As New Collection, e As New Collection\nc.Add New Bad: c.Add New Bad\nWalk c\nWalk e", [],
            [("Bad", "Private Sub Class_Initialize()\ntr = tr & \" +B\"\nIf bad <> 0 Then Err.Raise bad\nEnd Sub")]);
        // An empty Collection's loop that did start has no pass.
        AssertDebugLog([expected, first == "" ? "+B 0" : expected]);
    }

    [Theory]
    [InlineData("1 2", "If v = 2 Then c.Add 9", "1 2")]
    [InlineData("1", "If v = 1 Then c.Add 9", "1")]
    [InlineData("1 2", "If v = 1 Then c.Add 9", "1 2 9")]
    [InlineData("1 2 3", "If v = 1 Then c.Add 9, , , 1", "1 2 3")]
    [InlineData("1 2 3", "If v = 1 Then c.Add 9, , 2", "1 2 3")]
    [InlineData("1 2 3", "If v = 3 Then c.Add 9, , 1", "1 2 3")]
    [InlineData("1 2 3", "If v = 1 Then c.Remove 2", "1 3")]
    [InlineData("1 2 3", "If v = 1 Then c.Remove 2: c.Remove 2", "1")]
    [InlineData("1 2 3", "If v = 1 Then c.Remove 2: c.Add 9", "1 3 9")]
    [InlineData("1 2 3", "If v = 1 Then c.Remove 2: c.Add 9, , , 1", "1 3")]
    [InlineData("1 2", "If v = 1 Then c.Remove 2: c.Add 9", "1")]
    [InlineData("1 2", "If v = 2 Then c.Remove 2: c.Add 9", "1 2")]
    [InlineData("1 2 3", "If v = 2 Then c.Remove 1", "1 2 3")]
    [InlineData("1 2 3", "c.Remove 1", "1 2 3")]
    [InlineData("1 2 3", "If v = 1 Then c.Remove 1: c.Remove 1: c.Remove 1: c.Add 9", "1")]
    [InlineData("1 2", "If v = 1 Then c.Add 8 Else If v = 8 Then c.Add 9", "1 2 8")]
    [InlineData("1", "If c.Count < 5 Then c.Add c.Count + 1", "1")]
    [InlineData("1 2", "If c.Count < 5 Then c.Add c.Count + 1", "1 2 3 4 5")]
    [InlineData("1 2", "If v = 1 Then Set c = New Collection: c.Add 7", "1")]
    [InlineData("1 2", "For Each z In c: If v = 2 And z = 2 Then c.Add 9\nNext", "1 2")]
    public async Task The_next_item_of_a_Collection_is_settled_as_one_is_handed_over(string items, string body, string expected)
    {
        await Run($"Dim c As New Collection, v, z, s\n{string.Join("\n", items.Split(' ').Select(item => "c.Add " + item))}\nFor Each v In c\ns = s & \" \" & v\n{body}\n"
            + "If Len(s) > 30 Then Exit For\nNext\nDebug.Print Mid$(s, 2)");
        AssertDebugLog([expected]);
    }
}
