using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Regression tests for the three HIGH For…Next defects surfaced by the 2026-08-09 adversarial bug-hunt (all in
/// <c>VisitForNextStmt</c>) plus the sibling empty-body NRE in the Do loops. Every expectation is oracle-pinned
/// against real vb6.exe (see <c>docs/vb6-fidelity-oracle/resume-next-into-a-block.md</c>). Before the fix: #1 hung the IDE, #2 threw an NRE,
/// #3 threw a spurious type-mismatch.
/// </summary>
public class ForLoopFixTests : BaseVBTestFixture
{
    // #1 — a step that never lands exactly on `to`. Old code used `i != to` and hung (i = 0,3,6,9,12,15,… never == 10).
    [Fact]
    public async Task NonDividingStep_TerminatesAndLeavesCounterPastLimit()
    {
        await Run("For i = 0 To 10 Step 3\nDebug.Print i\nNext\nDebug.Print i\n");
        AssertDebugLog([new Vb6Value(0), new Vb6Value(3), new Vb6Value(6), new Vb6Value(9), new Vb6Value(12)]);
    }

    // #1 (negative) — `5 To 1 Step -2` → 5,3,1 then post-loop -1. Old `i != to` never hit 1 exactly from 5 by -2? it
    // does (5,3,1) — but the trailing unconditional body pass double-counted; the `>=` form is clean.
    [Fact]
    public async Task NegativeNonDividingStep_Terminates()
    {
        await Run("For i = 5 To 1 Step -2\nDebug.Print i\nNext\nDebug.Print i\n");
        AssertDebugLog([new Vb6Value(5), new Vb6Value(3), new Vb6Value(1), new Vb6Value(-1)]);
    }

    // #2 — empty For body (the grammar makes the block optional). Old code did `await Visit(null)` → NRE. VB6 counts
    // fine; the counter is left one past the limit (oracle: 4).
    [Fact]
    public async Task EmptyForBody_CountsWithoutError()
    {
        await Run("For i = 1 To 3\nNext\nDebug.Print i\n");
        AssertDebugLog([new Vb6Value(4)]);
    }

    // #3 — a Long limit. Old TryUnpack<int> rejected any Long and threw "from/to/step is not an integer". VB6 runs it;
    // the counter ends at 50001, typed Long (oracle: 50001|Long).
    [Fact]
    public async Task LongBound_RunsAndCounterIsLong()
    {
        await Run("For i = 1 To 50000\nNext\nDebug.Print i\n");
        AssertDebugLog([new Vb6Value(50001L)]);
    }

    // #841: measured with #839's fifth probe, M1–M3, native and p-code.
    [Theory]
    [InlineData("Long")]
    [InlineData("Variant")]
    public async Task BodyIncrement_ChangesCounterAtNext(string counterType)
    {
        await Run($"Dim i As {counterType}\nFor i = 1 To 10\nDebug.Print i\ni = i + 1\nNext\nDebug.Print i\n");
        var value = (int n) => counterType == "Long" ? new Vb6Value((long)n) : new Vb6Value(n);
        AssertDebugLog([value(1), value(3), value(5), value(7), value(9), value(11)]);
    }

    [Fact]
    public async Task BodyReset_RestartsCounterAtNext()
    {
        await Run("Dim i As Long\nDim passes As Long\nFor i = 1 To 3\nDebug.Print i\npasses = passes + 1\nIf passes = 8 Then Exit For\nIf i = 3 Then i = 0\nNext\n");
        AssertDebugLog([new Vb6Value(1L), new Vb6Value(2L), new Vb6Value(3L), new Vb6Value(1L),
            new Vb6Value(2L), new Vb6Value(3L), new Vb6Value(1L), new Vb6Value(2L)]);
    }

    /// <summary>What the counter holds at each pass, and after the loop. Each row is what vb6.exe SP6 logged as p-code (#7845);
    /// native code gives the same, but for the Single row whose body assigns 0.1, where it runs a fifth pass.</summary>
    [Theory]
    [InlineData("Integer", "x = 1 To 10", "x = x + 1", false, 0, "Integer:1 Integer:3 Integer:5 Integer:7 Integer:9 | Integer:11")]
    [InlineData("Integer", "x = 1 To 4", "If p = 3 Then x = 1", false, 0, "Integer:1 Integer:2 Integer:3 Integer:2 Integer:3 Integer:4 | Integer:5")]
    [InlineData("Integer", "x = 1 To 10", "If p = 2 Then x = 50", false, 0, "Integer:1 Integer:2 | Integer:51")]
    [InlineData("Integer", "x = 1 To 10", "x = x + 1", true, 0, "Integer:1 Integer:3 Integer:5 Integer:7 Integer:9 | Integer:11")]
    [InlineData("Long", "x = 1 To 10", "x = x + 1", false, 0, "Long:1 Long:3 Long:5 Long:7 Long:9 | Long:11")]
    [InlineData("Long", "x = 1 To 4", "If p = 3 Then x = 1", false, 0, "Long:1 Long:2 Long:3 Long:2 Long:3 Long:4 | Long:5")]
    [InlineData("Long", "x = 1 To 10", "If p = 2 Then x = 50", false, 0, "Long:1 Long:2 | Long:51")]
    [InlineData("Long", "x = 1 To 10", "x = x + 1", true, 0, "Long:1 Long:3 Long:5 Long:7 Long:9 | Long:11")]
    [InlineData("Single", "x = 1 To 10", "x = x + 1", false, 0, "Single:1 Single:3 Single:5 Single:7 Single:9 | Single:11")]
    [InlineData("Single", "x = 1 To 4", "If p = 3 Then x = 1", false, 0, "Single:1 Single:2 Single:3 Single:2 Single:3 Single:4 | Single:5")]
    [InlineData("Single", "x = 1 To 10", "If p = 2 Then x = 50", false, 0, "Single:1 Single:2 | Single:51")]
    [InlineData("Single", "x = 1 To 10", "x = x + 1", true, 0, "Single:1 Single:3 Single:5 Single:7 Single:9 | Single:11")]
    [InlineData("Double", "x = 1 To 10", "x = x + 1", false, 0, "Double:1 Double:3 Double:5 Double:7 Double:9 | Double:11")]
    [InlineData("Double", "x = 1 To 4", "If p = 3 Then x = 1", false, 0, "Double:1 Double:2 Double:3 Double:2 Double:3 Double:4 | Double:5")]
    [InlineData("Double", "x = 1 To 10", "If p = 2 Then x = 50", false, 0, "Double:1 Double:2 | Double:51")]
    [InlineData("Double", "x = 1 To 10", "x = x + 1", true, 0, "Double:1 Double:3 Double:5 Double:7 Double:9 | Double:11")]
    [InlineData("Currency", "x = 1 To 10", "x = x + 1", false, 0, "Currency:1 Currency:3 Currency:5 Currency:7 Currency:9 | Currency:11")]
    [InlineData("Currency", "x = 1 To 4", "If p = 3 Then x = 1", false, 0, "Currency:1 Currency:2 Currency:3 Currency:2 Currency:3 Currency:4 | Currency:5")]
    [InlineData("Currency", "x = 1 To 10", "If p = 2 Then x = 50", false, 0, "Currency:1 Currency:2 | Currency:51")]
    [InlineData("Currency", "x = 1 To 10", "x = x + 1", true, 0, "Currency:1 Currency:3 Currency:5 Currency:7 Currency:9 | Currency:11")]
    [InlineData("Date", "x = 1 To 10", "x = x + 1", false, 0, "Date:1 Date:3 Date:5 Date:7 Date:9 | Date:11")]
    [InlineData("Date", "x = 1 To 4", "If p = 3 Then x = 1", false, 0, "Date:1 Date:2 Date:3 Date:2 Date:3 Date:4 | Date:5")]
    [InlineData("Date", "x = 1 To 10", "If p = 2 Then x = 50", false, 0, "Date:1 Date:2 | Date:51")]
    [InlineData("Date", "x = 1 To 10", "x = x + 1", true, 0, "Date:1 Date:3 Date:5 Date:7 Date:9 | Date:11")]
    [InlineData("Byte", "x = 1 To 10", "x = x + 1", false, 0, "Byte:1 Byte:3 Byte:5 Byte:7 Byte:9 | Byte:11")]
    [InlineData("Byte", "x = 1 To 4", "If p = 3 Then x = 1", false, 0, "Byte:1 Byte:2 Byte:3 Byte:2 Byte:3 Byte:4 | Byte:5")]
    [InlineData("Byte", "x = 1 To 10", "If p = 2 Then x = 50", false, 0, "Byte:1 Byte:2 | Byte:51")]
    [InlineData("Byte", "x = 1 To 10", "x = x + 1", true, 0, "Byte:1 Byte:3 Byte:5 Byte:7 Byte:9 | Byte:11")]
    [InlineData("Variant", "x = 1 To 10", "x = x + 1", false, 0, "Integer:1 Integer:3 Integer:5 Integer:7 Integer:9 | Integer:11")]
    [InlineData("Variant", "x = 1 To 4", "If p = 3 Then x = 1", false, 0, "Integer:1 Integer:2 Integer:3 Integer:2 Integer:3 Integer:4 | Integer:5")]
    [InlineData("Variant", "x = 1 To 10", "If p = 2 Then x = 50", false, 0, "Integer:1 Integer:2 | Integer:51")]
    [InlineData("Variant", "x = 1 To 10", "x = x + 1", true, 0, "Integer:1 Integer:3 Integer:5 Integer:7 Integer:9 | Integer:11")]
    [InlineData("Single", "x = 1 To 3 Step 0.5", "x = x + 0.25", false, 0, "Single:1 Single:1.75 Single:2.5 | Single:3.25")]
    [InlineData("Single", "x = 10 To 1 Step -1", "x = x - 1", false, 0, "Single:10 Single:8 Single:6 Single:4 Single:2 | Single:0")]
    [InlineData("Double", "x = 1 To 3 Step 0.5", "x = x + 0.25", false, 0, "Double:1 Double:1.75 Double:2.5 | Double:3.25")]
    [InlineData("Double", "x = 10 To 1 Step -1", "x = x - 1", false, 0, "Double:10 Double:8 Double:6 Double:4 Double:2 | Double:0")]
    [InlineData("Currency", "x = 1 To 3 Step 0.5", "x = x + 0.25", false, 0, "Currency:1 Currency:1.75 Currency:2.5 | Currency:3.25")]
    [InlineData("Currency", "x = 10 To 1 Step -1", "x = x - 1", false, 0, "Currency:10 Currency:8 Currency:6 Currency:4 Currency:2 | Currency:0")]
    [InlineData("Variant", "x = 1 To 3 Step 0.5", "x = x + 0.25", false, 0, "Double:1 Double:1.75 Double:2.5 | Double:3.25")]
    [InlineData("Variant", "x = 10 To 1 Step -1", "x = x - 1", false, 0, "Integer:10 Integer:8 Integer:6 Integer:4 Integer:2 | Integer:0")]
    [InlineData("Double", "x = 0 To 1 Step 0.1", "x = x + 0.1", false, 0, "Double:0 Double:.2 Double:.4 Double:.6 Double:.8 Double:1 | Double:1.2")]
    [InlineData("Single", "x = 0 To 0.5 Step 0.1", "If p = 1 Then x = 0.1", false, 0, "Single:0 Single:.2 Single:.3 Single:.4 | Single:.5")]
    [InlineData("Variant", "x = 1 To 6", "If p = 2 Then x = 2.5", false, 0, "Integer:1 Integer:2 Double:3.5 Double:4.5 Double:5.5 | Double:6.5")]
    [InlineData("Variant", "x = 1 To 6", "If p = 2 Then x = \"3\"", false, 0, "Integer:1 Integer:2 Double:4 Double:5 Double:6 | Double:7")]
    [InlineData("Variant", "x = 1 To 6", "If p = 2 Then x = \"a\"", false, 13, "Integer:1 Integer:2 | String:a")]
    [InlineData("Variant", "x = 1 To 6", "If p = 2 Then x = Empty", false, 0, "Integer:1 Integer:2 Integer:1 Integer:2 Integer:3 Integer:4 Integer:5 Integer:6 | Integer:7")]
    [InlineData("Variant", "x = 1 To 6", "If p = 2 Then x = Null", false, 94, "Integer:1 Integer:2 | Null:")]
    [InlineData("Variant", "x = 1 To 6", "If p = 2 Then x = #1/2/1900#", false, 0, "Integer:1 Integer:2 Date:4 Date:5 Date:6 | Date:7")]
    [InlineData("Variant", "x = 1 To 6", "If p = 2 Then x = True", false, 0, "Integer:1 Integer:2 Integer:0 Integer:1 Integer:2 Integer:3 Integer:4 Integer:5 Integer:6 | Integer:7")]
    [InlineData("Variant", "x = 1 To 6", "If p = 2 Then x = CDec(4)", false, 0, "Integer:1 Integer:2 Decimal:5 Decimal:6 | Decimal:7")]
    [InlineData("Variant", "x = 1 To 6", "If p = 2 Then Set x = Nothing", false, 13, "Integer:1 Integer:2 | ?")]
    [InlineData("Variant", "x = 1 To 6", "If p = 2 Then x = Array(1)", false, 13, "Integer:1 Integer:2 | ?")]
    [InlineData("Variant", "x = 1 To 6", "If p = 2 Then x = CVErr(5)", false, 13, "Integer:1 Integer:2 | Error:Error 5")]
    public async Task Next_adds_the_step_to_what_the_body_left_in_the_counter(string type, string header, string body, bool moduleLevel,
        int error, string expected)
    {
        await Run($"""
            {(moduleLevel ? $"Dim x As {type}" : "")}
            Go
            Function T(v) As String
                If IsObject(v) Or IsArray(v) Then
                    T = "?"
                ElseIf VarType(v) = vbString Then
                    T = "String:" & v
                ElseIf VarType(v) = vbNull Then
                    T = "Null:"
                ElseIf VarType(v) = vbError Then
                    T = "Error:" & CStr(v)
                Else
                    T = TypeName(v) & ":" & Trim$(Str$(IIf(VarType(v) = vbDate, CDbl(v), v)))
                End If
            End Function
            Sub Go()
                {(moduleLevel ? "" : $"Dim x As {type}")}
                Dim p As Long, s As String
                On Error GoTo bad
                For {header}
                    p = p + 1
                    s = s & T(x) & " "
                    {body}
                    If p >= 40 Then Exit For
                Next
                Debug.Print Err.Number, s & "| " & T(x)
                Exit Sub
            bad:
                Debug.Print Err.Number, s & "| " & T(x)
            End Sub
            """);
        AssertDebugLog([new Vb6Value((long)error), new Vb6Value(expected)]);
    }

    // The same probe's fields and elements inside With, and an object with a default member.
    [Theory]
    [InlineData(".D", ".D = .D + 1", 0, "1 3 5 7 9 | 11")]
    [InlineData(".E(1)", ".E(1) = .E(1) + 1", 0, "1 3 5 7 9 | 11")]
    [InlineData(".V", "If p = 2 Then .V = \"3\"", 0, "1 2 4 5 6 7 8 9 10 | 11")]
    [InlineData(".V", "If p = 2 Then Set .V = New Holder", 13, "1 2 | object")]
    public async Task Next_reads_a_field_or_an_element_back(string counter, string body, int error, string expected)
    {
        await RunClasses($"""
            Type Rec
                D As Double
                E(2) As Double
                V As Variant
            End Type
            Go
            Sub Go()
                Dim q As Rec, p As Long, s As String
                On Error GoTo bad
                With q
                    For {counter} = 1 To 10
                        p = p + 1
                        s = s & {counter} & " "
                        {body}
                        If p >= 40 Then Exit For
                    Next
                    Debug.Print Err.Number, s & "| " & {counter}
                End With
                Exit Sub
            bad:
                Debug.Print Err.Number, s & "| " & IIf(IsObject(q.V), "object", "")
            End Sub
            """, ("Holder", """
            Public Property Get Value() As Variant
            Attribute Value.VB_UserMemId = 0
                Value = 3
            End Property
            """));
        AssertDebugLog([new Vb6Value((long)error), new Vb6Value(expected)]);
    }

    [Fact]
    public async Task Next_that_raises_under_Resume_Next_leaves_the_loop()
    {
        await Run("""
            Dim x As Variant, p As Long
            On Error Resume Next
            For x = 1 To 6
                p = p + 1
                If p = 2 Then x = "a"
                If p > 20 Then Exit For
            Next
            Debug.Print Err.Number, p, x
            """);
        AssertDebugLog([new Vb6Value(13L), new Vb6Value(2L), new Vb6Value("a")]);
    }

    // Resume goes back to the statement that raised (#5972), which is Next here.
    [Theory]
    [InlineData("x = 2: Resume", 3, "4")]
    [InlineData("Resume Next", 2, "a")]
    public async Task Resume_after_an_error_at_Next_goes_on_from_Next(string handler, int passes, string left)
    {
        await Run($"""
            Go
            Sub Go()
                Dim x As Variant, n As Long
                On Error GoTo bad
                For x = 1 To 3
                    n = n + 1
                    If n = 2 Then x = "a"
                Next
                Debug.Print n, CStr(x)
                Exit Sub
            bad:
                {handler}
            End Sub
            """);
        AssertDebugLog([new Vb6Value((long)passes), new Vb6Value(left)]);
    }

    // NOTE: the sibling empty-body NRE in the Do loops (Do/Loop, Do While…/Loop) is fixed by the same null-guard as
    // ForEach uses, but isn't unit-testable in isolation — an empty Do/Loop is an infinite loop (would hang the
    // test), and the conditional forms either don't parse empty or return before reaching the guarded body Visit.
    // The guard is verified by inspection + matches VisitForEachStmt's established pattern.
}
