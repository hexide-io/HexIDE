using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A Type's array handed to a parameter is the array itself, <c>Sort t.A</c> and <c>Sort t.A()</c> alike, as a plain array is. VB6 SP6, native and
/// p-code, 916 statements: docs/vb6-fidelity-oracle/a-udt-field-passed-byref.md.
/// </summary>
public class ATypesArrayAsAnArgumentTests : BaseVBTestFixture
{
    public static readonly MatrixTheoryData<string, string> Dynamic = new(
        ["a", "a()", "t.A", "t.A()", "u(1).A()", "own.A()", "Module2.other.A()", "w.Inner.A()"],
        [
            "Take {0}|0-2 9,1,2", "Call Take({0})|0-2 9,1,2", "TakeUntyped {0}|0-2 9,1,2", "TakeOptional {0}|0-2 9,1,2", "TakeMany {0}|0-2 9,1,2", "TakeMany 1, {0}|0-2 9,1,2",
            "Take x:={0}|0-2 9,1,2", "x = Total({0})|0-2 9,1,2", "PassOn {0}|0-2 9,1,2", "k.Take {0}|0-2 9,1,2", "k.TakeMany {0}|0-2 9,1,2", "o.Take {0}|0-2 9,1,2",
            "CallByName k, \"Take\", 1, {0}|0-2 9,1,2", "TakeLongs {0}|0-2 9,1,2", "TakeCopy {0}|0-2 3,1,2", "Take ({0})|0-2 3,1,2",
            "Grow {0}|0-4 3,1,2,0,8", "GrowLongs {0}|0-4 3,1,2,0,8", "o.Grow {0}|0-4 3,1,2,0,8", "Again {0}|0-4 0,0,0,0,8", "Wipe {0}|error 9",
        ]);

    [Theory]
    [MemberData(nameof(Dynamic))]
    public Task One_without_bounds(string array, string row) => Check(array, row, $"ReDim {array.Replace("()", "")}(2)");

    public static readonly MatrixTheoryData<string, string> Fixed = new(
        ["f", "f()", "t.F", "t.F()", "u(1).F()", "Module2.other.F()"],
        [
            "Take {0}|0-2 9,1,2", "TakeMany {0}|0-2 9,1,2", "o.Take {0}|0-2 9,1,2", "Wipe {0}|0-2 0,0,0",
            "Grow {0}|error 10 0-2 3,1,2", "Again {0}|error 10 0-2 3,1,2", "o.Grow {0}|error 10 0-2 3,1,2", "GrowLongs {0}|error 10 0-2 3,1,2",
        ]);

    [Theory]
    [MemberData(nameof(Fixed))]
    public Task One_with_bounds(string array, string row) => Check(array, row, "");

    // Through a parameter that shares it, the whole can be replaced by an array of its own type only.
    [Theory]
    [InlineData("a()", "Whole {0}|error 458 0-2 3,1,2")]
    [InlineData("t.A", "Whole {0}|error 458 0-2 3,1,2")]
    [InlineData("t.A()", "Whole {0}|error 458 0-2 3,1,2")]
    [InlineData("t.A()", "Plain {0}|error 458 0-2 3,1,2")]
    [InlineData("u(1).A()", "Plain {0}|error 458 0-2 3,1,2")]
    [InlineData("a", "Text {0}|error 458 0-2 3,1,2")]
    [InlineData("t.A()", "Nothingness {0}|error 458 0-2 3,1,2")]
    [InlineData("a", "Another {0}|0-1 0,4")]
    [InlineData("t.A", "Another {0}|0-1 0,4")]
    [InlineData("t.A()", "Another {0}|0-1 0,4")]
    [InlineData("a", "Hold {0}|error 13 0-2 3,1,2")]
    [InlineData("t.A()", "Hold {0}|error 13 0-2 3,1,2")]
    [InlineData("a", "LetGo {0}|error 13 0-2 3,1,2")]
    public Task A_store_of_the_whole(string array, string row) => Check(array, row, $"ReDim {array.Replace("()", "")}(2)");

    // The same through an element of a ParamArray that shares the array, and when that's handed on.
    public static readonly MatrixTheoryData<string, string> Many = new(
        ["a", "t.A", "t.A()", "Module2.other.A()"],
        [
            "Give {0}, 5|error 458 0-2 3,1,2", "Give {0}, \"ab\"|error 458 0-2 3,1,2", "Give {0}, Empty|error 458 0-2 3,1,2", "Give {0}, Array(7, 8)|error 458 0-2 3,1,2",
            "Give {0}, words|error 458 0-2 3,1,2", "Give {0}, nums|0-1 0,4", "Bind {0}, k|error 13 0-2 3,1,2", "Bind {0}, Nothing|error 13 0-2 3,1,2",
            "Hand {0}, 0|0-2 9,1,2", "Hand {0}, 1|0-4 3,1,2,0,8", "Hand {0}, 2|error 9", "Hand {0}, 3|error 458 0-2 3,1,2", "Hand {0}, 4|error 13 0-2 3,1,2",
            "Hand {0}, 5|error 458 0-2 3,1,2", "Hand {0}, 6|0-1 0,4", "Hand {0}, 7|0-4 3,1,2,0,8",
        ]);

    [Theory]
    [MemberData(nameof(Many))]
    public Task In_a_ParamArray(string array, string row) => Check(array, row, $"ReDim {array.Replace("()", "")}(2)");

    // VB6 clears one that's given an array of its type. It keeps its values here, and the program is told.
    public static readonly MatrixTheoryData<string, string> ManyFixed = new(
        ["f", "t.F()"],
        [
            "Give {0}, 5|error 458 0-2 3,1,2", "Give {0}, nums|error 13 0-2 3,1,2", "Bind {0}, k|error 13 0-2 3,1,2", "Hand {0}, 1|error 10 0-2 3,1,2",
            "Hand {0}, 2|0-2 0,0,0", "Hand {0}, 6|error 13 0-2 3,1,2", "Hand {0}, 7|error 10 0-2 3,1,2",
        ]);

    [Theory]
    [MemberData(nameof(ManyFixed))]
    public Task In_a_ParamArray_with_bounds(string array, string row) => Check(array, row, "");

    // An array that a Variant holds is the Variant's own, and anything replaces it.
    [Theory]
    [InlineData("Give v, 5", "Integer")]
    [InlineData("Give v, nums", "Long()")]
    [InlineData("Bind v, k", "Taker")]
    [InlineData("Hand v, 3", "Variant()")]
    [InlineData("Hand v, 5", "Integer")]
    public async Task In_a_ParamArray_a_Variants(string statement, string expected)
    {
        await RunModulesAndClasses(Declarations + $"Dim v As Variant, k As New Taker\nv = Array(3, 1, 2)\n{statement}\nDebug.Print TypeName(v)", [("Module2", Other)], Classes);
        AssertDebugLog([expected]);
    }

    // What was put in is the caller's own array, and of its kind: it can be resized and erased, and one As Taker still takes only a Taker.
    [Fact]
    public async Task After_it_was_replaced()
    {
        await RunModulesAndClasses(Declarations + """
            Dim a() As Long, ka() As Taker, objects(1) As Object, any_() As Object, forms_(1) As Form
            nums(1) = 4
            ReDim a(2): Give a, nums: nums(1) = 5
            ReDim Preserve a(3): Debug.Print UBound(a) & " " & a(1)
            ReDim a(2): Give a, nums: Erase a
            On Error Resume Next
            Debug.Print UBound(a)
            Debug.Print Err.Number & "": Err.Clear
            Set objects(0) = New Taker
            ReDim ka(2): Give ka, objects
            Debug.Print Err.Number & " " & UBound(ka) & " " & TypeName(ka(0))
            Set ka(1) = New Collection
            Debug.Print Err.Number & "": Err.Clear
            Set shared(0) = New Taker
            ReDim ka(2): IntoShared ka
            Debug.Print Err.Number & " " & UBound(ka) & " " & TypeName(ka(0))
            Set ka(1) = New Collection
            Debug.Print Err.Number & "": Err.Clear
            ReDim any_(2): Give any_, forms_: Set any_(0) = New Taker
            any_(0).NotThere
            Debug.Print Err.Number & ""
            """, [("Module2", Other)], Classes);
        AssertDebugLog(["3 4", "9", "0 1 Taker", "13", "0 1 Taker", "13", "438"]);
    }

    [Fact]
    public async Task A_sort()
    {
        await RunModulesAndClasses(Declarations + """
            Private Sub Sort(x As Variant)
                Dim i As Long, j As Long, t As Variant
                For i = LBound(x) To UBound(x) - 1
                    For j = i + 1 To UBound(x)
                        If x(j) < x(i) Then t = x(i): x(i) = x(j): x(j) = t
                    Next
                Next
            End Sub
            Dim t As Rec
            ReDim t.S(2)
            t.S(0) = "pear": t.S(1) = "apple": t.S(2) = "fig"
            Sort t.S()
            Debug.Print Join(t.S, ",")
            """, [("Module2", Other)], Classes);
        AssertDebugLog(["apple,fig,pear"]);
    }

    private async Task Check(string array, string row, string ready)
    {
        var (statement, expected) = (string.Format(row.Split('|')[0], array), row.Split('|')[1]);
        var name = array.Replace("()", "");
        await RunModulesAndClasses(Declarations + $"""
            Dim a() As Long, f(2) As Long, t As Rec, u(1) As Rec, w As Outer, k As New Taker, o As Object, x As Variant
            Set o = k
            {ready}
            {name}(0) = 3: {name}(1) = 1: {name}(2) = 2: nums(1) = 4
            On Error Resume Next
            {statement}
            Debug.Print IIf(Err.Number, "error " & Err.Number & " ", "") & Shown({name})
            """, [("Module2", Other)], Classes);
        AssertDebugLog([expected]);
    }

    private const string Declarations = """
        Private Type Rec
            A() As Long
            F(2) As Long
            S() As String
        End Type
        Private Type Outer
            Inner As Rec
        End Type
        Private own As Rec, nums(1) As Long, words(1) As String, shared(1) As Object
        Private Function Shown(x() As Long) As String
            On Error Resume Next
            Dim i As Long
            Shown = LBound(x) & "-" & UBound(x) & " "
            If Err.Number Then Shown = "error " & Err.Number: Exit Function
            For i = LBound(x) To UBound(x)
                Shown = Shown & IIf(i > LBound(x), ",", "") & x(i)
            Next
        End Function
        Private Sub Take(x As Variant)
            x(0) = 9
        End Sub
        Private Sub TakeUntyped(x)
            x(0) = 9
        End Sub
        Private Sub TakeOptional(Optional x As Variant)
            x(0) = 9
        End Sub
        Private Sub TakeMany(ParamArray p() As Variant)
            p(UBound(p))(0) = 9
        End Sub
        Private Sub TakeLongs(x() As Long)
            x(0) = 9
        End Sub
        Private Sub TakeCopy(ByVal x As Variant)
            x(0) = 9
        End Sub
        Private Function Total(x As Variant) As Long
            x(0) = 9
        End Function
        Private Sub PassOn(x As Variant)
            Take x
        End Sub
        Private Sub Grow(x As Variant)
            ReDim Preserve x(4)
            x(4) = 8
        End Sub
        Private Sub GrowLongs(x() As Long)
            ReDim Preserve x(4)
            x(4) = 8
        End Sub
        Private Sub Again(x As Variant)
            ReDim x(4)
            x(4) = 8
        End Sub
        Private Sub Wipe(x As Variant)
            Erase x
        End Sub
        Private Sub Whole(x As Variant)
            x = Array(7, 8)
        End Sub
        Private Sub Plain(x As Variant)
            x = 5
        End Sub
        Private Sub Text(x)
            x = "s"
        End Sub
        Private Sub Nothingness(x As Variant)
            x = Empty
        End Sub
        Private Sub Another(x As Variant)
            Dim l(1) As Long
            l(1) = 4
            x = l
        End Sub
        Private Sub Hold(x As Variant)
            Set x = New Taker
        End Sub
        Private Sub LetGo(x As Variant)
            Set x = Nothing
        End Sub
        Private Sub IntoShared(x As Variant)
            x = shared
        End Sub
        Private Sub Give(ParamArray p() As Variant)
            p(0) = p(1)
        End Sub
        Private Sub Bind(ParamArray p() As Variant)
            Set p(0) = p(1)
        End Sub
        Private Sub Hand(ParamArray p() As Variant)
            Select Case p(1)
                Case 0: Take p(0)
                Case 1: Grow p(0)
                Case 2: Wipe p(0)
                Case 3: Whole p(0)
                Case 4: Hold p(0)
                Case 5: Give p(0), 5
                Case 6: Give p(0), nums
                Case 7: Hand p(0), 1
            End Select
        End Sub

        """;

    private const string Other = """
        Public Type TheirRec
            A() As Long
            F(2) As Long
        End Type
        Public other As TheirRec
        """;

    private static readonly (string, string)[] Classes =
    [
        ("Taker", """
            Public Sub Take(x As Variant)
                x(0) = 9
            End Sub
            Public Sub TakeMany(ParamArray p() As Variant)
                p(0)(0) = 9
            End Sub
            Public Sub Grow(x As Variant)
                ReDim Preserve x(4)
                x(4) = 8
            End Sub
            """),
    ];
}
