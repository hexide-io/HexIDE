using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// <c>Str</c> puts a space before a Date or a Boolean from a typed variable's own storage, and from nothing else (#8138). VB6 SP6, native and
/// p-code alike, on 2026-12-26: 17 places, each with a Date, True and False.
/// </summary>
public class StrOfADateOrBooleanTests : BaseVBTestFixture
{
    private static readonly (string Name, bool Space, string Setup, string Read)[] Places =
    [
        ("a variable", true, "Dim q As @: q = #", "q"),
        ("a module's", true, "g@ = #", "g@"),
        ("another module's", true, "Other.o@ = #", "Other.o@"),
        ("a Type's field", true, "Dim u As TT: u.f@ = #", "u.f@"),
        ("a Type's field in a With", true, "Dim u As TT: u.f@ = #: With u", ".f@"),
        ("an array's element", true, "Dim a(2) As @: a(1) = #", "a(1)"),
        ("a dynamic array's", true, "Dim a() As @: ReDim a(2): a(1) = #", "a(1)"),
        ("a field in an array", true, "Dim a(1) As TT: a(1).f@ = #", "a(1).f@"),
        ("a class's field", false, "Dim c As New Pe: c.F@ = #", "c.F@"),
        ("a class's property", false, "Dim c As New Pe: c.F@ = #", "c.P@"),
        ("a class's field, late bound", false, "Dim c As Object: Set c = New Pe: c.F@ = #", "c.F@"),
        ("a Function", false, "g@ = #", "Fn@()"),
        ("a Variant", false, "Dim v: v = #", "v"),
        ("a Variant element", false, "Dim w(1): w(1) = #", "w(1)"),
        ("a constant", false, "Const K As @ = #", "K"),
        ("itself", false, "", "#"),
        ("a conversion", false, "", "C@(#)"),
        ("parentheses", false, "Dim q As @: q = #", "(q)"),
    ];

    public static TheoryData<string, string, string, string, string> Rows()
    {
        var rows = new TheoryData<string, string, string, string, string>();
        foreach (var (type, value, text) in new[] { ("Date", "#1/2/2000#", "02/01/2000"), ("Boolean", "True", "True"), ("Boolean", "False", "False") })
            foreach (var (name, space, setup, read) in Places)
                rows.Add($"{value}, {name}", setup.Replace("#", value).Replace("@", type),
                    read.Replace("#", value).Replace("@", type == "Boolean" && read.StartsWith("C@", StringComparison.Ordinal) ? "Bool" : type), setup.EndsWith("With u", StringComparison.Ordinal) ? "End With" : "",
                    (space ? " " : "") + text);
        return rows;
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public async Task The_space_is_a_variables_own(string place, string setup, string read, string end, string expected)
    {
        using (VbLocale.Use(System.Globalization.CultureInfo.GetCultureInfo("en-GB")))
            await RunModulesAndClasses($"""
                Private Type TT
                    fDate As Date
                    fBoolean As Boolean
                End Type
                Public gDate As Date, gBoolean As Boolean
                Go
                Sub Go()
                    {setup}
                    Debug.Print Str({read}) & "|" & Str$({read})
                    {end}
                End Sub
                Function FnDate() As Date
                    FnDate = gDate
                End Function
                Function FnBoolean() As Boolean
                    FnBoolean = gBoolean
                End Function

                """, [("Other", "Public oDate As Date, oBoolean As Boolean\n")], [("Pe", """
                Public FDate As Date, FBoolean As Boolean
                Public Property Get PDate() As Date
                    PDate = FDate
                End Property
                Public Property Get PBoolean() As Boolean
                    PBoolean = FBoolean
                End Property

                """)]);

        debug.Should().Equal([new Vb6Value(expected + "|" + expected)], place);
    }
}
