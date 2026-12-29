namespace HexIDE.Runtime.Tests;

/// <summary>
/// When a For Each makes and lets go of objects: a variable declared As New makes one at every store that finds it Nothing, only to drop it, and an
/// item of another class leaves the variable Nothing (#9024). VB6 SP6, native and p-code alike: docs/vb6-fidelity-oracle/for-each-with-longer-names.md.
/// Each K logs <c>+K1</c> as it's made and <c>-K1</c> as it ends.
/// </summary>
public class ForEachNamesObjectTests : BaseVBTestFixture
{
    private const string Made = "|n|mn|t.N|u(1).N|na(1)|Module2.gn|";
    private const string Of = "|c|t.C|ka(1)|Module2.gc|u(1).C|";

    // `@` is the variable, and the row is the same for each of them.
    [Theory]
    [InlineData(Made, "Two", "For Each @ In col: Say \"b\" & @.Id: Next: Say \"left\" & @.Id", "+K3 -K3 b1 b2 +K4 left4")]
    [InlineData(Made, "Two", "For Each @ In col: Say \"b\": Next: Say \"left\" & @.Id", "+K3 -K3 b b +K4 left4")]
    [InlineData(Made, "", "For Each @ In col: Say \"b\": Next: Say \"left\" & @.Id", "+K1 -K1 +K2 left2")]
    [InlineData(Made, "Gap", "For Each @ In col: Say \"b\" & @.Id: Next: Say \"left\" & @.Id", "+K3 -K3 b1 +K4 b4 -K4 b2 +K5 left5")]
    [InlineData(Made, "Gap", "For Each @ In col: Say \"b\": Next: Say \"left\" & @.Id", "+K3 -K3 b b +K4 -K4 b +K5 left5")]
    [InlineData(Made, "Call Two: @.Id = 9", "For Each @ In col: Say \"b\" & @.Id: Next: Say \"left\" & @.Id", "-K9 b1 b2 +K4 left4")]
    [InlineData(Made, "Two", "For Each @ In col: Say \"b\" & @.Id: Exit For: Next: Say \"left\" & @.Id", "+K3 -K3 b1 left1")]
    [InlineData(Made, "col.Add New K: col.Add Nothing", "For Each @ In col: Say \"b\": Next", "+K2 -K2 b b +K3 -K3")]
    [InlineData(Made, "col.Add New Other: col.Add New K", "For Each @ In col: Say \"b\": Next: Say Err.Number", "+K2 -K2 b +K3 -K3 b 13")]
    [InlineData(Made, "Call Two: col.Add New Other, , 2", "For Each @ In col: Say \"b\": Next: Say Err.Number", "+K3 -K3 b 13")]
    [InlineData(Made, "Call Two: col.Add 5, , 2", "For Each @ In col: Say \"b\": Next: Say Err.Number", "+K3 -K3 b 424")]
    // Of a class: the first item that doesn't fit leaves Nothing for the body, a later one ends the loop, and one that is no object leaves what was there.
    [InlineData(Of, "Set @ = New K: col.Add New Other: col.Add New K", "For Each @ In col: Say Name(@): Next: Say Err.Number: Say Name(@)", "-K1 Nothing K2 13 Nothing")]
    [InlineData(Of, "Set @ = New K: Two: col.Add New Other, , 2", "For Each @ In col: Say Name(@): Next: Say Err.Number: Say Name(@)", "-K1 K2 13 Nothing")]
    [InlineData(Of, "Call Two: col.Add 5, , 2", "For Each @ In col: Say Name(@): Next: Say Err.Number: Say Name(@)", "K1 424 K1")]
    [InlineData(Of, "Gap", "For Each @ In col: Say Name(@): Next: Say Err.Number: Say Name(@)", "K1 Nothing K2 0 Nothing")]
    public async Task What_is_made_and_let_go(string variables, string before, string statement, string expected)
    {
        foreach (var variable in variables.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            debug.Clear();
            await RunModulesAndClasses(Declarations + "Sub Test()\nDim t As T1, u(2) As T1, n As New K, na(2) As New K, c As K, ka(2) As K\nSet col = New Collection\nOn Error Resume Next\n"
                + $"{before.Replace("@", variable)}\nsaid = \"\"\n{statement.Replace("@", variable)}\nDebug.Print Mid$(said, 2)\nsaid = \"\"\nEnd Sub\nTest", [("Module2", Module)], [("K", Class), ("Other", "Public X As Long")]);
            debug.Select(v => v.Value).Should().Equal([expected], variable);
        }
    }

    // An element of an array As Form or As CommandButton is an object too.
    [Theory]
    [InlineData("As Form")]
    [InlineData("As CommandButton")]
    [InlineData("As Control")]
    public async Task An_element_of_an_array_of_controls_or_forms(string type)
    {
        await Run($"Dim c As New Collection, a(2) {type}\nc.Add Nothing\nFor Each a(1) In c\nDebug.Print a(1) Is Nothing\nNext\nDebug.Print a(1) Is Nothing");
        AssertDebugLog([true, true]);
    }

    // The call makes the object of an As New variable, and the loop behind the parameter makes none, though an item is Nothing.
    [Theory]
    [InlineData("n", "+K3 -K3 b b b True")]
    [InlineData("mn", "+K3 -K3 b b b True")]
    [InlineData("t.N", "+K3 -K3 b b b True")]
    [InlineData("na(1)", "+K3 -K3 b b b True")]
    public async Task A_parameter_that_stands_for_one(string variable, string expected)
    {
        await RunModulesAndClasses(Declarations + "Sub Walk(p As K)\nFor Each p In col\nSay \"b\"\nNext\nSay p Is Nothing\nEnd Sub\nSub Test()\nDim t As T1, n As New K, na(2) As New K\nSet col = New Collection\n"
            + $"Gap\nsaid = \"\"\nWalk {variable}\nDebug.Print Mid$(said, 2)\nsaid = \"\"\nEnd Sub\nTest", [("Module2", Module)], [("K", Class), ("Other", "Public X As Long")]);
        AssertDebugLog([expected]);
    }

    // Nothing holds on to it.
    [Fact]
    public async Task An_item_that_was_refused_ends_with_its_Collection()
    {
        await RunModulesAndClasses(Declarations + "Sub Walk()\nDim x As Other\nOn Error Resume Next\nFor Each x In col\nNext\nSay Err.Number\nEnd Sub\nSub Test()\nSet col = New Collection\ncol.Add New K\nWalk\nSet col = Nothing\n"
            + "Debug.Print Mid$(said, 2)\nEnd Sub\nTest", [("Module2", Module)], [("K", Class), ("Other", "Public X As Long")]);
        AssertDebugLog(["+K1 13 -K1"]);
    }

    // A handler that goes on after the loop finds the variable as Resume Next leaves it.
    [Fact]
    public async Task With_a_handler()
    {
        await RunModulesAndClasses(Declarations + "Sub Test()\nDim c As K\nSet col = New Collection: Two: col.Add New Other, , 2\nOn Error GoTo h\nsaid = \"\"\nFor Each c In col\nSay Name(c)\nNext\nSay Name(c)\n"
            + "Debug.Print Mid$(said, 2)\nsaid = \"\"\nExit Sub\nh: Say Err.Number: Resume Next\nEnd Sub\nTest", [("Module2", Module)], [("K", Class), ("Other", "Public X As Long")]);
        AssertDebugLog(["K1 13 Nothing"]);
    }

    private const string Declarations = """
        Private Type T1
            N As New K
            C As K
        End Type
        Private mn As New K, col As Collection
        Private Sub Two()
            col.Add New K
            col.Add New K
        End Sub
        Private Sub Gap()
            col.Add New K
            col.Add Nothing
            col.Add New K
        End Sub
        Private Function Name(ByVal o As Object) As String
            If o Is Nothing Then Name = "Nothing" Else Name = "K" & o.Id
        End Function

        """;

    private const string Module = """
        Public gc As K, gn As New K
        Public said As String, last As Long
        Public Sub Say(ByVal x As Variant)
            said = said & " " & x
        End Sub
        """;

    private const string Class = """
        Public Id As Long
        Private Sub Class_Initialize()
            last = last + 1
            Id = last
            Say "+K" & Id
        End Sub
        Private Sub Class_Terminate()
            Say "-K" & Id
        End Sub
        """;
}
