using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// <c>r = x</c> where x gives an object without a default member, or Nothing: the error, and what the Variant holds afterwards (#8992). It's Empty where
/// the object came from a call, an object's member or a Collection, and keeps its value where a variable, a record's field or an array's element
/// held it. Measured on VB6 SP6, native and p-code: docs/vb6-fidelity-oracle/a-variant-after-a-failed-read.md.
/// </summary>
public class AVariantAfterAFailedReadTests : BaseVBTestFixture
{
    private const string Declarations = """
        Private Type Rec
            F As Q
            A(1) As Q
        End Type
        Private Type Outer
            T As Rec
            V As Variant
        End Type
        Private q1 As New Q, k As New Holder, c As New Collection, u As Outer, qa(1) As Q, va(1) As Variant, vq As Variant, o As Object
        Private Function MakeQ() As Q
        Set MakeQ = New Q
        End Function
        Private Function MakeV() As Variant
        Set MakeV = New Q
        End Function
        Private Function Nth() As Q
        End Function

        """;

    private const string Ready = "Set u.T.F = q1: Set u.T.A(0) = q1: Set qa(1) = q1: Set va(0) = q1: Set vq = q1: Set k.Child = q1: Set o = k: c.Add q1, \"k\": c.Add Nothing\n";

    [Theory]
    [InlineData("MakeQ()", 438)]
    [InlineData("MakeQ", 438)]
    [InlineData("MakeV()", 438)]
    [InlineData("Module1.MakeQ()", 438)]
    [InlineData("Nth", 91)]
    [InlineData("k.Child", 438)]
    [InlineData("k.Make", 438)]
    [InlineData("k.Make()", 438)]
    [InlineData("k.Make.Again", 438)]
    [InlineData("o.Child", 438)]
    [InlineData("o.Make()", 438)]
    [InlineData("c(1)", 438)]
    [InlineData("c(\"k\")", 438)]
    [InlineData("c.Item(1)", 438)]
    [InlineData("c(2)", 91)]
    [InlineData("Array(q1)(0)", 438)]
    [InlineData("IIf(True, q1, 0)", 438)]
    [InlineData("Choose(1, q1)", 438)]
    [InlineData("k.Self.Child", 438)]
    [InlineData("M2.gk.Child", 438)]
    [InlineData("M2.gc(1)", 438)]
    [InlineData("App", 438)]
    [InlineData("Screen", 438)]
    [InlineData("New Q", 438)]
    public Task It_is_Empty_after(string source, int error) => Check(source, error, "Empty");

    [Theory]
    [InlineData("q1", 438)]
    [InlineData("vq", 438)]
    [InlineData("qa(1)", 438)]
    [InlineData("qa(0)", 91)]
    [InlineData("va(0)", 438)]
    [InlineData("u.T.F", 438)]
    [InlineData("u.T.A(0)", 438)]
    [InlineData("u.T.A(1)", 91)]
    [InlineData("(q1)", 438)]
    [InlineData("(MakeQ())", 438)]
    [InlineData("CVar(q1)", 438)]
    [InlineData("M2.gq", 438)]
    [InlineData("M2.gn", 91)]
    [InlineData("M2.gr.F", 438)]
    [InlineData("M2.ga(0)", 438)]
    [InlineData("M2.gv", 438)]
    public Task It_keeps_its_value_after(string source, int error) => Check(source, error, "none");

    private async Task Check(string source, int error, string left)
    {
        await RunModulesAndClasses(Declarations + Ready + $"""
            M2.Fill
            Dim r As Variant
            r = "none"
            On Error Resume Next
            r = {source}
            Debug.Print CStr(Err.Number)
            If IsEmpty(r) Then Debug.Print "Empty" Else Debug.Print r
            """, [("M2", Other)], Classes);
        AssertDebugLog([$"{error}", left]);
    }

    [Theory]
    [InlineData("u.V", "Empty")]
    [InlineData("va(1)", "Empty")]
    [InlineData("M2.gv", "Empty")]
    [InlineData("M2.gr.V", "Empty")]
    [InlineData("M2.gx(1)", "Empty")]
    [InlineData("k.PV", "none")]
    [InlineData("n", "7")]
    [InlineData("t", "none")]
    public async Task What_else_takes_it(string target, string left)
    {
        await RunModulesAndClasses(Declarations + Ready + $"""
            Dim n As Long, t As String
            {target} = {(target == "n" ? "7" : "\"none\"")}
            On Error Resume Next
            {target} = k.Child
            Debug.Print CStr(Err.Number)
            If IsEmpty({target}) Then Debug.Print "Empty" Else Debug.Print CStr({target})
            """, [("M2", Other)], Classes);
        AssertDebugLog(["438", left]);
    }

    // What a parameter shares isn't a Variant's own place, and nothing of it may be lost: a Long, a String, an object, an array.
    [Theory]
    [InlineData("n As Long", "n = 5", "n", "5", "5")]
    [InlineData("t As String", "t = \"abc\"", "t", "abc", "abc")]
    [InlineData("h As Holder", "Set h = k", "TypeName(h)", "Holder", "Holder")]
    [InlineData("x As Object", "Set x = k", "TypeName(x)", "Holder", "Holder")]
    [InlineData("a(1) As Long", "a(0) = 5", "a(0)", "5", "5")]
    [InlineData("w As Variant", "w = \"none\"", "TypeName(w)", "Empty", "String")]
    [InlineData("b(1) As Variant", "b(0) = \"none\"", "TypeName(b(0))", "Empty", "String")]
    public async Task What_a_parameter_shares(string variable, string ready, string shown, string byRef, string inParamArray)
    {
        var name = variable[..variable.IndexOfAny([' ', '('])] + (variable.Contains('(') ? "(0)" : "");
        await RunClasses(Declarations + "Private Sub Take(v As Variant)\nOn Error Resume Next\nv = k.Child\nDebug.Print CStr(Err.Number)\nEnd Sub\n"
            + "Private Sub Fill(ParamArray v() As Variant)\nOn Error Resume Next\nv(0) = k.Child\nDebug.Print CStr(Err.Number)\nEnd Sub\n" + Ready + $"""
            Dim {variable}
            {ready}
            Fill {name}
            Debug.Print CStr({shown})
            Take {name}
            Debug.Print CStr({shown})
            """, Classes);
        AssertDebugLog(["438", inParamArray, "438", byRef]);
    }

    // Handed on from one procedure to the next, it's still what the first caller has.
    [Theory]
    [InlineData("n As Long", "n = 5", "n", "5")]
    [InlineData("t As String", "t = \"abc\"", "t", "abc")]
    [InlineData("h As Holder", "Set h = k", "TypeName(h)", "Holder")]
    [InlineData("a(1) As Long", "a(0) = 5", "a(0)", "5")]
    [InlineData("w As Variant", "w = \"none\"", "TypeName(w)", "Empty")]
    [InlineData("b(1) As Variant", "b(0) = \"none\"", "TypeName(b(0))", "Empty")]
    public async Task What_a_parameter_hands_on(string variable, string ready, string shown, string left)
    {
        var name = variable[..variable.IndexOfAny([' ', '('])] + (variable.Contains('(') ? "(0)" : "");
        var lines = new System.Text.StringBuilder(Declarations);
        lines.Append(string.Join("\n", "Private Sub Take(v As Variant)", "On Error Resume Next", "v = k.Child", "End Sub",
            "Private Sub Twice(v As Variant)", "Take v", "End Sub",
            "Private Sub FromAll(ParamArray v() As Variant)", "Take v(0)", "End Sub",
            "Private Sub FromAllTwice(ParamArray v() As Variant)", "Twice v(0)", "End Sub", "")).Append(Ready);
        foreach (var way in new[] { "Take", "Twice", "FromAll", "FromAllTwice" })
            lines.Append($"Dim {variable.Insert(variable.IndexOfAny([' ', '(']), way)}\n{Named(ready, way)}\n{way} {Named(name, way)}\nDebug.Print CStr({Named(shown, way)})\n");
        await RunClasses(lines.ToString(), Classes);
        AssertDebugLog([left, left, left, left]);

        string Named(string text, string way) => System.Text.RegularExpressions.Regex.Replace(text, $"(?<![A-Za-z\"]){name[0]}(?![A-Za-z\"])", name[0] + way);
    }

    // An array held in a Variant: its element is the caller's, however many ParamArrays it came through, and keeps its type.
    [Theory]
    [InlineData("a(1) As Long", "a(0) = 5", "Long")]
    [InlineData("a(1) As String", "a(0) = \"abc\"", "String")]
    [InlineData("a(1) As Object", "Set a(0) = k", "Holder")]
    [InlineData("a(1) As Variant", "a(0) = 5", "Empty")]
    public async Task An_element_of_an_array_in_a_Variant(string array, string ready, string left)
    {
        await RunClasses(Declarations + "Private Sub Take(v As Variant)\nOn Error Resume Next\nv = k.Child\nEnd Sub\nPrivate Sub FromAll(ParamArray p() As Variant)\nTake p(0)\nEnd Sub\n"
            + "Private Sub FromTwo(ParamArray p() As Variant)\nFromAll p(0)\nEnd Sub\n" + Ready + $"Dim {array}, v As Variant\n"
            + string.Concat(new[] { "Take", "FromAll", "FromTwo" }.Select(way => $"{ready}\nv = a\n{way} v(0)\nDebug.Print TypeName(v(0))\n")), Classes);
        AssertDebugLog([left, left, left]);
    }

    // The element of an array that the parameter shares.
    [Fact]
    public async Task An_element_of_an_array_that_a_parameter_shares()
    {
        await RunClasses(Declarations + "Private Sub Take(v As Variant)\nOn Error Resume Next\nv = k.Child\nEnd Sub\nPrivate Sub Element(v As Variant)\nTake v(0)\nEnd Sub\n" + Ready
            + "Dim a(1) As Long, b(1) As Variant\na(0) = 5: b(0) = 5\nElement a\nElement b\nDebug.Print CStr(a(0)), TypeName(b(0))", Classes);
        AssertDebugLog(["5", "Empty"]);
    }

    [Fact]
    public async Task An_index_beyond_a_ParamArrays_end()
    {
        await RunClasses(Declarations + "Private Sub Fill(ParamArray v() As Variant)\nOn Error Resume Next\nv(5) = k.Child\nDebug.Print CStr(Err.Number)\nEnd Sub\n" + Ready + "Fill 1", Classes);
        AssertDebugLog(["9"]);
    }

    [Theory]
    [InlineData("a(2) As Long", "a(1) = 5", "Long() 2 5")]
    [InlineData("a(2) As Variant", "a(1) = 5", "Variant() 2 5")]
    [InlineData("a() As Long", "ReDim a(2): a(1) = 5", "Long() 2 5")]
    [InlineData("a() As String", "ReDim a(2): a(1) = \"5\"", "String() 2 5")]
    public async Task A_parameter_that_shares_an_array(string variable, string ready, string expected)
    {
        await RunClasses(Declarations + "Private Sub Take(v As Variant)\nOn Error Resume Next\nv = k.Child\nDebug.Print CStr(Err.Number)\nEnd Sub\n" + Ready
            + $"Dim {variable}\n{ready}\nTake a\nDebug.Print TypeName(a) & \" \" & UBound(a) & \" \" & a(1)", Classes);
        AssertDebugLog(["438", expected]);
    }

    [Fact]
    public async Task A_Variants_own_array_is_gone()
    {
        await RunClasses(Declarations + "Private Sub Take(v As Variant)\nOn Error Resume Next\nv = k.Child\nEnd Sub\n" + Ready
            + "Dim v As Variant\nv = Array(1, 2)\nTake v\nDebug.Print TypeName(v)\nv = Array(1, 2)\nOn Error Resume Next\nv = k.Child\nDebug.Print TypeName(v)", Classes);
        AssertDebugLog(["Empty", "Empty"]);
    }

    // The element's own error comes instead of the read's, and it can be trapped.
    [Theory]
    [InlineData("va(9) = k.Child", "9")]
    [InlineData("da(0) = k.Child", "9")]
    [InlineData("va(\"x\") = k.Child", "13")]
    [InlineData("la(9) = k.Child", "438")]
    public async Task An_index_outside_the_array(string statement, string error)
    {
        await RunClasses(Declarations + Ready + $"""
            Dim da() As Variant, la(1) As Long
            va(0) = "none"
            On Error Resume Next
            {statement}
            Debug.Print CStr(Err.Number)
            Debug.Print va(0)
            """, Classes);
        AssertDebugLog([error, "none"]);
    }

    public static MatrixTheoryData<int, string> RaisingDefaults =>
        new([91, 438, 450, 5, 13], ["hf.F|Empty", "Made()|Empty", "cf(1)|Empty", "f|none", "fa(0)|none"]);

    // The object has a default member, whose own code fails.
    [Theory]
    [MemberData(nameof(RaisingDefaults))]
    public async Task A_default_member_that_raises(int error, string source)
    {
        await RunClasses($$"""
            Private f As New Fails, hf As New HoldsF, cf As New Collection, fa(1) As Fails
            Private Function Made() As Fails
            Set Made = f
            End Function
            Dim r As Variant
            f.N = {{error}}: Set hf.F = f: cf.Add f: Set fa(0) = f
            r = "none"
            On Error Resume Next
            r = {{source.Split('|')[0]}}
            Debug.Print CStr(Err.Number)
            If IsEmpty(r) Then Debug.Print "Empty" Else Debug.Print r
            """, ("HoldsF", "Public F As Fails"),
            ("Fails", "Public N As Long\nPublic Property Get Value() As Variant\nAttribute Value.VB_UserMemId = 0\nErr.Raise N\nEnd Property"));
        AssertDebugLog([$"{error}", source.Split('|')[1]]);
    }

    // An object in a record or in an array's element has members too, and what they give is a temporary.
    [Theory]
    [InlineData("w.H.Child", "Empty")]
    [InlineData("w.H.Make()", "Empty")]
    [InlineData("w.C(1)", "Empty")]
    [InlineData("w.Hs(0).Child", "Empty")]
    [InlineData("w.In.H.Child", "Empty")]
    [InlineData("w.Many(1).H.Child", "Empty")]
    [InlineData("wa(0).H.Child", "Empty")]
    [InlineData("ha(0).Child", "Empty")]
    [InlineData("vh(0).Child", "Empty")]
    [InlineData("w.In.F", "none")]
    [InlineData("w.Many(1).F", "none")]
    [InlineData("w.Many(1).Fs(1)", "none")]
    [InlineData("wa(0).In.F", "none")]
    public async Task An_object_in_a_record(string source, string left)
    {
        await RunClasses("""
            Private Type Inner
                H As Holder
                F As Q
                Fs(1) As Q
            End Type
            Private Type Whole
                H As Holder
                C As Collection
                Hs(1) As Holder
                In As Inner
                Many(1) As Inner
            End Type
            Dim w As Whole, wa(1) As Whole, ha(1) As Holder, vh(1) As Variant, k As New Holder, q1 As New Q, r As Variant
            Set k.Child = q1
            Set w.H = k: Set w.C = New Collection: w.C.Add q1: Set w.Hs(0) = k: Set w.In.H = k: Set w.In.F = q1
            Set w.Many(1).H = k: Set w.Many(1).F = q1: Set w.Many(1).Fs(1) = q1: Set wa(0).H = k: Set wa(0).In.F = q1: Set ha(0) = k: Set vh(0) = k
            r = "none"
            On Error Resume Next
            """ + $"\nr = {source}\n" + """
            Debug.Print CStr(Err.Number)
            If IsEmpty(r) Then Debug.Print "Empty" Else Debug.Print r
            """, Classes);
        AssertDebugLog(["438", left]);
    }

    [Fact]
    public async Task A_parameter_and_a_Functions_own_name()
    {
        await RunClasses(Declarations + "Private Sub Take(r As Variant, ByVal s As Variant)\nOn Error Resume Next\nr = k.Child\nDebug.Print CStr(IsEmpty(r))\ns = k.Child\nDebug.Print CStr(IsEmpty(s))\nEnd Sub\n"
            + "Private Function Own() As Variant\nOn Error Resume Next\nOwn = \"none\"\nOwn = k.Child\nEnd Function\n"
            + "Private Function OwnLong() As Long\nOn Error Resume Next\nOwnLong = 7\nOwnLong = k.Child\nEnd Function\n" + Ready + """
            Dim a As Variant, b As Variant, n As Long
            a = "none": b = "none"
            Take a, b
            Debug.Print CStr(IsEmpty(a)), CStr(IsEmpty(b)), CStr(IsEmpty(Own())), CStr(OwnLong())
            """, Classes);
        AssertDebugLog(["True", "True", "True", "False", "True", "7"]);
    }

    // One declared As New and not made yet is only looked at.
    [Theory]
    [InlineData("later.PV = MakeQ()")]
    [InlineData("later.PV = k.Child")]
    [InlineData("later = MakeQ()")]
    [InlineData("here.PV = MakeQ()")]
    [InlineData("M2.other.PV = MakeQ()")]
    public async Task An_object_not_made_yet(string statement)
    {
        await RunModulesAndClasses(Declarations + "Private later As New Holder\n" + Ready + $"Dim here As New Holder\nOn Error Resume Next\n{statement}\nDebug.Print CStr(Err.Number)",
            [("M2", "Public other As New Holder")], Classes);
        AssertDebugLog(["438"]);
    }

    // An object's Function keeps its object, and `M2.gv` is the other module's variable, whatever this one calls its own.
    [Fact]
    public async Task What_stays_beside_it()
    {
        await RunModulesAndClasses(Declarations + "Private gv As Variant\nPrivate Function OwnObject() As Object\nOn Error Resume Next\nSet OwnObject = k\nOwnObject = k.Child\nEnd Function\n" + Ready + """
            Debug.Print TypeName(OwnObject())
            gv = "mine"
            M2.gv = "none"
            On Error Resume Next
            M2.gv = k.Child
            Debug.Print CStr(IsEmpty(M2.gv)), CStr(gv)
            gv = k.Child
            Debug.Print CStr(IsEmpty(gv))
            """, [("M2", Other)], Classes);
        AssertDebugLog(["Holder", "True", "mine", "True"]);
    }

    [Fact]
    public async Task In_a_With()
    {
        await RunClasses(Declarations + Ready + """
            Dim r As Variant
            On Error Resume Next
            r = "none"
            With k
            r = .Child
            End With
            Debug.Print CStr(IsEmpty(r))
            r = "none"
            With u.T
            r = .F
            End With
            Debug.Print CStr(IsEmpty(r))
            """, Classes);
        AssertDebugLog(["True", "False"]);
    }

    private const string Other = """
        Public Type OtherRec
            F As Q
            V As Variant
        End Type
        Public gq As Q, gn As Q, gr As OtherRec, gk As Holder, ga(1) As Q, gv As Variant, gc As New Collection, gx(1) As Variant
        Public Sub Fill()
        Set gq = New Q: Set gr.F = New Q: Set gk = New Holder: Set gk.Child = New Q: Set ga(0) = New Q: Set gv = New Q: gc.Add New Q
        End Sub
        """;

    private static readonly (string, string)[] Classes =
    [
        ("Q", "Public N As Long\nPublic Property Get Again() As Q\nSet Again = New Q\nEnd Property"),
        ("Holder", "Public Child As Q, PV As Variant\nPublic Property Get Self() As Holder\nSet Self = Me\nEnd Property\nPublic Function Make() As Q\nSet Make = New Q\nEnd Function"),
    ];
}
