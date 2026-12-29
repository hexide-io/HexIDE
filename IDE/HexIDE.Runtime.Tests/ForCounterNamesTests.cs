using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A For's counter with a longer name, a Type's field, an array's element or a module's variable, and which Next ends which For. VB6 SP6, native
/// and p-code, 257 statements: docs/vb6-fidelity-oracle/for-counters-with-longer-names.md.
/// </summary>
public class ForCounterNamesTests : BaseVBTestFixture
{
    private static readonly string[] Counters =
    [
        "n", "t.N", "t.I.K", "t.I.J.L", "u(1).N", "u(1).I.K", "t.A(1)", "t.I.A(1)", "t.V", "t.I.V", "Module1.own", "Project1.Module1.own",
        "Module2.g", "Project1.g", "Project1.Module2.g", "Module2.r.N", "Project1.r.N", "Project1.Module2.r.N", "Module2.r.I.K", "Module2.r.A(1)", "Module2.r.V",
        "Module2.ga(1)", "Project1.ga(1)", "Project1.Module2.ga(1)", "Module2.gu(1).N", "Project1.Module2.gu(1).N", "Module2.gv",
    ];

    public static readonly MatrixTheoryData<string, string> Loops = new(Counters,
    [
        "For {0} = 1 To 3: Say {0}: Next|1 2 3 4",
        "For {0} = 1 To 3: Say {0}: Next {0}|1 2 3 4",
        "For {0} = 3 To 1 Step -1: Next {0}|0",
        "For {0} = 1 To 6 Step 2: Say {0}: Next|1 3 5 7",
        "For j = 1 To 2: For {0} = 1 To 2: Say j & {0}: Next {0}, j|11 12 21 22 3",
        "For {0} = 1 To 2: For j = 1 To 2: Say {0} & j: Next j, {0}|11 12 21 22 3",
    ]);

    [Theory]
    [MemberData(nameof(Loops))]
    public async Task How_it_counts(string counter, string row)
    {
        var (statement, expected) = (string.Format(row.Split('|')[0], counter), row.Split('|')[1]);
        await RunModules(Declarations + $"{Locals}\n{statement}\nSay {counter}\nDebug.Print Mid$(said, 2)", ("Module2", Other));
        AssertDebugLog([expected]);
    }

    // What Next names is a declaration, a variable or a Type's field, and neither what stands in front of it nor its index matters.
    [Theory]
    [InlineData("Module2.g", "g")]
    [InlineData("g", "Module2.g")]
    [InlineData("Module2.g", "Project1.g")]
    [InlineData("Project1.Module2.g", "Module2.g")]
    [InlineData("Module2.h", "Project1.h")]
    [InlineData("t.N", "tt.N")]
    [InlineData("t.N", "T.n")]
    [InlineData("t.N", "u(1).N")]
    [InlineData("u(1).N", "u(2).N")]
    [InlineData("u(1).N", "t.N")]
    [InlineData("t.I.K", "i2.K")]
    [InlineData("t.I.K", "u(1).I.K")]
    [InlineData("t.A(1)", "t.A(2)")]
    [InlineData("t.A(1)", "tt.A(1)")]
    [InlineData("Module2.r.N", "r.N")]
    [InlineData("r.N", "Module2.r.N")]
    [InlineData("Module2.ga(1)", "ga(1)")]
    [InlineData("Module2.ga(1)", "Module2.ga(2)")]
    [InlineData("Module2.gu(1).N", "gu(1).N")]
    public async Task Which_Next_ends_it(string counter, string next)
    {
        await RunModules(Declarations + $"{Locals}\nFor {counter} = 1 To 2\nNext {next}\nDebug.Print CStr({counter})", ("Module2", Other));
        AssertDebugLog(["3"]);
    }

    [Theory]
    [InlineData("For Module2.g = 1 To 2: Next h", "Invalid Next control variable reference")]
    [InlineData("For Module2.h = 1 To 2: Next h", "Invalid Next control variable reference")]
    [InlineData("For h = 1 To 2: Next Module2.h", "Invalid Next control variable reference")]
    [InlineData("For h = 1 To 2: Next Project1.h", "Invalid Next control variable reference")]
    [InlineData("For t.N = 1 To 2: Next t.M", "Invalid Next control variable reference")]
    [InlineData("For t.N = 1 To 2: Next N", "Invalid Next control variable reference")]
    [InlineData("For t.N = 1 To 2: Next j", "Invalid Next control variable reference")]
    [InlineData("For t.N = 1 To 2: Next t", "Invalid Next control variable reference")]
    [InlineData("For t.N = 1 To 2: Next b.N", "Invalid Next control variable reference")]
    [InlineData("For t.N = 1 To 2: Next zz.N", "Invalid Next control variable reference")]
    [InlineData("For t.N = 1 To 2: Next t.A(1)", "Invalid Next control variable reference")]
    [InlineData("For n = 1 To 2: Next t.N", "Invalid Next control variable reference")]
    [InlineData("For n = 1 To 2: Next u(1)", "Invalid Next control variable reference")]
    [InlineData("For t.I.K = 1 To 2: Next t.I.K2", "Invalid Next control variable reference")]
    [InlineData("For t.I.K = 1 To 2: Next b.K", "Invalid Next control variable reference")]
    [InlineData("For t.A(1) = 1 To 2: Next t.I.A(1)", "Invalid Next control variable reference")]
    [InlineData("For t.N = 1 To 2: For j = 1 To 2: Next t.N, j", "Invalid Next control variable reference")]
    [InlineData("With t: For .N = 1 To 2: Next N: End With", "Invalid Next control variable reference")]
    [InlineData("With t: For n = 1 To 2: Next .N: End With", "Invalid Next control variable reference")]
    [InlineData("For t.I.K = 1 To 2: Next t.K", "Method or data member not found")]
    [InlineData("For t.N = 1 To 2: Next t.Zz", "Method or data member not found")]
    [InlineData("For Module2.nope = 1 To 2: Next", "Method or data member not found")]
    [InlineData("For t.N = 1 To 2: For t.N = 1 To 2: Next: Exit For: Next", "For control variable already in use")]
    [InlineData("For t.N = 1 To 2: For tt.N = 1 To 2: Next: Exit For: Next", "For control variable already in use")]
    [InlineData("For u(1).N = 1 To 2: For u(2).N = 1 To 2: Next: Exit For: Next", "For control variable already in use")]
    [InlineData("For t.A(1) = 1 To 2: For t.A(2) = 1 To 2: Next: Exit For: Next", "For control variable already in use")]
    [InlineData("For Module2.ga(1) = 1 To 2: For ga(2) = 1 To 2: Next: Exit For: Next", "For control variable already in use")]
    [InlineData("For g = 1 To 2: For Module2.g = 1 To 2: Next: Exit For: Next", "For control variable already in use")]
    [InlineData("For Module2.gs = 1 To 2: Next", "Type mismatch")]
    [InlineData("For Module2.gb = 1 To 2: Next", "Type mismatch")]
    [InlineData("For Module2.go = 1 To 2: Next", "Type mismatch")]
    [InlineData("For Module2.r = 1 To 2: Next", "Type mismatch")]
    [InlineData("For t.S = 1 To 2: Next", "Type mismatch")]
    [InlineData("For t.F = 1 To 2: Next", "Type mismatch")]
    [InlineData("For t.O = 1 To 2: Next", "Type mismatch")]
    [InlineData("For t.A = 1 To 2: Next", "Type mismatch")]
    [InlineData("For t.I = 1 To 2: Next", "Type mismatch")]
    [InlineData("For Module2.Five = 1 To 2: Next", "Variable required - can't assign to this expression")]
    [InlineData("For Module2.Fn = 1 To 2: Next", "Variable required - can't assign to this expression")]
    [InlineData("For Module2.Fn(1) = 1 To 2: Next", "Variable required - can't assign to this expression")]
    [InlineData("For Module2.Pr = 1 To 2: Next", "Variable required - can't assign to this expression")]
    [InlineData("For c.Count = 1 To 2: Next", "Variable required - can't assign to this expression")]
    [InlineData("For v.N = 1 To 2: Next", "Variable required - can't assign to this expression")]
    [InlineData("For t.V(1) = 1 To 2: Next", "Variable required - can't assign to this expression")]
    [InlineData("For Module2.gv(1) = 1 To 2: Next", "Variable required - can't assign to this expression")]
    [InlineData("For Module2.g% = 1 To 2: Next", "Type-declaration character does not match declared data type")]
    [InlineData("For t.N% = 1 To 2: Next", "Type-declaration character does not match declared data type")]
    public async Task What_doesnt_compile(string statement, string message)
    {
        var run = () => RunModules(Declarations + $"{Locals}\n{statement}", ("Module2", Other));
        await run.Should().ThrowAsync<VBCompileErrorException>().WithMessage($"*{message}*");
    }

    [Theory]
    [InlineData("With t: For j = 1 To 2: For .N = 1 To 2: Say j & .N: Next .N, j: End With", "11 12 21 22")]
    [InlineData("With t: For .N = 1 To 2: For .M = 1 To 2: Say .N & .M: Next .M, .N: End With", "11 12 21 22")]
    [InlineData("With t: For .I.K = 1 To 2: For .A(1) = 1 To 2: Say .I.K & .A(1): Next .A(1), .I.K: End With", "11 12 21 22")]
    [InlineData("With t: For .N = 1 To 2: Say .N: Next t.N: End With", "1 2")]
    [InlineData("With t: For t.N = 1 To 2: Say .N: Next .N: End With", "1 2")]
    [InlineData("For t.N = 1 To 2: For tt.I.K = 1 To 2: Say t.N & tt.I.K: Next tt.I.K, t.N", "11 12 21 22")]
    [InlineData("For u(1).N = 1 To 2: For t.A(1) = 1 To 2: Say u(1).N & t.A(1): Next t.A(1), u(1).N", "11 12 21 22")]
    [InlineData("For t.N = 1 To 2: For t.M = 1 To 2: Say t.N & t.M: Next: Next", "11 12 21 22")]
    [InlineData("Module2.gv = Array(5): For Module2.gv = 1 To 2: Say gv: Next", "1 2")]
    [InlineData("t.V = Array(5): For t.V = 1 To 2: Say t.V: Next", "1 2")]
    [InlineData("For Module2.g& = 1 To 2: Say g: Next Module2.g&", "1 2")]
    [InlineData("For t.N& = 1 To 2: Say t.N: Next t.N&", "1 2")]
    [InlineData("For t.A&(1) = 1 To 2: Say t.A(1): Next", "1 2")]
    [InlineData("For t.I.K& = 1 To 2: Say t.I.K: Next", "1 2")]
    [InlineData("For t.N = t.N To t.N + 2: Say t.N: Next", "0 1 2")]
    [InlineData("On Error Resume Next: For Module2.ga(9) = 1 To 2: Say 0: Exit For: Next: Say Err.Number", "0 9")]
    public async Task Together(string statement, string expected)
    {
        await RunModules(Declarations + $"{Locals}\n{statement}\nDebug.Print Mid$(said, 2)", ("Module2", Other));
        AssertDebugLog([expected]);
    }

    // A ParamArray's element counts in the caller's variable, as VB6's native code has it (#8374). Its p-code crashes there.
    [Theory]
    [InlineData("Count n", "Long 1 Long 2 Long 3 0 4")]
    [InlineData("Count d", "Double 1 Double 2 Double 3 0 4")]
    [InlineData("Count t.N", "Long 1 Long 2 Long 3 0 4")]
    [InlineData("Count Module2.ga(1)", "Long 1 Long 2 Long 3 0 4")]
    [InlineData("Count 5", "Integer 1 Integer 2 Integer 3 0 4")]
    [InlineData("Count text", "String 92 ")]
    [InlineData("Count yes", "Boolean False 92 False")]
    [InlineData("Count c", "Collection 92")]
    [InlineData("Count longs", "Long() 92")]
    [InlineData("CountFar small", "0 92 0")]
    [InlineData("CountFar n", "1 20001 0 40001")]
    // Handed on through another ParamArray, and another, it's still the caller's variable. A Boolean's loop ran for ever there.
    [InlineData("Twice n", "Long 1 Long 2 Long 3 0 4")]
    [InlineData("Twice small", "Integer 1 Integer 2 Integer 3 0 4")]
    [InlineData("Twice t.N", "Long 1 Long 2 Long 3 0 4")]
    [InlineData("Twice text", "String 92 ")]
    [InlineData("Twice yes", "Boolean False 92 False")]
    [InlineData("Twice c", "Collection 92")]
    [InlineData("Thrice n", "Long 1 Long 2 Long 3 0 4")]
    [InlineData("Thrice yes", "Boolean False 92 False")]
    public async Task An_argument_of_a_ParamArray(string call, string expected)
    {
        await RunModules(Declarations + """
            Private Sub Count(ParamArray p() As Variant)
                On Error Resume Next
                For p(0) = 1 To 3
                    Say TypeName(p(0))
                    If Not IsObject(p(0)) And Not IsArray(p(0)) Then If p(0) <> "" Then Say p(0)
                Next p(0)
                Say Err.Number
                If Not IsObject(p(0)) And Not IsArray(p(0)) Then Say p(0)
            End Sub
            Private Sub Twice(ParamArray p() As Variant)
                Count p(0)
            End Sub
            Private Sub Thrice(ParamArray p() As Variant)
                Twice p(0)
            End Sub
            Private Sub CountFar(ParamArray p() As Variant)
                On Error Resume Next
                For p(0) = 1 To 40000 Step 20000
                    Say p(0)
                Next
                Say Err.Number
                Say p(0)
            End Sub

            """ + $"{Locals}, d As Double, text As String, yes As Boolean, longs(1) As Long, small As Integer\n{call}\nDebug.Print Mid$(said, 2)", ("Module2", Other));
        AssertDebugLog([expected]);
    }

    private const string Declarations = """
        Private own As Long, said As String
        Private Sub Say(ByVal x As Variant)
            said = said & " " & x
        End Sub

        """;

    private const string Locals = "Dim n As Long, j As Long, h As Long, t As T1, tt As T1, u(3) As T1, i2 As T2, b As Other, v As Variant, c As New Collection";

    private const string Other = """
        Public Type T3
            L As Long
        End Type
        Public Type T2
            K As Long
            K2 As Long
            J As T3
            A(3) As Long
            V As Variant
        End Type
        Public Type T1
            N As Long
            M As Long
            I As T2
            A(3) As Long
            V As Variant
            S As String
            O As Object
            F As String * 3
        End Type
        Public Type Other
            N As Long
            K As Long
        End Type
        Public g As Long, h As Long, ga(3) As Long, r As T1, gu(3) As T1, gv As Variant, gs As String, gb As Boolean, go As Object
        Public Const Five As Long = 5
        Public Function Fn(Optional ByVal i As Long) As Long
        End Function
        Public Property Get Pr() As Long
        End Property
        """;
}
