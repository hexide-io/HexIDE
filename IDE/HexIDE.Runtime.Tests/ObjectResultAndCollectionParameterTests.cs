using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

// #7955, docs/vb6-fidelity-oracle/collection.md, "A parameter or a function's result is held to its class too".
public class ObjectResultAndCollectionParameterTests : BaseVBTestFixture
{
    [Theory]
    [InlineData("C1", "Collection")]
    [InlineData("C1", "C2")]
    [InlineData("Collection", "C1")]
    public async Task A_function_refuses_the_wrong_object_inside_its_body(string resultType, string wrongType)
    {
        await RunClasses($"""
            Function F() As {resultType}
                Dim candidate As Object
                Set candidate = New {wrongType}
                On Error Resume Next
                Set F = candidate
                Debug.Print Err.Number
            End Function
            Dim result As Object
            Set result = F()
            Debug.Print result Is Nothing
            """, ("C1", "Public Id As Long"), ("C2", "Public Id As Long"));

        AssertDebugLog([new Vb6Value(13L), new Vb6Value(true)]);
    }

    [Fact]
    public async Task A_property_get_refuses_the_wrong_object_inside_its_body()
    {
        await RunClasses("""
            Dim reader As Reader, result As Object
            Set reader = New Reader
            Set result = reader.P
            Debug.Print result Is Nothing
            """, ("Reader", """
            Public Property Get P() As C1
                Dim candidate As Object
                Set candidate = New Collection
                On Error Resume Next
                Set P = candidate
                Debug.Print Err.Number
            End Property
            """), ("C1", "Public Id As Long"));

        AssertDebugLog([new Vb6Value(13L), new Vb6Value(true)]);
    }

    [Theory]
    [InlineData("ByVal", "Collection")]
    [InlineData("ByRef", "Collection")]
    [InlineData("ByVal", "C1")]
    [InlineData("ByRef", "C1")]
    public async Task A_typed_parameter_keeps_its_original_object_after_a_refused_store(string passingMode, string type)
    {
        await RunClasses($"""
            Sub Probe({passingMode} p As {type})
                Dim original As Object, candidate As Object
                Set original = p
                Set candidate = New C2
                On Error Resume Next
                Set p = candidate
                Debug.Print Err.Number, p Is original
            End Sub
            Dim arg As {type}, original As Object
            Set arg = New {type}
            Set original = arg
            Probe arg
            Debug.Print arg Is original
            """, ("C1", "Public Id As Long"), ("C2", "Public Id As Long"));

        AssertDebugLog([new Vb6Value(13L), new Vb6Value(true), new Vb6Value(true)]);
    }

    [Theory]
    [InlineData("C1", "Collection")]
    [InlineData("Collection", "C1")]
    public async Task A_typed_variable_refuses_the_wrong_object(string type, string wrongType)
    {
        await RunClasses($"""
            Dim target As {type}, candidate As Object
            Set candidate = New {wrongType}
            On Error Resume Next
            Set target = candidate
            Debug.Print Err.Number, target Is Nothing
            """, ("C1", "Public Id As Long"));

        AssertDebugLog([new Vb6Value(13L), new Vb6Value(true)]);
    }

    [Theory]
    [InlineData("ByVal")]
    [InlineData("ByRef")]
    public async Task A_collection_parameter_uses_the_early_bound_item_write_error(string passingMode)
    {
        await Run($"""
            Sub Probe({passingMode} p As Collection)
                On Error Resume Next
                p(1) = 5
                Debug.Print Err.Number
            End Sub
            Dim c As Collection
            Set c = New Collection
            c.Add 1
            Probe c
            Debug.Print c(1)
            """);

        AssertDebugLog([new Vb6Value(424L), new Vb6Value(1)]);
    }

    [Fact]
    public async Task A_collection_result_can_be_used_inside_and_after_the_call()
    {
        await Run("""
            Function F() As Collection
                Set F = New Collection
                F.Add 1
                Debug.Print F.Count
            End Function
            Dim result As Collection
            Set result = F()
            Debug.Print result.Count, result(1)
            """);

        AssertDebugLog([new Vb6Value(1L), new Vb6Value(1L), new Vb6Value(1)]);
    }

    // #4601, docs/vb6-fidelity-oracle/with-new-default-instances-and-set-through-members.md.
    [Fact]
    public async Task A_function_accepts_an_implementer_of_its_result_interface()
    {
        await RunClasses("""
            Function F() As IFoo
                Set F = New Foo
            End Function
            Dim result As IFoo
            Set result = F()
            Debug.Print result.Id
            """, ("IFoo", """
            Public Function Id() As Long
            End Function
            """), ("Foo", """
            Implements IFoo
            Private Function IFoo_Id() As Long
                IFoo_Id = 42
            End Function
            """));

        AssertDebugLog([new Vb6Value(42L)]);
    }

    [Fact]
    public async Task A_recursive_function_can_return_the_inner_calls_object()
    {
        await RunClasses("""
            Function F(ByVal depth As Long, ByVal source As C1) As C1
                If depth = 0 Then
                    Set F = source
                Else
                    Set F = F(depth - 1, source)
                End If
            End Function
            Dim original As C1, result As C1
            Set original = New C1
            Set result = F(2, original)
            Debug.Print result Is original
            """, ("C1", "Public Id As Long"));

        AssertDebugLog([new Vb6Value(true)]);
    }

    [Theory]
    [InlineData("C1")]
    [InlineData("Collection")]
    public async Task An_object_result_can_be_set_to_Nothing(string type)
    {
        await RunClasses($"""
            Function F() As {type}
                Set F = New {type}
                Set F = Nothing
            End Function
            Dim result As Object
            Set result = F()
            Debug.Print result Is Nothing
            """, ("C1", "Public Id As Long"));

        AssertDebugLog([new Vb6Value(true)]);
    }

    [Fact]
    public async Task A_refused_object_terminates_once_when_its_last_reference_is_released()
    {
        await RunClasses("""
            Function F() As Collection
                Dim candidate As Object
                Set candidate = New C1
                On Error Resume Next
                Set F = candidate
                Debug.Print Err.Number
                Debug.Print "releasing candidate"
                Set candidate = Nothing
                Debug.Print "candidate released"
            End Function
            Dim result As Object
            Set result = F()
            Debug.Print result Is Nothing
            Set result = Nothing
            """, ("C1", """
            Private Sub Class_Terminate()
                Debug.Print "terminated"
            End Sub
            """));

        AssertDebugLog([new Vb6Value(13L), new Vb6Value("releasing candidate"), new Vb6Value("terminated"),
            new Vb6Value("candidate released"), new Vb6Value(true)]);
    }

    // An omitted parameter and the qualified spellings, as VB6 SP6 answers (2026-12-24).
    [Theory]
    [InlineData("Optional ByVal p As Collection", "", "424 13 Collection")]
    [InlineData("Optional p As Collection", "", "424 13 Collection")]
    [InlineData("ByVal p As VBA.Collection", "New Collection", "424 13 Collection")]
    [InlineData("Optional ByVal p As C1", "", "91 13 C1")]
    public async Task A_parameter_is_a_variable_of_its_type_however_it_got_there(string parameter, string argument, string expected)
    {
        var isClass = parameter.EndsWith("C1");
        await RunClasses($"""
            Sub Probe({parameter})
                Dim said As String
                On Error Resume Next
                {(isClass ? "p.Id = 3" : "If p Is Nothing Then Set p = New Collection")}
                {(isClass ? "" : "p.Add 1")}
                {(isClass ? "" : "p(1) = 5")}
                said = Err.Number & " "
                Err.Clear
                {(isClass ? "Set p = New C1" : "")}
                Set p = New C2
                Debug.Print said & Err.Number & " " & TypeName(p)
            End Sub
            Probe {argument}
            """, ("C1", "Public Id As Long"), ("C2", "Public Id As Long"));

        AssertDebugLog([expected]);
    }

    [Fact]
    public async Task A_result_declared_as_VBA_Collection_is_held_to_it()
    {
        await RunClasses("""
            Function F(o As Object) As VBA.Collection
                On Error Resume Next
                Set F = o
                Debug.Print Err.Number & " " & TypeName(F)
            End Function
            Dim result As Object
            Set result = F(New C2)
            Set result = F(New Collection)
            """, ("C2", "Public Id As Long"));

        AssertDebugLog(["13 Nothing", "0 Collection"]);
    }

    // The name with arguments is the call, whatever the result holds by then.
    [Theory]
    [InlineData("Function F(ByVal n As Long) As Collection", "Function")]
    [InlineData("Function F(ByVal n As Long) As Object", "Function")]
    [InlineData("Function F(ByVal n As Long)", "Function")]
    [InlineData("Property Get F(ByVal n As Long) As Collection", "Property")]
    public async Task A_function_calls_itself_after_setting_its_result(string declaration, string kind)
    {
        await RunClasses($"""
            {declaration}
                Dim inner As Collection
                Set F = New Collection
                F.Add n * 10
                If n > 0 Then
                    Set inner = F(n - 1)
                    F.Add inner(1)
                End If
            End {kind}
            Dim c As Collection
            Set c = F(2)
            Debug.Print c.Count & " " & c(1) & " " & c(2)
            """);

        AssertDebugLog(["2 20 10"]);
    }

    [Fact]
    public async Task A_function_holding_an_array_in_its_Variant_result_calls_itself()
    {
        await RunClasses("""
            Function V(ByVal n As Long) As Variant
                V = Array(5, 6, 7)
                If n > 0 Then V = V(n - 1)
            End Function
            Dim result As Variant
            result = V(2)
            Debug.Print TypeName(result) & " " & result(1)
            """);

        AssertDebugLog(["Variant() 6"]);
    }

    [Fact]
    public async Task A_function_with_no_parameters_is_called_by_its_name_with_an_index_too()
    {
        await RunClasses("""
            Dim depth As Long
            Function P() As Collection
                Dim item As Variant
                depth = depth + 1
                Set P = New Collection
                P.Add depth * 10
                If depth < 3 Then
                    item = P(1)
                    P.Add "inner " & item
                End If
            End Function
            Dim c As Collection
            Set c = P()
            Debug.Print c(1) & " " & c(2) & " " & depth
            """);

        AssertDebugLog(["10 inner 20 3"]);
    }
}
