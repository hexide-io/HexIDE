using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>An operator beside an object whose default member gives an object in its turn, or Nothing (#8795). The table is what VB6 SP6 answered, native and p-code alike, on
/// 2026-12-25: docs/vb6-fidelity-oracle/an-object-used-as-a-value.md.</summary>
public class OperandWhoseDefaultIsAnObjectTests : BaseVBTestFixture
{
    // `HoV`'s default is a Variant that holds Nothing, `HoO`'s an Object that is Nothing, and `HoN`'s an object whose own default is 5. `v as ...` is how the variable is
    // declared. `Nothing` is a Variant that holds it, `oNothing` an object variable. The answers stand in the order of `Operators`, and `e13` is error 13.
    private const string Measured = """
        Nothing o HoV as class : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoV as class o Nothing : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        1 o HoV as class : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoV as class o 1 : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        Empty o HoV as class : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoV as class o Empty : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        Null o HoV as class : Null Null Null Null e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoV as class o Null : Null Null Null Null e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        oNothing o HoV as class : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoV as class o oNothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoV as class alone : e13 e13 e91 e13 e13
        Nothing o HoV as Object : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoV as Object o Nothing : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        1 o HoV as Object : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoV as Object o 1 : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        Empty o HoV as Object : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoV as Object o Empty : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        Null o HoV as Object : Null Null Null Null e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoV as Object o Null : Null Null Null Null e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        oNothing o HoV as Object : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoV as Object o oNothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoV as Object alone : e13 e13 e91 e13 e13
        Nothing o HoV as Variant : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoV as Variant o Nothing : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        1 o HoV as Variant : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        HoV as Variant o 1 : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        Empty o HoV as Variant : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        HoV as Variant o Empty : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        Null o HoV as Variant : Null Null Null Null e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        HoV as Variant o Null : Null Null Null Null e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        oNothing o HoV as Variant : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoV as Variant o oNothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoV as Variant alone : e13 e13 e13 e13 e13
        Nothing o HoO as Object : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoO as Object o Nothing : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        1 o HoO as Object : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoO as Object o 1 : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        Empty o HoO as Object : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoO as Object o Empty : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        Null o HoO as Object : Null Null Null Null e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoO as Object o Null : Null Null Null Null e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        oNothing o HoO as Object : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoO as Object o oNothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoO as Object alone : e13 e13 e91 e13 e13
        Nothing o HoO as Variant : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoO as Variant o Nothing : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        1 o HoO as Variant : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        HoO as Variant o 1 : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        Empty o HoO as Variant : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        HoO as Variant o Empty : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        Null o HoO as Variant : Null Null Null Null e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        HoO as Variant o Null : Null Null Null Null e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e13
        oNothing o HoO as Variant : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoO as Variant o oNothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoO as Variant alone : e13 e13 e13 e13 e13
        Nothing o HoN as class : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoN as class o Nothing : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        1 o HoN as class : 6 -4 5 0.2 0 1 1 15 False True True False 1 5 4 -5 -1 False
        HoN as class o 1 : 6 4 5 5 5 0 5 51 False True False True 1 5 4 -5 -5 False
        Empty o HoN as class : 5 -5 0 0 0 0 0 5 False True True False 0 5 5 -6 -1 False
        HoN as class o Empty : 5 5 0 e11 e11 e11 1 5 False True False True 0 5 5 -6 -6 False
        Null o HoN as class : Null Null Null Null Null Null Null 5 Null Null Null Null Null 5 Null Null 5 Null
        HoN as class o Null : Null Null Null Null Null Null Null 5 Null Null Null Null Null 5 Null Null -6 Null
        oNothing o HoN as class : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoN as class o oNothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoN as class alone : 10 5a True -5 -6
        Nothing o HoN as Object : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoN as Object o Nothing : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        1 o HoN as Object : 6 -4 5 0.2 0 1 1 15 False True True False 1 5 4 -5 -1 False
        HoN as Object o 1 : 6 4 5 5 5 0 5 51 False True False True 1 5 4 -5 -5 False
        Empty o HoN as Object : 5 -5 0 0 0 0 0 5 False True True False 0 5 5 -6 -1 False
        HoN as Object o Empty : 5 5 0 e11 e11 e11 1 5 False True False True 0 5 5 -6 -6 False
        Null o HoN as Object : Null Null Null Null Null Null Null 5 Null Null Null Null Null 5 Null Null 5 Null
        HoN as Object o Null : Null Null Null Null Null Null Null 5 Null Null Null Null Null 5 Null Null -6 Null
        oNothing o HoN as Object : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoN as Object o oNothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoN as Object alone : 10 5a True -5 -6
        Nothing o HoN as Variant : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        HoN as Variant o Nothing : e13 e13 e13 e13 e13 e13 e13 e13 e91 e91 e91 e91 e13 e13 e13 e13 e13 e91
        1 o HoN as Variant : e13 e13 e13 e13 e13 e13 e13 e13 False True True False e13 e13 e13 e13 e13 False
        HoN as Variant o 1 : e13 e13 e13 e13 e13 e13 e13 e13 False True False True e13 e13 e13 e13 e13 False
        Empty o HoN as Variant : e13 e13 e13 e13 e13 e13 e13 e13 False True True False e13 e13 e13 e13 e13 False
        HoN as Variant o Empty : e13 e13 e13 e13 e13 e13 e13 e13 False True False True e13 e13 e13 e13 e13 False
        Null o HoN as Variant : Null Null Null Null e13 e13 e13 e13 Null Null Null Null e13 e13 e13 e13 e13 Null
        HoN as Variant o Null : Null Null Null Null e13 e13 e13 e13 Null Null Null Null e13 e13 e13 e13 e13 Null
        oNothing o HoN as Variant : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoN as Variant o oNothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        HoN as Variant alone : e13 e13 e13 e13 e13
        """;

    private static readonly string[] Operators =
        ["+", "-", "*", "/", "\\", "Mod", "^", "&", "=", "<>", "<", ">", "And", "Or", "Xor", "Eqv", "Imp", "Like"];

    public static TheoryData<string, string> Rows() => Split(Measured);

    [Theory]
    [MemberData(nameof(Rows))]
    public async Task It_answers_as_VB6_does(string row, string expected)
    {
        var alone = row.EndsWith(" alone", StringComparison.Ordinal);
        var sides = row.Replace(" alone", "").Split(" o ");
        var holder = sides.Single(side => side.Contains(" as ")).Split(" as ");
        string Side(string side) => side.Contains(" as ") ? "ho" : side switch { "Nothing" => "v", "oNothing" => "o", "Empty" => "e", _ => side };
        string[] expressions = alone ? ["ho + ho", "ho & \"a\"", "ho = ho", "-ho", "Not ho"]
            : [.. Operators.Select(op => $"{Side(sides[0])} {op} {Side(sides[1])}")];

        await RunClasses($"""
            Go
            Sub Go()
                Dim ho As {(holder[1] == "class" ? holder[0] : holder[1])}, v As Variant, o As Object, e As Variant, r As Variant, t As String
                Set ho = New {holder[0]}: Set v = Nothing
                On Error Resume Next
                {string.Join("\n", expressions.Select(each => $"Err.Clear: r = {each}: t = t & Shown(r, Err.Number)"))}
                Debug.Print Trim(t)
            End Sub
            """ + Shown, Classes);

        AssertDebugLog([new Vb6Value(expected)]);
    }

    // The same with the object as the result of a Function or a Property Get, which follows the type it's declared with, as a variable does. The answers stand in the order of
    // `ResultExpressions`.
    private const string MeasuredResults = """
        Function As Object gives Nothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        Function As Object gives HoN : 6 6 5 False True True False 1 True 10 -5 -6 6
        Function As Object gives HoV : e13 e13 e13 e91 e91 e91 e91 e13 e91 e13 e13 e13 e13
        Function As Object gives Ho5 : 6 6 5 False True True False 1 True 10 -5 -6 6
        Function As Variant gives Nothing : e13 e13 e13 e91 e91 e91 e91 e13 e91 e13 e13 e13 e13
        Function As Variant gives HoN : e13 e13 e13 False True True False e13 e13 e13 e13 e13 e13
        Function As Variant gives HoV : e13 e13 e13 e91 e91 e91 e13 e13 e13 e13 e13 e13 e13
        Function As Variant gives Ho5 : 6 6 5 False True True False 1 True 10 -5 -6 6
        Function As HoN gives Nothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        Function As HoN gives HoN : 6 6 5 False True True False 1 True 10 -5 -6 6
        Function As HoV gives Nothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        Function As HoV gives HoV : e13 e13 e13 e91 e91 e91 e91 e13 e91 e13 e13 e13 e13
        Function As Ho5 gives Nothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        Function As Ho5 gives Ho5 : 6 6 5 False True True False 1 True 10 -5 -6 6
        Property Get As Object gives Nothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        Property Get As Object gives HoN : 6 6 5 False True True False 1 True 10 -5 -6 6
        Property Get As Object gives HoV : e13 e13 e13 e91 e91 e91 e91 e13 e91 e13 e13 e13 e13
        Property Get As Object gives Ho5 : 6 6 5 False True True False 1 True 10 -5 -6 6
        Property Get As Variant gives Nothing : e13 e13 e13 e91 e91 e91 e91 e13 e91 e13 e13 e13 e13
        Property Get As Variant gives HoN : e13 e13 e13 False True True False e13 e13 e13 e13 e13 e13
        Property Get As Variant gives HoV : e13 e13 e13 e91 e91 e91 e13 e13 e13 e13 e13 e13 e13
        Property Get As Variant gives Ho5 : 6 6 5 False True True False 1 True 10 -5 -6 6
        Property Get As HoN gives Nothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        Property Get As HoN gives HoN : 6 6 5 False True True False 1 True 10 -5 -6 6
        Property Get As HoV gives Nothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        Property Get As HoV gives HoV : e13 e13 e13 e91 e91 e91 e91 e13 e91 e13 e13 e13 e13
        Property Get As Ho5 gives Nothing : e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91 e91
        Property Get As Ho5 gives Ho5 : 6 6 5 False True True False 1 True 10 -5 -6 6
        """;

    private static readonly string[] ResultExpressions =
        ["G() + 1", "1 + G()", "G() & \"\"", "G() = 1", "G() = 5", "G() < 9", "G() Like \"a\"", "G() And 1", "G() = G()", "G() + G()", "-G()", "Not G()", "(G()) + 1"];

    public static TheoryData<string, string> ResultRows() => Split(MeasuredResults);

    [Theory]
    [MemberData(nameof(ResultRows))]
    public async Task A_result_counts_as_what_it_is_declared_as(string row, string expected)
    {
        var words = row.Split(" gives ");
        var (header, end) = words[0].StartsWith("Function", StringComparison.Ordinal) ? ("Function G()", "End Function") : ("Property Get G()", "End Property");

        await RunClasses($"""
            Go
            Sub Go()
                Dim r As Variant, t As String
                On Error Resume Next
                {string.Join("\n", ResultExpressions.Select(each => $"Err.Clear: r = {each}: t = t & Shown(r, Err.Number)"))}
                Debug.Print Trim(t)
            End Sub
            {header} As {words[0].Split(" As ")[1]}
                Set G = {(words[1] == "Nothing" ? "Nothing" : "New " + words[1])}
            {end}
            """ + Shown, Classes);

        AssertDebugLog([new Vb6Value(expected)]);
    }

    private static TheoryData<string, string> Split(string table)
    {
        var rows = new TheoryData<string, string>();
        foreach (var line in table.Split('\n'))
            rows.Add(line[..line.IndexOf(" : ", StringComparison.Ordinal)], line[(line.IndexOf(" : ", StringComparison.Ordinal) + 3)..].TrimEnd());
        return rows;
    }

    private const string Shown = """

        Function Shown(ByVal r As Variant, ByVal n As Long) As String
            If n <> 0 Then
                Shown = " e" & n
            ElseIf IsNull(r) Then
                Shown = " Null"
            Else
                Shown = " " & r
            End If
        End Function
        """;

    private static readonly (string, string)[] Classes =
    [
        ("HoV", Default("Variant", "Nothing")), ("HoO", Default("Object", "Nothing")), ("HoN", Default("Variant", "New Ho5")),
        ("Ho5", "Public Property Get D() As Variant\nAttribute D.VB_UserMemId = 0\nD = 5\nEnd Property\n"),
    ];

    private static string Default(string type, string value) =>
        $"Public Property Get D() As {type}\nAttribute D.VB_UserMemId = 0\nSet D = {value}\nEnd Property\n";
}
