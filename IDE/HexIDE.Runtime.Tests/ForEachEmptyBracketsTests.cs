using System.Linq;
using System.Threading.Tasks;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary><c>For Each x In a()</c> (#8914), beside VB6 SP6, native code and p-code alike.</summary>
public class ForEachEmptyBracketsTests : BaseVBTestFixture
{
    [Fact]
    public async Task A_declared_array_with_empty_brackets_is_the_array()
    {
        await Run("""
            Dim a(2) As Integer, q, o
            a(1) = 5
            For Each q In a()
                o = o & q
            Next
            Debug.Print o
            """);
        AssertDebugLog([new Vb6Value("050")]);
    }

    [Fact]
    public async Task A_Variant_that_holds_one_raises_9_with_empty_brackets()
    {
        await Run("""
            Dim a, q
            a = Array(1, 2)
            On Error GoTo bad
            For Each q In a()
                Debug.Print q
            Next
            Debug.Print "none"
            Exit Sub
            bad:
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(9L)]);
    }

    // Nor does VB6 ask what's in it: an object in a Variant isn't called. One in an Object is, for its default member.
    [Theory]
    [InlineData("v", "5&", "x = v()", "9")]
    [InlineData("v", "5&", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("v", "w", "x = v()", "9")]
    [InlineData("v", "w", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("v", "Nothing", "x = v()", "9")]
    [InlineData("v", "Nothing", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("v", "\"a\"", "x = v()", "9")]
    [InlineData("v", "\"a\"", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("v", "c", "x = v()", "9")]
    [InlineData("v", "c", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("v", "New K", "x = v()", "9")]
    [InlineData("v", "New K", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("v", "c", "Set x = v()", "9")]
    [InlineData("v", "c", "x = v() & \"\"", "9")]
    [InlineData("v", "c", "x = TypeName(v())", "9")]
    [InlineData("v", "c", "x = v()(1)", "9")]
    [InlineData("v", "c", "v() = 5", "9")]
    [InlineData("v", "c", "Show v()", "9")]
    [InlineData("v", "c", "If v() Is Nothing Then x = 1", "9")]
    [InlineData("v", "c", "x = v().Count", "9")]
    [InlineData("v", "c", "x = UBound(v())", "9")]
    [InlineData("ByVal v As Variant", "5&", "x = v()", "9")]
    [InlineData("ByVal v As Variant", "5&", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("ByVal v As Variant", "w", "x = v()", "9")]
    [InlineData("ByVal v As Variant", "w", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("ByVal v As Variant", "Nothing", "x = v()", "9")]
    [InlineData("ByVal v As Variant", "Nothing", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("ByVal v As Variant", "\"a\"", "x = v()", "9")]
    [InlineData("ByVal v As Variant", "\"a\"", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("ByVal v As Variant", "c", "x = v()", "9")]
    [InlineData("ByVal v As Variant", "c", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("ByVal v As Variant", "New K", "x = v()", "9")]
    [InlineData("ByVal v As Variant", "New K", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("ByVal v As Variant", "c", "Set x = v()", "9")]
    [InlineData("ByVal v As Variant", "c", "x = v() & \"\"", "9")]
    [InlineData("ByVal v As Variant", "c", "x = TypeName(v())", "9")]
    [InlineData("ByVal v As Variant", "c", "x = v()(1)", "9")]
    [InlineData("ByVal v As Variant", "c", "v() = 5", "9")]
    [InlineData("ByVal v As Variant", "c", "Show v()", "9")]
    [InlineData("ByVal v As Variant", "c", "If v() Is Nothing Then x = 1", "9")]
    [InlineData("ByVal v As Variant", "c", "x = v().Count", "9")]
    [InlineData("ByVal v As Variant", "c", "x = UBound(v())", "9")]
    [InlineData("v As Object", "c", "x = v()\nDebug.Print x", "450")]
    [InlineData("v As Object", "c", "For Each x In v()\nDebug.Print x\nNext", "450")]
    [InlineData("v As Object", "Nothing", "x = v()\nDebug.Print x", "91")]
    [InlineData("v As Object", "Nothing", "For Each x In v()\nDebug.Print x\nNext", "91")]
    [InlineData("v As Object", "New K", "x = v()\nDebug.Print x", "438")]
    [InlineData("v As Object", "New K", "For Each x In v()\nDebug.Print x\nNext", "438")]
    [InlineData("v As Object", "New D", "x = v()\nDebug.Print x", "5")]
    [InlineData("v As Object", "New D", "For Each x In v()\nDebug.Print x\nNext", "13")]
    public async Task The_brackets_never_ask_what_a_Variant_parameter_holds(string parameter, string given, string code, string expected)
    {
        await RunModulesAndClasses("Module2.T", [("Module2", $"""
            Private Sub Show(ByVal y)
            End Sub
            Private Sub S({parameter})
                Dim x
                On Error GoTo bad
            {code}
                Exit Sub
            bad:
                Debug.Print Err.Number
            End Sub
            Public Sub T()
                Dim c As New Collection, w
                c.Add 1
                c.Add 2
                S {given}
            End Sub
            """)], [("K", "Public N As Integer"), ("D", """
            Public Property Get Item()
            Attribute Item.VB_UserMemId = 0
                Item = 5
            End Property
            """)]);
        debug.Select(value => $"{value.Value}").Should().Equal(expected);
    }

    // A parameter that's a Variant is an element without an index with them, whatever it was given.
    [Theory]
    [InlineData("v", "a", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("v", "d", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("v", "w", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("v", "a", "x = UBound(v())", "9")]
    [InlineData("v", "a", "x = v()", "9")]
    [InlineData("v", "a", "x = IsArray(v())", "9")]
    [InlineData("v", "a", "x = UBound(v)\nDebug.Print x", "2")]
    [InlineData("v As Variant", "a", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("v As Variant", "d", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("v As Variant", "w", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("v As Variant", "a", "x = UBound(v())", "9")]
    [InlineData("v As Variant", "a", "x = v()", "9")]
    [InlineData("v As Variant", "a", "x = IsArray(v())", "9")]
    [InlineData("v As Variant", "a", "x = UBound(v)\nDebug.Print x", "2")]
    [InlineData("ByVal v", "a", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("ByVal v", "d", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("ByVal v", "w", "For Each x In v()\nDebug.Print x\nNext", "9")]
    [InlineData("ByVal v", "a", "x = UBound(v())", "9")]
    [InlineData("ByVal v", "a", "x = v()", "9")]
    [InlineData("ByVal v", "a", "x = IsArray(v())", "9")]
    [InlineData("ByVal v", "a", "x = UBound(v)\nDebug.Print x", "2")]
    [InlineData("v() As Integer", "a", "For Each x In v()\nk = k + 1\nNext\nDebug.Print k", "3")]
    [InlineData("v() As Integer", "a", "x = UBound(v())\nDebug.Print x", "2")]
    [InlineData("v() As Variant", "z", "x = UBound(v())\nDebug.Print x", "1")]
    [InlineData("v() As Variant", "z", "For Each x In v()\nk = k + 1\nNext\nDebug.Print k", "2")]
    public async Task A_Variant_parameter_raises_9_with_empty_brackets(string parameter, string given, string code, string expected)
    {
        await RunModules("Module2.T", ("Module2", $"""
            Private Sub S({parameter})
                Dim x, k
                On Error GoTo bad
            {code}
                Exit Sub
            bad:
                Debug.Print Err.Number
            End Sub
            Public Sub T()
                Dim a(2) As Integer, d() As Integer, w, z(1) As Variant
                ReDim d(1)
                w = Array(1, 2)
                S {given}
            End Sub
            """));
        debug.Select(value => $"{value.Value}").Should().Equal(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" As Integer()")]
    public async Task In_a_function_its_own_name_with_brackets_calls_it_again(string type)
    {
        await RunModules("""
            Dim r
            r = Module2.F()
            Debug.Print Module2.n
            """, ("Module2", $"""
            Public n As Integer
            Public Function F(){type}
                Dim x, s, a(1) As Integer
                n = n + 1
                a(0) = n
                a(1) = n * 10
                F = a
                If n > 2 Then Exit Function
                For Each x In F()
                    s = s & x & ","
                Next
                Debug.Print "brackets " & s
                s = ""
                For Each x In F
                    s = s & x & ","
                Next
                Debug.Print "bare " & s
            End Function
            """));
        AssertDebugLog([new Vb6Value("brackets 3,30,"), new Vb6Value("bare 2,20,"), new Vb6Value("brackets 2,20,"), new Vb6Value("bare 1,10,"), new Vb6Value((short)3)]);
    }

    [Fact]
    public async Task And_an_index_after_it_indexes_the_new_calls_value()
    {
        await RunModules("""
            Dim r
            r = Module2.U()
            Debug.Print r(1)
            """, ("Module2", """
            Private n As Integer
            Public Function U()
                n = n + 1
                U = Array(n, n * 10)
                If n > 2 Then Exit Function
                Debug.Print UBound(U) & "|" & n
                Debug.Print U(1) & "|" & n
            End Function
            """));
        AssertDebugLog([new Vb6Value("1|1"), new Vb6Value("1|2"), new Vb6Value("30|3"), new Vb6Value("20|3"), new Vb6Value((short)10)]);
    }

    // Each function stops at its fourth call. So the row with one number read its own value, and the ones with three called itself three times.
    [Theory]
    [InlineData("Function F()", "F = Array(n, n * 10, n * 100)", "x = F(1)\nDebug.Print x", "40,30,20")]
    [InlineData("Function F()", "F = Array(n, n * 10, n * 100)", "x = 2 + F(1) * 2\nDebug.Print x", "82,62,42")]
    [InlineData("Property Get F()", "F = Array(n, n * 10, n * 100)", "x = F(1)\nDebug.Print x", "40,30,20")]
    [InlineData("Function F()", "Set F = New Collection\nF.Add n * 5", "x = F(1)\nDebug.Print x", "20,15,10")]
    [InlineData("Function F() As Collection", "Set F = New Collection\nF.Add n * 5", "x = F(1)\nDebug.Print x", "20,15,10")]
    [InlineData("Function F()", "Set F = New Collection\nF.Add n * 5", "x = F.Item(1)\nDebug.Print x", "5")]
    // As an argument to the program's own procedures, too.
    [InlineData("Function F()", "F = Array(n, n * 10, n * 100)", "Show F(1)", "40,30,20")]
    [InlineData("Function F()", "F = Array(n, n * 10, n * 100)", "Call Show(F(1))", "40,30,20")]
    [InlineData("Function F()", "F = Array(n, n * 10, n * 100)", "x = Same(F(1))\nDebug.Print x", "40,30,20")]
    [InlineData("Function F()", "F = n * 5", "x = F()\nDebug.Print x", "20,15,10")]
    [InlineData("Function F()", "F = n * 5", "x = F\nDebug.Print x", "5")]
    [InlineData("Function F() As Long()", "Dim a(3) As Long\na(2) = n\nF = a", "x = CInt(UBound(F()))\nDebug.Print x", "3,3,3")]
    [InlineData("Function F() As Collection", "Set F = New Collection\nF.Add n * 5", "For Each x In F()\nDebug.Print x\nNext", "20,15,10")]
    [InlineData("Function F() As Collection", "Set F = New Collection\nF.Add n * 5", "For Each x In F\nDebug.Print x\nNext", "5")]
    public async Task Only_its_bare_name_is_its_value_so_far(string header, string value, string code, string expected)
    {
        await RunModules("Module2.T", ("Module2", $"""
            Private n As Integer
            Private {header}
                Dim x
                n = n + 1
            {value}
                If n > 3 Then Exit {header.Split(' ')[0]}
            {code}
            End {header.Split(' ')[0]}
            Private Sub Show(x)
                Debug.Print x
            End Sub
            Private Function Same(x)
                Same = x
            End Function
            Public Sub T()
                Dim v
                If {(value.StartsWith("Set") ? "F Is Nothing" : "IsNull(F)")} Then v = 0
            End Sub
            """));
        AssertDebugLog([.. expected.Split(',').Select(number => new Vb6Value(short.Parse(number)))]);
    }

    // Beside VB6 as well: a parameter, a dynamic one, a field of a Type, another module's, and what the loop itself changes.
    [Theory]
    [InlineData("Dim s(1) As String\ns(0) = \"p\"\ns(1) = \"q\"\nDebug.Print P(s)", "pq")]
    [InlineData("Dim d() As Long\nReDim d(1 To 3)\nd(2) = 7\nDebug.Print All(d)", "0,7,0,")]
    [InlineData("Dim e() As Long\nFor Each q In e()\nNext", "error 92")]
    [InlineData("Dim e() As Long\nFor Each q In e\nNext", "error 92")]
    [InlineData("r.V(1) = 4\nFor Each q In r.V()\no = o & q & \",\"\nNext\nDebug.Print o", "0,4,0,")]
    [InlineData("Module2.arr(1) = 6\nFor Each q In Module2.arr()\no = o & q & \",\"\nNext\nDebug.Print o", "0,6,0,")]
    [InlineData("For Each q In F()\no = o & q & \",\"\nNext\nDebug.Print o", "3,4,")]
    [InlineData("Dim u(4) As Integer\nDebug.Print \"\" & UBound(u())", "4")]
    [InlineData("Dim g(2) As Integer\nFor Each q In g()\ng(2) = 9\no = o & q\nNext\nDebug.Print o", "009")]
    [InlineData("Dim h() As Integer\nReDim h(1)\nFor Each q In h()\nErase h\nNext", "error 10")]
    [InlineData(@"Debug.Print Given(1, ""b"", 2.5)", "1,b,2.5,|1,b,2.5,")]
    [InlineData("Debug.Print Given()", "|")]
    [InlineData("Debug.Print Kept(0) & Kept(2)", "5,0,0,5,0,7,")]
    public async Task Others(string code, string expected)
    {
        await RunModules("Module2.T", ("Module2", $"""
            Private Type Rec
                V(2) As Integer
            End Type
            Private r As Rec
            Public arr(2) As Integer
            Private Function P(x() As String)
                Dim q
                For Each q In x()
                    P = P & q
                Next
            End Function
            Private Function All(x() As Long)
                Dim q
                For Each q In x()
                    All = All & q & ","
                Next
            End Function
            Private Function F()
                F = Array(3, 4)
            End Function
            Private Function Given(ParamArray args()) As String
                Dim x
                For Each x In args()
                    Given = Given & x & ","
                Next
                Given = Given & "|"
                For Each x In args
                    Given = Given & x & ","
                Next
            End Function
            Private Function Kept(ByVal n As Integer) As String
                Static s(2) As Integer
                Dim x
                s(n) = n + 5
                For Each x In s()
                    Kept = Kept & x & ","
                Next
            End Function
            Public Sub T()
                Dim q, o
                On Error GoTo bad
            {code}
                Exit Sub
            bad:
                Debug.Print "error " & Err.Number
            End Sub
            """));
        AssertDebugLog([new Vb6Value(expected)]);
    }
}
