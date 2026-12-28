using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>A member of a Variant that holds no object is error 424, whatever kind of value it holds and however the member is used, and 91 where it holds
/// Nothing (#8730). What stands in the brackets or to the right runs first, and a With takes the value without an error. Measured on VB6 SP6 as p-code for
/// each row here: docs/vb6-fidelity-oracle/a-member-of-a-variant-that-holds-no-object.md.</summary>
public class MemberOfNoObjectTests : BaseVBTestFixture
{
    private static readonly string[] Held =
    [
        "v = 5", "v = 5&", "v = 5!", "v = 5#", "v = 5@", "v = CDec(5)", "v = CByte(5)", "v = True", "v = Now", "v = CVErr(5)", "v = \"five\"", "v = Null", "v = Empty",
        "v = Array(1, 2)", "Set v = Nothing",
    ];

    [Theory]
    [InlineData("w = v.T")]
    [InlineData("w = v.T(F(1))", "F1 ")]
    [InlineData("Set w = v.T")]
    [InlineData("s = v.T")]
    [InlineData("s = s & v.T")]
    [InlineData("w = F(1) + v.T", "F1 ")]
    [InlineData("w = v.T + F(1)")]          // native runs F first
    [InlineData("w = v.T.U")]
    [InlineData("w = v!k")]
    [InlineData("v.T = F(1)", "F1 ")]
    [InlineData("v.T(F(1)) = F(2)", "F2 F1 ")]     // VB6 runs F(1) first: #8271
    [InlineData("Set v.T = G(1)", "G1 ")]
    [InlineData("v.T.U = F(1)", "F1 ")]
    [InlineData("v!k = F(1)", "F1 ")]
    [InlineData("v.T")]
    [InlineData("v.T F(1)", "F1 ")]
    [InlineData("Call v.T(F(1))", "F1 ")]
    [InlineData("v.T.U F(1)")]                    // VB6 runs F first: #8271
    [InlineData("If v.T Then\nCalled = Called & \"then \"\nEnd If", "then ")]
    [InlineData("Take v.T")]
    [InlineData("With v\nNote\nw = .T\nEnd With", "With:0 ")]
    [InlineData("With v\nNote\n.T = F(1)\nEnd With", "With:0 F1 ")]
    [InlineData("With v.T\nNote\nEnd With", "With:424 ", true)]
    public async Task Any_use_of_one_is_error_424_and_91_for_Nothing(string use, string ran = "", bool cleared = false)
    {
        var program = new System.Text.StringBuilder("Dim Called As String\n");
        for (var i = 0; i < Held.Length; i++)
            program.Append($"Sub P{i}()\nDim v As Variant, w As Variant, s As String\n{Held[i]}\nw = \"w0\": s = \"s0\": Called = \"\"\nOn Error Resume Next\n{use}\n"
                + "Debug.Print CStr(Err.Number) & \"|\" & Called & \"|\" & w & \"|\" & s\nEnd Sub\n");
        program.Append("""
            Function F(ByVal n As Integer) As Integer
                Called = Called & "F" & n & " "
                F = n
            End Function
            Function G(ByVal n As Integer) As Collection
                Called = Called & "G" & n & " "
                Set G = New Collection
            End Function
            Sub Take(ByVal p As Variant)
                Called = Called & "Take "
            End Sub
            Sub Note()
                Called = Called & "With:" & Err.Number & " "
                Err.Clear
            End Sub

            """);
        for (var i = 0; i < Held.Length; i++)
            program.Append($"P{i}\n");

        await Run(program.ToString());

        debug.Select((line, i) => $"{Held[i]}: {line.Value}").Should().Equal(Held.Select(held =>
        {
            var error = held == "Set v = Nothing" ? "91" : "424";
            return $"{held}: {(cleared ? "0" : error)}|{ran.Replace("424", error)}|w0|s0";
        }));
    }
}
