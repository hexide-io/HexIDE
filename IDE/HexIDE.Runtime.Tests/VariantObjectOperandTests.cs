namespace HexIDE.Runtime.Tests;

/// <summary>
/// An object in an operator: a Variant's Nothing is 13 and its Collection 438, where anything declared As Object gives 91 and 450, and so does a
/// Variant everywhere else. Measured on vb6.exe SP6, native and p-code: docs/vb6-fidelity-oracle/what-parentheses-give-of-an-object.md (#8155).
/// </summary>
public class VariantObjectOperandTests : BaseVBTestFixture
{
    private const string Holders = """
        Private Type TT
        V As Variant
        O As Object
        End Type
        Private gK As Object
        Private Function GV() As Variant
        Set GV = gK
        End Function
        Private Function GO() As Object
        Set GO = gK
        End Function

        """;

    private const string Fields = """
        Public F As Variant
        Private m As Variant
        Public Property Get G() As Variant
        Set G = m
        End Property
        Public Property Set G(ByVal x As Variant)
        Set m = x
        End Property
        """;

    private const string Fill = """
        Dim v As Variant, o As Object, a(2) As Variant, oa(2) As Object, t As TT, h As New Hf, l As Object, c As New Collection, r As Variant, z As String
        Set v = gK: Set o = gK: Set a(1) = gK: Set oa(1) = gK: Set t.V = gK: Set t.O = gK: Set h.F = gK: Set h.G = gK: Set l = h: c.Add gK
        On Error Resume Next

        """;

    private static readonly string[] Operators = ["+", "-", "*", "/", "\\", "Mod", "^", "&", "And", "Or", "Xor", "Eqv", "Imp"];

    // The numbers that each statement raises with the object in `holder`: Nothing, a Collection, and a class without a default member.
    private async Task<string[][]> Errors(string holder, IEnumerable<string> statements)
    {
        var lines = string.Concat(statements.Select(statement => $"Err.Clear\n{statement.Replace("@", holder)}\nz = z & \" \" & Err.Number\n"));
        var calls = string.Concat(new[] { "Nothing", "New Collection", "New Pe" }.Select(held => $"Set gK = {held}: Set w = gK\nAsk w, w\n"));
        await RunClasses($"{Holders}Private Sub Ask(p As Variant, ByVal q As Variant)\n{Fill}{lines}Debug.Print z\nEnd Sub\nDim w As Variant\n{calls}",
            ("Hf", Fields), ("Pe", "Public Name As String\n"));
        return [.. written.ToString().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split(' '))];
    }

    private static string[][] All(int count, params string[] numbers) => [.. numbers.Select(number => Enumerable.Repeat(number, count).ToArray())];

    public static TheoryData<string> Variants => new("v", "(v)", "p", "q", "a(1)", "t.V", "h.F", "l.F", "l.G", "c(1)", "GV()", "(GV())");

    public static TheoryData<string> Objects => new("o", "(o)", "oa(1)", "t.O", "GO()", "(GO())");

    private static readonly string[] Operands =
        [.. Operators.Select(op => $"r = @ {op} 1"), .. Operators.Select(op => $"r = 1 {op} @"), "r = -@", "r = Not @", "r = @ + \"a\""];

    [Theory]
    [MemberData(nameof(Variants))]
    public async Task In_an_operator_a_Variants_Nothing_is_13_and_its_Collection_438(string holder) =>
        (await Errors(holder, Operands)).Should().BeEquivalentTo(All(Operands.Length, "13", "438", "438"), options => options.WithStrictOrdering());

    [Theory]
    [MemberData(nameof(Objects))]
    public async Task What_is_declared_As_Object_gives_91_and_450_there(string holder) =>
        (await Errors(holder, Operands)).Should().BeEquivalentTo(All(Operands.Length, "91", "450", "438"), options => options.WithStrictOrdering());

    [Theory]
    [MemberData(nameof(Variants))]
    public async Task Everywhere_else_a_Variants_are_91_and_450_too(string holder)
    {
        string[] places = ["r = (@ = 5)", "r = (@ <> 5)", "r = (@ < 5)", "r = (5 = @)", "r = (\"5\" Like @)", "If @ Then r = 1", "r = CStr(@)", "r = CLng(@)", "r = Len(@)", "r = Left(@, 1)"];
        (await Errors(holder, places)).Should().BeEquivalentTo(All(places.Length, "91", "450", "438"), options => options.WithStrictOrdering());
    }
}
