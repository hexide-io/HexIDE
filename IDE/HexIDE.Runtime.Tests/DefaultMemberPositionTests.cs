using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// Which member a class's <c>VB_UserMemId</c> line makes the default: the one it stands right under, whatever it's named (#8029).
/// Measured in VB6 SP6, native code and p-code alike, early and late bound (member-attributes-where-vb6-attaches-them-and-what-its-
/// ide-writes.md): <c>w</c> is a new <c>C1</c>, and <c>n = w</c> with <c>n As Long</c>. The rows marked "by the rule" follow from
/// that page's rule for every member attribute, and weren't run for this one.
/// </summary>
public class DefaultMemberPositionTests : BaseVBTestFixture
{
    private static string Get(string under) =>
        $"Public Property Get Value() As Long{under}\nValue = 42\nEnd Property\n";
    private const string Line = "Attribute Value.VB_UserMemId = 0";
    private const string Two = "Public Function A1() As Long\n{0}A1 = 1\nEnd Function\nPublic Function B1() As Long\nB1 = 2\nEnd Function\n";

    public static TheoryData<string, string> Rows() => new()
    {
        // Right under the declaration.
        { Get("\n" + Line), "42" },
        { Get("\n    " + Line), "42" }, // by the rule, as the next three are
        { Get(" ' a comment\n" + Line), "42" },
        { Get("\nAttribute Value.VB_Description = \"x\"\n" + Line), "42" },
        { Get("\r\n" + Line), "42" },
        // Anywhere else.
        { Get("\n\n" + Line), "error 438" },
        { Get("\n' a comment\n" + Line), "error 438" },
        { Get("\nValue = 1\n" + Line), "error 438" },
        { Get("\nAttribute Value.VB_Description = \"x\"\n\n" + Line), "error 438" }, // by the rule
        // By its place, and not by its name.
        { string.Format(Two, "Attribute B1.VB_UserMemId = 0\n"), "1" },
        { string.Format(Two, "Attribute Zz.VB_UserMemId = 0\n"), "1" },
        { string.Format(Two, "Attribute a1.vb_usermemid = 0\n"), "1" }, // by the rule
        // A variable has an attribute of its own, which goes by the name.
        { "Public V As Long\nAttribute V.VB_VarUserMemId = 0\nPrivate Sub Class_Initialize()\nV = 7\nEnd Sub\n", "7" },
        { "Public V As Long\nAttribute V.VB_UserMemId = 0\n", "error 438" },
        { "Attribute V.VB_VarUserMemId = 0\nPublic V As Long\n", "error 438" },
        { "Public A As Long, V As Long\nAttribute V.VB_VarUserMemId = 0\nPrivate Sub Class_Initialize()\nA = 3\nV = 7\nEnd Sub\n", "7" }, // by the rule
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public async Task The_line_counts_right_under_the_declaration(string source, string expected)
    {
        foreach (var held in new[] { "C1", "Object" })
        {
            await RunClasses($"Dim w As {held}, n As Long\nSet w = New C1\nOn Error Resume Next\nn = w\n"
                + "If Err.Number <> 0 Then Debug.Print \"error \" & Err.Number Else Debug.Print CStr(n)\n", ("C1", source));
            debug[^1].Should().Be(new Vb6Value(expected), "as {0}", held);
        }
    }

    // For Each's member is found the same way. Reasoned from the row above, and not measured apart from it.
    [Fact]
    public async Task So_does_For_Eachs()
    {
        const string source = "Private c As New Collection\nPublic Function Items() As IUnknown\nAttribute Other.VB_UserMemId = -4\n"
            + "Set Items = c.[_NewEnum]\nEnd Function\nPrivate Sub Class_Initialize()\nc.Add 5\nEnd Sub\n";
        await RunClasses("Dim w As New C1, x\nFor Each x In w\nDebug.Print x\nNext\n", ("C1", source));
        AssertDebugLog([new Vb6Value(5)]);
    }
}
