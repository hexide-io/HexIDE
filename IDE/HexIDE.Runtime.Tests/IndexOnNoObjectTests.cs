using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// An index on a variable that holds neither an array nor an object, as <c>rs("Name")</c> does after an open that failed
/// (#8052). Every row was run on VB6 SP6, native and p-code agreeing, on 2026-12-23
/// (docs/vb6-fidelity-oracle/an-index-on-a-variable-that-holds-no-object.md).
/// </summary>
public class IndexOnNoObjectTests : BaseVBTestFixture
{
    private const string Module = """
        Public mO As Object
        Public mV As Variant
        Public Ran As Long
        Function Bump() As Long
            Ran = Ran + 1
            Bump = 2
        End Function
        Function Twice(ByVal n As Long) As Long
            Twice = n * 2
        End Function
        Function PO(ByVal p As Object) As Variant
            PO = p(2)
        End Function
        Function PV(p As Variant) As Variant
            PV = p(2)
        End Function
        Sub Store(p As Variant)
            p(Bump()) = 1
        End Sub
        Sub StoreObject(p)
            Set p(Bump()) = Nothing
        End Sub
        Function Omitted(Optional p As Variant) As Variant
            Omitted = p(2)
        End Function
        Function OmittedLet(Optional p As Variant) As Variant
            p(2) = 5
        End Function
        Function OmittedObject(Optional p As Object) As Variant
            OmittedObject = p(2)
        End Function
        Function FV(Optional ByVal n As Long = 0) As Variant
            If n = 0 Then
                FV = FV(1) + 1
            Else
                FV = 40 + n
            End If
        End Function
        Function FO(Optional ByVal n As Long = 0) As Object
            Dim x As Variant
            If n = 0 Then
                x = FO(1)
            Else
                Ran = Ran + 10
            End If
        End Function
        Sub Take(ByVal p As Variant)
        End Sub

        """;

    private static readonly (string Declared, long Error)[] Holding =
    [
        ("Dim q As Object", 91), ("Dim q As Collection", 91), ("Dim q As Variant: Set q = Nothing", 91),
        ("Dim q As Variant", 13), ("Dim q As Variant: q = Null", 13), ("Dim q As Variant: q = 5", 13), ("Dim q As Variant: q = \"abc\"", 13),
    ];

    private static readonly string[] Uses =
    [
        "x = q(2)", "Set y = q(2)", "x = q(2).Key", "q(2).Key = 5", "q(2).Go", "If q(2) Then x = 1", "q(2) = 5",
        "Set q(2) = New Collection", "Take q(2)", "x = q(\"Name\")", "q(\"Name\") = 5",
    ];

    public static TheoryData<string, string, long> EveryUse()
    {
        var rows = new TheoryData<string, string, long>();
        foreach (var (declared, error) in Holding)
            foreach (var use in Uses)
                rows.Add(declared, use, error);
        return rows;
    }

    [Theory]
    [MemberData(nameof(EveryUse))]
    public async Task An_index_on_no_object_is_an_error_the_program_can_trap(string declared, string use, long error)
    {
        await Statement(declared, use);
        AssertDebugLog([new Vb6Value(error), new Vb6Value(0L)]);
    }

    [Theory]
    [InlineData("", "x = mO(2)", 91, 0)]
    [InlineData("", "mO(2) = 5", 91, 0)]
    [InlineData("Set mV = Nothing", "x = mV(2)", 91, 0)]
    [InlineData("Set mV = Nothing", "mV(2) = 5", 91, 0)]
    [InlineData("", "x = PO(Nothing)", 91, 0)]
    [InlineData("Dim q As Variant: Set q = Nothing", "x = PV(q)", 91, 0)]
    [InlineData("Dim q As Variant", "x = PV(q)", 13, 0)]
    [InlineData("", "x = Omitted()", 13, 0)]
    [InlineData("", "x = OmittedLet()", 13, 0)]
    [InlineData("", "x = OmittedObject()", 91, 0)]
    [InlineData("Dim q As Object", "x = q(1, 2)", 91, 0)]
    [InlineData("Dim q As Object", "q(1, 2) = 5", 91, 0)]
    [InlineData("Dim q As Variant", "x = q(1, 2)", 13, 0)]
    [InlineData("Dim q As Object", "x = q(1)(2)", 91, 0)]
    [InlineData("Dim q As Variant", "x = q(1)(2)", 13, 0)]
    // The index and the value are worked out before the error.
    [InlineData("Dim q As Object", "x = q(Bump())", 91, 1)]
    [InlineData("Dim q As Object", "q(Bump()) = 5", 91, 1)]
    [InlineData("Dim q As Variant", "x = q(Bump())", 13, 1)]
    [InlineData("Dim q As Variant", "q(Bump()) = 5", 13, 1)]
    [InlineData("Dim q As Object", "q(2) = Bump()", 91, 1)]
    [InlineData("Dim q As Variant", "q(2) = Bump()", 13, 1)]
    [InlineData("Dim q As Object", "Set q(Bump()) = New Collection", 91, 1)]
    [InlineData("Dim q As Collection", "x = q(Bump())", 91, 1)]
    [InlineData("Dim q As Collection", "q(Bump()) = 5", 91, 1)]
    [InlineData("Dim q As Collection", "Set q(Bump()) = New Collection", 91, 1)]
    [InlineData("Dim q As Object", "x = q(1 / Ran)", 11, 0)]
    [InlineData("Dim q As Collection", "x = q(1 / Ran)", 11, 0)]
    [InlineData("Dim q As Collection", "q(1 / Ran) = 5", 11, 0)]
    // A ByRef Variant sharing a variable of the caller's that has a scalar type.
    [InlineData("Dim n As Long", "x = PV(n)", 13, 0)]
    [InlineData("Dim n As Long", "Store n", 13, 1)]
    [InlineData("Dim n As String", "Store n", 13, 1)]
    [InlineData("Dim n As Long", "StoreObject n", 13, 1)]
    // A local comes before a procedure or a built-in of its name.
    [InlineData("Dim Twice As Object", "x = Twice(2)", 91, 0)]
    [InlineData("Dim Twice As Variant", "x = Twice(2)", 13, 0)]
    [InlineData("Dim Hex As Object", "x = Hex(255)", 91, 0)]
    [InlineData("Dim Hex As Variant", "x = Hex(255)", 13, 0)]
    // Every other kind of value a Variant holds.
    [InlineData("Dim q As Variant: q = CVErr(5)", "x = q(2)", 13, 0)]
    [InlineData("Dim q As Variant: q = CVErr(5)", "q(2) = 1", 13, 0)]
    [InlineData("Dim q As Variant: q = CDec(5)", "x = q(2)", 13, 0)]
    [InlineData("Dim q As Variant: q = CDec(5)", "q(2) = 1", 13, 0)]
    [InlineData("Dim q As Variant: q = Date", "x = q(2)", 13, 0)]
    [InlineData("Dim q As Variant: q = True", "x = q(2)", 13, 0)]
    [InlineData("Dim q As Variant: q = CCur(5)", "x = q(2)", 13, 0)]
    [InlineData("Dim q As Variant: q = CDbl(5)", "x = q(2)", 13, 0)]
    [InlineData("Dim q As Variant: q = CByte(5)", "x = q(2)", 13, 0)]
    // Never declared, but given a value first.
    [InlineData("zz = 5", "x = zz(2)", 13, 0)]
    [InlineData("Set zz = Nothing", "zz(2) = 5", 91, 0)]
    // A Function's own name calls it, and what this one returns is Nothing, so the plain assignment is what raises.
    [InlineData("", "Set y = FO()", 91, 10)]
    public async Task Where_the_variable_is_and_what_runs_first(string declared, string use, long error, long ran)
    {
        await Statement(declared, use);
        AssertDebugLog([new Vb6Value(error), new Vb6Value(ran)]);
    }

    // The same through the variable's module (#8206).
    public static TheoryData<string, string, long> ThroughItsModule()
    {
        var rows = new TheoryData<string, string, long>();
        foreach (var (name, error) in new[] { ("Five", 13L), ("Unset", 13L), ("Nowhere", 91L), ("Items", 91L), ("Emptied", 91L) })
            foreach (var use in (string[])["x = q(Bump())", "q(Bump()) = 5", "Set q(Bump()) = New Collection", "x = q(Bump()).Key", "q(Bump()).Go"])
                rows.Add(name, use, error);
        return rows;
    }

    [Theory]
    [MemberData(nameof(ThroughItsModule))]
    public async Task So_is_an_index_on_a_variable_named_through_its_module(string name, string use, long error)
    {
        await RunModules($"""
            Sub Probe()
                Dim x As Variant
                Other.Five = 5
                Set Other.Emptied = Nothing
                On Error Resume Next
                {use.Replace("q(", $"Other.{name}(")}
                Debug.Print Err.Number
                Debug.Print Ran
            End Sub
            Probe

            """, ("Other", """
            Public Five As Variant, Unset As Variant, Emptied As Variant
            Public Nowhere As Object
            Public Items As Collection
            Public Ran As Long
            Public Function Bump() As Long
                Ran = Ran + 1
                Bump = 2
            End Function
            """));

        AssertDebugLog([new Vb6Value(error), new Vb6Value(1L)]);
    }

    // Reasoned from the variable named on its own: what it holds takes the index.
    [Theory]
    [InlineData("Set Other.Held = New Collection: Other.Held.Add 7: x = Other.Held(1)", "7")]
    [InlineData("Set Other.Items = New Collection: Other.Items.Add 8: x = Other.Items(1)", "8")]
    [InlineData("Other.Held = Array(4, 5): x = Other.Held(1)", "5")]
    [InlineData("Other.Held = Array(4, 5): Other.Held(1) = 9: x = Other.Held(1)", "9")]
    public async Task An_index_through_the_module_goes_to_what_the_variable_holds(string use, string expected)
    {
        await RunModules($"""
            Sub Probe()
                Dim x As Variant
                {use}
                Debug.Print CStr(x)
            End Sub
            Probe

            """, ("Other", "Public Held As Variant\nPublic Items As Collection\n"));

        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Fact]
    public async Task A_Functions_own_name_with_arguments_still_calls_it()
    {
        await Run(Module + "Debug.Print FV()\n");
        AssertDebugLog([new Vb6Value(42L)]);
    }

    // VB6 refuses these when it compiles, so On Error doesn't trap them.
    [Theory]
    [InlineData("Long", "q(2) = 5")]
    [InlineData("String", "q(2) = 5")]
    [InlineData("Long", "Set q(2) = New Collection")]
    [InlineData("Long", "x = q(2)")]
    public async Task An_index_on_a_scalar_variable_is_still_a_compile_error(string type, string use)
    {
        var run = () => Statement($"Dim q As {type}", use);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage("*Expected array*");
    }

    // A constant has no declared type of its own here, and VB6 refuses the same (measured, #8819).
    [Theory]
    [InlineData("q(2) = 5")]
    [InlineData("Set q(2) = New Collection")]
    public async Task An_index_on_a_constant_is_still_a_compile_error(string use)
    {
        var run = () => Statement("Const q = 1", use);
        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage("*Expected array*");
    }

    // A name nothing has assigned isn't a variable yet.
    [Fact]
    public async Task An_index_on_an_unknown_name_is_still_a_compile_error()
    {
        var run = () => Statement("", "x = zz(2)");
        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage("*Sub or Function not defined*");
    }

    private Task Statement(string declared, string use) => Run(Module + $"""
        Sub Probe()
            Dim x As Variant, y As Object
            {declared}
            On Error Resume Next
            {use}
            Debug.Print Err.Number
            Debug.Print Ran
        End Sub
        Probe

        """);
}
