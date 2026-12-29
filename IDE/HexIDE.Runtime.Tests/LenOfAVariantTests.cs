using System.Globalization;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// <c>Len</c> and <c>LenB</c> of a Variant expression are the length of its text, whatever it holds (#8823). Every row is VB6 SP6's, native
/// and p-code alike, measured on 2026-12-25 under en-GB: docs/vb6-fidelity-oracle/len-and-lenb-of-a-variant-expression.md. <c>v</c> holds 77 unless
/// the row sets it.
/// </summary>
public class LenOfAVariantTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("Len(v)", "2")]
    [InlineData("Len((v))", "2")]
    [InlineData("Len(CVar(5))", "1")]
    [InlineData("Len(v + 1)", "2")]
    [InlineData("Len(1 + v)", "2")]
    [InlineData("Len(-v)", "3")]
    [InlineData("Len(v * 2.5)", "5")]
    [InlineData("Len(Not v)", "3")]
    [InlineData("Len(v And 5)", "1")]
    [InlineData("Len(v Mod 5)", "1")]
    [InlineData("Len(v = 77)", "4")]
    [InlineData("Len(v & 1)", "3")]
    [InlineData("Len(c!A)", "1")]
    [InlineData("Len(c(\"A\"))", "1")]
    [InlineData("Len(c.Item(\"A\"))", "1")]
    [InlineData("Len(c!Total)", "3")]
    [InlineData("Len(c!A + 1)", "1")]
    [InlineData("Len(o!A)", "1")]
    [InlineData("Len(c!Sub!A)", "2")]
    [InlineData("Len(h.V)", "4")]
    [InlineData("Len(h2.V)", "0")]
    [InlineData("Len(Int(v))", "2")]
    [InlineData("Len(Abs(v))", "2")]
    [InlineData("Len(Round(v, 1))", "2")]
    [InlineData("Len(IIf(True, 123, 4))", "3")]
    [InlineData("Len(Choose(1, 55, 6))", "2")]
    [InlineData("Len(Array(12, 3)(0))", "2")]
    [InlineData("LenB(v)", "4")]
    [InlineData("LenB(v + 1)", "4")]
    [InlineData("LenB(c!A)", "2")]
    [InlineData("Len(v)", "10", "v = #1/2/2000#")]
    [InlineData("Len(v + 1)", "10", "v = #1/2/2000#")]
    [InlineData("Len(v)", "3", "v = 1.5")]
    [InlineData("Len(v)", "4", "v = True")]
    [InlineData("Len(Not v)", "5", "v = True")]
    [InlineData("Len(v + 1)", "Null", "v = Null")]
    public async Task Of_a_Variant_it_is_the_length_of_the_text(string expression, string expected, string set = "")
    {
        await RunHere(expression, set);

        AssertDebugLog([new Vb6Value(expected == "Null" ? expected : "Long " + expected)]);
    }

    [Theory]
    [InlineData("Len(l + 1)")]
    [InlineData("Len(h.N)")]
    [InlineData("LenB(l + 1)")]
    public async Task Of_a_typed_expression_it_does_not_compile(string expression) =>
        (await FluentActions.Awaiting(() => RunHere(expression, "")).Should().ThrowAsync<VBCompileErrorException>())
            .WithMessage("*Variable required - can't assign to this expression");

    private async Task RunHere(string expression, string set)
    {
        using var culture = VbLocale.Use(CultureInfo.GetCultureInfo("en-GB"));
        await RunClasses($"""
            Go
            Sub Go()
                Dim v As Variant, l As Long, c As New Collection, s As New Collection, o As Object, h As New Holder, h2 As New Holder, r As Variant
                v = 77: l = 6: s.Add 11, "A": c.Add 5, "A": c.Add 2.5, "Total": c.Add s, "Sub": Set o = c: h.V = 1234: h.N = 5
                {set}
                r = {expression}
                If IsNull(r) Then Debug.Print "Null" Else Debug.Print TypeName(r) & " " & r
            End Sub
            """, ("Holder", "Public V As Variant, N As Long\n"));
    }
}
