namespace HexIDE.Runtime.Tests;

/// <summary>
/// An object whose default member needs an index, where a value is wanted: an error that a program can trap. Measured on vb6.exe SP6, native and
/// p-code: docs/vb6-fidelity-oracle/what-parentheses-give-of-an-object.md (#174, #8155).
/// </summary>
public class DefaultMemberNeedingAnIndexTests : BaseVBTestFixture
{
    private const string PropertyGet = "Public Property Get Item(ByVal k As Variant) As Variant\nAttribute Item.VB_UserMemId = 0\nItem = 7\nEnd Property\n";
    private const string Function = "Public Function Item(ByVal k As Variant) As Variant\nAttribute Item.VB_UserMemId = 0\nItem = 7\nEnd Function\n";
    private const string OnlyLet = "Public Property Let Item(ByVal v As Variant)\nAttribute Item.VB_UserMemId = 0\nEnd Property\n";

    private static readonly string[] Places =
        ["r = @", "r = @ & \"s\"", "r = @ + 1", "r = (@ = 7)", "r = CStr(@)", "r = Len(@)", "If @ Then r = 1"];

    private async Task<string> Errors(string member, string holder, IEnumerable<string> statements)
    {
        var lines = string.Concat(statements.Select(statement => $"Err.Clear\n{statement.Replace("@", holder)}\nz = z & \" \" & Err.Number\n"));
        await RunClasses($"""
            Private gK As Object
            Private Function GV() As Variant
            Set GV = gK
            End Function
            Private Function GO() As Object
            Set GO = gK
            End Function
            Private Sub FV(x)
            End Sub
            Private Sub FC(x As Collection)
            End Sub
            Private Sub Ask()
            Dim v As Variant, o As Object, r As Variant, z As String, c As New Collection
            Set v = gK: Set o = gK
            On Error Resume Next
            {lines}Debug.Print z
            End Sub
            Set gK = New Kx
            Ask

            """, ("Kx", member));
        return written.ToString().Trim();
    }

    public static TheoryData<string> Holders => new("v", "(v)", "GV()", "(GV())", "o", "(o)", "GO()", "(GO())");

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task It_is_449_wherever_a_value_is_wanted(string holder) =>
        (await Errors(PropertyGet, holder, Places)).Should().Be("449 449 449 449 449 449 449");

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task A_Function_is_450_for_a_Variant_in_an_operator(string holder)
    {
        var inOperator = holder.Contains('v', StringComparison.OrdinalIgnoreCase) ? "450 450" : "449 449";
        (await Errors(Function, holder, Places)).Should().Be($"449 {inOperator} 449 449 449 449");
    }

    [Theory]
    [MemberData(nameof(Holders))]
    public async Task A_property_without_a_Get_is_450(string holder) =>
        (await Errors(OnlyLet, holder, Places)).Should().Be("450 450 450 450 450 450 450");

    // In parentheses it's read where a value would be given. A call's Variant hands its object on (#8885).
    [Theory]
    [InlineData("(v)", "449 449 449 449")]
    [InlineData("(o)", "449 449 449 449")]
    [InlineData("(GO())", "449 449 449 449")]
    [InlineData("(GV())", "0 0 0 0")]
    [InlineData("v", "0 0 0 0")]
    public async Task In_parentheses_it_is_449_where_the_value_is_given(string holder, string errors) =>
        (await Errors(PropertyGet, holder, ["r = TypeName(@)", "FV @", "r = Array(@)", "c.Add @"])).Should().Be(errors);
}
