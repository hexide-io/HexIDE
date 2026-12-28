using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// VB6 SP6, native and p-code, measured in the 2026-12-23 table in https://github.com/hexide-io/HexIDE/issues/8186.
public class ForwardedMissingArgumentTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("a", "Inspect v")]
    [InlineData("Optional a", "Inspect v")]
    [InlineData("Optional a = 5", "Inspect v")]
    [InlineData("Optional a = 5", "Inspect a:=v")]
    [InlineData("Optional a As Variant = \"d\"", "Inspect v")]
    [InlineData("Optional ByVal a = 5", "Call Inspect((v))")]
    public async Task Variant_parameter_keeps_Missing(string parameter, string call)
    {
        await Run($"""
            Sub Forward(Optional v)
                {call}
            End Sub
            Sub Inspect({parameter})
                Debug.Print IsMissing(a)
                Debug.Print TypeName(a)
            End Sub
            Forward
            """);

        AssertDebugLog([true, "Error"]);
    }

    [Theory]
    [InlineData("Optional a", true, "Error", null)]
    [InlineData("Optional a = 5", false, "Integer", "5")]
    [InlineData("Optional a As Variant = \"d\"", false, "String", "d")]
    [InlineData("Optional ByVal a = 5", false, "Integer", "5")]
    public async Task Trailing_omission_still_uses_the_parameter_default(string parameter, bool missing, string type, string? value)
    {
        await Run($"""
            Sub Inspect({parameter})
                Debug.Print IsMissing(a)
                Debug.Print TypeName(a)
                If Not IsMissing(a) Then Debug.Print CStr(a)
            End Sub
            Inspect
            """);

        AssertDebugLog(value is null ? [missing, type] : [missing, type, value]);
    }

    // #8186 and an-argument-left-out-is-an-error-value.md distinguish blanks from a supplied Missing.
    [Theory]
    [InlineData("result = bag.Item({0})", 0)]
    [InlineData("result = bag.Item({0})", 1)]
    [InlineData("result = bag.Item({0})", 2)]
    [InlineData("result = MakeBag()({0})", 0)]
    [InlineData("result = MakeBag()({0})", 1)]
    [InlineData("result = MakeBag()({0})", 2)]
    [InlineData("bag({0}) = 9", 0)]
    [InlineData("bag({0}) = 9", 1)]
    [InlineData("bag({0}) = 9", 2)]
    [InlineData("MakeBag()({0}) = 9", 0)]
    [InlineData("MakeBag()({0}) = 9", 1)]
    [InlineData("MakeBag()({0}) = 9", 2)]
    public async Task An_index_uses_its_default_only_when_the_call_omits_it(string call, int position)
    {
        string[] omitted = [", 2, 3", "1, , 3", "1, 2"];
        string[] supplied = ["v, 2, 3", "1, v, 3", "1, 2, v"];
        const string readIndexes = """
            If IsMissing(a) Then Debug.Print "missing" Else Debug.Print a
            If IsMissing(b) Then Debug.Print "missing" Else Debug.Print b
            If IsMissing(c) Then Debug.Print "missing" Else Debug.Print c
            """;

        await RunClasses($"""
            Private Function MakeBag() As Bag
                Set MakeBag = New Bag
            End Function
            Private Sub Forward(Optional v)
                Dim bag As New Bag
                Dim result
                {call.Replace("{0}", omitted[position], StringComparison.Ordinal)}
                {call.Replace("{0}", supplied[position], StringComparison.Ordinal)}
            End Sub
            Forward
            """, ("Bag", $"""
            Public Property Get Item(Optional a = 4, Optional b = 5, Optional c = 6)
            Attribute Item.VB_UserMemId = 0
                {readIndexes}
            End Property
            Public Property Let Item(Optional a = 4, Optional b = 5, Optional c = 6, ByVal assigned As Variant)
                {readIndexes}
                Debug.Print assigned
            End Property
            """));

        List<Vb6Value> expected = [position == 0 ? 4 : 1, position == 1 ? 5 : 2, position == 2 ? 6 : 3];
        var isLet = call.EndsWith(" = 9", StringComparison.Ordinal);
        if (isLet) expected.Add(9);
        expected.Add(position == 0 ? new Vb6Value("missing") : new Vb6Value(1));
        expected.Add(position == 1 ? new Vb6Value("missing") : new Vb6Value(2));
        expected.Add(position == 2 ? new Vb6Value("missing") : new Vb6Value(3));
        if (isLet) expected.Add(9);
        AssertDebugLog(expected);
    }

    [Theory]
    [InlineData("Both v, 1", true, false)]
    [InlineData("Both v, v", true, true)]
    [InlineData("Both 1, v", false, true)]
    [InlineData("Both 1", false, true)]
    public async Task Two_parameters_bind_independently(string call, bool first, bool second)
    {
        await Run($"""
            Sub Forward(Optional v)
                {call}
            End Sub
            Sub Both(a, Optional b)
                Debug.Print IsMissing(a)
                Debug.Print IsMissing(b)
            End Sub
            Forward
            """);

        AssertDebugLog([first, second]);
    }

    [Theory]
    [InlineData("Inspect 1, , 3")]
    [InlineData("Inspect 1, c:=3")]
    public async Task Interior_omission_takes_the_default(string call)
    {
        await Run($"""
            Sub Inspect(a, Optional b = 5, Optional c)
                Debug.Print a
                Debug.Print b
                Debug.Print c
            End Sub
            {call}
            """);

        AssertDebugLog([1, 5, 3]);
    }

    [Fact]
    public async Task Required_parameter_still_refuses_a_trailing_omission()
    {
        var run = () => Run("""
            Sub Inspect(a)
                Debug.Print "entered"
            End Sub
            Inspect
            """);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage("*Argument not optional*");
        AssertDebugLog([]);
    }

    [Theory]
    [InlineData("ByVal a As String", 13)]
    [InlineData("ByVal a As Integer", 13)]
    [InlineData("ByVal a As Single", 13)]
    [InlineData("ByVal a As Double", 13)]
    [InlineData("ByVal a As Currency", 13)]
    [InlineData("ByVal a As Byte", 13)]
    [InlineData("ByVal a As Date", 13)]
    [InlineData("ByVal a As Boolean", 13)]
    [InlineData("Optional ByVal a As String = \"def\"", 13)]
    [InlineData("Optional ByVal a As Integer = 7", 13)]
    [InlineData("Optional ByVal a As Single = 7", 13)]
    [InlineData("Optional ByVal a As Boolean = True", 13)]
    [InlineData("Optional ByVal a As String", 13)]
    [InlineData("Optional ByVal a As Long", 13)]
    [InlineData("Optional ByVal a As Date", 13)]
    [InlineData("ByVal a As Object", 424)]
    [InlineData("ByVal a As Collection", 424)]
    [InlineData("Optional ByVal a As Object", 424)]
    public async Task Typed_parameter_conversion_errors_are_trappable(string parameter, long error)
    {
        await Run($"""
            Sub Forward(Optional v)
                On Error Resume Next
                Inspect v
                Debug.Print Err.Number
            End Sub
            Sub Inspect({parameter})
                Debug.Print "entered"
            End Sub
            Forward
            """);

        AssertDebugLog([new Vb6Value(error)]);
    }

    // The omission controls come from #8186 and the oracle's "IsMissing and the shape of an omitted argument".
    [Theory]
    [InlineData("Optional ByVal a As String = \"def\"", "a", "def")]
    [InlineData("Optional ByVal a As Integer = 7", "CStr(a)", "7")]
    [InlineData("Optional ByVal a As Boolean = True", "CStr(a)", "True")]
    [InlineData("Optional ByVal a As String", "a", "")]
    [InlineData("Optional ByVal a As Long", "CStr(a)", "0")]
    [InlineData("Optional ByVal a As Date", "CStr(CDbl(a))", "0")]
    [InlineData("Optional ByVal a As Object", "TypeName(a)", "Nothing")]
    public async Task An_omitted_typed_parameter_uses_its_default(string parameter, string read, string expected)
    {
        await Run($"""
            Sub Inspect({parameter})
                Debug.Print {read}
            End Sub
            Inspect
            """);

        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task A_ByRef_write_reaches_the_missing_callers_slot()
    {
        await Run("""
            Sub Forward(Optional v)
                Overwrite v
                Debug.Print v
                Debug.Print IsMissing(v)
            End Sub
            Sub Overwrite(a)
                a = 3
            End Sub
            Forward
            """);

        AssertDebugLog([3, false]);
    }

    [Fact]
    public async Task Two_procedures_can_forward_the_same_missing_value()
    {
        await Run("""
            Sub Forward(Optional v)
                Relay v
            End Sub
            Sub Relay(a)
                Inspect a
            End Sub
            Sub Inspect(a)
                Debug.Print IsMissing(a)
            End Sub
            Forward
            """);

        AssertDebugLog([true]);
    }

    [Fact]
    public async Task Property_Let_receives_missing_as_its_value()
    {
        await RunClasses("""
            Sub Forward(Optional v)
                Dim obj As New Recipient
                obj.P = v
            End Sub
            Forward
            """, ("Recipient", """
            Public Property Let P(a)
                Debug.Print IsMissing(a)
            End Property
            """));

        AssertDebugLog([true]);
    }

    [Fact]
    public async Task Class_String_field_rejects_missing_as_a_type_mismatch()
    {
        await RunClasses("""
            Sub Forward(Optional v)
                Dim obj As New Recipient
                On Error Resume Next
                obj.S = v
                Debug.Print Err.Number
            End Sub
            Forward
            """, ("Recipient", "Public S As String"));

        AssertDebugLog([new Vb6Value(13L)]);
    }

    // What a blank does there isn't measured for every shape, such as a Property Let whose ParamArray would take the value.
    [Fact]
    public async Task A_blank_through_CallByName_is_refused_by_name()
    {
        Func<Task> run = () => RunClasses("""
            Sub Test()
                Dim obj As New Recipient
                CallByName obj, "Inspect", VbMethod, , 2
            End Sub
            Test
            """, ("Recipient", """
            Public Sub Inspect(Optional a = 1, Optional b = 1)
                Debug.Print a
            End Sub
            """));

        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*#4520*");
        AssertDebugLog([]);
    }

    [Theory]
    [InlineData("obj.Inspect v", "a")]
    [InlineData("late.Inspect v", "a")]
    [InlineData("CallByName obj, \"Inspect\", VbMethod, v", "a")]
    [InlineData("obj.Inspect v", "Optional a")]
    [InlineData("late.Inspect v", "Optional a")]
    [InlineData("CallByName obj, \"Inspect\", VbMethod, v", "Optional a")]
    [InlineData("obj.Inspect", "Optional a")]
    [InlineData("late.Inspect", "Optional a")]
    [InlineData("CallByName obj, \"Inspect\", VbMethod", "Optional a")]
    public async Task Class_method_receives_missing_through_each_call_route(string call, string parameter)
    {
        await RunClasses($"""
            Sub Forward(Optional v)
                Dim obj As New Recipient
                Dim late As Object
                Set late = obj
                {call}
            End Sub
            Forward
            """, ("Recipient", $"""
            Public Sub Inspect({parameter})
                Debug.Print IsMissing(a)
            End Sub
            """));

        AssertDebugLog([true]);
    }

    [Theory]
    [InlineData("obj.Inspect v", 13L)]
    [InlineData("late.Inspect v", 13L)]
    [InlineData("obj.Inspect", 0L)]
    [InlineData("late.Inspect", 0L)]
    public async Task Class_method_String_default_is_only_for_omission(string call, long error)
    {
        await RunClasses($"""
            Sub Forward(Optional v)
                Dim obj As New Recipient
                Dim late As Object
                Set late = obj
                On Error Resume Next
                {call}
                Debug.Print Err.Number
            End Sub
            Forward
            """, ("Recipient", """
            Public Sub Inspect(Optional ByVal a As String = "d")
                Debug.Print a
            End Sub
            """));

        if (error == 0)
            AssertDebugLog(["d", new Vb6Value(0L)]);
        else
            AssertDebugLog([new Vb6Value(error)]);
    }

    [Fact]
    public async Task Collection_Add_stores_missing_as_an_item()
    {
        await Run("""
            Sub Forward(Optional v)
                Dim c As New Collection
                c.Add "first"
                c.Add v
                Debug.Print c.Count
                Debug.Print IsMissing(c(2))
            End Sub
            Forward
            """);

        AssertDebugLog([new Vb6Value(2L), true]);
    }

    // Apply the measured direct Collection calls (#8186) to these two unmeasured dispatch routes.
    [Fact]
    public async Task Collection_CallByName_Add_stores_the_supplied_missing_item()
    {
        await Run("""
            Sub Forward(Optional v)
                Dim c As New Collection
                c.Add "first"
                CallByName c, "Add", VbMethod, v
                Debug.Print c.Count, IsMissing(c(2))
            End Sub
            Forward
            """);

        AssertDebugLog([new Vb6Value(2L), true]);
    }

    [Fact]
    public async Task Indexing_a_returned_Collection_with_Missing_raises_5()
    {
        await Run("""
            Private Function MakeCollection() As Collection
                Dim c As New Collection
                c.Add "first"
                Set MakeCollection = c
            End Function
            Sub Forward(Optional v)
                Dim result
                result = MakeCollection()(1)
                Debug.Print result
                On Error Resume Next
                result = MakeCollection()(v)
                Debug.Print Err.Number, result
            End Sub
            Forward
            """);

        AssertDebugLog(["first", new Vb6Value(5L), "first"]);
    }

    [Fact]
    public async Task Collection_Add_treats_missing_key_before_and_after_as_omitted()
    {
        await Run("""
            Sub Forward(Optional v)
                Dim c As New Collection
                c.Add 1, v
                c.Add 2, , v
                c.Add 3, , , v
                Debug.Print c.Count
                Debug.Print c(1)
                Debug.Print c(2)
                Debug.Print c(3)
            End Sub
            Forward
            """);

        AssertDebugLog([new Vb6Value(3L), 1, 2, 3]);
    }

    [Theory]
    [InlineData("c.Remove v")]
    [InlineData("result = c.Item(v)")]
    [InlineData("result = c(v)")]
    public async Task Collection_index_given_missing_raises_5(string call)
    {
        await Run($"""
            Sub Forward(Optional v)
                Dim c As New Collection
                Dim result
                c.Add "first"
                On Error Resume Next
                {call}
                Debug.Print Err.Number
                Debug.Print c.Count
                Debug.Print c(1)
            End Sub
            Forward
            """);

        AssertDebugLog([new Vb6Value(5L), new Vb6Value(1L), "first"]);
    }

    [Theory]
    [InlineData("c.Add")]
    [InlineData("c.Add , 1")]
    [InlineData("result = c.Item")]
    [InlineData("c.Remove")]
    public async Task Collection_still_refuses_a_blank_required_argument(string call)
    {
        var run = () => Run($"""
            Dim c As New Collection
            Dim result
            {call}
            """);

        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage("*Argument not optional*");
    }

    [Theory]
    [InlineData("IIf(True, v, 1)")]
    [InlineData("Choose(1, v)")]
    [InlineData("Choose(2, 2, v)")]
    [InlineData("Switch(True, v)")]
    [InlineData("Array(v)(0)")]
    public async Task Intrinsic_returns_the_missing_choice_or_element(string expression)
    {
        await Run($"""
            Sub Forward(Optional v)
                Dim result
                result = {expression}
                Debug.Print IsMissing(result)
            End Sub
            Forward
            """);

        AssertDebugLog([true]);
    }

    [Fact]
    public async Task IIf_can_discard_a_missing_choice()
    {
        await Run("""
            Sub Forward(Optional v)
                Debug.Print IIf(False, v, 2)
            End Sub
            Forward
            """);

        AssertDebugLog([2]);
    }

    // The short call is measured in too-few-arguments-to-an-intrinsic.md. The interior blank guards HexIDE's existing check.
    [Theory]
    [InlineData("IIf(True, , 1)")]
    [InlineData("IIf(True, 1)")]
    public async Task IIf_still_refuses_an_omitted_choice(string expression)
    {
        var run = () => Run($"Debug.Print {expression}");

        (await run.Should().ThrowAsync<VBCompileErrorException>()).WithMessage("*Argument not optional*");
    }

    // The oracle's "IIf and Choose", "StrComp, StrConv, Environ, Switch and Error" and "Array's lower bound".
    [Fact]
    public async Task Choices_and_array_elements_that_were_never_supplied()
    {
        await Run("""
            Dim a
            Debug.Print IsNull(Choose(1))
            Debug.Print IsNull(Choose(2, 2))
            a = Array()
            Debug.Print UBound(a)
            On Error Resume Next
            a = Switch(True)
            Debug.Print Err.Number
            """);

        AssertDebugLog([true, true, new Vb6Value(-1L), new Vb6Value(5L)]);
    }

    public static TheoryData<string, string, string> TypedStores()
    {
        var cases = new TheoryData<string, string, string>();
        foreach (var (type, initial) in new (string, string)[]
        {
            ("String", "\"old\""), ("String * 3", "\"old\""), ("Byte", "7"),
            ("Integer", "7"), ("Long", "7&"), ("Single", "7!"), ("Double", "7#"),
            ("Currency", "7@"), ("Date", "#1/2/2003#"), ("Boolean", "True"),
        })
        {
            foreach (var place in new[] { "variable", "fixed array", "dynamic array", "Type field" })
                cases.Add(type, initial, place);
            // fixed-length-strings.md: a fixed-length String cannot be a function result or a scalar parameter.
            if (type != "String * 3")
            {
                cases.Add(type, initial, "function result");
                cases.Add(type, initial, "ByRef parameter");
            }
        }
        return cases;
    }

    // an-argument-left-out-is-an-error-value.md, "Storing it", and cverr-and-the-error-subtype.md, "Stored".
    // The matrix applies their declared-store rule across storage kinds.
    [Theory]
    [MemberData(nameof(TypedStores))]
    public async Task Missing_and_CVErr_raise_13_and_preserve_a_typed_destination(string type, string initial, string place)
    {
        string Check(string target) => $"""
            {target} = {initial}
            On Error Resume Next
            {target} = v
            Debug.Print Err.Number, {target} = {initial}
            On Error GoTo 0
            {target} = {initial}
            On Error Resume Next
            {target} = CVErr(5)
            Debug.Print Err.Number, {target} = {initial}
            On Error GoTo 0
            """;

        var (declarations, body) = place switch
        {
            "variable" => ("", $"Dim destination As {type}\n{Check("destination")}"),
            "fixed array" => ("", $"Dim destination(0) As {type}\n{Check("destination(0)")}"),
            "dynamic array" => ("", $"Dim destination() As {type}\nReDim destination(0)\n{Check("destination(0)")}"),
            "Type field" => ($"Private Type Record\n    Field As {type}\nEnd Type", $"Dim destination As Record\n{Check("destination.Field")}"),
            "function result" => ($"""
                Private Function Store(ByVal v As Variant) As {type}
                    {Check("Store")}
                End Function
                """, $"Debug.Print Store(v) = {initial}"),
            "ByRef parameter" => ($"""
                Private Sub Store(ByRef destination As {type}, ByVal v As Variant)
                    {Check("destination")}
                End Sub
                """, $"Dim destination As {type}\nStore destination, v\nDebug.Print destination = {initial}"),
            _ => throw new ArgumentOutOfRangeException(nameof(place)),
        };
        await Run($"""
            {declarations}
            Private Sub Forward(Optional v)
                {body}
            End Sub
            Forward
            """);

        List<Vb6Value> expected = [new(13L), true, new(13L), true];
        if (place is "function result" or "ByRef parameter") expected.Add(true);
        AssertDebugLog(expected);
    }

    [Fact]
    public async Task Variant_destinations_keep_a_supplied_missing_value()
    {
        await Run("""
            Private Type Record
                Field As Variant
            End Type
            Private Function Keep(ByVal v As Variant) As Variant
                Keep = v
            End Function
            Private Sub Forward(Optional v)
                Dim destination As Variant, values(0) As Variant, entry As Record
                destination = v
                values(0) = v
                entry.Field = v
                Debug.Print IsMissing(destination), IsMissing(values(0)), IsMissing(entry.Field), IsMissing(Keep(v))
            End Sub
            Forward
            """);

        AssertDebugLog([true, true, true, true]);
    }

    // Apply the declared-store rule to #2462's ParamArray alias of an Integer caller variable. This combination is unmeasured.
    [Fact]
    public async Task ParamArray_write_of_missing_uses_the_callers_declared_type()
    {
        await Run("""
            Private Sub Store(ByVal v As Variant, ParamArray values() As Variant)
                On Error Resume Next
                values(0) = v
                Debug.Print Err.Number
            End Sub
            Private Sub Forward(Optional v)
                Dim destination As Integer
                destination = 7
                Store v, destination
                Debug.Print destination
            End Sub
            Forward
            """);

        AssertDebugLog([new Vb6Value(13L), 7]);
    }
}
