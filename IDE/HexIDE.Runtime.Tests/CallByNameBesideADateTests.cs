using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// What <c>CallByName</c> gives is a Variant, whatever kind of call it is (#8138). So text from it beside a Date is 13 with + and -, where the same
/// text from <c>c.T</c> is read as a date by +. VB6 SP6, native and p-code alike, on 2026-12-26, under en-GB.
/// </summary>
public class CallByNameBesideADateTests : BaseVBTestFixture
{
    private const string Rows = """
        CallByName(c, "T", VbMethod) & #1/2/2000# => String 1/2/200002/01/2000
        #1/2/2000# & CallByName(c, "T", VbMethod) => String 02/01/20001/2/2000
        CallByName(c, "FString", VbGet) & dt => String 1/2/200002/01/2000
        CallByName(c, "T", VbMethod) & dt => String 1/2/200002/01/2000
        c.T & dt => String 1/2/200002/01/2000
        co.T & dt => String 1/2/200002/01/2000
        s & dt => String 1/2/200002/01/2000
        w & dt => String 1/2/200002/01/2000
        CallByName(c, "T", VbMethod) + #1/2/2000# => e13
        #1/2/2000# + CallByName(c, "T", VbMethod) => e13
        CallByName(c, "FString", VbGet) + dt => e13
        CallByName(c, "T", VbMethod) + dt => e13
        c.T + dt => Date 03/02/2100
        co.T + dt => e13
        s + dt => Date 03/02/2100
        w + dt => e13
        CallByName(c, "T", VbMethod) = #1/2/2000# => Boolean False
        #1/2/2000# = CallByName(c, "T", VbMethod) => Boolean False
        CallByName(c, "FString", VbGet) = dt => Boolean False
        CallByName(c, "T", VbMethod) = dt => Boolean False
        c.T = dt => Boolean False
        co.T = dt => Boolean False
        s = dt => Boolean False
        w = dt => Boolean False
        CallByName(c, "T", VbMethod) < #1/2/2000# => Boolean False
        #1/2/2000# < CallByName(c, "T", VbMethod) => Boolean True
        CallByName(c, "FString", VbGet) < dt => Boolean False
        CallByName(c, "T", VbMethod) < dt => Boolean False
        c.T < dt => Boolean False
        co.T < dt => Boolean False
        s < dt => Boolean False
        w < dt => Boolean False
        CallByName(c, "T", VbMethod) - #1/2/2000# => e13
        #1/2/2000# - CallByName(c, "T", VbMethod) => e13
        CallByName(c, "FString", VbGet) - dt => e13
        CallByName(c, "T", VbMethod) - dt => e13
        c.T - dt => e13
        co.T - dt => e13
        s - dt => e13
        w - dt => e13
        """;

    public static TheoryData<string, string> Each()
    {
        var rows = new TheoryData<string, string>();
        foreach (var row in Rows.Split('\n'))
            if (row.TrimEnd('\r').Split(" => ") is [var expression, var expected])
                rows.Add(expression, expected);
        return rows;
    }

    [Theory]
    [MemberData(nameof(Each))]
    public async Task Text_beside_a_Date(string expression, string expected)
    {
        using (VbLocale.Use(System.Globalization.CultureInfo.GetCultureInfo("en-GB")))
            await RunClasses($"""
                Go
                Sub Go()
                    Dim c As New Pe, co As Object, s As String, w As Variant, dt As Date, r As Variant
                    Set co = c: s = "1/2/2000": w = s: c.FString = s: dt = #1/2/2000#
                    On Error Resume Next
                    r = {expression}
                    If Err.Number Then Debug.Print "e" & Err.Number Else Debug.Print TypeName(r) & " " & r
                End Sub

                """, ("Pe", """
                Public FString As String
                Public Function T() As String
                    T = FString
                End Function

                """));

        AssertDebugLog([new Vb6Value(expected)]);
    }
}
