namespace HexIDE.Runtime.Tests;

/// <summary>
/// A class's <c>Me</c> given to a ByRef parameter (#8106). <c>Me</c> isn't a variable, so a procedure that sets its parameter leaves it
/// alone, and the object still goes once: VB6 SP6, native and p-code, in docs/vb6-fidelity-oracle/a-control-given-to-a-byref-parameter.md.
/// </summary>
public class MeAsAByRefArgumentTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("Dim x As New C\nx.N = 3\nx.Go 1\nDebug.Print \"after\"\nSet x = Nothing", "in Nothing", "C33", "after", "gone 3")]
    [InlineData("Dim x As New C\nx.N = 3\nx.Go 2\nDebug.Print \"after\"\nSet x = Nothing", "in Nothing", "C33", "after", "gone 3")]
    [InlineData("Dim x As New C\nx.N = 3\nx.Go 3\nDebug.Print \"after\"\nSet x = Nothing", "in 9", "gone 9", "C33", "after", "gone 3")]
    [InlineData("Dim x As New C\nx.N = 3\nx.Go 4\nDebug.Print \"after\"\nSet x = Nothing", "look 3", "C33", "after", "gone 3")]
    // A procedure that ends in an error lets go of its copy too.
    [InlineData("On Error Resume Next\nDim x As New C\nx.N = 3\nx.Go 5\nDebug.Print \"err \" & Err.Number\nSet x = Nothing\nDebug.Print \"end\"", "look C", "err 5", "gone 3", "end")]
    [InlineData("On Error Resume Next\nDim x As New C\nx.N = 3\nx.Go 6\nDebug.Print \"err \" & Err.Number\nSet x = Nothing\nDebug.Print \"end\"", "err 5", "gone 3", "end")]
    // `ReDim` in its place, another object in its place, and one of another class in a parameter that's typed or isn't.
    [InlineData("Dim x As New C\nx.N = 3\nx.Go 8\nDebug.Print \"after\"\nSet x = Nothing\nDebug.Print \"end\"", "in Variant()", "C33", "after", "gone 3", "end")]
    [InlineData("Dim x As New C\nx.N = 3\nx.Go 9\nDebug.Print \"after\"\nSet x = Nothing", "leaving", "gone D", "C33", "after", "gone 3")]
    [InlineData("Dim x As New C\nx.N = 3\nx.Go 10\nDebug.Print \"after\"\nSet x = Nothing", "13 C", "gone D", "C33", "after", "gone 3")]
    [InlineData("Dim x As New C\nx.N = 3\nx.Go 11\nDebug.Print \"after\"\nSet x = Nothing", "0 D", "gone D", "C33", "after", "gone 3")]
    // Not only Me: whatever was given, and an object a Function returned.
    [InlineData("PutD 5\nDebug.Print \"back\"", "leaving", "gone D", "back")]
    [InlineData("PutDByVal 5\nDebug.Print \"back\"", "leaving", "gone D", "back")]
    [InlineData("SetTyped NewC()\nDebug.Print \"end\"", "13 C", "gone D", "gone 0", "end")]
    // From Class_Terminate, where nothing else holds the object.
    [InlineData("Dim x As New C\nx.N = 5\nSet x = Nothing", "gone 5", "look C")]
    [InlineData("Dim x As New C\nx.N = 6\nSet x = Nothing", "gone 6", "look 6")]
    [InlineData("Dim x As New C\nx.N = 7\nSet x = Nothing", "gone 7", "in Nothing")]
    public async Task The_object_stays_and_goes_once(string body, params string[] expected)
    {
        await RunClasses($"""
            Sub SetNothing(a)
            Set a = Nothing
            Debug.Print "in " & TypeName(a)
            End Sub
            Sub SetNothingC(a As C)
            Set a = Nothing
            Debug.Print "in " & TypeName(a)
            End Sub
            Sub Look(a)
            Debug.Print "look " & TypeName(a)
            End Sub
            Sub LookC(a As C)
            Debug.Print "look " & a.N
            End Sub
            Sub Other(a As C)
            Set a = New C
            a.N = 9
            Debug.Print "in " & a.N
            End Sub
            Sub Fail(a)
            Look a
            Err.Raise 5
            End Sub
            Sub ReDimIt(a)
            ReDim a(3)
            Debug.Print "in " & TypeName(a)
            End Sub
            Sub PutD(a)
            Set a = New D
            Debug.Print "leaving"
            End Sub
            Sub PutDByVal(ByVal a)
            Set a = New D
            Debug.Print "leaving"
            End Sub
            Sub SetTyped(a As C)
            Dim o As Object
            On Error Resume Next
            Set o = New D
            Set a = o
            Debug.Print Err.Number & " " & TypeName(a)
            End Sub
            Sub SetUntyped(a)
            Dim o As Object
            On Error Resume Next
            Set o = New D
            Set a = o
            Debug.Print Err.Number & " " & TypeName(a)
            End Sub
            Function NewC() As C
            Set NewC = New C
            End Function
            Sub SetAndFail(a)
            Set a = Nothing
            Err.Raise 5
            End Sub
            Sub Main()
            {body}
            End Sub
            Main
            """, ("C", """
            Public N As Long
            Public Sub Go(ByVal how As Long)
            Select Case how
            Case 1: SetNothing Me
            Case 2: SetNothingC Me
            Case 3: Other Me
            Case 4: LookC Me
            Case 5: Fail Me
            Case 6: SetAndFail Me
            Case 8: ReDimIt Me
            Case 9: PutD Me
            Case 10: SetTyped Me
            Case 11: SetUntyped Me
            End Select
            Debug.Print TypeName(Me) & Me.N & N
            End Sub
            Private Sub Class_Terminate()
            Debug.Print "gone " & N
            If N = 5 Then Look Me
            If N = 6 Then LookC Me
            If N = 7 Then SetNothing Me
            End Sub
            """), ("D", "Private Sub Class_Terminate()\nDebug.Print \"gone D\"\nEnd Sub\n"));

        debug.Select(v => v.Value).Should().Equal(expected);
    }

    // ReDim lets go of what the variable held, an object or an array of them, unless it fails and leaves it (measured, #8106).
    [Theory]
    [InlineData("Dim v\nSet v = New C\nReDim v(2)", "gone", "Variant()0")]
    [InlineData("Dim v\nSet v = New C\nReDim v(2) As Long", "gone", "Long()0")]
    [InlineData("Dim v\nSet v = New C\nReDim v(5 To 2)", "gone", "Empty7")]
    [InlineData("Dim v\nSet v = New C\nReDim v(-1)", "C9", "gone")]
    [InlineData("Dim v\nSet v = New C\nReDim Preserve v(2)", "C13", "gone")]
    [InlineData("Dim b() As C, v\nReDim b(1)\nSet b(0) = New C\nReDim b(1)", "gone", "Empty0")]
    [InlineData("Dim b() As C, v\nReDim b(1)\nSet b(1) = New C\nReDim Preserve b(0)", "gone", "Empty0")]
    [InlineData("Dim b(), v\nReDim b(1)\nSet b(0) = New C\nReDim b(1)", "gone", "Empty0")]
    public async Task ReDim_lets_go_of_what_the_variable_held(string body, params string[] expected)
    {
        await RunClasses($"Sub Main()\nOn Error Resume Next\n{body}\nDebug.Print TypeName(v) & Err.Number\nEnd Sub\nMain",
            ("C", "Private Sub Class_Terminate()\nDebug.Print \"gone\"\nEnd Sub\n"));

        debug.Select(v => v.Value).Should().Equal(expected);
    }

    // An array's objects go in the order they're held in, the first subscript turning fastest, all before the next statement.
    [Theory]
    [InlineData("Dim b() As C\nReDim b(1)\nSet b(0) = Made(1)\nSet b(1) = Made(2)\nReDim b(5)", 2)]
    [InlineData("Dim b()\nReDim b(1)\nSet b(0) = Made(1)\nSet b(1) = Made(2)\nReDim b(5)", 2)]
    [InlineData("Dim b\nReDim b(1)\nSet b(0) = Made(1)\nSet b(1) = Made(2)\nReDim b(5)", 2)]
    [InlineData("Dim t As T1\nReDim t.b(1)\nSet t.b(0) = Made(1)\nSet t.b(1) = Made(2)\nReDim t.b(3)", 2)]
    [InlineData("Dim b() As C\nReDim b(1, 1)\nSet b(0, 0) = Made(1)\nSet b(1, 0) = Made(2)\nSet b(0, 1) = Made(3)\nSet b(1, 1) = Made(4)\nReDim b(2, 2)", 4)]
    [InlineData("Dim b() As C\nReDim b(1)\nSet b(0) = Made(1)\nSet b(1) = Made(2)\nOn Error Resume Next\nReDim b(5 To 2)", 2)]
    public async Task An_arrays_objects_go_in_order_at_the_ReDim(string body, int objects)
    {
        await RunClasses($"Private Type T1\nb() As C\nEnd Type\nFunction Made(ByVal n As Long) As C\nSet Made = New C\nMade.N = n\nEnd Function\nSub Main()\n{body}\nDebug.Print \"next\"\nEnd Sub\nMain",
            ("C", "Public N As Long\nPrivate Sub Class_Terminate()\nDebug.Print \"gone \" & N\nEnd Sub\n"));

        debug.Select(v => v.Value).Should().Equal([.. Enumerable.Range(1, objects).Select(n => $"gone {n}"), "next"]);
    }

    // A Class_Terminate that reads the array finds it as it was.
    [Fact]
    public async Task The_array_is_replaced_once_its_objects_have_gone()
    {
        await RunClasses("Public G() As C\nSub Main()\nReDim G(1)\nSet G(0) = New C\nReDim G(5)\nDebug.Print UBound(G)\nEnd Sub\nMain",
            ("C", "Private Sub Class_Terminate()\nDebug.Print \"in \" & UBound(G)\nEnd Sub\n"));

        debug.Select(v => v.Value).Should().Equal("in 1", 5L);
    }
}
