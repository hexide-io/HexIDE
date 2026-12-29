using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// Measured SP6 native/p-code rows: https://github.com/hexide-io/HexIDE/issues/4679 (oracle PR #4686).
public class CollectionEnumeratorTests : BaseVBTestFixture
{
    private static string Enumerable(string kind, string returned = "items.[_NewEnum]", bool marked = true) => $$"""
        Private items As New Collection
        Private Sub Class_Initialize()
            items.Add "first"
            items.Add "second"
        End Sub
        Public {{kind}} NewEnum() As IUnknown
        {{(marked ? "Attribute NewEnum.VB_UserMemId = -4" : "")}}
            Set NewEnum = {{returned}}
        End {{(kind == "Function" ? "Function" : "Property")}}
        Public Sub AddItem()
            items.Add "third"
        End Sub
        """;

    [Theory]
    [InlineData("Bag", "Function", false)]
    [InlineData("Object", "Function", false)]
    [InlineData("Variant", "Function", false)]
    [InlineData("Bag", "Property Get", false)]
    [InlineData("Bag", "Function", true)]
    public async Task Class_walks_the_marked_member(string holder, string kind, bool add)
    {
        await RunClasses($$"""
            Dim b As New Bag, held As {{holder}}, item As Variant
            Set held = b
            For Each item In held
                Debug.Print item
                {{(add ? "If item = \"first\" Then b.AddItem" : "")}}
            Next
            """, ("Bag", Enumerable(kind)));
        AssertDebugLog(add ? ["first", "second", "third"] : ["first", "second"]);
    }

    // A function or property declared as the class itself was refused, with "For Each may only iterate over a collection object or an array", and that
    // ended the program (#9063). SP6 native/p-code: docs/vb6-fidelity-oracle/what-for-each-takes-by-declared-type.md.
    [Theory]
    [InlineData("Made()")]
    [InlineData("Made")]
    [InlineData("Prop")]
    [InlineData("Module1.Made()")]
    [InlineData("h.Made()")]
    [InlineData("h.Prop")]
    [InlineData("h.Field")]
    [InlineData("AsObject()")]
    [InlineData("AsVariant()")]
    [InlineData("Helper.Third()")]
    public async Task The_result_of_a_function_declared_as_the_class_is_walked(string walked)
    {
        const string members = "Public Function Made() As Bag\nSet Made = New Bag\nEnd Function\nPublic Property Get Prop() As Bag\nSet Prop = New Bag\nEnd Property\n";
        await RunModulesAndClasses(members + $"""
            Public Function AsObject() As Object
            Set AsObject = New Bag
            End Function
            Public Function AsVariant() As Variant
            Set AsVariant = New Bag
            End Function
            Dim h As New Holder, item As Variant
            Set h.Field = New Bag
            For Each item In {walked}
                Debug.Print item
            Next
            """, [("Helper", "Public Function Third() As Bag\nSet Third = New Bag\nEnd Function")],
            [("Bag", Enumerable("Function")), ("Holder", "Public Field As Bag\n" + members)]);
        AssertDebugLog(["first", "second"]);
    }

    // Any object compiles, and one that can't be walked raises 438 as the loop starts. A number, an Enum and a Type don't compile.
    [Theory]
    [InlineData("Plain", 438)]
    [InlineData("StdFont", 438)]
    [InlineData("Control", 424)]
    [InlineData("Form", 424)]
    [InlineData("StdPicture", 424)]
    [InlineData("IUnknown", 424)]
    [InlineData("Colour", 0)]
    [InlineData("Rec", 0)]
    [InlineData("Long", 0)]
    [InlineData("OLE_COLOR", 0)]
    public async Task A_result_that_cant_be_walked(string type, int number)
    {
        var made = number == 438 ? $"Set Made = New {type}\n" : "";
        var run = () => RunModulesAndClasses($"Public Enum Colour\nRed = 1\nEnd Enum\nPublic Type Rec\nV As Long\nEnd Type\nPublic Function Made() As {type}\n{made}End Function\n"
            + "Dim item As Variant\nFor Each item In Made()\nDebug.Print 1\nNext", [], [("Plain", "Public X As Long")]);
        if (number > 0)
            (await run.Should().ThrowAsync<VBRunTimeException>()).Which.Error.ErrNo.Should().Be(number);
        else
            (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage("*For Each may only iterate over a collection object or an array*");
    }

    // SP6 native/p-code: docs/vb6-fidelity-oracle/rows-the-1368-rerun-overturned.md, #5976.
    // #4679 logged after the loop, where Next had already raised 92.
    [Theory]
    [InlineData("items.[_NewEnum]", false, false, 438)]
    [InlineData("Nothing", true, false, 451)]
    [InlineData("items", true, false, 451)]
    [InlineData("items.[_NewEnum]", false, true, 438)]
    [InlineData("Nothing", true, true, 451)]
    [InlineData("items", true, true, 451)]
    [InlineData(null, false, false, 438)]
    public async Task Invalid_class_enumeration_raises_its_error_before_Next_raises_92(
        string? returned, bool marked, bool resume, int number)
    {
        var bag = returned is null ? "Private items As New Collection" : Enumerable("Function", returned, marked);
        var code = $$"""
            Dim b As New Bag, item As Variant
            {{(resume ? "On Error Resume Next" : "")}}
            For Each item In b
                Debug.Print Err.Number
                Debug.Print IsEmpty(item)
            Next
            Debug.Print Err.Number
            """;
        if (resume)
        {
            await RunClasses(code, ("Bag", bag));
            AssertDebugLog([new Vb6Value((long)number), true, new Vb6Value(92L)]);
        }
        else
        {
            Func<Task> run = () => RunClasses(code, ("Bag", bag));
            var error = await run.Should().ThrowAsync<VBRunTimeException>();
            error.Which.Error.ErrNo.Should().Be(number);
        }
    }

    [Theory]
    [InlineData("TypeName(c.[_NewEnum])", "Unknown")]
    [InlineData("VarType(v)", "13")]
    [InlineData("IsObject(v)", "False")]
    [InlineData("c.[_NewEnum] Is c.[_NewEnum]", "False")]
    public async Task Enumerator_inspection(string expression, string expected)
    {
        await Run($$"""
            Dim c As New Collection, v As Variant
            Set v = c.[_NewEnum]
            Debug.Print CStr({{expression}})
            """);
        AssertDebugLog([new Vb6Value(expected)]);
    }

    [Theory]
    [InlineData("IUnknown", 0)]
    [InlineData("Variant", 0)]
    [InlineData("Object", 13)]
    public async Task Enumerator_set(string holder, int error)
    {
        await Run($$"""
            Dim c As New Collection, held As {{holder}}
            On Error Resume Next
            Set held = c.[_NewEnum]
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value((long)error)]);
    }

    [Fact]
    public async Task Enumerator_let_follows_p_code()
    {
        await Run("""
            Dim c As New Collection, v As Variant
            On Error Resume Next
            v = c.[_NewEnum]
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(13L)]);
    }

    [Fact]
    public async Task Enumerator_late_call_is_424()
    {
        await Run("""
            Dim c As New Collection, v As Variant
            Set v = c.[_NewEnum]
            On Error Resume Next
            v.Foo
            Debug.Print Err.Number
            """);
        AssertDebugLog([new Vb6Value(424L)]);
    }

    // SP6 native/p-code: docs/vb6-fidelity-oracle/rows-the-1368-rerun-overturned.md, #5976.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Direct_enumerator_loop_raises_13_before_Next_raises_92(bool populated, bool resume)
    {
        var code = $$"""
            Dim c As New Collection, held As IUnknown, item As Variant
            {{(populated ? "c.Add 10" : "")}}
            Set held = c.[_NewEnum]
            {{(resume ? "On Error Resume Next" : "")}}
            For Each item In held
                Debug.Print Err.Number
                Debug.Print IsEmpty(item)
            Next
            Debug.Print Err.Number
            """;
        if (resume)
        {
            await Run(code);
            AssertDebugLog([new Vb6Value(13L), true, new Vb6Value(92L)]);
        }
        else
        {
            Func<Task> run = () => Run(code);
            var error = await run.Should().ThrowAsync<VBRunTimeException>();
            error.Which.Error.ErrNo.Should().Be(13);
        }
    }
}
