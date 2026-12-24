using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// How <c>Select Case</c> decides that an arm matches — every expectation here measured against real
/// vb6.exe (see <i>Select Case matching</i> in docs/vb6-fidelity-oracle/select-case-matching--the-coercion-rule.md).
///
/// <para>
/// <b>The rule.</b> For a selector with a FIXED type, a declared variable, a literal, a typed Function or
/// parameter, or a typed field or array element, VB6 converts the CASE EXPRESSION into the selector's type and
/// then compares. It does not compare numerically, and it is not symmetric. A Variant selector is not converted
/// at all, and compares as VB6 compares Variants; that half was measured in #839's review and is at the end of
/// this file. These tests' first measurements were all of declared selectors, which is how the rule came to be
/// written for every selector. The comparison used to be
/// <c>Vb6Value.Equals</c> — type-identical — so a <c>Long</c> selector never matched a bare Integer
/// literal, and since a <c>Select Case</c> in which nothing matches legitimately does nothing, the whole
/// defect was silent. With a <c>Case Else</c> present it read as "the wrong branch was chosen"; without
/// one, as "nothing happened".
/// </para>
///
/// <para>
/// <b>Why the existing suite missed it for so long.</b> <c>StatementTests</c> selects on a bare literal, so
/// both sides are Integer; <c>WideningTests</c> uses <c>To</c> ranges, which went through
/// <c>TryCompareTo</c> and its cross-type path; and <c>SplitKeywordTests.AContinuationMaySplitSelectCase</c>
/// is one of the failing corpus cases character-for-character except that it declares <c>Dim n</c>, a
/// Variant holding an Integer, instead of <c>Dim n As Long</c>. One keyword away, and green. These tests
/// therefore vary the DECLARED TYPE deliberately — that is the axis the defect lived on.
/// </para>
/// </summary>
public class SelectCaseMatchingTests : BaseVBTestFixture
{
    [Fact]
    public async Task ALongSelectorMatchesABareIntegerLiteral()
    {
        // The base case of the whole cluster. `1` is an Integer literal; `n` is a Long. Type-identical
        // equality said no, VB6 says yes.
        await Run("Dim n As Long\nn = 1\nSelect Case n\nCase 1: Debug.Print \"MATCH\"\nCase Else: Debug.Print \"ELSE\"\nEnd Select");
        AssertDebugLog([new Vb6Value("MATCH")]);
    }

    [Fact]
    public async Task AnIntegerSelectorMatchesAnExplicitlyLongLiteral()
    {
        await Run("Dim n As Integer\nn = 1\nSelect Case n\nCase 1&: Debug.Print \"MATCH\"\nCase Else: Debug.Print \"ELSE\"\nEnd Select");
        AssertDebugLog([new Vb6Value("MATCH")]);
    }

    [Fact]
    public async Task ADoubleAndACurrencySelectorBothMatchABareIntegerLiteral()
    {
        await Run("Dim d As Double\nd = 1\nSelect Case d\nCase 1: Debug.Print \"D\"\nEnd Select\n"
                + "Dim c As Currency\nc = 1\nSelect Case c\nCase 1: Debug.Print \"C\"\nEnd Select");
        AssertDebugLog([new Vb6Value("D"), new Vb6Value("C")]);
    }

    [Fact]
    public async Task ALongSelectorMatchesAFractionalCaseByRoundingIt()
    {
        // THE case that proves the rule is "coerce toward the selector" and not "compare numerically":
        // CLng(1.7) is 2 and matches, where a numeric comparison of 2 against 1.7 would not.
        await Run("Dim n As Long\nn = 2\nSelect Case n\nCase 1.7: Debug.Print \"MATCH\"\nCase Else: Debug.Print \"ELSE\"\nEnd Select");
        AssertDebugLog([new Vb6Value("MATCH")]);
    }

    [Fact]
    public async Task AStringSelectorDoesNotMatchANumericallyEqualButTextuallyDifferentCase()
    {
        // The other end of the same rule, and the reason Select Case may NOT share a comparison helper with
        // the `=` operator: CStr(1) is "1", which is not "1.0" — while `"1.0" = 1` is True in VB6.
        await Run("Dim s As String\ns = \"1.0\"\nSelect Case s\nCase 1: Debug.Print \"MATCH\"\nCase Else: Debug.Print \"ELSE\"\nEnd Select");
        AssertDebugLog([new Vb6Value("ELSE")]);
    }

    [Fact]
    public async Task ANumericSelectorMatchesAStringCaseThatParsesToIt()
    {
        await Run("Dim n As Long\nn = 1\nSelect Case n\nCase \"1.0\": Debug.Print \"MATCH\"\nCase Else: Debug.Print \"ELSE\"\nEnd Select");
        AssertDebugLog([new Vb6Value("MATCH")]);
    }

    [Fact]
    public async Task ABooleanSelectorMatchesItsNumericValue()
    {
        await Run("Dim b As Boolean\nb = True\nSelect Case b\nCase -1: Debug.Print \"MATCH\"\nCase Else: Debug.Print \"ELSE\"\nEnd Select");
        AssertDebugLog([new Vb6Value("MATCH")]);
    }

    [Fact]
    public async Task AnUnassignedVariantMatchesZero()
    {
        // Empty has not decided what it is yet, so it takes its partner's zero — the same rule `=` applies.
        await Run("Dim v\nSelect Case v\nCase 0: Debug.Print \"ZERO\"\nCase Else: Debug.Print \"ELSE\"\nEnd Select");
        AssertDebugLog([new Vb6Value("ZERO")]);
    }

    [Fact]
    public async Task ASelectorExpressionIsJudgedOnItsRuntimeTypeNotItsDeclaredOne()
    {
        // Arithmetic promotes, so `n * 1` need not still be a Long. A fix keyed to declared types would
        // pass every other test here and fail this one.
        await Run("Dim n As Long\nn = 1\nSelect Case n * 1\nCase 1: Debug.Print \"MATCH\"\nCase Else: Debug.Print \"ELSE\"\nEnd Select");
        AssertDebugLog([new Vb6Value("MATCH")]);
    }

    [Fact]
    public async Task CaseIsEqualsCoercesTheSameWay()
    {
        // A different code path from a plain `Case v` — it used the same type-strict Equals and so failed
        // the same way, but had to be measured rather than assumed to follow.
        await Run("Dim n As Long\nn = 1\nSelect Case n\nCase Is = 1: Debug.Print \"MATCH\"\nCase Else: Debug.Print \"ELSE\"\nEnd Select");
        AssertDebugLog([new Vb6Value("MATCH")]);
    }

    [Fact]
    public async Task CaseIsNotEqualsDoesNotFireWhenTheValuesAreEqual()
    {
        // The one arm where type-strict equality was a false POSITIVE: `Is <> 1` fired for a Long 1 because
        // the types differed. It fails in the opposite direction to every other case, so a fix aimed only
        // at things that failed to match would leave it broken.
        await Run("Dim n As Long\nn = 1\nSelect Case n\nCase Is <> 1: Debug.Print \"NOT EQUAL\"\nCase Else: Debug.Print \"EQUAL\"\nEnd Select");
        AssertDebugLog([new Vb6Value("EQUAL")]);
    }

    [Fact]
    public async Task AMatchingArmWithAnEmptyBodyDoesNothingAndDoesNotFallThrough()
    {
        // Latent until the comparison was widened: no arm ever matched, so an absent body was never
        // reached. `block()` is null for `Case 1` with nothing under it, and visiting null throws.
        await Run("Dim n As Long\nn = 1\nSelect Case n\nCase 1\nCase 2: Debug.Print \"TWO\"\nEnd Select\nDebug.Print \"AFTER\"");
        AssertDebugLog([new Vb6Value("AFTER")]);
    }

    [Fact]
    public async Task AMatchingArmWithAnEmptyBodyDoesNotFallThroughToCaseElse()
    {
        // The same trap with a Case Else present: an implementation treating an empty body as "no match"
        // would print ELSE here, which the previous test alone cannot detect.
        await Run("Dim n As Long\nn = 1\nSelect Case n\nCase 1\nCase Else: Debug.Print \"ELSE\"\nEnd Select\nDebug.Print \"AFTER\"");
        AssertDebugLog([new Vb6Value("AFTER")]);
    }

    [Fact]
    public async Task TheFirstOfSeveralMatchingArmsWins()
    {
        await Run("Dim n As Long\nn = 1\nSelect Case n\nCase 1: Debug.Print \"FIRST\"\nCase 1: Debug.Print \"SECOND\"\nEnd Select");
        AssertDebugLog([new Vb6Value("FIRST")]);
    }

    [Fact]
    public async Task ACoercionThatOverflowsRaisesRatherThanFailingToMatch()
    {
        // CInt(40000) cannot succeed, and VB6 raises rather than treating the arm as a non-match. Measured
        // twice: unhandled it puts up a modal (the capture harness recorded it as `hung`), and under
        // On Error Resume Next Err.Number is 6.
        var act = async () => await Run("Dim n As Integer\nn = 1\nSelect Case n\nCase 40000: Debug.Print \"MATCH\"\nEnd Select");
        (await act.Should().ThrowAsync<VBRunTimeException>()).Which.Error.ErrNo.Should().Be(6);
    }

    [Fact]
    public async Task ACoercionOfUnparseableTextRaisesTypeMismatch()
    {
        var act = async () => await Run("Dim n As Long\nn = 1\nSelect Case n\nCase \"abc\": Debug.Print \"MATCH\"\nEnd Select");
        (await act.Should().ThrowAsync<VBRunTimeException>()).Which.Error.ErrNo.Should().Be(13);
    }

    [Fact]
    public async Task CoercionTowardAStringSelectorNeverRaises()
    {
        // CStr cannot fail, so this direction has no error path at all — it simply does not match. That
        // asymmetry is what lets the implementation skip a guard on the String side.
        await Run("Dim s As String\ns = \"x\"\nSelect Case s\nCase 40000: Debug.Print \"MATCH\"\nCase Else: Debug.Print \"ELSE\"\nEnd Select");
        AssertDebugLog([new Vb6Value("ELSE")]);
    }

    [Fact]
    public async Task TheLayoutOfTheStatementIsIrrelevantToWhichArmIsChosen()
    {
        // The seven corpus cases that exposed all of this looked like a layout defect — colon-joined,
        // continuation-split, blank line before the first Case — and every one of them was really this
        // same type-strict comparison. Kept as a regression guard for the misdiagnosis as much as the bug.
        await Run("Dim n As Long\nn = 1\nSelect Case n : Case 1 : Debug.Print \"A\" : Case Else : Debug.Print \"B\" : End Select");
        AssertDebugLog([new Vb6Value("A")]);
    }

    [Fact]
    public async Task ABlankLineBeforeTheFirstCaseDoesNotChangeTheChosenArm()
    {
        await Run("Dim x As Long\nx = 2\nSelect Case x\n\nCase 2\nDebug.Print \"two\"\nEnd Select");
        AssertDebugLog([new Vb6Value("two")]);
    }

    // Round two of #839's review (2026-10-13). Every row below is a program built as native code and as p-code, the two
    // agreeing on each, and generated from those probes and their logs rather than written out by hand; the probes are
    // in docs/vb6-fidelity-oracle/a-typed-selector-and-a-variant-one.md, "A typed selector and a Variant one". A selector with a fixed type converts the
    // Case value into its type. A Variant selector does not, and compares as VB6 compares a Variant with a typed or a
    // Variant value. Round one converted into whatever type the selector's value had, so a Variant 5 was not
    // `Case Is < 5.4` and a Variant against `Is > "a"` stopped the run with 13.
    private const string Helpers = """
        Type T
            n As Integer
        End Type
        Type TV
            x As Variant
        End Type
        Function F() As Integer
            F = 5
        End Function
        Function FV()
            FV = 5
        End Function
        Function FS() As String
            FS = "10"
        End Function
        """;

    private static string CaseProgram(string declarations, string setup, string selector, string test) =>
        $"S\nSub S()\n    On Error Resume Next\n    {declarations}\n    Dim r As String\n    {setup}\n    r = \"none\"\n"
        + $"    Select Case {selector}\n    Case {test}\n        r = \"case\"\n    Case Else\n        r = \"else\"\n    End Select\n"
        + $"    Debug.Print r & \" | \" & Err.Number\nEnd Sub\n" + Helpers;

    [Theory]
    [InlineData("Dim v As Integer", "v = 5", "v", "Is < 5.4", "else | 0")]
    [InlineData("Dim v As Double", "v = 5.5", "v", "Is > \"a\"", "case | 13")]
    [InlineData("Dim b As Boolean", "b = False", "b", "Is < 1", "else | 0")]
    [InlineData("Dim b As Boolean", "b = True", "b", "Is < 0", "case | 0")]
    [InlineData("Dim b As Boolean", "b = True", "b", "3 To 6", "case | 0")]
    [InlineData("Dim b As Boolean", "b = True", "b", "Is >= 5.6", "case | 0")]
    [InlineData("Dim b As Boolean", "b = True", "b", "Is <= 4.6", "case | 0")]
    [InlineData("Dim b As Boolean", "b = True", "b", "4.6 To 5.4", "case | 0")]
    [InlineData("Dim b As Boolean", "b = True", "b", "5", "case | 0")]
    [InlineData("Dim b As Boolean", "b = True", "b", "Is > \"a\"", "case | 13")]
    [InlineData("Dim b As Boolean", "b = True", "b", "Is < False", "case | 0")]
    [InlineData("Dim b As Boolean", "b = False", "b", "Is > True", "case | 0")]
    [InlineData("Dim d", "", "F()", "Is < 5.4", "else | 0")]
    [InlineData("Dim a(1) As Integer", "a(0) = 5", "a(0)", "Is < 5.4", "else | 0")]
    [InlineData("Dim u As T", "u.n = 5", "u.n", "Is < 5.4", "else | 0")]
    [InlineData("Dim i As Integer", "i = 4", "i + 1", "Is < 5.4", "else | 0")]
    [InlineData("Dim v", "v = 5", "CInt(v)", "Is < 5.4", "else | 0")]
    [InlineData("Dim d", "", "5", "Is < 5.4", "else | 0")]
    [InlineData("Dim d", "", "\"10\"", "Is > 9", "else | 0")]
    [InlineData("Dim d", "", "FS()", "Is > 9", "else | 0")]
    [InlineData("Dim v", "v = \"10\"", "CStr(v)", "Is > 9", "else | 0")]
    [InlineData("Dim n As Integer, w", "n = 5: w = \"5\"", "n", "w", "case | 0")]
    [InlineData("Dim s As String, w", "s = \"5\": w = 5", "s", "w", "case | 0")]
    public async Task A_typed_selector_converts_each_Case_value_into_its_type(string declarations, string setup, string selector, string test, string expected)
    {
        await Run(CaseProgram(declarations, setup, selector, test));

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("Dim v", "v = 5", "v", "Is < 5.4", "case | 0")]
    [InlineData("Dim v", "v = CLng(5)", "v", "Is < 5.4", "case | 0")]
    [InlineData("Dim v", "v = 0", "v", "Is < 0.5", "case | 0")]
    [InlineData("Dim v", "v = 5", "v", "Is <= 4.6", "else | 0")]
    [InlineData("Dim v", "v = 5", "v", "5.4 To 5.6", "else | 0")]
    [InlineData("Dim v", "v = 5", "v", "Is > \"a\"", "else | 0")]
    [InlineData("Dim v", "v = 5", "v", "\"a\" To \"c\"", "else | 0")]
    [InlineData("Dim v", "v = 5.5", "v", "Is > \"a\"", "else | 0")]
    [InlineData("Dim v", "v = \"10\"", "v", "Is < 9", "else | 0")]
    [InlineData("Dim v", "v = \"10\"", "v", "Is < 5.4", "else | 0")]
    [InlineData("Dim v", "v = \"abc\"", "v", "Is > 5", "case | 0")]
    [InlineData("Dim v", "v = 5", "v", "Is = \"5\"", "case | 0")]
    [InlineData("Dim v", "v = True", "v", "Is < 0", "case | 0")]
    [InlineData("Dim v", "v = False", "v", "Is < 1", "case | 0")]
    [InlineData("Dim v", "v = 5", "v", "Is < \"10\"", "else | 0")]
    [InlineData("Dim v", "v = 10", "v", "Is > \"9\"", "else | 0")]
    [InlineData("Dim v, w", "v = 10: w = \"9\"", "v", "Is > w", "else | 0")]
    [InlineData("Dim v, w", "v = 5: w = \"10\"", "v", "Is < w", "case | 0")]
    [InlineData("Dim v, w", "v = 5: w = \"abc\"", "v", "Is < w", "case | 0")]
    [InlineData("Dim v", "v = \"3\"", "v", "Is < 9", "case | 0")]
    [InlineData("Dim v", "v = \"abc\"", "v", "Is < 5", "else | 0")]
    [InlineData("Dim v", "v = \"10\"", "v", "Is > 9", "case | 0")]
    [InlineData("Dim v, w", "v = \"10\": w = 9", "v", "Is > w", "case | 0")]
    [InlineData("Dim v, w", "v = \"abc\": w = 5", "v", "Is > w", "case | 0")]
    [InlineData("Dim v", "v = 5", "v", "Is < \"a\"", "case | 0")]
    [InlineData("Dim v", "v = 100", "v", "Is > \"9\"", "else | 0")]
    [InlineData("Dim v", "v = 2", "v", "1.7", "else | 0")]
    [InlineData("Dim v", "v = 1", "v", "\"1.0\"", "else | 0")]
    [InlineData("Dim v", "v = \"1.0\"", "v", "1", "case | 0")]
    [InlineData("Dim v", "v = \"abc\"", "v", "5", "else | 0")]
    [InlineData("Dim v", "v = 5", "v", "\"abc\"", "else | 0")]
    [InlineData("Dim v", "v = True", "v", "1", "else | 0")]
    [InlineData("Dim v", "v = True", "v", "-1", "case | 0")]
    [InlineData("Dim v", "v = True", "v", "\"True\"", "case | 0")]
    [InlineData("Dim v", "v = 5", "v", "Is <> \"abc\"", "case | 0")]
    [InlineData("Dim v", "v = 2", "v", "Is = 1.7", "else | 0")]
    [InlineData("Dim v", "v = 4", "v + 1", "Is < 5.4", "case | 0")]
    [InlineData("Dim i As Integer, v", "i = 4: v = 1", "i + v", "Is < 5.4", "case | 0")]
    [InlineData("Dim v(1)", "v(0) = 5", "v(0)", "Is < 5.4", "case | 0")]
    [InlineData("Dim d", "", "FV()", "Is < 5.4", "case | 0")]
    [InlineData("Dim v", "v = 5.5", "v", "Is < 6", "case | 0")]
    [InlineData("Dim v", "v = 2.5", "v", "2", "else | 0")]
    [InlineData("Dim v", "v = 2.5", "v", "2 To 2", "else | 0")]
    [InlineData("Dim d", "", "Mid(\"10\", 1)", "Is > 9", "case | 0")]
    [InlineData("Dim v, w", "v = 5: w = \"5\"", "v", "w", "else | 0")]
    [InlineData("Dim v, w", "v = \"5\": w = 5", "v", "w", "else | 0")]
    [InlineData("Dim v, w", "v = 5: w = 5", "v", "w", "case | 0")]
    [InlineData("Dim v, w", "v = 5: w = Empty", "v", "Is > w", "case | 0")]
    [InlineData("Dim v, w", "v = \"a\": w = Empty", "v", "Is > w", "case | 0")]
    [InlineData("Dim v, w", "v = 0: w = Empty", "v", "w", "case | 0")]
    [InlineData("Dim v", "v = Null", "v", "Null", "else | 0")]
    [InlineData("Dim v", "v = Null", "v", "Is < 1", "else | 0")]
    [InlineData("Dim v", "v = 5", "v", "Is > Empty", "case | 0")]
    [InlineData("Dim v", "v = \"abc\"", "v", "Is > Empty", "case | 0")]
    [InlineData("Dim v", "v = 5", "v", "Is > True", "case | 0")]
    [InlineData("Dim v", "v = \"True\"", "v", "True", "case | 0")]
    [InlineData("Dim v", "v = \"-1\"", "v", "True", "case | 0")]
    [InlineData("Dim v", "v = #1/2/1900#", "v", "Is > 2", "case | 0")]
    [InlineData("Dim v", "v = \"2.5\"", "v", "2", "else | 0")]
    [InlineData("Dim v", "v = \"2.6\"", "v", "Is < 3", "case | 0")]
    [InlineData("Dim v", "v = \"70000\"", "v", "Is > 5", "case | 0")]
    [InlineData("Dim v", "v = \"True\"", "v", "-1", "else | 0")]
    [InlineData("Dim v", "v = \"True\"", "v", "Is < 0", "else | 0")]
    [InlineData("Dim v", "v = \"abc\"", "v", "True", "else | 0")]
    [InlineData("Dim v", "v = \"1/2/1900\"", "v", "Is < 5", "else | 0")]
    [InlineData("Dim v", "v = True", "v", "\"-1\"", "else | 0")]
    [InlineData("Dim v", "v = \"2.5\"", "v", "2.5", "case | 0")]
    [InlineData("Dim v", "v = \"5\"", "v", "5&", "case | 0")]
    [InlineData("Dim v", "v = \"0.5\"", "v", "Is < 1", "case | 0")]
    [InlineData("Dim v", "v = \"1.5\"", "v", "Is > 1", "case | 0")]
    [InlineData("Dim v, w As String", "v = 5: w = \"10\"", "v", "Is < w", "else | 0")]
    [InlineData("Dim v, k As Integer", "v = \"3\": k = 9", "v", "Is > k", "else | 0")]
    [InlineData("Dim v", "v = 5", "v", "Is > FS()", "case | 0")]
    [InlineData("Dim v, w", "v = \"3\": w = 9", "v", "Is < w", "else | 0")]
    [InlineData("Dim u As TV", "u.x = 5", "u.x", "Is < 5.4", "case | 0")]
    [InlineData("Dim v", "v = Null", "v", "Is <> 1", "else | 0")]
    [InlineData("Dim v", "v = \"5\"", "v", "True", "case | 0")]
    [InlineData("Dim v", "v = 0", "v", "Is <> \"abc\"", "case | 0")]
    [InlineData("Dim v", "", "v", "\"\"", "case | 0")]
    [InlineData("Dim v", "", "v", "Is < \" \"", "case | 0")]
    [InlineData("Dim v, w", "v = \"\"", "v", "w", "case | 0")]
    [InlineData("Dim v, w", "v = \" \"", "v", "Is > w", "case | 0")]
    [InlineData("Dim v", "v = \"\"", "v", "Is < Empty", "else | 0")]
    [InlineData("Dim v", "v = \" \"", "v", "Is > Empty", "case | 0")]
    public async Task A_Variant_selector_takes_each_Case_value_as_it_is(string declarations, string setup, string selector, string test, string expected)
    {
        await Run(CaseProgram(declarations, setup, selector, test));

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("Dim o As Foo", "Set o = New Foo: o.V = 5", "o.V", "Is < 5.4", "case | 0")]
    [InlineData("Dim o As Foo", "Set o = New Foo: o.N = 5", "o.N", "Is < 5.4", "else | 0")]
    public async Task A_class_field_selector_is_typed_as_the_field_is_declared(string declarations, string setup, string selector, string test, string expected)
    {
        await RunClasses(CaseProgram(declarations, setup, selector, test), ("Foo", "Public V As Variant\nPublic N As Integer\n"));

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("Integer", "5", "Is < 5.4", "else | 0")]
    [InlineData("String", "\"10\"", "Is > 9", "else | 0")]
    [InlineData("Boolean", "False", "Is < 1", "else | 0")]
    public async Task A_typed_parameter_is_a_typed_selector(string type, string argument, string test, string expected)
    {
        await Run($"P {argument}\nSub P(ByVal p As {type})\n    On Error Resume Next\n    Dim r As String\n    r = \"none\"\n"
            + $"    Select Case p\n    Case {test}\n        r = \"case\"\n    Case Else\n        r = \"else\"\n    End Select\n"
            + "    Debug.Print r & \" | \" & Err.Number\nEnd Sub\n");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("F() * 7000", "6 ")]
    [InlineData("a(0) * 7000", "6 ")]
    [InlineData("u.n * 7000", "6 ")]
    [InlineData("CInt(v) * 7000", "6 ")]
    [InlineData("v(0) * 7000", "0 35000")]
    [InlineData("u.x * 7000", "0 35000")]
    public async Task A_value_is_typed_by_what_holds_it_in_arithmetic_too(string expression, string expected)
    {
        // The other observer of the same flag: an Integer overflows at 32767, where a Variant widens (#122). 6 with no
        // value, or 0 and the widened value.
        await Run("On Error Resume Next\nDim a(1) As Integer, u As T, v, x, w(1), uv As TV\n"
            + "a(0) = 5: u.n = 5: v = 5: w(0) = 5: uv.x = 5\n"
            + $"x = {expression.Replace("v(0)", "w(0)").Replace("u.x", "uv.x")}\nDebug.Print Err.Number & \" \" & x\n" + Helpers);

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("o.V * 7000", "0 35000")]
    [InlineData("o.N * 7000", "6 ")]
    public async Task A_class_field_is_typed_as_declared_in_arithmetic_too(string expression, string expected)
    {
        await RunClasses($"On Error Resume Next\nDim o As Foo, x\nSet o = New Foo: o.V = 5: o.N = 5\nx = {expression}\nDebug.Print Err.Number & \" \" & x\n",
            ("Foo", "Public V As Variant\nPublic N As Integer\n"));

        AssertDebugLog([new Vb6Value(expected)]);
    }

    // #987: which intrinsics VB6 types and which return a Variant, generated from the probe and its log (native and p-code
    // agreeing; the oracle's "Which intrinsics are typed" has the table). A typed Integer or Long result converts
    // `Case Is < N.4` into N and takes Case Else, and overflows past its ceiling; a Variant takes the Case and widens.
    // Not here: `IIf`, `Choose` and `Switch`, measured as Variants and not implemented; `Len` of a typed Integer, measured
    // typed, whose value HexIDE gets wrong (#780); the `$` forms (#742).
    private const string IntrinsicSetup =
        "Dim vs, vi, vn, v5, va, v52, n As Integer, n5 As Integer, arr(5), arr5(5 To 6)\n"
        + "vs = \"abcde\": vi = \"abcd5\": vn = -5: v5 = 5: va = \"A\": v52 = 5.2: n = -5: n5 = 5\n";

    [Theory]
    [InlineData("Len(\"abcde\")", "5.4", "500000000", "Else err 0; *500000000: err 6 Empty")]
    [InlineData("Len(vs)", "5.4", "500000000", "Case err 0; *500000000: err 0 Double")]
    [InlineData("InStr(\"abcd5\", \"5\")", "5.4", "500000000", "Else err 0; *500000000: err 6 Empty")]
    [InlineData("InStr(vi, \"5\")", "5.4", "500000000", "Case err 0; *500000000: err 0 Double")]
    [InlineData("Abs(-5)", "5.4", "7000", "Else err 0; *7000: err 6 Empty")]
    [InlineData("Abs(vn)", "5.4", "7000", "Case err 0; *7000: err 0 Long")]
    [InlineData("Abs(n)", "5.4", "7000", "Else err 0; *7000: err 6 Empty")]
    [InlineData("Sgn(5)", "1.4", "7000", "Else err 0; *7000: err 0 Integer")]
    [InlineData("Sgn(v5)", "1.4", "7000", "Else err 0; *7000: err 0 Integer")]
    [InlineData("Asc(\"A\")", "65.4", "7000", "Else err 0; *7000: err 6 Empty")]
    [InlineData("Asc(va)", "65.4", "7000", "Else err 0; *7000: err 6 Empty")]
    [InlineData("UBound(arr)", "5.4", "500000000", "Else err 0; *500000000: err 6 Empty")]
    [InlineData("LBound(arr5)", "5.4", "500000000", "Else err 0; *500000000: err 6 Empty")]
    [InlineData("CInt(5.2)", "5.4", "7000", "Else err 0; *7000: err 6 Empty")]
    [InlineData("CInt(v52)", "5.4", "7000", "Else err 0; *7000: err 6 Empty")]
    [InlineData("CLng(5.2)", "5.4", "500000000", "Else err 0; *500000000: err 6 Empty")]
    [InlineData("CLng(v52)", "5.4", "500000000", "Else err 0; *500000000: err 6 Empty")]
    [InlineData("CByte(5.2)", "5.4", "7000", "Else err 0; *7000: err 6 Empty")]
    [InlineData("Hour(#5:00:00 AM#)", "5.4", "7000", "Case err 0; *7000: err 0 Long")]
    [InlineData("Minute(#12:05:00 AM#)", "5.4", "7000", "Case err 0; *7000: err 0 Long")]
    [InlineData("Second(#12:00:05 AM#)", "5.4", "7000", "Case err 0; *7000: err 0 Long")]
    [InlineData("Day(#1/5/2000#)", "5.4", "7000", "Case err 0; *7000: err 0 Long")]
    [InlineData("Month(#5/1/2000#)", "5.4", "7000", "Case err 0; *7000: err 0 Long")]
    [InlineData("Year(#1/1/2000#)", "2000.4", "7000", "Case err 0; *7000: err 0 Long")]
    [InlineData("Weekday(#1/6/2000#)", "5.4", "7000", "Case err 0; *7000: err 0 Long")]
    [InlineData("Int(5.7)", "5.4", "7000", "Case err 0; *7000: err 0 Double")]
    [InlineData("Fix(5.7)", "5.4", "7000", "Case err 0; *7000: err 0 Double")]
    [InlineData("Int(n5)", "5.4", "7000", "Else err 0; *7000: err 6 Empty")]
    [InlineData("Fix(n5)", "5.4", "7000", "Else err 0; *7000: err 6 Empty")]
    [InlineData("Round(5.2)", "5.4", "7000", "Case err 0; *7000: err 0 Double")]
    [InlineData("Val(\"5\")", "5.4", "7000", "Case err 0; *7000: err 0 Double")]
    public async Task A_numeric_intrinsic_is_typed_or_a_Variant_as_VB6_returns_it(string expression, string bound, string multiplier, string expected)
    {
        await Run(IntrinsicSetup + "P\nSub P()\n    On Error Resume Next\n    Dim r As String, x\n    r = \"?\"\n"
            + $"    Select Case {expression}\n        Case Is < {bound}\n            r = \"Case\"\n        Case Else\n            r = \"Else\"\n    End Select\n"
            + "    r = r & \" err \" & Err.Number\n    Err.Clear\n"
            + $"    x = {expression} * {multiplier}\n    r = r & \"; *{multiplier}: err \" & Err.Number & \" \" & TypeName(x)\n    Debug.Print r\nEnd Sub\n");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("Mid(\"10\", 1)", "Case err 0 String")]
    [InlineData("Left(\"10\", 2)", "Case err 0 String")]
    [InlineData("Right(\"10\", 2)", "Case err 0 String")]
    [InlineData("Trim(\" 10 \")", "Case err 0 String")]
    [InlineData("LCase(\"10\")", "Case err 0 String")]
    [InlineData("UCase(\"10\")", "Case err 0 String")]
    [InlineData("Hex(16)", "Case err 0 String")]
    [InlineData("Oct(8)", "Case err 0 String")]
    [InlineData("String(2, \"1\")", "Case err 0 String")]
    [InlineData("Format(10)", "Case err 0 String")]
    [InlineData("CStr(10)", "Else err 0 String")]
    [InlineData("Replace(\"1x\", \"x\", \"0\")", "Else err 0 String")]
    [InlineData("StrReverse(\"01\")", "Else err 0 String")]
    [InlineData("LTrim(\"10\")", "Case err 0 String")]
    [InlineData("Chr(49) & \"0\"", "Case err 0 String")]
    [InlineData("\"1\" & \"0\"", "Else err 0 String")]
    public async Task A_text_intrinsic_is_typed_or_a_Variant_as_VB6_returns_it(string expression, string expected)
    {
        // A typed String converts 9 into "9" and compares text, so "10" is not above it; a Variant is read as a number.
        await Run("P\nSub P()\n    On Error Resume Next\n    Dim r As String\n    r = \"?\"\n"
            + $"    Select Case {expression}\n        Case Is > 9\n            r = \"Case\"\n        Case Else\n            r = \"Else\"\n    End Select\n"
            + $"    r = r & \" err \" & Err.Number & \" \" & TypeName({expression})\n    Debug.Print r\nEnd Sub\n");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    // #985, oracle PR #5186: docs/vb6-fidelity-oracle/a-typed-selector-and-a-variant-one.md,
    // "The rest of the intrinsics, and a test for Doubles" (native and p-code). Inspect the actual Debug.Print
    // value: assigning to a Variant first would erase the intrinsic's fixed-type mark.
    [Theory]
    [InlineData("Rnd(1)", true)]
    [InlineData("CDbl(5)", true)]
    [InlineData("CDbl(v5)", true)]
    [InlineData("Sqr(4)", true)]
    [InlineData("Sqr(v5)", true)]
    [InlineData("Sin(1)", true)]
    [InlineData("Cos(1)", true)]
    [InlineData("Tan(1)", true)]
    [InlineData("Atn(1)", true)]
    [InlineData("Exp(1)", true)]
    [InlineData("Log(2)", true)]
    [InlineData("Pmt(0.1, 10, 1000)", true)]
    [InlineData("FV(0.1, 10, 100)", true)]
    [InlineData("NPer(0, -100, 1000)", true)]
    [InlineData("CCur(5)", true)]
    [InlineData("CCur(v5)", true)]
    [InlineData("CBool(5)", true)]
    [InlineData("CBool(v5)", true)]
    [InlineData("IsNumeric(5)", true)]
    [InlineData("IsDate(5)", true)]
    [InlineData("IsEmpty(5)", true)]
    [InlineData("IsNull(5)", true)]
    [InlineData("IsArray(5)", true)]
    [InlineData("IsObject(5)", true)]
    [InlineData("IsError(5)", true)]
    [InlineData("FreeFile()", true)]
    [InlineData("AscB(\"A\")", true)]
    [InlineData("LenB(\"abcde\")", true)]
    [InlineData("InStrRev(\"abcd5\", \"5\")", true)]
    [InlineData("RGB(5, 0, 0)", true)]
    [InlineData("QBColor(1)", true)]
    [InlineData("VarType(5)", true)]
    [InlineData("FormatNumber(10, 0)", true)]
    [InlineData("FormatPercent(0.1, 0)", true)]
    // vbShortDate is 2 in the measured in-box catalogue. The named formats give a typed String just like the
    // literal (#7582, a-typed-selector-and-a-variant-one.md, "A built-in constant's type, and FormatDateTime given one").
    [InlineData("FormatDateTime(#1/10/2000#, 2)", true)]
    [InlineData("FormatDateTime(#1/10/2000#, vbShortDate)", true)]
    [InlineData("FormatDateTime(#1/10/2000#, vbLongDate)", true)]
    [InlineData("Join(Array(\"1\", \"0\"), \"\")", true)]
    [InlineData("CInt(5)", true)]
    [InlineData("CSng(5.2)", true)]
    [InlineData("Timer", true)]
    [InlineData("Abs(s)", true)]
    [InlineData("Fix(s)", true)]
    [InlineData("Val(\"5\")", true)]
    [InlineData("Int(5.7)", true)]
    [InlineData("Fix(5.7)", true)]
    [InlineData("Int(d)", true)]
    [InlineData("Abs(d)", true)]
    [InlineData("Int(c)", true)]
    [InlineData("Fix(c)", true)]
    [InlineData("Abs(c)", true)]
    [InlineData("CDate(5)", true)]
    [InlineData("Int(dt)", true)]
    [InlineData("AscW(\"A\")", true)]
    [InlineData("Sgn(c)", true)]
    [InlineData("Round(5.2)", false)]
    [InlineData("Round(v5)", false)]
    [InlineData("Round(n5)", false)]
    [InlineData("Round(d)", false)]
    [InlineData("Round(c)", false)]
    [InlineData("Int(v5)", false)]
    [InlineData("Fix(v5)", false)]
    [InlineData("DateDiff(\"d\", #1/1/2000#, #1/6/2000#)", false)]
    [InlineData("DatePart(\"d\", #1/5/2000#)", false)]
    [InlineData("CDec(5)", false)]
    [InlineData("CVar(5)", false)]
    [InlineData("DateSerial(2000, 1, 5)", false)]
    [InlineData("DateAdd(\"d\", 1, #1/5/2000#)", false)]
    [InlineData("TimeSerial(5, 0, 0)", false)]
    [InlineData("Now", false)]
    [InlineData("Date", false)]
    [InlineData("RTrim(\"10 \")", false)]
    [InlineData("Str(5)", false)]
    [InlineData("StrConv(\"10\", 1)", false)]
    [InlineData("MidB(\"10\", 1)", false)]
    [InlineData("Space(1)", false)]
    [InlineData("Command", false)]
    [InlineData("ChrW(53)", false)]
    public async Task A_measured_intrinsic_reaches_Debug_Print_with_its_result_type(string expression, bool fixedType)
    {
        await Run(IntrinsicSetup + "Dim s As Single, d As Double, c As Currency, dt As Date\ns = 5: d = 5: c = 5: dt = 5\n"
            + $"Debug.Print {expression}\n");

        var printed = debug.Should().ContainSingle().Which;
        printed.HasFixedType.Should().Be(fixedType);
        printed.HeldAsVariant.Should().Be(!fixedType);
    }

    // #7582, SP6 native and p-code. The typed String selector converts the numeric Case to a String.
    [Theory]
    [InlineData("2")]
    [InlineData("vbShortDate")]
    [InlineData("vbLongDate")]
    [InlineData("1")]
    public async Task FormatDateTime_with_a_measured_format_converts_the_Case_to_text(string format)
    {
        using var locale = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await Run(CaseProgram("", "", $"FormatDateTime(#1/10/2000#, {format})", "Is < 5"));

        AssertDebugLog([new Vb6Value("case | 0")]);
    }

    [Theory]
    [InlineData("CDbl(5)", "case | 0")]
    [InlineData("Sqr(25)", "case | 0")]
    [InlineData("CCur(5)", "case | 0")]
    [InlineData("RGB(5, 0, 0)", "case | 0")]
    [InlineData("VarType(5)", "case | 0")]
    [InlineData("CVar(5)", "else | 0")]
    public async Task A_measured_numeric_intrinsic_converts_a_text_Case_only_when_typed(string expression, string expected)
    {
        await Run(CaseProgram("", "", expression, "Is < \"10\""));

        AssertDebugLog([new Vb6Value(expected)]);
    }

    // The same page's "A Variant, by the same tests". Each test tells the two forms apart: a Variant number is compared
    // with a String as text, so 5 is not below "10" and 10 is above "-1"; a Variant String is compared with a number as a
    // number, so "10" is above 9, where a typed one is compared as text.
    [Theory]
    [InlineData("Round(5.2)", "Is < \"10\"", "else | 0")]
    [InlineData("Round(v5)", "Is < \"10\"", "else | 0")]
    [InlineData("Round(10.2)", "Is > \"-1\"", "case | 0")]
    [InlineData("Round(10.2)", "Is > \"9\"", "else | 0")]
    [InlineData("Int(v5)", "Is < \"10\"", "else | 0")]
    [InlineData("Int(v5)", "Is > \"-1\"", "case | 0")]
    [InlineData("Fix(v5)", "Is < \"10\"", "else | 0")]
    [InlineData("Fix(v5)", "Is > \"-1\"", "case | 0")]
    [InlineData("CDec(5)", "Is < \"10\"", "else | 0")]
    [InlineData("CDec(5)", "Is > \"-1\"", "case | 0")]
    [InlineData("DateDiff(\"d\", #1/1/2000#, #1/6/2000#)", "Is < 5.4", "case | 0")]
    [InlineData("DateDiff(\"d\", #1/1/2000#, #1/6/2000#)", "Is > \"-1\"", "case | 0")]
    [InlineData("DatePart(\"d\", #1/5/2000#)", "Is < 5.4", "case | 0")]
    [InlineData("DatePart(\"d\", #1/5/2000#)", "Is > \"-1\"", "case | 0")]
    [InlineData("RTrim(\"10 \")", "Is > 9", "case | 0")]
    [InlineData("StrConv(\"10\", 1)", "Is > 9", "case | 0")]
    [InlineData("MidB(\"10\", 1)", "Is > 9", "case | 0")]
    // The typed forms, for comparison.
    [InlineData("Int(5.7)", "Is < \"10\"", "case | 0")]
    [InlineData("Fix(5.7)", "Is < \"10\"", "case | 0")]
    [InlineData("Mid$(\"10\", 1)", "Is > 9", "else | 0")]
    [InlineData("CLng(5)", "Is < 5.4", "else | 0")]
    public async Task A_measured_Variant_intrinsic_compares_as_a_Variant_selector(string expression, string test, string expected)
    {
        await Run(CaseProgram("Dim v5", "v5 = 5", expression, test));

        AssertDebugLog([new Vb6Value(expected)]);
    }

    private const string FiveItemCollection = "Set k = New Collection: For i = 1 To 5: k.Add i: Next";

    // #7946, VB6 SP6 native and p-code. DatePart's Integer subtype is measured in
    // docs/vb6-fidelity-oracle/a-typed-selector-and-a-variant-one.md (#7843 regression guard).
    [Theory]
    [InlineData("Dim k As Collection, i As Integer", FiveItemCollection, "k.Count", "Is < 5.4", "Long", "else | 0")]
    [InlineData("Dim c As Currency", "c = 5", "CVar(c)", "Is < 5.00004", "Currency", "else | 0")]
    [InlineData("Dim n As Integer", "n = 10", "n / 2", "Is < \"10\"", "Double", "case | 0")]
    [InlineData("Dim v As Variant", "v = CSng(0.1)", "v", "0.1", "Single", "case | 0")]
    [InlineData("", "", "Chr(49) + \"0\"", "Is > 9", "String", "case | 0")]
    [InlineData("", "", "DatePart(\"d\", #1/5/2000#)", "4.6", "Integer", "else | 0")]
    public async Task A_measured_selector_preserves_its_type_and_takes_the_measured_branch(
        string declarations, string setup, string selector, string test, string type, string expected)
    {
        await Run(CaseProgram(declarations, setup + $"\n    Debug.Print TypeName({selector})", selector, test));

        AssertDebugLog([new Vb6Value(type), new Vb6Value(expected)]);
    }

    // #7946, VB6 SP6 native and p-code. A typed Count or Boolean keeps the arithmetic ceiling.
    [Theory]
    [InlineData("Dim k As Collection, i As Integer, m As Long", FiveItemCollection + ": m = 500000000", "k.Count * m")]
    [InlineData("Dim n As Integer", "n = 10", "(n = 10) * 20000 * 2")]
    public async Task A_measured_typed_result_overflows_in_arithmetic(string declarations, string setup, string expression)
    {
        var act = async () => await Run($"{declarations}\n{setup}\nDebug.Print {expression}\n");

        (await act.Should().ThrowAsync<VBRunTimeException>()).Which.Error.ErrNo.Should().Be(6);
    }

    // #7946, operator comparisons already use the measured numeric pair domains.
    [Theory]
    [InlineData("Dim c As Currency: c = 5", "CVar(c) < 5.00004", false)]
    [InlineData("Dim v As Variant: v = CSng(0.1)", "v = 0.1", true)]
    public async Task A_numeric_comparison_operator_keeps_its_measured_result(string setup, string expression, bool expected)
    {
        await Run($"{setup}\nDebug.Print {expression}\n");

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Fact]
    public async Task A_DateAdd_result_can_widen_past_the_Date_range()
    {
        // #7946, VB6 SP6 native and p-code. Regression guard for #7843.
        await Run("Debug.Print DateAdd(\"d\", 1, #1/1/2000#) + 2958465.5\n");

        debug.Should().ContainSingle().Which.Type.Should().Be(Vb6Value.ValueType.Double);
    }

    [Theory]
    [InlineData("CBool(5)")]
    [InlineData("IsNumeric(5)")]
    public async Task A_measured_typed_Boolean_intrinsic_overflows(string expression)
    {
        await Run($"On Error Resume Next\nDim x\nx = {expression} * 20000 * 2\nDebug.Print Err.Number\n");

        AssertDebugLog([new Vb6Value(6L)]);
    }

    // The round-two review's families, measured by the supervisor on vb6.exe as native code (the oracle's "Measured in the
    // review of round two"). Each is a source round two's rule got wrong. A Const is typed in Select Case, where it was
    // already right here; a member reached through a Variant is late-bound and a Variant's; an element of a Variant holding
    // a typed array is a Variant's; and an untyped ByRef parameter is a Variant, though it shares a typed variable.
    [Theory]
    [InlineData("Const K = 5", "", "K", "4.6", "case | 0")]
    [InlineData("Const K = 5", "", "K", "\"a\"", "case | 13")]
    [InlineData("Const ID_OPEN = 1\n    Dim cmd", "cmd = \"1\"", "cmd", "ID_OPEN", "case | 0")]
    [InlineData("Dim a(1) As Integer, va", "a(0) = 5\n    va = a", "va(0)", "Is < 5.4", "case | 0")]
    public async Task A_round_two_review_row_reads_as_VB6_reads_it(string declarations, string setup, string selector, string test, string expected)
    {
        await Run(CaseProgram(declarations, setup, selector, test));

        AssertDebugLog([new Vb6Value(expected)]);
    }

    private const string LateBound = "Public Property Get P() As Integer\n    P = 5\nEnd Property\nPublic Function M() As Integer\n    M = 5\nEnd Function\n";

    [Theory]
    [InlineData("Dim vo\nSet vo = New Foo\nx = vo.P * 7000", "0 35000")]                // late-bound: a Variant's
    [InlineData("Dim vo\nSet vo = New Foo\nx = vo.M() * 7000", "0 35000")]
    [InlineData("Dim vo\nSet vo = New Foo\nWith vo\n    x = .P * 7000\nEnd With", "0 35000")]
    [InlineData("Dim o As Foo\nSet o = New Foo\nx = o.P * 7000", "6 ")]                // early-bound: typed
    public async Task A_member_reached_through_a_Variant_is_a_Variant(string program, string expected)
    {
        await RunClasses($"On Error Resume Next\nDim x\n{program}\nDebug.Print Err.Number & \" \" & x\n", ("Foo", LateBound));

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Fact]
    public async Task A_late_bound_selector_is_a_Variant_one()
    {
        // `Case Is > "a"` against a typed Integer is 13; against the late-bound `vo.P` it is Case Else, Err 0.
        await RunClasses(CaseProgram("Dim vo", "Set vo = New Foo", "vo.P", "Is > \"a\""), ("Foo", LateBound));

        AssertDebugLog([new Vb6Value("else | 0")]);
    }

    [Fact]
    public async Task An_untyped_ByRef_parameter_sharing_a_typed_variable_is_a_Variant_selector()
    {
        await Run("Dim q As Integer\nq = 5\nG q\nSub G(p)\n    On Error Resume Next\n    Dim r As String\n    r = \"none\"\n"
            + "    Select Case p\n    Case Is > \"a\"\n        r = \"case\"\n    Case Else\n        r = \"else\"\n    End Select\n"
            + "    Debug.Print r & \" | \" & Err.Number\nEnd Sub\n");

        AssertDebugLog([new Vb6Value("else | 0")]);
    }

    // The review of #1005 (2026-10-14): a parameter, return, variable or field declared as a class, an Enum or a Collection
    // is typed, and one declared As Object is late-bound, so its members' results are Variants. Generated from the probe
    // and its log, native and p-code agreeing (the oracle's "What a class, an Enum or an Object declaration reads as").
    // A source holding 5 is tried against `Case 4.6` (typed converts 4.6 into 5: "eq"), against `Case Is < 5.4` (typed
    // converts 5.4 into 5: "ge"), and times a typed multiplier past its ceiling (typed overflows: 6). Not pinned: `As
    // Collection` and a local `Dim o As Object`, which HexIDE does not declare yet, and `Property Get Q() As MyEnum`,
    // whose `Q = mFive` reads another module's Enum member unqualified, Empty here (#889).
    private const string DeclaredDeclarations =
        "Public Enum MyEnum\n    mA = 1\n    mFive = 5\nEnd Enum\nPrivate Type TE\n    c As MyEnum\nEnd Type\n"
        + "Const MK = 5\nConst MKL As Long = 5\n";

    private const string DeclaredFunctions =
        "Function NewFoo() As Foo\n    Set NewFoo = New Foo\nEnd Function\n"
        + "Function GetFoo() As Foo\n    Set GetFoo = New Foo\nEnd Function\n"
        + "Function GetColor() As MyEnum\n    GetColor = mFive\nEnd Function\n"
        + "Function GetObj() As Object\n    Set GetObj = New Foo\nEnd Function\n"
        + "Function Coll5() As Collection\n    Dim k As Collection, i As Integer\n    Set k = New Collection\n"
        + "    For i = 1 To 5\n        k.Add i\n    Next\n    Set Coll5 = k\nEnd Function\n";

    private const string DeclaredFoo =
        "Public N As MyEnum\nPublic Property Get P() As Integer\n    P = 5\nEnd Property\n"
        + "Public Property Get Q() As MyEnum\n    Q = mFive\nEnd Property\n";

    [Theory]
    [InlineData("", "", "Dim s As Foo\n    Set s = New Foo", "s.P", "int", "eq err 0; ge err 0; *7000: err 6 Empty")]   // s.P, Dim s As Foo
    [InlineData("s As Foo", "NewFoo()", "", "s.P", "int", "eq err 0; ge err 0; *7000: err 6 Empty")]   // s.P, s As Foo
    [InlineData("ByVal s As Foo", "NewFoo()", "", "s.P", "int", "eq err 0; ge err 0; *7000: err 6 Empty")]   // s.P, ByVal s As Foo
    [InlineData("", "", "", "GetFoo().P", "int", "eq err 0; ge err 0; *7000: err 6 Empty")]   // GetFoo().P, Function GetFoo() As Foo
    [InlineData("c As MyEnum", "mFive", "", "c", "long", "eq err 0; ge err 0; *500000000: err 6 Empty")]   // c, c As MyEnum given mFive
    [InlineData("ByVal c As MyEnum", "mFive", "", "c", "long", "eq err 0; ge err 0; *500000000: err 6 Empty")]   // c, ByVal c As MyEnum given mFive
    [InlineData("", "", "", "GetColor()", "long", "eq err 0; ge err 0; *500000000: err 6 Empty")]   // GetColor(), Function GetColor() As MyEnum
    [InlineData("", "", "Dim e As MyEnum\n    e = mFive", "e", "long", "eq err 0; ge err 0; *500000000: err 6 Empty")]   // e, Dim e As MyEnum
    [InlineData("", "", "Dim t As TE\n    t.c = mFive", "t.c", "long", "eq err 0; ge err 0; *500000000: err 6 Empty")]   // t.c, c As MyEnum in a Type
    [InlineData("", "", "Dim f As Foo\n    Set f = New Foo\n    f.N = mFive", "f.N", "long", "eq err 0; ge err 0; *500000000: err 6 Empty")]   // f.N, Public N As MyEnum in Foo
    [InlineData("o As Object", "NewFoo()", "", "o.P", "int", "ne err 0; lt err 0; *7000: err 0 Long")]   // o.P, o As Object
    [InlineData("ByVal o As Object", "NewFoo()", "", "o.P", "int", "ne err 0; lt err 0; *7000: err 0 Long")]   // o.P, ByVal o As Object
    [InlineData("", "", "", "GetObj().P", "int", "ne err 0; lt err 0; *7000: err 0 Long")]   // GetObj().P, Function GetObj() As Object
    [InlineData("o As Variant", "NewFoo()", "", "o.P", "int", "ne err 0; lt err 0; *7000: err 0 Long")]   // o.P, o As Variant holding a Foo
    [InlineData("", "", "", "mFive", "long", "eq err 0; ge err 0; *500000000: err 6 Empty")]   // mFive, an Enum member
    [InlineData("", "", "Const K = 5", "K", "int", "eq err 0; ge err 0; *7000: err 6 Empty")]   // K, Const K = 5
    [InlineData("", "", "Const KI As Integer = 5", "KI", "int", "eq err 0; ge err 0; *7000: err 6 Empty")]   // KI, Const KI As Integer = 5
    [InlineData("", "", "", "MK", "int", "eq err 0; ge err 0; *7000: err 6 Empty")]   // MK, a module Const MK = 5
    [InlineData("", "", "", "MKL", "long", "eq err 0; ge err 0; *500000000: err 6 Empty")]   // MKL, a module Const MKL As Long = 5
    public async Task A_class_Enum_or_Object_declaration_reads_as_VB6_reads_it(string parameters, string argument, string setup, string expression, string kind, string expected)
    {
        var (type, multiplier) = kind == "int" ? ("Integer", "7000") : ("Long", "500000000");
        await RunClasses(DeclaredDeclarations + $"R {argument}\nSub R({parameters})\n    On Error Resume Next\n    Dim r As String, x, m As {type}\n    m = {multiplier}\n    {setup}\n"
            + $"    r = \"?\"\n    Select Case {expression}\n        Case 4.6\n            r = \"eq\"\n        Case Else\n            r = \"ne\"\n    End Select\n"
            + "    r = r & \" err \" & Err.Number\n    Err.Clear\n"
            + $"    Select Case {expression}\n        Case Is < 5.4\n            r = r & \"; lt\"\n        Case Else\n            r = r & \"; ge\"\n    End Select\n"
            + "    r = r & \" err \" & Err.Number\n    Err.Clear\n"
            + $"    x = {expression} * m\n    r = r & \"; *{multiplier}: err \" & Err.Number & \" \" & TypeName(x)\n    Debug.Print r\nEnd Sub\n"
            + DeclaredFunctions, ("Foo", DeclaredFoo));

        AssertDebugLog([new Vb6Value(expected)]);
    }
}
